using System.Windows.Documents;
using System.Windows.Controls.Primitives;
using System.Windows.Shapes;

namespace Scrapbook;

public sealed partial class MainWindow
{
    TextBox search;
    StackPanel tree, quick;
    ScrollViewer treeScroll;
    string view;          // null = sections; "star", "recent", "remind", "trash", "search"
    TextBlock starCount, trashCount;

    void BuildSide()
    {
        side = new Border { ClipToBounds = true };
        side.SetResourceReference(Border.BackgroundProperty, "C.CoverGrad");
        var g = new Grid();
        // stitching (cover edge)
        var stitch = new Rectangle { RadiusX = 12, RadiusY = 12, StrokeThickness = 1.4, StrokeDashArray = { 3.2, 2.6 }, Margin = new Thickness(7), IsHitTestVisible = false };
        stitch.SetResourceReference(Shape.StrokeProperty, "C.Stitch");
        g.Children.Add(stitch);
        // leather texture: very faint noise
        g.Children.Add(new Rectangle { Fill = CoverGrain(), IsHitTestVisible = false });

        var dp = new DockPanel { Margin = new Thickness(16, 16, 14, 12) };
        // header
        var head = new DockPanel { Margin = new Thickness(2, 0, 0, 12) };
        var logo = new Image { Source = U.AppLogo(68), Width = 34, Height = 34, Margin = new Thickness(0, 0, 10, 0) };
        RenderOptions.SetBitmapScalingMode(logo, BitmapScalingMode.HighQuality);
        DockPanel.SetDock(logo, Dock.Left);
        head.Children.Add(logo);
        var hide = U.IconBtn("sidebar", Loc.T("side.hide"), ToggleSide, 17, "CoverBtn");
        DockPanel.SetDock(hide, Dock.Right);
        head.Children.Add(hide);
        var title = new TextBlock { Text = Loc.T("app.name"), FontFamily = U.Hand, FontSize = 30, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center };
        title.SetResourceReference(TextBlock.ForegroundProperty, "C.CoverInk");
        head.Children.Add(title);
        DockPanel.SetDock(head, Dock.Top);
        dp.Children.Add(head);

        // search
        search = new TextBox { Style = U.S("Field"), Padding = new Thickness(30, 7, 8, 7), FontSize = U.Sz(13, 14) };
        var sg = new Grid { Margin = new Thickness(0, 0, 0, 10) };
        sg.Children.Add(search);
        var si = new ContentControl { Content = Icons.Get("search", 15), Margin = new Thickness(10, 0, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false, Focusable = false };
        si.SetResourceReference(ForegroundProperty, "C.Sub");
        sg.Children.Add(si);
        var ph = new TextBlock { Text = Loc.T("side.search"), Margin = new Thickness(31, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false, FontSize = U.Sz(13, 14) };
        ph.SetResourceReference(TextBlock.ForegroundProperty, "C.Sub");
        sg.Children.Add(ph);
        search.TextChanged += (s, e) =>
        {
            ph.Visibility = search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            view = search.Text.Trim().Length > 0 ? "search" : view == "search" ? null : view;
            RebuildSide();
        };
        search.KeyDown += (s, e) =>
        {
            if (e.Key == Key.Escape) { search.Text = ""; Keyboard.Focus(Board); e.Handled = true; }
            if (e.Key == Key.Enter && lastResults.Count > 0) { var r = lastResults[0]; Navigate(r.page, r.item?.Id, Txt.Terms(search.Text)); e.Handled = true; }
        };
        DockPanel.SetDock(sg, Dock.Top);
        dp.Children.Add(sg);

        // quick links
        quick = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
        DockPanel.SetDock(quick, Dock.Top);
        dp.Children.Add(quick);

        // bottom buttons
        var foot = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
        var settings = U.IconBtn("gear", Loc.T("settings.title"), () => { }, 18, "CoverBtn");
        settings.Click += (s, e) => SettingsPopup(settings);
#if MAC
        settingsBtn = settings;
#endif
        DockPanel.SetDock(settings, Dock.Right);
        foot.Children.Add(settings);
        var addSec = new Button { Style = U.S("RowBtn"), Content = RowContent("plus", Loc.T("section.new"), null) };
        addSec.Click += (s, e) => AddSection();
        foot.Children.Add(addSec);
        DockPanel.SetDock(foot, Dock.Bottom);
        dp.Children.Add(foot);

        tree = new StackPanel();
        treeScroll = new ScrollViewer { Content = tree, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
        dp.Children.Add(treeScroll);
        g.Children.Add(dp);
        side.Child = g;
        root.Children.Add(side);

        var split = new GridSplitter { Width = 5, HorizontalAlignment = HorizontalAlignment.Right, Background = Brushes.Transparent, Cursor = Cursors.SizeWE };
        split.DragCompleted += (s, e) => { Cfg.SideW = Math.Clamp(sideCol.ActualWidth, 200, 480); sideCol.Width = new GridLength(Cfg.SideW); };
        root.Children.Add(split);
    }

    static Brush coverGrain;
    static Brush CoverGrain()
    {
        if (coverGrain != null) return coverGrain;
        int n = 200;
        var px = new int[n * n];
        var r = new Random(3);
        for (int i = 0; i < px.Length; i++)
        {
            double f = Art.Fbm(i % n * 0.08, i / n * 0.08, 3) * 0.6 + r.NextDouble() * 0.4;
            int a = (int)(Math.Abs(f - 0.5) * 34);
            int v = f > 0.5 ? 255 : 0;
            px[i] = (a << 24) | (v << 16) | (v << 8) | v;
        }
        return coverGrain = Grad.Tile(U.Pixels(px, n, n));
    }

    static DockPanel RowContent(string icon, string text, UIElement right, Brush iconBrush = null)
    {
        var dp = new DockPanel();
        if (right != null) { DockPanel.SetDock(right, Dock.Right); dp.Children.Add(right); }
        if (icon != null)
        {
            var ic = Icons.Get(icon, 17, 1.9, iconBrush);
            ((FrameworkElement)ic).Margin = new Thickness(0, 0, 10, 0);
            DockPanel.SetDock(ic, Dock.Left);
            dp.Children.Add(ic);
        }
        dp.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
        return dp;
    }

    static TextBlock Count(string s)
    {
        var t = new TextBlock { Text = s, FontSize = U.Sz(11.5, 12), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 2, 0) };
        t.SetResourceReference(TextBlock.ForegroundProperty, "C.CoverSub");
        return t;
    }

    void RefreshSideCounts()
    {
        if (Book == null || starCount == null) return;
        starCount.Text = Book.AllItems().Count(x => x.item.Star) is int n && n > 0 ? n.ToString() : "";
        trashCount.Text = Book.Trash.Count > 0 ? Book.Trash.Count.ToString() : "";
        if (view is "star" or "recent" or "trash" or "remind") RebuildSide();
    }

    // =============================================================== rebuild
    public void RebuildSide()
    {
        if (Book == null || tree == null) return;
        // quick links
        quick.Children.Clear();
        Button Q(string icon, string text, string v, UIElement right, Action act = null, string iconColor = null)
        {
            var b = new Button { Style = U.S("RowBtn"), Content = RowContent(icon, text, right, iconColor == null ? null : Pal.Br(iconColor)) };
            if (view == v && v != null) b.SetResourceReference(BackgroundProperty, "C.SideSel");
            b.Click += (s, e) => { if (act != null) act(); else { view = view == v ? null : v; search.Text = ""; RebuildSide(); } };
            quick.Children.Add(b);
            return b;
        }
        Q("today", Loc.T("day.today"), null, Count(Loc.F("side.todayDate", DateTime.Today.Day, Loc.ShortMonth(DateTime.Today.Month))), () => { view = null; OpenDay(DateTime.Today); }, "#F0A04B");
        starCount = Count("");
        Q("star", Loc.T("side.starred"), "star", starCount, null, "#F5B82E");
        int remN = Reminders.Upcoming(Book).Count();
        Q("alarm", Loc.T("side.reminders"), "remind", remN > 0 ? Count(remN.ToString()) : null, null, "#E8823A");
        Q("clock", Loc.T("side.recent"), "recent", null);
        trashCount = Count("");
        Q("trash", Loc.T("side.trash"), "trash", trashCount);
        starCount.Text = Book.AllItems().Count(x => x.item.Star) is int n && n > 0 ? n.ToString() : "";
        trashCount.Text = Book.Trash.Count > 0 ? Book.Trash.Count.ToString() : "";

        tree.Children.Clear();
        if (view != null) { BuildResults(); return; }

        var lbl = new TextBlock { Text = Loc.T("side.sectionsHeader"), FontSize = U.Sz(11, 12), FontWeight = FontWeights.Bold, Margin = new Thickness(8, 8, 0, 6), Opacity = U.Sz(0.8, 1) };
        lbl.SetResourceReference(TextBlock.ForegroundProperty, "C.CoverSub");
        tree.Children.Add(lbl);
        foreach (var s in Book.Sections) tree.Children.Add(SectionRow(s));
    }

    // =============================================================== rows
    /// <summary>Clickable icon at the start of a row: clicking it opens the emoji/icon picker.</summary>
    Button IconButton(string icon, Brush brush, Action<string> set, string[] icons, double size = 16)
    {
        var b = new Button { Style = U.S("CoverBtn"), Width = U.Sz(26, 28), Height = U.Sz(26, 28), Focusable = false, ToolTip = Loc.T("side.changeIcon"), Content = Glyph.Make(icon, size, brush), Margin = new Thickness(-4, -2, 5, -2) };
        b.Click += (o, e) => { e.Handled = true; Glyph.Pick(b, icon, v => { set(v); Changed(); RebuildSide(); UpdateTopForce(); }, icons); };
        return b;
    }

    FrameworkElement SectionRow(Section s)
    {
        var sp = new StackPanel { Margin = new Thickness(0, 0, 0, 2) };
        var acc = Pal.Accent(s.Color);
        var strip = new Border { Width = 5, CornerRadius = new CornerRadius(3), Background = acc, Margin = new Thickness(0, 1, 7, 1) };
        DockPanel.SetDock(strip, Dock.Left);
        var chev = new ContentControl { Content = Icons.Get(s.Collapsed ? "chevright" : "chevdown", 13), Focusable = false, Margin = new Thickness(4, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        chev.SetResourceReference(ForegroundProperty, "C.CoverSub");
        var add = U.IconBtn("plus", s.Diary ? Loc.T("side.todayPage") : Loc.T("page.new"), () => { if (s.Diary) OpenDay(DateTime.Today); else NewPage(s); }, 14, "CoverBtn");
        add.Width = add.Height = U.Sz(24, 28);
        add.Opacity = 0;
        var right = new StackPanel { Orientation = Orientation.Horizontal, Children = { add, Count(s.Pages.Count.ToString()), chev } };
        var dp = new DockPanel();
        DockPanel.SetDock(right, Dock.Right);
        dp.Children.Add(right);
        dp.Children.Add(strip);
        var ib = IconButton(s.Icon ?? "book", acc, v => s.Icon = v ?? "book", Icons.SectionIcons.Concat(Glyph.PageIcons).Distinct().ToArray());
        DockPanel.SetDock(ib, Dock.Left);
        dp.Children.Add(ib);
        dp.Children.Add(new TextBlock { Text = s.Name, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
        var b = new Button { Style = U.S("RowBtn"), Content = dp, Padding = new Thickness(6, 5, 6, 5), FontWeight = FontWeights.SemiBold, AllowDrop = true };
        b.MouseEnter += (o, e) => add.Opacity = 1;
        b.MouseLeave += (o, e) => add.Opacity = 0;
        b.Click += (o, e) => { s.Collapsed = !s.Collapsed; Changed(); RebuildSide(); };
        b.ContextMenu = SectionMenu(s);
        b.MouseDoubleClick += (o, e) => { e.Handled = true; Rename(b, s.Name, n => { s.Name = n; }); };
        var row = DropZone(b, out var lineTop, out var lineBot);
        // drag: reorder the section
        DragSource(b, () => new DataObject("Scrapbook.Section", s.Id), () => (s.Name, s.Icon ?? "book", acc));
        b.DragOver += (o, e) =>
        {
            e.Handled = true;
            if (e.Data.GetDataPresent("Scrapbook.Page") && !s.Diary) { e.Effects = DragDropEffects.Move; b.SetResourceReference(BackgroundProperty, "C.SideSel"); lineTop.Visibility = lineBot.Visibility = Visibility.Collapsed; return; }
            if (e.Data.GetData("Scrapbook.Section") is string sid && sid != s.Id)
            {
                e.Effects = DragDropEffects.Move;
                bool above = e.GetPosition(b).Y < b.ActualHeight / 2;
                lineTop.Visibility = above ? Visibility.Visible : Visibility.Collapsed;
                lineBot.Visibility = above ? Visibility.Collapsed : Visibility.Visible;
                return;
            }
            e.Effects = DragDropEffects.None;
        };
        b.DragLeave += (o, e) => { b.ClearValue(BackgroundProperty); lineTop.Visibility = lineBot.Visibility = Visibility.Collapsed; };
        b.Drop += (o, e) =>
        {
            e.Handled = true;
            b.ClearValue(BackgroundProperty); lineTop.Visibility = lineBot.Visibility = Visibility.Collapsed;
            if (e.Data.GetData("Scrapbook.Page") is string pid) { MovePage(pid, s, -1); return; }
            if (e.Data.GetData("Scrapbook.Section") is string sid && sid != s.Id)
            {
                var moving = Book.Sections.FirstOrDefault(x => x.Id == sid);
                if (moving == null) return;
                bool above = e.GetPosition(b).Y < b.ActualHeight / 2;
                Book.Sections.Remove(moving);
                int idx = Book.Sections.IndexOf(s) + (above ? 0 : 1);
                Book.Sections.Insert(Math.Clamp(idx, 0, Book.Sections.Count), moving);
                Changed(); RebuildSide();
            }
        };
        sp.Children.Add(row);
        if (!s.Collapsed)
        {
            var pages = s.Diary ? s.Pages.OrderByDescending(p => p.Day ?? DateTime.MinValue).ToList() : s.Pages;
            int shown = 0;
            foreach (var p in pages)
            {
                if (s.Diary && shown >= 14 && p != Cur) continue;
                sp.Children.Add(PageRow(s, p));
                shown++;
            }
            if (s.Diary && pages.Count > 14)
            {
                var more = new Button { Style = U.S("RowBtn"), Padding = new Thickness(26, 4, 6, 4), Content = new TextBlock { Text = Loc.F("side.moreDays", pages.Count - 14), FontSize = 12, Opacity = 0.75 } };
                more.Click += (o, e) => CalendarPopup(more);
                sp.Children.Add(more);
            }
        }
        return sp;
    }

    FrameworkElement PageRow(Section s, Page p)
    {
        UIElement lead;
        if (p.Day is DateTime d && p.Icon == null)
        {
            var box = new StackPanel { Width = 30, Margin = new Thickness(0, 0, 9, 0) };
            var n = new TextBlock { Text = d.Day.ToString(), FontSize = 15, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center, FontFamily = U.Hand };
            n.SetResourceReference(TextBlock.ForegroundProperty, "C.CoverInk");
            var w = new TextBlock { Text = Loc.ShortDay(d.DayOfWeek), FontSize = U.Sz(9.5, 11), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, -3, 0, 0) };
            w.SetResourceReference(TextBlock.ForegroundProperty, "C.CoverSub");
            box.Children.Add(n); box.Children.Add(w);
            lead = box;
        }
        else lead = IconButton(p.Icon ?? "page", null, v => p.Icon = v, Glyph.PageIcons, 15);
        var dp = new DockPanel();
        DockPanel.SetDock(lead, Dock.Left);
        dp.Children.Add(lead);
        if (p.Mood != null) { var f = Moods.Face(p.Mood, 18); DockPanel.SetDock(f, Dock.Right); dp.Children.Add(f); }
        int cnt = p.Items.Count;
        if (cnt > 0) { var c = Count(cnt.ToString()); DockPanel.SetDock(c, Dock.Right); dp.Children.Add(c); }
        var title = p.Day is DateTime dd ? (dd.Date == DateTime.Today ? Loc.T("day.today") : dd.Date == DateTime.Today.AddDays(-1) ? Loc.T("day.yesterday") : Loc.F("cal.monthYear", Notebook.MonthName(dd.Month), dd.Year)) : p.Title;
        dp.Children.Add(new TextBlock { Text = title, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
        var b = new Button { Style = U.S("RowBtn"), Content = dp, Padding = new Thickness(20, p.Day != null ? 3 : 4, 8, p.Day != null ? 3 : 4), Tag = p };
        #if MAC   // the way around the notebook is never grey; the open page has the bar behind it
        b.SetResourceReference(ForegroundProperty, "C.CoverInk");
#else
        b.SetResourceReference(ForegroundProperty, p == Cur ? "C.CoverInk" : "C.CoverSub");
#endif
        if (p == Cur) { b.SetResourceReference(BackgroundProperty, "C.SideSel"); b.FontWeight = FontWeights.SemiBold; }
        b.Click += (o, e) => { view = null; Navigate(p); };
        b.MouseDoubleClick += (o, e) => { e.Handled = true; if (p.Day == null) Rename(b, p.Title, t => { p.Title = t; UpdateTopForce(); }); };
        b.ContextMenu = PageMenu(s, p, b);
        var row = DropZone(b, out var lineTop, out var lineBot);
        if (p.Day == null) DragSource(b, () => new DataObject("Scrapbook.Page", p.Id), () => (title, p.Icon ?? "page", (Brush)null));
        b.AllowDrop = true;
        b.DragOver += (o, e) =>
        {
            e.Handled = true;
            if (!(e.Data.GetData("Scrapbook.Page") is string pid && pid != p.Id) || s.Diary) { e.Effects = DragDropEffects.None; return; }
            e.Effects = DragDropEffects.Move;
            bool above = e.GetPosition(b).Y < b.ActualHeight / 2;
            lineTop.Visibility = above ? Visibility.Visible : Visibility.Collapsed;
            lineBot.Visibility = above ? Visibility.Collapsed : Visibility.Visible;
        };
        b.DragLeave += (o, e) => lineTop.Visibility = lineBot.Visibility = Visibility.Collapsed;
        b.Drop += (o, e) =>
        {
            e.Handled = true;
            lineTop.Visibility = lineBot.Visibility = Visibility.Collapsed;
            if (e.Data.GetData("Scrapbook.Page") is not string pid || pid == p.Id || s.Diary) return;
            bool above = e.GetPosition(b).Y < b.ActualHeight / 2;
            var moving = Book.FindPage(pid);
            int idx = s.Pages.IndexOf(p) + (above ? 0 : 1);
            if (moving != null && s.Pages.Contains(moving) && s.Pages.IndexOf(moving) < idx) idx--;
            MovePage(pid, s, idx);
        };
        return row;
    }

    /// <summary>Wraps a row in a container that can show a drop line above/below it.</summary>
    static Grid DropZone(Button b, out Border top, out Border bottom)
    {
        var g = new Grid();
        g.Children.Add(b);
        top = new Border { Height = 3, CornerRadius = new CornerRadius(2), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(6, -2, 6, 0), Visibility = Visibility.Collapsed, IsHitTestVisible = false };
        bottom = new Border { Height = 3, CornerRadius = new CornerRadius(2), VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(6, 0, 6, -2), Visibility = Visibility.Collapsed, IsHitTestVisible = false };
        top.SetResourceReference(Border.BackgroundProperty, "C.Accent");
        bottom.SetResourceReference(Border.BackgroundProperty, "C.Accent");
        g.Children.Add(top); g.Children.Add(bottom);
        return g;
    }

    // ---- semi-transparent copy of the row next to the cursor while dragging
    Popup dragGhost;
#if !MAC
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
    struct POINT { public int X, Y; }
#endif

    void DragSource(Button b, Func<DataObject> data, Func<(string text, string icon, Brush brush)> look)
    {
        Point down = default; bool pressed = false;
        b.PreviewMouseLeftButtonDown += (o, e) => { down = e.GetPosition(b); pressed = true; };
        b.PreviewMouseLeftButtonUp += (o, e) => pressed = false;
        b.PreviewMouseMove += (o, e) =>
        {
            if (!pressed || e.LeftButton != MouseButtonState.Pressed || (e.GetPosition(b) - down).Length < 8) return;
            pressed = false;
            var (text, icon, brush) = look();
            var content = new StackPanel { Orientation = Orientation.Horizontal, Children = { Glyph.Make(icon, 16, brush), new TextBlock { Text = text, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeights.SemiBold } } };
            var box = new Border { Padding = new Thickness(12, 7, 14, 8), CornerRadius = new CornerRadius(9), Child = content, Opacity = 0.9, BorderThickness = new Thickness(1), Effect = CardView.ShadowSoft, Margin = new Thickness(6) };
            box.SetResourceReference(Border.BackgroundProperty, "C.SideSel");
            box.SetResourceReference(Border.BorderBrushProperty, "C.Accent");
            box.SetResourceReference(TextElement.ForegroundProperty, "C.CoverInk");
            TextElement.SetFontFamily(box, U.Ui);
#if MAC
            dragGhost = new Popup { PlacementTarget = this, Placement = PlacementMode.Relative, Child = box, IsHitTestVisible = false };
#else
            dragGhost = new Popup { AllowsTransparency = true, Placement = PlacementMode.AbsolutePoint, Child = box, IsHitTestVisible = false };
#endif
            MoveGhost();
            dragGhost.IsOpen = true;
#if MAC
            try { DragDrop.DoDragDrop(b, data(), MoveGhost); }
            finally { dragGhost.IsOpen = false; dragGhost = null; }
        };
#else
            b.GiveFeedback += Feedback;
            try { DragDrop.DoDragDrop(b, data(), DragDropEffects.Move); }
            finally { b.GiveFeedback -= Feedback; dragGhost.IsOpen = false; dragGhost = null; }
        };
        void Feedback(object o, GiveFeedbackEventArgs e) => MoveGhost();
#endif
    }

    void MoveGhost()
    {
#if MAC
        if (dragGhost == null) return;
        var pt = Mouse.GetPosition(this);
#else
        if (dragGhost == null || !GetCursorPos(out var p)) return;
        var src = PresentationSource.FromVisual(this);
        var m = src?.CompositionTarget?.TransformFromDevice ?? Matrix.Identity;
        var pt = m.Transform(new Point(p.X, p.Y));
#endif
        dragGhost.HorizontalOffset = pt.X + 14;
        dragGhost.VerticalOffset = pt.Y + 8;
    }

    void UpdateTopForce() { topFor = null; UpdateTop(); }

    void MovePage(string pid, Section to, int index)
    {
        var p = Book.FindPage(pid);
        var from = p == null ? null : Book.SectionOf(p);
        if (p == null || from == null || to.Diary || p.Day != null) return;
        from.Pages.Remove(p);
        if (from.Pages.Count == 0) from.Pages.Add(new Page());
        if (index < 0 || index > to.Pages.Count) to.Pages.Add(p); else to.Pages.Insert(index, p);
        to.Collapsed = false;
        Changed(); RebuildSide(); UpdateTopForce();
    }

    /// <summary>Turns the row into an in-place rename box.</summary>
    void Rename(Button row, string current, Action<string> set)
    {
        var tb = new TextBox { Style = U.S("Field"), Text = current, Padding = new Thickness(6, 4, 6, 4), FontSize = 13 };
        var parent = (Panel)row.Parent;
        int i = parent.Children.IndexOf(row);
        parent.Children.RemoveAt(i);
        parent.Children.Insert(i, tb);
        bool done = false;
        void Finish(bool ok)
        {
            if (done) return; done = true;
            var t = tb.Text.Trim();
            if (ok && t.Length > 0 && t != current) { set(t); Changed(); }
            RebuildSide();
        }
        tb.KeyDown += (s, e) => { if (e.Key == Key.Enter) Finish(true); if (e.Key == Key.Escape) Finish(false); };
        tb.LostKeyboardFocus += (s, e) => Finish(true);
        tb.Loaded += (s, e) => { tb.Focus(); tb.SelectAll(); };
    }

    ContextMenu SectionMenu(Section s)
    {
        var cm = new ContextMenu();
        MenuItem M(ItemsControl into, string t, string icon, Action a) { var mi = new MenuItem { Header = t, Icon = icon == null ? null : Icons.Get(icon, 16) }; mi.Click += (o, e) => a(); into.Items.Add(mi); return mi; }
        cm.Opened += (o, e) =>
        {
            cm.Items.Clear();
            M(cm, s.Diary ? Loc.T("side.todayPage") : Loc.T("page.new"), "plus", () => { if (s.Diary) OpenDay(DateTime.Today); else NewPage(s); });
            M(cm, Loc.T("menu.rename"), "pen", () =>
            {
                var row = FindRow(s);
                if (row != null) Rename(row, s.Name, n => s.Name = n);
            });
            var col = new MenuItem { Header = Loc.T("menu.color"), Icon = Icons.Get("palette", 16) };
            foreach (var sw in Pal.All.Where(x => x.Id is not ("paper" or "kraft" or "dark")))
            {
                var id = sw.Id;
                var mi = new MenuItem { Header = sw.Name, Icon = new Border { Width = 14, Height = 14, CornerRadius = new CornerRadius(7), Background = Pal.Br(sw.Accent) } };
                mi.Click += (a, b) => { s.Color = id; Changed(); RebuildSide(); UpdateTopForce(); };
                col.Items.Add(mi);
            }
            cm.Items.Add(col);
            var ic = new MenuItem { Header = Loc.T("menu.icon"), Icon = Icons.Get(s.Icon, 16) };
            var wp = new WrapPanel { Width = 220 };
            foreach (var name in Icons.SectionIcons)
            {
                var n = name;
                var bb = U.IconBtn(n, null, () => { s.Icon = n; cm.IsOpen = false; Changed(); RebuildSide(); }, 17);
                wp.Children.Add(bb);
            }
            ic.Items.Add(new MenuItem { Header = wp, StaysOpenOnClick = true });
            cm.Items.Add(ic);
            int idx = Book.Sections.IndexOf(s);
            if (idx > 0) M(cm, Loc.T("menu.moveUp"), "chevleft", () => { Book.Sections.RemoveAt(idx); Book.Sections.Insert(idx - 1, s); Changed(); RebuildSide(); });
            if (idx < Book.Sections.Count - 1) M(cm, Loc.T("menu.moveDown"), "chevright", () => { Book.Sections.RemoveAt(idx); Book.Sections.Insert(idx + 1, s); Changed(); RebuildSide(); });
            cm.Items.Add(new Separator());
            M(cm, Loc.T("menu.deleteSection"), "trash", () => DeleteSection(s));
        };
        cm.Items.Add(new MenuItem());
        return cm;
    }

    Button FindRow(Section s)
    {
        foreach (StackPanel sp in tree.Children.OfType<StackPanel>())
            if (sp.Children.Count > 0 && sp.Children[0] is Grid { Children: [Button b, ..] } && b.ContextMenu != null && Book.Sections.IndexOf(s) == tree.Children.OfType<StackPanel>().ToList().IndexOf(sp)) return b;
        return null;
    }

    ContextMenu PageMenu(Section s, Page p, Button row)
    {
        var cm = new ContextMenu();
        MenuItem M(ItemsControl into, string t, string icon, Action a) { var mi = new MenuItem { Header = t, Icon = icon == null ? null : Icons.Get(icon, 16) }; mi.Click += (o, e) => a(); into.Items.Add(mi); return mi; }
        cm.Opened += (o, e) =>
        {
            cm.Items.Clear();
            if (p.Day == null) M(cm, Loc.T("menu.rename"), "pen", () => Rename(row, p.Title, t => { p.Title = t; UpdateTopForce(); }));
            M(cm, Loc.T("menu.duplicate"), "copy", () =>
            {
                var c = System.Text.Json.JsonSerializer.Deserialize<Page>(System.Text.Json.JsonSerializer.Serialize(p, Json.Opt), Json.Opt);
                c.Id = Ids.New(); c.Title = Loc.F("menu.copyName", p.Title); c.Day = null; c.Created = c.Modified = DateTime.Now;
                foreach (var it in c.Items) it.Id = Ids.New();
                var target = s.Diary ? Book.Sections.First(x => !x.Diary) : s;
                target.Pages.Insert(target == s ? s.Pages.IndexOf(p) + 1 : target.Pages.Count, c);
                Changed(); Navigate(c);
            });
            if (p.Day == null)
            {
                var mv = new MenuItem { Header = Loc.T("menu.moveToSection"), Icon = Icons.Get("book", 16) };
                foreach (var t in Book.Sections.Where(x => x != s && !x.Diary)) { var tt = t; M(mv, t.Name, null, () => MovePage(p.Id, tt, -1)); }
                if (mv.Items.Count > 0) cm.Items.Add(mv);
                int idx = s.Pages.IndexOf(p);
                if (idx > 0) M(cm, Loc.T("menu.moveUp"), "chevleft", () => { s.Pages.RemoveAt(idx); s.Pages.Insert(idx - 1, p); Changed(); RebuildSide(); });
                if (idx < s.Pages.Count - 1) M(cm, Loc.T("menu.moveDown"), "chevright", () => { s.Pages.RemoveAt(idx); s.Pages.Insert(idx + 1, p); Changed(); RebuildSide(); });
            }
            cm.Items.Add(new Separator());
            M(cm, Loc.T("menu.deletePage"), "trash", () => DeletePage(s, p));
        };
        cm.Items.Add(new MenuItem());
        return cm;
    }

    void AddSection()
    {
        var used = Book.Sections.Select(x => x.Color).ToHashSet();
        var col = Pal.All.Select(x => x.Id).Where(x => x is not ("paper" or "kraft" or "dark" or "gray")).FirstOrDefault(x => !used.Contains(x)) ?? "blue";
        var s = new Section { Name = Loc.T("section.new"), Color = col, Icon = "book" };
        s.Pages.Add(new Page { Title = Loc.T("side.firstPage") });
        Book.Sections.Add(s);
        Changed();
        Navigate(s.Pages[0]);
        Dispatcher.BeginInvoke(() => { var row = FindRow(s); if (row != null) Rename(row, s.Name, n => s.Name = n); }, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    void DeletePage(Section s, Page p)
    {
        int n = p.Items.Count;
        if (n > 0 && !Confirm(Loc.F("confirm.deletePageTitle", p.Title), Loc.F("confirm.deletePageBody", n), "mac.do.delete")) return;
        foreach (var it in p.Items) Book.Trash.Insert(0, new TrashEntry { Item = it, PageId = null, PageTitle = p.Title });
        int idx = s.Pages.IndexOf(p);
        s.Pages.Remove(p);
        Hist.Forget(p);
        if (s.Pages.Count == 0) s.Pages.Add(s.Diary ? Notebook.DiaryPage(DateTime.Today) : new Page { Title = Loc.T("page.new") });
        if (Cur == p) { Board.Load(s.Pages[Math.Clamp(idx, 0, s.Pages.Count - 1)]); }
        Changed(); RebuildSide(); UpdateTopForce();
    }

    void DeleteSection(Section s)
    {
        int n = s.Pages.Sum(p => p.Items.Count);
        if (!Confirm(Loc.F("confirm.deleteSectionTitle", s.Name), n > 0 ? Loc.F("confirm.deleteSectionBody", s.Pages.Count, n) : Loc.T("confirm.deleteSectionEmpty"), "mac.do.delete")) return;
        foreach (var p in s.Pages) foreach (var it in p.Items) Book.Trash.Insert(0, new TrashEntry { Item = it, PageTitle = s.Name + " › " + p.Title });
        Book.Sections.Remove(s);
        if (Book.Sections.Count == 0) Book.Sections.Add(new Section { Name = Loc.T("section.general"), Pages = { new Page() } });
        if (Book.SectionOf(Cur) == null) Board.Load(Book.Sections[0].Pages[0]);
        Changed(); RebuildSide(); UpdateTopForce();
    }

    // =============================================================== result lists
    readonly List<(Page page, Item item)> lastResults = new();

    void BuildResults()
    {
        lastResults.Clear();
        var head = new DockPanel { Margin = new Thickness(6, 6, 0, 8) };
        var close = U.IconBtn("close", Loc.T("side.backToSections"), () => { view = null; search.Text = ""; RebuildSide(); }, 15, "CoverBtn");
        DockPanel.SetDock(close, Dock.Right);
        head.Children.Add(close);
        string title = view switch { "remind" => Loc.T("side.reminders"), "star" => Loc.T("side.starred"), "recent" => Loc.T("side.recent"), "trash" => Loc.T("side.trash"), _ => Loc.T("side.searchTitle") };
        var tt = new TextBlock { Text = title, FontSize = 15, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center };
        tt.SetResourceReference(TextBlock.ForegroundProperty, "C.CoverInk");
        head.Children.Add(tt);
        tree.Children.Add(head);

        if (view == "trash") { BuildTrash(); return; }
        IEnumerable<(Page page, Item item)> res;
        if (view == "remind")
            res = Reminders.Upcoming(Book);
        else if (view == "star")
            res = Book.AllItems().Where(x => x.item.Star).OrderByDescending(x => x.item.Rating).ThenByDescending(x => x.item.Modified);
        else if (view == "recent")
            res = Book.AllItems().OrderByDescending(x => x.item.Modified).Take(60);
        else
        {
            var terms = Txt.Terms(search.Text);
            // page titles
            foreach (var p in Book.AllPages.Where(p => Txt.Matches(Txt.Fold(p.Title + " " + Book.SectionOf(p)?.Name), terms)).Take(8))
            {
                lastResults.Add((p, null));
                tree.Children.Add(ResultRow(p, null, terms));
            }
            res = Book.AllItems().Select(x => (x, f: Txt.Fold(x.item.SearchText())))
                .Where(x => Txt.Matches(x.f, terms))
                .OrderByDescending(x => terms.Length > 0 && Txt.Fold(x.x.item.Title ?? x.x.item.Text ?? "").StartsWith(terms[0]) ? 1 : 0)
                .ThenByDescending(x => x.x.item.Star).ThenByDescending(x => x.x.item.Modified)
                .Select(x => x.x).Take(150);
        }
        var termsH = view == "search" ? Txt.Terms(search.Text) : Array.Empty<string>();
        int count = 0;
        foreach (var r in res) { lastResults.Add(r); tree.Children.Add(ResultRow(r.page, r.item, termsH)); count++; }
        if (count == 0 && lastResults.Count == 0)
        {
            var e = new TextBlock { Text = view == "star" ? Loc.T("side.noStarred") : view == "remind" ? Loc.T("side.noReminders") : Loc.T("side.noResults"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(8, 10, 8, 0), Opacity = 0.75 };
            e.SetResourceReference(TextBlock.ForegroundProperty, "C.CoverSub");
            tree.Children.Add(e);
        }
    }

    static string KindIcon(Item it) => it.IsText ? "write" : it.Kind switch
    {
        Kind.Note => "sticky", Kind.List => "list", Kind.Image => "image", Kind.Audio => "mic", Kind.Link => "link", Kind.File => "file",
        Kind.Video => "video", Kind.Heading => "heading", Kind.Frame => "frame", Kind.Ink => "pen", Kind.Shape => "shapes", Kind.Sticker => "sticker", _ => "note"
    };

    FrameworkElement ResultRow(Page p, Item it, string[] terms)
    {
        var sp = new StackPanel();
        var top = new DockPanel();
        var icon = Icons.Get(it == null ? "page" : KindIcon(it), 15, 1.9, it == null ? null : Pal.Accent(it.Color is "paper" or "dark" or "gray" ? "blue" : it.Color));
        ((FrameworkElement)icon).Margin = new Thickness(0, 1, 8, 0);
        ((FrameworkElement)icon).VerticalAlignment = VerticalAlignment.Top;
        DockPanel.SetDock(icon, Dock.Left);
        top.Children.Add(icon);
        if (it != null && (it.Star || it.Rating > 0))
        {
            var st = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(4, 2, 0, 0) };
            if (it.Star) st.Children.Add(Icons.Get("star", 12, 1.2, Pal.Br("#F5B82E"), fill: true));
            for (int i = 0; i < it.Rating; i++) st.Children.Add(Icons.Get("star", 9, 1.2, Pal.Br("#F5B82E"), fill: true));
            DockPanel.SetDock(st, Dock.Right);
            top.Children.Add(st);
        }
        string text = it == null ? p.Title : it.Summary();
        if (string.IsNullOrWhiteSpace(text)) text = it?.KindName ?? "";
        if (terms.Length > 0 && it != null) text = Txt.Snippet(it.SearchText(), terms, 110);
        var tb = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, MaxHeight = U.Sz(38, 40), TextTrimming = TextTrimming.CharacterEllipsis, FontSize = U.Sz(12.5, 13) };
        tb.SetResourceReference(TextBlock.ForegroundProperty, "C.CoverInk");
        top.Children.Add(tb);
        sp.Children.Add(top);
        var sec = Book.SectionOf(p);
        var metaText = (sec?.Name ?? "") + " › " + p.Title + (it != null ? " · " + Txt.Ago(it.Modified) : "");
        if (view == "remind" && it?.Remind is DateTime rw) metaText = "⏰ " + Reminders.When(rw, DateTime.Now) + (it.Repeat != null ? " · " + Loc.Lower(Reminders.RepeatName(it.Repeat)) : "") + " · " + p.Title;
        var meta = new TextBlock { Text = metaText, FontSize = U.Sz(11, 12), Margin = new Thickness(23, 2, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
        meta.SetResourceReference(TextBlock.ForegroundProperty, "C.CoverSub");
        sp.Children.Add(meta);
        var b = new Button { Style = U.S("RowBtn"), Content = sp, Padding = new Thickness(8, 7, 8, 7) };
        b.Click += (o, e) => Navigate(p, it?.Id, terms);
        return b;
    }

    void BuildTrash()
    {
        if (Book.Trash.Count == 0)
        {
            var e = new TextBlock { Text = Loc.T("trash.isEmpty"), Margin = new Thickness(8, 10, 8, 0), Opacity = 0.75 };
            e.SetResourceReference(TextBlock.ForegroundProperty, "C.CoverSub");
            tree.Children.Add(e);
            return;
        }
        var empty = new Button { Style = U.S("RowBtn"), Content = RowContent("trash", Loc.T("trash.emptyBtn"), null), Margin = new Thickness(0, 0, 0, 6) };
        empty.Click += (s, e) =>
        {
            if (!Confirm(Loc.T("confirm.emptyTrashTitle"), Loc.F("confirm.emptyTrashBody", Book.Trash.Count), "mac.do.emptyTrash", final: true)) return;
            Book.Trash.Clear();
            SaveNow(true);
            int n = Store.CleanupMedia(Book);
            Changed(); RebuildSide();
            Toast(n > 0 ? Loc.F("trash.emptiedMedia", n) : Loc.T("trash.emptied"));
        };
        tree.Children.Add(empty);
        foreach (var t in Book.Trash.Take(200).ToList())
        {
            var dp = new DockPanel();
            var rest = U.IconBtn("restore", Loc.T("trash.restore"), () => Restore(t), 15, "CoverBtn");
            rest.Width = rest.Height = 28;
            DockPanel.SetDock(rest, Dock.Right);
            dp.Children.Add(rest);
            var ic = Icons.Get(KindIcon(t.Item), 15);
            ((FrameworkElement)ic).Margin = new Thickness(0, 0, 8, 0);
            DockPanel.SetDock(ic, Dock.Left);
            dp.Children.Add(ic);
            var sp = new StackPanel();
            var s = t.Item.Summary();
            var a = new TextBlock { Text = string.IsNullOrWhiteSpace(s) ? t.Item.KindName : s, TextTrimming = TextTrimming.CharacterEllipsis, FontSize = U.Sz(12.5, 13) };
            a.SetResourceReference(TextBlock.ForegroundProperty, "C.CoverInk");
            var m = new TextBlock { Text = (t.PageTitle ?? "") + " · " + Txt.Ago(t.When), FontSize = U.Sz(11, 12), TextTrimming = TextTrimming.CharacterEllipsis };
            m.SetResourceReference(TextBlock.ForegroundProperty, "C.CoverSub");
            sp.Children.Add(a); sp.Children.Add(m);
            dp.Children.Add(sp);
            var row = new Border { Padding = new Thickness(8, 6, 4, 6), Child = dp };
            tree.Children.Add(row);
        }
    }

    void Restore(TrashEntry t)
    {
        var p = Book.FindPage(t.PageId) ?? Cur;
        Book.Trash.Remove(t);
        var it = t.Item;
        if (p.Items.Any(i => i.Id == it.Id)) it.Id = Ids.New();
        it.Z = p.Items.Count == 0 ? 0 : p.Items.Max(i => i.Z) + 1;
        if (p == Cur) { Board.AddItem(it); }
        else { p.Items.Add(it); Hist.Forget(p); }
        Changed(); RebuildSide();
        Toast(Loc.T("trash.restored"), Loc.T("common.go"), () => Navigate(p, it.Id));
    }
}
