namespace Scrapbook.Core;

/// <summary>
/// The ONLY place where names from the older "Defter" app live. Scrapbook replaced Defter; on first load
/// old data is copied (never moved or deleted) and converted to the English names below.
/// Old name → new name. Do not use these anywhere else.
/// </summary>
public static class LegacyNames
{
    // ---- folders and files ------------------------------------------------------------------
    /// <summary>Old app folder name: %APPDATA%\Defter (settings) and Documents\Defter (notebook).</summary>
    public const string AppFolder = "Defter";
    public const string SettingsFile = "ayarlar.json";      // → settings.json
    public const string NotebookFile = "defter.json";       // → notebook.json
    public const string MediaDir = "medya";                 // → media
    public const string BackupDir = "yedek";                // → backups
    public const string BackupPrefix = "defter-";           // backups\defter-2026-12-19.json → notebook-2026-12-19.json
    public const string CorruptPrefix = "bozuk-";           // backups\bozuk-*.json → corrupt-*.json

    // ---- ids stored in the notebook and in settings ----------------------------------------
    /// <summary>Theme ids (Settings.Theme).</summary>
    public static readonly IReadOnlyDictionary<string, string> Themes = new Dictionary<string, string>
    {
        ["gece"] = "night", ["deri"] = "detective", ["gok"] = "sky", ["kraft"] = "collage", ["mor"] = "stardust", ["tahta"] = "chalkboard",
    };

    /// <summary>Backdrop ids (Page.Bg, Settings.NewPageBg).</summary>
    public static readonly IReadOnlyDictionary<string, string> Backdrops = new Dictionary<string, string>
    {
        ["krem"] = "cream", ["beyaz"] = "white", ["gri"] = "graphite", ["gul"] = "rose", ["nane"] = "mint", ["lacivert"] = "navy", ["kara"] = "charcoal",
        ["gokyuzu"] = "sky", ["gunbatimi"] = "sunset", ["yildiz"] = "starryNight", ["deniz"] = "sea", ["sonbahar"] = "autumn",
        ["eski"] = "oldPaper", ["mantar"] = "cork", ["tahta"] = "chalkboard",
    };

    /// <summary>Diary mood ids (Page.Mood).</summary>
    public static readonly IReadOnlyDictionary<string, string> Moods = new Dictionary<string, string>
    {
        ["harika"] = "great", ["iyi"] = "good", ["idare"] = "soSo", ["yorgun"] = "tired", ["uzgun"] = "sad", ["kizgin"] = "angry", ["asik"] = "loved",
    };

    public static string Theme(string id) => Map(Themes, id);
    public static string Backdrop(string id) => Map(Backdrops, id);
    public static string Mood(string id) => Map(Moods, id);
    static string Map(IReadOnlyDictionary<string, string> m, string id) => id != null && m.TryGetValue(id, out var n) ? n : id;

    // ---- notebook folder ---------------------------------------------------------------------
    /// <summary>Is there an old-layout notebook (defter.json) in this folder?</summary>
    public static bool HasOldNotebook(string dir) => File.Exists(Path.Combine(dir, NotebookFile));

    /// <summary>
    /// Copies an old-layout notebook folder to <paramref name="dst"/> with the new names
    /// (defter.json → notebook.json, medya → media, yedek → backups, defter-/bozuk- → notebook-/corrupt-).
    /// <paramref name="dst"/> may equal <paramref name="src"/> (in-place: new names are added next to the old ones).
    /// Never overwrites and never deletes anything. Ids inside the JSON are converted when it is loaded.
    /// </summary>
    public static void CopyNotebook(string src, string dst)
    {
        bool inPlace = string.Equals(Path.GetFullPath(src).TrimEnd(Path.DirectorySeparatorChar), Path.GetFullPath(dst).TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase);
        Directory.CreateDirectory(dst);
        foreach (var f in Directory.GetFiles(src))
        {
            var name = Path.GetFileName(f);
            if (name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)) continue;
            var to = name.StartsWith(NotebookFile, StringComparison.OrdinalIgnoreCase) ? "notebook.json" + name[NotebookFile.Length..] : name;
            if (inPlace && to == name) continue;
            CopyFile(f, Path.Combine(dst, to));
        }
        foreach (var d in Directory.GetDirectories(src))
        {
            var name = Path.GetFileName(d);
            var to = name.Equals(MediaDir, StringComparison.OrdinalIgnoreCase) ? "media" : name.Equals(BackupDir, StringComparison.OrdinalIgnoreCase) ? "backups" : name;
            if (inPlace && to == name) continue;
            CopyDir(d, Path.Combine(dst, to), to == "backups");
        }
    }

    static void CopyDir(string from, string to, bool backups)
    {
        Directory.CreateDirectory(to);
        foreach (var f in Directory.GetFiles(from))
        {
            var name = Path.GetFileName(f);
            if (backups)
            {
                if (name.StartsWith(BackupPrefix, StringComparison.OrdinalIgnoreCase)) name = "notebook-" + name[BackupPrefix.Length..];
                else if (name.StartsWith(CorruptPrefix, StringComparison.OrdinalIgnoreCase)) name = "corrupt-" + name[CorruptPrefix.Length..];
            }
            CopyFile(f, Path.Combine(to, name));
        }
        foreach (var d in Directory.GetDirectories(from)) CopyDir(d, Path.Combine(to, Path.GetFileName(d)), false);
    }

    static void CopyFile(string from, string to)
    {
        if (!File.Exists(to)) File.Copy(from, to, false);
    }
}
