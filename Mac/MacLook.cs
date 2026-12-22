namespace Scrapbook.UI;

/// <summary>What only the Mac's interface needs: readable grey texts in every theme, line heights for the interface font.</summary>
public static class MacLook
{
    static double Light(Color c)
    {
        static double F(byte v) { double x = v / 255.0; return x <= 0.04045 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4); }
        return 0.2126 * F(c.R) + 0.7152 * F(c.G) + 0.0722 * F(c.B);
    }

    /// <summary>Contrast of two colours, 1 to 21 (WCAG).</summary>
    public static double Contrast(string a, string b)
    {
        double x = Light(U.Col(a)), y = Light(U.Col(b));
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    /// <summary>
    /// Small text needs a contrast of 4.5 on every surface it stands on. The second text colour of a theme is moved towards the first
    /// until it has that; the cover of "sky" is a darker blue, because even white was too faint on it.
    /// </summary>
    internal static void Tune(Theme[] all)
    {
        var sky = all.First(t => t.Id == "sky").C;
        (sky["Cover"], sky["Cover2"], sky["SideHover"], sky["SideSel"], sky["Stitch"]) = ("#3767A6", "#3F71B2", "#33609B", "#2A5389", "#86B0E4");
        foreach (var c in all.Select(t => t.C))
        {
            Lift(c, "Sub", "Ink", "Top", "Pop", "Field", "Hover", "Tint");
            Lift(c, "CoverSub", "CoverInk", "Cover", "Cover2", "SideHover", "SideSel");
        }
    }

    static void Lift(Dictionary<string, string> c, string text, string towards, params string[] on)
    {
        Color a = U.Col(c[text]), b = U.Col(c[towards]);
        for (int i = 0; i <= 20; i++)
        {
            byte M(byte x, byte y) => (byte)Math.Round(x + (y - x) * i / 20.0);
            var hex = $"#{M(a.R, b.R):X2}{M(a.G, b.G):X2}{M(a.B, b.B):X2}";
            c[text] = hex;
            if (on.All(k => Contrast(hex, c[k]) >= 4.5)) return;
        }
    }
}

/// <summary>
/// Line height for size and font: room for the dots of Ö, Ü and İ. The interface font gets a little more than on Windows, the plain
/// text of the cards exactly the line height of Segoe UI there. The handwriting fonts are taller and keep their own.
/// </summary>
public sealed class LineRoom : Avalonia.Data.Converters.IMultiValueConverter
{
    public static readonly LineRoom I = new();
    public object Convert(IList<object> v, Type t, object p, System.Globalization.CultureInfo c) => 
        v[0] is not double size || v[1] is not FontFamily f ? double.NaN : f.Name == U.Ui.Name ? Math.Round(size * 1.38) : f.Name == MacFonts.Page.Name ? size * 1.33 : double.NaN;
}
