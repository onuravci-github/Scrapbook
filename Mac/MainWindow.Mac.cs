using Avalonia.Controls;
using Creaps.Updates;

namespace Scrapbook;

/// <summary>The Mac's own parts of the main window: menu bar icon, app menu, start at login, installing an update.</summary>
public sealed partial class MainWindow
{
    TrayIcon tray;

    static NativeMenuItem Entry(string key, Action act) { var i = new NativeMenuItem(Loc.T(key)); i.Click += (_, _) => act(); return i; }

    void BuildTray()
    {
        void Show(Action then = null) { ShowFromTray(); then?.Invoke(); }
        var menu = new NativeMenu
        {
            Entry("tray.open", () => Show()),
            Entry("tray.today", () => Show(() => OpenDay(DateTime.Today))),
            Entry("tray.reminders", () => Show(() => SetSideView("remind"))),
            new NativeMenuItemSeparator(),
            Entry("tray.quit", Quit)
        };
        if (HubInstalled) { menu.Items.Insert(4, Entry("creaps.openHub", OpenHub)); menu.Items.Insert(5, new NativeMenuItemSeparator()); }
        tray = new TrayIcon { Icon = MacApp.Icon("menubar.png"), ToolTipText = Loc.T("app.name"), Menu = menu };
        MacOSProperties.SetIsTemplateIcon(tray, true);
        if (!OperatingSystem.IsMacOS()) tray.Clicked += (_, _) => ShowFromTray();
        TrayIcon.SetIcons(Application.Current, new TrayIcons { tray });
    }

    /// <summary>Creaps Hub for the Mac, if it is on this Mac (its row in Settings and in the menu bar menu shows only then).</summary>
    static bool HubInstalled => OperatingSystem.IsMacOS() && new[] { "/Applications", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Applications") }.Any(d => Directory.Exists(Path.Combine(d, "Creaps Hub.app")));

    void OpenHub()
    {
        try { System.Diagnostics.Process.Start("/usr/bin/open", new[] { "-b", "Creaps.Hub" })?.Dispose(); }
        catch (Exception e) { Store.Log("hub: " + e.Message); Toast(Loc.T("creaps.hubOpenFailed")); }
    }

    void HideTray() => tray.IsVisible = false;

    /// <summary>"Start at login": only for a copy in an Applications folder, never in tests.</summary>
    public void ApplyAutoStart()
    {
        if (TestMode.Active || AppPaths.IsTest || !LoginItem.Installed) return;
        LoginItem.Set(Cfg.AutoStart, byUser: startSeen);
        startSeen = true;   // the first call comes from the start, later ones from the switch in Settings
    }
    bool startSeen;

    async void InstallUpdate(UpdateInfo info)
    {
        Toast(Loc.F("mac.update.loading", info.Version));
        try { await MacUpdate.Install(info); }   // quits and reopens the app when the new version is ready
        catch (UnauthorizedAccessException e) { Store.Log("update: " + e.Message); Toast(Loc.T("mac.update.norights"), Loc.T("mac.update.page"), () => BoardView.OpenUrl(MacUpdate.Page)); }
        catch (Exception e) { Store.Log("update: " + e.Message); Toast(Loc.T("update.failed"), Loc.T("mac.update.page"), () => BoardView.OpenUrl(MacUpdate.Page)); }
    }

    /// <summary>The last update did not arrive: say so once and don't offer that version by itself again.</summary>
    void TellFailedUpdate()
    {
        if (MacUpdate.FailedVersion() is not string v) return;
        Cfg.SkippedVersion = v; Cfg.Save();
        Dispatcher.BeginInvoke(() => Toast(Loc.F("mac.update.didnt", v), Loc.T("mac.update.page"), () => BoardView.OpenUrl(MacUpdate.Page)), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
    }
}
