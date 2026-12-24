namespace Scrapbook.Rich
{
    // inside the namespace: these win over the project's global usings, whose WPF names lead to other types
    using Avalonia;
    using Avalonia.Controls;
    using Avalonia.Controls.Documents;
    using Avalonia.Input;
    using Avalonia.Input.Platform;
    using Avalonia.Input.TextInput;
    using Avalonia.Media;
    using Avalonia.Media.TextFormatting;
    using Avalonia.Threading;

    /// <summary>Shows and edits a note's rich text (what the RichTextBox of NoteCard does on Windows).</summary>
    public sealed class RichEditor : Control
    {
        public static readonly StyledProperty<IBrush> ForegroundProperty = TextElement.ForegroundProperty.AddOwner<RichEditor>();
        public static readonly StyledProperty<FontFamily> FontFamilyProperty = TextElement.FontFamilyProperty.AddOwner<RichEditor>();
        public static readonly StyledProperty<double> FontSizeProperty = TextElement.FontSizeProperty.AddOwner<RichEditor>();
        public static readonly StyledProperty<IBrush> CaretBrushProperty = AvaloniaProperty.Register<RichEditor, IBrush>(nameof(CaretBrush));
        public static readonly StyledProperty<IBrush> SelectionBrushProperty = AvaloniaProperty.Register<RichEditor, IBrush>(nameof(SelectionBrush), Brushes.DodgerBlue);
        public static readonly StyledProperty<bool> IsReadOnlyProperty = AvaloniaProperty.Register<RichEditor, bool>(nameof(IsReadOnly));

        /// <summary>Ink of text without a color of its own.</summary>
        public IBrush Foreground { get => GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }
        public FontFamily FontFamily { get => GetValue(FontFamilyProperty); set => SetValue(FontFamilyProperty, value); }
        public double FontSize { get => GetValue(FontSizeProperty); set => SetValue(FontSizeProperty, value); }
        public IBrush CaretBrush { get => GetValue(CaretBrushProperty); set => SetValue(CaretBrushProperty, value); }
        /// <summary>Drawn semi-transparent behind the selected text.</summary>
        public IBrush SelectionBrush { get => GetValue(SelectionBrushProperty); set => SetValue(SelectionBrushProperty, value); }
        /// <summary>Read-only: only shows the text, takes no focus and lets the mouse through.</summary>
        public bool IsReadOnly { get => GetValue(IsReadOnlyProperty); set => SetValue(IsReadOnlyProperty, value); }

        /// <summary>Space left and right of the text; a RichTextBox has it on Windows too, so lines break at the same place.</summary>
        public const double SideInset = 5;
        public const double MinFont = 8, MaxFont = 72;
        const double ListPadding = 22, TabWidth = 4;   // tab stops every 4 em, like WPF
        static readonly Thickness BlockMargin = new(0, 0, 0, 5);
        static readonly bool Mac = OperatingSystem.IsMacOS();

        /// <summary>Text on the lines of a page: every line is as high as one row, large letters take two or three. 0 = lines as high as their letters (notes).</summary>
        public double Row;
        // the letters stand just above the ruled line, whatever font and size
        double Drop(TextLine t) => Row > 0 ? t.Height - Scrapbook.Board.PageText.Above - t.Baseline : 0;

        /// <summary>The user changed the text or its formatting.</summary>
        public event Action TextChanged;
        /// <summary>The caret or the selection moved (also when only the formatting for the next character changed).</summary>
        public event Action SelectionChanged;

        RichDoc doc = RichDoc.FromPlain(""); RichPara[] loaded = [];
        string loadedRich, loadedText = "";
        int anchor, caret; bool lineEnd;          // lineEnd: the caret stands at the end of a wrapped line, not at the start of the next
        double goalX = double.NaN;                // where up/down want to go
        RichRun pending;                          // formatting chosen for the next typed character
        string preedit = ""; int preeditCaret;    // text the input method is still composing
        readonly ImeClient ime;
        readonly DispatcherTimer blink = new() { Interval = TimeSpan.FromMilliseconds(530) }; bool caretOn;

        static RichEditor()
        {
            AffectsMeasure<RichEditor>(FontFamilyProperty, FontSizeProperty, ForegroundProperty);
            AffectsRender<RichEditor>(CaretBrushProperty, SelectionBrushProperty, IsReadOnlyProperty);
            FocusableProperty.OverrideDefaultValue<RichEditor>(true);
        }

        public RichEditor()
        {
            ime = new ImeClient(this); Cursor = new Cursor(StandardCursorType.Ibeam); loaded = doc.Save(); TextInputOptions.SetMultiline(this, true);
            blink.Tick += (_, _) => { caretOn = !caretOn; InvalidateVisual(); };
            TextInputMethodClientRequested += (_, e) => { if (!IsReadOnly) e.Client = ime; };
        }

        // =============== content

        /// <summary>Shows a note: its rich text, or the plain text when there is none or it can't be read (then <see cref="LoadError"/> says why, and Rich stays as it was until the user edits).</summary>
        public void Load(string rich, string text)
        {
            loadedRich = string.IsNullOrEmpty(rich) ? null : rich; loadedText = text ?? ""; LoadError = null;
            try { doc = loadedRich == null ? RichDoc.FromPlain(loadedText) : RichDoc.Parse(loadedRich); }
            catch (Exception e) when (e is System.Xml.XmlException or FormatException or ArgumentException or InvalidOperationException) { LoadError = e.Message; doc = RichDoc.FromPlain(loadedText); }
            if (Row > 0) doc.FollowItem();
            doc.Bind(FontSize, Ink, true); loaded = doc.Save(); undo.Clear(); redo.Clear(); typing = 0; preedit = ""; anchor = caret = 0; pending = null; goalX = double.NaN; lineEnd = false;
            Relayout(); ime.TextChanged();
        }

        /// <summary>Why the rich text could not be read; null when it could.</summary>
        public string LoadError { get; private set; }

        /// <summary>The note in the Windows version's format; null when it has no formatting.</summary>
        public string Rich => !Dirty ? loadedRich : doc.IsPlain ? null : doc.ToXaml();

        public string PlainText => Dirty ? doc.PlainText() : loadedText.Replace("\r\n", "\n").TrimEnd('\r', '\n');

        /// <summary>Did the user change anything since Load? (False again after undoing everything.)</summary>
        public bool Dirty => !doc.Paras.SequenceEqual(loaded);

        Color? Ink => (Foreground as ISolidColorBrush)?.Color;

        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs e)
        {
            base.OnPropertyChanged(e);
            if (e.Property == FontFamilyProperty || e.Property == FontSizeProperty || e.Property == ForegroundProperty)
            {
                if (e.Property == FontFamilyProperty) doc.ForgetFamily();
                doc.Bind(FontSize, Ink, false); Relayout();
            }
            else if (e.Property == IsReadOnlyProperty)
            {
                Focusable = IsHitTestVisible = !IsReadOnly; if (IsReadOnly) SetPreedit(null, null);
                Blink();
            }
        }

        // =============== layout

        // a paragraph as it is drawn; reused as long as the paragraph and the width stay the same
        sealed class Line(TextLayout text, double x) { public readonly TextLayout Text = text; public readonly double X = x; public double Y; public List<RichDoc.Marker> Marks; }

        Dictionary<RichPara, Line> cache = new(ReferenceEqualityComparer.Instance);
        Line[] lines; double width = double.NaN, height;

        void Relayout() { Drop(); InvalidateMeasure(); InvalidateVisual(); }

        void Drop() { foreach (var l in cache.Values) l.Text.Dispose(); cache.Clear(); lines = null; }

        void Arrange(double w)
        {
            if (lines != null && w == width) return;
            if (w != width) Drop();
            width = w; var old = cache; cache = new(ReferenceEqualityComparer.Instance); var marks = doc.Markers(); lines = new Line[doc.Paras.Count]; double y = 0; int composing = preedit.Length > 0 ? doc.Locate(caret).para : -1;
            for (int i = 0; i < lines.Length; i++)
            {
                var p = doc.Paras[i];
                if (i == composing || !old.Remove(p, out var l)) l = Build(p, i == composing ? doc.Locate(caret).at : -1);
                if (i != composing) cache[p] = l;
                if (i > 0 && Row == 0) y += Gap(doc.Paras[i - 1], p);
                l.Y = y; l.Marks = marks[i]; lines[i] = l; y += l.Text.Height;
            }
            foreach (var l in old.Values) l.Text.Dispose();
            height = y;
        }

        void Ready() { if (lines == null) Arrange(double.IsNaN(width) ? Math.Max(Bounds.Width, 100) : width); }

        // vertical margins between two paragraphs collapse to the largest one, those before the first and after the last don't count
        static double Gap(RichPara a, RichPara b)
        {
            int k = 0; while (k < a.Path.Length && k < b.Path.Length && a.Path[k] == b.Path[k]) k++;
            return a.Path.Skip(k).Append(a.Node).Select(n => Margin(n).Bottom).Concat(b.Path.Skip(k).Append(b.Node).Select(n => Margin(n).Top)).Max();
        }

        static new Thickness Margin(RichNode n) => RichDoc.Sides(n["Margin"], n.Name is "Paragraph" or "List" ? BlockMargin : default);

        static double Left(IEnumerable<RichNode> path) => path.Sum(n => Margin(n).Left + RichDoc.Sides(n["Padding"], n.Name == "List" ? new(ListPadding, 0, 0, 0) : default).Left);

        Line Build(RichPara p, int composeAt)
        {
            double x = SideInset + Left(p.Path.Append(p.Node)), right = SideInset + p.Path.Append(p.Node).Sum(n => Margin(n).Right + RichDoc.Sides(n["Padding"], default).Right), w = double.IsInfinity(width) ? width : Math.Max(20, width - x - right);
            var style = Props(doc.Look(p, p.Runs.FirstOrDefault(r => r.Raw == null))); bool rtl = Prop(p, "FlowDirection") == "RightToLeft";
            var align = Enum.TryParse<TextAlignment>(Prop(p, "TextAlignment"), out var a) ? a : TextAlignment.Left; if (rtl && align is TextAlignment.Left or TextAlignment.Right) align = align == TextAlignment.Left ? TextAlignment.Right : TextAlignment.Left;
            var parts = new List<TextRun>();
            var tabs = new List<TabRun>(); double stop = TabWidth * style.FontRenderingEmSize;
            void Text(int from, int to)
            {
                foreach (var r in p.Slice(from, to))
                {
                    var look = doc.Look(p, r); var props = Props(look);
                    if (r.Raw != null) { parts.Add(new ObjectRun(RichDoc.RawLabel(r.Raw), props, w)); continue; }
                    var words = r.Text.Replace(RichRun.Break, '\n').Split('\t');
                    for (int i = 0; i < words.Length; i++) { if (i > 0) { var tab = new TabRun(props, Metrics(look), stop); tabs.Add(tab); parts.Add(tab); } if (words[i].Length > 0) parts.Add(new TextCharacters(words[i], props)); }
                }
            }
            if (composeAt < 0) Text(0, p.Length);
            else { Text(0, composeAt); parts.Add(new TextCharacters(preedit, Props(doc.Look(p, pending ?? doc.StyleAt(caret)) with { Underline = true }))); Text(composeAt, p.Length); }
            var para = new ParaProps(style, align, rtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight, RichDoc.Size(p.Node["TextIndent"]) is > 0 and var ind ? ind : 0,
                Row > 0 ? Row * Scrapbook.Board.PageText.Rows(p.Runs.Where(r => r.Raw == null && r.Text.Length > 0).Select(r => doc.Look(p, r).Size).DefaultIfEmpty(style.FontRenderingEmSize).Max()) : double.NaN);
            for (int pass = 0; ; pass++) { var t = new TextLayout(new Source(parts), para, null, w); if (tabs.Count == 0 || pass == 4 || !FitTabs(t, parts, stop)) return new Line(t, x); t.Dispose(); }
        }

        // tabs end at tab stops: their width depends on the text before them, and changing it can move words to another line
        static bool FitTabs(TextLayout t, List<TextRun> parts, double stop)
        {
            bool changed = false; int at = 0, line = -1; double shift = 0;
            foreach (var r in parts)
            {
                if (r is TabRun tab)
                {
                    int n = t.GetLineIndexFromCharacterIndex(at, false); if (n != line) { line = n; shift = 0; }
                    double from = t.TextLines[n].GetDistanceFromCharacterHit(new CharacterHit(at)) - t.TextLines[n].Start + shift, wide = (Math.Floor(from / stop + 0.001) + 1) * stop - from;
                    if (Math.Abs(wide - tab.Width) > 0.1) { shift += wide - tab.Width; tab.Width = wide; changed = true; }
                }
                at += r.Length;
            }
            return changed;
        }

        // how far a font reaches above and below the baseline
        (double up, double down) Metrics(RichLook l) => FontManager.Current.TryGetGlyphTypeface(Face(l), out var g) ? (-g.Metrics.Ascent * l.Size / g.Metrics.DesignEmHeight, g.Metrics.Descent * l.Size / g.Metrics.DesignEmHeight) : (l.Size * 1.05, l.Size * 0.28);

        static string Prop(RichPara p, string name) => p.Node[name] ?? p.Path.LastOrDefault(n => n[name] != null)?[name];

        GenericTextRunProperties Props(RichLook l)
        {
            var deco = l.Underline || l.Strike ? new TextDecorationCollection((l.Underline ? TextDecorations.Underline : []).Concat(l.Strike ? TextDecorations.Strikethrough : [])) : null;
            return new(Face(l), l.Size, deco, l.Ink is Color c && c != Ink ? new SolidColorBrush(c) : Foreground, l.Mark is Color m ? new SolidColorBrush(m) : null);
        }

        // a font of the document that this system doesn't have is shown in the note's own
        Typeface Face(RichLook l)
        {
            if (l.Family != null) foreach (var f in l.Family.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)) if (FontManager.Current.SystemFonts.TryGetGlyphTypeface(f, l.Style, l.Weight, FontStretch.Normal, out _)) return new(new FontFamily(f), l.Style, l.Weight);
            return new(FontFamily, l.Style, l.Weight);
        }

        sealed class Source(List<TextRun> parts) : ITextSource
        {
            public TextRun GetTextRun(int index)
            {
                foreach (var r in parts) if (index < r.Length) return index == 0 || r is not TextCharacters t ? r : new TextCharacters(t.Text[index..], t.Properties); else index -= r.Length;
                return null;
            }
        }

        sealed class ParaProps(TextRunProperties style, TextAlignment align, FlowDirection flow, double indent, double lineHeight) : TextParagraphProperties
        {
            public override FlowDirection FlowDirection => flow;
            public override TextAlignment TextAlignment => align;
            public override double LineHeight => lineHeight;
            public override bool FirstLineInParagraph => true;
            public override TextRunProperties DefaultTextRunProperties => style;
            public override TextWrapping TextWrapping => TextWrapping.Wrap;
            public override double Indent => indent;
        }

        sealed class TabRun(TextRunProperties props, (double up, double down) font, double width) : DrawableTextRun
        {
            public double Width = width;
            public override TextRunProperties Properties => props;
            public override Size Size => new(Width, font.up + font.down);
            public override double Baseline => font.up;
            public override void Draw(DrawingContext c, Point at) { if (props.BackgroundBrush != null) c.FillRectangle(props.BackgroundBrush, new Rect(at, Size)); }
        }

        // an element the editor doesn't know (a table, a picture…): its text, as one character
        sealed class ObjectRun : DrawableTextRun
        {
            readonly TextLayout text; readonly TextRunProperties props;
            public ObjectRun(string label, TextRunProperties p, double w) { props = p; text = new TextLayout(label, p.Typeface, p.FontRenderingEmSize, p.ForegroundBrush, textWrapping: TextWrapping.Wrap, maxWidth: w); }
            public override TextRunProperties Properties => props;
            public override Size Size => new(text.WidthIncludingTrailingWhitespace, text.Height);
            public override double Baseline => text.Baseline;
            public override void Draw(DrawingContext c, Point at) => text.Draw(c, at);
        }

        protected override Size MeasureOverride(Size available)
        {
            Arrange(available.Width);
            return new(double.IsInfinity(width) ? lines.Max(l => l.X + l.Text.WidthIncludingTrailingWhitespace) + SideInset : width, height);
        }

        protected override Size ArrangeOverride(Size final) { if (final.Width != width) { Arrange(final.Width); InvalidateVisual(); } ime.CaretMoved(); return final; }

        protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e) { base.OnDetachedFromVisualTree(e); blink.Stop(); Relayout(); }

        // =============== drawing

        public override void Render(DrawingContext c)
        {
            if (lines == null) return;
            c.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));   // clicks beside the text count too
            var (a, b) = Selection;
            if (a < b) using (c.PushOpacity(0.4)) foreach (var r in SelectionRects(a, b)) c.FillRectangle(SelectionBrush ?? Brushes.DodgerBlue, r);
            if (Row == 0) for (int i = 0; i < lines.Length; i++) { var l = lines[i]; foreach (var m in l.Marks) DrawMarker(c, doc.Paras[i], l, m); l.Text.Draw(c, new Point(l.X, l.Y)); }
            else for (int i = 0; i < lines.Length; i++)
            {
                var l = lines[i]; double y = l.Y;
                foreach (var m in l.Marks) DrawMarker(c, doc.Paras[i], l, m);
                foreach (var t in l.Text.TextLines) { t.Draw(c, new Point(l.X + t.Start, y + Drop(t))); y += t.Height; }
            }
            if (caretOn) c.FillRectangle(CaretBrush ?? Foreground ?? Brushes.Black, CaretRect);
        }

        IEnumerable<Rect> SelectionRects(int a, int b)
        {
            int start = 0;
            for (int i = 0; i < lines.Length; start += doc.Paras[i++].Length + 1)
            {
                double y = lines[i].Y; int n = doc.Paras[i].Length;
                foreach (var t in lines[i].Text.TextLines)
                {
                    int from = Math.Max(a - start, t.FirstTextSourceIndex), to = Math.Min(b - start, t.FirstTextSourceIndex + t.Length); bool end = t.FirstTextSourceIndex + t.Length >= n;
                    if (from < to) foreach (var r in t.GetTextBounds(from, to - from)) yield return new Rect(lines[i].X + r.Rectangle.X, y, r.Rectangle.Width, t.Height);
                    // the paragraph end itself, so that empty lines show too
                    if (end && a - start <= n && b - start > n && t == lines[i].Text.TextLines[^1]) yield return new Rect(lines[i].X + t.GetDistanceFromCharacterHit(new CharacterHit(n)), y, 5, t.Height);
                    y += t.Height;
                }
            }
        }

        void DrawMarker(DrawingContext c, RichPara p, Line l, RichDoc.Marker m)
        {
            if (m.Style == "None") return;
            var look = doc.LookOfItem(p, m.Depth); var props = Props(look); double s = look.Size, x = SideInset + Left(p.Path.Take(m.Depth + 1)) - s * 0.67, y = l.Y + l.Text.Baseline + Drop(l.Text.TextLines[0]); var ink = props.ForegroundBrush;
            void Box(double size, bool fill) { var r = new Rect(x - size, y - s * 0.34 - size / 2, size, size); if (fill) c.FillRectangle(ink, r); else c.DrawRectangle(null, new Pen(ink, s * 0.07), r); }
            switch (m.Style)
            {
                case "Decimal" or "LowerLatin" or "UpperLatin" or "LowerRoman" or "UpperRoman":
                    using (var t = new TextLayout(m.Text, props.Typeface, s, ink)) t.Draw(c, new Point(x - t.Width, y - t.Baseline)); break;
                case "Circle": c.DrawEllipse(null, new Pen(ink, s * 0.07), new Point(x - s * 0.25, y - s * 0.34), s * 0.25, s * 0.25); break;
                case "Square": Box(s * 0.48, false); break;
                case "Box": Box(s * 0.3, true); break;
                default: c.DrawEllipse(ink, null, new Point(x - s * 0.17, y - s * 0.34), s * 0.165, s * 0.165); break;
            }
        }

        // =============== positions on the screen

        /// <summary>The caret in the control's own coordinates.</summary>
        public Rect CaretRect
        {
            get
            {
                Ready();
                var (i, at) = doc.Locate(caret); if (preedit.Length > 0) at += preeditCaret;
                var l = lines[i]; var (t, y) = LineAt(l, at, lineEnd && preedit.Length == 0);
                // as tall as the text it stands in, not as the whole line
                var (up, down) = Metrics(doc.Look(doc.Paras[i], pending ?? doc.StyleAt(caret)));
                return new Rect(Math.Max(0, l.X + t.GetDistanceFromCharacterHit(new CharacterHit(at)) - 0.5), l.Y + y + t.Baseline + Drop(t) - up, 1.2, up + down);
            }
        }

        /// <summary>How far below the top the first place with these (folded) letters stands; 0 when there is none.</summary>
        public double TopOf(string term)
        {
            Ready();
            for (int i = 0; i < lines.Length; i++) if (Scrapbook.Core.Txt.Fold(doc.Paras[i].Text).IndexOf(term, StringComparison.Ordinal) is >= 0 and var at) return lines[i].Y + LineAt(lines[i], at, false).y;
            return 0;
        }

        /// <summary>Moves the caret up or down by a height (Page Up, Page Down).</summary>
        public void MoveBy(double dy, bool extend) { var r = CaretRect; double x = double.IsNaN(goalX) ? r.X + 0.5 : goalX; var (pos, end) = HitTest(new Point(x, r.Center.Y + dy)); Select(extend ? anchor : pos, pos, end, true); goalX = x; }

        static (TextLine line, double y) LineAt(Line l, int at, bool end)
        {
            double y = 0; var all = l.Text.TextLines;
            for (int i = 0; ; y += all[i++].Height) { int last = all[i].FirstTextSourceIndex + all[i].Length; if (i == all.Count - 1 || at < last || at == last && end && all[i].NewLineLength == 0) return (all[i], y); }
        }

        /// <summary>The position nearest to a point.</summary>
        (int pos, bool lineEnd) HitTest(Point p)
        {
            Ready();
            int i = 0; while (i + 1 < lines.Length && p.Y >= (lines[i].Y + lines[i].Text.Height + lines[i + 1].Y) / 2) i++;
            var all = lines[i].Text.TextLines; double y = lines[i].Y; int n = 0; while (n + 1 < all.Count && p.Y >= y + all[n].Height) y += all[n++].Height;
            return At(i, all[n], p.X);
        }

        (int pos, bool lineEnd) At(int i, TextLine t, double x)
        {
            var hit = t.GetCharacterHitFromDistance(x - lines[i].X); int at = hit.FirstCharacterIndex + hit.TrailingLength, last = t.FirstTextSourceIndex + t.Length - t.NewLineLength; at = Math.Clamp(at, t.FirstTextSourceIndex, last);
            var text = doc.Paras[i].Text; if (preedit.Length > 0) at = Math.Min(at, text.Length);
            if (at > 0 && at < text.Length && RichDoc.Next(text, RichDoc.Previous(text, at)) != at) at = RichDoc.Previous(text, at);
            return (doc.StartOf(i) + at, at == last && t.NewLineLength == 0 && t != lines[i].Text.TextLines[^1]);
        }

        // =============== selection

        (int a, int b) Selection => (Math.Min(anchor, caret), Math.Max(anchor, caret));

        /// <summary>Start and end of the selection, counted in characters with one for each paragraph end.</summary>
        public (int start, int end) SelectedRange => Selection;

        void Select(int from, int to, bool atLineEnd = false, bool keepGoal = false)
        {
            from = Whole(from); to = Whole(to); bool moved = from != anchor || to != caret;
            anchor = from; caret = to; lineEnd = atLineEnd; if (!keepGoal) goalX = double.NaN;
            if (moved) { pending = null; typing = 0; }
            Moved();
        }

        // a position inside the note and never inside a character
        int Whole(int pos) { var (i, at) = doc.Locate(pos); var t = doc.Paras[i].Text; pos = Math.Clamp(pos, 0, doc.Length); return at > 0 && at < t.Length && char.IsLowSurrogate(t[at]) ? pos - 1 : pos; }

        void Moved() { Blink(); InvalidateVisual(); ime.CaretMoved(); SelectionChanged?.Invoke(); }

        /// <summary>Puts the caret at a point of the control (null = the end).</summary>
        public void SetCaretFromPoint(Point? p) { if (p is Point q) { var (pos, end) = HitTest(q); Select(pos, pos, end); } else Select(doc.Length, doc.Length); }

        public void ClearSelection() => Select(0, 0);
#if LOCAL_TESTS
        /// <summary>Bottom of every line.</summary>
        internal IEnumerable<double> Lines() { Ready(); foreach (var l in lines) { double y = l.Y; foreach (var t in l.Text.TextLines) yield return y += t.Height; } }
        internal string SelectedText => doc.TextBetween(Selection.a, Selection.b);
#endif

        /// <summary>Selects a range of characters.</summary>
        public void SelectRange(int start, int end) => Select(start, end);

        public void SelectAll() => Select(0, doc.Length);

        // the caret blinks only while someone can type
        void Blink() { blink.Stop(); caretOn = IsFocused && !IsReadOnly; if (caretOn) blink.Start(); if (anchor != caret) { blink.Stop(); caretOn = false; } InvalidateVisual(); }

        protected override void OnGotFocus(FocusChangedEventArgs e) { base.OnGotFocus(e); Blink(); }

        protected override void OnLostFocus(FocusChangedEventArgs e) { base.OnLostFocus(e); SetPreedit(null, null); Blink(); }

        // =============== undo

        readonly List<(RichPara[] paras, int anchor, int caret)> undo = new(), redo = new();
        int typing;                               // kind of the last edit: 1 = letters, 2 = spaces, 3 = deleting; the same kind is undone in one step

        /// <summary>Runs one change of the document. It returns where the caret goes (or null to leave the selection).</summary>
        void Edit(int kind, Func<int?> change)
        {
            if (kind == 0 || typing != kind && !(kind == 2 && typing == 1)) { undo.Add((doc.Save(), anchor, caret)); if (undo.Count > 300) undo.RemoveAt(0); }
            redo.Clear(); var to = change(); typing = kind; goalX = double.NaN; lineEnd = false;
            if (to is int p) { anchor = caret = p; pending = null; }
            Changed();
        }

        void Changed() { lines = null; InvalidateMeasure(); ime.TextChanged(); TextChanged?.Invoke(); Moved(); }

        void Step(List<(RichPara[] paras, int anchor, int caret)> from, List<(RichPara[] paras, int anchor, int caret)> to)
        {
            if (IsReadOnly || from.Count == 0) return;
            to.Add((doc.Save(), anchor, caret)); var s = from[^1]; from.RemoveAt(from.Count - 1);
            doc.Restore(s.paras); anchor = s.anchor; caret = s.caret; pending = null; typing = 0; Changed();
        }

        public bool CanUndo => !IsReadOnly && undo.Count > 0;
        public bool CanRedo => !IsReadOnly && redo.Count > 0;
        public void Undo() => Step(undo, redo);
        public void Redo() => Step(redo, undo);

        // =============== editing

        /// <summary>Replaces the selection with text (a new line starts a new paragraph).</summary>
        public void InsertText(string text) => Type(text, 0);

        void Type(string text, int kind)
        {
            text = Printable(text); if (IsReadOnly || text.Length == 0) return;
            var (a, b) = Selection; if (a < b) kind = 0;
            var style = pending ?? (a < b ? doc.StyleAt(a + 1) : doc.StyleAt(a));
            Edit(kind, () => doc.Insert(doc.Delete(a, b), text, style));
        }

        // XML can't hold control characters or halves of a character
        static string Printable(string s)
        {
            s = (s ?? "").Replace("\r\n", "\n").Replace('\r', '\n').Replace('\v', RichRun.Break).Replace(RichRun.Object.ToString(), ""); var sb = new System.Text.StringBuilder(s.Length);
            foreach (var r in s.EnumerateRunes()) if (r.Value is '\t' or '\n' || r.Value >= ' ' && r.Value is not (0x7F or 0xFFFD or 0xFFFE or 0xFFFF)) sb.Append(r.ToString());
            return sb.ToString();
        }

        protected override void OnTextInput(TextInputEventArgs e)
        {
            base.OnTextInput(e); if (e.Handled || IsReadOnly) return;
            SetPreedit(null, null); e.Handled = true;
            if (e.Text == " ") { if (!LineStart()) Type(" ", 2); }
            else if (e.Text is not ("\r" or "\n" or "\r\n" or "\t")) Type(e.Text, 1);   // those are keys (see Press); inside dictated text they stay
        }

        // "- " or "* " = bullets, "1. " = numbers, "# " and "## " = headings
        bool LineStart()
        {
            var (i, at) = doc.Locate(caret); var p = doc.Paras[i];
            var mark = p.Text[..at]; if (anchor != caret || p.Path.Any(n => n.Name == "ListItem") || mark is not ("-" or "*" or "1." or "#" or "##")) return false;
            int start = caret - at;
            Edit(0, () => { doc.Delete(start, caret); if (mark[0] == '#') doc.Heading(start, mark.Length == 1 ? 24 : 19); else doc.ToggleList(start, start, mark == "1." ? "Decimal" : "Disc"); return start; });
            return true;
        }

        void Remove(int a, int b, int kind) { if (!IsReadOnly && a != b) Edit(kind, () => doc.Delete(Math.Min(a, b), Math.Max(a, b))); }

        bool RemoveSelection() { var (a, b) = Selection; Remove(a, b, 0); return a < b; }

        // =============== formatting

        /// <summary>Font size of the selection (NaN when it mixes sizes).</summary>
        public double SelectionFontSize { get { double s = double.NaN; foreach (var l in Looks()) if (double.IsNaN(s)) s = l.Size; else if (l.Size != s) return double.NaN; return s; } }

        IEnumerable<RichLook> Looks() { var (a, b) = Selection; return a < b ? doc.LooksIn(a, b).DefaultIfEmpty(doc.Look(doc.Paras[doc.Locate(a).para], null)) : [doc.Look(doc.Paras[doc.Locate(caret).para], pending ?? doc.StyleAt(caret))]; }

        /// <summary>
        /// The commands of the note toolbar: bold italic underline strike bullets numbers, color and mark (arg "#RRGGBB" or null for the default), bigger smaller, size (arg number).
        /// Without a selection they act on the word around the caret, or on what is typed next.
        /// </summary>
        public void Format(string cmd, object arg = null)
        {
            if (IsReadOnly) return;
            var first = Looks().First();
            switch (cmd)
            {
                case "bold": Style((p, r) => doc.Set(p, r, "FontWeight", first.Weight == FontWeight.Bold ? "Normal" : "Bold")); break;
                case "italic": Style((p, r) => doc.Set(p, r, "FontStyle", first.Style == FontStyle.Italic ? "Normal" : "Italic")); break;
                case "underline": Style((_, r) => RichDoc.SetDecoration(r, "Underline", !first.Underline)); break;
                case "strike": Style((_, r) => RichDoc.SetDecoration(r, "Strikethrough", !first.Strike)); break;
                case "color": Style((p, r) => doc.SetInk(p, r, (string)arg)); break;
                case "mark": Style((_, r) => RichDoc.SetMark(r, (string)arg)); break;
                case "bigger" or "smaller": { double s = SelectionFontSize; if (double.IsNaN(s)) s = FontSize; Resize(cmd == "bigger" ? Math.Min(MaxFont, s + 2) : Math.Max(MinFont, s - 2)); break; }
                case "size": Resize(Math.Clamp(Convert.ToDouble(arg, System.Globalization.CultureInfo.InvariantCulture), MinFont, MaxFont)); break;
                case "bullets" or "numbers": { var (a, b) = Selection; Edit(0, () => { doc.ToggleList(a, b, cmd == "bullets" ? "Disc" : "Decimal"); return null; }); break; }
            }
            Focus();
        }

        void Resize(double s) => Style((p, r) => doc.SetSize(p, r, s));

        void Style(Func<RichPara, RichRun, RichRun> change)
        {
            var (a, b) = Selection; if (a == b) (a, b) = WordAround(caret);
            if (a < b) Edit(0, () => { doc.Apply(a, b, change); return null; });
            else { pending = change(doc.Paras[doc.Locate(caret).para], pending ?? doc.StyleAt(caret)); Moved(); }
        }

        // the word the caret stands inside (not at its edge)
        (int, int) WordAround(int pos)
        {
            var s = doc.Flat; if (pos <= 0 || pos >= s.Length || Kind(s, pos - 1) != 1 || Kind(s, pos) != 1) return (pos, pos);
            return WordAt(s, pos);
        }

        // =============== words

        // 0 = space, 1 = part of a word, 2 = anything else, 3 = paragraph end
        static int Kind(string s, int i) => s[i] == '\n' ? 3 : char.IsWhiteSpace(s[i]) ? 0 : char.IsLetterOrDigit(s, i) || s[i] is '_' or '\u200D' || char.GetUnicodeCategory(s[i]) is System.Globalization.UnicodeCategory.NonSpacingMark or System.Globalization.UnicodeCategory.SpacingCombiningMark || s[i] is '\'' or '’' && i > 0 && i + 1 < s.Length && char.IsLetter(s[i - 1]) && char.IsLetter(s[i + 1]) ? 1 : 2;

        static (int, int) WordAt(string s, int i)
        {
            if (i >= s.Length || Kind(s, i) == 3) i--;
            if (i < 0 || Kind(s, i) == 3) return (i + 1, i + 1);
            int k = Kind(s, i), a = i, b = i + 1; while (a > 0 && Kind(s, a - 1) == k) a--; while (b < s.Length && Kind(s, b) == k) b++;
            return (a, b);
        }

        static int WordLeft(string s, int i)
        {
            if (i > 0 && Kind(s, i - 1) == 3) return i - 1;
            while (i > 0 && Kind(s, i - 1) == 0) i--;
            if (i > 0 && Kind(s, i - 1) is var k && k != 3) while (i > 0 && Kind(s, i - 1) == k) i--;
            return i;
        }

        // the Mac goes to the end of the word, Windows to the start of the next one
        static int WordRight(string s, int i)
        {
            if (i < s.Length && Kind(s, i) == 3) return i + 1;
            void Spaces() { while (i < s.Length && Kind(s, i) == 0) i++; }
            if (Mac) Spaces();
            if (i < s.Length && Kind(s, i) is var k && k is 1 or 2) while (i < s.Length && Kind(s, i) == k) i++;
            if (!Mac) Spaces();
            return i;
        }

        // =============== keyboard

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e); if (e.Handled || IsReadOnly || preedit.Length > 0) return;
            e.Handled = Press(e.Key, e.KeyModifiers);
        }

        bool Press(Key key, KeyModifiers mods)
        {
            bool shift = mods.HasFlag(KeyModifiers.Shift); var m = mods & ~KeyModifiers.Shift; var cmd = Mac ? KeyModifiers.Meta : KeyModifiers.Control; var word = Mac ? KeyModifiers.Alt : KeyModifiers.Control;
            if (m == cmd)
                switch (key)
                {
                    case Key.C: _ = Copy(); return true;
                    case Key.X: _ = Cut(); return true;
                    case Key.V: _ = Paste(); return true;
                    case Key.A when !shift: SelectAll(); return true;
                    case Key.Z when !shift: Undo(); return true;
                    case Key.Z or Key.Y when key == Key.Z || !Mac: Redo(); return true;
                    case Key.B when !shift: Format("bold"); return true;
                    case Key.I when !shift: Format("italic"); return true;
                    case Key.U when !shift: Format("underline"); return true;
                    case Key.Insert when !Mac: _ = Copy(); return true;
                }
            if (Mac && m == KeyModifiers.Control && key is Key.A or Key.E) return Go(key == Key.A ? Key.Home : Key.End, shift);
            if (Mac && m == cmd && key is Key.Left or Key.Right) return Go(key == Key.Left ? Key.Home : Key.End, shift);
            if (m == cmd && (Mac && key is Key.Up or Key.Down || !Mac && key is Key.Home or Key.End)) { int to = key is Key.Up or Key.Home ? 0 : doc.Length; Select(shift ? anchor : to, to); return true; }
            if (m == word && key is Key.Left or Key.Right) { var s = doc.Flat; int to = key == Key.Left ? WordLeft(s, caret) : WordRight(s, caret); Select(shift ? anchor : to, to); return true; }
            if (key is Key.Back or Key.Delete && (m == word || m == cmd && Mac))
            {
                if (RemoveSelection()) return true; var s = doc.Flat;
                if (m == word) Remove(caret, key == Key.Back ? WordLeft(s, caret) : WordRight(s, caret), 0);
                else { int at = caret; Go(key == Key.Back ? Key.Home : Key.End, false); Remove(at, caret, 0); }
                return true;
            }
            if (m != KeyModifiers.None) return false;
            switch (key)
            {
                case Key.Left or Key.Right or Key.Up or Key.Down or Key.Home or Key.End: return Go(key, shift);
                case Key.Insert when shift && !Mac: _ = Paste(); return true;
                case Key.Delete when shift && !Mac: _ = Cut(); return true;
                case Key.Back: if (!RemoveSelection() && (caret > 0 || doc.Paras[0] is var p && (p.Path.Length > 0 || p.Node.Has("TextIndent") || p.Node.Has("Margin")))) Edit(doc.Locate(caret).at > 0 ? 3 : 0, () => doc.Backspace(caret)); return true;
                case Key.Delete: if (!RemoveSelection()) { var (i, at) = doc.Locate(caret); var t = doc.Paras[i].Text; Remove(caret, Math.Min(doc.Length, caret - at + (at < t.Length ? RichDoc.Next(t, at) : at + 1)), at < t.Length ? 3 : 0); } return true;
                case Key.Enter when shift: Type(RichRun.Break.ToString(), 0); return true;
                case Key.Enter when Row > 0 && anchor == caret && doc.AtHeadingEnd(caret): Edit(0, () => doc.EnterAfterHeading(caret)); return true;
                case Key.Enter: { var (a, b) = Selection; var style = pending ?? doc.StyleAt(a); Edit(0, () => a < b ? doc.Enter(doc.Delete(a, b), style) : doc.Enter(a, style)); return true; }
                case Key.Tab:
                    var (from, to) = Selection;
                    if (doc.InList(from, to)) Edit(0, () => { doc.Indent(from, to, !shift); return null; });
                    else if (!shift) Type("\t", 0);
                    return true;
                default: return false;
            }
        }

        bool Go(Key key, bool extend)
        {
            var (i, at) = doc.Locate(caret); var (a, b) = Selection; var text = doc.Paras[i].Text; int start = caret - at; Ready();
            var (line, y) = LineAt(lines[i], at, lineEnd); int first = line.FirstTextSourceIndex, last = first + line.Length - line.NewLineLength;
            switch (key)
            {
                case Key.Left: { int to = !extend && a < b ? a : at > 0 ? start + RichDoc.Previous(text, at) : Math.Max(0, caret - 1); Select(extend ? anchor : to, to); break; }
                case Key.Right: { int to = !extend && a < b ? b : at < text.Length ? start + RichDoc.Next(text, at) : Math.Min(doc.Length, caret + 1); Select(extend ? anchor : to, to); break; }
                case Key.Home: Select(extend ? anchor : start + first, start + first); break;
                case Key.End: Select(extend ? anchor : start + last, start + last, line != lines[i].Text.TextLines[^1] && line.NewLineLength == 0); break;
                default:
                    var all = lines[i].Text.TextLines; int n = 0; while (all[n] != line) n++;
                    double x = double.IsNaN(goalX) ? CaretRect.X + 0.5 : goalX; int pos; bool end = false;
                    if (key == Key.Up ? n > 0 : n + 1 < all.Count) (pos, end) = At(i, all[key == Key.Up ? n - 1 : n + 1], x);
                    else if (key == Key.Up ? i > 0 : i + 1 < lines.Length) (pos, end) = key == Key.Up ? At(i - 1, lines[i - 1].Text.TextLines[^1], x) : At(i + 1, lines[i + 1].Text.TextLines[0], x);
                    else pos = key == Key.Up ? 0 : doc.Length;
                    Select(extend ? anchor : pos, pos, end, true); goalX = x; break;
            }
            return true;
        }

        // =============== clipboard (plain text only, like the Windows version)

        public async Task Copy() { var (a, b) = Selection; if (a < b && TopLevel.GetTopLevel(this)?.Clipboard is { } c) try { await c.SetTextAsync(doc.TextBetween(a, b)); } catch (Exception e) when (e is not OutOfMemoryException) { } }

        public async Task Cut() { if (IsReadOnly) return; var copy = Copy(); RemoveSelection(); await copy; }

        public async Task Paste()
        {
            if (IsReadOnly || TopLevel.GetTopLevel(this)?.Clipboard is not { } c) return;
            string t = null; try { t = await c.TryGetTextAsync(); } catch (Exception e) when (e is not OutOfMemoryException) { }
            if (!string.IsNullOrEmpty(t)) Type(t, 0);
        }

        // =============== mouse

        int dragBy; (int a, int b) dragFrom;      // 1 = characters, 2 = words, 3 = paragraphs; what the drag started on

        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            base.OnPointerPressed(e); if (e.Handled || IsReadOnly || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
            e.Handled = true; Focus(); ime.Reset();
            var (pos, end) = HitTest(e.GetPosition(this)); dragBy = (e.ClickCount - 1) % 3 + 1; bool extend = e.KeyModifiers.HasFlag(KeyModifiers.Shift) && dragBy == 1;
            dragFrom = extend ? (anchor, anchor) : Unit(pos); Select(dragFrom.a, extend ? pos : dragFrom.b, end); e.Pointer.Capture(this);
        }

        protected override void OnPointerMoved(PointerEventArgs e)
        {
            base.OnPointerMoved(e); if (dragBy == 0 || e.Pointer.Captured != this) return;
            var (pos, end) = HitTest(e.GetPosition(this)); var u = Unit(pos); e.Handled = true;
            if (u.a < dragFrom.a) Select(dragFrom.b, u.a); else Select(dragFrom.a, Math.Max(u.b, dragFrom.b), end);
        }

        protected override void OnPointerReleased(PointerReleasedEventArgs e) { base.OnPointerReleased(e); if (dragBy == 0) return; dragBy = 0; e.Pointer.Capture(null); e.Handled = true; }

        protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e) { base.OnPointerCaptureLost(e); dragBy = 0; }

        (int a, int b) Unit(int pos) { if (dragBy < 2) return (pos, pos); if (dragBy == 2) return WordAt(doc.Flat, pos); var (i, at) = doc.Locate(pos); return (pos - at, pos - at + doc.Paras[i].Length); }

        // =============== input methods (accents, emoji picker, Chinese…)

        void SetPreedit(string text, int? at)
        {
            text ??= ""; if (text.Length == 0 && preedit.Length == 0) return;
            if (text.Length > 0 && IsReadOnly) return;
            if (text.Length > 0 && preedit.Length == 0) { var style = pending ?? doc.StyleAt(Selection.a + (anchor != caret ? 1 : 0)); if (RemoveSelection()) pending = style; }   // it takes the place of the selection
            preedit = text; preeditCaret = Math.Clamp(at ?? text.Length, 0, text.Length); lines = null; InvalidateMeasure(); Blink(); ime.CaretMoved();
        }

        sealed class ImeClient(RichEditor ed) : TextInputMethodClient
        {
            public override Visual TextViewVisual => ed;
            public override bool SupportsPreedit => true;
            public override bool SupportsSurroundingText => true;
            public override string SurroundingText => ed.doc.Flat;
            public override Rect CursorRectangle => ed.CaretRect;
            public override TextSelection Selection { get => new(ed.anchor, ed.caret); set => ed.Select(value.Start, value.End); }
            public override void SetPreeditText(string text) => ed.SetPreedit(text, null);
            public override void SetPreeditText(string text, int? at) => ed.SetPreedit(text, at);

            public override void ExecuteContextMenuAction(ContextMenuAction action)
            {
                switch (action) { case ContextMenuAction.Copy: _ = ed.Copy(); break; case ContextMenuAction.Cut: _ = ed.Cut(); break; case ContextMenuAction.Paste: _ = ed.Paste(); break; case ContextMenuAction.SelectAll: ed.SelectAll(); break; }
            }

            public void TextChanged() => RaiseSurroundingTextChanged();
            public void CaretMoved() { if (!ed.IsFocused || ed.IsReadOnly) return; RaiseCursorRectangleChanged(); if (ed.preedit.Length == 0) RaiseSelectionChanged(); }
            public void Reset() { ed.SetPreedit(null, null); RequestReset(); }
        }
    }
}
