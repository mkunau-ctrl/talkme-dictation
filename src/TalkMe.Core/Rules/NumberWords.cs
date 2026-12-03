using System.Text;
using System.Text.RegularExpressions;

namespace TalkMe.Core.Rules;

/// <summary>
/// Zahlwoerter im Diktat zu Ziffern: "achtundvierzig Volt" -> "48 Volt", "drei komma fuenf" -> "3,5",
/// "R zwei neun null" -> "R290". Kleine Zahlen ohne Einheit bleiben Woerter ("drei Kinder", "halb drei").
/// </summary>
public static class NumberWords
{
    private static readonly Dictionary<string, int> Units = new()
    {
        ["null"] = 0, ["eins"] = 1, ["zwei"] = 2, ["zwo"] = 2, ["drei"] = 3, ["vier"] = 4, ["fünf"] = 5, ["sechs"] = 6,
        ["sieben"] = 7, ["acht"] = 8, ["neun"] = 9, ["zehn"] = 10, ["elf"] = 11, ["zwölf"] = 12, ["dreizehn"] = 13,
        ["vierzehn"] = 14, ["fünfzehn"] = 15, ["sechzehn"] = 16, ["siebzehn"] = 17, ["achtzehn"] = 18, ["neunzehn"] = 19,
    };

    private static readonly Dictionary<string, int> Tens = new()
    {
        ["zwanzig"] = 20, ["dreißig"] = 30, ["dreissig"] = 30, ["vierzig"] = 40, ["fünfzig"] = 50, ["sechzig"] = 60,
        ["siebzig"] = 70, ["siebenzig"] = 70, ["achtzig"] = 80, ["neunzig"] = 90,
    };

    // Einheiten, nach denen auch kleine Zahlen Ziffern werden.
    private static readonly HashSet<string> UnitWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "uhr", "prozent", "euro", "cent", "dollar", "grad", "volt", "ampere", "amperestunden", "ah", "watt", "wattstunden",
        "kilowatt", "kilowattstunden", "kwh", "wh", "kilometer", "km", "meter", "zentimeter", "millimeter", "kilo", "kilogramm",
        "gramm", "tonnen", "liter", "milliliter", "stunden", "minuten", "sekunden", "tage", "tagen", "wochen", "monate", "monaten",
        "jahre", "jahren", "bar", "hertz", "megabyte", "gigabyte", "terabyte", "zoll", "stück", "pixel", "mhz", "ghz",
    };

    private static readonly Regex ClockRx = new(@"\b([01]?\d|2[0-3]) Uhr ([0-5]?\d)\b(?! (?:Minuten|Sekunden|Euro|Prozent|Grad))", RegexOptions.None);
    private static readonly Regex TokenRx = new(@"^([^\p{L}\p{N}]*)([\p{L}\p{N}ß]+)([^\p{L}\p{N}]*)$", RegexOptions.None);

    /// <summary>Deutsches Zahlwort (null, eins, zwoelf, achtundvierzig, zweihundertsiebenzig, ...) -> Zahl; sonst null.</summary>
    public static int? Parse(string word)
    {
        if (string.IsNullOrEmpty(word)) return null;
        return ParseFull(word.ToLowerInvariant());
    }

    private static int? ParseFull(string w)
    {
        int idx = w.IndexOf("tausend", StringComparison.Ordinal);
        if (idx >= 0)
        {
            int? head = idx == 0 ? 1 : ParseBelow1000(w[..idx], allowEin: true);
            if (head is null || head < 1) return null;
            string rest = w[(idx + 7)..];
            if (rest.Length == 0) return head * 1000;
            int? r = ParseBelow1000(rest, allowEin: false);
            return r is null ? null : head * 1000 + r;
        }
        return ParseBelow1000(w, allowEin: false);
    }

    private static int? ParseBelow1000(string w, bool allowEin)
    {
        int idx = w.IndexOf("hundert", StringComparison.Ordinal);
        if (idx >= 0)
        {
            int head;
            if (idx == 0) head = 1;
            else
            {
                string h = w[..idx];
                if (h == "ein") head = 1;
                else if (Units.TryGetValue(h, out int hv) && hv is >= 2 and <= 9) head = hv;
                else return null;
            }
            string rest = w[(idx + 7)..];
            if (rest.Length == 0) return head * 100;
            int? r = ParseBelow100(rest, allowEin: false);
            return r is null || r == 0 ? null : head * 100 + r;
        }
        return ParseBelow100(w, allowEin);
    }

    private static int? ParseBelow100(string w, bool allowEin)
    {
        if (allowEin && w == "ein") return 1;
        if (Units.TryGetValue(w, out int u)) return u;
        if (Tens.TryGetValue(w, out int t)) return t;
        int und = w.IndexOf("und", StringComparison.Ordinal);
        if (und > 0)
        {
            string a = w[..und], b = w[(und + 3)..];
            int unit;
            if (a == "ein") unit = 1;
            else if (Units.TryGetValue(a, out unit) && unit is >= 2 and <= 9) { }
            else return null;
            if (Tens.TryGetValue(b, out int tens)) return tens + unit;
        }
        return null;
    }

    private readonly record struct Tok(string Lead, string Core, string Trail, string Raw);

    private static Tok Split(string raw)
    {
        var m = TokenRx.Match(raw);
        return m.Success ? new Tok(m.Groups[1].Value, m.Groups[2].Value, m.Groups[3].Value, raw) : new Tok("", "", "", raw);
    }

    private static bool IsUnit(Tok t) => t.Core.Length > 0 && UnitWords.Contains(t.Core);

    /// <summary>Wendet alle Zahlenregeln auf einen Text an (Zeilenumbrueche bleiben erhalten).</summary>
    public static string Apply(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return text;
        var lines = text.Split('\n');
        for (int i = 0; i < lines.Length; i++) lines[i] = ApplyLine(lines[i]);
        return string.Join("\n", lines);
    }

    private static string ApplyLine(string line)
    {
        var toks = line.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(Split).ToList();
        var outp = new List<string>();
        bool lastWasNumber = false;
        for (int i = 0; i < toks.Count; i++)
        {
            var t = toks[i];
            if (t.Core.Length == 0) { outp.Add(t.Raw); lastWasNumber = false; continue; }

            // "Wart"/"Wat"/"Fad"/"Watte"/"Wad" nach Zahl -> Watt (Fehlhoerungen aus echten Diktaten)
            if (lastWasNumber && (t.Core.Equals("wart", StringComparison.OrdinalIgnoreCase) || t.Core.Equals("wat", StringComparison.OrdinalIgnoreCase) || t.Core.Equals("fad", StringComparison.OrdinalIgnoreCase) || t.Core.Equals("wad", StringComparison.OrdinalIgnoreCase)))
            {
                outp.Add(t.Lead + "Watt" + t.Trail);
                lastWasNumber = false;
                continue;
            }

            // Codes: Grossbuchstabe + Zahlwort(e): "R zwei neun null" -> R290, "E zwölf" -> E12
            if (t.Core.Length == 1 && char.IsUpper(t.Core[0]) && t.Lead.Length == 0 && t.Trail.Length == 0 && i + 1 < toks.Count)
            {
                int? first = toks[i + 1].Lead.Length == 0 ? Parse(toks[i + 1].Core) : null;
                if (first is not null)
                {
                    int j = i + 1;
                    string digits;
                    if (first <= 9)
                    {
                        var sb = new StringBuilder();
                        while (j < toks.Count && j < i + 7 && toks[j].Lead.Length == 0 && Parse(toks[j].Core) is int d and <= 9)
                        {
                            sb.Append(d);
                            bool endClause = toks[j].Trail.Length > 0;
                            j++;
                            if (endClause) break;
                        }
                        digits = sb.ToString();
                    }
                    else { digits = first.ToString()!; j = i + 2; }
                    outp.Add(t.Core + digits + toks[j - 1].Trail);
                    i = j - 1;
                    lastWasNumber = false;
                    continue;
                }
            }

            int? n = t.Core.Equals("ein", StringComparison.OrdinalIgnoreCase) ? 1 : Parse(t.Core);
            if (n is null) { outp.Add(t.Raw); lastWasNumber = false; continue; }

            // Dezimal: "drei komma fünf (null)" -> 3,5
            if (t.Core.Length > 3 && i + 2 < toks.Count && t.Trail.Length == 0
                && toks[i + 1].Core.Equals("komma", StringComparison.OrdinalIgnoreCase) && toks[i + 1].Trail.Length == 0
                && Parse(toks[i + 2].Core) is <= 9)
            {
                var frac = new StringBuilder();
                int j = i + 2;
                while (j < toks.Count && Parse(toks[j].Core) is int d2 and <= 9)
                {
                    frac.Append(d2);
                    bool endClause = toks[j].Trail.Length > 0;
                    j++;
                    if (endClause) break;
                }
                outp.Add(t.Lead + n + "," + frac + toks[j - 1].Trail);
                i = j - 1;
                lastWasNumber = true;
                continue;
            }

            bool nextIsUnit = i + 1 < toks.Count && t.Trail.Length == 0 && IsUnit(toks[i + 1]);
            bool isEin = t.Core.Equals("ein", StringComparison.OrdinalIgnoreCase);
            bool convert = isEin ? nextIsUnit : (n >= 13 || nextIsUnit);
            if (convert) { outp.Add(t.Lead + n + t.Trail); lastWasNumber = true; }
            else { outp.Add(t.Raw); lastWasNumber = false; }
        }

        string joined = string.Join(" ", outp);
        // "Watt Stunden" / "Ampere Stunden" / "Kilowatt Stunden" -> zusammen
        joined = Regex.Replace(joined, @"\b(Kilowatt|Milliampere|Ampere|Watt)\s+Stunden\b", "$1stunden", RegexOptions.IgnoreCase);
        // "14 Uhr 30" -> "14:30 Uhr"
        return ClockRx.Replace(joined, m => $"{m.Groups[1].Value}:{int.Parse(m.Groups[2].Value):00} Uhr");
    }
}
