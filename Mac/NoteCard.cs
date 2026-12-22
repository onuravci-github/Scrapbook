using SPath = System.Windows.Shapes.Path;
using Scrapbook.Rich;

namespace Scrapbook.Board;

/// <summary>Sticky note on a Mac: the same rich text (WPF's own format in the file), shown and edited by <see cref="RichEditor"/>.</summary>
public sealed class NoteCard : CardView
{
    RichEditor rt;
    SPath fold;
    string loaded;

    public NoteCard(BoardView b, Item it) : base(b, it) { }
    public override bool FixedHeight => false;
    public override bool CanEdit => true;
    public override double MinW => 110;
    public override double MinH => 60;
    public RichEditor Editor => rt;

    protected override void Build()
    {
        body.CornerRadius = new CornerRadius(3);
        body.Padding = new Thickness(16, 14, 16, 16);
        rt = new RichEditor { IsReadOnly = true, IsHitTestVisible = false, FontSize = 15, FontFamily = MacFonts.Page };
        rt.PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape) { e.Handled = true; B.EndEdit(); } };
        rt.TextChanged += () => { if (Editing) B.CardLayoutChanged(this); };
        rt.SelectionChanged += () => { if (Editing) SelectionFontChanged?.Invoke(); };
        var menu = new ContextMenu();
        foreach (var (key, act) in new (string, Func<Task>)[] { ("mac.cut", rt.Cut), ("ctx.copy", rt.Copy), ("ctx.paste", rt.Paste) })
        {
            var mi = new MenuItem { Header = Loc.T(key) }; mi.Click += (s, e) => _ = act();
            menu.Items.Add(mi);
        }
        rt.ContextMenu = menu;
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
        if (!Editing && loaded != Content) { loaded = Content; rt.Load(It.Rich, It.Text ?? ""); }
    }

    string Content => (It.Rich ?? "") + "|" + It.Text;

    public override void BeginEdit(Point? world)
    {
        if (Editing) return;
        Editing = true;
        rt.IsReadOnly = false;
        rt.IsHitTestVisible = true;
        rt.Focus();
        rt.SetCaretFromPoint(world is Point w ? (Avalonia.Point)U.Map(B.World, w, rt) : null);
    }

    public override bool EndEdit()
    {
        if (!Editing) return false;
        Editing = false;
        rt.ClearSelection();
        rt.IsReadOnly = true;
        rt.IsHitTestVisible = false;
        return SaveDoc();
    }

    /// <summary>Writes the text back. A note that was only looked at keeps its original text form, byte for byte.</summary>
    public bool SaveDoc()
    {
        if (!rt.Dirty) return false;
        string text = rt.PlainText, rich = rt.Rich;
        bool changed = text != (It.Text ?? "") || rich != It.Rich;
        It.Text = text;
        It.Rich = rich;
        loaded = Content;
        // #tags in the text are added to the card's tags
        foreach (var t in Txt.HashTags(text))
            if (!It.Tags.Contains(t, StringComparer.OrdinalIgnoreCase)) { It.Tags.Add(t); changed = true; }
        return changed;
    }

    /// <summary>Raised when the caret/selection moves while editing (the toolbar's size box follows it).</summary>
    public event Action SelectionFontChanged;

    /// <summary>Font size of the selection (NaN when it mixes sizes).</summary>
    public double SelectionFontSize => rt.SelectionFontSize;

    public void Format(string cmd, object arg = null)
    {
        if (!Editing) BeginEdit(null);
        rt.Format(cmd, arg);
        rt.Focus();
        SelectionFontChanged?.Invoke();
    }
}
