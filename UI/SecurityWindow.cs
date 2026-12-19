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
        MouseLeftButtonDown += (s, e) => { if (e.OriginalSource is Border) try { DragMove(); } catch { } };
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

        // ---- notebook encryption
        Head(Loc.T("sec.encryption"), Vault.Enabled ? Loc.T("sec.statusOn") : Loc.T("sec.statusOff"), 10);
        if (Vault.Enabled)
        {
            Switch(Loc.T("lock.remember"), Vault.Remembered, on => Vault.SetRemember(on));
            Row(Btn(Loc.T("sec.changePassword"), "pen", main.ChangeNotebookPassword), Btn(Loc.T("sec.turnOff"), "unlock", main.TurnEncryptionOff));
        }
        else Row(Btn(Loc.T("sec.turnOn"), "lock", main.TurnEncryptionOn, true));
        var note = Dlg.Text(Loc.T("sec.linkedNote")); note.FontSize = 11.5; sp.Children.Add(note);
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
        // destination: Google Drive
        if (GoogleDrive.Available)
        {
            Switch(Loc.T("backup.toDrive"), Cfg.BackupToDrive, on => Cfg.BackupToDrive = on);
            if (Cfg.BackupToDrive)
            {
                var st = Dlg.Text(GoogleDrive.Connected ? Loc.T("drive.connected") : Loc.T("drive.notConnectedYet")); st.FontSize = 12; sp.Children.Add(st);
                if (GoogleDrive.Connected) Row(Btn(Loc.T("drive.disconnect"), "close", Disconnect));
                else Row(Btn(Loc.T("drive.connect"), "external", Connect, true));
            }
        }
        else { var nd = Dlg.Text(Loc.T("drive.unavailable")); nd.FontSize = 11.5; sp.Children.Add(nd); }
        Switch(Loc.T("backup.videos"), Cfg.BackupVideos, on => Cfg.BackupVideos = on);

        // automatic
        var autoRow = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
        autoRow.Children.Add(new TextBlock { Text = Loc.T("backup.auto"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) });
        foreach (var (id, label) in new[] { ("off", Loc.T("backup.autoOff")), ("close", Loc.T("backup.autoClose")), ("daily", Loc.T("backup.autoDaily")) })
        {
            var k = id;
            var tb = new System.Windows.Controls.Primitives.ToggleButton { Style = U.S("IconToggle"), Width = double.NaN, Content = new TextBlock { Text = label, Margin = new Thickness(12, 0, 12, 0) }, IsChecked = Cfg.BackupAuto == id, Margin = new Thickness(0, 0, 6, 0), Focusable = false };
            tb.Click += (s, e) => { Cfg.BackupAuto = k; Cfg.Save(); Build(); };
            autoRow.Children.Add(tb);
        }
        sp.Children.Add(autoRow);
        var last = Dlg.Text(Cfg.LastBackupUtc == DateTime.MinValue ? Loc.T("backup.never") : Loc.F("backup.last", Cfg.LastBackupUtc.ToLocalTime().ToString("g", Loc.Culture)) + (Cfg.BackupPending ? "  ·  " + Loc.T("backup.pending") : ""));
        last.FontSize = 12; sp.Children.Add(last);
        Row(Btn(Loc.T("backup.now"), "export", () => _ = main.BackUpAsync(manual: true), true),
            Btn(Loc.T("backup.restoreFile"), "restore", () => { Close(); main.RestoreFromFile(); }));
        if (GoogleDrive.Available && GoogleDrive.Connected) Row(Btn(Loc.T("backup.restoreDrive"), "restore", () => { Close(); main.RestoreFromDrive(); }));
        Line();

        // privacy
        var p = new TextBlock { Margin = new Thickness(0, 12, 0, 0), FontSize = 12 };
        var link = new Hyperlink(new Run(Loc.T("sec.privacy"))) { NavigateUri = new Uri(MainWindow.PrivacyUrl) };
        link.SetResourceReference(TextElement.ForegroundProperty, "C.Accent");
        link.RequestNavigate += (s, e) => BoardView.OpenUrl(e.Uri.ToString());
        p.Inlines.Add(link);
        sp.Children.Add(p);
    }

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
            Cfg.BackupToDrive = true; Cfg.Save();
            main.Toast(Loc.T("drive.connectedToast"));
        }
        catch (GoogleDriveException e) { Store.Log("Drive connect: " + e.Kind); main.Toast(e.Kind switch { DriveErrorKind.Denied => Loc.T("drive.denied"), DriveErrorKind.Cancelled => Loc.T("drive.cancelled"), DriveErrorKind.Offline => Loc.T("drive.offline"), _ => Loc.T("drive.failed") }); }
        if (IsLoaded) Build();
    }

    async void Disconnect()
    {
        if (!main.Confirm(Loc.T("drive.disconnectTitle"), Loc.T("drive.disconnectText"))) return;
        await GoogleDrive.DisconnectAsync();
        Cfg.BackupToDrive = false; Cfg.Save();
        main.Toast(Loc.T("drive.disconnected"));
        if (IsLoaded) Build();
    }
}
