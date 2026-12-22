using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;

namespace Scrapbook;

/// <summary>Start-up on a Mac: the same steps as App.xaml.cs on Windows.</summary>
public partial class MacApp : Application
{
    static string[] args = Array.Empty<string>();
    static string[] restart;
    static MainWindow main;
    static NativeMenuItem menuSettings, menuHelp;
    /// <summary>The app is already on its way out.</summary>
    internal static bool Ending;

    static string Arg(string name) => args.FirstOrDefault(a => a.StartsWith("--" + name + "=", StringComparison.OrdinalIgnoreCase)) is string a ? a[(name.Length + 3)..].Trim('"') : null;
    static bool Flag(string name) => args.Any(a => a.Equals("--" + name, StringComparison.OrdinalIgnoreCase));

    [STAThread]
    static int Main(string[] argv)
    {
        args = argv;
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Store.Log("FATAL: " + e.ExceptionObject);
        TaskScheduler.UnobservedTaskException += (_, e) => { Store.Log("task: " + e.Exception?.InnerException?.Message); e.SetObserved(); };
#if LOCAL_TESTS
        if (PlatformTests.TryRun(args, out int answer)) return answer;
        if (MacTests.TryRun(args, out int code)) return code;
#endif
        // restart after a language change: wait until the old process has exited (at most 15 s)
        if (Arg("after") is string after && int.TryParse(after, out var oldPid))
            try { using var old = System.Diagnostics.Process.GetProcessById(oldPid); old.WaitForExit(15000); } catch { }
        var id = AppPaths.InstanceName;
        void Ui(Action a) => Avalonia.Threading.Dispatcher.UIThread.Post(a);
        if (Flag("quit")) { SingleInstance.Signal(id, true); return 0; }
        if (!SingleInstance.TryBecomeFirst(id, () => Ui(() => main?.ShowFromTray()), () => Ui(() => main?.Quit()))) { SingleInstance.Signal(id, false); return 0; }

        int exit = Build().StartWithClassicDesktopLifetime(args.Where(a => !a.StartsWith("--")).ToArray(), ShutdownMode.OnExplicitShutdown);
        if (restart != null && Environment.ProcessPath is string exe)
        {
            var next = restart.Where(a => !a.StartsWith("--after=", StringComparison.OrdinalIgnoreCase)).Append("--after=" + Environment.ProcessId).ToArray();
            try
            {
                if (OperatingSystem.IsMacOS()) Native.SpawnDetached(exe, next);
                else System.Diagnostics.Process.Start(exe, next);
            }
            catch (Exception e) { Store.Log("restart: " + e.Message); }
        }
        // everything is saved; tidying up must never keep the app (and with it an update or the Mac's shutdown) waiting
        new Thread(() => { Thread.Sleep(5000); Store.Log("quit: ended the hard way"); System.Diagnostics.Process.GetCurrentProcess().Kill(); }) { IsBackground = true }.Start();
        Vault.CleanTemp();   // decrypted copies made for other programs
        SingleInstance.Release(id);
        return exit;
    }

    public static AppBuilder Build() => AppBuilder.Configure<MacApp>().UsePlatformDetect();

    /// <summary>Opens the app again once this process is done (after a language change).</summary>
    public static void RestartOnExit(List<string> arguments) => restart = arguments.ToArray();

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
        // the app's menu at the top left of the screen: Avalonia reads it now and ignores a later one (the texts follow in Prepare)
        NativeMenuItem Entry(Action<MainWindow> act) { var i = new NativeMenuItem("…"); i.Click += (_, _) => { if (main != null) { main.ShowFromTray(); act(main); } }; return i; }
        menuSettings = Entry(w => w.OpenSettingsPublic()); menuHelp = Entry(w => w.ShowHelpPublic());
        NativeMenu.SetMenu(this, new NativeMenu { menuSettings, menuHelp });
        Mouse.Init();
        // WPF turns and scales around the top left corner unless told otherwise
        Visual.RenderTransformOriginProperty.OverrideDefaultValue<Control>(Avalonia.RelativePoint.TopLeft);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        base.OnFrameworkInitializationCompleted();
        if (ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime life) return;
        Avalonia.Threading.Dispatcher.UIThread.UnhandledException += (_, e) =>
        {
            Store.Log("ERROR: " + e.Exception);
            e.Handled = true;
            try { main?.Toast(Loc.F("app.unexpectedError", e.Exception.Message)); } catch { }
        };
        // "Quit" in the app menu and the Dock, log-out and shutdown of the Mac: save now and never hold them up
        life.ShutdownRequested += (_, _) =>
        {
            Ending = true;
            try { main?.SaveForShutdown(); } catch (Exception e) { Store.Log("save on quit: " + e.Message); }
        };
        // only once the message loop runs: the lock screen waits for an answer
        Avalonia.Threading.Dispatcher.UIThread.Post(Start);
        if (TryGetFeature(typeof(IActivatableLifetime)) is IActivatableLifetime act)
            act.Activated += (_, e) => { if (e.Kind == ActivationKind.Reopen) main?.ShowFromTray(); };   // click on the Dock icon
    }

    static void Start()
    {
        AppPaths.Migrate();
        Native.KeepTimersOnTime();
        var cfg = Settings.Load();
        Prepare(cfg, Arg("lang"), Arg("data"), Arg("theme"));

        // encrypted notebook: remembered key, otherwise the lock screen (closing it quits)
        Vault.CleanTemp();
        if (Vault.Enabled && !Vault.TryUnlockRemembered())
        {
            if (!LockWindow.Ask()) { Current.Shutdown(); return; }
        }
        else if (Vault.NeedsConversion)
        {
            try { Vault.Convert(); } catch (Exception e) { Store.Log("resume encryption change: " + e.Message); }
        }
        var nb = Store.Load();
        main = new MainWindow(cfg) { StartHidden = Flag("tray") && cfg.Tray };
        if (!main.StartHidden) main.Show();
        main.Open(nb);
    }

    /// <summary>Language, folders and look (also used by the self-tests).</summary>
    internal static void Prepare(Settings cfg, string lang, string data, string theme)
    {
        Loc.Init(lang ?? cfg.Language);
        foreach (var (k, t) in new[] { ("Cut", "mac.cut"), ("Copy", "ctx.copy"), ("Paste", "ctx.paste") }) Current.Resources["Text." + k] = Loc.T(t);
        (menuSettings.Header, menuHelp.Header) = (Loc.T("mac.menu.settings"), Loc.T("help.title"));
        Store.Init(data);
        Store.Log("started " + string.Join(" ", args) + " · language " + Loc.Lang);
        if (theme != null) cfg.Theme = theme;
        Theme.Apply(Theme.Find(cfg.Theme));
        Chime.Volume = cfg.ChimeVolume;
        Backdrop.Intensity = cfg.BgIntensity;
    }

    internal static WindowIcon Icon(string asset) { using var s = AssetLoader.Open(new Uri("avares://Scrapbook/Assets/" + asset)); return new WindowIcon(s); }
}
