using System.Windows.Controls.Primitives;

namespace Scrapbook.Board;

public sealed partial class BoardView
{
    /// <summary>Reminder setup: quick options, day + time, repeat.</summary>
    void RemindPopup(FrameworkElement at, CardView v)
    {
        var now = DateTime.Now;
        DateTime day = (v.It.Remind ?? now.AddHours(1)).Date;
        string time = (v.It.Remind ?? RoundUp(now.AddHours(1))).ToString("HH:mm");
        string repeat = v.It.Remind != null && !v.It.RemindDone ? v.It.Repeat : null;
        Popup pop = null;
        var sp = new StackPanel { Width = 330 };
        var h = U.T(Loc.T("remind.title"), 15, "Ink", FontWeights.SemiBold); h.Margin = new Thickness(2, 0, 0, 10);
        sp.Children.Add(h);

        void Set(DateTime when) { Apply(v, when, repeat); pop.IsOpen = false; }
        var quick = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) };
        void Q(string text, DateTime when)
        {
            var b = U.TextBtn(text, null, () => Set(when));
            b.Padding = new Thickness(10, 5, 10, 6); b.Margin = new Thickness(0, 0, 6, 6);
            quick.Children.Add(b);
        }
        Q(Loc.T("remind.in10min"), now.AddMinutes(10));
        Q(Loc.T("remind.in1hour"), now.AddHours(1));
        Q(now.Hour < 19 ? Loc.T("remind.tonight") : Loc.T("remind.tomorrowEvening"), (now.Hour < 19 ? now.Date : now.Date.AddDays(1)).AddHours(20));
        Q(Loc.T("remind.tomorrowMorning"), now.Date.AddDays(1).AddHours(9));
        int toSat = ((int)DayOfWeek.Saturday - (int)now.DayOfWeek + 7) % 7; if (toSat == 0) toSat = 7;
        Q(Loc.T("remind.weekend"), now.Date.AddDays(toSat).AddHours(10));
        sp.Children.Add(quick);

        // day picker + time
        var dayText = U.T("", 13.5, "Ink", FontWeights.SemiBold);
        dayText.Width = 170; dayText.TextAlignment = TextAlignment.Center;
        void ShowDay() => dayText.Text = Loc.F("remind.dayLabel", day == now.Date ? Loc.T("day.today") : day == now.Date.AddDays(1) ? Loc.T("day.tomorrow") : Notebook.DayName(day), Loc.F("date.dayMonth", day.Day, Notebook.MonthName(day.Month)));
        ShowDay();
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(U.IconBtn("chevleft", Loc.T("top.prevDay"), () => { if (day > now.Date) { day = day.AddDays(-1); ShowDay(); } }, 15));
        row.Children.Add(dayText);
        row.Children.Add(U.IconBtn("chevright", Loc.T("top.nextDay"), () => { day = day.AddDays(1); ShowDay(); }, 15));
        var tb = new TextBox { Style = U.S("Field"), Text = time, Width = 70, FontSize = 14, TextAlignment = TextAlignment.Center, Margin = new Thickness(8, 0, 0, 0), ToolTip = Loc.T("remind.timeTip") };
        tb.PreviewMouseWheel += (s, e) =>
        {
            e.Handled = true;
            if (!TimeSpan.TryParse(tb.Text, out var ts)) ts = TimeSpan.FromHours(9);
            ts = TimeSpan.FromMinutes(Math.Round((ts.TotalMinutes + (e.Delta > 0 ? 15 : -15)) / 15) * 15);
            if (ts.TotalMinutes < 0) ts += TimeSpan.FromDays(1);
            if (ts.TotalDays >= 1) ts -= TimeSpan.FromDays(1);
            tb.Text = $"{ts.Hours:00}:{ts.Minutes:00}";
        };
        row.Children.Add(tb);
        sp.Children.Add(row);

        // repeat
        var rep = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
        var toggles = new List<ToggleButton>();
        foreach (var (id, name) in Reminders.Repeats)
        {
            var t = new ToggleButton { Style = U.S("IconToggle"), Width = double.NaN, Height = 28, Content = new TextBlock { Text = id == "weekdays" ? Loc.T("remind.weekdaysShort") : name, Margin = new Thickness(10, 0, 10, 0), FontSize = U.Sz(12, 13) }, IsChecked = repeat == id, Margin = new Thickness(0, 0, 4, 4), Focusable = false };
            var rid = id;
            t.Click += (s, e) => { repeat = rid; foreach (var o in toggles) o.IsChecked = o == t; };
            toggles.Add(t);
            rep.Children.Add(t);
        }
        sp.Children.Add(rep);

        var err = U.T("", 12, null); err.Foreground = Pal.Br("#D9534F"); err.Margin = new Thickness(2, 6, 0, 0);
        sp.Children.Add(err);
        var btns = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
        var ok = U.TextBtn(Loc.T("remind.set"), "alarm", () =>
        {
            if (!TimeSpan.TryParse(tb.Text.Replace('.', ':'), out var ts) || ts.TotalHours >= 24) { err.Text = Loc.T("remind.badTime"); return; }
            var when = day + ts;
            if (when <= DateTime.Now && repeat == null) { err.Text = Loc.T("remind.past"); return; }
            Set(when);
        }, true);
        DockPanel.SetDock(ok, Dock.Right);
        btns.Children.Add(ok);
        if (v.It.Remind != null)
        {
            var del = U.TextBtn(Loc.T("remind.remove"), "trash", () => { v.It.Remind = null; v.It.Repeat = null; v.It.RemindDone = false; v.Sync(); Commit(); BuildBar(); pop.IsOpen = false; });
            del.HorizontalAlignment = HorizontalAlignment.Left;
            btns.Children.Add(del);
        }
        sp.Children.Add(btns);
        pop = U.Pop(at, sp);
        pop.IsOpen = true;
    }

    static DateTime RoundUp(DateTime t) => t.Date.AddMinutes(Math.Ceiling(t.TimeOfDay.TotalMinutes / 15) * 15);

    void Apply(CardView v, DateTime when, string repeat)
    {
        v.It.Remind = when; v.It.Repeat = repeat; v.It.RemindDone = false;
        v.It.Modified = DateTime.Now;
        v.Sync(); Commit(); BuildBar();
        Host?.Toast(Loc.F("remind.done", Reminders.When(when, DateTime.Now)) + (repeat != null ? " · " + Loc.Lower(Reminders.RepeatName(repeat)) : ""));
    }

    /// <summary>Test hook.</summary>
    public void SetReminder(CardView v, DateTime when, string repeat) => Apply(v, when, repeat);
}
