namespace Scrapbook;

/// <summary>
/// Encrypted backups (.scrapbook-backup) to a local folder and/or Google Drive, automatic (on close or daily) or by hand,
/// restore, and the notebook encryption settings.
/// </summary>
public sealed partial class MainWindow
{
    public const string PrivacyUrl = "https://onuravci-github.github.io/privacy.html";
    const int KeepBackups = 10;
    bool backupBusy, backupDoneOnClose;
    System.Windows.Threading.DispatcherTimer backupTimer;

    void InitBackups()
    {
        if (TestMode.Active) return;
        // "Regular": a few seconds after opening, then checked every minute against the chosen interval
        backupTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(8) };
        bool first = true;
        backupTimer.Tick += (s, e) =>
        {
            backupTimer.Interval = TimeSpan.FromMinutes(1);
            var trigger = first ? BackupPolicy.Trigger.Start : BackupPolicy.Trigger.Timer;
            first = false;
            if (BackupDue(trigger)) _ = BackUpAsync(manual: false);
        };
        backupTimer.Start();
    }

    bool BackupConfigured => Cfg.BackupToFolder && !string.IsNullOrEmpty(Cfg.BackupFolder) || Cfg.BackupToDrive && GoogleDrive.Available && GoogleDrive.Connected;

    /// <summary>Regular mode: due on start, on close and every interval, only when the notebook changed since the last backup.</summary>
    bool BackupDue(BackupPolicy.Trigger trigger)
    {
        if (backupBusy || Book == null || !BackupConfigured || !Backup.CanBackUp) return false;
        string hash;
        try { hash = BackupPolicy.Hash(Store.Serialize(Book)); } catch { return false; }
        return BackupPolicy.Due(Cfg.BackupAuto, trigger, DateTime.UtcNow, Cfg.LastBackupUtc, Cfg.BackupIntervalMinutes, Cfg.LastBackupHash, hash);
    }

    /// <summary>Time a backup file was made (from its name "Scrapbook yyyy-MM-dd HH-mm-ss"), else the file time.</summary>
    static DateTime BackupTime(string file)
    {
        var n = Path.GetFileName(file);
        if (n.Length >= 29 && DateTime.TryParseExact(n.Substring(10, 19), "yyyy-MM-dd HH-mm-ss", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var t)) return t;
        return File.GetLastWriteTime(file);
    }

    /// <summary>Makes one backup and sends it to the chosen places. Automatic runs stay quiet when offline (retried later).</summary>
    public async Task<bool> BackUpAsync(bool manual)
    {
        if (backupBusy) return false;
        if (!Backup.CanBackUp)
        {
            if (manual) Toast(Loc.T("backup.needPassword"), Loc.T("backup.settings"), OpenSecurity);
            return false;
        }
        if (!BackupConfigured)
        {
            if (manual) Toast(Loc.T("backup.noDestination"), Loc.T("backup.settings"), OpenSecurity);
            return false;
        }
        backupBusy = true;
        UpdateDrivePill();
        if (manual) Toast(Loc.T("backup.running"));
        string tmp = null, lastHash = null;
        bool ok = true, offline = false;
        try
        {
            SaveNow(true);
            var json = Store.Serialize(Book);
            lastHash = BackupPolicy.Hash(json);
            var name = Backup.NewName(DateTime.Now);
            var dir = Path.Combine(AppPaths.Temp, "backup");
            Directory.CreateDirectory(dir);
            tmp = Path.Combine(dir, name);
            bool videos = Cfg.BackupVideos;
            await Task.Run(() => Backup.Create(json, tmp, videos));   // encrypted before it touches the disk
            if (Cfg.BackupToFolder && !string.IsNullOrEmpty(Cfg.BackupFolder))
            {
                try
                {
                    var folder = Cfg.BackupFolder;
                    await Task.Run(() =>
                    {
                        Directory.CreateDirectory(folder);
                        File.Copy(tmp, Path.Combine(folder, name), true);
                        // retention: never fails the backup
                        try
                        {
                            foreach (var old in BackupPolicy.ToDelete(Directory.GetFiles(folder, "Scrapbook *" + Backup.Extension), BackupTime, DateTime.Now))
                                try { File.Delete(old); } catch (Exception de) { Store.Log("backup retention: " + de.Message); }
                        }
                        catch (Exception re) { Store.Log("backup retention: " + re.Message); }
                    });
                }
                catch (Exception e) { ok = false; Store.Log("backup to folder: " + e.Message); if (manual) Toast(Loc.F("backup.folderFailed", e.Message)); }
            }
            if (Cfg.BackupToDrive && GoogleDrive.Available && GoogleDrive.Connected)
            {
                try
                {
                    await GoogleDrive.UploadAsync(tmp, name, null, CancellationToken.None);
                    try
                    {
                        var all = await GoogleDrive.ListBackupsAsync(CancellationToken.None);
                        foreach (var old in BackupPolicy.ToDelete(all, f => f.Created.ToLocalTime(), DateTime.Now))
                            try { await GoogleDrive.DeleteAsync(old.Id); } catch (Exception de) { Store.Log("Drive retention: " + de.Message); }
                    }
                    catch (Exception re) { Store.Log("Drive retention: " + re.Message); }   // never fails the backup
                }
                catch (GoogleDriveException e)
                {
                    ok = false;
                    offline = e.Kind == DriveErrorKind.Offline;
                    Store.Log("backup to Drive: " + e.Kind + " " + e.Message);
                    if (manual || e.Kind == DriveErrorKind.NotConnected) Toast(DriveMessage(e), e.Kind == DriveErrorKind.NotConnected ? Loc.T("backup.settings") : null, e.Kind == DriveErrorKind.NotConnected ? OpenSecurity : null);
                }
            }
        }
        catch (Exception e) { ok = false; Store.Log("backup: " + e); if (manual) Toast(Loc.F("backup.failed", e.Message)); }
        finally
        {
            backupBusy = false;
            if (tmp != null) try { File.Delete(tmp); } catch { }
        }
        if (ok) { Cfg.LastBackupUtc = DateTime.UtcNow; Cfg.LastBackupHash = lastHash; Cfg.BackupPending = false; if (manual) Toast(Loc.T("backup.done")); }
        else if (!manual) Cfg.BackupPending = true;   // e.g. no internet: silently again later
        Cfg.Save();
        LastBackupResult = ok ? "ok" : offline ? "offline" : "failed";
        UpdateDrivePill();
        return ok;
    }

    public string LastBackupResult { get; private set; }

    static string DriveMessage(GoogleDriveException e) => e.Kind switch
    {
        DriveErrorKind.Offline => Loc.T("drive.offline"),
        DriveErrorKind.NotConnected => Loc.T("drive.notConnected"),
        DriveErrorKind.Denied => Loc.T("drive.denied"),
        DriveErrorKind.Cancelled => Loc.T("drive.cancelled"),
        _ => Loc.T("drive.failed")
    };

    /// <summary>On close: an automatic backup "when closing" runs before the app quits (in the background when going to the tray).</summary>
    bool BackupBeforeQuit()
    {
        if (backupDoneOnClose || backupBusy || !BackupDue(BackupPolicy.Trigger.Close)) return false;
        backupDoneOnClose = true;
        Dispatcher.BeginInvoke(async () =>
        {
            Toast(Loc.T("backup.beforeQuit"));
            try { await BackUpAsync(manual: false); } catch { }
            Close();
        });
        return true;
    }

    // =============================================================== restore
    public async void RestoreFromFile(string path = null)
    {
        if (path == null)
        {
            var d = new Microsoft.Win32.OpenFileDialog { Filter = Loc.T("backup.fileFilter") + "|*" + Backup.Extension, Title = Loc.T("backup.restoreTitle") };
            if (Cfg.BackupFolder is string f && Directory.Exists(f)) d.InitialDirectory = f;
            if (d.ShowDialog(this) != true) return;
            path = d.FileName;
        }
        await RestoreAsync(path);
    }

    public async Task<bool> RestoreAsync(string path)
    {
        Backup.Header h;
        try { h = Backup.ReadHeader(path); }
        catch (Exception e) { Store.Log("restore: " + e.Message); Toast(Loc.T("backup.notABackup")); return false; }
        var master = Backup.KnownMaster(h);
        if (master == null)
        {
            var text = Loc.F("backup.askPassword", h.Created.ToLocalTime().ToString("g", Loc.Culture)) + (h.Keys.Recovery != null ? "\n" + Loc.T("backup.orRecovery") : "");
            byte[] found = null;
            var pw = Dlg.AskPassword(this, Loc.T("backup.restoreTitle"), text, p =>
            {
                found = Backup.MasterFrom(h, p, false) ?? (h.Keys.Recovery != null ? Backup.MasterFrom(h, p, true) : null);
                return found != null;
            });
            if (pw == null) return false;
            master = found;
        }
        Backup.Opened b;
        try { b = await Task.Run(() => Backup.OpenBackup(path, master)); }
        catch (Exception e) { Store.Log("restore open: " + e.Message); Toast(Loc.T("backup.damaged")); return false; }
        using (b)
        {
            if (!Confirm(Loc.T("backup.confirmTitle"), Loc.F("backup.confirmText", h.Created.ToLocalTime().ToString("g", Loc.Culture), b.Pages, b.Cards), "mac.do.restore")) return false;
            SaveNow(true);
            var current = Store.Serialize(Book);
            try
            {
                Board.EndEdit();
                await Task.Run(() => Backup.Restore(b, current));
                Hist.Clear();
                Book = Store.Load();
                Navigate(Book.FindPage(Book.LastPage) ?? Book.AllPages.First());
                Board.Load(Cur);
                RebuildSide(); UpdateTopForce();
                Toast(Loc.T("backup.restored"), Loc.T("backup.showSafety"), () => Native.Open(Store.BackupDir));
                return true;
            }
            catch (Exception e) { Store.Log("restore: " + e); Toast(Loc.F("backup.failed", e.Message)); return false; }
        }
    }

    public async void RestoreFromDrive()
    {
        List<DriveFile> list;
        try { list = await GoogleDrive.ListBackupsAsync(CancellationToken.None); }
        catch (GoogleDriveException e) { Toast(DriveMessage(e)); return; }
        if (list.Count == 0) { Toast(Loc.T("drive.noBackups")); return; }
        var pick = PickDriveBackup(list);
        if (pick == null) return;
        var dir = Path.Combine(AppPaths.Temp, "backup"); Directory.CreateDirectory(dir);
        var dest = Path.Combine(dir, "download" + Backup.Extension);
        try
        {
            Toast(Loc.T("drive.downloading"));
            await GoogleDrive.DownloadAsync(pick.Id, dest, null, CancellationToken.None);
            await RestoreAsync(dest);
        }
        catch (GoogleDriveException e) { Toast(DriveMessage(e)); }
        finally { try { File.Delete(dest); } catch { } }
    }

    DriveFile PickDriveBackup(List<DriveFile> list)
    {
        var w = Dlg.Make(this, 420, out var sp);
        sp.Children.Add(Dlg.Title(Loc.T("drive.pickTitle")));
        DriveFile chosen = null;
        foreach (var f in list.Take(KeepBackups * 2))
        {
            var ff = f;
            var row = new Button { Style = U.S("MenuRow"), Margin = new Thickness(0, 6, 0, 0), Content = new DockPanel { Children = { new TextBlock { Text = Txt.Size(f.Size), Opacity = 0.7, Margin = new Thickness(12, 0, 0, 0) }, new TextBlock { Text = f.Created.ToLocalTime().ToString("f", Loc.Culture) } } } };
            DockPanel.SetDock((UIElement)((DockPanel)row.Content).Children[0], Dock.Right);
            row.Click += (s, e) => { chosen = ff; w.Close(); };
            sp.Children.Add(row);
        }
        sp.Children.Add(Dlg.Buttons(U.TextBtn(Loc.T("common.cancel"), null, () => w.Close())));
        w.ShowDialog();
        return chosen;
    }

    // =============================================================== encryption
    public void TurnEncryptionOn()
    {
        var np = Dlg.NewPassword(this, Loc.T("sec.onTitle"), Loc.T("sec.onText"), false);
        if (np == null) return;
        SaveNow(true);
        string code;
        try { code = Dlg.WithProgress(this, Loc.T("sec.saving"), _ => Vault.Enable(np.Value.password)); }
        catch (Exception e) { Store.Log("encrypt: " + e); Toast(Loc.F("sec.changeFailed", e.Message)); return; }
        Dlg.ShowRecoveryCode(this, code);   // before any file changes: the user has the code even if the next step is interrupted
        try { Dlg.WithProgress(this, Loc.T("sec.encrypting"), p => { Vault.Convert(p); return true; }); }
        catch (Exception e) { Store.Log("encrypt: " + e); Toast(Loc.F("sec.changeFailed", e.Message)); return; }
        SaveNow(true);
        Toast(Loc.T("sec.onDone"));
    }

    public void TurnEncryptionOff()
    {
        var pw = Dlg.AskPassword(this, Loc.T("sec.offTitle"), Loc.T("sec.offText"), Vault.CheckPassword);
        if (pw == null) return;
        SaveNow(true);
        try { Dlg.WithProgress(this, Loc.T("sec.decrypting"), p => Vault.Disable(pw, p)); }
        catch (Exception e) { Store.Log("decrypt: " + e); Toast(Loc.F("sec.changeFailed", e.Message)); return; }
        Toast(Loc.T("sec.offDone"));
    }

    public void ChangeNotebookPassword()
    {
        var np = Dlg.NewPassword(this, Loc.T("sec.changeTitle"), null, true, Vault.CheckPassword);
        if (np == null) return;
        bool ok = Dlg.WithProgress(this, Loc.T("sec.saving"), _ => Vault.ChangePassword(np.Value.current, np.Value.password));
        Toast(ok ? Loc.T("sec.passwordChanged") : Loc.T("sec.wrongPassword"));
    }

    public void SetBackupPassword()
    {
        var np = Dlg.NewPassword(this, Loc.T("backup.pwTitle"), Loc.T("backup.pwText"), false);
        if (np == null) return;
        Dlg.WithProgress(this, Loc.T("sec.saving"), _ => { BackupKeys.SetPassword(np.Value.password); return true; });
        Toast(Loc.T("backup.pwSet"));
    }

    public void OpenSecurity() => new SecurityWindow(this).ShowDialog();
}
