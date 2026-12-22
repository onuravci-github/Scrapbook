using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Scrapbook.Core;

/// <summary>
/// Small shared helper for calling macOS frameworks. Every caller checks <see cref="OperatingSystem.IsMacOS"/> first.
/// objc_msgSend is not a varargs function: each argument/return shape has its own signature here. BOOL arguments are passed
/// as a full register (1 or 0), which is valid on Apple Silicon and Intel.
/// </summary>
static unsafe class ObjC
{
    const string Lib = "/usr/lib/libobjc.A.dylib", Sys = "/usr/lib/libSystem.B.dylib", Fw = "/System/Library/Frameworks/";
    public const string CoreFoundation = Fw + "CoreFoundation.framework/CoreFoundation";
    public const string Foundation = Fw + "Foundation.framework/Foundation";
    public const string AppKit = Fw + "AppKit.framework/AppKit";
    public const string AVFoundation = Fw + "AVFoundation.framework/AVFoundation";
    public const string AudioToolbox = Fw + "AudioToolbox.framework/AudioToolbox";
    public const string CoreVideo = Fw + "CoreVideo.framework/CoreVideo";
    public const string QuartzCore = Fw + "QuartzCore.framework/QuartzCore";
    public const string ImageIO = Fw + "ImageIO.framework/ImageIO";
    public const string Security = Fw + "Security.framework/Security";
    public const string QuickLook = Fw + "QuickLookThumbnailing.framework/QuickLookThumbnailing";
    public const string UniformTypes = Fw + "UniformTypeIdentifiers.framework/UniformTypeIdentifiers";

    static readonly bool X64 = RuntimeInformation.ProcessArchitecture == Architecture.X64;

    // ---------------------------------------------------------------- structs

    [StructLayout(LayoutKind.Sequential)] public struct CGSize { public double W, H; }
    [StructLayout(LayoutKind.Sequential)] public struct CGRect { public double X, Y, W, H; }
    [StructLayout(LayoutKind.Sequential)] public struct CGAffineTransform { public double A, B, C, D, Tx, Ty; }

    /// <summary>CoreMedia time (24 bytes): value / timescale seconds.</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public struct CMTime
    {
        public long Value; public int Scale; public uint Flags; public long Epoch;
        public static CMTime From(double seconds) => new() { Value = (long)Math.Round(seconds * 600), Scale = 600, Flags = 1 };
        /// <summary>Seconds; 0 for an invalid, infinite or unknown time.</summary>
        public readonly double Seconds => (Flags & 0b11101) == 1 && Scale != 0 ? (double)Value / Scale : 0;   // valid, not ±infinite, not indefinite
    }

    // ---------------------------------------------------------------- runtime

    [DllImport(Lib)] static extern IntPtr objc_getClass([MarshalAs(UnmanagedType.LPUTF8Str)] string name);
    [DllImport(Lib)] static extern IntPtr sel_registerName([MarshalAs(UnmanagedType.LPUTF8Str)] string name);
    [DllImport(Lib)] static extern IntPtr objc_autoreleasePoolPush();
    [DllImport(Lib)] static extern void objc_autoreleasePoolPop(IntPtr pool);

    static readonly ConcurrentDictionary<string, IntPtr> sels = new(), consts = new();
    static readonly ConcurrentDictionary<string, bool> loaded = new();

    /// <summary>Loads a framework (once).</summary>
    public static void Load(string framework) => loaded.GetOrAdd(framework, f => NativeLibrary.TryLoad(f, out _));

    static IntPtr S(string selector) => sels.GetOrAdd(selector, sel_registerName);

    /// <summary>A class from the given framework; throws when this macOS doesn't have it.</summary>
    public static IntPtr Class(string name, string framework = Foundation)
    {
        Load(framework);
        var c = objc_getClass(name);
        return c != IntPtr.Zero ? c : throw new PlatformNotSupportedException("macOS class missing: " + name);
    }

    /// <summary>The value of an exported object constant (kSecClass, AVFormatIDKey…).</summary>
    public static IntPtr Const(string framework, string name) =>
        consts.GetOrAdd(name, n => Marshal.ReadIntPtr(NativeLibrary.GetExport(NativeLibrary.Load(framework), n)));

    /// <summary>Autorelease pool for one scope: <c>using var pool = new ObjC.Pool();</c> (same thread, never across an await).</summary>
    public readonly ref struct Pool
    {
        readonly IntPtr p;
        public Pool() { Load(Foundation); p = objc_autoreleasePoolPush(); }
        public void Dispose() => objc_autoreleasePoolPop(p);
    }

    // ---------------------------------------------------------------- messages

    [DllImport(Lib, EntryPoint = "objc_msgSend")] static extern IntPtr M(IntPtr o, IntPtr s);
    [DllImport(Lib, EntryPoint = "objc_msgSend")] static extern IntPtr M(IntPtr o, IntPtr s, IntPtr a);
    [DllImport(Lib, EntryPoint = "objc_msgSend")] static extern IntPtr M(IntPtr o, IntPtr s, IntPtr a, IntPtr b);
    [DllImport(Lib, EntryPoint = "objc_msgSend")] static extern IntPtr M(IntPtr o, IntPtr s, IntPtr a, IntPtr b, IntPtr c);
    [DllImport(Lib, EntryPoint = "objc_msgSend")] static extern IntPtr M(IntPtr o, IntPtr s, IntPtr url, CGSize size, double scale, nuint types);
    [DllImport(Lib, EntryPoint = "objc_msgSend")] static extern IntPtr M(IntPtr o, IntPtr s, CMTime t, CMTime* shown);
    [DllImport(Lib, EntryPoint = "objc_msgSend")] static extern IntPtr M(IntPtr o, IntPtr s, CMTime t, IntPtr a);
    [DllImport(Lib, EntryPoint = "objc_msgSend")] static extern void MSetSize(IntPtr o, IntPtr s, CGSize a);
    [DllImport(Lib, EntryPoint = "objc_msgSend")] static extern byte MBool(IntPtr o, IntPtr s);
    [DllImport(Lib, EntryPoint = "objc_msgSend")] static extern byte MBool(IntPtr o, IntPtr s, IntPtr a);
    [DllImport(Lib, EntryPoint = "objc_msgSend")] static extern byte MBool(IntPtr o, IntPtr s, IntPtr a, IntPtr b, IntPtr c);
    [DllImport(Lib, EntryPoint = "objc_msgSend")] static extern byte MBool(IntPtr o, IntPtr s, CMTime t);
    [DllImport(Lib, EntryPoint = "objc_msgSend")] static extern byte MBool(IntPtr o, IntPtr s, IntPtr a, CMTime t);
    [DllImport(Lib, EntryPoint = "objc_msgSend")] static extern double MDouble(IntPtr o, IntPtr s);
    [DllImport(Lib, EntryPoint = "objc_msgSend")] static extern float MFloat(IntPtr o, IntPtr s);
    [DllImport(Lib, EntryPoint = "objc_msgSend")] static extern float MFloat(IntPtr o, IntPtr s, nuint a);
    [DllImport(Lib, EntryPoint = "objc_msgSend")] static extern IntPtr MD(IntPtr o, IntPtr s, double a);
    [DllImport(Lib, EntryPoint = "objc_msgSend")] static extern void MF(IntPtr o, IntPtr s, float a);
    [DllImport(Lib, EntryPoint = "objc_msgSend")] static extern void MFD(IntPtr o, IntPtr s, float a, double b);
    [DllImport(Lib, EntryPoint = "objc_msgSend")] static extern void MTime(IntPtr o, IntPtr s, CMTime a);
    [DllImport(Lib, EntryPoint = "objc_msgSend")] static extern void MTime(IntPtr o, IntPtr s, CMTime a, CMTime b, CMTime c);
    [DllImport(Lib, EntryPoint = "objc_msgSend")] static extern void MTransform(IntPtr o, IntPtr s, CGAffineTransform t);
    [DllImport(Lib, EntryPoint = "objc_msgSend")] static extern CGSize MSize(IntPtr o, IntPtr s);
    // structs over 16 bytes come back through a hidden pointer: on Intel that is a separate entry point
    [DllImport(Lib, EntryPoint = "objc_msgSend")] static extern CMTime MRetTime(IntPtr o, IntPtr s);
    [DllImport(Lib, EntryPoint = "objc_msgSend")] static extern CMTime MRetTime(IntPtr o, IntPtr s, double a);
    [DllImport(Lib, EntryPoint = "objc_msgSend")] static extern CGAffineTransform MRetTransform(IntPtr o, IntPtr s);
    [DllImport(Lib, EntryPoint = "objc_msgSend_stret")] static extern void StTime(CMTime* r, IntPtr o, IntPtr s);
    [DllImport(Lib, EntryPoint = "objc_msgSend_stret")] static extern void StTime(CMTime* r, IntPtr o, IntPtr s, double a);
    [DllImport(Lib, EntryPoint = "objc_msgSend_stret")] static extern void StTransform(CGAffineTransform* r, IntPtr o, IntPtr s);

    public static IntPtr Send(IntPtr o, string sel) => M(o, S(sel));
    public static IntPtr Send(IntPtr o, string sel, IntPtr a) => M(o, S(sel), a);
    public static IntPtr Send(IntPtr o, string sel, IntPtr a, IntPtr b) => M(o, S(sel), a, b);
    public static IntPtr Send(IntPtr o, string sel, IntPtr a, IntPtr b, IntPtr c) => M(o, S(sel), a, b, c);
    public static IntPtr Send(IntPtr o, string sel, IntPtr url, CGSize size, double scale, nuint types) => M(o, S(sel), url, size, scale, types);
    /// <summary>copyPixelBufferForItemTime:itemTimeForDisplay: (the shown time is not needed).</summary>
    public static IntPtr SendAt(IntPtr o, string sel, CMTime t) => M(o, S(sel), t, null);
    public static IntPtr Send(IntPtr o, string sel, CMTime t, IntPtr a) => M(o, S(sel), t, a);
    public static bool SendBool(IntPtr o, string sel) => MBool(o, S(sel)) != 0;
    public static bool SendBool(IntPtr o, string sel, IntPtr a) => MBool(o, S(sel), a) != 0;
    public static bool SendBool(IntPtr o, string sel, IntPtr a, IntPtr b, IntPtr c) => MBool(o, S(sel), a, b, c) != 0;
    public static bool SendBool(IntPtr o, string sel, CMTime t) => MBool(o, S(sel), t) != 0;
    public static bool SendBool(IntPtr o, string sel, IntPtr a, CMTime t) => MBool(o, S(sel), a, t) != 0;
    public static double SendDouble(IntPtr o, string sel) => MDouble(o, S(sel));
    public static float SendFloat(IntPtr o, string sel) => MFloat(o, S(sel));
    public static float SendFloat(IntPtr o, string sel, nuint a) => MFloat(o, S(sel), a);
    public static CGSize SendSize(IntPtr o, string sel) => MSize(o, S(sel));
    public static void Set(IntPtr o, string sel, bool v) => M(o, S(sel), v ? 1 : 0);
    public static void Set(IntPtr o, string sel, double v) => MD(o, S(sel), v);
    public static void Set(IntPtr o, string sel, float v) => MF(o, S(sel), v);
    public static void Set(IntPtr o, string sel, float v, double w) => MFD(o, S(sel), v, w);
    public static void Set(IntPtr o, string sel, CGSize v) => MSetSize(o, S(sel), v);
    public static void Set(IntPtr o, string sel, CMTime v) => MTime(o, S(sel), v);
    public static void Set(IntPtr o, string sel, CMTime a, CMTime b, CMTime c) => MTime(o, S(sel), a, b, c);
    public static void Set(IntPtr o, string sel, CGAffineTransform v) => MTransform(o, S(sel), v);

    public static CMTime SendTime(IntPtr o, string sel)
    {
        if (!X64) return MRetTime(o, S(sel));
        CMTime t = default; StTime(&t, o, S(sel)); return t;
    }

    public static CMTime SendTime(IntPtr o, string sel, double a)
    {
        if (!X64) return MRetTime(o, S(sel), a);
        CMTime t = default; StTime(&t, o, S(sel), a); return t;
    }

    public static CGAffineTransform SendTransform(IntPtr o, string sel)
    {
        if (!X64) return MRetTransform(o, S(sel));
        CGAffineTransform t = default; StTransform(&t, o, S(sel)); return t;
    }

    /// <summary>A new object that must be initialised; the caller owns it.</summary>
    public static IntPtr Alloc(string cls, string framework) => Send(Class(cls, framework), "alloc");
    public static IntPtr Retain(IntPtr o) => o == IntPtr.Zero ? o : Send(o, "retain");
    /// <summary>Releases an object the caller owns and clears the variable.</summary>
    public static void Release(ref IntPtr o) { var x = o; o = IntPtr.Zero; if (x != IntPtr.Zero) Send(x, "release"); }

    // ---------------------------------------------------------------- Foundation values (autoreleased: use inside a Pool)

    public static IntPtr Str(string s)
    {
        fixed (char* p = s) return M(Class("NSString"), S("stringWithCharacters:length:"), (IntPtr)p, s.Length);
    }

    public static string Text(IntPtr nsString) => nsString == IntPtr.Zero ? null : Marshal.PtrToStringUTF8(Send(nsString, "UTF8String"));
    public static IntPtr FileUrl(string path) => Send(Class("NSURL"), "fileURLWithPath:", Str(Path.GetFullPath(path)));
    public static IntPtr Num(double v) => MD(Class("NSNumber"), S("numberWithDouble:"), v);
    public static IntPtr Num(long v) => Send(Class("NSNumber"), "numberWithLongLong:", (IntPtr)v);
    public static IntPtr Num(bool v) => Send(Class("NSNumber"), "numberWithBool:", v ? 1 : 0);

    /// <summary>Copies the bytes into an NSData.</summary>
    public static IntPtr Data(byte[] b)
    {
        fixed (byte* p = b) return Send(Class("NSData"), "dataWithBytes:length:", (IntPtr)p, b.Length);
    }

    /// <summary>The content of an NSData / CFData.</summary>
    public static byte[] Bytes(IntPtr data)
    {
        var b = new byte[(int)Send(data, "length")];
        if (b.Length > 0) Marshal.Copy(Send(data, "bytes"), b, 0, b.Length);
        return b;
    }

    public static IntPtr Dict(params (IntPtr key, IntPtr value)[] pairs)
    {
        var d = Send(Class("NSMutableDictionary"), "dictionary");
        foreach (var (k, v) in pairs) Send(d, "setObject:forKey:", v, k);
        return d;
    }

    /// <summary>"Reason (domain code)" of an NSError.</summary>
    public static string Error(IntPtr nsError) => nsError == IntPtr.Zero ? "unknown error"
        : $"{Text(Send(nsError, "localizedDescription"))} ({Text(Send(nsError, "domain"))} {Send(nsError, "code")})";

    // ---------------------------------------------------------------- blocks

    [StructLayout(LayoutKind.Sequential)] struct BlockDescriptor { public nuint Reserved, Size; public IntPtr Signature; }
    [StructLayout(LayoutKind.Sequential)] struct BlockLiteral { public IntPtr Isa; public int Flags, Reserved; public IntPtr Invoke; public BlockDescriptor* Descriptor; public long Id; }
    [DllImport(Sys)] static extern IntPtr _Block_copy(BlockLiteral* block);
    [DllImport(Sys)] static extern void _Block_release(IntPtr block);

    static readonly ConcurrentDictionary<long, Action<IntPtr, IntPtr>> handlers = new();
    static readonly ConcurrentDictionary<string, IntPtr> descriptors = new();
    static long lastId;

    /// <summary>
    /// Runs <paramref name="call"/> with a completion block that is called exactly once, on any thread, with up to two
    /// pointer-sized arguments (missing ones are undefined, a BOOL is in the lowest byte). signature: the block's type encoding.
    /// </summary>
    public static void WithBlock(string signature, Action<IntPtr, IntPtr> handler, Action<IntPtr> call)
    {
        const int HasSignature = 1 << 30;
        var desc = (BlockDescriptor*)descriptors.GetOrAdd(signature, s =>
        {
            var d = (BlockDescriptor*)Marshal.AllocHGlobal(sizeof(BlockDescriptor));   // lives as long as the app, like a compiled block's
            *d = new BlockDescriptor { Size = (nuint)sizeof(BlockLiteral), Signature = Marshal.StringToCoTaskMemUTF8(s) };
            return (IntPtr)d;
        });
        long id = Interlocked.Increment(ref lastId);
        handlers[id] = handler;
        var b = new BlockLiteral
        {
            Isa = NativeLibrary.GetExport(NativeLibrary.Load(Sys), "_NSConcreteStackBlock"), Flags = HasSignature,
            Invoke = (IntPtr)(delegate* unmanaged[Cdecl]<BlockLiteral*, IntPtr, IntPtr, void>)&Invoke, Descriptor = desc, Id = id,
        };
        var heap = _Block_copy(&b);
        try { call(heap); }
        catch { handlers.TryRemove(id, out _); throw; }
        finally { _Block_release(heap); }   // the callee keeps its own copy
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    static void Invoke(BlockLiteral* block, IntPtr a, IntPtr b)
    {
        // nothing may be thrown into native code
        try { if (handlers.TryRemove(block->Id, out var h)) h(a, b); } catch (Exception e) { Store.Log("block: " + e.Message); }
    }

    // ---------------------------------------------------------------- CoreFoundation

    [DllImport(CoreFoundation)] public static extern void CFRelease(IntPtr o);
    [DllImport(CoreFoundation)] public static extern IntPtr CFDataCreateMutable(IntPtr allocator, nint capacity);
}
