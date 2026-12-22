using System.Windows.Controls.Primitives;

namespace Scrapbook.UI;

/// <summary>Small modal dialogs in the app's own style: passwords, recovery code, progress.</summary>
public static class Dlg
{
    public const int MinPassword = 8;

    /// <summary>A borderless, rounded dialog window. Esc closes it.</summary>
    public static Window Make(Window owner, double width, out StackPanel body)
    {
        var w = new Window
        {
            WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent, SizeToContent = SizeToContent.WidthAndHeight,
            ShowInTaskbar = owner == null, ResizeMode = ResizeMode.NoResize, FontFamily = U.Ui, Title = Loc.T("app.name"),
            WindowStartupLocation = owner != null && owner.IsVisible ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen
        };
        if (owner != null && owner.IsVisible) w.Owner = owner;
        body = new StackPanel { Width = width };
        w.Content = U.PopBox(body, 22);
        w.KeyDown += (s, e) => { if (e.Key == Key.Escape) w.Close(); };
        w.MouseLeftButtonDown += (s, e) => { if (e.OriginalSource is Border) try { w.DragMove(); } catch { } };
        return w;
    }

    public static TextBlock Title(string t) { var x = U.T(t, U.Sz(16.5, 17), "Ink", FontWeights.SemiBold); x.TextWrapping = TextWrapping.Wrap; x.TextTrimming = TextTrimming.None; return x; }
    public static TextBlock Text(string t, double top = 6) { var x = U.T(t, 13, "Sub"); x.TextWrapping = TextWrapping.Wrap; x.TextTrimming = TextTrimming.None; x.Margin = new Thickness(0, top, 0, 0); return x; }
    public static TextBlock Label(string t) { var x = U.T(t, U.Sz(12.5, 13), "Ink", FontWeights.SemiBold); x.Margin = new Thickness(0, 12, 0, 4); return x; }
    public static TextBlock Error() { var x = U.T("", U.Sz(12.5, 13), "Ink"); x.Foreground = Pal.Br("#E5483F"); x.TextWrapping = TextWrapping.Wrap; x.Margin = new Thickness(0, 8, 0, 0); x.Visibility = Visibility.Collapsed; return x; }
    public static void Show(TextBlock err, string msg) { err.Text = msg; err.Visibility = string.IsNullOrEmpty(msg) ? Visibility.Collapsed : Visibility.Visible; }
    public static PasswordBox Pw() => new() { Style = U.S("PwField"), FontSize = 14, Height = 36 };

#if MAC   // a button says what it does; "OK" is for plain information
    static string OkText => Loc.T("sec.continue");
#else
    static string OkText => Loc.T("common.ok");
#endif

    public static StackPanel Buttons(params Button[] bs)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) };
        foreach (var b in bs) { b.Margin = new Thickness(8, 0, 0, 0); b.MinWidth = U.Sz(b.MinWidth, 84); row.Children.Add(b); }
        return row;
    }

    /// <summary>Asks for a password; <paramref name="check"/> runs off the UI thread (key derivation takes a moment). Returns the accepted password or null.</summary>
    public static string AskPassword(Window owner, string title, string text, Func<string, bool> check, string wrongText = null)
    {
        if (TestMode.Active && TestAnswers.Count > 0) { var a = TestAnswers.Dequeue(); return check(a) ? a : null; }
        var w = Make(owner, 380, out var sp);
        sp.Children.Add(Title(title));
        if (text != null) sp.Children.Add(Text(text));
        sp.Children.Add(Label(Loc.T("sec.password")));
        var pw = Pw(); sp.Children.Add(pw);
        var err = Error(); sp.Children.Add(err);
        string result = null;
        Button ok = null;
        async void Go()
        {
            var p = pw.Password;
            if (p.Length == 0) return;
            ok.IsEnabled = false; pw.IsEnabled = false;
            bool good = await Task.Run(() => check(p));
            if (good) { result = p; w.Close(); return; }
            ok.IsEnabled = true; pw.IsEnabled = true; pw.Clear(); pw.Focus();
            Show(err, wrongText ?? Loc.T("sec.wrongPassword"));
        }
        ok = U.TextBtn(OkText, null, Go, true);
        sp.Children.Add(Buttons(U.TextBtn(Loc.T("common.cancel"), null, () => w.Close()), ok));
        pw.KeyDown += (s, e) => { if (e.Key == Key.Enter) Go(); };
        w.Loaded += (s, e) => pw.Focus();
        w.ShowDialog();
        return result;
    }

    /// <summary>New password (twice). With <paramref name="askCurrent"/> also the current one. Returns (current, new) or null.</summary>
    public static (string current, string password)? NewPassword(Window owner, string title, string text, bool askCurrent, Func<string, bool> checkCurrent = null)
    {
        if (TestMode.Active && TestAnswers.Count > 0) { var cur = askCurrent ? TestAnswers.Dequeue() : null; return (cur, TestAnswers.Dequeue()); }
        var w = Make(owner, 400, out var sp);
        sp.Children.Add(Title(title));
        if (text != null) sp.Children.Add(Text(text));
        PasswordBox cur0 = null;
        if (askCurrent) { sp.Children.Add(Label(Loc.T("sec.currentPassword"))); cur0 = Pw(); sp.Children.Add(cur0); }
        sp.Children.Add(Label(Loc.T("sec.newPassword")));
        var p1 = Pw(); sp.Children.Add(p1);
        sp.Children.Add(Label(Loc.T("sec.repeatPassword")));
        var p2 = Pw(); sp.Children.Add(p2);
        var hint = Text(Loc.F("sec.passwordRule", MinPassword)); hint.FontSize = 12; sp.Children.Add(hint);
        var err = Error(); sp.Children.Add(err);
        (string, string)? result = null;
        Button ok = null;
        async void Go()
        {
            if (p1.Password.Length < MinPassword) { Show(err, Loc.F("sec.passwordRule", MinPassword)); return; }
            if (p1.Password != p2.Password) { Show(err, Loc.T("sec.passwordsDiffer")); return; }
            string cur = cur0?.Password;
            if (askCurrent && checkCurrent != null)
            {
                ok.IsEnabled = false;
                bool good = await Task.Run(() => checkCurrent(cur));
                ok.IsEnabled = true;
                if (!good) { Show(err, Loc.T("sec.wrongPassword")); cur0.Clear(); cur0.Focus(); return; }
            }
            result = (cur, p1.Password);
            w.Close();
        }
        ok = U.TextBtn(OkText, null, Go, true);
        sp.Children.Add(Buttons(U.TextBtn(Loc.T("common.cancel"), null, () => w.Close()), ok));
        p2.KeyDown += (s, e) => { if (e.Key == Key.Enter) Go(); };
        w.Loaded += (s, e) => (cur0 ?? p1).Focus();
        w.ShowDialog();
        return result;
    }

    /// <summary>Shows the recovery code once; closes only after "I have written it down".</summary>
    public static void ShowRecoveryCode(Window owner, string code)
    {
        if (TestMode.Active) { LastRecoveryShown = code; return; }
        var w = Make(owner, 460, out var sp);
        sp.Children.Add(Title(Loc.T("sec.recoveryTitle")));
        sp.Children.Add(Text(Loc.T("sec.recoveryText")));
        var box = new TextBox { Text = code, IsReadOnly = true, Style = U.S("Field"), FontFamily = new FontFamily("Consolas, Menlo"), FontSize = 19, TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 14, 0, 0), Padding = new Thickness(8, 10, 8, 10) };
        sp.Children.Add(box);
        var tools = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
        var copied = U.T("", 12, "Sub"); copied.VerticalAlignment = VerticalAlignment.Center; copied.Margin = new Thickness(10, 0, 0, 0);
        tools.Children.Add(U.TextBtn(Loc.T("sec.copy"), "copy", () => { try { Clipboard.SetText(code); copied.Text = Loc.T("sec.copied"); } catch { } }));
        var save = U.TextBtn(Loc.T("sec.saveAsFile"), "export", () =>
        {
            var d = new Microsoft.Win32.SaveFileDialog { FileName = Loc.T("sec.recoveryFileName") + ".txt", Filter = "Text|*.txt" };
            if (d.ShowDialog(w) == true) File.WriteAllText(d.FileName, Loc.T("sec.recoveryFileText") + Environment.NewLine + Environment.NewLine + code + Environment.NewLine);
        });
        save.Margin = new Thickness(8, 0, 0, 0);
        tools.Children.Add(save); tools.Children.Add(copied);
        sp.Children.Add(tools);
        var check = new CheckBox { Style = U.S("Switch"), Content = Loc.T("sec.wroteItDown"), Margin = new Thickness(0, 16, 0, 0) };
        sp.Children.Add(check);
        var done = U.TextBtn(Loc.T("sec.continue"), null, () => w.Close(), true);
        done.IsEnabled = false;
        check.Click += (s, e) => done.IsEnabled = check.IsChecked == true;
        sp.Children.Add(Buttons(done));
        bool canClose = false;
        done.Click += (s, e) => canClose = true;
        w.Closing += (s, e) => { if (!canClose) e.Cancel = true; };   // Esc does not skip it
        w.ShowDialog();
    }

    /// <summary>Runs work off the UI thread with a small progress window; rethrows its exception.</summary>
    public static T WithProgress<T>(Window owner, string title, Func<IProgress<(int done, int total)>, T> work)
    {
        if (TestMode.Active) return work(null);
        var w = Make(owner, 380, out var sp);
        sp.Children.Add(Title(title));
        var bar = new ProgressBar { Height = 6, Margin = new Thickness(0, 16, 0, 0), IsIndeterminate = true };
        bar.SetResourceReference(Control.ForegroundProperty, "C.Accent");
        sp.Children.Add(bar);
        var note = Text(Loc.T("sec.dontClose")); note.FontSize = 12; sp.Children.Add(note);
        T result = default; Exception error = null; bool finished = false;
        var prog = new Progress<(int done, int total)>(p => { bar.IsIndeterminate = false; bar.Maximum = Math.Max(1, p.total); bar.Value = p.done; });
        w.Closing += (s, e) => { if (!finished) e.Cancel = true; };
        w.Loaded += async (s, e) =>
        {
            try { result = await Task.Run(() => work(prog)); }
            catch (Exception ex) { error = ex; }
            finished = true;
            w.Close();
        };
        w.ShowDialog();
        if (error != null) throw error;
        return result;
    }

    // ---- tests: answers given instead of typing
    public static readonly Queue<string> TestAnswers = new();
    public static string LastRecoveryShown;
}
