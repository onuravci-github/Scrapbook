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
    /// <summary>The items of the app's own menu by the key of their text.</summary>
    static readonly Dictionary<string, NativeMenuItem> menu = new();
    /// <summary>⌘ (Ctrl when the Mac version runs on Windows for the tests).</summary>
    internal static readonly Avalonia.Input.KeyModifiers Command = OperatingSystem.IsMacOS() ? Avalonia.Input.KeyModifiers.Meta : Avalonia.Input.KeyModifiers.Control;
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
        if (PlatformTests.TryEnd(args)) return 1;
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

        instance = id;
        int exit = Build().StartWithClassicDesktopLifetime(args.Where(a => !a.StartsWith("--")).ToArray(), ShutdownMode.OnExplicitShutdown);
        Finish(exit);
        return exit;
    }

    static string instance;
    static int finishing;

    /// <summary>
    /// The end, once everything is saved: opens the app again if that was asked for, tidies up and ends the process. Not through Avalonia:
    /// closing a window there waits without a limit for the thread that draws, and that one for the screen's next beat. On the test Mac the
    /// main thread of the finished test program was found waiting in just that last step (macOS' "sample").
    /// </summary>
    internal static void Finish(int exit)
    {
        if (Interlocked.Exchange(ref finishing, 1) != 0) return;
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
        Native.EndWithin(5000);
        Vault.CleanTemp();   // decrypted copies made for other programs
        SingleInstance.Release(instance);
        Native.EndProcess(exit);
    }

    public static AppBuilder Build() => WithFont(AppBuilder.Configure<MacApp>().UsePlatformDetect());

    /// <summary>The interface font (also for the pictures of the self-tests). Without it Avalonia takes Helvetica, which has no medium weights and cuts the dots of Ö, Ü and İ.</summary>
    internal static AppBuilder WithFont(AppBuilder b) => b.WithInterFont().With(new Avalonia.Media.FontManagerOptions { DefaultFamilyName = "fonts:Inter#Inter" });

    /// <summary>Opens the app again once this process is done (after a language change).</summary>
    public static void RestartOnExit(List<string> arguments) => restart = arguments.ToArray();

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
        // the app's menu at the top left of the screen: Avalonia reads it now and ignores a later one (the texts follow in Prepare)
        NativeMenuItem Entry(string key, Action<MainWindow> act) { var i = menu[key] = new NativeMenuItem("…"); i.Click += (_, _) => { if (main != null) { main.ShowFromTray(); act(main); } }; return i; }
        var about = Entry("mac.menu.about", w => w.ShowAbout());
        var settings = Entry("mac.menu.settings", w => w.OpenSettingsPublic()); settings.Gesture = new(Avalonia.Input.Key.OemComma, Command);
        var all = new NativeMenu { about, new NativeMenuItemSeparator(), settings };
        if (MacUpdate.CanUpdate) all.Add(Entry("mac.menu.updates", w => w.CheckForUpdates(manual: true)));
        NativeMenu.SetMenu(this, all);
        Mouse.Init();
        // WPF turns and scales around the top left corner unless told otherwise
        Visual.RenderTransformOriginProperty.OverrideDefaultValue<Control>(Avalonia.RelativePoint.TopLeft);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        base.OnFrameworkInitializationCompleted();
        if (ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime life) return;
#if LOCAL_TESTS
        if (InsteadOfStart != null) { life.ShutdownMode = ShutdownMode.OnExplicitShutdown; Avalonia.Threading.Dispatcher.UIThread.Post(InsteadOfStart, Avalonia.Threading.DispatcherPriority.Background); return; }
#endif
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
            Native.EndWithin(6000);
        };
        // only once the message loop runs: the lock screen waits for an answer
        Avalonia.Threading.Dispatcher.UIThread.Post(Start);
        if (TryGetFeature(typeof(IActivatableLifetime)) is IActivatableLifetime act)
            act.Activated += (_, e) => { if (e.Kind == ActivationKind.Reopen) main?.ShowFromTray(); };   // click on the Dock icon
    }

#if LOCAL_TESTS
    /// <summary>The tests with macOS' real windows and menus (PlatformTests) run in the app itself, in place of its start.</summary>
    internal static Action InsteadOfStart;
#endif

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

    /// <summary>Avalonia adds Services, Hide, Hide Others, Show All and Quit to the same menu, always in English: found once, then named like the rest.</summary>
    static void NameMenu()
    {
        foreach (var i in NativeMenu.GetMenu(Current).Items.OfType<NativeMenuItem>())
        {
            var key = i.Header switch { "Services" => "mac.menu.services", "Hide Others" => "mac.menu.hideOthers", "Show All" => "mac.menu.showAll", "Quit" => "mac.menu.quit", _ => i.Header == "Hide " + Current.Name ? "mac.menu.hide" : null };
            if (key == null || !menu.TryAdd(key, i)) continue;
            if (key == "mac.menu.hideOthers") i.Gesture = new(Avalonia.Input.Key.H, Avalonia.Input.KeyModifiers.Meta | Avalonia.Input.KeyModifiers.Alt);   // Avalonia gives it ⌥⌘Q
        }
        foreach (var (key, i) in menu) i.Header = Loc.T(key);
    }

    /// <summary>Language, folders and look (also used by the self-tests).</summary>
    internal static void Prepare(Settings cfg, string lang, string data, string theme)
    {
        Loc.Init(lang ?? cfg.Language);
        foreach (var (k, t) in new[] { ("Cut", "mac.cut"), ("Copy", "ctx.copy"), ("Paste", "ctx.paste") }) Current.Resources["Text." + k] = Loc.T(t);
        NameMenu();
        Store.Init(data);
        Store.Log("started " + string.Join(" ", args) + " · language " + Loc.Lang);
        if (theme != null) cfg.Theme = theme;
        Theme.Apply(Theme.Find(cfg.Theme));
        Chime.Volume = cfg.ChimeVolume;
        Backdrop.Intensity = cfg.BgIntensity;
    }

    internal static WindowIcon Icon(string asset) { using var s = AssetLoader.Open(new Uri("avares://Scrapbook/Assets/" + asset)); return new WindowIcon(s); }
}
