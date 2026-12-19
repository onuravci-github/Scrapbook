using System.Windows.Media.Imaging;

namespace Scrapbook.UI;

/// <summary>Compact color picker: saturation/value area + hue strip + hex code.</summary>
public sealed class ColorPick : StackPanel
{
    double hue, sat, val;
    readonly Image sv = new() { Width = 220, Height = 140, Stretch = Stretch.Fill };
    readonly Image hueBar = new() { Width = 220, Height = 14, Stretch = Stretch.Fill };
    readonly Canvas svMark = new() { Width = 220, Height = 140, IsHitTestVisible = false };
    readonly Canvas hueMark = new() { Width = 220, Height = 14, IsHitTestVisible = false };
    readonly Border swatch = new() { Width = 34, Height = 26, CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1), BorderBrush = Pal.Br("#33000000") };
    readonly TextBox hex = new() { Width = 90, FontSize = 13 };
    public event Action<Color> Changed;
    bool syncing;

    public ColorPick(Color start)
    {
        Width = 220;
        RgbToHsv(start, out hue, out sat, out val);
        var g1 = new Grid { Width = 220, Height = 140, Cursor = Cursors.Cross, ClipToBounds = true };
        g1.Children.Add(sv); g1.Children.Add(svMark);
        g1.Clip = new RectangleGeometry(new Rect(0, 0, 220, 140), 8, 8);
        var g2 = new Grid { Width = 220, Height = 14, Margin = new Thickness(0, 10, 0, 0), Cursor = Cursors.SizeWE };
        g2.Children.Add(hueBar); g2.Children.Add(hueMark);
        g2.Clip = new RectangleGeometry(new Rect(0, 0, 220, 14), 7, 7);
        Children.Add(g1); Children.Add(g2);
        hex.Style = U.S("Field");
        var row = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
        DockPanel.SetDock(swatch, Dock.Left);
        row.Children.Add(swatch);
        hex.Margin = new Thickness(8, 0, 0, 0);
        hex.HorizontalAlignment = HorizontalAlignment.Left;
        row.Children.Add(hex);
        Children.Add(row);
        hueBar.Source = HueImage();
        void Sv(MouseEventArgs e) { var p = e.GetPosition(g1); sat = Math.Clamp(p.X / 220, 0, 1); val = 1 - Math.Clamp(p.Y / 140, 0, 1); Update(true); }
        void Hu(MouseEventArgs e) { hue = Math.Clamp(e.GetPosition(g2).X / 220, 0, 0.9999) * 360; Update(true); }
        g1.MouseLeftButtonDown += (s, e) => { g1.CaptureMouse(); Sv(e); };
        g1.MouseMove += (s, e) => { if (g1.IsMouseCaptured) Sv(e); };
        g1.MouseLeftButtonUp += (s, e) => g1.ReleaseMouseCapture();
        g2.MouseLeftButtonDown += (s, e) => { g2.CaptureMouse(); Hu(e); };
        g2.MouseMove += (s, e) => { if (g2.IsMouseCaptured) Hu(e); };
        g2.MouseLeftButtonUp += (s, e) => g2.ReleaseMouseCapture();
        hex.TextChanged += (s, e) =>
        {
            if (syncing) return;
            var t = hex.Text.Trim();
            if (!t.StartsWith("#")) t = "#" + t;
            if (t.Length == 7) try { var c = U.Col(t); RgbToHsv(c, out hue, out sat, out val); Update(true, fromHex: true); } catch { }
        };
        Update(false);
    }

    public Color Color => HsvToRgb(hue, sat, val);

    void Update(bool fire, bool fromHex = false)
    {
        sv.Source = SvImage(hue);
        svMark.Children.Clear();
        var ring = new System.Windows.Shapes.Ellipse { Width = 14, Height = 14, Stroke = Brushes.White, StrokeThickness = 2.5, Effect = CardView.ShadowSoft };
        Canvas.SetLeft(ring, sat * 220 - 7); Canvas.SetTop(ring, (1 - val) * 140 - 7);
        svMark.Children.Add(ring);
        hueMark.Children.Clear();
        var hm = new Border { Width = 6, Height = 14, CornerRadius = new CornerRadius(3), BorderBrush = Brushes.White, BorderThickness = new Thickness(2) };
        Canvas.SetLeft(hm, hue / 360 * 220 - 3);
        hueMark.Children.Add(hm);
        var c = Color;
        swatch.Background = new SolidColorBrush(c);
        if (!fromHex) { syncing = true; hex.Text = $"#{c.R:X2}{c.G:X2}{c.B:X2}"; syncing = false; }
        if (fire) Changed?.Invoke(c);
    }

    static BitmapSource SvImage(double h)
    {
        int w = 110, hh = 70;
        var px = new int[w * hh];
        for (int y = 0; y < hh; y++)
            for (int x = 0; x < w; x++)
            {
                var c = HsvToRgb(h, x / (double)(w - 1), 1 - y / (double)(hh - 1));
                px[y * w + x] = (255 << 24) | (c.R << 16) | (c.G << 8) | c.B;
            }
        var b = BitmapSource.Create(w, hh, 96, 96, PixelFormats.Bgra32, null, px, w * 4); b.Freeze(); return b;
    }

    static BitmapSource HueImage()
    {
        int w = 220;
        var px = new int[w];
        for (int x = 0; x < w; x++) { var c = HsvToRgb(x / (double)w * 360, 1, 1); px[x] = (255 << 24) | (c.R << 16) | (c.G << 8) | c.B; }
        var b = BitmapSource.Create(w, 1, 96, 96, PixelFormats.Bgra32, null, px, w * 4); b.Freeze(); return b;
    }

    public static Color HsvToRgb(double h, double s, double v)
    {
        double c = v * s, x = c * (1 - Math.Abs(h / 60 % 2 - 1)), m = v - c;
        (double r, double g, double b) = h < 60 ? (c, x, 0d) : h < 120 ? (x, c, 0d) : h < 180 ? (0d, c, x) : h < 240 ? (0d, x, c) : h < 300 ? (x, 0d, c) : (c, 0d, x);
        return Color.FromRgb((byte)Math.Round((r + m) * 255), (byte)Math.Round((g + m) * 255), (byte)Math.Round((b + m) * 255));
    }

    public static void RgbToHsv(Color c, out double h, out double s, out double v)
    {
        double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), d = max - min;
        h = d == 0 ? 0 : max == r ? 60 * (((g - b) / d) % 6) : max == g ? 60 * ((b - r) / d + 2) : 60 * ((r - g) / d + 4);
        if (h < 0) h += 360;
        s = max == 0 ? 0 : d / max;
        v = max;
    }
}
