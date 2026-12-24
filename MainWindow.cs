using System.Windows.Controls.Primitives;
using System.Windows.Shapes;

namespace Scrapbook;

/// <summary>Main window: cover (sidebar) + top bar + canvas + preview panel.</summary>
public sealed partial class MainWindow : Window, IBoardHost
{
    public Notebook Book { get; private set; }
    public History Hist { get; } = new();
    public readonly Settings Cfg;
    public readonly BoardView Board = new();
    public Page Cur => Board.Page;
    public bool WheelZooms => Cfg.WheelZoom;

    readonly Grid root = new();
    readonly ColumnDefinition sideCol, previewCol;
    Border side, previewBox;
    Grid main;
    System.Windows.Threading.DispatcherTimer saveTimer;

    public MainWindow(Settings cfg)
    {
        Cfg = cfg;
        Title = Loc.T("app.name");
        FontFamily = U.Ui;
        FontSize = 13;
        UseLayoutRounding = true;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
        this.SetResourceReference(BackgroundProperty, "C.Win");
        this.SetResourceReference(ForegroundProperty, "C.Ink");
        // window/taskbar icon: WPF uses the exe icon (app.ico, <ApplicationIcon>) when Icon is not set
        MinWidth = 760; MinHeight = 480;
        Width = Cfg.W; Height = Cfg.H;
        if (!double.IsNaN(Cfg.X)) { Left = Cfg.X; Top = Cfg.Y; WindowStartupLocation = WindowStartupLocation.Manual; }
        else WindowStartupLocation = WindowStartupLocation.CenterScreen;
        if (Cfg.Max) WindowState = WindowState.Maximized;
#if MAC
        SetUpWindow();
#endif

        sideCol = new ColumnDefinition { Width = new GridLength(Cfg.SideHidden ? 0 : Cfg.SideW) };
        previewCol = new ColumnDefinition { Width = new GridLength(0) };
        root.ColumnDefinitions.Add(sideCol);
        root.ColumnDefinitions.Add(new ColumnDefinition());
        root.ColumnDefinitions.Add(previewCol);
        Content = root;

        BuildSide();
        BuildMain();
        BuildOverlays();

        Board.Host = this;
        Board.SelectionChanged += () => UpdateTop();
        Board.UpdateUndo += () => { undoBtn.IsEnabled = Board.CanUndo; redoBtn.IsEnabled = Board.CanRedo; };
        Board.SetMap(Cfg.ShowMap);
        BackdropView.Motion = Cfg.Motion;

        saveTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
        saveTimer.Tick += (s, e) => { saveTimer.Stop(); SaveNow(false); };

        this.PreviewKeyDown += OnWinKey;
        this.PreviewKeyUp += (s, e) => { if (e.Key == Key.Space) Board.SetSpace(false); };
        StateChanged += (s, e) => { if (WindowState == WindowState.Minimized) EnterBackground(); Board.RefreshMotion(); };
        Activated += (s, e) => Board.RefreshMotion();
        Deactivated += (s, e) => Board.RefreshMotion();
        Closing += OnClosing;
        SourceInitialized += (s, e) =>
        {
            Native.DarkTitle(this, Theme.Current.Dark);
#if !MAC
            System.Windows.Interop.HwndSource.FromHwnd(new System.Windows.Interop.WindowInteropHelper(this).Handle)?.AddHook(NoAltMenu);
#endif
        };
        Theme.Changed += () => { Native.DarkTitle(this, Theme.Current.Dark); Board.ApplyStyle(); Board.UpdateOverlay(); RebuildSide(); };
    }

#if !MAC
    /// <summary>
    /// Pressing and releasing Alt alone makes Windows enter the (invisible) system-menu mode: mouse input then goes to the
    /// menu loop, so a middle-button pan "freezes" until the button is released. Swallow that keyboard menu activation
    /// (SC_KEYMENU with no key); Alt+Space (window menu) and Alt+F4 keep working.
    /// </summary>
    /// <summary>Tests: how many times the window entered a menu loop.</summary>
    public static int MenuLoops;

    static IntPtr NoAltMenu(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        const int WM_SYSCOMMAND = 0x0112, SC_KEYMENU = 0xF100;
#if LOCAL_TESTS
        if (msg == 0x0211) MenuLoops++;   // WM_ENTERMENULOOP (tests count it)
        if (Environment.GetEnvironmentVariable("SCRAPBOOK_TEST_NO_ALT_FIX") == "1") return IntPtr.Zero;   // tests: reproduce the old behaviour
#endif
        if (msg == WM_SYSCOMMAND && ((int)wParam & 0xFFF0) == SC_KEYMENU && lParam == IntPtr.Zero) handled = true;
        return IntPtr.Zero;
    }
#endif

    public void Open(Notebook nb)
    {
        Book = nb;
        var p = nb.FindPage(nb.LastPage) ?? nb.AllPages.First();
        Navigate(p);
        InitBackground();
        InitUpdates();
        InitBackups();
    }

    // =============================================================== saving
    public void Changed()
    {
        saveTimer.Stop(); saveTimer.Start();
        sideDirty = true;
        Dispatcher.BeginInvoke(() => { if (sideDirty) { sideDirty = false; RefreshSideCounts(); } }, System.Windows.Threading.DispatcherPriority.Background);
        UpdateTop();
    }
    bool sideDirty;
    Task lastWrite = Task.CompletedTask;

    public void SaveNow(bool sync)
    {
        if (Book == null) return;
        Book.LastPage = Cur?.Id;
        string json;
        try { json = Store.Serialize(Book); }
        catch (Exception e) { Store.Log("serialize: " + e); return; }
        var prev = lastWrite;
        lastWrite = Task.Run(async () =>
        {
            await prev;
            try { Store.WriteJson(json); }
            catch (Exception e) { Store.Log("write: " + e.Message); _ = Dispatcher.BeginInvoke(() => Toast(Loc.F("msg.saveFailed", e.Message))); }
        });
        if (sync) lastWrite.Wait(5000);
    }

    void OnClosing(object sender, System.ComponentModel.CancelEventArgs e)
    {
        if (HideInsteadOfClose()) { e.Cancel = true; return; }
        if (BackupBeforeQuit()) { e.Cancel = true; return; }   // "back up when closing": finish it, then quit
        DisposeTray();
        DisposeWeb();
        Board.EndEdit();
        foreach (var v in Board.Cards.OfType<AudioCard>().Where(a => a.Recording).ToList()) v.StopRecording();
        Player.Stop();
        saveTimer.Stop();
        CleanupDiary(null);
        SaveNow(true);
        Cfg.Max = WindowState == WindowState.Maximized;
        if (WindowState == WindowState.Normal) { Cfg.X = Left; Cfg.Y = Top; Cfg.W = Width; Cfg.H = Height; }
        Cfg.ShowMap = BoardView.ShowMap;
        Cfg.Save();
        Application.Current.Shutdown();
    }

    // =============================================================== navigation
    public void Navigate(Page p, string focusItem = null, string[] terms = null)
    {
        if (p == null) return;
        if (Cur != p)
        {
            var old = Cur;
            Board.EndEdit();
            Board.Load(p);
            CleanupDiary(old);
            Book.LastPage = p.Id;
        }
        UpdateTop();
        RebuildSide();
        if (focusItem != null) Dispatcher.BeginInvoke(() => Board.FocusItem(focusItem, true, terms), System.Windows.Threading.DispatcherPriority.Loaded);
        Keyboard.Focus(Board);
    }

    /// <summary>Empty diary pages (other than today's) are removed automatically.</summary>
    void CleanupDiary(Page leaving)
    {
        if (Book == null) return;
        foreach (var s in Book.Sections.Where(s => s.Diary))
            s.Pages.RemoveAll(p => p != Cur && p.Day.HasValue && p.Day.Value.Date != DateTime.Today && p.Items.Count == 0 && p.Mood == null && s.Pages.Count > 1 && (leaving == null || p == leaving));
    }

    public void MoveToPage(IEnumerable<Item> items, Page target)
    {
        var list = items.ToList();
        double maxY = target.Items.Count == 0 ? 0 : target.Items.Max(i => i.Y + i.H) + 40;
        double minY = list.Min(i => i.Y), minX = list.Min(i => i.X);
        int z = target.Items.Count == 0 ? 0 : target.Items.Max(i => i.Z);
        foreach (var it in list) { it.X = it.X - minX; it.Y = maxY + (it.Y - minY); it.Z = ++z; target.Items.Add(it); }
        Hist.Forget(target);
        target.Modified = DateTime.Now;
        Changed();
        Toast(Loc.F("msg.movedToPage", list.Count, target.Title), Loc.T("common.go"), () => Navigate(target, list[0].Id));
    }

    public Section DiarySection()
    {
        var s = Book.Sections.FirstOrDefault(x => x.Diary);
        if (s == null)
        {
            s = new Section { Name = Loc.T("section.diary"), Icon = "calendar", Color = "orange", Diary = true };
            Book.Sections.Insert(0, s);
        }
        return s;
    }

    public void OpenDay(DateTime d)
    {
        var s = DiarySection();
        var p = Book.DiaryFor(s, d);
        s.Collapsed = false;
        Changed();
        Navigate(p);
    }

    public Page NewPage(Section s, string title = null)
    {
        var p = new Page { Title = title ?? Loc.T("page.new") };
        if (s.Diary) p = Book.DiaryFor(s, DateTime.Today);
        else s.Pages.Add(p);
        s.Collapsed = false;
        Changed();
        Navigate(p);
        return p;
    }

    // =============================================================== keyboard
    void OnWinKey(object sender, KeyEventArgs e)
    {
        bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
#if MAC
        if (MacKey(key, ctrl, e)) { e.Handled = true; return; }
#endif
        if (lightbox.Visibility == Visibility.Visible) { LightboxKey(e); return; }
        if (ctrl && key == Key.F) { e.Handled = true; search.Focus(); search.SelectAll(); return; }
        if (ctrl && key == Key.OemBackslash || ctrl && key == Key.Oem5) { e.Handled = true; ToggleSide(); return; }
        if (ctrl && key == Key.T && (Keyboard.Modifiers & ModifierKeys.Shift) != 0) { e.Handled = true; OpenDay(DateTime.Today); return; }
        if (ctrl && key == Key.N && (Keyboard.Modifiers & ModifierKeys.Shift) != 0) { e.Handled = true; NewPage(Book.SectionOf(Cur) ?? Book.Sections[0]); return; }
#if MAC   // Mac keyboards: no page keys, F1 is the screen brightness
        if (ctrl && key == Key.Oem2) { e.Handled = true; ShowHelp(); return; }
        if (ctrl && (Keyboard.Modifiers & ModifierKeys.Alt) != 0 && (key is Key.Up or Key.Down)) { e.Handled = true; StepPage(key == Key.Down ? 1 : -1); return; }
#endif
        if (key == Key.F1) { e.Handled = true; ShowHelp(); return; }
        if (ctrl && key == Key.PageDown || ctrl && key == Key.PageUp) { e.Handled = true; StepPage(key == Key.PageDown ? 1 : -1); return; }
        // canvas shortcuts: only when focus is not in a text box
        if (Keyboard.FocusedElement is TextBoxBase || Board.Editing != null) return;
        if (Keyboard.FocusedElement is DependencyObject fd && IsInside(fd, side)) return;
        if (key == Key.Space && !e.IsRepeat) { Board.SetSpace(true); e.Handled = true; return; }
        if (!e.Handled && Keyboard.FocusedElement != Board) Board.HandleKey(e);
    }

    static bool IsInside(DependencyObject d, DependencyObject parent)
    {
        for (; d != null; d = U.Up(d)) if (d == parent) return true;
        return false;
    }

    void StepPage(int dir)
    {
        var all = Book.AllPages.ToList();
        int i = all.IndexOf(Cur);
        if (i < 0) return;
        int j = Math.Clamp(i + dir, 0, all.Count - 1);
        if (j != i) Navigate(all[j]);
    }

    void ToggleSide()
    {
        Cfg.SideHidden = !Cfg.SideHidden;
        sideCol.Width = new GridLength(Cfg.SideHidden ? 0 : Cfg.SideW);
        sideToggle.Visibility = Cfg.SideHidden ? Visibility.Visible : Visibility.Collapsed;
    }

    // =============================================================== main area + top bar
    Border top;
    StackPanel topLeft, topRight;
    TextBox pageTitle;
    Button undoBtn, redoBtn, sideToggle;

    void BuildMain()
    {
        main = new Grid();
        main.RowDefinitions.Add(new RowDefinition { Height = new GridLength(54) });
        main.RowDefinitions.Add(new RowDefinition());
        Grid.SetColumn(main, 1);
        root.Children.Add(main);

        top = new Border { Padding = new Thickness(10, 0, 10, 0), BorderThickness = new Thickness(0, 0, 0, 1) };
        top.SetResourceReference(Border.BackgroundProperty, "C.Top");
        top.SetResourceReference(Border.BorderBrushProperty, "C.Line");
        var dp = new DockPanel();
        topRight = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(topRight, Dock.Right);
        dp.Children.Add(topRight);
        topLeft = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        dp.Children.Add(topLeft);
        top.Child = dp;
        main.Children.Add(top);

#if MAC
        topRight.Spacing = 2;
#endif
        sideToggle = U.IconBtn("sidebar", Loc.T("top.showSidebar"), ToggleSide);
        sideToggle.Visibility = Cfg.SideHidden ? Visibility.Visible : Visibility.Collapsed;

        pageTitle = new TextBox { Style = U.S("Bare"), FontSize = 17, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.NoWrap, MinWidth = 60, MaxWidth = 520, VerticalAlignment = VerticalAlignment.Center, Cursor = Cursors.IBeam };
        pageTitle.SetResourceReference(TextBox.ForegroundProperty, "C.Ink");
        pageTitle.SetResourceReference(TextBox.CaretBrushProperty, "C.Ink");
        pageTitle.KeyDown += (s, e) => { if (e.Key is Key.Enter or Key.Escape) { if (e.Key == Key.Escape) pageTitle.Text = Cur.Title; Keyboard.Focus(Board); e.Handled = true; } };
        pageTitle.LostKeyboardFocus += (s, e) =>
        {
            var t = pageTitle.Text.Trim();
            if (Cur != null && t.Length > 0 && t != Cur.Title) { Cur.Title = t; Changed(); RebuildSide(); }
            else pageTitle.Text = Cur?.Title;
        };

        undoBtn = U.IconBtn("undo", Loc.T("top.undo"), () => { Board.Undo(); UpdateTop(); });
        redoBtn = U.IconBtn("redo", Loc.T("top.redo"), () => { Board.Redo(); UpdateTop(); });
        var paperBtn = U.IconBtn("palette", Loc.T("top.look"), () => { });
        paperBtn.Click += (s, e) => PaperPopup(paperBtn);
        topRight.Children.Add(BuildDrivePill());   // Google Drive status, left of the Look button
        topRight.Children.Add(paperBtn);
        topRight.Children.Add(U.Sep());
        topRight.Children.Add(undoBtn);
        topRight.Children.Add(redoBtn);
        topRight.Children.Add(U.Sep());
        var exp = U.IconBtn("export", Loc.T("top.export"), ExportPage);
        topRight.Children.Add(exp);
        topRight.Children.Add(U.IconBtn("panel", Loc.T("top.previewPanel"), () => { if (previewCol.Width.Value > 0) ClosePreview(); else if (lastPreview != null) Preview(lastPreview); else Toast(Loc.T("top.previewHint")); }));
        topRight.Children.Add(U.IconBtn("help", Loc.T("top.help"), ShowHelp));

        Grid.SetRow(Board, 1);
        main.Children.Add(Board);
        // spiral: where the cover meets the page, overlapping the cover
        Grid.SetRow(Board.Spiral, 1);
        Panel.SetZIndex(Board.Spiral, 5);
        main.Children.Add(Board.Spiral);
    }

    public void UpdateTop()
    {
        if (Cur == null || topLeft == null) return;
        undoBtn.IsEnabled = Board.CanUndo;
        redoBtn.IsEnabled = Board.CanRedo;
        if (topFor == Cur && topDay == Cur.Day && topMood == Cur.Mood && topIcon == Cur.Icon) { if (!pageTitle.IsKeyboardFocused) pageTitle.Text = Cur.Title; return; }
        topFor = Cur; topDay = Cur.Day; topMood = Cur.Mood; topIcon = Cur.Icon;
        topLeft.Children.Clear();
        topLeft.Children.Add(sideToggle);
        var sec = Book.SectionOf(Cur);
        if (sec != null)
        {
            var dot = new Border { Width = 10, Height = 10, CornerRadius = new CornerRadius(5), Background = Pal.Accent(sec.Color), Margin = new Thickness(6, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
            topLeft.Children.Add(dot);
            topLeft.Children.Add(U.T(sec.Name, 14, "Sub"));
            topLeft.Children.Add(new ContentControl { Content = Icons.Get("chevright", 14), Margin = new Thickness(6, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center, Focusable = false, Foreground = U.R("Sub") });
        }
        if (Cur.Day is DateTime d)
        {
            topLeft.Children.Add(U.IconBtn("chevleft", Loc.T("top.prevDay"), () => OpenDay(d.AddDays(-1)), 16));
            var t = U.T(Notebook.DateText(d), 17, "Ink", FontWeights.SemiBold);
            topLeft.Children.Add(t);
            topLeft.Children.Add(U.T("  " + Notebook.DayName(d), 14, "Sub"));
            topLeft.Children.Add(U.IconBtn("chevright", Loc.T("top.nextDay"), () => OpenDay(d.AddDays(1)), 16));
            var cal = U.IconBtn("calendar", Loc.T("top.calendar"), () => { });
            cal.Click += (s, e) => CalendarPopup(cal);
            topLeft.Children.Add(cal);
            var moodBtn = new Button { Style = U.S("IconBtn"), Width = 36, Height = 36, ToolTip = Loc.T("top.mood"), Focusable = false, Content = Moods.Face(Cur.Mood, 24), Margin = new Thickness(4, 0, 0, 0) };
            moodBtn.Click += (s, e) => MoodPopup(moodBtn);
            topLeft.Children.Add(moodBtn);
        }
        else
        {
            pageTitle.Text = Cur.Title;
            if (Cur.Icon != null) { var g = Glyph.Make(Cur.Icon, 18); g.Margin = new Thickness(0, 0, 8, 0); topLeft.Children.Add(g); }
            topLeft.Children.Add(pageTitle);
        }
    }
    Page topFor; DateTime? topDay; string topMood, topIcon;

    void ExportPage()
    {
        var dlg = new Microsoft.Win32.SaveFileDialog { Filter = Loc.T("export.filter") + "|*.png", FileName = San(Cur.Title) + ".png" };
        if (dlg.ShowDialog(this) != true) return;
        try { Board.ExportPng(dlg.FileName); Toast(Loc.T("export.done"), Loc.T("common.show"), () => Native.ShowInFolder(dlg.FileName)); }
        catch (Exception e) { Store.Log("export: " + e); Toast(Loc.F("msg.saveFailed", e.Message)); }
    }

    static string San(string s) { foreach (var c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_'); return s.Length == 0 ? Loc.T("export.defaultName") : s; }
}
