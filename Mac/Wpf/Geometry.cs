namespace System.Windows;

/// <summary>WPF's mutable geometry structs (Union and Inflate change the value itself), converting to and from Avalonia's.</summary>
public struct Point(double x, double y)
{
    public double X { get; set; } = x;
    public double Y { get; set; } = y;
    public static Vector operator -(Point a, Point b) => new(a.X - b.X, a.Y - b.Y);
    public static Point operator +(Point a, Vector b) => new(a.X + b.X, a.Y + b.Y);
    public static Point operator -(Point a, Vector b) => new(a.X - b.X, a.Y - b.Y);
    public static implicit operator Avalonia.Point(Point p) => new(p.X, p.Y);
    public static implicit operator Point(Avalonia.Point p) => new(p.X, p.Y);
    /// <summary>RenderTransformOrigin: a fraction of the element's size.</summary>
    public static implicit operator Avalonia.RelativePoint(Point p) => new(p.X, p.Y, Avalonia.RelativeUnit.Relative);
}

public struct Vector(double x, double y)
{
    public double X { get; set; } = x;
    public double Y { get; set; } = y;
    public readonly double Length => Math.Sqrt(X * X + Y * Y);
    public void Normalize() { double l = Length; X /= l; Y /= l; }
    public static Vector operator +(Vector a, Vector b) => new(a.X + b.X, a.Y + b.Y);
    public static Vector operator -(Vector a, Vector b) => new(a.X - b.X, a.Y - b.Y);
    public static Vector operator *(Vector a, double k) => new(a.X * k, a.Y * k);
    public static Vector operator /(Vector a, double k) => new(a.X / k, a.Y / k);
}

public struct Size(double width, double height)
{
    public double Width { get; set; } = width;
    public double Height { get; set; } = height;
    public static Size Empty => new(double.NegativeInfinity, double.NegativeInfinity);
    public readonly bool IsEmpty => Width < 0;
    public static implicit operator Avalonia.Size(Size s) => new(s.Width, s.Height);
    public static implicit operator Size(Avalonia.Size s) => new(s.Width, s.Height);
}

public struct Rect
{
    public double X { get; set; }
    public double Y { get; set; }
    public double Width { get; set; }
    public double Height { get; set; }

    public Rect(double x, double y, double width, double height) { X = x; Y = y; Width = width; Height = height; }
    public Rect(Point a, Point b) : this(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y)) { }

    public static Rect Empty => new(double.PositiveInfinity, double.PositiveInfinity, double.NegativeInfinity, double.NegativeInfinity);
    public readonly bool IsEmpty => Width < 0;
    public readonly double Left => X;
    public readonly double Top => Y;
    public readonly double Right => IsEmpty ? double.NegativeInfinity : X + Width;
    public readonly double Bottom => IsEmpty ? double.NegativeInfinity : Y + Height;
    public readonly Point TopLeft => new(Left, Top);
    public readonly Point BottomRight => new(Right, Bottom);

    public readonly bool Contains(Point p) => !IsEmpty && p.X >= X && p.X <= Right && p.Y >= Y && p.Y <= Bottom;
    public readonly bool Contains(Rect r) => !IsEmpty && !r.IsEmpty && X <= r.X && Y <= r.Y && Right >= r.Right && Bottom >= r.Bottom;
    public readonly bool IntersectsWith(Rect r) => !IsEmpty && !r.IsEmpty && r.Left <= Right && r.Right >= Left && r.Top <= Bottom && r.Bottom >= Top;

    public void Union(Rect r) => this = Union(this, r);
    public void Union(Point p) => Union(new Rect(p, p));
    public static Rect Union(Rect a, Rect b) => a.IsEmpty ? b : b.IsEmpty ? a
        : new(new Point(Math.Min(a.Left, b.Left), Math.Min(a.Top, b.Top)), new Point(Math.Max(a.Right, b.Right), Math.Max(a.Bottom, b.Bottom)));
    public void Inflate(double w, double h) { X -= w; Y -= h; Width += 2 * w; Height += 2 * h; }

    public static implicit operator Avalonia.Rect(Rect r) => r.IsEmpty ? default : new(r.X, r.Y, r.Width, r.Height);
    public static implicit operator Rect(Avalonia.Rect r) => new(r.X, r.Y, r.Width, r.Height);
}
