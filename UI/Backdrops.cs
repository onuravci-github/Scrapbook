using System.Runtime.CompilerServices;
using System.Windows.Media.Imaging;

namespace Scrapbook.UI;

/// <summary>
/// Page backdrops: plain papers, clean textures and animated stylized scenes.
/// Scenes are drawn as vectors (sharp at any resolution) in a flat-color, minimal illustration style.
/// </summary>
public sealed class Backdrop
{
    public string Id, Key, GroupId;                               // Id: stored value; Key: text (Loc) key; GroupId: paper | animated | texture
    public string Name => Loc.T("bg." + Key);
    public string Group => Loc.T("bg.group." + GroupId);
    public bool Dark, Animated;
    public string Solid;                                          // plain paper color
    public Action<DrawingContext, double, double, double> Draw;   // (dc, w, h, t)

    public Color PatternColor => Dark ? Color.FromArgb(40, 255, 255, 255) : Color.FromArgb(48, 70, 100, 160);
    public Color MarginColor => Dark ? Color.FromArgb(90, 255, 120, 120) : Color.FromArgb(120, 220, 80, 80);
    public string DefaultInk => Dark ? "#F4F1EA" : "#2B2B2B";

    // NOTE: the first argument (Id) is stored in user data (Page.Bg, theme defaults, settings).
    // Do not rename them; ids from the older Defter app are converted on load (LegacyNames).
    public static readonly Backdrop[] All =
    {
        P("cream", "cream", "#F3EBDA"), P("white", "white", "#FBFAF6"), P("graphite", "graphite", "#E3E2DD"), P("kraft", "kraft", "#CDB38C"),
        P("rose", "rose", "#F5E3DF"), P("mint", "mint", "#E2EFE6"), P("navy", "navy", "#1E2638", true), P("charcoal", "charcoal", "#1B1C21", true),

        A("sky", "sky", false, Scenes.Sky),
        A("sunset", "sunset", false, Scenes.Sunset),
        A("aurora", "aurora", true, Scenes.Aurora),
        A("starryNight", "starryNight", true, Scenes.Night),
        A("pastel", "pastel", false, Scenes.Pastel),
        A("sea", "sea", false, Scenes.Sea),
        A("autumn", "autumn", false, Scenes.Autumn),

        T("oldPaper", "oldPaper", false, Scenes.OldPaper),
        T("cork", "cork", false, Scenes.Cork),
        T("chalkboard", "chalkboard", true, Scenes.Chalk),
    };

    static Backdrop P(string id, string key, string hex, bool dark = false) => new() { Id = id, Key = key, GroupId = "paper", Solid = hex, Dark = dark };
    static Backdrop A(string id, string key, bool dark, Action<DrawingContext, double, double, double> f) => new() { Id = id, Key = key, GroupId = "animated", Dark = dark, Animated = true, Draw = f };
    static Backdrop T(string id, string key, bool dark, Action<DrawingContext, double, double, double> f) => new() { Id = id, Key = key, GroupId = "texture", Dark = dark, Draw = f };

    static readonly Dictionary<string, Backdrop> custom = new();

    /// <summary>Built-in backdrop by id; "#RRGGBB" means a plain color picked by the user.</summary>
    public static Backdrop Get(string id)
    {
        var b = All.FirstOrDefault(x => x.Id == id);
        if (b != null) return b;
        if (id != null && id.StartsWith("#") && id.Length == 7)
        {
            if (!custom.TryGetValue(id, out b))
            {
                Color c;
                try { c = U.Col(id); } catch { return All[0]; }
                double l = (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255;
                b = new Backdrop { Id = id, Key = "custom", GroupId = "paper", Solid = id, Dark = l < 0.5 };
                custom[id] = b;
            }
            return b;
        }
        return All[0];
    }

    /// <summary>Backdrop intensity (0 = very faint, 1 = full). Comes from settings.</summary>
    public static double Intensity = 0.5;

    /// <summary>Blur radius and dimming (0..1) derived from the intensity.</summary>
    public double Blur => Solid != null ? 0 : (1 - Math.Clamp(Intensity, 0, 1)) * (Animated ? 22 : 12);
    public double Dim => 0;   // no dimming, blur only

    /// <summary>Scene + light dimming (for previews and export; the view applies the blur).</summary>
    public void Render(DrawingContext dc, double w, double h, double t)
    {
        if (Solid != null) { dc.DrawRectangle(Pal.Br(Solid), null, new Rect(0, 0, w, h)); return; }
        Draw(dc, w, h, t);
        if (Dim > 0.005) dc.DrawRectangle(new SolidColorBrush(Color.FromArgb((byte)(Dim * 255), 0, 0, 0)), null, new Rect(0, 0, w, h));
    }

    /// <summary>Static image (picker preview, export).</summary>
    public BitmapSource Preview(int w, int h, double t = 20)
    {
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            Render(dc, w, h, t);
        }
        var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        rtb.Freeze();
        return rtb;
    }
}

/// <summary>Stylized scenes. t: seconds (slow, calm motion).</summary>
public static class Scenes
{
    static Brush F(string hex) => Pal.Br(hex);
    static Brush V(double y0, double y1, params (string c, double o)[] st)
    {
        var g = new LinearGradientBrush { StartPoint = new Point(0, y0), EndPoint = new Point(0, y1), MappingMode = BrushMappingMode.Absolute };
        foreach (var (c, o) in st) g.GradientStops.Add(new GradientStop(U.Col(c), o));
        g.Freeze();
        return g;
    }
    static double Wrap(double x, double span) => ((x % span) + span) % span;

    static readonly double[] R = MakeR();
    static double[] MakeR() { var r = new Random(7); var a = new double[512]; for (int i = 0; i < a.Length; i++) a[i] = r.NextDouble(); return a; }
    static double Rn(int i) => R[(i * 7 + 3) & 511];

    // ------------------------------------------------------------ helper shapes
    /// <summary>Flat-bottomed, round-topped cloud (shadow + body, two tones).</summary>
    static void Cloud(DrawingContext dc, double cx, double cy, double s, Brush body, Brush shade)
    {
        void Shape(double dx, double dy, Brush b)
        {
            dc.DrawRoundedRectangle(b, null, new Rect(cx - 1.15 * s + dx, cy - 0.05 * s + dy, 2.3 * s, 0.55 * s), 0.27 * s, 0.27 * s);
            dc.DrawEllipse(b, null, new Point(cx - 0.55 * s + dx, cy + 0.05 * s + dy), 0.45 * s, 0.45 * s);
            dc.DrawEllipse(b, null, new Point(cx + 0.05 * s + dx, cy - 0.12 * s + dy), 0.62 * s, 0.62 * s);
            dc.DrawEllipse(b, null, new Point(cx + 0.62 * s + dx, cy + 0.08 * s + dy), 0.42 * s, 0.42 * s);
        }
        Shape(0.05 * s, 0.1 * s, shade);
        Shape(0, 0, body);
    }

    static void Halo(DrawingContext dc, Point c, double r, Color col, int rings, double step)
    {
        var b = new SolidColorBrush(Color.FromArgb((byte)(col.A * 0.18), col.R, col.G, col.B)); b.Freeze();
        for (int i = rings; i >= 1; i--) dc.DrawEllipse(b, null, c, r + i * step, r + i * step);
    }

    static StreamGeometry Hills(double w, double h, double baseY, double amp, double freq, double phase)
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(new Point(0, h), true, true);
            int n = 48;
            for (int i = 0; i <= n; i++)
            {
                double x = w * i / n;
                double y = baseY - amp * (0.6 * Math.Sin(x / w * Math.PI * freq + phase) + 0.4 * Math.Sin(x / w * Math.PI * freq * 2.3 + phase * 1.7));
                c.LineTo(new Point(x, y), true, true);
            }
            c.LineTo(new Point(w, h), true, false);
        }
        g.Freeze();
        return g;
    }

    static void Stars(DrawingContext dc, double w, double h, double t, double maxY, int count)
    {
        for (int i = 0; i < count; i++)
        {
            double x = Rn(i) * w, y = Math.Pow(Rn(i + 100), 1.4) * h * maxY;
            double tw = 0.55 + 0.45 * Math.Sin(t * (0.6 + Rn(i + 200) * 1.6) + Rn(i + 300) * 6.28);
            double r = 0.7 + Rn(i + 400) * Rn(i + 400) * 1.8;
            var b = new SolidColorBrush(Color.FromArgb((byte)(255 * tw), 255, 250, 232)); b.Freeze();
            dc.DrawEllipse(b, null, new Point(x, y), r, r);
            if (r > 1.9)
            {
                var p = new Pen(b, 0.8); p.Freeze();
                dc.DrawLine(p, new Point(x - r * 3, y), new Point(x + r * 3, y));
                dc.DrawLine(p, new Point(x, y - r * 3), new Point(x, y + r * 3));
            }
        }
    }

    // ------------------------------------------------------------ scenes
    public static void Sky(DrawingContext dc, double w, double h, double t)
    {
        dc.DrawRectangle(V(0, h, ("#B9D3E8", 0), ("#CFE0EE", 0.55), ("#E8F0F5", 1)), null, new Rect(0, 0, w, h));
        double m = Math.Min(w, h);
        var sun = new Point(w * 0.84, h * 0.15);
        double sr = m * 0.055;
        Halo(dc, sun, sr, U.Col("#FFF8E6"), 2, sr * 0.5);
        dc.DrawEllipse(F("#FBF4E2"), null, sun, sr, sr);
        var layers = new (int n, double size, double speed, double y0, double y1, string body, string shade)[]
        {
            (3, 0.055, 3, 0.10, 0.45, "#E3ECF3", "#D4E1EB"),
            (3, 0.085, 5, 0.25, 0.70, "#EEF3F7", "#DAE5EE"),
            (2, 0.13, 8, 0.55, 0.95, "#F6F8FA", "#DFE8EF"),
        };
        int k = 0;
        foreach (var L in layers)
        {
            double s = m * L.size;
            double span = w + 5 * s;
            for (int i = 0; i < L.n; i++, k++)
            {
                double x = Wrap(Rn(k) * span + t * L.speed * (0.8 + Rn(k + 50) * 0.4), span) - 2.5 * s;
                double y = h * (L.y0 + (L.y1 - L.y0) * Rn(k + 90));
                Cloud(dc, x, y, s * (0.8 + Rn(k + 130) * 0.5), F(L.body), F(L.shade));
            }
        }
    }

    public static void Sunset(DrawingContext dc, double w, double h, double t)
    {
        dc.DrawRectangle(V(0, h, ("#6A6683", 0), ("#9C8099", 0.35), ("#C99FA3", 0.6), ("#E2BBA8", 0.8), ("#EFD5C2", 1)), null, new Rect(0, 0, w, h));
        double m = Math.Min(w, h);
        var sun = new Point(w * 0.64, h * 0.70);
        double sr = m * 0.11;
        Halo(dc, sun, sr, U.Col("#F7E6CF"), 3, sr * 0.35);
        dc.DrawEllipse(F("#F5E4CC"), null, sun, sr, sr);
        for (int i = 0; i < 7; i++)
        {
            double len = w * (0.12 + Rn(i + 20) * 0.18), th = m * (0.012 + Rn(i + 30) * 0.012);
            double x = Wrap(Rn(i) * (w + len) + t * (3 + Rn(i + 40) * 3), w + len) - len;
            double y = h * (0.18 + Rn(i + 10) * 0.45);
            dc.DrawRoundedRectangle(F(i % 2 == 0 ? "#D6AEB2" : "#B79AB0"), null, new Rect(x, y, len, th), th / 2, th / 2);
        }
        var bp = new Pen(F("#6C5A72"), Math.Max(1.2, m * 0.0025)) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }; bp.Freeze();
        for (int i = 0; i < 4; i++)
        {
            double x = Wrap(w * (0.2 + Rn(i + 60) * 0.3) + t * 9, w * 1.3) - w * 0.15, y = h * (0.28 + Rn(i + 70) * 0.12) + Math.Sin(t * 0.8 + i) * 4;
            double s = m * (0.012 + Rn(i + 80) * 0.008), flap = Math.Sin(t * 3 + i * 2) * 0.35;
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(new Point(x - s, y - s * (0.4 + flap)), false, false);
                c.QuadraticBezierTo(new Point(x - s * 0.4, y - s * 0.6), new Point(x, y), true, true);
                c.QuadraticBezierTo(new Point(x + s * 0.4, y - s * 0.6), new Point(x + s, y - s * (0.4 + flap)), true, true);
            }
            g.Freeze();
            dc.DrawGeometry(null, bp, g);
        }
        dc.DrawGeometry(F("#A88E9E"), null, Hills(w, h, h * 0.80, h * 0.05, 2.2, 0.4));
        dc.DrawGeometry(F("#8C7590"), null, Hills(w, h, h * 0.87, h * 0.045, 3.1, 2.1));
        dc.DrawGeometry(F("#6E5C78"), null, Hills(w, h, h * 0.94, h * 0.035, 1.7, 4.0));
    }

    public static void Aurora(DrawingContext dc, double w, double h, double t)
    {
        dc.DrawRectangle(V(0, h, ("#1E2636", 0), ("#253043", 0.6), ("#2C394D", 1)), null, new Rect(0, 0, w, h));
        Stars(dc, w, h, t, 0.75, 50);
        var bands = new (double y, double amp, double th, double sp, string c)[]
        {
            (0.30, 0.06, 0.16, 0.18, "#86CDB4"),
            (0.40, 0.05, 0.12, 0.13, "#86B6CC"),
            (0.24, 0.04, 0.10, 0.10, "#A99CCB"),
        };
        for (int b = 0; b < bands.Length; b++)
        {
            var B = bands[b];
            int n = 60;
            var tops = new Point[n + 1];
            for (int i = 0; i <= n; i++)
            {
                double u = (double)i / n;
                tops[i] = new Point(w * u, h * (B.y + B.amp * Math.Sin(u * 5.5 + t * B.sp + b * 2) + B.amp * 0.5 * Math.Sin(u * 11 - t * B.sp * 1.3 + b)));
            }
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(tops[0], true, true);
                for (int i = 1; i <= n; i++) c.LineTo(tops[i], true, true);
                for (int i = n; i >= 0; i--) c.LineTo(new Point(tops[i].X, tops[i].Y + h * B.th * (0.7 + 0.3 * Math.Sin(i * 0.4 + t * 0.3))), true, true);
            }
            g.Freeze();
            var col = U.Col(B.c);
            var br = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
            br.GradientStops.Add(new GradientStop(Color.FromArgb(0, col.R, col.G, col.B), 0));
            br.GradientStops.Add(new GradientStop(Color.FromArgb(95, col.R, col.G, col.B), 0.75));
            br.GradientStops.Add(new GradientStop(Color.FromArgb(0, col.R, col.G, col.B), 1));
            br.Freeze();
            dc.DrawGeometry(br, null, g);
        }
        dc.DrawGeometry(F("#2E3A4F"), null, Hills(w, h, h * 0.84, h * 0.08, 3.3, 1.2));
        dc.DrawGeometry(F("#232D3E"), null, Hills(w, h, h * 0.92, h * 0.05, 2.1, 3.5));
    }

    public static void Night(DrawingContext dc, double w, double h, double t)
    {
        dc.DrawRectangle(V(0, h, ("#23273D", 0), ("#2C2E4A", 0.6), ("#383958", 1)), null, new Rect(0, 0, w, h));
        Stars(dc, w, h, t, 0.95, 70);
        double m = Math.Min(w, h);
        var c = new Point(w * 0.80, h * 0.20);
        double r = m * 0.07;
        Halo(dc, c, r, U.Col("#F1E8D0"), 2, r * 0.45);
        var moon = new CombinedGeometry(GeometryCombineMode.Exclude, new EllipseGeometry(c, r, r), new EllipseGeometry(new Point(c.X + r * 0.45, c.Y - r * 0.25), r * 0.85, r * 0.85));
        moon.Freeze();
        dc.DrawGeometry(F("#EFE6CC"), null, moon);
        double ph = t % 14;
        if (ph < 1.2)
        {
            double k = ph / 1.2;
            var a = new Point(w * (0.15 + 0.35 * k), h * (0.12 + 0.18 * k));
            var p = new Pen(new SolidColorBrush(Color.FromArgb((byte)(220 * (1 - k)), 255, 250, 230)), 2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            dc.DrawLine(p, a, new Point(a.X - w * 0.06, a.Y - h * 0.03));
        }
    }

    public static void Pastel(DrawingContext dc, double w, double h, double t)
    {
        dc.DrawRectangle(F("#F6F0EE"), null, new Rect(0, 0, w, h));
        var cols = new[] { "#EBD3D8", "#EEDCCB", "#DAD5EC", "#D2E4DC" };
        double m = Math.Max(w, h);
        for (int i = 0; i < 4; i++)
        {
            double tt = t * 0.06;
            var c = new Point(w * (0.25 + 0.5 * (0.5 + 0.5 * Math.Sin(tt * (1 + i * 0.3) + i * 1.7))), h * (0.25 + 0.5 * (0.5 + 0.5 * Math.Cos(tt * (0.8 + i * 0.25) + i * 2.3))));
            var col = U.Col(cols[i]);
            var br = new RadialGradientBrush(Color.FromArgb(200, col.R, col.G, col.B), Color.FromArgb(0, col.R, col.G, col.B));
            br.Freeze();
            dc.DrawEllipse(br, null, c, m * 0.45, m * 0.45);
        }
    }

    public static void Sea(DrawingContext dc, double w, double h, double t)
    {
        dc.DrawRectangle(V(0, h, ("#D5E6E5", 0), ("#BCD5D5", 0.5), ("#A2C2C3", 1)), null, new Rect(0, 0, w, h));
        var ray = new LinearGradientBrush(Color.FromArgb(30, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90); ray.Freeze();
        for (int i = 0; i < 4; i++)
        {
            double x = w * (0.15 + i * 0.24) + Math.Sin(t * 0.2 + i) * 20;
            var g = new StreamGeometry();
            using (var c = g.Open()) { c.BeginFigure(new Point(x, 0), true, true); c.LineTo(new Point(x + w * 0.05, 0), true, false); c.LineTo(new Point(x + w * 0.12, h * 0.7), true, false); c.LineTo(new Point(x + w * 0.02, h * 0.7), true, false); }
            g.Freeze();
            dc.DrawGeometry(ray, null, g);
        }
        var bp = new Pen(new SolidColorBrush(Color.FromArgb(110, 255, 255, 255)), 1.4); bp.Freeze();
        for (int i = 0; i < 10; i++)
        {
            double sp = 12 + Rn(i + 5) * 20;
            double y = h - Wrap(Rn(i) * h + t * sp, h * 1.1);
            double x = w * Rn(i + 9) + Math.Sin(t + i) * 6;
            double r = 2 + Rn(i + 13) * 5;
            dc.DrawEllipse(null, bp, new Point(x, y), r, r);
        }
        var waves = new (double y, double amp, double len, double sp, string c)[] { (0.66, 9, 0.35, 8, "#B3CFD0"), (0.75, 10, 0.28, -11, "#A3C4C6"), (0.85, 12, 0.40, 14, "#92B7BA"), (0.93, 9, 0.30, -8, "#82AAAE") };
        foreach (var W in waves)
        {
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(new Point(0, h), true, true);
                for (double x = 0; x <= w + 12; x += 12)
                    c.LineTo(new Point(x, h * W.y + W.amp * Math.Sin(x / (w * W.len) * Math.PI * 2 + t * W.sp / 20)), true, true);
                c.LineTo(new Point(w, h), true, false);
            }
            g.Freeze();
            dc.DrawGeometry(F(W.c), null, g);
        }
    }

    static readonly Geometry Leaf = Frz(Geometry.Parse("M0,-1 C0.62,-0.62 0.62,0.45 0,1 C-0.62,0.45 -0.62,-0.62 0,-1 Z"));
    static readonly Geometry Rib = Frz(Geometry.Parse("M0,-0.85 L0,1.25"));
    static Geometry Frz(Geometry g) { g.Freeze(); return g; }

    public static void Autumn(DrawingContext dc, double w, double h, double t)
    {
        dc.DrawRectangle(V(0, h, ("#F5EADB", 0), ("#EFDCC4", 0.6), ("#E8CDB0", 1)), null, new Rect(0, 0, w, h));
        double m = Math.Min(w, h);
        dc.DrawGeometry(F("#E3C3A3"), null, Hills(w, h, h * 0.86, h * 0.05, 2.4, 0.8));
        dc.DrawGeometry(F("#D8B290"), null, Hills(w, h, h * 0.93, h * 0.035, 1.6, 2.9));
        var cols = new[] { "#D79A79", "#DDB67E", "#C98A6E", "#D6BF8F", "#BF8C6C" };
        var rp = new Pen(F("#9C7058"), 0.08); rp.Freeze();
        for (int i = 0; i < 13; i++)
        {
            double sp = 18 + Rn(i + 3) * 26;
            double y = Wrap(Rn(i) * h * 1.2 + t * sp, h * 1.2) - h * 0.1;
            double x = w * Rn(i + 17) + Math.Sin(t * 0.7 + i * 1.3) * 40;
            double s = m * (0.012 + Rn(i + 29) * 0.016);
            double ang = Math.Sin(t * (0.6 + Rn(i + 31)) + i) * 50 + Rn(i + 37) * 180;
            dc.PushTransform(new TranslateTransform(x, y));
            dc.PushTransform(new RotateTransform(ang));
            dc.PushTransform(new ScaleTransform(s, s));
            dc.DrawGeometry(F(cols[i % cols.Length]), null, Leaf);
            dc.DrawGeometry(null, rp, Rib);
            dc.Pop(); dc.Pop(); dc.Pop();
        }
    }

    public static void OldPaper(DrawingContext dc, double w, double h, double t)
    {
        dc.DrawRectangle(F("#EFE2C4"), null, new Rect(0, 0, w, h));
        var vig = new RadialGradientBrush { GradientOrigin = new Point(0.5, 0.45), Center = new Point(0.5, 0.45), RadiusX = 0.75, RadiusY = 0.75 };
        vig.GradientStops.Add(new GradientStop(Color.FromArgb(0, 150, 110, 60), 0.55));
        vig.GradientStops.Add(new GradientStop(Color.FromArgb(70, 150, 110, 60), 1));
        vig.Freeze();
        dc.DrawRectangle(vig, null, new Rect(0, 0, w, h));
        double m = Math.Min(w, h);
        var p = new Pen(new SolidColorBrush(Color.FromArgb(26, 120, 80, 40)), m * 0.008); p.Freeze();
        dc.DrawEllipse(null, p, new Point(w * 0.86, h * 0.78), m * 0.075, m * 0.072);
    }

    static Brush corkTile;
    public static void Cork(DrawingContext dc, double w, double h, double t)
    {
        dc.DrawRectangle(F("#DCC6A6"), null, new Rect(0, 0, w, h));
        if (corkTile == null)
        {
            var dg = new DrawingGroup();
            dg.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, 90, 90))));
            var rnd = new Random(5);
            for (int i = 0; i < 70; i++)
            {
                double r = 0.8 + rnd.NextDouble() * rnd.NextDouble() * 2.6;
                var c = rnd.NextDouble() < 0.6 ? Color.FromArgb(85, 160, 125, 85) : Color.FromArgb(85, 240, 222, 195);
                dg.Children.Add(new GeometryDrawing(new SolidColorBrush(c), null, new EllipseGeometry(new Point(rnd.NextDouble() * 90, rnd.NextDouble() * 90), r, r * (0.7 + rnd.NextDouble() * 0.5))));
            }
            var b = new DrawingBrush(dg) { TileMode = TileMode.Tile, Viewport = new Rect(0, 0, 90, 90), ViewportUnits = BrushMappingMode.Absolute, Viewbox = new Rect(0, 0, 90, 90), ViewboxUnits = BrushMappingMode.Absolute, Stretch = Stretch.None };
            b.Freeze();
            corkTile = b;
        }
        dc.DrawRectangle(corkTile, null, new Rect(0, 0, w, h));
        var vig = new RadialGradientBrush { RadiusX = 0.8, RadiusY = 0.8 };
        vig.GradientStops.Add(new GradientStop(Color.FromArgb(0, 90, 55, 20), 0.6));
        vig.GradientStops.Add(new GradientStop(Color.FromArgb(30, 90, 60, 30), 1));
        vig.Freeze();
        dc.DrawRectangle(vig, null, new Rect(0, 0, w, h));
    }

    public static void Chalk(DrawingContext dc, double w, double h, double t)
    {
        dc.DrawRectangle(F("#3A4D47"), null, new Rect(0, 0, w, h));
        var p = new Pen(new SolidColorBrush(Color.FromArgb(10, 255, 255, 255)), Math.Min(w, h) * 0.09) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }; p.Freeze();
        dc.DrawLine(p, new Point(w * 0.12, h * 0.25), new Point(w * 0.55, h * 0.18));
        dc.DrawLine(p, new Point(w * 0.40, h * 0.70), new Point(w * 0.88, h * 0.62));
        var vig = new RadialGradientBrush { RadiusX = 0.8, RadiusY = 0.8 };
        vig.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0, 0, 0), 0.55));
        vig.GradientStops.Add(new GradientStop(Color.FromArgb(70, 0, 0, 0), 1));
        vig.Freeze();
        dc.DrawRectangle(vig, null, new Rect(0, 0, w, h));
    }
}

/// <summary>Simple value noise, used for things like the cover texture.</summary>
public static class Art
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static double H(int x, int y)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + y * 668265263);
            h = (h ^ (h >> 13)) * 1274126177;
            h ^= h >> 16;
            return (h & 0xFFFFFF) / 16777215.0;
        }
    }

    public static double Noise(double x, double y)
    {
        int xi = (int)Math.Floor(x), yi = (int)Math.Floor(y);
        double xf = x - xi, yf = y - yi;
        double u = xf * xf * (3 - 2 * xf), v = yf * yf * (3 - 2 * yf);
        double a = H(xi, yi), b = H(xi + 1, yi), c = H(xi, yi + 1), d = H(xi + 1, yi + 1);
        return a + (b - a) * u + (c - a) * v + (a - b - c + d) * u * v;
    }

    public static double Fbm(double x, double y, int oct = 5)
    {
        double s = 0, amp = 0.5, norm = 0;
        for (int i = 0; i < oct; i++)
        {
            s += Noise(x, y) * amp; norm += amp;
            double nx = x * 1.6 + y * 1.2, ny = -x * 1.2 + y * 1.6;
            x = nx + 17.3; y = ny + 9.1;
            amp *= 0.5;
        }
        return s / norm;
    }
}
