using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace Scrapbook.Board;

/// <summary>Services the main window provides to the board.</summary>
public interface IBoardHost
{
    Notebook Book { get; }
    History Hist { get; }
    void Changed();
    void Toast(string msg, string action = null, Action act = null);
    void ShowImage(Item it);
    void Preview(Item it);
    void MoveToPage(IEnumerable<Item> items, Page target);
    bool WheelZooms { get; }
}

public enum Tool { Select, Hand, Pen, Marker, Arrow, Eraser }

/// <summary>Infinite canvas: backdrop, pattern, spiral, cards, selection, drag-and-drop, zoom.</summary>
public sealed partial class BoardView : Grid
{
    public IBoardHost Host;
    public Page Page { get; private set; }
    public readonly Canvas World = new() { ClipToBounds = false };
    readonly MatrixTransform xf = new();
    readonly BackdropView backdrop = new();
    readonly PatternLayer pattern = new();
    readonly SpiralLayer spiral = new();
    /// <summary>The spiral at the cover/page join (the main window positions it so it overlaps the cover).</summary>
    public SpiralLayer Spiral => spiral;
    readonly Canvas overlay = new() { IsHitTestVisible = true, ClipToBounds = true };
    readonly Grid ui = new();
    readonly Dictionary<string, CardView> views = new();
    public readonly List<CardView> Sel = new();
    public CardView Editing { get; private set; }
    public double Z { get; private set; } = 1;
    public double OX { get; private set; }
    public double OY { get; private set; }
    public Tool Tool { get; private set; } = Tool.Select;
    public event Action SelectionChanged, ViewChanged, ToolChanged;
    public bool IsDarkBg => Look.Backdrop(Page).Dark;
    public IEnumerable<CardView> Cards => views.Values;
    public CardView ViewOf(string id) => id != null && views.TryGetValue(id, out var v) ? v : null;

    public BoardView()
    {
        ClipToBounds = true;
        Focusable = true;
        this.FocusVisualStyle = null;
        AllowDrop = true;
        Background = Brushes.Transparent;
        World.RenderTransform = xf;
        TextOptions.SetTextFormattingMode(World, TextFormattingMode.Ideal);
        Children.Add(backdrop);
        Children.Add(pattern);
        Children.Add(World);
        Children.Add(overlay);
        Children.Add(ui);
        BuildUi();
        SizeChanged += (s, e) => { UpdateOverlay(); minimap?.InvalidateVisual(); };
        this.PreviewMouseDown += OnPreviewDown;
        this.PreviewMouseMove += OnMove;
        this.PreviewMouseUp += OnUp;
        this.PreviewMouseWheel += OnWheel;
        this.LostMouseCapture += (s, e) => { if (mode != Mode.None && Mouse.Captured == null) CancelGesture(); };
#if MAC
        PointerTouchPadGestureMagnify += (s, e) => { ZoomAt(e.GetPosition(this), Math.Max(0.2, 1 + e.Delta.X)); e.Handled = true; };   // two fingers apart
#endif
        this.DragOver += OnDragOver;
        this.Drop += OnDrop;
        KeyDown += OnKeyDown;
        KeyUp += (s, e) => { if (e.Key == Key.Space) { spaceDown = false; UpdateCursor(); } };
    }

    // =============================================================== page
    public void Load(Page p)
    {
        EndEdit();
        if (Page != null) FlushPending();
        foreach (var v in views.Values) v.Unload();
        views.Clear();
        World.Children.Clear();
        Sel.Clear();
        Page = p;
        stamp = null;
        foreach (var it in p.Items.OrderBy(i => i.Z)) AddView(it);
        ApplyStyle();
        Host?.Hist.Touch(p);
        UpdateLayout();
        if (double.IsNaN(p.ViewX) || double.IsNaN(p.ViewY)) Home(false);
        else SetView(p.Zoom, p.ViewX, p.ViewY);
        SelectionChanged?.Invoke();
        UpdateOverlay();
    }

    public void ApplyStyle()
    {
        if (Page == null) return;
        var bd = Look.Backdrop(Page);
        backdrop.Set(bd);
        pattern.Set(Look.Paper(Page), bd.PatternColor);
        spiral.Visibility = Look.Spiral(Page) ? Visibility.Visible : Visibility.Collapsed;
        spiral.Set(bd.Dark, Look.Paper(Page) == "lines", bd.MarginColor, Theme.Current.Ring);
        foreach (var v in views.Values) v.Sync();
        ApplyDiaryStamp();
        BuildDock();
        minimap?.InvalidateVisual();
    }

    public void RefreshMotion() => backdrop.UpdateTimer();

    /// <summary>Stops a running view animation (it would otherwise keep CompositionTarget.Rendering busy).</summary>
    public void StopAnimations()
    {
        if (anim == null) return;
        CompositionTarget.Rendering -= anim; anim = null;
    }
    public void RefreshBackdrop() => backdrop.ApplyFx();

    CardView AddView(Item it)
    {
        CardView v = it.Kind switch
        {
            Kind.Note => new NoteCard(this, it),
            Kind.List => new ListCard(this, it),
            Kind.Image => new ImageCard(this, it),
            Kind.Audio => new AudioCard(this, it),
            Kind.Link => new LinkCard(this, it),
            Kind.File => new FileCard(this, it),
            Kind.Video => new VideoCard(this, it),
            Kind.Heading => new HeadingCard(this, it),
            Kind.Frame => new FrameCard(this, it),
            Kind.Ink => new InkCard(this, it),
            Kind.Shape => new ShapeCard(this, it),
            Kind.Sticker => new StickerCard(this, it),
            _ => new NoteCard(this, it)
        };
        views[it.Id] = v;
        World.Children.Add(v);
        return v;
    }

    /// <summary>Change finished: record undo step + save.</summary>
    public void Commit()
    {
        if (Page == null) return;
        if (Host?.Hist.Commit(Page) == true)
        {
            Page.Modified = DateTime.Now;
            Host.Changed();
        }
        minimap?.InvalidateVisual();
        UpdateOverlay();
        UpdateLayerButtons();
    }

    /// <summary>Change that needs no undo step (e.g. an audio analysis result).</summary>
    public void Changed() => Host?.Changed();

    // =============================================================== view
    public Point ToWorld(Point s) => new((s.X - OX) / Z, (s.Y - OY) / Z);
    public Point ToScreen(Point w) => new(w.X * Z + OX, w.Y * Z + OY);
    public Point ViewCenterWorld => ToWorld(new Point(ActualWidth / 2 + (Look.Spiral(Page) ? 10 : 0), ActualHeight / 2));

    public void SetView(double z, double ox, double oy)
    {
        Z = Math.Clamp(z, 0.08, 5);
        OX = ox; OY = oy;
        xf.Matrix = new Matrix(Z, 0, 0, Z, OX, OY);
        pattern.View(Z, OX, OY);
        spiral.View(OY);
        if (Page != null) { Page.Zoom = Z; Page.ViewX = OX; Page.ViewY = OY; }
        UpdateOverlay();
        minimap?.InvalidateVisual();
        ViewChanged?.Invoke();
    }

    public void ZoomAt(Point screen, double factor)
    {
        double nz = Math.Clamp(Z * factor, 0.08, 5);
        var w = ToWorld(screen);
        SetView(nz, screen.X - w.X * nz, screen.Y - w.Y * nz);
    }

    EventHandler anim;
    public void AnimateTo(double z, double ox, double oy, int ms = 260)
    {
        if (anim != null) CompositionTarget.Rendering -= anim;
        double z0 = Z, x0 = OX, y0 = OY;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        anim = (s, e) =>
        {
            double t = Math.Min(1, sw.Elapsed.TotalMilliseconds / ms);
            double k = 1 - Math.Pow(1 - t, 3);
            // interpolate zoom logarithmically (feels more natural)
            double zz = Math.Exp(Math.Log(z0) + (Math.Log(z) - Math.Log(z0)) * k);
            // keep the target center in world space
            SetView(zz, x0 + (ox - x0) * k, y0 + (oy - y0) * k);
            if (t >= 1) { CompositionTarget.Rendering -= anim; anim = null; SetView(z, ox, oy); }
        };
        CompositionTarget.Rendering += anim;
    }

    /// <summary>The page's home view: top-left of the content, at 100%.</summary>
    public void Home(bool animate = true)
    {
        double left = Look.Spiral(Page) ? 130 : 110;
        var sb = StampBounds();
        if (views.Count == 0) { Go(1, left, sb.IsEmpty ? 50 : 50 - sb.Y, animate); return; }
        var b = ContentBounds();
        if (!sb.IsEmpty) b.Union(sb);
        double z = 1;
        if (b.Width * z > ActualWidth - left - 60) z = Math.Max(0.35, (ActualWidth - left - 60) / b.Width);
        Go(z, left - b.X * z, 60 - b.Y * z, animate);
    }

    void Go(double z, double ox, double oy, bool animate) { if (animate && IsLoaded) AnimateTo(z, ox, oy); else SetView(z, ox, oy); }

    public void Fit()
    {
        if (views.Count == 0) { Home(); return; }
        var b = ContentBounds();
        double left = Look.Spiral(Page) ? 110 : 90;
        double aw = ActualWidth - left - 40, ah = ActualHeight - 80;
        double z = Math.Clamp(Math.Min(aw / Math.Max(1, b.Width), ah / Math.Max(1, b.Height)), 0.08, 1.5);
        AnimateTo(z, left + (aw - b.Width * z) / 2 - b.X * z, 40 + (ah - b.Height * z) / 2 - b.Y * z);
    }

    public void ZoomTo(double z)
    {
        var c = new Point(ActualWidth / 2, ActualHeight / 2);
        var w = ToWorld(c);
        AnimateTo(z, c.X - w.X * z, c.Y - w.Y * z, 180);
    }

    public Rect ContentBounds()
    {
        Rect r = Rect.Empty;
        foreach (var v in views.Values) r.Union(v.Bounds());
        return r.IsEmpty ? new Rect(0, 0, 10, 10) : r;
    }

    /// <summary>Go to a card: center it, select it, flash it.</summary>
    public void FocusItem(string id, bool flash = true, string[] terms = null)
    {
        var v = ViewOf(id);
        if (v == null) return;
        UpdateLayout();
        var b = v.Bounds();
        double z = Math.Max(Z, 0.6);
        if (b.Width * z > ActualWidth * 0.8) z = ActualWidth * 0.8 / b.Width;
        if (b.Height * z > ActualHeight * 0.8) z = Math.Min(z, ActualHeight * 0.8 / b.Height);
        z = Math.Clamp(z, 0.15, 1.5);
        if (v is NoteCard { Plain: true } t && t.It.Rot == 0 && b.Height * Math.Max(z, 0.6) > ActualHeight * 0.8)
        {
            // a long text is not made small to fit: its beginning, or the words searched for
            z = Math.Clamp(Math.Min(Math.Max(Z, 0.6), ActualWidth * 0.8 / b.Width), 0.15, 1.5);
            double top = t.TopOf(terms);
            AnimateTo(z, ActualWidth / 2 - (b.X + b.Width / 2) * z, ActualHeight * (top > 0 ? 0.4 : 0.15) - (b.Y + top) * z, 380);
        }
        else AnimateTo(z, ActualWidth / 2 - (b.X + b.Width / 2) * z, ActualHeight / 2 - (b.Y + b.Height / 2) * z, 380);
        Select(new[] { v });
        if (flash) Flash(v);
    }

    void Flash(CardView v)
    {
        var a = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(1100) };
        a.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromPercent(0)));
        a.KeyFrames.Add(new LinearDoubleKeyFrame(0.35, KeyTime.FromPercent(0.25)));
        a.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromPercent(0.5)));
        a.KeyFrames.Add(new LinearDoubleKeyFrame(0.35, KeyTime.FromPercent(0.75)));
        a.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromPercent(1)));
        v.BeginAnimation(OpacityProperty, a);
    }

    // =============================================================== selection
    public void Select(IEnumerable<CardView> cards, bool add = false)
    {
        if (!add) Sel.Clear();
        foreach (var c in cards) if (!Sel.Contains(c)) Sel.Add(c);
        SelectionChanged?.Invoke();
        BuildBar();
        UpdateOverlay();
    }

    public void ClearSelection()
    {
        if (Sel.Count == 0) return;
        Sel.Clear();
        SelectionChanged?.Invoke();
        BuildBar();
        UpdateOverlay();
    }

    public void SelectAll() => Select(views.Values.ToList());

    // =============================================================== editing
    public void BeginEdit(CardView v, Point? world = null)
    {
        if (v == null || !v.CanEdit || v.It.Locked && v.It.Kind != Kind.List) { v?.Open(); return; }
        if (Editing != null && Editing != v) EndEdit();
        if (!Sel.Contains(v) || Sel.Count != 1) Select(new[] { v });
        Editing = v;
        v.BeginEdit(world);
        if (v.Editing) { BuildBar(); UpdateOverlay(); }
        else Editing = null;
    }

    public void EndEdit()
    {
        var v = Editing;
        if (v == null) return;
        Editing = null;
        bool ch = v.EndEdit();
        draftTimer?.Stop();
        // empty new note → delete
        if (v.It.Kind is Kind.Note or Kind.Heading && string.IsNullOrWhiteSpace(v.It.Text) || v.It.Kind == Kind.List && v.It.Entries.Count == 0 && string.IsNullOrWhiteSpace(v.It.Title))
        {
            RemoveCards(new[] { v });
            Commit();
            Keyboard.Focus(this);
            return;
        }
        if (ch) v.It.Modified = DateTime.Now;
        v.Sync();
        Commit();
        if (v is LinkCard lc && lc.NeedFetch) { lc.NeedFetch = false; _ = FetchLink(lc); }
        BuildBar();
        Keyboard.Focus(this);
    }

    public void CardLayoutChanged(CardView v)
    {
        Dispatcher.BeginInvoke(UpdateOverlay, System.Windows.Threading.DispatcherPriority.Background);
    }

    // =============================================================== mouse
    enum Mode { None, Pan, PressCard, DragCards, Marquee, Resize, Rotate, Ink, Erase, RightPress, Layer }
    Mode mode;
    Point downScreen, lastScreen;
    CardView pressCard;
    DependencyObject pressSrc;
    bool pressWasSelected;
    readonly Dictionary<CardView, Point> dragStart = new();
    Rect marquee;
    List<CardView> marqueeBase;
    bool spaceDown;
    // resizing
    Item rsOrig;
    Point rsTL;
    double rsFont;

    bool InUi(DependencyObject d)
    {
        for (; d != null; d = U.Up(d))
        {
            if (d == ui) return true;
            if (d == overlay) return true;
            if (d == World || d == this) return false;
        }
        return true; // popup etc.
    }

    CardView CardFrom(DependencyObject d)
    {
        for (; d != null && d != World; d = U.Up(d))
            if (d is CardView c) return c;
        return null;
    }

    void OnPreviewDown(object sender, MouseButtonEventArgs e)
    {
        var src = e.OriginalSource as DependencyObject;
        if (InUi(src)) return;
        var sp = e.GetPosition(this);
        downScreen = lastScreen = sp;
        var card = CardFrom(src);

        // panning: middle button, space+left, hand tool
        if (e.ChangedButton == MouseButton.Middle || e.ChangedButton == MouseButton.Left && (spaceDown || Tool == Tool.Hand))
        {
            StartMode(Mode.Pan); e.Handled = true; return;
        }
        if (e.ChangedButton == MouseButton.Right)
        {
            if (card != null && card.Editing) return; // text context menu
            StartMode(Mode.RightPress); pressCard = card; e.Handled = true; return;
        }
        if (e.ChangedButton != MouseButton.Left) return;

        if (Tool is Tool.Pen or Tool.Marker or Tool.Arrow)
        {
            EndEdit(); ClearSelection();
            StartInk(ToWorld(sp)); StartMode(Mode.Ink); e.Handled = true; return;
        }
        if (Tool == Tool.Eraser)
        {
            EndEdit(); ClearSelection();
            erased.Clear();
            EraseAt(ToWorld(sp)); StartMode(Mode.Erase); e.Handled = true; return;
        }

        // nothing typed yet: the caret goes where the click was
        if (Writing is { Fresh: true } && card is null or FrameCard) { e.Handled = true; Write(ToWorld(sp)); return; }

        if (card != null)
        {
            if (card.Editing) return;                  // click inside text
            if (card.IsInteractive(src)) return;       // play button, checkbox...
            e.Handled = true;
            if (Editing != null) EndEdit();
            Keyboard.Focus(this);
            if (e.ClickCount == 2)
            {
                if (card is InkCard inkd && SplitStroke(inkd, src)) return;
                if (card.CanEdit && card is not (LinkCard or FileCard) && !(card is ImageCard ic && ic.It.Style is not (null or "polaroid"))) BeginEdit(card, ToWorld(sp));
                else card.Open();
                return;
            }
            bool mod = (Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Shift)) != 0;
            pressWasSelected = Sel.Count == 1 && Sel[0] == card;
            if (mod)
            {
                if (Sel.Contains(card)) { Sel.Remove(card); SelectionChanged?.Invoke(); BuildBar(); UpdateOverlay(); return; }
                Select(new[] { card }, add: true);
            }
            else if (!Sel.Contains(card)) Select(new[] { card });
            pressCard = card;
            pressSrc = src;
            StartMode(Mode.PressCard);
            return;
        }

        // empty area
        e.Handled = true;
        if (Editing != null) { EndEdit(); }
        Keyboard.Focus(this);
        if (e.ClickCount == 2)
        {
            var w = ToWorld(sp);
            var it = NewItem(Kind.Note, w, centered: false);
            var v = AddItem(it, commit: false);
            BeginEdit(v);
            return;
        }
        marqueeBase = (Keyboard.Modifiers & ModifierKeys.Shift) != 0 ? Sel.ToList() : new List<CardView>();
        if (marqueeBase.Count == 0) ClearSelection();
        marquee = new Rect(sp, sp);
        StartMode(Mode.Marquee);
    }

    void StartMode(Mode m)
    {
        mode = m;
        CaptureMouse();
        if (m is Mode.Pan) Cursor = Cursors.ScrollAll;
    }

    void OnMove(object sender, MouseEventArgs e)
    {
        if (mode == Mode.None) return;
        var sp = e.GetPosition(this);
        var d = sp - lastScreen;
        switch (mode)
        {
            case Mode.Pan:
                SetView(Z, OX + d.X, OY + d.Y);
                break;
            case Mode.RightPress:
                if ((sp - downScreen).Length > 4) { mode = Mode.Pan; Cursor = Cursors.ScrollAll; SetView(Z, OX + (sp - downScreen).X, OY + (sp - downScreen).Y); }
                break;
            case Mode.PressCard:
                if ((sp - downScreen).Length > 3)
                {
                    if (Sel.Any(c => !c.It.Locked)) BeginDrag();
                    else mode = Mode.None;
                }
                break;
            case Mode.DragCards:
                DoDrag(sp);
                break;
            case Mode.Marquee:
                marquee = new Rect(downScreen, sp);
                var wr = new Rect(ToWorld(marquee.TopLeft), ToWorld(marquee.BottomRight));
                var hit = views.Values.Where(v => wr.IntersectsWith(v.Bounds()) && !(v.It.Kind == Kind.Frame && !wr.Contains(v.Bounds()))).ToList();
                Sel.Clear(); Sel.AddRange(marqueeBase); foreach (var h in hit) if (!Sel.Contains(h)) Sel.Add(h);
                UpdateOverlay();
                break;
            case Mode.Resize:
                DoResize(sp);
                break;
            case Mode.Rotate:
                DoRotate(sp);
                break;
            case Mode.Ink:
                InkMove(ToWorld(sp));
                break;
            case Mode.Erase:
                EraseAt(ToWorld(sp));
                break;
            case Mode.Layer:
                LayerTo(sp.Y);
                break;
        }
        lastScreen = sp;
    }

    void OnUp(object sender, MouseButtonEventArgs e)
    {
        if (mode == Mode.None) return;
        var m = mode;
        mode = Mode.None;
        ReleaseMouseCapture();
        UpdateCursor();
        guides.Clear();
        var sp = e.GetPosition(this);
        switch (m)
        {
            case Mode.PressCard:
                // a click on one stroke of a selected multi-stroke drawing: select just that stroke
                if (pressWasSelected && pressCard is InkCard ink && Sel.Count == 1 && SplitStroke(ink, pressSrc)) break;
                // second click on the selected card: edit
                if (pressWasSelected && pressCard != null && pressCard.CanEdit && Sel.Count == 1 && !pressCard.It.Locked
                    && !(pressCard is ImageCard) && !(pressCard is FrameCard))
                    BeginEdit(pressCard, ToWorld(sp));
                break;
            case Mode.DragCards:
                foreach (var v in dragStart.Keys) { v.It.Modified = DateTime.Now; v.Lift(false); }
                dragStart.Clear();
                Commit();
                break;
            case Mode.Marquee:
                SelectionChanged?.Invoke();
                BuildBar();
                break;
            case Mode.Resize:
            case Mode.Rotate:
                if (Sel.Count == 1) { var v = Sel[0]; if (v is InkCard) { InkCard.Normalize(v.It); v.Sync(); } v.It.Modified = DateTime.Now; }
                Commit();
                break;
            case Mode.Ink:
                EndInk();
                break;
            case Mode.Erase:
                foreach (var v in erased.ToList()) if (views.ContainsValue(v)) { InkCard.Normalize(v.It); v.Sync(); }
                erased.Clear();
                Commit();
                break;
            case Mode.Layer:
                EndLayer();
                break;
            case Mode.RightPress:
                ContextMenuAt(sp, pressCard);
                break;
        }
        pressCard = null;
        UpdateOverlay();
    }

    void CancelGesture()
    {
        var m = mode;
        mode = Mode.None;
        if (m == Mode.Ink) EndInk();
        foreach (var v in dragStart.Keys) v.Lift(false);
        if (m is Mode.DragCards or Mode.Resize or Mode.Rotate or Mode.Erase) Commit();
        if (m == Mode.Layer) EndLayer();
        guides.Clear();
        UpdateCursor();
        UpdateOverlay();
    }

    void UpdateCursor()
    {
        Cursor = spaceDown || Tool == Tool.Hand ? U.PointingHand : Tool is Tool.Pen or Tool.Marker or Tool.Arrow ? Cursors.Pen : Tool == Tool.Eraser ? Cursors.Cross : null;
    }

    void OnWheel(object sender, MouseWheelEventArgs e)
    {
        if (InUi(e.OriginalSource as DependencyObject)) return;
        e.Handled = true;
        var sp = e.GetPosition(this);
        bool zoom = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
        if (Host?.WheelZooms == true) zoom = !zoom;
        if (zoom) { ZoomAt(sp, Math.Pow(1.0015, e.Delta)); return; }
#if MAC
        SetView(Z, OX + e.PanX, OY + e.PanY);   // two fingers move the page in every direction
#else
        if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0) SetView(Z, OX + e.Delta * 0.8, OY);
        else SetView(Z, OX, OY + e.Delta * 0.8);
#endif
    }

    // =============================================================== dragging + snapping
    readonly List<(Point a, Point b)> guides = new();
    List<Rect> snapTargets;

    void BeginDrag()
    {
        mode = Mode.DragCards;
        dragStart.Clear();
        var moving = Sel.Where(c => !c.It.Locked).ToList();
        // moving a frame brings its contents along
        foreach (var f in moving.Where(c => c.It.Kind == Kind.Frame).ToList())
        {
            var fb = f.Bounds();
            foreach (var v in views.Values)
                if (!moving.Contains(v) && !v.It.Locked && v.It.Kind != Kind.Frame && fb.Contains(v.Center)) moving.Add(v);
        }
        foreach (var v in moving) { dragStart[v] = new Point(v.It.X, v.It.Y); v.Lift(true); }
        var vis = new Rect(ToWorld(new Point(0, 0)), ToWorld(new Point(ActualWidth, ActualHeight)));
        vis.Inflate(vis.Width, vis.Height);
        snapTargets = views.Values.Where(v => !dragStart.ContainsKey(v) && v.It.Rot == 0 && v.It.Kind != Kind.Ink).Select(v => v.Bounds()).Where(b => vis.IntersectsWith(b)).ToList();
        UpdateOverlay();
    }

    void DoDrag(Point sp)
    {
        var d = (sp - downScreen) / Z;
        guides.Clear();
        if ((Keyboard.Modifiers & ModifierKeys.Alt) == 0 && pressCard != null && dragStart.ContainsKey(pressCard) && pressCard.It.Rot == 0)
        {
            var s0 = dragStart[pressCard];
            var sz = pressCard.Sz;
            double tol = 7 / Z;
            double bestX = tol, bestY = tol, adjX = 0, adjY = 0;
            Rect? gx = null, gy = null; double gxv = 0, gyv = 0;
            double[] mx = { s0.X + d.X, s0.X + d.X + sz.Width / 2, s0.X + d.X + sz.Width };
            double[] my = { s0.Y + d.Y, s0.Y + d.Y + sz.Height / 2, s0.Y + d.Y + sz.Height };
            foreach (var t in snapTargets)
            {
                double[] tx = { t.Left, t.Left + t.Width / 2, t.Right };
                double[] ty = { t.Top, t.Top + t.Height / 2, t.Bottom };
                foreach (var a in mx) foreach (var b in tx) if (Math.Abs(b - a) < bestX) { bestX = Math.Abs(b - a); adjX = b - a; gx = t; gxv = b; }
                foreach (var a in my) foreach (var b in ty) if (Math.Abs(b - a) < bestY) { bestY = Math.Abs(b - a); adjY = b - a; gy = t; gyv = b; }
            }
            d = new Vector(d.X + adjX, d.Y + adjY);
            if (gx is Rect rx)
            {
                double y0 = Math.Min(rx.Top, s0.Y + d.Y), y1 = Math.Max(rx.Bottom, s0.Y + d.Y + sz.Height);
                guides.Add((new Point(gxv, y0 - 10), new Point(gxv, y1 + 10)));
            }
            if (gy is Rect ry)
            {
                double x0 = Math.Min(ry.Left, s0.X + d.X), x1 = Math.Max(ry.Right, s0.X + d.X + sz.Width);
                guides.Add((new Point(x0 - 10, gyv), new Point(x1 + 10, gyv)));
            }
            // text stays on the lines of the page
            if (pressCard is NoteCard { Plain: true } && Ruled)
            {
                d.Y = Math.Round((s0.Y + d.Y) / PageText.Row) * PageText.Row - s0.Y;
                if (gy != null) guides.RemoveAt(guides.Count - 1);
            }
        }
        foreach (var (v, p) in dragStart)
        {
            v.It.X = Math.Round(p.X + d.X, 1);
            v.It.Y = Math.Round(p.Y + d.Y, 1);
            Canvas.SetLeft(v, v.It.X);
            Canvas.SetTop(v, v.It.Y);
        }
        UpdateOverlay();
    }

    // =============================================================== resize + rotate
    void BeginResize(CardView v)
    {
        rsOrig = v.It.Clone(false);
        var sz = v.Sz;
        rsOrig.W = sz.Width; rsOrig.H = sz.Height;
        rsTL = v.Corners()[0];
        rsFont = v.It.FontSize > 0 ? v.It.FontSize : 34;
        StartMode(Mode.Resize);
        downScreen = lastScreen = Mouse.GetPosition(this);
    }

    void DoResize(Point sp)
    {
        if (Sel.Count != 1) return;
        var v = Sel[0];
        var it = v.It;
        var d = (sp - downScreen) / Z;
        double a = -it.Rot * Math.PI / 180;
        double lx = d.X * Math.Cos(a) - d.Y * Math.Sin(a), ly = d.X * Math.Sin(a) + d.Y * Math.Cos(a);
        double w = Math.Max(v.MinW, rsOrig.W + lx);
        double h = Math.Max(v.MinH, rsOrig.H + ly);
        bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
        if (v is HeadingCard)
        {
            double k = Math.Max(0.2, w / rsOrig.W);
            it.FontSize = Math.Clamp(Math.Round(rsFont * k), 12, 220);
            v.Refresh();
            v.UpdateLayout();
            w = v.ActualWidth; h = v.ActualHeight;
            it.H = Math.Round(h, 1);
        }
        else if (v is NoteCard { Plain: true })
        {
            // the width is chosen, the height follows the text
            it.W = Math.Round(w, 1);
            v.SyncPos(); v.UpdateLayout();
            h = v.ActualHeight;
        }
        else if (v.KeepAspect != shift || v is InkCard && !shift)
        {
            double k = Math.Max(w / rsOrig.W, h / rsOrig.H);
            if (v is ImageCard)
            {
                // keep the photo's aspect ratio; the frame margin is computed separately
                var path = Store.PathOf(it);
                var px = U.ImageSize(path ?? "");
                var fs = ImageCard.FitSize(it, px.IsEmpty ? new Size(rsOrig.W, rsOrig.H) : px, Math.Max(v.MinW, rsOrig.W * k));
                w = fs.Width; h = fs.Height;
            }
            else { w = Math.Max(v.MinW, rsOrig.W * k); h = Math.Max(v.MinH, rsOrig.H * k); }
        }
        if (v is InkCard)
        {
            InkCard.Scale(it, w / it.W, h / it.H);
        }
        it.W = Math.Round(w, 1);
        if (v.FixedHeight || v is InkCard) it.H = Math.Round(h, 1);
        else if (v is not HeadingCard) it.H = Math.Max(v.MinH, Math.Round(h, 1));
        // on a rotated card, keep the top-left corner in place
        double ra = it.Rot * Math.PI / 180;
        double cx = rsTL.X + (w / 2) * Math.Cos(ra) - (h / 2) * Math.Sin(ra);
        double cy = rsTL.Y + (w / 2) * Math.Sin(ra) + (h / 2) * Math.Cos(ra);
        it.X = Math.Round(cx - w / 2, 1); it.Y = Math.Round(cy - h / 2, 1);
        v.SyncPos();
        if (v is ImageCard or LinkCard or InkCard) v.Refresh();
        UpdateOverlay();
    }

    void BeginRotate(CardView v)
    {
        StartMode(Mode.Rotate);
        downScreen = lastScreen = Mouse.GetPosition(this);
    }

    void DoRotate(Point sp)
    {
        if (Sel.Count != 1) return;
        var v = Sel[0];
        var c = ToScreen(v.Center);
        double ang = Math.Atan2(sp.Y - c.Y, sp.X - c.X) * 180 / Math.PI + 90;
        if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0) ang = Math.Round(ang / 15) * 15;
        else if (Math.Abs(Norm(ang)) < 2.5) ang = 0;
        v.It.Rot = Math.Round(Norm(ang), 1);
        v.SyncPos();
        UpdateOverlay();
    }

    static double Norm(double a) { a %= 360; if (a > 180) a -= 360; if (a < -180) a += 360; return a; }

    // =============================================================== overlay (selection outline, handles)
    public void UpdateOverlay()
    {
        overlay.Children.Clear();
        var acc = (Brush)Application.Current.Resources["C.Accent"] ?? Brushes.Orange;
        if (mode == Mode.Marquee)
        {
            var r = new Rectangle { Width = Math.Abs(marquee.Width), Height = Math.Abs(marquee.Height), Stroke = acc, StrokeThickness = 1, Fill = new SolidColorBrush(Color.FromArgb(28, 120, 160, 255)), StrokeDashArray = { 4, 3 } };
            Canvas.SetLeft(r, marquee.X); Canvas.SetTop(r, marquee.Y);
            overlay.Children.Add(r);
        }
        foreach (var (a, b) in guides)
        {
            var l = new Line { X1 = ToScreen(a).X, Y1 = ToScreen(a).Y, X2 = ToScreen(b).X, Y2 = ToScreen(b).Y, Stroke = Pal.Br("#E5483F"), StrokeThickness = 1, StrokeDashArray = { 3, 3 } };
            overlay.Children.Add(l);
        }
        if (inkPreview != null) { }
        bool busy = mode is Mode.DragCards or Mode.Pan or Mode.Marquee or Mode.Rotate or Mode.Resize;
        foreach (var v in Sel)
        {
            if (!views.ContainsValue(v)) continue;
            var cs = v.Corners().Select(ToScreen).ToArray();
            var pg = new Polygon { Points = new PointCollection(cs), Stroke = acc, StrokeThickness = v == Editing ? 1 : 1.6, IsHitTestVisible = false };
            if (v.It.Locked) pg.StrokeDashArray = new DoubleCollection { 4, 3 };
            if (v == Editing) pg.Opacity = 0.5;
            if (v == Writing) continue;   // writing on the page: no frame around it
            overlay.Children.Add(pg);
        }
        if (Sel.Count == 1 && Editing == null && !Sel[0].It.Locked && mode != Mode.DragCards && views.ContainsValue(Sel[0]))
        {
            var v = Sel[0];
            var cs = v.Corners().Select(ToScreen).ToArray();
            // resize handle (bottom right)
            // plain text: on the right edge, where it can be seen however long the text is
            bool side = v is NoteCard { Plain: true } && v.It.Rot == 0;
            var h = Handle(acc, side ? Cursors.SizeWE : Cursors.SizeNWSE, side ? Loc.T("board.resizeText") : Loc.T("board.resize"));
            h.MouseLeftButtonDown += (s, e) => { e.Handled = true; BeginResize(v); };
            Place(h, side ? new Point(cs[1].X, Math.Clamp((Math.Max(cs[1].Y, 0) + Math.Min(cs[2].Y, ActualHeight)) / 2, cs[1].Y, cs[2].Y)) : cs[2]);
            if (v.CanRotate)
            {
                var top = new Point((cs[0].X + cs[1].X) / 2, (cs[0].Y + cs[1].Y) / 2);
                var dir = top - new Point((cs[2].X + cs[3].X) / 2, (cs[2].Y + cs[3].Y) / 2);
                if (dir.Length > 0.1) dir.Normalize(); else dir = new Vector(0, -1);
                var knobP = top + dir * 26;
                overlay.Children.Add(new Line { X1 = top.X, Y1 = top.Y, X2 = knobP.X, Y2 = knobP.Y, Stroke = acc, StrokeThickness = 1.2, IsHitTestVisible = false });
                var r = Handle(acc, Cursors.Hand, Loc.T("board.rotate"), round: true);
                r.Child = Icons.Get("rotate", 10, 2.4, acc);
                r.MouseLeftButtonDown += (s, e) => { e.Handled = true; BeginRotate(v); };
                Place(r, knobP);
            }
        }
        if (!busy) DrawRail(acc);
        if (Sel.Count > 1 && !busy)
        {
            Rect u = Rect.Empty;
            foreach (var v in Sel) u.Union(v.Bounds());
            var a = ToScreen(u.TopLeft); var b = ToScreen(u.BottomRight);
            var rr = new Rectangle { Width = b.X - a.X + 12, Height = b.Y - a.Y + 12, Stroke = acc, StrokeThickness = 1, StrokeDashArray = { 5, 4 }, Opacity = 0.7, IsHitTestVisible = false, RadiusX = 6, RadiusY = 6 };
            Canvas.SetLeft(rr, a.X - 6); Canvas.SetTop(rr, a.Y - 6);
            overlay.Children.Add(rr);
        }
        PositionBar(busy);
    }

    Border Handle(Brush acc, Cursor cur, string tip, bool round = false)
    {
        return new Border
        {
            Width = round ? 20 : 14, Height = round ? 20 : 14, CornerRadius = new CornerRadius(round ? 10 : 4), Background = Brushes.White, BorderBrush = acc, BorderThickness = new Thickness(2),
            Cursor = cur, ToolTip = tip, Effect = CardView.ShadowSoft
        };
    }

    void Place(FrameworkElement e, Point p)
    {
        Canvas.SetLeft(e, p.X - e.Width / 2);
        Canvas.SetTop(e, p.Y - e.Height / 2);
        overlay.Children.Add(e);
    }

    /// <summary>Combined on-screen bounds of the selection.</summary>
    public Rect SelScreenBounds()
    {
        Rect u = Rect.Empty;
        foreach (var v in Sel) if (views.ContainsValue(v)) u.Union(v.Bounds());
        if (u.IsEmpty) return u;
        return new Rect(ToScreen(u.TopLeft), ToScreen(u.BottomRight));
    }

    // =============================================================== keyboard
    public void SetSpace(bool down) { spaceDown = down; UpdateCursor(); }

    void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (Editing != null) return;
        HandleKey(e);
    }

    /// <summary>Also called from the window level (while the board has focus).</summary>
    public void HandleKey(KeyEventArgs e)
    {
        var mods = Keyboard.Modifiers;
        bool ctrl = (mods & ModifierKeys.Control) != 0, shift = (mods & ModifierKeys.Shift) != 0;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if ((mods & ModifierKeys.Alt) != 0 && key is Key.Up or Key.Down && Sel.Count > 0)
        {
            int dir = key == Key.Up ? 1 : -1;
            if (shift) ToFront(dir > 0); else StepLayer(dir);
            e.Handled = true; return;
        }
        switch (key)
        {
            case Key.Space when !e.IsRepeat || !spaceDown: SetSpace(true); e.Handled = true; return;
            case Key.Space: e.Handled = true; return;
            case Key.Delete:
            case Key.Back:
                if (Sel.Count > 0) { DeleteCards(Sel.ToList()); e.Handled = true; }
                return;
            case Key.Escape:
                if (Tool != Tool.Select) SetTool(Tool.Select);
                else ClearSelection();
                e.Handled = true; return;
            case Key.Enter:
            case Key.F2:
                if (Sel.Count == 1) { BeginEdit(Sel[0]); e.Handled = true; }
                return;
            case Key.Left: case Key.Right: case Key.Up: case Key.Down:
                if (Sel.Count == 0) { double st = shift ? 400 : 80; SetView(Z, OX + (key == Key.Left ? st : key == Key.Right ? -st : 0), OY + (key == Key.Up ? st : key == Key.Down ? -st : 0)); e.Handled = true; return; }
                Nudge(key == Key.Left ? -1 : key == Key.Right ? 1 : 0, key == Key.Up ? -1 : key == Key.Down ? 1 : 0, shift ? 10 : 1);
                e.Handled = true; return;
        }
        if (ctrl)
        {
            switch (key)
            {
                case Key.A: SelectAll(); e.Handled = true; break;
                case Key.D: Duplicate(); e.Handled = true; break;
                case Key.C: CopySel(false); e.Handled = true; break;
                case Key.X: CopySel(true); e.Handled = true; break;
                case Key.V: Paste(null); e.Handled = true; break;
                case Key.Z: if (shift) Redo(); else Undo(); e.Handled = true; break;
                case Key.Y: Redo(); e.Handled = true; break;
                case Key.D0: Home(); e.Handled = true; break;
                case Key.D1: ZoomTo(1); e.Handled = true; break;
                case Key.D9: Fit(); e.Handled = true; break;
                case Key.OemPlus: case Key.Add: ZoomTo(Math.Min(5, Z * 1.25)); e.Handled = true; break;
                case Key.OemMinus: case Key.Subtract: ZoomTo(Math.Max(0.08, Z / 1.25)); e.Handled = true; break;
                case Key.G: if (Sel.Count > 0) { WrapInFrame(); e.Handled = true; } break;
                case Key.B: if (Sel.Count > 0) { ToggleStar(); e.Handled = true; } break;
            }
            return;
        }
        if (mods != ModifierKeys.None) return;
        switch (key)
        {
            case Key.N: AddAtCenter(Kind.Note); e.Handled = true; break;
            case Key.W: Write(); e.Handled = true; break;
            case Key.L: AddAtCenter(Kind.List); e.Handled = true; break;
            case Key.T: AddAtCenter(Kind.Heading); e.Handled = true; break;
            case Key.P: SetTool(Tool == Tool.Pen ? Tool.Select : Tool.Pen); e.Handled = true; break;
            case Key.E: SetTool(Tool == Tool.Eraser ? Tool.Select : Tool.Eraser); e.Handled = true; break;
            case Key.V: SetTool(Tool.Select); e.Handled = true; break;
            case Key.H: SetTool(Tool == Tool.Hand ? Tool.Select : Tool.Hand); e.Handled = true; break;
            case Key.D1: case Key.D2: case Key.D3: case Key.D4: case Key.D5:
                if (Sel.Count > 0) { SetRating(key - Key.D0); e.Handled = true; }
                break;
            case Key.D0: if (Sel.Count > 0) { SetRating(0); e.Handled = true; } break;
        }
    }

    void Nudge(int dx, int dy, double step)
    {
        foreach (var v in Sel.Where(c => !c.It.Locked)) { v.It.X += dx * step; v.It.Y += dy * step; v.SyncPos(); }
        nudgeTimer ??= new System.Windows.Threading.DispatcherTimer(TimeSpan.FromMilliseconds(500), System.Windows.Threading.DispatcherPriority.Background, (s, e) => { nudgeTimer.Stop(); Commit(); }, Dispatcher);
        nudgeTimer.Stop(); nudgeTimer.Start();
        UpdateOverlay();
    }
    System.Windows.Threading.DispatcherTimer nudgeTimer;

    public void SetTool(Tool t)
    {
        if (t != Tool.Select) { EndEdit(); if (t != Tool.Hand) ClearSelection(); }
        Tool = t;
        UpdateCursor();
        BuildDock();
        ToolChanged?.Invoke();
    }

    // =============================================================== undo
    /// <summary>Write pending delayed commits (arrow keys, layering) to undo history right away.</summary>
    void FlushPending()
    {
        if (nudgeTimer?.IsEnabled == true) { nudgeTimer.Stop(); Commit(); }
        if (layerTimer?.IsEnabled == true) { layerTimer.Stop(); Commit(); }
    }

    // while writing, first the text's own steps
    public void Undo() { if (Writing is { CanUndoText: true } w) { w.UndoText(); return; } EndEdit(); FlushPending(); var items = Host?.Hist.Undo(Page); if (items != null) ApplyItems(items); }
    public void Redo() { if (Writing is { CanRedoText: true } w) { w.RedoText(); return; } EndEdit(); FlushPending(); var items = Host?.Hist.Redo(Page); if (items != null) ApplyItems(items); }
    public bool CanUndo => Writing?.CanUndoText == true || Host?.Hist.CanUndo(Page) == true;
    public bool CanRedo => Writing?.CanRedoText == true || Host?.Hist.CanRedo(Page) == true;

    void ApplyItems(List<Item> items)
    {
        var selIds = Sel.Select(s => s.It.Id).ToHashSet();
        var old = views.ToDictionary(k => k.Key, k => k.Value);
        var keep = new HashSet<string>();
        for (int i = 0; i < items.Count; i++)
        {
            var it = items[i];
            if (old.TryGetValue(it.Id, out var v) && System.Text.Json.JsonSerializer.Serialize(v.It, Json.Opt) == System.Text.Json.JsonSerializer.Serialize(it, Json.Opt))
            {
                items[i] = v.It; keep.Add(it.Id);
            }
        }
        foreach (var (id, v) in old)
            if (!keep.Contains(id)) { v.Unload(); World.Children.Remove(v); views.Remove(id); }
        Page.Items = items;
        foreach (var it in items) if (!keep.Contains(it.Id)) AddView(it);
        // undone deletions are removed from the trash
        var ids = items.Select(i => i.Id).ToHashSet();
        Host?.Book.Trash.RemoveAll(t => ids.Contains(t.Item?.Id));
        Sel.Clear();
        foreach (var id in selIds) if (views.TryGetValue(id, out var v)) Sel.Add(v);
        Page.Modified = DateTime.Now;
        Host?.Changed();
        SelectionChanged?.Invoke();
        BuildBar();
        UpdateLayout();
        UpdateOverlay();
        minimap?.InvalidateVisual();
    }
}
