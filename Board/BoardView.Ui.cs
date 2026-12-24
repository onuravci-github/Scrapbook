using System.Windows.Documents;
using System.Windows.Controls.Primitives;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace Scrapbook.Board;

public sealed partial class BoardView
{
    Border dock, bar, zoomPill, mapBox;
    Panel dockPanel, inkPanel;
    StackPanel barPanel;
    TextBlock zoomText;
    Minimap minimap;
    public static bool ShowMap = true;
    public bool MapVisible => mapBox?.Visibility == Visibility.Visible;
    ToggleButton mapToggle;

    void BuildUi()
    {
        // ---- left toolbar
        // a second column when the window is too low for one
        dockPanel = new WrapPanel { Orientation = Orientation.Vertical };
        SizeChanged += (s, e) => dockPanel.MaxHeight = Math.Max(120, ActualHeight - 28);
        // colours and widths of the pen in a column of their own: in one column the bar is taller than a laptop's window
        inkPanel = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(5, 0, 0, 0) };
        dock = Floating(new StackPanel { Orientation = Orientation.Horizontal, Children = { dockPanel, inkPanel } }, 6);
        dock.HorizontalAlignment = HorizontalAlignment.Left;
        dock.VerticalAlignment = VerticalAlignment.Center;
        ui.Children.Add(dock);

        // ---- selection bar
        barPanel = new StackPanel { Orientation = Orientation.Horizontal };
        bar = Floating(barPanel, 5);
        bar.HorizontalAlignment = HorizontalAlignment.Left;
        bar.VerticalAlignment = VerticalAlignment.Top;
        bar.Visibility = Visibility.Collapsed;
        ui.Children.Add(bar);

        // ---- zoom
        zoomText = new TextBlock { FontSize = U.Sz(12, 13), Width = U.Sz(44, 48), TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Cursor = Cursors.Hand, ToolTip = Loc.T("board.zoom100") };
        zoomText.SetResourceReference(TextBlock.ForegroundProperty, "C.Ink");
        zoomText.MouseLeftButtonDown += (s, e) => { e.Handled = true; ZoomTo(1); };
        var zp = new StackPanel { Orientation = Orientation.Horizontal };
        zp.Children.Add(U.IconBtn("zoomout", Loc.T("board.zoomOut"), () => ZoomTo(Math.Max(0.08, Z / 1.25)), U.Sz(16, 18)));
        zp.Children.Add(zoomText);
        zp.Children.Add(U.IconBtn("zoomin", Loc.T("board.zoomIn"), () => ZoomTo(Math.Min(5, Z * 1.25)), U.Sz(16, 18)));
        zp.Children.Add(U.Sep());
        zp.Children.Add(U.IconBtn("fit", Loc.T("board.fitAll"), Fit, U.Sz(16, 18)));
        zp.Children.Add(U.IconBtn("home", Loc.T("board.home"), () => Home(), U.Sz(16, 18)));
        mapToggle = U.IconToggle("map", Loc.T("board.minimap"), ShowMap, on => SetMap(on), U.Sz(16, 18));
        zp.Children.Add(mapToggle);
        zoomPill = Floating(zp, 4);
        zoomPill.HorizontalAlignment = HorizontalAlignment.Right;
        zoomPill.VerticalAlignment = VerticalAlignment.Bottom;
        zoomPill.Margin = new Thickness(0, 0, 16, 16);
        ui.Children.Add(zoomPill);

        minimap = new Minimap(this) { Width = 220, Height = 140 };
        mapBox = Floating(minimap, 4);
        mapBox.HorizontalAlignment = HorizontalAlignment.Right;
        mapBox.VerticalAlignment = VerticalAlignment.Bottom;
        mapBox.Margin = new Thickness(0, 0, 16, 64);
        mapBox.Visibility = ShowMap ? Visibility.Visible : Visibility.Collapsed;
        ui.Children.Add(mapBox);

        ViewChanged += () => zoomText.Text = Math.Round(Z * 100) + "%";
        BuildDock();
    }

    /// <summary>Text size: smaller / size box (type a number, Enter) / bigger. Follows the caret.</summary>
    FrameworkElement FontSizeStepper(NoteCard nc)
    {
        var box = new TextBox { Width = U.Sz(34, 36), Height = U.Sz(24, 28), FontSize = U.Sz(12.5, 13), TextAlignment = TextAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center, ToolTip = Loc.T("bar.textSize"), Margin = new Thickness(1, 0, 1, 0) };
        box.Style = U.S("Field");
        box.Padding = new Thickness(0);
        void Show() { var s = nc.SelectionFontSize; if (!box.IsKeyboardFocused) box.Text = double.IsNaN(s) ? "" : Math.Round(s).ToString(); }
        void Apply() { if (double.TryParse(box.Text, out var v)) nc.Format("size", v); Show(); }
        box.KeyDown += (s, e) => { if (e.Key == Key.Enter) { e.Handled = true; Apply(); } else if (e.Key == Key.Escape) { e.Handled = true; Show(); nc.Format("none"); } };
        box.LostKeyboardFocus += (s, e) => Show();
        nc.SelectionFontChanged += Show;
        Show();
        var smaller = U.IconBtn("textsmaller", Loc.T("bar.smaller"), () => { nc.Format("smaller"); Show(); }, 17);
        var bigger = U.IconBtn("textbigger", Loc.T("bar.bigger"), () => { nc.Format("bigger"); Show(); }, 17);
        return new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Children = { smaller, box, bigger } };
    }

    /// <summary>Text size of a whole card (note, list, heading): smaller / size box / larger, stored in It.FontSize.</summary>
    FrameworkElement CardSizeStepper(CardView v, double def, double min = 8, double max = 72, double step = 2)
    {
        double Cur() => v.It.FontSize > 0 ? v.It.FontSize : def;
        var box = new TextBox { Width = U.Sz(38, 40), Height = U.Sz(24, 28), FontSize = U.Sz(12.5, 13), TextAlignment = TextAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center, ToolTip = Loc.T("bar.textSize"), Margin = new Thickness(1, 0, 1, 0), Style = U.S("Field"), Padding = new Thickness(0) };
        void Show() => box.Text = Math.Round(Cur()).ToString();
        void Set(double s)
        {
            s = Math.Clamp(Math.Round(s), min, max);
            if (Math.Abs(s - Cur()) < 0.01) { Show(); return; }
            v.It.FontSize = s; v.It.Modified = DateTime.Now;
            v.Refresh(); v.UpdateLayout(); CardLayoutChanged(v); Commit();
            Show();
        }
        box.KeyDown += (s, e) => { if (e.Key == Key.Enter) { e.Handled = true; if (double.TryParse(box.Text, out var x)) Set(x); else Show(); Keyboard.Focus(this); } else if (e.Key == Key.Escape) { e.Handled = true; Show(); Keyboard.Focus(this); } };
        box.LostKeyboardFocus += (s, e) => Show();
        Show();
        var smaller = U.IconBtn("textsmaller", Loc.T("bar.smaller"), () => Set(Cur() - step), 17);
        var bigger = U.IconBtn("textbigger", Loc.T("bar.bigger"), () => Set(Cur() + step), 17);
        return new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Children = { smaller, box, bigger } };
    }

    /// <summary>Shows/hides the mini map (also used at start-up to apply the saved setting).</summary>
    public void SetMap(bool on)
    {
        ShowMap = on;
        if (mapBox == null) return;
        mapBox.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        if (mapToggle != null && mapToggle.IsChecked != on) mapToggle.IsChecked = on;
        minimap.InvalidateVisual();
    }

    static Border Floating(UIElement child, double pad)
    {
        var b = new Border
        {
            Child = child, CornerRadius = new CornerRadius(14), Padding = new Thickness(pad), BorderThickness = new Thickness(1),
            Effect = new DropShadowEffect { BlurRadius = 18, ShadowDepth = 3, Opacity = 0.28, RenderingBias = RenderingBias.Performance }
        };
        b.SetResourceReference(Border.BackgroundProperty, "C.Pop");
        b.SetResourceReference(Border.BorderBrushProperty, "C.PopLine");
        b.SetResourceReference(TextElement.ForegroundProperty, "C.Ink");
        return b;
    }

    // =============================================================== toolbar
    void BuildDock()
    {
        if (dockPanel == null) return;
        dockPanel.Children.Clear(); inkPanel.Children.Clear();
        dock.Margin = new Thickness(Look.Spiral(Page) ? 34 : 14, 0, 0, 0);
        ToggleButton T(string icon, string tip, Tool t)
        {
            var b = U.IconToggle(icon, tip, Tool == t, on => SetTool(on ? t : Tool.Select), 19);
            b.Width = b.Height = 38;
            return b;
        }
        Button A(string icon, string tip, Kind k)
        {
            var b = U.IconBtn(icon, tip, () => { HideGhost(); ctxWorld = null; AddAtCenter(k); }, 19);
            b.Width = b.Height = 38;
            // on hover, a preview shows where the card will be added
            b.MouseEnter += (s, e) => { if (Page != null) ShowGhost(k, PlannedItem(k)); };
            b.MouseLeave += (s, e) => HideGhost();
            return b;
        }
        dockPanel.Children.Add(T("cursor", Loc.T("dock.select"), Tool.Select));
        dockPanel.Children.Add(T("hand", Loc.T("dock.pan"), Tool.Hand));
        dockPanel.Children.Add(HSep());
        var wr = U.IconBtn("write", Loc.T("dock.write"), () => Write(), 19);
        wr.Width = wr.Height = 38;
        wr.MouseEnter += (s, e) => { if (Page != null) ShowGhost(Kind.Note, PlannedText(null)); };
        wr.MouseLeave += (s, e) => HideGhost();
        dockPanel.Children.Add(wr);
        dockPanel.Children.Add(A("sticky", Loc.T("dock.note"), Kind.Note));
        dockPanel.Children.Add(A("list", Loc.T("dock.list"), Kind.List));
        dockPanel.Children.Add(A("heading", Loc.T("dock.heading"), Kind.Heading));
        dockPanel.Children.Add(A("image", Loc.T("kind.image"), Kind.Image));
        dockPanel.Children.Add(A("video", Loc.T("kind.video"), Kind.Video));
        dockPanel.Children.Add(A("mic", Loc.T("kind.audioRec"), Kind.Audio));
        dockPanel.Children.Add(A("link", Loc.T("kind.link"), Kind.Link));
        dockPanel.Children.Add(A("file", Loc.T("kind.file"), Kind.File));
        dockPanel.Children.Add(A("frame", Loc.T("kind.frame"), Kind.Frame));
        Button P(string icon, string tip, Func<Button, Popup> open)
        {
            Button b = null;
            b = U.IconBtn(icon, tip, () => { HideGhost(); open(b); }, 19);
            b.Width = b.Height = 38;
            return b;
        }
        dockPanel.Children.Add(P("shapes", Loc.T("dock.shape"), b => ShapePicker(b, PlacementMode.Right)));
        dockPanel.Children.Add(P("sticker", Loc.T("dock.sticker"), b => StickerPicker(b, PlacementMode.Right)));
        dockPanel.Children.Add(HSep());
        dockPanel.Children.Add(T("pen", Loc.T("ink.pen"), Tool.Pen));
        dockPanel.Children.Add(T("marker", Loc.T("ink.marker"), Tool.Marker));
        dockPanel.Children.Add(T("arrow", Loc.T("ink.arrow"), Tool.Arrow));
        dockPanel.Children.Add(T("eraser", Loc.T("ink.eraser"), Tool.Eraser));
        inkPanel.Visibility = Tool is Tool.Pen or Tool.Marker or Tool.Arrow ? Visibility.Visible : Visibility.Collapsed;
        if (Tool is Tool.Pen or Tool.Marker or Tool.Arrow)
        {
            var def = Page == null ? "#2B2B2B" : Look.Backdrop(Page).DefaultInk;
            foreach (var c in new string[] { null }.Concat(Pal.Inks.Where(x => x != def && !(x == "#F4F1EA" && def == "#F4F1EA"))).Take(8))
            {
                var col = c ?? def;
                var dot = new Border { Width = U.Sz(18, 28), Height = U.Sz(18, 28), CornerRadius = new CornerRadius(U.Sz(9, 14)), Background = Pal.Br(col), BorderThickness = new Thickness(InkColor == c ? 3 : 1.5), Margin = new Thickness(U.Sz(10, 5), 3, U.Sz(10, 5), 3), Cursor = Cursors.Hand };
                dot.SetResourceReference(Border.BorderBrushProperty, InkColor == c ? "C.Accent" : "C.PopLine");
                dot.MouseLeftButtonDown += (s, e) => { e.Handled = true; InkColor = c; BuildDock(); };
                inkPanel.Children.Add(dot);
            }
            foreach (var (wd, name) in new[] { (2.0, Loc.T("ink.thin")), (3.5, Loc.T("ink.medium")), (6.0, Loc.T("ink.thick")) })
            {
                var w = wd;
                var b = new Button { Style = U.S("IconBtn"), Width = 38, Height = 30, ToolTip = name, Focusable = false, Content = new Border { Width = 18, Height = w, CornerRadius = new CornerRadius(w / 2) } };
                ((Border)b.Content).SetResourceReference(Border.BackgroundProperty, Math.Abs(PenWidth - w) < 0.1 ? "C.Accent" : "C.Sub");
                b.Click += (s, e) => { PenWidth = w; BuildDock(); };
                inkPanel.Children.Add(b);
            }
        }
    }

    static Border HSep()
    {
        var b = new Border { Height = 1, Margin = new Thickness(6, 5, 6, 5) };
        b.SetResourceReference(Border.BackgroundProperty, "C.Line");
        return b;
    }

    // =============================================================== selection bar
    public void BuildBar()
    {
        if (barPanel == null) return;
        barPanel.Children.Clear();
        if (Sel.Count == 0 || Page == null) { bar.Visibility = Visibility.Collapsed; return; }
        bar.Visibility = Visibility.Visible;
        var one = Sel.Count == 1 ? Sel[0] : null;
        void Add(UIElement e) => barPanel.Children.Add(e);
        Button B(string icon, string tip, Action a) => U.IconBtn(icon, tip, a, U.Sz(17, 18));

        // color
        var shapes = Sel.OfType<ShapeCard>().ToList();
        bool colorable = Sel.All(v => v.It.Kind is not (Kind.Image or Kind.Video or Kind.Sticker)) && shapes.Count < Sel.Count;
        if (shapes.Count == Sel.Count) ShapeBar(Add, shapes);
        if (colorable && Writing == null)
        {
            var cur = Sel[0].It.Color;
            var sw = new Border { Width = 18, Height = 18, CornerRadius = new CornerRadius(9), Background = one is NoteCard { Plain: true } pt ? pt.Editor.Foreground : Pal.Fill(cur), BorderBrush = Pal.Accent(cur), BorderThickness = new Thickness(2) };
            var cb = new Button { Style = U.S("IconBtn"), Content = sw, ToolTip = Loc.T("bar.color"), Focusable = false };
            cb.Click += (s, e) => ColorPopup(cb);
            Add(cb);
        }
        if (one is NoteCard nc)
        {
            if (nc.Editing)
            {
                Add(B("bold", Loc.T("bar.bold"), () => nc.Format("bold")));
                Add(B("italic", Loc.T("bar.italic"), () => nc.Format("italic")));
                Add(B("underline", Loc.T("bar.underline"), () => nc.Format("underline")));
                Add(B("strike", Loc.T("bar.strike"), () => nc.Format("strike")));
                Add(B("bullets", Loc.T("bar.bullets"), () => nc.Format("bullets")));
                Add(B("numbers", Loc.T("bar.numbers"), () => nc.Format("numbers")));
                var tc = B("textcolor", Loc.T("bar.textColor"), () => { });
                tc.Click += (s, e) => TextColorPopup(tc, nc, false);
                Add(tc);
                var hl = B("highlight", Loc.T("bar.highlight"), () => { });
                hl.Click += (s, e) => TextColorPopup(hl, nc, true);
                Add(hl);
                Add(FontSizeStepper(nc));
                if (!nc.Plain) Add(U.Sep());
            }
            if (!nc.Editing) Add(CardSizeStepper(nc, nc.It.Font == "hand" ? 18 : 15));
            Add(U.IconToggle("pen", Loc.T("bar.handwriting"), nc.It.Font == "hand", on => { nc.It.Font = on ? "hand" : null; nc.Refresh(); Commit(); }, U.Sz(17, 18)));
            if (nc == Writing) { PositionBar(false); return; }   // writing on the page: only what belongs to the text
        }
        if (one is HeadingCard)
        {
            var sb = B("tape", Loc.T("bar.headingStyle"), () => { });
            sb.Click += (s, e) => StylePopup(sb, HeadingCard.Styles);
            Add(sb);
            Add(U.IconToggle("type", Loc.T("bar.plainFont"), one.It.Font == "ui", on => { one.It.Font = on ? "ui" : null; one.Refresh(); Commit(); }, U.Sz(17, 18)));
            Add(CardSizeStepper(one, 34, 12, 220, 4));
        }
        if (one is ImageCard)
        {
            var sb = B("layout", Loc.T("bar.imageFrame"), () => { });
            sb.Click += (s, e) => StylePopup(sb, ImageCard.Styles);
            Add(sb);
            Add(U.IconToggle("tape", Loc.T("bar.tape"), one.It.Tape, on => { one.It.Tape = on; one.Refresh(); Commit(); }, U.Sz(17, 18)));
            Add(B("eye", Loc.T("bar.enlarge"), one.Open));
        }
        if (one is ListCard lc)
        {
            Add(U.IconToggle("eye", Loc.T("bar.hideDone"), lc.It.HideDone, on => { lc.It.HideDone = on; lc.Refresh(); Commit(); }, U.Sz(17, 18)));
            if (lc.It.Entries.Any(e => e.D)) Add(B("check", Loc.T("bar.clearDone"), () => { lc.ClearDone(); Commit(); BuildBar(); }));
            Add(U.IconToggle("pen", Loc.T("bar.handwriting"), lc.It.Font == "hand", on => { lc.It.Font = on ? "hand" : null; lc.Refresh(); Commit(); }, U.Sz(17, 18)));
            Add(CardSizeStepper(lc, ListCard.DefaultSize));
        }
        if (one is LinkCard lk)
        {
            Add(B("pen", Loc.T("bar.editLink"), () => BeginEdit(lk)));
            Add(B("eye", Loc.T("bar.preview"), lk.Open));
            Add(B("external", Loc.T("ctx.openInBrowser"), () => OpenUrl(lk.It.Url)));
            Add(B("refresh", Loc.T("bar.refreshPreview"), () => _ = FetchLink(lk)));
        }
        if (one is StickerCard sc)
        {
            var chg = B("sticker", Loc.T("sticker.change"), () => { });
            chg.Click += (s, e) => StickerPicker(chg, PlacementMode.Bottom, null, (style, emoji) =>
            {
                sc.It.Style = style; sc.It.Text = style == Stickers.EmojiStyle ? emoji : null; sc.It.Modified = DateTime.Now;
                sc.Refresh(); Commit(); BuildBar();
            });
            Add(chg);
        }
        if (one is FileCard fc0) Add(B("pen", Loc.T("bar.rename"), () => BeginEdit(fc0)));
        if (one is FileCard or VideoCard)
        {
            Add(B("external", Loc.T("ctx.open"), one.Open));
            Add(B("folder", Loc.T("ctx.showInFolder"), () => { if (Store.PathOf(one.It) is string p) Native.ShowInFolder(p); }));
        }
        if (one is AudioCard)
            Add(B("folder", Loc.T("ctx.showInFolder"), () => { if (Store.PathOf(one.It) is string p && File.Exists(p)) Native.ShowInFolder(p); }));
        if (barPanel.Children.Count > 0) Add(U.Sep());

        // star + rating
        bool starred = Sel.All(v => v.It.Star);
        var st = new ToggleButton { Style = U.S("IconBtn"), IsChecked = starred, ToolTip = Loc.T("bar.star"), Focusable = false, Content = Icons.Get("star", 18, 1.8, starred ? Pal.Br("#F5B82E") : null, fill: starred) };
        st.Click += (s, e) => ToggleStar();
        Add(st);
        int rating = Sel.Count == 1 ? Sel[0].It.Rating : Sel.All(v => v.It.Rating == Sel[0].It.Rating) ? Sel[0].It.Rating : 0;
        var rp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(2, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center };
        for (int i = 1; i <= 5; i++)
        {
            int k = i;
            var sb = new Button { Style = U.S("IconBtn"), Width = U.Sz(20, 28), Height = 28, Focusable = false, ToolTip = Loc.F("bar.rating", k), Content = Icons.Get("star", U.Sz(14, 16), 1.6, i <= rating ? Pal.Br("#F5B82E") : null, fill: i <= rating) };
            sb.Click += (s, e) => SetRating(k);
            rp.Children.Add(sb);
        }
        Add(rp);
        if (one != null)
        {
            bool hasRem = one.It.Remind != null && !one.It.RemindDone;
            var al = new Button { Style = U.S("IconBtn"), Focusable = false, ToolTip = hasRem ? Loc.F("bar.reminder", Reminders.When(one.It.Remind.Value, DateTime.Now)) : Loc.T("bar.setReminder"), Content = Icons.Get("alarm", U.Sz(17, 18), 1.9, hasRem ? Pal.Br("#E8823A") : null) };
            al.Click += (s, e) => RemindPopup(al, one);
            Add(al);
            var tg = B("tag", one.It.Tags.Count > 0 ? Loc.F("bar.tags", string.Join(", ", one.It.Tags.Select(t => "#" + t))) : Loc.T("bar.addTag"), () => { });
            tg.Click += (s, e) => TagPopup(tg, one);
            Add(tg);
        }
        Add(U.Sep());
        if (Sel.Count > 1)
        {
            Add(B("arrange", Loc.T("ctx.arrange"), Arrange));
            Add(B("scatter", Loc.T("bar.scatter"), Scatter));
            var al = B("layout", Loc.T("bar.align"), () => { });
            al.Click += (s, e) =>
            {
                var cm = new ContextMenu();
                foreach (var (h, t) in new[] { ("left", Loc.T("bar.alignLeft")), ("top", Loc.T("bar.alignTop")), ("hcenter", Loc.T("bar.alignCenter")) })
                {
                    var mi = new MenuItem { Header = t }; var hh = h; mi.Click += (o, a) => Align(hh); cm.Items.Add(mi);
                }
                cm.PlacementTarget = al; cm.Placement = PlacementMode.Bottom; cm.IsOpen = true;
            };
            Add(al);
            Add(B("frame", Loc.T("bar.wrapFrame"), WrapInFrame));
            Add(U.Sep());
        }
        layerUp = layerDown = null;
        bool locked = Sel.All(v => v.It.Locked);
        Add(U.IconToggle(locked ? "lock" : "unlock", locked ? Loc.T("ctx.unlock") : Loc.T("bar.lock"), locked, on => ToggleLock(), U.Sz(17, 18)));
        Add(B("copy", Loc.T("bar.duplicate"), Duplicate));
        Add(B("trash", Loc.T("bar.delete"), () => DeleteCards(Sel.ToList())));
        var more = B("more", Loc.T("bar.more"), () => { });
        more.Click += (s, e) => { var p = ToScreen(Sel[0].Center); ContextMenuAt(p, Sel[0]); };
        Add(more);
        PositionBar(false);
    }

    RepeatButton layerUp, layerDown;

    RepeatButton LayerBtn(string icon, string tip, int dir)
    {
        var b = new RepeatButton { Style = U.S("IconBtn"), Content = Icons.Get(icon, 17), ToolTip = tip, Focusable = false, Delay = 380, Interval = 230 };
        b.Click += (s, e) => StepLayer(dir);
        return b;
    }

    void UpdateLayerButtons()
    {
        if (layerUp != null) layerUp.IsEnabled = CanStep(1);
        if (layerDown != null) layerDown.IsEnabled = CanStep(-1);
    }

    void PositionBar(bool busy)
    {
        if (bar == null || bar.Visibility != Visibility.Visible) return;
        if (Sel.Count == 0) { bar.Visibility = Visibility.Collapsed; return; }
        bar.Opacity = busy ? 0 : 1;
        bar.IsHitTestVisible = !busy;
        var r = SelScreenBounds();
        if (r.IsEmpty) return;
        bar.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var bs = new Size(Math.Max(0, bar.DesiredSize.Width - bar.Margin.Left - bar.Margin.Right), Math.Max(0, bar.DesiredSize.Height - bar.Margin.Top - bar.Margin.Bottom));
        double x = r.X + r.Width / 2 - bs.Width / 2;
        double y = r.Y - bs.Height - (Writing != null ? 12 : 34);   // no rotate knob above the text while writing
        if (y < 8) y = r.Bottom + 34;
        if (y + bs.Height > ActualHeight - 8) y = Math.Max(8, Math.Min(r.Y + 8, ActualHeight - bs.Height - 70));
        x = Math.Clamp(x, 8, Math.Max(8, ActualWidth - bs.Width - 8));
        bar.Margin = new Thickness(x, y, 0, 0);
    }

    // ---- popup pickers
    void ColorPopup(FrameworkElement at)
    {
        var g = new UniformGrid { Columns = 6 };
        foreach (var s in Pal.All)
        {
            var id = s.Id;
            var b = new Border
            {
                Width = U.Sz(26, 30), Height = U.Sz(26, 30), CornerRadius = new CornerRadius(U.Sz(13, 15)), Margin = new Thickness(4), Background = Pal.Br(s.Fill), BorderBrush = Pal.Br(s.Accent),
                BorderThickness = new Thickness(Sel[0].It.Color == id ? 3 : 1.5), Cursor = Cursors.Hand, ToolTip = s.Name
            };
            g.Children.Add(b);
        }
        var pop = U.Pop(at, g);
        foreach (Border b in g.Children)
        {
            var id = Pal.All[g.Children.IndexOf(b)].Id;
            b.MouseLeftButtonDown += (s, e) => { pop.IsOpen = false; SetColor(id); };
        }
        pop.IsOpen = true;
    }

    void TextColorPopup(FrameworkElement at, NoteCard nc, bool mark)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        var cols = mark ? new[] { null, "#80FFE45C", "#8094E8A0", "#80FFB0C8", "#8090CDFF", "#80FFC285" } : new[] { null, "#D23A3A", "#2F6FD6", "#3D8A22", "#E57A1F", "#7048C8", "#8A7F70" };
        Popup pop = null;
        foreach (var c in cols)
        {
            var cc = c;
            var b = new Border { Width = U.Sz(24, 28), Height = U.Sz(24, 28), CornerRadius = new CornerRadius(U.Sz(12, 14)), Margin = new Thickness(3), Cursor = Cursors.Hand, BorderThickness = new Thickness(1.5), BorderBrush = Pal.Br("#55888888"), Background = c == null ? Brushes.Transparent : Pal.Br(c), ToolTip = c == null ? Loc.T("bar.default") : null };
            if (c == null) b.Child = Icons.Get("close", 12, 2, Pal.Br("#888888"));
            b.MouseLeftButtonDown += (s, e) => { e.Handled = true; pop.IsOpen = false; nc.Format(mark ? "mark" : "color", cc); };
            sp.Children.Add(b);
        }
        pop = U.Pop(at, sp);
        pop.IsOpen = true;
    }

    void StylePopup(FrameworkElement at, (string id, string name)[] styles)
    {
        var sp = new StackPanel { MinWidth = 150 };
        Popup pop = null;
        foreach (var (id, name) in styles)
        {
            var b = new Button { Style = U.S("MenuRow"), Content = new TextBlock { Text = name, FontWeight = (Sel[0].It.Style ?? styles[0].id) == id ? FontWeights.Bold : FontWeights.Normal } };
            var sid = id;
            b.Click += (s, e) =>
            {
                pop.IsOpen = false;
                foreach (var v in Sel)
                {
                    v.It.Style = sid;
                    if (v is ImageCard)
                    {
                        // when the frame changes, the height is recomputed from the photo's aspect ratio
                        var px = U.ImageSize(Store.PathOf(v.It) ?? "");
                        var fs = ImageCard.FitSize(v.It, px, v.It.W);
                        v.It.H = Math.Round(fs.Height);
                    }
                    v.Sync();
                }
                Commit(); BuildBar();
            };
            sp.Children.Add(b);
        }
        pop = U.Pop(at, sp);
        pop.IsOpen = true;
    }

    void TagPopup(FrameworkElement at, CardView v)
    {
        var tags = v.It.Tags.ToList();
        var chips = new WrapPanel { MaxWidth = 280 };
        var tb = new TextBox { Style = U.S("Field"), Width = 260, FontSize = 13 };
        var sug = new WrapPanel { MaxWidth = 280, Margin = new Thickness(0, 8, 0, 0) };
        var all = Host.Book.AllItems().SelectMany(x => x.item.Tags).GroupBy(t => t, StringComparer.OrdinalIgnoreCase).OrderByDescending(g => g.Count()).Select(g => g.Key).ToList();
        void Chip(WrapPanel wp, string t, bool remove)
        {
            var b = new Button { Style = U.S("FlatBtn"), Padding = new Thickness(9, 3, 9, 4), Margin = new Thickness(0, 0, 5, 5), FontSize = 12, MinHeight = U.Sz(0, 28), Content = "#" + t + (remove ? "  ×" : "") };
            b.Click += (s, e) =>
            {
                if (remove) tags.RemoveAll(x => x.Equals(t, StringComparison.OrdinalIgnoreCase));
                else if (!tags.Contains(t, StringComparer.OrdinalIgnoreCase)) tags.Add(t);
                Refresh();
            };
            wp.Children.Add(b);
        }
        void Refresh()
        {
            chips.Children.Clear(); sug.Children.Clear();
            foreach (var t in tags) Chip(chips, t, true);
            var q = Txt.Fold(tb.Text.Trim().TrimStart('#'));
            foreach (var t in all.Where(t => !tags.Contains(t, StringComparer.OrdinalIgnoreCase) && Txt.Fold(t).Contains(q)).Take(12)) Chip(sug, t, false);
            SetTags(v, tags);
        }
        tb.KeyDown += (s, e) =>
        {
            if (e.Key == Key.Enter && tb.Text.Trim().Length > 0)
            {
                foreach (var t in tb.Text.Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries)) { var c = t.Trim().TrimStart('#'); if (c.Length > 0 && !tags.Contains(c, StringComparer.OrdinalIgnoreCase)) tags.Add(c); }
                tb.Text = ""; Refresh(); e.Handled = true;
            }
        };
        tb.TextChanged += (s, e) =>
        {
            sug.Children.Clear();
            var q = Txt.Fold(tb.Text.Trim().TrimStart('#'));
            foreach (var t in all.Where(t => !tags.Contains(t, StringComparer.OrdinalIgnoreCase) && Txt.Fold(t).Contains(q)).Take(12)) Chip(sug, t, false);
        };
        var sp = new StackPanel { Children = { U.T(Loc.T("bar.tagsTitle"), 12, "Sub"), chips, tb, sug } };
        ((TextBlock)sp.Children[0]).Margin = new Thickness(2, 0, 0, 6);
        chips.Margin = new Thickness(0, 0, 0, 4);
        var pop = U.Pop(at, sp);
        pop.Opened += (s, e) => tb.Focus();
        foreach (var t in tags) Chip(chips, t, true);
        foreach (var t in all.Where(t => !tags.Contains(t, StringComparer.OrdinalIgnoreCase)).Take(12)) Chip(sug, t, false);
        pop.IsOpen = true;
    }
}

/// <summary>Minimap: the page's cards + the visible area. Click/drag: go there.</summary>
public sealed class Minimap : Drawn
{
    readonly BoardView b;
    public Minimap(BoardView board) { b = board; Cursor = Cursors.Hand; }

    (Rect world, double k, double ox, double oy) Map()
    {
        var c = b.ContentBounds();
        var view = new Rect(b.ToWorld(new Point(0, 0)), b.ToWorld(new Point(b.ActualWidth, b.ActualHeight)));
        var all = Rect.Union(c, view);
        all.Inflate(all.Width * 0.05, all.Height * 0.05);
        double k = Math.Min(ActualWidth / all.Width, ActualHeight / all.Height);
        double ox = (ActualWidth - all.Width * k) / 2 - all.X * k, oy = (ActualHeight - all.Height * k) / 2 - all.Y * k;
        return (view, k, ox, oy);
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (b.Page == null || ActualWidth < 2 || !IsVisible) return;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, ActualHeight));
        var (view, k, ox, oy) = Map();
        foreach (var v in b.Cards)
        {
            var r = v.Bounds();
            var col = v.It.Kind is Kind.Image or Kind.Video ? Pal.Br("#9AA3B2") : v.It.Kind == Kind.Shape ? new SolidColorBrush(Shapes.ColorOf(v.It)) : v.It.Kind == Kind.Sticker ? Pal.Br("#F2E6CF") : v.It.Kind == Kind.Frame ? new SolidColorBrush(Color.FromArgb(60, U.Col(Pal.Get(v.It.Color).Accent).R, U.Col(Pal.Get(v.It.Color).Accent).G, U.Col(Pal.Get(v.It.Color).Accent).B)) : v.It.IsText ? Pal.Br(b.IsDarkBg ? "#55F4F1EA" : "#55808080") : Pal.Fill(v.It.Color);
            dc.DrawRoundedRectangle(col, null, new Rect(r.X * k + ox, r.Y * k + oy, Math.Max(2, r.Width * k), Math.Max(2, r.Height * k)), 1.5, 1.5);
        }
        var acc = (Brush)Application.Current.Resources["C.Accent"];
        dc.DrawRoundedRectangle(null, new Pen(acc, 1.5), new Rect(view.X * k + ox, view.Y * k + oy, view.Width * k, view.Height * k), 3, 3);
    }

    void Jump(Point p)
    {
        var (_, k, ox, oy) = Map();
        var w = new Point((p.X - ox) / k, (p.Y - oy) / k);
        b.SetView(b.Z, b.ActualWidth / 2 - w.X * b.Z, b.ActualHeight / 2 - w.Y * b.Z);
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { e.Handled = true; CaptureMouse(); Jump(e.GetPosition(this)); }
    protected override void OnMouseMove(MouseEventArgs e) { if (IsMouseCaptured) Jump(e.GetPosition(this)); }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { ReleaseMouseCapture(); }
}
