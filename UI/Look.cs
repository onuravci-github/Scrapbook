namespace Scrapbook.UI;

/// <summary>A page's effective look: its own choice, otherwise the theme's.</summary>
public static class Look
{
    public static string Bg(Page p) => p?.Bg ?? Theme.Current.Bg;
    public static string Paper(Page p) => p?.Paper ?? Theme.Current.Paper;
    public static bool Spiral(Page p) => false;   // spiral binding removed (user did not want it)
    public static Backdrop Backdrop(Page p) => UI.Backdrop.Get(Bg(p));
}
