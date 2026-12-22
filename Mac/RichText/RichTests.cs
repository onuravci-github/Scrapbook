#if LOCAL_TESTS
using System.Globalization;
using System.Text;

namespace Scrapbook.Rich
{
    // inside the namespace: these win over the project's global usings, whose WPF names lead to other types
    using Avalonia;
    using Avalonia.Controls;
    using Avalonia.Headless;
    using Avalonia.Input;
    using Avalonia.Input.TextInput;
    using Avalonia.Media;
    using Avalonia.Threading;

    /// <summary>Tests of the notes' rich text.</summary>
    public static partial class RichTests
    {
        const string Start = "<Section xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" xml:space=\"preserve\">", Stop = "</Section>", Ink = "#FF3A3A3A";
        static Action<bool, string> check;

        /// <summary>Runs everything. Needs Avalonia set up (headless with Skia is enough) and its UI thread; pictures go to the folder.</summary>
        public static void Run(Action<bool, string> ok, string dir) { check = ok; Format(); Edits(); Random(); Editor(); Mouse(); Input(); Pictures(dir); }

        static void Same(string got, string want, string name) => check(got == want, got == want ? "rich text: " + name : $"rich text: {name}\n   got  [{got}]\n   want [{want}]");
        static void Yes(bool ok, string name) => check(ok, "rich text: " + name);

        static RichDoc Read(string xaml, double size = 15, string ink = Ink) { var d = RichDoc.Parse(xaml); d.Bind(size, Color.Parse(ink), true); return d; }
        static string Body(RichDoc d) { var x = d.ToXaml(); return x[(x.IndexOf('>') + 1)..^Stop.Length]; }

        // ---------- the format

        static void Format()
        {
            foreach (var f in FromWpf)
            {
                var d = Read(WpfHead + f.body); Same(Shape(d), f.shape, "reads WPF's " + f.name); Same(d.PlainText(), f.text, "text of " + f.name); Yes(d.IsPlain == f.plain, "plain or not: " + f.name);
                var x = d.ToXaml(); Same(Shape(Read(x)), f.shape, "written and read again: " + f.name); Yes(x == Read(x).ToXaml(), "writing is stable: " + f.name); Yes(x.Contains("Typography.StylisticSet20=\"False\""), "Section keeps its attributes: " + f.name);
            }
            Yes(RichDoc.FromPlain("a\nb").IsPlain && RichDoc.FromPlain("a\r\nb\n\n").PlainText() == "a\nb", "plain text in and out");
            foreach (var bad in new[] { "", "hello", "<Section><Paragraph>x</Paragraph></Section>", Start + "<Paragraph>x", Start + "<List><Paragraph>x</Paragraph></List>" + Stop, "<!DOCTYPE a [<!ENTITY x \"y\">]>" + Start + "<Paragraph>&x;</Paragraph>" + Stop, Start + string.Concat(Enumerable.Repeat("<Section>", 5000)) })
            { bool threw = false; try { RichDoc.Parse(bad); } catch (Exception e) when (e is System.Xml.XmlException or FormatException) { threw = true; } Yes(threw, "not a note: " + bad[..Math.Min(bad.Length, 30)]); }

            // what this code doesn't know stays, also after an edit
            const string odd = "<Paragraph Tag=\"p\" LineHeight=\"30\"><Run Typography.Variants=\"Subscript\" xml:lang=\"tr-tr\">bir</Run><Run> iki</Run></Paragraph><List Tag=\"l\" MarkerStyle=\"Box\"><ListItem Tag=\"i\"><Paragraph><Hyperlink NavigateUri=\"http://x.y/\"><Run>link</Run></Hyperlink></Paragraph></ListItem></List><Table CellSpacing=\"3\"><TableRowGroup><TableRow><TableCell><Paragraph>c1</Paragraph></TableCell><TableCell><Paragraph>c2</Paragraph></TableCell></TableRow></TableRowGroup></Table><Paragraph><Run>x</Run><InlineUIContainer><TextBlock Text=\"kept\" /></InlineUIContainer><Paragraph.Background><LinearGradientBrush><GradientStop Color=\"Red\" Offset=\"0\" /></LinearGradientBrush></Paragraph.Background></Paragraph>";
            var o = Read(Start + odd + Stop); Same(o.PlainText(), "bir iki\n■\tlink\nc1\tc2\nx ", "text of unknown elements"); o.Insert(7, "!", o.StyleAt(7)); o.Delete(0, 1); var body = Body(o);
            foreach (var part in new[] { "Tag=\"p\" LineHeight=\"30\"", "Typography.Variants=\"Subscript\" xml:lang=\"tr-tr\">ir<", "> iki!<", "<List Tag=\"l\" MarkerStyle=\"Box\"><ListItem Tag=\"i\">", "<Hyperlink NavigateUri=\"http://x.y/\"><Run>link</Run></Hyperlink>", "<Table CellSpacing=\"3\">", "<Paragraph>c2</Paragraph>", "<TextBlock Text=\"kept\" />", "<GradientStop Color=\"Red\"" }) Yes(body.Contains(part), "kept: " + part);
            Same(Body(Read("<Section xmlns=\"" + RichDoc.Ns + "\" xmlns:q=\"urn:q\"><Paragraph q:a=\"1\"> two  words\n <Bold>b</Bold> </Paragraph></Section>")), "<Paragraph q:a=\"1\"><Run>two words </Run><Span FontWeight=\"Bold\"><Run>b</Run></Span></Paragraph>", "white space collapses without xml:space, foreign attributes stay");

            // the size and ink on the Section only count when they differ from the card's
            var same = Read(WpfHead + "<Paragraph><Run FontWeight=\"Bold\">a</Run></Paragraph>" + Stop); Yes(same.Look(same.Paras[0], null).Size == 15, "saved size = the card's"); same.Bind(18, Color.Parse("#FF0000FF"), false);
            var now = same.Look(same.Paras[0], null); Yes(now.Size == 18 && now.Ink == Color.Parse("#FF0000FF") && same.ToXaml().Contains("FontSize=\"18\" Foreground=\"#FF0000FF\""), "the text follows the card, and so does what is written");
            var other = Read(WpfHead + "<Paragraph><Run FontWeight=\"Bold\">a</Run></Paragraph>" + Stop, 18, "#FF0000FF"); now = other.Look(other.Paras[0], null); Yes(now.Size == 15 && now.Ink == Color.Parse(Ink) && other.ToXaml().Contains("FontSize=\"15\""), "another size and ink than the card's stay, as in WPF");
            Yes(!Read(WpfHead + "<Paragraph><Run>a</Run></Paragraph>" + Stop, 18).IsPlain, "text with another size is not plain");
            foreach (var (t, v) in new[] { ("15", 15.0), ("12pt", 16), ("1in", 96), ("2.54cm", 96), ("Auto", double.NaN) }) Yes(RichDoc.Size(t).Equals(v), "length " + t);
        }

        // ---------- changes of the document

        static RichDoc Doc(string body) => Read(Start + body + Stop);
        static string P(string t) => "<Paragraph><Run>" + t + "</Run></Paragraph>";
        static string L(params string[] items) => "<List MarkerStyle=\"Disc\">" + string.Concat(items.Select(i => "<ListItem>" + i + "</ListItem>")) + "</List>";
        static int At(RichDoc d, string s) => d.Flat.IndexOf(s, StringComparison.Ordinal);

        static void Edits()
        {
            void Is(string from, Action<RichDoc> edit, string want, string name) { var d = Doc(from); edit(d); Same(Body(d), want, name); Same(Shape(Read(d.ToXaml())), Shape(d), name + ", read again"); }
            string abc = L(P("a"), P("b"), P("c")), nest = L(P("a") + L(P("b"), P("c")), P("d"));
            Is(abc, d => d.Backspace(2), L(P("a") + P("b"), P("c")), "Backspace at an item: only the marker goes"); Is(abc, d => { d.Backspace(2); d.Backspace(2); }, L(P("a")) + P("b") + L(P("c")), "twice: out of the list"); Is(abc, d => { for (int i = 0; i < 3; i++) d.Backspace(2); }, L(P("ab"), P("c")), "three times: joined");
            Is(abc, d => d.Backspace(0), P("a") + L(P("b"), P("c")), "Backspace at the first item"); Is(P("x") + abc, d => d.Delete(1, 2), P("xa") + L(P("b"), P("c")), "text joined with a list");
            Is(abc, d => d.Enter(d.Enter(3, new("")), new("")), L(P("a"), P("b")) + P("") + L(P("c")), "Enter in an empty item leaves the list"); Is(nest, d => d.Enter(d.Enter(At(d, "c") + 1, new("")), new("")), L(P("a") + L(P("b"), P("c")), P(""), P("d")), "nested: one level out");
            Is(nest, d => d.Insert(d.Enter(1, new("")), "n", new("")), L(P("a"), P("n") + L(P("b"), P("c")), P("d")), "Enter keeps the sub-list below the new item"); Is(nest, d => d.Delete(1, 2), L(P("ab") + L(P("c")), P("d")), "joining an item with its sub-item");
            Is(L(P("a"), P("b") + L(P("x"), P("y"))), d => d.Delete(1, 4), L(P("ax") + L(P("y"))), "a deleted item gives its sub-items away");
            Is(abc, d => d.Indent(2, 2, true), L(P("a") + L(P("b")), P("c")), "Tab"); Is(abc, d => d.Indent(0, 5, true), abc, "Tab with the first item: nothing"); Is(abc, d => d.Indent(2, 5, true), L(P("a") + L(P("b"), P("c"))), "Tab on two items"); Is(nest, d => d.Indent(2, 2, false), L(P("a"), P("b") + L(P("c")), P("d")), "Shift+Tab takes what follows below it"); Is(abc, d => d.Indent(2, 2, false), L(P("a")) + P("b") + L(P("c")), "Shift+Tab out of the list");
            Is(P("a") + P("b"), d => d.ToggleList(0, 3, "Disc"), L(P("a"), P("b")), "bullets on"); Is(abc, d => d.ToggleList(0, 5, "Disc"), P("a") + P("b") + P("c"), "bullets off"); Is(abc, d => d.ToggleList(2, 2, "Decimal"), abc.Replace("Disc", "Decimal"), "bullets to numbers"); Is(nest, d => d.ToggleList(0, 7, "Disc"), P("a") + P("b") + P("c") + P("d"), "nested bullets off"); Is(P("a") + L(P("b")) + P("c"), d => d.ToggleList(0, 5, "Disc"), abc, "mixed: one list");
            var numbers = Doc("<List MarkerStyle=\"UpperRoman\" StartIndex=\"4\">" + string.Concat(new[] { "a", "b", "c" }.Select(t => "<ListItem>" + P(t) + "</ListItem>")) + "</List>"); Same(numbers.PlainText(), "IV.\ta\nV.\tb\nVI.\tc", "numbers start where the list says");
            Same(string.Join(' ', new[] { ("LowerLatin", 1), ("LowerLatin", 26), ("UpperLatin", 27), ("LowerLatin", 703), ("LowerRoman", 1994), ("UpperRoman", 4000), ("Decimal", 12) }.Select(m => RichDoc.MarkerText(m.Item1, m.Item2))), "a. z. AA. aaa. mcmxciv. 4000 12.", "markers");
            Is("<Paragraph FontSize=\"24\"><Run>h</Run></Paragraph>" + P("x"), d => d.Delete(1, 2), "<Paragraph FontSize=\"24\"><Run>hx</Run></Paragraph>", "a heading stays one"); Is(P("") + "<Paragraph FontSize=\"24\"><Run>h</Run></Paragraph>", d => d.Delete(0, 1), "<Paragraph FontSize=\"24\"><Run>h</Run></Paragraph>", "an empty line before a heading");
            string table = "<Table><TableRowGroup><TableRow><TableCell><Paragraph>t</Paragraph></TableCell></TableRow></TableRowGroup></Table>"; Is(P("a") + table + P("b"), d => { d.Delete(3, 4); d.Delete(1, 2); d.Insert(3, "x", new("")); }, P("a") + table + P("x") + P("b"), "text is never joined with a table"); Is(P("a") + table + P("b"), d => d.Delete(0, 5), P(""), "but it can be deleted");
            Is(P("s") + L(P("a") + L(P("b"), P("c")), P("d")), d => d.Delete(1, 5), P("s") + L(P("c"), P("d")), "deleting into a nested list: the rest is one list");
            Is("<Paragraph><Span TextDecorations=\"Underline\" Tag=\"s\"><Run>abc</Run></Span></Paragraph>", d => d.Apply(1, 2, (_, r) => RichDoc.SetDecoration(r, "Underline", false)), "<Paragraph><Span TextDecorations=\"Underline\" Tag=\"s\"><Run>a</Run></Span><Span Tag=\"s\"><Run>b</Run></Span><Span TextDecorations=\"Underline\" Tag=\"s\"><Run>c</Run></Span></Paragraph>", "underline off inside an underlined span");
            Is("<Paragraph FontWeight=\"Bold\"><Run>abc</Run></Paragraph>", d => d.Apply(1, 2, (p, r) => d.Set(p, r, "FontWeight", "Normal")), "<Paragraph FontWeight=\"Bold\"><Run>a</Run><Run FontWeight=\"Normal\">b</Run><Run>c</Run></Paragraph>", "not bold inside a heading"); Is("<Paragraph><Run Foreground=\"Red\">a</Run></Paragraph>", d => d.Apply(0, 1, (p, r) => d.SetInk(p, r, null)), P("a"), "back to the note's ink");
            var half = Doc(P("a😀b")); half.Delete(2, 3); Same(Body(half), P("ab"), "half a character is not written");
            Yes(RichDoc.Previous("a👩‍👩‍👧", 9) == 1 && RichDoc.Next("e\u0301x", 0) == 2 && RichDoc.Next("🇹🇷x", 0) == 4, "characters as a reader sees them");
        }

        // many random edits: the document always stays well-formed and comes back the same
        static void Random()
        {
            string bad = null;
            for (int seed = 1; seed <= 150 && bad == null; seed++) { var trace = new List<string>(); try { bad = Broken(RandomDoc(seed, trace)); } catch (Exception e) { bad = e.ToString(); } if (bad != null) bad = $"seed {seed}: {bad} after {string.Join(" ", trace)}"; }
            Yes(bad == null, "random edits" + (bad == null ? "" : ": " + bad));
        }

        /// <summary>A document made by random edits (the WPF harness loads some too).</summary>
        public static RichDoc RandomDoc(int seed, List<string> trace = null, int edits = 40)
        {
            var r = new System.Random(seed); var d = seed % 7 == 0 ? Read(Start + "<Table><TableRowGroup><TableRow><TableCell><Paragraph>t</Paragraph></TableCell></TableRow></TableRowGroup></Table>" + L(P("a") + L(P("b") + L(P("c"), P("d")), P("e")), P("f") + "<BlockUIContainer />" + L(P("g"))) + P("h") + Stop) : seed % 3 == 0 ? Read(WpfHead + FromWpf[seed % FromWpf.Length].body) : RichDoc.FromPlain("bir\niki\nüç\ndört\nbeş"); d.Bind(15, Color.Parse(Ink), true);
            for (int n = 0; n < edits; n++)
            {
                var flat = d.Flat; int Edge(int i) => i < flat.Length && char.IsLowSurrogate(flat[i]) ? i + 1 : i; int a = Edge(r.Next(d.Length + 1)), b = Edge(Math.Min(d.Length, a + r.Next(8))); int op = r.Next(12); trace?.Add($"{op}:{a}-{b}");
                switch (op)
                {
                    case 0: d.Insert(a, "ab", d.StyleAt(a)); break;
                    case 1: d.Insert(a, "x\ny", d.StyleAt(a)); break;
                    case 2: d.Enter(a, d.StyleAt(a)); break;
                    case 3 or 4: d.Backspace(a); break;
                    case 5: d.Delete(a, b); break;
                    case 6 or 7: d.Indent(a, b, op == 6); break;
                    case 8: d.ToggleList(a, b, "Disc"); break;
                    case 9: d.ToggleList(a, b, "Decimal"); break;
                    case 10: d.Apply(a, b, (p, x) => d.Set(p, x, "FontWeight", r.Next(2) == 0 ? "Bold" : "Normal")); break;
                    default: d.Apply(a, b, (_, x) => RichDoc.SetDecoration(x, "Underline", true)); break;
                }
                if (Broken(d) is string why) throw new InvalidOperationException(why);
            }
            return d;
        }

        static string Broken(RichDoc d)
        {
            if (d.Paras.Count == 0) return "no paragraph"; var seen = new HashSet<RichNode>(); RichNode[] prev = [];
            foreach (var p in d.Paras)
            {
                int k = 0; while (k < prev.Length && k < p.Path.Length && prev[k] == p.Path[k]) k++; int heads = 0;
                for (int i = 0; i < p.Path.Length; i++) { if ((p.Path[i].Name == "List") != (i + 1 < p.Path.Length && p.Path[i + 1].Name == "ListItem")) return "a list without item"; if (i >= k) { if (!seen.Add(p.Path[i])) return "a container in two places"; if (p.Path[i].Name == "ListItem") heads++; } }
                if (heads > 1) return "an item without text of its own"; prev = p.Path;
            }
            return Shape(Read(d.ToXaml())) == Shape(d) ? null : "comes back different: " + d.ToXaml();
        }

        // ---------- the control

        static readonly bool Mac = OperatingSystem.IsMacOS();
        static readonly RawInputModifiers Cmd = Mac ? RawInputModifiers.Meta : RawInputModifiers.Control, Word = Mac ? RawInputModifiers.Alt : RawInputModifiers.Control, Shift = RawInputModifiers.Shift;

        sealed class Stage : IDisposable
        {
            public readonly RichEditor Ed = new() { FontSize = 15, Foreground = SolidColorBrush.Parse(Ink), SelectionBrush = SolidColorBrush.Parse("#E8823A") }; public readonly Window W;
            public Stage(string text = "", string rich = null, double width = 332) { W = new Window { Width = width, Height = 600, Content = new Border { Background = SolidColorBrush.Parse("#FFF3B0"), Padding = new Thickness(16, 14, 16, 16), VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top, Child = Ed } }; Ed.Load(rich, text); W.Show(); Ed.Focus(); Ed.SetCaretFromPoint(null); Jobs(); }
            public void Jobs() => Dispatcher.UIThread.RunJobs();
            public Stage Press(Key k, RawInputModifiers m = RawInputModifiers.None, int n = 1) { while (n-- > 0) W.KeyPress(k, m, PhysicalKey.None, null); Jobs(); return this; }
            public Stage Type(string s) { foreach (var c in s.EnumerateRunes()) if (c.Value == '\n') Press(Key.Enter); else W.KeyTextInput(c.ToString()); Jobs(); return this; }
            public Stage Sel(string s) { int i = Flat.IndexOf(s, StringComparison.Ordinal); Ed.SelectRange(i, i + s.Length); return this; }
            public string Flat { get { Ed.SelectAll(); var n = Client.SurroundingText; return n; } }
            public string Body { get { if (Ed.Rich is not string x) return null; return x[(x.IndexOf('>') + 1)..^Stop.Length]; } }
            public TextInputMethodClient Client { get { var e = new TextInputMethodClientRequestedEventArgs { RoutedEvent = InputElement.TextInputMethodClientRequestedEvent }; Ed.RaiseEvent(e); return e.Client; } }
            public Point Of(int pos) { var was = Ed.SelectedRange; Ed.SelectRange(pos, pos); var r = Ed.CaretRect; Ed.SelectRange(was.start, was.end); return VisualExtensions.TranslatePoint(Ed, r.Center, W).Value; }
            public void Dispose() => W.Close();
        }

        static void Editor()
        {
            using (var s = new Stage("bir iki üç"))
            {
                var e = s.Ed; int changes = 0, moves = 0; e.TextChanged += () => changes++; e.SelectionChanged += () => moves++;
                Yes(!e.Dirty && e.Rich == null && e.PlainText == "bir iki üç", "nothing changed after loading"); s.Type("!"); Yes(e.Dirty && changes == 1 && moves > 0 && e.PlainText == "bir iki üç!" && e.Rich == null, "typing, still plain");
                s.Press(Key.Z, Cmd); Yes(!e.Dirty && e.PlainText == "bir iki üç", "undone = unchanged"); s.Press(Key.Z, Cmd | Shift); Yes(e.Dirty && e.PlainText == "bir iki üç!", "redo");
                s.Sel("iki"); s.Press(Key.B, Cmd); Same(s.Body, "<Paragraph><Run>bir </Run><Run FontWeight=\"Bold\">iki</Run><Run> üç!</Run></Paragraph>", "bold by key"); s.Sel("iki"); e.Format("bold"); Yes(e.Rich == null, "bold off = plain again");
                s.Sel("iki"); e.Format("underline"); e.Format("strike"); Same(s.Body, "<Paragraph><Run>bir </Run><Run TextDecorations=\"Strikethrough, Underline\">iki</Run><Run> üç!</Run></Paragraph>", "underline and strikethrough"); e.Format("underline"); e.Format("strike");
                e.Format("color", "#C0392B"); e.Format("mark", "#80FFE27A"); Same(s.Body, "<Paragraph><Run>bir </Run><Run Foreground=\"#FFC0392B\" Background=\"#80FFE27A\">iki</Run><Run> üç!</Run></Paragraph>", "color and marker"); e.Format("color", null); e.Format("mark", null); Yes(e.Rich == null, "defaults again");
                e.Format("size", 20); Yes(e.SelectionFontSize == 20, "size"); e.Format("bigger"); Yes(e.SelectionFontSize == 22, "bigger"); e.Format("smaller"); e.Format("size", 500); Yes(e.SelectionFontSize == RichEditor.MaxFont, "size limit"); e.SelectAll(); Yes(double.IsNaN(e.SelectionFontSize), "mixed sizes"); e.Format("size", 15.0); Yes(e.Rich == null, "the note's own size is no formatting");
                e.SelectRange(2, 2); e.Format("italic"); Same(s.Body, "<Paragraph><Run FontStyle=\"Italic\">bir</Run><Run> iki üç!</Run></Paragraph>", "without selection: the word around the caret"); e.SelectRange(1, 1); e.Format("italic"); e.SetCaretFromPoint(null); s.Press(Key.I, Cmd); s.Type("x"); s.Press(Key.I, Cmd); s.Type("y"); Same(s.Body, "<Paragraph><Run>bir iki üç!</Run><Run FontStyle=\"Italic\">x</Run><Run>y</Run></Paragraph>", "for the next letters");
            }
            using (var s = new Stage("bir\niki")) { s.Ed.SelectRange(0, 7); s.Type("x"); Yes(s.Ed.PlainText == "x", "typing over a selection"); s.Press(Key.Z, Cmd); Yes(!s.Ed.Dirty && s.Ed.SelectedRange == (0, 7), "undo brings the selection back"); }
            using (var s = new Stage()) { s.Type("- elma\narmut\n\nson"); Same(s.Ed.PlainText, "•\telma\n•\tarmut\nson", "\"- \" makes bullets, two Enters end them"); }
            using (var s = new Stage()) { s.Type("1. a\nb"); s.Press(Key.Tab); s.Type("\nc"); s.Press(Key.Tab, Shift); Same(s.Ed.PlainText, "1.\ta\n1.\tb\n2.\tc", "numbers with Tab and Shift+Tab"); }
            using (var s = new Stage()) { s.Type("# Baş\n"); Same(s.Body, "<Paragraph FontWeight=\"Bold\" FontSize=\"24\"><Run>Baş</Run></Paragraph><Paragraph FontWeight=\"Bold\" FontSize=\"24\"><Run></Run></Paragraph>", "\"# \" makes a heading"); }
            using (var s = new Stage()) { s.Type("a - b # c"); Yes(s.Ed.Rich == null && s.Ed.PlainText == "a - b # c", "not in the middle of a line"); s.Press(Key.Tab); Yes(s.Ed.PlainText.EndsWith('\t'), "Tab outside a list"); s.Press(Key.Enter, Shift); s.Type("d"); Yes(s.Ed.PlainText == "a - b # c\t\nd" && s.Body.Contains("<LineBreak />"), "Shift+Enter"); }
            using (var s = new Stage("e\u0301👩‍👩‍👧🇹🇷")) { s.Press(Key.Back); Same(s.Ed.PlainText, "e\u0301👩‍👩‍👧", "Backspace: a flag"); s.Press(Key.Back); Same(s.Ed.PlainText, "e\u0301", "a family"); s.Press(Key.Home); s.Press(Key.Right); Yes(s.Ed.SelectedRange.start == 2, "→ over an accent"); s.Press(Key.Home); s.Press(Key.Delete); Yes(s.Ed.PlainText == "", "Delete"); }
            using (var s = new Stage("bir iki.  üç\ndört"))
            {
                var e = s.Ed; e.SelectRange(0, 0); s.Press(Key.Right, Word); int first = e.SelectedRange.start; s.Press(Key.Right, Word | Shift); Yes(first == (Mac ? 3 : 4) && e.SelectedRange.end == 7, $"word by word {first} {e.SelectedRange}");
                s.Press(Key.End); s.Press(Key.Left, Word); Yes(e.SelectedRange.start == 10, "word to the left"); s.Press(Key.Back, Word); Same(e.PlainText, "bir ikiüç\ndört", "deleting a word");
            }
            using (var s = new Stage("bir\niki\nüç"))
            {
                var e = s.Ed; e.SelectRange(5, 5); s.Press(Key.Up); Yes(e.SelectedRange.start is 0 or 1 or 2, "↑"); s.Press(Key.Down, n: 2); Yes(e.SelectedRange.start >= 8, "↓"); s.Press(Key.Down); Yes(e.SelectedRange.start == 10, "↓ in the last line: the end"); s.Press(Key.Home, Shift); Yes(e.SelectedRange == (8, 10), "Shift+Home"); s.Press(Key.Left); Yes(e.SelectedRange == (8, 8), "← drops the selection");
                if (Mac) { s.Press(Key.Up, Cmd); Yes(e.SelectedRange.start == 0, "⌘↑"); s.Press(Key.E, RawInputModifiers.Control); Yes(e.SelectedRange.start == 3, "⌃E"); s.Press(Key.A, RawInputModifiers.Control); Yes(e.SelectedRange.start == 0, "⌃A"); s.Press(Key.Right, Cmd); Yes(e.SelectedRange.start == 3, "⌘→"); } else { s.Press(Key.Home, Cmd); Yes(e.SelectedRange.start == 0, "Ctrl+Home"); s.Press(Key.End, Cmd); Yes(e.SelectedRange.start == 10, "Ctrl+End"); }
                bool bubbled = false; s.W.KeyDown += (_, a) => bubbled |= a.Key == Key.Escape && !a.Handled; s.Press(Key.Escape); Yes(bubbled, "Escape is left to the owner");
                e.IsReadOnly = true; s.Type("x"); s.Press(Key.Back); Yes(!e.Dirty && !e.Focusable && !e.IsHitTestVisible && s.Client == null, "read-only: no typing, no mouse, no input method");
            }
            using (var s = new Stage("- plain", "<broken")) { var e = s.Ed; Yes(e.LoadError != null && e.PlainText == "- plain" && e.Rich == "<broken" && !e.Dirty, "unreadable rich text: the plain text is shown, nothing is overwritten"); s.Type("!"); Yes(e.Dirty && e.Rich == null && e.PlainText == "- plain!", "until the user types"); }
            using (var s = new Stage("eski"))   // the headless platform has a clipboard of its own, not the computer's
            {
                var e = s.Ed; e.Load(WpfHead + FromWpf.First(f => f.name == "numbers").body, ""); e.SelectAll(); s.Press(Key.C, Cmd); e.Load(null, ""); s.Press(Key.V, Cmd); Same(e.PlainText, "Başlık\n1.\telma\n2.\tarmut\n3.\tkiraz\nson", "copy and paste: text with markers"); Yes(e.Rich == null, "pasted text is plain");
                s.Press(Key.A, Cmd); s.Press(Key.X, Cmd); Yes(e.PlainText == "", "cut"); s.Press(Key.V, Cmd); s.Press(Key.Z, Cmd); Yes(e.PlainText == "", "a paste is one step to undo"); e.InsertText("a\u0000b\uD800c\r\nd"); Same(e.PlainText, "abc\nd", "characters XML can't hold are dropped");
            }
        }

        static void Mouse()
        {
            using var s = new Stage("bir iki üç\ndört beş altı yedi sekiz dokuz on onbir oniki onüç ondört onbeş"); var e = s.Ed;
            void Click(int pos, int n = 1, RawInputModifiers m = RawInputModifiers.None) { var p = s.Of(pos); for (int i = 0; i < n; i++) { s.W.MouseDown(p, MouseButton.Left, m); s.W.MouseUp(p, MouseButton.Left, m); } s.Jobs(); }
            Click(5); Yes(e.SelectedRange == (5, 5), "click"); Click(9, 1, Shift); Yes(e.SelectedRange == (5, 9), "Shift+click"); Click(20); Click(5, 2); Yes(e.SelectedRange == (4, 7), "double-click: the word"); Click(20); Click(5, 3); Yes(e.SelectedRange == (0, 10), "triple-click: the paragraph " + e.SelectedRange);
            s.W.MouseDown(s.Of(1), MouseButton.Right); Yes(e.SelectedRange == (0, 10), "right button changes nothing"); s.W.MouseUp(s.Of(1), MouseButton.Right);
            var from = s.Of(16); var to = s.Of(2); s.W.MouseDown(from, MouseButton.Left); s.W.MouseMove(to); s.W.MouseUp(to, MouseButton.Left); s.Jobs(); Yes(e.SelectedRange == (2, 16), "drag upwards " + e.SelectedRange);
            var card = (Border)s.W.Content; card.RenderTransform = Avalonia.Media.Transformation.TransformOperations.Parse("rotate(12deg) scale(0.8)"); s.Jobs(); Click(20); Yes(e.SelectedRange == (20, 20), "a rotated and zoomed card"); card.RenderTransform = null; s.Jobs();
            e.SelectRange(20, 20); s.Press(Key.End); int end = e.SelectedRange.start; double y = e.CaretRect.Y; s.Press(Key.Home); Yes(end < 73 && end > 30 && y == e.CaretRect.Y && e.SelectedRange.start == 11, "End stays in a wrapped line");
            e.SetCaretFromPoint(new Point(-50, -50)); Yes(e.SelectedRange.start == 0, "a point outside"); e.SetCaretFromPoint(new Point(9999, 9999)); Yes(e.SelectedRange.start == s.Client.SurroundingText.Length, "a point below: the end"); double h = e.Bounds.Height; s.W.Width = 200; s.Jobs(); Yes(e.Bounds.Height > h, "narrower = higher"); e.Load(null, ""); s.Jobs(); Yes(e.Bounds.Height is > 10 and < 40, "an empty note is one line high");
        }

        static void Input()
        {
            using var s = new Stage("cafe x"); var e = s.Ed; e.SelectRange(4, 4); var c = s.Client; var at = c.CursorRectangle; Yes(at.Height > 5 && at.X > 5, "cursor rectangle");
            c.SetPreeditText("´", 1); s.Jobs(); Yes(!e.Dirty && c.CursorRectangle.X > at.X && e.PlainText == "cafe x", "composing isn't text yet"); s.Press(Key.Back); Yes(!e.Dirty, "keys belong to the input method meanwhile"); c.SetPreeditText(null); s.W.KeyTextInput("é"); Same(e.PlainText, "cafeé x", "composed");
            c.Selection = new TextSelection(3, 5); s.W.KeyTextInput("é"); Same(e.PlainText, "café x", "press and hold replaces the letter"); s.W.KeyTextInput("😀"); Same(e.PlainText, "café😀 x", "emoji picker"); Yes(c.SurroundingText == e.PlainText && c.Selection.Start == 6, "the input method sees the text");
            e.SelectRange(0, 4); c.SetPreeditText("n"); s.W.KeyTextInput("ne"); Same(e.PlainText, "ne😀 x", "composing over a selection"); s.W.KeyTextInput("a\nb"); s.W.KeyTextInput("\r"); Same(e.PlainText, "nea\nb😀 x", "dictated lines");
        }

        static void Pictures(string dir)
        {
            System.IO.Directory.CreateDirectory(dir);
            foreach (var f in FromWpf.Where(f => f.name is "wrap" or "markers" or "nestednum" or "special" or "colors" or "strikeunder" or "margins"))
            {
                using var s = new Stage("", WpfHead + f.body); if (f.name == "wrap") s.Ed.SelectRange(9, 60); s.Jobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); using var b = s.W.CaptureRenderedFrame(); Yes(b != null, "picture " + f.name);
#pragma warning disable CS0618
                b?.Save(Path.Combine(dir, "note-" + f.name + ".png"));
#pragma warning restore CS0618
            }
        }

        /// <summary>The document as it is seen, paragraph by paragraph and run by run; the WPF harness writes the same lines from the real FlowDocument.</summary>
        public static string Shape(RichDoc d)
        {
            var sb = new StringBuilder(); RichNode[] prev = [];
            static string T(Thickness t) => FormattableString.Invariant($"{t.Left},{t.Top},{t.Right},{t.Bottom}"); static string C(Color? c) => c is { } v ? $"#{v.A:X2}{v.R:X2}{v.G:X2}{v.B:X2}" : "-";
            foreach (var p in d.Paras)
            {
                int k = 0; while (k < prev.Length && k < p.Path.Length && prev[k] == p.Path[k]) k++; string Pad(int depth) => string.Concat(p.Path.Take(depth).Select(n => n.Name == "ListItem" ? "  " : n.Name == "Section" ? " " : ""));
                for (prev = p.Path; k < prev.Length; k++) sb.Append(Pad(k)).Append(prev[k].Name switch { "List" => $"L {prev[k]["MarkerStyle"] ?? "Disc"} {prev[k]["StartIndex"] ?? "1"} m={T(RichDoc.Sides(prev[k]["Margin"], new(0, 0, 0, 5)))} p={T(RichDoc.Sides(prev[k]["Padding"], new(22, 0, 0, 0)))}\n", "ListItem" => " *\n", _ => "S\n" });
                if (p.Ghost) continue;
                sb.Append(Pad(prev.Length)).Append(CultureInfo.InvariantCulture, $"P m={T(RichDoc.Sides(p.Node["Margin"], new(0, 0, 0, 5)))} a={p.Node["TextAlignment"] ?? "Left"} i={p.Node["TextIndent"] ?? "0"} fd=LeftToRight"); string last = null;
                foreach (var r in p.Runs)
                {
                    var l = d.Look(p, r); var deco = string.Join('+', new[] { l.Strike ? "Strikethrough" : null, l.Underline ? "Underline" : null }.OfType<string>());
                    foreach (var part in System.Text.RegularExpressions.Regex.Split(r.Text, "(\u2028)").Where(t => t.Length > 0))
                    {
                        var f = part == "\u2028" ? "br" : r.Raw != null ? r.Raw.Name.LocalName : FormattableString.Invariant($"{l.Size:0.###} {l.Weight} {l.Style} fg={C(l.Ink)} bg={C(l.Mark)} {deco}");
                        if (f != last) sb.Append(" | ").Append(f).Append(" »"); last = f; sb.Append(part == "\u2028" ? "⏎" : r.Raw != null ? "?" : part);
                    }
                }
                sb.Append('\n');
            }
            return sb.ToString();
        }
    }
}
#endif
