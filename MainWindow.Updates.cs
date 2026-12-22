using Creaps.Updates;

namespace Scrapbook;

/// <summary>
/// In-app updates (Creaps Installer): automatic daily check, "Check for updates" in Settings and the update notification.
/// Only for an installed copy (CreapsSetup.exe next to the exe); dev builds (App\) have no update UI.
/// Downloading, verifying and installing is done by CreapsSetup.exe (on a Mac by Mac\Platform\MacUpdate.cs).
/// </summary>
public sealed partial class MainWindow
{
#if !MAC
    InstalledApp updApp;
#endif
    bool updBusy;
    System.Windows.Threading.DispatcherTimer updTimer;

    public static string AppVersion
    {
        get
        {
            var v = typeof(MainWindow).Assembly.GetName().Version;
            return v == null ? "0.0.0" : $"{v.Major}.{v.Minor}.{v.Build}";
        }
    }

    /// <summary>True for an installed copy; the update button and setting are shown only then.</summary>
#if MAC
    public bool UpdatesAvailable => MacUpdate.CanUpdate;
#else
    public bool UpdatesAvailable => updApp != null;
#endif

    void InitUpdates()
    {
#if LOCAL_TESTS
        // tests: point the check at a local fake GitHub server
        var api = Environment.GetEnvironmentVariable("CREAPS_GITHUB_API");
        if (!string.IsNullOrEmpty(api)) { UpdateCheck.ApiBase = api; UpdateCheck.DownloadBase = api; }
#endif
#if MAC
        MacUpdate.Quit = Quit;
        TellFailedUpdate();
#else
        updApp = UpdateCheck.FindInstalled(AppContext.BaseDirectory);
        if (updApp != null) Store.Log("installed " + updApp.Name + " " + updApp.Version + ", update repo " + updApp.UpdateRepo);
#endif
        if (!UpdatesAvailable || TestMode.Active) return;
        // a few seconds after start, then hourly (the app can run in the tray for days): at most one check per 24 h
        updTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(8) };
        updTimer.Tick += (s, e) =>
        {
            updTimer.Interval = TimeSpan.FromHours(1);
            if (UpdateCheck.ShouldCheckAutomatically(Cfg.LastUpdateCheckUtc, Cfg.CheckForUpdatesAutomatically)) CheckForUpdates(manual: false);
        };
        updTimer.Start();
    }

    /// <summary>Asks GitHub for the latest release on a background thread. Manual checks always answer; automatic ones stay quiet unless there is an update.</summary>
    public async void CheckForUpdates(bool manual)
    {
        if (!UpdatesAvailable || updBusy) return;
        updBusy = true;
        try
        {
#if MAC
            var info = await MacUpdate.Check();
#else
            var app = updApp;
            var info = await Task.Run(() => UpdateCheck.CheckLatest(app));
#endif
            Store.Log("update check (" + (manual ? "manual" : "auto") + "): " + info.Status + " - " + info.Message);
            Cfg.LastUpdateCheckUtc = DateTime.UtcNow;
            Cfg.Save();
            switch (info.Status)
            {
                case UpdateStatus.Available:
                    if (manual || info.Version != Cfg.SkippedVersion) ShowUpdate(info);
                    break;
                case UpdateStatus.UpToDate:
                    if (manual) Toast(Loc.F("update.upToDate", AppPaths.Name, AppVersion));
                    break;
                default:
                    if (manual) Toast(Loc.T("update.failed"));
                    break;
            }
        }
        catch (Exception e) { Store.Log("update check: " + e.Message); if (manual) Toast(Loc.T("update.failed")); }
        finally { updBusy = false; }
    }

    void ShowUpdate(UpdateInfo info)
    {
        var t = UpdateToast.Show(AppPaths.Name, info.Version, info.Notes(Loc.Lang));
        t.UpdateClicked += () =>
        {
            Store.Log("update to " + info.Version + " requested");
#if MAC
            InstallUpdate(info);
#else
            if (!UpdateCheck.LaunchUpdate(updApp, info.Version, true)) Toast(Loc.T("update.failed"));
#endif
        };
        t.SkipClicked += () => { Cfg.SkippedVersion = info.Version; Cfg.Save(); };
        LastUpdateShown = info.Version;
    }

    /// <summary>Tests: the version of the last update notification shown.</summary>
    public string LastUpdateShown { get; private set; }
}
