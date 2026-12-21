using SPath = System.Windows.Shapes.Path;
using System.Windows.Media.Effects;

namespace Scrapbook.Board;

/// <summary>
/// Simple vector shapes for the board (rectangle, rounded rectangle, circle, triangle, star, heart, arrow, line).
/// The geometry is rebuilt for the card's actual size, so corners and arrow heads keep their proportions and the outline
/// keeps its width at any size. Item.Style = shape id, Item.Filled = filled or outline, Item.Stroke = outline width,
/// Item.Color = a palette id (its accent color is used) or a "#RRGGBB" custom color.
/// </summary>
public static class Shapes
{
    // NOTE: ids are stored in notebooks (Item.Style); do not rename them.
    public static readonly string[] All = { "rect", "round", "ellipse", "triangle", "star", "heart", "arrow", "line" };
    public static readonly double[] Widths = { 2, 4, 7, 11 };
    public const double DefaultStroke = 4;

    public static string Name(string id) => Loc.T("shape." + id);

    /// <summary>Default card size for a new shape.</summary>
    public static Size DefaultSize(string id) => id switch
    {
        "rect" => new Size(200, 130),
        "round" => new Size(200, 130),
        "arrow" => new Size(200, 100),
        "line" => new Size(220, 24),
        "triangle" => new Size(160, 140),
        _ => new Size(150, 150)
    };

    public static bool CanFill(string id) => id != "line";

    public static Color ColorOf(Item it)
    {
        var c = it.Color;
        if (!string.IsNullOrEmpty(c) && c[0] == '#') { try { return U.Col(c); } catch { } }
        return U.Col(Pal.Get(c ?? "blue").Accent);
    }

    /// <summary>The shape's outline inside a w × h box; inset keeps a stroke of that half-width inside the box.</summary>
    public static Geometry Geo(string id, double w, double h, double inset)
    {
        double x0 = inset, y0 = inset, x1 = Math.Max(x0 + 1, w - inset), y1 = Math.Max(y0 + 1, h - inset);
        double W = x1 - x0, H = y1 - y0, cx = (x0 + x1) / 2, cy = (y0 + y1) / 2;
        Geometry g;
        switch (id)
        {
            case "round":
                {
                    double r = Math.Min(W, H) * 0.2;
                    g = new RectangleGeometry(new Rect(x0, y0, W, H), r, r);
                    break;
                }
            case "ellipse":
                g = new EllipseGeometry(new Rect(x0, y0, W, H));
                break;
            case "triangle":
                g = Poly(new Point(cx, y0), new Point(x1, y1), new Point(x0, y1));
                break;
            case "star":
                {
                    // 5-point star whose bounding box fills the card
                    var pts = new Point[10];
                    double minX = double.MaxValue, maxX = double.MinValue, minY = double.MaxValue, maxY = double.MinValue;
                    for (int i = 0; i < 10; i++)
                    {
                        double a = -Math.PI / 2 + i * Math.PI / 5, r = i % 2 == 0 ? 1 : 0.47;
                        pts[i] = new Point(Math.Cos(a) * r, Math.Sin(a) * r);
                        minX = Math.Min(minX, pts[i].X); maxX = Math.Max(maxX, pts[i].X); minY = Math.Min(minY, pts[i].Y); maxY = Math.Max(maxY, pts[i].Y);
                    }
                    for (int i = 0; i < 10; i++) pts[i] = new Point(x0 + (pts[i].X - minX) / (maxX - minX) * W, y0 + (pts[i].Y - minY) / (maxY - minY) * H);
                    g = Poly(pts);
                    break;
                }
            case "heart":
                {
                    Point P(double u, double v) => new(x0 + u * W, y0 + v * H);
                    var sg = new StreamGeometry();
                    using (var c = sg.Open())
                    {
                        c.BeginFigure(P(0.5, 1), true, true);
                        c.BezierTo(P(0.2, 0.78), P(0, 0.56), P(0, 0.31), true, true);
                        c.BezierTo(P(0, 0.12), P(0.14, 0), P(0.29, 0), true, true);
                        c.BezierTo(P(0.4, 0), P(0.47, 0.07), P(0.5, 0.16), true, true);
                        c.BezierTo(P(0.53, 0.07), P(0.6, 0), P(0.71, 0), true, true);
                        c.BezierTo(P(0.86, 0), P(1, 0.12), P(1, 0.31), true, true);
                        c.BezierTo(P(1, 0.56), P(0.8, 0.78), P(0.5, 1), true, true);
                    }
                    g = sg;
                    break;
                }
            case "arrow":
                {
                    double shaft = H * 0.42, head = Math.Min(W * 0.48, H * 0.95), hx = x1 - head;
                    g = Poly(new Point(x0, cy - shaft / 2), new Point(hx, cy - shaft / 2), new Point(hx, y0), new Point(x1, cy),
                             new Point(hx, y1), new Point(hx, cy + shaft / 2), new Point(x0, cy + shaft / 2));
                    break;
                }
            case "line":
                {
                    var sg = new StreamGeometry();
                    using (var c = sg.Open()) { c.BeginFigure(new Point(x0, h / 2), false, false); c.LineTo(new Point(x1, h / 2), true, false); }
                    g = sg;
                    break;
                }
            default:
                g = new RectangleGeometry(new Rect(x0, y0, W, H));
                break;
        }
        g.Freeze();
        return g;
    }

    static Geometry Poly(params Point[] pts)
    {
        var sg = new StreamGeometry();
        using (var c = sg.Open())
        {
            c.BeginFigure(pts[0], true, true);
            c.PolyLineTo(pts.Skip(1).ToArray(), true, true);
        }
        return sg;
    }

    /// <summary>Small preview of a shape (pickers, toolbar).</summary>
    public static FrameworkElement Preview(string id, bool filled, double size, Brush brush, double stroke = 1.8)
    {
        var box = DefaultSize(id);
        double k = size / Math.Max(box.Width, box.Height);
        double w = Math.Max(4, box.Width * k), h = id == "line" ? size * 0.3 : Math.Max(4, box.Height * k);
        var p = new SPath
        {
            Data = Geo(id, w, h, stroke / 2), Stroke = brush, StrokeThickness = stroke, Fill = filled && CanFill(id) ? brush : null,
            StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
            Width = w, Height = h, IsHitTestVisible = false
        };
        return new Grid { Width = size, Height = size, Children = { p }, IsHitTestVisible = false };
    }
}

// =====================================================================================
/// <summary>Shape card: vector geometry, outline or filled. Outline shapes are picked up by their line (like drawings).</summary>
public sealed class ShapeCard : CardView
{
    Grid g;
    SPath hit, vis;

    public ShapeCard(BoardView b, Item it) : base(b, it) { }
    public override double MinW => 16;
    public override double MinH => It.Style == "line" ? Math.Max(6, Thick) : 16;
    protected override bool HasShadow => false;
    double Thick => It.Stroke is double s && s > 0 ? s : Shapes.DefaultStroke;
    bool IsFilled => It.Filled == true && Shapes.CanFill(It.Style);

    protected override void Build()
    {
        hit = new SPath { Stroke = Brushes.Transparent, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
        vis = new SPath { StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, IsHitTestVisible = false };
        g = new Grid { Children = { hit, vis } };
        body.Child = g;
        body.Background = null;
        body.SizeChanged += (s, e) => Rebuild();
    }

    public override void Refresh() => Rebuild();

    void Rebuild()
    {
        double w = body.ActualWidth > 0 ? body.ActualWidth : It.W, h = body.ActualHeight > 0 ? body.ActualHeight : It.H;
        var geo = Shapes.Geo(It.Style ?? "rect", w, h, Thick / 2);
        var br = new SolidColorBrush(Shapes.ColorOf(It)); br.Freeze();
        vis.Data = geo; vis.Stroke = br; vis.StrokeThickness = Thick; vis.Fill = IsFilled ? br : null;
        hit.Data = geo; hit.StrokeThickness = Math.Max(14, Thick + 10); hit.Fill = IsFilled ? Brushes.Transparent : null;
    }
}

// =====================================================================================
/// <summary>Sticker: a round die-cut sticker (a color emoji or one of the Creaps stickers), vector, keeps its proportions.</summary>
public sealed class StickerCard : CardView
{
    string shown;

    public StickerCard(BoardView b, Item it) : base(b, it) { }
    public override bool KeepAspect => true;
    public override double MinW => 36;
    public override double MinH => 36;
    protected override bool HasShadow => false;

    static readonly DropShadowEffect Shadow = Frz(new DropShadowEffect { BlurRadius = 6, ShadowDepth = 2, Direction = 270, Opacity = 0.42, RenderingBias = RenderingBias.Performance });
    static readonly DropShadowEffect ShadowDark = Frz(new DropShadowEffect { BlurRadius = 7, ShadowDepth = 2.2, Direction = 270, Opacity = 0.65, RenderingBias = RenderingBias.Performance });
    static DropShadowEffect Frz(DropShadowEffect e) { e.Freeze(); return e; }

    protected override void Build() { body.Background = null; }

    public override void Refresh()
    {
        var key = (It.Style ?? "") + "|" + It.Text;
        if (shown != key) { shown = key; body.Child = Stickers.Make(It.Style, It.Text); }
        body.Effect = B.IsDarkBg ? ShadowDark : Shadow;
    }
}
