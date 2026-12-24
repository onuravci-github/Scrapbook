using System.Windows.Controls.Primitives;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
#if !MAC
using Microsoft.Web.WebView2.Wpf;
#endif

namespace Scrapbook;

public sealed partial class MainWindow
{
    Grid lightbox, overlayRoot;
    Image lbImg;
    TextBlock lbCap;
    readonly ScaleTransform lbScale = new();
    readonly TranslateTransform lbMove = new();
    List<Item> lbList;
    int lbIndex;
    Border toast;
    System.Windows.Threading.DispatcherTimer toastTimer;

    void BuildOverlays()
    {
        overlayRoot = new Grid();
        Grid.SetColumnSpan(overlayRoot, 3);
        root.Children.Add(overlayRoot);

        // ---- lightbox
        lightbox = new Grid { Background = Pal.Br("#E8101114"), Visibility = Visibility.Collapsed, ClipToBounds = true };
        lbImg = new Image { Stretch = Stretch.Uniform, Margin = new Thickness(70, 50, 70, 80), RenderTransformOrigin = new Point(0.5, 0.5) };
        RenderOptions.SetBitmapScalingMode(lbImg, BitmapScalingMode.HighQuality);
        lbImg.RenderTransform = new TransformGroup { Children = { lbScale, lbMove } };
        lightbox.Children.Add(lbImg);
        lbCap = new TextBlock { Foreground = Pal.Br("#F2F2F2"), FontFamily = U.Hand, FontSize = 24, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 28) };
        lightbox.Children.Add(lbCap);
        Button LB(string icon, string tip, Action a, HorizontalAlignment h, VerticalAlignment v)
        {
            var b = U.IconBtn(icon, tip, a, 22);
            b.Width = b.Height = 46; b.Foreground = Pal.Br("#DDDDDD");
            b.HorizontalAlignment = h; b.VerticalAlignment = v; b.Margin = new Thickness(12);
            lightbox.Children.Add(b);
            return b;
        }
        LB("close", Loc.T("lightbox.close"), CloseLightbox, HorizontalAlignment.Right, VerticalAlignment.Top);
        LB("chevleft", Loc.T("lightbox.prev"), () => LbStep(-1), HorizontalAlignment.Left, VerticalAlignment.Center);
        LB("chevright", Loc.T("lightbox.next"), () => LbStep(1), HorizontalAlignment.Right, VerticalAlignment.Center);
        LB("folder", Loc.T("lightbox.showInFolder"), () => { if (lbList != null && Store.PathOf(lbList[lbIndex]) is string p) Native.ShowInFolder(p); }, HorizontalAlignment.Right, VerticalAlignment.Bottom);
        Point lbDown = default; bool lbDrag = false;
        lightbox.MouseWheel += (s, e) =>
        {
            double k = Math.Pow(1.0015, e.Delta);
            lbScale.ScaleX = lbScale.ScaleY = Math.Clamp(lbScale.ScaleX * k, 0.5, 12);
            if (lbScale.ScaleX <= 1.01) { lbMove.X = lbMove.Y = 0; }
        };
        lightbox.MouseLeftButtonDown += (s, e) =>
        {
            if (e.ClickCount == 2) { bool z = lbScale.ScaleX > 1.01; lbScale.ScaleX = lbScale.ScaleY = z ? 1 : 2.5; lbMove.X = lbMove.Y = 0; return; }
            if (e.OriginalSource == lightbox) { CloseLightbox(); return; }
            lbDown = e.GetPosition(lightbox); lbDrag = true; lightbox.CaptureMouse();
        };
        lightbox.MouseMove += (s, e) =>
        {
            if (!lbDrag) return;
            var p = e.GetPosition(lightbox);
            lbMove.X += p.X - lbDown.X; lbMove.Y += p.Y - lbDown.Y; lbDown = p;
        };
        lightbox.MouseLeftButtonUp += (s, e) => { lbDrag = false; lightbox.ReleaseMouseCapture(); };
        overlayRoot.Children.Add(lightbox);

        // ---- toast
        toast = new Border
        {
            CornerRadius = new CornerRadius(12), Padding = new Thickness(16, 10, 10, 10), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 0, 26), Visibility = Visibility.Collapsed, BorderThickness = new Thickness(1),
            Effect = new DropShadowEffect { BlurRadius = 18, ShadowDepth = 3, Opacity = 0.35 }
        };
        toast.SetResourceReference(Border.BackgroundProperty, "C.Pop");
        toast.SetResourceReference(Border.BorderBrushProperty, "C.PopLine");
        overlayRoot.Children.Add(toast);
        overlayRoot.IsHitTestVisible = true;
        overlayRoot.Background = null;
        toastTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(4.5) };
        toastTimer.Tick += (s, e) => { toastTimer.Stop(); U.Fade(toast, 0, 250); Dispatcher.BeginInvoke(async () => { await Task.Delay(260); if (toast.Opacity < 0.05) toast.Visibility = Visibility.Collapsed; }); };
        toast.MouseEnter += (s, e) => toastTimer.Stop();
        toast.MouseLeave += (s, e) => toastTimer.Start();
    }

    public string LastToast { get; private set; }

    public void Toast(string msg, string action = null, Action act = null)
    {
        LastToast = msg;
        Store.Log("toast: " + msg);
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        var t = new TextBlock { Text = msg, VerticalAlignment = VerticalAlignment.Center, FontSize = 13, Margin = new Thickness(0, 0, action != null ? 12 : 6, 0), MaxWidth = 560, TextWrapping = TextWrapping.Wrap };
        t.SetResourceReference(TextBlock.ForegroundProperty, "C.Ink");
        sp.Children.Add(t);
        if (action != null)
        {
            var b = U.TextBtn(action, null, () => { toast.Visibility = Visibility.Collapsed; act?.Invoke(); }, true);
            b.Padding = new Thickness(12, 5, 12, 5);
            sp.Children.Add(b);
        }
        sp.Children.Add(U.IconBtn("close", Loc.T("common.close"), () => toast.Visibility = Visibility.Collapsed, 14));
        toast.Child = sp;
        toast.BeginAnimation(OpacityProperty, null);
        toast.Opacity = 1;
        toast.Visibility = Visibility.Visible;
        toastTimer.Stop(); toastTimer.Start();
    }

    /// <summary>
    /// Themed confirmation dialog. Only used on a Mac: the text (key) of the button that does it, and final = it can't be undone,
    /// so the button is red and Return doesn't press it.
    /// </summary>
    public bool Confirm(string title, string body, string action = null, bool final = false)
    {
        if (TestMode.Active) return true;
        var w = new Window
        {
            Owner = this, WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent, SizeToContent = SizeToContent.WidthAndHeight,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false, ResizeMode = ResizeMode.NoResize, FontFamily = U.Ui
        };
        bool ok = false;
        var sp = new StackPanel { Width = 380 };
        var t = U.T(title, U.Sz(16, 17), "Ink", FontWeights.SemiBold); t.TextWrapping = TextWrapping.Wrap; t.TextTrimming = TextTrimming.None;
        sp.Children.Add(t);
        var b = U.T(body, 13, "Sub"); b.TextWrapping = TextWrapping.Wrap; b.TextTrimming = TextTrimming.None; b.Margin = new Thickness(0, 8, 0, 18);
        sp.Children.Add(b);
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var no = U.TextBtn(Loc.T("common.cancel"), null, () => w.Close());
#if MAC
        var yes = U.TextBtn(Loc.T(action ?? "common.yes"), null, () => { ok = true; w.Close(); }, true);
        no.MinWidth = yes.MinWidth = 84;
        if (final) { yes.Background = Pal.Br("#C9403A"); yes.Foreground = Brushes.White; }
#else
        var yes = U.TextBtn(Loc.T("common.yes"), null, () => { ok = true; w.Close(); }, true);
#endif
        yes.Margin = new Thickness(8, 0, 0, 0);
        row.Children.Add(no); row.Children.Add(yes);
        sp.Children.Add(row);
        w.Content = U.PopBox(sp, 20);
        w.KeyDown += (s, e) => { if (e.Key == Key.Escape) w.Close(); if (e.Key == Key.Enter && !final) { ok = true; w.Close(); } };
        w.ShowDialog();
        return ok;
    }

    // =============================================================== lightbox
    public void ShowImage(Item it)
    {
        lbList = Cur.Items.Where(i => i.Kind == Kind.Image).OrderBy(i => i.Y).ThenBy(i => i.X).ToList();
        lbIndex = Math.Max(0, lbList.IndexOf(it));
        LbShow();
#if MAC   // the web page is a system view and would lie on top of the photo
        if (web != null) web.IsVisible = false;
#endif
        lightbox.Visibility = Visibility.Visible;
        lightbox.Opacity = 0; U.Fade(lightbox, 1, 150);
        lightbox.Focusable = true; lightbox.Focus();
    }

    void LbShow()
    {
        if (lbList == null || lbList.Count == 0) return;
        var it = lbList[lbIndex];
        lbScale.ScaleX = lbScale.ScaleY = 1; lbMove.X = lbMove.Y = 0;
        lbCap.Text = it.Text ?? "";
#if MAC
        lbImg.Source = U.LoadImage(Store.PathOf(it), 900, quick: true);
#else
        lbImg.Source = U.LoadImage(Store.PathOf(it), 900);
#endif
        var path = Store.PathOf(it);
        Task.Run(() => U.LoadImage(path, 4096)).ContinueWith(t => { if (lbList != null && lbList[lbIndex] == it && t.Result != null) lbImg.Source = t.Result; }, TaskScheduler.FromCurrentSynchronizationContext());
    }

    void LbStep(int d) { if (lbList == null || lbList.Count == 0) return; lbIndex = (lbIndex + d + lbList.Count) % lbList.Count; LbShow(); }
    void CloseLightbox()
    {
        lightbox.Visibility = Visibility.Collapsed; lbImg.Source = null; lbList = null; Keyboard.Focus(Board);
#if MAC
        if (web != null) web.IsVisible = true;
#endif
    }

    void LightboxKey(KeyEventArgs e)
    {
        e.Handled = true;
        if (e.Key == Key.Escape) CloseLightbox();
        else if (e.Key == Key.Left) LbStep(-1);
        else if (e.Key == Key.Right) LbStep(1);
    }

    // =============================================================== preview panel (WebView2)
#if MAC
    WebPane web;
#else
    WebView2 web;
#endif
    Item lastPreview;
    TextBlock pvTitle;
    Image pvIcon;

    public void Preview(Item it)
    {
        if (string.IsNullOrEmpty(it.Url)) return;
        lastPreview = it;
        if (previewBox == null) BuildPreview();
        EnsureWeb();
        previewCol.Width = new GridLength(Math.Clamp(Cfg.PreviewW, 320, Math.Max(340, ActualWidth - 600)));
        pvSplit.Visibility = Visibility.Visible;
        pvTitle.Text = it.Title ?? it.Url;
        pvIcon.Source = U.LoadImage(Store.MediaPath(it.Favicon), 64);
        try
        {
            var yt = LinkMeta.YouTubeId(it.Url);
            web.Source = new Uri(yt != null ? $"https://www.youtube.com/watch?v={yt}" : it.Url);
        }
        catch (Exception e) { Toast(Loc.F("preview.failed", e.Message)); }
    }

    GridSplitter pvSplit;

    DockPanel pvDock;

    /// <summary>WebView2 lives only while the preview is open; on close it is fully released (browser processes exit).</summary>
    void EnsureWeb()
    {
        if (web != null) return;
#if MAC
        var w = new WebPane();
        w.TitleChanged += t => pvTitle.Text = t;
        w.Failed += () => { if (web == w) w.ShowMessage(Loc.T("mac.preview.failed"), Loc.T("mac.preview.failedSub"), Loc.T("preview.openInBrowser"), () => BoardView.OpenUrl(lastPreview?.Url)); };
#else
        var w = new WebView2 { DefaultBackgroundColor = System.Drawing.Color.White };
        var udf = Path.Combine(AppPaths.Cache, "WebView2");
        w.CreationProperties = new CoreWebView2CreationProperties { UserDataFolder = udf, Language = Loc.Culture.Name };
        w.CoreWebView2InitializationCompleted += (s, e) =>
        {
            if (web != w) return;
            if (!e.IsSuccess) { Toast(Loc.T("preview.needWebView2")); return; }
            w.CoreWebView2.NewWindowRequested += (o, a) => { a.Handled = true; w.CoreWebView2.Navigate(a.Uri); };
            w.CoreWebView2.DocumentTitleChanged += (o, a) => pvTitle.Text = w.CoreWebView2.DocumentTitle;
        };
#endif
        web = w;
        pvDock.Children.Add(w);
    }

    void DisposeWeb()
    {
        var w = web;
        if (w == null) return;
        web = null;
        try { pvDock.Children.Remove(w); } catch { }
        try { w.Dispose(); } catch (Exception e) { Store.Log("WebView2 dispose: " + e.Message); }
        Store.Log("preview closed, WebView2 released");
    }

    public bool PreviewAlive => web != null;

    void BuildPreview()
    {
        var head = new DockPanel { Margin = new Thickness(10, 8, 6, 8) };
        var close = U.IconBtn("close", Loc.T("common.close"), ClosePreview, 16);
        DockPanel.SetDock(close, Dock.Right);
        head.Children.Add(close);
        var ext = U.IconBtn("external", Loc.T("preview.openInBrowser"), () => BoardView.OpenUrl(web?.Source?.ToString() ?? lastPreview?.Url), 16);
        DockPanel.SetDock(ext, Dock.Right);
        head.Children.Add(ext);
        var back = U.IconBtn("chevleft", Loc.T("preview.back"), () => { if (web?.CanGoBack == true) web.GoBack(); }, 16);
        DockPanel.SetDock(back, Dock.Left);
        head.Children.Add(back);
        pvIcon = new Image { Width = 16, Height = 16, Margin = new Thickness(6, 0, 8, 0) };
        DockPanel.SetDock(pvIcon, Dock.Left);
        head.Children.Add(pvIcon);
        pvTitle = U.T("", 13, "Ink", FontWeights.SemiBold);
        head.Children.Add(pvTitle);
        var dp = new DockPanel();
        DockPanel.SetDock(head, Dock.Top);
        dp.Children.Add(head);
        pvDock = dp;
        previewBox = new Border { Child = dp, BorderThickness = new Thickness(1, 0, 0, 0) };
        previewBox.SetResourceReference(Border.BackgroundProperty, "C.Top");
        previewBox.SetResourceReference(Border.BorderBrushProperty, "C.Line");
        Grid.SetColumn(previewBox, 2);
        root.Children.Add(previewBox);
        pvSplit = new GridSplitter { Width = 6, HorizontalAlignment = HorizontalAlignment.Left, Background = Brushes.Transparent, Cursor = Cursors.SizeWE };
        Grid.SetColumn(pvSplit, 2);
        pvSplit.DragCompleted += (s, e) => Cfg.PreviewW = previewCol.ActualWidth;
        root.Children.Add(pvSplit);
    }

    void ClosePreview()
    {
        previewCol.Width = new GridLength(0);
        if (pvSplit != null) pvSplit.Visibility = Visibility.Collapsed;
        DisposeWeb();
    }

    // =============================================================== paper picker
    /// <summary>Single look popup: notebook theme + this page's background + pattern + blur + motion.</summary>
    void PaperPopup(FrameworkElement at)
    {
        Popup pop = null;
        var sc = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = Math.Max(300, SystemParameters.WorkArea.Height - 120), Focusable = false };
        void Fill()
        {
            var sp = new StackPanel { Width = 560 };
            void Head(string t, string sub = null, UIElement right = null)
            {
                var dp = new DockPanel { Margin = new Thickness(2, 14, 2, 8) };
                if (right != null) { DockPanel.SetDock(right, Dock.Right); dp.Children.Add(right); }
                var st = new StackPanel();
                st.Children.Add(U.T(t, 14, "Ink", FontWeights.SemiBold));
                if (sub != null) { var sb = U.T(sub, 11.5, "Sub"); sb.TextWrapping = TextWrapping.Wrap; sb.TextTrimming = TextTrimming.None; sb.MaxWidth = right != null ? 420 : 540; st.Children.Add(sb); }
                dp.Children.Add(st);
                sp.Children.Add(dp);
            }
            void Line() { var l = new Border { Height = 1, Margin = new Thickness(0, 10, 0, 0) }; l.SetResourceReference(Border.BackgroundProperty, "C.Line"); sp.Children.Add(l); }

            // ---- theme
            Head(Loc.T("look.themeTitle"), Loc.T("look.themeSub"));
            ((FrameworkElement)sp.Children[^1]).Margin = new Thickness(2, 0, 2, 8);
            var themes = new UniformGrid { Columns = 3 };
            foreach (var t in Theme.All) { var th = t; themes.Children.Add(ThemeCard(th, () => { PickTheme(th); Fill(); })); }
            sp.Children.Add(themes);
            Line();

            // ---- this page
            var follow = new CheckBox { Style = U.S("Switch"), Content = Loc.T("look.followTheme"), IsChecked = Cur.FollowsTheme, ToolTip = Loc.T("look.followThemeTip") };
            follow.Click += (s, e) =>
            {
                if (follow.IsChecked == true) { Cur.Bg = null; Cur.Paper = null; Cur.Spiral = null; }
                else { Cur.Bg = Look.Bg(Cur); Cur.Paper = Look.Paper(Cur); }
                Board.ApplyStyle(); Changed(); Fill();
            };
            Head(Loc.T("look.pageBg"), Cur.FollowsTheme ? Loc.F("look.pageBgFollowing", Theme.Current.Name) : Loc.T("look.pageBgOwn"), follow);
            // ---- solid colors: small dots + custom color
            var cl = U.T(Loc.T("look.solid"), 11.5, "Sub"); cl.Margin = new Thickness(2, 4, 0, 6);
            sp.Children.Add(cl);
            var dots = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
            var solids = Backdrop.All.Where(x => x.Solid != null).Select(x => (x.Id, x.Solid, x.Name)).Concat(Cfg.CustomPapers.Select(c => (c, c, Loc.T("bg.custom")))).ToList();
            if (Cur.Bg != null && Cur.Bg.StartsWith("#") && !solids.Any(x => x.Item1 == Cur.Bg)) solids.Add((Cur.Bg, Cur.Bg, Loc.T("bg.custom")));
            foreach (var (id, hexv, nm) in solids)
            {
                var bid = id;
                bool on = Look.Bg(Cur) == id;
                var dot = new Border { Width = 30, Height = 30, CornerRadius = new CornerRadius(15), Margin = new Thickness(3), Background = Pal.Br(hexv), Cursor = Cursors.Hand, ToolTip = nm, BorderThickness = new Thickness(on ? 3 : 1) };
                dot.SetResourceReference(Border.BorderBrushProperty, on ? "C.Accent" : "C.PopLine");
                dot.MouseLeftButtonDown += (s, e) => { Cur.Bg = bid; Cur.Paper ??= Look.Paper(Cur); Board.ApplyStyle(); Changed(); Fill(); };
                dots.Children.Add(dot);
            }
            var plus = new Button { Style = U.S("IconBtn"), Width = 30, Height = 30, Margin = new Thickness(3), ToolTip = Loc.T("look.pickColor"), Content = Icons.Get("plus", 16), Focusable = false };
            dots.Children.Add(plus);
            sp.Children.Add(dots);
            var pickHost = new ContentControl { Focusable = false };
            sp.Children.Add(pickHost);
            plus.Click += (s, e) =>
            {
                if (pickHost.Content != null) { pickHost.Content = null; return; }
                var start = Look.Backdrop(Cur).Solid is string sh ? U.Col(sh) : U.Col("#F3EBDA");
                var cp = new ColorPick(start);
                string chosen = null;
                var apply = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(60) };
                apply.Tick += (o, a) => { apply.Stop(); if (chosen != null) { Cur.Bg = chosen; Cur.Paper ??= Look.Paper(Cur); Board.ApplyStyle(); } };
                cp.Changed += c => { chosen = $"#{c.R:X2}{c.G:X2}{c.B:X2}"; apply.Stop(); apply.Start(); };
                var ok = U.TextBtn(Loc.T("common.ok"), "check", () =>
                {
                    apply.Stop();
                    var hx = $"#{cp.Color.R:X2}{cp.Color.G:X2}{cp.Color.B:X2}";
                    Cur.Bg = hx; Cur.Paper ??= Look.Paper(Cur);
                    Cfg.CustomPapers.Remove(hx); Cfg.CustomPapers.Insert(0, hx);
                    if (Cfg.CustomPapers.Count > 8) Cfg.CustomPapers.RemoveRange(8, Cfg.CustomPapers.Count - 8);
                    Cfg.Save(); Board.ApplyStyle(); Changed(); Fill();
                }, true);
                ok.Margin = new Thickness(12, 0, 0, 0); ok.VerticalAlignment = VerticalAlignment.Bottom;
                pickHost.Content = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(4, 4, 0, 10), Children = { cp, ok } };
            };
            foreach (var grp in Backdrop.All.Where(x => x.Solid == null).GroupBy(x => x.GroupId))
            {
                var gl = U.T(Loc.T("bg.group." + grp.Key), 11.5, "Sub");
                gl.Margin = new Thickness(2, 4, 0, 4);
                sp.Children.Add(gl);
                var wp = new WrapPanel();
                foreach (var bd in grp)
                {
                    var b = bd;
                    bool on = Look.Bg(Cur) == bd.Id;
                    var img = new Image { Source = bd.Preview(100, 60), Stretch = Stretch.UniformToFill };
                    var frame = new Border { Width = 100, Height = 60, CornerRadius = new CornerRadius(8), ClipToBounds = true, Child = img, BorderThickness = new Thickness(on ? 3 : 1) };
                    frame.SetResourceReference(Border.BorderBrushProperty, on ? "C.Accent" : "C.PopLine");
                    frame.Clip = new RectangleGeometry(new Rect(0, 0, 100, 60), 8, 8);
                    var name = U.T(bd.Name, 11.5, on ? "Ink" : "Sub", on ? FontWeights.SemiBold : FontWeights.Normal);
                    name.HorizontalAlignment = HorizontalAlignment.Center; name.Margin = new Thickness(0, 3, 0, 0);
                    var cell = new StackPanel { Margin = new Thickness(3, 0, 4, 8), Cursor = Cursors.Hand, Children = { frame, name }, Background = Brushes.Transparent };
                    cell.MouseLeftButtonDown += (s, e) => { Cur.Bg = b.Id; Cur.Paper ??= Look.Paper(Cur); Board.ApplyStyle(); Changed(); Fill(); };
                    wp.Children.Add(cell);
                }
                sp.Children.Add(wp);
            }
            var pl = U.T(Loc.T("look.pattern"), 11.5, "Sub"); pl.Margin = new Thickness(2, 4, 0, 6);
            sp.Children.Add(pl);
            var seg = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var (id, nm) in new[] { ("plain", Loc.T("look.paperPlain")), ("lines", Loc.T("look.paperLines")), ("grid", Loc.T("look.paperGrid")), ("dots", Loc.T("look.paperDots")) })
            {
                var k = id;
                var tb = new ToggleButton { Style = U.S("IconToggle"), Width = double.NaN, Content = new TextBlock { Text = nm, Margin = new Thickness(14, 0, 14, 0) }, IsChecked = Look.Paper(Cur) == id, Margin = new Thickness(0, 0, 6, 0), Focusable = false };
                tb.Click += (s, e) => { Cur.Paper = k; Cur.Bg ??= Look.Bg(Cur); Board.ApplyStyle(); Changed(); Fill(); };
                seg.Children.Add(tb);
            }
            sp.Children.Add(seg);
            Line();

            // ---- background effects (whole notebook)
            Head(Loc.T("look.effects"), Loc.T("look.effectsSub"));
            var brow = new DockPanel { Margin = new Thickness(2, 0, 2, 0) };
            var bb = new VolumeBar { Width = 180, Value = 1 - Cfg.BgIntensity, Fill = U.R("Accent"), Fg = U.R("Line"), ToolTip = Loc.T("look.blurTip") };
            bb.Changed += v => { Backdrop.Intensity = 1 - v; Board.RefreshBackdrop(); };
            bb.Committed += v => { Cfg.BgIntensity = Math.Round(1 - v, 2); Cfg.Save(); };
            DockPanel.SetDock(bb, Dock.Right);
            brow.Children.Add(bb);
            brow.Children.Add(U.T(Loc.T("look.blur"), 13, "Ink"));
            sp.Children.Add(brow);
            var mot = new CheckBox { Style = U.S("Switch"), Content = Loc.T("look.motion"), IsChecked = Cfg.Motion, Margin = new Thickness(2, 12, 2, 4) };
            mot.Click += (s, e) => { Cfg.Motion = mot.IsChecked == true; BackdropView.Motion = Cfg.Motion; Board.RefreshMotion(); Board.RefreshBackdrop(); Cfg.Save(); };
            sp.Children.Add(mot);
            sc.Content = sp;
        }
        Fill();
        pop = U.Pop(at, sc);
        pop.Placement = PlacementMode.Bottom;
        pop.HorizontalOffset = -540;
        pop.IsOpen = true;
    }

    // =============================================================== diary: calendar + mood
    DateTime calMonth = DateTime.Today;

    void CalendarPopup(FrameworkElement at)
    {
        calMonth = Cur.Day ?? DateTime.Today;
        Popup pop = null;
        var holder = new ContentControl { Focusable = false };
        void Build()
        {
            var sp = new StackPanel { Width = 300 };
            var head = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            var prev = U.IconBtn("chevleft", Loc.T("cal.prevMonth"), () => { calMonth = calMonth.AddMonths(-1); Build(); }, 16);
            var next = U.IconBtn("chevright", Loc.T("cal.nextMonth"), () => { calMonth = calMonth.AddMonths(1); Build(); }, 16);
            DockPanel.SetDock(prev, Dock.Left); DockPanel.SetDock(next, Dock.Right);
            head.Children.Add(prev); head.Children.Add(next);
            var t = U.T(Loc.F("cal.monthYear", Notebook.MonthName(calMonth.Month), calMonth.Year), 15, "Ink", FontWeights.SemiBold);
            t.HorizontalAlignment = HorizontalAlignment.Center;
            head.Children.Add(t);
            sp.Children.Add(head);
            var g = new UniformGrid { Columns = 7 };
            foreach (var d in new[] { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday }) { var h = U.T(Loc.ShortDay(d), 11, "Sub"); h.HorizontalAlignment = HorizontalAlignment.Center; g.Children.Add(h); }
            var first = new DateTime(calMonth.Year, calMonth.Month, 1);
            int off = ((int)first.DayOfWeek + 6) % 7;
            for (int i = 0; i < off; i++) g.Children.Add(new Border());
            var diary = DiarySection();
            for (int day = 1; day <= DateTime.DaysInMonth(calMonth.Year, calMonth.Month); day++)
            {
                var date = new DateTime(calMonth.Year, calMonth.Month, day);
                var page = diary.Pages.FirstOrDefault(p => p.Day?.Date == date);
                var cell = new Grid { Height = U.Sz(38, 42), Margin = new Thickness(1) };
                var bg = new Border { CornerRadius = new CornerRadius(8) };
                if (date == DateTime.Today) { bg.BorderThickness = new Thickness(2); bg.SetResourceReference(Border.BorderBrushProperty, "C.Accent"); }
                if (page != null && page == Cur) bg.SetResourceReference(Border.BackgroundProperty, "C.Tint");
                cell.Children.Add(bg);
                var n = U.T(day.ToString(), U.Sz(12.5, 13), page != null ? "Ink" : "Sub", page != null ? FontWeights.Bold : FontWeights.Normal);
                n.HorizontalAlignment = HorizontalAlignment.Center; n.VerticalAlignment = VerticalAlignment.Top; n.Margin = new Thickness(0, 3, 0, 0);
                cell.Children.Add(n);
                if (page?.Mood != null) { var f = Moods.Face(page.Mood, 13); f.VerticalAlignment = VerticalAlignment.Bottom; f.Margin = new Thickness(0, 0, 0, 3); cell.Children.Add(f); }
                else if (page != null && page.Items.Count > 0) cell.Children.Add(new Ellipse { Width = 5, Height = 5, Fill = Pal.Accent(diary.Color), VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 6) });
                cell.Background = Brushes.Transparent;
                cell.Cursor = Cursors.Hand;
                cell.MouseEnter += (s, e) => { if (bg.Background == null) bg.SetResourceReference(Border.BackgroundProperty, "C.Hover"); };
                cell.MouseLeave += (s, e) => { if (!(page != null && page == Cur)) bg.Background = null; };
                cell.MouseLeftButtonDown += (s, e) => { pop.IsOpen = false; OpenDay(date); };
                g.Children.Add(cell);
            }
            sp.Children.Add(g);
            var today = U.TextBtn(Loc.T("day.today"), "today", () => { pop.IsOpen = false; OpenDay(DateTime.Today); });
            today.HorizontalAlignment = HorizontalAlignment.Left; today.Margin = new Thickness(0, 8, 0, 0);
            sp.Children.Add(today);
            holder.Content = sp;
        }
        Build();
        pop = U.Pop(at, holder);
        pop.IsOpen = true;
    }

    void MoodPopup(FrameworkElement at)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        Popup pop = null;
        foreach (var m in Moods.All)
        {
            var id = m.Id;
            var b = new Button { Style = U.S("IconBtn"), Width = 44, Height = 44, ToolTip = m.Name, Focusable = false, Content = Moods.Face(m.Id, 32) };
            if (Cur.Mood == id) b.SetResourceReference(BackgroundProperty, "C.Tint");
            b.Click += (s, e) => { pop.IsOpen = false; Cur.Mood = Cur.Mood == id ? null : id; Changed(); UpdateTopForce(); RebuildSide(); Board.ApplyDiaryStamp(); };
            sp.Children.Add(b);
        }
        pop = U.Pop(at, sp);
        pop.IsOpen = true;
    }

    // =============================================================== settings
    void SettingsPopup(FrameworkElement at)
    {
        Popup pop = null;
        var sc = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = Math.Max(300, SystemParameters.WorkArea.Height - 60), Focusable = false };
        void Fill()
        {
            var sp = new StackPanel { Width = U.Sz(400, 440) };
            var h = U.T(Loc.T("settings.title"), U.Sz(14, 17), "Ink", FontWeights.SemiBold); h.Margin = new Thickness(2, 0, 0, 2);
            sp.Children.Add(h);
            var hs = U.T(Loc.T("settings.lookHint"), 11.5, "Sub"); hs.Margin = new Thickness(2, 0, 0, 4);
            sp.Children.Add(hs);
            // ---- language
            var lrow = new DockPanel { Margin = new Thickness(2, 10, 2, 0) };
            var lseg = new StackPanel { Orientation = Orientation.Horizontal };
            var curLang = Cfg.Language ?? Loc.Lang;
            foreach (var (code, label) in new[] { ("en", "English"), ("tr", "T\u00fcrk\u00e7e") })   // language endonyms, shown untranslated
            {
                var lc = code;
                var lt = new ToggleButton { Style = U.S("IconToggle"), Width = double.NaN, Content = new TextBlock { Text = label, Margin = new Thickness(12, 0, 12, 0) }, IsChecked = curLang == code, Margin = new Thickness(6, 0, 0, 0), Focusable = false };
                lt.Click += (s, e) =>
                {
                    if (lc == (Cfg.Language ?? Loc.Lang)) { lt.IsChecked = true; return; }
                    Cfg.Language = lc; Cfg.Save();
                    Fill();
                    // if the chosen language differs from the running one, offer a restart
                    if (lc != Loc.Lang && Confirm(Loc.T("settings.restartTitle"), Loc.T("settings.restartBody"), "mac.do.restart")) { pop.IsOpen = false; RestartApp(); }
                };
                lseg.Children.Add(lt);
            }
            DockPanel.SetDock(lseg, Dock.Right);
            lrow.Children.Add(lseg);
            var ll = U.T(Loc.T("settings.language"), 13, "Ink"); ll.VerticalAlignment = VerticalAlignment.Center;
            lrow.Children.Add(ll);
            sp.Children.Add(lrow);
            CheckBox Sw(string text, bool on, Action<bool> set)
            {
                var c = new CheckBox { Style = U.S("Switch"), Content = text, IsChecked = on, Margin = new Thickness(2, 10, 2, 0) };
                c.Click += (s, e) => set(c.IsChecked == true);
                sp.Children.Add(c);
                return c;
            }
            Sw(Loc.T("settings.wheelZoom"), Cfg.WheelZoom, on => { Cfg.WheelZoom = on; Cfg.Save(); });
            Sw(Loc.T("settings.tray"), Cfg.Tray, on => { Cfg.Tray = on; Cfg.Save(); });
            Sw(Loc.T("settings.autoStart"), Cfg.AutoStart, on => { Cfg.AutoStart = on; Cfg.Save(); ApplyAutoStart(); });
            Sw(Loc.T("settings.sound"), Cfg.Sound, on => { Cfg.Sound = on; Cfg.Save(); if (on) Chime.Play(); });
            if (UpdatesAvailable) Sw(Loc.T("update.autoCheck"), Cfg.CheckForUpdatesAutomatically, on => { Cfg.CheckForUpdatesAutomatically = on; Cfg.Save(); });
            var vrow = new DockPanel { Margin = new Thickness(2, 10, 2, 0) };
            var vb = new VolumeBar { Width = 140, Value = Cfg.ChimeVolume, Fill = U.R("Accent"), Fg = U.R("Line") };
            vb.Committed += v => { Cfg.ChimeVolume = Math.Round(v, 2); Chime.Volume = v; Cfg.Save(); Chime.Play(); };
            DockPanel.SetDock(vb, Dock.Right);
            vrow.Children.Add(vb);
            vrow.Children.Add(U.T(Loc.T("settings.chimeVolume"), 13, "Ink"));
            sp.Children.Add(vrow);
            var sep = new Border { Height = 1, Margin = new Thickness(0, 14, 0, 8) }; sep.SetResourceReference(Border.BackgroundProperty, "C.Line");
            sp.Children.Add(sep);
            Button Row(string icon, string text, Action a)
            {
                var b = new Button { Style = U.S("MenuRow"), Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { Icons.Get(icon, 16), new TextBlock { Text = text, Margin = new Thickness(10, 0, 0, 0) } } } };
                b.Click += (s, e) => { pop.IsOpen = false; a(); };
                sp.Children.Add(b);
                return b;
            }
            Row("folder", Loc.T("settings.openFolder"), () => Native.Open(Store.Root));
            Row("restore", Loc.T("settings.backups"), () => Native.Open(Store.BackupDir));
            Row("import", Loc.T("settings.importOld"), ImportOld);
            Row("trash", Loc.T("settings.cleanMedia"), () =>
            {
                SaveNow(true);
                int n = Store.CleanupMedia(Book);
                Toast(n > 0 ? Loc.F("settings.cleanedMedia", n) : Loc.T("settings.noUnusedMedia"));
            });
            Row("lock", Loc.T("sec.windowTitle") + "…", OpenSecurity);
            Row("help", Loc.T("help.title"), ShowHelp);
            if (UpdatesAvailable) Row("refresh", Loc.T("update.checkNow"), () => CheckForUpdates(manual: true));
            Row("external", Loc.T("sec.privacy"), () => BoardView.OpenUrl(PrivacyUrl));
#if !MAC   // on a Mac the app menu and the menu bar icon have it
            Row("power", Loc.T("settings.quit"), Quit);
#endif
            sp.Children.Add(CreapsBlock(() => pop.IsOpen = false));
            var info = U.T(Loc.F("settings.stats", Book.AllPages.Count(), Book.AllItems().Count(), Txt.Size(DirSize(Store.MediaDir))) + "  ·  " + AppPaths.Name + " " + AppVersion, 11.5, "Sub");
            info.Margin = new Thickness(4, 10, 0, 0);
            sp.Children.Add(info);
            sc.Content = sp;
        }
        Fill();
        pop = U.Pop(at, sc);
        pop.Placement = PlacementMode.Top;
#if MAC   // from the menu while the sidebar is hidden
        if (at == Board) pop.Placement = PlacementMode.Center;
#endif
        pop.IsOpen = true;
    }

    /// <summary>
    /// Closes and reopens the app (e.g. after a language change). The new process is started while the app is fully exiting (Exit);
    /// the single-instance lock is released first so the new process doesn't just wake the old one and quit.
    /// </summary>
    public bool RestartRequested { get; private set; }

    public void RestartApp()
    {
        SaveNow(true); Cfg.Save();
        var exe = Environment.ProcessPath;
        // the command line is kept (e.g. --data); only --lang (would override the setting) and --tray (would start hidden) are dropped
        var args = Environment.GetCommandLineArgs().Skip(1)
            .Where(a => !a.StartsWith("--lang", StringComparison.OrdinalIgnoreCase) && !a.Equals("--tray", StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (TestMode.Active) { Store.Log("[test] restart requested: " + string.Join(" ", args)); RestartRequested = true; return; }
#if MAC
        MacApp.RestartOnExit(args);
#else
        Application.Current.Exit += (s, e) =>
        {
            try { using var m = System.Threading.Mutex.OpenExisting(AppPaths.InstanceName); m.ReleaseMutex(); }
            catch (Exception ex) { Store.Log("restart, lock: " + ex.Message); }
            try
            {
                var psi = new System.Diagnostics.ProcessStartInfo(exe) { UseShellExecute = false };
                foreach (var a in args.Where(a => !a.StartsWith("--after=", StringComparison.OrdinalIgnoreCase))) psi.ArgumentList.Add(a);
                psi.ArgumentList.Add("--after=" + Environment.ProcessId);   // the new process waits until this one has exited
                System.Diagnostics.Process.Start(psi);
            }
            catch (Exception ex) { Store.Log("restart: " + ex.Message); }
        };
#endif
        ReallyQuit = true;
        Close();
    }

    /// <summary>Theme preview card: page background, cover strip, and a small note in the theme's handwriting font.</summary>
    FrameworkElement ThemeCard(Theme t, Action pick)
    {
        var bd = Backdrop.Get(t.Bg);
        var g = new Grid { Height = 84, ClipToBounds = true };
        g.Children.Add(new Image { Source = bd.Preview(166, 84, 25), Stretch = Stretch.UniformToFill });
        // cover strip
        var cover = new Border { Width = 22, HorizontalAlignment = HorizontalAlignment.Left, Background = Grad.Linear(U.Col(t.C["Cover2"]), U.Col(t.C["Cover"]), 90) };
        cover.Child = new Border { Margin = new Thickness(4, 4, 4, 4), BorderThickness = new Thickness(0, 0, 1, 0), BorderBrush = Pal.Br(t.C["Stitch"]) };
        g.Children.Add(cover);
        // note
        var note = new Border
        {
            Width = 54, Height = 42, Background = Pal.Br(Pal.ToneFor(t, "#FCE79A")), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(36, 0, 0, 10), RenderTransform = new RotateTransform(-4), Effect = CardView.ShadowSoft,
            Child = new TextBlock { Text = "Aa", FontFamily = t.HandFont, FontSize = 20 * t.HandScale, Foreground = Pal.Br("#3A3217"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
        };
        g.Children.Add(note);
        var photo = new Border { Width = 38, Height = 44, Background = Pal.Br("#FBFAF6"), Padding = new Thickness(3, 3, 3, 9), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(100, 0, 0, 14), RenderTransform = new RotateTransform(6), Effect = CardView.ShadowSoft,
            Child = new Border { Background = Grad.Linear(U.Col(Pal.ToneFor(t, "#F2A15A")), U.Col(Pal.ToneFor(t, "#7A5AA8")), 90) } };
        g.Children.Add(photo);
        var frame = new Border { CornerRadius = new CornerRadius(10), ClipToBounds = true, Child = g, BorderThickness = new Thickness(Theme.Current == t ? 3 : 1) };
        frame.Clip = null;
        frame.SetResourceReference(Border.BorderBrushProperty, Theme.Current == t ? "C.Accent" : "C.PopLine");
        g.Clip = new RectangleGeometry(new Rect(0, 0, 170, 84), 9, 9);
        var name = U.T(t.Name, U.Sz(12.5, 13), "Ink", FontWeights.SemiBold); name.Margin = new Thickness(2, 5, 0, 0);
        var desc = U.T(t.Desc, 10.5, "Sub"); desc.Margin = new Thickness(2, 0, 0, 0);
        var cell = new StackPanel { Margin = new Thickness(0, 0, 8, 10), Cursor = Cursors.Hand, Children = { frame, name, desc }, Background = Brushes.Transparent };
        cell.MouseLeftButtonDown += (s, e) => pick();
        return cell;
    }

    void PickTheme(Theme t)
    {
        Theme.Apply(t);
        Cfg.Theme = t.Id; Cfg.Save();
        int own = Book.AllPages.Count(p => !p.FollowsTheme);
        if (own > 0)
            Toast(Loc.F("look.themeKeptPages", t.Name, own), Loc.T("look.applyAll"), () =>
            {
                foreach (var p in Book.AllPages) { p.Bg = null; p.Paper = null; p.Spiral = null; }
                Board.ApplyStyle(); Changed();
            });
        else Toast(Loc.F("look.themeSet", t.Name));
    }

    static long DirSize(string d) { try { return new DirectoryInfo(d).EnumerateFiles().Sum(f => f.Length); } catch { return 0; } }

    void ImportOld()
    {
        var dlg = new Microsoft.Win32.OpenFileDialog { Filter = Loc.T("importOld.filter"), Title = Loc.T("importOld.title") };
        if (dlg.ShowDialog(this) != true) return;
        try
        {
            var secs = Store.ImportOldNotes(File.ReadAllText(dlg.FileName));
            foreach (var s in secs) { s.Name = Loc.F("importOld.renamed", s.Name); Book.Sections.Add(s); }
            Changed(); RebuildSide();
            Toast(Loc.F("importOld.done", secs.Count), Loc.T("common.go"), () => Navigate(secs[0].Pages[0]));
        }
        catch (Exception e) { Toast(Loc.F("importOld.failed", e.Message)); }
    }

    // =============================================================== help
#if MAC
    const string PageKeys = "Alt+Ctrl+↑ / Alt+Ctrl+↓", DeleteKey = "⌫", UndoKeys = "Ctrl+Z / Shift+Ctrl+Z";
    static string Keys(string s) => MacText.Keys(s);
#else
    const string PageKeys = "Ctrl+PgUp/PgDn", DeleteKey = "Del", UndoKeys = "Ctrl+Z / Ctrl+Y";
    static string Keys(string s) => s;
#endif

    void ShowHelp()
    {
        var g = new Grid { Width = 560 };
        g.ColumnDefinitions.Add(new ColumnDefinition());
        g.ColumnDefinitions.Add(new ColumnDefinition());
        var rows = new (string k, string v)[]
        {
            (Loc.T("help.key.dblClick"), Loc.T("help.newNote")), ("W", Loc.T("help.write")), ("N / L / T", Loc.T("help.noteListHeading")), (Loc.T("help.key.clickEnter"), Loc.T("help.edit")), ("Esc", Loc.T("help.endEdit")),
            (Loc.T("help.key.dragDrop"), Loc.T("help.dropTypes")), ("Ctrl+V", Loc.T("help.paste")), (DeleteKey, Loc.T("help.toTrash")), (UndoKeys, Loc.T("help.undoRedo")),
            ("Ctrl+D", Loc.T("help.duplicate")), ("Ctrl+B", Loc.T("help.star")), ("1 – 5, 0", Loc.T("help.rate")), ("Ctrl+G", Loc.T("help.group")),
            (Loc.T("help.key.wheel"), Loc.T("help.scroll")), (Loc.T("help.key.ctrlWheel"), Loc.T("help.zoom")), (Loc.T("help.key.spaceDrag"), Loc.T("help.scroll")), (Loc.T("help.key.rightDrag"), Loc.T("help.scroll")),
            ("Ctrl+0 / Ctrl+1 / Ctrl+9", Loc.T("help.zoomKeys")), ("P / E", Loc.T("help.penEraser")), (Loc.T("help.key.shiftPen"), Loc.T("help.straightLine")), (Loc.T("help.key.altDrag"), Loc.T("help.noSnap")),
            ("Ctrl+F", Loc.T("help.search")), ("Ctrl+Shift+T", Loc.T("help.todayDiary")), ("Ctrl+Shift+N", Loc.T("page.new")), (PageKeys, Loc.T("help.prevNextPage")),
            (Loc.T("help.key.noteMarkdown"), Loc.T("help.markdown")), (Loc.T("help.key.listEnter"), Loc.T("help.listKeys")), (Loc.T("help.key.altArrows"), Loc.T("help.moveItem")), ("Ctrl+\\", Loc.T("help.sidebar")),
        };
        for (int i = 0; i < rows.Length; i++)
        {
            if (i % 2 == 0) g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var sp = new StackPanel { Margin = new Thickness(0, 0, 16, 9) };
            sp.Children.Add(U.T(Keys(rows[i].k), U.Sz(12.5, 13), "Ink", FontWeights.SemiBold));
            sp.Children.Add(U.T(rows[i].v, 12, "Sub"));
            Grid.SetRow(sp, i / 2); Grid.SetColumn(sp, i % 2);
            g.Children.Add(sp);
        }
        var box = new StackPanel { Children = { U.T(Loc.T("help.title"), 17, "Ink", FontWeights.Bold), g } };
        ((TextBlock)box.Children[0]).Margin = new Thickness(0, 0, 0, 12);
        var pop = new Popup { PlacementTarget = Board, Placement = PlacementMode.Center, StaysOpen = false, AllowsTransparency = true, Child = U.PopBox(box, 20), PopupAnimation = PopupAnimation.Fade };
        pop.IsOpen = true;
    }
}

public sealed partial class MainWindow
{
    // small hooks used by tests
    public void SetSearch(string q) { search.Text = q; }
    public void SetSideView(string v) { search.Text = ""; view = string.IsNullOrEmpty(v) ? null : v; RebuildSide(); }
    public void CloseLightboxPublic() => CloseLightbox();
    public void ShowHelpPublic() => ShowHelp();
#if MAC
    public void OpenSettingsPublic() => SettingsPopup(Cfg.SideHidden ? Board : settingsBtn);
    Button settingsBtn;
#else
    public void OpenSettingsPublic() => SettingsPopup(Board);
#endif
}
