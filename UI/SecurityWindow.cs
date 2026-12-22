using System.Windows.Controls.Primitives;
using System.Windows.Documents;

namespace Scrapbook.UI;

/// <summary>"Encryption and backup": notebook encryption, backup password, destinations (folder, Google Drive), automatic backup, restore.</summary>
public sealed class SecurityWindow : Window
{
    readonly MainWindow main;
    readonly StackPanel sp = new() { Width = 520 };
    Settings Cfg => main.Cfg;

    public SecurityWindow(MainWindow owner)
    {
        main = owner;
        Owner = owner; WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
        SizeToContent = SizeToContent.WidthAndHeight; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false; ResizeMode = ResizeMode.NoResize; FontFamily = U.Ui; Title = Loc.T("sec.windowTitle");
        var sc = new ScrollViewer { Content = sp, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = Math.Max(400, SystemParameters.WorkArea.Height - 80), Focusable = false };
        Content = U.PopBox(sc, 22);
        KeyDown += (s, e) => { if (e.Key == Key.Escape) Close(); };
        this.MouseLeftButtonDown += (s, e) => { if (e.OriginalSource is Border) try { DragMove(); } catch { } };
        Build();
    }

    void Head(string t, string sub = null, double top = 18)
    {
        var h = U.T(t, 14.5, "Ink", FontWeights.SemiBold); h.Margin = new Thickness(0, top, 0, 2);
        sp.Children.Add(h);
        if (sub != null) { var s = Dlg.Text(sub, 0); s.FontSize = 12; sp.Children.Add(s); }
    }

    void Line() { var l = new Border { Height = 1, Margin = new Thickness(0, 16, 0, 0) }; l.SetResourceReference(Border.BackgroundProperty, "C.Line"); sp.Children.Add(l); }

    WrapPanel Row(params UIElement[] items)
    {
        var w = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        foreach (var i in items) { if (i is FrameworkElement fe) fe.Margin = new Thickness(0, 0, 8, 6); w.Children.Add(i); }
        sp.Children.Add(w);
        return w;
    }

    CheckBox Switch(string text, bool on, Action<bool> set)
    {
        var c = new CheckBox { Style = U.S("Switch"), Content = text, IsChecked = on, Margin = new Thickness(0, 10, 0, 0) };
        c.Click += (s, e) => { set(c.IsChecked == true); Cfg.Save(); Build(); };
        sp.Children.Add(c);
        return c;
    }

    Button Btn(string text, string icon, Action a, bool primary = false) => U.TextBtn(text, icon, () => { a(); Build(); }, primary);

    void Build()
    {
        sp.Children.Clear();
        var top = new DockPanel();
        var close = U.IconBtn("close", Loc.T("common.close"), Close, 16);
        DockPanel.SetDock(close, Dock.Right); top.Children.Add(close);
        top.Children.Add(Dlg.Title(Loc.T("sec.windowTitle")));
        sp.Children.Add(top);

        if (GoogleDrive.Available) DriveCard();

        // ---- notebook encryption
        Head(Loc.T("sec.encryption"), Vault.Enabled ? Loc.T("sec.statusOn") : Loc.T("sec.statusOff"), 10);
        if (Vault.Enabled)
        {
            Switch(Loc.T("lock.remember"), Vault.Remembered, on => Vault.SetRemember(on));
            Row(Btn(Loc.T("sec.changePassword"), "pen", main.ChangeNotebookPassword), Btn(Loc.T("sec.turnOff"), "unlock", main.TurnEncryptionOff));
        }
        else Row(Btn(Loc.T("sec.turnOn"), "lock", main.TurnEncryptionOn, true));
        var note = Dlg.Text(Loc.T("sec.linkedNote")); note.FontSize = U.Sz(11.5, 12); sp.Children.Add(note);
        Line();

        // ---- backups
        Head(Loc.T("backup.title"), Loc.T("backup.always"));
        if (!Vault.Enabled)
        {
            var has = BackupKeys.HasPassword;
            var t = Dlg.Text(has ? Loc.T("backup.pwIsSet") : Loc.T("backup.pwMissing")); sp.Children.Add(t);
            Row(Btn(has ? Loc.T("backup.pwChange") : Loc.T("backup.pwSetButton"), "lock", main.SetBackupPassword, !has));
        }
        // destination: folder
        Switch(Loc.T("backup.toFolder"), Cfg.BackupToFolder, on =>
        {
            Cfg.BackupToFolder = on;
            if (on && string.IsNullOrEmpty(Cfg.BackupFolder)) ChooseFolder();
        });
        if (Cfg.BackupToFolder)
        {
            var path = U.T(string.IsNullOrEmpty(Cfg.BackupFolder) ? Loc.T("backup.noFolder") : Cfg.BackupFolder, 12, "Sub");
            path.Margin = new Thickness(0, 6, 0, 0); path.TextTrimming = TextTrimming.CharacterEllipsis;
            sp.Children.Add(path);
            Row(Btn(Loc.T("backup.chooseFolder"), "folder", ChooseFolder));
        }
        if (!GoogleDrive.Available) { var nd = Dlg.Text(Loc.T("drive.unavailable")); nd.FontSize = U.Sz(11.5, 12); sp.Children.Add(nd); }
        Switch(Loc.T("backup.videos"), Cfg.BackupVideos, on => Cfg.BackupVideos = on);

        // automatic: Off / Regular (+ interval)
        var autoRow = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
        autoRow.Children.Add(new TextBlock { Text = Loc.T("backup.auto"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) });
        ToggleButton Seg(string label, bool on, Action pick)
        {
            var tb = new ToggleButton { Style = U.S("IconToggle"), Width = double.NaN, Content = new TextBlock { Text = label, Margin = new Thickness(12, 0, 12, 0) }, IsChecked = on, Margin = new Thickness(0, 0, 6, 0), Focusable = false };
            tb.Click += (s, e) => { pick(); Cfg.Save(); Build(); };
            return tb;
        }
        bool regular = Cfg.BackupAuto == BackupPolicy.Regular;
        autoRow.Children.Add(Seg(Loc.T("backup.autoOff"), !regular, () => Cfg.BackupAuto = BackupPolicy.Off));
        autoRow.Children.Add(Seg(Loc.T("backup.autoRegular"), regular, () => Cfg.BackupAuto = BackupPolicy.Regular));
        sp.Children.Add(autoRow);
        if (regular)
        {
            var iv = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            iv.Children.Add(new TextBlock { Text = Loc.T("backup.every"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) });
            foreach (var m in BackupPolicy.Intervals) { var mm = m; iv.Children.Add(Seg(IntervalText(m), Cfg.BackupIntervalMinutes == m, () => Cfg.BackupIntervalMinutes = mm)); }
            sp.Children.Add(iv);
            var how = Dlg.Text(Loc.F("backup.regularHint", IntervalText(Cfg.BackupIntervalMinutes))); how.FontSize = 12; sp.Children.Add(how);
        }
        var last = Dlg.Text(BackupPolicy.LastText(Cfg.LastBackupUtc, DateTime.Now) + (Cfg.BackupPending ? "  ·  " + Loc.T("backup.pending") : ""));
        last.FontSize = 12; sp.Children.Add(last);
        Row(Btn(Loc.T("backup.now"), "export", () => _ = main.BackUpAsync(manual: true), true),
            Btn(Loc.T("backup.restoreFile"), "restore", () => { Close(); main.RestoreFromFile(); }));
        if (GoogleDrive.Available && main.DriveConnected) Row(Btn(Loc.T("backup.restoreDrive"), "restore", () => { Close(); main.RestoreFromDrive(); }));
        Line();

        // privacy
        var p = new TextBlock { Margin = new Thickness(0, 12, 0, 0), FontSize = 12 };
#if MAC
        p.Text = Loc.T("sec.privacy"); p.TextDecorations = TextDecorations.Underline; p.Cursor = U.PointingHand; p.HorizontalAlignment = HorizontalAlignment.Left;
        p.SetResourceReference(TextBlock.ForegroundProperty, "C.Accent");
        p.MouseLeftButtonDown += (s, e) => BoardView.OpenUrl(MainWindow.PrivacyUrl);
#else
        var link = new Hyperlink(new Run(Loc.T("sec.privacy"))) { NavigateUri = new Uri(MainWindow.PrivacyUrl) };
        link.SetResourceReference(TextElement.ForegroundProperty, "C.Accent");
        link.RequestNavigate += (s, e) => BoardView.OpenUrl(e.Uri.ToString());
        p.Inlines.Add(link);
#endif
        sp.Children.Add(p);
    }

    /// <summary>The big Google Drive section at the top: connect, or account + last backup + back up now + disconnect.</summary>
    void DriveCard()
    {
        bool on = main.DriveConnected;
        var card = new Border { CornerRadius = new CornerRadius(14), Padding = new Thickness(18, 16, 18, 16), Margin = new Thickness(0, 14, 0, 4), BorderThickness = new Thickness(1) };
        card.SetResourceReference(Border.BackgroundProperty, "C.Field");
        card.SetResourceReference(Border.BorderBrushProperty, on ? "C.Accent" : "C.FieldLine");
        var inner = new StackPanel();
        var head = new DockPanel();
        var badge = new Border { Width = 46, Height = 46, CornerRadius = new CornerRadius(23), Margin = new Thickness(0, 0, 14, 0), Child = Icons.Get("cloud", 24, 2, Brushes.White) };
        badge.SetResourceReference(Border.BackgroundProperty, "C.Accent");
        DockPanel.SetDock(badge, Dock.Left); head.Children.Add(badge);
        var ht = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        ht.Children.Add(U.T("Google Drive", 17, "Ink", FontWeights.SemiBold));
        var status = U.T(on ? (main.DriveEmail ?? Loc.T("drive.connectedShort")) : Loc.T("drive.notConnectedYet"), 12.5, "Sub");
        if (on) { var dot = new System.Windows.Shapes.Ellipse { Width = 8, Height = 8, Fill = Pal.Br("#3FB950"), Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center }; ht.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Children = { dot, status } }); }
        else ht.Children.Add(status);
        head.Children.Add(ht);
        inner.Children.Add(head);
        if (!on)
        {
            var why = Dlg.Text(Loc.T("drive.pitch"), 12); inner.Children.Add(why);
            var connect = U.TextBtn(Loc.T("drive.connectBig"), "external", Connect, true);
            connect.HorizontalAlignment = HorizontalAlignment.Stretch; connect.Height = 42; connect.FontSize = 14; connect.Margin = new Thickness(0, 14, 0, 0);
            inner.Children.Add(connect);
        }
        else
        {
            var last = Dlg.Text(BackupPolicy.LastText(Cfg.LastBackupUtc, DateTime.Now) + (Cfg.BackupPending ? "  ·  " + Loc.T("backup.pending") : ""), 12); inner.Children.Add(last);
            var row = new DockPanel { Margin = new Thickness(0, 14, 0, 0) };
            var dis = new Button { Style = U.S("FlatBtn"), Content = Loc.T("drive.disconnect"), FontSize = U.Sz(12.5, 13), VerticalAlignment = VerticalAlignment.Center };
            dis.Click += (s, e) => Disconnect();
            DockPanel.SetDock(dis, Dock.Right); row.Children.Add(dis);
            var now = U.TextBtn(Loc.T("backup.now"), "export", async () => { await main.BackUpAsync(manual: true); if (IsLoaded) Build(); }, true);
            now.HorizontalAlignment = HorizontalAlignment.Left;
            row.Children.Add(now);
            inner.Children.Add(row);
        }
        card.Child = inner;
        sp.Children.Add(card);
    }

    static string IntervalText(int minutes) => minutes >= 60 ? Loc.T("backup.hour1") : Loc.F("backup.minutes", minutes);

    void ChooseFolder()
    {
        var d = new Microsoft.Win32.OpenFolderDialog { Title = Loc.T("backup.chooseFolder") };
        if (!string.IsNullOrEmpty(Cfg.BackupFolder) && Directory.Exists(Cfg.BackupFolder)) d.InitialDirectory = Cfg.BackupFolder;
        if (d.ShowDialog(this) == true) { Cfg.BackupFolder = d.FolderName; Cfg.BackupToFolder = true; Cfg.Save(); }
    }

    async void Connect()
    {
        main.Toast(Loc.T("drive.signingIn"));
        try
        {
            await GoogleDrive.ConnectAsync(CancellationToken.None);
            Cfg.BackupToDrive = true;
            try { Cfg.DriveEmail = await GoogleDrive.GetAccountEmailAsync(CancellationToken.None); } catch { Cfg.DriveEmail = null; }
            Cfg.Save();
            main.UpdateDrivePill();
            main.Toast(Loc.T("drive.connectedToast"));
        }
        catch (GoogleDriveException e) { Store.Log("Drive connect: " + e.Kind); main.Toast(e.Kind switch { DriveErrorKind.Denied => Loc.T("drive.denied"), DriveErrorKind.Cancelled => Loc.T("drive.cancelled"), DriveErrorKind.Offline => Loc.T("drive.offline"), _ => Loc.T("drive.failed") }); }
        if (IsLoaded) Build();
    }

    async void Disconnect()
    {
        if (!main.Confirm(Loc.T("drive.disconnectTitle"), Loc.T("drive.disconnectText"), "mac.do.disconnect")) return;
        await GoogleDrive.DisconnectAsync();
        Cfg.BackupToDrive = false; Cfg.DriveEmail = null; Cfg.Save();
        main.UpdateDrivePill();
        main.Toast(Loc.T("drive.disconnected"));
        if (IsLoaded) Build();
    }
}
