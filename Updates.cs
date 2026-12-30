using System.Threading;

partial class Shell
{
    readonly GitHubUpdates githubUpdates = new();
    readonly CancellationTokenSource updateCancellation = new();
    UpdateRelease? availableUpdate;
    bool checkingUpdates, installingUpdate;
    string updateMessage = "Updates have not been checked.";
    double updateProgress;
    Action? updatesChanged;
    System.Windows.Forms.ToolStripMenuItem? updatesMenu;
    void RefreshUpdateUi()
    {
        if (quitting) return;
        if (updatesMenu != null) updatesMenu.Text = availableUpdate == null ? "Updates…" : "Install ConBlox " + availableUpdate.Tag.TrimStart('v') + "…";
        updatesChanged?.Invoke();
    }
    void StartUpdates()
    {
        ApiData.Schedule("updates", TimeSpan.FromHours(6), () => !quitting && Read("updatesEnabled", true) && !checkingUpdates && !installingUpdate, () => CheckForUpdates());
    }
    async void CheckForUpdates(bool manual = false)
    {
        if (quitting || checkingUpdates || installingUpdate || testing) return;
        checkingUpdates = true; updateMessage = "Checking GitHub releases…"; RefreshUpdateUi();
        bool useLogin = Read("updatesUseGitHub", false);
        try
        {
            var data = await ApiData.Get("github:ConBlox:latest:" + useLogin, manual ? TimeSpan.Zero : TimeSpan.FromHours(6),
                async () => JsonSerializer.SerializeToElement(await githubUpdates.Latest(useLogin, updateCancellation.Token)));
            if (quitting) return;
            var release = data.ValueKind == JsonValueKind.Null ? null : data.Deserialize<UpdateRelease>();
            GitHubUpdates.TryVersion(Program.Version, out var current);
            availableUpdate = release != null && release.Version > current ? release : null;
            updateMessage = release == null ? "No compatible Windows x64 release is available." : availableUpdate == null ? "ConBlox is up to date." : "ConBlox " + release.Tag.TrimStart('v') + " is available.";
            if (availableUpdate != null && Read("updatesNotified", "") != release!.Tag)
            {
                Save("updatesNotified", release.Tag);
                Notify("Updates", "Version " + release.Tag.TrimStart('v') + " is available. Open Updates to install.", "ConBlox update");
            }
        }
        catch (UpdateUnavailableException) { ApiData.Invalidate("github:ConBlox:"); availableUpdate = null; updateMessage = "Update check skipped: repository unavailable or no access."; }
        catch (OperationCanceledException) { if (!quitting) updateMessage = "Update check timed out. Retry later."; }
        catch (Exception) { ApiData.Invalidate("github:ConBlox:"); availableUpdate = null; updateMessage = "GitHub is unavailable. The update check will be retried later."; }
        finally { checkingUpdates = false; RefreshUpdateUi(); }
    }
    async void InstallUpdate()
    {
        if (availableUpdate == null || checkingUpdates || installingUpdate || testing || quitting) return;
        var release = availableUpdate; installingUpdate = true; updateProgress = 0;
        updateMessage = "Downloading " + release.Tag + "…"; RefreshUpdateUi();
        try
        {
            string task = Path.Combine(UpdateInstaller.UpdateRoot, Guid.NewGuid().ToString("N")); Directory.CreateDirectory(task);
            string archive = Path.Combine(task, "release.zip"), payload = Path.Combine(task, "payload");
            var progress = new Progress<double>(value => { if (!quitting) { updateProgress = value; RefreshUpdateUi(); } });
            await githubUpdates.Download(release, archive, Read("updatesUseGitHub", false), progress, updateCancellation.Token);
            updateMessage = "Verifying and preparing the update…"; RefreshUpdateUi();
            await Task.Run(() => { UpdateInstaller.Unpack(archive, payload, updateCancellation.Token); UpdateInstaller.VerifyPayload(payload, release.Version); }, updateCancellation.Token);
            if (quitting) return;
            // Save before handing off; the helper waits for this process to exit.
            SaveNotes(); SaveSession();
            await UpdateInstaller.Start(payload, release.Version, updateCancellation.Token);
            ExitApp();
        }
        catch (OperationCanceledException) { updateMessage = "Update cancelled. The installed version was not changed."; }
        catch (Exception e) { updateMessage = e is IOException or UpdateUnavailableException ? e.Message : "The update could not be prepared. The installed version was not changed."; }
        finally { installingUpdate = false; RefreshUpdateUi(); }
    }
    void ShowUpdates()
    {
        if (!editing) Restore();
        ShowPopup("ConBlox updates", UpdatesView(), 500);
    }
    FrameworkElement UpdatesView()
    {
        var status = T("", 13, Dim);
        var progress = new ProgressBar { Height = 4, Maximum = 1, Margin = new(0, 7, 0, 7), Foreground = B(Mint), Visibility = Visibility.Collapsed };
        var check = Btn("Check now", () => CheckForUpdates(true));
        var install = Btn("Download & restart", InstallUpdate, true);
        var automatic = Check("Check for updates automatically", Read("updatesEnabled", true), value => Save("updatesEnabled", value));
        var login = Check("Use saved GitHub sign-in for private releases", Read("updatesUseGitHub", false), value =>
        {
            Save("updatesUseGitHub", value); availableUpdate = null; ApiData.Invalidate("github:ConBlox:");
            updateMessage = value ? "Saved GitHub sign-in enabled. Check now to verify access." : "Public releases only. Private repositories are skipped.";
            RefreshUpdateUi();
        });
        automatic.Margin = new(0, 6, 0, 6); login.Margin = new(0, 6, 0, 6);
        var body = Col(T("ConBlox " + Program.Version, 17, Ink, true), status, progress, Row(check, install, Btn("Releases ↗", () => External(GitHubUpdates.ReleasesPage))), Rule(),
            automatic, login, T("Uses an existing Git / Git Credential Manager login without opening sign-in prompts. ConBlox does not store a GitHub token. If access is missing, the check is skipped.", 12, Dim),
            T("Installation restarts ConBlox. Notes and settings stay in your data folder; the old files are kept as a backup.", 12, Dim));
        void Draw()
        {
            status.Text = updateMessage; progress.Visibility = installingUpdate ? Visibility.Visible : Visibility.Collapsed; progress.Value = updateProgress;
            check.IsEnabled = automatic.IsEnabled = login.IsEnabled = !checkingUpdates && !installingUpdate;
            install.Visibility = availableUpdate != null ? Visibility.Visible : Visibility.Collapsed; install.IsEnabled = !checkingUpdates && !installingUpdate;
        }
        body.Loaded += (_, _) => { updatesChanged -= Draw; updatesChanged += Draw; Draw(); };
        body.Unloaded += (_, _) => updatesChanged -= Draw;
        Draw(); return body;
    }
}
