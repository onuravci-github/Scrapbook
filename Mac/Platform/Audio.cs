using System.Buffers.Binary;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace Scrapbook.Core
{
    using Dispatcher = Avalonia.Threading.Dispatcher;
    using DispatcherFrame = Avalonia.Threading.DispatcherFrame;
    using DispatcherTimer = Avalonia.Threading.DispatcherTimer;

    /// <summary>
    /// Microphone recording (AVAudioRecorder): writes WAV, converts to AAC .m4a when done (keeps the WAV if that fails), so a
    /// recording is never lost to an unfinished file. The .m4a also plays in the Windows app.
    /// </summary>
    public sealed unsafe class Recorder : IDisposable
    {
        static readonly bool Mac = OperatingSystem.IsMacOS();
        IntPtr rec;
        Timer meter;
        string wavPath;
        readonly object lk = new();
        /// <summary>0..1 input level (raised off the UI thread).</summary>
        public event Action<float> Level;
        public DateTime Started { get; private set; }
        public bool Running { get; private set; }
        /// <summary>20 peaks per second; lock the list while reading it.</summary>
        public List<float> LivePeaks { get; } = new();

        static IntPtr Audio => ObjC.Const(ObjC.AVFoundation, "AVMediaTypeAudio");
        static IntPtr Capture => ObjC.Class("AVCaptureDevice", ObjC.AVFoundation);

        /// <summary>1 when macOS has an input device, else 0 (asks for no permission).</summary>
        public static int DeviceCount
        {
            get
            {
                if (!Mac) return 0;
                try { using var pool = new ObjC.Pool(); return ObjC.Send(Capture, "defaultDeviceWithMediaType:", Audio) != IntPtr.Zero ? 1 : 0; }
                catch { return 0; }
            }
        }

        // ---------------------------------------------------------------- permission

        const int NotAsked = 0, Allowed = 3;   // AVAuthorizationStatus (1 restricted, 2 denied)
        static int Status { get { using var pool = new ObjC.Pool(); return (int)ObjC.Send(Capture, "authorizationStatusForMediaType:", Audio); } }

        /// <summary>The user (or an administrator) has switched the microphone off for Scrapbook.</summary>
        public static bool PermissionDenied { get { try { return Mac && Status is not (NotAsked or Allowed); } catch { return false; } } }

        /// <summary>Asks for the microphone if macOS hasn't asked yet. False when it is (or was) refused.</summary>
        public static Task<bool> AskPermission()
        {
            if (!Mac) return Task.FromResult(false);
            if (Status is var s && s != NotAsked) return Task.FromResult(s == Allowed);
            var t = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            using var pool = new ObjC.Pool();
            // without the usage text in Info.plist (a development build) macOS would end the app here
            var bundle = ObjC.Send(ObjC.Class("NSBundle"), "mainBundle");
            if (ObjC.Send(bundle, "objectForInfoDictionaryKey:", ObjC.Str("NSMicrophoneUsageDescription")) == IntPtr.Zero) return Task.FromResult(false);
            ObjC.WithBlock("v12@?0B8", (ok, _) => t.TrySetResult((byte)ok != 0), block => ObjC.Send(Capture, "requestAccessForMediaType:completionHandler:", Audio, block));
            return t.Task;
        }

        /// <summary>System Settings → Privacy &amp; Security → Microphone.</summary>
        public static void OpenPrivacySettings()
        {
            if (Mac) try { Native.Open("x-apple.systempreferences:com.apple.preference.security?Privacy_Microphone"); } catch { }
        }

        static bool WaitForPermission()
        {
            var t = AskPermission();
            if (!t.IsCompleted && Dispatcher.UIThread.CheckAccess())
            {
                // macOS shows its question: keep the window alive until it is answered
                var frame = new DispatcherFrame();
                t.ContinueWith(_ => Dispatcher.UIThread.Post(() => frame.Continue = false));
                Dispatcher.UIThread.PushFrame(frame);
            }
            return t.Result;
        }

        // ---------------------------------------------------------------- recording

        public void Start()
        {
            if (DeviceCount == 0) throw new InvalidOperationException(Loc.T("audio.noMic"));
            if (!WaitForPermission()) throw new InvalidOperationException(Loc.T("mac.micDenied"));
            wavPath = Path.Combine(AppPaths.Temp, "rec-" + Ids.New() + ".wav");
            Directory.CreateDirectory(Path.GetDirectoryName(wavPath));
            using var pool = new ObjC.Pool();
            IntPtr K(string n) => ObjC.Const(ObjC.AVFoundation, n);
            var settings = ObjC.Dict((K("AVFormatIDKey"), ObjC.Num(0x6C70636DL /* lpcm */)), (K("AVSampleRateKey"), ObjC.Num(44100.0)), (K("AVNumberOfChannelsKey"), ObjC.Num(1L)),
                (K("AVLinearPCMBitDepthKey"), ObjC.Num(16L)), (K("AVLinearPCMIsFloatKey"), ObjC.Num(false)), (K("AVLinearPCMIsBigEndianKey"), ObjC.Num(false)));
            IntPtr err = IntPtr.Zero;
            rec = ObjC.Send(ObjC.Alloc("AVAudioRecorder", ObjC.AVFoundation), "initWithURL:settings:error:", ObjC.FileUrl(wavPath), settings, (IntPtr)(&err));
            if (rec == IntPtr.Zero) throw new InvalidOperationException(ObjC.Error(err));
            ObjC.Set(rec, "setMeteringEnabled:", true);
            if (!ObjC.SendBool(rec, "record")) { Cancel(); throw new InvalidOperationException(Loc.T("audio.noMic")); }
            Started = DateTime.Now;
            Running = true;
            meter = new Timer(_ => Meter(), null, 50, 50);
        }

        void Meter()
        {
            float level;
            lock (lk)
            {
                if (!Running || rec == IntPtr.Zero) return;
                using var pool = new ObjC.Pool();
                ObjC.Send(rec, "updateMeters");
                level = Math.Clamp(MathF.Pow(10, ObjC.SendFloat(rec, "peakPowerForChannel:", 0) / 20), 0, 1);   // decibels → 0..1
                int want = (int)(ObjC.SendDouble(rec, "currentTime") * 20);
                lock (LivePeaks) while (LivePeaks.Count < want) LivePeaks.Add(level);
            }
            Level?.Invoke(level);
        }

        void Close()
        {
            lock (lk)
            {
                Running = false;
                meter?.Dispose(); meter = null;
                if (rec == IntPtr.Zero) return;
                using var pool = new ObjC.Pool();
                ObjC.Send(rec, "stop");   // closes the file
                ObjC.Release(ref rec);
            }
        }

        /// <summary>Stops recording and writes to the media folder. Returns (media name, duration in seconds).</summary>
        public (string media, double dur) Stop()
        {
            if (!Running) return (null, 0);
            Close();
            return Finish(wavPath);
        }

        public static (string media, double dur) Finish(string wav)
        {
            double dur;
            using (var rd = WavReader.Open(wav)) dur = rd.Duration;
            var name = Store.NewMediaName(".m4a");
            var dst = Store.MediaPath(name);
            try { ToM4a(wav, dst); }
            catch (Exception e)
            {
                Store.Log("m4a encoding failed, keeping wav: " + e.Message);
                try { if (File.Exists(dst)) File.Delete(dst); } catch { }
                name = Store.NewMediaName(".wav");
                dst = Store.MediaPath(name);
                File.Copy(wav, dst);
            }
            try { File.Delete(wav); } catch { }
            Vault.ProtectMedia(dst);
            return (name, dur);
        }

        /// <summary>AAC-LC in an MPEG-4 audio file, made by macOS' own converter.</summary>
        internal static void ToM4a(string wav, string dst)
        {
            if (!Mac) throw new PlatformNotSupportedException("macOS only");
            var (exit, output) = Native.Tool("/usr/bin/afconvert", 600_000, "-f", "m4af", "-d", "aac", "-b", "96000", wav, dst);
            if (exit != 0 || !File.Exists(dst)) throw new IOException("afconvert " + exit + " " + output);
        }

        public void Cancel()
        {
            try { Close(); } catch { }
            try { if (wavPath != null && File.Exists(wavPath)) File.Delete(wavPath); } catch { }
        }

        public void Dispose() => Cancel();
    }

    /// <summary>Single audio player (only one card plays at a time). Use it on the UI thread.</summary>
    public static class Player
    {
        static ISound snd;
        static DispatcherTimer watch;
        static float speed = 1f;
        public static string CurrentId { get; private set; }
        public static event Action Changed;

        public static bool IsPlaying(string id) => CurrentId == id && snd?.Playing == true;
        public static double Position => snd?.Position ?? 0;
        public static double Length => snd?.Length ?? 0;

        public const double DefaultVolume = 0.45;

        /// <summary>Volume of the playing sound (0..1). Perceptual: uses a square curve.</summary>
        public static void SetVolume(string id, double v)
        {
            if (CurrentId == id) snd?.SetVolume((float)(v * v), 0);
        }

        /// <summary>Plays (or continues) a sound file. Throws when it can't be played.</summary>
        public static void Play(string id, string path, double from = -1, double volume = DefaultVolume)
        {
            if (CurrentId != id || snd == null)
            {
                Stop();
                var plain = Vault.PlainPath(path) ?? throw new FileNotFoundException(Path.GetFileName(path));
                snd = OperatingSystem.IsMacOS() ? new MacSound(plain) : new SilentSound(plain);
                snd.Rate = speed;
                CurrentId = id;
            }
            if (from >= 0) Seek(from);
            float v = (float)(volume * volume);
            if (snd.Playing) snd.SetVolume(v, 0);
            else
            {
                // avoid a sudden pop: short gentle fade-in
                snd.SetVolume(0, 0);
                if (!snd.Play()) { Stop(); throw new InvalidOperationException("macOS has no sound output"); }
                snd.SetVolume(v, 0.18);
            }
            if (watch == null)
            {
                watch = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
                watch.Tick += (_, _) => { if (snd?.Playing != true) Ended(); };
            }
            watch.Start();
            Changed?.Invoke();
        }

        /// <summary>The sound stopped by itself: at its end it is rewound.</summary>
        static void Ended()
        {
            watch.Stop();
            if (snd == null) return;
            if (snd.Position >= snd.Length - 0.15) snd.Position = 0;
            Changed?.Invoke();
        }

        public static void Pause() { snd?.Pause(); watch?.Stop(); Changed?.Invoke(); }

        public static void Seek(double sec)
        {
            if (snd != null) snd.Position = Math.Clamp(sec, 0, Math.Max(0, snd.Length - 0.05));
        }

        public static float Speed { get => speed; set { speed = value; snd?.Rate = value; Changed?.Invoke(); } }

        public static void Stop()
        {
            watch?.Stop();
            var s = snd; snd = null;
            s?.Dispose();
            CurrentId = null;
            Changed?.Invoke();
        }

        interface ISound : IDisposable
        {
            double Position { get; set; }
            double Length { get; }
            bool Playing { get; }
            float Rate { set; }
            bool Play();
            void Pause();
            void SetVolume(float v, double fadeSeconds);
        }

        sealed unsafe class MacSound : ISound
        {
            IntPtr p;

            public MacSound(string path)
            {
                if (!File.Exists(path)) throw new FileNotFoundException(Path.GetFileName(path));
                using var pool = new ObjC.Pool();
                IntPtr err = IntPtr.Zero;
                p = ObjC.Send(ObjC.Alloc("AVAudioPlayer", ObjC.AVFoundation), "initWithContentsOfURL:error:", ObjC.FileUrl(path), (IntPtr)(&err));
                if (p == IntPtr.Zero) throw new NotSupportedException(Loc.T("mac.audioFormat"), new InvalidDataException(ObjC.Error(err)));
                ObjC.Set(p, "setEnableRate:", true);   // must come before prepareToPlay
                ObjC.SendBool(p, "prepareToPlay");
                Length = ObjC.SendDouble(p, "duration");
            }

            public double Length { get; }
            public double Position { get => ObjC.SendDouble(p, "currentTime"); set => ObjC.Set(p, "setCurrentTime:", value); }
            public bool Playing => ObjC.SendBool(p, "isPlaying");
            public float Rate { set => ObjC.Set(p, "setRate:", value); }
            public bool Play() { using var pool = new ObjC.Pool(); return ObjC.SendBool(p, "play"); }
            public void Pause() { using var pool = new ObjC.Pool(); ObjC.Send(p, "pause"); }
            public void SetVolume(float v, double fade) { if (fade > 0) ObjC.Set(p, "setVolume:fadeDuration:", v, fade); else ObjC.Set(p, "setVolume:", v); }
            public void Dispose() { using var pool = new ObjC.Pool(); if (p != IntPtr.Zero) ObjC.Send(p, "stop"); ObjC.Release(ref p); }
        }

        /// <summary>Other systems (development, tests): makes no sound, only its clock runs. Unknown formats last 30 s.</summary>
        sealed class SilentSound : ISound
        {
            readonly Stopwatch sw = new();
            double start; float rate = 1; bool on;

            public SilentSound(string path)
            {
                using var w = WavReader.TryOpen(path);
                Length = w?.Duration ?? 30;
            }

            public double Length { get; }
            public double Position { get => Math.Min(Length, start + sw.Elapsed.TotalSeconds * rate); set { on = Playing; start = value; sw.Reset(); if (on) sw.Start(); } }
            public bool Playing => on && Position < Length;
            public float Rate { set { Position = Position; rate = value; } }
            public bool Play() { on = true; sw.Start(); return true; }
            public void Pause() { on = false; sw.Stop(); }
            public void SetVolume(float v, double fade) { }
            public void Dispose() { }
        }
    }

    /// <summary>Plays sounds made in code (the reminder chime).</summary>
    public static unsafe class Sound
    {
        static IntPtr cur;

        /// <summary>Plays mono samples (-1..1) once; volume is the plain gain 0..1. A new sound replaces the one still playing. Silent on other systems.</summary>
        public static void PlayPcm(float[] mono, int sampleRate, double volume)
        {
            if (!OperatingSystem.IsMacOS()) return;
            using var pool = new ObjC.Pool();
            if (cur != IntPtr.Zero) { ObjC.Send(cur, "stop"); ObjC.Release(ref cur); }
            var wav = new MemoryStream();
            WavWriter.Write(wav, mono, sampleRate);
            IntPtr err = IntPtr.Zero;
            cur = ObjC.Send(ObjC.Alloc("AVAudioPlayer", ObjC.AVFoundation), "initWithData:error:", ObjC.Data(wav.ToArray()), (IntPtr)(&err));
            if (cur == IntPtr.Zero) throw new InvalidOperationException(ObjC.Error(err));
            ObjC.Set(cur, "setVolume:", (float)Math.Clamp(volume, 0, 1));
            ObjC.SendBool(cur, "play");
        }
    }

    public static unsafe class AudioInfo
    {
        /// <summary>Duration and waveform summary (n peaks). Should be called on a background thread.</summary>
        public static (double dur, float[] peaks) Analyze(string path, int n = 160)
        {
            var plain = Vault.PlainPath(path) ?? throw new FileNotFoundException(Path.GetFileName(path));
            using (var w = WavReader.TryOpen(plain)) if (w != null) return Peaks(w.Duration, w.Rate, w.Channels, w.Read, n);
            if (!OperatingSystem.IsMacOS()) throw new NotSupportedException("Only WAV can be read here.");
            using var f = new CoreAudioReader(plain);
            return Peaks(f.Duration, f.Rate, f.Channels, f.Read, n);
        }

        static (double dur, float[] peaks) Peaks(double dur, int rate, int ch, Func<float[], int> read, int n)
        {
            long total = (long)(dur * rate);
            if (total <= 0) return (dur, new float[n]);
            long per = Math.Max(1, total / n);
            var peaks = new float[n];
            var buf = new float[8192 * ch];
            long frame = 0; int r;
            while ((r = read(buf)) > 0)
            {
                for (int i = 0; i < r; i += ch)
                {
                    int b = (int)Math.Min(n - 1, frame / per);
                    float v = Math.Abs(buf[i]);
                    if (v > peaks[b]) peaks[b] = v;
                    frame++;
                }
            }
            float mx = peaks.Max();
            if (mx > 0.01f) for (int i = 0; i < n; i++) peaks[i] = (float)Math.Round(Math.Pow(peaks[i] / mx, 0.7), 3);
            return (dur, peaks);
        }

        /// <summary>For tests: generates a sine-wave WAV at the given frequency.</summary>
        public static string MakeTone(string path, double sec, double hz)
        {
            var s = new float[(int)(sec * 44100)];
            for (int i = 0; i < s.Length; i++)
            {
                double env = Math.Min(1, Math.Min(i / 2000.0, (s.Length - i) / 2000.0)) * (0.4 + 0.6 * Math.Abs(Math.Sin(i / 44100.0 * 3)));
                s[i] = (short)(Math.Sin(2 * Math.PI * hz * i / 44100) * 12000 * env) / 32768f;
            }
            using var f = File.Create(path);
            WavWriter.Write(f, s, 44100);
            return path;
        }

        /// <summary>Decodes everything macOS can play (AAC, MP3, ALAC, FLAC, AIFF…) to float samples.</summary>
        sealed class CoreAudioReader : IDisposable
        {
            // AudioStreamBasicDescription
            [StructLayout(LayoutKind.Sequential)] struct Format { public double Rate; public uint Id, Flags, BytesPerPacket, FramesPerPacket, BytesPerFrame, Channels, Bits, Reserved; }
            // AudioBufferList with its one buffer
            [StructLayout(LayoutKind.Sequential)] struct Buffers { public uint Count; public uint Pad; public uint Channels; public uint Bytes; public void* Data; }

            [DllImport(ObjC.AudioToolbox)] static extern int ExtAudioFileOpenURL(IntPtr url, IntPtr* file);
            [DllImport(ObjC.AudioToolbox)] static extern int ExtAudioFileGetProperty(IntPtr file, uint id, uint* size, void* data);
            [DllImport(ObjC.AudioToolbox)] static extern int ExtAudioFileSetProperty(IntPtr file, uint id, uint size, void* data);
            [DllImport(ObjC.AudioToolbox)] static extern int ExtAudioFileRead(IntPtr file, uint* frames, Buffers* data);
            [DllImport(ObjC.AudioToolbox)] static extern int ExtAudioFileDispose(IntPtr file);

            const uint FileFormat = 0x66666D74 /* ffmt */, ClientFormat = 0x63666D74 /* cfmt */, FileFrames = 0x2366726D /* #frm */;
            IntPtr file;
            public int Rate { get; }
            public int Channels { get; }
            public double Duration { get; }

            public CoreAudioReader(string path)
            {
                using var pool = new ObjC.Pool();
                IntPtr f;
                Check(ExtAudioFileOpenURL(ObjC.FileUrl(path), &f));
                file = f;
                try
                {
                    Format src; uint size = (uint)sizeof(Format);
                    Check(ExtAudioFileGetProperty(f, FileFormat, &size, &src));
                    long frames; size = sizeof(long);
                    Check(ExtAudioFileGetProperty(f, FileFrames, &size, &frames));
                    Rate = (int)src.Rate; Channels = (int)src.Channels; Duration = frames / src.Rate;
                    uint frame = src.Channels * sizeof(float);
                    var dst = new Format { Rate = src.Rate, Id = 0x6C70636D /* lpcm */, Flags = 1 | 8 /* float, packed */, BytesPerPacket = frame, FramesPerPacket = 1, BytesPerFrame = frame, Channels = src.Channels, Bits = 32 };
                    Check(ExtAudioFileSetProperty(f, ClientFormat, (uint)sizeof(Format), &dst));
                }
                catch { Dispose(); throw; }
            }

            static void Check(int status) { if (status != 0) throw new NotSupportedException(Loc.T("mac.audioFormat"), new InvalidDataException("CoreAudio error " + status)); }

            /// <summary>Fills the buffer with interleaved samples; returns how many (0 at the end).</summary>
            public int Read(float[] buf)
            {
                fixed (float* p = buf)
                {
                    uint frames = (uint)(buf.Length / Channels);
                    var b = new Buffers { Count = 1, Channels = (uint)Channels, Bytes = (uint)buf.Length * sizeof(float), Data = p };
                    Check(ExtAudioFileRead(file, &frames, &b));
                    return (int)frames * Channels;
                }
            }

            public void Dispose() { if (file != IntPtr.Zero) ExtAudioFileDispose(file); file = IntPtr.Zero; }
        }
    }

    /// <summary>Reads PCM / float WAV files without any system library.</summary>
    sealed class WavReader : IDisposable
    {
        readonly FileStream fs;
        long left;
        int bytes; bool isFloat;
        byte[] raw = Array.Empty<byte>();
        public int Rate { get; private set; }
        public int Channels { get; private set; }
        public double Duration { get; private set; }

        WavReader(FileStream f) { fs = f; }

        /// <summary>Opens a WAV; throws when it isn't one.</summary>
        public static WavReader Open(string path) => TryOpen(path) ?? throw new InvalidDataException("not a WAV file: " + Path.GetFileName(path));

        /// <summary>Null when the file isn't a WAV this class can read. Throws when the file can't be opened.</summary>
        public static WavReader TryOpen(string path)
        {
            var r = new WavReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
            bool ok = false;
            try { return (ok = r.Header()) ? r : null; }
            finally { if (!ok) r.Dispose(); }
        }

        bool Header()
        {
            var h = new byte[40];
            if (fs.ReadAtLeast(h.AsSpan(0, 12), 12, false) < 12 || !h.AsSpan(0, 4).SequenceEqual("RIFF"u8) || !h.AsSpan(8, 4).SequenceEqual("WAVE"u8)) return false;
            while (fs.ReadAtLeast(h.AsSpan(0, 8), 8, false) == 8)
            {
                long size = BinaryPrimitives.ReadUInt32LittleEndian(h.AsSpan(4)), next = fs.Position + size + (size & 1);
                if (h.AsSpan(0, 4).SequenceEqual("fmt "u8))
                {
                    if (size < 16) return false;
                    int n = (int)Math.Min(size, 40);
                    fs.ReadExactly(h, 0, n);
                    int tag = BinaryPrimitives.ReadUInt16LittleEndian(h);
                    if (tag == 0xFFFE && n >= 26) tag = BinaryPrimitives.ReadUInt16LittleEndian(h.AsSpan(24));   // extensible: the real tag starts the sub-format
                    Channels = BinaryPrimitives.ReadUInt16LittleEndian(h.AsSpan(2));
                    Rate = BinaryPrimitives.ReadInt32LittleEndian(h.AsSpan(4));
                    bytes = BinaryPrimitives.ReadUInt16LittleEndian(h.AsSpan(14)) / 8;
                    isFloat = tag == 3;
                    if (Channels == 0 || Rate <= 0 || !(tag == 1 && bytes is >= 1 and <= 4 || tag == 3 && bytes is 4 or 8)) return false;
                }
                else if (h.AsSpan(0, 4).SequenceEqual("data"u8))
                {
                    if (bytes == 0) return false;
                    left = Math.Min(size, fs.Length - fs.Position);   // an unfinished recording has no (or a wrong) size
                    if (size == 0) left = fs.Length - fs.Position;
                    left -= left % (bytes * Channels);
                    Duration = (double)(left / (bytes * Channels)) / Rate;
                    return true;
                }
                if (next > fs.Length) return false;
                fs.Position = next;
            }
            return false;
        }

        /// <summary>Fills the buffer with interleaved samples (-1..1); returns how many (0 at the end).</summary>
        public int Read(float[] buf)
        {
            int frame = bytes * Channels, want = (int)Math.Min(left, buf.Length / Channels * (long)frame);
            if (raw.Length < want) raw = new byte[want];
            int got = fs.ReadAtLeast(raw.AsSpan(0, want), want, false);
            got -= got % frame;
            left -= want;
            int n = got / bytes;
            for (int i = 0; i < n; i++)
            {
                var s = raw.AsSpan(i * bytes);
                buf[i] = isFloat ? bytes == 4 ? BinaryPrimitives.ReadSingleLittleEndian(s) : (float)BinaryPrimitives.ReadDoubleLittleEndian(s) : bytes switch
                {
                    1 => (s[0] - 128) / 128f,
                    2 => BinaryPrimitives.ReadInt16LittleEndian(s) / 32768f,
                    3 => ((s[0] | s[1] << 8 | s[2] << 16) << 8) / 2147483648f,
                    _ => BinaryPrimitives.ReadInt32LittleEndian(s) / 2147483648f,
                };
            }
            return n;
        }

        public void Dispose() => fs.Dispose();
    }

    /// <summary>Writes 16-bit mono WAV files.</summary>
    static class WavWriter
    {
        public static void Write(Stream s, float[] mono, int rate)
        {
            using var w = new BinaryWriter(s, Encoding.ASCII, leaveOpen: true);
            int size = mono.Length * 2;
            w.Write("RIFF"u8); w.Write(36 + size); w.Write("WAVEfmt "u8);
            w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
            w.Write("data"u8); w.Write(size);
            foreach (var v in mono) w.Write((short)(Math.Clamp(v, -1f, 1f) * 32767));
        }
    }
}
