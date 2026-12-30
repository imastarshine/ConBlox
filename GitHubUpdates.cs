using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Threading;

sealed record UpdateRelease(Version Version, string Tag, Uri Page, Uri AssetApi, string AssetName, long Size, string Digest);
sealed class UpdateUnavailableException : Exception
{
    public UpdateUnavailableException() : base("Repository unavailable, no access, or no published release.") { }
}

sealed class GitHubUpdates : IDisposable
{
    public const string Repository = "imastarshine/ConBlox";
    public const string ReleasesPage = "https://github.com/" + Repository + "/releases";
    public const long MaxDownload = 200 * 1024 * 1024;
    readonly HttpClient http;
    readonly Func<CancellationToken, Task<string?>> credential;
    DateTimeOffset retryAfter;
    public GitHubUpdates(HttpMessageHandler? handler = null, Func<CancellationToken, Task<string?>>? credential = null)
    {
        http = new(handler ?? new HttpClientHandler { UseCookies = false, AllowAutoRedirect = false }) { Timeout = Timeout.InfiniteTimeSpan };
        this.credential = credential ?? SavedGitHubCredential;
    }
    public static bool TryVersion(string text, out Version version)
    {
        version = new();
        if (!Regex.IsMatch(text, @"^v?\d+\.\d+\.\d+(?:\.\d+)?$")) return false;
        if (!Version.TryParse(text.TrimStart('v'), out var parsed)) return false;
        version = new(parsed.Major, parsed.Minor, Math.Max(0, parsed.Build), Math.Max(0, parsed.Revision)); return true;
    }
    public static UpdateRelease? ParseRelease(JsonElement data)
    {
        if (data.ValueKind != JsonValueKind.Object || !data.TryGetProperty("draft", out var draft) || draft.ValueKind != JsonValueKind.False ||
            !data.TryGetProperty("prerelease", out var pre) || pre.ValueKind != JsonValueKind.False || !TryVersion(data.S("tag_name"), out var version)) return null;
        string tag = data.S("tag_name");
        var page = new Uri(ReleasesPage + "/tag/" + Uri.EscapeDataString(tag));
        if (!data.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array) return null;
        string expected = "ConBlox-" + tag.TrimStart('v') + "-win-x64.zip";
        foreach (var asset in assets.EnumerateArray())
        {
            string digest = asset.S("digest"); long id = asset.N("id"), size = asset.N("size");
            if (asset.S("name") != expected || asset.S("state") != "uploaded" || id <= 0 || size <= 0 || size > MaxDownload ||
                !Regex.IsMatch(digest, @"^sha256:[0-9a-fA-F]{64}$")) continue;
            return new(version, tag, page, new Uri($"https://api.github.com/repos/{Repository}/releases/assets/{id}"), expected, size, digest[7..]);
        }
        return null;
    }
    async Task<HttpResponseMessage> ApiRequest(Uri url, string accept, string? token, CancellationToken cancellation)
    {
        if (url.Scheme != "https" || url.Host != "api.github.com" || !url.IsDefaultPort || url.UserInfo != "" ||
            !url.AbsolutePath.StartsWith("/repos/" + Repository + "/", StringComparison.Ordinal)) throw new IOException("Unexpected GitHub endpoint.");
        if (retryAfter > DateTimeOffset.UtcNow) throw new IOException("GitHub rate limit. Retry later.");
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.UserAgent.ParseAdd("ConBlox/" + Program.Version);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(accept));
        request.Headers.Add("X-GitHub-Api-Version", "2022-11-28");
        if (!string.IsNullOrEmpty(token)) request.Headers.Authorization = new("Bearer", token);
        var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellation);
        if ((int)response.StatusCode is 403 or 429)
        {
            retryAfter = response.Headers.RetryAfter?.Date ?? DateTimeOffset.UtcNow.Add(response.Headers.RetryAfter?.Delta ?? TimeSpan.FromMinutes(15));
            if (response.Headers.TryGetValues("X-RateLimit-Reset", out var reset) && long.TryParse(reset.FirstOrDefault(), out long seconds) &&
                seconds > DateTimeOffset.UtcNow.ToUnixTimeSeconds() && seconds < DateTimeOffset.UtcNow.AddDays(1).ToUnixTimeSeconds()) retryAfter = DateTimeOffset.FromUnixTimeSeconds(seconds);
        }
        return response;
    }
    public async Task<UpdateRelease?> Latest(bool useSavedLogin, CancellationToken cancellation = default)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation); timeout.CancelAfter(TimeSpan.FromSeconds(25));
        string? token = useSavedLogin ? await credential(timeout.Token) : null;
        using var response = await ApiRequest(new Uri($"https://api.github.com/repos/{Repository}/releases/latest"), "application/vnd.github+json", token, timeout.Token);
        if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden) throw new UpdateUnavailableException();
        if (!response.IsSuccessStatusCode) throw new IOException("GitHub is unavailable. Retry later.");
        using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
        using var bytes = new MemoryStream(); await CopyBounded(stream, bytes, 2 * 1024 * 1024, timeout.Token);
        using var json = JsonDocument.Parse(bytes.ToArray()); return ParseRelease(json.RootElement);
    }
    public static bool DownloadHost(Uri url) => url.Scheme == "https" && url.IsDefaultPort && url.UserInfo == "" &&
        (url.Host == "release-assets.githubusercontent.com" || url.Host == "objects.githubusercontent.com" || url.Host == "github-releases.githubusercontent.com");
    public async Task Download(UpdateRelease release, string destination, bool useSavedLogin, IProgress<double>? progress = null, CancellationToken cancellation = default)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation); timeout.CancelAfter(TimeSpan.FromMinutes(5));
        string? token = useSavedLogin ? await credential(timeout.Token) : null;
        HttpResponseMessage response = await ApiRequest(release.AssetApi, "application/octet-stream", token, timeout.Token);
        try
        {
            // Signed CDN redirects never receive the GitHub credential.
            for (int redirects = 0; (int)response.StatusCode is 301 or 302 or 303 or 307 or 308; redirects++)
            {
                if (redirects >= 3 || response.Headers.Location is not { IsAbsoluteUri: true } next || !DownloadHost(next)) throw new IOException("Unexpected release download redirect.");
                response.Dispose();
                using var request = new HttpRequestMessage(HttpMethod.Get, next);
                request.Headers.UserAgent.ParseAdd("ConBlox/" + Program.Version);
                response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            }
            if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden) throw new UpdateUnavailableException();
            if (!response.IsSuccessStatusCode) throw new IOException("Could not download the update.");
            if (response.Content.Headers.ContentLength is long length && length != release.Size) throw new IOException("Release download size mismatch.");
            await using var input = await response.Content.ReadAsStreamAsync(timeout.Token);
            await using (var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true))
                await CopyBounded(input, output, release.Size, timeout.Token, progress);
            if (new FileInfo(destination).Length != release.Size) throw new IOException("Release download is incomplete.");
            await using var archive = File.OpenRead(destination);
            var actual = await SHA256.HashDataAsync(archive, timeout.Token);
            if (!CryptographicOperations.FixedTimeEquals(actual, Convert.FromHexString(release.Digest))) throw new IOException("Release checksum mismatch. The update was not installed.");
        }
        catch { if (File.Exists(destination)) File.Delete(destination); throw; }
        finally { response.Dispose(); }
    }
    static async Task CopyBounded(Stream input, Stream output, long limit, CancellationToken cancellation, IProgress<double>? progress = null)
    {
        byte[] buffer = new byte[81920]; long total = 0;
        while (true)
        {
            int count = await input.ReadAsync(buffer, cancellation); if (count == 0) break;
            total += count; if (total > limit) throw new IOException("Release response exceeds its size limit.");
            await output.WriteAsync(buffer.AsMemory(0, count), cancellation); progress?.Report((double)total / Math.Max(1, limit));
        }
    }
    internal static async Task<string?> SavedGitHubCredential(CancellationToken cancellation)
    {
        try
        {
            var start = new ProcessStartInfo("git", "credential fill") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
            start.Environment["GCM_INTERACTIVE"] = "Never"; start.Environment["GIT_TERMINAL_PROMPT"] = "0";
            using var process = Process.Start(start); if (process == null) return null;
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation); timeout.CancelAfter(TimeSpan.FromSeconds(8));
            var output = process.StandardOutput.ReadToEndAsync(timeout.Token); var error = process.StandardError.ReadToEndAsync(timeout.Token);
            try
            {
                await process.StandardInput.WriteAsync("protocol=https\nhost=github.com\n\n"); process.StandardInput.Close();
                await process.WaitForExitAsync(timeout.Token); string text = await output; await error;
                if (process.ExitCode != 0 || text.Length > 16384) return null;
                string? value = text.Split('\n').FirstOrDefault(line => line.StartsWith("password=", StringComparison.Ordinal))?[9..].TrimEnd('\r');
                return string.IsNullOrEmpty(value) || value.Any(c => c < 33 || c > 126) ? null : value;
            }
            finally { if (!process.HasExited) process.Kill(true); }
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or IOException or OperationCanceledException) { return null; }
    }
    public void Dispose() => http.Dispose();
}
