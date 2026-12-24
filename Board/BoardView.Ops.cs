using SPath = System.Windows.Shapes.Path;
using System.Windows.Controls.Primitives;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace Scrapbook.Board;

public sealed partial class BoardView
{
    static readonly Random rnd = new();

    // =============================================================== card creation
    public Item NewItem(Kind k, Point world, bool centered = true)
    {
        var it = new Item { Kind = k, X = world.X, Y = world.Y };
        switch (k)
        {
            case Kind.Note: it.W = 240; it.H = 150; it.Color = "yellow"; it.Rot = Math.Round(rnd.NextDouble() * 3 - 1.5, 1); break;
            case Kind.List: it.W = 280; it.H = 80; it.Color = "paper"; it.Entries = new(); break;
            case Kind.Heading: it.W = 200; it.H = 50; it.Color = Theme.Current.Heading == "tape" ? "kraft" : "paper"; it.Style = Theme.Current.Heading; it.FontSize = 36; break;
            case Kind.Frame: it.W = 640; it.H = 420; it.Color = "blue"; it.Title = Loc.T("kind.frame"); break;
            case Kind.Audio: it.W = 300; it.H = 124; it.Color = "paper"; it.Title = Loc.T("kind.audioRec") + " " + DateTime.Now.ToString("HH:mm"); break;
            case Kind.Link: it.W = 320; it.H = 90; it.Color = "paper"; break;
            case Kind.File: it.W = 260; it.H = 70; it.Color = "paper"; break;
            case Kind.Image: it.W = 260; it.H = 300; it.Color = "paper"; it.Style = "polaroid"; break;
            case Kind.Video: it.W = 400; it.H = 225; it.Color = "dark"; break;
            case Kind.Ink: it.Strokes = new(); break;
            case Kind.Shape: it.W = 200; it.H = 130; it.Color = ShapeColor; it.Style = "rect"; break;
            case Kind.Sticker: it.W = 116; it.H = 116; it.Style = "star"; break;
        }
        if (centered) { it.X -= it.W / 2; it.Y -= it.H / 2; }
        // avoid stacking exactly on top of another card
        for (int i = 0; i < 20 && Page.Items.Any(o => Math.Abs(o.X - it.X) < 6 && Math.Abs(o.Y - it.Y) < 6); i++) { it.X += 26; it.Y += 26; }
        it.X = Math.Round(it.X); it.Y = Math.Round(it.Y);
        return it;
    }

    public CardView AddItem(Item it, bool commit = true, bool select = true)
    {
        if (Page.Items.Count > 0 && it.Z <= Page.Items.Max(i => i.Z)) it.Z = Page.Items.Max(i => i.Z) + 1;
        Page.Items.Add(it);
        var v = AddView(it);
        if (select) Select(new[] { v });
        if (commit) Commit();
        return v;
    }

    public void AddAtCenter(Kind k)
    {
        SetTool(Tool.Select);
        var c = ctxWorld ?? ViewCenterWorld;
        bool fromDock = ctxWorld == null;
        ctxWorld = null;
        switch (k)
        {
            case Kind.Image: PickFiles(c, "image"); return;
            case Kind.Video: PickFiles(c, "video"); return;
            case Kind.File: PickFiles(c, null); return;
            case Kind.Audio: StartRecording(c); return;
            case Kind.Link: AskLink(c); return;
            case Kind.Shape: AddShape("rect", fromDock ? null : c); return;
            case Kind.Sticker: AddSticker("star", null, fromDock ? null : c); return;
        }
        var it = NewItem(k, c);
        if (fromDock) FreeSpot(it);
        if (k == Kind.Heading) { it.Text = ""; }
        var v = AddItem(it, commit: k == Kind.Frame);
        if (k != Kind.Frame) { UpdateLayout(); BeginEdit(v); }
    }

    /// <summary>Finds the nearest spot in the visible area where the card doesn't overlap other cards.</summary>
    void FreeSpot(Item it)
    {
        var view = new Rect(ToWorld(new Point(130, 20)), ToWorld(new Point(ActualWidth - 20, ActualHeight - 80)));
        var rects = views.Values.Where(v => v.It.Kind != Kind.Frame).Select(v => { var r = v.Bounds(); r.Inflate(14, 14); return r; }).ToList();
        bool Free(double x, double y) { var r = new Rect(x, y, it.W, it.H); return !rects.Any(o => o.IntersectsWith(r)); }
        if (Free(it.X, it.Y)) return;
        double cx = it.X, cy = it.Y;
        for (int ring = 1; ring < 40; ring++)
        {
            double d = ring * 40;
            for (int a = 0; a < 16; a++)
            {
                double ang = a * Math.PI / 8;
                double x = Math.Round(cx + Math.Cos(ang) * d), y = Math.Round(cy + Math.Sin(ang) * d);
                if (x < view.Left || y < view.Top || x + it.W > view.Right || y + it.H > view.Bottom) continue;
                if (Free(x, y)) { it.X = x; it.Y = y; return; }
            }
        }
    }

    void PickFiles(Point at, string kind)
    {
        string Pat(string[] ext) => string.Join(";", ext.Select(e => "*" + e));
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Multiselect = true,
            Title = kind == "image" ? Loc.T("board.addImage") : kind == "video" ? Loc.T("board.addVideo") : Loc.T("board.addFile"),
            Filter = (kind == "image" ? Loc.T("board.filterImages") + "|*.png;*.jpg;*.jpeg;*.jfif;*.gif;*.bmp;*.webp;*.tif;*.tiff;*.heic|"
                    : kind == "video" ? Loc.T("board.filterVideos") + "|" + Pat(U.VideoExt) + "|" : "") + Loc.T("board.filterAll") + "|*.*"
        };
        if (dlg.ShowDialog(Window.GetWindow(this)) == true) _ = ImportFiles(dlg.FileNames, at);
    }

    public void StartRecording(Point at)
    {
        Player.Stop();
        var it = NewItem(Kind.Audio, at);
        var v = (AudioCard)AddItem(it, commit: false);
        v.StartRecording();
    }

    void AskLink(Point at)
    {
        var tb = new TextBox { Style = U.S("Field"), Width = 340, FontSize = 14 };
        var ok = U.TextBtn(Loc.T("link.add"), "link", () => { }, true);
        var sp = new StackPanel { Children = { U.T(Loc.T("link.urlPrompt"), 12, "Sub"), tb, new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0), Children = { ok } } } };
        ((TextBlock)sp.Children[0]).Margin = new Thickness(2, 0, 0, 6);
        var pop = new Popup { PlacementTarget = this, Placement = PlacementMode.Center, StaysOpen = false, AllowsTransparency = true, Child = U.PopBox(sp, 14) };
        try { if (Clipboard.ContainsText() && Txt.IsUrl(Clipboard.GetText())) tb.Text = Clipboard.GetText().Trim(); } catch { }
        void Go()
        {
            var u = tb.Text.Trim();
            pop.IsOpen = false;
            if (u.Length == 0) return;
            if (!u.Contains("://")) u = "https://" + u;
            AddLink(u, at);
        }
        ok.Click += (s, e) => Go();
        tb.KeyDown += (s, e) => { if (e.Key == Key.Enter) Go(); if (e.Key == Key.Escape) pop.IsOpen = false; };
        pop.Opened += (s, e) => { tb.Focus(); tb.SelectAll(); };
        pop.IsOpen = true;
    }

    // =============================================================== delete, copy
    /// <summary>Removes cards from the page (without moving them to the trash).</summary>
    public void RemoveCards(IEnumerable<CardView> cards)
    {
        foreach (var v in cards.ToList())
        {
            if (v == Editing) Editing = null;
            v.Unload();
            if (Player.CurrentId == v.It.Id) Player.Stop();
            Page.Items.Remove(v.It);
            World.Children.Remove(v);
            views.Remove(v.It.Id);
            Sel.Remove(v);
        }
        SelectionChanged?.Invoke();
        BuildBar();
        UpdateOverlay();
    }

    public void DeleteCards(IEnumerable<CardView> cards, bool toTrash = true)
    {
        var list = cards.ToList();
        if (list.Count == 0) return;
        if (toTrash && Host != null)
            foreach (var v in list)
            {
                if (v is AudioCard ac && ac.Recording) { ac.CancelRecording(); continue; }
                if (v.It.Kind == Kind.Ink && (v.It.Strokes?.Count ?? 0) == 0) continue;
                Host.Book.Trash.Insert(0, new TrashEntry { Item = v.It, PageId = Page.Id, PageTitle = Page.Title });
            }
        RemoveCards(list);
        Commit();
        if (toTrash) Host?.Toast(list.Count == 1 ? Loc.F("board.movedToTrash", list[0].It.KindName) : Loc.F("board.movedToTrashMany", list.Count), Loc.T("board.undo"), Undo);
    }

    public void Duplicate()
    {
        if (Sel.Count == 0) return;
        EndEdit();
        var news = new List<CardView>();
        foreach (var v in Sel.OrderBy(s => s.It.Z).ToList())
        {
            var c = v.It.Clone(true);
            c.X += 28; c.Y += 28; c.Created = c.Modified = DateTime.Now;
            news.Add(AddItem(c, commit: false, select: false));
        }
        Select(news);
        Commit();
    }

    const string ClipFmt = "Scrapbook.Cards";

    public void CopySel(bool cut)
    {
        if (Sel.Count == 0) return;
        EndEdit();
        var items = Sel.Select(s => s.It).ToList();
        var json = System.Text.Json.JsonSerializer.Serialize(items, Json.Opt);
        var d = new DataObject();
        d.SetData(ClipFmt, json);
        d.SetText(string.Join("\n\n", items.Select(i => i.Kind == Kind.Link ? i.Url : i.SearchText().Trim())));
        if (items.Count == 1 && items[0].Kind == Kind.Image && Store.PathOf(items[0]) is string p && File.Exists(p))
        {
            var bmp = U.LoadImage(p, 4096);
            if (bmp != null) d.SetImage(bmp);
        }
        try { Clipboard.SetDataObject(d, true); } catch (Exception e) { Host?.Toast(Loc.F("board.copyFailed", e.Message)); return; }
        if (cut) DeleteCards(Sel.ToList());
        else Host?.Toast(items.Count == 1 ? Loc.T("board.copied") : Loc.F("board.copiedMany", items.Count));
    }

    /// <summary>Paste from the clipboard: cards, files, image, link or text.</summary>
    public void Paste(Point? at)
    {
        var w = at ?? (IsMouseOver ? ToWorld(Mouse.GetPosition(this)) : ViewCenterWorld);
        IDataObject d;
        try { d = Clipboard.GetDataObject(); } catch { return; }
        if (d == null) return;
        if (d.GetDataPresent(ClipFmt))
        {
            var items = System.Text.Json.JsonSerializer.Deserialize<List<Item>>((string)d.GetData(ClipFmt), Json.Opt);
            if (items == null || items.Count == 0) return;
            var b = items.Select(i => new Rect(i.X, i.Y, i.W, i.H)).Aggregate(Rect.Union);
            var news = new List<CardView>();
            foreach (var it in items.OrderBy(i => i.Z))
            {
                var c = it.Clone(true);
                c.X = Math.Round(w.X + (it.X - b.X) - b.Width / 2);
                c.Y = Math.Round(w.Y + (it.Y - b.Y) - b.Height / 2);
                news.Add(AddItem(c, commit: false, select: false));
            }
            Select(news);
            Commit();
            return;
        }
        HandleData(d, w);
    }

    // =============================================================== drag-and-drop
    void OnDragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) || e.Data.GetDataPresent(DataFormats.UnicodeText) || e.Data.GetDataPresent(DataFormats.Bitmap) || e.Data.GetDataPresent(DataFormats.Html)
            ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    void OnDrop(object sender, DragEventArgs e)
    {
        e.Handled = true;
        var w = ToWorld(e.GetPosition(this));
        try { HandleData(e.Data, w); }
        catch (Exception ex) { Store.Log("drop: " + ex); Host?.Toast(Loc.F("drop.failed", ex.Message)); }
    }

    /// <summary>Turns dropped/pasted data into the appropriate card.</summary>
    public void HandleData(IDataObject d, Point w)
    {
        if (d.GetDataPresent(DataFormats.FileDrop) && d.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
        {
            _ = ImportFiles(files, w);
            return;
        }
        string text = d.GetDataPresent(DataFormats.UnicodeText) ? d.GetData(DataFormats.UnicodeText) as string : null;
        string html = d.GetDataPresent(DataFormats.Html) ? d.GetData(DataFormats.Html) as string : null;
        // image dragged from a browser
        if (html != null)
        {
            var m = System.Text.RegularExpressions.Regex.Match(html, "<img[^>]+src=[\"']([^\"']+)[\"']", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            var stripped = System.Text.RegularExpressions.Regex.Replace(html[(html.IndexOf("<", StringComparison.Ordinal) is int ix && ix >= 0 ? ix : 0)..], "<[^>]+>", "").Trim();
            if (m.Success && (text == null || Txt.IsUrl(text) || stripped.Length < 3))
            {
                var src = System.Net.WebUtility.HtmlDecode(m.Groups[1].Value);
                _ = AddImageFromUrl(src, w);
                return;
            }
        }
        if (d.GetDataPresent("PNG") && d.GetData("PNG") is MemoryStream png)
        {
            AddImageBytes(png.ToArray(), ".png", w);
            return;
        }
        if (d.GetDataPresent(DataFormats.Bitmap))
        {
            try
            {
#if MAC
                if (d.GetData(DataFormats.Bitmap) is BitmapSource bs)
                {
                    using var ms = new MemoryStream();
                    bs.Save(ms, Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
                    AddImageBytes(ms.ToArray(), ".png", w);
                    return;
                }
#else
                BitmapSource bs = null;
                try { bs = d.GetData(DataFormats.Bitmap) as BitmapSource; } catch { }
                if (bs == null && Clipboard.ContainsImage()) bs = Clipboard.GetImage();
                if (bs != null)
                {
                    var enc = new PngBitmapEncoder();
                    enc.Frames.Add(BitmapFrame.Create(new FormatConvertedBitmap(bs, PixelFormats.Bgr32, null, 0)));
                    using var ms = new MemoryStream();
                    enc.Save(ms);
                    AddImageBytes(ms.ToArray(), ".png", w);
                    return;
                }
#endif
            }
            catch (Exception ex) { Store.Log("clipboard image: " + ex.Message); }
        }
        if (!string.IsNullOrWhiteSpace(text))
        {
            if (Txt.IsUrl(text)) { AddLink(Txt.NormUrl(text), w); return; }
            var it = NewItem(Kind.Note, w);
            it.Text = text.Replace("\r\n", "\n").Trim();
            if (it.Text.Length > 400) it.W = 320;
            AddItem(it);
        }
    }

    void AddImageBytes(byte[] data, string ext, Point w)
    {
        var name = Store.ImportBytes(data, ext);
        AddImageCard(name, null, Store.MediaPath(name), w, 0, 1, null);
        Commit();
    }

    async Task AddImageFromUrl(string url, Point w)
    {
        try
        {
            var name = await LinkMeta.DownloadImageAsync(url);
            if (name == null) { AddLink(url, w); return; }
            AddImageCard(name, null, Store.MediaPath(name), w, 0, 1, null);
            Commit();
        }
        catch (Exception e) { Host?.Toast(Loc.F("drop.imageDownloadFailed", e.Message)); }
    }

    CardView AddImageCard(string media, string source, string path, Point w, int index, int count, string fileName)
    {
        var it = NewItem(Kind.Image, w, centered: false);
        it.Media = media; it.Source = source; it.FileName = fileName;
        try { it.FileSize = new FileInfo(path).Length; } catch { }
        var px = U.ImageSize(path);
        double width = count > 1 ? 240 : px.Width > 0 && px.Width < 260 ? Math.Max(120, px.Width) : 280;
        // landscape images get a bit wider
        if (!px.IsEmpty && px.Width > px.Height * 1.3) width *= 1.25;
        var fs = ImageCard.FitSize(it, px, width);
        it.W = Math.Round(fs.Width); it.H = Math.Round(fs.Height);
        // scattered, overlapping: slight tilt, offset position, tape on some
        int h = Math.Abs(it.Id.GetHashCode());
        it.Rot = Math.Round((rnd.NextDouble() - 0.5) * (count > 1 ? 10 : 5), 1);
        it.Tape = h % 3 != 0;
        it.X = Math.Round(w.X - it.W / 2 + (count > 1 ? (index % 4) * 60 - 90 + rnd.Next(-14, 14) : 0));
        it.Y = Math.Round(w.Y - it.H / 2 + (count > 1 ? (index / 4) * 70 + (index % 4) * 18 - 40 + rnd.Next(-10, 10) : 0));
        return AddItem(it, commit: false, select: false);
    }

    /// <summary>Turns files into cards by type; copying happens in the background.</summary>
    public async Task ImportFiles(string[] files, Point w)
    {
        var added = new List<CardView>();
        int imgCount = files.Count(f => U.IsExt(f, U.ImageExt));
        int imgIndex = 0, other = 0;
        foreach (var f in files)
        {
            try
            {
                if (Directory.Exists(f))
                {
                    var it = NewItem(Kind.File, new Point(w.X, w.Y + other * 90), centered: false);
                    it.Source = f; it.FileName = Path.GetFileName(f.TrimEnd(Path.DirectorySeparatorChar)) + Path.DirectorySeparatorChar;
                    added.Add(AddItem(it, commit: false, select: false)); other++;
                    continue;
                }
                if (!File.Exists(f)) continue;
                var fi = new FileInfo(f);
                var ext = fi.Extension.ToLowerInvariant();
                if (ext == ".url")
                {
                    var url = File.ReadAllLines(f).FirstOrDefault(l => l.StartsWith("URL=", StringComparison.OrdinalIgnoreCase))?[4..];
                    if (url != null) { AddLink(url, new Point(w.X, w.Y + other * 120)); other++; continue; }
                }
                if ((ext is ".txt" or ".md") && fi.Length < 200_000)
                {
                    var it = NewItem(Kind.Note, new Point(w.X, w.Y + other * 60), centered: false);
                    it.Text = (await File.ReadAllTextAsync(f)).Replace("\r\n", "\n").Trim();
                    it.Color = "paper"; it.W = 320; it.Rot = 0;
                    added.Add(AddItem(it, commit: false, select: false)); other++;
                    continue;
                }
                bool copy = fi.Length <= Store.CopyLimit;
                string media = copy ? await Task.Run(() => Store.ImportFile(f)) : null;
                string path = copy ? Store.MediaPath(media) : f;
                if (U.IsExt(f, U.ImageExt))
                {
                    added.Add(AddImageCard(media, copy ? null : f, path, w, imgIndex++, imgCount, fi.Name));
                    continue;
                }
                Item item;
                var at = new Point(w.X + (imgCount > 0 ? 320 : 0), w.Y + other * 40);
                if (U.IsExt(f, U.AudioExt))
                {
                    item = NewItem(Kind.Audio, at, centered: false);
                    item.Title = Path.GetFileNameWithoutExtension(f);
                }
                else if (U.IsExt(f, U.VideoExt))
                {
                    item = NewItem(Kind.Video, at, centered: false);
                    var th = await Task.Run(() => Native.Thumbnail(path, 400));
                    if (th != null && th.PixelWidth > 0) item.H = Math.Round(item.W * th.PixelHeight / th.PixelWidth);
                }
                else item = NewItem(Kind.File, at, centered: false);
                item.Media = media; item.Source = copy ? null : f; item.FileName = fi.Name; item.FileSize = fi.Length;
                added.Add(AddItem(item, commit: false, select: false));
                other++;
            }
            catch (Exception e) { Store.Log("import " + f + ": " + e); Host?.Toast(Loc.F("drop.failed", Path.GetFileName(f))); }
        }
        if (added.Count > 0) { Select(added); Commit(); }
        if (files.Any(f => File.Exists(f) && new FileInfo(f).Length > Store.CopyLimit))
            Host?.Toast(Loc.T("drop.largeLinked"));
    }

    // =============================================================== link preview
    public void AddLink(string url, Point w)
    {
        var it = NewItem(Kind.Link, w);
        it.Url = url; it.Site = LinkMeta.Host(url);
        var v = (LinkCard)AddItem(it);
        v.Loading = true; v.Refresh();
        _ = FetchLink(v);
    }

    public async Task FetchLink(LinkCard v)
    {
        var it = v.It;
        v.Loading = true; v.Refresh();
        try
        {
            var info = await LinkMeta.FetchAsync(it.Url);
            // direct image link → image card
            if (info.Image != null && info.Image == it.Url && info.Desc == null)
            {
                var name = await LinkMeta.DownloadImageAsync(info.Image);
                if (name != null && views.ContainsKey(it.Id))
                {
                    var c = v.Center;
                    RemoveCards(new[] { v });
                    AddImageCard(name, null, Store.MediaPath(name), c, 0, 1, Path.GetFileName(new Uri(it.Url).LocalPath));
                    Commit();
                    return;
                }
            }
            it.Title = info.Title; it.Desc = info.Desc; it.Site = info.Site;
            var t1 = info.Image != null ? LinkMeta.DownloadImageAsync(info.Image) : Task.FromResult<string>(null);
            var t2 = info.Icon != null ? LinkMeta.DownloadImageAsync(info.Icon) : Task.FromResult<string>(null);
            try { it.Thumb = await t1; } catch { }
            try { it.Favicon = await t2; } catch { }
        }
        catch (Exception e)
        {
            Store.Log("link preview: " + it.Url + " " + e.Message);
            it.Title ??= LinkMeta.Host(it.Url);
        }
        v.Loading = false;
        if (views.ContainsKey(it.Id)) { v.Refresh(); Commit(); }
        else Host?.Changed();
    }

    // =============================================================== drawing
    SPath inkPreview;
    List<Point> inkPts;
    InkCard lastInk;
    DateTime lastInkAt;
    readonly HashSet<CardView> erased = new();
    public string InkColor;          // null → based on backdrop
    public double PenWidth = 3;

    void StartInk(Point w)
    {
        inkPts = new List<Point> { w };
        var col = U.Col(InkColor ?? Look.Backdrop(Page).DefaultInk);
        bool hl = Tool == Tool.Marker;
        if (hl) col = Color.FromArgb(110, col.R, col.G, col.B);
        inkPreview = new SPath
        {
            Stroke = new SolidColorBrush(col), StrokeThickness = hl ? PenWidth * 5 : PenWidth, StrokeLineJoin = PenLineJoin.Round,
            StrokeStartLineCap = hl ? PenLineCap.Flat : PenLineCap.Round, StrokeEndLineCap = hl ? PenLineCap.Flat : PenLineCap.Round, IsHitTestVisible = false
        };
        Panel.SetZIndex(inkPreview, int.MaxValue);
        World.Children.Add(inkPreview);
    }

    void InkMove(Point w)
    {
        if (inkPts == null) return;
        bool straight = Tool == Tool.Arrow || (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
        if (straight) { if (inkPts.Count > 1) inkPts.RemoveRange(1, inkPts.Count - 1); inkPts.Add(w); }
        else if ((w - inkPts[^1]).Length * Z > 1.5) inkPts.Add(w);
        var s = MakeStroke(inkPts, Point0: new Point(0, 0));
        inkPreview.Data = InkCard.Geo(s);
    }

    InkStroke MakeStroke(List<Point> pts, Point Point0)
    {
        bool hl = Tool == Tool.Marker;
        var arr = new double[pts.Count * 2];
        for (int i = 0; i < pts.Count; i++) { arr[2 * i] = Math.Round(pts[i].X - Point0.X, 1); arr[2 * i + 1] = Math.Round(pts[i].Y - Point0.Y, 1); }
        return new InkStroke { C = InkColor ?? Look.Backdrop(Page).DefaultInk, Wd = hl ? PenWidth * 5 : PenWidth, Hl = hl, Arrow = Tool == Tool.Arrow, P = arr };
    }

    void EndInk()
    {
        if (inkPreview != null) World.Children.Remove(inkPreview);
        inkPreview = null;
        var pts = inkPts; inkPts = null;
        if (pts == null || pts.Count < 2 && Tool != Tool.Pen) return;
        if (pts.Count == 1) pts.Add(new Point(pts[0].X + 0.5, pts[0].Y + 0.5));
        var sb = new Rect(pts[0], pts[^1]);
        foreach (var p in pts) sb.Union(p);
        // strokes drawn recently and nearby are added to the same card
        InkCard target = null;
        if (lastInk != null && views.ContainsValue(lastInk) && lastInk.It.Rot == 0 && (DateTime.Now - lastInkAt).TotalSeconds < 6)
        {
            var b = lastInk.Bounds(); b.Inflate(80, 80);
            if (b.IntersectsWith(sb)) target = lastInk;
        }
        if (target == null)
        {
            var it = new Item { Kind = Kind.Ink, X = 0, Y = 0, W = 10, H = 10, Strokes = new List<InkStroke>(), Color = "dark" };
            it.Strokes.Add(MakeStroke(pts, new Point(0, 0)));
            InkCard.Normalize(it);
            target = (InkCard)AddItem(it, commit: false, select: false);
        }
        else
        {
            target.It.Strokes.Add(MakeStroke(pts, new Point(target.It.X, target.It.Y)));
            // re-normalize for strokes that extend past the left/top edge
            foreach (var s in target.It.Strokes) for (int i = 0; i + 1 < s.P.Length; i += 2) { s.P[i] += target.It.X; s.P[i + 1] += target.It.Y; }
            target.It.X = 0; target.It.Y = 0;
            InkCard.Normalize(target.It);
            target.It.Modified = DateTime.Now;
            target.Sync();
        }
        lastInk = target; lastInkAt = DateTime.Now;
        Commit();
    }

    /// <summary>
    /// Strokes drawn one after another share one drawing card (moved as a group). Clicking a stroke of the selected
    /// group, or double-clicking it, takes that stroke out into its own card and selects it, so it can be moved,
    /// recolored or deleted alone. Returns false when there is no stroke under the pointer or the card has one stroke.
    /// </summary>
    public bool SplitStroke(InkCard card, DependencyObject src)
    {
        InkStroke s = null;
        for (var d = src; d != null && d != card; d = U.Up(d))
            if (d is FrameworkElement fe && fe.Tag is InkStroke st) { s = st; break; }
        if (s == null || card.It.Strokes.Count < 2 || card.It.Rot != 0 || card.It.Locked || !card.It.Strokes.Contains(s)) return false;
        card.It.Strokes.Remove(s);
        var ni = new Item { Kind = Kind.Ink, X = card.It.X, Y = card.It.Y, W = 10, H = 10, Color = card.It.Color, Strokes = new List<InkStroke> { s } };
        InkCard.Normalize(ni);
        InkCard.Normalize(card.It);
        card.It.Modified = DateTime.Now;
        card.Sync();
        if (lastInk == card) lastInk = null;
        AddItem(ni, commit: false, select: true);
        Commit();
        return true;
    }

    void EraseAt(Point w)
    {
        double r = 7 / Z;
        foreach (var v in views.Values.OfType<InkCard>().ToList())
        {
            var b = v.Bounds(); b.Inflate(r, r);
            if (!b.Contains(w)) continue;
            // convert to local coordinates on a rotated card
            var c = v.Center; double a = -v.It.Rot * Math.PI / 180;
            double dx = w.X - c.X, dy = w.Y - c.Y;
            var local = new Point(dx * Math.Cos(a) - dy * Math.Sin(a) + v.Sz.Width / 2, dx * Math.Sin(a) + dy * Math.Cos(a) + v.Sz.Height / 2);
            if (v.EraseAt(local, r))
            {
                if (v.It.Strokes.Count == 0) { erased.Remove(v); RemoveCards(new[] { v }); }
                else erased.Add(v);
            }
        }
    }

    // =============================================================== edit operations
    public void SetColor(string c)
    {
        foreach (var v in Sel)
        {
            if (v is InkCard) { foreach (var s in v.It.Strokes) s.C = Pal.Get(c).Accent; }
            v.It.Color = c; v.It.Modified = DateTime.Now; v.Sync();
        }
        Commit(); BuildBar();
    }

    public void ToggleStar()
    {
        bool on = !Sel.All(v => v.It.Star);
        foreach (var v in Sel) { v.It.Star = on; v.Sync(); }
        Commit(); BuildBar();
    }

    public void SetRating(int r)
    {
        foreach (var v in Sel) { v.It.Rating = v.It.Rating == r && Sel.Count == 1 ? 0 : r; v.Sync(); }
        Commit(); BuildBar();
    }

    public void ToggleLock()
    {
        bool on = !Sel.All(v => v.It.Locked);
        foreach (var v in Sel) { v.It.Locked = on; v.Sync(); }
        Commit(); BuildBar();
    }

    public void ToFront(bool front)
    {
        if (Sel.Count == 0) return;
        int max = Page.Items.Max(i => i.Z), min = Page.Items.Min(i => i.Z);
        foreach (var v in (front ? Sel.OrderBy(s => s.It.Z) : Sel.OrderByDescending(s => s.It.Z)).ToList()) { v.It.Z = front ? ++max : --min; v.SyncPos(); }
        Commit();
        UpdateLayerButtons();
    }

    /// <summary>Moves one layer forward (+1) or back (-1) among overlapping cards. Returns whether anything changed.</summary>
    public bool StepLayer(int dir, bool commitLater = false)
    {
        bool moved = false;
        var order = Page.Items.Where(i => i.Kind != Kind.Frame).OrderBy(i => i.Z).ToList();
        foreach (var v in (dir > 0 ? Sel.OrderByDescending(s => s.It.Z) : Sel.OrderBy(s => s.It.Z)).ToList())
        {
            if (v.It.Kind == Kind.Frame) continue;
            var b = v.Bounds();
            int idx = order.IndexOf(v.It);
            // nearest unselected neighbor that overlaps this card
            Item next = null;
            for (int k = idx + dir; k >= 0 && k < order.Count; k += dir)
            {
                var o = order[k];
                if (Sel.Any(s => s.It == o)) continue;
                var ov = ViewOf(o.Id);
                if (ov != null && ov.Bounds().IntersectsWith(b)) { next = o; break; }
            }
            if (next == null) continue;
            order.Remove(v.It);
            int ni = order.IndexOf(next);
            order.Insert(dir > 0 ? ni + 1 : ni, v.It);
            moved = true;
        }
        if (!moved) return false;
        for (int i = 0; i < order.Count; i++) { order[i].Z = i; ViewOf(order[i].Id)?.SyncPos(); }
        if (commitLater) { layerTimer ??= new System.Windows.Threading.DispatcherTimer(TimeSpan.FromMilliseconds(450), System.Windows.Threading.DispatcherPriority.Background, (s, e) => { layerTimer.Stop(); Commit(); }, Dispatcher); layerTimer.Stop(); layerTimer.Start(); }
        else Commit();
        UpdateLayerButtons();
        return true;
    }
    System.Windows.Threading.DispatcherTimer layerTimer;

    /// <summary>Is the selection below/above an overlapping card?</summary>
    public bool CanStep(int dir)
    {
        foreach (var v in Sel)
        {
            if (v.It.Kind == Kind.Frame) continue;
            var b = v.Bounds();
            foreach (var o in views.Values)
                if (!Sel.Contains(o) && o.It.Kind != Kind.Frame && (dir > 0 ? o.It.Z > v.It.Z : o.It.Z < v.It.Z) && o.Bounds().IntersectsWith(b)) return true;
        }
        return false;
    }

    public void SetTags(CardView v, List<string> tags)
    {
        v.It.Tags = tags.Select(t => t.Trim().TrimStart('#')).Where(t => t.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        v.Sync(); Commit(); BuildBar();
    }

    /// <summary>Arranges the selected cards in a grid.</summary>
    public void Arrange()
    {
        var list = Sel.Where(v => !v.It.Locked && v.It.Kind != Kind.Frame).OrderBy(v => v.It.Y).ThenBy(v => v.It.X).ToList();
        if (list.Count < 2) return;
        var b = list.Select(v => v.Bounds()).Aggregate(Rect.Union);
        int cols = (int)Math.Ceiling(Math.Sqrt(list.Count * 1.4));
        double x = b.X, y = b.Y, rowH = 0, gap = 24;
        for (int i = 0; i < list.Count; i++)
        {
            var v = list[i];
            v.It.Rot = 0; v.SyncPos(); v.UpdateLayout();
            if (i > 0 && i % cols == 0) { x = b.X; y += rowH + gap; rowH = 0; }
            v.It.X = Math.Round(x); v.It.Y = Math.Round(y);
            v.SyncPos();
            x += v.Sz.Width + gap; rowH = Math.Max(rowH, v.Sz.Height);
        }
        Commit();
    }

    /// <summary>Turns the selected cards into a messy, overlapping pile (scrapbook feel).</summary>
    public void Scatter()
    {
        var list = Sel.Where(v => !v.It.Locked && v.It.Kind != Kind.Frame).ToList();
        if (list.Count < 2) return;
        var b = list.Select(v => v.Bounds()).Aggregate(Rect.Union);
        var c = new Point(b.X + b.Width / 2, b.Y + b.Height / 2);
        double spread = Math.Sqrt(list.Count) * 110;
        int z = Page.Items.Max(i => i.Z);
        foreach (var v in list.OrderBy(_ => rnd.Next()))
        {
            var s = v.Sz;
            v.It.X = Math.Round(c.X - s.Width / 2 + (rnd.NextDouble() - 0.5) * spread * 1.6);
            v.It.Y = Math.Round(c.Y - s.Height / 2 + (rnd.NextDouble() - 0.5) * spread);
            v.It.Rot = Math.Round((rnd.NextDouble() - 0.5) * 14, 1);
            v.It.Z = ++z;
            v.SyncPos();
        }
        Commit();
    }

    public void Align(string how)
    {
        var list = Sel.Where(v => !v.It.Locked).ToList();
        if (list.Count < 2) return;
        var b = list.Select(v => v.Bounds()).Aggregate(Rect.Union);
        foreach (var v in list)
        {
            var s = v.Sz;
            switch (how)
            {
                case "left": v.It.X = b.Left; break;
                case "top": v.It.Y = b.Top; break;
                case "hcenter": v.It.X = Math.Round(b.Left + b.Width / 2 - s.Width / 2); break;
            }
            v.SyncPos();
        }
        Commit();
    }

    public void WrapInFrame()
    {
        var list = Sel.Where(v => v.It.Kind != Kind.Frame).ToList();
        if (list.Count == 0) return;
        var b = list.Select(v => v.Bounds()).Aggregate(Rect.Union);
        b.Inflate(40, 40);
        var it = new Item { Kind = Kind.Frame, X = Math.Round(b.X), Y = Math.Round(b.Y - 10), W = Math.Round(b.Width), H = Math.Round(b.Height + 10), Color = "blue", Title = Loc.T("kind.frame") };
        var v = AddItem(it, commit: true);
        BeginEdit(v);
    }

    // =============================================================== context menu
    Point? ctxWorld;

    void ContextMenuAt(Point sp, CardView card)
    {
        var w = ToWorld(sp);
        var cm = new ContextMenu();
        MenuItem M(string text, string icon, Action a, string gesture = null)
        {
            var mi = new MenuItem { Header = text, Icon = icon == null ? null : Icons.Get(icon, 16), InputGestureText = gesture ?? "" };
            mi.Click += (s, e) => a();
            cm.Items.Add(mi);
            return mi;
        }
        if (card != null)
        {
            if (!Sel.Contains(card)) Select(new[] { card });
            if (card.CanEdit) M(Loc.T("ctx.edit"), "pen", () => BeginEdit(card), "Enter");
            if (card is ImageCard) M(Loc.T("ctx.enlarge"), "eye", card.Open);
            if (card is LinkCard) { M(Loc.T("ctx.preview"), "eye", card.Open); M(Loc.T("ctx.openInBrowser"), "external", () => OpenUrl(card.It.Url)); }
            if (card is FileCard or VideoCard) M(Loc.T("ctx.open"), "external", card.Open);
            if (card.It.IsMediaKind && Store.PathOf(card.It) is string p && File.Exists(p)) M(Loc.T("ctx.showInFolder"), "folder", () => Native.ShowInFolder(p));
            cm.Items.Add(new Separator());
            M(Sel.All(v => v.It.Star) ? Loc.T("ctx.unstar") : Loc.T("ctx.star"), "star", ToggleStar, "Ctrl+B");
            M(Loc.T("ctx.copy"), "copy", () => CopySel(false), "Ctrl+C");
            M(Loc.T("ctx.duplicate"), "copy", Duplicate, "Ctrl+D");
            M(Loc.T("ctx.forward"), "front", () => StepLayer(1), "Alt+↑");
            M(Loc.T("ctx.backward"), "backz", () => StepLayer(-1), "Alt+↓");
            M(Loc.T("ctx.toFront"), "front", () => ToFront(true), "Alt+Shift+↑");
            M(Loc.T("ctx.toBack"), "backz", () => ToFront(false), "Alt+Shift+↓");
            if (Sel.Count > 1) { M(Loc.T("ctx.arrange"), "arrange", Arrange); M(Loc.T("ctx.scatter"), "scatter", Scatter); }
            M(Loc.T("ctx.wrapFrame"), "frame", WrapInFrame, "Ctrl+G");
            var mv = new MenuItem { Header = Loc.T("ctx.moveToPage"), Icon = Icons.Get("page", 16) };
            foreach (var s in Host.Book.Sections)
            {
                var sm = new MenuItem { Header = s.Name };
                foreach (var pg in s.Pages.Where(pg => pg != Page).Take(40))
                {
                    var target = pg;
                    var pm = new MenuItem { Header = pg.Title };
                    pm.Click += (o, e) => { var items = Sel.Select(v => v.It).ToList(); RemoveCards(Sel.ToList()); Commit(); Host.MoveToPage(items, target); };
                    sm.Items.Add(pm);
                }
                if (sm.Items.Count > 0) mv.Items.Add(sm);
            }
            cm.Items.Add(mv);
            M(Sel.All(v => v.It.Locked) ? Loc.T("ctx.unlock") : Loc.T("ctx.lock"), "lock", ToggleLock);
            cm.Items.Add(new Separator());
            M(Loc.T("ctx.delete"), "trash", () => DeleteCards(Sel.ToList()), "Del");
        }
        else
        {
            void Add(string t, string ic, Kind k, string g)
            {
                var mi = M(t, ic, () => { HideGhost(); ctxWorld = w; AddAtCenter(k); }, g);
                mi.MouseEnter += (s, e) => ShowGhost(k, NewItem(k, w, centered: false));
                mi.MouseLeave += (s, e) => HideGhost();
            }
            cm.Closed += (s, e) => HideGhost();
            var wr = M(Loc.T("ctx.write"), "write", () => Write(w), "W");
            wr.MouseEnter += (s, e) => ShowGhost(Kind.Note, PlannedText(w));
            wr.MouseLeave += (s, e) => HideGhost();
            Add(Loc.T("kind.note"), "sticky", Kind.Note, "N");
            Add(Loc.T("kind.list"), "list", Kind.List, "L");
            Add(Loc.T("ctx.heading"), "heading", Kind.Heading, "T");
            Add(Loc.T("ctx.image"), "image", Kind.Image, null);
            Add(Loc.T("ctx.video"), "video", Kind.Video, null);
            Add(Loc.T("kind.audioRec"), "mic", Kind.Audio, null);
            Add(Loc.T("ctx.link"), "link", Kind.Link, null);
            Add(Loc.T("ctx.file"), "file", Kind.File, null);
            Add(Loc.T("kind.frame"), "frame", Kind.Frame, null);
            // shapes: a submenu, one row per shape (added where the menu was opened)
            var shm = new MenuItem { Header = Loc.T("ctx.shape"), Icon = Icons.Get("shapes", 16) };
            foreach (var id in Shapes.All)
            {
                var sid = id;
                var mi = new MenuItem { Header = Shapes.Name(id), Icon = Shapes.Preview(id, false, 16, null, 1.6) };
                if (((Grid)mi.Icon).Children[0] is System.Windows.Shapes.Path ip)
                    Icons.FollowText(ip);
                mi.Click += (s, e) => { HideGhost(); AddShape(sid, w); };
                shm.Items.Add(mi);
            }
            cm.Items.Add(shm);
            M(Loc.T("ctx.sticker"), "sticker", () => { HideGhost(); StickerPicker(this, PlacementMode.MousePoint, w); });
            cm.Items.Add(new Separator());
            var paste = M(Loc.T("ctx.paste"), "copy", () => Paste(w), "Ctrl+V");
            M(Loc.T("ctx.selectAll"), "arrange", SelectAll, "Ctrl+A");
            M(Loc.T("ctx.fitAll"), "fit", Fit, "Ctrl+9");
        }
        cm.PlacementTarget = this;
        if (card == null)
        {
            // on empty space the menu opens left of the cursor so the preview of the card to add shows on the right
            cm.Placement = PlacementMode.Relative;
            cm.HorizontalOffset = sp.X - 240; cm.VerticalOffset = sp.Y - 8;
            cm.Opened += (s, e) => { cm.HorizontalOffset = sp.X - cm.ActualWidth - 2; };
        }
        cm.IsOpen = true;
    }

    // =============================================================== preview of the card to add
    FrameworkElement ghost;

    /// <summary>Where the card will go when added from the toolbar (same as the preview).</summary>
    public Item PlannedItem(Kind k)
    {
        var it = NewItem(k, ViewCenterWorld);
        if (k is not (Kind.Image or Kind.Video or Kind.File or Kind.Audio or Kind.Link)) FreeSpot(it);
        return it;
    }

    public void ShowGhost(Kind k, Item it)
    {
        HideGhost();
        double gw = it.W, gh = k is Kind.Note ? 150 : k == Kind.List ? 140 : k == Kind.Link ? 120 : k == Kind.File ? 76 : it.H;
        var acc = (Brush)Application.Current.Resources["C.Accent"];
        var sw = Pal.Get(it.Color);
        string icon = k switch { Kind.Note => "sticky", Kind.List => "list", Kind.Heading => "heading", Kind.Image => "image", Kind.Video => "video", Kind.Audio => "mic", Kind.Link => "link", Kind.File => "file", Kind.Frame => "frame", _ => "plus" };
        string name = it.KindName;
        FrameworkElement inner;
        Brush fill = Pal.Br(sw.Fill);
        if (k == Kind.Image)
        {
            fill = Pal.Br("#FBFAF6");
            inner = new Border { Margin = new Thickness(12, 12, 12, 44), Background = Pal.Br("#33808080"), Child = Icons.Get("image", 34, 1.6, Pal.Br("#99808080")) };
            gh = 300;
        }
        else if (k == Kind.Heading)
        {
            fill = Brushes.Transparent;
            inner = new TextBlock { Text = Loc.T("kind.heading"), FontFamily = U.Hand, FontSize = 36 * U.HandK, Foreground = acc, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            gw = 190; gh = 64;
        }
        else if (it.IsText)
        {
            // the lines that will be written on
            fill = Brushes.Transparent; gh = PageText.Row * 3;
            inner = new TextBlock { Text = name, FontSize = PageText.Size, Foreground = acc, Margin = new Thickness(5, 3, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        }
        else if (k == Kind.Frame)
        {
            fill = new SolidColorBrush(Color.FromArgb(40, U.Col(sw.Accent).R, U.Col(sw.Accent).G, U.Col(sw.Accent).B));
            inner = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Children = { Icons.Get(icon, 34, 1.6, Pal.Br(sw.Accent)), new TextBlock { Text = name, FontSize = 16, Foreground = Pal.Br(sw.Accent), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 6, 0, 0) } } };
        }
        else
        {
            inner = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                Children = { Icons.Get(icon, 30, 1.7, Pal.Br(sw.Ink)), new TextBlock { Text = name, FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = Pal.Br(sw.Ink), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 6, 0, 0) } }
            };
        }
        var b = new Border
        {
            Width = gw, Height = gh, Background = fill, CornerRadius = new CornerRadius(k is Kind.Note or Kind.Image ? 3 : 12), Child = inner,
            BorderThickness = new Thickness(2), BorderBrush = acc, Opacity = 0, IsHitTestVisible = false,
            RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new RotateTransform(it.Rot), Effect = CardView.ShadowSoft
        };
        var dash = new System.Windows.Shapes.Rectangle { Stroke = acc, StrokeThickness = 2, StrokeDashArray = { 4, 3 }, RadiusX = b.CornerRadius.TopLeft, RadiusY = b.CornerRadius.TopLeft, IsHitTestVisible = false };
        b.BorderThickness = new Thickness(0);
        var g = new Grid { Width = gw, Height = gh, IsHitTestVisible = false, Children = { b, dash } };
        g.RenderTransformOrigin = new Point(0.5, 0.5);
        g.RenderTransform = new RotateTransform(it.Rot);
        b.RenderTransform = null;
        b.Opacity = 1;
        g.Opacity = 0;
        Canvas.SetLeft(g, it.X); Canvas.SetTop(g, it.Y);
        Panel.SetZIndex(g, int.MaxValue - 1);
        World.Children.Add(g);
        g.BeginAnimation(OpacityProperty, new DoubleAnimation(0.72, TimeSpan.FromMilliseconds(120)));
        ghost = g;
    }

    public void TestGhost(Kind? k, Point w) { if (k is Kind kk) ShowGhost(kk, PlannedItem(kk)); else HideGhost(); }

    public void HideGhost()
    {
        if (ghost != null) World.Children.Remove(ghost);
        ghost = null;
    }

    public static void OpenUrl(string url)
    {
        try { if (!string.IsNullOrEmpty(url)) Native.Open(url); } catch { }
    }

    // =============================================================== export
    /// <summary>Writes the page's entire content as PNG (backdrop included).</summary>
    public void ExportPng(string path, double scale = 2)
    {
        EndEdit();
        var sel = Sel.ToList();
        ClearSelection();
        UpdateLayout();
        var b = ContentBounds();
        b.Inflate(40, 40);
        double maxSide = 12000;
        scale = Math.Min(scale, maxSide / Math.Max(b.Width, b.Height));
        int w = (int)(b.Width * scale), h = (int)(b.Height * scale);
        var bd = Look.Backdrop(Page);
        var paper = Look.Paper(Page);
        void Paint(DrawingContext dc)
        {
            bd.Render(dc, w, h, 30);
            // paper pattern (in world coordinates)
            if (paper is "lines" or "grid" or "dots")
            {
                var pc = bd.PatternColor;
                var pen = new Pen(new SolidColorBrush(pc), Math.Max(1, scale * 0.8)); pen.Freeze();
                double step = PatternLayer.Step;
                double y0 = Math.Ceiling(b.Y / step) * step, x0 = Math.Ceiling(b.X / step) * step;
                if (paper == "dots")
                {
                    var db = new SolidColorBrush(Color.FromArgb((byte)Math.Min(255, pc.A * 2.4), pc.R, pc.G, pc.B)); db.Freeze();
                    for (double y = y0; y < b.Bottom; y += step) for (double x = x0; x < b.Right; x += step) dc.DrawEllipse(db, null, new Point((x - b.X) * scale, (y - b.Y) * scale), 1.2 * scale, 1.2 * scale);
                }
                else
                {
                    for (double y = y0; y < b.Bottom; y += step) dc.DrawLine(pen, new Point(0, (y - b.Y) * scale), new Point(w, (y - b.Y) * scale));
                    if (paper == "grid") for (double x = x0; x < b.Right; x += step) dc.DrawLine(pen, new Point((x - b.X) * scale, 0), new Point((x - b.X) * scale, h));
                }
            }
        }
#if MAC
        MacDraw.ExportPng(path, w, h, Paint, World, xf, scale, b);
#else
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            Paint(dc);
            // cards: via a copy of the world canvas (untransformed)
            var vb = new VisualBrush(World) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top, ViewboxUnits = BrushMappingMode.Absolute, Viewbox = b, ViewportUnits = BrushMappingMode.Absolute, Viewport = new Rect(0, 0, b.Width, b.Height) };
            dc.PushTransform(new ScaleTransform(scale, scale));
            dc.DrawRectangle(vb, null, new Rect(0, 0, b.Width, b.Height));
            dc.Pop();
        }
        // VisualBrush ignores the root visual's transform; temporarily reset the canvas transform
        var keep = xf.Matrix;
        xf.Matrix = Matrix.Identity;
        World.UpdateLayout();
        var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        xf.Matrix = keep;
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(rtb));
        using (var fs = File.Create(path)) enc.Save(fs);
#endif
        Select(sel);
    }
}
