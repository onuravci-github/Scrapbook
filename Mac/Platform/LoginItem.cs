using System.Security;

namespace Scrapbook.Core;

/// <summary>"Start at login": a launch agent in the user's Library, written and removed only by this switch.</summary>
public static class LoginItem
{
    /// <summary>Tests: write the launch agent here instead of ~/Library/LaunchAgents.</summary>
    internal static string TestFolder { get; set; }

    static string Plist => Path.Combine(TestFolder ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "LaunchAgents"), AppPaths.Id + ".plist");

    static bool Allowed => TestFolder != null || OperatingSystem.IsMacOS() && !AppPaths.IsTest && !TestMode.Active;

    /// <summary>Runs from an Applications folder (not from the disk image or Downloads)?</summary>
    public static bool Installed => OperatingSystem.IsMacOS() && AppContext.BaseDirectory.Contains("/Applications/") && !AppContext.BaseDirectory.Contains("/AppTranslocation/");

    public static bool On => Allowed && File.Exists(Plist);

    /// <summary>"/Applications/Scrapbook.app", or null when not running from an app package.</summary>
    internal static string Bundle
    {
        get { var b = AppContext.BaseDirectory; int i = b.IndexOf(".app/", StringComparison.Ordinal); return i > 0 ? b[..(i + 4)] : null; }
    }

    // Opened through "open", like from the Dock: started directly, the app would be a launchd job, and launchd ends everything the
    // app has started (the update helper) together with it.
    static string Text => $"""
        <?xml version="1.0" encoding="UTF-8"?>
        <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
        <plist version="1.0"><dict>
          <key>Label</key><string>{AppPaths.Id}</string>
          <key>ProgramArguments</key><array><string>/usr/bin/open</string><string>-g</string><string>-a</string><string>{SecurityElement.Escape(Bundle ?? Environment.ProcessPath)}</string><string>--args</string><string>--tray</string></array>
          <key>RunAtLoad</key><true/>
          <key>AbandonProcessGroup</key><true/>
          <key>AssociatedBundleIdentifiers</key><string>{AppPaths.Id}</string>
        </dict></plist>

        """;

    /// <summary>
    /// Brings the login item to the setting, pointing at wherever the app is now (call it at every start: the app may have been
    /// moved). Does nothing in tests, and doesn't switch on for a copy outside Applications. True if the state is now as asked.
    /// </summary>
    /// <param name="byUser">The user has just pressed the switch: also takes back a "disabled" macOS remembers. At a start that
    /// decision, made in System Settings, stays untouched.</param>
    public static bool Set(bool on, bool byUser = false)
    {
        if (!Allowed) return false;
        try
        {
            if (!on) { if (File.Exists(Plist)) File.Delete(Plist); return true; }
            if (TestFolder == null && !Installed) return false;
            if (!File.Exists(Plist) || File.ReadAllText(Plist) != Text)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Plist));
                File.WriteAllText(Plist, Text);
            }
            if (byUser && TestFolder == null) Native.Tool("/bin/launchctl", 5000, "enable", $"gui/{Native.UserId}/{AppPaths.Id}");
            return true;
        }
        catch (Exception e) { Store.Log("login item: " + e.Message); return false; }
    }
}
