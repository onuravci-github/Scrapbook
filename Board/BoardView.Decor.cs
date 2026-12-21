using System.Windows.Controls.Primitives;

namespace Scrapbook.Board;

/// <summary>Shapes and stickers: adding them (toolbar, right-click menu), their pickers and their selection-bar controls.</summary>
public sealed partial class BoardView
{
    /// <summary>What new shapes look like (remembered while the app runs).</summary>
    public static string ShapeColor = "blue";
    public static bool ShapeFilled;
    public static double ShapeStroke = Shapes.DefaultStroke;
    static bool stickerEmojiTab = true;
    /// <summary>Tests: which sticker tab the picker opens on.</summary>
    public static void TestStickerTab(bool emoji) => stickerEmojiTab = emoji;

    static readonly string[] ShapeSwatches =
    {
        "#2B2B2B", "#D23A3A", "#E57A1F", "#F0C419", "#3D8A22", "#139C8C", "#2F6FD6", "#7048C8", "#D6336C",
        "#FFFFFF", "#F5A3A0", "#FDCB9A", "#FCE79A", "#C8EAB4", "#ABE3DC", "#B9DBF7", "#D5C6F6", "#F8BACD",
    };

    // =============================================================== adding
    public CardView AddShape(string shape, Point? at = null)
    {
        SetTool(Tool.Select);
        var c = at ?? ViewCenterWorld;
        var it = NewItem(Kind.Shape, c);
        var sz = Shapes.DefaultSize(shape);
        it.X = Math.Round(it.X + (it.W - sz.Width) / 2); it.Y = Math.Round(it.Y + (it.H - sz.Height) / 2);
        it.W = sz.Width; it.H = sz.Height;
        it.Style = shape;
        it.Color = ShapeColor;
        it.Filled = ShapeFilled && Shapes.CanFill(shape) ? true : null;
        it.Stroke = Math.Abs(ShapeStroke - Shapes.DefaultStroke) < 0.01 ? null : ShapeStroke;
        if (at == null) FreeSpot(it);
        return AddItem(it);
    }

    public CardView AddSticker(string style, string emoji, Point? at = null)
    {
        SetTool(Tool.Select);
        var it = NewItem(Kind.Sticker, at ?? ViewCenterWorld);
        it.Style = style;
        it.Text = style == Stickers.EmojiStyle ? emoji : null;
        it.Rot = Math.Round(rnd.NextDouble() * 12 - 6, 1);   // stuck on by hand: a slight tilt
        if (at == null) FreeSpot(it);
        return AddItem(it);
    }

    // =============================================================== pickers
    /// <summary>Shape picker: outline / filled, then a click on a shape adds it (at the given point, or in the visible area).</summary>
    public Popup ShapePicker(UIElement at, PlacementMode mode, Point? world = null)
    {
        Popup pop = null;
        var holder = new ContentControl { Focusable = false };
        void Build()
        {
            var sp = new StackPanel { Width = 232 };
            var head = new DockPanel { Margin = new Thickness(2, 0, 0, 8) };
            var seg = new StackPanel { Orientation = Orientation.Horizontal };
            ToggleButton Seg(string icon, string tip, bool filled)
            {
                var b = U.IconToggle(icon, tip, ShapeFilled == filled, _ => { ShapeFilled = filled; Build(); }, 15);
                b.Width = 30; b.Height = 26; b.Margin = new Thickness(2, 0, 0, 0);
                seg.Children.Add(b);
                return b;
            }
            Seg("outline", Loc.T("shape.outline"), false);
            Seg("filled", Loc.T("shape.filled"), true);
            DockPanel.SetDock(seg, Dock.Right);
            head.Children.Add(seg);
            head.Children.Add(U.T(Loc.T("dock.shape"), 12, "Sub", FontWeights.SemiBold));
            sp.Children.Add(head);
            var grid = new UniformGrid { Columns = 4 };
            var br = PreviewBrush(ShapeColor);
            foreach (var id in Shapes.All)
            {
                var sid = id;
                var b = new Button { Style = U.S("IconBtn"), Width = 54, Height = 50, Focusable = false, ToolTip = Shapes.Name(id), Content = Shapes.Preview(id, ShapeFilled, 30, br, 2) };
                b.Click += (s, e) => { pop.IsOpen = false; HideGhost(); AddShape(sid, world); };
                grid.Children.Add(b);
            }
            sp.Children.Add(grid);
            var hint = U.T(Loc.T("shape.hint"), 11, "Sub"); hint.Margin = new Thickness(2, 8, 0, 0); hint.TextWrapping = TextWrapping.Wrap;
            sp.Children.Add(hint);
            holder.Content = sp;
        }
        Build();
        pop = U.Pop(at, holder, mode);
        pop.IsOpen = true;
        return pop;
    }

    /// <summary>Brush for shape previews in a popup: the shape color, or the text color when it would not show.</summary>
    static Brush PreviewBrush(string color)
    {
        var c = Shapes.ColorOf(new Item { Color = color });
        double lum = (0.3 * c.R + 0.59 * c.G + 0.11 * c.B) / 255;
        bool darkPop = Theme.Current.Dark;
        if (darkPop && lum < 0.3 || !darkPop && lum > 0.85) return U.R("Ink");
        var b = new SolidColorBrush(c); b.Freeze();
        return b;
    }

    /// <summary>Sticker picker: Emoji / Creaps tabs. picked == null: adds the sticker; otherwise reports the choice (change a sticker).</summary>
    public Popup StickerPicker(UIElement at, PlacementMode mode, Point? world = null, Action<string, string> picked = null)
    {
        Popup pop = null;
        var holder = new ContentControl { Focusable = false };
        void Build()
        {
            var sp = new StackPanel { Width = 8 * 50 };
            var tabs = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
            void Tab(string t, bool on, bool emoji)
            {
                var b = new ToggleButton { Style = U.S("IconToggle"), Width = double.NaN, Height = 28, IsChecked = on, Margin = new Thickness(0, 0, 6, 0), Content = new TextBlock { Text = t, Margin = new Thickness(12, 0, 12, 0) }, Focusable = false };
                b.Click += (s, e) => { stickerEmojiTab = emoji; Build(); };
                tabs.Children.Add(b);
            }
            Tab(Loc.T("sticker.tabEmoji"), stickerEmojiTab, true);
            Tab(Loc.T("sticker.tabCreaps"), !stickerEmojiTab, false);
            sp.Children.Add(tabs);
            var wp = new WrapPanel();
            void Tile(string style, string emoji)
            {
                var b = new Button { Style = U.S("IconBtn"), Width = 50, Height = 50, Focusable = false, ToolTip = Stickers.Name(style, emoji) };
                var vis = Stickers.Make(style, emoji);
                vis.Width = vis.Height = 42;
                vis.IsHitTestVisible = false;
                b.Content = vis;
                b.Click += (s, e) =>
                {
                    pop.IsOpen = false;
                    if (picked != null) picked(style, emoji);
                    else AddSticker(style, emoji, world);
                };
                wp.Children.Add(b);
            }
            if (stickerEmojiTab) foreach (var e in Stickers.Emoji) Tile(Stickers.EmojiStyle, e);
            else foreach (var id in Stickers.Creaps) Tile(id, null);
            sp.Children.Add(wp);
            var hint = U.T(Loc.T("sticker.hint"), 11, "Sub"); hint.Margin = new Thickness(2, 8, 0, 0);
            sp.Children.Add(hint);
            holder.Content = sp;
        }
        Build();
        pop = U.Pop(at, holder, mode);
        pop.IsOpen = true;
        return pop;
    }

    // =============================================================== selection bar
    /// <summary>Selection-bar buttons when only shapes are selected: color and outline, shape kind, filled.</summary>
    void ShapeBar(Action<UIElement> add, List<ShapeCard> shapes)
    {
        var first = shapes[0].It;
        var col = new SolidColorBrush(Shapes.ColorOf(first)); col.Freeze();
        var sw = new Border { Width = 18, Height = 18, CornerRadius = new CornerRadius(9), Background = first.Filled == true ? col : Brushes.Transparent, BorderBrush = col, BorderThickness = new Thickness(first.Filled == true ? 0 : 3.2) };
        var cb = new Button { Style = U.S("IconBtn"), Content = sw, ToolTip = Loc.T("shape.style"), Focusable = false };
        cb.Click += (s, e) => ShapeStylePopup(cb, shapes);
        add(cb);
        var kb = new Button { Style = U.S("IconBtn"), Content = Shapes.Preview(first.Style ?? "rect", false, 18, null, 1.9), ToolTip = Loc.T("shape.kind"), Focusable = false };
        // the preview follows the button's text color like the other icons
        if (((Grid)kb.Content).Children[0] is System.Windows.Shapes.Path pp)
            pp.SetBinding(System.Windows.Shapes.Shape.StrokeProperty, new System.Windows.Data.Binding("Foreground") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.FindAncestor, typeof(Control), 1) });
        kb.Click += (s, e) => ShapeKindPopup(kb, shapes);
        add(kb);
        if (shapes.All(v => Shapes.CanFill(v.It.Style)))
            add(U.IconToggle("filled", Loc.T("shape.filled"), shapes.All(v => v.It.Filled == true), on => SetShapeFilled(shapes, on), 16));
    }

    void SetShapeFilled(List<ShapeCard> shapes, bool on)
    {
        foreach (var v in shapes) { v.It.Filled = on ? true : null; v.It.Modified = DateTime.Now; v.Refresh(); }
        ShapeFilled = on;
        Commit(); BuildBar();
    }

    void ShapeKindPopup(FrameworkElement at, List<ShapeCard> shapes)
    {
        var grid = new UniformGrid { Columns = 4 };
        Popup pop = null;
        foreach (var id in Shapes.All)
        {
            var sid = id;
            var b = new Button { Style = U.S("IconBtn"), Width = 48, Height = 44, Focusable = false, ToolTip = Shapes.Name(id), Content = Shapes.Preview(id, false, 24, U.R("Ink"), 1.9) };
            if (shapes.All(v => v.It.Style == id)) b.SetResourceReference(Control.BackgroundProperty, "C.Tint");
            b.Click += (s, e) =>
            {
                pop.IsOpen = false;
                foreach (var v in shapes)
                {
                    var it = v.It;
                    if (it.Style == sid) continue;
                    // a line is a thin box; other shapes get their usual proportions when coming from a line
                    double cy = it.Y + it.H / 2;
                    if (sid == "line") it.H = Shapes.DefaultSize("line").Height;
                    else if (it.Style == "line") { var d = Shapes.DefaultSize(sid); it.H = Math.Round(it.W * d.Height / d.Width); }
                    it.Y = Math.Round(cy - it.H / 2);
                    it.Style = sid;
                    if (!Shapes.CanFill(sid)) it.Filled = null;
                    it.Modified = DateTime.Now;
                    v.SyncPos(); v.Refresh();
                }
                Commit(); BuildBar();
            };
            grid.Children.Add(b);
        }
        pop = U.Pop(at, grid);
        pop.IsOpen = true;
    }

    void ShapeStylePopup(FrameworkElement at, List<ShapeCard> shapes)
    {
        Popup pop = null;
        var holder = new ContentControl { Focusable = false };
        void Apply(Action<Item> change, bool commit)
        {
            foreach (var v in shapes) { change(v.It); v.It.Modified = DateTime.Now; v.Refresh(); }
            if (commit) { Commit(); BuildBar(); }
        }
        void Build()
        {
            var first = shapes[0].It;
            var sp = new StackPanel { Width = 226 };
            TextBlock Cap(string t, double top) { var c = U.T(t, 11.5, "Sub", FontWeights.SemiBold); c.Margin = new Thickness(2, top, 0, 5); sp.Children.Add(c); return c; }
            // outline / filled
            if (shapes.All(v => Shapes.CanFill(v.It.Style)))
            {
                var seg = new StackPanel { Orientation = Orientation.Horizontal };
                foreach (var (filled, icon, text) in new[] { (false, "outline", Loc.T("shape.outline")), (true, "filled", Loc.T("shape.filled")) })
                {
                    var f = filled;
                    var t = new ToggleButton
                    {
                        Style = U.S("IconToggle"), Width = double.NaN, Height = 28, Margin = new Thickness(0, 0, 6, 0), Focusable = false,
                        IsChecked = shapes.All(v => (v.It.Filled == true) == f),
                        Content = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(10, 0, 12, 0), Children = { Icons.Get(icon, 14), new TextBlock { Text = text, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center } } }
                    };
                    t.Click += (s, e) => { ShapeFilled = f; Apply(it => it.Filled = f ? true : null, true); Build(); };
                    seg.Children.Add(t);
                }
                seg.Margin = new Thickness(0, 0, 0, 4);
                sp.Children.Add(seg);
            }
            // line width
            Cap(Loc.T("shape.width"), 6);
            var wrow = new StackPanel { Orientation = Orientation.Horizontal };
            double cur = first.Stroke ?? Shapes.DefaultStroke;
            foreach (var wd in Shapes.Widths)
            {
                var w = wd;
                var bar = new Border { Width = 26, Height = Math.Min(10, w), CornerRadius = new CornerRadius(Math.Min(10, w) / 2) };
                bar.SetResourceReference(Border.BackgroundProperty, Math.Abs(cur - w) < 0.1 ? "C.Accent" : "C.Sub");
                var b = new Button { Style = U.S("IconBtn"), Width = 48, Height = 30, Focusable = false, Content = bar, ToolTip = w.ToString() };
                b.Click += (s, e) => { ShapeStroke = w; Apply(it => it.Stroke = Math.Abs(w - Shapes.DefaultStroke) < 0.01 ? null : w, true); Build(); };
                wrow.Children.Add(b);
            }
            sp.Children.Add(wrow);
            // colors
            Cap(Loc.T("bar.color"), 8);
            var grid = new UniformGrid { Columns = 9 };
            var curHex = Shapes.ColorOf(first);
            foreach (var hex in ShapeSwatches)
            {
                var h = hex;
                bool on = U.Col(h) == curHex;
                var d = new Border { Width = 20, Height = 20, CornerRadius = new CornerRadius(10), Margin = new Thickness(2.5), Background = Pal.Br(h), Cursor = Cursors.Hand, BorderThickness = new Thickness(on ? 2.5 : 1) };
                d.SetResourceReference(Border.BorderBrushProperty, on ? "C.Accent" : "C.PopLine");
                d.MouseLeftButtonDown += (s, e) => { e.Handled = true; ShapeColor = h; Apply(it => it.Color = h, true); Build(); };
                grid.Children.Add(d);
            }
            sp.Children.Add(grid);
            Cap(Loc.T("shape.custom"), 10);
            var cp = new ColorPick(curHex) { HorizontalAlignment = HorizontalAlignment.Left };
            cp.Changed += c => { var hx = $"#{c.R:X2}{c.G:X2}{c.B:X2}"; ShapeColor = hx; Apply(it => it.Color = hx, false); };
            sp.Children.Add(cp);
            holder.Content = sp;
        }
        Build();
        pop = U.Pop(at, holder);
        // custom color changes live; one undo step when the popup closes
        pop.Closed += (s, e) => { Commit(); BuildBar(); };
        pop.IsOpen = true;
    }
}
