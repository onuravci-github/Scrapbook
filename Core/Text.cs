using System.Text;
using System.Text.RegularExpressions;

namespace Scrapbook.Core;

public static class Txt
{
    /// <summary>Search-folded form that ignores case and Turkish diacritics.
    /// The Turkish/accented char literals below (dotted capital I, s-cedilla, ...) are required data for the folding map.</summary>
    public static string Fold(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        var sb = new StringBuilder(s.Length);
        foreach (var ch in s)
        {
            char c = ch switch
            {
                '\u0130' or 'I' or '\u0131' or '\u00ee' or '\u00ce' => 'i',
                '\u015e' or '\u015f' => 's', '\u011e' or '\u011f' => 'g', '\u00dc' or '\u00fc' or '\u00fb' => 'u', '\u00d6' or '\u00f6' => 'o', '\u00c7' or '\u00e7' => 'c',
                'Â' or 'â' => 'a',
                _ => char.ToLowerInvariant(ch)
            };
            sb.Append(c);
        }
        return sb.ToString();
    }

    /// <summary>Whether every query term occurs in the text (on folded text).</summary>
    public static bool Matches(string foldedHay, string[] foldedTerms)
    {
        foreach (var t in foldedTerms) if (!foldedHay.Contains(t)) return false;
        return true;
    }

    public static string[] Terms(string q) => Fold(q ?? "").Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);

    /// <summary>A short excerpt around the match.</summary>
    public static string Snippet(string text, string[] terms, int len = 90)
    {
        text = (text ?? "").Replace('\n', ' ').Replace('\r', ' ');
        var f = Fold(text);
        int at = terms.Length == 0 ? 0 : Math.Max(0, f.IndexOf(terms[0], StringComparison.Ordinal));
        int start = Math.Max(0, at - len / 3);
        var s = text.Substring(start, Math.Min(len, text.Length - start)).Trim();
        return (start > 0 ? "…" : "") + s + (start + len < text.Length ? "…" : "");
    }

    static readonly Regex TagRx = new(@"(?<![\w&])#([\p{L}\p{N}_\-]{2,30})", RegexOptions.Compiled);
    public static IEnumerable<string> HashTags(string s)
    {
        if (string.IsNullOrEmpty(s)) yield break;
        foreach (Match m in TagRx.Matches(s)) yield return m.Groups[1].Value;
    }

    static readonly Regex UrlRx = new(@"^(https?://|www\.)[^\s]+$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    public static bool IsUrl(string s)
    {
        s = s?.Trim();
        if (string.IsNullOrEmpty(s) || s.Length > 2000 || s.Contains('\n')) return false;
        return UrlRx.IsMatch(s);
    }

    public static string NormUrl(string s)
    {
        s = s.Trim();
        if (s.StartsWith("www.", StringComparison.OrdinalIgnoreCase)) s = "https://" + s;
        return s;
    }

    public static string Size(long b) => b < 1024 ? b + " B" : b < 1048576 ? (b / 1024.0).ToString("0") + " KB" : b < 1073741824 ? (b / 1048576.0).ToString("0.0") + " MB" : (b / 1073741824.0).ToString("0.00") + " GB";

    public static string Time(double sec)
    {
        if (double.IsNaN(sec) || sec < 0) sec = 0;
        var t = TimeSpan.FromSeconds(sec);
        return t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"m\:ss");
    }

    public static string Ago(DateTime d)
    {
        var s = DateTime.Now - d;
        if (s.TotalMinutes < 1) return Loc.T("ago.now");
        if (s.TotalHours < 1) return Loc.F("ago.min", (int)s.TotalMinutes);
        if (s.TotalDays < 1) return Loc.F("ago.hour", (int)s.TotalHours);
        if (s.TotalDays < 2) return Loc.T("ago.yesterday");
        if (s.TotalDays < 7) return Loc.F("ago.days", (int)s.TotalDays);
        return Notebook.DateText(d);
    }
}
