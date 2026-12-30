using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

static class UpdateTests
{
    sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => Task.FromResult(respond(request));
    }
    static void Check(bool value, string message) { if (!value) throw new Exception(message); }
    static JsonElement Release(string tag = "v0.7.0", bool draft = false, bool prerelease = false, string? digest = null, long size = 123)
        => JsonSerializer.SerializeToElement(new { tag_name = tag, draft, prerelease, assets = new[] { new { id = 42, name = "ConBlox-" + tag.TrimStart('v') + "-win-x64.zip", state = "uploaded", size, digest = digest ?? "sha256:" + new string('a', 64) } } });
    static HttpResponseMessage JsonResponse(JsonElement data) => new(HttpStatusCode.OK) { Content = new StringContent(data.GetRawText(), Encoding.UTF8, "application/json") };
    static byte[] Zip(params (string Name, string Value)[] extra)
    {
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, true))
        {
            foreach (var (name, value) in new[] { ("ConBlox/ConBlox.exe", "host"), ("ConBlox/ConBlox.dll", "managed"), ("ConBlox/ConBlox.deps.json", "{}"), ("ConBlox/ConBlox.runtimeconfig.json", "{}") }.Concat(extra))
            { using var writer = new StreamWriter(zip.CreateEntry(name).Open()); writer.Write(value); }
        }
        return buffer.ToArray();
    }
    static void Rejected(Action action, string message)
    {
        bool rejected = false; try { action(); } catch { rejected = true; }
        Check(rejected, message);
    }
    public static async Task Run(bool online, bool helper = false)
    {
        Check(GitHubUpdates.TryVersion("v0.10.0", out var newer) && GitHubUpdates.TryVersion("0.9.9", out var older) && newer > older, "numeric version comparison");
        foreach (var invalid in new[] { "0.7", "v0.7.0-beta.1", "main", "v-1.0.0", "../../0.7.0", "v1.2.3.4.5" }) Check(!GitHubUpdates.TryVersion(invalid, out _), "invalid release version accepted");
        Check(GitHubUpdates.ParseRelease(Release())?.AssetName == "ConBlox-0.7.0-win-x64.zip", "release asset selection");
        var roundTrip = JsonSerializer.SerializeToElement(GitHubUpdates.ParseRelease(Release())).Deserialize<UpdateRelease>();
        Check(roundTrip?.Version == new Version(0, 7, 0, 0), "update cache serialization");
        Check(GitHubUpdates.ParseRelease(Release(draft: true)) == null && GitHubUpdates.ParseRelease(Release(prerelease: true)) == null, "draft / preview release offered");
        Check(GitHubUpdates.ParseRelease(Release(digest: "")) == null && GitHubUpdates.ParseRelease(Release(size: GitHubUpdates.MaxDownload + 1)) == null, "unverified or oversized release offered");
        foreach (var url in new[] { "http://release-assets.githubusercontent.com/file", "https://github.com.evil.example/file", "https://evil.example/file", "https://token@release-assets.githubusercontent.com/file" })
            Check(!GitHubUpdates.DownloadHost(new Uri(url)), "unexpected release download host accepted");
        int credentialReads = 0;
        using (var denied = new GitHubUpdates(new Handler(_ => new(HttpStatusCode.NotFound)), _ => { credentialReads++; return Task.FromResult<string?>("TEST-NOT-A-TOKEN"); }))
        {
            bool skipped = false; try { await denied.Latest(false); } catch (UpdateUnavailableException) { skipped = true; }
            Check(skipped && credentialReads == 0, "private anonymous check did not skip or read credentials");
        }
        using (var authenticated = new GitHubUpdates(new Handler(request =>
        {
            Check(request.RequestUri!.Host == "api.github.com" && request.Headers.Authorization?.Parameter == "TEST-NOT-A-TOKEN", "saved login request");
            return JsonResponse(Release());
        }), _ => Task.FromResult<string?>("TEST-NOT-A-TOKEN")))
            Check((await authenticated.Latest(true))?.Tag == "v0.7.0", "private authenticated release lookup");
        int rateRequests = 0;
        using (var rateLimited = new GitHubUpdates(new Handler(_ =>
        {
            rateRequests++; var reply = new HttpResponseMessage((HttpStatusCode)429); reply.Headers.RetryAfter = new(TimeSpan.FromMinutes(1)); return reply;
        })))
        {
            for (int i = 0; i < 2; i++) try { await rateLimited.Latest(false); } catch (IOException) { }
            Check(rateRequests == 1, "GitHub retry pause ignored");
        }
        string fixture = Path.Combine(Path.GetTempPath(), "ConBlox-update-test-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(fixture);
        try
        {
            byte[] content = Zip(); string digest = "sha256:" + Convert.ToHexString(SHA256.HashData(content));
            var candidate = GitHubUpdates.ParseRelease(Release(digest: digest, size: content.Length))!;
            int calls = 0;
            using (var download = new GitHubUpdates(new Handler(request =>
            {
                calls++;
                if (request.RequestUri!.Host == "api.github.com")
                {
                    Check(request.Headers.Authorization?.Parameter == "TEST-NOT-A-TOKEN", "API download credential missing");
                    var redirect = new HttpResponseMessage(HttpStatusCode.Found); redirect.Headers.Location = new("https://release-assets.githubusercontent.com/test.zip?signature=test"); return redirect;
                }
                Check(request.Headers.Authorization == null, "GitHub token was forwarded to a CDN");
                return new(HttpStatusCode.OK) { Content = new ByteArrayContent(content) };
            }), _ => Task.FromResult<string?>("TEST-NOT-A-TOKEN")))
            {
                string path = Path.Combine(fixture, "verified.zip"); await download.Download(candidate, path, true);
                Check(calls == 2 && File.ReadAllBytes(path).SequenceEqual(content), "release download / checksum");
                UpdateInstaller.Unpack(path, Path.Combine(fixture, "extracted"));
            }
            using (var badChecksum = new GitHubUpdates(new Handler(_ => new(HttpStatusCode.OK) { Content = new ByteArrayContent(content) })))
            {
                string path = Path.Combine(fixture, "bad.zip"); bool failed = false;
                try { await badChecksum.Download(candidate with { Digest = new string('0', 64) }, path, false); } catch (IOException) { failed = true; }
                Check(failed && !File.Exists(path), "corrupt release was retained");
            }
            using (var unsafeRedirect = new GitHubUpdates(new Handler(_ =>
            {
                var redirect = new HttpResponseMessage(HttpStatusCode.Found); redirect.Headers.Location = new("https://evil.example/update.zip"); return redirect;
            })))
            {
                bool failed = false; try { await unsafeRedirect.Download(candidate, Path.Combine(fixture, "unsafe.zip"), false); } catch (IOException) { failed = true; }
                Check(failed, "unsafe release redirect accepted");
            }
            foreach (string entry in new[] { "ConBlox/../escape.txt", "ConBlox/C:/escape.txt", "/ConBlox/absolute.txt", "ConBlox/dir/CON.txt", "ConBlox/.git/config", "ConBlox/WebView/Cookies", "ConBlox/name. ", "ConBlox/foo:bar" })
                Rejected(() => UpdateInstaller.RelativeEntry(entry), "unsafe archive name accepted");
            string traversal = Path.Combine(fixture, "traversal.zip"); File.WriteAllBytes(traversal, Zip(("ConBlox/../escape.txt", "bad")));
            Rejected(() => UpdateInstaller.Unpack(traversal, Path.Combine(fixture, "traversal")), "archive traversal accepted");
            Check(!File.Exists(Path.Combine(fixture, "escape.txt")), "archive escaped extraction root");
            string duplicates = Path.Combine(fixture, "duplicates.zip"); File.WriteAllBytes(duplicates, Zip(("ConBlox/conblox.exe", "duplicate")));
            Rejected(() => UpdateInstaller.Unpack(duplicates, Path.Combine(fixture, "duplicates")), "duplicate Windows archive name accepted");
            string install = Path.Combine(fixture, "install"), payload = Path.Combine(fixture, "payload"), backup = Path.Combine(fixture, "backup");
            Directory.CreateDirectory(install); Directory.CreateDirectory(payload);
            File.WriteAllText(Path.Combine(install, "A.dll"), "old A"); File.WriteAllText(Path.Combine(install, "Z.dll"), "old Z"); File.WriteAllText(Path.Combine(install, "notes.txt"), "keep notes");
            File.WriteAllText(Path.Combine(payload, "A.dll"), "new A"); File.WriteAllText(Path.Combine(payload, "B.dll"), "new B"); File.WriteAllText(Path.Combine(payload, "Z.dll"), "new Z");
            int copied = 0;
            Rejected(() => UpdateInstaller.ApplyFiles(install, payload, backup, (source, target) =>
            { File.Copy(source, target, true); if (++copied == 3) throw new IOException("Simulated locked file"); }), "failed install did not fail");
            Check(File.ReadAllText(Path.Combine(install, "A.dll")) == "old A" && File.ReadAllText(Path.Combine(install, "Z.dll")) == "old Z" && !File.Exists(Path.Combine(install, "B.dll")), "rollback did not restore files");
            UpdateInstaller.ApplyFiles(install, payload, Path.Combine(fixture, "backup-success"));
            Check(File.ReadAllText(Path.Combine(install, "A.dll")) == "new A" && File.ReadAllText(Path.Combine(install, "B.dll")) == "new B" && File.ReadAllText(Path.Combine(install, "notes.txt")) == "keep notes", "installation changed unrelated data");
            if (online)
            {
                using var real = new GitHubUpdates(); UpdateRelease? release; bool useLogin = false;
                try { release = await real.Latest(false); }
                catch (UpdateUnavailableException) { useLogin = true; release = await real.Latest(true); }
                Check(release != null, "no real release found"); string archive = Path.Combine(fixture, "github.zip");
                await real.Download(release!, archive, useLogin); string extracted = Path.Combine(fixture, "github-payload");
                UpdateInstaller.Unpack(archive, extracted); UpdateInstaller.VerifyPayload(extracted, release!.Version);
            }
            if (helper)
            {
                string task = Path.Combine(UpdateInstaller.UpdateRoot, "test-" + Guid.NewGuid().ToString("N")), helperPayload = Path.Combine(task, "payload");
                Directory.CreateDirectory(helperPayload); Process? child = null;
                string installedDll = Path.Combine(AppContext.BaseDirectory, "ConBlox.dll"); byte[] before;
                using (var stream = File.OpenRead(installedDll)) before = SHA256.HashData(stream);
                try
                {
                    foreach (var file in Directory.EnumerateFiles(AppContext.BaseDirectory, "*.dll")) File.Copy(file, Path.Combine(helperPayload, Path.GetFileName(file)));
                    foreach (string name in new[] { "ConBlox.exe", "ConBlox.deps.json", "ConBlox.runtimeconfig.json" }) File.Copy(Path.Combine(AppContext.BaseDirectory, name), Path.Combine(helperPayload, name));
                    GitHubUpdates.TryVersion(Program.Version, out var current);
                    int id = await UpdateInstaller.Start(helperPayload, current); child = Process.GetProcessById(id);
                    Check(File.Exists(Path.Combine(task, "ready.json")), "helper did not acknowledge startup");
                    File.WriteAllText(Path.Combine(task, "cancelled"), "1"); child.Kill(true); await child.WaitForExitAsync();
                    using var stream = File.OpenRead(installedDll);
                    Check(before.SequenceEqual(SHA256.HashData(stream)) && !Directory.Exists(Path.Combine(task, "backup")), "helper replaced files before its parent exited");
                }
                finally
                {
                    if (child != null) { if (!child.HasExited) { child.Kill(true); child.WaitForExit(); } child.Dispose(); }
                    if (UpdateInstaller.Within(UpdateInstaller.UpdateRoot, task) && Path.GetFileName(task).StartsWith("test-")) Directory.Delete(task, true);
                }
            }
        }
        finally
        {
            if (Path.GetFullPath(fixture).StartsWith(Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath())) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) && Path.GetFileName(fixture).StartsWith("ConBlox-update-test-")) Directory.Delete(fixture, true);
        }
    }
}
