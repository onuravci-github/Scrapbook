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
    static CancellationTokenSource listening;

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
            listening = new CancellationTokenSource();
            var stop = listening.Token;
            _ = Task.Run(() => Serve(s, onWake, onQuit, stop));
        }
        catch (Exception e) { Store.Log("single instance: " + e.Message); }   // still the first copy, only deaf
        return true;
    }

    /// <summary>
    /// Asynchronous on purpose. On macOS closing a socket while a thread waits in Accept never returns, so the app could not end; and
    /// setting a time limit on a connection whose other side has already hung up is an error there, so the signal was lost.
    /// </summary>
    static async Task Serve(Socket s, Action onWake, Action onQuit, CancellationToken stop)
    {
        using var _ = s;
        var b = new byte[1];
        while (!stop.IsCancellationRequested)
        {
            try
            {
                using var c = await s.AcceptAsync(stop);
                using var limit = CancellationTokenSource.CreateLinkedTokenSource(stop);
                limit.CancelAfter(2000);
                if (await c.ReceiveAsync(b.AsMemory(), limit.Token) == 1) (b[0] == 'q' ? onQuit : onWake)?.Invoke();
            }
            catch (Exception e)
            {
                if (stop.IsCancellationRequested) return;
                Store.Log("single instance: " + e.Message);
                await Task.Delay(200, CancellationToken.None);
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
        listening?.Cancel(); listening = null;   // the listener closes its socket by itself
        if (held == null) return;
        try { File.Delete(SocketFile(id)); } catch { }
        held.Dispose(); held = null;
    }
}
