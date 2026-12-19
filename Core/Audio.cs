using NAudio.MediaFoundation;
using NAudio.Wave;

namespace Scrapbook.Core;

/// <summary>Microphone recording: writes WAV, converts to MP3 when done (keeps the WAV if that fails).</summary>
public sealed class Recorder : IDisposable
{
    WaveInEvent wi;
    WaveFileWriter wr;
    string wavPath;
    public event Action<float> Level;          // 0..1 input level (raised off the UI thread)
    public DateTime Started { get; private set; }
    public bool Running { get; private set; }
    public List<float> LivePeaks { get; } = new();
    readonly object lk = new();

    public static int DeviceCount { get { try { return WaveInEvent.DeviceCount; } catch { return 0; } } }

    public void Start()
    {
        if (DeviceCount == 0) throw new InvalidOperationException(Loc.T("audio.noMic"));
        wavPath = Path.Combine(AppPaths.Temp, "rec-" + Ids.New() + ".wav");
        Directory.CreateDirectory(Path.GetDirectoryName(wavPath));
        wi = new WaveInEvent { WaveFormat = new WaveFormat(44100, 16, 1), BufferMilliseconds = 50 };
        wr = new WaveFileWriter(wavPath, wi.WaveFormat);
        int peakEvery = 44100 / 20; // 20 peaks per second
        int cnt = 0; float pk = 0;
        wi.DataAvailable += (s, e) =>
        {
            lock (lk) { wr?.Write(e.Buffer, 0, e.BytesRecorded); }
            float max = 0;
            for (int i = 0; i + 1 < e.BytesRecorded; i += 2)
            {
                float v = Math.Abs(BitConverter.ToInt16(e.Buffer, i) / 32768f);
                if (v > max) max = v;
                if (v > pk) pk = v;
                if (++cnt >= peakEvery) { lock (LivePeaks) LivePeaks.Add(pk); pk = 0; cnt = 0; }
            }
            Level?.Invoke(max);
        };
        wi.RecordingStopped += (s, e) => { lock (lk) { wr?.Dispose(); wr = null; } };
        Started = DateTime.Now;
        wi.StartRecording();
        Running = true;
    }

    /// <summary>Stops recording and writes to the media folder. Returns (media name, duration in seconds).</summary>
    public (string media, double dur) Stop()
    {
        if (!Running) return (null, 0);
        Running = false;
        var done = new ManualResetEventSlim();
        wi.RecordingStopped += (s, e) => done.Set();
        wi.StopRecording();
        done.Wait(3000);
        lock (lk) { wr?.Dispose(); wr = null; }
        wi.Dispose(); wi = null;
        var r = Finish(wavPath);
        return r;
    }

    public static (string media, double dur) Finish(string wav)
    {
        double dur;
        using (var rd = new WaveFileReader(wav)) dur = rd.TotalTime.TotalSeconds;
        var name = Store.NewMediaName(".mp3");
        var dst = Store.MediaPath(name);
        try
        {
            Mf.Init();
            using var rd = new WaveFileReader(wav);
            MediaFoundationEncoder.EncodeToMp3(rd, dst, 128000);
        }
        catch (Exception e)
        {
            Store.Log("mp3 encoding failed, keeping wav: " + e.Message);
            try { if (File.Exists(dst)) File.Delete(dst); } catch { }
            name = Store.NewMediaName(".wav");
            dst = Store.MediaPath(name);
            File.Copy(wav, dst);
        }
        try { File.Delete(wav); } catch { }
        Vault.ProtectMedia(dst);
        return (name, dur);
    }

    public void Cancel()
    {
        try { if (Running) { Running = false; wi?.StopRecording(); } } catch { }
        lock (lk) { wr?.Dispose(); wr = null; }
        wi?.Dispose(); wi = null;
        try { if (wavPath != null && File.Exists(wavPath)) File.Delete(wavPath); } catch { }
    }

    public void Dispose() => Cancel();
}

static class Mf
{
    static bool ok;
    public static void Init() { if (!ok) { MediaFoundationApi.Startup(); ok = true; } }
}

/// <summary>Single audio player (only one card plays at a time).</summary>
public static class Player
{
    static WaveOutEvent wo;
    static MediaFoundationReader rd;
    static NAudio.Wave.SampleProviders.SampleChannel ch;
    public static string CurrentId { get; private set; }
    public static event Action Changed;
    static float speed = 1f;

    public static bool IsPlaying(string id) => CurrentId == id && wo?.PlaybackState == PlaybackState.Playing;
    public static double Position => rd?.CurrentTime.TotalSeconds ?? 0;
    public static double Length => rd?.TotalTime.TotalSeconds ?? 0;

    public const double DefaultVolume = 0.45;
    static NAudio.Wave.SampleProviders.FadeInOutSampleProvider fade;

    /// <summary>Volume of the playing sound (0..1). Perceptual: uses a square curve.</summary>
    public static void SetVolume(string id, double v)
    {
        if (CurrentId == id && ch != null) ch.Volume = (float)(v * v);
    }

    public static void Play(string id, string path, double from = -1, double volume = DefaultVolume)
    {
        if (CurrentId == id && wo != null)
        {
            if (from >= 0) Seek(from);
            ch.Volume = (float)(volume * volume);
            if (wo.PlaybackState != PlaybackState.Playing) fade?.BeginFadeIn(120);
            wo.Play();
            Changed?.Invoke();
            return;
        }
        Stop();
        Mf.Init();
        rd = new MediaFoundationReader(Vault.PlainPath(path));
        ch = new NAudio.Wave.SampleProviders.SampleChannel(rd, true) { Volume = (float)(volume * volume) };
        wo = new WaveOutEvent { DesiredLatency = 120 };
        // avoid a sudden pop: short gentle fade-in
        fade = new NAudio.Wave.SampleProviders.FadeInOutSampleProvider(new SpeedProvider(ch, () => speed), true);
        fade.BeginFadeIn(180);
        wo.Init(fade);
        var myWo = wo;
        wo.PlaybackStopped += (s, e) =>
        {
            if (wo != myWo) return;
            if (rd != null && rd.CurrentTime >= rd.TotalTime - TimeSpan.FromMilliseconds(150)) rd.CurrentTime = TimeSpan.Zero;
            Application.Current?.Dispatcher.BeginInvoke(() => Changed?.Invoke());
        };
        CurrentId = id;
        if (from > 0) Seek(from);
        wo.Play();
        Changed?.Invoke();
    }

    public static void Pause() { wo?.Pause(); Changed?.Invoke(); }

    public static void Seek(double sec)
    {
        if (rd == null) return;
        sec = Math.Clamp(sec, 0, Math.Max(0, rd.TotalTime.TotalSeconds - 0.05));
        rd.CurrentTime = TimeSpan.FromSeconds(sec);
    }

    public static float Speed { get => speed; set { speed = value; Changed?.Invoke(); } }

    public static void Stop()
    {
        var w = wo; wo = null;
        try { w?.Stop(); } catch { }
        w?.Dispose();
        rd?.Dispose(); rd = null;
        CurrentId = null;
        Changed?.Invoke();
    }

    /// <summary>Simple speed changer (does not preserve pitch, just resamples; passes through untouched at 1x).</summary>
    sealed class SpeedProvider : ISampleProvider
    {
        readonly ISampleProvider src; readonly Func<float> sp;
        float[] buf = Array.Empty<float>();
        public SpeedProvider(ISampleProvider s, Func<float> f) { src = s; sp = f; }
        public WaveFormat WaveFormat => src.WaveFormat;
        public int Read(float[] buffer, int offset, int count)
        {
            float s = sp();
            if (Math.Abs(s - 1) < 0.01) return src.Read(buffer, offset, count);
            int chn = WaveFormat.Channels;
            int frames = count / chn;
            int need = (int)Math.Ceiling(frames * s) + 2;
            if (buf.Length < need * chn) buf = new float[need * chn];
            int got = src.Read(buf, 0, need * chn) / chn;
            if (got == 0) return 0;
            int outF = Math.Min(frames, (int)((got - 1) / s));
            for (int f = 0; f < outF; f++)
            {
                double p = f * s; int i = (int)p; double t = p - i;
                for (int c = 0; c < chn; c++)
                {
                    float a = buf[i * chn + c], b = buf[Math.Min(got - 1, i + 1) * chn + c];
                    buffer[offset + f * chn + c] = (float)(a + (b - a) * t);
                }
            }
            return outF * chn;
        }
    }
}

public static class AudioInfo
{
    /// <summary>Duration and waveform summary (n peaks). Should be called on a background thread.</summary>
    public static (double dur, float[] peaks) Analyze(string path, int n = 160)
    {
        Mf.Init();
        using var rd = new MediaFoundationReader(Vault.PlainPath(path));
        double dur = rd.TotalTime.TotalSeconds;
        var sp = rd.ToSampleProvider();
        int ch = sp.WaveFormat.Channels;
        long total = (long)(dur * sp.WaveFormat.SampleRate);
        if (total <= 0) return (dur, new float[n]);
        long per = Math.Max(1, total / n);
        var peaks = new float[n];
        var buf = new float[8192 * ch];
        long frame = 0; int r;
        while ((r = sp.Read(buf, 0, buf.Length)) > 0)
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
        var fmt = new WaveFormat(44100, 16, 1);
        using var w = new WaveFileWriter(path, fmt);
        int n = (int)(sec * 44100);
        for (int i = 0; i < n; i++)
        {
            double env = Math.Min(1, Math.Min(i / 2000.0, (n - i) / 2000.0)) * (0.4 + 0.6 * Math.Abs(Math.Sin(i / 44100.0 * 3)));
            short v = (short)(Math.Sin(2 * Math.PI * hz * i / 44100) * 12000 * env);
            w.WriteSample(v / 32768f);
        }
        return path;
    }
}
