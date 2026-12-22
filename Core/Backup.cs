using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows.Media.Imaging;

namespace Scrapbook.Core;

/// <summary>
/// Backup key when the notebook itself is not encrypted: a random master key wrapped by the backup password
/// (backup-keys.json in the settings folder) and remembered with DPAPI so automatic backups need no prompt.
/// </summary>
public static class BackupKeys
{
    static string FilePath => Path.Combine(AppPaths.Data, "backup-keys.json");
    static string RememberPath(string id) => Path.Combine(AppPaths.Cache, "keys", "backup-" + id + ".key");

    public static KeyEnvelope Envelope
    {
        get
        {
            try { return File.Exists(FilePath) ? KeyEnvelope.FromJson(File.ReadAllText(FilePath)) : null; }
            catch (Exception e) { Store.Log("backup keys: " + e.Message); return null; }
        }
    }

    public static bool HasPassword => Envelope != null;

    /// <summary>Sets (or changes) the backup password. The master key stays the same, so older backups keep opening with the old password.</summary>
    public static void SetPassword(string password)
    {
        var env = Envelope;
        byte[] master = env == null ? null : Remembered(env);
        if (env == null || master == null)
        {
            (env, master, _) = KeyEnvelope.Create(password, false, "scrapbook-backup-keys");
        }
        else env.SetPassword(master, password);
        Directory.CreateDirectory(AppPaths.Data);
        var tmp = FilePath + ".tmp";
        File.WriteAllText(tmp, env.ToJson());
        File.Move(tmp, FilePath, true);
        Directory.CreateDirectory(Path.GetDirectoryName(RememberPath(env.Id)));
        File.WriteAllBytes(RememberPath(env.Id), Dpapi.Protect(master, "backup." + env.Id));
    }

    public static byte[] Remembered(KeyEnvelope env)
    {
        try
        {
            var p = RememberPath(env.Id);
            return File.Exists(p) ? Dpapi.Unprotect(File.ReadAllBytes(p), "backup." + env.Id) : null;
        }
        catch (Exception e) { Store.Log("backup key: " + e.Message); return null; }
    }
}

/// <summary>
/// .scrapbook-backup: "SBBACKUP" | header length (uint32 BE) | header JSON | encrypted zip (Aead, chunked AES-256-GCM).
/// Always encrypted. The zip key is random per backup and wrapped by the master key (the notebook's data key, or the
/// backup master key); the header carries the password-wrapped (and recovery-wrapped) master key, so a backup opens
/// with the password that was current when it was made. The header is bound to the payload through the AAD.
/// </summary>
public static class Backup
{
    public const string Extension = ".scrapbook-backup";
    static readonly byte[] Magic = "SBBACKUP"u8.ToArray();
    /// <summary>Restores bigger than this decrypt to a temp file instead of memory.</summary>
    const long InMemoryLimit = 512L * 1024 * 1024;
    const int MaxPhoto = 2560;

    public sealed class Header
    {
        public string Format { get; set; } = "scrapbook-backup";
        public int V { get; set; } = 1;
        public DateTime Created { get; set; }
        public string App { get; set; }
        /// <summary>"notebook" (notebook password) or "backup" (separate backup password).</summary>
        public string Source { get; set; }
        public KeyEnvelope Keys { get; set; }
        public string KeyNonce { get; set; }
        public string KeyData { get; set; }
        [JsonIgnore] public byte[] Raw { get; set; }
    }

    static readonly JsonSerializerOptions Opt = new() { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    /// <summary>Keys for a new backup, or null when a backup password must be set first.</summary>
    public static (KeyEnvelope env, byte[] master, string source)? CurrentKeys()
    {
        if (Vault.Enabled)
        {
            if (Vault.Key == null) return null;
            var env = Vault.Envelope.Clone(); env.Target = null;
            return (env, Vault.Key, "notebook");
        }
        var be = BackupKeys.Envelope;
        var m = be == null ? null : BackupKeys.Remembered(be);
        return m == null ? null : (be, m, "backup");
    }

    public static bool CanBackUp => CurrentKeys() != null;

    static string Context(byte[] rawHeader) => "scrapbook-backup-v1:" + Convert.ToHexString(SHA256.HashData(rawHeader));
    static byte[] BkAad(KeyEnvelope env) => Encoding.UTF8.GetBytes("scrapbook-bk-v1:" + env.Id);

    public static string NewName(DateTime t) => $"Scrapbook {t:yyyy-MM-dd HH-mm-ss}{Extension}";

    /// <summary>Writes a backup of the given notebook JSON and the media it uses. Plain data never touches the disk.</summary>
    public static void Create(string notebookJson, string dest, bool includeVideos, IProgress<double> progress = null, CancellationToken ct = default)
    {
        var keys = CurrentKeys() ?? throw new InvalidOperationException("no backup key");
        var nb = JsonSerializer.Deserialize<Notebook>(notebookJson, Json.Opt);
        var used = new Dictionary<string, Kind>(StringComparer.OrdinalIgnoreCase);
        void Use(Item i) { foreach (var n in new[] { i.Media, i.Thumb, i.Favicon }) if (n != null) used[n] = i.Kind; }
        foreach (var (_, i) in nb.AllItems()) Use(i);
        foreach (var t in nb.Trash) if (t.Item != null) Use(t.Item);
        var files = used.Where(u => includeVideos || !(u.Value == Kind.Video || U_IsVideo(u.Key)))
                        .Select(u => Store.MediaPath(u.Key)).Where(File.Exists).ToList();

        var bk = RandomNumberGenerator.GetBytes(32);
        try
        {
            var nonce = RandomNumberGenerator.GetBytes(12);
            var wrapped = new byte[32]; var tag = new byte[16];
            using (var g = new AesGcm(keys.master, 16)) g.Encrypt(nonce, bk, wrapped, tag, BkAad(keys.env));
            var header = new Header
            {
                Created = DateTime.UtcNow, App = AppPaths.Name + " " + Ver(), Source = keys.source, Keys = keys.env,
                KeyNonce = Convert.ToBase64String(nonce), KeyData = Convert.ToBase64String(wrapped.Concat(tag).ToArray())
            };
            var raw = JsonSerializer.SerializeToUtf8Bytes(header, Opt);
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(dest)));
            var tmp = dest + ".part";
            using (var fs = File.Create(tmp))
            {
                fs.Write(Magic);
                var len = new byte[4]; BinaryPrimitives.WriteUInt32BigEndian(len, (uint)raw.Length); fs.Write(len);
                fs.Write(raw);
                using var enc = new Aead.SealingStream(fs, bk, Context(raw), leaveOpen: true);
                using var zip = new ZipArchive(enc, ZipArchiveMode.Create, leaveOpen: true);
                var e = zip.CreateEntry("notebook.json", CompressionLevel.Optimal);
                using (var w = e.Open()) w.Write(Encoding.UTF8.GetBytes(notebookJson));
                int done = 0;
                foreach (var f in files)
                {
                    ct.ThrowIfCancellationRequested();
                    var name = Path.GetFileName(f);
                    bool photo = UI.U.IsExt(f, new[] { ".jpg", ".jpeg", ".png", ".webp", ".bmp", ".tif", ".tiff", ".jfif" });
                    var entry = zip.CreateEntry("media/" + name, photo || U.IsExt(f, U.VideoExt) || U.IsExt(f, U.AudioExt) ? CompressionLevel.NoCompression : CompressionLevel.Optimal);
                    using (var w = entry.Open())
                    using (var src = Vault.OpenRead(f))
                    {
                        if (photo) WritePhoto(src, w, name); else src.CopyTo(w);
                    }
                    progress?.Report(++done / (double)Math.Max(1, files.Count));
                }
            }
            File.Move(tmp, dest, true);
        }
        finally { CryptographicOperations.ZeroMemory(bk); }
    }

    static bool U_IsVideo(string name) => U.IsExt(name, U.VideoExt);
    static string Ver() { var v = typeof(Backup).Assembly.GetName().Version; return v == null ? "" : $"{v.Major}.{v.Minor}.{v.Build}"; }

    /// <summary>Photos larger than 2560 px are scaled down (same format); anything that fails is copied as is.</summary>
    static void WritePhoto(Stream src, Stream dst, string name)
    {
        var ms = new MemoryStream(); src.CopyTo(ms);
        try
        {
            ms.Position = 0;
#if MAC
            if (U.Shrink(ms, name, MaxPhoto) is byte[] small) { dst.Write(small); return; }
#else
            var dec = BitmapDecoder.Create(ms, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            var f = dec.Frames[0];
            if (Math.Max(f.PixelWidth, f.PixelHeight) > MaxPhoto && dec.Frames.Count == 1)
            {
                double k = (double)MaxPhoto / Math.Max(f.PixelWidth, f.PixelHeight);
                var scaled = new TransformedBitmap(f, new System.Windows.Media.ScaleTransform(k, k));
                BitmapEncoder enc = U.IsExt(name, new[] { ".png" }) ? new PngBitmapEncoder() : new JpegBitmapEncoder { QualityLevel = 88 };
                enc.Frames.Add(BitmapFrame.Create(scaled));
                var outMs = new MemoryStream();
                enc.Save(outMs);          // encoders need a seekable stream; zip entries are not
                outMs.Position = 0; outMs.CopyTo(dst);
                return;
            }
#endif
        }
        catch (Exception e) { Store.Log("backup photo kept as is: " + e.Message); }
        ms.Position = 0; ms.CopyTo(dst);
    }

    public static Header ReadHeader(string path)
    {
        using var fs = File.OpenRead(path);
        return ReadHeader(fs);
    }

    static Header ReadHeader(Stream fs)
    {
        var m = new byte[8]; var l = new byte[4];
        if (fs.Read(m, 0, 8) != 8 || !m.AsSpan().SequenceEqual(Magic) || fs.Read(l, 0, 4) != 4) throw new InvalidDataException("not a Scrapbook backup");
        uint len = BinaryPrimitives.ReadUInt32BigEndian(l);
        if (len is 0 or > 1_000_000) throw new InvalidDataException("bad backup header");
        var raw = new byte[len];
        if (fs.Read(raw, 0, raw.Length) != raw.Length) throw new InvalidDataException("truncated backup");
        var h = JsonSerializer.Deserialize<Header>(raw, Opt);
        if (h?.Format != "scrapbook-backup" || h.V != 1 || h.Keys == null) throw new InvalidDataException("unsupported backup");
        h.Keys = KeyEnvelope.FromJson(h.Keys.ToJson());   // validates the key part
        h.Raw = raw;
        return h;
    }

    /// <summary>The master key without asking, when this backup was made with the current notebook or backup key.</summary>
    public static byte[] KnownMaster(Header h)
    {
        if (Vault.Enabled && Vault.Key != null && h.Keys.Id == Vault.Envelope.Id) return Vault.Key;
        var be = BackupKeys.Envelope;
        if (be != null && h.Keys.Id == be.Id) return BackupKeys.Remembered(be);
        return null;
    }

    /// <summary>Master key from the password (or the notebook recovery code). Null when wrong.</summary>
    public static byte[] MasterFrom(Header h, string secret, bool recovery) => recovery ? h.Keys.UnlockWithRecovery(secret) : h.Keys.UnlockWithPassword(secret);

    static byte[] UnwrapBk(Header h, byte[] master)
    {
        var all = Convert.FromBase64String(h.KeyData);
        var bk = new byte[32];
        using var g = new AesGcm(master, 16);
        g.Decrypt(Convert.FromBase64String(h.KeyNonce), all.AsSpan(0, 32), all.AsSpan(32, 16), bk, BkAad(h.Keys));
        return bk;
    }

    /// <summary>Decrypts and checks a backup. The caller disposes the result (it may hold a temp file).</summary>
    public static Opened OpenBackup(string path, byte[] master)
    {
        if (master == null || master.Length != 32) throw new CryptographicException("no key for this backup");
        var fs = File.OpenRead(path);
        try
        {
            var h = ReadHeader(fs);
            var bk = UnwrapBk(h, master);
            Stream plain; string tmp = null;
            if (fs.Length > InMemoryLimit)
            {
                tmp = Path.Combine(AppPaths.Temp, "restore-" + Guid.NewGuid().ToString("N") + ".zip");
                Directory.CreateDirectory(AppPaths.Temp);
                plain = new FileStream(tmp, FileMode.Create, FileAccess.ReadWrite, FileShare.None, 1 << 16, FileOptions.DeleteOnClose);
            }
            else plain = new MemoryStream();
            try { Aead.Decrypt(fs, plain, bk, Context(h.Raw)); }
            finally { CryptographicOperations.ZeroMemory(bk); }
            plain.Position = 0;
            var zip = new ZipArchive(plain, ZipArchiveMode.Read, leaveOpen: false);
            var nbEntry = zip.GetEntry("notebook.json") ?? throw new InvalidDataException("backup has no notebook");
            string json;
            using (var r = new StreamReader(nbEntry.Open(), Encoding.UTF8)) json = r.ReadToEnd();
            var nb = JsonSerializer.Deserialize<Notebook>(json, Json.Opt);
            if (nb?.Sections == null) throw new InvalidDataException("backup notebook unreadable");
            return new Opened { Header = h, Zip = zip, Json = json, Notebook = nb };
        }
        finally { fs.Dispose(); }
    }

    public sealed class Opened : IDisposable
    {
        public Header Header; public ZipArchive Zip; public string Json; public Notebook Notebook;
        public int Pages => Notebook.AllPages.Count();
        public int Cards => Notebook.AllItems().Count();
        public void Dispose() => Zip?.Dispose();
    }

    /// <summary>
    /// Restores into the current notebook folder: first a safety copy of the current notebook, then the media
    /// (existing files are kept), then notebook.json last. Files are written encrypted when the notebook is encrypted.
    /// Returns the safety copy's path.
    /// </summary>
    public static string Restore(Opened b, string currentJson)
    {
        string safety = SafetyCopy(currentJson);
        foreach (var e in b.Zip.Entries.Where(e => e.FullName.StartsWith("media/") && e.Length >= 0 && e.Name.Length > 0))
        {
            var name = e.Name;
            if (name.Contains("..") || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) continue;
            var dst = Store.MediaPath(name);
            if (File.Exists(dst)) continue;
            var tmp = dst + ".tmp";
            using (var src = e.Open())
            using (var o = File.Create(tmp))
            {
                if (Vault.Sealing) Aead.Encrypt(src, o, Vault.Key, Vault.MediaContext(name)); else src.CopyTo(o);
            }
            File.Move(tmp, dst, true);
        }
        Store.WriteJson(b.Json);
        Store.Log("restored a backup made " + b.Header.Created.ToLocalTime().ToString("yyyy-MM-dd HH:mm") + "; safety copy: " + Path.GetFileName(safety));
        return safety;
    }

    /// <summary>The current notebook before a restore: an encrypted backup when a key is at hand, otherwise a plain zip (the notebook is plain then too).</summary>
    static string SafetyCopy(string currentJson)
    {
        var dir = Store.BackupDir;
        Directory.CreateDirectory(dir);
        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
        if (CanBackUp)
        {
            var p = Path.Combine(dir, "before-restore-" + stamp + Extension);
            Create(currentJson, p, includeVideos: true);
            return p;
        }
        var z = Path.Combine(dir, "before-restore-" + stamp + ".zip");
        using (var fs = File.Create(z))
        using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
        {
            var e = zip.CreateEntry("notebook.json");
            using (var w = e.Open()) w.Write(Encoding.UTF8.GetBytes(currentJson));
        }
        return z;
    }
}
