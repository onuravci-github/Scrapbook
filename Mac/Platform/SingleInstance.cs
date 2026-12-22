using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace Scrapbook.Core;

/// <summary>
/// One running copy per user (macOS has no named events): the first copy holds a lock file, which the system frees even after a
/// crash, and listens on a local socket for "come to front" and "quit" from later copies.
/// </summary>
public static class SingleInstance
{
    static FileStream held;
    static Socket server;

    // in the app's own folder: macOS empties the temp folder of files unused for three days, and the app can run for weeks
    static string LockFile(string id) => Path.Combine(AppPaths.Data, id + ".lock");

    internal static string SocketFile(string id)
    {
        var p = Path.Combine(AppPaths.Data, id + ".sock");
        // a socket's path may have at most 103 bytes on macOS: long folders get a short name in the user's temp folder
        if (Encoding.UTF8.GetByteCount(p) <= 100) return p;
        return Path.Combine(Path.GetTempPath(), "sb-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(p)))[..12] + ".sock");
    }

    /// <summary>
    /// True for the first copy. onWake / onQuit are then called when a later copy signals, on a background thread
    /// (use Dispatcher.UIThread.Post in them). A later copy gets false and should call <see cref="Signal"/> and end.
    /// </summary>
    public static bool TryBecomeFirst(string id, Action onWake, Action onQuit)
    {
        Directory.CreateDirectory(AppPaths.Data);
        try { held = new FileStream(LockFile(id), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
        catch (IOException) { return false; }
        try
        {
            var path = SocketFile(id);
            File.Delete(path);   // left over from a crash: the lock is ours, so nobody listens there
            var s = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            s.Bind(new UnixDomainSocketEndPoint(path));
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            s.Listen(8);
            server = s;
            new Thread(() => Serve(s, onWake, onQuit)) { IsBackground = true, Name = "single instance" }.Start();
        }
        catch (Exception e) { Store.Log("single instance: " + e.Message); }   // still the first copy, only deaf
        return true;
    }

    static void Serve(Socket s, Action onWake, Action onQuit)
    {
        var b = new byte[1];
        while (server == s)
        {
            try
            {
                using var c = s.Accept();
                c.ReceiveTimeout = 2000;
                if (c.Receive(b) == 1) (b[0] == 'q' ? onQuit : onWake)?.Invoke();
            }
            catch (Exception e)
            {
                if (server != s) return;
                Store.Log("single instance: " + e.Message);
                Thread.Sleep(200);
            }
        }
    }

    /// <summary>Asks the running copy to come to the front, or to quit. Does nothing when none is running.</summary>
    public static void Signal(string id, bool quit)
    {
        var path = SocketFile(id);
        for (int i = 0; i < 10; i++)
        {
            try
            {
                using var c = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
                c.Connect(new UnixDomainSocketEndPoint(path));
                c.Send(quit ? "q"u8 : "w"u8);
                c.Shutdown(SocketShutdown.Send);
                return;
            }
            catch (SocketException) { if (quit && !Running(id)) return; Thread.Sleep(200); }   // it may still be starting
        }
    }

    static bool Running(string id)
    {
        if (!File.Exists(LockFile(id))) return false;
        try { using var f = new FileStream(LockFile(id), FileMode.Open, FileAccess.ReadWrite, FileShare.None); return false; }
        catch (IOException) { return true; }
    }

    /// <summary>Gives the place free (before a restart; ending the process does the same).</summary>
    public static void Release(string id)
    {
        var s = server; server = null;
        s?.Dispose();
        if (held == null) return;
        try { File.Delete(SocketFile(id)); } catch { }
        held.Dispose(); held = null;
    }
}
