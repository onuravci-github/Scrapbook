namespace Scrapbook.UI;

/// <summary>
/// Start-up lock screen of an encrypted notebook: password (+ "Remember on this PC"), or the recovery code and a new
/// password when the password is forgotten. Key derivation runs off the UI thread.
/// </summary>
public sealed class LockWindow : Window
{
    readonly StackPanel host = new();
    bool unlocked;

    internal LockWindow()
    {
        Title = Loc.T("app.name");
        FontFamily = U.Ui; SizeToContent = SizeToContent.WidthAndHeight; ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        this.SetResourceReference(BackgroundProperty, "C.Win");
        var root = new StackPanel { Width = 400, Margin = new Thickness(36, 32, 36, 30) };
        var logo = new Image { Source = U.AppLogo(160), Width = 84, Height = 84, HorizontalAlignment = HorizontalAlignment.Center };
        RenderOptions.SetBitmapScalingMode(logo, BitmapScalingMode.HighQuality);
        root.Children.Add(logo);
        root.Children.Add(host);
        Content = root;
        SourceInitialized += (s, e) => Native.DarkTitle(this, Theme.Current.Dark);
        ShowPassword();
    }

    /// <summary>True when the notebook is unlocked; false when the user closed the window.</summary>
    public static bool Ask()
    {
        var w = new LockWindow();
        w.ShowDialog();
        return w.unlocked;
    }

    TextBlock Head(string title, string sub)
    {
        var t = U.T(title, 19, "Ink", FontWeights.SemiBold); t.HorizontalAlignment = HorizontalAlignment.Center; t.Margin = new Thickness(0, 14, 0, 0);
        host.Children.Add(t);
        var s = Dlg.Text(sub); s.TextAlignment = TextAlignment.Center; s.HorizontalAlignment = HorizontalAlignment.Center;
        host.Children.Add(s);
        return t;
    }

    void ShowPassword()
    {
        host.Children.Clear();
        Head(Loc.T("lock.title"), Loc.T("lock.text"));
        host.Children.Add(Dlg.Label(Loc.T("sec.password")));
        var pw = Dlg.Pw(); host.Children.Add(pw);
        var remember = new CheckBox { Style = U.S("Switch"), Content = Loc.T("lock.remember"), Margin = new Thickness(0, 12, 0, 0) };
        host.Children.Add(remember);
        var err = Dlg.Error(); host.Children.Add(err);
        Button open = null;
        async void Go()
        {
            var p = pw.Password;
            if (p.Length == 0) return;
            open.IsEnabled = false; pw.IsEnabled = false;
            bool rem = remember.IsChecked == true;
            bool ok = await Task.Run(() => Vault.Unlock(p, rem));
            if (ok) { await Finish(); return; }
            await Task.Delay(600);   // a little slower for each wrong try
            open.IsEnabled = true; pw.IsEnabled = true; pw.Clear(); pw.Focus();
            Dlg.Show(err, Loc.T("sec.wrongPassword"));
        }
        open = U.TextBtn(Loc.T("lock.open"), "lock", Go, true);
        open.HorizontalAlignment = HorizontalAlignment.Stretch; open.Margin = new Thickness(0, 16, 0, 0);
        host.Children.Add(open);
        var forgot = new Button { Style = U.S("FlatBtn"), Content = Loc.T("lock.forgot"), Margin = new Thickness(0, 10, 0, 0), HorizontalAlignment = HorizontalAlignment.Center, FontSize = U.Sz(12.5, 13) };
        forgot.Click += (s, e) => ShowRecovery();
        if (Vault.Envelope?.Recovery != null) host.Children.Add(forgot);
        pw.KeyDown += (s, e) => { if (e.Key == Key.Enter) Go(); };
        Dispatcher.BeginInvoke(() => pw.Focus(), System.Windows.Threading.DispatcherPriority.Input);
    }

    void ShowRecovery()
    {
        host.Children.Clear();
        Head(Loc.T("lock.recoveryTitle"), Loc.T("lock.recoveryText"));
        host.Children.Add(Dlg.Label(Loc.T("lock.recoveryCode")));
        var code = new TextBox { Style = U.S("Field"), FontFamily = new FontFamily("Consolas, Menlo"), FontSize = 15, CharacterCasing = CharacterCasing.Upper };
        host.Children.Add(code);
        host.Children.Add(Dlg.Label(Loc.T("sec.newPassword")));
        var p1 = Dlg.Pw(); host.Children.Add(p1);
        host.Children.Add(Dlg.Label(Loc.T("sec.repeatPassword")));
        var p2 = Dlg.Pw(); host.Children.Add(p2);
        var remember = new CheckBox { Style = U.S("Switch"), Content = Loc.T("lock.remember"), Margin = new Thickness(0, 12, 0, 0) };
        host.Children.Add(remember);
        var err = Dlg.Error(); host.Children.Add(err);
        Button go = null;
        async void Go()
        {
            if (p1.Password.Length < Dlg.MinPassword) { Dlg.Show(err, Loc.F("sec.passwordRule", Dlg.MinPassword)); return; }
            if (p1.Password != p2.Password) { Dlg.Show(err, Loc.T("sec.passwordsDiffer")); return; }
            go.IsEnabled = false;
            string c = code.Text, np = p1.Password; bool rem = remember.IsChecked == true;
            bool ok = await Task.Run(() => Vault.UnlockWithRecovery(c, np, rem));
            if (ok) { await Finish(); return; }
            await Task.Delay(600);
            go.IsEnabled = true;
            Dlg.Show(err, Loc.T("lock.wrongCode"));
        }
        go = U.TextBtn(Loc.T("lock.resetAndOpen"), "lock", Go, true);
        go.HorizontalAlignment = HorizontalAlignment.Stretch; go.Margin = new Thickness(0, 16, 0, 0);
        host.Children.Add(go);
        var back = new Button { Style = U.S("FlatBtn"), Content = Loc.T("lock.back"), Margin = new Thickness(0, 10, 0, 0), HorizontalAlignment = HorizontalAlignment.Center, FontSize = U.Sz(12.5, 13) };
        back.Click += (s, e) => ShowPassword();
        host.Children.Add(back);
        Dispatcher.BeginInvoke(() => code.Focus(), System.Windows.Threading.DispatcherPriority.Input);
    }

    /// <summary>Unlocked: finish an interrupted encryption change first, then let the app open the notebook.</summary>
    async Task Finish()
    {
        if (Vault.NeedsConversion)
        {
            host.Children.Clear();
            Head(Loc.T("lock.finishing"), Loc.T("sec.dontClose"));
            var bar = new ProgressBar { Height = 6, Margin = new Thickness(0, 18, 0, 0) };
            bar.SetResourceReference(Control.ForegroundProperty, "C.Accent");
            host.Children.Add(bar);
            var prog = new Progress<(int done, int total)>(p => { bar.Maximum = Math.Max(1, p.total); bar.Value = p.done; });
            try { await Task.Run(() => Vault.Convert(prog)); }
            catch (Exception e) { Store.Log("resume encryption change: " + e.Message); }
        }
        unlocked = true;
        Close();
    }
}
