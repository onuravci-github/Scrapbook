using System.Text.Json;

namespace Scrapbook.Core;

/// <summary>
/// Per-page undo / redo: a JSON snapshot of the cards after each operation.
/// Memory limits: at most <see cref="MaxSteps"/> steps and <see cref="MaxChars"/> characters in total per page;
/// history is kept for the <see cref="MaxPages"/> most recently visited pages, older ones are forgotten.
/// </summary>
public sealed class History
{
    sealed class St { public List<string> Undo = new(), Redo = new(); public string Cur; public long Chars; public long Used; }
    readonly Dictionary<string, St> map = new();
    public const int MaxSteps = 60;
    public const long MaxChars = 6_000_000;     // ~12 MB UTF-16, per page (undo + redo)
    public const int MaxPages = 8;
    long clock;

    static string Snap(Page p) => JsonSerializer.Serialize(p.Items, Json.Opt);

    St Get(Page p)
    {
        if (!map.TryGetValue(p.Id, out var s))
        {
            s = new St { Cur = Snap(p) };
            map[p.Id] = s;
            if (map.Count > MaxPages)
            {
                var oldest = map.Where(kv => kv.Value != s).OrderBy(kv => kv.Value.Used).First().Key;
                map.Remove(oldest);
            }
        }
        s.Used = ++clock;
        return s;
    }

    public void Touch(Page p) => Get(p);

    /// <summary>Called when a change is finished. False if nothing changed.</summary>
    public bool Commit(Page p)
    {
        var s = Get(p);
        var now = Snap(p);
        if (now == s.Cur) return false;
        s.Undo.Add(s.Cur); s.Chars += s.Cur.Length;
        foreach (var r in s.Redo) s.Chars -= r.Length;
        s.Redo.Clear();
        s.Cur = now;
        Trim(s);
        return true;
    }

    /// <summary>If the step or size limit is exceeded, drop the oldest undo steps (at least 1 step is kept).</summary>
    static void Trim(St s)
    {
        while (s.Undo.Count > 1 && (s.Undo.Count > MaxSteps || s.Chars > MaxChars))
        {
            s.Chars -= s.Undo[0].Length;
            s.Undo.RemoveAt(0);
        }
    }

    public bool CanUndo(Page p) => p != null && map.TryGetValue(p.Id, out var s) && s.Undo.Count > 0;
    public bool CanRedo(Page p) => p != null && map.TryGetValue(p.Id, out var s) && s.Redo.Count > 0;

    public List<Item> Undo(Page p)
    {
        var s = Get(p);
        if (s.Undo.Count == 0) return null;
        s.Redo.Add(s.Cur);
        s.Cur = s.Undo[^1];
        s.Undo.RemoveAt(s.Undo.Count - 1);
        s.Chars += s.Redo[^1].Length - s.Cur.Length;
        return JsonSerializer.Deserialize<List<Item>>(s.Cur, Json.Opt);
    }

    public List<Item> Redo(Page p)
    {
        var s = Get(p);
        if (s.Redo.Count == 0) return null;
        s.Undo.Add(s.Cur);
        s.Cur = s.Redo[^1];
        s.Redo.RemoveAt(s.Redo.Count - 1);
        s.Chars += s.Undo[^1].Length - s.Cur.Length;
        return JsonSerializer.Deserialize<List<Item>>(s.Cur, Json.Opt);
    }

    public void Forget(Page p) { if (p != null) map.Remove(p.Id); }
    public void Clear() => map.Clear();

    /// <summary>Tests/metrics: number of pages kept, steps and total characters.</summary>
    public (int pages, int steps, long chars) Stats() => (map.Count, map.Values.Sum(s => s.Undo.Count + s.Redo.Count), map.Values.Sum(s => s.Chars));
}
