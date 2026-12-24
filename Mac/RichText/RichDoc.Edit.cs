using System.Globalization;

namespace Scrapbook.Rich
{
    using Color = Avalonia.Media.Color;

    /// <summary>Editing. A position counts characters from the start of the note, one for each paragraph end. Every edit returns where the caret goes.</summary>
    public sealed partial class RichDoc
    {
        /// <summary>The last position.</summary>
        public int Length => Paras.Sum(p => p.Length + 1) - 1;

        public (int para, int at) Locate(int pos)
        {
            pos = Math.Clamp(pos, 0, Length); int i = 0;
            while (pos > Paras[i].Length) pos -= Paras[i++].Length + 1;
            return (i, pos);
        }

        /// <summary>Where a paragraph starts.</summary>
        public int StartOf(int para) { int n = 0; for (int i = 0; i < para; i++) n += Paras[i].Length + 1; return n; }

        /// <summary>All characters by position (\n between paragraphs).</summary>
        public string Flat => string.Join('\n', Paras.Select(p => p.Text));

        public RichPara[] Save() => Paras.ToArray();
        public void Restore(RichPara[] state) => Paras = state.ToList();

        // ---------- text

        /// <summary>The formatting new text gets at a position: that of the character before it, at the start of a paragraph the one after it.</summary>
        public RichRun StyleAt(int pos)
        {
            var (i, at) = Locate(pos); RichRun last = null; int n = 0;
            foreach (var r in Paras[i].Runs) { last = r; n += r.Text.Length; if (at <= n && (at > 0 || n > 0)) break; }
            if (last == null) return new RichRun("");
            // typing behind a link doesn't make the link longer
            int link = at == n ? Array.FindIndex(last.Path, p => p.Name == "Hyperlink") : -1;
            return new RichRun("", last.Raw == null ? last.Node : null, link >= 0 ? last.Path[..link] : last.Path);
        }

        /// <summary>Types text (\n = new paragraph) with a formatting.</summary>
        public int Insert(int pos, string text, RichRun style)
        {
            var lines = text.Split('\n');
            for (int l = 0; l < lines.Length; l++)
            {
                if (l > 0) pos = Split(pos, style);
                if (lines[l].Length == 0) continue;
                var (i, at) = Locate(pos); var p = Paras[i];
                if (p.Raw != null) { pos = Split(pos, style); if (at == 0) pos--; (i, at) = Locate(pos); p = Paras[i]; }   // next to a table: a paragraph of its own
                Paras[i] = p.With([.. p.Slice(0, at), style.With(lines[l]), .. p.Slice(at, p.Length)]); pos += lines[l].Length;
            }
            return pos;
        }

        /// <summary>Deletes from a to b. The first paragraph keeps its place; when nothing is left of it, the look of the last one stays.</summary>
        public int Delete(int a, int b)
        {
            if (a >= b) return a;
            var (i, ia) = Locate(a); var (j, ib) = Locate(b); var p = Paras[i]; var q = Paras[j];
            if (i == j && p.Raw != null) { Paras[i] = new RichPara(RichNode.PlainParagraph, p.Path, []); return a; }
            if (i == j) { Paras[i] = p.With([.. p.Slice(0, ia), .. p.Slice(ib, p.Length), p.Slice(ia, ib).First().With("")]); return a; }
            // a table can't be joined with text
            if (p.Raw != null && ia > 0) { if (q.Raw == null) Paras[j] = q.With(q.Slice(ib, q.Length)); Paras.RemoveRange(i + 1, j - i - 1); OneMarker(i + 1); return a; }
            if (q.Raw != null && ib == 0) { if (p.Raw == null) Paras[i] = p.With(p.Slice(0, ia)); Paras.RemoveRange(i + 1, j - i - 1); OneMarker(i + 1); return a; }
            var node = ia == 0 && ib < q.Length && q.Raw == null || p.Raw != null ? q.Node : p.Node;
            var left = p.Raw != null ? [] : p.Slice(0, ia); var right = q.Raw != null ? [] : q.Slice(ib, q.Length);
            // what hangs below a list item that disappears moves to the paragraph the text was joined with
            int shared = Common(p.Path, q.Path), n = j + 1;
            for (; n < Paras.Count; n++)
            {
                int k = q.Path.Length - 1; while (k >= shared && !(q.Path[k].Name == "ListItem" && Has(n, k, q.Path[k]))) k--;
                if (k < shared) break;
                Paras[n] = Paras[n].With([.. p.Path, .. Paras[n].Path[(k + 1)..]]);
            }
            Paras[i] = new RichPara(node, p.Path, [.. left, .. right, .. p.Runs.Take(1).Select(r => new RichRun("", r.Raw == null ? r.Node : null, r.Path))]);
            Paras.RemoveRange(i + 1, j - i); Tidy(i, n - (j - i));
            return a;
        }

        /// <summary>Enter: splits the paragraph (in a list: a new item); in an empty list item it leaves the list instead.</summary>
        public int Enter(int pos, RichRun style)
        {
            var (i, _) = Locate(pos);
            if (Paras[i].Length > 0 || ItemAt(Paras[i].Path) < 0) return Split(pos, style);
            if (!IsHead(i)) OwnItem(i);
            Outdent(i, i); return pos;
        }

        /// <summary>Is the paragraph a heading ("# "), and the position at its end?</summary>
        public bool AtHeadingEnd(int pos) { var (i, at) = Locate(pos); return at == Paras[i].Length && Paras[i].Raw == null && Paras[i].Node.Has("FontSize"); }

        /// <summary>Enter at the end of a heading: the next line has the normal size again.</summary>
        public int EnterAfterHeading(int pos) { pos = Enter(pos, new RichRun("")); int i = Locate(pos).para; Paras[i] = Paras[i].With(Paras[i].Node.With("FontSize", null).With("FontWeight", null)).With([new RichRun("")]); return pos; }

        int Split(int pos, RichRun style)
        {
            var (i, at) = Locate(pos); var p = Paras[i]; RichPara first = p, second;
            if (p.Raw != null) { var e = new RichPara(RichNode.PlainParagraph, p.Path, [style.With("")]); (first, second) = at == 0 ? (e, p) : (p, e); }
            else { first = p.With([.. p.Slice(0, at), at == 0 ? StyleAt(pos).With("") : style.With("")]); second = p.With([.. p.Slice(at, p.Length), style.With("")]); }
            int k = ItemAt(p.Path);
            if (k >= 0 && IsHead(i))
            {
                var next = p.Path[k].Clone();
                for (int n = i + 1; n < Paras.Count && Has(n, k, p.Path[k]); n++) Paras[n] = Paras[n].With([.. p.Path[..k], next, .. Paras[n].Path[(k + 1)..]]);
                second = second.With([.. p.Path[..k], next, .. p.Path[(k + 1)..]]);
            }
            Paras[i] = first; Paras.Insert(i + 1, second);
            return pos + 1;
        }

        /// <summary>Backspace without a selection: a character; at the start of a list item its marker, at the start of an indented paragraph the indent, else the paragraph end before it.</summary>
        public int Backspace(int pos)
        {
            var (i, at) = Locate(pos); var p = Paras[i];
            if (at > 0) return Delete(pos - at + Previous(p.Text, at), pos);
            int k = ItemAt(p.Path);
            if (k >= 0 && IsHead(i))
            {
                int end = End(i, k); var item = p.Path[k];
                // the text stays inside the item before it, or leaves the list when it was the first one
                if (i > 0 && Has(i - 1, k - 1, p.Path[k - 1])) { var before = Paras[i - 1].Path[k]; for (int n = i; n <= end; n++) Paras[n] = Paras[n].With([.. p.Path[..k], before, .. Paras[n].Path[(k + 1)..]]); }
                else Unlist(i, end, item);
                Tidy(i, end + 1); return pos;
            }
            if (k >= 0) { OwnItem(i); Outdent(i, i); return pos; }
            if (Size(p.Node["TextIndent"]) > 0) { Paras[i] = p.With(p.Node.With("TextIndent", null)); return pos; }
            var m = Sides(p.Node["Margin"], default);
            if (m.Left > 0) { Paras[i] = p.With(p.Node.With("Margin", $"0,{Num(m.Top)},{Num(m.Right)},{Num(m.Bottom)}")); return pos; }
            return pos > 0 ? Delete(pos - 1, pos) : pos;
        }

        /// <summary>Start of the character (as a reader sees it: accents, emoji and flags are one) before an offset.</summary>
        public static int Previous(string s, int at) { int last = 0; foreach (int i in StringInfo.ParseCombiningCharacters(s)) if (i < at) last = i; else break; return last; }
        /// <summary>End of the character that starts at (or contains) an offset.</summary>
        public static int Next(string s, int at) { foreach (int i in StringInfo.ParseCombiningCharacters(s)) if (i > at) return i; return s.Length; }

        // ---------- lists

        static int ItemAt(RichNode[] path) => Array.FindLastIndex(path, n => n.Name == "ListItem");
        bool Has(int para, int depth, RichNode n) => Paras[para].Path.Length > depth && Paras[para].Path[depth] == n;
        /// <summary>Does the paragraph carry its item's marker (it is the first one in it)?</summary>
        bool IsHead(int i) { int k = ItemAt(Paras[i].Path); return k >= 0 && (i == 0 || !Has(i - 1, k, Paras[i].Path[k])); }
        /// <summary>The last paragraph that is still inside the container at this depth.</summary>
        int End(int i, int depth) { var c = Paras[i].Path[depth]; while (i + 1 < Paras.Count && Has(i + 1, depth, c)) i++; return i; }

        /// <summary>A following paragraph of an item becomes an item of its own.</summary>
        void OwnItem(int i) { int k = ItemAt(Paras[i].Path); var old = Paras[i].Path[k]; var own = old.Clone(); for (int n = i; n < Paras.Count && Has(n, k, old); n++) Paras[n] = Paras[n].With([.. Paras[n].Path[..k], own, .. Paras[n].Path[(k + 1)..]]); }

        /// <summary>The paragraphs that carried the outer markers are gone: only the innermost item stays.</summary>
        void OneMarker(int i) { foreach (var item in Paras[i].Path.Skip(Common(Paras[i - 1].Path, Paras[i].Path)).Where(n => n.Name == "ListItem").SkipLast(1).ToList()) Unlist(i, End(i, Array.IndexOf(Paras[i].Path, item)), item); Tidy(i, i + 1); }

        /// <summary>Takes an item and the list around it out of the paths.</summary>
        void Unlist(int from, int to, RichNode item) { for (int n = from; n <= to; n++) { var p = Paras[n].Path; int k = Array.IndexOf(p, item); if (k > 0) Paras[n] = Paras[n].With([.. p[..(k - 1)], .. p[(k + 1)..]]); } }

        /// <summary>The outermost list items that start in a range of paragraphs.</summary>
        List<RichNode> ItemsIn(int from, int to)
        {
            var l = new List<RichNode>();
            for (int i = from; i <= to; i++) if (IsHead(i) && !Paras[i].Path.Any(l.Contains)) l.Add(Paras[i].Path[ItemAt(Paras[i].Path)]);
            return l;
        }

        /// <summary>Is there a list item in the range (Tab then indents)?</summary>
        public bool InList(int a, int b) { int i = Locate(a).para, j = Locate(b).para; return Paras.Skip(i).Take(j - i + 1).Any(p => ItemAt(p.Path) >= 0); }

        /// <summary>Tab and Shift+Tab in a list: the items of the range move one level in or out.</summary>
        public void Indent(int a, int b, bool deeper)
        {
            int i = Locate(a).para, j = Locate(b).para;
            if (ItemAt(Paras[i].Path) >= 0 && !IsHead(i)) OwnItem(i);
            if (!deeper) { Outdent(i, j); return; }
            var items = ItemsIn(i, j); var fixedLists = new HashSet<RichNode>();
            foreach (var item in items)
            {
                int s = Paras.FindIndex(p => p.Path.Contains(item)), k = Array.IndexOf(Paras[s].Path, item), e = End(s, k); var list = Paras[s].Path[k - 1];
                if (s == 0 || !Has(s - 1, k - 1, list)) fixedLists.Add(list);   // the first item has nothing to go under; the ones selected with it stay beside it
                if (fixedLists.Contains(list)) continue;
                var before = Paras[s - 1].Path; var inner = before.Length > k + 1 && before[k + 1].Name == "List" ? before[k + 1] : list.With("StartIndex", null).Clone(); RichNode[] head = [.. before[..(k + 1)], inner];
                // its own sub-items stay where they are, unless more items follow in the selection
                bool stay = item == items[^1] && e > s && Paras[s].Path.Length == k + 1 && Paras[s + 1].Path.Length > k + 1 && Paras[s + 1].Path[k + 1].Name == "List" && End(s + 1, k + 1) == e;
                for (int n = s; n <= e; n++) Paras[n] = Paras[n].With(n > s && stay ? [.. head, .. Paras[n].Path[(k + 2)..]] : [.. head, .. Paras[n].Path[k..]]);
                Tidy(s, e + 1);
            }
        }

        void Outdent(int from, int to)
        {
            foreach (var item in ItemsIn(from, to))
            {
                int s = Paras.FindIndex(p => p.Path.Contains(item)), k = Array.IndexOf(Paras[s].Path, item), e = End(s, k), last = e; var path = Paras[s].Path;
                if (k >= 3 && path[k - 2].Name == "ListItem")
                {
                    var parent = path[k - 2]; last = End(s, k - 2);
                    for (int n = s; n <= last; n++) Paras[n] = Paras[n].With([.. path[..(k - 2)], item, .. Paras[n].Path[(n <= e ? k + 1 : k - 1)..]]);   // what followed in the parent item now hangs below this one
                }
                else Unlist(s, e, item);
                Tidy(s, e + 1);
            }
        }

        /// <summary>Bullets or numbers for every paragraph of the range; off when all of them have that kind already.</summary>
        public void ToggleList(int a, int b, string style)
        {
            int i = Locate(a).para, j = Locate(b).para; var range = Enumerable.Range(i, j - i + 1).ToList(); bool numeric = IsNumeric(style);
            RichNode ListOf(int n) { int k = ItemAt(Paras[n].Path); return k > 0 ? Paras[n].Path[k - 1] : null; }
            if (range.All(n => ListOf(n) is { } l && MarkerStyle(l) != "None" && IsNumeric(MarkerStyle(l)) == numeric) && range.Any(IsHead))
            {
                foreach (var item in range.Where(IsHead).Select(n => Paras[n].Path[ItemAt(Paras[n].Path)]).ToList()) { int s = Paras.FindIndex(p => p.Path.Contains(item)); Unlist(s, End(s, Array.IndexOf(Paras[s].Path, item)), item); }
                Tidy(i, Paras.Count); return;
            }
            RichNode list = null; RichPara last = null;
            foreach (int n in range)
                if (ListOf(n) is { } l)
                {
                    if (!IsHead(n)) OwnItem(n);
                    if (MarkerStyle(l) != style) { var to = l.With("MarkerStyle", style); for (int m = 0; m < Paras.Count; m++) if (Paras[m].Path.Contains(l)) Paras[m] = Paras[m].With(Paras[m].Path.Select(c => c == l ? to : c).ToArray()); }
                    last = null;
                }
                else
                {
                    if (last == null || !last.Path.AsSpan().SequenceEqual(Paras[n].Path)) list = new RichNode("List").With("MarkerStyle", style);
                    last = Paras[n]; Paras[n] = last.With([.. last.Path, list, new RichNode("ListItem")]);
                }
            Tidy(i + 1, j);
        }

        /// <summary>After a change of the structure: lists of the same kind that now touch between two paragraphs become one, and a container that was cut in two becomes two.</summary>
        void Tidy(int from, int to)
        {
            for (int i = Math.Max(1, from); i <= to && i < Paras.Count; i++)
            {
                var a = Paras[i - 1].Path; var b = Paras[i].Path; int k = Common(a, b);
                if (k >= a.Length || k >= b.Length || a[k].Name != "List" || b[k].Name != "List" || MarkerStyle(a[k]) != MarkerStyle(b[k])) continue;
                for (int n = i, end = End(i, k); n <= end; n++) Paras[n] = Paras[n].With([.. b[..k], a[k], .. Paras[n].Path[(k + 1)..]]);
            }
            var seen = new HashSet<RichNode>(); RichNode[] was = [], now = [];
            for (int i = 0; i < Paras.Count; i++)
            {
                var p = Paras[i].Path; int k = Common(was, p); was = p;
                var q = p.ToArray(); for (int n = 0; n < q.Length; n++) if (n < k) q[n] = now[n]; else if (!seen.Add(q[n])) seen.Add(q[n] = q[n].Clone());
                now = q; if (!q.AsSpan().SequenceEqual(p)) Paras[i] = Paras[i].With(q);
            }
        }

        // ---------- formatting

        /// <summary>The runs of a range with their paragraphs (an empty paragraph gives its empty run).</summary>
        IEnumerable<(RichPara p, RichRun r)> RunsIn(int a, int b)
        {
            var (i, ia) = Locate(a); var (j, ib) = Locate(b);
            for (int n = i; n <= j; n++) { var p = Paras[n]; foreach (var r in p.Length == 0 ? p.Runs.DefaultIfEmpty(new RichRun("")) : p.Slice(n == i ? ia : 0, n == j ? ib : p.Length)) yield return (p, r); }
        }

        /// <summary>How each piece of a range looks.</summary>
        public IEnumerable<RichLook> LooksIn(int a, int b) => RunsIn(a, b).Where(x => x.r.Raw == null).Select(x => Look(x.p, x.r));

        /// <summary>Changes the formatting of a range.</summary>
        public void Apply(int a, int b, Func<RichPara, RichRun, RichRun> change)
        {
            var (i, ia) = Locate(a); var (j, ib) = Locate(b);
            for (int n = i; n <= j; n++)
            {
                var p = Paras[n]; int s = n == i ? ia : 0, e = n == j ? ib : p.Length; if (p.Raw != null) continue;
                Paras[n] = p.Length == 0 ? p.With([change(p, p.Runs.FirstOrDefault() ?? new RichRun(""))]) : p.With([.. p.Slice(0, s), .. p.Slice(s, e).Select(r => r.Raw != null ? r : change(p, r)), .. p.Slice(e, p.Length)]);
            }
        }

        /// <summary>A run with one property set; not written when the text inherits the same value anyway.</summary>
        public RichRun Set(RichPara p, RichRun r, string name, string value)
        {
            var bare = r.With(r.Node.With(name, null), r.Path); var now = Inherited(p, bare, name) ?? (name is "FontWeight" or "FontStyle" ? "Normal" : null);
            return SameValue(name, now, value) ? bare : r.With(r.Node.With(name, value), r.Path);
        }

        /// <summary>A run's color; null = the note's own ink.</summary>
        public RichRun SetInk(RichPara p, RichRun r, string color) => Set(p, r, "Foreground", (color ?? (baseInk is Color c ? Hex(c) : root["Foreground"])) is string s ? Tint(s) is Color t ? Hex(t) : s : null);

        public RichRun SetSize(RichPara p, RichRun r, double size) => Set(p, r, "FontSize", Num(size));

        /// <summary>A run's marker color; null = none.</summary>
        public static RichRun SetMark(RichRun r, string color) => r.With(r.Node.With("Background", Tint(color) is Color c ? Hex(c) : null), Without(r.Path, "Background"));

        /// <summary>Adds or removes Underline or Strikethrough, the other one stays.</summary>
        public static RichRun SetDecoration(RichRun r, string name, bool on)
        {
            var d = Decorations(r); if (on == d.Contains(name)) return r; if (on) d.Add(name); else d.Remove(name);
            return r.With(r.Node.With("TextDecorations", d.Count == 0 ? null : string.Join(", ", d)), Without(r.Path, "TextDecorations"));
        }

        // these two are not inherited but drawn by every span around the text: the spans give them up for this run
        static RichNode[] Without(RichNode[] path, string name) => path.Any(n => n.Has(name)) ? path.Select(n => n.With(name, null)).ToArray() : path;

        static bool SameValue(string name, string a, string b) => a == b || a != null && b != null && name switch { "FontSize" => Size(a) == Size(b), "Foreground" => Tint(a) is Color c && c == Tint(b), _ => a.Equals(b, StringComparison.OrdinalIgnoreCase) };

        /// <summary>"# " and "## ": the paragraph becomes a heading.</summary>
        public void Heading(int pos, double size) { int i = Locate(pos).para; Paras[i] = Paras[i].With(Paras[i].Node.With("FontWeight", "Bold").With("FontSize", Num(size))); }
    }
}
