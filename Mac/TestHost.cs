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

    /// <summary>What every thread of a program is doing (macOS' own tool "sample"), the parts that say something.</summary>
    internal static List<string> Stacks(int pid, int most = 160)
    {
        var lines = new List<string>();
        if (!OperatingSystem.IsMacOS()) return lines;
        var file = Path.Combine(Path.GetTempPath(), "scrapbook-sample-" + pid + ".txt");
        try
        {
            Native.Tool("/usr/bin/sample", 25_000, pid.ToString(), "1", "-mayDie", "-file", file);
            // of every thread the name and the innermost calls: what it waits for (the full depth of .NET's calls says nothing)
            var thread = new List<string>();
            void Flush(int inner) { if (thread.Count > 0) { lines.Add(thread[0]); lines.AddRange(thread.Skip(Math.Max(1, thread.Count - inner))); thread.Clear(); } }
            bool first = true;
            foreach (var l in File.ReadLines(file).SkipWhile(l => !l.StartsWith("Call graph")).Skip(1).TakeWhile(l => !l.StartsWith("Total number")))
            {
                if (l.Contains(" Thread_")) { Flush(first ? 30 : 8); if (lines.Count > 0) first = false; }
                var t = l.TrimStart(' ', '+', '!', ':', '|'); thread.Add(t.Length > 170 ? t[..170] : t);
            }
            Flush(8);
            if (lines.Count > most) lines.RemoveRange(most, lines.Count - most);
            File.Delete(file);
        }
        catch (Exception e) { lines.Add("no stacks: " + e.Message); }
        return lines;
    }

    /// <summary>Exit code for the whole run: 0 when everything passed. <paramref name="test"/> does the testing from the given group on.</summary>
    public static int Run(string[] args, string dir, string[] names, int secondsPerGroup, Action<int> test)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        if (args.FirstOrDefault(a => a.StartsWith("--from=")) is string f) { test(int.Parse(f[7..])); return 0; }   // the usual way out, unlike the app's (Native.EndProcess)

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
                    if (since.Elapsed.TotalSeconds > (finished ? 10 : secondsPerGroup))
                    {
                        late = true;
                        foreach (var l in Stacks(p.Id)) Line("     | " + l);
                        p.Kill(true); break;
                    }
            p.WaitForExit(5000); read.Wait(5000);
            lock (gate)
            {
                // the app itself leaves through Native.EndProcess (tested in the group "ending"): here only the reason is of interest
                if (late) Line(finished ? "note the test program was still there 10 s after the last test; where it waits is shown above" : $"FAIL {names[group]}: not finished after {secondsPerGroup} seconds");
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
