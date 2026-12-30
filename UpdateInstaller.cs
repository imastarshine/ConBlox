using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

sealed record UpdatePlan(string InstallDirectory, string Payload, string Version, int ParentId, long ParentStarted);
static class UpdateInstaller
{
    public static string UpdateRoot => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ConBlox", "Updates");
    static readonly StringComparison PathComparison = StringComparison.OrdinalIgnoreCase;
    internal static bool Within(string root, string path) => Path.GetFullPath(path).StartsWith(Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)) + Path.DirectorySeparatorChar, PathComparison);
    internal static string RelativeEntry(string name)
    {
        string normalized = name.Replace('\\', '/').TrimEnd('/');
        var pieces = normalized.Split('/');
        if (pieces.Length < 2 || pieces[0] != "ConBlox") throw new IOException("Expected a ConBlox release folder.");
        foreach (var piece in pieces.Skip(1))
        {
            if (piece is "" or "." or ".." || piece.EndsWith('.') || piece.EndsWith(' ') || piece.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                Regex.IsMatch(piece, @"^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])(?:\.|$)", RegexOptions.IgnoreCase)) throw new IOException("Unsafe release archive path.");
        }
        if (pieces.Skip(1).Any(p => p.StartsWith('.') || p.Equals("WebView", PathComparison) || p.Equals("Updates", PathComparison)) ||
            Regex.IsMatch(pieces[^1], @"\.(db(?:-wal|-shm)?|dat|log)$", RegexOptions.IgnoreCase)) throw new IOException("Unexpected user data in the release.");
        return Path.Combine(pieces.Skip(1).ToArray());
    }
    public static void Unpack(string archive, string payload, CancellationToken cancellation = default)
    {
        using var zip = ZipFile.OpenRead(archive);
        if (zip.Entries.Count > 4096) throw new IOException("Too many files in the release.");
        var files = new List<(ZipArchiveEntry Entry, string Relative)>(); var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase); long expanded = 0;
        foreach (var entry in zip.Entries)
        {
            if (entry.FullName.Replace('\\', '/').TrimEnd('/') == "ConBlox" && entry.Name == "") continue;
            string relative = RelativeEntry(entry.FullName);
            if (((entry.ExternalAttributes >> 16) & 0xF000) == 0xA000 || (entry.ExternalAttributes & (int)FileAttributes.ReparsePoint) != 0) throw new IOException("Links are not allowed in release archives.");
            if (entry.Name == "") continue;
            expanded = checked(expanded + entry.Length);
            if (expanded > 512L * 1024 * 1024 || !seen.Add(relative)) throw new IOException("Invalid release archive contents.");
            files.Add((entry, relative));
        }
        foreach (string required in new[] { "ConBlox.exe", "ConBlox.dll", "ConBlox.runtimeconfig.json", "ConBlox.deps.json" })
            if (!seen.Contains(required)) throw new IOException("Release files are missing.");
        Directory.CreateDirectory(payload);
        foreach (var (entry, relative) in files)
        {
            cancellation.ThrowIfCancellationRequested();
            string destination = Path.GetFullPath(Path.Combine(payload, relative));
            if (!Within(payload, destination)) throw new IOException("Unsafe release destination.");
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            using var input = entry.Open(); using var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            byte[] buffer = new byte[81920]; long written = 0; int count;
            while ((count = input.Read(buffer)) > 0)
            {
                cancellation.ThrowIfCancellationRequested(); written += count;
                if (written > entry.Length) throw new IOException("Invalid expanded release size.");
                output.Write(buffer, 0, count);
            }
            if (written != entry.Length) throw new IOException("Incomplete release entry.");
        }
    }
    public static void VerifyPayload(string payload, Version expected)
    {
        var managed = AssemblyName.GetAssemblyName(Path.Combine(payload, "ConBlox.dll")).Version;
        string executable = FileVersionInfo.GetVersionInfo(Path.Combine(payload, "ConBlox.exe")).FileVersion ?? "";
        if (managed != expected || !GitHubUpdates.TryVersion(executable, out var host) || host != expected) throw new IOException("Release version does not match the downloaded application.");
    }
    static void NoLinks(string path)
    {
        for (string? item = Path.GetFullPath(path); item != null; item = Path.GetDirectoryName(item))
            if ((File.Exists(item) || Directory.Exists(item)) && (File.GetAttributes(item) & FileAttributes.ReparsePoint) != 0) throw new IOException("The update destination contains a filesystem link.");
    }
    internal static void ApplyFiles(string install, string payload, string backup, Action<string, string>? copy = null)
    {
        install = Path.GetFullPath(install); payload = Path.GetFullPath(payload); backup = Path.GetFullPath(backup);
        if (install == payload || Within(install, payload) || Within(payload, install) || Within(install, backup)) throw new IOException("Update folders overlap.");
        NoLinks(install); NoLinks(payload); NoLinks(backup);
        var changes = new List<(string Source, string Target, string Backup, bool Existed)>();
        foreach (var file in Directory.EnumerateFiles(payload, "*", SearchOption.AllDirectories).OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
        {
            NoLinks(file);
            string relative = Path.GetRelativePath(payload, file), target = Path.GetFullPath(Path.Combine(install, relative));
            if (!Within(install, target)) throw new IOException("Unsafe install path."); NoLinks(target);
            bool existed = File.Exists(target);
            if (existed)
            {
                using var first = File.OpenRead(file); using var second = File.OpenRead(target);
                if (CryptographicOperations.FixedTimeEquals(SHA256.HashData(first), SHA256.HashData(second))) continue;
            }
            string saved = Path.Combine(backup, relative);
            if (existed) { Directory.CreateDirectory(Path.GetDirectoryName(saved)!); File.Copy(target, saved, false); }
            changes.Add((file, target, saved, existed));
        }
        var applied = new List<(string Source, string Target, string Backup, bool Existed)>();
        try
        {
            foreach (var change in changes)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(change.Target)!); applied.Add(change);
                if (copy == null) File.Copy(change.Source, change.Target, true); else copy(change.Source, change.Target);
            }
        }
        catch
        {
            foreach (var change in applied.AsEnumerable().Reverse())
            {
                if (change.Existed) File.Copy(change.Backup, change.Target, true);
                else if (File.Exists(change.Target)) File.Delete(change.Target);
            }
            throw;
        }
    }
    public static async Task<int> Start(string payload, Version version, CancellationToken cancellation = default)
    {
        if (!Within(UpdateRoot, payload)) throw new IOException("Unexpected update staging folder.");
        VerifyPayload(payload, version);
        string task = Path.GetDirectoryName(payload)!, helper = Path.Combine(task, "helper"); Directory.CreateDirectory(helper);
        foreach (var file in Directory.EnumerateFiles(AppContext.BaseDirectory, "*.dll")) File.Copy(file, Path.Combine(helper, Path.GetFileName(file)), false);
        foreach (var name in new[] { "ConBlox.exe", "ConBlox.deps.json", "ConBlox.runtimeconfig.json" }) File.Copy(Path.Combine(AppContext.BaseDirectory, name), Path.Combine(helper, name), false);
        using var current = Process.GetCurrentProcess();
        var plan = new UpdatePlan(Path.GetFullPath(AppContext.BaseDirectory), Path.GetFullPath(payload), version.ToString(), current.Id, current.StartTime.ToUniversalTime().Ticks);
        string path = Path.Combine(task, "update-plan.json"); File.WriteAllText(path, JsonSerializer.Serialize(plan), Encoding.UTF8);
        var start = new ProcessStartInfo(Path.Combine(helper, "ConBlox.exe")) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = helper };
        start.ArgumentList.Add("--apply-update"); start.ArgumentList.Add(path);
        using var process = Process.Start(start); if (process == null) throw new IOException("Could not start the update installer.");
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation); timeout.CancelAfter(TimeSpan.FromSeconds(15));
            while (!File.Exists(Path.Combine(task, "ready.json")))
            {
                if (process.HasExited) throw new IOException("The update installer could not start. The installed version was not changed.");
                await Task.Delay(100, timeout.Token);
            }
            return process.Id;
        }
        catch { File.WriteAllText(Path.Combine(task, "cancelled"), "1"); if (!process.HasExited) process.Kill(true); throw; }
    }
    public static async Task<int> RunHelper(string path)
    {
        string? install = null;
        try
        {
            path = Path.GetFullPath(path); NoLinks(path);
            if (!Within(UpdateRoot, path) || Path.GetFileName(path) != "update-plan.json") throw new IOException("Invalid update plan location.");
            var plan = JsonSerializer.Deserialize<UpdatePlan>(File.ReadAllText(path)) ?? throw new IOException("Invalid update plan.");
            string task = Path.GetDirectoryName(path)!, payload = Path.GetFullPath(plan.Payload);
            if (!string.Equals(payload, Path.Combine(task, "payload"), PathComparison) || plan.ParentId <= 0 || !GitHubUpdates.TryVersion(plan.Version, out var version)) throw new IOException("Invalid update plan fields.");
            install = Path.GetFullPath(plan.InstallDirectory); NoLinks(install);
            if (Path.GetPathRoot(install) == Path.TrimEndingDirectorySeparator(install) || Within(UpdateRoot, install) || !File.Exists(Path.Combine(install, "ConBlox.exe"))) throw new IOException("Invalid install directory.");
            VerifyPayload(payload, version);
            Process? parent = null;
            try { parent = Process.GetProcessById(plan.ParentId); } catch (ArgumentException) { }
            if (parent != null)
            {
                using (parent)
                {
                    if (parent.StartTime.ToUniversalTime().Ticks != plan.ParentStarted || !string.Equals(parent.MainModule?.FileName, Path.Combine(install, "ConBlox.exe"), PathComparison)) throw new IOException("The update parent does not match this installation.");
                    File.WriteAllText(Path.Combine(task, "ready.json"), "{}");
                    using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2)); await parent.WaitForExitAsync(timeout.Token);
                }
            }
            if (File.Exists(Path.Combine(task, "cancelled"))) return 1;
            ApplyFiles(install, payload, Path.Combine(task, "backup"));
            File.WriteAllText(Path.Combine(task, "result.json"), JsonSerializer.Serialize(new { success = true, version = plan.Version }));
            using var restarted = Process.Start(new ProcessStartInfo(Path.Combine(install, "ConBlox.exe"), "--updated") { UseShellExecute = false, WorkingDirectory = install });
            return 0;
        }
        catch (Exception e)
        {
            if (Within(UpdateRoot, path)) File.WriteAllText(Path.Combine(Path.GetDirectoryName(path)!, "result.json"), JsonSerializer.Serialize(new { success = false, error = e.GetType().Name }));
            MessageBox.Show("The update could not be installed. Check the previous installation and retry from Updates.", "ConBlox update", MessageBoxButton.OK, MessageBoxImage.Information);
            if (install != null && File.Exists(Path.Combine(install, "ConBlox.exe")))
                using (Process.Start(new ProcessStartInfo(Path.Combine(install, "ConBlox.exe")) { UseShellExecute = false, WorkingDirectory = install })) { }
            return 1;
        }
    }
}
