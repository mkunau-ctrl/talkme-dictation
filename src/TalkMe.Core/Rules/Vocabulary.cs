using System.Text;
using System.Text.RegularExpressions;

namespace TalkMe.Core.Rules;

/// <summary>Koelner Phonetik: gleich klingende deutsche Woerter bekommen denselben Ziffern-Code.</summary>
public static class ColognePhonetic
{
    public static string Encode(string word)
    {
        var letters = new StringBuilder();
        foreach (char ch in word.ToUpperInvariant())
        {
            switch (ch)
            {
                case 'Ä': letters.Append('A'); break;
                case 'Ö': letters.Append('O'); break;
                case 'Ü': letters.Append('U'); break;
                case 'ß': case 'ẞ': letters.Append('S'); break;
                default: if (ch is >= 'A' and <= 'Z') letters.Append(ch); break;
            }
        }
        string w = letters.ToString();
        var codes = new StringBuilder();
        for (int i = 0; i < w.Length; i++)
        {
            char c = w[i];
            char prev = i > 0 ? w[i - 1] : '\0';
            char next = i + 1 < w.Length ? w[i + 1] : '\0';
            string code = c switch
            {
                'A' or 'E' or 'I' or 'J' or 'O' or 'U' or 'Y' => "0",
                'H' => "",
                'B' => "1",
                'P' => next == 'H' ? "3" : "1",
                'D' or 'T' => next is 'C' or 'S' or 'Z' ? "8" : "2",
                'F' or 'V' or 'W' => "3",
                'G' or 'K' or 'Q' => "4",
                'C' => i == 0
                    ? (next is 'A' or 'H' or 'K' or 'L' or 'O' or 'Q' or 'R' or 'U' or 'X' ? "4" : "8")
                    : (prev is 'S' or 'Z' ? "8" : (next is 'A' or 'H' or 'K' or 'O' or 'Q' or 'U' or 'X' ? "4" : "8")),
                'X' => prev is 'C' or 'K' or 'Q' ? "8" : "48",
                'L' => "5",
                'M' or 'N' => "6",
                'R' => "7",
                'S' or 'Z' => "8",
                _ => "",
            };
            codes.Append(code);
        }
        // doppelte Ziffern hintereinander zusammenfassen, dann alle 0 ausser am Anfang entfernen
        var result = new StringBuilder();
        char last = '\0';
        foreach (char d in codes.ToString())
        {
            if (d == last) continue;
            last = d;
            if (d != '0' || result.Length == 0) result.Append(d);
        }
        return result.ToString();
    }
}

/// <summary>
/// Persoenlicher Fachwortschatz: ersetzt falsch gehoerte Woerter ("E Schoter", "Wisper floh") durch die richtige Schreibweise
/// ("E-Scooter", "Wispr Flow"), wenn sie ähnlich klingen (Koelner Phonetik) UND ähnlich geschrieben sind (Editierabstand).
/// Absichtlich vorsichtig: kurze Begriffe (&lt; 5 Buchstaben) nur exakt, Beugungen ("Claudes") bleiben unberuehrt.
/// </summary>
public static class Vocabulary
{
    private static readonly Regex Token = new(@"\p{L}+", RegexOptions.CultureInvariant);

    private sealed record Term(string Text, string Letters, string Code);

    public static string Apply(string text, IReadOnlyCollection<string> terms)
    {
        if (string.IsNullOrWhiteSpace(text) || terms.Count == 0) return text;
        var list = new List<Term>();
        foreach (var t in terms)
        {
            string letters = LettersOnly(t);
            if (letters.Length >= 5) list.Add(new Term(t.Trim(), letters, ColognePhonetic.Encode(letters)));
        }
        if (list.Count == 0) return text;

        var matches = Token.Matches(text);
        var sb = new StringBuilder();
        int pos = 0;
        for (int i = 0; i < matches.Count; i++)
        {
            var m = matches[i];
            // zuerst zwei Woerter zusammen ("E Schoter", "Wisper floh"), nur wenn nur ein Leerzeichen oder Bindestrich dazwischen steht
            if (i + 1 < matches.Count)
            {
                var n = matches[i + 1];
                string gap = text.Substring(m.Index + m.Length, n.Index - (m.Index + m.Length));
                if (gap is " " or "-")
                {
                    var hit = Find(m.Value + n.Value, list);
                    if (hit != null)
                    {
                        sb.Append(text, pos, m.Index - pos).Append(hit.Text);
                        pos = n.Index + n.Length;
                        i++;
                        continue;
                    }
                }
            }
            var single = Find(m.Value, list);
            if (single != null)
            {
                sb.Append(text, pos, m.Index - pos).Append(single.Text);
                pos = m.Index + m.Length;
            }
        }
        return pos == 0 ? text : sb.Append(text, pos, text.Length - pos).ToString();
    }

    private static Term? Find(string candidate, List<Term> terms)
    {
        string cand = LettersOnly(candidate);
        if (cand.Length < 4) return null;
        string candCode = ColognePhonetic.Encode(cand);
        Term? best = null;
        int bestDist = int.MaxValue;
        foreach (var t in terms)
        {
            if (cand == t.Letters) return null; // schon richtig geschrieben
            if (cand.Contains(t.Letters, StringComparison.Ordinal) || t.Letters.Contains(cand, StringComparison.Ordinal))
                continue; // Beugung/Teilwort ("Claudes", "Kälte", "Scooter" in "E-Scooter")
            int limit = t.Letters.Length >= 8 ? 2 : 1;
            int dist = Levenshtein(cand, t.Letters);
            if (dist > limit) continue;
            int codeDist = Levenshtein(candCode, t.Code);
            int codeLimit = t.Letters.Length >= 8 ? 1 : 0;
            if (codeDist > codeLimit) continue;
            if (dist < bestDist) { best = t; bestDist = dist; }
        }
        return best;
    }

    private static string LettersOnly(string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (char c in s) if (char.IsLetter(c)) sb.Append(char.ToLowerInvariant(c));
        return sb.ToString();
    }

    private static int Levenshtein(string a, string b)
    {
        var prev = new int[b.Length + 1];
        var cur = new int[b.Length + 1];
        for (int j = 0; j <= b.Length; j++) prev[j] = j;
        for (int i = 1; i <= a.Length; i++)
        {
            cur[0] = i;
            for (int j = 1; j <= b.Length; j++)
                cur[j] = Math.Min(Math.Min(prev[j] + 1, cur[j - 1] + 1), prev[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
            (prev, cur) = (cur, prev);
        }
        return prev[b.Length];
    }
}
