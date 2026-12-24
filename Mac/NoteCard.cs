using SPath = System.Windows.Shapes.Path;
using Scrapbook.Rich;

namespace Scrapbook.Board;

/// <summary>Sticky note on a Mac: the same rich text (WPF's own format in the file), shown and edited by <see cref="RichEditor"/>. With <see cref="Plain"/> without a card, written on the lines of the page.</summary>
public sealed class NoteCard : CardView
{
    RichEditor rt;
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
    public RichEditor Editor => rt;

    protected override void Build()
    {
        if (!Plain)
        {
            body.CornerRadius = new CornerRadius(3);
            body.Padding = new Thickness(16, 14, 16, 16);
        }
        rt = new RichEditor { IsReadOnly = true, IsHitTestVisible = false, FontSize = 15, FontFamily = MacFonts.Page, Row = Plain ? PageText.Row : 0 };
        rt.PreviewKeyDown += (s, e) =>
        {
            if (e.Key == Key.Escape) { e.Handled = true; B.EndEdit(); }
            else if (Plain && e.Key is Key.PageUp or Key.PageDown && (Keyboard.Modifiers & ~ModifierKeys.Shift) == 0) { e.Handled = true; rt.MoveBy(e.Key == Key.PageUp ? -B.PageOfText : B.PageOfText, Keyboard.Modifiers == ModifierKeys.Shift); }
        };
        rt.TextChanged += () => { if (!Editing) return; B.CardLayoutChanged(this); if (Plain) { B.TextEdited(this); B.FollowCaret(this); } };
        rt.SelectionChanged += () => { if (!Editing) return; SelectionFontChanged?.Invoke(); if (Plain) B.FollowCaret(this); };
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
        body.Background = Plain ? Brushes.Transparent : Pal.Br(sw.Fill);
        rt.Foreground = Plain ? PageInk : Pal.Br(sw.Ink);
        rt.CaretBrush = rt.Foreground;
        rt.SelectionBrush = Pal.Br(sw.Accent);
        bool hand = It.Font == "hand";
        rt.FontFamily = hand ? U.Hand : U.Body;
        rt.FontSize = (It.FontSize > 0 ? It.FontSize : hand ? 18 : 15) * (hand ? U.HandK : U.BodyK);
        fold.Visibility = It.Color == "dark" || Plain ? Visibility.Collapsed : Visibility.Visible;
        if (!Editing && loaded != Content) { loaded = Content; rt.Load(It.Rich, It.Text ?? ""); }
    }

    string Content => (It.Rich ?? "") + "|" + It.Text;

    public override void BeginEdit(Point? world)
    {
        if (Editing) return;
        Editing = true; drafted = false;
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

    bool drafted;

    /// <summary>Stores what is typed so far (false when there is nothing new).</summary>
    public bool SaveDraft() => Editing && !string.IsNullOrWhiteSpace(rt.PlainText) && SaveDoc(tags: false);

    // =============== written on the page

    /// <summary>Ink that can be read on the page; another color of the palette takes its strong tone.</summary>
    Brush PageInk => It.Color is "paper" or "gray" or "dark" or null ? InkOnDesk : Pal.Br(B.IsDarkBg ? Pal.Get(It.Color).Fill : Pal.Get(It.Color).Accent);

    /// <summary>The caret in the board's coordinates.</summary>
    public Rect CaretBox { get { var r = rt.CaretRect; return new Rect(U.Map(rt, new Point(r.X, r.Y), B.World), U.Map(rt, new Point(r.Right, r.Bottom), B.World)); } }

    /// <summary>How far below the top the first of the (folded) words stands.</summary>
    public double TopOf(string[] terms) => terms == null || terms.Length == 0 ? 0 : rt.TopOf(terms[0]);

    public bool CanUndoText => Editing && rt.CanUndo;
    public bool CanRedoText => Editing && rt.CanRedo;
    public void UndoText() { rt.Undo(); rt.Focus(); }
    public void RedoText() { rt.Redo(); rt.Focus(); }

    /// <summary>Writes the text back. A note that was only looked at keeps its original text form, byte for byte.</summary>
    public bool SaveDoc(bool tags = true)
    {
        if (Plain && ActualHeight > 0) It.H = Math.Round(ActualHeight, 1);
        if (!rt.Dirty && !drafted) return false;
        drafted |= !tags;
        string text = rt.PlainText, rich = rt.Rich;
        bool changed = text != (It.Text ?? "") || rich != It.Rich;
        It.Text = text;
        It.Rich = rich;
        loaded = Content;
        // #tags in the text are added to the card's tags
        if (tags) foreach (var t in Txt.HashTags(text))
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
