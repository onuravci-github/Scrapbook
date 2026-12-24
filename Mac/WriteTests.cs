#if LOCAL_TESTS
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.VisualTree;
using Scrapbook.Rich;
using Point = Avalonia.Point;
using MouseButton = Avalonia.Input.MouseButton;

namespace Scrapbook;

/// <summary>Writing straight on the page, used with mouse and keys. The board (placing, moving, saving, undo) is the same code as on Windows.</summary>
static partial class MacTests
{
    static MainWindow Notebook1(string lang, out BoardView b, params Page[] pages)
    {
        var cfg = new Settings { Max = false, W = 1500, H = 940, X = 40, Y = 30, Sound = false, Language = lang };
        MacApp.Prepare(cfg, lang, Path.Combine(AppPaths.Data, "Notebook-" + Guid.NewGuid().ToString("N")[..6]), null);
        BackdropView.TimeOverride = 37;
        var nb = Notebook.Default();
        foreach (var p in pages) nb.Sections.First(s => !s.Diary).Pages.Insert(0, p);
        nb.LastPage = pages[0].Id;
        var w = new MainWindow(cfg); w.Show(); w.Open(nb); b = w.Board; Pump(0.5);
        return w;
    }

    static void Writing(string dir, string lang)
    {
        var page = new Page { Title = "Defter", Paper = "lines" }; var other = new Page { Title = "Öbür", Paper = "plain" };
        var w = Notebook1(lang, out var b, page, other); int n = 0;
        void Shot(string name, double scale = 1) { if (scale != 1) w.SetRenderScaling(scale); Pump(0.35); using var f = w.CaptureRenderedFrame(); f?.Save(Path.Combine(dir, $"w{++n:00}-{name}.png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default); if (scale != 1) { w.SetRenderScaling(1); Pump(0.2); } }
        Point Screen(double x, double y) => b.TranslatePoint(b.ToScreen(new System.Windows.Point(x, y)), w) ?? default;
        void Click(Point p) { w.MouseMove(p); w.MouseDown(p, MouseButton.Left); w.MouseUp(p, MouseButton.Left); Pump(0.12); }
        void Drag(Point from, Point to) { w.MouseMove(from); w.MouseDown(from, MouseButton.Left); for (int i = 1; i <= 8; i++) { w.MouseMove(from + (to - from) * (i / 8.0), RawInputModifiers.LeftMouseButton); Pump(0.03); } w.MouseUp(to, MouseButton.Left); Pump(0.15); }
        var cmd = OperatingSystem.IsMacOS() ? RawInputModifiers.Meta : RawInputModifiers.Control;
        void Press(Key k, RawInputModifiers m = 0) { w.KeyPress(k, m, PhysicalKey.None, null); w.KeyRelease(k, m, PhysicalKey.None, null); Pump(0.05); }
        void Type(string t) { foreach (var (l, i) in t.Split('\n').Select((l, i) => (l, i))) { if (i > 0) Press(Key.Enter); if (l.Length > 0) foreach (var part in l.Split(' ').SelectMany((s, k) => k > 0 ? new[] { " ", s } : [s]).Where(s => s.Length > 0)) w.KeyTextInput(part); } Pump(0.1); }
        NoteCard Now() => b.Editing as NoteCard;
        bool Rows(NoteCard c) => c.Editor.Lines().All(y => Math.Abs(y / PageText.Row - Math.Round(y / PageText.Row)) < 0.01) && c.It.Y % PageText.Row == 0;
        const double row = PageText.Row;

        // ---- starting: the key, the button, the click that chooses the place
        Press(Key.W); Ok(Now() is { Plain: true, Fresh: true } a && a.Editor.IsFocused && a.It.Y % row == 0 && a.It.X == 0, "W: the caret stands on a line of the page"); Shot("caret");
        Press(Key.Escape); Ok(page.Items.Count == 0 && !b.CanUndo && b.Editing == null, "Esc without a letter leaves nothing behind");
        var btn = w.GetVisualDescendants().OfType<Control>().First(c => c.IsEffectivelyVisible && Equals(Avalonia.Controls.ToolTip.GetTip(c), Loc.T("dock.write")));
        var mid = btn.TranslatePoint(new(btn.Bounds.Width / 2, btn.Bounds.Height / 2), w) ?? default; w.MouseMove(mid); Pump(0.3); Shot("button"); Click(mid);
        Ok(Now() is { Fresh: true }, "the button starts too"); Click(Screen(300, 5 * row + 12));
        Ok(Now() is { Fresh: true } c1 && c1.It.X == 295 && c1.It.Y == 5 * row && page.Items.Count == 1, $"a click moves the empty line there: {Now()?.It.X}, {Now()?.It.Y}");
        Click(Screen(12, 2 * row + 20)); Ok(Now() is { } c2 && c2.It.X == 0 && c2.It.Y == 2 * row, "near the start of the page it snaps to it");

        // ---- writing
        Type(S("# Göl kıyısında bir gün\nSabah erkenden yola çıktık. Hava serindi ama güneş vardı, göle varınca önce kahve içtik; ığüşöç İĞÜŞÖÇ yerli yerinde.\n\n- termos\nbattaniye\n\nSon satır", "# A day at the lake\nWe left early in the morning. It was cool but sunny, and when we reached the lake we had coffee first; ığüşöç İĞÜŞÖÇ are fine.\n\n- a thermos\na blanket\n\nLast line"));
        var v = Now(); Ok(v != null && !v.Fresh && Rows(v), "all lines on the lines of the page"); Shot("writing");
        Ok(v.Editor.PlainText.Split('\n').Length == 6 && v.Editor.PlainText.Contains("ığüşöç İĞÜŞÖÇ"), "lines and Turkish letters: " + v.Editor.PlainText.Replace("\n", " | "));
        Ok(v.It.Text == "" || v.It.Text.Length > 0 && b.Editing == v, "still writing"); Pump(1.6); Ok(v.It.Text == v.Editor.PlainText && b.Editing == v, "saved in a pause");
        Pump(1); Ok(Store.Load().AllItems().Any(x => x.item.IsText && x.item.Text == v.It.Text), "and in the file");
        var full = v.It.Text; Type(" yanlış"); b.Undo(); Ok(b.Editing == v && !v.Editor.PlainText.EndsWith("yanlış"), "undo takes back the last words, not the text"); b.Redo(); Ok(v.Editor.PlainText.EndsWith("yanlış"), "redo"); Press(Key.Z, cmd); Ok(v.Editor.PlainText.TrimEnd() == full, "the undo key: the text before that word");
        w.Clipboard.SetTextAsync("bir\r\niki").Wait(); Press(Key.Enter); Press(Key.V, cmd); Pump(0.2); Ok(v.Editor.PlainText.EndsWith("\nbir\niki"), "pasted lines"); 
        Press(Key.A, cmd); Shot("all"); Press(Key.End); Click(Screen(900, 10 * row)); Ok(b.Editing == null && page.Items.Count == 1, "a click beside it ends the writing");

        // ---- an item like the others: select, move on the lines, width
        v = (NoteCard)b.Cards.Single(); Click(Screen(40, v.It.Y + 1.5 * row)); Ok(b.Sel.SingleOrDefault() == v && b.Editing == null, "a click selects it"); Shot("selected"); Shot("selected-150", 1.5);
        double y0 = v.It.Y; Drag(Screen(40, y0 + 1.5 * row), Screen(90, y0 + 4.2 * row)); Ok(v.It.X > 40 && (v.It.Y - y0) / row == 3, $"dragged, and on the lines again: {v.It.X}, {v.It.Y}"); Press(Key.Z, cmd); v = (NoteCard)b.Cards.Single(); Ok(v.It.Y == y0, "undone");
        b.Select(new[] { (CardView)v }); double w0 = v.It.W, h0 = v.ActualHeight; var edge = Screen(v.It.X + v.It.W, v.It.Y + v.ActualHeight / 2); Drag(edge, edge - new Avalonia.Vector(360, 0));
        Ok(Math.Abs(v.It.W - (w0 - 360)) < 3 && v.ActualHeight > h0 && Rows(v), $"narrower: the lines wrap again ({w0:0} → {v.It.W:0}, height {h0:0} → {v.ActualHeight:0})"); Shot("narrow"); Press(Key.Z, cmd);
        v = (NoteCard)b.Cards.Single(); Click(Screen(700, v.It.Y + 1.5 * row)); Click(Screen(700, v.It.Y + 1.5 * row)); Ok(b.Editing == v && v.CaretBox.Y > v.It.Y + row - 1 && v.CaretBox.Y < v.It.Y + 2 * row, "a second click puts the caret into the line"); Press(Key.Escape);
        int before = page.Items.Count; b.Select(new[] { (CardView)v }); b.Duplicate(); b.EndEdit(); Ok(b.Sel.Single() is NoteCard { Plain: true } && page.Items.Count == before + 1, "duplicate"); Press(Key.Delete); Ok(w.Book.Trash[0].Item.IsText, "in the trash");

        // ---- beside other things, dark page, other papers, reload
        b.ClearSelection(); Press(Key.N); Type(S("Bir not", "A note")); Press(Key.Escape); Ok(b.Cards.OfType<NoteCard>().Count(c => !c.Plain) == 1, "notes are notes as before");
        b.ClearSelection(); Press(Key.W); Type(S("İkinci yazı boş satırlarda başlıyor.", "The second text starts on free lines.")); var second = Now(); Press(Key.Escape); Ok(b.Cards.Where(c => c != second).All(c => !c.Bounds().IntersectsWith(second.Bounds())), "a second text covers nothing"); b.ClearSelection(); Shot("page");
        v = b.Cards.OfType<NoteCard>().First(c => c.Plain && c.It.Rich != null); var ink = ((Avalonia.Media.ISolidColorBrush)v.Editor.Foreground).Color; page.Bg = "aurora"; b.ApplyStyle(); Ok(((Avalonia.Media.ISolidColorBrush)v.Editor.Foreground).Color != ink, "light letters on a dark page"); Shot("dark"); page.Bg = null; page.Paper = "grid"; b.ApplyStyle(); Shot("grid");
        w.Navigate(other); w.Navigate(page); Ok(b.Cards.OfType<NoteCard>().Where(c => c.Plain).All(Rows), "the same after coming back");

        // ---- what version 0.0.6 knows: kind and style
        var json = System.Text.Json.JsonSerializer.Serialize(second.It, Json.Opt); Ok(json.Contains("\"Kind\":\"Note\"") && json.Contains("\"Style\":\"text\""), "older versions read it as a note");
        // a text formatted on Windows carries ink and size of the whole: here they follow the page
        var made = new RichEditor { Row = row, FontSize = 18, Foreground = Avalonia.Media.Brushes.White }; made.Load("<Section xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" xml:space=\"preserve\" FontSize=\"15\" Foreground=\"#FF2B2B2B\"><Paragraph Margin=\"0,0,0,5\"><Run FontWeight=\"Bold\">bir</Run></Paragraph><Paragraph Margin=\"0,0,0,5\"><Run>iki</Run></Paragraph></Section>", "bir\niki"); made.SelectAll();
        Ok(made.SelectionFontSize == 18 && !made.Dirty, "saved ink and size of the whole don't count");
        w.SaveNow(true); w.Navigate(other); Ok(Store.Load().AllItems().Count(x => x.item.IsText) == 2, "saved and read again");
    }

    static void LongTexts(string dir)
    {
        var long1 = new Page { Title = "Uzun", Paper = "lines" }; var b0 = "Bugün uzun uzun yazdım; satırlar sayfanın çizgileri üzerinde alt alta diziliyor ve hiçbiri kartın içinde değil. ";
        long1.Items.Add(new Item { Kind = Kind.Note, Style = Item.TextStyle, FontSize = 18, Color = "paper", W = 760, H = 32, Text = string.Join("\n", Enumerable.Range(0, 300).Select(i => i + " " + b0)) });
        var one = new Page { Title = "Tek parça", Paper = "lines" }; one.Items.Add(new Item { Kind = Kind.Note, Style = Item.TextStyle, FontSize = 18, Color = "paper", W = 760, H = 32, Text = string.Concat(Enumerable.Repeat(b0, 60)) });
        var w = Notebook1("tr", out var b, long1, one);
        foreach (var p in new[] { long1, one })
        {
            w.Navigate(p); Pump(0.2); var sw = Stopwatch.StartNew(); b.Load(p); b.UpdateLayout(); long load = sw.ElapsedMilliseconds; var v = (NoteCard)b.Cards.Single(); b.BeginEdit(v); Pump(0.3);
            foreach (var end in new[] { true, false })
            {
                v.Editor.SetCaretFromPoint(end ? null : new Point(200, 500)); Pump(0.2); var t = new List<double>();
                for (int i = 0; i < 20; i++) { sw.Restart(); w.KeyTextInput("a"); b.UpdateLayout(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); w.CaptureRenderedFrame()?.Dispose(); t.Add(sw.Elapsed.TotalMilliseconds); }
                t.Sort(); Pump(0.15); var c = b.ToScreen(v.CaretBox.TopLeft); Ok(t[10] < 120 && c.Y > 0 && c.Y < b.ActualHeight, $"{p.Title}, {v.It.Text.Length / 1000}k letters: a key with a whole new picture {t[10]:0} ms (slowest {t[^1]:0}), opened in {load} ms, caret at {c.Y:0}");
            }
            double y = v.CaretBox.Y; w.KeyPress(Key.PageDown, 0, PhysicalKey.None, null); w.KeyRelease(Key.PageDown, 0, PhysicalKey.None, null); Pump(0.2); Ok(v.CaretBox.Y > y + 300, "Page Down");
            sw.Restart(); b.SaveDraft(); Ok(sw.ElapsedMilliseconds < 400, $"saved in {sw.ElapsedMilliseconds} ms while writing"); b.EndEdit();
        }
        w.Navigate(long1, long1.Items[0].Id, Txt.Terms("217 BUGÜN")); Pump(1); var found = (NoteCard)b.Cards.Single(); double at = b.ToScreen(new System.Windows.Point(0, found.It.Y + found.TopOf(Txt.Terms("217"))))
            .Y; Ok(at > 0 && at < b.ActualHeight && b.Z > 0.55, $"a search result is shown where the word stands ({at:0}, zoom {b.Z:0.00})");
        using var f = w.CaptureRenderedFrame(); f?.Save(Path.Combine(dir, "w-long.png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
    }
}
#endif
