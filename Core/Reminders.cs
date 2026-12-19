namespace Scrapbook.Core;

/// <summary>Reminder time calculations (UI-independent, testable).</summary>
public static class Reminders
{
    public static (string id, string name)[] Repeats => new (string, string)[] { (null, Loc.T("repeat.none")), ("daily", Loc.T("repeat.daily")), ("weekdays", Loc.T("repeat.weekdays")), ("weekly", Loc.T("repeat.weekly")), ("monthly", Loc.T("repeat.monthly")) };

    public static string RepeatName(string id) => Repeats.FirstOrDefault(r => r.id == id).name ?? Loc.T("repeat.none");

    /// <summary>First occurrence of a repeating reminder after now.</summary>
    public static DateTime Next(DateTime at, string repeat, DateTime now)
    {
        if (repeat == null) return at;
        var t = at;
        int guard = 0;
        while (t <= now && guard++ < 5000)
        {
            t = repeat switch
            {
                "daily" => t.AddDays(1),
                "weekdays" => t.AddDays(t.DayOfWeek == DayOfWeek.Friday ? 3 : t.DayOfWeek == DayOfWeek.Saturday ? 2 : 1),
                "weekly" => t.AddDays(7),
                "monthly" => t.AddMonths(1),
                _ => t.AddDays(1)
            };
        }
        if (repeat == "weekdays") while (t.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) t = t.AddDays(1);
        return t;
    }

    /// <summary>Reminders that are due (items in the trash excluded).</summary>
    public static List<(Page page, Item item)> Due(Notebook nb, DateTime now) =>
        nb.AllItems().Where(x => x.item.Remind is DateTime r && !x.item.RemindDone && r <= now).ToList();

    /// <summary>After firing: advance to the next occurrence if repeating, otherwise mark as done.</summary>
    public static void Fired(Item it, DateTime now)
    {
        if (it.Remind is not DateTime r) return;
        if (it.Repeat != null) it.Remind = Next(r, it.Repeat, now);
        else it.RemindDone = true;
    }

    public static IEnumerable<(Page page, Item item)> Upcoming(Notebook nb) =>
        nb.AllItems().Where(x => x.item.Remind != null && !x.item.RemindDone).OrderBy(x => x.item.Remind);

    /// <summary>"Today 14:30", "Tomorrow 09:00", "Friday 20:00", "24 December 10:00" (localized).</summary>
    public static string When(DateTime t, DateTime now)
    {
        var d = (t.Date - now.Date).Days;
        string day = d == 0 ? Loc.T("day.today") : d == 1 ? Loc.T("day.tomorrow") : d == -1 ? Loc.T("day.yesterday") : d > 1 && d < 7 ? Notebook.DayName(t) : Loc.F("date.dayMonth", t.Day, Notebook.MonthName(t.Month)) + (t.Year != now.Year ? " " + t.Year : "");
        return day + " " + t.ToString("HH:mm");
    }
}
