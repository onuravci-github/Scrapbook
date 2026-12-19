using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Scrapbook.Core;

/// <summary>
/// When to make an automatic backup and which old backups to keep. Pure functions (the clock is passed in) so they can be tested.
/// </summary>
public static class BackupPolicy
{
    public const string Off = "off", Regular = "regular";
    public static readonly int[] Intervals = { 10, 30, 60 };
    public enum Trigger { Start, Close, Timer }

    /// <summary>Fingerprint of the notebook content; a backup is only made when it differs from the last backup's.</summary>
    public static string Hash(string notebookJson) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(notebookJson)));

    /// <summary>
    /// Regular mode: on start, on close (or to the tray) and at every interval, but only when the notebook changed
    /// since the last successful backup. A failed try leaves the old fingerprint, so the next trigger tries again.
    /// </summary>
    public static bool Due(string mode, Trigger trigger, DateTime nowUtc, DateTime lastUtc, int intervalMinutes, string lastHash, string currentHash)
    {
        if (mode != Regular) return false;
        if (currentHash != null && currentHash == lastHash) return false;   // nothing changed
        if (trigger != Trigger.Timer) return true;
        return lastUtc == DateTime.MinValue || nowUtc - lastUtc >= TimeSpan.FromMinutes(Math.Max(1, intervalMinutes)) || lastUtc > nowUtc;
    }

    /// <summary>
    /// Retention: the newest 10, plus the newest backup of each day for the last 14 days, plus the newest of each
    /// week for the last 8 weeks. Returns the ones to delete.
    /// </summary>
    public static List<T> ToDelete<T>(IEnumerable<T> backups, Func<T, DateTime> timeLocal, DateTime nowLocal, int keepLast = 10, int days = 14, int weeks = 8)
    {
        var all = backups.OrderByDescending(timeLocal).ToList();
        var keep = new HashSet<T>(all.Take(keepLast));
        var today = nowLocal.Date;
        foreach (var g in all.Where(b => timeLocal(b).Date > today.AddDays(-days)).GroupBy(b => timeLocal(b).Date))
            keep.Add(g.First());
        foreach (var g in all.Where(b => timeLocal(b).Date > today.AddDays(-7 * weeks)).GroupBy(b => (ISOWeek.GetYear(timeLocal(b)), ISOWeek.GetWeekOfYear(timeLocal(b)))))
            keep.Add(g.First());
        return all.Where(b => !keep.Contains(b)).ToList();
    }

    /// <summary>"Last backup: today 14:32" / "yesterday 09:10" / "12 December 14:32".</summary>
    public static string LastText(DateTime lastUtc, DateTime nowLocal)
    {
        if (lastUtc == DateTime.MinValue) return Loc.T("backup.never");
        var t = lastUtc.ToLocalTime();
        var time = t.ToString("HH:mm", Loc.Culture);
        var when = t.Date == nowLocal.Date ? Loc.F("backup.lastToday", time)
                 : t.Date == nowLocal.Date.AddDays(-1) ? Loc.F("backup.lastYesterday", time)
                 : Loc.F("backup.last", Notebook.DateText(t) + " " + time);
        return when;
    }
}
