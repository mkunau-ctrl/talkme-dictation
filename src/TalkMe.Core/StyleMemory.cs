using System.Text.RegularExpressions;

namespace TalkMe.Core;

/// <summary>Ein gelerntes Beispiel: so wurde erkannt (Roh) und so hat der Nutzer es am Ende bekommen (Text).</summary>
public sealed record StyleExample(string Raw, string Text);

/// <summary>
/// Stil-Gedaechtnis aus dem Verlauf (history.json = die Datenbank): holt zu einem neuen Diktat die aehnlichsten frueheren Diktate
/// als Beispiele fuer die KI und lernt Woerter, die die Glaettung wiederholt korrigiert hat (z. B. "Cloud" -> "Claude").
/// Reine Logik ohne Netz; Texte werden nie geloggt.
/// </summary>
public static class StyleMemory
{
    private static readonly Regex Token = new(@"[\p{L}\p{N}][\p{L}\p{N}\-]*", RegexOptions.Compiled);

    private static bool Usable(HistoryEntry e) =>
        !e.NotRecognized && !string.IsNullOrWhiteSpace(e.Text) && !string.IsNullOrWhiteSpace(e.Raw)
        && Words(e.Text) is >= 5 and <= 80;

    private static int Words(string s) => s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;

    private static HashSet<string> Set(string s) =>
        Token.Matches(s).Select(m => m.Value.ToLowerInvariant()).Where(t => t.Length >= 3).ToHashSet();

    /// <summary>Die <paramref name="k"/> aehnlichsten Beispiele (Wortueberschneidung des Rohtexts), bei Gleichstand die neuesten.</summary>
    public static IReadOnlyList<StyleExample> Similar(IEnumerable<HistoryEntry> entries, string input, int k = 3)
    {
        if (k <= 0 || string.IsNullOrWhiteSpace(input)) return Array.Empty<StyleExample>();
        var query = Set(input);
        return entries.Where(Usable)
            .Where(e => !string.Equals(e.Raw!.Trim(), input.Trim(), StringComparison.Ordinal))
            .Select(e =>
            {
                var s = Set(e.Raw!);
                int inter = s.Count(query.Contains);
                double score = inter == 0 ? 0 : (double)inter / (s.Count + query.Count - inter);
                return (e, score);
            })
            .OrderByDescending(x => x.score).ThenByDescending(x => x.e.Time)
            .Take(k)
            .Select(x => new StyleExample(x.e.Raw!.Trim(), x.e.Text.Trim()))
            .ToList();
    }

    /// <summary>
    /// Woerter, die in fertigen Texten stehen, im Rohtext aber anders erkannt waren, und mindestens <paramref name="minCount"/>-mal vorkommen.
    /// Nur Eigennamen/Fachwoerter (Grossbuchstabe, Bindestrich oder Ziffer). Haeufigste zuerst.
    /// </summary>
    public static List<string> LearnedTerms(IEnumerable<HistoryEntry> entries, int minCount = 2, int max = 40)
    {
        var counts = new Dictionary<string, (int Count, Dictionary<string, int> Forms)>(StringComparer.OrdinalIgnoreCase);
        foreach (var e in entries.Where(Usable))
        {
            var raw = Set(e.Raw!);
            foreach (Match m in Token.Matches(e.Text))
            {
                string w = m.Value;
                if (w.Length < 3 || raw.Contains(w.ToLowerInvariant())) continue;
                bool name = char.IsUpper(w[0]) || w.Contains('-') || w.Any(char.IsDigit);
                if (!name) continue;
                if (!counts.TryGetValue(w, out var c)) c = (0, new Dictionary<string, int>(StringComparer.Ordinal));
                c.Forms[w] = c.Forms.GetValueOrDefault(w) + 1;
                counts[w] = (c.Count + 1, c.Forms);
            }
        }
        return counts.Values.Where(c => c.Count >= minCount)
            .OrderByDescending(c => c.Count)
            .Select(c => c.Forms.OrderByDescending(f => f.Value).First().Key)
            .Take(max).ToList();
    }

    /// <summary>Fester Wortschatz zuerst, gelernte Begriffe danach, ohne Doppelte (Gross-/Kleinschreibung egal).</summary>
    public static List<string> Merge(IEnumerable<string> fixedVocabulary, IEnumerable<string> learned)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var r = new List<string>();
        foreach (var w in fixedVocabulary.Concat(learned))
            if (!string.IsNullOrWhiteSpace(w) && seen.Add(w.Trim())) r.Add(w.Trim());
        return r;
    }
}
