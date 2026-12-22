using System.Windows.Documents;
using SPath = System.Windows.Shapes.Path;
using System.Windows.Controls.Primitives;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace Scrapbook.Board;

/// <summary>To-do list: title, checkable items, progress.</summary>
public sealed class ListCard : CardView
{
    TextBox title;
    TextBlock titleHint;
    StackPanel rows;
    TextBlock prog;
    Border progBar, progFill;
    Button add;

    public ListCard(BoardView b, Item it) : base(b, it) { }
    public const double DefaultSize = 14.5;
    /// <summary>Text size of the items (It.FontSize, 0 = default); the title follows proportionally.</summary>
    double SizeK => It.FontSize > 0 ? It.FontSize / DefaultSize : 1;
    public override bool FixedHeight => false;
    public override bool CanEdit => true;
    public override double MinW => 160;
    public override double MinH => 60;

    protected override void Build()
    {
        body.CornerRadius = new CornerRadius(10);
        body.Padding = new Thickness(14, 12, 14, 12);
        var sp = new StackPanel();
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
        prog = new TextBlock { FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0), Opacity = 0.7 };
        DockPanel.SetDock(prog, Dock.Right);
        head.Children.Add(prog);
        title = new TextBox { Style = U.S("Bare"), IsReadOnly = true, IsHitTestVisible = false, FontSize = 16, FontWeight = FontWeights.Bold };
        title.PreviewKeyDown += (s, e) =>
        {
            if (e.Key == Key.Enter || e.Key == Key.Down) { e.Handled = true; FocusRow(0, true); }
            else if (e.Key == Key.Escape) { e.Handled = true; B.EndEdit(); }
        };
        // an empty title looked like a first (bigger, bold) item while editing: show a "List title" hint instead
        titleHint = new TextBlock { Text = Loc.T("card.listTitle"), FontSize = 16, FontWeight = FontWeights.Bold, Opacity = 0.35, IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 0, 0), Visibility = Visibility.Collapsed };
        title.TextChanged += (s, e) => UpdateTitleHint();
        head.Children.Add(new Grid { Children = { title, titleHint } });
        sp.Children.Add(head);
        progBar = new Border { Height = 4, CornerRadius = new CornerRadius(2), Margin = new Thickness(0, 0, 0, 8) };
        progFill = new Border { CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Left };
        progBar.Child = progFill;
        sp.Children.Add(progBar);
        rows = new StackPanel();
        sp.Children.Add(rows);
        add = new Button { Padding = new Thickness(4, 5, 8, 5), Margin = new Thickness(-2, 4, 0, 0), Visibility = Visibility.Collapsed, HorizontalAlignment = HorizontalAlignment.Left };
        add.Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { Icons.Get("plus", 15), new TextBlock { Text = Loc.T("card.addItem"), Margin = new Thickness(8, 0, 0, 0), FontSize = 13 } } };
        add.Click += (s, e) => AddItemClicked();
        sp.Children.Add(add);
        body.Child = sp;
    }

    /// <summary>"Add item" button (also used by tests).</summary>
    public void AddItemClicked()
    {
        {
            // an empty item is already waiting: go there instead of piling up another one
            int empty = It.Entries.FindLastIndex(x => string.IsNullOrWhiteSpace(x.T));
            if (empty >= 0) FocusRow(RowIndexOf(It.Entries[empty]), true);
            else AddRow(It.Entries.Count, "");
        }
    }

    public override bool IsInteractive(DependencyObject src) => Up<CheckBox>(src) != null || Editing && Up<Button>(src) != null;

    static T Up<T>(DependencyObject d) where T : DependencyObject
    {
        while (d != null && d is not CardView) { if (d is T t) return t; d = U.Up(d); }
        return null;
    }

    public override void Refresh()
    {
        var sw = Pal.Get(It.Color);
        body.Background = Pal.Br(sw.Fill);
        TextElement.SetForeground(body, Pal.Br(sw.Ink));
        title.Foreground = Pal.Br(sw.Ink); title.CaretBrush = title.Foreground;
        add.Foreground = Pal.Br(sw.Ink);
        add.Style = U.CardButton(It.Color == "dark");
        progBar.Background = Pal.Br("#22000000");
        if (It.Color == "dark") progBar.Background = Pal.Br("#33FFFFFF");
        progFill.Background = Pal.Br(sw.Accent);
        title.FontFamily = It.Font == "hand" ? U.Hand : U.Body;
        title.FontSize = 16 * SizeK * (It.Font == "hand" ? U.HandK : U.BodyK);
        titleHint.FontFamily = title.FontFamily; titleHint.FontSize = title.FontSize; titleHint.Foreground = title.Foreground;
        if (!Editing) { title.Text = It.Title ?? ""; RebuildRows(); }
        UpdateProgress();
    }

    void UpdateTitleHint() => titleHint.Visibility = Editing && title.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;

    int RowIndexOf(ListEntry e)
    {
        for (int i = 0; i < rows.Children.Count; i++) if (((FrameworkElement)rows.Children[i]).Tag == e) return i;
        return -1;
    }

    void UpdateProgress()
    {
        int n = It.Entries.Count, d = It.Entries.Count(e => e.D);
        prog.Text = n == 0 ? "" : $"{d}/{n}";
        prog.Foreground = title.Foreground;
        progBar.Visibility = n == 0 ? Visibility.Collapsed : Visibility.Visible;
        progBar.UpdateLayout();
        progFill.Width = n == 0 ? 0 : Math.Max(0, (progBar.ActualWidth > 0 ? progBar.ActualWidth : It.W - 28) * d / n);
        title.Visibility = !Editing && string.IsNullOrWhiteSpace(It.Title) ? Visibility.Collapsed : Visibility.Visible;
    }

    void RebuildRows()
    {
        rows.Children.Clear();
        var sw = Pal.Get(It.Color);
        for (int i = 0; i < It.Entries.Count; i++)
        {
            var e = It.Entries[i];
            if (It.HideDone && e.D && !Editing) continue;
            rows.Children.Add(MakeRow(e, sw));
        }
    }

    FrameworkElement MakeRow(ListEntry e, Pal.Swatch sw)
    {
        var dp = new DockPanel { Margin = new Thickness(0, 2, 0, 2), Tag = e };
        var cb = new CheckBox { Style = U.S("Tick"), IsChecked = e.D, Foreground = Pal.Br(sw.Ink), Background = Pal.Br(sw.Accent), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 1, 8, 0) };
        cb.Click += (s, a) =>
        {
            e.D = cb.IsChecked == true;
            Paint(dp, e, sw);
            UpdateProgress();
            if (!Editing) { B.Commit(); if (It.HideDone && e.D) RebuildRows(); }
        };
        DockPanel.SetDock(cb, Dock.Left);
        dp.Children.Add(cb);
        var tb = new TextBox { Style = U.S("Bare"), Text = e.T, FontSize = 14.5, IsReadOnly = !Editing, IsHitTestVisible = Editing, AcceptsReturn = false, CaretBrush = Pal.Br(sw.Ink), FontFamily = It.Font == "hand" ? U.Hand : U.Body };
        tb.FontSize = (It.Font == "hand" ? 17 * U.HandK : 14.5 * U.BodyK) * SizeK;
        tb.TextChanged += (s, a) => { e.T = tb.Text; if (Editing) B.CardLayoutChanged(this); };
        tb.PreviewKeyDown += (s, a) => RowKey(dp, tb, a);
        tb.LostKeyboardFocus += (s, a) =>
        {
            if (!Editing || !string.IsNullOrWhiteSpace(tb.Text) || !rows.Children.Contains(dp)) return;
            if (a.NewFocus is TextBox other && other != tb && (rows.IsAncestorOf(other) || other == title))
            {
                It.Entries.Remove(e);
                rows.Children.Remove(dp);
                UpdateProgress();
                B.CardLayoutChanged(this);
            }
        };
        dp.Children.Add(tb);
        Paint(dp, e, sw);
        return dp;
    }

    static void Paint(DockPanel dp, ListEntry e, Pal.Swatch sw)
    {
        var tb = (TextBox)dp.Children[1];
        tb.Foreground = Pal.Br(sw.Ink);
        tb.Opacity = e.D ? 0.5 : 1;
        tb.TextDecorations = e.D ? TextDecorations.Strikethrough : null;
    }

    int IndexOf(DockPanel dp) => It.Entries.IndexOf((ListEntry)dp.Tag);

    void RowKey(DockPanel dp, TextBox tb, KeyEventArgs a)
    {
        int idx = IndexOf(dp);
        switch (a.Key)
        {
            case Key.Enter when Keyboard.Modifiers == ModifierKeys.Control:
                a.Handled = true;
                It.Entries[idx].D = !It.Entries[idx].D;
                ((CheckBox)dp.Children[0]).IsChecked = It.Entries[idx].D;
                Paint(dp, It.Entries[idx], Pal.Get(It.Color));
                UpdateProgress();
                break;
            case Key.Enter:
                {
                    a.Handled = true;
                    // Enter on an empty item does nothing (no pile of empty items)
                    if (string.IsNullOrWhiteSpace(tb.Text)) break;
                    // text after the caret moves to a new item; an empty item right below is reused
                    var rest = tb.Text[tb.CaretIndex..];
                    if (rest.Length == 0 && idx + 1 < It.Entries.Count && string.IsNullOrWhiteSpace(It.Entries[idx + 1].T)) { FocusRow(RowIndexOf(It.Entries[idx + 1]), true); break; }
                    tb.Text = tb.Text[..tb.CaretIndex];
                    AddRow(idx + 1, rest, 0);
                    break;
                }
            case Key.Back when tb.CaretIndex == 0 && tb.SelectionLength == 0:
                a.Handled = true;
                if (idx > 0 || tb.Text.Length == 0)
                {
                    var text = tb.Text;
                    It.Entries.RemoveAt(idx);
                    rows.Children.Remove(dp);
                    if (idx > 0)
                    {
                        var prev = (DockPanel)rows.Children[idx - 1];
                        var ptb = (TextBox)prev.Children[1];
                        int at = ptb.Text.Length;
                        ptb.Text += text;
                        ptb.Focus(); ptb.CaretIndex = at;
                    }
                    else if (It.Entries.Count > 0) FocusRow(0, true);
                    else title.Focus();
                    UpdateProgress();
                    B.CardLayoutChanged(this);
                }
                break;
            case Key.Up when Keyboard.Modifiers == ModifierKeys.Alt:
            case Key.Down when Keyboard.Modifiers == ModifierKeys.Alt:
            case Key.System when (a.SystemKey is Key.Up or Key.Down):
                {
                    a.Handled = true;
                    bool up = a.Key == Key.Up || a.SystemKey == Key.Up;
                    int to = up ? idx - 1 : idx + 1;
                    if (to < 0 || to >= It.Entries.Count) break;
                    var en = It.Entries[idx];
                    It.Entries.RemoveAt(idx); It.Entries.Insert(to, en);
                    rows.Children.Remove(dp); rows.Children.Insert(to, dp);
                    tb.Focus();
                    break;
                }
            case Key.Up:
                a.Handled = true;
                if (idx > 0) FocusRow(idx - 1, true); else title.Focus();
                break;
            case Key.Down:
                a.Handled = true;
                if (idx < It.Entries.Count - 1) FocusRow(idx + 1, true);
                break;
            case Key.Escape:
                a.Handled = true;
                B.EndEdit();
                break;
        }
    }

    void AddRow(int at, string text, int caret = -1)
    {
        var e = new ListEntry { T = text };
        It.Entries.Insert(at, e);
        rows.Children.Insert(at, MakeRow(e, Pal.Get(It.Color)));
        UpdateProgress();
        FocusRow(at, false, caret);
        B.CardLayoutChanged(this);
    }

    void FocusRow(int i, bool end, int caret = -1)
    {
        if (i < 0 || i >= rows.Children.Count) return;
        var tb = (TextBox)((DockPanel)rows.Children[i]).Children[1];
        tb.Focus(); Keyboard.Focus(tb);
        tb.CaretIndex = caret >= 0 ? Math.Min(caret, tb.Text.Length) : end ? tb.Text.Length : 0;
    }

    public override void BeginEdit(Point? world)
    {
        if (Editing) return;
        Editing = true;
        title.IsReadOnly = false; title.IsHitTestVisible = true;
        title.Visibility = Visibility.Visible;
        UpdateTitleHint();
        RebuildRows();
        foreach (DockPanel dp in rows.Children) { var tb = (TextBox)dp.Children[1]; tb.IsReadOnly = false; tb.IsHitTestVisible = true; }
        add.Visibility = Visibility.Visible;
        // focus the clicked item
        int target = -1;
        if (world is Point w)
        {
            for (int i = 0; i < rows.Children.Count; i++)
            {
                var r = (FrameworkElement)rows.Children[i];
                var p = U.Map(B.World, w, r);
                if (p.Y >= -2 && p.Y <= r.ActualHeight + 2) { target = i; break; }
            }
            var tp = U.Map(B.World, w, title);
            if (target < 0 && tp.Y < title.ActualHeight + 4 && tp.Y > -6) { title.Focus(); Keyboard.Focus(title); title.CaretIndex = title.Text.Length; return; }
        }
        if (It.Entries.Count == 0) { AddRow(0, ""); return; }
        if (target < 0) target = rows.Children.Count - 1;
        FocusRow(target, true);
    }

    public override bool EndEdit()
    {
        if (!Editing) return false;
        Editing = false;
        It.Title = title.Text.Trim();
        // drop empty items (including a single trailing empty row)
        It.Entries.RemoveAll(e => string.IsNullOrWhiteSpace(e.T));
        foreach (var e in It.Entries) e.T = e.T.Trim();
        title.IsReadOnly = true; title.IsHitTestVisible = false;
        titleHint.Visibility = Visibility.Collapsed;
        add.Visibility = Visibility.Collapsed;
        RebuildRows();
        UpdateProgress();
        return true;
    }

    public void ClearDone() { It.Entries.RemoveAll(e => e.D); RebuildRows(); UpdateProgress(); }
}

// =====================================================================================
/// <summary>Image: polaroid / frameless / rounded; paper tape; handwritten caption.</summary>
public sealed class ImageCard : CardView
{
    Image img;
    Border frame, photo;
    TextBox cap;
    SPath tape;
    int loadedW;
    string loadedPath;

    public ImageCard(BoardView b, Item it) : base(b, it) { }
    public override bool KeepAspect => true;
    public override bool CanEdit => (It.Style ?? "polaroid") == "polaroid";
    public override double MinW => 60;

    public static (string id, string name)[] Styles => new[] { ("polaroid", Loc.T("card.frame.polaroid")), ("plain", Loc.T("card.frame.plain")), ("round", Loc.T("card.frame.round")), ("stamp", Loc.T("card.frame.stamp")) };

    protected override void Build()
    {
        img = new Image { Stretch = Stretch.UniformToFill };
        RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
        photo = new Border { Child = img, ClipToBounds = true, Background = Pal.Br("#33808080") };
        cap = new TextBox
        {
            Style = U.S("Bare"), IsReadOnly = true, IsHitTestVisible = false, FontFamily = U.Hand, FontSize = 17, TextAlignment = TextAlignment.Center,
            Foreground = Pal.Br("#3A3530"), CaretBrush = Pal.Br("#3A3530"), VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.NoWrap
        };
        cap.PreviewKeyDown += (s, e) => { if (e.Key is Key.Enter or Key.Escape) { e.Handled = true; B.EndEdit(); } };
        var g = new Grid();
        g.RowDefinitions.Add(new RowDefinition());
        g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        g.Children.Add(photo);
        Grid.SetRow(cap, 1);
        g.Children.Add(cap);
        frame = new Border { Child = g };
        body.Child = frame;
        tape = new SPath { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false, Stretch = Stretch.Fill };
        Children.Add(tape);
        SizeChanged += (s, e) => { if (e.NewSize.Width > loadedW * 1.25) Load(); };
    }

    public override void Refresh()
    {
        string st = It.Style ?? "polaroid";
        double w = It.W;
        switch (st)
        {
            case "polaroid":
                frame.Background = Pal.Br("#FBFAF6");
                double p = Math.Clamp(w * 0.045, 6, 18);
                frame.Padding = new Thickness(p, p, p, 0);
                cap.Visibility = Visibility.Visible;
                cap.Height = Math.Clamp(w * 0.16, 26, 70);
                cap.FontSize = Math.Clamp(w * 0.065, 13, 30) * U.HandK;
                cap.FontFamily = U.Hand;
                frame.CornerRadius = new CornerRadius(2);
                photo.CornerRadius = new CornerRadius(0);
                break;
            case "stamp":
                frame.Background = Pal.Br("#FBFAF6");
                frame.Padding = new Thickness(Math.Clamp(w * 0.05, 6, 16));
                cap.Visibility = Visibility.Collapsed;
                frame.CornerRadius = new CornerRadius(0);
                photo.CornerRadius = new CornerRadius(0);
                break;
            default:
                frame.Background = null;
                frame.Padding = new Thickness(0);
                cap.Visibility = Visibility.Collapsed;
                double r = st == "round" ? Math.Clamp(w * 0.06, 8, 28) : 2;
                frame.CornerRadius = new CornerRadius(r);
                photo.CornerRadius = new CornerRadius(r);
                break;
        }
        photo.Clip = null;
        if (st is "round" or "plain") photo.SizeChanged += ClipRound; else photo.SizeChanged -= ClipRound;
        ClipRound(null, null);
        if (st == "stamp") ApplyStampEdge(); else body.Clip = null;
        if (!Editing) cap.Text = It.Text ?? "";
        // tape
        tape.Visibility = It.Tape ? Visibility.Visible : Visibility.Collapsed;
        if (It.Tape)
        {
            int h = Hash(It.Id);
            var c = Pal.Tapes[h % Pal.Tapes.Length];
            tape.Fill = Pal.Br(c);
            double tw = Math.Clamp(w * 0.38, 50, 150), th = Math.Clamp(w * 0.09, 18, 34);
            tape.Width = tw; tape.Height = th;
            tape.Margin = new Thickness((h % 40) - 20, -th * 0.5, 0, 0);
            tape.RenderTransformOrigin = new Point(0.5, 0.5);
            tape.RenderTransform = new RotateTransform((h % 11) - 5);
            tape.Data = TapeGeo(h);
        }
        Load();
    }

    void ClipRound(object s, SizeChangedEventArgs e)
    {
        string st = It.Style ?? "polaroid";
        if (st is not ("round" or "plain")) { photo.Clip = null; return; }
        var r = photo.CornerRadius.TopLeft;
        photo.Clip = new RectangleGeometry(new Rect(0, 0, photo.ActualWidth, photo.ActualHeight), r, r);
    }

    void ApplyStampEdge()
    {
        double w = It.W, h = It.H, r = Math.Clamp(w * 0.022, 3, 7);
        var geo = new GeometryGroup { FillRule = FillRule.EvenOdd };
        geo.Children.Add(new RectangleGeometry(new Rect(0, 0, w, h)));
        double step = r * 2.6;
        for (double x = step / 2; x < w; x += step) { geo.Children.Add(new EllipseGeometry(new Point(x, 0), r, r)); geo.Children.Add(new EllipseGeometry(new Point(x, h), r, r)); }
        for (double y = step / 2; y < h; y += step) { geo.Children.Add(new EllipseGeometry(new Point(0, y), r, r)); geo.Children.Add(new EllipseGeometry(new Point(w, y), r, r)); }
        body.Clip = geo;
    }

    static Geometry TapeGeo(int seed)
    {
        var rnd = new Random(seed);
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(new Point(0, 0), true, true);
            c.LineTo(new Point(100, 0), true, false);
            for (int i = 1; i <= 6; i++) c.LineTo(new Point(100 - rnd.NextDouble() * 4, i * 100 / 6.0), true, false);
            c.LineTo(new Point(0, 100), true, false);
            for (int i = 5; i >= 1; i--) c.LineTo(new Point(rnd.NextDouble() * 4, i * 100 / 6.0), true, false);
        }
        g.Freeze();
        return g;
    }

    void Load()
    {
        var path = Store.PathOf(It);
        int want = (int)Math.Clamp(Math.Max(It.W, ActualWidth) * 2, 300, 2400);
        want = (want + 199) / 200 * 200;
        if (path == loadedPath && want <= loadedW) return;
        loadedPath = path; loadedW = want;
        var me = this;
        Task.Run(() => U.LoadImage(path, want)).ContinueWith(t =>
        {
            if (t.Result != null) img.Source = t.Result;
            else if (img.Source == null) photo.Child = new TextBlock { Text = Loc.T("card.imageMissing"), Foreground = Pal.Br("#999"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, FontSize = 12 };
        }, TaskScheduler.FromCurrentSynchronizationContext());
    }

    public override void BeginEdit(Point? world)
    {
        if ((It.Style ?? "polaroid") != "polaroid") { Open(); return; }
        Editing = true;
        cap.IsReadOnly = false; cap.IsHitTestVisible = true;
        cap.Focus(); Keyboard.Focus(cap); cap.CaretIndex = cap.Text.Length;
    }

    public override bool EndEdit()
    {
        if (!Editing) return false;
        Editing = false;
        cap.IsReadOnly = true; cap.IsHitTestVisible = false;
        var t = cap.Text.Trim();
        bool ch = t != (It.Text ?? "");
        It.Text = t;
        return ch;
    }

    public override void Open() => B.Host?.ShowImage(It);

    /// <summary>Size adjusted for the polaroid frame (keeps the photo's aspect ratio).</summary>
    public static Size FitSize(Item it, Size px, double width)
    {
        double ar = px.IsEmpty || px.Width < 1 ? 0.75 : px.Height / px.Width;
        string st = it.Style ?? "polaroid";
        if (st == "polaroid")
        {
            double p = Math.Clamp(width * 0.045, 6, 18), cap = Math.Clamp(width * 0.16, 26, 70);
            return new Size(width, (width - 2 * p) * ar + p + cap);
        }
        if (st == "stamp") { double p = Math.Clamp(width * 0.05, 6, 16); return new Size(width, (width - 2 * p) * ar + 2 * p); }
        return new Size(width, width * ar);
    }
}

// =====================================================================================
/// <summary>Waveform + progress (click to seek).</summary>
public sealed class Wave : Drawn
{
    public float[] Peaks;
    public double Progress;   // 0..1
    public Brush Fg = Brushes.Gray, Done = Brushes.Orange;
    public bool Live;
    public Action<double> Seek;

    public Wave() { Height = 38; Cursor = Cursors.Hand; }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));
        var pk = Peaks;
        if (pk == null || pk.Length == 0) { dc.DrawRectangle(Fg, null, new Rect(0, h / 2 - 1, w, 2)); return; }
        double bar = 3, gap = 2;
        int n = Math.Max(1, (int)(w / (bar + gap)));
        for (int i = 0; i < n; i++)
        {
            float v;
            if (Live)
            {
                int k = pk.Length - n + i;
                v = k >= 0 && k < pk.Length ? pk[k] : 0;
            }
            else
            {
                int a = i * pk.Length / n, b = Math.Max(a + 1, (i + 1) * pk.Length / n);
                v = 0; for (int k = a; k < b && k < pk.Length; k++) v = Math.Max(v, pk[k]);
            }
            double bh = Math.Max(2.5, v * (h - 4));
            double x = i * (bar + gap);
            var br = !Live && (double)i / n < Progress ? Done : Fg;
            dc.DrawRoundedRectangle(br, null, new Rect(x, (h - bh) / 2, bar, bh), 1.5, 1.5);
        }
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        if (Seek == null || Live) return;
        e.Handled = true;
        Seek(Math.Clamp(e.GetPosition(this).X / ActualWidth, 0, 1));
    }
}

/// <summary>Audio note: recording (live waveform), playback, speed, position.</summary>
public sealed class AudioCard : CardView
{
    Button play;
    TextBox title;
    TextBlock time, sub;
    Wave wave;
    Button speed, muteBtn;
    VolumeBar vol;
    double lastVol;
    Border recDot;
    Recorder rec;
    System.Windows.Threading.DispatcherTimer tick;

    public AudioCard(BoardView b, Item it) : base(b, it) { }
    public override bool CanEdit => true;
    public override double MinW => 230;
    public override double MinH => 110;
    public bool Recording => rec?.Running == true;

    protected override void Build()
    {
        body.CornerRadius = new CornerRadius(14);
        body.Padding = new Thickness(14, 12, 14, 10);
        var g = new Grid();
        g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        g.RowDefinitions.Add(new RowDefinition());
        g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var top = new DockPanel();
        play = new Button { Width = 40, Height = 40, Cursor = Cursors.Hand, Focusable = false, Margin = new Thickness(0, 0, 10, 0) };
#if MAC
        play.Style = U.S("RoundBtn");
#else
        play.Template = RoundTemplate();
#endif
        play.Click += (s, e) => Toggle();
        DockPanel.SetDock(play, Dock.Left);
        top.Children.Add(play);
        time = new TextBlock { FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Opacity = 0.75, Margin = new Thickness(8, 0, 0, 0), FontFamily = new FontFamily("Segoe UI Semibold") };
        DockPanel.SetDock(time, Dock.Right);
        top.Children.Add(time);
        recDot = new Border { Width = 10, Height = 10, CornerRadius = new CornerRadius(5), Background = Pal.Br("#E5483F"), Margin = new Thickness(0, 0, 6, 0), Visibility = Visibility.Collapsed, VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(recDot, Dock.Left);
        top.Children.Add(recDot);
        title = new TextBox { Style = U.S("Bare"), IsReadOnly = true, IsHitTestVisible = false, FontSize = 14.5, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.NoWrap, VerticalAlignment = VerticalAlignment.Center };
        title.PreviewKeyDown += (s, e) => { if (e.Key is Key.Enter or Key.Escape) { e.Handled = true; B.EndEdit(); } };
        top.Children.Add(title);
        g.Children.Add(top);
        wave = new Wave { Margin = new Thickness(0, 10, 0, 6), VerticalAlignment = VerticalAlignment.Center };
        wave.Seek = f =>
        {
            var path = Store.PathOf(It);
            if (path == null || !File.Exists(path)) return;
            try { Player.Play(It.Id, path, f * It.Duration, It.Volume ?? Player.DefaultVolume); } catch (Exception ex) { B.Host?.Toast(Loc.F("card.playFailed", ex.Message)); }
            UpdateState();
        };
        Grid.SetRow(wave, 1);
        g.Children.Add(wave);
        var bot = new DockPanel();
        speed = new Button { Style = U.S("MenuRow"), Padding = new Thickness(7, 2, 7, 2), FontSize = 11.5, FontWeight = FontWeights.SemiBold, Focusable = false };
        speed.Click += (s, e) =>
        {
            Player.Speed = Player.Speed < 1.2f ? 1.5f : Player.Speed < 1.7f ? 2f : 1f;
            UpdateState();
        };
        DockPanel.SetDock(speed, Dock.Right);
        bot.Children.Add(speed);
        vol = new VolumeBar { Width = 58, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
        vol.Changed += v => { Player.SetVolume(It.Id, v); muteBtn.Content = Icons.Get(v < 0.01 ? "mute" : v < 0.5 ? "volume1" : "volume", 14, 1.9, wave.Done); };
        vol.Committed += v => { It.Volume = Math.Round(v, 2); B.Commit(); };
        DockPanel.SetDock(vol, Dock.Right);
        bot.Children.Add(vol);
        muteBtn = new Button { Style = U.S("IconBtn"), Width = 24, Height = 24, Focusable = false, ToolTip = Loc.T("card.mute") };
        muteBtn.Click += (s, e) =>
        {
            double cur = It.Volume ?? Player.DefaultVolume;
            double nv = cur > 0.01 ? 0 : (lastVol > 0.01 ? lastVol : Player.DefaultVolume);
            if (cur > 0.01) lastVol = cur;
            It.Volume = nv; vol.Value = nv; Player.SetVolume(It.Id, nv);
            Refresh(); B.Commit();
        };
        DockPanel.SetDock(muteBtn, Dock.Right);
        bot.Children.Add(muteBtn);
        sub = new TextBlock { FontSize = 11.5, Opacity = 0.6, VerticalAlignment = VerticalAlignment.Center };
        bot.Children.Add(sub);
        Grid.SetRow(bot, 2);
        g.Children.Add(bot);
        body.Child = g;
        Player.Changed += OnPlayer;
        tick = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(80) };
        tick.Tick += (s, e) => UpdateState();
    }

#if !MAC
    ControlTemplate RoundTemplate()
    {
        var t = new ControlTemplate(typeof(Button));
        var f = new FrameworkElementFactory(typeof(Border));
        f.SetValue(Border.CornerRadiusProperty, new CornerRadius(20));
        f.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
        cp.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
        f.AppendChild(cp);
        t.VisualTree = f;
        return t;
    }
#endif

    public override bool IsInteractive(DependencyObject src)
    {
        for (var d = src; d != null && d != this; d = U.Up(d))
            if (d == play || d == wave || d == speed || d == vol || d == muteBtn) return true;
        return false;
    }

    void OnPlayer() { if (Player.CurrentId == It.Id || tick.IsEnabled) UpdateState(); }

    public override void Refresh()
    {
        var sw = Pal.Get(It.Color);
        body.Background = Pal.Br(sw.Fill);
        TextElement.SetForeground(body, Pal.Br(sw.Ink));
        title.Foreground = Pal.Br(sw.Ink); title.CaretBrush = title.Foreground;
        play.Background = Pal.Br(sw.Accent);
        wave.Fg = Pal.Br(It.Color == "dark" ? "#55FFFFFF" : "#40000000");
        wave.Done = Pal.Br(sw.Accent);
        wave.Peaks = It.Peaks;
        vol.Fg = wave.Fg; vol.Fill = Pal.Br(sw.Accent);
        double vv = It.Volume ?? Player.DefaultVolume;
        vol.Value = vv;
        muteBtn.Content = Icons.Get(vv < 0.01 ? "mute" : vv < 0.5 ? "volume1" : "volume", 14, 1.9, Pal.Br(sw.Accent));
        muteBtn.Visibility = vol.Visibility = Recording ? Visibility.Collapsed : Visibility.Visible;
        if (!Editing) title.Text = string.IsNullOrWhiteSpace(It.Title) ? Loc.T("kind.audioRec") : It.Title;
        sub.Text = Notebook.DateText(It.Created) + " · " + It.Created.ToString("HH:mm") + (It.FileSize > 0 ? " · " + Txt.Size(It.FileSize) : "");
        UpdateState();
        if (It.Peaks == null && !Recording && It.Media != null) Analyze();
    }

    void Analyze()
    {
        var path = Store.PathOf(It);
        if (path == null || !File.Exists(path)) return;
        Task.Run(() => AudioInfo.Analyze(path)).ContinueWith(t =>
        {
            if (t.Exception != null) { Store.Log("audio analysis failed: " + t.Exception.InnerException?.Message); return; }
            It.Duration = t.Result.dur; It.Peaks = t.Result.peaks;
            wave.Peaks = It.Peaks; wave.InvalidateVisual(); UpdateState();
            B.Changed();
        }, TaskScheduler.FromCurrentSynchronizationContext());
    }

    void UpdateState()
    {
        vol.Visibility = muteBtn.Visibility = Recording ? Visibility.Collapsed : Visibility.Visible;
        if (Recording)
        {
            var el = (DateTime.Now - rec.Started).TotalSeconds;
            time.Text = Txt.Time(el);
            lock (rec.LivePeaks) wave.Peaks = rec.LivePeaks.ToArray();
            wave.Live = true;
            wave.InvalidateVisual();
            play.Content = Icons.Get("f:stop", 16, 1, Brushes.White);
            play.ToolTip = Loc.T("card.stopRecording");
            recDot.Visibility = Visibility.Visible;
            recDot.Opacity = (int)(el * 2) % 2 == 0 ? 1 : 0.35;
            speed.Visibility = Visibility.Collapsed;
            return;
        }
        wave.Live = false;
        recDot.Visibility = Visibility.Collapsed;
        speed.Visibility = Visibility.Visible;
        bool mine = Player.CurrentId == It.Id;
        bool playing = Player.IsPlaying(It.Id);
        play.Content = Icons.Get(playing ? "f:pause" : "f:play", 16, 1, Brushes.White);
        play.ToolTip = playing ? Loc.T("card.pause") : Loc.T("card.play");
        double pos = mine ? Player.Position : 0;
        double len = It.Duration > 0 ? It.Duration : mine ? Player.Length : 0;
        wave.Progress = len > 0 ? pos / len : 0;
        wave.InvalidateVisual();
        time.Text = mine && pos > 0 ? $"{Txt.Time(pos)} / {Txt.Time(len)}" : Txt.Time(len);
        speed.Content = Player.Speed.ToString("0.#") + "×";
        if (playing && !tick.IsEnabled) tick.Start();
        if (!playing && tick.IsEnabled) tick.Stop();
    }

    void Toggle()
    {
        if (Recording) { StopRecording(); return; }
        var path = Store.PathOf(It);
        if (path == null || !File.Exists(path)) { B.Host?.Toast(Loc.T("card.audioMissing")); return; }
        try
        {
            if (Player.IsPlaying(It.Id)) Player.Pause();
            else Player.Play(It.Id, path, -1, It.Volume ?? Player.DefaultVolume);
        }
        catch (Exception ex) { B.Host?.Toast(Loc.F("card.playFailed", ex.Message)); }
        UpdateState();
    }

    public void StartRecording()
    {
        rec = new Recorder();
        try { rec.Start(); }
        catch (Exception ex)
        {
            rec = null;
#if MAC
            if (Recorder.PermissionDenied) B.Host?.Toast(ex.Message, Loc.T("mac.openPrivacy"), Recorder.OpenPrivacySettings);
            else
#endif
            B.Host?.Toast(Loc.F("card.micFailed", ex.Message));
            B.DeleteCards(new[] { this }, toTrash: false);
            return;
        }
        tick.Start();
        UpdateState();
    }

    public void StopRecording()
    {
        if (!Recording) return;
        tick.Stop();
        try
        {
            var (media, dur) = rec.Stop();
            It.Media = media; It.Duration = dur;
            try { It.FileSize = new FileInfo(Store.MediaPath(media)).Length; } catch { }
            It.Peaks = null;
        }
        catch (Exception ex) { B.Host?.Toast(Loc.F("card.recordSaveFailed", ex.Message)); }
        rec = null;
        Refresh();
        B.Commit();
    }

    public void CancelRecording() { tick.Stop(); rec?.Cancel(); rec = null; }

    public override void Unload()
    {
        Player.Changed -= OnPlayer;
        if (Recording) StopRecording();
        tick.Stop();
    }

    public override void BeginEdit(Point? world)
    {
        Editing = true;
        title.IsReadOnly = false; title.IsHitTestVisible = true;
        title.Focus(); Keyboard.Focus(title); title.SelectAll();
    }

    public override bool EndEdit()
    {
        if (!Editing) return false;
        Editing = false;
        title.IsReadOnly = true; title.IsHitTestVisible = false;
        var t = title.Text.Trim();
        bool ch = t != (It.Title ?? "");
        It.Title = t;
        return ch;
    }
}

// =====================================================================================
/// <summary>Link: cover image, site icon, title, description. Double-click: in-app preview.</summary>
public sealed class LinkCard : CardView
{
    Image cover, fav;
    Border coverBox, playBadge;
    TextBlock site, title, desc;
    StackPanel editor;
    TextBox eTitle, eUrl;
    public bool Loading, NeedFetch;
    double coverRatio = 0.52;
    public override bool CanEdit => true;

    public LinkCard(BoardView b, Item it) : base(b, it) { }
    public override bool FixedHeight => false;
    public override double MinW => 200;
    public override double MinH => 70;

    protected override void Build()
    {
        body.CornerRadius = new CornerRadius(12);
        body.ClipToBounds = true;
        var sp = new StackPanel();
        cover = new Image { Stretch = Stretch.UniformToFill };
        RenderOptions.SetBitmapScalingMode(cover, BitmapScalingMode.HighQuality);
        coverBox = new Border { Child = cover, ClipToBounds = true, CornerRadius = new CornerRadius(12, 12, 0, 0) };
        playBadge = new Border
        {
            Width = 54, Height = 38, CornerRadius = new CornerRadius(10), Background = Pal.Br("#E62117"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            Child = Icons.Get("f:play", 18, 1, Brushes.White), Visibility = Visibility.Collapsed, IsHitTestVisible = false
        };
        var cg = new Grid { Children = { coverBox, playBadge } };
        sp.Children.Add(cg);
        var info = new StackPanel { Margin = new Thickness(14, 10, 14, 12) };
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 4) };
        fav = new Image { Width = 16, Height = 16, Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center };
        RenderOptions.SetBitmapScalingMode(fav, BitmapScalingMode.HighQuality);
        site = new TextBlock { FontSize = 12, Opacity = 0.7, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        row.Children.Add(fav); row.Children.Add(site);
        info.Children.Add(row);
        title = new TextBlock { FontSize = 15, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, MaxHeight = 62, TextTrimming = TextTrimming.WordEllipsis };
        info.Children.Add(title);
        desc = new TextBlock { FontSize = 12.5, Opacity = 0.75, TextWrapping = TextWrapping.Wrap, MaxHeight = 52, TextTrimming = TextTrimming.WordEllipsis, Margin = new Thickness(0, 4, 0, 0) };
        info.Children.Add(desc);
        editor = new StackPanel { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 4, 0, 0) };
        TextBox Field(string label)
        {
            editor.Children.Add(new TextBlock { Text = label, FontSize = 11.5, Opacity = 0.6, Margin = new Thickness(2, 6, 0, 3) });
            var tb = new TextBox { Style = U.S("Bare"), FontSize = 13.5, Padding = new Thickness(8, 5, 8, 5), Background = Pal.Br("#12000000"), TextWrapping = TextWrapping.Wrap };
            tb.PreviewKeyDown += (s, e) => { if (e.Key is Key.Enter or Key.Escape) { e.Handled = true; B.EndEdit(); } };
            editor.Children.Add(new Border { CornerRadius = new CornerRadius(7), ClipToBounds = true, Child = tb });
            return tb;
        }
        eTitle = Field(Loc.T("link.title"));
        eUrl = Field(Loc.T("link.address"));
        info.Children.Add(editor);
        sp.Children.Add(info);
        body.Child = sp;
    }

    public override void BeginEdit(Point? world)
    {
        Editing = true;
        eTitle.Text = It.Title ?? ""; eUrl.Text = It.Url ?? "";
        eTitle.Foreground = eUrl.Foreground = Pal.Ink(It.Color);
        eTitle.CaretBrush = eUrl.CaretBrush = Pal.Ink(It.Color);
        editor.Visibility = Visibility.Visible;
        title.Visibility = desc.Visibility = Visibility.Collapsed;
        eTitle.Focus(); Keyboard.Focus(eTitle); eTitle.SelectAll();
        B.CardLayoutChanged(this);
    }

    public override bool EndEdit()
    {
        if (!Editing) return false;
        Editing = false;
        editor.Visibility = Visibility.Collapsed;
        title.Visibility = Visibility.Visible;
        var t = eTitle.Text.Trim(); var u = eUrl.Text.Trim();
        if (u.Length > 0 && !u.Contains("://")) u = "https://" + u;
        bool ch = t != (It.Title ?? "") || u.Length > 0 && u != It.Url;
        if (u.Length > 0 && u != It.Url) { It.Url = u; It.Site = LinkMeta.Host(u); It.Thumb = null; It.Favicon = null; It.Desc = null; NeedFetch = t == (It.Title ?? ""); }
        It.Title = t.Length > 0 ? t : null;
        return ch;
    }

    public override void Refresh()
    {
        var sw = Pal.Get(It.Color);
        body.Background = Pal.Br(sw.Fill);
        TextElement.SetForeground(body, Pal.Br(sw.Ink));
        site.Text = It.Site ?? LinkMeta.Host(It.Url ?? "");
        title.Text = Loading ? Loc.T("link.loading") : string.IsNullOrWhiteSpace(It.Title) ? It.Url : It.Title;
        desc.Text = It.Desc ?? "";
        desc.Visibility = string.IsNullOrWhiteSpace(It.Desc) ? Visibility.Collapsed : Visibility.Visible;
        playBadge.Visibility = LinkMeta.YouTubeId(It.Url) != null && It.Thumb != null ? Visibility.Visible : Visibility.Collapsed;
        coverBox.Visibility = It.Thumb != null ? Visibility.Visible : Visibility.Collapsed;
        coverBox.Height = It.W * coverRatio;
        var tp = Store.MediaPath(It.Thumb);
        var fp = Store.MediaPath(It.Favicon);
        Task.Run(() => (U.LoadImage(tp, 900), U.LoadImage(fp, 64))).ContinueWith(t =>
        {
            cover.Source = t.Result.Item1;
            // show the cover at the image's own aspect ratio (so logos/square images aren't cropped)
            if (cover.Source is BitmapSource bs && bs.PixelWidth > 0)
            {
                coverRatio = Math.Clamp((double)bs.PixelHeight / bs.PixelWidth, 0.35, 0.8);
                coverBox.Height = It.W * coverRatio;
                bool small = bs.PixelWidth < 360;
                cover.Stretch = small ? Stretch.Uniform : Stretch.UniformToFill;
                cover.Margin = small ? new Thickness(18) : new Thickness(0);
                coverBox.Background = small ? Pal.Br("#10000000") : null;
                B.CardLayoutChanged(this);
            }
            fav.Source = t.Result.Item2;
            fav.Visibility = fav.Source == null ? Visibility.Collapsed : Visibility.Visible;
        }, TaskScheduler.FromCurrentSynchronizationContext());
    }

    public override void Open() => B.Host?.Preview(It);
}

// =====================================================================================
/// <summary>File (pdf, document, archive...): shell icon / thumbnail, name, size. Double-click: opens it.</summary>
public sealed class FileCard : CardView
{
    Image icon;
#if MAC
    FrameworkElement drawn;
#endif
    TextBlock name, info;
    TextBox eName;
    public override bool CanEdit => true;
    Border thumbBox;
    Image thumb;

    public FileCard(BoardView b, Item it) : base(b, it) { }
    public override bool FixedHeight => false;
    public override double MinW => 180;
    public override double MinH => 64;

    protected override void Build()
    {
        body.CornerRadius = new CornerRadius(12);
        body.Padding = new Thickness(12);
        var sp = new StackPanel();
        thumb = new Image { Stretch = Stretch.Uniform, MaxHeight = 260 };
        thumbBox = new Border { Child = thumb, Margin = new Thickness(0, 0, 0, 10), Visibility = Visibility.Collapsed, CornerRadius = new CornerRadius(6), ClipToBounds = true };
        sp.Children.Add(thumbBox);
        var dp = new DockPanel();
        icon = new Image { Width = 40, Height = 40, Margin = new Thickness(0, 0, 12, 0) };
#if MAC
        // a drawn sheet until Finder's icon is there, and instead of it when macOS gives none
        drawn = Icons.Get("file", 32, 1.6); drawn.Width = drawn.Height = 40; drawn.Margin = icon.Margin; drawn.Opacity = 0.7;
        DockPanel.SetDock(drawn, Dock.Left);
        dp.Children.Add(drawn);
        icon.Visibility = Visibility.Collapsed;
#endif
        DockPanel.SetDock(icon, Dock.Left);
        dp.Children.Add(icon);
        var t = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        name = new TextBlock { FontSize = 14, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, MaxHeight = 40, TextTrimming = TextTrimming.CharacterEllipsis };
        info = new TextBlock { FontSize = 12, Opacity = 0.65, Margin = new Thickness(0, 2, 0, 0) };
        eName = new TextBox { Style = U.S("Bare"), FontSize = 14, FontWeight = FontWeights.SemiBold, Visibility = Visibility.Collapsed, Padding = new Thickness(6, 3, 6, 3), Background = Pal.Br("#12000000") };
        eName.PreviewKeyDown += (s, e) => { if (e.Key is Key.Enter or Key.Escape) { e.Handled = true; B.EndEdit(); } };
        t.Children.Add(name); t.Children.Add(eName); t.Children.Add(info);
        dp.Children.Add(t);
        sp.Children.Add(dp);
        body.Child = sp;
    }

    public override void Refresh()
    {
        var sw = Pal.Get(It.Color);
        body.Background = Pal.Br(sw.Fill);
        TextElement.SetForeground(body, Pal.Br(sw.Ink));
        name.Text = It.Title ?? It.FileName ?? Loc.T("kind.file");
        eName.Foreground = eName.CaretBrush = Pal.Ink(It.Color);
        var path = Store.PathOf(It);
        bool exists = path != null && File.Exists(path);
        var ext = Path.GetExtension(It.FileName ?? "").TrimStart('.').ToUpperInvariant();
        info.Text = (ext.Length > 0 ? ext + " · " : "") + Txt.Size(It.FileSize) + (It.Media == null ? " · " + Loc.T("card.fileLinked") : "") + (exists ? "" : " · " + Loc.T("card.fileMissing"));
#if MAC
        // separately: a slow icon must not hold up the preview
        Task.Run(() => Native.FileIcon(exists ? path : It.FileName ?? ".bin")).ContinueWith(t =>
        {
            if (t.Result == null) return;
            icon.Source = t.Result; icon.Visibility = Visibility.Visible; drawn.Visibility = Visibility.Collapsed;
        }, TaskScheduler.FromCurrentSynchronizationContext());
        Task.Run(() => exists ? Native.Thumbnail(path, 400) : null).ContinueWith(t =>
        {
            thumb.Source = t.Result;
            thumbBox.Visibility = t.Result != null ? Visibility.Visible : Visibility.Collapsed;
        }, TaskScheduler.FromCurrentSynchronizationContext());
#else
        Task.Run(() => (Native.FileIcon(exists ? path : It.FileName ?? ".bin"), exists ? Native.Thumbnail(path, 400) : null)).ContinueWith(t =>
        {
            icon.Source = t.Result.Item1;
            thumb.Source = t.Result.Item2;
            thumbBox.Visibility = t.Result.Item2 != null ? Visibility.Visible : Visibility.Collapsed;
        }, TaskScheduler.FromCurrentSynchronizationContext());
#endif
    }

    public override void BeginEdit(Point? world)
    {
        Editing = true;
        eName.Text = It.Title ?? It.FileName ?? "";
        name.Visibility = Visibility.Collapsed; eName.Visibility = Visibility.Visible;
        eName.Focus(); Keyboard.Focus(eName); eName.SelectAll();
    }

    public override bool EndEdit()
    {
        if (!Editing) return false;
        Editing = false;
        name.Visibility = Visibility.Visible; eName.Visibility = Visibility.Collapsed;
        var t = eName.Text.Trim();
        var nv = t.Length == 0 || t == It.FileName ? null : t;
        bool ch = nv != It.Title;
        It.Title = nv;
        return ch;
    }

    public override void Open()
    {
        var p = Store.PathOf(It);
        if (p == null || !File.Exists(p)) { B.Host?.Toast(Loc.T("card.fileNotFound")); return; }
        try { Native.Open(p); } catch (Exception e) { B.Host?.Toast(Loc.F("card.openFailed", e.Message)); }
    }
}

// =====================================================================================
/// <summary>Video: plays inside the card (click: play/pause); double-click opens it in the default player.</summary>
public sealed class VideoCard : CardView
{
    MediaElement me;
    Image poster;
    Border playBtn, bar, fill;
    TextBlock dur;
    bool playing, opened;
    System.Windows.Threading.DispatcherTimer tick;

    public VideoCard(BoardView b, Item it) : base(b, it) { }
    public override bool KeepAspect => true;
    public override double MinW => 160;

    protected override void Build()
    {
        body.CornerRadius = new CornerRadius(10);
        body.Background = Pal.Br("#000000");
        body.ClipToBounds = true;
        var g = new Grid { ClipToBounds = true };
        poster = new Image { Stretch = Stretch.UniformToFill };
        me = new MediaElement { LoadedBehavior = MediaState.Manual, UnloadedBehavior = MediaState.Stop, Stretch = Stretch.Uniform, Visibility = Visibility.Collapsed, IsMuted = false, ScrubbingEnabled = true };
        me.MediaOpened += (s, e) =>
        {
            opened = true;
            if (me.NaturalDuration.HasTimeSpan) { It.Duration = me.NaturalDuration.TimeSpan.TotalSeconds; dur.Text = Txt.Time(It.Duration); }
        };
        me.MediaEnded += (s, e) => { me.Stop(); playing = false; UpdateUi(); };
        me.MediaFailed += (s, e) => { playing = false; B.Host?.Toast(Loc.T("card.videoFailed")); UpdateUi(); };
        g.Children.Add(poster);
        g.Children.Add(me);
        playBtn = new Border
        {
            Width = 56, Height = 56, CornerRadius = new CornerRadius(28), Background = Pal.Br("#99000000"), BorderBrush = Pal.Br("#CCFFFFFF"), BorderThickness = new Thickness(2),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Child = Icons.Get("f:play", 22, 1, Brushes.White), Cursor = Cursors.Hand
        };
        playBtn.MouseLeftButtonDown += (s, e) => { e.Handled = true; Toggle(); };
        g.Children.Add(playBtn);
        dur = new TextBlock { Foreground = Brushes.White, FontSize = 12, Margin = new Thickness(0, 0, 10, 12), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, FontWeight = FontWeights.SemiBold };
        dur.Effect = new DropShadowEffect { BlurRadius = 4, ShadowDepth = 0, Opacity = 0.9 };
        g.Children.Add(dur);
        bar = new Border { Height = 4, VerticalAlignment = VerticalAlignment.Bottom, Background = Pal.Br("#44FFFFFF"), Cursor = Cursors.Hand };
        fill = new Border { HorizontalAlignment = HorizontalAlignment.Left, Background = Pal.Br("#F0B54A") };
        bar.Child = fill;
        bar.MouseLeftButtonDown += (s, e) =>
        {
            e.Handled = true;
            if (!opened) return;
            me.Position = TimeSpan.FromSeconds(e.GetPosition(bar).X / bar.ActualWidth * It.Duration);
            UpdateUi();
        };
        g.Children.Add(bar);
        body.Child = g;
        tick = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        tick.Tick += (s, e) => UpdateUi();
    }

    public override bool IsInteractive(DependencyObject src)
    {
        for (var d = src; d != null && d != this; d = U.Up(d)) if (d == playBtn || d == bar) return true;
        return false;
    }

    public override void Refresh()
    {
        dur.Text = It.Duration > 0 ? Txt.Time(It.Duration) : "";
        var path = Store.PathOf(It);
        Task.Run(() => Native.Thumbnail(path, 640)).ContinueWith(t => { if (t.Result != null) poster.Source = t.Result; }, TaskScheduler.FromCurrentSynchronizationContext());
        UpdateUi();
    }

    void Toggle()
    {
        var path = Store.PathOf(It);
        if (path == null || !File.Exists(path)) { B.Host?.Toast(Loc.T("card.videoMissing")); return; }
        if (me.Source == null) me.Source = new Uri(Vault.PlainPath(path));
        if (playing) { me.Pause(); playing = false; }
        else { Player.Stop(); me.Visibility = Visibility.Visible; me.Play(); playing = true; }
        UpdateUi();
    }

    void UpdateUi()
    {
        playBtn.Opacity = playing ? 0 : 1;
        playBtn.Child = Icons.Get(playing ? "f:pause" : "f:play", 22, 1, Brushes.White);
        if (playing && !tick.IsEnabled) tick.Start();
        if (!playing && tick.IsEnabled) tick.Stop();
        double p = opened && It.Duration > 0 ? me.Position.TotalSeconds / It.Duration : 0;
        fill.Width = Math.Max(0, bar.ActualWidth * p);
        if (playing) dur.Text = $"{Txt.Time(me.Position.TotalSeconds)} / {Txt.Time(It.Duration)}";
    }

    protected override void OnMouseEnter(MouseEventArgs e) { base.OnMouseEnter(e); if (playing) playBtn.Opacity = 1; }
    protected override void OnMouseLeave(MouseEventArgs e) { base.OnMouseLeave(e); if (playing) playBtn.Opacity = 0; }

    public override void Open()
    {
        var p = Store.PathOf(It);
        if (p == null || !File.Exists(p)) { B.Host?.Toast(Loc.T("card.videoMissing")); return; }
        if (playing) Toggle();
        try { Native.Open(p); } catch (Exception e) { B.Host?.Toast(Loc.F("card.openFailed", e.Message)); }
    }

    public override void Unload() { try { me.Stop(); me.Close(); } catch { } tick.Stop(); }

    /// <summary>Pauses playback (window minimized / hidden in the tray).</summary>
    public void Pause()
    {
        if (!playing) return;
        try { me.Pause(); } catch { }
        playing = false;
        UpdateUi();
    }

    public bool IsPlaying => playing;
}

// =====================================================================================
/// <summary>Freehand drawing: pen / highlighter / arrow strokes. Only the strokes themselves are clickable.</summary>
public sealed class InkCard : CardView
{
    Canvas cv;

    public InkCard(BoardView b, Item it) : base(b, it) { }
    public override double MinW => 10;
    public override double MinH => 10;
    protected override bool HasShadow => false;

    protected override void Build()
    {
        cv = new Canvas { ClipToBounds = false };
        body.Child = cv;
        body.Background = null;
    }

    public override void Refresh()
    {
        cv.Children.Clear();
        foreach (var s in It.Strokes)
        {
            var geo = Geo(s);
            var col = U.Col(s.C);
            if (s.Hl) col = Color.FromArgb(110, col.R, col.G, col.B);
            var vis = new SPath { Data = geo, Stroke = new SolidColorBrush(col), StrokeThickness = s.Wd, StrokeStartLineCap = s.Hl ? PenLineCap.Flat : PenLineCap.Round, StrokeEndLineCap = s.Hl ? PenLineCap.Flat : PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round, IsHitTestVisible = false };
            var hit = new SPath { Data = geo, Stroke = Brushes.Transparent, StrokeThickness = Math.Max(14, s.Wd + 10), Tag = s };
            cv.Children.Add(hit);
            cv.Children.Add(vis);
        }
    }

    public static Geometry Geo(InkStroke s)
    {
        var p = s.P;
        var g = new StreamGeometry();
        if (p == null || p.Length < 2) return g;
        using (var c = g.Open())
        {
            c.BeginFigure(new Point(p[0], p[1]), false, false);
            int n = p.Length / 2;
            if (n == 1) c.LineTo(new Point(p[0] + 0.1, p[1] + 0.1), true, true);
            else if (s.Arrow || n == 2) c.LineTo(new Point(p[2 * (n - 1)], p[2 * (n - 1) + 1]), true, true);
            else
            {
                // smooth curve through the midpoints
                for (int i = 1; i < n - 1; i++)
                {
                    var a = new Point(p[2 * i], p[2 * i + 1]);
                    var b = new Point((p[2 * i] + p[2 * i + 2]) / 2, (p[2 * i + 1] + p[2 * i + 3]) / 2);
                    c.QuadraticBezierTo(a, b, true, true);
                }
                c.LineTo(new Point(p[^2], p[^1]), true, true);
            }
            if (s.Arrow && n >= 2)
            {
                var e = new Point(p[^2], p[^1]); var st = new Point(p[0], p[1]);
                var v = e - st; if (v.Length < 1) v = new Vector(1, 0); v.Normalize();
                double L = Math.Max(12, s.Wd * 4);
                var n1 = new Vector(-v.Y, v.X);
                var a1 = e - v * L + n1 * L * 0.55; var a2 = e - v * L - n1 * L * 0.55;
                c.BeginFigure(a1, false, false);
                c.LineTo(e, true, true);
                c.LineTo(a2, true, true);
            }
        }
        g.Freeze();
        return g;
    }

    /// <summary>Erases strokes near a point inside the card. Returns true if anything was erased.</summary>
    public bool EraseAt(Point local, double radius)
    {
        int before = It.Strokes.Count;
        It.Strokes.RemoveAll(s =>
        {
            var pen = new Pen(Brushes.Black, s.Wd + radius * 2);
            return Geo(s).StrokeContains(pen, local);
        });
        if (It.Strokes.Count != before) { Refresh(); return true; }
        return false;
    }

    /// <summary>Repositions strokes relative to the card's bounds (top left = 0,0).</summary>
    public static void Normalize(Item it)
    {
        double x0 = double.MaxValue, y0 = double.MaxValue, x1 = double.MinValue, y1 = double.MinValue;
        foreach (var s in it.Strokes)
            for (int i = 0; i + 1 < s.P.Length; i += 2)
            {
                double pad = s.Wd / 2 + (s.Arrow ? Math.Max(12, s.Wd * 4) : 0);
                x0 = Math.Min(x0, s.P[i] - pad); y0 = Math.Min(y0, s.P[i + 1] - pad);
                x1 = Math.Max(x1, s.P[i] + pad); y1 = Math.Max(y1, s.P[i + 1] + pad);
            }
        if (x0 == double.MaxValue) return;
        foreach (var s in it.Strokes)
            for (int i = 0; i + 1 < s.P.Length; i += 2) { s.P[i] -= x0; s.P[i + 1] -= y0; }
        it.X += x0; it.Y += y0;
        it.W = Math.Max(10, x1 - x0); it.H = Math.Max(10, y1 - y0);
    }

    /// <summary>Resizing: scales the strokes.</summary>
    public static void Scale(Item it, double sx, double sy)
    {
        foreach (var s in it.Strokes)
            for (int i = 0; i + 1 < s.P.Length; i += 2) { s.P[i] *= sx; s.P[i + 1] *= sy; }
    }
}
