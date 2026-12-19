using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace Scrapbook.Core;

public static class Native
{
    [DllImport("kernel32.dll")] static extern bool SetProcessWorkingSetSize(IntPtr proc, IntPtr min, IntPtr max);

    /// <summary>When hidden to the tray: collect garbage and return unused pages to Windows (they come back when the window opens).</summary>
    public static void TrimMemory()
    {
        try
        {
            System.Runtime.GCSettings.LargeObjectHeapCompactionMode = System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
            SetProcessWorkingSetSize(System.Diagnostics.Process.GetCurrentProcess().Handle, (IntPtr)(-1), (IntPtr)(-1));
        }
        catch { }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct SHFILEOPSTRUCT
    {
        public IntPtr hwnd; public uint wFunc;
        [MarshalAs(UnmanagedType.LPWStr)] public string pFrom;
        [MarshalAs(UnmanagedType.LPWStr)] public string pTo;
        public ushort fFlags; public int fAnyOperationsAborted; public IntPtr hNameMappings;
        [MarshalAs(UnmanagedType.LPWStr)] public string lpszProgressTitle;
    }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHFileOperation(ref SHFILEOPSTRUCT op);

    /// <summary>Sends a file to the Recycle Bin.</summary>
    public static bool Recycle(string path)
    {
        var op = new SHFILEOPSTRUCT { wFunc = 3, pFrom = path + "\0\0", fFlags = 0x0040 | 0x0010 | 0x0004 | 0x0400 }; // ALLOWUNDO|NOCONFIRMATION|SILENT|NOERRORUI
        return SHFileOperation(ref op) == 0;
    }

    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int val, int size);
    public static void DarkTitle(Window w, bool dark)
    {
        try
        {
            var h = new WindowInteropHelper(w).EnsureHandle();
            int v = dark ? 1 : 0;
            DwmSetWindowAttribute(h, 20, ref v, 4);
        }
        catch { }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct SHFILEINFO { public IntPtr hIcon; public int iIcon; public uint attr; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string name; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string type; }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SHGetFileInfo(string path, uint attr, ref SHFILEINFO fi, uint size, uint flags);
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);

    /// <summary>Shell icon (large) for the file type. If the file does not exist, looks it up by extension.</summary>
    public static BitmapSource FileIcon(string pathOrExt)
    {
        try
        {
            var fi = new SHFILEINFO();
            bool exists = File.Exists(pathOrExt);
            uint flags = 0x100 | (exists ? 0u : 0x10u); // ICON | LARGEICON(0) | USEFILEATTRIBUTES
            SHGetFileInfo(exists ? pathOrExt : "x" + Path.GetExtension(pathOrExt), 0x80, ref fi, (uint)Marshal.SizeOf(fi), flags);
            if (fi.hIcon == IntPtr.Zero) return null;
            var b = Imaging.CreateBitmapSourceFromHIcon(fi.hIcon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            DestroyIcon(fi.hIcon);
            b.Freeze();
            return b;
        }
        catch { return null; }
    }

    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItemImageFactory { [PreserveSig] int GetImage(SIZE size, int flags, out IntPtr phbm); }
    [StructLayout(LayoutKind.Sequential)] struct SIZE { public int cx, cy; }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
    static extern void SHCreateItemFromParsingName(string path, IntPtr pbc, [MarshalAs(UnmanagedType.LPStruct)] Guid riid, [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory ppv);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr h);

    /// <summary>Shell thumbnail (video, pdf, etc.). Null if unavailable.</summary>
    public static BitmapSource Thumbnail(string path, int size)
    {
        path = Vault.PlainPath(path) ?? path;   // encrypted media: the shell reads a decrypted temp copy
        IntPtr hbm = IntPtr.Zero;
        try
        {
            if (!File.Exists(path)) return null;
            SHCreateItemFromParsingName(Path.GetFullPath(path), IntPtr.Zero, typeof(IShellItemImageFactory).GUID, out var f);
            // SIIGBF_THUMBNAILONLY = 0x8 | BIGGERSIZEOK = 0x1
            if (f.GetImage(new SIZE { cx = size, cy = size }, 0x8 | 0x1, out hbm) != 0 || hbm == IntPtr.Zero) return null;
            var b = Imaging.CreateBitmapSourceFromHBitmap(hbm, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            // the HBITMAP carries its alpha channel as Bgr32; transparency is not needed
            var conv = new FormatConvertedBitmap(b, PixelFormats.Bgr32, null, 0);
            var wb = new WriteableBitmap(conv);
            wb.Freeze();
            return wb;
        }
        catch { return null; }
        finally { if (hbm != IntPtr.Zero) DeleteObject(hbm); }
    }

    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleBitmap(IntPtr dc, int w, int h);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
    [DllImport("gdi32.dll")] static extern bool BitBlt(IntPtr d, int x, int y, int w, int h, IntPtr s, int sx, int sy, int rop);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);

    /// <summary>Captures a region of the screen (popups included). For tests.</summary>
    public static BitmapSource CaptureScreen(int x, int y, int w, int h)
    {
        var sdc = GetDC(IntPtr.Zero);
        var mdc = CreateCompatibleDC(sdc);
        var bmp = CreateCompatibleBitmap(sdc, w, h);
        var old = SelectObject(mdc, bmp);
        BitBlt(mdc, 0, 0, w, h, sdc, x, y, 0x00CC0020 | 0x40000000);
        SelectObject(mdc, old);
        var src = Imaging.CreateBitmapSourceFromHBitmap(bmp, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
        src.Freeze();
        DeleteObject(bmp); DeleteDC(mdc); ReleaseDC(IntPtr.Zero, sdc);
        return src;
    }

    public static void Open(string pathOrUrl)
    {
        if (File.Exists(pathOrUrl)) pathOrUrl = Vault.PlainPath(pathOrUrl) ?? pathOrUrl;
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(pathOrUrl) { UseShellExecute = true }); }
        catch (Exception e) { Store.Log("could not open: " + pathOrUrl + " " + e.Message); throw; }
    }

    public static void ShowInFolder(string path)
    {
        path = Vault.PlainPath(path) ?? path;
        try { System.Diagnostics.Process.Start("explorer.exe", $"/select,\"{path}\""); } catch { }
    }
}
