#if !MAC
using Microsoft.Win32;
using WF = System.Windows.Forms;
#endif

namespace Scrapbook;

/// <summary>Tray icon, background reminders, starting with Windows. The Mac's own parts (menu bar icon, login item): Mac\MainWindow.Mac.cs.</summary>
public sealed partial class MainWindow
{
#if !MAC
    WF.NotifyIcon tray;
#endif
    System.Windows.Threading.DispatcherTimer alarmTimer;
    public bool ReallyQuit;
    public bool StartHidden;
    bool shownOnce;

    void InitBackground()
    {
        alarmTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
        alarmTimer.Tick += (s, e) => CheckAlarms();
        alarmTimer.Start();
        Dispatcher.BeginInvoke(CheckAlarms, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        if (TestMode.Active) return;
#if MAC
        BuildTray();
#else
        tray = new WF.NotifyIcon { Text = Loc.T("app.name"), Visible = true };
        try { tray.Icon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath); } catch { }
        tray.DoubleClick += (s, e) => ShowFromTray();
        tray.MouseClick += (s, e) => { if (e.Button == WF.MouseButtons.Left) ShowFromTray(); };
        var menu = new WF.ContextMenuStrip { ShowImageMargin = false, Font = new System.Drawing.Font("Segoe UI", 10f) };
        menu.Renderer = new WF.ToolStripProfessionalRenderer(new TrayColors());
        menu.ForeColor = System.Drawing.Color.FromArgb(232, 234, 240);
        menu.Items.Add(Loc.T("tray.open"), null, (s, e) => ShowFromTray());
        menu.Items.Add(Loc.T("tray.today"), null, (s, e) => { ShowFromTray(); OpenDay(DateTime.Today); });
        menu.Items.Add(Loc.T("tray.reminders"), null, (s, e) => { ShowFromTray(); SetSideView("remind"); });
        menu.Items.Add(new WF.ToolStripSeparator());
        // Creaps Hub: opens it, or (not installed yet) shows the window so the install progress toasts are visible
        menu.Items.Add(Loc.T("tray.hub"), null, (s, e) => { if (!Creaps.Updates.CreapsLinks.HubInstalled) ShowFromTray(); HubClicked(); });
        menu.Items.Add(new WF.ToolStripSeparator());
        menu.Items.Add(Loc.T("tray.quit"), null, (s, e) => Quit());
        tray.ContextMenuStrip = menu;
#endif
        ApplyAutoStart();
        if (StartHidden) Dispatcher.BeginInvoke(async () => { await Task.Delay(3000); if (!IsVisible) Native.TrimMemory(); }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        ContentRendered += (s, e) =>
        {
            if (shownOnce) return;
            shownOnce = true;
            if (StartHidden && Cur != null) Board.Load(Cur);   // no layout was done when started hidden
        };
    }

#if !MAC
    sealed class TrayColors : WF.ProfessionalColorTable
    {
        static readonly System.Drawing.Color Bg = System.Drawing.Color.FromArgb(36, 40, 51), Hi = System.Drawing.Color.FromArgb(53, 62, 82);
        public override System.Drawing.Color ToolStripDropDownBackground => Bg;
        public override System.Drawing.Color MenuBorder => System.Drawing.Color.FromArgb(58, 64, 80);
        public override System.Drawing.Color MenuItemSelected => Hi;
        public override System.Drawing.Color MenuItemBorder => Hi;
        public override System.Drawing.Color MenuItemSelectedGradientBegin => Hi;
        public override System.Drawing.Color MenuItemSelectedGradientEnd => Hi;
        public override System.Drawing.Color SeparatorDark => System.Drawing.Color.FromArgb(58, 64, 80);
        public override System.Drawing.Color SeparatorLight => Bg;
        public override System.Drawing.Color ImageMarginGradientBegin => Bg;
        public override System.Drawing.Color ImageMarginGradientMiddle => Bg;
        public override System.Drawing.Color ImageMarginGradientEnd => Bg;
    }
#endif

    public void ShowFromTray()
    {
#if MAC
        KeepShown();
#endif
        if (!IsVisible) Show();
        if (WindowState == WindowState.Minimized) WindowState = Cfg.Max ? WindowState.Maximized : WindowState.Normal;
        Activate();
        Topmost = true; Topmost = false;
        Board.RefreshMotion();
    }

    /// <summary>Close button: hides to the tray (really closes if the setting is off or Quit was chosen).</summary>
    bool HideInsteadOfClose()
    {
        if (ReallyQuit || TestMode.Active || !Cfg.Tray || tray == null) return false;
        Board.EndEdit();
        EnterBackground();
        if (previewCol.Width.Value > 0 || web != null) ClosePreview();   // don't let WebView2 hold memory while in the tray
        SaveNow(false);
        Cfg.Max = WindowState == WindowState.Maximized;
        if (WindowState == WindowState.Normal) { Cfg.X = Left; Cfg.Y = Top; Cfg.W = Width; Cfg.H = Height; }
        Cfg.Save();
        Hide();
        // regular backups: also when going to the tray (only if something changed)
        if (BackupDue(BackupPolicy.Trigger.Close)) _ = BackUpAsync(manual: false);
        Dispatcher.BeginInvoke(async () => { await Task.Delay(1500); if (!IsVisible) Native.TrimMemory(); }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        if (!Cfg.TrayHintShown)
        {
            Cfg.TrayHintShown = true; Cfg.Save();
            AlarmToast.Show(Loc.T("tray.hint.when"), Loc.T("tray.hint.title"), Loc.T("tray.hint.sub"), false, false, autoCloseSeconds: 10);
        }
        return true;
    }

    public void Quit()
    {
        ReallyQuit = true;
        Close();
    }

    /// <summary>
    /// Minimized or hidden in the tray: pause sound and video and stop everything that redraws
    /// (animated backgrounds stop by themselves when the window is not visible). Reminders keep running.
    /// </summary>
    public void EnterBackground()
    {
        if (Player.CurrentId != null && Player.IsPlaying(Player.CurrentId)) Player.Pause();
        foreach (var v in Board.Cards.OfType<VideoCard>()) v.Pause();
        Board.StopAnimations();
        Board.RefreshMotion();
        Store.Log("background: media paused, animations stopped");
    }

    /// <summary>On Windows shutdown: end editing, write the notebook and settings synchronously, close without hiding to the tray.</summary>
    public void SaveForShutdown()
    {
        ReallyQuit = true;
        backupDoneOnClose = true;   // no backup while Windows shuts down
        try { Board.EndEdit(); } catch { }
        try { foreach (var v in Board.Cards.OfType<AudioCard>().Where(a => a.Recording).ToList()) v.StopRecording(); } catch { }
        SaveNow(true);
        if (IsVisible)
        {
            Cfg.Max = WindowState == WindowState.Maximized;
            if (WindowState == WindowState.Normal) { Cfg.X = Left; Cfg.Y = Top; Cfg.W = Width; Cfg.H = Height; }
        }
        Cfg.ShowMap = BoardView.ShowMap;
        Cfg.Save();
    }

    void DisposeTray()
    {
        alarmTimer?.Stop();
        AlarmToast.CloseAll();
        UpdateToast.CloseCurrent();
        if (tray != null) { HideTray(); tray.Dispose(); tray = null; }
    }

    // =============================================================== reminders
    public void CheckAlarms()
    {
        if (Book == null) return;
        var now = DateTime.Now;
        var due = Reminders.Due(Book, now);
        if (due.Count == 0) return;
        int shown = 0;
        foreach (var (page, it) in due)
        {
            var when = it.Remind.Value;
            bool repeat = it.Repeat != null;
            Reminders.Fired(it, now);
            // don't pile up long-missed ones: at most 4 notifications
            if (shown++ < 4)
            {
                try { Ring(page, it, when, repeat, shown == 1); }
                catch (Exception ex) { Store.Log("toast: " + ex); ShowFromTray(); Toast("⏰ " + it.Summary(), Loc.T("common.go"), () => Navigate(page, it.Id)); }
            }
            Board.ViewOf(it.Id)?.Sync();
        }
        if (due.Any(d => d.page == Cur)) Hist.Commit(Cur);
        Changed();
    }

    void Ring(Page page, Item it, DateTime when, bool repeat, bool sound)
    {
        var sec = Book.SectionOf(page);
        var late = (DateTime.Now - when).TotalMinutes > 2 ? " " + Loc.T("alarm.missed") : "";
        var t = AlarmToast.Show(Reminders.When(when, DateTime.Now) + late, it.Summary(), (sec?.Name ?? "") + " › " + page.Title, repeat, sound && Cfg.Sound);
        t.OpenClicked += () => { ShowFromTray(); Navigate(page, it.Id); };
        t.SnoozeClicked += () =>
        {
            it.Remind = DateTime.Now.AddMinutes(10);
            it.RemindDone = false;
            Board.ViewOf(it.Id)?.Sync();
            Hist.Forget(page);
            Changed();
        };
        LastAlarm = it.Summary();
    }

    public string LastAlarm { get; private set; }

    /// <summary>Hook used by tests: close the preview (releases WebView2).</summary>
    public void ClosePreviewPublic() => ClosePreview();

#if !MAC
    void HideTray() => tray.Visible = false;

    // =============================================================== start with Windows
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    const string RunValue = AppPaths.Id;

    /// <summary>
    /// Writes/deletes the HKCU\...\Run\Creaps.Scrapbook value according to the setting (pointing at wherever the exe runs from).
    /// The registry is not touched in test mode or when CREAPS_DATA_DIR is set.
    /// </summary>
    public void ApplyAutoStart()
    {
        try
        {
            var exe = Environment.ProcessPath;
            if (TestMode.Active || AppPaths.IsTest || exe == null) return;
            var want = $"\"{exe}\" --tray";
            using var k = Registry.CurrentUser.CreateSubKey(RunKey);
            if (Cfg.AutoStart) { if (k.GetValue(RunValue) as string != want) k.SetValue(RunValue, want); }
            else if (k.GetValue(RunValue) != null) k.DeleteValue(RunValue, false);
        }
        catch (Exception e) { Store.Log("autostart entry: " + e.Message); }
    }
#endif
}
