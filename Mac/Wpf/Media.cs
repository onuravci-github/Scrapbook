using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using S = Avalonia.Controls.Shapes;

namespace System.Windows.Media
{
    public static class RenderOptions
    {
        public static void SetBitmapScalingMode(Control c, BitmapScalingMode _) => Avalonia.Media.RenderOptions.SetBitmapInterpolationMode(c, BitmapInterpolationMode.HighQuality);
    }
    public enum BitmapScalingMode { HighQuality }
    public enum TextFormattingMode { Ideal, Display }
    public static class TextOptions { public static void SetTextFormattingMode(Control c, TextFormattingMode m) { } }

    public sealed class StreamGeometry : Avalonia.Media.StreamGeometry
    {
        public new StreamGeometryContext Open() => new(base.Open());
    }

    /// <summary>WPF's figure calls (filled, closed, stroked, smooth) on Avalonia's geometry.</summary>
    public sealed class StreamGeometryContext(Avalonia.Media.StreamGeometryContext c) : IDisposable
    {
        bool open, closed;
        void End() { if (open) c.EndFigure(closed); open = false; }
        public void BeginFigure(Point p, bool filled, bool close) { End(); c.BeginFigure(p, filled); open = true; closed = close; }
        public void LineTo(Point p, bool stroked, bool smooth) => c.LineTo(p, stroked);
        public void PolyLineTo(IEnumerable<Point> ps, bool stroked, bool smooth) { foreach (var p in ps) c.LineTo(p, stroked); }
        public void BezierTo(Point a, Point b, Point p, bool stroked, bool smooth) => c.CubicBezierTo(a, b, p, stroked);
        public void QuadraticBezierTo(Point a, Point p, bool stroked, bool smooth) => c.QuadraticBezierTo(a, p, stroked);
        public void ArcTo(Point p, Size s, double angle, bool large, SweepDirection dir, bool stroked, bool smooth) => c.ArcTo(p, s, angle, large, dir, stroked);
        public void Dispose() { End(); c.Dispose(); }
    }

    public sealed class EllipseGeometry : Avalonia.Media.EllipseGeometry
    {
        public EllipseGeometry(Rect r) : base(r) { }
        public EllipseGeometry(Point center, double rx, double ry) : base(new Avalonia.Rect(center.X - rx, center.Y - ry, 2 * rx, 2 * ry)) { }
        public EllipseGeometry(Point center, double rx, double ry, Transform t) : this(center, rx, ry) => Transform = t;
    }

    public static class MediaExtensions
    {
        static readonly ConditionalWeakTable<DrawingContext, Stack<DrawingContext.PushedState>> pushed = new();

        extension(DrawingContext dc)
        {
            public void DrawRoundedRectangle(IBrush b, IPen p, Rect r, double rx, double ry) => dc.DrawRectangle(b, p, r, rx, ry);
            public void PushTransform(Transform t) => pushed.GetOrCreateValue(dc).Push(dc.PushTransform(t.Value));
            public void PushClip(Geometry g) => pushed.GetOrCreateValue(dc).Push(dc.PushGeometryClip(g));
            public void Pop() => pushed.GetOrCreateValue(dc).Pop().Dispose();
        }

        extension(Pen p)
        {
            public PenLineCap StartLineCap { set => p.LineCap = value; }
            public PenLineCap EndLineCap { set => p.LineCap = value; }
            public PenLineCap DashCap { set => p.LineCap = value; }
        }

        extension(S.Shape s)
        {
            public PenLineCap StrokeStartLineCap { set => s.StrokeLineCap = value; }
            public PenLineCap StrokeEndLineCap { set => s.StrokeLineCap = value; }
            public PenLineJoin StrokeLineJoin { set => s.StrokeJoin = value; }
        }

        extension(DropShadowDirectionEffect e) { public Effects.RenderingBias RenderingBias { set { } } }
        extension(BlurEffect e) { public Effects.RenderingBias RenderingBias { set { } } public Effects.KernelType KernelType { set { } } }

        extension(Bitmap b)
        {
            public int PixelWidth => b.PixelSize.Width;
            public int PixelHeight => b.PixelSize.Height;
            public void Freeze() { }
        }

        extension(SweepDirection) { public static SweepDirection Counterclockwise => SweepDirection.CounterClockwise; }
        extension(FillRule) { public static FillRule Nonzero => FillRule.NonZero; }

        /// <summary>WPF needs it for speed and threads; Avalonia has no such state.</summary>
        public static void Freeze(this AvaloniaObject _) { }
    }
}

namespace System.Windows.Media.Effects
{
    public enum RenderingBias { Performance }
    public enum KernelType { Gaussian }
}

namespace System.Windows.Media.Imaging { class Namespace; }
namespace System.Windows.Documents { class Namespace; }

namespace System.Windows.Shapes
{
    public class Path : S.Path { public Path() => StrokeDashArray = new(); }
    public class Rectangle : S.Rectangle { public Rectangle() => StrokeDashArray = new(); }
    public class Ellipse : S.Ellipse { public Ellipse() => StrokeDashArray = new(); }
    public class Polygon : S.Polygon { public Polygon() => StrokeDashArray = new(); }
    public class Line : S.Line
    {
        public Line() => StrokeDashArray = new();
        public double X1 { set => StartPoint = new(value, StartPoint.Y); }
        public double Y1 { set => StartPoint = new(StartPoint.X, value); }
        public double X2 { set => EndPoint = new(value, EndPoint.Y); }
        public double Y2 { set => EndPoint = new(EndPoint.X, value); }
    }
}

namespace System.Windows.Media
{
    public sealed class DoubleCollection : Avalonia.Collections.AvaloniaList<double>;
    public sealed class PointCollection(IEnumerable<Point> ps) : List<Avalonia.Point>(ps.Select(p => (Avalonia.Point)p));
}
