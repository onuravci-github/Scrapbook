#if LOCAL_TESTS
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Scrapbook.Rich;

namespace Scrapbook;

/// <summary>
/// The notebook format between the two systems. TestData\windows-made.sample holds a small invented notebook written by the real
/// Windows version (plain, encrypted, two backups); it must open here with every field equal. The folder "mac-made" this test
/// leaves behind is the way back: the Windows version is checked against it.
/// </summary>
static partial class MacTests
{
    const string Password = "çok gizli Parola 1", BackupPassword = "yedek parolası";

    /// <summary>The same moment is written with another offset in another time zone: compare in UTC.</summary>
    static string Utc(string json) => Regex.Replace(json, @"\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d(\.\d+)?([+-]\d\d:\d\d|Z)", m => DateTimeOffset.Parse(m.Value).UtcDateTime.ToString("O"));

    static void Same(string what, string want)
    {
        var got = Utc(Store.Serialize(Store.Load()));
        int i = 0; while (i < got.Length && i < want.Length && got[i] == want[i]) i++;
        Ok(got == want, what + ": every field equal" + (got == want ? "" : $" — at {i}: …{got[Math.Max(0, i - 40)..Math.Min(got.Length, i + 80)]}… / …{want[Math.Max(0, i - 40)..Math.Min(want.Length, i + 80)]}…"));
    }

    static byte[] All(Stream s) { using (s) { var m = new MemoryStream(); s.CopyTo(m); return m.ToArray(); } }
    static bool Throws(Action a) { try { a(); return false; } catch { return true; } }
    static void Fresh(string d) { if (Directory.Exists(d)) Directory.Delete(d, true); }

    static void Copy(string from, string to)
    {
        foreach (var f in Directory.GetFiles(from, "*", SearchOption.AllDirectories)) { var t = Path.Combine(to, Path.GetRelativePath(from, f)); Directory.CreateDirectory(Path.GetDirectoryName(t)); File.Copy(f, t, true); }
    }

    static (string name, Action run)[] SelfTests(string dir) =>
    [
        ("texts", Texts), ("encryption", () => Encryption(Path.Combine(dir, "vault"))), ("Windows to Mac", () => FromWindows(dir)), ("Mac to Windows", () => ForWindows(dir)),
        ("rich text", () => RichTests.Run(Ok, dir)),
        // on a Mac these run with a real window (--platformtest)
        .. OperatingSystem.IsMacOS() ? [] : PlatformTests.Groups.Select(g => (g.name, (Action)(() => { PlatformTests.Prepare((k, t) => Ok(k, "platform: " + t), Path.Combine(dir, "platform")); g.run(); })))
    ];

    static void Texts()
    {
        var (en, tr) = Loc.Diff();
        Ok(en.Count == 0 && tr.Count == 0, "both languages have the same texts " + string.Join(", ", en.Concat(tr)));
        Ok(Loc.T("top.undo").Contains("⌘Z") && Loc.T("settings.autoStart").Contains("Mac"), "texts speak Mac: " + Loc.T("top.undo") + ", " + Loc.T("settings.autoStart"));
        Ok(MacText.Keys("Ctrl+Shift+T") == "⇧⌘T" && MacText.Keys("Alt+Shift+↑") == "⌥⇧↑" && MacText.Keys("Normal") == "Normal", "shortcut signs");
        foreach (var lang in new[] { "en", "tr" }) { Loc.Init(lang); foreach (var bad in new[] { "Windows", "Ctrl", "Recycle", "Dönüşüm", "Explorer" }) { var keys = MainKeys().Where(k => Loc.T(k).Contains(bad)).ToList(); Ok(keys.Count == 0, $"no \"{bad}\" in the {lang} texts: " + string.Join(", ", keys)); } }
        Loc.Init("tr");
    }

    /// <summary>Text keys that can show up on a Mac.</summary>
    static IEnumerable<string> MainKeys()
    {
        using var r = new StreamReader(typeof(MacTests).Assembly.GetManifestResourceStream("Strings.en.txt"));
        return r.ReadToEnd().Split('\n').Where(l => l.Contains('=') && l[0] != '#').Select(l => l[..l.IndexOf('=')].Trim()).ToList();
    }

    // =============================================================== encryption and backups on this system
    static void Encryption(string root)
    {
        var key = RandomNumberGenerator.GetBytes(32); const int c = 1 << 20;
        Ok(new[] { 0, 1, c - 1, c, c + 1, 3 * c + 5 }.All(n => { var p = RandomNumberGenerator.GetBytes(n); return Aead.Open(Aead.Seal(p, key, "t"), key, "t").AsSpan().SequenceEqual(p); }), "AES-GCM chunks: round trip 0 B .. 3 MiB");
        var big = Aead.Seal(RandomNumberGenerator.GetBytes(2 * c + 10), key, "t"); var bad = (byte[])big.Clone(); bad[100] ^= 1;
        Ok(Throws(() => Aead.Open(bad, key, "t")) && Throws(() => Aead.Open(big, key, "x")) && Throws(() => Aead.Open(big[..^30], key, "t")) && Throws(() => Aead.Open(big[..(Aead.HeaderSize + 2 * (c + 16))], key, "t")), "tampered, swapped and cut files are refused");

        Fresh(root); Store.Init(root);
        const string marker = "SECRET-MARKER-ölçü";
        var nb = Notebook.Default(); var items = nb.Sections[1].Pages[0].Items;
        items.Add(new Item { Kind = Kind.Note, Text = marker });
        var photo = Path.Combine(root, "photo.png"); Backdrop.Get("sky").Preview(3000, 2000, 30).Save(photo, Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
        var img = Store.ImportFile(photo); File.Delete(photo);
        var blob = RandomNumberGenerator.GetBytes(2_600_000); var bin = Store.ImportBytes(blob, ".bin");
        items.Add(new Item { Kind = Kind.Image, Media = img }); items.Add(new Item { Kind = Kind.File, Media = bin });
        var json = Store.Serialize(nb); Store.WriteJson(json); Store.WriteJson(json);
        Dictionary<string, string> Snap() => Directory.GetFiles(root, "*", SearchOption.AllDirectories).ToDictionary(f => Path.GetRelativePath(root, f), f => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(f))));
        var before = Snap();

        var code = Vault.Enable("pa55word"); Vault.FailAfterFiles = 2; Ok(Throws(() => Vault.Convert()), "encrypting is interrupted (simulated)"); Vault.FailAfterFiles = -1;
        Store.Init(root); Ok(Vault.Locked && Throws(() => Store.Load()), "locked: nothing opens without the password");
        Ok(!Vault.Unlock("nope", false) && Vault.Unlock("pa55word", true) && Store.Load().AllItems().Any(x => x.item.Text == marker), "half encrypted: still opens");
        Vault.Convert(); var all = Directory.GetFiles(root, "*", SearchOption.AllDirectories).Where(f => !Path.GetFileName(f).StartsWith("keys.json")).ToList();
        Ok(!Vault.NeedsConversion && all.All(Aead.IsSealed) && !all.Any(f => File.ReadAllBytes(f).AsSpan().IndexOf("SECRET-MARKER"u8) >= 0), $"continued: all {all.Count} files are encrypted");
        Store.Init(root); Ok(Vault.TryUnlockRemembered(), "remembered key opens it (key kept by the " + (OperatingSystem.IsMacOS() ? "Keychain" : "test file") + ")");
        var open = Vault.PlainPath(Store.MediaPath(bin)); Ok(File.ReadAllBytes(open).AsSpan().SequenceEqual(blob), "decrypted copy for other apps"); Vault.CleanTemp(); Ok(!File.Exists(open), "…removed again");

        var file = Path.Combine(Path.GetDirectoryName(root), "b1" + Backup.Extension); Backup.Create(json, file, false);
        var h = Backup.ReadHeader(file); var master = Backup.MasterFrom(h, "pa55word", false);
        Ok(master != null && Backup.MasterFrom(h, "x", false) == null && Backup.MasterFrom(h, code, true) is byte[] m2 && m2.AsSpan().SequenceEqual(master), "backup: opens with password or recovery code only");
        using (var o = Backup.OpenBackup(file, master))
        {
            var big2 = Path.Combine(Path.GetDirectoryName(root), "small.png"); File.WriteAllBytes(big2, All(o.Zip.GetEntry("media/" + img).Open())); var sz = U.ImageSize(big2);
            Ok(o.Json == json && sz.Width == 2560 && Math.Abs(sz.Height - 1707) < 2, $"backup: notebook inside, 3000 px photo scaled to {sz.Width}×{sz.Height}");
            Ok(All(o.Zip.GetEntry("media/" + bin).Open()).AsSpan().SequenceEqual(blob), "backup: other media untouched");
        }
        var cut = File.ReadAllBytes(file); cut[^40] ^= 1; File.WriteAllBytes(file + ".x", cut); Ok(Throws(() => Backup.OpenBackup(file + ".x", master).Dispose()), "backup: a changed file is refused");
        Ok(Vault.Disable("pa55word") && !Vault.Enabled, "encryption off");
        var after = Snap(); Ok(before.Count == after.Count && before.All(kv => after.GetValueOrDefault(kv.Key) == kv.Value), "every file is exactly as before");
    }

    // =============================================================== Windows → Mac
    static void FromWindows(string dir)
    {
        var d = Path.Combine(dir, "windows-made"); Fresh(d);
        using (var z = new ZipArchive(typeof(MacTests).Assembly.GetManifestResourceStream("windows-made.sample"))) z.ExtractToDirectory(d);
        var want = File.ReadAllText(Path.Combine(d, "expected.json"));
        Store.Init(Path.Combine(d, "plain")); var bytes = File.ReadAllBytes(Store.DataFile); Same("Windows notebook", want);
        var nb = Store.Load(); Ok(Store.Serialize(nb).Length > 1000 && File.ReadAllBytes(Store.DataFile).AsSpan().SequenceEqual(bytes), "opening changes nothing on the disk");
        var media = Directory.GetFiles(Store.MediaDir).ToDictionary(Path.GetFileName, File.ReadAllBytes);
        int rich = 0;
        foreach (var it in nb.AllItems().Select(x => x.item).Where(i => i.Rich != null))
        {
            var e = new RichEditor(); e.Load(it.Rich, it.Text);
            Ok(e.PlainText == it.Text && !e.Dirty && e.Rich != null, "rich note from Windows reads the same: " + it.Text.Replace("\n", " | ")); rich++;
        }
        Ok(rich > 0, rich + " rich note(s) checked");
        foreach (var it in nb.AllItems().Select(x => x.item).Where(i => i.Kind == Kind.Image)) Ok(U.LoadImage(Store.PathOf(it), 300) is { } b && b.PixelWidth == 300, "photo opens");
        if (OperatingSystem.IsMacOS()) foreach (var f in Directory.GetFiles(Store.MediaDir, "*.mp3")) { var (du, pk) = AudioInfo.Analyze(f); Ok(du is > 1.5 and < 2.6 && pk.Max() > 0.9, $"mp3 recorded on Windows plays here: {du:0.0} s"); }

        Store.Init(Path.Combine(d, "locked"));
        Ok(Vault.Locked && !Vault.Unlock("yanlış", false) && Vault.Unlock(Password, false), "Windows-encrypted notebook: the password opens it, a wrong one doesn't"); Same("Windows-encrypted notebook", want);
        Ok(media.All(m => All(Vault.OpenRead(Store.MediaPath(m.Key))).AsSpan().SequenceEqual(m.Value)), $"Windows-encrypted media: {media.Count} files equal");
        var code = File.ReadAllText(Path.Combine(d, "recovery.txt"));
        Store.Init(Path.Combine(d, "locked")); Ok(Vault.UnlockWithRecovery(code, "yeni parola", false), "recovery code from Windows opens it"); Vault.Lock();
        foreach (var (f, pw) in new[] { ("backup-pw", BackupPassword), ("backup-nb", Password) })
        {
            var path = Path.Combine(d, f + Backup.Extension); var h = Backup.ReadHeader(path); var m = Backup.MasterFrom(h, pw, false);
            Ok(m != null, "Windows backup " + f + " opens");
            var root = Path.Combine(d, "restored-" + f); Store.Init(root); var empty = Store.Serialize(new Notebook { Sections = { new Section() } }); Store.WriteJson(empty);
            using (var o = Backup.OpenBackup(path, m)) Ok(File.Exists(Backup.Restore(o, empty)), "restored, with a safety copy first");
            Same("restored " + f, want); Ok(media.All(x => File.ReadAllBytes(Store.MediaPath(x.Key)).AsSpan().SequenceEqual(x.Value)), "its media too");
        }
        Ok(Backup.MasterFrom(Backup.ReadHeader(Path.Combine(d, "backup-nb" + Backup.Extension)), code, true) != null, "Windows backup opens with the recovery code");
    }

    // =============================================================== Mac → Windows
    static void ForWindows(string dir)
    {
        var d = Path.Combine(dir, "mac-made"); Fresh(d);
        Copy(Path.Combine(dir, "windows-made", "plain"), Path.Combine(d, "plain"));
        Store.Init(Path.Combine(d, "plain")); var nb = Store.Load(); var p = nb.Sections[1].Pages[0];
        // one note edited here, one written here from scratch
        var edited = p.Items.First(i => i.Rich != null); var e = new RichEditor { IsReadOnly = false }; e.Load(edited.Rich, edited.Text); e.SetCaretFromPoint(null); e.Format("bold", null);
        Type(e, " Mac'te eklendi: ğüşİ 🍏"); edited.Rich = e.Rich; edited.Text = e.PlainText;
        Ok(edited.Text.EndsWith("🍏") && edited.Rich.Contains("Mac'te"), "Windows note edited on the Mac: " + edited.Text.Replace("\n", " | "));
        var fresh = new Item { Kind = Kind.Note, Z = 50, X = 900, Color = "green" }; e = new RichEditor { IsReadOnly = false }; e.Load(null, "");
        e.Format("bullets", null); Type(e, "madde ışık"); e.Format("color", "#D23A3A"); Type(e, " kırmızı & <küçük>"); fresh.Rich = e.Rich; fresh.Text = e.PlainText; p.Items.Add(fresh);
        Ok(fresh.Rich != null, "note written on the Mac: " + fresh.Text);
        var tone = Path.Combine(d, "tone.wav"); AudioInfo.MakeTone(tone, 2, 330); var (name, dur) = Recorder.Finish(tone);
        p.Items.Add(new Item { Kind = Kind.Audio, Z = 51, Media = name, Duration = dur, Title = "Mac sesi" }); Ok(Path.GetExtension(name) == (OperatingSystem.IsMacOS() ? ".m4a" : ".wav"), "sound recorded on the Mac: " + name);
        var json = Store.Serialize(nb); Store.WriteJson(json); File.WriteAllText(Path.Combine(d, "expected.json"), Utc(Store.Serialize(Store.Load())));
        BackupKeys.SetPassword(BackupPassword); Backup.Create(json, Path.Combine(d, "backup-pw" + Backup.Extension), true);
        Copy(Path.Combine(d, "plain"), Path.Combine(d, "locked")); Store.Init(Path.Combine(d, "locked"));
        File.WriteAllText(Path.Combine(d, "recovery.txt"), Vault.Enable(Password)); Vault.Convert(); Backup.Create(json, Path.Combine(d, "backup-nb" + Backup.Extension), true);
        Ok(Vault.Enabled && !Vault.NeedsConversion, "mac-made notebook written for the Windows check"); Store.Init(Path.Combine(dir, "other"));   // the next tests write elsewhere
    }

    static void Type(RichEditor e, string s) => e.RaiseEvent(new Avalonia.Input.TextInputEventArgs { RoutedEvent = Avalonia.Input.InputElement.TextInputEvent, Text = s, Source = e });
}
#endif
