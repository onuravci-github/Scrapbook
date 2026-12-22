using SPath = System.Windows.Shapes.Path;
using System.Windows.Documents;

namespace Scrapbook.Board;

/// <summary>Sticky note: rich text (bold, italic, lists, color...).</summary>
public sealed class NoteCard : CardView
{
    RichTextBox rt;
    SPath fold;
    string loaded;

    public NoteCard(BoardView b, Item it) : base(b, it) { }
    public override bool FixedHeight => false;
    public override bool CanEdit => true;
    public override double MinW => 110;
    public override double MinH => 60;
    public RichTextBox Editor => rt;

    protected override void Build()
    {
        body.CornerRadius = new CornerRadius(3);
        body.Padding = new Thickness(16, 14, 16, 16);
        rt = new RichTextBox
        {
            Background = Brushes.Transparent, BorderThickness = new Thickness(0), IsReadOnly = true, IsHitTestVisible = false,
            AcceptsTab = true, Padding = new Thickness(0), FontSize = 15, FontFamily = U.Ui, IsDocumentEnabled = false,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, SpellCheck = { IsEnabled = false }
        };
        rt.Document.PagePadding = new Thickness(0);
        var ps = new Style(typeof(Paragraph));
        ps.Setters.Add(new Setter(Block.MarginProperty, new Thickness(0, 0, 0, 5)));
        rt.Resources.Add(typeof(Paragraph), ps);
        var ls = new Style(typeof(List));
        ls.Setters.Add(new Setter(Block.MarginProperty, new Thickness(0, 0, 0, 5)));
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
        rt.TextChanged += (s, e) => { if (Editing) B.CardLayoutChanged(this); };
        rt.SelectionChanged += (s, e) => { if (Editing) SelectionFontChanged?.Invoke(); };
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
        body.Background = Pal.Br(sw.Fill);
        rt.Foreground = Pal.Br(sw.Ink);
        rt.CaretBrush = Pal.Br(sw.Ink);
        rt.SelectionBrush = Pal.Br(sw.Accent);
        bool hand = It.Font == "hand";
        rt.FontFamily = hand ? U.Hand : U.Body;
        rt.FontSize = (It.FontSize > 0 ? It.FontSize : hand ? 18 : 15) * (hand ? U.HandK : U.BodyK);
        fold.Visibility = It.Color == "dark" ? Visibility.Collapsed : Visibility.Visible;
        if (!Editing && loaded != (It.Rich ?? "") + "|" + It.Text) LoadDoc();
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
                using var ms = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(It.Rich));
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

    public bool SaveDoc()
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
        }
        bool changed = text != (It.Text ?? "") || rich != It.Rich;
        It.Text = text;
        It.Rich = rich;
        loaded = (It.Rich ?? "") + "|" + It.Text;
        // #tags in the text are added to the card's tags
        foreach (var t in Txt.HashTags(text))
            if (!It.Tags.Contains(t, StringComparer.OrdinalIgnoreCase)) { It.Tags.Add(t); changed = true; }
        return changed;
    }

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
            case "color": sel.ApplyPropertyValue(TextElement.ForegroundProperty, arg == null ? Pal.Ink(It.Color) : Pal.Br((string)arg)); break;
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
}
