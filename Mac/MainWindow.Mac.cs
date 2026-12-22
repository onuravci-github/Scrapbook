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

    /// <summary>
    /// The app's own "About" card. The system's About window asks macOS for the app's icon, and where its icon service hangs, the whole app
    /// hangs with it (seen on a real Mac in Bridge and Painter); this one needs nothing from outside.
    /// </summary>
    public void ShowAbout()
    {
        if (System.Windows.Window.Shown.Any(x => Equals(x.Tag, "about"))) return;
        var w = UI.Dlg.Make(this, 340, out var sp); w.Tag = "about";
        void Add(Avalonia.Controls.Control c, double top) { c.HorizontalAlignment = HorizontalAlignment.Center; c.Margin = new Thickness(0, top, 0, 0); sp.Children.Add(c); }
        Avalonia.Controls.TextBlock Line(string text, double size, string color, FontWeight? weight = null) { var t = U.T(text, size, color, weight); t.TextWrapping = TextWrapping.Wrap; t.TextTrimming = TextTrimming.None; t.TextAlignment = TextAlignment.Center; return t; }
        Add(new Image { Source = U.AppLogo(144), Width = 72, Height = 72 }, 0);
        var name = Line(Loc.T("app.name"), 28, "Ink", FontWeights.Bold); name.FontFamily = U.Hand; Add(name, 8);
        Add(Line(Loc.F("mac.about.version", AppVersion), 13, "Sub"), 2);
        Add(Line(Loc.T("mac.about.what"), 13, "Ink"), 10);
        var link = Line("github.com/onuravci-github/Scrapbook", 13, "Accent"); link.TextDecorations = TextDecorations.Underline; link.Cursor = U.PointingHand;
        link.PointerPressed += (_, e) => { e.Handled = true; BoardView.OpenUrl("https://" + link.Text); };
        Add(link, 10);
        Add(Line("© 2026 Onur AVCI", 12, "Sub"), 12);
        Add(Line(Loc.T("mac.about.uses"), 12, "Sub"), 2);
        var ok = U.TextBtn(Loc.T("common.close"), null, w.Close, true); ok.MinWidth = 96; Add(ok, 16);
        w.KeyDown += (_, e) => { if (e.Key == Key.Enter) w.Close(); };
        w.ShowDialog();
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
#if LOCAL_TESTS
        MenuPresses++;
#endif
        var to = Keyboard.FocusedElement as Avalonia.Input.InputElement ?? Board;
        // the web page gets its own keys from macOS; chosen in the menu, they must not land on the cards beside it
        if (to is NativeWebView page && page.TryGetCommandManager() is { } web)
        {
            bool shift = (mods & Shift) != 0;
            Action act = k switch { Key.C => web.Copy, Key.X => web.Cut, Key.V => web.Paste, Key.A => web.SelectAll, Key.Z when shift => web.Redo, Key.Z => web.Undo, _ => null };
            if (act != null) { act(); return; }
        }
        fromMenu = true;
        try { to.RaiseEvent(new Avalonia.Input.KeyEventArgs { RoutedEvent = Avalonia.Input.InputElement.KeyDownEvent, Source = to, Key = k, KeyModifiers = mods }); }
        finally { fromMenu = false; Keyboard.Release(k); }
    }
    bool fromMenu;
#if LOCAL_TESTS
    internal int MenuPresses;
    internal Avalonia.Controls.TextBox SearchField => search;
    internal Avalonia.Controls.TextBox TitleField => pageTitle;
#endif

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
