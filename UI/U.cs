using System.Windows.Documents;
using System.Windows.Controls.Primitives;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace Scrapbook.UI;

/// <summary>Small UI helpers.</summary>
public static partial class U
{
#if MAC
    public static Color Col(string hex) => Color.Parse(hex);
#else
    public static Color Col(string hex) => (Color)ColorConverter.ConvertFromString(hex);
#endif
    public static SolidColorBrush B(string hex) { var b = new SolidColorBrush(Col(hex)); b.Freeze(); return b; }

#if !MAC
    static readonly Dictionary<int, BitmapImage> logos = new();
    /// <summary>The app icon (Assets\Scrapbook-512.png, a WPF resource) decoded at the given pixel width.</summary>
    public static BitmapImage AppLogo(int px)
    {
        if (logos.TryGetValue(px, out var b)) return b;
        b = new BitmapImage();
        b.BeginInit();
        b.UriSource = new Uri("pack://application:,,,/Assets/Scrapbook-512.png");
        b.DecodePixelWidth = px;
        b.CacheOption = BitmapCacheOption.OnLoad;
        b.EndInit();
        b.Freeze();
        return logos[px] = b;
    }
#endif
    public static SolidColorBrush B(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
    public static Brush R(string key) => (Brush)Application.Current.Resources["C." + key];
    public static Style S(string key) => (Style)Application.Current.Resources[key];

    /// <summary>The theme's handwriting / heading font.</summary>
    public static FontFamily Hand => Theme.Current.HandFont;
    /// <summary>The theme's card body font.</summary>
    public static FontFamily Body => Theme.Current.BodyFont;
#if MAC
    public static double HandK => Theme.Current.HandScale * MacFonts.Scale(Theme.Current.HandName);
#else
    public static double HandK => Theme.Current.HandScale;
#endif
    public static double BodyK => Theme.Current.BodyScale;
#if MAC
    public static readonly FontFamily Ui = FontFamily.Default;   // Inter, see MacApp.Build
    /// <summary>A size on Windows and its counterpart on a Mac, where controls are larger and no text is smaller than 12.</summary>
    public static double Sz(double windows, double mac) => mac;
    /// <summary>The pointing hand; on a Mac it belongs to web links (and to the tool that moves the page).</summary>
    public static Cursor PointingHand => Cursors.Link;
#else
    public static readonly FontFamily Ui = new("Segoe UI");
    /// <summary>A size on Windows and its counterpart on a Mac, where controls are larger and no text is smaller than 12.</summary>
    public static double Sz(double windows, double mac) => windows;
    /// <summary>The pointing hand; on a Mac it belongs to web links (and to the tool that moves the page).</summary>
    public static Cursor PointingHand => Cursors.Hand;
#endif

    public static void Res(FrameworkElement e, DependencyProperty p, string key) => e.SetResourceReference(p, "C." + key);

    public static TextBlock T(string text, double size = 13, string color = "Ink", FontWeight? w = null)
    {
#if MAC
        size = Math.Max(size, 12);
#endif
        var t = new TextBlock { Text = text, FontSize = size, FontWeight = w ?? FontWeights.Normal, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        if (color != null) Res(t, TextBlock.ForegroundProperty, color);
        return t;
    }

    public static Button IconBtn(string icon, string tip, Action click, double size = 18, string style = "IconBtn")
    {
        var b = new Button { Style = S(style), Content = Icons.Get(icon, size), ToolTip = tip, Focusable = false };
        b.Click += (s, e) => click();
        return b;
    }

    public static ToggleButton IconToggle(string icon, string tip, bool on, Action<bool> click, double size = 18, string style = "IconToggle")
    {
        var b = new ToggleButton { Style = S(style), Content = Icons.Get(icon, size), ToolTip = tip, IsChecked = on, Focusable = false };
        b.Click += (s, e) => click(b.IsChecked == true);
        return b;
    }

    public static Button TextBtn(string text, string icon, Action click, bool primary = false)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        if (icon != null) sp.Children.Add(Icons.Get(icon, 16));
        sp.Children.Add(new TextBlock { Text = text, Margin = new Thickness(icon != null ? 7 : 0, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
        var b = new Button { Style = S(primary ? "PrimaryBtn" : "FlatBtn"), Content = sp, Focusable = false };
        b.Click += (s, e) => click();
        return b;
    }

    /// <summary>In-card button: no background; on hover, a semi-transparent highlight that suits the card color.</summary>
#if MAC
    public static Style CardButton(bool darkCard) => S(darkCard ? "CardBtnDark" : "CardBtn");
#else
    public static Style CardButton(bool darkCard)
    {
        var st = new Style(typeof(Button));
        var t = new ControlTemplate(typeof(Button));
        var f = new FrameworkElementFactory(typeof(Border), "b");
        f.SetValue(Border.CornerRadiusProperty, new CornerRadius(7));
        f.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        f.SetBinding(Border.PaddingProperty, new System.Windows.Data.Binding("Padding") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        f.AppendChild(cp);
        t.VisualTree = f;
        var hov = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hov.Setters.Add(new Setter(Border.BackgroundProperty, darkCard ? B("#24FFFFFF") : B("#16000000"), "b"));
        t.Triggers.Add(hov);
        st.Setters.Add(new Setter(Control.TemplateProperty, t));
        st.Setters.Add(new Setter(FrameworkElement.CursorProperty, Cursors.Hand));
        st.Setters.Add(new Setter(UIElement.FocusableProperty, false));
        return st;
    }
#endif

    public static Border Sep(bool vertical = true)
    {
        var b = new Border { Width = vertical ? 1 : double.NaN, Height = vertical ? 22 : 1, Margin = vertical ? new Thickness(5, 0, 5, 0) : new Thickness(0, 5, 0, 5) };
        Res(b, Border.BackgroundProperty, "Line");
        return b;
    }

    /// <summary>Theme-colored popup box with rounded corners and a drop shadow.</summary>
    public static Border PopBox(UIElement child, double pad = 8)
    {
        var b = new Border
        {
            CornerRadius = new CornerRadius(10), Padding = new Thickness(pad), BorderThickness = new Thickness(1), Child = child,
            Effect = new DropShadowEffect { BlurRadius = 18, ShadowDepth = 3, Opacity = 0.35, Color = Colors.Black },
            Margin = new Thickness(8)
        };
        Res(b, Border.BackgroundProperty, "Pop");
        Res(b, Border.BorderBrushProperty, "PopLine");
        TextElement.SetFontFamily(b, Ui);
        TextElement.SetFontSize(b, 13);
        b.SetResourceReference(TextElement.ForegroundProperty, "C.Ink");
        return b;
    }

    public static Popup Pop(UIElement target, UIElement child, PlacementMode mode = PlacementMode.Bottom)
    {
        var p = new Popup
        {
            PlacementTarget = target, Placement = mode, StaysOpen = false, AllowsTransparency = true,
            Child = child is Border bb && bb.Effect != null ? child : PopBox(child), PopupAnimation = PopupAnimation.Fade
        };
        return p;
    }

    public static void Fade(UIElement e, double to, int ms = 160)
    {
        e.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = new QuadraticEase() });
    }

    /// <summary>The element around this one (visual tree, or logical for text parts).</summary>
    public static DependencyObject Up(DependencyObject d) =>
#if MAC
        Avalonia.VisualTree.VisualExtensions.GetVisualParent(d);
#else
        d is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
#endif

    /// <summary>A point of one element in the coordinates of another.</summary>
    public static Point Map(UIElement from, Point p, UIElement to) =>
#if MAC
        Avalonia.VisualExtensions.TranslatePoint(from, p, to) ?? default;
#else
        from.TranslatePoint(p, to);
#endif

    /// <summary>A picture from 32-bit ARGB pixels.</summary>
#if !MAC
    public static BitmapSource Pixels(int[] argb, int w, int h)
    {
        var b = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, argb, w * 4); b.Freeze(); return b;
    }

    // ---------------------------------------------------------------- image cache
    static readonly Dictionary<string, WeakReference<BitmapSource>> imgCache = new();

    /// <summary>Decodes an image, downscaled to at most the requested width (applies EXIF orientation). Safe to call from a background thread.</summary>
    public static BitmapSource LoadImage(string path, int maxW)
    {
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
        var key = path + "|" + maxW;
        lock (imgCache)
            if (imgCache.TryGetValue(key, out var wr) && wr.TryGetTarget(out var bs)) return bs;
        try
        {
            BitmapSource result;
            using (var fs = Vault.OpenRead(path))
            {
                var dec = BitmapDecoder.Create(fs, BitmapCreateOptions.IgnoreColorProfile | BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.None);
                var fr = dec.Frames[0];
                if (Path.GetExtension(path).Equals(".ico", StringComparison.OrdinalIgnoreCase))
                    fr = dec.Frames.OrderByDescending(f => f.PixelWidth).First();
                int orient = 1;
                try { if (fr.Metadata is BitmapMetadata md && md.ContainsQuery("System.Photo.Orientation")) orient = Convert.ToInt32(md.GetQuery("System.Photo.Orientation")); } catch { }
                fs.Position = 0;
                var bi = new BitmapImage();
                bi.BeginInit();
                bi.StreamSource = fs;
                bi.CacheOption = BitmapCacheOption.OnLoad;
                bi.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                bool rotated = orient is 5 or 6 or 7 or 8;
                int srcW = rotated ? fr.PixelHeight : fr.PixelWidth;
                if (srcW > maxW && !path.EndsWith(".gif", StringComparison.OrdinalIgnoreCase) && !path.EndsWith(".ico", StringComparison.OrdinalIgnoreCase))
                {
                    if (rotated) bi.DecodePixelHeight = maxW; else bi.DecodePixelWidth = maxW;
                }
                bi.EndInit();
                result = bi;
                if (orient != 1)
                {
                    var tb = new TransformedBitmap();
                    tb.BeginInit();
                    tb.Source = bi;
                    var tg = new TransformGroup();
                    if (orient is 2 or 4 or 5 or 7) tg.Children.Add(new ScaleTransform(-1, 1));
                    double ang = orient switch { 3 or 4 => 180, 5 or 6 => 90, 7 or 8 => 270, _ => 0 };
                    if (ang != 0) tg.Children.Add(new RotateTransform(ang));
                    tb.Transform = tg;
                    tb.EndInit();
                    result = tb;
                }
            }
            result.Freeze();
            lock (imgCache) imgCache[key] = new WeakReference<BitmapSource>(result);
            return result;
        }
        catch (Exception e) { Store.Log("could not open image " + path + ": " + e.Message); return null; }
    }

    /// <summary>Pixel size of an image (for the aspect ratio), with orientation taken into account.</summary>
    public static Size ImageSize(string path)
    {
        try
        {
            using var fs = Vault.OpenRead(path);
            var dec = BitmapDecoder.Create(fs, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None);
            var fr = dec.Frames[0];
            int orient = 1;
            try { if (fr.Metadata is BitmapMetadata md && md.ContainsQuery("System.Photo.Orientation")) orient = Convert.ToInt32(md.GetQuery("System.Photo.Orientation")); } catch { }
            return orient is 5 or 6 or 7 or 8 ? new Size(fr.PixelHeight, fr.PixelWidth) : new Size(fr.PixelWidth, fr.PixelHeight);
        }
        catch { return Size.Empty; }
    }
#endif

    public static readonly string[] ImageExt = { ".png", ".jpg", ".jpeg", ".jfif", ".gif", ".bmp", ".webp", ".tif", ".tiff", ".ico", ".heic", ".avif" };
    public static readonly string[] AudioExt = { ".mp3", ".wav", ".m4a", ".aac", ".wma", ".flac", ".ogg", ".opus" };
    public static readonly string[] VideoExt = { ".mp4", ".mkv", ".mov", ".avi", ".wmv", ".webm", ".m4v", ".mpg", ".mpeg" };

    public static bool IsExt(string path, string[] list) => list.Contains(Path.GetExtension(path).ToLowerInvariant());
}
