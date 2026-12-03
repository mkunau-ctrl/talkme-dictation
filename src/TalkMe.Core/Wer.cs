using System.Text;

namespace TalkMe.Core;

/// <summary>Wortfehlerrate (WER): Anteil falscher, fehlender oder zusaetzlicher Woerter. Gross/klein und Satzzeichen zaehlen nicht.</summary>
public static class Wer
{
    public static string[] Normalize(string text)
    {
        var sb = new StringBuilder(text.Length);
        foreach (char c in text.ToLowerInvariant())
            sb.Append(char.IsLetterOrDigit(c) ? c : ' ');
        return sb.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries);
    }

    public static int Edits(string reference, string hypothesis)
    {
        var r = Normalize(reference);
        var h = Normalize(hypothesis);
        var prev = new int[h.Length + 1];
        var cur = new int[h.Length + 1];
        for (int j = 0; j <= h.Length; j++) prev[j] = j;
        for (int i = 1; i <= r.Length; i++)
        {
            cur[0] = i;
            for (int j = 1; j <= h.Length; j++)
            {
                int sub = prev[j - 1] + (r[i - 1] == h[j - 1] ? 0 : 1);
                cur[j] = Math.Min(sub, Math.Min(prev[j] + 1, cur[j - 1] + 1));
            }
            (prev, cur) = (cur, prev);
        }
        return prev[h.Length];
    }

    public static double Rate(IEnumerable<(string Reference, string Hypothesis)> pairs)
    {
        long edits = 0, words = 0;
        foreach (var (r, h) in pairs)
        {
            edits += Edits(r, h);
            words += Normalize(r).Length;
        }
        return words == 0 ? 0 : (double)edits / words;
    }
}
