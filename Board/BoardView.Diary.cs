using SPath = System.Windows.Shapes.Path;

namespace Scrapbook.Board;

public sealed partial class BoardView
{
    FrameworkElement stamp;

    /// <summary>Handwritten date at the top of the paper on diary pages (scrolls with the board).</summary>
    public void ApplyDiaryStamp()
    {
        if (stamp != null) World.Children.Remove(stamp);
        stamp = null;
        if (Page?.Day is not DateTime d) return;
        var ink = IsDarkBg ? Pal.Br("#F4F1EA") : Pal.Br("#2E3A59");
        var accent = Pal.Br(Theme.Current.Stamp);
        double k = U.HandK;
        var sp = new StackPanel { Orientation = Orientation.Horizontal, IsHitTestVisible = false };
        sp.Children.Add(new TextBlock { Text = d.Day.ToString(), FontFamily = U.Hand, FontSize = 96 * k, FontWeight = FontWeights.Bold, Foreground = accent, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, -10, 14, 0) });
        var right = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        right.Children.Add(new TextBlock { Text = Notebook.MonthName(d.Month) + " " + d.Year, FontFamily = U.Hand, FontSize = 34 * k, FontWeight = FontWeights.SemiBold, Foreground = ink });
        right.Children.Add(new TextBlock { Text = Notebook.DayName(d), FontFamily = U.Hand, FontSize = 26 * k, Foreground = ink, Opacity = 0.75 });
        sp.Children.Add(right);
        if (Page.Mood != null)
        {
            var f = Moods.Face(Page.Mood, 54);
            f.Margin = new Thickness(22, 0, 0, 0);
            f.VerticalAlignment = VerticalAlignment.Center;
            f.RenderTransform = new RotateTransform(-8);
            sp.Children.Add(f);
        }
        var g = new Grid { IsHitTestVisible = false };
        g.Children.Add(sp);
        // hand-drawn underline
        var line = new SPath
        {
            Data = Geometry.Parse("M0,8 C60,2 140,12 220,5 S360,9 420,4"), Stroke = accent, StrokeThickness = 3, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
            VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, -16), Opacity = 0.8, Stretch = Stretch.Fill, Height = 12
        };
        g.Children.Add(line);
        Canvas.SetLeft(g, 0);
        Canvas.SetTop(g, -170);
        Panel.SetZIndex(g, -2_000_000);
        stamp = g;
        World.Children.Add(g);
    }

    Rect StampBounds()
    {
        if (stamp == null) return Rect.Empty;
        stamp.UpdateLayout();
        return new Rect(0, -170, Math.Max(300, stamp.ActualWidth), Math.Max(100, stamp.ActualHeight + 20));
    }
}
