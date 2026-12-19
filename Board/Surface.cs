using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace Scrapbook.Board;

/// <summary>Screen-fixed backdrop: plain paper or a stylized vector-drawn scene (animates slowly if animated).</summary>
public sealed class BackdropView : FrameworkElement
{
    Backdrop bd;
    readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
    readonly System.Windows.Threading.DispatcherTimer timer;
    public static bool Motion = true;
    public static double TimeOverride = -1;   // fixed time for tests

    public BackdropView()
    {
        IsHitTestVisible = false;
        timer = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(40) };
        timer.Tick += (s, e) => InvalidateVisual();
        IsVisibleChanged += (s, e) => UpdateTimer();
    }

    public Backdrop Current => bd;

    public void Set(Backdrop b)
    {
        if (bd == b) { ApplyFx(); return; }
        bd = b;
        ApplyFx();
        InvalidateVisual();
        UpdateTimer();
    }

    readonly System.Windows.Media.Effects.BlurEffect blur = new() { KernelType = System.Windows.Media.Effects.KernelType.Gaussian, RenderingBias = System.Windows.Media.Effects.RenderingBias.Performance };

    /// <summary>Prominence: blur (frosted glass) + slight dimming.</summary>
    public void ApplyFx()
    {
        double r = bd?.Blur ?? 0;
        if (r < 0.5) Effect = null;
        else { blur.Radius = r; Effect = blur; }
        InvalidateVisual();
    }

    public void UpdateTimer()
    {
        var win = Window.GetWindow(this);
        // stops while in the background (switched to another app) so the CPU isn't wasted
        bool run = bd != null && bd.Animated && Motion && IsVisible && win != null && win.WindowState != WindowState.Minimized && (win.IsActive || TimeOverride < 0 && TestMode.Active);
        if (run && !timer.IsEnabled) timer.Start();
        if (!run && timer.IsEnabled) timer.Stop();
    }

    double T => TimeOverride >= 0 ? TimeOverride : 40 + clock.Elapsed.TotalSeconds;

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (bd == null || w < 2 || h < 2) return;
        if (bd.Solid != null) { dc.DrawRectangle(Pal.Br(bd.Solid), null, new Rect(0, 0, w, h)); return; }
        // the scene is drawn slightly oversized so the blur doesn't turn transparent at the edges
        double pad = bd.Blur * 1.6;
        try
        {
            dc.PushTransform(new TranslateTransform(-pad, -pad));
            bd.Render(dc, w + 2 * pad, h + 2 * pad, bd.Animated && Motion ? T : 30);
            dc.Pop();
        }
        catch (Exception e) { Store.Log("backdrop: " + e.Message); }
    }
}

/// <summary>Paper pattern (dots/grid/lines): pans and zooms with world coordinates.</summary>
public sealed class PatternLayer : FrameworkElement
{
    string kind = "lines";
    Color color;
    double zoom = 1, ox, oy;
    public const double Step = 32;

    public PatternLayer() { IsHitTestVisible = false; }

    public void Set(string k, Color c) { kind = k; color = c; InvalidateVisual(); }
    public void View(double z, double x, double y) { zoom = z; ox = x; oy = y; InvalidateVisual(); }

    protected override void OnRender(DrawingContext dc)
    {
        if (kind == "plain") return;
        double w = ActualWidth, h = ActualHeight;
        double step = Step * zoom;
        // thin out when zoomed out
        while (step < 14) step *= 2;
        var pen = new Pen(new SolidColorBrush(color), 1); pen.Freeze();
        double sx = Mod(ox, step), sy = Mod(oy, step);
        if (kind == "lines")
        {
            for (double y = sy; y < h; y += step) dc.DrawLine(pen, new Point(0, Snap(y)), new Point(w, Snap(y)));
        }
        else if (kind == "grid")
        {
            var faint = new Pen(new SolidColorBrush(Color.FromArgb((byte)(color.A * 0.55), color.R, color.G, color.B)), 1); faint.Freeze();
            for (double x = sx; x < w; x += step) dc.DrawLine(faint, new Point(Snap(x), 0), new Point(Snap(x), h));
            for (double y = sy; y < h; y += step) dc.DrawLine(faint, new Point(0, Snap(y)), new Point(w, Snap(y)));
        }
        else if (kind == "dots")
        {
            var b = new SolidColorBrush(Color.FromArgb((byte)Math.Min(255, color.A * 2.4), color.R, color.G, color.B)); b.Freeze();
            double r = Math.Clamp(1.1 * Math.Sqrt(zoom), 0.8, 2.2);
            var geo = new StreamGeometry();
            using (var g = geo.Open())
                for (double y = sy; y < h; y += step)
                    for (double x = sx; x < w; x += step)
                    {
                        g.BeginFigure(new Point(x - r, y), true, true);
                        g.ArcTo(new Point(x + r, y), new Size(r, r), 0, false, SweepDirection.Clockwise, false, false);
                        g.ArcTo(new Point(x - r, y), new Size(r, r), 0, false, SweepDirection.Clockwise, false, false);
                    }
            geo.Freeze();
            dc.DrawGeometry(b, null, geo);
        }
    }

    static double Mod(double a, double m) => ((a % m) + m) % m;
    static double Snap(double v) => Math.Round(v) + 0.5;
}

/// <summary>Spiral binding on the left edge: holes + metal rings; the rings scroll with the page.</summary>
public sealed class SpiralLayer : FrameworkElement
{
    double oy;
    bool lines;
    Color margin;
    /// <summary>x of the cover/page seam in this layer (the layer overlaps the cover).</summary>
    public const double Seam = 26;
    const double Gap = 26;

    public SpiralLayer() { IsHitTestVisible = false; Width = 120; HorizontalAlignment = HorizontalAlignment.Left; Margin = new Thickness(-Seam, 0, 0, 0); }
    string ring = "silver";
    public void Set(bool darkBg, bool showMargin, Color marginColor, string ringStyle = "silver") { lines = showMargin; margin = marginColor; if (ring != ringStyle) metal = null; ring = ringStyle; InvalidateVisual(); }
    public void View(double y) { oy = y; InvalidateVisual(); }

    Brush metal;
    static Brush hole, gutter, back, shine;

    protected override void OnRender(DrawingContext dc)
    {
        double h = ActualHeight, S = Seam;
        metal ??= Frz(new LinearGradientBrush(ring switch
        {
            "brass" => new GradientStopCollection { new(U.Col("#FBE7AE"), 0), new(U.Col("#D2AA57"), 0.45), new(U.Col("#7A5A26"), 1) },
            "gold" => new GradientStopCollection { new(U.Col("#FFF4C7"), 0), new(U.Col("#E7BC52"), 0.45), new(U.Col("#87601A"), 1) },
            _ => new GradientStopCollection { new(U.Col("#FFFFFF"), 0), new(U.Col("#BFC5CE"), 0.45), new(U.Col("#5E646D"), 1) }
        }, new Point(0, 0), new Point(0, 1)));
        hole ??= Frz(new SolidColorBrush(Color.FromArgb(210, 20, 18, 24)));
        back ??= Frz(new SolidColorBrush(Color.FromArgb(70, 0, 0, 0)));
        shine ??= Frz(new SolidColorBrush(Color.FromArgb(150, 255, 255, 255)));
        gutter ??= Frz(new LinearGradientBrush(Color.FromArgb(60, 0, 0, 0), Color.FromArgb(0, 0, 0, 0), new Point(0, 0), new Point(1, 0)));

        // the part of the page near the binding is lightly shaded (book gutter)
        dc.DrawRectangle(gutter, null, new Rect(S, 0, 26, h));
        if (lines)
        {
            var mp = new Pen(new SolidColorBrush(margin), 1.2); mp.Freeze();
            dc.DrawLine(mp, new Point(S + 52.5, 0), new Point(S + 52.5, h));
            dc.DrawLine(mp, new Point(S + 56.5, 0), new Point(S + 56.5, h));
        }
        var backPen = new Pen(back, 2.4) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }; backPen.Freeze();
        var ringPen = new Pen(metal, 3.4) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }; ringPen.Freeze();
        var shinePen = new Pen(shine, 1) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }; shinePen.Freeze();
        double start = ((oy % Gap) + Gap) % Gap - Gap;
        for (double y = start; y < h + Gap; y += Gap)
        {
            var a = new Point(S - 11, y); var b = new Point(S + 11, y);
            // back half-ring (passes under the paper)
            var bg = new StreamGeometry();
            using (var c = bg.Open()) { c.BeginFigure(a, false, false); c.BezierTo(new Point(S - 9, y + 7), new Point(S + 9, y + 7), b, true, true); }
            bg.Freeze();
            dc.DrawGeometry(null, backPen, bg);
            // holes: one in the cover, one in the page
            dc.DrawEllipse(hole, null, a, 3.4, 3.0);
            dc.DrawEllipse(hole, null, b, 3.4, 3.0);
            // front arc
            var fg = new StreamGeometry();
            using (var c = fg.Open()) { c.BeginFigure(a, false, false); c.BezierTo(new Point(S - 11, y - 13), new Point(S + 11, y - 13), b, true, true); }
            fg.Freeze();
            dc.DrawGeometry(null, ringPen, fg);
            var hl = new StreamGeometry();
            using (var c = hl.Open()) { c.BeginFigure(new Point(S - 7, y - 6.5), false, false); c.BezierTo(new Point(S - 4, y - 9.6), new Point(S + 3, y - 10), new Point(S + 6, y - 8), true, true); }
            hl.Freeze();
            dc.DrawGeometry(null, shinePen, hl);
        }
    }

    static Brush Frz(Brush b) { b.Freeze(); return b; }
}
