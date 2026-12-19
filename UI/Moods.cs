using System.Windows.Shapes;
using SPath = System.Windows.Shapes.Path;

namespace Scrapbook.UI;

/// <summary>Diary mood faces (vector, colored).</summary>
public static class Moods
{
    public record Mood(string Id, string Key, string Color, string Mouth, string Eyes)
    {
        public string Name => Loc.T("mood." + Key);
    }

    // NOTE: Id (first argument) is stored in user data (Page.Mood). Do not rename;
    // ids from the older Defter app are converted on load (LegacyNames).
    public static readonly Mood[] All =
    {
        new("great", "great", "#F7C531", "M7,13.5 C8.5,17.5 15.5,17.5 17,13.5 Z", "open"),
        new("good", "good", "#8FD16F", "M8,14.5 C9.5,16.5 14.5,16.5 16,14.5", "dot"),
        new("soSo", "soSo", "#9DB7D9", "M8.5,15.5 H15.5", "dot"),
        new("tired", "tired", "#B9A6E0", "M9,15.8 C10.5,15 13.5,15 15,15.8", "closed"),
        new("sad", "sad", "#7FA7E8", "M8,16.5 C9.5,14 14.5,14 16,16.5", "dot"),
        new("angry", "angry", "#F08268", "M8,16.5 C9.5,14.5 14.5,14.5 16,16.5", "angry"),
        new("loved", "loved", "#F59AB6", "M8,14 C9.5,17 14.5,17 16,14", "heart"),
    };

    public static Mood Get(string id) => All.FirstOrDefault(m => m.Id == id);

    public static FrameworkElement Face(string id, double size)
    {
        var m = Get(id);
        var cv = new Canvas { Width = 24, Height = 24 };
        if (m == null)
        {
            var e0 = new Ellipse { Width = 20, Height = 20, Stroke = Pal.Br("#888888"), StrokeThickness = 1.4, StrokeDashArray = { 2, 2 } };
            Canvas.SetLeft(e0, 2); Canvas.SetTop(e0, 2); cv.Children.Add(e0);
            return new Viewbox { Width = size, Height = size, Child = cv };
        }
        var ink = Pal.Br("#3A2A1A");
        var face = new Ellipse { Width = 21, Height = 21, Fill = Pal.Br(m.Color), Stroke = Pal.Br("#33000000"), StrokeThickness = 0.8 };
        Canvas.SetLeft(face, 1.5); Canvas.SetTop(face, 1.5);
        cv.Children.Add(face);
        cv.Children.Add(new Ellipse { Width = 9, Height = 5, Fill = Pal.Br("#55FFFFFF") }.At(5, 4));
        switch (m.Eyes)
        {
            case "closed":
                cv.Children.Add(new SPath { Data = Geometry.Parse("M7.5,10 C8.5,11 10,11 10.5,10 M13.5,10 C14,11 15.5,11 16.5,10"), Stroke = ink, StrokeThickness = 1.3, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
                break;
            case "heart":
                cv.Children.Add(new SPath { Data = Geometry.Parse("M9,11.5 L7.2,9.8 A1,1 0 0 1 9,8.6 A1,1 0 0 1 10.8,9.8 Z M15,11.5 L13.2,9.8 A1,1 0 0 1 15,8.6 A1,1 0 0 1 16.8,9.8 Z"), Fill = Pal.Br("#D6336C") });
                break;
            case "angry":
                cv.Children.Add(new SPath { Data = Geometry.Parse("M7.5,8.2 L10.5,9.6 M16.5,8.2 L13.5,9.6"), Stroke = ink, StrokeThickness = 1.3, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
                cv.Children.Add(new Ellipse { Width = 2.2, Height = 2.2, Fill = ink }.At(8, 10.4));
                cv.Children.Add(new Ellipse { Width = 2.2, Height = 2.2, Fill = ink }.At(13.8, 10.4));
                break;
            case "open":
                cv.Children.Add(new SPath { Data = Geometry.Parse("M7.5,10.5 C8.2,8.6 9.8,8.6 10.5,10.5 M13.5,10.5 C14.2,8.6 15.8,8.6 16.5,10.5"), Stroke = ink, StrokeThickness = 1.4, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
                break;
            default:
                cv.Children.Add(new Ellipse { Width = 2.4, Height = 2.6, Fill = ink }.At(7.9, 9));
                cv.Children.Add(new Ellipse { Width = 2.4, Height = 2.6, Fill = ink }.At(13.7, 9));
                break;
        }
        var mouth = new SPath { Data = Geometry.Parse(m.Mouth), Stroke = ink, StrokeThickness = 1.4, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round };
        if (m.Mouth.EndsWith("Z")) mouth.Fill = Pal.Br("#7A2E1E");
        cv.Children.Add(mouth);
        return new Viewbox { Width = size, Height = size, Child = cv, IsHitTestVisible = false };
    }

    static UIElement At(this FrameworkElement e, double x, double y) { Canvas.SetLeft(e, x); Canvas.SetTop(e, y); return e; }
}
