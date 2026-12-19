using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;

namespace Scrapbook.Core;

/// <summary>Link preview: title, description, site name, cover image, icon.</summary>
public sealed class LinkInfo
{
    public string Title, Desc, Site, Image, Icon;
}

public static class LinkMeta
{
    static readonly HttpClient Http = MakeClient();

    static HttpClient MakeClient()
    {
        var h = new HttpClientHandler { AutomaticDecompression = DecompressionMethods.All, AllowAutoRedirect = true, MaxAutomaticRedirections = 6 };
        var c = new HttpClient(h) { Timeout = TimeSpan.FromSeconds(10) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0 Safari/537.36");
        c.DefaultRequestHeaders.AcceptLanguage.ParseAdd(Loc.Lang == "tr" ? "tr-TR,tr;q=0.9,en;q=0.7" : "en-US,en;q=0.9");
        c.DefaultRequestHeaders.Accept.ParseAdd("text/html,application/xhtml+xml,*/*;q=0.8");
        return c;
    }

    public static string YouTubeId(string url)
    {
        if (string.IsNullOrEmpty(url)) return null;
        var m = Regex.Match(url, @"(?:youtube\.com/(?:watch\?(?:.*&)?v=|shorts/|embed/|live/)|youtu\.be/)([\w-]{11})", RegexOptions.IgnoreCase);
        return m.Success ? m.Groups[1].Value : null;
    }

    public static string Host(string url)
    {
        try { var h = new Uri(url).Host; return h.StartsWith("www.") ? h[4..] : h; } catch { return url; }
    }

    public static async Task<LinkInfo> FetchAsync(string url, CancellationToken ct = default)
    {
        var info = new LinkInfo { Site = Host(url) };
        var yt = YouTubeId(url);
        if (yt != null) info.Image = $"https://i.ytimg.com/vi/{yt}/hqdefault.jpg";

        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        using var resp = await Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
        var ctype = resp.Content.Headers.ContentType?.MediaType ?? "";
        var final = resp.RequestMessage?.RequestUri ?? new Uri(url);
        if (ctype.StartsWith("image/"))
        {
            info.Image = final.ToString();
            info.Title = Path.GetFileName(final.LocalPath);
            return info;
        }
        if (!resp.IsSuccessStatusCode && yt == null) throw new HttpRequestException("HTTP " + (int)resp.StatusCode);

        // read at most 1.5 MB
        await using var s = await resp.Content.ReadAsStreamAsync(ct);
        var buf = new MemoryStream();
        var tmp = new byte[16384];
        int n;
        while ((n = await s.ReadAsync(tmp, ct)) > 0 && buf.Length < 1_500_000) buf.Write(tmp, 0, n);
        var bytes = buf.ToArray();
        var cs = resp.Content.Headers.ContentType?.CharSet;
        var html = Decode(bytes, cs);
        Parse(html, final, info);
        return info;
    }

    static string Decode(byte[] b, string charset)
    {
        Encoding enc = null;
        try { if (!string.IsNullOrEmpty(charset)) enc = Encoding.GetEncoding(charset.Trim('"')); } catch { }
        if (enc == null)
        {
            var head = Encoding.ASCII.GetString(b, 0, Math.Min(b.Length, 4096));
            var m = Regex.Match(head, @"charset=[""']?([\w-]+)", RegexOptions.IgnoreCase);
            try { if (m.Success) enc = Encoding.GetEncoding(m.Groups[1].Value); } catch { }
        }
        if (enc == null || enc.CodePage != 65001 && enc.CodePage != 1254 && enc.CodePage != 28599 && enc.CodePage != 1252 && enc.CodePage != 28591)
            enc ??= Encoding.UTF8;
        try { return enc.GetString(b); } catch { return Encoding.UTF8.GetString(b); }
    }

    /// <summary>Extracts preview info from HTML (network-independent, testable).</summary>
    public static void Parse(string html, Uri baseUri, LinkInfo info)
    {
        var headEnd = html.IndexOf("</head>", StringComparison.OrdinalIgnoreCase);
        var head = headEnd > 0 ? html[..headEnd] : html[..Math.Min(html.Length, 300_000)];
        var meta = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match m in Regex.Matches(head, @"<meta\b[^>]*>", RegexOptions.IgnoreCase))
        {
            var tag = m.Value;
            var key = Attr(tag, "property") ?? Attr(tag, "name") ?? Attr(tag, "itemprop");
            var val = Attr(tag, "content");
            if (key != null && val != null && !meta.ContainsKey(key)) meta[key] = WebUtility.HtmlDecode(val).Trim();
        }
        string M(params string[] keys) { foreach (var k in keys) if (meta.TryGetValue(k, out var v) && v.Length > 0) return v; return null; }

        info.Title = M("og:title", "twitter:title");
        if (info.Title == null)
        {
            var t = Regex.Match(head, @"<title[^>]*>(.*?)</title>", RegexOptions.IgnoreCase | RegexOptions.Singleline);
            if (t.Success) info.Title = WebUtility.HtmlDecode(Regex.Replace(t.Groups[1].Value, @"\s+", " ")).Trim();
        }
        info.Desc = M("og:description", "twitter:description", "description");
        var site = M("og:site_name", "application-name");
        if (site != null) info.Site = site;
        var img = M("og:image:secure_url", "og:image", "og:image:url", "twitter:image", "twitter:image:src", "image");
        if (img != null && info.Image == null) info.Image = Abs(baseUri, img);

        // icon: the largest apple-touch-icon / icon
        string best = null; int bestSize = -1;
        foreach (Match m in Regex.Matches(head, @"<link\b[^>]*>", RegexOptions.IgnoreCase))
        {
            var rel = (Attr(m.Value, "rel") ?? "").ToLowerInvariant();
            if (!rel.Contains("icon")) continue;
            var href = Attr(m.Value, "href");
            if (href == null) continue;
            int size = rel.Contains("apple") ? 180 : 0;
            var sz = Attr(m.Value, "sizes");
            if (sz != null && int.TryParse(sz.Split('x')[0], out var sv)) size = sv;
            if (href.EndsWith(".svg", StringComparison.OrdinalIgnoreCase)) size = -1; // WPF cannot render svg
            if (size > bestSize || best == null) { best = href; bestSize = size; }
        }
        info.Icon = best != null && !best.EndsWith(".svg", StringComparison.OrdinalIgnoreCase) ? Abs(baseUri, best) : new Uri(baseUri, "/favicon.ico").ToString();
        if (info.Title != null && info.Title.Length > 200) info.Title = info.Title[..200];
        if (info.Desc != null && info.Desc.Length > 400) info.Desc = info.Desc[..400];
    }

    static string Attr(string tag, string name)
    {
        var m = Regex.Match(tag, @"\b" + name + @"\s*=\s*(?:""([^""]*)""|'([^']*)'|([^\s>]+))", RegexOptions.IgnoreCase);
        if (!m.Success) return null;
        return m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Success ? m.Groups[2].Value : m.Groups[3].Value;
    }

    static string Abs(Uri b, string u)
    {
        try { return new Uri(b, WebUtility.HtmlDecode(u)).ToString(); } catch { return null; }
    }

    /// <summary>Downloads an image into the media folder. At most 8 MB.</summary>
    public static async Task<string> DownloadImageAsync(string url, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(url)) return null;
        if (url.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase))
        {
            var comma = url.IndexOf(',');
            if (comma < 0 || !url[..comma].Contains("base64")) return null;
            var data = Convert.FromBase64String(url[(comma + 1)..]);
            return Store.ImportBytes(data, ExtFor(url[5..url.IndexOf(';')], null));
        }
        using var resp = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
        if (!resp.IsSuccessStatusCode) return null;
        var len = resp.Content.Headers.ContentLength ?? 0;
        if (len > 8_000_000) return null;
        var bytes = await resp.Content.ReadAsByteArrayAsync(ct);
        if (bytes.Length < 16 || bytes.Length > 8_000_000) return null;
        var mt = resp.Content.Headers.ContentType?.MediaType ?? "";
        var ext = ExtFor(mt, url);
        if (ext == null) return null;
        return Store.ImportBytes(bytes, ext);
    }

    public static string ExtFor(string mime, string url)
    {
        mime = (mime ?? "").ToLowerInvariant();
        if (mime.Contains("png")) return ".png";
        if (mime.Contains("jpeg") || mime.Contains("jpg")) return ".jpg";
        if (mime.Contains("gif")) return ".gif";
        if (mime.Contains("webp")) return ".webp";
        if (mime.Contains("icon") || mime.Contains("ico")) return ".ico";
        if (mime.Contains("bmp")) return ".bmp";
        if (mime.Contains("svg") || mime.Contains("html")) return null;
        var e = url == null ? "" : Path.GetExtension(new Uri(url, UriKind.RelativeOrAbsolute).IsAbsoluteUri ? new Uri(url).LocalPath : url).ToLowerInvariant();
        return e is ".png" or ".jpg" or ".jpeg" or ".gif" or ".webp" or ".ico" or ".bmp" ? (e == ".jpeg" ? ".jpg" : e) : ".jpg";
    }
}
