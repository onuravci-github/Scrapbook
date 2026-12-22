#if LOCAL_TESTS
using System.Diagnostics;

namespace Scrapbook;

/// <summary>
/// Runs test groups in a second copy of the program and watches it: a group that hangs or crashes counts as failed, and a new copy goes
/// on with the next one. So one run always shows everything.
/// </summary>
static class TestHost
{
    const string Mark = "@group ", Finished = "@finished";

    // ---------- in the copy that tests

    public static void Report(bool ok, string what) => Console.WriteLine((ok ? "ok   " : "FAIL ") + what);

    public static void RunGroups((string name, Action run)[] groups, int from)
    {
        for (int i = from; i < groups.Length; i++)
        {
            Console.WriteLine(Mark + i);
            try { groups[i].run(); }
            catch (Exception e) { Report(false, groups[i].name + ": " + e); }
        }
        Console.WriteLine(Finished);
    }

    // ---------- in the copy that watches

    /// <summary>Exit code for the whole run: 0 when everything passed. <paramref name="test"/> does the testing from the given group on.</summary>
    public static int Run(string[] args, string dir, string[] names, int secondsPerGroup, Action<int> test)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        if (args.FirstOrDefault(a => a.StartsWith("--from=")) is string f) { test(int.Parse(f[7..])); return 0; }

        var lines = new List<string>(); int passed = 0, failed = 0;
        void Line(string l)
        {
            if (l.StartsWith("ok ")) passed++; else if (l.StartsWith("FAIL ")) failed++;
            lines.Add(l); Console.WriteLine(l);
        }
        for (int group = 0; group < names.Length;)
        {
            var psi = new ProcessStartInfo(Environment.ProcessPath) { UseShellExecute = false, RedirectStandardOutput = true, StandardOutputEncoding = System.Text.Encoding.UTF8 };
            foreach (var a in args) psi.ArgumentList.Add(a);
            psi.ArgumentList.Add("--from=" + group);
            using var p = Process.Start(psi);
            var since = Stopwatch.StartNew(); bool finished = false; object gate = new();
            // a killed copy may leave children that keep the output open: never wait for its end without a limit
            var read = Task.Run(() =>
            {
                while (p.StandardOutput.ReadLine() is string l)
                    lock (gate)
                    {
                        if (l.StartsWith(Mark)) { group = int.Parse(l[Mark.Length..]); since.Restart(); }
                        else if (l == Finished) finished = true;
                        else Line(l);
                    }
            });
            bool late = false;
            while (!p.WaitForExit(200))
                lock (gate)
                    if (since.Elapsed.TotalSeconds > (finished ? 20 : secondsPerGroup)) { late = true; p.Kill(true); break; }
            p.WaitForExit(5000); read.Wait(5000);
            lock (gate)
            {
                if (late) Line(finished ? "FAIL the test program did not end after the last test" : $"FAIL {names[group]}: not finished after {secondsPerGroup} seconds");
                else if (!finished) Line($"FAIL {names[group]}: the test program ended with code {p.ExitCode}");
                if (finished) break;
                group++;
            }
        }
        bool texts = !File.Exists(Store.LogFile) || !File.ReadAllText(Store.LogFile).Contains("missing string");
        Line((texts ? "ok   " : "FAIL ") + "no missing texts");
        Line($"{passed} passed, {failed} failed");
        File.WriteAllLines(Path.Combine(Directory.CreateDirectory(dir).FullName, "result.txt"), lines);
        return failed == 0 ? 0 : 1;
    }
}
#endif
