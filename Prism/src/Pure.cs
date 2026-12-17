using System;
using System.Collections.Generic;
using System.Linq;

namespace Prism;

// Unity-free logic, unit-tested by tests/Prism.Tests.

/// <summary>How a tile was hit. Stable across game versions (the game's own HitMargin gets renumbered).</summary>
public enum Judgement {
    TooEarly, VeryEarly, EarlyPerfect, Perfect, LatePerfect, VeryLate, TooLate,
    Multipress, Miss, Overload, Auto, Overpress, Midspin, Unknown,
}

public static class Pure {
    /// <summary>Game margin name → Judgement. Pure (unit-tested).</summary>
    public static Judgement Judge(string name) => name switch {
        "Perfect" or "PerfectMinus" or "XPerfect" or "PerfectPlus" => Judgement.Perfect,
        "FailMiss" => Judgement.Miss,
        "FailOverload" => Judgement.Overload,
        "OverPress" => Judgement.Overpress,
        _ => Enum.TryParse(name, out Judgement j) ? j : Judgement.Unknown,
    };

    /// <summary>Compare "1.2.10" vs "1.2.9", "1.0.0-beta2" vs "1.0.0". &gt;0 if a is newer. </summary>
    public static int CompareVersions(string a, string b) {
        static (int[] nums, string pre) Parse(string v) {
            v = (v ?? "").Trim().TrimStart('v', 'V');
            int dash = v.IndexOfAny(new[] { '-', ' ', '+' });
            string core = dash >= 0 ? v.Substring(0, dash) : v;
            string pre = dash >= 0 ? v.Substring(dash + 1) : "";
            int[] nums = core.Split('.').Select(p => int.TryParse(p, out int n) ? n : 0).ToArray();
            return (nums, pre);
        }
        var (an, ap) = Parse(a);
        var (bn, bp) = Parse(b);
        for(int i = 0; i < Math.Max(an.Length, bn.Length); i++) {
            int x = i < an.Length ? an[i] : 0, y = i < bn.Length ? bn[i] : 0;
            if(x != y) return x.CompareTo(y);
        }
        if(ap == bp) return 0;
        if(ap == "") return 1;   // release beats prerelease
        if(bp == "") return -1;
        return string.CompareOrdinal(ap, bp);
    }
}

/// <summary>Fuzzy name matching used to survive renames. Pure logic (unit-tested).</summary>
public static class NameMatch {
    /// <summary>Best rename candidate for <paramref name="wanted"/>, or null if nothing is close or it's ambiguous.
    /// Order: case-insensitive equal → same words in any order (MarginTracker ~ TrackerMargin)
    /// → small edit distance (AddHit ~ AddHits).</summary>
    public static string Best(IEnumerable<string> candidates, string wanted) {
        if(string.IsNullOrEmpty(wanted)) return null;
        List<string> list = candidates.Where(c => !string.IsNullOrEmpty(c)).Distinct().ToList();

        List<string> ci = list.Where(c => string.Equals(c, wanted, StringComparison.OrdinalIgnoreCase)).ToList();
        if(ci.Count == 1) return ci[0];

        string key = WordKey(wanted);
        List<string> words = list.Where(c => WordKey(c) == key).ToList();
        if(words.Count == 1) return words[0];
        if(words.Count > 1) return null;

        // Spelling-level fuzz only for longer names: "Hit"→"Hint" is a different thing, "AddHit"→"AddHits" isn't.
        if(wanted.Length < 6) return null;
        int limit = wanted.Length / 6;
        string best = null;
        int bestD = int.MaxValue, ties = 0;
        foreach(string c in list) {
            if(Math.Abs(c.Length - wanted.Length) > limit) continue;
            int d = Distance(c.ToLowerInvariant(), wanted.ToLowerInvariant());
            if(d < bestD) { bestD = d; best = c; ties = 0; }
            else if(d == bestD) ties++;
        }
        return bestD <= limit && ties == 0 ? best : null;
    }

    /// <summary>"scrMarginTracker" → "margin|scr|tracker" (sorted lowercase words).</summary>
    public static string WordKey(string name) {
        var words = new List<string>();
        var cur = new System.Text.StringBuilder();
        for(int i = 0; i < name.Length; i++) {
            char ch = name[i];
            bool boundary = ch == '_' || ch == '.' ||
                (char.IsUpper(ch) && cur.Length > 0 && (!char.IsUpper(name[i - 1]) || (i + 1 < name.Length && char.IsLower(name[i + 1])))) ||
                (char.IsDigit(ch) != (cur.Length > 0 && char.IsDigit(cur[cur.Length - 1])) && cur.Length > 0);
            if(boundary && cur.Length > 0) { words.Add(cur.ToString().ToLowerInvariant()); cur.Clear(); }
            if(ch != '_' && ch != '.') cur.Append(ch);
        }
        if(cur.Length > 0) words.Add(cur.ToString().ToLowerInvariant());
        words.Sort(StringComparer.Ordinal);
        return string.Join("|", words);
    }

    static int Distance(string a, string b) {
        int[] prev = new int[b.Length + 1], cur = new int[b.Length + 1];
        for(int j = 0; j <= b.Length; j++) prev[j] = j;
        for(int i = 1; i <= a.Length; i++) {
            cur[0] = i;
            for(int j = 1; j <= b.Length; j++)
                cur[j] = Math.Min(Math.Min(cur[j - 1] + 1, prev[j] + 1), prev[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
            (prev, cur) = (cur, prev);
        }
        return prev[b.Length];
    }
}
