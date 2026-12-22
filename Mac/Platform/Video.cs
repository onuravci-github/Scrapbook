using System.Runtime.InteropServices;

namespace Scrapbook.Core
{
    using Bitmap = Avalonia.Media.Imaging.Bitmap;
    using Dispatcher = Avalonia.Threading.Dispatcher;
    using DispatcherTimer = Avalonia.Threading.DispatcherTimer;
    using PixelSize = Avalonia.PixelSize;
    using WriteableBitmap = Avalonia.Media.Imaging.WriteableBitmap;

    /// <summary>
    /// Plays a video into bitmaps, so it can be shown inside a rotated and zoomed card (a native video view can't be).
    /// AVPlayer does the timing and the sound; while playing, the newest picture is copied at most 30 times a second.
    /// Create, use and dispose it on the UI thread; all events are raised there. On other systems it only raises Failed.
    /// </summary>
    public sealed unsafe class VideoPlayer : IDisposable
    {
        /// <summary>Longest side of the pictures; larger videos are scaled down by the video decoder.</summary>
        const int MaxSide = 1280;

        public event Action Opened, Ended, Failed, FrameReady;

        IntPtr player, item, output;
        readonly DispatcherTimer timer;
        readonly WriteableBitmap[] frames = new WriteableBitmap[2];
        int back, turns, idle, waited;
        bool opened, playing, dead;
        double volume = 0.5, seekTo = -1;
        long seekAt;

        public VideoPlayer(string path)
        {
            timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
            timer.Tick += (_, _) => Tick();
            try
            {
                if (!OperatingSystem.IsMacOS()) throw new PlatformNotSupportedException("macOS only");
                path = Vault.PlainPath(path);
                if (path == null || !File.Exists(path)) throw new FileNotFoundException();
                using var pool = new ObjC.Pool();
                item = ObjC.Retain(ObjC.Send(ObjC.Class("AVPlayerItem", ObjC.AVFoundation), "playerItemWithURL:", ObjC.FileUrl(path)));
                player = ObjC.Send(ObjC.Alloc("AVPlayer", ObjC.AVFoundation), "initWithPlayerItem:", item);
                ObjC.Set(player, "setVolume:", (float)volume);
                timer.Start();
            }
            catch (Exception e)
            {
                if (OperatingSystem.IsMacOS()) Store.Log("video: " + e.Message);
                Dispatcher.UIThread.Post(Fail);   // after the caller has added its handlers
            }
        }

        /// <summary>The newest picture (null before the first one). It alternates between two bitmaps, so assigning it to an image shows it.</summary>
        public Bitmap Frame { get; private set; }

        /// <summary>Size of the picture in pixels, turned upright (0×0 before Opened).</summary>
        public PixelSize Size { get; private set; }

        /// <summary>Length in seconds (0 before Opened).</summary>
        public double Duration { get; private set; }

        /// <summary>Plain gain 0..1 (0.5 like the Windows version's player).</summary>
        public double Volume
        {
            get => volume;
            set { volume = Math.Clamp(value, 0, 1); if (player != IntPtr.Zero) ObjC.Set(player, "setVolume:", (float)volume); }
        }

        /// <summary>Position in seconds.</summary>
        public double Position
        {
            get
            {
                if (dead || player == IntPtr.Zero) return 0;
                // a jump takes a moment: don't report the old position meanwhile
                if (seekTo >= 0 && (!opened || Environment.TickCount64 - seekAt < 300)) return seekTo;
                return ObjC.SendTime(player, "currentTime").Seconds;
            }
            set
            {
                if (dead || player == IntPtr.Zero) return;
                seekTo = Math.Max(0, opened ? Math.Min(value, Duration) : value);
                seekAt = Environment.TickCount64;
                if (!opened) return;   // done in Open: AVPlayer can't seek before it is ready
                using var pool = new ObjC.Pool();
                var near = ObjC.CMTime.From(0.1);
                ObjC.Set(player, "seekToTime:toleranceBefore:toleranceAfter:", ObjC.CMTime.From(seekTo), near, near);
                idle = 0;
                timer.Start();
            }
        }

        public void Play()
        {
            if (dead || player == IntPtr.Zero) return;
            if (opened && Duration > 0 && Position >= Duration - 0.05) Position = 0;
            playing = true; idle = 0;
            using var pool = new ObjC.Pool();
            ObjC.Send(player, "play");
            timer.Start();
        }

        public void Pause()
        {
            playing = false; idle = 0;
            if (dead || player == IntPtr.Zero) return;
            using var pool = new ObjC.Pool();
            ObjC.Send(player, "pause");
        }

        /// <summary>Pauses and rewinds.</summary>
        public void Stop() { Pause(); Position = 0; }

        void Fail()
        {
            if (dead) return;
            Dispose();
            Failed?.Invoke();
        }

        void Tick()
        {
            if (dead) return;
            try
            {
                using var pool = new ObjC.Pool();
                if (!opened)
                {
                    var st = ObjC.Send(item, "status");   // AVPlayerItemStatus: 0 unknown, 1 ready, 2 failed
                    if (st == 1) Open();
                    else if (st == 2 || ++waited > 600) { Store.Log("video: " + (st == 2 ? ObjC.Error(ObjC.Send(item, "error")) : "not ready in time")); Fail(); }
                    return;
                }
                if (Grab()) { idle = 0; FrameReady?.Invoke(); }
                else idle++;
                if (dead) return;
                if (playing)
                {
                    if (idle > 2 && ObjC.SendFloat(player, "rate") == 0 && Position >= Duration - 0.3) { playing = false; timer.Stop(); Ended?.Invoke(); }
                }
                else if (idle > 30) timer.Stop();   // paused, and the picture after a jump has arrived
            }
            catch (Exception e) { Store.Log("video: " + e.Message); Fail(); }
        }

        void Open()
        {
            var tracks = ObjC.Send(ObjC.Send(item, "asset"), "tracksWithMediaType:", ObjC.Const(ObjC.AVFoundation, "AVMediaTypeVideo"));
            var track = ObjC.Send(tracks, "firstObject");
            if (track == IntPtr.Zero) { Store.Log("video: no picture in the file"); Fail(); return; }
            var size = ObjC.SendSize(track, "naturalSize");
            var t = ObjC.SendTransform(track, "preferredTransform");
            // phones store the picture lying and note how to turn it (quarter turns clockwise); the video output ignores the note
            turns = Math.Abs(t.B) > Math.Abs(t.A) ? t.B > 0 ? 1 : 3 : t.A < 0 && t.D < 0 ? 2 : 0;
            double k = Math.Min(1, MaxSide / Math.Max(1, Math.Max(size.W, size.H)));
            int w = Math.Max(2, (int)Math.Round(size.W * k / 2) * 2), h = Math.Max(2, (int)Math.Round(size.H * k / 2) * 2);
            Size = turns % 2 == 0 ? new PixelSize(w, h) : new PixelSize(h, w);
            Duration = ObjC.SendTime(item, "duration").Seconds;

            IntPtr K(string n) => ObjC.Const(ObjC.CoreVideo, "kCVPixelBuffer" + n);
            var want = ObjC.Dict((K("PixelFormatTypeKey"), ObjC.Num(0x42475241L /* BGRA */)), (K("WidthKey"), ObjC.Num((long)w)), (K("HeightKey"), ObjC.Num((long)h)));
            output = ObjC.Send(ObjC.Alloc("AVPlayerItemVideoOutput", ObjC.AVFoundation), "initWithPixelBufferAttributes:", want);
            ObjC.Send(item, "addOutput:", output);
            opened = true;
            if (seekTo >= 0) Position = seekTo;
            Opened?.Invoke();
        }

        // ---------------------------------------------------------------- pictures

        [DllImport(ObjC.QuartzCore)] static extern double CACurrentMediaTime();
        [DllImport(ObjC.CoreVideo)] static extern int CVPixelBufferLockBaseAddress(IntPtr b, ulong flags);
        [DllImport(ObjC.CoreVideo)] static extern int CVPixelBufferUnlockBaseAddress(IntPtr b, ulong flags);
        [DllImport(ObjC.CoreVideo)] static extern byte* CVPixelBufferGetBaseAddress(IntPtr b);
        [DllImport(ObjC.CoreVideo)] static extern nuint CVPixelBufferGetBytesPerRow(IntPtr b);
        [DllImport(ObjC.CoreVideo)] static extern nuint CVPixelBufferGetWidth(IntPtr b);
        [DllImport(ObjC.CoreVideo)] static extern nuint CVPixelBufferGetHeight(IntPtr b);

        /// <summary>Copies the picture due now into the free bitmap, if there is a new one.</summary>
        bool Grab()
        {
            var now = ObjC.SendTime(output, "itemTimeForHostTime:", CACurrentMediaTime());
            if (!ObjC.SendBool(output, "hasNewPixelBufferForItemTime:", now)) return false;
            var buf = ObjC.SendAt(output, "copyPixelBufferForItemTime:itemTimeForDisplay:", now);
            if (buf == IntPtr.Zero) return false;
            const ulong ReadOnly = 1;
            try
            {
                if (CVPixelBufferLockBaseAddress(buf, ReadOnly) != 0) return false;
                try { Copy(CVPixelBufferGetBaseAddress(buf), (int)CVPixelBufferGetWidth(buf), (int)CVPixelBufferGetHeight(buf), (int)CVPixelBufferGetBytesPerRow(buf)); }
                finally { CVPixelBufferUnlockBaseAddress(buf, ReadOnly); }
                return true;
            }
            finally { ObjC.CFRelease(buf); }
        }

        void Copy(byte* src, int w, int h, int stride)
        {
            var size = turns % 2 == 0 ? new PixelSize(w, h) : new PixelSize(h, w);
            var bmp = frames[back];
            if (bmp == null || bmp.PixelSize != size)
                bmp = frames[back] = new WriteableBitmap(size, new Avalonia.Vector(96, 96), Avalonia.Platform.PixelFormat.Bgra8888, Avalonia.Platform.AlphaFormat.Opaque);
            using (var fb = bmp.Lock()) CopyTurned(src, w, h, stride, (byte*)fb.Address, fb.RowBytes, turns);
            Frame = bmp; Size = size;
            back ^= 1;
        }

        /// <summary>Copies 32-bit pixels, turned clockwise by the given number of quarter turns.</summary>
        internal static void CopyTurned(byte* src, int w, int h, int srcStride, byte* dst, int dstStride, int turns)
        {
            for (int y = 0; y < h; y++)
            {
                var s = (uint*)(src + (long)y * srcStride);
                switch (turns)
                {
                    case 1: for (int x = 0; x < w; x++) *(uint*)(dst + (long)x * dstStride + (h - 1 - y) * 4L) = s[x]; break;
                    case 2: { var d = (uint*)(dst + (long)(h - 1 - y) * dstStride); for (int x = 0; x < w; x++) d[w - 1 - x] = s[x]; break; }
                    case 3: for (int x = 0; x < w; x++) *(uint*)(dst + (long)(w - 1 - x) * dstStride + y * 4L) = s[x]; break;
                    default: Buffer.MemoryCopy(s, dst + (long)y * dstStride, dstStride, w * 4L); break;
                }
            }
        }

        /// <summary>Stops and releases the player. The last <see cref="Frame"/> stays valid.</summary>
        public void Dispose()
        {
            if (dead) return;
            dead = true; playing = false;
            timer.Stop();
            if (player == IntPtr.Zero) return;
            using var pool = new ObjC.Pool();
            ObjC.Send(player, "pause");
            if (output != IntPtr.Zero) ObjC.Send(item, "removeOutput:", output);
            ObjC.Send(player, "replaceCurrentItemWithPlayerItem:", IntPtr.Zero);
            ObjC.Release(ref output); ObjC.Release(ref player); ObjC.Release(ref item);
        }
    }
}
