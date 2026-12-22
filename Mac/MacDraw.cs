using Avalonia.Media.Imaging;
using Avalonia.Platform;
using SkiaSharp;

namespace Scrapbook
{
    /// <summary>Drawing that WPF and Avalonia do too differently to share.</summary>
    public static class MacDraw
    {
        /// <summary>The text color is an inherited value here, so the shape can simply follow it.</summary>
        public static void FollowText(Shape p, bool fill)
        {
            void Take() { var c = p.GetValue(TextElement.ForegroundProperty); p.Stroke = c; if (fill) p.Fill = c; }
            p.PropertyChanged += (_, e) => { if (e.Property == TextElement.ForegroundProperty) Take(); };
            // a popup's content gets its colours before it has a parent; the change is not always announced (black icons)
            p.AttachedToVisualTree += (_, _) => Take();
            Take();
        }

        public static Avalonia.Media.FormattedText Heavy(string s, double size) =>
            new(s, System.Globalization.CultureInfo.InvariantCulture, Avalonia.Media.FlowDirection.LeftToRight, new Avalonia.Media.Typeface("Arial Black, Segoe UI Black, Helvetica Neue", Avalonia.Media.FontStyle.Normal, FontWeight.Black), size, Brushes.Black);

        /// <summary>The whole page as a picture: background first, then the cards at the given scale.</summary>
        public static void ExportPng(string path, int w, int h, Action<DrawingContext> background, Canvas world, MatrixTransform view, double scale, Rect area)
        {
            using var rtb = new RenderTargetBitmap(new Avalonia.PixelSize(w, h));
            // a brush shows its element only as far as the element's own size: make the canvas as large as the page for a moment
            var keep = view.Matrix;
            view.Matrix = new Matrix(1, 0, 0, 1, -area.X, -area.Y);
            (world.Width, world.Height) = (area.Width, area.Height);
            world.UpdateLayout();
            try
            {
                using var dc = rtb.CreateDrawingContext();
                background(dc);
                using (dc.PushTransform(Matrix.CreateScale(scale, scale)))
                    dc.DrawRectangle(new Avalonia.Media.VisualBrush(world) { Stretch = Stretch.None, AlignmentX = Avalonia.Media.AlignmentX.Left, AlignmentY = Avalonia.Media.AlignmentY.Top }, null, new Rect(0, 0, area.Width, area.Height));
            }
            finally { (world.Width, world.Height) = (double.NaN, double.NaN); view.Matrix = keep; world.UpdateLayout(); }
            rtb.Save(path, PngBitmapEncoderOptions.Default);
        }
    }

    /// <summary>
    /// The theme fonts of the Windows version belong to Windows. Each has a Mac counterpart; the first installed one that has
    /// all Turkish letters is taken, so a word never mixes two fonts.
    /// </summary>
    public static class MacFonts
    {
        const string Letters = "ğüşıöçĞÜŞİÖÇ";
        static readonly Dictionary<string, string[]> Hands = new()
        {
            ["Ink Free"] = new[] { "Ink Free", "Noteworthy", "Bradley Hand", "Chalkboard SE", "Comic Sans MS" },
            ["Segoe Print"] = new[] { "Segoe Print", "Chalkboard SE", "Noteworthy", "Comic Sans MS" },
            ["Gabriola"] = new[] { "Gabriola", "Apple Chancery", "Snell Roundhand", "Noteworthy" },
            ["Courier New"] = new[] { "Courier New" },
        };
        static readonly Dictionary<string, bool> usable = new();

        /// <summary>Installed and complete?</summary>
        static bool Usable(string name)
        {
            if (usable.TryGetValue(name, out var ok)) return ok;
            using var face = SKFontManager.Default.MatchFamily(name);
            return usable[name] = face != null && face.FamilyName.Equals(name, StringComparison.OrdinalIgnoreCase) && Letters.All(c => face.GetGlyph(c) != 0);
        }

        /// <summary>
        /// Plain text on the pages. Its letters are as wide as those of Segoe UI on Windows (measured: the same to 1 %), so a note breaks
        /// its lines at the same words on both systems. The interface itself has Inter, which is 7 % wider.
        /// </summary>
        public static readonly FontFamily Page = new("Helvetica, Arial");

        static string HandName(string windows) => Hands.GetValueOrDefault(windows, new[] { windows }).FirstOrDefault(Usable);
        public static FontFamily Hand(string windows) => HandName(windows) is string n ? new FontFamily(n) : Page;
        public static FontFamily Body(string windows) => windows != "Segoe UI" && Usable(windows) ? new FontFamily(windows) : Page;

        /// <summary>The counterparts are drawn larger or smaller at the same point size.</summary>
        public static double Scale(string windows) => HandName(windows) switch { "Noteworthy" => 0.88, "Chalkboard SE" => 1.12, "Apple Chancery" => 0.72, "Snell Roundhand" => 0.8, _ => 1 };
    }
}

namespace Scrapbook.UI
{
    public static partial class U
    {
        static readonly Dictionary<int, BitmapSource> logos = new();
        /// <summary>The app icon decoded at the given pixel width.</summary>
        public static BitmapSource AppLogo(int px)
        {
            if (logos.TryGetValue(px, out var b)) return b;
            using var s = AssetLoader.Open(new Uri("avares://Scrapbook/Assets/Scrapbook-512.png"));
            return logos[px] = Bitmap.DecodeToWidth(s, px, BitmapInterpolationMode.HighQuality);
        }

        public static unsafe BitmapSource Pixels(int[] argb, int w, int h)
        {
            fixed (int* p = argb) return new Bitmap(PixelFormat.Bgra8888, AlphaFormat.Unpremul, (IntPtr)p, new Avalonia.PixelSize(w, h), new Avalonia.Vector(96, 96), w * 4);
        }

        // ---------------------------------------------------------------- pictures
        static readonly Dictionary<string, WeakReference<BitmapSource>> imgCache = new();

        /// <summary>The file's bytes when Skia can read them, otherwise a PNG made by macOS (heic, tiff, avif) unless <paramref name="quick"/>.</summary>
        static SKCodec Open(string path, out SKData data, bool quick = false)
        {
            using (var fs = Vault.OpenRead(path)) data = SKData.Create(fs);
            var codec = SKCodec.Create(data);
            if (codec != null || quick || Native.ToPng(path) is not byte[] png) return codec;
            data.Dispose(); data = SKData.CreateCopy(png);
            return SKCodec.Create(data);
        }

        static bool Turned(SKEncodedOrigin o) => o is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;

        /// <summary>
        /// Decodes an image, scaled down to at most the given width and turned upright. Safe to call from a background thread.
        /// quick: null at once for a picture macOS would have to convert first (for the UI thread, when the picture is loaded again anyway).
        /// </summary>
        public static BitmapSource LoadImage(string path, int maxW, bool quick = false)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
            var key = path + "|" + maxW;
            lock (imgCache) if (imgCache.TryGetValue(key, out var wr) && wr.TryGetTarget(out var bs)) return bs;
            try
            {
                using var codec = Open(path, out var data, quick);
                using (data)
                {
                    if (codec == null && quick) return null;
                    if (codec == null) { Store.Log("could not open image " + path); return null; }
                    using var bmp = Upright(codec, maxW, int.MaxValue);
                    var result = ToAvalonia(bmp);
                    lock (imgCache) imgCache[key] = new WeakReference<BitmapSource>(result);
                    return result;
                }
            }
            catch (Exception e) { Store.Log("could not open image " + path + ": " + e.Message); return null; }
        }

        static BitmapSource ToAvalonia(SKBitmap b) => new(PixelFormat.Bgra8888, AlphaFormat.Premul, b.GetPixels(), new Avalonia.PixelSize(b.Width, b.Height), new Avalonia.Vector(96, 96), b.RowBytes);

        /// <summary>First frame, turned upright and scaled down to fit.</summary>
        static SKBitmap Upright(SKCodec codec, int maxW, int maxH)
        {
            var info = new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
            using var raw = new SKBitmap(info);
            var got = codec.GetPixels(info, raw.GetPixels());
            if (got is not (SKCodecResult.Success or SKCodecResult.IncompleteInput)) throw new InvalidDataException("decoding: " + got);
            var o = codec.EncodedOrigin;
            int w = Turned(o) ? info.Height : info.Width, h = Turned(o) ? info.Width : info.Height;
            double k = Math.Min(1, Math.Min((double)maxW / w, (double)maxH / h));
            var made = new SKBitmap(new SKImageInfo(Math.Max(1, (int)Math.Round(w * k)), Math.Max(1, (int)Math.Round(h * k)), SKColorType.Bgra8888, SKAlphaType.Premul));
            using var cv = new SKCanvas(made);
            cv.Clear(SKColors.Transparent);
            cv.Scale((float)made.Width / w, (float)made.Height / h);
            switch (o)
            {
                case SKEncodedOrigin.TopRight: cv.Translate(w, 0); cv.Scale(-1, 1); break;
                case SKEncodedOrigin.BottomRight: cv.Translate(w, h); cv.RotateDegrees(180); break;
                case SKEncodedOrigin.BottomLeft: cv.Translate(0, h); cv.Scale(1, -1); break;
                case SKEncodedOrigin.LeftTop: cv.RotateDegrees(90); cv.Scale(1, -1); break;
                case SKEncodedOrigin.RightTop: cv.Translate(w, 0); cv.RotateDegrees(90); break;
                case SKEncodedOrigin.RightBottom: cv.Translate(w, h); cv.RotateDegrees(90); cv.Scale(1, -1); break;
                case SKEncodedOrigin.LeftBottom: cv.Translate(0, h); cv.RotateDegrees(270); break;
            }
            using var img = SKImage.FromBitmap(raw);
            cv.DrawImage(img, 0, 0, new SKSamplingOptions(SKFilterMode.Linear, k < 1 ? SKMipmapMode.Linear : SKMipmapMode.None));
            return made;
        }

        /// <summary>Pixel size of an image (for the aspect ratio), with orientation taken into account.</summary>
        public static Size ImageSize(string path)
        {
            try
            {
                using var codec = Open(path, out var data, quick: true);
                using (data) return codec == null ? Native.PictureSize(path) is { } p ? new Size(p.Width, p.Height) : Size.Empty : Turned(codec.EncodedOrigin) ? new Size(codec.Info.Height, codec.Info.Width) : new Size(codec.Info.Width, codec.Info.Height);
            }
            catch { return Size.Empty; }
        }

        /// <summary>For backups: photos larger than <paramref name="max"/> pixels scaled down in the same format; null = keep the file as it is.</summary>
        public static byte[] Shrink(MemoryStream file, string name, int max)
        {
            using var data = SKData.CreateCopy(file.ToArray());
            using var codec = SKCodec.Create(data);
            if (codec == null || codec.FrameCount > 1 || Math.Max(codec.Info.Width, codec.Info.Height) <= max) return null;
            using var small = Upright(codec, max, max);
            using var img = SKImage.FromBitmap(small);
            using var o = img.Encode(IsExt(name, new[] { ".png" }) ? SKEncodedImageFormat.Png : SKEncodedImageFormat.Jpeg, 88);
            return o.ToArray();
        }
    }
}

namespace Emoji.Wpf
{
    /// <summary>Emoji text: the system's color emoji font does the work here.</summary>
    public class TextBlock : Avalonia.Controls.TextBlock
    {
        public TextBlock() => FontFamily = Color;
        internal static readonly FontFamily Color = new("Apple Color Emoji, Segoe UI Emoji");
        protected override Type StyleKeyOverride => typeof(Avalonia.Controls.TextBlock);
    }

    public static class Image
    {
        static readonly Dictionary<string, Avalonia.Media.IImage> made = new();

        /// <summary>The emoji as a picture: drawn large once, cut to what is really painted (fonts place emoji differently), scaled by the element.</summary>
        public static void SetSource(Avalonia.Controls.Image target, string emoji) =>
            target.Source = made.TryGetValue(emoji, out var i) ? i : made[emoji] = Draw(emoji);

        static unsafe Avalonia.Media.IImage Draw(string emoji)
        {
            const int px = 256;
            var ft = new Avalonia.Media.FormattedText(emoji, System.Globalization.CultureInfo.InvariantCulture, Avalonia.Media.FlowDirection.LeftToRight, new Avalonia.Media.Typeface(TextBlock.Color), px * 0.78, Brushes.Black);
            var all = Scrapbook.UI.Grad.Picture(px, px, dc => dc.DrawText(ft, new Avalonia.Point((px - ft.Width) / 2, (px - ft.Height) / 2)));
            var bits = new uint[px * px];
            fixed (uint* p = bits) all.CopyPixels(new Avalonia.PixelRect(0, 0, px, px), (IntPtr)p, px * px * 4, px * 4);
            int x0 = px, y0 = px, x1 = 0, y1 = 0;
            for (int i = 0; i < bits.Length; i++)
                if (bits[i] >> 24 > 20) { int x = i % px, y = i / px; x0 = Math.Min(x0, x); y0 = Math.Min(y0, y); x1 = Math.Max(x1, x + 1); y1 = Math.Max(y1, y + 1); }
            return x1 <= x0 ? all : new CroppedBitmap(all, new Avalonia.PixelRect(x0, y0, x1 - x0, y1 - y0));
        }
    }
}
