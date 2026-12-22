using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Scrapbook.Core
{
    using Bitmap = Avalonia.Media.Imaging.Bitmap;

    /// <summary>System calls of the Mac version (same members as Core\Native.cs on Windows). Harmless on other systems.</summary>
    public static unsafe class Native
    {
        static readonly bool Mac = OperatingSystem.IsMacOS();

        [DllImport("/usr/lib/libSystem.B.dylib")] static extern nuint malloc_zone_pressure_relief(IntPtr zone, nuint goal);

        /// <summary>When hidden to the menu bar: collect garbage and give unused memory back to macOS.</summary>
        public static void TrimMemory()
        {
            try
            {
                System.Runtime.GCSettings.LargeObjectHeapCompactionMode = System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
                GC.Collect(2, GCCollectionMode.Aggressive, true, true); GC.WaitForPendingFinalizers(); GC.Collect();
                if (Mac) malloc_zone_pressure_relief(IntPtr.Zero, 0);
            }
            catch { }
        }

        /// <summary>Sends a file to the Trash.</summary>
        public static bool Recycle(string path)
        {
            if (!Mac) return false;
            try
            {
                using var pool = new ObjC.Pool();
                IntPtr err = IntPtr.Zero;
                var fm = ObjC.Send(ObjC.Class("NSFileManager"), "defaultManager");
                if (ObjC.SendBool(fm, "trashItemAtURL:resultingItemURL:error:", ObjC.FileUrl(path), IntPtr.Zero, (IntPtr)(&err))) return true;
                Store.Log("trash: " + ObjC.Error(err));
            }
            catch (Exception e) { Store.Log("trash: " + e.Message); }
            return false;
        }

        static readonly Helper icons = new("Finder icons", 5000), pictures = new("picture converter", 15000);

        /// <summary>
        /// Finder icon of the file (about 96 px). If the file does not exist, looks it up by extension. Null when macOS has none or doesn't
        /// answer in time; the card then shows a drawn one. Call it on a background thread.
        /// </summary>
        public static Bitmap FileIcon(string pathOrExt) => !Mac || string.IsNullOrEmpty(pathOrExt) ? null : icons.Ask(() => FinderIcon(pathOrExt));

        static Bitmap FinderIcon(string pathOrExt)
        {
            try
            {
                using var pool = new ObjC.Pool();
                var ws = Workspace;
                IntPtr img;
                if (File.Exists(pathOrExt) || Directory.Exists(pathOrExt)) img = ObjC.Send(ws, "iconForFile:", ObjC.Str(Path.GetFullPath(pathOrExt)));
                else
                {
                    var type = ObjC.Class("UTType", ObjC.UniformTypes);
                    var ext = Path.GetExtension(pathOrExt).TrimStart('.');
                    var t = ext.Length > 0 ? ObjC.Send(type, "typeWithFilenameExtension:", ObjC.Str(ext)) : IntPtr.Zero;
                    if (t == IntPtr.Zero) t = ObjC.Send(type, "typeWithIdentifier:", ObjC.Str("public.data"));
                    img = ObjC.Send(ws, "iconForContentType:", t);
                }
                if (img == IntPtr.Zero) return null;
                var r = new ObjC.CGRect { W = 96, H = 96 };
                return ToBitmap(ObjC.Send(img, "CGImageForProposedRect:context:hints:", (IntPtr)(&r), IntPtr.Zero, IntPtr.Zero));
            }
            catch (Exception e) { Store.Log("file icon: " + e.Message); return null; }
        }

        static IntPtr Workspace => ObjC.Send(ObjC.Class("NSWorkspace", ObjC.AppKit), "sharedWorkspace");

        /// <summary>
        /// Quick Look thumbnail (video, pdf, etc.), at most size × size pixels; for a film without one a picture from the film itself.
        /// Null if unavailable. Call it on a background thread.
        /// </summary>
        public static Bitmap Thumbnail(string path, int size)
        {
            if (!Mac) return null;
            try
            {
                path = Vault.PlainPath(path) ?? path;   // encrypted media: Quick Look reads a decrypted temp copy
                if (!File.Exists(path)) return null;
                return QuickLook(path, size) ?? (UI.U.IsExt(path, UI.U.VideoExt) ? FilmPicture(path, size) : null);
            }
            catch (Exception e) { Store.Log("thumbnail: " + e.Message); return null; }
        }

        static readonly HashSet<string> told = new();

        internal static Bitmap QuickLook(string path, int size)
        {
            try
            {
                using var pool = new ObjC.Pool();
                const nuint Thumbnail = 1 << 2;   // a real preview only, never the file type's icon
                var box = new ObjC.CGSize { W = size, H = size };
                var req = ObjC.Send(ObjC.Alloc("QLThumbnailGenerationRequest", ObjC.QuickLook), "initWithFileAtURL:size:scale:representationTypes:", ObjC.FileUrl(path), box, 1, Thumbnail);
                if (req == IntPtr.Zero) return null;
                var result = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
                try
                {
                    var gen = ObjC.Send(ObjC.Class("QLThumbnailGenerator", ObjC.QuickLook), "sharedGenerator");
                    ObjC.WithBlock("v24@?0@8@16", (rep, error) =>
                    {
                        byte[] png = null;
                        try
                        {
                            using var p = new ObjC.Pool();
                            if (rep != IntPtr.Zero) png = Png(ObjC.Send(rep, "CGImage"));
                            else { lock (told) if (!told.Add(Path.GetExtension(path))) return; Store.Log("Quick Look: nothing for " + Path.GetExtension(path) + ": " + ObjC.Error(error)); }
                        }
                        finally { result.TrySetResult(png); }
                    }, block => ObjC.Send(gen, "generateBestRepresentationForRequest:completionHandler:", req, block));
                    if (!result.Task.Wait(10_000)) { ObjC.Send(gen, "cancelRequest:", req); Store.Log("Quick Look: no answer in 10 s"); return null; }
                }
                finally { ObjC.Release(ref req); }
                return result.Task.Result is byte[] b ? new Bitmap(new MemoryStream(b)) : null;
            }
            catch (Exception e) { Store.Log("Quick Look: " + e.Message); return null; }
        }

        /// <summary>A picture from the first second of a film, turned upright, at most size × size pixels.</summary>
        internal static Bitmap FilmPicture(string path, int size)
        {
            IntPtr gen = IntPtr.Zero;
            try
            {
                using var pool = new ObjC.Pool();
                var asset = ObjC.Send(ObjC.Class("AVURLAsset", ObjC.AVFoundation), "URLAssetWithURL:options:", ObjC.FileUrl(path), IntPtr.Zero);
                gen = ObjC.Send(ObjC.Alloc("AVAssetImageGenerator", ObjC.AVFoundation), "initWithAsset:", asset);
                if (gen == IntPtr.Zero) return null;
                ObjC.Set(gen, "setAppliesPreferredTrackTransform:", true);
                ObjC.Set(gen, "setMaximumSize:", new ObjC.CGSize { W = size, H = size });
                var result = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
                // the block's arguments are picture, time (a struct: where it goes depends on the processor) and error
                ObjC.WithBlock("v56@?0^{CGImage=}8{?=qiIq}16@40", (image, _) =>
                {
                    byte[] png = null;
                    try { using var p = new ObjC.Pool(); png = Png(image); } finally { result.TrySetResult(png); }
                }, block => ObjC.Send(gen, "generateCGImageAsynchronouslyForTime:completionHandler:", ObjC.CMTime.From(1), block));
                if (!result.Task.Wait(10_000)) ObjC.Send(gen, "cancelAllCGImageGeneration");
                if (result.Task.IsCompleted && result.Task.Result is byte[] b) return new Bitmap(new MemoryStream(b));
                Store.Log("film picture: none for " + Path.GetExtension(path));
            }
            catch (Exception e) { Store.Log("film picture: " + e.Message); }
            finally { ObjC.Release(ref gen); }
            return null;
        }

        // ---------------------------------------------------------------- ImageIO

        [DllImport(ObjC.ImageIO)] static extern IntPtr CGImageSourceCreateWithURL(IntPtr url, IntPtr options);
        [DllImport(ObjC.ImageIO)] static extern IntPtr CGImageSourceCreateThumbnailAtIndex(IntPtr source, nuint index, IntPtr options);
        [DllImport(ObjC.ImageIO)] static extern IntPtr CGImageDestinationCreateWithData(IntPtr data, IntPtr type, nuint count, IntPtr options);
        [DllImport(ObjC.ImageIO)] static extern void CGImageDestinationAddImage(IntPtr dest, IntPtr image, IntPtr properties);
        [DllImport(ObjC.ImageIO)] static extern byte CGImageDestinationFinalize(IntPtr dest);

        static byte[] Png(IntPtr cgImage)
        {
            if (cgImage == IntPtr.Zero) return null;
            IntPtr data = ObjC.CFDataCreateMutable(IntPtr.Zero, 0), dest = IntPtr.Zero;
            try
            {
                dest = CGImageDestinationCreateWithData(data, ObjC.Str("public.png"), 1, IntPtr.Zero);
                if (dest == IntPtr.Zero) return null;
                CGImageDestinationAddImage(dest, cgImage, IntPtr.Zero);
                return CGImageDestinationFinalize(dest) != 0 ? ObjC.Bytes(data) : null;
            }
            finally { if (dest != IntPtr.Zero) ObjC.CFRelease(dest); ObjC.CFRelease(data); }
        }

        static Bitmap ToBitmap(IntPtr cgImage) => Png(cgImage) is byte[] b ? new Bitmap(new MemoryStream(b)) : null;

        /// <summary>
        /// PNG bytes of an image file the app's own decoder can't read (HEIC, AVIF, TIFF…), turned upright, at most 6000 px.
        /// Null when macOS can't read it either or doesn't answer in time (and always on other systems). A large photo takes a moment:
        /// call it on a background thread.
        /// </summary>
        public static byte[] ToPng(string path) => Mac ? pictures.Ask(() => Convert(path)) : null;

        [DllImport(ObjC.ImageIO)] static extern IntPtr CGImageSourceCopyPropertiesAtIndex(IntPtr source, nuint index, IntPtr options);

        /// <summary>Size of such a picture, upright, read from its header only. Null if unknown.</summary>
        public static Avalonia.PixelSize? PictureSize(string path) => !Mac ? null : pictures.Ask<Avalonia.PixelSize?>(() =>
        {
            path = Vault.PlainPath(path);
            if (path == null || !File.Exists(path)) return null;
            using var pool = new ObjC.Pool();
            IntPtr src = CGImageSourceCreateWithURL(ObjC.FileUrl(path), IntPtr.Zero), all = IntPtr.Zero;
            if (src == IntPtr.Zero) return null;
            try
            {
                all = CGImageSourceCopyPropertiesAtIndex(src, 0, IntPtr.Zero);
                if (all == IntPtr.Zero) return null;
                int Get(string n) => ObjC.Send(all, "objectForKey:", ObjC.Const(ObjC.ImageIO, "kCGImageProperty" + n)) is var v && v != IntPtr.Zero ? (int)ObjC.Send(v, "integerValue") : 0;
                int w = Get("PixelWidth"), h = Get("PixelHeight");
                return w <= 0 || h <= 0 ? null : Get("Orientation") >= 5 ? new(h, w) : new(w, h);   // 5 to 8: lying
            }
            finally { if (all != IntPtr.Zero) ObjC.CFRelease(all); ObjC.CFRelease(src); }
        });

        static byte[] Convert(string path)
        {
            IntPtr src = IntPtr.Zero, img = IntPtr.Zero;
            try
            {
                path = Vault.PlainPath(path);
                if (path == null || !File.Exists(path)) return null;
                using var pool = new ObjC.Pool();
                IntPtr K(string n) => ObjC.Const(ObjC.ImageIO, "kCGImageSource" + n);
                src = CGImageSourceCreateWithURL(ObjC.FileUrl(path), IntPtr.Zero);
                if (src == IntPtr.Zero) return null;
                // the "thumbnail" call at full size is the one that applies the photo's rotation
                img = CGImageSourceCreateThumbnailAtIndex(src, 0, ObjC.Dict((K("CreateThumbnailFromImageAlways"), ObjC.Num(true)), (K("CreateThumbnailWithTransform"), ObjC.Num(true)), (K("ThumbnailMaxPixelSize"), ObjC.Num(6000L))));
                return Png(img);
            }
            catch (Exception e) { Store.Log("image conversion: " + e.Message); return null; }
            finally { if (img != IntPtr.Zero) ObjC.CFRelease(img); if (src != IntPtr.Zero) ObjC.CFRelease(src); }
        }

        // ---------------------------------------------------------------- opening things

        /// <summary>Opens a file, folder or address with the default app. Throws when nothing can open it.</summary>
        public static void Open(string pathOrUrl)
        {
            try
            {
                if (!Mac) throw new PlatformNotSupportedException("macOS only");
                bool file = File.Exists(pathOrUrl);
                if (file) pathOrUrl = Vault.PlainPath(pathOrUrl) ?? pathOrUrl;
                if (file || Directory.Exists(pathOrUrl)) pathOrUrl = Path.GetFullPath(pathOrUrl);
                else if (!Uri.TryCreate(pathOrUrl, UriKind.Absolute, out var u) || u.IsFile) throw new FileNotFoundException(Path.GetFileName(pathOrUrl));
                var (exit, output) = Tool("/usr/bin/open", 5000, pathOrUrl);
                if (exit is not (0 or null)) throw new IOException(output);
            }
            catch (Exception e) { Store.Log("could not open: " + pathOrUrl + " " + e.Message); throw; }
        }

        /// <summary>Shows the file in Finder.</summary>
        public static void ShowInFolder(string path)
        {
            if (!Mac) return;
            try { path = Vault.PlainPath(path) ?? path; Tool("/usr/bin/open", 5000, "-R", Path.GetFullPath(path)); }
            catch (Exception e) { Store.Log("show in Finder: " + e.Message); }
        }

        /// <summary>
        /// Runs one of macOS' own tools; arguments are passed as they are (no shell). Exit code null: still running after
        /// the time limit (it is left alone).
        /// </summary>
        internal static (int? exit, string output) Tool(string exe, int timeoutMs, params string[] args)
        {
            var psi = new ProcessStartInfo(exe) { UseShellExecute = false, RedirectStandardError = true, RedirectStandardOutput = true };
            foreach (var a in args) psi.ArgumentList.Add(a);
            var p = Process.Start(psi);
            var read = Task.WhenAll(p.StandardError.ReadToEndAsync(), p.StandardOutput.ReadToEndAsync());
            if (!p.WaitForExit(timeoutMs)) return (null, "");
            var text = read.Wait(1000) ? string.Join(" ", read.Result).Trim() : "";
            using (p) return (p.ExitCode, text);
        }

        // ---------- programs that outlive the app

        [DllImport("libc")] static extern uint getuid();
        [DllImport("libc")] static extern int access([MarshalAs(UnmanagedType.LPUTF8Str)] string path, int mode);
        [DllImport("libc")] static extern IntPtr* _NSGetEnviron();
        // posix_spawnattr_t is one pointer on macOS (spawn.h); these return the error number instead of setting errno
        [DllImport("libc")] static extern int posix_spawnattr_init(IntPtr* attr);
        [DllImport("libc")] static extern int posix_spawnattr_setflags(IntPtr* attr, short flags);
        [DllImport("libc")] static extern int posix_spawnattr_destroy(IntPtr* attr);
        [DllImport("libc")] static extern int posix_spawn(int* pid, [MarshalAs(UnmanagedType.LPUTF8Str)] string path, IntPtr fileActions, IntPtr* attr, IntPtr* argv, IntPtr envp);

        [DllImport("libc")] static extern void _exit(int code);

        /// <summary>
        /// Ends the program here and now; call it when everything is saved. The usual way out runs the clean-up code of every loaded
        /// framework first, and that can wait without end for a call that is still stuck in one of them: the window is gone, the app is not.
        /// </summary>
        internal static void EndProcess(int code)
        {
            Console.Out.Flush();
            if (Mac) _exit(code); else Environment.Exit(code);
        }

        static int ending;

        /// <summary>A safety net from the moment everything is saved: the app ends within the given time, whatever still runs.</summary>
        internal static void EndWithin(int ms)
        {
            if (Interlocked.Exchange(ref ending, 1) != 0) return;
            new Thread(() => { Thread.Sleep(ms); Store.Log("quit: ended the hard way"); EndProcess(0); }) { IsBackground = true, Name = "end" }.Start();
        }

        internal static uint UserId => Mac ? getuid() : 0;
        internal static bool CanWrite(string path) => Mac && access(path, 2 /* W_OK */) == 0;

        /// <summary>
        /// Starts a program in a session of its own. macOS can end everything left in the app's process group when the app quits, and
        /// Process.Start can't leave that group; here the new session exists before the program's first line runs.
        /// </summary>
        internal static void SpawnDetached(string exe, params string[] args)
        {
            if (!Mac) throw new PlatformNotSupportedException();
            const short newSession = 0x0400;   // POSIX_SPAWN_SETSID
            var texts = args.Prepend(exe).Select(Marshal.StringToCoTaskMemUTF8).ToArray();
            try
            {
                var argv = stackalloc IntPtr[texts.Length + 1];
                for (int i = 0; i < texts.Length; i++) argv[i] = texts[i];
                argv[texts.Length] = IntPtr.Zero;
                IntPtr attr; int pid, error = posix_spawnattr_init(&attr);
                if (error == 0)
                {
                    error = posix_spawnattr_setflags(&attr, newSession);
                    if (error == 0) error = posix_spawn(&pid, exe, IntPtr.Zero, &attr, argv, *_NSGetEnviron());
                    posix_spawnattr_destroy(&attr);
                }
                if (error != 0) throw new IOException($"{exe} could not be started (error {error})");
            }
            finally { foreach (var t in texts) Marshal.FreeCoTaskMem(t); }
        }

        static IntPtr awake;

        /// <summary>
        /// Without this macOS slows the timers of an app that has no window open ("App Nap") and a reminder could ring minutes late.
        /// The Mac itself may still sleep.
        /// </summary>
        public static void KeepTimersOnTime()
        {
            if (!Mac || awake != IntPtr.Zero) return;
            try
            {
                using var pool = new ObjC.Pool();
                const long userInitiatedAllowingIdleSystemSleep = 0x00FFFFFFL & ~(1L << 20);
                awake = ObjC.Retain(ObjC.Send(ObjC.Send(ObjC.Class("NSProcessInfo"), "processInfo"), "beginActivityWithOptions:reason:", (IntPtr)userInitiatedAllowingIdleSystemSleep, ObjC.Str("Reminders ring on time")));
            }
            catch (Exception e) { Store.Log("app nap: " + e.Message); }
        }

        /// <summary>The system's own "About" window; it takes icon and version from Info.plist.</summary>
        public static void ShowAbout()
        {
            if (!Mac) return;
            try { using var pool = new ObjC.Pool(); ObjC.Send(ObjC.Send(ObjC.Class("NSApplication", ObjC.AppKit), "sharedApplication"), "orderFrontStandardAboutPanel:", IntPtr.Zero); }
            catch (Exception e) { Store.Log("about: " + e.Message); }
        }

        /// <summary>The window frame follows the notebook theme.</summary>
        public static void DarkTitle(Avalonia.Controls.Window w, bool dark) => w.RequestedThemeVariant = dark ? Avalonia.Styling.ThemeVariant.Dark : Avalonia.Styling.ThemeVariant.Light;

        /// <summary>System Settings → Accessibility → Display → Reduce motion.</summary>
        public static bool ReduceMotion
        {
            get
            {
                if (!Mac) return false;
                try { using var pool = new ObjC.Pool(); return ObjC.SendBool(Workspace, "accessibilityDisplayShouldReduceMotion"); }
                catch { return false; }
            }
        }
    }
}
