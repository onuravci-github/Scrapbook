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

    // ---------------------------------------------------------------- window and menus at the top of the screen

    void SetUpWindow()
    {
        if (double.IsNaN(Cfg.X)) { Width = Math.Min(Cfg.W, 1280); Height = Math.Min(Cfg.H, 800); }   // first start
        if (!TestMode.Active) Opened += (_, _) => FitToScreen();
        BuildMenus();
    }

    /// <summary>Never larger than the part of the screen that menu bar and Dock leave free.</summary>
    void FitToScreen()
    {
        if (WindowState != WindowState.Normal || Screens.ScreenFromWindow(this) is not { } s) return;
        double k = DesktopScaling, w = s.WorkingArea.Width / k, h = s.WorkingArea.Height / k;
        if (w < 200 || h < 200 || Width <= w && Height <= h) return;
        MinWidth = Math.Min(MinWidth, w); MinHeight = Math.Min(MinHeight, h);
        Width = Math.Min(Width, w); Height = Math.Min(Height, h);
        Position = new Avalonia.PixelPoint(s.WorkingArea.X + (int)((s.WorkingArea.Width - Width * k) / 2), s.WorkingArea.Y + (int)((s.WorkingArea.Height - Height * k) / 2));
    }

    const Avalonia.Input.KeyModifiers Shift = Avalonia.Input.KeyModifiers.Shift, Option = Avalonia.Input.KeyModifiers.Alt;

    /// <summary>
    /// An item with a key does what the key does: it goes to whatever has the keyboard (a text field, a note, the page), so ⌘C from the
    /// menu and ⌘C from the keyboard can never differ.
    /// </summary>
    void BuildMenus()
    {
        var cmd = MacApp.Command;
        NativeMenuItem Item(string key, Action act, Key k = Key.None, Avalonia.Input.KeyModifiers mods = 0)
        {
            var i = new NativeMenuItem(Loc.T(key));
            if (k != Key.None) i.Gesture = new(k, cmd | mods);
            i.Click += (_, _) => { if (act != null) act(); else PressFromMenu(k, cmd | mods); };
            return i;
        }
        NativeMenuItem Menu(string key, params NativeMenuItemBase[] items) { var m = new NativeMenu(); foreach (var i in items) m.Add(i); return new NativeMenuItem(Loc.T(key)) { Menu = m }; }
        NativeMenuItemSeparator Line() => new();
        NativeMenu.SetMenu(this, new NativeMenu
        {
            Menu("mac.menu.file", Item("mac.menu.newPage", null, Key.N, Shift), Item("mac.menu.newSection", AddSection), Line(), Item("mac.menu.savePicture", ExportPage), Line(), Item("mac.menu.close", null, Key.W)),
            Menu("mac.menu.edit", Item("mac.menu.undo", null, Key.Z), Item("mac.menu.redo", null, Key.Z, Shift), Line(), Item("mac.cut", null, Key.X), Item("ctx.copy", null, Key.C), Item("ctx.paste", null, Key.V), Item("mac.menu.selectAll", null, Key.A),
                Line(), Item("mac.menu.duplicate", null, Key.D), Line(), Item("mac.menu.find", null, Key.F)),
            Menu("mac.menu.view", Item("mac.menu.today", null, Key.T, Shift), Item("mac.menu.prevPage", null, Key.Up, Option), Item("mac.menu.nextPage", null, Key.Down, Option), Line(),
                Item("mac.menu.sidebar", null, Key.Oem5), Line(), Item("mac.menu.home", null, Key.D0), Item("mac.menu.actual", null, Key.D1), Item("mac.menu.fit", null, Key.D9), Item("mac.menu.zoomIn", null, Key.OemPlus), Item("mac.menu.zoomOut", null, Key.OemMinus)),
            Menu("mac.menu.window", Item("mac.menu.minimize", null, Key.M), Item("mac.menu.zoom", () => { if (WindowState != WindowState.FullScreen) WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized; })),
            Menu("mac.menu.help", Item("mac.menu.shortcuts", null, Key.Oem2)),
        });
    }

    (Key key, long at, bool menu) lastKey;

    /// <summary>macOS gives a key either to the menu or to the window. Should it ever give it to both, the second one within a moment is dropped.</summary>
    bool Twice(Key k, bool menu)
    {
        long now = Environment.TickCount64;
        bool twice = lastKey.key == k && lastKey.menu != menu && now - lastKey.at < 150;
        lastKey = (k, now, menu);
        return twice;
    }

    internal void PressFromMenu(Key k, Avalonia.Input.KeyModifiers mods)
    {
        if (Twice(k, menu: true)) return;
        var to = Keyboard.FocusedElement as Avalonia.Input.InputElement ?? Board;
        fromMenu = true;
        try { to.RaiseEvent(new Avalonia.Input.KeyEventArgs { RoutedEvent = Avalonia.Input.InputElement.KeyDownEvent, Source = to, Key = k, KeyModifiers = mods }); }
        finally { fromMenu = false; Keyboard.Release(k); }
    }
    bool fromMenu;

    /// <summary>The keys every Mac window has: ⌘W, ⌘M, ⌘comma, and Esc for what lies on top. True when the key is done with.</summary>
    bool MacKey(Key key, bool command, KeyEventArgs e)
    {
        if (key == Key.Escape && !command) return Popup.CloseTop();
        if (!command) return false;
        if (!fromMenu && Twice(key, menu: false)) return true;
        if (Keyboard.Modifiers != ModifierKeys.Control) return false;
        switch (key)
        {
            case Key.W: Close(); return true;
            case Key.M: WindowState = WindowState.Minimized; return true;
            case Key.OemComma: if (!Popup.CloseTop()) OpenSettingsPublic(); return true;
        }
        return false;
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
