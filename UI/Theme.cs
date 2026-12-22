namespace Scrapbook.UI;

/// <summary>UI themes (sidebar = notebook cover). Colors are put into resources under "C.Name" keys.</summary>
public sealed class Theme
{
    public string Id, Key;                        // Id: stored value; Key: text (Loc) key
    public string Name => Loc.T("theme." + Key + ".name");
    public string Desc => Loc.T("theme." + Key + ".desc");
    public bool Dark;
    public Dictionary<string, string> C;
    // the notebook itself
    public string Bg = "cream", Paper = "lines";   // Bg: backdrop id (see Backdrop.All)
    public bool Spiral = true;
    public string HandName = "Ink Free", BodyName = "Segoe UI";
    public double HandScale = 1, BodyScale = 1;
    public double Warm, Sat = 1;                  // sepia / saturation applied to card colors
    public string Ring = "silver";                // spiral ring: silver | brass | gold
    public string Stamp = "#D9534F";              // diary date color
    public string Heading = "plain";              // style for new headings
#if MAC
    public FontFamily HandFont => hand ??= MacFonts.Hand(HandName);
    public FontFamily BodyFont => body ??= MacFonts.Body(BodyName);
#else
    public FontFamily HandFont => hand ??= new FontFamily(HandName + ", Ink Free, Segoe Print, Segoe UI");
    public FontFamily BodyFont => body ??= new FontFamily(BodyName + ", Segoe UI");
#endif
    FontFamily hand, body;

    // NOTE: Id is stored in user settings, and Bg holds backdrop ids that are stored in notebooks.
    // Do not rename them; ids from the older Defter app are converted on load (LegacyNames).
    public static readonly Theme[] All =
    {
        new() { Id = "night", Key = "night", Dark = true, C = new()
        {
            ["Win"] = "#191B21", ["Cover"] = "#1F2430", ["Cover2"] = "#262C3A", ["CoverInk"] = "#E8EAF0", ["CoverSub"] = "#8E96A8",
            ["Stitch"] = "#4A5266", ["SideHover"] = "#2C3343", ["SideSel"] = "#353E52",
            ["Top"] = "#1D2029", ["Ink"] = "#E8EAF0", ["Sub"] = "#9097A6", ["Line"] = "#2E3340", ["Hover"] = "#2A2F3B", ["Press"] = "#343A48",
            ["Accent"] = "#F0B54A", ["OnAccent"] = "#1B1C20", ["Field"] = "#15171D", ["FieldLine"] = "#363C4B",
            ["Pop"] = "#242833", ["PopLine"] = "#3A4050", ["Tint"] = "#3A3326"
        }},
        new() { Id = "detective", Key = "detective", Dark = true, Bg = "oldPaper", Paper = "plain", Spiral = false, HandName = "Courier New", BodyName = "Courier New", HandScale = 0.92, BodyScale = 0.95, Warm = 0.5, Sat = 0.5, Ring = "brass", Stamp = "#8B2F23", Heading = "label", C = new()
        {
            ["Win"] = "#1E1915", ["Cover"] = "#4A2F22", ["Cover2"] = "#5A3A2A", ["CoverInk"] = "#F4E6D4", ["CoverSub"] = "#C7A98C",
            ["Stitch"] = "#B78E5E", ["SideHover"] = "#5E3E2E", ["SideSel"] = "#6E4A36",
            ["Top"] = "#2A221C", ["Ink"] = "#F2E8DC", ["Sub"] = "#B8A493", ["Line"] = "#3D3229", ["Hover"] = "#3A2F27", ["Press"] = "#463930",
            ["Accent"] = "#E59A4C", ["OnAccent"] = "#241A12", ["Field"] = "#1A1512", ["FieldLine"] = "#4A3C31",
            ["Pop"] = "#2E2620", ["PopLine"] = "#4D3F34", ["Tint"] = "#4A3624"
        }},
        new() { Id = "sky", Key = "sky", Dark = false, Bg = "sky", Paper = "plain", HandName = "Segoe Print", HandScale = 0.86, Sat = 0.85, Stamp = "#2F6FD0", C = new()
        {
            ["Win"] = "#DCE8F5", ["Cover"] = "#5B8FD0", ["Cover2"] = "#6C9DDA", ["CoverInk"] = "#FFFFFF", ["CoverSub"] = "#DCE9FA",
            ["Stitch"] = "#A9C8F0", ["SideHover"] = "#6E9FDD", ["SideSel"] = "#82AEE6",
            ["Top"] = "#EAF2FB", ["Ink"] = "#1E2A3C", ["Sub"] = "#5A6B82", ["Line"] = "#C9D8EA", ["Hover"] = "#D9E6F5", ["Press"] = "#C8D9EE",
            ["Accent"] = "#2F6FD0", ["OnAccent"] = "#FFFFFF", ["Field"] = "#F7FAFE", ["FieldLine"] = "#BBCDE3",
            ["Pop"] = "#F3F7FC", ["PopLine"] = "#C2D3E8", ["Tint"] = "#D3E3F8"
        }},
        new() { Id = "collage", Key = "collage", Dark = false, Bg = "cork", Paper = "plain", Spiral = false, HandName = "Ink Free", HandScale = 1.05, Warm = 0.12, Sat = 1.08, Stamp = "#B5532E", Heading = "tape", C = new()
        {
            ["Win"] = "#E3D5BE", ["Cover"] = "#B58B5C", ["Cover2"] = "#C29868", ["CoverInk"] = "#2E2216", ["CoverSub"] = "#5E4632",
            ["Stitch"] = "#7C5A38", ["SideHover"] = "#C8A275", ["SideSel"] = "#D4B186",
            ["Top"] = "#EEE3D0", ["Ink"] = "#2E2418", ["Sub"] = "#76624C", ["Line"] = "#D5C3A6", ["Hover"] = "#E4D5BC", ["Press"] = "#D9C6A8",
            ["Accent"] = "#B5532E", ["OnAccent"] = "#FFFFFF", ["Field"] = "#FBF6EC", ["FieldLine"] = "#CDB894",
            ["Pop"] = "#F6EFE2", ["PopLine"] = "#D2BD9C", ["Tint"] = "#EBCDB6"
        }},
        new() { Id = "stardust", Key = "stardust", Dark = true, Bg = "starryNight", Paper = "dots", HandName = "Gabriola", BodyName = "Georgia", HandScale = 1.45, BodyScale = 0.95, Sat = 0.8, Ring = "gold", Stamp = "#E7B9FF", C = new()
        {
            ["Win"] = "#1C1824", ["Cover"] = "#3B2E57", ["Cover2"] = "#463766", ["CoverInk"] = "#F1EAFB", ["CoverSub"] = "#B9A9D6",
            ["Stitch"] = "#8C77B8", ["SideHover"] = "#4C3C6E", ["SideSel"] = "#5A4881",
            ["Top"] = "#221D2C", ["Ink"] = "#EEE8F7", ["Sub"] = "#A79CBB", ["Line"] = "#352D44", ["Hover"] = "#2F283C", ["Press"] = "#3A3149",
            ["Accent"] = "#C79BFF", ["OnAccent"] = "#1E1728", ["Field"] = "#17131E", ["FieldLine"] = "#41375A",
            ["Pop"] = "#2A2337", ["PopLine"] = "#463C5C", ["Tint"] = "#3D2F55"
        }},
        new() { Id = "chalkboard", Key = "chalkboard", Dark = true, Bg = "chalkboard", Paper = "grid", Spiral = false, HandName = "Segoe Print", HandScale = 0.9, Warm = 0.05, Sat = 0.85, Stamp = "#F4D35E", C = new()
        {
            ["Win"] = "#151B18", ["Cover"] = "#1F2E27", ["Cover2"] = "#293C33", ["CoverInk"] = "#E9F1EA", ["CoverSub"] = "#97AE9F",
            ["Stitch"] = "#5E7A69", ["SideHover"] = "#2C4238", ["SideSel"] = "#365246",
            ["Top"] = "#18201C", ["Ink"] = "#E6EEE8", ["Sub"] = "#93A79A", ["Line"] = "#2A3830", ["Hover"] = "#25332C", ["Press"] = "#2F4036",
            ["Accent"] = "#F4D35E", ["OnAccent"] = "#1B1F12", ["Field"] = "#121815", ["FieldLine"] = "#33463B",
            ["Pop"] = "#1F2A25", ["PopLine"] = "#33463B", ["Tint"] = "#38412A"
        }},
    };

#if MAC
    static Theme() => MacLook.Tune(All);
#endif
    public static Theme Current { get; private set; } = All[0];
    public static event Action Changed;
    public static Theme Find(string id) => All.FirstOrDefault(t => t.Id == id) ?? All[0];

    public static void Apply(Theme t)
    {
        Current = t;
        var res = Application.Current.Resources;
        foreach (var (k, hex) in t.C) res["C." + k] = U.B(hex);
#if MAC   // the track of a switch that is off: seen on every surface
        res["C.SwitchOff"] = U.B((t.Dark ? "#59" : "#73") + t.C["Sub"][1..]);
#endif
        res["C.CoverGrad"] = Grad.Linear(new Point(0, 0), new Point(0.6, 1), false, (U.Col(t.C["Cover2"]), 0), (U.Col(t.C["Cover"]), 1));
        Pal.Reset();
        Changed?.Invoke();
    }
}

/// <summary>Card colors: sticky-note papers (readable on any backdrop, dark text) + a dark card.</summary>
public static class Pal
{
    public record Swatch(string Id, string Fill, string Ink, string Accent)
    {
        public string Name => Loc.T("palette." + Id);
    }

    // NOTE: Id is stored in user data (Item.Color, Section.Color); keep the ids unchanged for compatibility.
    public static readonly Swatch[] All =
    {
        new("yellow", "#FCE79A", "#3A3217", "#D9A400"),
        new("orange", "#FDCB9A", "#40280F", "#E57A1F"),
        new("pink", "#F8BACD", "#42202C", "#D6336C"),
        new("red", "#F5A3A0", "#431B1A", "#D23A3A"),
        new("purple", "#D5C6F6", "#2C2346", "#7048C8"),
        new("blue", "#B9DBF7", "#17304A", "#2F6FD6"),
        new("teal", "#ABE3DC", "#123A36", "#139C8C"),
        new("green", "#C8EAB4", "#1F3A16", "#3D8A22"),
        new("paper", "#FAF6EE", "#2D2A26", "#8A7F70"),
        new("kraft", "#D8BE96", "#3A2A18", "#8C6236"),
        new("gray", "#DFE2E7", "#2A2F36", "#6A737F"),
        new("dark", "#2B2F38", "#ECEEF2", "#9AA3B2"),
    };

    static readonly Dictionary<string, Swatch> toned = new();
    public static void Reset() => toned.Clear();

    /// <summary>Color with the theme's tone applied (sepia / saturation).</summary>
    public static Swatch Get(string id)
    {
        var raw = All.FirstOrDefault(s => s.Id == id) ?? All[8];
        var t = Theme.Current;
        if (t.Warm == 0 && t.Sat == 1) return raw;
        if (toned.TryGetValue(raw.Id, out var c)) return c;
        c = raw with { Fill = Tone(raw.Fill, t.Warm, t.Sat), Accent = Tone(raw.Accent, t.Warm * 0.6, Math.Min(1, t.Sat + 0.2)) };
        toned[raw.Id] = c;
        return c;
    }

    public static string ToneFor(Theme t, string hex) => t.Warm == 0 && t.Sat == 1 ? hex : Tone(hex, t.Warm, t.Sat);

    static string Tone(string hex, double warm, double sat)
    {
        if (raw(hex) is not Color col) return hex;
        double r = col.R, g = col.G, b = col.B, l = 0.3 * r + 0.59 * g + 0.11 * b;
        r = l + (r - l) * sat; g = l + (g - l) * sat; b = l + (b - l) * sat;
        // sepia: shift toward paper yellow
        r = r + (Math.Min(255, l * 1.07 + 20) - r) * warm; g = g + (Math.Min(255, l * 0.96 + 8) - g) * warm; b = b + (l * 0.74 - b) * warm;
        byte C(double v) => (byte)Math.Clamp(Math.Round(v), 0, 255);
        return $"#{col.A:X2}{C(r):X2}{C(g):X2}{C(b):X2}";
    }

    static Color? raw(string hex) { try { return U.Col(hex); } catch { return null; } }

    static readonly Dictionary<string, SolidColorBrush> cache = new();
    public static SolidColorBrush Br(string hex)
    {
        if (!cache.TryGetValue(hex, out var b)) { b = U.B(hex); cache[hex] = b; }
        return b;
    }

    public static Brush Fill(string id) => Br(Get(id).Fill);
    public static Brush Ink(string id) => Br(Get(id).Ink);
    public static Brush Accent(string id) => Br(Get(id).Accent);

    /// <summary>Washi tape colors (semi-transparent).</summary>
    public static readonly string[] Tapes = { "#C8E8D5A0", "#C8F5B7C8", "#C8F7D27C", "#C8B7D3F5", "#C8F2F2F2", "#C8D9C2A0", "#C8F28C6E" };

    /// <summary>Pen colors.</summary>
    public static readonly string[] Inks = { "#2B2B2B", "#F4F1EA", "#D23A3A", "#2F6FD6", "#3D8A22", "#E57A1F", "#7048C8", "#D6336C", "#F0C419" };
}
