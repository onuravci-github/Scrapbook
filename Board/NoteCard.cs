using SPath = System.Windows.Shapes.Path;
using System.Windows.Documents;

namespace Scrapbook.Board;

/// <summary>Sticky note: rich text (bold, italic, lists, color...). With <see cref="Plain"/> the same text without a card, written on the lines of the page.</summary>
public sealed class NoteCard : CardView
{
    RichTextBox rt;
    SPath fold;
    string loaded;

    public NoteCard(BoardView b, Item it) : base(b, it) { }
    public override bool FixedHeight => false;
    public override bool CanEdit => true;
    public override double MinW => 110;
    public override double MinH => Plain ? PageText.Row : 60;
    public bool Plain => It.IsText;
    /// <summary>A new text in which nothing was typed yet.</summary>
    public bool Fresh;
    public override bool SizeToText => Plain;
    protected override bool HasShadow => !Plain;
    public RichTextBox Editor => rt;

    protected override void Build()
    {
        if (!Plain)
        {
            body.CornerRadius = new CornerRadius(3);
            body.Padding = new Thickness(16, 14, 16, 16);
        }
        rt = new RichTextBox
        {
            Background = Brushes.Transparent, BorderThickness = new Thickness(0), IsReadOnly = true, IsHitTestVisible = false,
            AcceptsTab = true, Padding = new Thickness(0), FontSize = 15, FontFamily = U.Ui, IsDocumentEnabled = false,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, SpellCheck = { IsEnabled = false }
        };
        rt.Document.PagePadding = new Thickness(0);
        var ps = new Style(typeof(Paragraph));
        ps.Setters.Add(new Setter(Block.MarginProperty, new Thickness(0, 0, 0, Plain ? 0 : 5)));
        if (Plain)
        {
            // every line as high as the rows of the page; larger text takes two or three (Tag, see FitRows)
            ps.Setters.Add(new Setter(Block.LineStackingStrategyProperty, LineStackingStrategy.BlockLineHeight));
            ps.Setters.Add(new Setter(Block.LineHeightProperty, PageText.Row));
            for (int n = 2; n <= PageText.Rows(MaxFont * 1.5); n++) ps.Triggers.Add(new Trigger { Property = FrameworkContentElement.TagProperty, Value = n, Setters = { new Setter(Block.LineHeightProperty, n * PageText.Row) } });
        }
        rt.Resources.Add(typeof(Paragraph), ps);
        var ls = new Style(typeof(List));
        ls.Setters.Add(new Setter(Block.MarginProperty, new Thickness(0, 0, 0, Plain ? 0 : 5)));
        ls.Setters.Add(new Setter(List.PaddingProperty, new Thickness(22, 0, 0, 0)));
        rt.Resources.Add(typeof(List), ls);
        DataObject.AddPastingHandler(rt, (s, e) =>
        {
            if (e.DataObject.GetDataPresent(DataFormats.UnicodeText))
            {
                var t = (string)e.DataObject.GetData(DataFormats.UnicodeText);
                var d = new DataObject();
                d.SetData(DataFormats.UnicodeText, t);
                e.DataObject = d;
            }
            else e.CancelCommand();
        });
        rt.PreviewKeyDown += Rt_PreviewKeyDown;
        rt.TextChanged += (s, e) =>
        {
            if (Plain) FitRows();
            if (!Editing) return;
            B.CardLayoutChanged(this);
            if (Plain) { B.TextEdited(this); B.FollowCaret(this); }
        };
        rt.SelectionChanged += (s, e) => { if (Editing) { SelectionFontChanged?.Invoke(); if (Plain) B.FollowCaret(this); } };
        body.Child = rt;
        fold = new SPath
        {
            Data = Geometry.Parse("M0,20 L20,0 L20,20 Z"), Width = 20, Height = 20, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom,
            Fill = Pal.Br("#1A000000"), IsHitTestVisible = false
        };
        Children.Add(fold);
    }

    public override void Refresh()
    {
        var sw = Pal.Get(It.Color);
        body.Background = Plain ? Brushes.Transparent : Pal.Br(sw.Fill);
        rt.Foreground = Plain ? PageInk : Pal.Br(sw.Ink);
        rt.CaretBrush = rt.Foreground;
        rt.SelectionBrush = Pal.Br(sw.Accent);
        bool hand = It.Font == "hand";
        rt.FontFamily = hand ? U.Hand : U.Body;
        rt.FontSize = (It.FontSize > 0 ? It.FontSize : hand ? 18 : 15) * (hand ? U.HandK : U.BodyK);
        fold.Visibility = It.Color == "dark" || Plain ? Visibility.Collapsed : Visibility.Visible;
        // the letters stand just above the ruled line, whatever the font
        if (Plain) { rt.Margin = new Thickness(0, Math.Round(PageText.Row * (1 - rt.FontFamily.Baseline / rt.FontFamily.LineSpacing) - PageText.Above), 0, 0); body.Margin = new Thickness(0, 0, 0, -rt.Margin.Top); }
        if (!Editing && loaded != (It.Rich ?? "") + "|" + It.Text) LoadDoc();
        if (Plain) FitRows();
    }

    void LoadDoc()
    {
        loaded = (It.Rich ?? "") + "|" + It.Text;
        var doc = rt.Document;
        doc.Blocks.Clear();
        if (!string.IsNullOrEmpty(It.Rich))
        {
            try
            {
                var tr = new TextRange(doc.ContentStart, doc.ContentEnd);
                using var ms = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(Plain ? Follow(It.Rich) : It.Rich));
                tr.Load(ms, DataFormats.Xaml);
                return;
            }
            catch (Exception e) { Store.Log("note failed to load: " + e.Message); doc.Blocks.Clear(); }
        }
        foreach (var line in (It.Text ?? "").Replace("\r", "").Split('\n'))
            doc.Blocks.Add(new Paragraph(new Run(line)));
    }

    public override void BeginEdit(Point? world)
    {
        if (Editing) return;
        Editing = true;
        rt.IsReadOnly = false;
        rt.IsHitTestVisible = true;
        if (Plain) { rt.IsUndoEnabled = false; rt.IsUndoEnabled = true; }   // loading the text is not a step to take back
        rt.Focus();
        Keyboard.Focus(rt);
        TextPointer pos = null;
        if (world is Point w)
        {
            var local = B.World.TranslatePoint(w, rt);
            pos = rt.GetPositionFromPoint(local, true);
        }
        rt.CaretPosition = pos ?? rt.Document.ContentEnd;
    }

    public override bool EndEdit()
    {
        if (!Editing) return false;
        Editing = false;
        rt.IsReadOnly = true;
        rt.IsHitTestVisible = false;
        rt.Selection.Select(rt.Document.ContentStart, rt.Document.ContentStart);
        return SaveDoc();
    }

    /// <summary>Stores what is typed so far (false when there is nothing new).</summary>
    public bool SaveDraft() => Editing && !string.IsNullOrWhiteSpace(new TextRange(rt.Document.ContentStart, rt.Document.ContentEnd).Text) && SaveDoc(tags: false);

    public bool SaveDoc(bool tags = true)
    {
        var doc = rt.Document;
        var tr = new TextRange(doc.ContentStart, doc.ContentEnd);
        var text = tr.Text.TrimEnd('\r', '\n').Replace("\r\n", "\n");
        bool plain = IsPlain(doc);
        string rich = null;
        if (!plain)
        {
            using var ms = new MemoryStream();
            tr.Save(ms, DataFormats.Xaml);
            rich = System.Text.Encoding.UTF8.GetString(ms.ToArray());
            if (Plain) rich = Follow(rich);
        }
        if (Plain && ActualHeight > 0) It.H = Math.Round(ActualHeight, 1);
        bool changed = text != (It.Text ?? "") || rich != It.Rich;
        It.Text = text;
        It.Rich = rich;
        loaded = (It.Rich ?? "") + "|" + It.Text;
        // #tags in the text are added to the card's tags
        if (tags) foreach (var t in Txt.HashTags(text))
            if (!It.Tags.Contains(t, StringComparer.OrdinalIgnoreCase)) { It.Tags.Add(t); changed = true; }
        return changed;
    }

    // =============== written on the page

    /// <summary>Ink that can be read on the page; another color of the palette takes its strong tone.</summary>
    Brush PageInk => It.Color is "paper" or "gray" or "dark" or null ? InkOnDesk : Pal.Br(B.IsDarkBg ? Pal.Get(It.Color).Fill : Pal.Get(It.Color).Accent);

    static readonly System.Text.RegularExpressions.Regex Tags = new("<[^>]*>", System.Text.RegularExpressions.RegexOptions.Compiled),
        RowAttrs = new(" (LineHeight|LineStackingStrategy)=\"[^\"]*\"| Margin=\"0,0,0,[05]\"", System.Text.RegularExpressions.RegexOptions.Compiled),
        RootAttrs = new(" (Foreground|FontSize|FontFamily)=\"[^\"]*\"", System.Text.RegularExpressions.RegexOptions.Compiled);

    /// <summary>
    /// The saved text without the row heights and without the ink, size and font of the whole: these follow the page (dark or light)
    /// and the item. An older version, which shows the text as a note, then uses its own as well.
    /// </summary>
    public static string Follow(string xaml)
    {
        bool root = true;
        return Tags.Replace(xaml, m => { var t = RowAttrs.Replace(m.Value, ""); if (root) { t = RootAttrs.Replace(t, ""); root = false; } return t; });
    }

    /// <summary>Gives every paragraph as many rows as its largest letters need. (Tag is no text property: undo does not see it.)</summary>
    void FitRows()
    {
        double own = rt.FontSize;
        void Fit(BlockCollection blocks)
        {
            foreach (var b in blocks)
                if (b is Paragraph p)
                {
                    double max = p.Inlines.FirstInline == null ? p.FontSize : 0;
                    foreach (var i in p.Inlines) max = Math.Max(max, i is Span s ? s.Inlines.Select(x => x.FontSize).DefaultIfEmpty(s.FontSize).Max() : i.FontSize);
                    int n = PageText.Rows(max > 0 ? max : own);
                    if (n > 1) { if (!Equals(p.Tag, n)) p.Tag = n; } else if (p.Tag != null) p.Tag = null;
                }
                else if (b is List l) foreach (var it in l.ListItems) Fit(it.Blocks);
                else if (b is System.Windows.Documents.Section s) Fit(s.Blocks);
        }
        Fit(rt.Document.Blocks);
    }

    /// <summary>The caret in the board's coordinates.</summary>
    public Rect CaretBox
    {
        get
        {
            var r = rt.CaretPosition.GetCharacterRect(LogicalDirection.Forward);
            return r.IsEmpty || !rt.IsLoaded ? Rect.Empty : new Rect(rt.TranslatePoint(r.TopLeft, B.World), rt.TranslatePoint(r.BottomRight, B.World));
        }
    }

    /// <summary>How far below the top the first of the (folded) words stands.</summary>
    public double TopOf(string[] terms)
    {
        if (terms == null || terms.Length == 0) return 0;
        for (var at = rt.Document.ContentStart; at != null; at = at.GetNextContextPosition(LogicalDirection.Forward))
        {
            if (at.GetPointerContext(LogicalDirection.Forward) != TextPointerContext.Text) continue;
            int i = Txt.Fold(at.GetTextInRun(LogicalDirection.Forward)).IndexOf(terms[0], StringComparison.Ordinal);
            if (i >= 0) return Math.Max(0, at.GetPositionAtOffset(i).GetCharacterRect(LogicalDirection.Forward).Top);
        }
        return 0;
    }

    public bool CanUndoText => Editing && rt.CanUndo;
    public bool CanRedoText => Editing && rt.CanRedo;
    public void UndoText() { rt.Undo(); rt.Focus(); }
    public void RedoText() { rt.Redo(); rt.Focus(); }

    /// <summary>Without formatting, plain text is stored (smaller, more robust).</summary>
    static bool IsPlain(FlowDocument d)
    {
        foreach (var b in d.Blocks)
        {
            if (b is not Paragraph p) return false;
            if (p.FontSize != d.FontSize && p.ReadLocalValue(TextElement.FontSizeProperty) != DependencyProperty.UnsetValue) return false;
            foreach (var inl in p.Inlines)
            {
                if (inl is not Run r) return false;
                foreach (var dp in new DependencyProperty[] { TextElement.FontWeightProperty, TextElement.FontStyleProperty, TextElement.ForegroundProperty, TextElement.BackgroundProperty, TextElement.FontSizeProperty, Inline.TextDecorationsProperty, TextElement.FontFamilyProperty })
                    if (r.ReadLocalValue(dp) != DependencyProperty.UnsetValue) return false;
            }
        }
        return true;
    }

    void Rt_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) { e.Handled = true; B.EndEdit(); return; }
        if (Plain && e.Key is Key.PageUp or Key.PageDown && (Keyboard.Modifiers & ~ModifierKeys.Shift) == 0)
        {
            var r = rt.CaretPosition.GetCharacterRect(LogicalDirection.Forward);
            var to = rt.GetPositionFromPoint(new Point(r.X, r.Y + r.Height / 2 + (e.Key == Key.PageUp ? -1 : 1) * B.PageOfText), true);
            if (to != null) { if (Keyboard.Modifiers == ModifierKeys.Shift) rt.Selection.Select(rt.Selection.Start.CompareTo(rt.CaretPosition) == 0 ? rt.Selection.End : rt.Selection.Start, to); else rt.CaretPosition = to; }
            e.Handled = true;
            return;
        }
        // after a heading ("# ") the writing goes on in the normal size
        if (Plain && e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.None && rt.Selection.IsEmpty && rt.CaretPosition.Paragraph is { } head
            && head.ReadLocalValue(TextElement.FontSizeProperty) != DependencyProperty.UnsetValue && new TextRange(rt.CaretPosition, head.ContentEnd).Text.Length == 0)
        {
            rt.BeginChange();
            EditingCommands.EnterParagraphBreak.Execute(null, rt);
            if (rt.CaretPosition.Paragraph is { } next) { next.ClearValue(TextElement.FontSizeProperty); next.ClearValue(TextElement.FontWeightProperty); }
            rt.EndChange();
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Space && Keyboard.Modifiers == ModifierKeys.None)
        {
            // line-start shortcuts: "- " bullet, "1. " numbered, "# " heading
            var caret = rt.CaretPosition;
            var para = caret.Paragraph;
            if (para == null || para.Parent is ListItem) return;
            var before = new TextRange(para.ContentStart, caret).Text;
            if (before is "-" or "*" or "1." or "#" or "##")
            {
                new TextRange(para.ContentStart, caret).Text = "";
                if (before is "-" or "*") EditingCommands.ToggleBullets.Execute(null, rt);
                else if (before == "1.") EditingCommands.ToggleNumbering.Execute(null, rt);
                else { para.FontSize = before == "#" ? 24 : 19; para.FontWeight = FontWeights.Bold; }
                e.Handled = true;
            }
        }
    }

    /// <summary>Raised when the caret/selection moves while editing (the toolbar's size box follows it).</summary>
    public event Action SelectionFontChanged;

    /// <summary>Font size of the selection (NaN when it mixes sizes).</summary>
    public double SelectionFontSize => rt.Selection.GetPropertyValue(TextElement.FontSizeProperty) is double d ? d : double.NaN;

    public const double MinFont = 8, MaxFont = 72;

    public void Format(string cmd, object arg = null)
    {
        if (!Editing) BeginEdit(null);
        var sel = rt.Selection;
        switch (cmd)
        {
            case "bold": EditingCommands.ToggleBold.Execute(null, rt); break;
            case "italic": EditingCommands.ToggleItalic.Execute(null, rt); break;
            case "underline": EditingCommands.ToggleUnderline.Execute(null, rt); break;
            case "strike":
                {
                    var cur = sel.GetPropertyValue(Inline.TextDecorationsProperty);
                    bool on = cur is TextDecorationCollection tdc && tdc.Any(d => d.Location == TextDecorationLocation.Strikethrough);
                    sel.ApplyPropertyValue(Inline.TextDecorationsProperty, on ? new TextDecorationCollection() : TextDecorations.Strikethrough);
                    break;
                }
            case "bullets": EditingCommands.ToggleBullets.Execute(null, rt); break;
            case "numbers": EditingCommands.ToggleNumbering.Execute(null, rt); break;
            case "color":
                rt.BeginChange();
                sel.ApplyPropertyValue(TextElement.ForegroundProperty, arg != null ? Pal.Br((string)arg) : Plain ? rt.Foreground : Pal.Ink(It.Color));
                if (arg == null && Plain) DropInk(sel, rt.Foreground);
                rt.EndChange();
                break;
            case "mark": sel.ApplyPropertyValue(TextElement.BackgroundProperty, arg == null ? null : Pal.Br((string)arg)); break;
            case "bigger":
            case "smaller":
                {
                    var v = sel.GetPropertyValue(TextElement.FontSizeProperty);
                    double s = v is double d ? d : rt.FontSize;
                    s = cmd == "bigger" ? Math.Min(MaxFont, s + 2) : Math.Max(MinFont, s - 2);
                    sel.ApplyPropertyValue(TextElement.FontSizeProperty, s);
                    break;
                }
            case "size":
                sel.ApplyPropertyValue(TextElement.FontSizeProperty, Math.Clamp(Convert.ToDouble(arg), MinFont, MaxFont));
                break;
        }
        rt.Focus();
        SelectionFontChanged?.Invoke();
    }

    /// <summary>The page's own ink is not a color of the letters: it changes with the page.</summary>
    static void DropInk(TextRange range, Brush ink)
    {
        for (var at = range.Start; at != null && at.CompareTo(range.End) <= 0; at = at.GetNextContextPosition(LogicalDirection.Forward))
            if (at.Parent is Run r && r.Foreground is SolidColorBrush b && ink is SolidColorBrush own && b.Color == own.Color) r.ClearValue(TextElement.ForegroundProperty);
    }
}
