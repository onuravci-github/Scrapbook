#if MAC
using Avalonia.Media.Imaging;
#else
using System.Windows.Media.Imaging;
#endif

namespace Scrapbook.UI;

/// <summary>Gradients, tiled patterns and drawn pictures: the few drawing objects WPF and Avalonia build differently.</summary>
public static class Grad
{
    /// <summary>Two colors along an angle (0 = left to right, 90 = top to bottom).</summary>
    public static Brush Linear(Color a, Color b, double angle)
    {
        double r = angle * Math.PI / 180;
        return Linear(new Point(0, 0), new Point(Math.Cos(r), Math.Sin(r)), false, (a, 0), (b, 1));
    }

#if MAC
    /// <summary>Absolute: the points are pixels, otherwise fractions of the area.</summary>
    public static Brush Linear(Point from, Point to, bool absolute, params (Color c, double at)[] stops)
    {
        var u = absolute ? Avalonia.RelativeUnit.Absolute : Avalonia.RelativeUnit.Relative;
        var g = new Avalonia.Media.LinearGradientBrush { StartPoint = new(from, u), EndPoint = new(to, u) };
        foreach (var (c, at) in stops) g.GradientStops.Add(new Avalonia.Media.GradientStop(c, at));
        return g.ToImmutable();
    }

    public static Brush Radial(Point center, double radius, params (Color c, double at)[] stops) => Radial(center, center, radius, stops);
    public static Brush Radial(Point center, Point light, double radius, params (Color c, double at)[] stops)
    {
        var k = Avalonia.RelativeUnit.Relative;
        var g = new Avalonia.Media.RadialGradientBrush { Center = new(center, k), GradientOrigin = new(light, k), RadiusX = new(radius, k), RadiusY = new(radius, k) };
        foreach (var (c, at) in stops) g.GradientStops.Add(new Avalonia.Media.GradientStop(c, at));
        return g.ToImmutable();
    }

    /// <summary>A drawing repeated over the area.</summary>
    public static Brush Tile(double w, double h, Action<DrawingContext> draw)
    {
        var dg = new DrawingGroup();
        using (var dc = dg.Open()) { dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h)); draw(dc); }
        return new Avalonia.Media.DrawingBrush(dg) { TileMode = Avalonia.Media.TileMode.Tile, Stretch = Stretch.None, SourceRect = new(0, 0, w, h, Avalonia.RelativeUnit.Absolute), DestinationRect = new(0, 0, w, h, Avalonia.RelativeUnit.Absolute) };
    }

    public static Brush Tile(BitmapSource b) =>
        new Avalonia.Media.ImageBrush(b) { TileMode = Avalonia.Media.TileMode.Tile, Stretch = Stretch.None, SourceRect = new(0, 0, b.PixelWidth, b.PixelHeight, Avalonia.RelativeUnit.Absolute), DestinationRect = new(0, 0, b.PixelWidth, b.PixelHeight, Avalonia.RelativeUnit.Absolute) };

    public static BitmapSource Picture(int w, int h, Action<DrawingContext> draw)
    {
        var rtb = new RenderTargetBitmap(new Avalonia.PixelSize(w, h));
        using (var dc = rtb.CreateDrawingContext()) draw(dc);
        return rtb;
    }
#else
    /// <summary>Absolute: the points are pixels, otherwise fractions of the area.</summary>
    public static Brush Linear(Point from, Point to, bool absolute, params (Color c, double at)[] stops)
    {
        var g = new LinearGradientBrush { StartPoint = from, EndPoint = to, MappingMode = absolute ? BrushMappingMode.Absolute : BrushMappingMode.RelativeToBoundingBox };
        foreach (var (c, at) in stops) g.GradientStops.Add(new GradientStop(c, at));
        g.Freeze();
        return g;
    }

    public static Brush Radial(Point center, double radius, params (Color c, double at)[] stops) => Radial(center, center, radius, stops);
    public static Brush Radial(Point center, Point light, double radius, params (Color c, double at)[] stops)
    {
        var g = new RadialGradientBrush { GradientOrigin = light, Center = center, RadiusX = radius, RadiusY = radius };
        foreach (var (c, at) in stops) g.GradientStops.Add(new GradientStop(c, at));
        g.Freeze();
        return g;
    }

    /// <summary>A drawing repeated over the area.</summary>
    public static Brush Tile(double w, double h, Action<DrawingContext> draw)
    {
        var dg = new DrawingGroup();
        using (var dc = dg.Open()) { dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h)); draw(dc); }
        var b = new DrawingBrush(dg) { TileMode = TileMode.Tile, Viewport = new Rect(0, 0, w, h), ViewportUnits = BrushMappingMode.Absolute, Viewbox = new Rect(0, 0, w, h), ViewboxUnits = BrushMappingMode.Absolute, Stretch = Stretch.None };
        b.Freeze();
        return b;
    }

    public static Brush Tile(BitmapSource bmp)
    {
        var b = new ImageBrush(bmp) { TileMode = TileMode.Tile, Viewport = new Rect(0, 0, bmp.PixelWidth, bmp.PixelHeight), ViewportUnits = BrushMappingMode.Absolute };
        b.Freeze();
        return b;
    }

    public static BitmapSource Picture(int w, int h, Action<DrawingContext> draw)
    {
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen()) draw(dc);
        var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        rtb.Freeze();
        return rtb;
    }
#endif
}
