using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Scrapbook.Core;

/// <summary>
/// Authenticated encryption of whole files in 1 MiB chunks (AES-256-GCM, "STREAM" construction):
/// header "SBX1" | version | log2(chunk) | 8-byte random nonce prefix, then for each chunk: ciphertext + 16-byte tag.
/// Chunk nonce = prefix | big-endian chunk index; AAD = context | chunk index | final flag, so reordered, swapped,
/// truncated or extended files fail to decrypt. Files without the header are plain (mixed states stay readable).
/// </summary>
public static class Aead
{
    public static readonly byte[] Magic = "SBX1"u8.ToArray();
    const byte Version = 1;
    const int ChunkLog = 20, Chunk = 1 << ChunkLog, Tag = 16;
    public const int HeaderSize = 4 + 1 + 1 + 8;

    public static bool IsSealed(string path)
    {
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return IsSealed(fs);
        }
        catch { return false; }
    }

    static bool IsSealed(Stream s)
    {
        var b = new byte[4];
        int n = s.Read(b, 0, 4);
        return n == 4 && b.AsSpan().SequenceEqual(Magic);
    }

    public static bool IsSealed(byte[] data) => data.Length >= HeaderSize && data.AsSpan(0, 4).SequenceEqual(Magic);

    static byte[] Aad(byte[] ctx, uint index, bool final)
    {
        var a = new byte[ctx.Length + 5];
        ctx.CopyTo(a, 0);
        BinaryPrimitives.WriteUInt32BigEndian(a.AsSpan(ctx.Length), index);
        a[^1] = final ? (byte)1 : (byte)0;
        return a;
    }

    static byte[] Nonce(byte[] prefix, uint index)
    {
        var n = new byte[12];
        prefix.CopyTo(n, 0);
        BinaryPrimitives.WriteUInt32BigEndian(n.AsSpan(8), index);
        return n;
    }

    public static void Encrypt(Stream input, Stream output, byte[] key, string context)
    {
        using var w = new SealingStream(output, key, context, leaveOpen: true);
        input.CopyTo(w, 1 << 16);
    }

    /// <summary>Write-side encryption: everything written is encrypted chunk by chunk; Dispose writes the final chunk.</summary>
    public sealed class SealingStream : Stream
    {
        readonly Stream output; readonly bool leaveOpen;
        readonly AesGcm gcm; readonly byte[] ctx, prefix;
        readonly byte[] buf = new byte[Chunk], ct = new byte[Chunk], tag = new byte[Tag];
        int len; uint index; bool done;

        public SealingStream(Stream output, byte[] key, string context, bool leaveOpen = false)
        {
            this.output = output; this.leaveOpen = leaveOpen;
            ctx = Encoding.UTF8.GetBytes(context);
            prefix = RandomNumberGenerator.GetBytes(8);
            gcm = new AesGcm(key, Tag);
            output.Write(Magic);
            output.WriteByte(Version);
            output.WriteByte(ChunkLog);
            output.Write(prefix);
        }

        void Emit(bool final)
        {
            gcm.Encrypt(Nonce(prefix, index), buf.AsSpan(0, len), ct.AsSpan(0, len), tag, Aad(ctx, index, final));
            output.Write(ct, 0, len);
            output.Write(tag);
            index++; len = 0;
            if (index == uint.MaxValue) throw new IOException("file too large");
        }

        public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));
        public override void Write(ReadOnlySpan<byte> data)
        {
            if (done) throw new ObjectDisposedException(nameof(SealingStream));
            while (data.Length > 0)
            {
                if (len == Chunk) Emit(false);   // a full chunk is only written once more data follows
                int n = Math.Min(Chunk - len, data.Length);
                data[..n].CopyTo(buf.AsSpan(len));
                len += n; data = data[n..];
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (!done && disposing)
            {
                done = true;
                Emit(true);
                output.Flush();
                gcm.Dispose();
                CryptographicOperations.ZeroMemory(buf);
                if (!leaveOpen) output.Dispose();
            }
            base.Dispose(disposing);
        }

        public override bool CanRead => false; public override bool CanSeek => false; public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException(); public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] b, int o, int c) => throw new NotSupportedException();
        public override long Seek(long o, SeekOrigin s) => throw new NotSupportedException();
        public override void SetLength(long v) => throw new NotSupportedException();
    }

    /// <summary>Decrypts and authenticates; throws CryptographicException on a wrong key or any tampering.</summary>
    public static void Decrypt(Stream input, Stream output, byte[] key, string context)
    {
        var head = new byte[HeaderSize];
        if (ReadFull(input, head) != HeaderSize || !head.AsSpan(0, 4).SequenceEqual(Magic) || head[4] != Version)
            throw new CryptographicException("not an encrypted Scrapbook file");
        int chunk = 1 << head[5];
        if (head[5] is < 12 or > 26) throw new CryptographicException("bad chunk size");
        var prefix = head.AsSpan(6, 8).ToArray();
        var ctx = Encoding.UTF8.GetBytes(context);
        using var gcm = new AesGcm(key, Tag);
        var cur = new byte[chunk + Tag]; var next = new byte[chunk + Tag];
        int curLen = ReadFull(input, cur), nextLen = curLen == chunk + Tag ? ReadFull(input, next) : 0;
        var pt = new byte[chunk];
        for (uint i = 0; ; i++)
        {
            if (curLen < Tag) throw new CryptographicException("truncated");
            bool final = nextLen == 0;
            int n = curLen - Tag;
            gcm.Decrypt(Nonce(prefix, i), cur.AsSpan(0, n), cur.AsSpan(n, Tag), pt.AsSpan(0, n), Aad(ctx, i, final));
            output.Write(pt, 0, n);
            if (final) break;
            (cur, next) = (next, cur);
            curLen = nextLen;
            nextLen = curLen == chunk + Tag ? ReadFull(input, next) : 0;
        }
    }

    public static byte[] Seal(byte[] plain, byte[] key, string context)
    {
        using var o = new MemoryStream(plain.Length + 64);
        Encrypt(new MemoryStream(plain), o, key, context);
        return o.ToArray();
    }

    public static byte[] Open(byte[] sealedData, byte[] key, string context)
    {
        using var o = new MemoryStream(sealedData.Length);
        Decrypt(new MemoryStream(sealedData), o, key, context);
        return o.ToArray();
    }

    static int ReadFull(Stream s, byte[] buf)
    {
        int total = 0;
        while (total < buf.Length) { int n = s.Read(buf, total, buf.Length - total); if (n == 0) break; total += n; }
        return total;
    }
}

/// <summary>
/// A random 256-bit data key wrapped (AES-256-GCM) by a password key (PBKDF2-SHA256, ≥600 000 iterations, random salt)
/// and optionally by a recovery-code key. Changing the password only rewraps the data key.
/// </summary>
public sealed class KeyEnvelope
{
    public const int DefaultIterations = 600_000;
    /// <summary>Lowered only by tests that run many derivations.</summary>
    public static int Iterations = DefaultIterations;

    public sealed class Wrap
    {
        public string Salt { get; set; }
        public string Nonce { get; set; }
        public string Data { get; set; }
    }

    public string Format { get; set; } = "scrapbook-keys";
    public int V { get; set; } = 1;
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Kdf { get; set; } = "pbkdf2-sha256";
    public int Iter { get; set; } = Iterations;
    public Wrap Password { get; set; }
    public Wrap Recovery { get; set; }
    /// <summary>Notebook only: "on" while encrypting/encrypted, "off" while decrypting (an interrupted change resumes).</summary>
    public string Target { get; set; }

    static readonly JsonSerializerOptions Opt = new() { WriteIndented = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };
    public string ToJson() => JsonSerializer.Serialize(this, Opt);
    public static KeyEnvelope FromJson(string json)
    {
        var e = JsonSerializer.Deserialize<KeyEnvelope>(json, Opt);
        if (e == null || e.Format is not ("scrapbook-keys" or "scrapbook-backup-keys") || e.V != 1 || e.Kdf != "pbkdf2-sha256" || e.Iter < 100_000 || e.Password == null)
            throw new InvalidDataException("unsupported key file");
        return e;
    }

    public static byte[] Derive(string secret, byte[] salt, int iter) =>
        Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(secret.Normalize(NormalizationForm.FormC)), salt, iter, HashAlgorithmName.SHA256, 32);

    byte[] Aad(string what) => Encoding.UTF8.GetBytes("scrapbook-dek-v1:" + what + ":" + Id);

    Wrap WrapWith(byte[] dataKey, string secret, string what)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var kek = Derive(secret, salt, Iter);
        try
        {
            var nonce = RandomNumberGenerator.GetBytes(12);
            var ct = new byte[dataKey.Length]; var tag = new byte[16];
            using (var g = new AesGcm(kek, 16)) g.Encrypt(nonce, dataKey, ct, tag, Aad(what));
            return new Wrap { Salt = Convert.ToBase64String(salt), Nonce = Convert.ToBase64String(nonce), Data = Convert.ToBase64String(ct.Concat(tag).ToArray()) };
        }
        finally { CryptographicOperations.ZeroMemory(kek); }
    }

    byte[] UnwrapWith(Wrap w, string secret, string what)
    {
        if (w == null || string.IsNullOrEmpty(secret)) return null;
        var kek = Derive(secret, Convert.FromBase64String(w.Salt), Iter);
        try
        {
            var all = Convert.FromBase64String(w.Data);
            if (all.Length != 48) return null;
            var key = new byte[32];
            using (var g = new AesGcm(kek, 16)) g.Decrypt(Convert.FromBase64String(w.Nonce), all.AsSpan(0, 32), all.AsSpan(32, 16), key, Aad(what));
            return key;
        }
        catch (CryptographicException) { return null; }   // wrong password / code
        finally { CryptographicOperations.ZeroMemory(kek); }
    }

    /// <summary>New envelope for a new random data key. Returns (envelope, data key, recovery code or null).</summary>
    public static (KeyEnvelope env, byte[] key, string recovery) Create(string password, bool withRecovery, string format = "scrapbook-keys")
    {
        var env = new KeyEnvelope { Format = format, Iter = Iterations };
        var key = RandomNumberGenerator.GetBytes(32);
        env.Password = env.WrapWith(key, password, "password");
        string code = null;
        if (withRecovery) { code = RecoveryCode.New(); env.Recovery = env.WrapWith(key, RecoveryCode.Normalize(code), "recovery"); }
        return (env, key, code);
    }

    public byte[] UnlockWithPassword(string password) => UnwrapWith(Password, password, "password");
    public byte[] UnlockWithRecovery(string code) => UnwrapWith(Recovery, RecoveryCode.Normalize(code), "recovery");
    public void SetPassword(byte[] key, string password) => Password = WrapWith(key, password, "password");
    public string NewRecovery(byte[] key) { var c = RecoveryCode.New(); Recovery = WrapWith(key, RecoveryCode.Normalize(c), "recovery"); return c; }

    /// <summary>The public part only (for embedding in a backup header).</summary>
    public KeyEnvelope Clone() => FromJson(ToJson());
}

/// <summary>Recovery codes: 160 random bits as 32 Crockford base-32 characters in groups of 4.</summary>
public static class RecoveryCode
{
    const string Alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";

    public static string New()
    {
        var bytes = RandomNumberGenerator.GetBytes(20);
        var sb = new StringBuilder();
        int buffer = 0, bits = 0;
        foreach (var b in bytes)
        {
            buffer = (buffer << 8) | b; bits += 8;
            while (bits >= 5) { sb.Append(Alphabet[(buffer >> (bits - 5)) & 31]); bits -= 5; }
        }
        var s = sb.ToString();
        return string.Join("-", Enumerable.Range(0, s.Length / 4).Select(i => s.Substring(i * 4, 4)));
    }

    /// <summary>Upper case, separators removed, easily confused letters mapped (O→0, I/L→1).</summary>
    public static string Normalize(string code)
    {
        var sb = new StringBuilder();
        foreach (var ch in (code ?? "").ToUpperInvariant())
        {
            char c = ch switch { 'O' => '0', 'I' or 'L' => '1', _ => ch };
            if (Alphabet.Contains(c)) sb.Append(c);
        }
        return sb.ToString();
    }
}

#if !MAC   // Mac\Platform\Dpapi.cs: the same calls on the macOS Keychain
/// <summary>Windows DPAPI (current user) for keys remembered on this PC and for the Google refresh token.</summary>
public static class Dpapi
{
    public static byte[] Protect(byte[] data, string purpose) => ProtectedData.Protect(data, Encoding.UTF8.GetBytes("Creaps.Scrapbook." + purpose), DataProtectionScope.CurrentUser);
    public static byte[] Unprotect(byte[] data, string purpose) => ProtectedData.Unprotect(data, Encoding.UTF8.GetBytes("Creaps.Scrapbook." + purpose), DataProtectionScope.CurrentUser);
}
#endif

/// <summary>
/// Notebook encryption. keys.json in the notebook folder holds the wrapped data key; notebook.json, its .bak, the daily
/// backups and every media file are encrypted with it. Turning encryption on or off converts the files one by one
/// (encrypt/decrypt to a temp file, verify, atomic replace), so an interrupted change loses nothing and resumes.
/// Files are recognised by their header, so plain and encrypted files can sit side by side during a change.
/// </summary>
public static class Vault
{
    public const string NotebookContext = "scrapbook:notebook";
    public static string MediaContext(string name) => "scrapbook:media:" + name.ToLowerInvariant();

    public static KeyEnvelope Envelope { get; private set; }
    static byte[] key;
    /// <summary>Encrypted notebook (keys.json present, including during a change).</summary>
    public static bool Enabled => Envelope != null;
    public static bool Locked => Enabled && key == null;
    /// <summary>New files are written encrypted.</summary>
    public static bool Sealing => Enabled && key != null && Envelope.Target != "off";
    /// <summary>The data key while unlocked (backups wrap their own key with it).</summary>
    internal static byte[] Key => key;

    static string Root => Store.Root;
    static string KeysPath => Path.Combine(Root, "keys.json");
    static string RememberPath => Path.Combine(AppPaths.Cache, "keys", Envelope.Id + ".key");
    static string OpenDir => Path.Combine(AppPaths.Temp, "open");

    /// <summary>Tests: throw after converting this many files (simulates an interrupted change).</summary>
    public static int FailAfterFiles = -1;

    public static void Load()
    {
        key = null; Envelope = null;
        foreach (var f in new[] { KeysPath, KeysPath + ".bak" })
        {
            try { if (File.Exists(f)) { Envelope = KeyEnvelope.FromJson(File.ReadAllText(f)); break; } }
            catch (Exception e) { Store.Log("keys file unreadable (" + Path.GetFileName(f) + "): " + e.Message); }
        }
        if (Enabled && File.Exists(KeysPath) is false) SaveEnvelope();   // restore keys.json from its copy
    }

    static void SaveEnvelope()
    {
        var json = Envelope.ToJson();
        var tmp = KeysPath + ".tmp";
        File.WriteAllText(tmp, json);
        File.Move(tmp, KeysPath, true);
        File.WriteAllText(KeysPath + ".bak", json);   // second copy: without the wrapped key the notebook is lost
    }

    public static bool TryUnlockRemembered()
    {
        if (!Enabled || key != null) return key != null;
        try
        {
            if (!File.Exists(RememberPath)) return false;
            var k = Dpapi.Unprotect(File.ReadAllBytes(RememberPath), "notebook." + Envelope.Id);
            if (k.Length != 32 || !CheckKey(k)) { Store.Log("remembered key rejected"); return false; }
            key = k;
            return true;
        }
        catch (Exception e) { Store.Log("remembered key: " + e.Message); return false; }
    }

    public static bool Remembered => Enabled && File.Exists(RememberPath);

    /// <summary>A key is right if a sealed file (the notebook) opens with it; with no sealed file yet, any unwrapped key is right.</summary>
    static bool CheckKey(byte[] k)
    {
        var f = Store.DataFile;
        if (!File.Exists(f) || !Aead.IsSealed(f)) return true;
        try { Aead.Open(File.ReadAllBytes(f), k, NotebookContext); return true; }
        catch (CryptographicException) { return false; }
    }

    public static bool Unlock(string password, bool remember)
    {
        var k = Envelope?.UnlockWithPassword(password);
        if (k == null) return false;
        key = k;
        SetRemember(remember);
        return true;
    }

    /// <summary>Forgotten password: open with the recovery code and set a new password.</summary>
    public static bool UnlockWithRecovery(string code, string newPassword, bool remember)
    {
        var k = Envelope?.UnlockWithRecovery(code);
        if (k == null) return false;
        key = k;
        Envelope.SetPassword(key, newPassword);
        SaveEnvelope();
        SetRemember(remember);
        Store.Log("password reset with the recovery code");
        return true;
    }

    public static void SetRemember(bool on)
    {
        if (!Enabled) return;
        try
        {
            if (on && key != null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(RememberPath));
                File.WriteAllBytes(RememberPath, Dpapi.Protect(key, "notebook." + Envelope.Id));
            }
            else if (!on && File.Exists(RememberPath)) File.Delete(RememberPath);
        }
        catch (Exception e) { Store.Log("remember key: " + e.Message); }
    }

    public static bool CheckPassword(string password) => Envelope?.UnlockWithPassword(password) is byte[] k && key != null && k.AsSpan().SequenceEqual(key);

    public static bool ChangePassword(string current, string newPassword)
    {
        if (!CheckPassword(current)) return false;
        Envelope.SetPassword(key, newPassword);
        SaveEnvelope();
        return true;
    }

    /// <summary>
    /// Turns encryption on, step 1: creates the keys and writes keys.json, and returns the recovery code. Show the code
    /// right away, then call <see cref="Convert"/> to encrypt the files (if that is interrupted, it resumes after the
    /// next unlock, and the user already has the code).
    /// </summary>
    public static string Enable(string password)
    {
        if (Enabled) throw new InvalidOperationException("already encrypted");
        var (env, k, code) = KeyEnvelope.Create(password, true);
        env.Target = "on";
        Envelope = env; key = k;
        SaveEnvelope();
        Store.Log("notebook encryption: on");
        return code;
    }

    /// <summary>Turns encryption off (password required), converting the files back and removing keys.json at the end.</summary>
    public static bool Disable(string password, IProgress<(int done, int total)> progress = null)
    {
        if (!CheckPassword(password)) return false;
        Envelope.Target = "off";
        SaveEnvelope();
        Store.Log("notebook encryption: turning off");
        Convert(progress);
        return true;
    }

    /// <summary>An interrupted change is waiting (some files still in the old state).</summary>
    public static bool NeedsConversion => Enabled && key != null && (Envelope.Target == "off" || Files().Any(f => !Aead.IsSealed(f.path)));

    static IEnumerable<(string path, string ctx)> Files()
    {
        foreach (var f in new[] { Store.DataFile, Store.DataFile + ".bak" }) if (File.Exists(f)) yield return (f, NotebookContext);
        if (Directory.Exists(Store.BackupDir))
            foreach (var f in Directory.GetFiles(Store.BackupDir, "*.json")) yield return (f, NotebookContext);
        if (Directory.Exists(Store.MediaDir))
            foreach (var f in Directory.GetFiles(Store.MediaDir)) if (!f.EndsWith(".tmp") && !f.EndsWith(".sbtmp")) yield return (f, MediaContext(Path.GetFileName(f)));
    }

    /// <summary>Brings every file to the target state; safe to call again after an interruption.</summary>
    public static void Convert(IProgress<(int done, int total)> progress = null)
    {
        if (!Enabled || key == null) return;
        bool seal = Envelope.Target != "off";
        foreach (var t in Directory.EnumerateFiles(Root, "*.sbtmp", SearchOption.AllDirectories)) { try { File.Delete(t); } catch { } }
        var list = Files().Where(f => Aead.IsSealed(f.path) != seal).ToList();
        int done = 0;
        foreach (var (path, ctx) in list)
        {
            if (FailAfterFiles >= 0 && done >= FailAfterFiles) throw new IOException("simulated interruption");
            if (ctx == NotebookContext) lock (Store.SaveLock) ConvertFile(path, ctx, seal);
            else ConvertFile(path, ctx, seal);
            done++;
            progress?.Report((done, list.Count));   // (not "++done" inside ?.: it would be skipped without a progress)
        }
        if (!seal)
        {
            // everything is plain again: the keys go last
            foreach (var f in new[] { KeysPath, KeysPath + ".bak" }) if (File.Exists(f)) File.Delete(f);
            SetRemember(false);
            Envelope = null; key = null;
            Store.Log("notebook encryption: off");
        }
        else if (Envelope.Target != "on") { Envelope.Target = "on"; SaveEnvelope(); }
    }

    static void ConvertFile(string path, string ctx, bool seal)
    {
        var tmp = path + ".sbtmp";
        byte[] want;
        using (var src = File.OpenRead(path))
        using (var dst = File.Create(tmp))
        {
            if (seal) { want = SHA256.HashData(src); src.Position = 0; Aead.Encrypt(src, dst, key, ctx); }
            else { Aead.Decrypt(src, dst, key, ctx); want = null; }
        }
        // verify before replacing: the new file must give back exactly the same content
        using (var check = File.OpenRead(tmp))
        {
            if (seal)
            {
                using var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                var sink = new HashingStream(hasher);
                Aead.Decrypt(check, sink, key, ctx);
                if (!hasher.GetHashAndReset().AsSpan().SequenceEqual(want)) throw new IOException("verification failed: " + Path.GetFileName(path));
            }
            else if (Aead.IsSealed(tmp)) throw new IOException("verification failed: " + Path.GetFileName(path));
        }
        File.Move(tmp, path, true);   // atomic on the same volume
    }

    sealed class HashingStream : Stream
    {
        readonly IncrementalHash h;
        public HashingStream(IncrementalHash h) { this.h = h; }
        public override void Write(byte[] buffer, int offset, int count) => h.AppendData(buffer, offset, count);
        public override bool CanRead => false; public override bool CanSeek => false; public override bool CanWrite => true;
        public override long Length => 0; public override long Position { get => 0; set { } }
        public override void Flush() { }
        public override int Read(byte[] b, int o, int c) => throw new NotSupportedException();
        public override long Seek(long o, SeekOrigin s) => throw new NotSupportedException();
        public override void SetLength(long v) => throw new NotSupportedException();
    }

    // ---------------------------------------------------------------- reading and writing

    /// <summary>Notebook JSON bytes (plain or encrypted). Throws when encrypted and locked.</summary>
    public static byte[] ReadNotebookFile(string path)
    {
        var data = File.ReadAllBytes(path);
        if (!Aead.IsSealed(data)) return data;
        if (key == null) throw new UnauthorizedAccessException("notebook is locked");
        return Aead.Open(data, key, NotebookContext);
    }

    public static byte[] SealNotebook(byte[] plain) => Sealing ? Aead.Seal(plain, key, NotebookContext) : plain;

    /// <summary>A media file as a readable stream (decrypted into memory when encrypted).</summary>
    public static Stream OpenRead(string path)
    {
        var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        if (!IsUnderMedia(path) || !Aead.IsSealed(path)) return fs;
        using (fs)
        {
            if (key == null) throw new UnauthorizedAccessException("notebook is locked");
            var ms = new MemoryStream();
            Aead.Decrypt(fs, ms, key, MediaContext(Path.GetFileName(path)));
            ms.Position = 0;
            return ms;
        }
    }

    /// <summary>
    /// A path other programs can open (video player, audio decoder, shell thumbnails, "open with"): the file itself, or
    /// for an encrypted media file a decrypted copy in the app's temp folder (deleted when the app closes or locks).
    /// </summary>
    public static string PlainPath(string path)
    {
        if (string.IsNullOrEmpty(path) || !IsUnderMedia(path) || !File.Exists(path) || !Aead.IsSealed(path)) return path;
        if (key == null) return null;
        var dst = Path.Combine(OpenDir, Path.GetFileName(path));
        if (File.Exists(dst)) return dst;
        Directory.CreateDirectory(OpenDir);
        var tmp = dst + ".part";
        using (var src = File.OpenRead(path))
        using (var o = File.Create(tmp)) Aead.Decrypt(src, o, key, MediaContext(Path.GetFileName(path)));
        File.Move(tmp, dst, true);
        return dst;
    }

    static bool IsUnderMedia(string path) =>
        Store.Root != null && Path.GetFullPath(path).StartsWith(Path.GetFullPath(Store.MediaDir) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    /// <summary>After a new file was written into media\: encrypt it in place when the notebook is encrypted.</summary>
    public static void ProtectMedia(string path)
    {
        if (!Sealing || !File.Exists(path) || Aead.IsSealed(path)) return;
        ConvertFile(path, MediaContext(Path.GetFileName(path)), true);
    }

    /// <summary>Deletes decrypted temp copies (on exit, on lock, at start).</summary>
    public static void CleanTemp()
    {
        try { if (Directory.Exists(OpenDir)) Directory.Delete(OpenDir, true); } catch (Exception e) { Store.Log("temp cleanup: " + e.Message); }
    }

    /// <summary>Forget the key in memory (tests, restore).</summary>
    public static void Lock() { if (key != null) CryptographicOperations.ZeroMemory(key); key = null; CleanTemp(); }
}
