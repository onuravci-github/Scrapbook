using System.Text.Json;
using System.Text.Json.Serialization;

namespace Scrapbook.Core;

public enum Kind { Note, List, Image, Audio, Link, File, Video, Heading, Frame, Ink, Shape, Sticker }

/// <summary>The whole notebook: sections → pages → cards. Saved to a single JSON file.
/// Property names of the model classes in this file define the notebook file format; do not rename them.</summary>
public sealed class Notebook
{
    public int V { get; set; } = 1;
    public List<Section> Sections { get; set; } = new();
    public List<TrashEntry> Trash { get; set; } = new();
    public string LastPage { get; set; }

    public IEnumerable<Page> AllPages => Sections.SelectMany(s => s.Pages);

    public Page FindPage(string id) => id == null ? null : AllPages.FirstOrDefault(p => p.Id == id);
    public Section SectionOf(Page p) => Sections.FirstOrDefault(s => s.Pages.Contains(p));

    public IEnumerable<(Page page, Item item)> AllItems()
    {
        foreach (var p in AllPages)
            foreach (var i in p.Items)
                yield return (p, i);
    }

    public static Notebook Default()
    {
        var nb = new Notebook();
        Section S(string n, string icon, string col, params string[] pages)
        {
            var s = new Section { Name = n, Icon = icon, Color = col };
            foreach (var p in pages) s.Pages.Add(new Page { Title = p });
            nb.Sections.Add(s);
            return s;
        }
        var diary = S(Loc.T("section.diary"), "calendar", "orange");
        diary.Diary = true;
        var today = DiaryPage(DateTime.Today);
        diary.Pages.Add(today);
        S(Loc.T("default.personal"), "cloud", "purple", Loc.T("default.thoughts"), Loc.T("default.noticed"));
        S(Loc.T("default.todo"), "check", "green", Loc.T("default.thisWeek"));
        S(Loc.T("default.watched"), "film", "red", Loc.T("default.films"));
        var ideas = S(Loc.T("default.ideas"), "bulb", "yellow", Loc.T("default.scribbles"));
        
        nb.LastPage = today.Id;
        return nb;
    }

    public static string DateText(DateTime d) => Loc.F("date.long", d.Day, MonthName(d.Month), d.Year);
    public static string DayName(DateTime d) => Loc.DayName(d.DayOfWeek);
    public static string MonthName(int m) => Loc.MonthName(m);

    public static Page DiaryPage(DateTime d) => new() { Title = DateText(d), Day = d.Date };

    /// <summary>The page for that day in the diary section; creates it if missing (inserted in date order).</summary>
    public Page DiaryFor(Section s, DateTime d)
    {
        var p = s.Pages.FirstOrDefault(x => x.Day?.Date == d.Date);
        if (p != null) return p;
        p = DiaryPage(d);
        int idx = s.Pages.FindIndex(x => x.Day.HasValue && x.Day.Value.Date < d.Date);
        if (idx < 0) s.Pages.Add(p); else s.Pages.Insert(idx, p);
        return p;
    }
}

public sealed class Section
{
    public string Id { get; set; } = Ids.New();
    public string Name { get; set; } = Loc.T("section.new");
    public string Icon { get; set; } = "book";
    public string Color { get; set; } = "blue";
    public bool Collapsed { get; set; }
    public bool Diary { get; set; }               // diary section: one page per day
    public List<Page> Pages { get; set; } = new();
}

public sealed class Page
{
    public string Id { get; set; } = Ids.New();
    public string Title { get; set; } = Loc.T("page.new");
    public string Icon { get; set; }              // icon name or emoji (empty = page icon)
    public string Paper { get; set; }             // pattern: dots | grid | lines | plain (null = follow theme)
    public string Bg { get; set; }                // backdrop id: paper color or animated art (null = follow theme); see Backdrop.All
    public bool? Spiral { get; set; }             // spiral binding on the edge (null = follow theme)
    public bool FollowsTheme => Bg == null && Paper == null && Spiral == null;
    public DateTime? Day { get; set; }            // date of a diary page
    public string Mood { get; set; }              // diary: mood id (see Moods.All)
    public List<Item> Items { get; set; } = new();
    public double ViewX { get; set; } = double.NaN;
    public double ViewY { get; set; } = double.NaN;
    public double Zoom { get; set; } = 1;
    public DateTime Created { get; set; } = DateTime.Now;
    public DateTime Modified { get; set; } = DateTime.Now;
    public bool Starred { get; set; }
}

public sealed class ListEntry
{
    public string T { get; set; } = "";
    public bool D { get; set; }
    public ListEntry Clone() => new() { T = T, D = D };
}

/// <summary>A single card on the canvas. All kinds share this class (some fields stay empty).</summary>
public sealed class Item
{
    public string Id { get; set; } = Ids.New();
    public Kind Kind { get; set; }
    public double X { get; set; }
    public double Y { get; set; }
    public double W { get; set; } = 240;
    public double H { get; set; } = 160;
    public double Rot { get; set; }
    public int Z { get; set; }
    public string Color { get; set; } = "yellow";   // color id (see Pal.All)

    public bool Star { get; set; }
    public int Rating { get; set; }
    public List<string> Tags { get; set; } = new();
    public bool Locked { get; set; }
    public DateTime Created { get; set; } = DateTime.Now;
    public DateTime Modified { get; set; } = DateTime.Now;

    public string Title { get; set; }          // list/audio/link/frame title
    public string Text { get; set; }           // plain text (search + preview)
    public string Rich { get; set; }           // note: FlowDocument XAML
    public List<ListEntry> Entries { get; set; }
    public string Media { get; set; }          // file name in the media folder
    public string Source { get; set; }         // large files: original path (not copied)
    public string FileName { get; set; }       // original file name
    public long FileSize { get; set; }
    public double Duration { get; set; }       // audio/video seconds
    public float[] Peaks { get; set; }         // audio waveform summary
    public string Url { get; set; }
    public string Site { get; set; }
    public string Desc { get; set; }
    public string Thumb { get; set; }          // link preview image (media name)
    public string Favicon { get; set; }
    public string Font { get; set; }           // "hand" = handwriting
    public double FontSize { get; set; }
    public string Style { get; set; }          // image: polaroid | plain | round ; note: null | text (written on the page, no card) ; shape: rect | round | ellipse | ...; sticker: emoji | creaps sticker id
    public bool? Filled { get; set; }          // shape: filled (true) or outline only
    public double? Stroke { get; set; }        // shape: outline width
    public bool Tape { get; set; }
    public bool HideDone { get; set; }
    public List<InkStroke> Strokes { get; set; }
    public double? Volume { get; set; }        // audio card volume 0..1
    public DateTime? Remind { get; set; }      // reminder time
    public string Repeat { get; set; }         // null | daily | weekdays | weekly | monthly
    public bool RemindDone { get; set; }       // one-time reminder has fired

    /// <summary>Style of a note that is written straight on the page (see PageText).</summary>
    public const string TextStyle = "text";
    /// <summary>Plain text on the page: a note without a card.</summary>
    [JsonIgnore] public bool IsText => Kind == Kind.Note && Style == TextStyle;
    [JsonIgnore] public bool IsMediaKind => Kind is Kind.Image or Kind.Audio or Kind.File or Kind.Video;

    public Item Clone(bool newId)
    {
        var c = JsonSerializer.Deserialize<Item>(JsonSerializer.Serialize(this, Json.Opt), Json.Opt);
        if (newId) c.Id = Ids.New();
        return c;
    }

    /// <summary>Searchable text (title, body, list, description, tags...).</summary>
    public string SearchText()
    {
        var sb = new System.Text.StringBuilder();
        void A(string s) { if (!string.IsNullOrEmpty(s)) sb.Append(s).Append('\n'); }
        A(Title); A(Text); A(FileName); A(Url); A(Site); A(Desc);
        if (Entries != null) foreach (var e in Entries) A(e.T);
        foreach (var t in Tags) A("#" + t);
        return sb.ToString();
    }

    public string KindName => Kind switch
    {
        Kind.Note => Loc.T(IsText ? "kind.text" : "kind.note"), Kind.List => Loc.T("kind.list"), Kind.Image => Loc.T("kind.image"), Kind.Audio => Loc.T("kind.audio"),
        Kind.Link => Loc.T("kind.link"), Kind.File => Loc.T("kind.file"), Kind.Video => Loc.T("kind.video"), Kind.Heading => Loc.T("kind.heading"),
        Kind.Frame => Loc.T("kind.frame"), Kind.Ink => Loc.T("kind.ink"), Kind.Shape => Loc.T("kind.shape"), Kind.Sticker => Loc.T("kind.sticker"), _ => Loc.T("kind.card")
    };

    public string Summary()
    {
        string s = Kind switch
        {
            Kind.Note or Kind.Heading => Text,
            Kind.List => (string.IsNullOrWhiteSpace(Title) ? "" : Title + ": ") + string.Join(", ", (Entries ?? new()).Select(e => e.T).Where(t => t.Length > 0)),
            Kind.Image => string.IsNullOrWhiteSpace(Text) ? FileName ?? Loc.T("kind.image") : Text,
            Kind.Audio => Title ?? Loc.T("kind.audioRec"),
            Kind.Link => Title ?? Url,
            Kind.File or Kind.Video => FileName ?? Title,
            Kind.Frame => Title ?? Loc.T("kind.frame"),
            Kind.Ink => Loc.T("kind.ink"),
            Kind.Shape => Loc.T("kind.shape"),
            Kind.Sticker => Style == "emoji" ? Text : Loc.T("kind.sticker"),
            _ => Text
        };
        s = (s ?? "").Replace('\n', ' ').Replace('\r', ' ').Trim();
        return s.Length > 140 ? s[..140] + "…" : s;
    }
}

public sealed class InkStroke
{
    public string C { get; set; } = "#2B2B2B";
    public double Wd { get; set; } = 3;
    public bool Hl { get; set; }                // highlighter (semi-transparent)
    public bool Arrow { get; set; }
    public double[] P { get; set; }             // x0,y0,x1,y1... (card-local coordinates)
}

public sealed class TrashEntry
{
    public Item Item { get; set; }
    public string PageId { get; set; }
    public string PageTitle { get; set; }
    public DateTime When { get; set; } = DateTime.Now;
}

public static class Ids
{
    public static string New() => Guid.NewGuid().ToString("N")[..12];
}

public static class Json
{
    public static readonly JsonSerializerOptions Opt = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
        WriteIndented = false,
    };
    public static readonly JsonSerializerOptions Pretty = new(Opt) { WriteIndented = true };
}
