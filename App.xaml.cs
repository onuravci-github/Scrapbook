using System.Threading;

namespace Scrapbook;

public partial class App : Application
{
    Mutex single;
    EventWaitHandle wake, quit;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var args = e.Args;
        string Arg(params string[] names)
        {
            foreach (var name in names)
                if (args.FirstOrDefault(a => a.StartsWith("--" + name + "=", StringComparison.OrdinalIgnoreCase)) is string a) return a[(name.Length + 3)..].Trim('"');
            return null;
        }
        bool Flag(params string[] names) => args.Any(a => names.Any(n => a.Equals("--" + n, StringComparison.OrdinalIgnoreCase)));

        DispatcherUnhandledException += (s, ex) =>
        {
            Store.Log("ERROR: " + ex.Exception);
            ex.Handled = true;
            try { (MainWindow as MainWindow)?.Toast(Loc.F("app.unexpectedError", ex.Exception.Message)); } catch { }
#if LOCAL_TESTS
            if (TestRunner.Active) TestRunner.Fail("exception: " + ex.Exception.Message);
#endif
        };
        AppDomain.CurrentDomain.UnhandledException += (s, ex) => Store.Log("FATAL: " + ex.ExceptionObject);
        TaskScheduler.UnobservedTaskException += (s, ex) => { Store.Log("task: " + ex.Exception?.InnerException?.Message); ex.SetObserved(); };


        string test = null, selftest = null;
#if LOCAL_TESTS
        test = Arg("test");
        selftest = Arg("selftest");
#endif
        bool testing = test != null || selftest != null;
        if (testing) { Settings.ReadOnly = true; TestMode.Active = true; }

        if (!testing)
        {
            // restart after a language change: wait until the old process has exited (at most 15 s)
            if (Arg("after") is string after && int.TryParse(after, out var oldPid))
                try { using var old = System.Diagnostics.Process.GetProcessById(oldPid); old.WaitForExit(15000); } catch { }
            var id = AppPaths.InstanceName;
            single = new Mutex(true, id, out bool first);
            wake = new EventWaitHandle(false, EventResetMode.AutoReset, id + ".Wake");
            quit = new EventWaitHandle(false, EventResetMode.AutoReset, id + ".Quit");
            if (Flag("quit")) { if (!first) quit.Set(); Shutdown(); return; }
            if (!first) { wake.Set(); Shutdown(); return; }
            var q = new Thread(() => { if (quit.WaitOne()) Dispatcher.BeginInvoke(() => (MainWindow as MainWindow)?.Quit()); }) { IsBackground = true };
            q.Start();
            var t = new Thread(() =>
            {
                while (wake.WaitOne())
                    Dispatcher.BeginInvoke(() =>
                    {
                        (MainWindow as MainWindow)?.ShowFromTray();
                    });
            }) { IsBackground = true };
            t.Start();
        }

        // first run: copy the old %APPDATA%\Defter settings (only the real first instance; --quit and a second instance never do)
        if (!testing) AppPaths.Migrate();
        var cfg = testing ? new Settings { Max = false, W = 1500, H = 940, X = 40, Y = 30, Sound = false } : Settings.Load();
        Loc.Init(Arg("lang") ?? cfg.Language);
        Store.Init(Arg("data"));
        Store.Log("started " + string.Join(" ", args) + " · language " + Loc.Lang);
        if (Arg("theme") is string th) cfg.Theme = th;
        Theme.Apply(Theme.Find(cfg.Theme));
        Chime.Volume = cfg.ChimeVolume;
        Backdrop.Intensity = cfg.BgIntensity;

#if LOCAL_TESTS
        if (selftest != null)
        {
            Directory.CreateDirectory(selftest);
            int code = TestRunner.SelfTest(selftest);
            Shutdown(code);
            return;
        }
#endif

        // encrypted notebook: remembered key, otherwise the lock screen (closing it quits)
        Vault.CleanTemp();
        if (Vault.Enabled && !Vault.TryUnlockRemembered())
        {
            if (!LockWindow.Ask()) { Shutdown(); return; }
        }
        else if (Vault.NeedsConversion)
        {
            try { Vault.Convert(); } catch (Exception ex) { Store.Log("resume encryption change: " + ex.Message); }
        }

        var nb = Store.Load();
        var win = new MainWindow(cfg);
        MainWindow = win;
        win.StartHidden = Flag("tray") && cfg.Tray;
        if (!win.StartHidden) win.Show();
        win.Open(nb);
#if LOCAL_TESTS
        if (test != null) _ = TestRunner.Run(win, test, Arg("out") ?? Path.Combine(Store.Root, "test"));
#endif
    }

    protected override void OnExit(ExitEventArgs e)
    {
        Vault.CleanTemp();   // decrypted copies made for other programs
        base.OnExit(e);
    }

    /// <summary>Windows is shutting down or the user is signing out: write the notebook and settings to disk now.</summary>
    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        base.OnSessionEnding(e);
        try
        {
            Store.Log("session ending: " + e.ReasonSessionEnding);
            (MainWindow as MainWindow)?.SaveForShutdown();
        }
        catch (Exception ex) { Store.Log("save on session end: " + ex.Message); }
    }
}
