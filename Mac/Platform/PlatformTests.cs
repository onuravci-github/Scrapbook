#if LOCAL_TESTS
using System.Buffers.Binary;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Avalonia;
using Creaps.Updates;

namespace Scrapbook.Core
{
    using Bitmap = Avalonia.Media.Imaging.Bitmap;
    using Dispatcher = Avalonia.Threading.Dispatcher;
    using DispatcherFrame = Avalonia.Threading.DispatcherFrame;
    using DispatcherPriority = Avalonia.Threading.DispatcherPriority;
    using DispatcherTimer = Avalonia.Threading.DispatcherTimer;
    using PixelSize = Avalonia.PixelSize;
    using WriteableBitmap = Avalonia.Media.Imaging.WriteableBitmap;
    using WebPane = Scrapbook.UI.WebPane;

    /// <summary>
    /// Tests of everything in Mac\Platform (only in self-test builds). They need CREAPS_DATA_DIR, never touch the microphone and
    /// make no sound. <see cref="Run"/> works with any Avalonia setup (headless too); the web page test needs a real window and
    /// runs with --platformtest=folder, see <see cref="TryRun"/>.
    /// </summary>
    public static unsafe class PlatformTests
    {
        static readonly bool Mac = OperatingSystem.IsMacOS();
        static Action<bool, string> ok;
        static string dir;

        /// <summary>The tests in groups; call them on the UI thread after <see cref="Prepare"/>. TestHost gives each its own time limit.</summary>
        public static (string name, Action run)[] Groups =>
        [
            ("layouts", Layouts), ("wav", Wav), ("player", () => PlayerStates(AudioInfo.MakeTone(File_("tone.wav"), 1.5, 440))), ("recording saved", Recording),
            ("local key", LocalKey), ("single instance", Instance), ("login item", Login), ("update", Update),
            .. Mac ? new (string, Action)[] { ("trash", Trash), ("pictures", Pictures), ("formats", Formats), ("video", () => Video(false)), ("turned video", () => Video(true)), ("app swap", Swap), ("system calls", SystemCalls) } : [("other systems", OtherSystems)],
            ("helper", Helpers), ("ending", Ending)
        ];

        /// <summary>A line that only explains; it counts as neither passed nor failed.</summary>
        static void Note(string text) => Console.WriteLine("note " + text);

        /// <summary>dir is a folder for test files.</summary>
        public static void Prepare(Action<bool, string> check, string folder)
        {
            ok = check; dir = Path.GetFullPath(folder);
            Directory.CreateDirectory(dir);
            if (!AppPaths.IsTest) throw new InvalidOperationException("CREAPS_DATA_DIR must be set");
            if (Store.Root == null) Store.Init(Path.Combine(dir, "notebook"));
        }

        static void Check(bool good, string name, object info = null) => ok(good, name + (info == null ? "" : "  [" + info + "]"));
        static string File_(string name) => Path.Combine(dir, name);
        static bool Throws<T>(Action a) where T : Exception { try { a(); return false; } catch (T) { return true; } }

        [DllImport(ObjC.CoreFoundation)] static extern int CFRunLoopRunInMode(IntPtr mode, double seconds, byte once);

        /// <summary>Lets the app's message loop (and macOS' own) run until the condition holds, at most the given time.</summary>
        static bool Wait(double seconds, Func<bool> until)
        {
            var frame = new DispatcherFrame();
            var sw = Stopwatch.StartNew();
            var t = new DispatcherTimer(TimeSpan.FromMilliseconds(10), DispatcherPriority.Normal, (_, _) =>
            {
                if (Mac) CFRunLoopRunInMode(ObjC.Const(ObjC.CoreFoundation, "kCFRunLoopDefaultMode"), 0.002, 0);   // AVPlayer reports on the main queue
                if (until() || sw.Elapsed.TotalSeconds > seconds) frame.Continue = false;
            });
            t.Start(); Dispatcher.UIThread.PushFrame(frame); t.Stop();
            return until();
        }

        static void Sleep(double seconds) => Wait(seconds, () => false);

        // ---------------------------------------------------------------- everywhere

        static void Layouts()
        {
            Check(sizeof(ObjC.CMTime) == 24 && sizeof(ObjC.CGAffineTransform) == 48 && sizeof(ObjC.CGSize) == 16 && sizeof(ObjC.CGRect) == 32, "struct sizes");
            Check(Math.Abs(ObjC.CMTime.From(12.345).Seconds - 12.345) < 0.001 && default(ObjC.CMTime).Seconds == 0 && new ObjC.CMTime { Value = 5, Scale = 1, Flags = 1 | 16 }.Seconds == 0, "times");
            // 3×2 picture 1 2 3 / 4 5 6, turned clockwise
            uint[] src = [1, 2, 3, 4, 5, 6], dst = new uint[6];
            string Turn(int t) { fixed (uint* s = src, d = dst) VideoPlayer.CopyTurned((byte*)s, 3, 2, 12, (byte*)d, t % 2 == 0 ? 12 : 8, t); return string.Join("", dst); }
            Check(Turn(0) == "123456" && Turn(1) == "415263" && Turn(2) == "654321" && Turn(3) == "362514", "video pictures are turned", string.Join(" ", Enumerable.Range(0, 4).Select(Turn)));
        }

        /// <summary>A WAV with the same half-loud square wave in any sample format; extra chunks and the extensible header included.</summary>
        static string MakeWav(string name, int bits, bool isFloat, int channels, bool odd)
        {
            var m = new MemoryStream();
            using var w = new BinaryWriter(m, Encoding.ASCII, true);
            const int rate = 8000, frames = 8000;
            int size = frames * channels * bits / 8;
            w.Write("RIFF"u8); w.Write(0); w.Write("WAVE"u8);
            if (odd) { w.Write("LIST"u8); w.Write(3); w.Write(new byte[4]); }   // odd size: one padding byte
            w.Write("fmt "u8); w.Write(odd ? 40 : 16); w.Write((ushort)(odd ? 0xFFFE : isFloat ? 3 : 1)); w.Write((short)channels); w.Write(rate); w.Write(rate * channels * bits / 8); w.Write((short)(channels * bits / 8)); w.Write((short)bits);
            if (odd) { w.Write((short)22); w.Write((short)bits); w.Write(0); w.Write((ushort)(isFloat ? 3 : 1)); w.Write(new byte[14]); }
            w.Write("data"u8); w.Write(odd ? 0 : size);   // 0: like a recording that was cut off
            for (int i = 0; i < frames; i++)
                for (int c = 0; c < channels; c++)
                {
                    double v = i < frames / 2 ? 0.25 : -0.5;
                    if (isFloat) { if (bits == 32) w.Write((float)v); else w.Write(v); }
                    else if (bits == 8) w.Write((byte)(128 + v * 128));
                    else { long x = (long)(v * (1L << (bits - 1))); for (int b = 0; b < bits / 8; b++) w.Write((byte)(x >> (8 * b))); }
                }
            File.WriteAllBytes(File_(name), m.ToArray());
            return File_(name);
        }

        static void Wav()
        {
            foreach (var (bits, fl) in new[] { (8, false), (16, false), (24, false), (32, false), (32, true), (64, true) })
                foreach (var odd in new[] { false, true })
                {
                    var (d, p) = AudioInfo.Analyze(MakeWav("f.wav", bits, fl, odd ? 2 : 1, odd), 10);
                    float half = (float)Math.Round(Math.Pow(0.5, 0.7), 3);
                    Check(d == 1 && p.Take(5).All(x => Math.Abs(x - half) < 0.01) && p.Skip(5).All(x => x == 1), $"wav {bits} bit{(fl ? " float" : "")}{(odd ? " stereo, extensible, no size" : "")}", d + ": " + string.Join(" ", p));
                }
            var tone = AudioInfo.MakeTone(File_("tone.wav"), 1.5, 440);
            var (dur, peaks) = AudioInfo.Analyze(tone);
            Check(Math.Abs(dur - 1.5) < 0.001 && peaks.Length == 160 && peaks.Max() == 1 && peaks[0] < 0.5 && peaks.All(x => x >= 0), "tone analysis", dur);
            Check(new FileInfo(tone).Length == 44 + 66150 * 2, "tone file size", new FileInfo(tone).Length);
            File.WriteAllBytes(File_("empty.wav"), []);
            File.WriteAllText(File_("text.ogg"), "this is not a sound");
            Check(Throws<NotSupportedException>(() => AudioInfo.Analyze(File_("text.ogg"))) && Throws<NotSupportedException>(() => AudioInfo.Analyze(File_("empty.wav"))), "not a sound: clear exception");
            Check(Throws<FileNotFoundException>(() => AudioInfo.Analyze(File_("missing.wav"))), "missing file: clear exception");
        }

        [DllImport("/System/Library/Frameworks/CoreAudio.framework/CoreAudio")]
        static extern int AudioObjectGetPropertyData(uint obj, uint* address, uint qualifierSize, IntPtr qualifier, uint* size, uint* data);

        /// <summary>Is there anything to play on? (A build Mac may have no sound device: AVAudioPlayer's clock then stands still.)</summary>
        static bool HasOutput()
        {
            if (!Mac) return true;
            uint* address = stackalloc uint[] { 0x644F7574 /* dOut */, 0x676C6F62 /* glob */, 0 };
            uint size = 4, device = 0;
            return AudioObjectGetPropertyData(1, address, 0, IntPtr.Zero, &size, &device) == 0 && device != 0;
        }

        static void PlayerStates(string file)
        {
            var ext = Path.GetExtension(file);
            if (!HasOutput()) { Check(true, "player" + ext + ": skipped, this Mac has no sound output"); return; }
            int changed = 0;
            void On() => changed++;
            Player.Changed += On;
            try
            {
                Player.Speed = 1;
                Player.Play("a", file, -1, 0);
                Check(Player.IsPlaying("a") && !Player.IsPlaying("b") && Player.CurrentId == "a" && changed > 0, "player" + ext + ": starts");
                Check(Math.Abs(Player.Length - 1.5) < 0.12, "player" + ext + ": length", Player.Length);
                bool moved = Wait(3, () => Player.Position > 0.3);
                Check(moved && Player.Position < 1.4, "player" + ext + ": position moves", Player.Position);
                Player.Pause();
                var at = Player.Position; Sleep(0.25);
                Check(!Player.IsPlaying("a") && Player.CurrentId == "a" && Math.Abs(Player.Position - at) < 0.05, "player" + ext + ": pause holds the position", at + " " + Player.Position);
                Player.Seek(1.0);
                Check(Math.Abs(Player.Position - 1.0) < 0.05, "player" + ext + ": seek", Player.Position);
                Player.SetVolume("a", 0);
                Player.Speed = 2;
                changed = 0;
                Player.Play("a", file, -1, 0);
                changed = 0;
                Check(Wait(3, () => !Player.IsPlaying("a") && changed > 0) && Player.CurrentId == "a" && Player.Position < 0.05, "player" + ext + ": end is reported and rewound", Player.Position);
                Player.Speed = 1;
                Player.Play("b", file, 0.5, 0);
                Check(Player.IsPlaying("b") && !Player.IsPlaying("a") && Player.Position >= 0.45, "player" + ext + ": only one sound at a time", Player.Position);
                Player.Stop();
                Check(Player.CurrentId == null && !Player.IsPlaying("b") && Player.Position == 0 && Player.Length == 0, "player" + ext + ": stop");
                Check(Throws<FileNotFoundException>(() => Player.Play("c", File_("missing.wav"), -1, 0)) && Player.CurrentId == null, "player" + ext + ": missing file");
            }
            finally { Player.Changed -= On; Player.Speed = 1; Player.Stop(); }
        }

        static void Recording()
        {
            var wav = AudioInfo.MakeTone(File_("rec.wav"), 2, 330);
            var before = AudioInfo.Analyze(wav, 40).peaks;
            var (name, d) = Recorder.Finish(wav);
            var file = Store.MediaPath(name);
            Check(!File.Exists(wav) && File.Exists(file) && Math.Abs(d - 2) < 0.001 && name.EndsWith(Mac ? ".m4a" : ".wav"), "recording lands in the media folder", name);
            var (d2, after) = AudioInfo.Analyze(file, 40);
            Check(Math.Abs(d2 - 2) < 0.1 && before.Zip(after, (x, y) => Math.Abs(x - y)).Average() < 0.08, "recording keeps length and waveform", d2 + ", difference " + before.Zip(after, (x, y) => Math.Abs(x - y)).Average());
            if (Mac)
            {
                var head = File.ReadAllBytes(file).AsSpan(4, 8).ToArray();
                Check(Encoding.ASCII.GetString(head).StartsWith("ftypM4A"), "recording is an m4a file", Encoding.ASCII.GetString(head));
                var m4a = File_("tone.m4a");
                Recorder.ToM4a(AudioInfo.MakeTone(File_("tone2.wav"), 1.5, 440), m4a);
                PlayerStates(m4a);
            }
        }

        static void LocalKey()
        {
            Dpapi.ForgetTestKey();
            var secret = RandomNumberGenerator.GetBytes(32);
            Check(Throws<CryptographicException>(() => Dpapi.Unprotect(new byte[60], "a")) && Throws<CryptographicException>(() => Dpapi.Unprotect([1, .. new byte[40]], "a")), "no key yet: refused, not created");
            var box = Dpapi.Protect(secret, "a");
            Check(box.Length == 61 && box[0] == 1 && !box.AsSpan(29).SequenceEqual(secret) && Dpapi.Unprotect(box, "a").AsSpan().SequenceEqual(secret), "round trip");
            Dpapi.Forget();   // read again from the Keychain (or the test file)
            Check(Dpapi.Unprotect(box, "a").AsSpan().SequenceEqual(secret), "round trip with the stored key");
            Check(!Dpapi.Protect(secret, "a").AsSpan().SequenceEqual(box), "never the same twice");
            Check(Throws<CryptographicException>(() => Dpapi.Unprotect(box, "b")), "other purpose: refused");
            var bad = (byte[])box.Clone(); bad[^1] ^= 1;
            Check(Throws<CryptographicException>(() => Dpapi.Unprotect(bad, "a")) && Throws<CryptographicException>(() => Dpapi.Unprotect(box[..20], "a")), "changed or cut data: refused");
            Check(Dpapi.Unprotect(Dpapi.Protect([], "x"), "x").Length == 0, "empty data");
            Dpapi.ForgetTestKey();
            Check(Throws<CryptographicException>(() => Dpapi.Unprotect(box, "a")), "key gone: refused");
            Dpapi.Protect(secret, "a");
            Check(Throws<CryptographicException>(() => Dpapi.Unprotect(box, "a")), "new key doesn't open old data");
            Dpapi.ForgetTestKey();
        }

        static void Instance()
        {
            foreach (var id in new[] { AppPaths.InstanceName + ".t", AppPaths.InstanceName + "." + new string('x', 90) })
            {
                int woke = 0, quits = 0;
                var kind = id.Length > 80 ? " (long path)" : "";
                Check(SingleInstance.TryBecomeFirst(id, () => woke++, () => quits++), "first copy" + kind);
                Check(!SingleInstance.TryBecomeFirst(id, null, null), "second copy is refused" + kind);
                SingleInstance.Signal(id, false); SpinWait.SpinUntil(() => woke == 1, 3000);
                SingleInstance.Signal(id, false); SpinWait.SpinUntil(() => woke == 2, 3000);
                SingleInstance.Signal(id, true); SpinWait.SpinUntil(() => quits == 1, 3000);
                Check(woke == 2 && quits == 1, "signals arrive" + kind, woke + " " + quits);
                SingleInstance.Release(id);
                var sw = Stopwatch.StartNew();
                SingleInstance.Signal(id, true);
                Check(sw.ElapsedMilliseconds < 1500, "nobody there: quit returns at once" + kind, sw.ElapsedMilliseconds + " ms");
                // what a crash leaves behind: a lock file nobody holds and a socket nobody listens on
                File.WriteAllText(Path.Combine(AppPaths.Data, id + ".lock"), "");
                using (var dead = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified)) dead.Bind(new UnixDomainSocketEndPoint(SingleInstance.SocketFile(id)));
                Check(SingleInstance.TryBecomeFirst(id, () => woke++, null), "starts after a crash" + kind);
                SingleInstance.Signal(id, false);
                Check(SpinWait.SpinUntil(() => woke == 3, 3000), "listens after a crash" + kind);
                SingleInstance.Release(id);
            }
        }

        static void Login()
        {
            if (!Mac) Check(!LoginItem.Set(true) && !LoginItem.On && !LoginItem.Installed, "login item does nothing on other systems");
            else Check(!LoginItem.Set(true) && !LoginItem.On, "login item is not touched in tests");
            LoginItem.TestFolder = File_("Launch & Agents");
            try
            {
                Check(LoginItem.Set(true) && LoginItem.On, "login item written");
                var file = Path.Combine(LoginItem.TestFolder, AppPaths.Id + ".plist");
                var x = System.Xml.Linq.XDocument.Parse(File.ReadAllText(file).Replace("<!DOCTYPE plist PUBLIC \"-//Apple//DTD PLIST 1.0//EN\" \"http://www.apple.com/DTDs/PropertyList-1.0.dtd\">", ""));
                var strings = x.Descendants("string").Select(s => s.Value).ToList();
                Check(strings.SequenceEqual([AppPaths.Id, "/usr/bin/open", "-g", "-a", Environment.ProcessPath, "--args", "--tray", AppPaths.Id]), "login item content", string.Join(" | ", strings));
                if (Mac) Check(Native.Tool("/usr/bin/plutil", 5000, "-lint", file).exit == 0, "login item passes plutil");
                Check(LoginItem.Set(true) && LoginItem.Set(false) && !LoginItem.On && !File.Exists(file) && LoginItem.Set(false), "login item removed");
            }
            finally { LoginItem.TestFolder = null; }
        }

        /// <summary>A tiny web server on this computer that plays GitHub.</summary>
        sealed class FakeGitHub : IDisposable
        {
            readonly TcpListener l = new(IPAddress.Loopback, 0);
            public readonly Dictionary<string, byte[]> Files = new();
            public string Url => "http://127.0.0.1:" + ((IPEndPoint)l.LocalEndpoint).Port;
            public FakeGitHub() { l.Start(); new Thread(Serve) { IsBackground = true }.Start(); }
            void Serve()
            {
                try
                {
                    while (true)
                    {
                        using var c = l.AcceptTcpClient();
                        using var s = c.GetStream();
                        var r = new StreamReader(s, Encoding.ASCII, false, 1024, true);
                        var path = (r.ReadLine() ?? "").Split(' ').ElementAtOrDefault(1) ?? "";
                        while (!string.IsNullOrEmpty(r.ReadLine())) { }
                        bool found = Files.TryGetValue(path, out var body);
                        body ??= [];
                        s.Write(Encoding.ASCII.GetBytes($"HTTP/1.1 {(found ? "200 OK" : "404 Not Found")}\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n"));
                        s.Write(body);
                    }
                }
                catch (Exception e) when (e is SocketException or ObjectDisposedException or IOException) { }
            }
            public void Dispose() => l.Stop();
        }

        static T Get<T>(Task<T> t) { Wait(20, () => t.IsCompleted); return t.GetAwaiter().GetResult(); }

        static void Update()
        {
            Check(!MacUpdate.CanUpdate && System.Text.RegularExpressions.Regex.IsMatch(MacUpdate.Version, @"^\d+\.\d+\.\d+$"), "a test build is never updated", MacUpdate.Version);
            string api = UpdateCheck.ApiBase, down = UpdateCheck.DownloadBase;
            using var hub = new FakeGitHub();
            UpdateCheck.ApiBase = UpdateCheck.DownloadBase = hub.Url;
            try
            {
                const string latest = "/repos/onuravci-github/Scrapbook/releases/latest", files = "/onuravci-github/Scrapbook/releases/download/v9.1.0/", zip = "Scrapbook-9.1.0-Mac-arm64.zip";
                void Release(string baseUrl, params string[] names) => hub.Files[latest] = Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(new
                {
                    tag_name = "v9.1.0", name = "Scrapbook 9.1.0", body = "New things\r\n\r\n## Türkçe\r\nYeni şeyler\r\n",
                    assets = names.Select(n => new { name = n, size = 5, browser_download_url = baseUrl + files + n }).ToArray(),
                }));
                UpdateInfo Ask(string version, string arch = "arm64") => Get(MacUpdate.Check(version, arch));

                Check(Ask("0.0.1").Status == UpdateStatus.NotFound, "no release");
                Release(hub.Url, "Scrapbook-9.1.0-Setup.exe", zip, zip + ".sha256");
                var i = Ask("0.0.1");
                Check(i.Status == UpdateStatus.Available && i.Version == "9.1.0" && i.SetupName == zip && i.SetupUrl == hub.Url + files + zip && i.Notes("en") == "New things" && i.Notes("tr") == "Yeni şeyler", "newer version found", i.Message);
                Check(Ask("9.1.0").Status == UpdateStatus.UpToDate && Ask("10.0").Status == UpdateStatus.UpToDate, "same or older: up to date");
                Check(Ask("0.0.1", "x64").Status == UpdateStatus.UpToDate, "no file for this Mac: not offered");
                Release("https://example.com", zip, zip + ".sha256");
                Check(Ask("0.0.1").Status == UpdateStatus.Failed, "foreign download address refused");
                hub.Files[latest] = "{"u8.ToArray();
                Check(Ask("0.0.1").Status == UpdateStatus.Failed, "broken answer");

                var tmp = Directory.CreateDirectory(File_("update")).FullName;
                hub.Files[files + zip] = "hello"u8.ToArray();
                hub.Files[files + zip + ".sha256"] = Encoding.ASCII.GetBytes(new string('0', 64) + "  " + zip + "\n");
                var wrong = MacUpdate.Fetch(i, tmp);
                Wait(20, () => wrong.IsCompleted);
                Check(wrong.Exception?.InnerException is InvalidDataException { Message: "SHA-256 mismatch" }, "wrong checksum refused", wrong.Exception?.InnerException?.Message);
                if (Mac)
                {
                    var app = Path.Combine(tmp, "src", "Scrapbook.app"); Directory.CreateDirectory(Path.Combine(app, "Contents", "MacOS")); File.WriteAllText(Path.Combine(app, "Contents", "MacOS", "Scrapbook"), "new");
                    Native.Tool("/usr/bin/ditto", 20_000, "-c", "-k", "--keepParent", app, Path.Combine(tmp, "good.zip"));
                    var bytes = File.ReadAllBytes(Path.Combine(tmp, "good.zip"));
                    hub.Files[files + zip] = bytes;
                    hub.Files[files + zip + ".sha256"] = Encoding.ASCII.GetBytes(Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant() + "  " + zip + "\n");
                    var fresh = Get(MacUpdate.Fetch(i, Directory.CreateDirectory(Path.Combine(tmp, "get")).FullName));
                    Check(File.ReadAllText(Path.Combine(fresh, "Contents", "MacOS", "Scrapbook")) == "new", "good package unpacked");
                }
                hub.Dispose();
                Check(Ask("0.0.1").Status == UpdateStatus.Offline, "no connection");
            }
            finally { UpdateCheck.ApiBase = api; UpdateCheck.DownloadBase = down; }
        }

        // ---------------------------------------------------------------- other systems

        static void OtherSystems()
        {
            Check(!Native.Recycle(File_("tone.wav")) && File.Exists(File_("tone.wav")) && Native.FileIcon(".pdf") == null && Native.Thumbnail(File_("tone.wav"), 100) == null && Native.ToPng(File_("tone.wav")) == null && !Native.ReduceMotion, "safe answers");
            Native.TrimMemory(); Native.ShowInFolder(File_("tone.wav")); Sound.PlayPcm(new float[10], 44100, 1); Recorder.OpenPrivacySettings();
            Check(Throws<PlatformNotSupportedException>(() => Native.Open("https://example.com")), "open: refused");
            Check(Recorder.DeviceCount == 0 && !Recorder.PermissionDenied && !Get(Recorder.AskPermission()) && Throws<InvalidOperationException>(() => new Recorder().Start()), "no microphone");
            bool failed = false, webFailed = false;
            using var v = new VideoPlayer(File_("tone.wav"));
            v.Failed += () => failed = true;
            v.Play(); v.Position = 3; v.Pause(); v.Stop();
            using var w = new WebPane();
            w.Failed += () => webFailed = true;
            w.Source = new Uri("https://example.com/");
            Check(Wait(3, () => failed && webFailed) && v.Position == 0 && v.Frame == null && !w.CanGoBack && w.Source.Host == "example.com", "video and web page report that they can't");
        }

        // ---------------------------------------------------------------- macOS

        static void Trash()
        {
            var f = File_("çöp testi " + Guid.NewGuid().ToString("N")[..6] + ".txt");
            File.WriteAllText(f, "x");
            Check(Native.Recycle(f) && !File.Exists(f), "moves to the Trash");
            Check(!Native.Recycle(f), "missing file: false");
        }

        /// <summary>Left half red, right half blue.</summary>
        static string MakePng(string name, int w, int h)
        {
            using var b = new WriteableBitmap(new PixelSize(w, h), new Avalonia.Vector(96, 96), Avalonia.Platform.PixelFormat.Bgra8888, Avalonia.Platform.AlphaFormat.Opaque);
            using (var fb = b.Lock()) for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) ((uint*)(fb.Address + y * fb.RowBytes))[x] = x < w / 2 ? 0xFFFF0000 : 0xFF0000FF;
#pragma warning disable CS0618
            b.Save(File_(name));
#pragma warning restore CS0618
            return File_(name);
        }

        /// <summary>Colour at a relative place: "red", "blue" or the value.</summary>
        static string Colour(Bitmap b, double x, double y)
        {
            var px = new uint[1];
            fixed (uint* p = px) b.CopyPixels(new Avalonia.PixelRect((int)(b.PixelSize.Width * x), (int)(b.PixelSize.Height * y), 1, 1), (IntPtr)p, 4, 4);
            // thumbnails may come back as RGBA: tell by the format
            uint v = px[0], r = v >> 16 & 255, g = v >> 8 & 255, l = v & 255;
            if (b.Format == Avalonia.Platform.PixelFormat.Rgba8888) (r, l) = (l, r);
            return r > 180 && l < 90 && g < 90 ? "red" : l > 180 && r < 90 && g < 90 ? "blue" : $"{r},{g},{l}";
        }

        [DllImport("/System/Library/Frameworks/Metal.framework/Metal")] static extern IntPtr MTLCreateSystemDefaultDevice();

        /// <summary>One of Apple's own tools does the same job: tells a fault of this Mac from one of ours. Null = no end within the limit.</summary>
        static string Apple(int seconds, string exe, params string[] args)
        {
            var psi = new ProcessStartInfo(exe) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (var a in args) psi.ArgumentList.Add(a);
            using var p = Process.Start(psi);
            var text = Task.WhenAll(p.StandardOutput.ReadToEndAsync(), p.StandardError.ReadToEndAsync());
            if (!p.WaitForExit(seconds * 1000)) { p.Kill(true); return null; }
            return "code " + p.ExitCode + " " + (text.Wait(2000) ? string.Join(" ", text.Result).Trim().ReplaceLineEndings(" ") : "");
        }

        static void Pictures()
        {
            Note("this Mac: " + Apple(5, "/usr/sbin/sysctl", "kern.hv_vmm_present", "hw.model", "hw.ncpu") + ", graphics card for Metal: " + (new Helper("Metal", 5000).Ask(MTLCreateSystemDefaultDevice) is var gpu && gpu != IntPtr.Zero ? ObjC.Text(ObjC.Send(gpu, "name")) : "none"));
            var png = MakePng("two.png", 400, 200);
            bool answered = true;
            foreach (var what in new[] { png, ".pdf", "missing.xyzzy", "/Applications" })
            {
                // on a background thread like the cards; the message loop must go on meanwhile
                int turns = 0; var t = Stopwatch.StartNew(); var ask = Task.Run(() => Native.FileIcon(what));
                bool inTime = Wait(8, () => { turns++; return ask.IsCompleted; });
                using var i = inTime ? ask.Result : null;
                Check(inTime && (i == null || i.PixelSize.Width is >= 32 and <= 1024) && (t.ElapsedMilliseconds < 500 || turns > 20), "icon of " + Path.GetFileName(what) + " or an answer in time, without blocking", (i?.PixelSize.ToString() ?? "none") + " in " + t.ElapsedMilliseconds + " ms, " + turns + " turns of the loop");
                answered &= i != null;
            }
            if (!answered)
                Note("the same with Apple's own osascript, without our app: " + (Apple(20, "/usr/bin/osascript", "-l", "JavaScript", "-e", "ObjC.import('AppKit'); $.NSWorkspace.sharedWorkspace.iconForFile('/Applications').TIFFRepresentation.length") ?? "no answer in 20 s either: this Mac can't draw icons"));
            Check(answered || Get(Task.Run(() => { var s = Stopwatch.StartNew(); Native.FileIcon(png); return s.ElapsedMilliseconds; })) < 100, "a service that hangs is not waited for again");
            var sw = Stopwatch.StartNew();
            using (var t = Get(Task.Run(() => Native.Thumbnail(png, 100)))) Check(t?.PixelSize == new PixelSize(100, 50) && Colour(t, 0.2, 0.5) == "red" && Colour(t, 0.8, 0.5) == "blue", "thumbnail of a picture", t?.PixelSize + " " + (t == null ? "" : Colour(t, 0.2, 0.5)) + " " + sw.ElapsedMilliseconds + " ms");
            using (var t = Get(Task.Run(() => Native.Thumbnail(MakePdf(), 200)))) Check(t?.PixelSize.Height is > 100 and <= 200, "thumbnail of a PDF", t?.PixelSize);
            File.WriteAllBytes(File_("data.xyzzy"), new byte[100]);
            Check(Get(Task.Run(() => Native.Thumbnail(File_("data.xyzzy"), 100))) == null, "no thumbnail for unknown files");

            foreach (var (format, ext) in new[] { ("heic", ".heic"), ("tiff", ".tiff"), ("avif", ".avif") })
            {
                var f = File_("two" + ext);
                var (exit, output) = Native.Tool("/usr/bin/sips", 30_000, "-s", "format", format, png, "--out", f);
                if (exit != 0 || !File.Exists(f) || new FileInfo(f).Length == 0) { Check(ext != ".tiff", ext + " to PNG: skipped, sips can't make one here", output); continue; }
                var bytes = Native.ToPng(f);
                using var b = bytes == null ? null : new Bitmap(new MemoryStream(bytes));
                Check(b?.PixelSize == new PixelSize(400, 200) && Colour(b, 0.2, 0.5) == "red" && Colour(b, 0.8, 0.5) == "blue", ext + " to PNG", b?.PixelSize);
            }
            Check(Native.ToPng(File_("text.ogg")) == null, "not a picture: null");
        }

        /// <summary>A call that never comes back: answers within the limit, the next ones at once, and all is well again when it does come back.</summary>
        static void Helpers()
        {
            var h = new Helper("test", 400); using var gate = new ManualResetEventSlim();
            Check(h.Ask(() => 5) == 5 && h.Ask<int>(() => throw new IOException("on purpose"), 7) == 7, "helper: answers, and stands in after an error");
            var sw = Stopwatch.StartNew();
            Check(h.Ask(() => { gate.Wait(); return 1; }, -1) == -1 && sw.ElapsedMilliseconds is >= 350 and < 2000, "helper: a stuck call is given up", sw.ElapsedMilliseconds);
            sw.Restart();
            Check(h.Ask(() => 2, -1) == -1 && sw.ElapsedMilliseconds < 200, "helper: the next one doesn't wait", sw.ElapsedMilliseconds);
            gate.Set();
            Check(SpinWait.SpinUntil(() => h.Ask(() => 3, -1) == 3, 3000), "helper: works again when the service does");
        }

        /// <summary>The program's way out must not depend on anything that still runs or hangs.</summary>
        static void Ending()
        {
            var sw = Stopwatch.StartNew();
            var psi = new ProcessStartInfo(Environment.ProcessPath, "--endtest") { UseShellExecute = false };
            using var p = Process.Start(psi);
            bool gone = p.WaitForExit(15_000);
            if (!gone) p.Kill(true);
            Check(gone && p.ExitCode == 7, "the app ends although calls still hang", (gone ? p.ExitCode : null) + " after " + sw.ElapsedMilliseconds + " ms");
        }

        static string MakePdf()
        {
            var sb = new StringBuilder("%PDF-1.4\n");
            var at = new List<int>();
            void Obj(string s) { at.Add(sb.Length); sb.Append(at.Count).Append(" 0 obj\n").Append(s).Append("\nendobj\n"); }
            const string draw = "1 0 0 rg 20 20 160 160 re f";
            Obj("<</Type/Catalog/Pages 2 0 R>>"); Obj("<</Type/Pages/Kids[3 0 R]/Count 1>>"); Obj("<</Type/Page/Parent 2 0 R/MediaBox[0 0 200 200]/Contents 4 0 R>>"); Obj($"<</Length {draw.Length}>>\nstream\n{draw}\nendstream");
            int xref = sb.Length;
            sb.Append("xref\n0 5\n0000000000 65535 f \n");
            foreach (var a in at) sb.Append($"{a:0000000000} 00000 n \n");
            sb.Append($"trailer\n<</Size 5/Root 1 0 R>>\nstartxref\n{xref}\n%%EOF\n");
            File.WriteAllText(File_("page.pdf"), sb.ToString(), Encoding.ASCII);
            return File_("page.pdf");
        }

        static void Formats()
        {
            foreach (var (type, data, ext) in new[] { ("AIFF", "BEI16", ".aiff"), ("caff", "alac", ".caf") })
            {
                var f = File_("tone" + ext);
                var (exit, output) = Native.Tool("/usr/bin/afconvert", 30_000, "-f", type, "-d", data, AudioInfo.MakeTone(File_("t.wav"), 1, 440), f);
                Check(exit == 0 && Math.Abs(AudioInfo.Analyze(f).dur - 1) < 0.05, "reads " + ext, output);
            }
            Check(Throws<NotSupportedException>(() => Player.Play("x", File_("text.ogg"), -1, 0)) && Player.CurrentId == null, "unknown sound: clear exception");
            Sound.PlayPcm(new float[4410], 44100, 0); Sound.PlayPcm(new float[4410], 44100, 0);
            Check(true, "chime");
        }

        [DllImport(ObjC.CoreVideo)] static extern int CVPixelBufferCreate(IntPtr allocator, nuint w, nuint h, uint format, IntPtr attributes, IntPtr* result);
        [DllImport(ObjC.CoreVideo)] static extern int CVPixelBufferLockBaseAddress(IntPtr b, ulong flags);
        [DllImport(ObjC.CoreVideo)] static extern int CVPixelBufferUnlockBaseAddress(IntPtr b, ulong flags);
        [DllImport(ObjC.CoreVideo)] static extern byte* CVPixelBufferGetBaseAddress(IntPtr b);
        [DllImport(ObjC.CoreVideo)] static extern nuint CVPixelBufferGetBytesPerRow(IntPtr b);

        /// <summary>Two seconds of a red | blue picture as a QuickTime film (Motion JPEG), optionally marked "turn a quarter clockwise".</summary>
        static string MakeVideo(string name, int w, int h, bool turned, string codec = "jpeg")
        {
            var file = File_(name);
            File.Delete(file);
            using var pool = new ObjC.Pool();
            IntPtr K(string n) => ObjC.Const(ObjC.AVFoundation, n);
            IntPtr err = IntPtr.Zero;
            var writer = ObjC.Send(ObjC.Class("AVAssetWriter", ObjC.AVFoundation), "assetWriterWithURL:fileType:error:", ObjC.FileUrl(file), K("AVFileTypeQuickTimeMovie"), (IntPtr)(&err));
            if (writer == IntPtr.Zero) throw new IOException(ObjC.Error(err));
            var input = ObjC.Send(ObjC.Class("AVAssetWriterInput", ObjC.AVFoundation), "assetWriterInputWithMediaType:outputSettings:", K("AVMediaTypeVideo"),
                ObjC.Dict((K("AVVideoCodecKey"), ObjC.Str(codec)), (K("AVVideoWidthKey"), ObjC.Num((long)w)), (K("AVVideoHeightKey"), ObjC.Num((long)h))));
            if (turned) ObjC.Set(input, "setTransform:", new ObjC.CGAffineTransform { B = 1, C = -1, Tx = h });
            var adaptor = ObjC.Send(ObjC.Class("AVAssetWriterInputPixelBufferAdaptor", ObjC.AVFoundation), "assetWriterInputPixelBufferAdaptorWithAssetWriterInput:sourcePixelBufferAttributes:", input, IntPtr.Zero);
            ObjC.Send(writer, "addInput:", input);
            if (!ObjC.SendBool(writer, "startWriting")) throw new IOException(ObjC.Error(ObjC.Send(writer, "error")));
            ObjC.Set(writer, "startSessionAtSourceTime:", ObjC.CMTime.From(0));
            for (int i = 0; i < 40; i++)
            {
                SpinWait.SpinUntil(() => ObjC.SendBool(input, "isReadyForMoreMediaData"), 5000);
                IntPtr buf;
                if (CVPixelBufferCreate(IntPtr.Zero, (nuint)w, (nuint)h, 0x42475241, IntPtr.Zero, &buf) != 0) throw new IOException("pixel buffer");
                CVPixelBufferLockBaseAddress(buf, 0);
                byte* p = CVPixelBufferGetBaseAddress(buf); int row = (int)CVPixelBufferGetBytesPerRow(buf);
                for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) ((uint*)(p + y * row))[x] = x < w / 2 ? 0xFFFF0000 : 0xFF0000FF;
                CVPixelBufferUnlockBaseAddress(buf, 0);
                bool added = ObjC.SendBool(adaptor, "appendPixelBuffer:withPresentationTime:", buf, ObjC.CMTime.From(i / 20.0));
                ObjC.CFRelease(buf);
                if (!added) throw new IOException(ObjC.Error(ObjC.Send(writer, "error")));
            }
            ObjC.Send(input, "markAsFinished");
            ObjC.Set(writer, "endSessionAtSourceTime:", ObjC.CMTime.From(2));
            using var done = new ManualResetEventSlim();
            ObjC.WithBlock("v8@?0", (_, _) => done.Set(), block => ObjC.Send(writer, "finishWritingWithCompletionHandler:", block));
            if (!done.Wait(20_000) || ObjC.Send(writer, "status") != 2 /* completed */) throw new IOException("film not finished: " + ObjC.Error(ObjC.Send(writer, "error")));
            return file;
        }

        static void Video(bool turned)
        {
            var kind = turned ? "turned video" : "video";
            var file = MakeVideo(turned ? "turned.mov" : "film.mov", turned ? 320 : 1600, turned ? 180 : 900, turned);
            // turned clockwise, the left (red) half is on top
            bool Right(Bitmap b) => b != null && b.PixelSize == (turned ? new PixelSize(113, 200) : new PixelSize(200, 113)) | b.PixelSize == (turned ? new PixelSize(112, 200) : new PixelSize(200, 112)) && (turned ? Colour(b, 0.5, 0.2) + Colour(b, 0.5, 0.8) : Colour(b, 0.2, 0.5) + Colour(b, 0.8, 0.5)) == "redblue";
            using (var t = Get(Task.Run(() => Native.Thumbnail(file, 200)))) Check(Right(t), kind + ": thumbnail", t?.PixelSize);
            using (var t = Get(Task.Run(() => Native.FilmPicture(file, 200)))) Check(Right(t), kind + ": picture from the film itself", t?.PixelSize);
            // why Quick Look may have none: the kind of film, or this Mac?
            string h264 = null; try { h264 = MakeVideo("h264.mov", turned ? 320 : 1600, turned ? 180 : 900, turned, "avc1"); } catch (Exception e) { Note("no H.264 film can be made here: " + e.Message); }
            foreach (var f in new[] { file, h264 }.Where(f => f != null))
                using (var t = Get(Task.Run(() => Native.QuickLook(f, 200)))) Note("Quick Look for " + Path.GetFileName(f) + ": " + (t?.PixelSize.ToString() ?? "nothing, Apple's own qlmanage: " + (Apple(20, "/usr/bin/qlmanage", "-t", "-s", "200", "-o", dir, f) ?? "no end in 20 s")));
            bool opened = false, ended = false, failed = false; int frames = 0;
            var v = new VideoPlayer(file) { Volume = 0 };
            v.Opened += () => opened = true; v.Ended += () => ended = true; v.Failed += () => failed = true; v.FrameReady += () => frames++;
            var want = turned ? new PixelSize(180, 320) : new PixelSize(1280, 720);
            Check(Wait(20, () => opened || failed) && opened && v.Size == want && Math.Abs(v.Duration - 2) < 0.1, kind + ": opens", v.Size + " " + v.Duration + " s");
            v.Play();
            Check(Wait(10, () => frames >= 5 && v.Position > 0.2), kind + ": pictures while playing", frames + " at " + v.Position);
            if (v.Frame != null)
            {
                // turned clockwise, the left (red) half is on top
                string a = turned ? Colour(v.Frame, 0.5, 0.2) : Colour(v.Frame, 0.2, 0.5), b = turned ? Colour(v.Frame, 0.5, 0.8) : Colour(v.Frame, 0.8, 0.5);
                Check(v.Frame.PixelSize == want && a == "red" && b == "blue", kind + ": picture is right", v.Frame.PixelSize + " " + a + " " + b);
            }
            v.Pause(); Sleep(0.3);
            var at = v.Position; Sleep(0.4);
            Check(Math.Abs(v.Position - at) < 0.03, kind + ": pause", at + " " + v.Position);
            frames = 0; v.Position = 1.5;
            Check(Wait(5, () => frames > 0) && Math.Abs(v.Position - 1.5) < 0.2, kind + ": jump while paused shows the new picture", v.Position);
            v.Play();
            Check(Wait(10, () => ended) && !failed, kind + ": end is reported", v.Position);
            v.Dispose(); v.Dispose();
            Check(v.Frame != null && v.Position == 0, kind + ": closed");
            if (turned) return;
            bool bad = false;
            using var x = new VideoPlayer(File_("text.ogg"));
            x.Failed += () => bad = true;
            Check(Wait(20, () => bad), "not a video: Failed");
        }

        static void Swap()
        {
            var box = Directory.CreateDirectory(File_("swap ü & $x")).FullName;
            string App(string where, string text) { var p = Path.Combine(box, where, "Scrapbook.app"); Directory.CreateDirectory(p); File.WriteAllText(Path.Combine(p, "v"), text); return p; }
            string old = App("Applications", "old"), tmp = Path.Combine(box, "tmp"), fresh = App("tmp", "new");
            using var running = Process.Start("/bin/sleep", "1");
            string log = Path.Combine(box, "helper.log");
            string Now() { try { return File.ReadAllText(Path.Combine(old, "v")); } catch { return null; } }   // gone for a moment during the change
            MacUpdate.Swap(running.Id, old, fresh, tmp, log, reopen: false);
            Check(Now() == "old", "app swap waits for the app to end");
            running.WaitForExit();
            Check(Wait(20, () => Now() == "new" && !Directory.Exists(tmp)) && Directory.GetFileSystemEntries(Path.GetDirectoryName(old)).Length == 1, "app swap: new version in place, leftovers gone", File.Exists(log) ? File.ReadAllText(log) : "no log");
            // the folder of the new version is missing: the old one must stay
            Directory.CreateDirectory(tmp);
            MacUpdate.Swap(running.Id, old, Path.Combine(tmp, "nothing.app"), tmp, log, reopen: false);
            Check(Wait(20, () => !Directory.Exists(tmp)) && Now() == "new" && File.ReadAllText(log).Length > 0, "app swap that fails: the installed version stays, the reason is logged", File.ReadAllText(log).Trim());
        }

        static void SystemCalls()
        {
            Native.TrimMemory();
            Check(true, "reduce motion", Native.ReduceMotion);
            Check(Throws<FileNotFoundException>(() => Native.Open(File_("missing.txt"))) && Throws<IOException>(() => Native.Open("xyzzy-nothing://a")), "open: throws when nothing can open it");
            Check(Recorder.DeviceCount is 0 or 1, "sound input present (not opened)", Recorder.DeviceCount);
        }

        // ---------------------------------------------------------------- with a real window

        /// <summary>
        /// --platformtest=folder: runs all tests in the app itself, on a Mac with real windows, elsewhere without a screen.
        /// Call it first in Main: <c>if (PlatformTests.TryRun(args, out int code)) return code;</c>
        /// </summary>
        public static bool TryRun(string[] args, out int code)
        {
            code = 0;
            var folder = args.FirstOrDefault(a => a.StartsWith("--platformtest="))?["--platformtest=".Length..];
            if (folder == null) return false;
            Loc.Init("en");
            var groups = Groups.Append(("edit keys", EditKeys)).Append(("web page", WebPage)).ToArray();
            code = TestHost.Run(args, folder, groups.Select(g => g.Item1).ToArray(), 150, from =>
            {
                void Tests()
                {
                    Window = new Avalonia.Controls.Window { Width = 500, Height = 400, Title = "Scrapbook platform tests" };
                    Window.Show();
                    Prepare(TestHost.Report, folder); TestHost.RunGroups(groups, from);
                    Native.EndProcess(0);
                }
                if (Mac)
                {
                    MacApp.InsteadOfStart = Tests;
                    Avalonia.ClassicDesktopStyleApplicationLifetimeExtensions.StartWithClassicDesktopLifetime(MacApp.Build(), []);
                    return;
                }
                // on other systems without a window on the screen
                MacApp.WithFont(Avalonia.Headless.AvaloniaHeadlessPlatformExtensions.UseHeadless(Avalonia.AppBuilder.Configure<MacApp>().UseSkia().UseHarfBuzz(), new Avalonia.Headless.AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })).SetupWithoutStarting();
                Tests();
            });
            return true;
        }

        sealed class TcpListenerOnce : IDisposable
        {
            readonly TcpListener l = new(IPAddress.Loopback, 0);
            public TcpListenerOnce() => l.Start();
            public int Port => ((IPEndPoint)l.LocalEndpoint).Port;
            public void Answer(Func<string> text) => new Thread(() =>
            {
                try { while (true) { using var c = l.AcceptTcpClient(); var s = c.GetStream(); s.ReadAtLeast(new byte[4096], 1, false); s.Write(Encoding.ASCII.GetBytes(text())); } }
                catch { }   // stopped
            }) { IsBackground = true }.Start();
            public void Dispose() => l.Stop();
        }

        /// <summary>--endtest: hangs in every way at once and then leaves like the app does.</summary>
        public static bool TryEnd(string[] args)
        {
            if (!args.Contains("--endtest")) return false;
            new Thread(() => Thread.Sleep(Timeout.Infinite)).Start();   // a foreground thread keeps .NET alive
            _ = Task.Run(() => Native.FileIcon(".pdf"));
            Thread.Sleep(500);
            Native.EndProcess(7);
            return true;
        }

        /// <summary>A plain window for the web page test.</summary>
        static Avalonia.Controls.Window Window;

        [DllImport("/usr/lib/libobjc.A.dylib", EntryPoint = "objc_msgSend")]
        static extern IntPtr NewKeyEvent(IntPtr cls, IntPtr sel, nuint type, ObjC.CGSize at, nuint flags, double time, nint window, IntPtr context, IntPtr characters, IntPtr plain, byte repeat, ushort code);
        [DllImport("/usr/lib/libobjc.A.dylib")] static extern IntPtr sel_registerName([MarshalAs(UnmanagedType.LPUTF8Str)] string name);

        /// <summary>
        /// The edit keys in the app's real window. On a Mac each one is an event of macOS that goes the whole way (window, menu at the top of
        /// the screen, focused field); elsewhere it starts at the menu item. Copy, cut and paste are caught before they reach the clipboard.
        /// </summary>
        static void EditKeys()
        {
            bool active = TestMode.Active, readOnly = Settings.ReadOnly; TestMode.Active = true; Settings.ReadOnly = true;
            var cfg = new Settings { W = 1200, H = 760, X = 40, Y = 40, Sound = false, Motion = false, Language = "en" };
            MacApp.Prepare(cfg, "en", Path.Combine(dir, "keys"), null);
            var nb = Notebook.Default(); var page = nb.Sections.First(s => !s.Diary).Pages[0];
            page.Items.Add(new Item { Kind = Kind.Note, X = 60, Y = 60, W = 240, H = 140, Text = "abc" });
            page.Items.Add(new Item { Kind = Kind.List, X = 360, Y = 60, W = 240, H = 100, Title = "abc", Entries = new() { new() { T = "one" } } });
            nb.LastPage = page.Id;
            var w = new MainWindow(cfg); w.Show(); w.Open(nb); w.Activate();
            try
            {
                IntPtr app = IntPtr.Zero, window = IntPtr.Zero;
                if (Mac)
                {
                    using var pool = new ObjC.Pool();
                    app = ObjC.Send(ObjC.Class("NSApplication", ObjC.AppKit), "sharedApplication"); ObjC.Set(app, "activateIgnoringOtherApps:", true);
                    window = w.TryGetPlatformHandle() is Avalonia.Platform.IMacOSTopLevelPlatformHandle h ? h.NSWindow : IntPtr.Zero;
                }
                bool real = Wait(8, () => w.IsActive) && Mac && window != IntPtr.Zero;
                Note("edit keys: " + (real ? "real key events" : "from the menu items" + (Mac ? " (the window did not become active)" : "")));
                if (Mac) Check(Avalonia.Application.Current.PlatformSettings.HotkeyConfiguration.CommandModifiers == Avalonia.Input.KeyModifiers.Meta, "text fields use ⌘");
                void Press(char c, bool shift = false)
                {
                    int before = w.MenuPresses;
                    if (real)
                    {
                        using var pool = new ObjC.Pool();
                        ushort code = c switch { 'a' => 0, 'z' => 6, 'x' => 7, 'c' => 8, _ => 9 };
                        var text = ObjC.Str(shift ? char.ToUpperInvariant(c).ToString() : c.ToString()); var number = (nint)ObjC.Send(window, "windowNumber");
                        for (nuint type = 10; type <= 11; type++)   // down, up
                            ObjC.Send(app, "sendEvent:", NewKeyEvent(ObjC.Class("NSEvent", ObjC.AppKit), sel_registerName("keyEventWithType:location:modifierFlags:timestamp:windowNumber:context:characters:charactersIgnoringModifiers:isARepeat:keyCode:"),
                                type, default, 1u << 20 | (shift ? 1u << 17 : 0), 0, number, IntPtr.Zero, text, text, 0, code));
                    }
                    else w.PressFromMenu(Enum.Parse<Avalonia.Input.Key>(c.ToString().ToUpperInvariant()), MacApp.Command | (shift ? Avalonia.Input.KeyModifiers.Shift : 0));
                    Sleep(0.25);
                    way = w.MenuPresses > before ? "menu" : "window";
                }
                void Type(string t) { (Keyboard.FocusedElement as Avalonia.Input.InputElement)?.RaiseEvent(new Avalonia.Input.TextInputEventArgs { RoutedEvent = Avalonia.Input.InputElement.TextInputEvent, Text = t }); Sleep(0.1); }

                void Field(string name, Avalonia.Controls.TextBox f)
                {
                    if (f == null) { Check(false, name + ": field found"); return; }
                    int cards = page.Items.Count, copied = 0, cut = 0, pasted = 0;
                    f.CopyingToClipboard += (_, e) => { copied++; e.Handled = true; }; f.CuttingToClipboard += (_, e) => { cut++; e.Handled = true; }; f.PastingFromClipboard += (_, e) => { pasted++; e.Handled = true; };
                    f.Focus(); f.SelectAll(); Type("abc"); f.ClearSelection();
                    Press('a'); Check(f.SelectedText == "abc", name + ": ⌘A selects all", f.SelectedText + " via " + way);
                    Press('c'); Press('x'); Press('v'); Check(copied == 1 && cut == 1 && pasted == 1, name + ": ⌘C, ⌘X and ⌘V arrive once", copied + " " + cut + " " + pasted + " via " + way);
                    Type("x"); bool typed = f.Text == "x";
                    Press('z'); Check(typed && f.Text == "abc", name + ": ⌘Z", f.Text + " via " + way);
                    Press('z', shift: true); Check(f.Text == "x", name + ": ⇧⌘Z", f.Text + " via " + way);
                    Check(page.Items.Count == cards && w.Board.Sel.Count <= 1, name + ": the cards are left alone", page.Items.Count);
                }
                Avalonia.Controls.TextBox Focused() => Keyboard.FocusedElement as Avalonia.Controls.TextBox;
                Sleep(0.5);
                Field("search", w.SearchField);
                w.SearchField.Text = ""; Sleep(0.2);
                Field("page title", w.TitleField);
                Keyboard.Focus(w.Board);
                w.Board.BeginEdit(w.Board.Cards.First(c => c.It.Kind == Kind.List)); Sleep(0.3);
                Field("list", Focused());
                w.Board.EndEdit();
                var note = w.Board.Cards.OfType<Scrapbook.Board.NoteCard>().First();
                w.Board.BeginEdit(note); Sleep(0.3);
                var ed = note.Editor; string was = ed.PlainText;
                Press('a'); Check(ed.SelectedText == was && was == "abc", "note: ⌘A selects all", ed.SelectedText + " via " + way);
                Type("x"); bool typed = ed.PlainText == "x"; Press('z'); Check(typed && ed.PlainText == was, "note: ⌘Z", ed.PlainText + " via " + way);
                Press('z', shift: true); Check(ed.PlainText == "x", "note: ⇧⌘Z", ed.PlainText + " via " + way);
                w.Board.EndEdit(); Keyboard.Focus(w.Board); Sleep(0.2);
                Press('a'); Check(w.Board.Sel.Count == page.Items.Count, "no field: ⌘A selects the cards", w.Board.Sel.Count + " via " + way);
                Check(OpensAndCloses(w), "About card opens and closes");
            }
            finally { w.ReallyQuit = true; w.Hide(); TestMode.Active = active; Settings.ReadOnly = readOnly; }
        }
        static string way = "";

        static bool OpensAndCloses(MainWindow w)
        {
            bool seen = false;
            DispatcherTimer.RunOnce(() => { if (System.Windows.Window.Shown.FirstOrDefault(x => Equals(x.Tag, "about")) is { } card) { seen = card.IsVisible; card.Close(); } }, TimeSpan.FromMilliseconds(700));
            w.ShowAbout();
            return seen;
        }

        static void WebPage()
        {
            if (!Mac) { Check(true, "web page: macOS only"); return; }
            File.WriteAllText(File_("one.html"), "<!doctype html><meta charset=utf-8><title>Birinci sayfa</title><a id=a href='two.html' target='_blank'>x</a><script>setTimeout(()=>{document.title='Yeni başlık'},900);setTimeout(()=>document.getElementById('a').click(),2500)</script>");
            File.WriteAllText(File_("two.html"), "<!doctype html><title>Two</title>");
            var titles = new List<string>(); bool failed = false;
            var w = new WebPane();
            w.TitleChanged += titles.Add; w.Failed += () => failed = true;
            Window.Content = w;
            w.Source = new Uri("data:text/html;charset=utf-8,<title>Data</title>hello");
            Check(Wait(20, () => titles.Contains("Data") || failed), "web page: data address", string.Join(" | ", titles));
            titles.Clear(); failed = false;
            w.Source = new Uri(File_("one.html"));
            Check(Wait(20, () => titles.Count > 0 || failed) && titles[0] == "Birinci sayfa", "web page: title", string.Join(" | ", titles));
            Check(Wait(5, () => titles.Contains("Yeni başlık")), "web page: later title change", string.Join(" | ", titles));
            Check(Wait(8, () => titles.Contains("Two")) && w.Source?.AbsolutePath.EndsWith("two.html") == true && w.CanGoBack, "web page: new-window link opens in the pane", w.Source + " back " + w.CanGoBack);
            // WebKit shows the page as it was left (with its later title) or loads it again
            titles.Clear(); w.GoBack();
            Check(Wait(8, () => titles.Count > 0) && titles[0] is "Birinci sayfa" or "Yeni başlık" && w.Source.AbsolutePath.EndsWith("one.html"), "web page: back", string.Join(" | ", titles) + " " + w.Source);
            // nobody listens there; a port no browser opens; a name that doesn't exist
            int free; using (var l = new TcpListenerOnce()) free = l.Port;
            foreach (var bad in new[] { $"http://127.0.0.1:{free}/", "http://127.0.0.1:9/", "https://no-such-host.invalid/" })
            {
                failed = false; var sw = Stopwatch.StartNew(); w.Source = new Uri(bad);
                Check(Wait(25, () => failed), "web page: unreachable address raises Failed", bad + " after " + sw.ElapsedMilliseconds + " ms:" + w.Trace);
            }
            using (var l = new TcpListenerOnce())   // takes the connection and never says a word
            {
                failed = false; var sw = Stopwatch.StartNew(); w.Source = new Uri($"http://127.0.0.1:{l.Port}/");
                Check(Wait(30, () => failed) && sw.ElapsedMilliseconds > 15_000, "web page: a server that never answers raises Failed", sw.ElapsedMilliseconds + " ms:" + w.Trace);
            }
            using (var l = new TcpListenerOnce())
            {
                string answer = "HTTP/1.1 500 Internal Server Error\r\nContent-Type: text/html\r\nContent-Length: 0\r\nConnection: close\r\n\r\n";
                l.Answer(() => answer);
                failed = false; w.Source = new Uri($"http://127.0.0.1:{l.Port}/");
                Check(Wait(15, () => failed), "web page: an empty answer raises Failed", w.Trace);
                const string page = "<!doctype html><p>hello";
                answer = $"HTTP/1.1 200 OK\r\nContent-Type: text/html\r\nContent-Length: {page.Length}\r\nConnection: close\r\n\r\n{page}";
                failed = false; w.Source = new Uri($"http://127.0.0.1:{l.Port}/page");
                Check(Wait(15, () => w.Trace.Contains("page")) && !failed, "web page: a page without a title is a page", w.Trace);
            }
            bool pressed = false;
            w.ShowMessage("Head", "Text", "Button", () => pressed = true);
            titles.Clear(); w.Source = new Uri(File_("two.html"));
            Check(Wait(10, () => titles.Contains("Two")) && !pressed, "web page: opens again after a failure", string.Join(" | ", titles));
            Window.Content = null; w.Dispose();
            Check(Wait(5, () => w.Released), "web page: web view released");
        }
    }
}
#endif
