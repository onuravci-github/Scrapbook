using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace Scrapbook.Rich
{
    using Color = Avalonia.Media.Color;

    /// <summary>One element of the note's XAML (Section, List, ListItem, Paragraph, Span, Run…) with all its attributes, known or not. Immutable; containers are told apart by identity.</summary>
    public sealed class RichNode
    {
        public static readonly RichNode PlainRun = new("Run"), PlainParagraph = new("Paragraph");
        public readonly string Name;
        readonly KeyValuePair<XName, string>[] attrs;
        readonly XElement[] props;   // attributes written as elements that have no short form (Paragraph.Background with a gradient…)

        public RichNode(string name, IEnumerable<KeyValuePair<XName, string>> attributes = null, IEnumerable<XElement> properties = null) { Name = name; attrs = attributes?.ToArray() ?? []; props = properties?.ToArray() ?? []; }

        public string this[string name] { get { foreach (var a in attrs) if (a.Key == name) return a.Value; return null; } }

        /// <summary>Is the attribute set, in any form?</summary>
        public bool Has(string name) => this[name] != null || props.Any(p => p.Name.LocalName.EndsWith("." + name));

        /// <summary>A copy with one attribute changed (null removes it).</summary>
        public RichNode With(string name, string value)
        {
            if (this[name] == value && (value != null || !Has(name))) return this;
            var l = attrs.ToList(); int i = l.FindIndex(a => a.Key == name);
            if (i >= 0) l.RemoveAt(i);
            if (value != null) l.Insert(i >= 0 ? i : l.Count, new(name, value));
            return new(Name, l, props.Where(p => !p.Name.LocalName.EndsWith("." + name)));
        }

        public RichNode With(XName name, string value) => new(Name, attrs.Where(a => a.Key != name).Append(new(name, value)), props);

        /// <summary>A new identity with the same content.</summary>
        public RichNode Clone() => new(Name, attrs, props);

        public bool Same(RichNode o) => ReferenceEquals(this, o) || Name == o.Name && attrs.Length == o.attrs.Length && props.Length == o.props.Length && attrs.All(a => o.attrs.Contains(a)) && props.Zip(o.props).All(p => XNode.DeepEquals(p.First, p.Second));

        internal XElement Element(string name = null) => new(RichDoc.Ns + (name ?? Name), attrs.Select(a => new XAttribute(a.Key, a.Value)), props.Select(p => new XElement(p)));
    }

    /// <summary>A piece of text with one formatting (or, with <see cref="Raw"/>, an inline element that is only shown and kept). U+2028 in the text is a LineBreak element.</summary>
    public sealed class RichRun
    {
        public const char Break = '\u2028', Object = '\uFFFC';
        public readonly RichNode Node; public readonly RichNode[] Path; public readonly string Text; public readonly XElement Raw;

        public RichRun(string text, RichNode node = null, RichNode[] path = null, XElement raw = null) { Text = text; Node = node ?? RichNode.PlainRun; Path = path ?? []; Raw = raw; }

        public RichRun With(string text) => new(text, Node, Path);
        public RichRun With(RichNode node, RichNode[] path) => new(Text, node, path);
        public bool SameStyle(RichRun o) => Raw == null && o.Raw == null && Path.AsSpan().SequenceEqual(o.Path) && Node.Same(o.Node);
    }

    /// <summary>A paragraph and the containers around it, outermost first (Section, List, ListItem). Immutable.</summary>
    public sealed class RichPara
    {
        public readonly RichNode Node; public readonly RichNode[] Path; public readonly RichRun[] Runs; public readonly int Length;
        /// <summary>A block that is only shown and kept (a table for example); its only run stands for it.</summary>
        public readonly XElement Raw;
        /// <summary>Stands for a ListItem without any paragraph; it is not written until it gets text.</summary>
        public readonly bool Ghost;

        public RichPara(RichNode node, RichNode[] path, IEnumerable<RichRun> runs, XElement raw = null, bool ghost = false)
        {
            Node = node; Path = path; Raw = raw; Ghost = ghost; Runs = Joined(runs); Length = Runs.Sum(r => r.Text.Length);
        }

        public string Text => string.Concat(Runs.Select(r => r.Text));
        public RichPara With(IEnumerable<RichRun> runs) => new(Node, Path, runs);
        public RichPara With(RichNode[] path) => new(Node, path, Runs, Raw, Ghost && path.LastOrDefault()?.Name == "ListItem");
        public RichPara With(RichNode node) => new(node, Path, Runs, Raw);

        /// <summary>The runs between two offsets.</summary>
        public IEnumerable<RichRun> Slice(int from, int to)
        {
            int at = 0;
            foreach (var r in Runs)
            {
                int a = Math.Max(from, at) - at, b = Math.Min(to, at + r.Text.Length) - at; at += r.Text.Length;
                if (a < b) yield return a == 0 && b == r.Text.Length ? r : r.With(r.Text[a..b]);
            }
        }

        // neighbours with the same formatting become one run; an empty run only stays in an empty paragraph (it holds the formatting for what will be typed)
        static RichRun[] Joined(IEnumerable<RichRun> runs)
        {
            var l = new List<RichRun>(); RichRun empty = null;
            foreach (var r in runs)
                if (r.Text.Length == 0) empty ??= r;
                else if (l.Count > 0 && l[^1].SameStyle(r)) l[^1] = r.With(l[^1].Text + r.Text);
                else l.Add(r);
            if (l.Count == 0 && empty != null) l.Add(empty);
            return l.ToArray();
        }
    }

    /// <summary>How a run looks after everything it inherits.</summary>
    public readonly record struct RichLook(double Size, Avalonia.Media.FontWeight Weight, Avalonia.Media.FontStyle Style, Color? Ink, Color? Mark, bool Underline, bool Strike, string Family);

    /// <summary>
    /// A note's text in the format of the Windows version: the FlowDocument fragment that WPF's TextRange.Save(DataFormats.Xaml) writes.
    /// Paragraphs are a flat list; each one knows its containers. Attributes and elements this code doesn't know are kept and written back.
    /// </summary>
    public sealed partial class RichDoc
    {
        public static readonly XNamespace Ns = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
        static readonly string[] RunFormats = ["FontWeight", "FontStyle", "Foreground", "Background", "FontSize", "TextDecorations", "FontFamily"];
        const int MaxDepth = 250;

        RichNode root = new RichNode("Section").With(XNamespace.Xml + "space", "preserve");
        public List<RichPara> Paras { get; private set; } = new();

        // ---- what the note is shown with (set by the editor)
        double baseSize = double.NaN; Color? baseInk; bool pinSize, pinInk;

        public static RichDoc FromPlain(string text) { var d = new RichDoc(); d.Paras.AddRange((text ?? "").Replace("\r", "").Split('\n').Select(l => new RichPara(RichNode.PlainParagraph, [], [new RichRun(l)]))); return d; }

        public RichDoc Clone() => new() { root = root, Paras = Paras.ToList(), baseSize = baseSize, baseInk = baseInk, pinSize = pinSize, pinInk = pinInk };

        // =============== reading

        /// <summary>Reads what WPF (or <see cref="ToXaml"/>) wrote. Throws when it isn't such a document.</summary>
        public static RichDoc Parse(string xaml)
        {
            xaml = (xaml ?? "").TrimStart('\uFEFF');
            XmlReader Open() => XmlReader.Create(new StringReader(xaml), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit });
            using (var r = Open()) while (r.Read()) if (r.Depth > MaxDepth) throw new FormatException("The note is nested too deeply.");
            XElement x; using (var r = Open()) x = XElement.Load(r, LoadOptions.PreserveWhitespace);
            if (x.Name != Ns + "Section" && x.Name != Ns + "Span") throw new FormatException("Not a note: " + x.Name);
            var d = new RichDoc(); bool keep = Preserves(x, false);
            if (x.Name.LocalName == "Section") { d.root = NodeOf(x); d.ReadBlocks(x, [], keep); }
            else { var l = new List<RichRun>(); ReadInlines(x, [NodeOf(x)], keep, l); d.Paras.Add(new RichPara(RichNode.PlainParagraph, [], l)); }
            d.root = d.root.With(XNamespace.Xml + "space", "preserve");
            if (d.Paras.Count == 0) d.Paras.Add(new RichPara(RichNode.PlainParagraph, [], []));
            return d;
        }

        static bool Preserves(XElement x, bool inherited) => x.Attribute(XNamespace.Xml + "space")?.Value is string s ? s == "preserve" : inherited;

        static bool IsProperty(XElement x) => x.Name.LocalName.Contains('.');

        static RichNode NodeOf(XElement x, string name = null)
        {
            var attrs = x.Attributes().Where(a => !(a.IsNamespaceDeclaration && a.Name.LocalName == "xmlns")).Select(a => new KeyValuePair<XName, string>(a.Name, a.Value)).ToList(); var props = new List<XElement>();
            foreach (var p in x.Elements().Where(IsProperty))
                // underline and strikethrough together are written as an element: the short form says the same
                if (p.Name.LocalName.EndsWith(".TextDecorations") && p.Descendants(Ns + "TextDecoration").ToList() is { Count: > 0 } ds && ds.All(t => t.Attributes().All(a => a.Name == "Location") && !t.HasElements)) attrs.Add(new("TextDecorations", string.Join(", ", ds.Select(t => t.Attribute("Location")?.Value ?? "Underline"))));
                else props.Add(new XElement(p));
            return new(name ?? x.Name.LocalName, attrs, props);
        }

        void ReadBlocks(XElement x, RichNode[] path, bool keep)
        {
            foreach (var n in x.Nodes())
            {
                if (n is XText t && !string.IsNullOrWhiteSpace(t.Value)) Paras.Add(new RichPara(RichNode.PlainParagraph, path, [new RichRun(Clean(t.Value, keep, true, true))]));
                if (n is not XElement e || IsProperty(e)) continue;
                bool k = Preserves(e, keep);
                switch (e.Name.Namespace == Ns ? e.Name.LocalName : "")
                {
                    case "Paragraph": { var l = new List<RichRun>(); ReadInlines(e, [], k, l); Paras.Add(new RichPara(NodeOf(e), path, l)); break; }
                    case "Section": ReadBlocks(e, [.. path, NodeOf(e)], k); break;
                    case "List":
                        var list = NodeOf(e);
                        foreach (var i in e.Elements().Where(i => !IsProperty(i)))
                        {
                            if (i.Name != Ns + "ListItem") throw new FormatException("Unexpected in a list: " + i.Name);
                            RichNode[] inside = [.. path, list, NodeOf(i)]; int before = Paras.Count; ReadBlocks(i, inside, Preserves(i, k));
                            if (Paras.Count == before) Paras.Add(new RichPara(RichNode.PlainParagraph, inside, [], ghost: true));
                        }
                        break;
                    default: Paras.Add(new RichPara(RichNode.PlainParagraph, path, [new RichRun(RichRun.Object.ToString(), raw: e)], e)); break;
                }
            }
        }

        static void ReadInlines(XElement x, RichNode[] path, bool keep, List<RichRun> to)
        {
            var nodes = x.Nodes().Where(n => n is XText || n is XElement e && !IsProperty(e)).ToList();
            for (int i = 0; i < nodes.Count; i++)
            {
                if (nodes[i] is XText t) { to.Add(new RichRun(Clean(t.Value, keep, i == 0, i == nodes.Count - 1), path: path)); continue; }
                var e = (XElement)nodes[i]; bool k = Preserves(e, keep); void Inside(string set = null, string value = null) { var s = NodeOf(e, set == null ? null : "Span"); ReadInlines(e, [.. path, set == null || s[set] != null ? s : s.With(set, value)], k, to); }
                switch (e.Name.Namespace == Ns ? e.Name.LocalName : "")
                {
                    case "Run": { var n = NodeOf(e); to.Add(new RichRun(n["Text"] is string s ? Clean(s, true, false, false) : Clean(string.Concat(e.Nodes().OfType<XText>().Select(v => v.Value)), k, true, true), n.With("Text", null), path)); break; }
                    case "LineBreak": to.Add(new RichRun(RichRun.Break.ToString(), NodeOf(e, "Run"), path)); break;
                    case "Span" or "Hyperlink": Inside(); break;
                    case "Bold": Inside("FontWeight", "Bold"); break;
                    case "Italic": Inside("FontStyle", "Italic"); break;
                    case "Underline": Inside("TextDecorations", "Underline"); break;
                    default: to.Add(new RichRun(RichRun.Object.ToString(), path: path, raw: e)); break;
                }
            }
        }

        // like the XAML reader: without xml:space="preserve" white space collapses
        static string Clean(string s, bool keep, bool first, bool last)
        {
            s = s.Replace("\r", ""); if (keep) return s;
            s = System.Text.RegularExpressions.Regex.Replace(s, "[ \t\n]+", " "); if (first) s = s.TrimStart(' ');
            return last ? s.TrimEnd(' ') : s;
        }

        // =============== writing

        public string ToXaml()
        {
            var sb = new StringBuilder(); using (var w = XmlWriter.Create(sb, new XmlWriterSettings { OmitXmlDeclaration = true, NewLineHandling = NewLineHandling.Entitize, CheckCharacters = true })) Build().Save(w);
            return sb.ToString();
        }

        XElement Build()
        {
            var r = root;
            // the values the note was shown with, as WPF does; a stale one would override the card's own on the next load
            if (!pinSize && !double.IsNaN(baseSize) && r["FontSize"] is string s && Size(s) != baseSize) r = r.With("FontSize", Num(baseSize));
            if (!pinInk && baseInk is Color c && r["Foreground"] is string f && Tint(f) != c) r = r.With("Foreground", Hex(c));
            var x = r.Element();
            Nest(x, Paras, p => p.Path, (p, at) => { if (!p.Ghost) at.Add(p.Raw != null ? new XElement(p.Raw) : ParagraphElement(p)); });
            return x;
        }

        static XElement ParagraphElement(RichPara p)
        {
            var x = p.Node.Element(); if (p.Runs.Length == 0) x.Add("");
            Nest(x, p.Runs, r => r.Path, (r, at) =>
            {
                if (r.Raw != null) { at.Add(new XElement(r.Raw)); return; }
                var parts = r.Text.Split(RichRun.Break);
                for (int i = 0; i < parts.Length; i++)
                {
                    if (i > 0) at.Add(r.Node.Element("LineBreak"));
                    if (parts[i].Length > 0 || parts.Length == 1) { var e = r.Node.Element(); e.Add(Whole(parts[i])); at.Add(e); }
                }
            });
            return x;
        }

        // half a character can't be written (WPF drops it too)
        static string Whole(string s)
        {
            for (int i = 0; i < s.Length; i++) if (i + 1 < s.Length && char.IsSurrogatePair(s[i], s[i + 1])) i++; else if (char.IsSurrogate(s[i])) return Whole(s.Remove(i, 1));
            return s;
        }

        // writes a flat list as a tree: what shares a container is put into the same element
        static void Nest<T>(XElement top, IEnumerable<T> items, Func<T, RichNode[]> path, Action<T, XElement> put)
        {
            var open = new List<(RichNode node, XElement x)>();
            foreach (var i in items)
            {
                var p = path(i); int k = 0; while (k < open.Count && k < p.Length && open[k].node == p[k]) k++;
                open.RemoveRange(k, open.Count - k);
                for (; k < p.Length; k++) { var x = p[k].Element(); (k == 0 ? top : open[k - 1].x).Add(x); open.Add((p[k], x)); }
                put(i, k == 0 ? top : open[k - 1].x);
            }
        }

        // =============== plain text

        /// <summary>The text WPF's TextRange.Text gives (list markers included), with \n line ends and none at the end.</summary>
        public string PlainText() => AllText().TrimEnd('\n');

        string AllText() { var sb = new StringBuilder(); var marks = Markers(); for (int i = 0; i < Paras.Count; i++) { foreach (var m in marks[i]) sb.Append(m.Text).Append('\t'); if (!Paras[i].Ghost) sb.Append(TextOf(Paras[i], 0, Paras[i].Length)).Append(Paras[i].Raw is { } r && r.Name.LocalName != "BlockUIContainer" ? "" : "\n"); } return sb.ToString(); }

        /// <summary>The text between two positions as it goes to the clipboard: markers of the list items that start inside.</summary>
        public string TextBetween(int a, int b)
        {
            var (pa, ia) = Locate(a); var (pb, ib) = Locate(b); var marks = Markers(); var sb = new StringBuilder();
            for (int i = pa; i <= pb; i++) { if (i > pa) { sb.Append('\n'); foreach (var m in marks[i]) sb.Append(m.Text).Append('\t'); } sb.Append(TextOf(Paras[i], i == pa ? ia : 0, i == pb ? ib : Paras[i].Length)); }
            return sb.ToString();
        }

        static string TextOf(RichPara p, int from, int to) => string.Concat(p.Slice(from, to).Select(r => r.Raw != null ? RawText(r.Raw) : r.Text.Replace(RichRun.Break, '\n')));

        static string RawText(XElement x)
        {
            string Inner(XElement e) { var d = new RichDoc(); d.ReadBlocks(e, [], true); return d.AllText(); }
            switch (x.Name.LocalName)
            {
                case "InlineUIContainer" or "BlockUIContainer": return " ";
                case "Figure" or "Floater": return "\n" + Inner(x);
                case "Table":
                    var sb = new StringBuilder();
                    foreach (var c in x.Descendants(Ns + "TableCell").Where(c => c.Ancestors(Ns + "Table").First() == x))
                    {
                        var t = Inner(c); bool one = c.Elements().Count(e => !IsProperty(e)) == 1 && c.Element(Ns + "Paragraph") != null;
                        sb.Append(one && c.ElementsAfterSelf(Ns + "TableCell").Any() ? t[..^1] + "\t" : t);
                    }
                    return sb.ToString();
                default: return x.Value;
            }
        }

        /// <summary>What is shown for an element this editor can't lay out itself.</summary>
        public static string RawLabel(XElement x)
        {
            var t = RawText(x).Trim();
            if (t.Length == 0) t = string.Join(" ", x.Descendants().SelectMany(e => e.Attributes().Where(a => a.Name.LocalName is "Text" or "Content")).Select(a => a.Value).Concat(x.DescendantNodes().OfType<XText>().Select(v => v.Value.Trim()))).Trim();
            return t.Length == 0 ? "▢" : t;
        }

        // =============== list markers

        /// <summary>A list item that starts at a paragraph: its marker and the depth of the item in the paragraph's path.</summary>
        public readonly record struct Marker(string Style, int Number, int Depth) { public string Text => MarkerText(Style, Number); }

        static string MarkerStyle(RichNode list) => list["MarkerStyle"] ?? "Disc";
        static bool IsNumeric(string style) => style is "Decimal" or "LowerLatin" or "UpperLatin" or "LowerRoman" or "UpperRoman";

        /// <summary>The markers that start at each paragraph (more than one when an item starts with a nested list).</summary>
        public List<Marker>[] Markers()
        {
            var count = new Dictionary<RichNode, int>(); var res = new List<Marker>[Paras.Count]; RichNode[] prev = [];
            for (int i = 0; i < Paras.Count; i++)
            {
                var p = Paras[i].Path; res[i] = new();
                for (int k = Common(prev, p); k < p.Length; k++)
                    if (p[k].Name == "List") count[p[k]] = int.TryParse(p[k]["StartIndex"], NumberStyles.Integer, CultureInfo.InvariantCulture, out int s) ? s : 1;
                    else if (p[k].Name == "ListItem") res[i].Add(new(MarkerStyle(p[k - 1]), count[p[k - 1]]++, k));
                prev = p;
            }
            return res;
        }

        static int Common(RichNode[] a, RichNode[] b) { int k = 0; while (k < a.Length && k < b.Length && a[k] == b[k]) k++; return k; }

        /// <summary>The marker as WPF writes it into plain text.</summary>
        public static string MarkerText(string style, int n) => style switch
        {
            "None" => "", "Circle" => "○", "Square" => "□", "Box" => "■",
            "Decimal" => n.ToString(CultureInfo.InvariantCulture) + ".",
            "LowerLatin" => Latin(n, 'a') + ".", "UpperLatin" => Latin(n, 'A') + ".",
            "LowerRoman" => Roman(n).ToLowerInvariant(), "UpperRoman" => Roman(n), _ => "•"
        };

        static string Latin(int n, char a) { var s = ""; for (; n > 0; n = (n - 1) / 26) s = (char)(a + (n - 1) % 26) + s; return s; }

        static string Roman(int n)
        {
            if (n > 3999) return n.ToString(CultureInfo.InvariantCulture);
            var sb = new StringBuilder(); foreach (var (v, t) in new[] { (1000, "M"), (900, "CM"), (500, "D"), (400, "CD"), (100, "C"), (90, "XC"), (50, "L"), (40, "XL"), (10, "X"), (9, "IX"), (5, "V"), (4, "IV"), (1, "I") }) for (; n >= v; n -= v) sb.Append(t);
            return sb.Append('.').ToString();
        }

        // =============== formatting as it is seen

        /// <summary>
        /// The size and ink the note is shown with. The Section carries the values it was saved with: when they are equal the text simply follows the card,
        /// when they differ WPF keeps the saved ones for all text without its own (so does this). The saved font family is never applied: the systems have different fonts.
        /// </summary>
        public void Bind(double size, Color? ink, bool loading)
        {
            baseSize = size; baseInk = ink; if (!loading) return;
            pinSize = root["FontSize"] is string s && Size(s) is > 0 and var v && v != size;
            pinInk = root["Foreground"] is string f && Tint(f) is Color c && ink != null && c != ink;
        }

        /// <summary>Text written on the page takes size, ink and font from its item, never from the values it was saved with (NoteCard.Follow on Windows).</summary>
        public void FollowItem() => root = root.With("FontFamily", null).With("FontSize", null).With("Foreground", null);

        /// <summary>The card's font changed after loading: the saved name no longer says anything.</summary>
        public void ForgetFamily() => root = root.With("FontFamily", null);

        /// <summary>Nothing but paragraphs of plain text, by the same rules as the Windows version (then only the text is stored).</summary>
        public bool IsPlain => !pinSize && Paras.All(p => p.Path.Length == 0 && p.Raw == null && !(p.Node["FontSize"] is string s && Size(s) != BaseSize)
            && p.Runs.All(r => r.Raw == null && r.Path.Length == 0 && !r.Text.Contains(RichRun.Break) && !RunFormats.Any(r.Node.Has)));

        double BaseSize => !pinSize && !double.IsNaN(baseSize) ? baseSize : root["FontSize"] is string s && Size(s) is > 0 and var v ? v : double.IsNaN(baseSize) ? 15 : baseSize;

        string Inherited(RichPara p, RichRun r, string name) => r?.Node[name] ?? Near(r?.Path, name) ?? p?.Node[name] ?? Near(p?.Path, name) ?? (name switch { "FontSize" => Num(BaseSize), "Foreground" => pinInk || baseInk == null ? root[name] : Hex(baseInk.Value), "FontFamily" => null, _ => root[name] });

        static string Near(RichNode[] path, string name) { for (int i = (path?.Length ?? 0) - 1; i >= 0; i--) if (path[i][name] is string v) return v; return null; }

        /// <summary>How a run looks (null run: the paragraph itself).</summary>
        public RichLook Look(RichPara p, RichRun r) => LookOf(n => Inherited(p, r, n), r);

        /// <summary>How the marker of an item looks: the list's own formatting, not the text's.</summary>
        public RichLook LookOfItem(RichPara p, int depth) { var at = new RichPara(RichNode.PlainParagraph, p.Path[..(depth + 1)], []); return LookOf(n => Inherited(at, null, n), null); }

        static RichLook LookOf(Func<string, string> get, RichRun r)
        {
            var deco = r == null ? [] : Decorations(r);
            return new(Size(get("FontSize")) is > 0 and var s ? s : 15, Enum.TryParse<Avalonia.Media.FontWeight>(get("FontWeight"), true, out var w) ? w : Avalonia.Media.FontWeight.Normal, Enum.TryParse<Avalonia.Media.FontStyle>(get("FontStyle"), true, out var i) ? i : Avalonia.Media.FontStyle.Normal,
                Tint(get("Foreground")), Tint(r?.Node["Background"] ?? Near(r?.Path, "Background")), deco.Contains("Underline") || r != null && r.Path.Any(n => n.Name == "Hyperlink"), deco.Contains("Strikethrough"), get("FontFamily"));
        }

        /// <summary>Underline, Strikethrough… of a run and the spans around it.</summary>
        static SortedSet<string> Decorations(RichRun r) => new(r.Path.Append(r.Node).SelectMany(n => (n["TextDecorations"] ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)).Where(d => d != "None"));

        /// <summary>A length as XAML writes it: 15, 12pt, 1cm, 0.5in (NaN when it isn't one).</summary>
        public static double Size(string s)
        {
            if (s == null) return double.NaN; s = s.Trim(); double k = 1;
            foreach (var (u, f) in new[] { ("px", 1.0), ("pt", 96 / 72.0), ("in", 96.0), ("cm", 96 / 2.54) }) if (s.EndsWith(u, StringComparison.OrdinalIgnoreCase)) { k = f; s = s[..^2]; break; }
            return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v * k : double.NaN;
        }

        /// <summary>left,top,right,bottom of a Margin or Padding (one, two or four numbers), else the default.</summary>
        public static Avalonia.Thickness Sides(string s, Avalonia.Thickness other)
        {
            var v = (s ?? "").Split([',', ' '], StringSplitOptions.RemoveEmptyEntries).Select(Size).ToArray(); if (v.Any(double.IsNaN)) return other;
            return v.Length switch { 1 => new(v[0]), 2 => new(v[0], v[1]), 4 => new(v[0], v[1], v[2], v[3]), _ => other };
        }

        static Color? Tint(string s) => s != null && Color.TryParse(s, out var c) ? c : null;
        static string Hex(Color c) => $"#{c.A:X2}{c.R:X2}{c.G:X2}{c.B:X2}";
        static string Num(double v) => v.ToString("R", CultureInfo.InvariantCulture);
    }
}
