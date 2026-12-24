namespace Scrapbook.Board;

/// <summary>
/// Writing straight on the page: text without a card, line by line on the page's own lines.
/// It is stored as a note with <see cref="Item.Style"/> "text" and not as a kind of its own: versions up to 0.0.6 cannot read a
/// notebook with a kind they don't know, but they show such a text as an ordinary note and keep the style when they save.
/// </summary>
public static class PageText
{
    /// <summary>Height of one row: the distance of the lines on ruled paper.</summary>
    public const double Row = PatternLayer.Step;
    public const double Size = 18, MinW = 280, MaxW = 760;
    /// <summary>How far the text stands above the ruled line.</summary>
    public const double Above = 5;

    /// <summary>Rows that a line of this font size takes.</summary>
    public static int Rows(double size) => Math.Max(1, (int)Math.Ceiling(size * 1.15 / Row));
}

public sealed partial class BoardView
{
    NoteCard Writing => Editing is NoteCard { Plain: true } n ? n : null;
    bool Ruled => Look.Paper(Page) is "lines" or "grid";

    /// <summary>
    /// Starts writing: at the clicked spot, or without one on the first free lines in view. As long as nothing is typed,
    /// a click elsewhere on the page moves the caret there (see OnPreviewDown).
    /// </summary>
    public NoteCard Write(Point? at = null)
    {
        SetTool(Tool.Select);
        EndEdit();
        HideGhost();
        var v = (NoteCard)AddItem(PlannedText(at), commit: false);
        UpdateLayout();
        v.Fresh = true;
        BeginEdit(v);
        return v;
    }

    /// <summary>The text item that <see cref="Write"/> adds.</summary>
    Item PlannedText(Point? at)
    {
        double row = PageText.Row;
        var tl = ToWorld(new Point(110, 72)); var br = ToWorld(new Point(ActualWidth - 30, ActualHeight - 90));
        double x, y;
        if (at is Point p)
        {
            // the left edges of other texts and the start of the page attract the new one
            x = p.X - 5;
            foreach (var edge in views.Values.OfType<NoteCard>().Where(c => c.Plain && c.It.Rot == 0).Select(c => c.It.X).Append(0).OrderBy(e => Math.Abs(e - x)).Take(1)) if (Math.Abs(edge - x) < 26) x = edge;
            y = Math.Floor(p.Y / row) * row;
        }
        else
        {
            x = tl.X <= 0 && br.X > PageText.MinW ? 0 : Math.Round(tl.X);
            var taken = views.Values.Where(c => c.It.Kind != Kind.Frame).Select(c => c.Bounds()).ToList();
            if (StampBounds() is { IsEmpty: false } st) taken.Add(st);
            double w = Math.Clamp(br.X - x, PageText.MinW, PageText.MaxW);
            bool Free(double top) { var r = new Rect(x, top, w, row * 3 - 1); return !taken.Any(t => t.IntersectsWith(r)); }
            double first = Math.Ceiling(tl.Y / row) * row;
            // writing goes on below what is in view (one line free), else in a gap
            var seen = taken.Where(t => t.Bottom > tl.Y && t.Top < br.Y && t.Right > x && t.Left < x + w).ToList();
            y = seen.Count == 0 ? first : Math.Max(first, (Math.Ceiling((seen.Max(t => t.Bottom) - 2) / row) + 1) * row);
            if (y + 3 * row > br.Y || !Free(y)) for (y = first; y + 3 * row <= br.Y && !Free(y);) y += row;
            if (!Free(y)) y = Math.Ceiling((taken.Max(t => t.Bottom) + 8) / row) * row;   // no room in view: below everything
        }
        // up to the edge of the view, but not over a card that stands beside the first line
        double right = br.X;
        foreach (var c in views.Values.Where(c => c.It.Kind != Kind.Frame))
        {
            var b = c.Bounds();
            if (b.Left - 16 >= x + PageText.MinW && b.Top < y + row && b.Bottom > y) right = Math.Min(right, b.Left - 16);
        }
        return new Item
        {
            Kind = Kind.Note, Style = Item.TextStyle, X = Math.Round(x, 1) + 0.0, Y = y + 0.0, W = Math.Round(Math.Clamp(right - x, PageText.MinW, PageText.MaxW)), H = row,
            Color = "paper", FontSize = PageText.Size, Text = ""
        };
    }

    // =============================================================== while writing
    System.Windows.Threading.DispatcherTimer draftTimer;

    /// <summary>The text or its formatting changed: a short pause then saves it, so that a long text is never only on the screen.</summary>
    public void TextEdited(NoteCard v)
    {
        v.Fresh = false;
        draftTimer ??= new System.Windows.Threading.DispatcherTimer(TimeSpan.FromMilliseconds(1200), System.Windows.Threading.DispatcherPriority.Background, (s, e) => { draftTimer.Stop(); SaveDraft(); }, Dispatcher);
        draftTimer.Stop(); draftTimer.Start();
        UpdateUndo?.Invoke();
    }

    /// <summary>The main window's undo and redo buttons.</summary>
    public event Action UpdateUndo;

    /// <summary>Writes the text that is being typed into the notebook. Each pause is also an undo step of the page.</summary>
    public void SaveDraft()
    {
        if (Writing is not { } v || !v.SaveDraft()) return;
        v.It.Modified = DateTime.Now;
        Commit();
    }

    /// <summary>The caret moved: keeps it in view, below the toolbar and above the bottom edge.</summary>
    public void FollowCaret(NoteCard v)
    {
        Dispatcher.BeginInvoke(() =>
        {
            if (Editing != v || v.CaretBox is not { IsEmpty: false } r) return;
            // while the mouse selects, only at the very edge: a click must not move the page under the pointer
            bool mouse = Mouse.LeftButton == MouseButtonState.Pressed;
            var a = ToScreen(r.TopLeft); var b = ToScreen(r.BottomRight);
            double top = mouse ? 2 : 70, bottom = ActualHeight - (mouse ? 2 : 70), left = mouse ? 2 : 80, right = ActualWidth - (mouse ? 2 : 24);
            double dx = a.X < left ? left - a.X : b.X > right ? right - b.X : 0, dy = a.Y < top ? top - a.Y : b.Y > bottom ? bottom - b.Y : 0;
            if (dx != 0 || dy != 0) SetView(Z, OX + dx, OY + dy);
        }, System.Windows.Threading.DispatcherPriority.Background);
    }

    /// <summary>One screen up or down for the caret (Page Up / Page Down), in world units.</summary>
    public double PageOfText => Math.Max(PageText.Row, ActualHeight / Z - 5 * PageText.Row);
}
