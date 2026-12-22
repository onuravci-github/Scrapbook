namespace Scrapbook.Core;

/// <summary>
/// The app's folders. Settings live in %APPDATA%\Creaps\Scrapbook, cache/logs in %LOCALAPPDATA%\Creaps\Scrapbook.
/// If CREAPS_DATA_DIR is set (tests), everything goes there: no migration, no autostart entry.
/// The notebook itself (the user's document) stays in Documents\Defter (legacy install of the older Defter app) or Documents\Scrapbook.
/// On a Mac: ~/Library/Application Support/Creaps/Scrapbook, ~/Library/Caches/Creaps.Scrapbook and ~/Documents/Scrapbook.
/// </summary>
public static class AppPaths
{
    public const string Id = "Creaps.Scrapbook";
    public const string Name = "Scrapbook";

    static readonly string testDir = Environment.GetEnvironmentVariable("CREAPS_DATA_DIR");
    public static bool IsTest => !string.IsNullOrWhiteSpace(testDir);

    static string Roaming => Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
#if !MAC
    static string Local => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
#endif
    static string Docs => Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);

    /// <summary>Settings (settings.json).</summary>
    public static string Data => IsTest ? Path.GetFullPath(testDir) : Path.Combine(Roaming, "Creaps", Name);
    /// <summary>Cache: WebView2, logs.</summary>
#if MAC
    public static string Cache => IsTest ? Path.Combine(Data, "cache") : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "Caches", Id);
#else
    public static string Cache => IsTest ? Path.Combine(Data, "cache") : Path.Combine(Local, "Creaps", Name);
#endif
    public static string Logs => Path.Combine(Cache, "logs");
    /// <summary>Temporary files (intermediate audio recording file, etc.).</summary>
    public static string Temp => IsTest ? Path.Combine(Data, "temp") : Path.Combine(Path.GetTempPath(), Id);

    /// <summary>Settings folder of the older Defter app (%APPDATA%\Defter); copied once on first run.</summary>
    public static string LegacyData => Path.Combine(Roaming, LegacyNames.AppFolder);

    /// <summary>Notebook folder of the older Defter app (Documents\Defter; in test mode &lt;data&gt;\Defter).</summary>
    public static string LegacyNotebook => IsTest ? Path.Combine(Data, LegacyNames.AppFolder) : Path.Combine(Docs, LegacyNames.AppFolder);

    /// <summary>Default location of the notebook (the user's document).</summary>
    public static string DefaultNotebook
    {
        get
        {
            var dir = IsTest ? Path.Combine(Data, "Notebook") : Path.Combine(Docs, Name);
            // First run after Defter: copy Documents\Defter to Documents\Scrapbook with the new names (the old folder stays).
            try
            {
                if (!File.Exists(Path.Combine(dir, "notebook.json")) && !LegacyNames.HasOldNotebook(dir) && LegacyNames.HasOldNotebook(LegacyNotebook))
                {
                    LegacyNames.CopyNotebook(LegacyNotebook, dir);
                    Store.Log("copied legacy notebook: " + LegacyNotebook + " → " + dir);
                }
            }
            catch (Exception e) { Store.Log("notebook migration: " + e.Message); }
            return dir;
        }
    }

    /// <summary>Name of the single-instance lock (unique per test folder when one is given, so it never clashes with the real app).</summary>
    public static string InstanceName => IsTest ? Id + "." + Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(System.Text.Encoding.UTF8.GetBytes(Data.ToLowerInvariant())))[..10] : Id;

    /// <summary>First run: if the new settings folder does not exist, copy the legacy %APPDATA%\Defter folder (the old one is not deleted).</summary>
    public static void Migrate()
    {
        if (IsTest) return;
        try
        {
            if (CopyIfMissing(LegacyData, Data)) Store.Log("copied legacy settings: " + LegacyData + " → " + Data);
        }
        catch (Exception e) { Store.Log("settings migration: " + e.Message); }
    }

    /// <summary>Copies the source if the target does not exist and the source does (the source is left untouched). True if it copied.</summary>
    public static bool CopyIfMissing(string from, string to)
    {
        if (Directory.Exists(to) || !Directory.Exists(from)) return false;
        CopyDir(from, to);
        return true;
    }

    static void CopyDir(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var f in Directory.GetFiles(from)) File.Copy(f, Path.Combine(to, Path.GetFileName(f)), false);
        foreach (var d in Directory.GetDirectories(from)) CopyDir(d, Path.Combine(to, Path.GetFileName(d)));
    }
}
