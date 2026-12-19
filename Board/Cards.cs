using SPath = System.Windows.Shapes.Path;
using System.Windows.Documents;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace Scrapbook.Board;

/// <summary>View of a card on the board. Displays the model (Item) and writes changes back to it.</summary>
public abstract class CardView : Grid
{
    public readonly Item It;
    public readonly BoardView B;
    protected readonly Border body = new();
    readonly RotateTransform rot = new();
    readonly StackPanel foot = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Left, IsHitTestVisible = false, Margin = new Thickness(2, 0, 0, -28), Height = 23 };
    readonly Border starBadge, lockBadge;
    readonly Border ambient;
    readonly BlurEffect ambientBlur;
    readonly TranslateTransform lift = new();
    const double AmbLight = 0.42, AmbDark = 0.78;
    public bool Editing { get; protected set; }

    public static readonly DropShadowEffect ShadowFx = Frz(new DropShadowEffect { BlurRadius = 5, ShadowDepth = 1.8, Direction = 270, Opacity = 0.40, RenderingBias = RenderingBias.Performance });
    public static readonly DropShadowEffect ShadowFxDark = Frz(new DropShadowEffect { BlurRadius = 8, ShadowDepth = 2, Direction = 270, Opacity = 0.55, RenderingBias = RenderingBias.Performance });
    public static readonly DropShadowEffect ShadowSoft = Frz(new DropShadowEffect { BlurRadius = 10, ShadowDepth = 2, Direction = 280, Opacity = 0.22, RenderingBias = RenderingBias.Performance });
    static DropShadowEffect Frz(DropShadowEffect e) { e.Freeze(); return e; }

    protected CardView(BoardView b, Item it)
    {
        B = b; It = it;
        RenderTransformOrigin = new Point(0.5, 0.5);
        RenderTransform = rot;
        // ambient shadow (wide, soft, slightly lower): makes the card look lifted off the paper
        ambientBlur = new BlurEffect { Radius = 20, RenderingBias = RenderingBias.Performance };
        ambient = new Border { Background = Brushes.Black, IsHitTestVisible = false, Margin = new Thickness(-3, 6, -3, -14), Effect = ambientBlur, RenderTransform = lift };
        Children.Add(ambient);
        Children.Add(body);
        Children.Add(foot);
        starBadge = new Border
        {
            Width = 24, Height = 24, CornerRadius = new CornerRadius(12), Background = Pal.Br("#F5B82E"), BorderBrush = Pal.Br("#FFFDF5"), BorderThickness = new Thickness(2),
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, -10, -10, 0),
            Child = Icons.Get("star", 13, 1.2, Pal.Br("#FFFFFF"), fill: true), IsHitTestVisible = false, Effect = ShadowSoft, Visibility = Visibility.Collapsed
        };
        Children.Add(starBadge);
        Panel.SetZIndex(starBadge, 5);
        // locked: small padlock badge on the top-left corner
        lockBadge = new Border
        {
            Width = 22, Height = 22, CornerRadius = new CornerRadius(11), Background = Pal.Br("#5B6475"), BorderBrush = Pal.Br("#FFFDF5"), BorderThickness = new Thickness(2),
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(-9, -9, 0, 0),
            Child = Icons.Get("lock", 11, 2.2, Pal.Br("#FFFFFF")), IsHitTestVisible = false, Effect = ShadowSoft, Visibility = Visibility.Collapsed,
            ToolTip = Loc.T("card.locked")
        };
        Children.Add(lockBadge);
        Panel.SetZIndex(lockBadge, 5);
        Focusable = false;
        Build();
        Sync();
    }

    // ---- per-kind behavior
    public virtual bool FixedHeight => true;
    public virtual bool AutoWidth => false;
    public virtual bool KeepAspect => false;
    public virtual double MinW => 80;
    public virtual double MinH => 40;
    public virtual bool CanEdit => false;
    public virtual bool CanRotate => true;
    /// <summary>Height follows the text entirely (heading/label): the stored height is not used.</summary>
    public virtual bool SizeToText => false;
    protected virtual bool HasShadow => true;
    static readonly Brush edgeLight = Pal.Br("#1E000000");
    /// <summary>Wide ambient shadow (rectangular cards).</summary>
    protected virtual bool HasAmbient => HasShadow;

    protected abstract void Build();
    /// <summary>Applies the model's content to the view.</summary>
    public virtual void Refresh() { }
    public virtual void BeginEdit(Point? world) { }
    /// <summary>Ends editing; returns true if the model changed.</summary>
    public virtual bool EndEdit() { Editing = false; return false; }
    /// <summary>Double-click (on non-editable cards): open/enlarge.</summary>
    public virtual void Open() { }
    /// <summary>Does this click belong to the card's own control (so don't start a drag)?</summary>
    public virtual bool IsInteractive(DependencyObject src) => false;
    public virtual void Unload() { }

    /// <summary>Tests: is the lock badge shown?</summary>
    public bool LockBadgeShown => lockBadge.Visibility == Visibility.Visible;

    public void Sync()
    {
        SyncPos();
        bool dark = B.IsDarkBg;
        body.Effect = HasShadow ? (dark ? ShadowFxDark : ShadowFx) : null;
        TextElement.SetFontFamily(body, U.Body);
        starBadge.Visibility = It.Star ? Visibility.Visible : Visibility.Collapsed;
        lockBadge.Visibility = It.Locked ? Visibility.Visible : Visibility.Collapsed;
        BuildFoot();
        Refresh();
        ambient.Visibility = HasAmbient ? Visibility.Visible : Visibility.Collapsed;
        ambient.CornerRadius = body.CornerRadius;
        ambient.Opacity = dark ? AmbDark : AmbLight;
        // on a light backdrop an edge line sets the card apart
        if (HasAmbient && body.BorderThickness.Left == 0 || body.BorderBrush == edgeLight || body.BorderBrush == null)
        {
            body.BorderBrush = HasAmbient && !dark ? edgeLight : null;
            body.BorderThickness = HasAmbient && !dark ? new Thickness(0.8) : new Thickness(0);
        }
    }

    public void SyncPos()
    {
        Canvas.SetLeft(this, It.X);
        Canvas.SetTop(this, It.Y);
        Width = AutoWidth ? double.NaN : It.W;
        if (FixedHeight) { Height = It.H; MinHeight = 0; }
        else { Height = double.NaN; MinHeight = SizeToText ? 0 : It.H; }
        rot.Angle = It.Rot;
        Panel.SetZIndex(this, It.Kind == Kind.Frame ? It.Z - 1_000_000 : It.Z);
    }

    void BuildFoot()
    {
        foot.Children.Clear();
        bool dark = B.IsDarkBg;
        if (It.Rating > 0)
        {
            // small badge: outlined, bright stars
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            for (int i = 1; i <= 5; i++) sp.Children.Add(Star(i <= It.Rating, 15));
            foot.Children.Add(new Border
            {
                Child = sp, CornerRadius = new CornerRadius(11), Padding = new Thickness(6, 2, 6, 2), Margin = new Thickness(0, 0, 8, 0),
                Background = Pal.Br(dark ? "#E62A2D3A" : "#F2FFFDF7"), BorderBrush = Pal.Br(dark ? "#33FFFFFF" : "#22000000"), BorderThickness = new Thickness(1), Effect = ShadowSoft
            });
        }
        if (It.Remind is DateTime rem && !It.RemindDone)
        {
            bool late = rem <= DateTime.Now;
            var chip = new StackPanel { Orientation = Orientation.Horizontal };
            chip.Children.Add(Icons.Get(It.Repeat != null ? "refresh" : "alarm", 12, 2, Pal.Br("#FFFFFF")));
            chip.Children.Add(new TextBlock { Text = Reminders.When(rem, DateTime.Now), FontSize = 11.5, Foreground = Pal.Br("#FFFFFF"), Margin = new Thickness(5, 0, 0, 0), FontWeight = FontWeights.SemiBold });
            foot.Children.Add(new Border { CornerRadius = new CornerRadius(9), Padding = new Thickness(7, 2, 8, 2), Margin = new Thickness(0, 0, 6, 0), Background = Pal.Br(late ? "#D9534F" : "#E8823A"), Child = chip });
        }
        foreach (var t in It.Tags.Take(4))
            foot.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(9), Padding = new Thickness(7, 1, 7, 2), Margin = new Thickness(0, 0, 5, 0),
                Background = Pal.Br(dark ? "#33FFFFFF" : "#22000000"),
                Child = new TextBlock { Text = "#" + t, FontSize = 11.5, Foreground = Pal.Br(dark ? "#E6FFFFFF" : "#CC000000") }
            });
        foot.Visibility = foot.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>While dragging the card lifts up: the ambient shadow grows and shifts down.</summary>
    public void Lift(bool up)
    {
        if (ambient.Visibility != Visibility.Visible) return;
        var d = new Duration(TimeSpan.FromMilliseconds(up ? 140 : 220));
        var ease = new System.Windows.Media.Animation.QuadraticEase();
        lift.BeginAnimation(TranslateTransform.YProperty, new System.Windows.Media.Animation.DoubleAnimation(up ? 9 : 0, d) { EasingFunction = ease });
        ambientBlur.BeginAnimation(BlurEffect.RadiusProperty, new System.Windows.Media.Animation.DoubleAnimation(up ? 30 : 20, d) { EasingFunction = ease });
        ambient.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation((B.IsDarkBg ? AmbDark : AmbLight) * (up ? 1.2 : 1), d) { EasingFunction = ease });
    }

    static readonly Geometry StarGeo = Frz(Geometry.Parse("M12,2.6 L14.85,8.4 L21.2,9.3 L16.6,13.8 L17.7,20.2 L12,17.2 L6.3,20.2 L7.4,13.8 L2.8,9.3 L9.15,8.4 Z"));
    static Geometry Frz(Geometry g) { g.Freeze(); return g; }

    /// <summary>Outlined, filled star (rating).</summary>
    public static FrameworkElement Star(bool on, double size)
    {
        var p = new System.Windows.Shapes.Path
        {
            Data = StarGeo, Width = 24, Height = 24, Stretch = Stretch.None, StrokeLineJoin = PenLineJoin.Round,
            Fill = on ? new LinearGradientBrush(U.Col("#FFE27A"), U.Col("#FFB21E"), 90) : Pal.Br("#00000000"),
            Stroke = on ? Pal.Br("#D9820B") : Pal.Br("#B0A89A"), StrokeThickness = on ? 1.6 : 1.4
        };
        return new Viewbox { Width = size, Height = size, Margin = new Thickness(0.5, 0, 0.5, 0), Child = new Canvas { Width = 24, Height = 24, Children = { p } }, IsHitTestVisible = false };
    }

    /// <summary>The card's size in world coordinates (actual size when height is automatic).</summary>
    public Size Sz => new(ActualWidth > 0 ? ActualWidth : It.W, ActualHeight > 0 ? ActualHeight : It.H);

    public Point Center => new(It.X + Sz.Width / 2, It.Y + Sz.Height / 2);

    /// <summary>World corners of the rotated rectangle (top left, top right, bottom right, bottom left).</summary>
    public Point[] Corners()
    {
        var s = Sz; var c = Center;
        double a = It.Rot * Math.PI / 180, co = Math.Cos(a), si = Math.Sin(a);
        Point P(double dx, double dy) => new(c.X + dx * co - dy * si, c.Y + dx * si + dy * co);
        return new[] { P(-s.Width / 2, -s.Height / 2), P(s.Width / 2, -s.Height / 2), P(s.Width / 2, s.Height / 2), P(-s.Width / 2, s.Height / 2) };
    }

    public Rect Bounds()
    {
        var c = Corners();
        double x0 = c.Min(p => p.X), y0 = c.Min(p => p.Y), x1 = c.Max(p => p.X), y1 = c.Max(p => p.Y);
        return new Rect(x0, y0, x1 - x0, y1 - y0);
    }

    protected Brush InkOnDesk => B.IsDarkBg ? Pal.Br("#F4F1EA") : Pal.Br("#2B2B2B");

    protected static int Hash(string s) { unchecked { int h = 17; foreach (var ch in s ?? "") h = h * 31 + ch; return Math.Abs(h); } }
}

// =====================================================================================
/// <summary>Sticky note: rich text (bold, italic, lists, color...).</summary>
public sealed class NoteCard : CardView
{
    RichTextBox rt;
    SPath fold;
    string loaded;

    public NoteCard(BoardView b, Item it) : base(b, it) { }
    public override bool FixedHeight => false;
    public override bool CanEdit => true;
    public override double MinW => 110;
    public override double MinH => 60;
    public RichTextBox Editor => rt;

    protected override void Build()
    {
        body.CornerRadius = new CornerRadius(3);
        body.Padding = new Thickness(16, 14, 16, 16);
        rt = new RichTextBox
        {
            Background = Brushes.Transparent, BorderThickness = new Thickness(0), IsReadOnly = true, IsHitTestVisible = false,
            AcceptsTab = true, Padding = new Thickness(0), FontSize = 15, FontFamily = U.Ui, IsDocumentEnabled = false,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, SpellCheck = { IsEnabled = false }
        };
        rt.Document.PagePadding = new Thickness(0);
        var ps = new Style(typeof(Paragraph));
        ps.Setters.Add(new Setter(Block.MarginProperty, new Thickness(0, 0, 0, 5)));
        rt.Resources.Add(typeof(Paragraph), ps);
        var ls = new Style(typeof(List));
        ls.Setters.Add(new Setter(Block.MarginProperty, new Thickness(0, 0, 0, 5)));
        ls.Setters.Add(new Setter(List.PaddingProperty, new Thickness(22, 0, 0, 0)));
        rt.Resources.Add(typeof(List), ls);
        DataObject.AddPastingHandler(rt, (s, e) =>
        {
            if (e.DataObject.GetDataPresent(DataFormats.UnicodeText))
            {
                var t = (string)e.DataObject.GetData(DataFormats.UnicodeText);
                var d = new DataObject();
                d.SetData(DataFormats.UnicodeText, t);
                e.DataObject = d;
            }
            else e.CancelCommand();
        });
        rt.PreviewKeyDown += Rt_PreviewKeyDown;
        rt.TextChanged += (s, e) => { if (Editing) B.CardLayoutChanged(this); };
        rt.SelectionChanged += (s, e) => { if (Editing) SelectionFontChanged?.Invoke(); };
        body.Child = rt;
        fold = new SPath
        {
            Data = Geometry.Parse("M0,20 L20,0 L20,20 Z"), Width = 20, Height = 20, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom,
            Fill = Pal.Br("#1A000000"), IsHitTestVisible = false
        };
        Children.Add(fold);
    }

    public override void Refresh()
    {
        var sw = Pal.Get(It.Color);
        body.Background = Pal.Br(sw.Fill);
        rt.Foreground = Pal.Br(sw.Ink);
        rt.CaretBrush = Pal.Br(sw.Ink);
        rt.SelectionBrush = Pal.Br(sw.Accent);
        bool hand = It.Font == "hand";
        rt.FontFamily = hand ? U.Hand : U.Body;
        rt.FontSize = (It.FontSize > 0 ? It.FontSize : hand ? 18 : 15) * (hand ? U.HandK : U.BodyK);
        fold.Visibility = It.Color == "dark" ? Visibility.Collapsed : Visibility.Visible;
        if (!Editing && loaded != (It.Rich ?? "") + "|" + It.Text) LoadDoc();
    }

    void LoadDoc()
    {
        loaded = (It.Rich ?? "") + "|" + It.Text;
        var doc = rt.Document;
        doc.Blocks.Clear();
        if (!string.IsNullOrEmpty(It.Rich))
        {
            try
            {
                var tr = new TextRange(doc.ContentStart, doc.ContentEnd);
                using var ms = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(It.Rich));
                tr.Load(ms, DataFormats.Xaml);
                return;
            }
            catch (Exception e) { Store.Log("note failed to load: " + e.Message); doc.Blocks.Clear(); }
        }
        foreach (var line in (It.Text ?? "").Replace("\r", "").Split('\n'))
            doc.Blocks.Add(new Paragraph(new Run(line)));
    }

    public override void BeginEdit(Point? world)
    {
        if (Editing) return;
        Editing = true;
        rt.IsReadOnly = false;
        rt.IsHitTestVisible = true;
        rt.Focus();
        Keyboard.Focus(rt);
        TextPointer pos = null;
        if (world is Point w)
        {
            var local = B.World.TranslatePoint(w, rt);
            pos = rt.GetPositionFromPoint(local, true);
        }
        rt.CaretPosition = pos ?? rt.Document.ContentEnd;
    }

    public override bool EndEdit()
    {
        if (!Editing) return false;
        Editing = false;
        rt.IsReadOnly = true;
        rt.IsHitTestVisible = false;
        rt.Selection.Select(rt.Document.ContentStart, rt.Document.ContentStart);
        return SaveDoc();
    }

    public bool SaveDoc()
    {
        var doc = rt.Document;
        var tr = new TextRange(doc.ContentStart, doc.ContentEnd);
        var text = tr.Text.TrimEnd('\r', '\n').Replace("\r\n", "\n");
        bool plain = IsPlain(doc);
        string rich = null;
        if (!plain)
        {
            using var ms = new MemoryStream();
            tr.Save(ms, DataFormats.Xaml);
            rich = System.Text.Encoding.UTF8.GetString(ms.ToArray());
        }
        bool changed = text != (It.Text ?? "") || rich != It.Rich;
        It.Text = text;
        It.Rich = rich;
        loaded = (It.Rich ?? "") + "|" + It.Text;
        // #tags in the text are added to the card's tags
        foreach (var t in Txt.HashTags(text))
            if (!It.Tags.Contains(t, StringComparer.OrdinalIgnoreCase)) { It.Tags.Add(t); changed = true; }
        return changed;
    }

    /// <summary>Without formatting, plain text is stored (smaller, more robust).</summary>
    static bool IsPlain(FlowDocument d)
    {
        foreach (var b in d.Blocks)
        {
            if (b is not Paragraph p) return false;
            if (p.FontSize != d.FontSize && p.ReadLocalValue(TextElement.FontSizeProperty) != DependencyProperty.UnsetValue) return false;
            foreach (var inl in p.Inlines)
            {
                if (inl is not Run r) return false;
                foreach (var dp in new DependencyProperty[] { TextElement.FontWeightProperty, TextElement.FontStyleProperty, TextElement.ForegroundProperty, TextElement.BackgroundProperty, TextElement.FontSizeProperty, Inline.TextDecorationsProperty, TextElement.FontFamilyProperty })
                    if (r.ReadLocalValue(dp) != DependencyProperty.UnsetValue) return false;
            }
        }
        return true;
    }

    void Rt_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) { e.Handled = true; B.EndEdit(); return; }
        if (e.Key == Key.Space && Keyboard.Modifiers == ModifierKeys.None)
        {
            // line-start shortcuts: "- " bullet, "1. " numbered, "# " heading
            var caret = rt.CaretPosition;
            var para = caret.Paragraph;
            if (para == null || para.Parent is ListItem) return;
            var before = new TextRange(para.ContentStart, caret).Text;
            if (before is "-" or "*" or "1." or "#" or "##")
            {
                new TextRange(para.ContentStart, caret).Text = "";
                if (before is "-" or "*") EditingCommands.ToggleBullets.Execute(null, rt);
                else if (before == "1.") EditingCommands.ToggleNumbering.Execute(null, rt);
                else { para.FontSize = before == "#" ? 24 : 19; para.FontWeight = FontWeights.Bold; }
                e.Handled = true;
            }
        }
    }

    /// <summary>Raised when the caret/selection moves while editing (the toolbar's size box follows it).</summary>
    public event Action SelectionFontChanged;

    /// <summary>Font size of the selection (NaN when it mixes sizes).</summary>
    public double SelectionFontSize => rt.Selection.GetPropertyValue(TextElement.FontSizeProperty) is double d ? d : double.NaN;

    public const double MinFont = 8, MaxFont = 72;

    public void Format(string cmd, object arg = null)
    {
        if (!Editing) BeginEdit(null);
        var sel = rt.Selection;
        switch (cmd)
        {
            case "bold": EditingCommands.ToggleBold.Execute(null, rt); break;
            case "italic": EditingCommands.ToggleItalic.Execute(null, rt); break;
            case "underline": EditingCommands.ToggleUnderline.Execute(null, rt); break;
            case "strike":
                {
                    var cur = sel.GetPropertyValue(Inline.TextDecorationsProperty);
                    bool on = cur is TextDecorationCollection tdc && tdc.Any(d => d.Location == TextDecorationLocation.Strikethrough);
                    sel.ApplyPropertyValue(Inline.TextDecorationsProperty, on ? new TextDecorationCollection() : TextDecorations.Strikethrough);
                    break;
                }
            case "bullets": EditingCommands.ToggleBullets.Execute(null, rt); break;
            case "numbers": EditingCommands.ToggleNumbering.Execute(null, rt); break;
            case "color": sel.ApplyPropertyValue(TextElement.ForegroundProperty, arg == null ? Pal.Ink(It.Color) : Pal.Br((string)arg)); break;
            case "mark": sel.ApplyPropertyValue(TextElement.BackgroundProperty, arg == null ? null : Pal.Br((string)arg)); break;
            case "bigger":
            case "smaller":
                {
                    var v = sel.GetPropertyValue(TextElement.FontSizeProperty);
                    double s = v is double d ? d : rt.FontSize;
                    s = cmd == "bigger" ? Math.Min(MaxFont, s + 2) : Math.Max(MinFont, s - 2);
                    sel.ApplyPropertyValue(TextElement.FontSizeProperty, s);
                    break;
                }
            case "size":
                sel.ApplyPropertyValue(TextElement.FontSizeProperty, Math.Clamp(Convert.ToDouble(arg), MinFont, MaxFont));
                break;
        }
        rt.Focus();
        SelectionFontChanged?.Invoke();
    }
}

// =====================================================================================
/// <summary>Heading / label: handwriting, paper tape, round badge, paper label or highlighter.</summary>
public sealed class HeadingCard : CardView
{
    TextBox tb;
    Border deco;

    public HeadingCard(BoardView b, Item it) : base(b, it) { }
    public override bool FixedHeight => false;
    public override bool AutoWidth => true;
    public override bool SizeToText => true;
    public override bool CanEdit => true;
    public override double MinW => 30;
    public override double MinH => 20;
    protected override bool HasShadow => It.Style is "label" or "badge";
    protected override bool HasAmbient => false;

    public static (string id, string name)[] Styles => new[] { ("plain", Loc.T("card.style.handwriting")), ("tape", Loc.T("card.style.tape")), ("badge", Loc.T("card.style.badge")), ("label", Loc.T("card.style.label")), ("marker", Loc.T("card.style.marker")) };

    protected override void Build()
    {
        body.Padding = new Thickness(0);
        deco = new Border();
        tb = new TextBox
        {
            Style = U.S("Bare"), IsReadOnly = true, IsHitTestVisible = false, TextWrapping = TextWrapping.NoWrap, AcceptsReturn = true,
            MinWidth = 20, TextAlignment = TextAlignment.Center, Focusable = true
        };
        tb.PreviewKeyDown += (s, e) =>
        {
            if (e.Key == Key.Escape || e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.None) { e.Handled = true; B.EndEdit(); }
        };
        tb.TextChanged += (s, e) => { if (Editing) B.CardLayoutChanged(this); };
        deco.Child = tb;
        body.Child = deco;
        deco.SizeChanged += (s, e) => ApplyClip();
    }

    public override void Refresh()
    {
        var sw = Pal.Get(It.Color);
        string st = It.Style ?? "plain";
        double fs = It.FontSize > 0 ? It.FontSize : 34;
        tb.FontSize = fs * (It.Font == "ui" ? U.BodyK : U.HandK);
        // some fonts (Gabriola) have very large line spacing: make the box hug the text
        TextBlock.SetLineStackingStrategy(tb, LineStackingStrategy.BlockLineHeight);
        TextBlock.SetLineHeight(tb, tb.FontSize * (It.Font == "ui" ? 1.15 : 1.08));
        tb.FontFamily = It.Font == "ui" ? U.Body : U.Hand;
        tb.FontWeight = It.Font == "ui" ? FontWeights.Bold : FontWeights.SemiBold;
        if (!Editing) tb.Text = It.Text ?? "";
        deco.CornerRadius = new CornerRadius(0);
        deco.BorderThickness = new Thickness(0);
        deco.Clip = null;
        body.Effect = HasShadow ? ShadowSoft : null;
        switch (st)
        {
            case "tape":
                deco.Background = It.Color is "paper" or "yellow" ? Pal.Br("#E8D7AE") : Pal.Br(sw.Fill);
                deco.Padding = new Thickness(fs * 0.9, fs * 0.22, fs * 0.9, fs * 0.28);
                tb.Foreground = Pal.Br("#3A2E20");
                deco.Opacity = 0.96;
                break;
            case "badge":
                deco.Background = Pal.Br(sw.Accent);
                deco.BorderBrush = Pal.Br("#FFFDF7");
                deco.BorderThickness = new Thickness(Math.Max(3, fs * 0.12));
                deco.Padding = new Thickness(fs * 0.55);
                tb.Foreground = Pal.Br("#FFFFFF");
                deco.Opacity = 1;
                break;
            case "label":
                deco.Background = Pal.Br(It.Color == "paper" ? "#FBF8F1" : sw.Fill);
                deco.Padding = new Thickness(fs * 0.6, fs * 0.25, fs * 0.6, fs * 0.4);
                tb.Foreground = Pal.Br(sw.Ink);
                deco.Opacity = 1;
                break;
            case "marker":
                deco.Background = new SolidColorBrush(Color.FromArgb(120, U.Col(sw.Accent).R, U.Col(sw.Accent).G, U.Col(sw.Accent).B));
                deco.CornerRadius = new CornerRadius(fs * 0.3, fs * 0.1, fs * 0.35, fs * 0.12);
                deco.Padding = new Thickness(fs * 0.25, 0, fs * 0.25, fs * 0.05);
                tb.Foreground = InkOnDesk;
                deco.Opacity = 1;
                break;
            default:
                deco.Background = Brushes.Transparent;
                deco.Padding = new Thickness(4, 0, 4, 0);
                tb.Foreground = It.Color is "paper" or "gray" or "dark" ? InkOnDesk : Pal.Br(B.IsDarkBg ? sw.Fill : sw.Accent);
                deco.Opacity = 1;
                break;
        }
        tb.CaretBrush = tb.Foreground;
        ApplyClip();
    }

    void ApplyClip()
    {
        double w = deco.ActualWidth, h = deco.ActualHeight;
        if (w < 2 || h < 2) return;
        string st = It.Style ?? "plain";
        if (st == "badge")
        {
            double s = Math.Max(w, h);
            deco.MinWidth = deco.MinHeight = s;
            deco.CornerRadius = new CornerRadius(s / 2);
            return;
        }
        deco.MinWidth = deco.MinHeight = 0;
        if (st is "tape" or "label")
        {
            var rnd = new Random(Hash(It.Id));
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                if (st == "tape")
                {
                    c.BeginFigure(new Point(0, 0), true, true);
                    c.LineTo(new Point(w, 0), true, false);
                    for (double y = 0; y < h; y += 4) c.LineTo(new Point(w - rnd.NextDouble() * 5, Math.Min(h, y + 2)), true, false);
                    c.LineTo(new Point(w, h), true, false);
                    c.LineTo(new Point(0, h), true, false);
                    for (double y = h; y > 0; y -= 4) c.LineTo(new Point(rnd.NextDouble() * 5, Math.Max(0, y - 2)), true, false);
                }
                else
                {
                    c.BeginFigure(new Point(0, 0), true, true);
                    c.LineTo(new Point(w, 0), true, false);
                    c.LineTo(new Point(w, h - 4), true, false);
                    for (double x = w; x > 0; x -= 5) c.LineTo(new Point(Math.Max(0, x - 2.5), h - rnd.NextDouble() * 5), true, false);
                    c.LineTo(new Point(0, h - 3), true, false);
                }
            }
            g.Freeze();
            deco.Clip = g;
        }
    }

    public override void BeginEdit(Point? world)
    {
        if (Editing) return;
        Editing = true;
        tb.IsReadOnly = false; tb.IsHitTestVisible = true;
        tb.Focus(); Keyboard.Focus(tb);
        tb.SelectAll();
    }

    public override bool EndEdit()
    {
        if (!Editing) return false;
        Editing = false;
        tb.IsReadOnly = true; tb.IsHitTestVisible = false;
        var t = tb.Text.Trim();
        bool ch = t != (It.Text ?? "");
        It.Text = t;
        return ch;
    }
}

// =====================================================================================
/// <summary>Frame: a colored area grouping cards (moving it moves its contents too).</summary>
public sealed class FrameCard : CardView
{
    Rectangle edge;
    Border tab;
    TextBox title;

    public FrameCard(BoardView b, Item it) : base(b, it) { }
    public override bool CanEdit => true;
    public override bool CanRotate => false;
    public override double MinW => 160;
    public override double MinH => 120;
    protected override bool HasShadow => false;

    protected override void Build()
    {
        body.CornerRadius = new CornerRadius(16);
        edge = new Rectangle { RadiusX = 16, RadiusY = 16, StrokeThickness = 2, StrokeDashArray = new DoubleCollection { 5, 4 }, IsHitTestVisible = false };
        Children.Insert(1, edge);
        title = new TextBox { Style = U.S("Bare"), IsReadOnly = true, IsHitTestVisible = false, FontSize = 17, FontFamily = U.Hand, FontWeight = FontWeights.Bold, TextWrapping = TextWrapping.NoWrap, MinWidth = 40 };
        title.PreviewKeyDown += (s, e) => { if (e.Key is Key.Enter or Key.Escape) { e.Handled = true; B.EndEdit(); } };
        tab = new Border
        {
            CornerRadius = new CornerRadius(10, 10, 10, 2), Padding = new Thickness(12, 3, 14, 4), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(14, -16, 0, 0), Child = title, Effect = ShadowSoft
        };
        Children.Add(tab);
    }

    public override void Refresh()
    {
        var c = U.Col(Pal.Get(It.Color).Accent);
        body.Background = new SolidColorBrush(Color.FromArgb((byte)(B.IsDarkBg ? 38 : 30), c.R, c.G, c.B));
        edge.Stroke = new SolidColorBrush(Color.FromArgb(130, c.R, c.G, c.B));
        tab.Background = Pal.Br(Pal.Get(It.Color).Accent);
        title.FontFamily = U.Hand; title.FontSize = 17 * U.HandK;
        title.Foreground = Brushes.White;
        title.CaretBrush = Brushes.White;
        if (!Editing) title.Text = string.IsNullOrWhiteSpace(It.Title) ? Loc.T("kind.frame") : It.Title;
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
