using System.Windows.Shapes;

namespace Scrapbook.Board;

/// <summary>
/// Round die-cut stickers, drawn as vector Drawings in a 100 × 100 box: a white sticker disc with a soft edge and either
/// a color emoji or one of the Creaps stickers (flat pastel art, a little face on some). Everything scales cleanly.
/// Item.Style = "emoji" (Item.Text = the emoji) or a Creaps sticker id.
/// </summary>
public static class Stickers
{
    // NOTE: ids are stored in notebooks (Item.Style); do not rename them.
    public static readonly string[] Creaps =
    {
        "sun", "cloud", "rainbow", "heart", "star", "coffee", "cat", "flower", "moon", "thumbs", "sparkles", "leaf", "gift", "music", "check", "wow",
        "pizza", "icecream", "cake", "balloon", "camera", "book", "pencil", "cactus", "mushroom", "strawberry", "planet", "rocket", "plane", "bulb", "dog", "crown",
    };
    public static readonly string[] Emoji =
    {
        "😀", "😂", "😍", "🥰", "😎", "🤩", "🥳", "😴",
        "😭", "🤔", "👍", "👏", "🙌", "💪", "❤️", "🔥",
        "✨", "⭐", "🌈", "☀️", "🌙", "🌸", "🍀", "🎉",
        "🎁", "☕", "🍕", "🐱", "🐶", "🦋", "💯", "✅",
    };
    public const string EmojiStyle = "emoji";

    public static string Name(string style, string text) => style == EmojiStyle ? text : Loc.T("sticker." + style);

    static readonly Dictionary<string, DrawingImage> cache = new();

    /// <summary>The sticker as a scalable element (fills its container, keeps a square aspect).</summary>
    public static FrameworkElement Make(string style, string text)
    {
        var g = new Grid { Width = 100, Height = 100, Clip = Disc };
        if (style == EmojiStyle)
        {
            g.Children.Add(new Image { Source = Img("_emoji"), Width = 100, Height = 100 });
            // the color emoji as a vector drawing (Emoji.Wpf), sized to sit inside the white disc
            var em = new Image { Width = 75, Height = 75, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Stretch = Stretch.Uniform, IsHitTestVisible = false };
            global::Emoji.Wpf.Image.SetSource(em, string.IsNullOrEmpty(text) ? "🙂" : text);
            g.Children.Add(em);
        }
        else g.Children.Add(new Image { Source = Img(Creaps.Contains(style) ? style : "star"), Width = 100, Height = 100 });
        return new Viewbox { Child = g, Stretch = Stretch.Uniform };
    }

    static readonly Geometry Disc = Frz(new EllipseGeometry(new Point(50, 50), 49.5, 49.5));

    static DrawingImage Img(string id)
    {
        if (cache.TryGetValue(id, out var di)) return di;
        var dg = new DrawingGroup();
        using (var dc = dg.Open())
        {
            Base(dc, id == "_emoji" ? null : Bg(id));
            if (id != "_emoji") Art(dc, id);
        }
        dg.Freeze();
        di = new DrawingImage(dg);
        di.Freeze();
        return cache[id] = di;
    }

    // ------------------------------------------------------------------ palette
    const string Ink = "#4A3436";
    static readonly Dictionary<string, SolidColorBrush> brushes = new();
    static SolidColorBrush B(string hex)
    {
        if (!brushes.TryGetValue(hex, out var b)) { b = new SolidColorBrush(U.Col(hex)); b.Freeze(); brushes[hex] = b; }
        return b;
    }
    static Pen P(string hex, double w, PenLineCap cap = PenLineCap.Round)
    {
        var p = new Pen(B(hex), w) { StartLineCap = cap, EndLineCap = cap, LineJoin = PenLineJoin.Round };
        p.Freeze();
        return p;
    }
    static Geometry Frz(Geometry g) { g.Freeze(); return g; }
    static Geometry G(string data) => Frz(Geometry.Parse(data));
    static Point Pt(double x, double y) => new(x, y);

    // richer discs that contrast with the art (often the complementary hue), so each sticker reads at a glance
    static string Bg(string id) => id switch
    {
        "sun" => "#8FC8F5", "cloud" => "#6FA9E6", "rainbow" => "#B79DEB", "heart" => "#93D9BC", "star" => "#8E9BEB", "coffee" => "#7FCBA6",
        "cat" => "#93C3F0", "flower" => "#7FCFC6", "moon" => "#4C5AA8", "thumbs" => "#FFC871", "sparkles" => "#7465CF", "leaf" => "#FFBE85",
        "gift" => "#86C3EE", "music" => "#FFCF6E", "check" => "#FFDF8A", "wow" => "#FF9A6A",
        "pizza" => "#7DC4E8", "icecream" => "#7FCFC6", "cake" => "#9C8BEA", "balloon" => "#8FC8F5", "camera" => "#FF9A6A", "book" => "#FFCF6E",
        "pencil" => "#7465CF", "cactus" => "#FFBE85", "mushroom" => "#93D9BC", "strawberry" => "#B79DEB", "planet" => "#4C5AA8", "rocket" => "#6FA9E6",
        "plane" => "#FF9AB0", "bulb" => "#5E6BC4", "dog" => "#8FD3B0", "crown" => "#E0709A", _ => "#C9C1B2"
    };

    const double OL = 1.8;   // illustration line width (in the 100 × 100 box)

    /// <summary>A deeper shade of a color: the illustration line around each art shape.</summary>
    static string Dark(string hex, double k = 0.42)
    {
        var c = U.Col(hex);
        byte D(byte v) => (byte)Math.Clamp(Math.Round(v * (1 - k)), 0, 255);
        return $"#FF{D(c.R):X2}{D(c.G):X2}{D(c.B):X2}";
    }

    /// <summary>Filled art shape with its darker illustration line.</summary>
    static void Fill(DrawingContext dc, string hex, Geometry g, string line = null) => dc.DrawGeometry(B(hex), P(line ?? Dark(hex), OL), g);
    static void Oval(DrawingContext dc, string hex, double x, double y, double rx, double ry, string line = null) => dc.DrawEllipse(B(hex), P(line ?? Dark(hex), OL), Pt(x, y), rx, ry);


    /// <summary>White sticker disc with a soft edge; inner pastel disc for the Creaps stickers.</summary>
    static void Base(DrawingContext dc, string inner)
    {
        var white = new RadialGradientBrush(Colors.White, U.Col("#F7F5F1")) { GradientOrigin = new Point(0.42, 0.36), Center = new Point(0.5, 0.5), RadiusX = 0.55, RadiusY = 0.55 };
        white.Freeze();
        // white die-cut ring with a soft grey outer edge (separates it from cream or white paper)
        dc.DrawEllipse(white, P("#4D6B6258", 1.1), Pt(50, 50), 48.5, 48.5);
        if (inner != null)
        {
            dc.DrawEllipse(B(inner), P(Dark(inner, 0.18), 1), Pt(50, 50), 44.6, 44.6);
        }
        else dc.DrawEllipse(null, P("#16000000", 0.7), Pt(50, 50), 46.2, 46.2);
    }

    // ------------------------------------------------------------------ pieces
    /// <summary>Little face: two eyes with a glint, a smile and pink cheeks. s = scale.</summary>
    static void Face(DrawingContext dc, double cx, double cy, double s = 1, bool cheeks = true, bool closed = false)
    {
        if (cheeks)
        {
            dc.DrawEllipse(B("#88FF7F9C"), null, Pt(cx - 10.5 * s, cy + 4.2 * s), 3.4 * s, 2.1 * s);
            dc.DrawEllipse(B("#88FF7F9C"), null, Pt(cx + 10.5 * s, cy + 4.2 * s), 3.4 * s, 2.1 * s);
        }
        if (closed)
        {
            dc.DrawGeometry(null, P(Ink, 1.7 * s), Arc(cx - 6.5 * s, cy, 2.6 * s, true));
            dc.DrawGeometry(null, P(Ink, 1.7 * s), Arc(cx + 6.5 * s, cy, 2.6 * s, true));
        }
        else
        {
            foreach (var ex in new[] { cx - 6.5 * s, cx + 6.5 * s })
            {
                dc.DrawEllipse(B(Ink), null, Pt(ex, cy), 2.35 * s, 2.6 * s);
                dc.DrawEllipse(Brushes.White, null, Pt(ex + 0.8 * s, cy - 0.9 * s), 0.8 * s, 0.8 * s);
            }
        }
        var m = new StreamGeometry();
        using (var c = m.Open())
        {
            c.BeginFigure(Pt(cx - 2.8 * s, cy + 3.6 * s), false, false);
            c.QuadraticBezierTo(Pt(cx, cy + 6.6 * s), Pt(cx + 2.8 * s, cy + 3.6 * s), true, true);
        }
        m.Freeze();
        dc.DrawGeometry(null, P(Ink, 1.6 * s), m);
    }

    /// <summary>Small arc (closed eye, cloud edge): a half circle opening up (smile) or down.</summary>
    static Geometry Arc(double cx, double cy, double r, bool down)
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(Pt(cx - r, cy), false, false);
            c.ArcTo(Pt(cx + r, cy), new Size(r, r), 0, false, down ? SweepDirection.Counterclockwise : SweepDirection.Clockwise, true, true);
        }
        g.Freeze();
        return g;
    }

    /// <summary>Four-point sparkle with curved sides.</summary>
    static Geometry Sparkle(double cx, double cy, double r)
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(Pt(cx, cy - r), true, true);
            c.QuadraticBezierTo(Pt(cx + r * 0.16, cy - r * 0.16), Pt(cx + r, cy), true, true);
            c.QuadraticBezierTo(Pt(cx + r * 0.16, cy + r * 0.16), Pt(cx, cy + r), true, true);
            c.QuadraticBezierTo(Pt(cx - r * 0.16, cy + r * 0.16), Pt(cx - r, cy), true, true);
            c.QuadraticBezierTo(Pt(cx - r * 0.16, cy - r * 0.16), Pt(cx, cy - r), true, true);
        }
        g.Freeze();
        return g;
    }

    /// <summary>Union of circles (clouds, scalloped badge).</summary>
    static Geometry Blobs(params (double x, double y, double r)[] cs)
    {
        Geometry acc = null;
        foreach (var (x, y, r) in cs)
        {
            var e = new EllipseGeometry(Pt(x, y), r, r);
            acc = acc == null ? e : new CombinedGeometry(GeometryCombineMode.Union, acc, e);
        }
        return Frz(acc.GetFlattenedPathGeometry(0.05, ToleranceType.Absolute));
    }

    static Geometry Cloud(double cx, double cy, double k)
    {
        var bumps = Blobs((cx - 13 * k, cy + 2 * k, 9 * k), (cx - 2 * k, cy - 5 * k, 12 * k), (cx + 11 * k, cy + 1 * k, 9.5 * k), (cx + 3 * k, cy + 5 * k, 8 * k), (cx - 8 * k, cy + 6 * k, 7 * k));
        var flat = new RectangleGeometry(new Rect(cx - 20 * k, cy + 1 * k, 40 * k, 10 * k), 5 * k, 5 * k);
        return Frz(new CombinedGeometry(GeometryCombineMode.Union, bumps, flat).GetFlattenedPathGeometry(0.05, ToleranceType.Absolute));
    }

    /// <summary>Art shape with a darker "thickness" below it and an illustration line around both.</summary>
    static void Shadowed(DrawingContext dc, Geometry g, string fill, string shade, double dy = 2.4, string line = null)
    {
        var pen = P(line ?? Dark(shade, 0.35), OL);
        dc.PushTransform(new TranslateTransform(0, dy));
        dc.DrawGeometry(B(shade), pen, g);
        dc.Pop();
        dc.DrawGeometry(B(fill), pen, g);
    }

    static Geometry Star(double cx, double cy, double r, double inner = 0.5)
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            for (int i = 0; i < 10; i++)
            {
                double a = -Math.PI / 2 + i * Math.PI / 5, rr = i % 2 == 0 ? r : r * inner;
                var p = Pt(cx + Math.Cos(a) * rr, cy + Math.Sin(a) * rr);
                if (i == 0) c.BeginFigure(p, true, true); else c.LineTo(p, true, true);
            }
        }
        g.Freeze();
        return g;
    }

    static Geometry Heart(double cx, double cy, double w, double h)
    {
        double x0 = cx - w / 2, y0 = cy - h / 2;
        Point Q(double u, double v) => Pt(x0 + u * w, y0 + v * h);
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(Q(0.5, 1), true, true);
            c.BezierTo(Q(0.2, 0.78), Q(0, 0.56), Q(0, 0.31), true, true);
            c.BezierTo(Q(0, 0.12), Q(0.14, 0), Q(0.29, 0), true, true);
            c.BezierTo(Q(0.4, 0), Q(0.47, 0.07), Q(0.5, 0.16), true, true);
            c.BezierTo(Q(0.53, 0.07), Q(0.6, 0), Q(0.71, 0), true, true);
            c.BezierTo(Q(0.86, 0), Q(1, 0.12), Q(1, 0.31), true, true);
            c.BezierTo(Q(1, 0.56), Q(0.8, 0.78), Q(0.5, 1), true, true);
        }
        g.Freeze();
        return g;
    }

    // ------------------------------------------------------------------ the Creaps stickers
    static void Art(DrawingContext dc, string id)
    {
        switch (id)
        {
            case "sun":
                {
                    for (int i = 0; i < 8; i++)
                    {
                        double a = i * Math.PI / 4 + Math.PI / 8;
                        var r0 = Pt(50 + Math.Cos(a) * 28.5, 51 + Math.Sin(a) * 28.5); var r1 = Pt(50 + Math.Cos(a) * 34.5, 51 + Math.Sin(a) * 34.5);
                        dc.DrawLine(P("#C98A12", 6 + 2 * OL), r0, r1);
                        dc.DrawLine(P("#FFC23F", 6), r0, r1);
                    }
                    Oval(dc, "#F5B030", 50, 53, 21.5, 21.5, "#C98A12");
                    Oval(dc, "#FFD45E", 50, 51, 21.5, 21.5, "#C98A12");
                    dc.DrawEllipse(B("#66FFFFFF"), null, Pt(42, 42), 4.2, 2.6);
                    Face(dc, 50, 52);
                    break;
                }
            case "cloud":
                {
                    var c = Cloud(50, 50, 1.25);
                    Shadowed(dc, c, "#FFFFFF", "#C4DAF2", 3, "#3F6FA8");
                    Face(dc, 50, 53, 0.95);
                    // two little rain drops
                    Fill(dc, "#FFFFFF", G("M37,70 C37,70 34,74.5 34,76.5 A3,3 0 0 0 40,76.5 C40,74.5 37,70 37,70 Z"), "#3F6FA8");
                    Fill(dc, "#FFFFFF", G("M61,72 C61,72 58.5,75.8 58.5,77.4 A2.5,2.5 0 0 0 63.5,77.4 C63.5,75.8 61,72 61,72 Z"), "#3F6FA8");
                    break;
                }
            case "rainbow":
                {
                    string[] cols = { "#FF7F70", "#FFB547", "#FFE066", "#7ED69A", "#6FB6FF" };
                    {
                        // one dark line around the whole band
                        var o = new StreamGeometry();
                        using (var cx = o.Open()) { cx.BeginFigure(Pt(50 - 20.2, 64), false, false); cx.ArcTo(Pt(50 + 20.2, 64), new Size(20.2, 20.2), 0, false, SweepDirection.Clockwise, true, false); }
                        o.Freeze();
                        dc.DrawGeometry(null, P("#6A4FB0", 27 + 2 * OL, PenLineCap.Flat), o);
                    }
                    for (int i = 0; i < cols.Length; i++)
                    {
                        double r = 31 - i * 5.4;
                        var g = new StreamGeometry();
                        using (var cx = g.Open()) { cx.BeginFigure(Pt(50 - r, 64), false, false); cx.ArcTo(Pt(50 + r, 64), new Size(r, r), 0, false, SweepDirection.Clockwise, true, false); }
                        g.Freeze();
                        dc.DrawGeometry(null, P(cols[i], 5.6, PenLineCap.Flat), g);
                    }
                    var left = Cloud(23.5, 64, 0.5); var right = Cloud(76.5, 64, 0.5);
                    Shadowed(dc, left, "#FFFFFF", "#DCD2F7", 1.6, "#6A4FB0");
                    Shadowed(dc, right, "#FFFFFF", "#DCD2F7", 1.6, "#6A4FB0");
                    break;
                }
            case "heart":
                {
                    var h = Heart(50, 52, 54, 48);
                    Shadowed(dc, h, "#FF7FA2", "#E45C83", 2.6, "#B03860");
                    dc.DrawEllipse(B("#77FFFFFF"), null, Pt(37, 41), 4.5, 3);
                    Face(dc, 50, 51, 1, cheeks: false);
                    dc.DrawEllipse(B("#99FFC7D6"), null, Pt(39, 55.5), 3.4, 2.1);
                    dc.DrawEllipse(B("#99FFC7D6"), null, Pt(61, 55.5), 3.4, 2.1);
                    break;
                }
            case "star":
                {
                    var s = Star(50, 53, 31, 0.52);
                    dc.PushTransform(new TranslateTransform(0, 2.2));
                    dc.DrawGeometry(B("#C98A12"), P("#C98A12", 7 + 2 * OL), s);
                    dc.Pop();
                    dc.DrawGeometry(B("#C98A12"), P("#C98A12", 7 + 2 * OL), s);
                    dc.PushTransform(new TranslateTransform(0, 2.2));
                    dc.DrawGeometry(B("#F2AE2E"), P("#F2AE2E", 7), s);
                    dc.Pop();
                    dc.DrawGeometry(B("#FFD45E"), P("#FFD45E", 7), s);
                    dc.DrawEllipse(B("#66FFFFFF"), null, Pt(43, 41), 3.6, 2.3);
                    Face(dc, 50, 55, 0.92);
                    break;
                }
            case "coffee":
                {
                    // steam
                    dc.DrawGeometry(null, P("#E6FFFFFF", 3), G("M42,30 C38,26 46,23 42,18"));
                    dc.DrawGeometry(null, P("#E6FFFFFF", 3), G("M53,30 C49,26 57,23 53,18"));
                    // saucer
                    Oval(dc, "#D9E6EC", 47, 74.5, 25, 5.2, "#3E7F66");
                    Oval(dc, "#FFFFFF", 47, 73, 25, 5.2, "#3E7F66");
                    // handle
                    dc.DrawEllipse(null, P("#B5473A", 5 + 2 * OL), Pt(66.5, 51), 7, 7.5);
                    dc.DrawEllipse(null, P("#FF8E7E", 5), Pt(66.5, 51), 7, 7.5);
                    // cup
                    var cup = G("M27,37 H67 V55 A16,16 0 0 1 51,71 H43 A16,16 0 0 1 27,55 Z");
                    Fill(dc, "#FFA092", cup, "#B5473A");
                    dc.DrawGeometry(B("#F5826F"), null, G("M27.9,58 A16,16 0 0 0 43,70.1 H51 A16,16 0 0 0 66.1,58 Z"));
                    dc.DrawGeometry(null, P("#B5473A", OL), cup);
                    Oval(dc, "#FFC2B8", 47, 37, 20, 4.6, "#B5473A");
                    dc.DrawEllipse(B("#9A6040"), null, Pt(47, 37.6), 16.5, 3.3);
                    Face(dc, 47, 51, 0.9);
                    break;
                }
            case "cat":
                {
                    // ears
                    dc.DrawGeometry(B("#A8561C"), P("#A8561C", 4 + 2 * OL), G("M27,47 L30,23 L47,36 Z"));
                    dc.DrawGeometry(B("#A8561C"), P("#A8561C", 4 + 2 * OL), G("M73,47 L70,23 L53,36 Z"));
                    dc.DrawGeometry(B("#FFA857"), P("#FFA857", 4), G("M27,47 L30,23 L47,36 Z"));
                    dc.DrawGeometry(B("#FFA857"), P("#FFA857", 4), G("M73,47 L70,23 L53,36 Z"));
                    dc.DrawGeometry(B("#FF9EB5"), P("#FF9EB5", 2), G("M31.5,40 L33,29 L41,35.5 Z"));
                    dc.DrawGeometry(B("#FF9EB5"), P("#FF9EB5", 2), G("M68.5,40 L67,29 L59,35.5 Z"));
                    // head
                    Oval(dc, "#EE8A3C", 50, 58.6, 26, 21, "#A8561C");
                    Oval(dc, "#FFA857", 50, 56.6, 26, 21, "#A8561C");
                    // stripes
                    dc.DrawLine(P("#E07A2C", 2.6), Pt(50, 37.5), Pt(50, 43));
                    dc.DrawLine(P("#E07A2C", 2.6), Pt(44, 38.5), Pt(45, 43));
                    dc.DrawLine(P("#E07A2C", 2.6), Pt(56, 38.5), Pt(55, 43));
                    // muzzle
                    dc.DrawEllipse(B("#FFE6CC"), null, Pt(50, 64), 9.5, 6.5);
                    Face(dc, 50, 55, 1, cheeks: true);
                    dc.DrawGeometry(B("#FF8FA3"), null, G("M48,60.2 H52 L50,62.4 Z"));
                    // whiskers
                    var wp = P("#994A3436", 1.2);
                    dc.DrawLine(wp, Pt(30, 61), Pt(39, 62)); dc.DrawLine(wp, Pt(30.5, 66), Pt(39, 64.5));
                    dc.DrawLine(wp, Pt(70, 61), Pt(61, 62)); dc.DrawLine(wp, Pt(69.5, 66), Pt(61, 64.5));
                    break;
                }
            case "flower":
                {
                    // leaves + stem
                    dc.DrawGeometry(null, P("#2F7D52", 3.4 + 2 * OL), G("M50,62 C50,70 50,76 50,82"));
                    dc.DrawGeometry(null, P("#5CC07F", 3.4), G("M50,62 C50,70 50,76 50,82"));
                    Fill(dc, "#7ED69A", G("M50,76 C43,76 37,72 35,66 C42,65 48,69 50,76 Z"), "#2F7D52");
                    Fill(dc, "#7ED69A", G("M50,72 C57,72 63,68 65,62 C58,61 52,65 50,72 Z"), "#2F7D52");
                    // petals
                    for (int i = 0; i < 5; i++)
                    {
                        double a = -Math.PI / 2 + i * 2 * Math.PI / 5;
                        Oval(dc, "#F07AA0", 50 + Math.Cos(a) * 14, 45 + Math.Sin(a) * 14 + 1.6, 11, 11, "#B0406A");
                    }
                    for (int i = 0; i < 5; i++)
                    {
                        double a = -Math.PI / 2 + i * 2 * Math.PI / 5;
                        dc.DrawEllipse(B("#FFA3C0"), null, Pt(50 + Math.Cos(a) * 14, 45 + Math.Sin(a) * 14), 11 - OL / 2, 11 - OL / 2);
                    }
                    Oval(dc, "#FFD45E", 50, 45, 11, 11, "#C98A12");
                    Face(dc, 50, 44.5, 0.62, cheeks: false);
                    break;
                }
            case "moon":
                {
                    var crescent = Frz(new CombinedGeometry(GeometryCombineMode.Exclude, new EllipseGeometry(Pt(47, 52), 25, 25), new EllipseGeometry(Pt(60, 42), 21, 21)));
                    Shadowed(dc, crescent, "#FFD45E", "#F2AE2E", 2.2, "#8A5E0A");
                    Face(dc, 34, 58, 0.72, cheeks: true, closed: true);
                    dc.DrawGeometry(B("#FFFFFF"), null, Sparkle(68, 30, 6));
                    dc.DrawGeometry(B("#FFFFFF"), null, Sparkle(75, 56, 4));
                    dc.DrawEllipse(B("#FFFFFF"), null, Pt(63, 70), 1.6, 1.6);
                    dc.DrawEllipse(B("#FFFFFF"), null, Pt(56, 24), 1.3, 1.3);
                    break;
                }
            case "thumbs":
                {
                    // cuff
                    Fill(dc, "#5C9FE8", G("M24,46 H35 V76 H24 A3,3 0 0 1 21,73 V49 A3,3 0 0 1 24,46 Z"), "#2D5F9E");
                    // hand
                    var hand = G("M35,47 C40,46 44,42 46,35 L48,27 C49,22 56,22 56.5,28 C57,32 56,37 55,43 H69 A5.5,5.5 0 0 1 69,54 A5.2,5.2 0 0 1 68,64 A5,5 0 0 1 66,73 A4.8,4.8 0 0 1 61,77 H35 Z");
                    Shadowed(dc, hand, "#FFD7B0", "#F0AE80", 2.2, "#A8603A");
                    var crease = P("#C77E52", 1.8);
                    dc.DrawLine(crease, Pt(56, 54), Pt(68, 54));
                    dc.DrawLine(crease, Pt(57, 64), Pt(67, 64));
                    dc.DrawLine(crease, Pt(57, 73), Pt(64, 73));
                    dc.DrawGeometry(B("#FFFFFF"), null, Sparkle(72, 31, 5.5));
                    dc.DrawGeometry(B("#FFFFFF"), null, Sparkle(31, 31, 3.6));
                    break;
                }
            case "sparkles":
                {
                    dc.PushTransform(new TranslateTransform(0, 2));
                    Fill(dc, "#F2AE2E", Sparkle(44, 54, 23), "#8A5E0A");
                    dc.Pop();
                    Fill(dc, "#FFD45E", Sparkle(44, 54, 23), "#8A5E0A");
                    Fill(dc, "#FF9EBB", Sparkle(68, 32, 11), "#A83A66");
                    Fill(dc, "#9ED2FF", Sparkle(69, 68, 8), "#2D5F9E");
                    dc.DrawEllipse(B("#FFFFFF"), null, Pt(28, 30), 2.4, 2.4);
                    break;
                }
            case "leaf":
                {
                    var leaf = G("M27,75 C25,49 41,29 75,25 C77,55 59,75 27,75 Z");
                    Shadowed(dc, leaf, "#7ED69A", "#4FB373", 2.4, "#2F7D52");
                    dc.DrawGeometry(null, P("#2F7D52", 2.6), G("M24,79 C38,62 52,46 68,32"));
                    dc.DrawGeometry(null, P("#3F9A64", 2), G("M43,58 C43,51 44,46 46,42"));
                    dc.DrawGeometry(null, P("#3F9A64", 2), G("M52,48 C57,48 62,47 66,44"));
                    Face(dc, 53.5, 60, 0.66, cheeks: true);
                    break;
                }
            case "gift":
                {
                    var box = G("M29,46 H71 V71 A4,4 0 0 1 67,75 H33 A4,4 0 0 1 29,71 Z");
                    Fill(dc, "#FF7FA2", box, "#B03860");
                    dc.DrawGeometry(B("#E45C83"), null, G("M29.9,46.9 H70.1 V51 H29.9 Z"));
                    dc.DrawRectangle(B("#FFD45E"), P("#C98A12", OL), new Rect(45.5, 46, 9, 29));
                    Fill(dc, "#FF9AB8", G("M26,38 A3,3 0 0 1 29,35 H71 A3,3 0 0 1 74,38 V45 A2,2 0 0 1 72,47 H28 A2,2 0 0 1 26,45 Z"), "#B03860");
                    dc.DrawRectangle(B("#FFD45E"), P("#C98A12", OL), new Rect(45.5, 35, 9, 12));
                    // bow
                    Fill(dc, "#FFD45E", G("M50,34 C44,22 32,24 36,31 C38,35 45,35 50,34 Z"), "#C98A12");
                    Fill(dc, "#FFD45E", G("M50,34 C56,22 68,24 64,31 C62,35 55,35 50,34 Z"), "#C98A12");
                    Oval(dc, "#F2AE2E", 50, 33.5, 4, 3.6, "#C98A12");
                    break;
                }
            case "music":
                {
                    var note = new GeometryGroup { FillRule = FillRule.Nonzero };
                    note.Children.Add(Geometry.Parse("M39.5,31 L66.5,24 V32.5 L39.5,39.5 Z"));
                    note.Children.Add(new RectangleGeometry(new Rect(39.5, 31, 5, 34)));
                    note.Children.Add(new RectangleGeometry(new Rect(61.5, 24, 5, 34)));
                    note.Children.Add(new EllipseGeometry(Pt(36.5, 65), 8.4, 6.4, new RotateTransform(-22, 36.5, 65)));
                    note.Children.Add(new EllipseGeometry(Pt(58.5, 58), 8.4, 6.4, new RotateTransform(-22, 58.5, 58)));
                    note.Freeze();
                    Shadowed(dc, note, "#9D7FF0", "#7A5AD8", 2.4, "#4A2F9E");
                    Fill(dc, "#FFFFFF", Sparkle(25, 36, 5.5), "#B07A10");
                    Fill(dc, "#FF9EBB", Sparkle(76, 68, 4.5), "#A83A66");
                    break;
                }
            case "check":
                {
                    var pts = new List<(double, double, double)>();
                    for (int i = 0; i < 12; i++) { double a = i * Math.PI / 6; pts.Add((50 + Math.Cos(a) * 25, 50 + Math.Sin(a) * 25, 8.5)); }
                    pts.Add((50, 50, 26));
                    var badge = Blobs(pts.ToArray());
                    Shadowed(dc, badge, "#5CC783", "#3DA866", 2.4, "#24704A");
                    dc.DrawGeometry(null, P("#FFFFFF", 6.5), G("M38,50.5 L46.5,59 L63,42.5"));
                    break;
                }
            // ---------------- second set
            case "pizza":
                {
                    var slice = G("M27,34 Q50,27 73,34 L53,77 Q50,81 47,77 Z");
                    Shadowed(dc, slice, "#FFD45E", "#F2AE2E", 2.2, "#A8651D");
                    Fill(dc, "#E8A25A", G("M24,31 Q50,21 76,31 A3,3 0 0 1 77,35.5 Q50,27 23,35.5 A3,3 0 0 1 24,31 Z"), "#A8651D");
                    Oval(dc, "#E5533D", 39.5, 41.5, 5, 4.6, "#9E2F22");
                    Oval(dc, "#E5533D", 61, 42.5, 4.6, 4.2, "#9E2F22");
                    Oval(dc, "#E5533D", 50.5, 66, 3.8, 3.5, "#9E2F22");
                    dc.DrawEllipse(B("#66FFFFFF"), null, Pt(38, 40), 1.6, 1.1);
                    dc.DrawEllipse(B("#66FFFFFF"), null, Pt(60, 41), 1.4, 1);
                    Face(dc, 50, 51, 0.78);
                    break;
                }
            case "icecream":
                {
                    var cone = G("M35,51 H65 L52,81 Q50,84 48,81 Z");
                    Fill(dc, "#F2C27B", cone, "#A8722E");
                    dc.PushClip(cone);
                    var w = P("#D9A05A", 1.5);
                    for (int i = -2; i < 4; i++) { dc.DrawLine(w, Pt(30 + i * 8, 51), Pt(48 + i * 8, 85)); dc.DrawLine(w, Pt(70 - i * 8, 51), Pt(52 - i * 8, 85)); }
                    dc.Pop();
                    dc.DrawGeometry(null, P("#A8722E", OL), cone);
                    var scoop = Blobs((50, 40, 16.5), (37, 49, 7.5), (46, 52, 7), (55, 52, 7), (63, 49, 7.5));
                    Shadowed(dc, scoop, "#FF8FB1", "#E9688F", 2, "#B03860");
                    dc.DrawEllipse(B("#77FFFFFF"), null, Pt(41, 32), 3.6, 2.3);
                    foreach (var (x, y, c, a) in new[] { (58.0, 31.0, "#FFE066", 30.0), (37.0, 41.0, "#7FD0FF", -20.0), (62.0, 42.0, "#FFFFFF", 70.0), (45.0, 29.0, "#8FE3B0", -50.0) })
                    {
                        dc.PushTransform(new RotateTransform(a, x, y));
                        dc.DrawLine(P(c, 2.2), Pt(x - 2, y), Pt(x + 2, y));
                        dc.Pop();
                    }
                    Oval(dc, "#E5334D", 50, 22, 4.4, 4.4, "#9E2033");
                    dc.DrawGeometry(null, P("#2F7D52", 1.6), G("M51,18 C52,14 55,12 58,12"));
                    Face(dc, 50, 42, 0.82);
                    break;
                }
            case "cake":
                {
                    Oval(dc, "#FFFFFF", 50, 77, 30, 4.6, "#5A4AA8");
                    var body = G("M28,52 A6,6 0 0 1 34,46 H66 A6,6 0 0 1 72,52 V71 A4,4 0 0 1 68,75 H32 A4,4 0 0 1 28,71 Z");
                    Shadowed(dc, body, "#FF8FB1", "#E9688F", 1.6, "#B03860");
                    Fill(dc, "#FFFFFF", G("M28,55 V52 A6,6 0 0 1 34,46 H66 A6,6 0 0 1 72,52 V55 C70,55 69.5,60 66.5,60 C63.5,60 63.5,55 60,55 C57,55 57,61 54,61 C51,61 51,55 47.5,55 C44.5,55 44.5,60 41.5,60 C38.5,60 38.5,55 35,55 C32,55 32.5,59 30,59 C28.6,59 28,57 28,55 Z"), "#B03860");
                    // candle
                    dc.DrawRectangle(B("#7FC8FF"), P("#2D5F9E", OL), new Rect(47.5, 31, 5, 15));
                    dc.DrawLine(P("#FFFFFF", 1.4, PenLineCap.Flat), Pt(47.8, 35.5), Pt(52.2, 33.5));
                    dc.DrawLine(P("#FFFFFF", 1.4, PenLineCap.Flat), Pt(47.8, 41), Pt(52.2, 39));
                    Fill(dc, "#FFC23F", G("M50,18 C54,23 54.5,26 54,27.5 A4,4 0 0 1 46,27.5 C45.5,26 46,23 50,18 Z"), "#C96A12");
                    dc.DrawEllipse(B("#FFF4C2"), null, Pt(50, 26.5), 1.7, 2.2);
                    Face(dc, 50, 64.5, 0.85);
                    break;
                }
            case "balloon":
                {
                    dc.DrawGeometry(null, P("#3A5C86", 1.5), G("M33,62 C30,70 37,74 34,82"));
                    var small = new EllipseGeometry(Pt(33, 47), 11, 13.5); small.Freeze();
                    Shadowed(dc, small, "#FFD45E", "#F2AE2E", 1.6, "#A87A10");
                    dc.DrawGeometry(null, P("#3A5C86", 1.5), G("M54,65 C49,72 58,76 51,84"));
                    var big = new EllipseGeometry(Pt(54, 41), 18.5, 22); big.Freeze();
                    Shadowed(dc, big, "#FF6F7D", "#E04F5E", 2.2, "#A12E3A");
                    Fill(dc, "#FF6F7D", G("M51,62.5 H57 L55.5,66.5 H52.5 Z"), "#A12E3A");
                    dc.DrawEllipse(B("#88FFFFFF"), null, Pt(46, 30), 4, 2.8);
                    dc.DrawEllipse(B("#77FFFFFF"), null, Pt(29.5, 41), 2.2, 1.6);
                    Face(dc, 54, 43, 0.92);
                    break;
                }
            case "camera":
                {
                    Fill(dc, "#4F80C8", G("M33,37 A3,3 0 0 1 36,34 H45 A3,3 0 0 1 48,37 V40 H33 Z"), "#2D4F86");
                    var body = G("M30,39 H70 A7,7 0 0 1 77,46 V67 A7,7 0 0 1 70,74 H30 A7,7 0 0 1 23,67 V46 A7,7 0 0 1 30,39 Z");
                    Shadowed(dc, body, "#6FA0E0", "#4F80C8", 2, "#2D4F86");
                    dc.DrawRectangle(B("#4F80C8"), null, new Rect(24, 50, 52, 3));
                    Oval(dc, "#FFFFFF", 50, 57, 13.5, 13.5, "#2D4F86");
                    Oval(dc, "#3D4A66", 50, 57, 9, 9, "#232B3D");
                    dc.DrawEllipse(B("#5C6E94"), null, Pt(50, 57), 5, 5);
                    dc.DrawEllipse(B("#CCFFFFFF"), null, Pt(46.5, 53.5), 2.4, 2.4);
                    dc.DrawEllipse(B("#99FFFFFF"), null, Pt(53, 60), 1.1, 1.1);
                    dc.DrawRectangle(B("#FFE066"), P("#A87A10", 1.2), new Rect(63, 43, 8, 5));
                    dc.DrawEllipse(B("#FF6F7D"), P("#A12E3A", 1.2), Pt(30.5, 44.5), 2.2, 2.2);
                    Fill(dc, "#FFFFFF", Sparkle(76, 30, 5), "#B5502A");
                    break;
                }
            case "book":
                {
                    Fill(dc, "#E5533D", G("M20,35 H32 C40,35 46,37 50,40 C54,37 60,35 68,35 H80 V75 H68 C60,75 54,77 50,80 C46,77 40,75 32,75 H20 Z"), "#9E2F22");
                    Fill(dc, "#FFFFFF", G("M50,38 C44,33 35,32 24,33 V71 C35,70 44,71 50,76 Z"), "#7A4A3A");
                    Fill(dc, "#FFF6E6", G("M50,38 C56,33 65,32 76,33 V71 C65,70 56,71 50,76 Z"), "#7A4A3A");
                    var ln = P("#C8B8A8", 1.6);
                    for (int i = 0; i < 4; i++)
                    {
                        double y = 42 + i * 7;
                        dc.DrawLine(ln, Pt(29, y - 1), Pt(45, y + 1.5));
                        if (i < 2) dc.DrawLine(ln, Pt(55, y + 1.5), Pt(71, y - 1));
                    }
                    Fill(dc, "#FF8FB1", Heart(63, 61, 10, 9), "#B03860");
                    dc.DrawLine(P("#FFD45E", 3, PenLineCap.Flat), Pt(58, 74), Pt(58, 84));
                    break;
                }
            case "pencil":
                {
                    dc.DrawGeometry(null, P("#FFFFFF", 2.4), G("M24,75 C30,69 35,80 41,74 C47,68 52,79 58,73"));
                    dc.PushTransform(new RotateTransform(-38, 50, 47));
                    Fill(dc, "#F5D2A8", G("M23,41 L9,47 L23,53 Z"), "#9A6A3A");
                    Fill(dc, "#4A3436", G("M13.5,45.1 L9,47 L13.5,48.9 Z"), "#4A3436");
                    dc.DrawRectangle(B("#FFD45E"), P("#A87A10", OL), new Rect(23, 41, 44, 12));
                    dc.DrawRectangle(B("#F2AE2E"), null, new Rect(23.9, 49, 42.2, 3.1));
                    dc.DrawRectangle(B("#C4CEDA"), P("#5A6A80", OL), new Rect(67, 41, 7, 12));
                    dc.DrawLine(P("#8A96A8", 1.2), Pt(70.5, 41.8), Pt(70.5, 52.2));
                    Fill(dc, "#FF9AB8", G("M74,41 H79 A4,4 0 0 1 83,45 V49 A4,4 0 0 1 79,53 H74 Z"), "#B03860");
                    dc.Pop();
                    Face(dc, 45.5, 49, 0.62, cheeks: true);
                    break;
                }
            case "cactus":
                {
                    var plant = Frz(new CombinedGeometry(GeometryCombineMode.Union,
                        new CombinedGeometry(GeometryCombineMode.Union, new RectangleGeometry(new Rect(39, 24, 22, 40), 11, 11), G("M41,52 H33 A5,5 0 0 1 28,47 V38 A4,4 0 0 1 36,38 V45 H41 Z")),
                        G("M59,48 H66 A5,5 0 0 0 71,43 V33 A4,4 0 0 0 63,33 V41 H59 Z")).GetFlattenedPathGeometry(0.05, ToleranceType.Absolute));
                    Shadowed(dc, plant, "#5CC07F", "#3DA866", 1.6, "#24704A");
                    var sp = P("#24704A", 1.2);
                    foreach (var (x, y) in new[] { (44.0, 30.0), (56.0, 33.0), (44.0, 58.0), (31.0, 42.0), (67.0, 37.0), (57.0, 57.0) })
                        dc.DrawLine(sp, Pt(x - 1.2, y - 1.2), Pt(x + 1.2, y + 1.2));
                    for (int i = 0; i < 5; i++)
                    {
                        double a = -Math.PI / 2 + i * 2 * Math.PI / 5;
                        Oval(dc, "#FF8FB1", 50 + Math.Cos(a) * 3.6, 22 + Math.Sin(a) * 3.6, 3, 3, "#B03860");
                    }
                    dc.DrawEllipse(B("#FFD45E"), null, Pt(50, 22), 2.2, 2.2);
                    Fill(dc, "#E8845A", G("M34,66 H66 L62.5,82 A3,3 0 0 1 59.5,84 H40.5 A3,3 0 0 1 37.5,82 Z"), "#9E4A2A");
                    Fill(dc, "#F29A6E", G("M31,62 A2,2 0 0 1 33,60 H67 A2,2 0 0 1 69,62 V66 A2,2 0 0 1 67,68 H33 A2,2 0 0 1 31,66 Z"), "#9E4A2A");
                    Face(dc, 50, 44, 0.85);
                    break;
                }
            case "mushroom":
                {
                    var stem = G("M38,55 H62 L60.5,73 C60,78 56,80 50,80 C44,80 40,78 39.5,73 Z");
                    Fill(dc, "#FFF1DC", stem, "#A07A50");
                    var cap = G("M21,53 C21,33 35,21 50,21 C65,21 79,33 79,53 C79,56 77,58 74,58 H26 C23,58 21,56 21,53 Z");
                    Shadowed(dc, cap, "#F0584A", "#CC3E33", 2, "#8E2A22");
                    Oval(dc, "#FFFFFF", 38, 36, 5, 4.2, "#C9706A");
                    Oval(dc, "#FFFFFF", 56, 30, 4, 3.4, "#C9706A");
                    Oval(dc, "#FFFFFF", 66, 44, 4.2, 3.6, "#C9706A");
                    Oval(dc, "#FFFFFF", 48, 47, 3, 2.6, "#C9706A");
                    Oval(dc, "#FFFFFF", 29, 48, 2.6, 2.4, "#C9706A");
                    Face(dc, 50, 66, 0.78);
                    break;
                }
            case "strawberry":
                {
                    var berry = G("M50,81 C35,75 25,61 27,47 C29,37 40,33 50,37 C60,33 71,37 73,47 C75,61 65,75 50,81 Z");
                    Shadowed(dc, berry, "#FF5E6C", "#D94452", 2, "#9C2A36");
                    foreach (var (x, y) in new[] { (36.0, 48.0), (64.0, 48.0), (33.0, 59.0), (67.0, 59.0), (41.0, 69.0), (59.0, 69.0), (50.0, 74.0), (43.0, 43.5), (57.0, 43.5) })
                        dc.DrawEllipse(B("#FFE38A"), null, Pt(x, y), 1.1, 1.6);
                    Fill(dc, "#5CC07F", G("M50,40 L42,43 L39,36 L45,36 L44,30 L50,34 L56,30 L55,36 L61,36 L58,43 Z"), "#24704A");
                    dc.DrawGeometry(null, P("#24704A", 2.2), G("M50,33 C50,29 51,25 54,22"));
                    dc.DrawEllipse(B("#66FFFFFF"), null, Pt(37, 53), 2.6, 4);
                    Face(dc, 50, 55, 0.88);
                    break;
                }
            case "planet":
                {
                    var ring = new EllipseGeometry(Pt(50, 52), 35, 9.5, new RotateTransform(-16, 50, 52)); ring.Freeze();
                    var ringOut = P("#8A5E0A", 5 + 2 * OL); var ringIn = P("#FFD45E", 5);
                    dc.DrawGeometry(null, ringOut, ring); dc.DrawGeometry(null, ringIn, ring);
                    var ball = new EllipseGeometry(Pt(50, 50), 20, 20); ball.Freeze();
                    Fill(dc, "#FF8FB1", ball, "#9C2A56");
                    dc.PushClip(ball);
                    dc.DrawEllipse(B("#F0709A"), null, Pt(54, 56), 22, 18);
                    dc.DrawEllipse(B("#FF8FB1"), null, Pt(48, 46), 20, 17);
                    dc.Pop();
                    dc.DrawGeometry(null, P("#9C2A56", OL), ball);
                    // the front half of the ring passes over the planet
                    var front = Frz(new RectangleGeometry(new Rect(0, 52, 100, 48), 0, 0, new RotateTransform(-16, 50, 52)));
                    dc.PushClip(front);
                    dc.DrawGeometry(null, ringOut, ring); dc.DrawGeometry(null, ringIn, ring);
                    dc.Pop();
                    dc.DrawEllipse(B("#77FFFFFF"), null, Pt(42, 38), 3.6, 2.4);
                    Face(dc, 50, 46, 0.82);
                    dc.DrawGeometry(B("#FFFFFF"), null, Sparkle(24, 30, 4.5));
                    dc.DrawGeometry(B("#FFFFFF"), null, Sparkle(76, 72, 3.6));
                    dc.DrawEllipse(B("#FFFFFF"), null, Pt(72, 28), 1.4, 1.4);
                    dc.DrawEllipse(B("#FFFFFF"), null, Pt(30, 74), 1.2, 1.2);
                    break;
                }
            case "rocket":
                {
                    dc.PushTransform(new RotateTransform(35, 50, 50));
                    Fill(dc, "#FFC23F", G("M43,62 H57 C57,70 53,76 50,82 C47,76 43,70 43,62 Z"), "#C96A12");
                    dc.DrawGeometry(B("#FFF0A0"), null, G("M46,62 H54 C54,67 52,71 50,75 C48,71 46,67 46,62 Z"));
                    Fill(dc, "#FF6F7D", G("M39,47 L30,58 V66 L40,60 Z"), "#A12E3A");
                    Fill(dc, "#FF6F7D", G("M61,47 L70,58 V66 L60,60 Z"), "#A12E3A");
                    var body = G("M50,17 C61,25 64,40 62,62 H38 C36,40 39,25 50,17 Z");
                    Shadowed(dc, body, "#FFFFFF", "#D8E4F2", 0, "#3F5F8A");
                    Fill(dc, "#FF6F7D", G("M50,17 C55,21 58.5,26 60.5,32 H39.5 C41.5,26 45,21 50,17 Z"), "#A12E3A");
                    dc.DrawGeometry(null, P("#3F5F8A", OL), body);
                    Oval(dc, "#7FC8FF", 50, 43, 6.5, 6.5, "#3F5F8A");
                    dc.DrawEllipse(B("#CCFFFFFF"), null, Pt(48, 41), 2, 2);
                    Fill(dc, "#FF6F7D", G("M47,58 H53 V66 H47 Z"), "#A12E3A");
                    dc.Pop();
                    dc.DrawGeometry(B("#FFFFFF"), null, Sparkle(26, 32, 4.5));
                    dc.DrawGeometry(B("#FFFFFF"), null, Sparkle(72, 74, 3.6));
                    dc.DrawEllipse(B("#FFFFFF"), null, Pt(30, 62), 1.4, 1.4);
                    break;
                }
            case "plane":
                {
                    var dash = new Pen(B("#FFFFFF"), 2.4) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, DashCap = PenLineCap.Round, DashStyle = new DashStyle(new double[] { 1.6, 2.2 }, 0) };
                    dash.Freeze();
                    dc.DrawGeometry(null, dash, G("M17,78 C26,70 22,62 32,62 C38,62 38,68 44,66"));
                    var line = "#8A3A55";
                    Fill(dc, "#E3E8F2", G("M47,58 L79,24 L59,74 Z"), line);
                    Fill(dc, "#C9D2E2", G("M47,58 L79,24 L46,70 Z"), line);
                    Fill(dc, "#FFFFFF", G("M20,47 L79,24 L47,58 Z"), line);
                    Face(dc, 47, 45, 0.6, cheeks: true);
                    Fill(dc, "#FFFFFF", Sparkle(78, 66, 4.5), line);
                    break;
                }
            case "bulb":
                {
                    var ray = P("#FFFFFF", 2.6);
                    foreach (var a in new[] { -150.0, -115, -65, -30 })
                    {
                        double r = a * Math.PI / 180;
                        dc.DrawLine(ray, Pt(50 + Math.Cos(r) * 27, 42 + Math.Sin(r) * 27), Pt(50 + Math.Cos(r) * 32, 42 + Math.Sin(r) * 32));
                    }
                    var glass = G("M50,20 C63,20 72,30 72,42 C72,51 66,56 62.5,62 V66 H37.5 V62 C34,56 28,51 28,42 C28,30 37,20 50,20 Z");
                    Shadowed(dc, glass, "#FFE066", "#F2B830", 1.8, "#A87A10");
                    dc.DrawGeometry(null, P("#F2B830", 1.6), G("M44,62 C44,56 46,54 50,54 C54,54 56,56 56,62"));
                    dc.DrawEllipse(B("#99FFFFFF"), null, Pt(39, 33), 3.4, 5);
                    Fill(dc, "#C4CEDA", G("M37,66 H63 V75 A4,4 0 0 1 59,79 H41 A4,4 0 0 1 37,75 Z"), "#5A6A80");
                    dc.DrawLine(P("#8A96A8", 1.6), Pt(38.5, 70), Pt(61.5, 70));
                    dc.DrawLine(P("#8A96A8", 1.6), Pt(38.5, 74.5), Pt(61.5, 74.5));
                    Fill(dc, "#5A6A80", G("M45,79 H55 A3,3 0 0 1 52,83 H48 A3,3 0 0 1 45,79 Z"), "#3A4658");
                    Face(dc, 50, 42, 0.9);
                    break;
                }
            case "dog":
                {
                    var head = new EllipseGeometry(Pt(50, 54), 22, 20); head.Freeze();
                    Shadowed(dc, head, "#F2C38A", "#DDA766", 2, "#8A5A2A");
                    Oval(dc, "#A8703E", 59, 44, 7, 6, "#6A4220");
                    Fill(dc, "#A8703E", G("M33,36 C22,37 18,54 24,63 C28,67 34,61 36,50 C37,43 37,37 33,36 Z"), "#6A4220");
                    Fill(dc, "#A8703E", G("M67,36 C78,37 82,54 76,63 C72,67 66,61 64,50 C63,43 63,37 67,36 Z"), "#6A4220");
                    Oval(dc, "#FFF1DC", 50, 62, 11, 8, "#B08A60");
                    dc.DrawEllipse(B("#88FF7F9C"), null, Pt(38, 58), 3.4, 2.1);
                    dc.DrawEllipse(B("#88FF7F9C"), null, Pt(62, 58), 3.4, 2.1);
                    foreach (var ex in new[] { 43.0, 57.0 })
                    {
                        dc.DrawEllipse(B(Ink), null, Pt(ex, 50.5), 2.5, 2.8);
                        dc.DrawEllipse(Brushes.White, null, Pt(ex + 0.8, 49.6), 0.85, 0.85);
                    }
                    Oval(dc, Ink, 50, 58, 3.6, 2.6, Ink);
                    dc.DrawEllipse(B("#88FFFFFF"), null, Pt(49, 57.2), 1, 0.6);
                    Fill(dc, "#FF8FA3", G("M48,63.5 H52 V65.5 A2,2 0 0 1 48,65.5 Z"), "#B03860");
                    dc.DrawGeometry(null, P(Ink, 1.6), G("M45.5,61.5 Q47.8,64 50,61.5 Q52.2,64 54.5,61.5"));
                    break;
                }
            case "crown":
                {
                    var crown = G("M25,68 L22,36 L37,49 L50,28 L63,49 L78,36 L75,68 Z");
                    Shadowed(dc, crown, "#FFD45E", "#F2AE2E", 2, "#A87A10");
                    Fill(dc, "#F2AE2E", G("M25,63 H75 V72 A3,3 0 0 1 72,75 H28 A3,3 0 0 1 25,72 Z"), "#A87A10");
                    Oval(dc, "#FF6F7D", 37, 69, 3, 2.6, "#A12E3A");
                    Oval(dc, "#7FC8FF", 50, 69, 3.4, 3, "#2D5F9E");
                    Oval(dc, "#5CC783", 63, 69, 3, 2.6, "#24704A");
                    Oval(dc, "#FFE066", 22, 34, 3.4, 3.4, "#A87A10");
                    Oval(dc, "#FFE066", 50, 26, 3.6, 3.6, "#A87A10");
                    Oval(dc, "#FFE066", 78, 34, 3.4, 3.4, "#A87A10");
                    dc.DrawEllipse(B("#88FFFFFF"), null, Pt(31, 50), 2, 3.4);
                    Face(dc, 50, 53, 0.85);
                    break;
                }
            case "wow":
                {
                    var bubble = Frz(new CombinedGeometry(GeometryCombineMode.Union,
                        new RectangleGeometry(new Rect(19, 29, 62, 36), 16, 16), Geometry.Parse("M34,60 L29,75 L47,63 Z")).GetFlattenedPathGeometry(0.05, ToleranceType.Absolute));
                    Shadowed(dc, bubble, "#FFFFFF", "#FFE2CF", 2.6, "#B5502A");
                    var ft = new FormattedText("WOW!", System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                        new Typeface(new FontFamily("Segoe UI Black, Segoe UI"), FontStyles.Normal, FontWeights.Black, FontStretches.Normal), 16.5, Brushes.Black, 1.0);
                    var tg = ft.BuildGeometry(new Point(0, 0));
                    var tb = tg.Bounds;
                    tg = Frz(tg.Clone());
                    dc.PushTransform(new TranslateTransform(50 - tb.Width / 2 - tb.X, 47 - tb.Height / 2 - tb.Y));
                    dc.DrawGeometry(B("#F0603C"), null, tg);
                    dc.Pop();
                    dc.DrawLine(P("#FFFFFF", 2.4), Pt(73.5, 25.5), Pt(76.5, 20.5));
                    dc.DrawLine(P("#FFFFFF", 2.4), Pt(79, 30.5), Pt(84, 28.5));
                    dc.DrawLine(P("#FFFFFF", 2.4), Pt(67, 23.5), Pt(67.4, 18));
                    break;
                }
        }
    }
}
