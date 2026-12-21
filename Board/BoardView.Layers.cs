using System.Windows.Shapes;

namespace Scrapbook.Board;

/// <summary>
/// Layer rail: next to the selected card, one dot for each card that overlaps it.
/// The topmost dot = the frontmost card. Dragging the highlighted dot up/down moves the card to that layer live.
/// </summary>
public sealed partial class BoardView
{
    const double RailGap = 24;
    List<CardView> railOthers;      // stack excluding the selected card (front to back)
    double railTop;                 // screen y of the first dot
    int railIndex;                  // selected card's position in the stack (0 = frontmost)
    bool layerMoved;

    /// <summary>Cards overlapping the card (frames excluded), front to back; the card itself included.</summary>
    public List<CardView> StackOf(CardView v)
    {
        var b = v.Bounds();
        return views.Values.Where(o => o.It.Kind != Kind.Frame && (o == v || o.Bounds().IntersectsWith(b)))
            .OrderByDescending(o => o.It.Z).ToList();
    }

    void DrawRail(Brush acc)
    {
        if (Sel.Count != 1 || Editing != null) return;
        var v = Sel[0];
        if (v.It.Kind == Kind.Frame || !views.ContainsValue(v)) return;
        List<CardView> stack;
        if (mode == Mode.Layer && railOthers != null) { stack = railOthers.ToList(); stack.Insert(railIndex, v); }
        else stack = StackOf(v);
        if (stack.Count < 2) return;
        int me = stack.IndexOf(v);
        if (mode != Mode.Layer) railIndex = me;

        var r = SelScreenBounds();
        double x = Math.Min(r.Right + 22, ActualWidth - 30);
        double h = (stack.Count - 1) * RailGap;
        double cy = Math.Clamp(r.Y + r.Height / 2, h / 2 + 20, Math.Max(h / 2 + 20, ActualHeight - h / 2 - 80));
        railTop = cy - h / 2;

        // rail background
        var back = new Border
        {
            Width = 30, Height = h + 32, CornerRadius = new CornerRadius(15), Cursor = Cursors.SizeNS,
            ToolTip = Loc.T("layer.hint"),
            Effect = CardView.ShadowSoft, BorderThickness = new Thickness(1)
        };
        back.SetResourceReference(Border.BackgroundProperty, "C.Pop");
        back.SetResourceReference(Border.BorderBrushProperty, "C.PopLine");
        back.Opacity = 0.92;
        back.MouseLeftButtonDown += (s, e) => { e.Handled = true; BeginLayer(e.GetPosition(this).Y); };
        Canvas.SetLeft(back, x - 15); Canvas.SetTop(back, railTop - 16);
        overlay.Children.Add(back);

        for (int i = 0; i < stack.Count; i++)
        {
            var c = stack[i];
            double y = railTop + i * RailGap;
            FrameworkElement dot;
            if (c == v)
            {
                dot = new Border
                {
                    Width = 20, Height = 20, CornerRadius = new CornerRadius(10), Background = acc, BorderBrush = Brushes.White, BorderThickness = new Thickness(2.5),
                    Cursor = Cursors.SizeNS, Effect = CardView.ShadowSoft,
                    Child = new Ellipse { Width = 5, Height = 5, Fill = Brushes.White }
                };
            }
            else
            {
                var fill = c.It.Kind is Kind.Image or Kind.Video ? Pal.Br("#9AA3B2") : c.It.Kind == Kind.Ink ? Pal.Br(c.It.Strokes?.FirstOrDefault()?.C ?? "#555555")
                    : c.It.Kind == Kind.Shape ? new SolidColorBrush(Shapes.ColorOf(c.It)) : c.It.Kind == Kind.Sticker ? Pal.Br("#F2E6CF") : Pal.Fill(c.It.Color);
                dot = new Ellipse { Width = 12, Height = 12, Fill = fill, Stroke = Pal.Br("#66000000"), StrokeThickness = 1, Cursor = Cursors.Hand };
            }
            dot.ToolTip = c == v ? Loc.T("layer.thisCard") : c.It.KindName + (string.IsNullOrWhiteSpace(c.It.Summary()) ? "" : ": " + c.It.Summary());
            int idx = i;
            dot.MouseLeftButtonDown += (s, e) => { e.Handled = true; BeginLayer(e.GetPosition(this).Y); };
            Canvas.SetLeft(dot, x - dot.Width / 2); Canvas.SetTop(dot, y - dot.Height / 2);
            overlay.Children.Add(dot);
        }
    }

    void BeginLayer(double y)
    {
        if (Sel.Count != 1) return;
        var v = Sel[0];
        var stack = StackOf(v);
        railIndex = stack.IndexOf(v);
        stack.Remove(v);
        railOthers = stack;
        layerMoved = false;
        StartMode(Mode.Layer);
        Cursor = Cursors.SizeNS;
        LayerTo(y);
    }

    void LayerTo(double y)
    {
        if (Sel.Count != 1 || railOthers == null) return;
        int t = (int)Math.Round((y - railTop) / RailGap);
        t = Math.Clamp(t, 0, railOthers.Count);
        if (t == railIndex) return;
        railIndex = t;
        var v = Sel[0];
        // global order (back to front); put the card right in front of/behind its neighbor in the stack
        var order = Page.Items.Where(i => i.Kind != Kind.Frame).OrderBy(i => i.Z).ToList();
        order.Remove(v.It);
        if (t < railOthers.Count) order.Insert(order.IndexOf(railOthers[t].It) + 1, v.It);
        else order.Insert(order.IndexOf(railOthers[^1].It), v.It);
        for (int i = 0; i < order.Count; i++) { order[i].Z = i; ViewOf(order[i].Id)?.SyncPos(); }
        layerMoved = true;
        UpdateOverlay();
    }

    /// <summary>Test hook: move the card to position t in the stack using the rail.</summary>
    public void TestLayer(int t) { BeginLayer(railTop + railIndex * RailGap); LayerTo(railTop + t * RailGap); mode = Mode.None; ReleaseMouseCapture(); EndLayer(); UpdateOverlay(); }

    void EndLayer()
    {
        railOthers = null;
        if (layerMoved) Commit();
        layerMoved = false;
    }
}
