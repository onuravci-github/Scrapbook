using Creaps.Updates;

namespace Scrapbook;

/// <summary>
/// The shared "Creaps" corner of Settings (same in every Creaps app): open or install Creaps Hub, send feedback by e-mail,
/// and "Buy me a coffee" (designed and wired, hidden while CreapsLinks.CoffeeEnabled is false).
/// </summary>
public sealed partial class MainWindow
{
    bool hubBusy;
    /// <summary>Raised when the Hub install starts or ends (the Settings row follows it).</summary>
    event Action HubStateChanged;
    /// <summary>Tests: show the coffee button although it is switched off (to look at its design).</summary>
    public static bool TestShowCoffee;

    static bool TurkishUi => Loc.Lang == "tr";

    /// <summary>Opens Creaps Hub, or downloads and installs it when it is not there yet.</summary>
    public void HubClicked()
    {
        if (hubBusy) return;
        if (CreapsLinks.HubInstalled)
        {
            if (!CreapsLinks.OpenHub()) Toast(Loc.T("creaps.hubOpenFailed"));
            return;
        }
        InstallHub();
    }

    async void InstallHub()
    {
        if (hubBusy) return;
        hubBusy = true;
        HubStateChanged?.Invoke();
        Toast(Loc.T("creaps.installingHub"));
        string err;
        try
        {
            var ua = "Creaps-" + AppPaths.Name + "/" + AppVersion;
            err = await Task.Run(() => CreapsLinks.InstallHub(ua, null, null));
        }
        catch (Exception e) { err = e.Message; }
        hubBusy = false;
        HubStateChanged?.Invoke();
        if (err == null) { Store.Log("Creaps Hub installed"); Toast(Loc.T("creaps.hubInstalled")); }
        else { Store.Log("Creaps Hub install: " + err); Toast(Loc.T("creaps.hubFailed")); }
    }

    /// <summary>A ready-made feedback mail: the mail app if there is one, otherwise Gmail in the browser.</summary>
    public void SendFeedback()
    {
#if MAC   // every Mac has a mail app; the draft names the macOS version instead of Windows
        var url = CreapsLinks.FeedbackMailto(AppPaths.Name, AppVersion, TurkishUi)
            .Replace(Uri.EscapeDataString("Windows:   " + CreapsLinks.WindowsText()), Uri.EscapeDataString("macOS:     " + Environment.OSVersion.Version));
#else
        var url = CreapsLinks.HasMailApp()
            ? CreapsLinks.FeedbackMailto(AppPaths.Name, AppVersion, TurkishUi)
            : CreapsLinks.FeedbackGmailUrl(AppPaths.Name, AppVersion, TurkishUi);
#endif
        if (!CreapsLinks.OpenUrl(url)) Toast(Loc.T("creaps.feedbackFailed"));
    }

    /// <summary>The Creaps block at the bottom of Settings. close: closes the Settings popup.</summary>
    FrameworkElement CreapsBlock(Action close)
    {
        var sp = new StackPanel();
        var sep = new Border { Height = 1, Margin = new Thickness(0, 10, 0, 6) };
        sep.SetResourceReference(Border.BackgroundProperty, "C.Line");
        sp.Children.Add(sep);
        var cap = U.T("CREAPS", 10.5, "Sub", FontWeights.SemiBold);
        cap.Margin = new Thickness(10, 2, 0, 4);
        sp.Children.Add(cap);

        Button Row(string icon, string text, string hint)
        {
            var label = new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center };
            var sub = U.T(hint, 11.5, "Sub");
            sub.Margin = new Thickness(10, 0, 0, 0);
            var dp = new DockPanel { LastChildFill = true };
            var left = new StackPanel { Orientation = Orientation.Horizontal, Children = { Icons.Get(icon, 16), label } };
            label.Margin = new Thickness(10, 0, 0, 0);
            DockPanel.SetDock(left, Dock.Left);
            dp.Children.Add(left);
            sub.HorizontalAlignment = HorizontalAlignment.Right;
            dp.Children.Add(sub);
            var b = new Button { Style = U.S("MenuRow"), Content = dp, HorizontalContentAlignment = HorizontalAlignment.Stretch, Tag = label };
            sp.Children.Add(b);
            return b;
        }

#if MAC
        if (HubInstalled) Row("hub", Loc.T("creaps.openHub"), Loc.T("creaps.hubHint")).Click += (s, e) => { close(); OpenHub(); };
#else
        // ---- Creaps Hub: open, or install (busy while downloading)
        var hub = Row("hub", "", Loc.T("creaps.hubHint"));
        void SyncHub()
        {
            var label = (TextBlock)hub.Tag;
            label.Text = hubBusy ? Loc.T("creaps.installingHub") : CreapsLinks.HubInstalled ? Loc.T("creaps.openHub") : Loc.T("creaps.installHub");
            hub.IsEnabled = !hubBusy;
        }
        SyncHub();
        Action sync = SyncHub;
        HubStateChanged += sync;
        hub.Unloaded += (s, e) => HubStateChanged -= sync;
        hub.Click += (s, e) =>
        {
            if (CreapsLinks.HubInstalled) close();
            HubClicked();
        };
#endif

        // ---- feedback mail
        var fb = Row("mail", Loc.T("creaps.feedback"), Loc.T("creaps.feedbackHint"));
        fb.Click += (s, e) => { close(); SendFeedback(); };

        // ---- buy me a coffee: ready, but hidden until the account is open
        var coffee = CoffeeButton();
        coffee.Click += (s, e) => { close(); CreapsLinks.OpenUrl(CreapsLinks.CoffeeUrl); };
        coffee.Visibility = CreapsLinks.CoffeeEnabled || TestShowCoffee ? Visibility.Visible : Visibility.Collapsed;
        sp.Children.Add(coffee);
        return sp;
    }

    /// <summary>Tests: the Creaps block on its own (rendered to an image).</summary>
    public FrameworkElement TestCreapsBlock() => CreapsBlock(() => { });

    /// <summary>Small warm pill: cup glyph + "Buy me a coffee".</summary>
    static Button CoffeeButton()
    {
        var ink = Pal.Br("#5A3413");
        var cup = Icons.Get("coffee", 15, 2.1, ink);
        var text = new TextBlock { Text = Loc.T("creaps.coffee"), Foreground = ink, FontWeight = FontWeights.SemiBold, FontSize = U.Sz(12.5, 13), Margin = new Thickness(7, 0, 0, 1), VerticalAlignment = VerticalAlignment.Center };
        var heart = Icons.Get("heart", 11, 1.6, Pal.Br("#E0614A"), fill: true);
        heart.Margin = new Thickness(6, 0, 0, 0);
        var face = new Border
        {
            CornerRadius = new CornerRadius(16), Padding = new Thickness(12, 6, 14, 6),
            Background = Grad.Linear(U.Col("#FFE6B0"), U.Col("#FFC97A"), 90),
            BorderBrush = Pal.Br("#33A8641E"), BorderThickness = new Thickness(1),
            Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { cup, text, heart } }
        };
        var b = new Button { Content = face, Cursor = Cursors.Hand, Focusable = false, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(8, 8, 0, 2), ToolTip = Loc.T("creaps.coffeeHint") };
#if MAC
        b.Style = U.S("PlainBtn");
#else
        b.Template = new ControlTemplate(typeof(Button)) { VisualTree = new FrameworkElementFactory(typeof(ContentPresenter)) };
#endif
        b.MouseEnter += (s, e) => face.Opacity = 0.9;
        b.MouseLeave += (s, e) => face.Opacity = 1;
        return b;
    }
}
