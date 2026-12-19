using System.Security.Cryptography;
using System.Text.Json;

namespace Scrapbook.Core;

/// <summary>
/// On-disk layout of the notebook: notebook.json + media\ + backups\. An old-layout folder from the Defter app
/// is converted on Init (copied, see <see cref="LegacyNames"/>).
/// Writes are atomic (temp file → replace).
/// </summary>
public static class Store
{
    public static string Root { get; private set; }
    public static string MediaDir => Path.Combine(Root, "media");
    public static string BackupDir => Path.Combine(Root, "backups");
    public const string BackupPrefix = "notebook-";
    public static string DataFile => Path.Combine(Root, "notebook.json");
    public static string AppDataDir => AppPaths.Data;
    public static string LogFile => Path.Combine(AppPaths.Logs, "scrapbook.log");

    /// <summary>Size limit for copying files into the notebook (bytes, 300 MB). Larger videos/files are linked in place instead.</summary>
    public const long CopyLimit = 300L * 1024 * 1024;

    public static void Init(string root)
    {
        Root = root ?? AppPaths.DefaultNotebook;
        // an old-layout Defter folder given directly: add the new names next to the old ones (see LegacyNames)
        try
        {
            if (!File.Exists(Path.Combine(Root, "notebook.json")) && LegacyNames.HasOldNotebook(Root))
            {
                LegacyNames.CopyNotebook(Root, Root);
                Log("converted legacy notebook layout in place: " + Root);
            }
        }
        catch (Exception e) { Log("notebook layout migration: " + e.Message); }
        Directory.CreateDirectory(Root);
        Directory.CreateDirectory(MediaDir);
        Directory.CreateDirectory(BackupDir);
        Vault.Load();
    }

    public static void Log(string s)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(LogFile));
            File.AppendAllText(LogFile, $"{DateTime.Now:HH:mm:ss.fff} {s}\n");
        }
        catch { }
    }

    public static Notebook Load()
    {
        foreach (var f in new[] { DataFile, DataFile + ".bak" })
        {
            try
            {
                if (!File.Exists(f)) continue;
                var nb = JsonSerializer.Deserialize<Notebook>(Vault.ReadNotebookFile(f), Json.Opt);
                if (nb?.Sections == null) continue;
                Normalize(nb);
                if (f != DataFile) Log("main file unreadable, used .bak");
                return nb;
            }
            catch (UnauthorizedAccessException) { throw; }   // locked: never fall back to an empty notebook
            catch (Exception e) { Log("load error " + f + ": " + e.Message); }
        }
        if (File.Exists(DataFile))
        {
            // don't overwrite the corrupt file: keep a copy
            try { File.Copy(DataFile, Path.Combine(BackupDir, $"corrupt-{DateTime.Now:yyyyMMdd-HHmmss}.json"), true); } catch { }
        }
        var d = Notebook.Default();
        return d;
    }

    static void Normalize(Notebook nb)
    {
        nb.Trash ??= new();
        if (nb.Sections.Count == 0) nb.Sections.Add(new Section { Name = Loc.T("section.general") });
        var ids = new HashSet<string>();
        foreach (var s in nb.Sections)
        {
            s.Pages ??= new();
            if (s.Pages.Count == 0) s.Pages.Add(new Page());
            foreach (var p in s.Pages)
            {
                p.Items ??= new();
                // ids from the older Defter app → English ids
                p.Bg = LegacyNames.Backdrop(p.Bg);
                p.Mood = LegacyNames.Mood(p.Mood);
                // defaults of an older version (never chosen by the user) → follow the theme
                if (p.Bg == "cream" && p.Paper == "lines" && p.Spiral == true) { p.Bg = null; p.Paper = null; p.Spiral = null; }
                p.Items.RemoveAll(i => i == null);
                if (p.Zoom is <= 0 or > 8 || double.IsNaN(p.Zoom)) p.Zoom = 1;
                foreach (var i in p.Items)
                {
                    if (i.Id == null || !ids.Add(i.Id)) i.Id = Ids.New();
                    i.Tags ??= new();
                    if (i.W < 20 || double.IsNaN(i.W)) i.W = 240;
                    if (i.H < 20 || double.IsNaN(i.H)) i.H = 160;
                    if (double.IsNaN(i.X)) i.X = 0;
                    if (double.IsNaN(i.Y)) i.Y = 0;
                    if (i.Kind == Kind.List) i.Entries ??= new();
                    if (i.Kind == Kind.Ink) i.Strokes ??= new();
                }
            }
        }
    }

    static readonly object saveLock = new();
    /// <summary>Held while notebook.json is written (encryption changes take it too).</summary>
    public static object SaveLock => saveLock;
    static DateTime lastBackupDay;

    /// <summary>Writes the JSON text to disk (may be called from a background thread).</summary>
    public static void WriteJson(string json)
    {
        lock (saveLock)
        {
            var tmp = DataFile + ".tmp";
            var bytes = Vault.SealNotebook(System.Text.Encoding.UTF8.GetBytes(json));
            File.WriteAllBytes(tmp, bytes);
            if (File.Exists(DataFile))
                File.Replace(tmp, DataFile, DataFile + ".bak", true);
            else
                File.Move(tmp, DataFile);

            var today = DateTime.Today;
            if (lastBackupDay != today)
            {
                lastBackupDay = today;
                try
                {
                    var bf = Path.Combine(BackupDir, BackupPrefix + $"{today:yyyy-MM-dd}.json");
                    if (!File.Exists(bf)) File.WriteAllBytes(bf, bytes);
                    var old = Directory.GetFiles(BackupDir, BackupPrefix + "*.json").OrderByDescending(x => x).Skip(20);
                    foreach (var o in old) File.Delete(o);
                }
                catch (Exception e) { Log("backup: " + e.Message); }
            }
        }
    }

    public static string Serialize(Notebook nb) => JsonSerializer.Serialize(nb, Json.Opt);

    public static string MediaPath(string name) => string.IsNullOrEmpty(name) ? null : Path.Combine(MediaDir, name);

    /// <summary>Actual path of the file a card shows (the copy, or the file linked in place).</summary>
    public static string PathOf(Item it)
    {
        if (!string.IsNullOrEmpty(it.Media)) return MediaPath(it.Media);
        return it.Source;
    }

    /// <summary>Copies a file into the media folder (identical content is stored once). Returns the media name.</summary>
    public static string ImportFile(string path)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        if (ext.Length > 10) ext = "";
        string hash;
        using (var fs = File.OpenRead(path))
            hash = Convert.ToHexString(SHA1.HashData(fs))[..16].ToLowerInvariant();
        var name = hash + ext;
        var dst = MediaPath(name);
        if (!File.Exists(dst))
        {
            var tmp = dst + ".tmp";
            if (Vault.Sealing)
            {
                // encrypted notebook: the plain file never lands in media\
                using (var src = File.OpenRead(path))
                using (var o = File.Create(tmp)) Aead.Encrypt(src, o, Vault.Key, Vault.MediaContext(name));
            }
            else File.Copy(path, tmp, true);
            File.Move(tmp, dst, true);
        }
        return name;
    }

    public static string ImportBytes(byte[] data, string ext)
    {
        var hash = Convert.ToHexString(SHA1.HashData(data))[..16].ToLowerInvariant();
        var name = hash + ext;
        var dst = MediaPath(name);
        if (!File.Exists(dst)) File.WriteAllBytes(dst, Vault.Sealing ? Aead.Seal(data, Vault.Key, Vault.MediaContext(name)) : data);
        return name;
    }

    public static string NewMediaName(string ext) => "k" + DateTime.Now.ToString("yyMMddHHmmss") + "-" + Ids.New()[..4] + ext;

    /// <summary>Sends media files not used by any card (trash included) to the Recycle Bin.</summary>
    public static int CleanupMedia(Notebook nb)
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void U(Item i) { if (i.Media != null) used.Add(i.Media); if (i.Thumb != null) used.Add(i.Thumb); if (i.Favicon != null) used.Add(i.Favicon); }
        foreach (var (_, i) in nb.AllItems()) U(i);
        foreach (var t in nb.Trash) if (t.Item != null) U(t.Item);
        int n = 0;
        foreach (var f in Directory.GetFiles(MediaDir))
        {
            var nm = Path.GetFileName(f);
            if (used.Contains(nm) || nm.EndsWith(".tmp")) continue;
            if (File.GetLastWriteTime(f) > DateTime.Now.AddMinutes(-10)) continue; // don't touch it while a recording may be in progress
            if (Native.Recycle(f)) n++;
            else Log("media cleanup failed: " + nm);
        }
        return n;
    }

    // ---------------------------------------------------------------- legacy notlar.html backup
    /// <summary>Converts a JSON backup of the old notlar.html notes page ({app:'notlar',tabs:[...]}) into sections.</summary>
    public static List<Section> ImportOldNotes(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (!root.TryGetProperty("tabs", out var tabs)) throw new InvalidDataException(Loc.T("import.notOld"));
        var imgs = root.TryGetProperty("imgs", out var im) ? im : default;
        var result = new List<Section>();
        foreach (var t in tabs.EnumerateArray())
        {
            var sec = new Section { Name = Str(t, "name") ?? Loc.T("import.defaultName"), Color = MapColor(Str(t, "color")), Icon = MapIcon(Str(t, "icon")) };
            var page = new Page { Title = sec.Name };
            sec.Pages.Add(page);
            double x = 0, y = 0; int col = 0;
            if (t.TryGetProperty("notes", out var notes))
                foreach (var n in notes.EnumerateArray())
                {
                    var it = new Item { X = x, Y = y, W = 280, H = 170, Color = MapColor(Str(n, "color")) };
                    if (it.Color == "none") it.Color = "paper";
                    var title = Str(n, "title");
                    var text = Str(n, "text") ?? "";
                    if (n.TryGetProperty("items", out var its) && its.ValueKind == JsonValueKind.Array)
                    {
                        it.Kind = Kind.List;
                        it.Title = title;
                        it.Entries = its.EnumerateArray().Select(e => new ListEntry { T = Str(e, "t") ?? "", D = e.TryGetProperty("d", out var d) && d.ValueKind == JsonValueKind.True }).ToList();
                    }
                    else
                    {
                        it.Kind = Kind.Note;
                        it.Text = string.IsNullOrWhiteSpace(title) ? text : title + "\n" + text;
                    }
                    if (n.TryGetProperty("rating", out var r) && r.TryGetInt32(out var rv)) it.Rating = Math.Clamp(rv, 0, 5);
                    if (n.TryGetProperty("at", out var at) && at.TryGetInt64(out var ms)) it.Created = it.Modified = DateTimeOffset.FromUnixTimeMilliseconds(ms).LocalDateTime;
                    page.Items.Add(it);
                    // embedded images
                    var html = Str(n, "html") ?? "";
                    if (imgs.ValueKind == JsonValueKind.Object)
                        foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(html, "data-img=\"([\\w-]+)\""))
                            if (imgs.TryGetProperty(m.Groups[1].Value, out var data) && data.GetString() is string du && du.Contains(","))
                            {
                                try
                                {
                                    var bytes = Convert.FromBase64String(du[(du.IndexOf(',') + 1)..]);
                                    var ext = du.Contains("image/png") ? ".png" : du.Contains("image/webp") ? ".webp" : ".jpg";
                                    page.Items.Add(new Item { Kind = Kind.Image, Media = ImportBytes(bytes, ext), X = x + 300, Y = y, W = 220, H = 220, Color = "paper", Style = "polaroid" });
                                }
                                catch { }
                            }
                    col++;
                    x += 310;
                    if (col % 4 == 0) { x = 0; y += 230; }
                }
            result.Add(sec);
        }
        return result;
    }

    static string Str(JsonElement e, string k) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    static string MapColor(string c) => c switch { "yellow" or "orange" or "red" or "pink" or "purple" or "blue" or "green" or "gray" => c, _ => "none" };
    static string MapIcon(string i) => i switch
    {
        "i:cloud" => "cloud", "i:bulb" => "bulb", "i:message" => "chat", "i:film" => "film", "i:book" => "book",
        "i:star" => "star", "i:heart" => "heart", "i:music" => "music", "i:checksq" => "check", _ => "book"
    };
}
