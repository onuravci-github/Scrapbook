using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace Scrapbook.UI;

/// <summary>
/// "Scrapbook 0.0.2 is ready" notification, in the same paper style as the reminder (AlarmToast):
/// bottom-right above the taskbar, never takes focus, not in the taskbar or Alt+Tab, hover pauses the auto-hide.
/// </summary>
public sealed class UpdateToast : Window
{
    static UpdateToast current;
    readonly FrameworkElement slide;
    readonly System.Windows.Threading.DispatcherTimer hide;
    public event Action UpdateClicked, SkipClicked;

    UpdateToast(string app, string version, string notes)
    {
        WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
        Topmost = true; ShowInTaskbar = false; ShowActivated = false; ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.Height; Width = 470;
        FontFamily = U.Ui;
        Title = Loc.F("update.title", app, version);

        var ink = Pal.Br("#3A3226");
        var paper = new Grid();
        var lines = new DrawingBrush
        {
            TileMode = TileMode.Tile, Viewport = new Rect(0, 0, 10, 24), ViewportUnits = BrushMappingMode.Absolute,
            Viewbox = new Rect(0, 0, 10, 24), ViewboxUnits = BrushMappingMode.Absolute, Stretch = Stretch.None,
            Drawing = new DrawingGroup { Children = {
                new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, 10, 24))),
                new GeometryDrawing(null, new Pen(Pal.Br("#2A708DB8"), 1), new LineGeometry(new Point(0, 23.5), new Point(10, 23.5))) } }
        };
        paper.Children.Add(new Rectangle { Fill = lines, Margin = new Thickness(0, 30, 0, 0) });
        paper.Children.Add(new Rectangle { Width = 1.5, Fill = Pal.Br("#66E06A6A"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(86, 0, 0, 0) });

        var g = new Grid { Margin = new Thickness(16, 20, 14, 14) };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(70) });
        g.ColumnDefinitions.Add(new ColumnDefinition());
        var logo = new Image { Source = U.AppLogo(128), Width = 60, Height = 60, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 0, 0) };
        RenderOptions.SetBitmapScalingMode(logo, BitmapScalingMode.HighQuality);
        g.Children.Add(logo);

        var sp = new StackPanel { Margin = new Thickness(14, 0, 0, 0) };
        Grid.SetColumn(sp, 1);
        sp.Children.Add(new TextBlock { Text = Loc.T("update.kicker"), FontSize = 12, Foreground = Pal.Br("#9A7B4F"), FontWeight = FontWeights.SemiBold });
        sp.Children.Add(new TextBlock { Text = Loc.F("update.title", app, version), FontFamily = U.Hand, FontSize = 22, FontWeight = FontWeights.SemiBold, Foreground = ink, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 4), LineHeight = 26 });
        var body = CleanNotes(notes);
        if (body.Length > 0)
        {
            sp.Children.Add(new TextBlock { Text = Loc.T("update.whatsNew"), FontSize = 12, Foreground = Pal.Br("#8A8072"), FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 2, 0, 2) });
            sp.Children.Add(new ScrollViewer
            {
                MaxHeight = 120, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false,
                Content = new TextBlock { Text = body, FontSize = 12.5, Foreground = Pal.Br("#5A4A36"), TextWrapping = TextWrapping.Wrap, LineHeight = 18 }
            });
        }
        var row = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
        row.Children.Add(Btn(Loc.T("update.install"), true, () => { UpdateClicked?.Invoke(); Dismiss(); }));
        row.Children.Add(Btn(Loc.T("update.later"), false, Dismiss));
        row.Children.Add(Btn(Loc.T("update.skip"), false, () => { SkipClicked?.Invoke(); Dismiss(); }));
        sp.Children.Add(row);
        g.Children.Add(sp);
        paper.Children.Add(g);

        var close = new Button { Content = Icons.Get("close", 13, 2, Pal.Br("#8A8072")), Width = 26, Height = 26, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 8, 8, 0), Style = U.S("IconBtn"), Focusable = false, ToolTip = Loc.T("common.close") };
        close.Click += (s, e) => Dismiss();
        paper.Children.Add(close);

        var card = new Border
        {
            Background = Pal.Br("#FBF6EA"), CornerRadius = new CornerRadius(14), Child = paper, BorderBrush = Pal.Br("#E6DAC2"), BorderThickness = new Thickness(1),
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 22, ShadowDepth = 5, Opacity = 0.35 }
        };
        var tape = new Border { Width = 110, Height = 26, Background = Pal.Br("#B89FD3F5"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, -12, 0, 0), RenderTransform = new RotateTransform(2.5), RenderTransformOrigin = new Point(0.5, 0.5) };
        var root = new Grid { Margin = new Thickness(18, 22, 18, 18) };
        root.Children.Add(card);
        root.Children.Add(tape);
        Content = root;
        slide = root;
        root.RenderTransform = new TranslateTransform(60, 0);
        Opacity = 0;

        // it has actions: stays for a while; hovering pauses the timer
        hide = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        hide.Tick += (s, e) => { hide.Stop(); Dismiss(); };
        MouseEnter += (s, e) => hide.Stop();
        MouseLeave += (s, e) => hide.Start();
        SourceInitialized += (s, e) => NoActivate();
        Loaded += (s, e) => { Place(); Appear(); hide.Start(); };
    }

    /// <summary>Release notes as plain text: headings and list markers simplified.</summary>
    static string CleanNotes(string notes)
    {
        var outLines = new List<string>();
        foreach (var raw in (notes ?? "").Replace("\r", "").Split('\n'))
        {
            var l = raw.TrimEnd();
            if (l.StartsWith("#")) l = l.TrimStart('#').Trim();
            else if (l.StartsWith("- ") || l.StartsWith("* ")) l = "• " + l[2..];
            l = l.Replace("**", "");
            if (l.Length == 0 && (outLines.Count == 0 || outLines[^1].Length == 0)) continue;
            outLines.Add(l);
        }
        return string.Join("\n", outLines).Trim();
    }

    static Button Btn(string text, bool primary, Action a)
    {
        var b = new Button { Content = text, Margin = new Thickness(0, 0, 8, 6), Cursor = Cursors.Hand, Focusable = false, FontSize = 13, FontWeight = primary ? FontWeights.SemiBold : FontWeights.Normal };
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

    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
    [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);

    /// <summary>Never take focus, never show in Alt+Tab.</summary>
    void NoActivate()
    {
        const int GWL_EXSTYLE = -20, WS_EX_NOACTIVATE = 0x08000000, WS_EX_TOOLWINDOW = 0x80;
        var h = new WindowInteropHelper(this).Handle;
        SetWindowLong(h, GWL_EXSTYLE, GetWindowLong(h, GWL_EXSTYLE) | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW);
    }

    void Place()
    {
        var wa = SystemParameters.WorkArea;
        double y = wa.Bottom - 4;
        foreach (var t in Application.Current.Windows.OfType<AlarmToast>()) y -= t.ActualHeight - 6;   // stack above open reminders
        Left = wa.Right - ActualWidth - 4;
        Top = y - ActualHeight;
    }

    void Appear()
    {
        if (!SystemParameters.ClientAreaAnimation) { Opacity = 1; ((TranslateTransform)slide.RenderTransform).X = 0; return; }   // "reduce motion"
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(260)));
        ((TranslateTransform)slide.RenderTransform).BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(380)) { EasingFunction = ease });
    }

    public static UpdateToast Show(string app, string version, string notes)
    {
        current?.Close();
        var t = new UpdateToast(app, version, notes);
        current = t;
        t.Closed += (s, e) => { if (current == t) current = null; };
        t.Show();
        return t;
    }

    public void Dismiss()
    {
        hide.Stop();
        if (!SystemParameters.ClientAreaAnimation) { Close(); return; }
        var a = new DoubleAnimation(0, TimeSpan.FromMilliseconds(200));
        a.Completed += (s, e) => Close();
        BeginAnimation(OpacityProperty, a);
    }

    public static void CloseCurrent() => current?.Close();
}
