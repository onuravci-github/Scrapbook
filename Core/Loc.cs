using System.Globalization;
using System.Reflection;
#if !MAC
using System.Windows.Markup;
#endif

namespace Scrapbook.Core;

/// <summary>
/// EN/TR strings. Language files: Localization\Strings.en.txt / Strings.tr.txt (embedded resources).
/// Format: UTF-8, one key=value per line; \n is a newline, # starts a comment. A missing key falls back to English, then to the key itself.
/// </summary>
public static class Loc
{
    public static string Lang { get; private set; } = "en";
    public static CultureInfo Culture { get; private set; } = CultureInfo.GetCultureInfo("en-US");
    static Dictionary<string, string> cur = new(), en = new();
    static readonly HashSet<string> missing = new();

    /// <summary>"tr" if the Windows UI language is Turkish, otherwise "en".</summary>
    public static string Detect()
    {
        return CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "tr" ? "tr" : "en";
    }

    /// <summary>lang: "en", "tr" or null/empty (= follow the Windows language).</summary>
    public static void Init(string lang)
    {
        if (lang is not ("en" or "tr")) lang = Detect();
        en = Load("en");
        cur = lang == "en" ? en : Load(lang);
        Lang = lang;
        Culture = CultureInfo.GetCultureInfo(lang == "tr" ? "tr-TR" : "en-US");
        CultureInfo.DefaultThreadCurrentUICulture = Culture;
        Thread.CurrentThread.CurrentUICulture = Culture;
    }

    static Dictionary<string, string> Load(string lang)
    {
        var d = new Dictionary<string, string>(StringComparer.Ordinal);
        Read(d, $"Strings.{lang}.txt");
#if MAC
        foreach (var k in d.Keys.ToList()) d[k] = MacText.Keys(d[k]);   // Ctrl+Z → ⌘Z
        Read(d, $"Strings.mac.{lang}.txt");                             // texts that differ on a Mac
#endif
        return d;
    }

    static void Read(Dictionary<string, string> d, string file)
    {
        try
        {
            using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(file);
            if (s == null) return;
            using var r = new StreamReader(s, System.Text.Encoding.UTF8);
            string line;
            while ((line = r.ReadLine()) != null)
            {
                if (line.Length == 0 || line[0] == '#') continue;
                int i = line.IndexOf('=');
                if (i <= 0) continue;
                d[line[..i].Trim()] = line[(i + 1)..].Replace("\\n", "\n");
            }
        }
        catch (Exception e) { Store.Log("language file: " + e.Message); }
    }

    public static bool Has(string key) => cur.ContainsKey(key) || en.ContainsKey(key);

    public static string T(string key)
    {
        if (key == null) return "";
        if (cur.TryGetValue(key, out var v) || en.TryGetValue(key, out v)) return v;
        lock (missing) if (missing.Add(key)) Store.Log("missing string: " + key);
        return key;
    }

    public static string F(string key, params object[] args)
    {
        try { return string.Format(Culture, T(key), args); }
        catch (FormatException) { Store.Log("format error: " + key); return T(key); }
    }

    public static string Upper(string s) => s?.ToUpper(Culture);
    public static string Lower(string s) => s?.ToLower(Culture);

    /// <summary>Tests/audit: key differences between the two language files.</summary>
    public static (List<string> onlyEn, List<string> onlyTr) Diff()
    {
        var e = Load("en"); var t = Load("tr");
        return (e.Keys.Except(t.Keys).ToList(), t.Keys.Except(e.Keys).ToList());
    }

    // ---------------------------------------------------------------- dates
    public static string MonthName(int m) => Culture.DateTimeFormat.GetMonthName(m);
    public static string DayName(DayOfWeek d) => Culture.DateTimeFormat.GetDayName(d);
    public static string ShortDay(DayOfWeek d) => Culture.DateTimeFormat.GetAbbreviatedDayName(d);
    public static string ShortMonth(int m) => Culture.DateTimeFormat.GetAbbreviatedMonthName(m).TrimEnd('.');
}

#if !MAC
/// <summary>XAML: {l:T key}  (xmlns:l="clr-namespace:Scrapbook.Core")</summary>
[MarkupExtensionReturnType(typeof(string))]
public sealed class TExtension : MarkupExtension
{
    public TExtension() { }
    public TExtension(string key) { Key = key; }
    [ConstructorArgument("key")] public string Key { get; set; }
    public override object ProvideValue(IServiceProvider sp) => Loc.T(Key);
}
#endif
