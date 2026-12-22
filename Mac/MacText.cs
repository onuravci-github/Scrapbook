using System.Text.RegularExpressions;

namespace Scrapbook;

/// <summary>Shortcut names in Mac notation: "Ctrl+Shift+T" → "⇧⌘T". The order of the signs is Apple's (⌃⌥⇧⌘).</summary>
public static class MacText
{
    static readonly Regex Combo = new(@"\b((?:Ctrl|Alt|Shift)\+)+", RegexOptions.Compiled);

    public static string Keys(string s) => string.IsNullOrEmpty(s) ? s : s == "Del" ? "⌫" : Combo.Replace(s, m => (m.Value.Contains("Alt") ? "⌥" : "") + (m.Value.Contains("Shift") ? "⇧" : "") + (m.Value.Contains("Ctrl") ? "⌘" : "")).Replace("Ctrl ", "⌘");
}
