#if LOCAL_TESTS
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Point = Avalonia.Point;
using Rect = Avalonia.Rect;
using MouseButton = Avalonia.Input.MouseButton;
using ToolTip = Avalonia.Controls.ToolTip;

namespace Scrapbook;

/// <summary>
/// Self-tests of the Mac version (built only with -p:SelfTest=true, never into a release); they run on Windows (preview) and on a real Mac.
///   --selftest=folder      notebook format, encryption, backups, rich text, macOS calls: everything without a window
///   --shots=folder         opens every screen with a sample notebook, uses it with mouse and keys, and saves pictures (--lang=en|tr)
///   --only=writing         only the groups whose names start like this
/// CREAPS_DATA_DIR must point to a sandbox folder.
/// </summary>
static partial class MacTests
{
    static void Ok(bool ok, string what) => TestHost.Report(ok, what);

    public static bool TryRun(string[] args, out int code)
    {
        code = 0;
        string V(string k) => args.FirstOrDefault(a => a.StartsWith("--" + k + "="))?[(k.Length + 3)..];
        var (self, shots) = (V("selftest"), V("shots"));
        if (self == null && shots == null) return false;
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        if (!AppPaths.IsTest) { Console.WriteLine("set CREAPS_DATA_DIR to a sandbox folder first"); code = 2; return true; }
        var dir = Path.GetFullPath(self ?? shots);
        Directory.CreateDirectory(dir);
        TestMode.Active = true; Settings.ReadOnly = true;
        var groups = self != null ? SelfTests(dir) : [("pictures of every screen", () => Shots(dir, V("lang") ?? "en")), ("writing on the page", () => Writing(dir, V("lang") ?? "en")), ("long texts", () => LongTexts(dir))];
        if (V("only") is string only) groups = groups.Where(g => g.name.StartsWith(only)).ToArray();
        code = TestHost.Run(args, dir, groups.Select(g => g.name).ToArray(), self != null ? 90 : 300, from =>
        {
            MacApp.WithFont(AppBuilder.Configure<MacApp>().UseSkia().UseHarfBuzz().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })).SetupWithoutStarting();
            // without a screen Avalonia uses the keys of Windows; on a Mac its real back end has ⌘ (checked in PlatformTests)
            if (OperatingSystem.IsMacOS() && Application.Current.PlatformSettings.HotkeyConfiguration is var keys)
                foreach (var list in new[] { keys.Copy, keys.Cut, keys.Paste, keys.Undo, keys.Redo, keys.SelectAll })
                    list.AddRange(list.Where(g => g.KeyModifiers.HasFlag(KeyModifiers.Control)).Select(g => new KeyGesture(g.Key, g.KeyModifiers & ~KeyModifiers.Control | KeyModifiers.Meta)).ToList());
            Loc.Init("tr"); Theme.Apply(Theme.All[0]);
            TestHost.RunGroups(groups, from);
        });
        return true;
    }

    /// <summary>Runs the app's real message loop (timers included) for a while, or until the condition holds.</summary>
    static void Pump(double seconds, Func<bool> until = null)
    {
        var frame = new DispatcherFrame(); var end = DateTime.Now.AddSeconds(seconds);
        var t = new Avalonia.Threading.DispatcherTimer(TimeSpan.FromMilliseconds(15), Avalonia.Threading.DispatcherPriority.Normal, (_, _) => { AvaloniaHeadlessPlatform.ForceRenderTimerTick(); if (DateTime.Now > end || until?.Invoke() == true) frame.Continue = false; });
        t.Start(); Avalonia.Threading.Dispatcher.UIThread.PushFrame(frame); t.Stop();
    }

    // =============================================================== pictures
    static string S(string tr, string en) => Loc.Lang == "tr" ? tr : en;

    /// <summary>Notes every text and control outside the cards that is smaller than a Mac's interface should have (_Brand\MAC-UI.md).</summary>
    static void Measure(Avalonia.Controls.Window w, string picture, SortedSet<string> small)
    {
        foreach (var c in w.GetVisualDescendants().OfType<Control>().Where(c => c.IsEffectivelyVisible && c.Bounds.Width > 0 && c.FindAncestorOfType<CardView>() == null && c.TemplatedParent is not Avalonia.Controls.Primitives.ScrollBar and not Avalonia.Controls.Primitives.Track))
            if (c is Avalonia.Controls.TextBlock { Text.Length: > 0 } t && t.FontSize < (t.Text.Length <= 3 ? 11 : 12)) small.Add($"text {t.FontSize} \"{t.Text}\" ({picture})");
            else if (c is Avalonia.Controls.Button or CheckBox or Avalonia.Controls.Primitives.ToggleButton && Math.Min(c.Bounds.Width, c.Bounds.Height) < 27.9) small.Add($"{c.GetType().Name} {c.Bounds.Width:0} × {c.Bounds.Height:0} {ToolTip.GetTip(c) ?? c.GetVisualDescendants().OfType<Avalonia.Controls.TextBlock>().FirstOrDefault()?.Text} ({picture})");
    }

    /// <summary>A sample page with every kind of card.</summary>
    static Page Sample(Notebook nb, string dir)
    {
        var p = new Page { Title = S("Sonbahar gezisi", "Autumn trip"), Icon = "🍂" };
        nb.Sections.First(s => !s.Diary).Pages.Insert(0, p);
        Directory.CreateDirectory(dir);
        string Img(string bg, int w, int h) { var f = Path.Combine(dir, bg + ".png"); Backdrop.Get(bg).Preview(w, h, 30).Save(f, Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default); return f; }
        Item Add(Item i) { i.Z = p.Items.Count; p.Items.Add(i); return i; }
        Add(new Item { Kind = Kind.Frame, X = 20, Y = 430, W = 920, H = 320, Color = "orange", Title = S("Plan ve notlar", "Plan & notes") });
        Add(new Item { Kind = Kind.Heading, X = 40, Y = 20, Text = S("SONBAHAR", "AUTUMN"), Style = "tape", Color = "kraft", FontSize = 40, Rot = -2 });
        double x = 40; int n = 0;
        var caps = S("göl kıyısı|bulutlar|kuzey ışıkları|yapraklar", "lakeside|clouds|northern lights|leaves").Split('|');
        foreach (var f in new[] { Img("sunset", 640, 420), Img("sky", 600, 400), Img("aurora", 420, 560), Img("autumn", 620, 420) })
        {
            var it = new Item { Kind = Kind.Image, Media = Store.ImportFile(f), Style = new[] { "polaroid", "polaroid", "stamp", "round" }[n], Color = "paper", Tape = n % 2 == 0, Text = caps[n] };
            var fs = ImageCard.FitSize(it, U.ImageSize(f), n == 2 ? 220 : 280);
            it.W = fs.Width; it.H = fs.Height; it.X = x; it.Y = 110 + n % 2 * 40; it.Rot = new[] { -4, 3, -2, 5 }[n];
            x += it.W - 30; Add(it); n++;
        }
        p.Items[3].Star = true; p.Items[3].Rating = 4;
        Add(new Item { Kind = Kind.Heading, X = 1290, Y = 40, Text = S("Kafe", "Café"), Style = "badge", Color = "orange", FontSize = 26, Rot = 10 });
        Add(new Item { Kind = Kind.Note, X = 60, Y = 530, W = 260, H = 150, Color = "yellow", Tags = { S("gezi", "trip") }, Text = S("Göl kenarındaki kafede sıcak elmalı turta.\nBir dahakine fotoğraf makinesini unutma!", "Warm apple pie at the lakeside café.\nDon't forget the camera next time!") });
        Add(new Item { Kind = Kind.Note, X = 350, Y = 540, W = 230, H = 140, Color = "pink", Text = S("Kitap önerisi: “Tutunamayanlar” 📚", "Book tip: “The Disconnected” 📚"), Rot = 2, Font = "hand", Remind = DateTime.Today.AddDays(1).AddHours(9) });
        Add(new Item { Kind = Kind.List, X = 620, Y = 520, W = 280, H = 80, Color = "paper", Title = S("Yapılacaklar", "To do"), Entries = new() { new() { T = S("Biletleri al", "Buy tickets"), D = true }, new() { T = S("Kamp sandalyesi", "Camping chair") }, new() { T = S("Çorbalık malzeme", "Soup ingredients") } } });
        var tone = Path.Combine(dir, "tone.wav"); AudioInfo.MakeTone(tone, 6, 330);
        var (dur, peaks) = AudioInfo.Analyze(tone);
        Add(new Item { Kind = Kind.Audio, X = 980, Y = 560, W = 300, H = 124, Color = "blue", Title = S("Sabah düşünceleri", "Morning thoughts"), Media = Store.ImportFile(tone), Duration = dur, Peaks = peaks, FileSize = new FileInfo(tone).Length });
        Add(new Item { Kind = Kind.Link, X = 1130, Y = 160, W = 300, H = 90, Color = "paper", Url = "https://example.org/autumn", Site = "example.org", Title = S("Sonbahar yaprakları neden kızarır?", "Why do autumn leaves turn red?"), Desc = S("Yapraklardaki renk değişimi üzerine kısa bir yazı.", "A short piece about the colors of leaves."), Thumb = p.Items[5].Media });
        Add(new Item { Kind = Kind.Heading, X = 860, Y = 470, Text = "plan", Style = "label", Color = "paper", FontSize = 28, Rot = -4 });
        Add(new Item { Kind = Kind.Heading, X = 60, Y = 460, Text = S("notlar", "notes"), Style = "marker", Color = "yellow", FontSize = 30 });
        Add(new Item { Kind = Kind.File, X = 1310, Y = 420, W = 260, H = 70, Color = "paper", FileName = "Rapor İstanbul.pdf", FileSize = 1_250_000, Media = Store.ImportBytes(new byte[] { 1, 2, 3 }, ".pdf") });
        Add(new Item { Kind = Kind.Video, X = 1310, Y = 540, W = 300, H = 170, Color = "dark", FileName = "video.mp4", Duration = 42, Media = Store.ImportBytes(new byte[] { 1, 2, 4 }, ".mp4") });
        var ink = new Item { Kind = Kind.Ink, Strokes = new() { new InkStroke { C = "#D9534F", Wd = 3, P = new double[] { 0, 30, 40, 0, 90, 20, 130, 5 } }, new InkStroke { C = "#2F6FD6", Wd = 3, Arrow = true, P = new double[] { 0, 60, 120, 90 } }, new InkStroke { C = "#F0C419", Wd = 15, Hl = true, P = new double[] { 0, 110, 60, 105, 140, 112 } } } };
        InkCard.Normalize(ink); ink.X = 1010; ink.Y = 440; Add(ink);
        int sx = 40;
        foreach (var id in Shapes.All) { var z = Shapes.DefaultSize(id); Add(new Item { Kind = Kind.Shape, Style = id, X = sx, Y = 800, W = z.Width * 0.6, H = Math.Max(12, z.Height * 0.6), Color = id is "heart" ? "#D23A3A" : "blue", Filled = id is "star" or "heart" ? true : null }); sx += 150; }
        sx = 40;
        foreach (var (st, em) in new (string, string)[] { ("cat", null), ("rainbow", null), ("wow", null), ("rocket", null), ("planet", null), ("emoji", "😀"), ("emoji", "❤️"), ("emoji", "☕") }) { Add(new Item { Kind = Kind.Sticker, Style = st, Text = em, X = sx, Y = 920, W = 110, H = 110, Rot = sx % 7 - 3 }); sx += 140; }
        return p;
    }

    static void Shots(string dir, string lang)
    {
        var cfg = new Settings { Max = false, W = 1500, H = 940, X = 40, Y = 30, Sound = false, Language = lang };
        MacApp.Prepare(cfg, lang, Path.Combine(AppPaths.Data, "Notebook"), null);
        BackdropView.TimeOverride = 37;
        var nb = Notebook.Default();
        var page = Sample(nb, Path.Combine(AppPaths.Temp, "seed"));
        nb.LastPage = page.Id;
        var w = new MainWindow(cfg); w.Show(); w.Open(nb);
        int n = 0;
        var small = new SortedSet<string>();
        void Shot(string name, Avalonia.Controls.Window of = null)
        {
            Pump(0.35); Measure(of ?? w, name, small);
            using var b = (of ?? w).CaptureRenderedFrame();
            Ok(b != null, "picture " + name);
            b?.Save(Path.Combine(dir, $"{++n:00}-{name}.png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
        }
        // popups and dialogs sit in the window's own layer here, so one picture shows everything
        var b = w.Board;
        Point Mid(Visual c) => c.TranslatePoint(new(c.Bounds.Width / 2, c.Bounds.Height / 2), w) ?? default;
        CardView Card(Kind k, int i = 0) => b.Cards.Where(c => c.It.Kind == k).OrderBy(c => c.It.X).ElementAt(i);
        void Move(Point p) { w.MouseMove(p); Pump(0.05); }
        void Click(Point p, MouseButton button = MouseButton.Left, RawInputModifiers mods = 0) { w.MouseMove(p, mods); w.MouseDown(p, button, mods); w.MouseUp(p, button, mods); Pump(0.15); }
        void Double(Point p) { Click(p); w.MouseDown(p, MouseButton.Left); w.MouseUp(p, MouseButton.Left); Pump(0.2); }
        void Drag(Point from, Point to, RawInputModifiers mods = 0) { w.MouseMove(from, mods); w.MouseDown(from, MouseButton.Left, mods); for (int i = 1; i <= 8; i++) { w.MouseMove(from + (to - from) * (i / 8.0), mods | RawInputModifiers.LeftMouseButton); Pump(0.03); } w.MouseUp(to, MouseButton.Left, mods); Pump(0.15); }
        var cmd = OperatingSystem.IsMacOS() ? RawInputModifiers.Meta : RawInputModifiers.Control;
        void Press(Key k, RawInputModifiers mods = 0) { w.KeyPress(k, mods, PhysicalKey.None, null); w.KeyRelease(k, mods, PhysicalKey.None, null); Pump(0.1); }
        void Type(string t) { w.KeyTextInput(t); Pump(0.1); }
        Point Row0(string text) => Mid(w.GetVisualDescendants().OfType<Avalonia.Controls.TextBlock>().First(t => t.IsEffectivelyVisible && t.Text == text));
        Control Tip(string key) => w.GetVisualDescendants().OfType<Control>().FirstOrDefault(c => c.IsEffectivelyVisible && Equals(ToolTip.GetTip(c), Loc.T(key)));
        void Tap(string key) { var c = Tip(key); Ok(c != null, "button " + key); if (c != null) Click(Mid(c)); }
        void Esc() { Press(Key.Escape); Pump(0.1); }

        Pump(1); Shot("board");

        // ---- cards: select, move with snapping, resize, rotate, undo
        var list = Card(Kind.List);
        Click(Mid(list)); Ok(b.Sel.Count == 1 && b.Sel[0] == list, "a click selects a card"); Shot("selected");
        double x0 = list.It.X;
        Drag(Mid(list), Mid(list) + new Avalonia.Vector(60, 40)); Ok(list.It.X > x0 + 50, "dragging moves the card"); Shot("moved");
        Press(Key.Z, cmd); Ok(Math.Abs(b.ViewOf(list.It.Id).It.X - x0) < 0.1, "undo moves it back");
        Press(Key.Z, cmd | RawInputModifiers.Shift); Ok(b.ViewOf(list.It.Id).It.X > x0 + 50, "redo"); Press(Key.Z, cmd);
        var shape = Card(Kind.Shape); Click(b.TranslatePoint(b.ToScreen(new Point(shape.It.X + 2, shape.It.Y + 30)), w) ?? default); Ok(b.Sel.FirstOrDefault() is ShapeCard, "an outline shape is picked by its line"); Shot("shape-bar");
        var corner = b.TranslatePoint(b.ToScreen(b.Sel[0].Corners()[2]), w) ?? default; double w0 = b.Sel[0].It.W;
        Drag(corner, corner + new Avalonia.Vector(50, 30)); Ok(b.Sel[0].It.W > w0 + 30, "the corner handle resizes"); Press(Key.Z, cmd);
        w.MouseMove(new Point(800, 90)); Esc();
        Drag(new Point(380, 620), new Point(1190, 800)); Ok(b.Sel.Count >= 3, "a frame drawn on the page selects cards: " + b.Sel.Count); Shot("multi");

        // ---- lists, headings, areas, captions: typing
        Esc(); list = Card(Kind.List); Click(Mid(list)); Press(Key.Enter); Ok(b.Editing == list, "Enter edits the list");
        Press(Key.Enter); Type(S("Termos", "Thermos")); Press(Key.Enter); Type(S("Şemsiye", "Umbrella")); Shot("list-edit");
        Esc(); Ok(list.It.Entries.Count == 5 && list.It.Entries[^1].T == S("Şemsiye", "Umbrella"), "two list items added: " + string.Join(", ", list.It.Entries.Select(e => e.T)));
        var tick = list.GetVisualDescendants().OfType<CheckBox>().ElementAt(1); Click(Mid(tick)); Ok(list.It.Entries[1].D, "a tick is set with one click");
        Click(new Point(1250, 640)); Esc(); Double(new Point(1180, 690)); Ok(b.Editing is NoteCard, "a double click on the paper starts a note");
        Type(S("Yeni not: ışık, ğüşöç İĞ 😀 #deneme", "New note: hello 😀 #test")); Shot("note-edit"); Esc();
        Ok(page.Items[^1].Text?.Contains('#') == true && page.Items[^1].Tags.Count == 1, "the note is kept, its #tag too: " + page.Items[^1].Text);
        Press(Key.Delete); Ok(nb.Trash.Count == 1, "Delete moves the card to the trash"); Shot("toast");
        Press(Key.Z, cmd); Ok(nb.Trash.Count == 0, "undo brings it back"); Press(Key.Z, cmd); Press(Key.Z, cmd);

        // ---- the menus at the top of the screen send the same keys
        var menus = Avalonia.Controls.NativeMenu.GetMenu(w).Items.OfType<Avalonia.Controls.NativeMenuItem>().ToList();
        var items = menus.SelectMany(m => m.Menu.Items.OfType<Avalonia.Controls.NativeMenuItem>()).ToList();
        Ok(menus.Count == 5 && items.All(i => !i.Header.Contains('.')) && items.Where(i => i.Gesture != null).GroupBy(i => i.Gesture.ToString()).All(g => g.Count() == 1), "menus: " + string.Join(" | ", menus.Select(m => m.Header + " " + m.Menu.Items.Count)));
        void Menu(Key k, RawInputModifiers more = 0) { w.PressFromMenu(k, (KeyModifiers)(int)(cmd | more)); Pump(0.2); }
        Click(Mid(Card(Kind.List))); int cards = page.Items.Count;
        Menu(Key.D); Ok(page.Items.Count == cards + 1, "menu: ⌘D duplicates once"); Press(Key.D, cmd); Ok(page.Items.Count >= cards + 1, "the same key right after the menu"); while (page.Items.Count > cards) Press(Key.Z, cmd);
        Menu(Key.F); Type("abc"); Menu(Key.A); Type("x"); Ok(w.GetVisualDescendants().OfType<Avalonia.Controls.TextBox>().Any(t => t.IsFocused && t.Text == "x"), "menu: ⌘F, and ⌘A in the search field  [" + (Keyboard.FocusedElement as Avalonia.Controls.TextBox)?.Text + "]"); Press(Key.Escape); Esc();
        // copy, cut, paste, undo and select all in every kind of text field, through the menu (the clipboard here is one of the test's own)
        void Edits(string name, Func<string> text)
        {
            int before = page.Items.Count; var bad = new List<string>();
            void Step(string what, string want) { if (text() != want) bad.Add($"{what}: \"{text()}\" instead of \"{want}\""); }
            Menu(Key.A); Type("ışık 1"); Step("⌘A and typing", "ışık 1");
            Menu(Key.A); Menu(Key.C); Press(Key.End); Menu(Key.V); Step("⌘C ⌘V", "ışık 1ışık 1");
            Menu(Key.Z); Step("⌘Z", "ışık 1"); Menu(Key.Z, RawInputModifiers.Shift); Step("⇧⌘Z", "ışık 1ışık 1");
            Menu(Key.A); Menu(Key.X); Step("⌘X", ""); Menu(Key.V); Step("⌘V", "ışık 1ışık 1");
            if (page.Items.Count != before) bad.Add("cards changed");
            Ok(bad.Count == 0, $"edit keys in {name} {string.Join("; ", bad)}");
        }
        string Field() => (Keyboard.FocusedElement as Avalonia.Controls.TextBox)?.Text ?? "(no field)";
        Menu(Key.F); Edits("the search field", Field); Press(Key.Escape); Esc();
        w.TitleField.Focus(); var title = w.TitleField.Text; Edits("the page title", Field); Press(Key.Escape); Ok(page.Title == title, "Esc leaves the page title as it was");
        list = Card(Kind.List); var kept = System.Text.Json.JsonSerializer.Serialize(list.It.Entries); Click(Mid(list)); Press(Key.Enter); Edits("a list", Field); Esc(); Press(Key.Z, cmd); Esc();
        Ok(System.Text.Json.JsonSerializer.Serialize(Card(Kind.List).It.Entries) == kept, "undo brings the list back");
        var some = Card(Kind.Note); var words = some.It.Text; b.BeginEdit(some); Pump(0.2); Edits("a note", () => ((NoteCard)some).Editor.PlainText); Esc(); Press(Key.Z, cmd); Ok(Card(Kind.Note).It.Text == words, "undo brings the note back"); Esc();
        Click(Mid(Card(Kind.List))); Tap("bar.addTag"); Edits("the tag field of a popup", Field); (Keyboard.FocusedElement as Avalonia.Controls.TextBox)?.Clear(); Click(new Point(800, 90)); Esc(); Esc();
        Press(Key.OemComma, cmd); Ok(w.GetVisualDescendants().OfType<Avalonia.Controls.TextBlock>().Any(t => t.IsEffectivelyVisible && t.Text == Loc.T("settings.title")), "⌘comma opens the settings"); Shot("settings-key"); Press(Key.Escape); Ok(!w.GetVisualDescendants().OfType<Avalonia.Controls.TextBlock>().Any(t => t.IsEffectivelyVisible && t.Text == Loc.T("settings.title")), "Esc closes them");
        Press(Key.M, cmd); Ok(w.WindowState == Avalonia.Controls.WindowState.Minimized, "⌘M minimizes"); w.ShowFromTray(); Pump(0.3);

        // ---- drawing
        Press(Key.P); Shot("pen"); int before = page.Items.Count;
        Drag(new Point(1180, 690), new Point(1230, 660)); Ok(page.Items.Count == before + 1 && page.Items[^1].Kind == Kind.Ink, "the pen draws"); Press(Key.P); Press(Key.Z, cmd);

        // ---- pickers and popups
        Tap("dock.shape"); Shot("shapes"); Esc(); Click(new Point(800, 90));
        Tap("dock.sticker"); Shot("stickers-emoji"); Click(new Point(800, 90)); BoardView.TestStickerTab(false); Tap("dock.sticker"); Shot("stickers-creaps"); Click(new Point(800, 90)); Esc();
        Move(Mid(Tip("dock.note"))); Pump(0.3); Shot("ghost"); Move(new Point(800, 90));
        Click(Mid(Card(Kind.List))); Tap("bar.color"); Shot("colors"); Click(new Point(800, 90)); Esc();
        Click(Mid(Card(Kind.List))); Tap("bar.setReminder"); Shot("reminder"); Click(new Point(800, 90)); Esc();
        Click(Mid(Card(Kind.List))); Tap("bar.addTag"); Shot("tags"); Click(new Point(800, 90)); Esc();
        Click(Mid(Card(Kind.List)), MouseButton.Right); Shot("menu-card"); Esc();
        Click(new Point(1200, 690), MouseButton.Right); Shot("menu-page"); Esc();
        Tap("top.look"); Shot("look"); Click(new Point(330, 90)); Esc();
        Tap("settings.title"); Shot("settings"); Click(new Point(900, 90)); Esc();
        w.ShowHelpPublic(); Shot("help"); Click(new Point(330, 90)); Esc();
        Click(Mid(Card(Kind.Image))); w.ShowImage(Card(Kind.Image).It); Pump(0.5); Shot("photo"); Esc();

        // ---- sidebar
        w.SetSearch(S("sonbahar", "autumn")); Shot("search"); w.SetSearch(""); w.SetSideView("star"); Shot("starred"); w.SetSideView("remind"); Shot("reminders"); w.SetSideView(null);

        // a page dragged above another one, a section renamed from its menu
        Pump(0.3); var sec = nb.Sections[1]; Point Row(string title) => Mid(w.GetVisualDescendants().OfType<Avalonia.Controls.TextBlock>().First(t => t.IsEffectivelyVisible && t.Text == title && t.TranslatePoint(default, w)?.X < 270));
        var last = sec.Pages[^1]; var from = Row(last.Title); var to = Row(sec.Pages[1].Title) - new Avalonia.Vector(0, 9);
        w.MouseMove(from); w.MouseDown(from, MouseButton.Left);
        bool dropped = false;   // the drag runs its own message loop: every step comes from a timer of its own
        for (int i = 1; i <= 8; i++) { double k = i / 8.0; Avalonia.Threading.DispatcherTimer.RunOnce(() => w.MouseMove(from + (to - from) * k, RawInputModifiers.LeftMouseButton), TimeSpan.FromMilliseconds(60 * i)); }
        Avalonia.Threading.DispatcherTimer.RunOnce(() => Shot("drag-page"), TimeSpan.FromMilliseconds(600));
        Avalonia.Threading.DispatcherTimer.RunOnce(() => { w.MouseUp(to, MouseButton.Left); dropped = true; }, TimeSpan.FromMilliseconds(1300));
        Pump(3, () => dropped); Pump(0.2); Ok(sec.Pages[1] == last, "a page is moved by dragging: " + string.Join(", ", sec.Pages.Select(x => x.Title)));
        Click(Row(sec.Name), MouseButton.Right); Shot("menu-section"); Click(Row0(Loc.T("menu.rename"))); Type("Ev"); Press(Key.Enter); Ok(sec.Name == "Ev", "section renamed: " + sec.Name);

        // ---- other pages: diary, themes, backgrounds
        w.OpenDay(DateTime.Today); w.Cur.Mood = "great"; b.ApplyDiaryStamp(); w.RebuildSide(); w.UpdateTop(); Pump(0.3); Tap("top.calendar"); Shot("diary-calendar"); Click(new Point(900, 700)); Esc();
        w.Navigate(page);
        foreach (var t in Theme.All) { Theme.Apply(t); Pump(0.2); Shot("theme-" + t.Id); }
        Theme.Apply(Theme.Find("night"));
        foreach (var bd in new[] { "sky", "aurora", "sea", "autumn", "cork" }) { w.Cur.Bg = bd; b.ApplyStyle(); Shot("page-" + bd); }
        w.Cur.Bg = null; b.ApplyStyle();
        var png = Path.Combine(dir, "export.png"); b.ExportPng(png, 1); var size = U.ImageSize(png); Ok(size.Width > 1200, $"page saved as a picture: {size.Width}×{size.Height}");
        using (var pic = SkiaSharp.SKBitmap.Decode(png))
        {
            var area = b.ContentBounds(); area.Inflate(40, 40);
            SkiaSharp.SKColor At(CardView c, double fx = 0.5, double fy = 0.5) => pic.GetPixel((int)(c.It.X - area.X + c.Sz.Width * fx), (int)(c.It.Y - area.Y + c.Sz.Height * fy));
            var heart = At(b.Cards.First(c => c.It.Style == "heart"), 0.5, 0.9); var video = At(Card(Kind.Video), 0.95, 0.5);
            Ok(heart.Red > 200 && heart.Green < 70 && video.Red < 20, $"…with the cards at its edges ({heart}, {video})");
        }
        b.ExportPng(Path.Combine(dir, "export2x.png"), 2); Ok(U.ImageSize(Path.Combine(dir, "export2x.png")).Width == size.Width * 2, "…and at double size");

        // a 13" MacBook without menu bar, title bar and Dock, and the smallest window
        foreach (var (name, tw, th) in new[] { ("macbook", 1440.0, 762.0), ("smallest", w.MinWidth, w.MinHeight) })
        {
            (w.Width, w.Height) = (tw, th); Pump(0.3); Press(Key.P); Shot("window-" + name);
            var cut = b.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.ToggleButton>().Concat<Control>(b.GetVisualDescendants().OfType<Avalonia.Controls.Button>()).Where(c => c.IsEffectivelyVisible && c.FindAncestorOfType<CardView>() == null)
                .Where(c => c.TranslatePoint(default, b) is { } p && (p.X < 0 || p.Y < 0 || p.X + c.Bounds.Width > b.Bounds.Width || p.Y + c.Bounds.Height > b.Bounds.Height)).Select(c => ToolTip.GetTip(c)).ToList();
            Ok(cut.Count == 0, $"every tool can be reached in a window of {tw} × {th} {string.Join(", ", cut)}"); Press(Key.P); Pump(0.1);
        }
        (w.Width, w.Height) = (1500, 940); Pump(0.3);

        // the link panel (a real web page is part of --platformtest)
        w.Preview(page.Items.First(i => i.Kind == Kind.Link)); Shot("preview"); w.ClosePreviewPublic(); Ok(!w.PreviewAlive, "closing the preview frees the web view");

        // a crowded page: how long one picture takes while the page is moved (drawn by the processor here, by the graphics chip in real life)
        var full = new Page { Title = "400" };
        for (int i = 0; i < 400; i++) full.Items.Add(new Item { Kind = i % 3 == 0 ? Kind.List : Kind.Note, Z = i, X = i % 25 * 260, Y = i / 25 * 200, W = 240, H = 150, Text = "Not " + i, Title = "Liste " + i, Entries = i % 3 == 0 ? new() { new() { T = "bir" }, new() { T = "iki", D = true } } : null });
        sec.Pages.Add(full); w.Navigate(full); Pump(0.5); var sw = System.Diagnostics.Stopwatch.StartNew(); int frames = 0;
        for (; frames < 10; frames++) { b.SetView(0.4, -frames * 12, -frames * 8); Avalonia.Threading.Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); w.CaptureRenderedFrame()?.Dispose(); }
        double ms = sw.ElapsedMilliseconds / (double)frames; Ok(ms < 1500, $"400 cards: {ms:0} ms for one picture"); Shot("crowded");
        w.Navigate(page); sec.Pages.Remove(full);

        // ---- windows
        // a dialog runs its own message loop until it closes: look at it from inside that loop
        void Dialog(string name, Action open)
        {
            bool seen = false;
            var look = new Avalonia.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
            look.Tick += (_, _) => { look.Stop(); if (System.Windows.Window.Shown.LastOrDefault(x => x != w) is { } d) { seen = true; Shot(name, d); d.Close(); } };
            look.Start(); open(); Pump(2, () => !look.IsEnabled && System.Windows.Window.Shown.Count == 1); Ok(seen, "window " + name);
        }
        MainWindow.TestDriveConnected = true; MainWindow.TestDriveEmail = "deniz@example.com"; w.UpdateDrivePill(); Shot("drive-pill"); MainWindow.TestDriveConnected = null; w.UpdateDrivePill();
        Dialog("security", w.OpenSecurity);
        Dialog("lock", () => new LockWindow().ShowDialog());
        TestMode.Active = false;
        Dialog("question", () => w.Confirm(Loc.T("confirm.deletePageTitle").Replace("{0}", page.Title), Loc.F("confirm.deletePageBody", 3), "mac.do.delete"));
        Dialog("question-final", () => w.Confirm(Loc.T("confirm.emptyTrashTitle"), Loc.F("confirm.emptyTrashBody", 3), "mac.do.emptyTrash", final: true));
        // Return: yes to what can be undone, nothing where it can't
        bool? Return(bool final)
        {
            bool? answer = null; bool open = false;
            var press = new Avalonia.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) }; int turn = 0;
            press.Tick += (_, _) =>
            {
                if (System.Windows.Window.Shown.LastOrDefault(x => x != w) is not { } d) { press.Stop(); return; }
                if (turn++ == 0) { open = true; d.KeyPress(Key.Enter, 0, PhysicalKey.Enter, null); } else { press.Stop(); d.Close(); }
            };
            press.Start(); answer = w.Confirm("?", "?", "mac.do.delete", final); press.Stop(); return open ? answer : null;
        }
        Ok(Return(false) == true && Return(true) == false, "Return answers a question, but never deletes for good");
        Dialog("about", w.ShowAbout);
        Dialog("password", () => Dlg.NewPassword(w, Loc.T("sec.onTitle"), Loc.T("sec.onText"), false));
        TestMode.Active = true;
        Dialog("alarm", () => AlarmToast.Show(Loc.T("day.today") + " 14:30", S("Biletleri al", "Buy tickets"), S("Kişisel › Sonbahar gezisi", "Personal › Autumn trip"), true, false));
        Dialog("update", () => UpdateToast.Show("Scrapbook", "0.0.7", "- **First Mac version**\n- Faster start"));
        Ok(small.Count == 0, "sizes: no text under 12 (short numbers and weekdays 11), nothing to press under 28 × 28" + string.Concat(small.Select(x => "\n     | " + x)));
        var faint = Theme.All.SelectMany(t => new[] { ("Sub", "Top"), ("Sub", "Pop"), ("Sub", "Field"), ("Sub", "Hover"), ("CoverSub", "Cover"), ("CoverSub", "Cover2"), ("CoverSub", "SideSel"), ("CoverInk", "Cover2"), ("CoverInk", "SideSel"), ("Ink", "Pop") }.Where(p => MacLook.Contrast(t.C[p.Item1], t.C[p.Item2]) < 4.45).Select(p => $"{t.Id} {p.Item1} on {p.Item2} {MacLook.Contrast(t.C[p.Item1], t.C[p.Item2]):0.0}")).ToList();
        Ok(faint.Count == 0, "contrast of the texts in every theme " + string.Join(", ", faint));
        w.SaveNow(true);
        Ok(File.Exists(Store.DataFile) && Store.Load().AllItems().Count() == w.Book.AllItems().Count(), "saved and read again");
    }
}
#endif
