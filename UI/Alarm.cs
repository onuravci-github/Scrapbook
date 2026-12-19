using System.Windows.Media.Animation;
using System.Windows.Shapes;
using NAudio.Wave;
using SPath = System.Windows.Shapes.Path;

namespace Scrapbook.UI;

/// <summary>Soft "ding-dong" chime (synthesized in code, no sound file needed).</summary>
public static class Chime
{
    static byte[] data;
    static WaveOutEvent wo;

    static byte[] Make()
    {
        const int sr = 44100;
        double len = 2.6;
        var buf = new float[(int)(sr * len)];
        void Strike(double at, double f, double amp)
        {
            int s0 = (int)(at * sr);
            for (int i = s0; i < buf.Length; i++)
            {
                double t = (i - s0) / (double)sr;
                double env = Math.Exp(-t * 3.2) * Math.Min(1, t * 400);
                // bell timbre: fundamental + partials
                double v = Math.Sin(2 * Math.PI * f * t) + 0.45 * Math.Sin(2 * Math.PI * f * 2.0 * t) * Math.Exp(-t * 4)
                         + 0.25 * Math.Sin(2 * Math.PI * f * 2.76 * t) * Math.Exp(-t * 6) + 0.12 * Math.Sin(2 * Math.PI * f * 5.4 * t) * Math.Exp(-t * 9);
                buf[i] += (float)(v * env * amp);
            }
        }
        Strike(0.00, 1318.5, 0.16);   // E
        Strike(0.28, 987.8, 0.16);    // B
        Strike(0.95, 1318.5, 0.12);
        Strike(1.23, 987.8, 0.12);
        var bytes = new byte[buf.Length * 4];
        Buffer.BlockCopy(buf, 0, bytes, 0, bytes.Length);
        return bytes;
    }

    public static double Volume = 0.5;

    public static void Play()
    {
        try
        {
            data ??= Make();
            wo?.Dispose();
            wo = new WaveOutEvent { Volume = (float)Math.Clamp(Volume * Volume, 0, 1) };
            wo.Init(new RawSourceWaveStream(new MemoryStream(data), WaveFormat.CreateIeeeFloatWaveFormat(44100, 1)));
            wo.Play();
        }
        catch (Exception e) { Store.Log("chime: " + e.Message); }
    }
}

/// <summary>Small volume slider: set by click/drag, mouse wheel steps ±5%.</summary>
public sealed class VolumeBar : FrameworkElement
{
    double val = 0.5;
    public Brush Fg = Brushes.Gray, Fill = Brushes.Orange;
    public event Action<double> Changed;      // while dragging
    public event Action<double> Committed;    // on release
    public double Value { get => val; set { val = Math.Clamp(value, 0, 1); InvalidateVisual(); } }

    public VolumeBar() { Width = 64; Height = 18; Cursor = Cursors.Hand; ToolTip = Loc.T("ui.volume"); }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight, y = h / 2;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));
        dc.DrawRoundedRectangle(Fg, null, new Rect(0, y - 2, w, 4), 2, 2);
        dc.DrawRoundedRectangle(Fill, null, new Rect(0, y - 2, Math.Max(0, w * val), 4), 2, 2);
        dc.DrawEllipse(Fill, new Pen(Brushes.White, 1.5), new Point(Math.Clamp(w * val, 5, w - 5), y), 5.5, 5.5);
    }

    void SetFrom(MouseEventArgs e) { Value = e.GetPosition(this).X / ActualWidth; Changed?.Invoke(val); ToolTip = Loc.F("ui.volumePct", Math.Round(val * 100)); }
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { e.Handled = true; CaptureMouse(); SetFrom(e); }
    protected override void OnMouseMove(MouseEventArgs e) { if (IsMouseCaptured) SetFrom(e); }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { if (!IsMouseCaptured) return; ReleaseMouseCapture(); e.Handled = true; Committed?.Invoke(val); }
    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        e.Handled = true;
        Value = Math.Round((val + (e.Delta > 0 ? 0.05 : -0.05)) * 20) / 20;
        Changed?.Invoke(val); Committed?.Invoke(val);
        ToolTip = Loc.F("ui.volumePct", Math.Round(val * 100));
    }
}

/// <summary>Reminder notification styled like a notebook page, shown at the bottom-right of the screen.</summary>
public sealed class AlarmToast : Window
{
    static readonly List<AlarmToast> open = new();
    readonly Border card;
    readonly FrameworkElement slide;
    public event Action OpenClicked, SnoozeClicked, DoneClicked;

    public AlarmToast(string when, string text, string where, bool repeat)
    {
        WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
        Topmost = true; ShowInTaskbar = false; ShowActivated = false; ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.Height; Width = 400;
        FontFamily = U.Ui;
        Title = Loc.T("alarmwin.title");

        var ink = Pal.Br("#3A3226");
        var paper = new Grid();
        // paper: ruled lines + margin line
        var lines = new DrawingBrush
        {
            TileMode = TileMode.Tile, Viewport = new Rect(0, 0, 10, 26), ViewportUnits = BrushMappingMode.Absolute,
            Viewbox = new Rect(0, 0, 10, 26), ViewboxUnits = BrushMappingMode.Absolute, Stretch = Stretch.None,
            Drawing = new DrawingGroup { Children = {
                new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, 10, 26))),
                new GeometryDrawing(null, new Pen(Pal.Br("#33708DB8"), 1), new LineGeometry(new Point(0, 25.5), new Point(10, 25.5))) } }
        };
        paper.Children.Add(new Rectangle { Fill = lines, Margin = new Thickness(0, 30, 0, 0) });
        paper.Children.Add(new Rectangle { Width = 1.5, Fill = Pal.Br("#66E06A6A"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(86, 0, 0, 0) });

        var g = new Grid { Margin = new Thickness(16, 20, 14, 14) };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(70) });
        g.ColumnDefinitions.Add(new ColumnDefinition());
        var clock = Clock();
        clock.VerticalAlignment = VerticalAlignment.Top;
        clock.Margin = new Thickness(0, 4, 0, 0);
        g.Children.Add(clock);

        var sp = new StackPanel { Margin = new Thickness(14, 0, 0, 0) };
        Grid.SetColumn(sp, 1);
        var head = new TextBlock { Text = Loc.F(repeat ? "alarmwin.headRepeat" : "alarmwin.head", when), FontSize = 12, Foreground = Pal.Br("#9A7B4F"), FontWeight = FontWeights.SemiBold };
        sp.Children.Add(head);
        sp.Children.Add(new TextBlock { Text = string.IsNullOrWhiteSpace(text) ? Loc.T("alarmwin.defaultText") : text, FontFamily = U.Hand, FontSize = 22, FontWeight = FontWeights.SemiBold, Foreground = ink, TextWrapping = TextWrapping.Wrap, MaxHeight = 90, TextTrimming = TextTrimming.WordEllipsis, Margin = new Thickness(0, 2, 0, 2), LineHeight = 26 });
        sp.Children.Add(new TextBlock { Text = where, FontSize = 12, Foreground = Pal.Br("#8A8072"), TextTrimming = TextTrimming.CharacterEllipsis });
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
        row.Children.Add(Btn(Loc.T("alarmwin.open"), true, () => { OpenClicked?.Invoke(); Dismiss(); }));
        row.Children.Add(Btn(Loc.T("alarmwin.snooze10"), false, () => { SnoozeClicked?.Invoke(); Dismiss(); }));
        row.Children.Add(Btn(Loc.T("common.ok"), false, () => { DoneClicked?.Invoke(); Dismiss(); }));
        sp.Children.Add(row);
        g.Children.Add(sp);
        paper.Children.Add(g);

        var close = new Button { Content = Icons.Get("close", 13, 2, Pal.Br("#8A8072")), Width = 26, Height = 26, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 8, 8, 0), Style = U.S("IconBtn"), Focusable = false };
        close.Click += (s, e) => { DoneClicked?.Invoke(); Dismiss(); };
        paper.Children.Add(close);

        card = new Border
        {
            Background = Pal.Br("#FBF6EA"), CornerRadius = new CornerRadius(14), Child = paper, ClipToBounds = false, BorderBrush = Pal.Br("#E6DAC2"), BorderThickness = new Thickness(1),
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 22, ShadowDepth = 5, Opacity = 0.35 }
        };
        // washi tape
        var tape = new Border { Width = 110, Height = 26, Background = Pal.Br("#B8F5B7C8"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, -12, 0, 0), RenderTransform = new RotateTransform(-3), RenderTransformOrigin = new Point(0.5, 0.5) };
        var root = new Grid { Margin = new Thickness(18, 22, 18, 18) };
        root.Children.Add(card);
        root.Children.Add(tape);
        Content = root;
        slide = root;
        root.RenderTransform = new TranslateTransform(60, 0);
        Opacity = 0;
        Loaded += (s, e) => { Place(); Appear(); };
        MouseLeftButtonDown += (s, e) => { if (e.OriginalSource is not Button) { } };
    }

    static Button Btn(string text, bool primary, Action a)
    {
        var b = new Button { Content = text, Padding = new Thickness(14, 6, 14, 7), Margin = new Thickness(0, 0, 8, 0), Cursor = Cursors.Hand, Focusable = false, FontSize = 13, FontWeight = primary ? FontWeights.SemiBold : FontWeights.Normal };
        var t = new ControlTemplate(typeof(Button));
        var f = new FrameworkElementFactory(typeof(Border));
        f.SetValue(Border.CornerRadiusProperty, new CornerRadius(9));
        f.SetValue(Border.BackgroundProperty, primary ? Pal.Br("#E8823A") : Pal.Br("#EFE4CE"));
        f.SetValue(Border.PaddingProperty, new Thickness(14, 6, 14, 7));
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
        f.AppendChild(cp);
        t.VisualTree = f;
        b.Template = t;
        b.Foreground = primary ? Brushes.White : Pal.Br("#5A4A36");
        b.Click += (s, e) => a();
        return b;
    }

    /// <summary>Wobbling alarm clock.</summary>
    static FrameworkElement Clock()
    {
        var cv = new Canvas { Width = 64, Height = 64 };
        Shape S(Shape s, double x, double y) { Canvas.SetLeft(s, x); Canvas.SetTop(s, y); cv.Children.Add(s); return s; }
        var red = Pal.Br("#E8604C"); var dark = Pal.Br("#7A2E22");
        S(new Ellipse { Width = 18, Height = 18, Fill = red, Stroke = dark, StrokeThickness = 1.5 }, 6, 4);
        S(new Ellipse { Width = 18, Height = 18, Fill = red, Stroke = dark, StrokeThickness = 1.5 }, 40, 4);
        cv.Children.Add(new SPath { Data = Geometry.Parse("M16,54 L11,61 M48,54 L53,61"), Stroke = dark, StrokeThickness = 3, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
        S(new Ellipse { Width = 48, Height = 48, Fill = red, Stroke = dark, StrokeThickness = 2 }, 8, 12);
        S(new Ellipse { Width = 38, Height = 38, Fill = Pal.Br("#FFF8EC") }, 13, 17);
        cv.Children.Add(new SPath { Data = Geometry.Parse("M32,24 V36 L39,40"), Stroke = Pal.Br("#3A3226"), StrokeThickness = 2.4, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
        S(new Ellipse { Width = 4, Height = 4, Fill = Pal.Br("#3A3226") }, 30, 34);
        S(new Ellipse { Width = 10, Height = 5, Fill = Pal.Br("#66FFFFFF") }, 18, 15);
        // bell hammer
        cv.Children.Add(new SPath { Data = Geometry.Parse("M32,12 V6 M27,6 H37"), Stroke = dark, StrokeThickness = 2.5, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
        var rt = new RotateTransform(0, 32, 36);
        cv.RenderTransform = rt;
        // rings a few times, then rests (a reminder left on screen must not keep the GPU busy)
        var a = new DoubleAnimationUsingKeyFrames { RepeatBehavior = new RepeatBehavior(4), Duration = TimeSpan.FromSeconds(2.4) };
        double[] k = { 0, -12, 12, -12, 12, -10, 10, -6, 6, 0, 0 };
        for (int i = 0; i < k.Length; i++) a.KeyFrames.Add(new LinearDoubleKeyFrame(k[i], KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(i < 10 ? i * 70 : 2400))));
        rt.BeginAnimation(RotateTransform.AngleProperty, a);
        return new Viewbox { Width = 62, Height = 62, Child = cv };
    }

    void Place()
    {
        var wa = SystemParameters.WorkArea;
        double y = wa.Bottom - 4;
        foreach (var t in open.Where(t => t != this)) y -= t.ActualHeight - 6;
        Left = wa.Right - ActualWidth - 4;
        Top = y - ActualHeight;
    }

    void Appear()
    {
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(260)));
        ((TranslateTransform)slide.RenderTransform).BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(380)) { EasingFunction = ease });
    }

    /// <param name="autoCloseSeconds">0 = stays until answered (reminders); otherwise closes by itself (hovering pauses it).</param>
    public static AlarmToast Show(string when, string text, string where, bool repeat, bool sound, int autoCloseSeconds = 0)
    {
        var t = new AlarmToast(when, text, where, repeat);
        if (autoCloseSeconds > 0)
        {
            var hide = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(autoCloseSeconds) };
            hide.Tick += (s, e) => { hide.Stop(); t.Dismiss(); };
            t.MouseEnter += (s, e) => hide.Stop();
            t.MouseLeave += (s, e) => hide.Start();
            t.Closed += (s, e) => hide.Stop();
            hide.Start();
        }
        open.Add(t);
        t.Closed += (s, e) => { open.Remove(t); foreach (var o in open) o.Place(); };
        t.Show();
        if (sound) Chime.Play();
        return t;
    }

    public void Dismiss()
    {
        var a = new DoubleAnimation(0, TimeSpan.FromMilliseconds(200));
        a.Completed += (s, e) => Close();
        BeginAnimation(OpacityProperty, a);
    }

    public static void CloseAll() { foreach (var t in open.ToList()) t.Close(); }
}
