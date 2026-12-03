using System.Text.RegularExpressions;

namespace TalkMe.Core;

public sealed class DictEntry
{
    /// <summary>Was die Erkennung schreibt (z. B. "klot").</summary>
    public string Heard { get; set; } = "";
    /// <summary>Was stattdessen eingefuegt werden soll (z. B. "Claude").</summary>
    public string Write { get; set; } = "";
}

/// <summary>
/// Regelbasiertes Aufraeumen nach der Erkennung (offline, schnell): Fuellwoerter, Sprachbefehle
/// ("neue Zeile", "neuer Absatz"), eigenes Woerterbuch. Reihenfolge: Woerterbuch -> Fuellwoerter -> Befehle -> Feinschliff.
/// </summary>
public static class TextCleaner
{
    public sealed class Options
    {
        public bool RemoveFillers { get; set; } = true;
        public bool VoiceCommands { get; set; } = true;
        public List<DictEntry> Dictionary { get; set; } = new();
    }

    // Fuellwoerter nur als ganze Woerter, inkl. umgebender Kommas.
    private static readonly Regex Fillers = new(
        @"(?<=^|[\s,.;:!?])(?:äh+m*|ähm+|öh+m*|hm+|mhm|uh+m*|umm+)(?=$|[\s,.;:!?])[,]?",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex NewParagraph = new(@"[,.;:]?\s*\bneuer\s+absatz\b[,.;:]?\s*", RegexOptions.IgnoreCase);
    private static readonly Regex NewLine = new(@"[,;:]?\s*\bneue\s+zeile\b[,.;:]?\s*", RegexOptions.IgnoreCase);

    public static string Clean(string text, Options o)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        string s = text;

        foreach (var e in o.Dictionary)
        {
            if (string.IsNullOrWhiteSpace(e.Heard)) continue;
            var pattern = @"(?<![\p{L}\p{N}])" + Regex.Escape(e.Heard.Trim()).Replace(@"\ ", @"\s+") + @"(?![\p{L}\p{N}])";
            s = Regex.Replace(s, pattern, e.Write, RegexOptions.IgnoreCase);
        }

        if (o.RemoveFillers)
        {
            // ", äh," -> beide Kommas gehoerten nur zum Fuellwort
            s = Regex.Replace(s, @",\s*(?:äh+m*|ähm+|öh+m*|hm+|mhm|uh+m*|umm+)\s*,", "", RegexOptions.IgnoreCase);
            s = Fillers.Replace(s, "");
            s = Regex.Replace(s, @"\s+,", ",");          // "Ich , also" -> "Ich, also"
            s = Regex.Replace(s, @",\s*,", ",");
            s = Regex.Replace(s, @"^[\s,]+", "");        // Komma am Anfang
            s = Regex.Replace(s, @",\s*([.!?])", "$1");  // ", ." -> "."
        }

        if (o.VoiceCommands)
        {
            // Satzende-Punkt vor "neuer Absatz" bleibt erhalten, Komma vor "neue Zeile" auch (Briefgruss).
            s = Regex.Replace(s, @"([.!?])\s*neuer\s+absatz\b[,.;:]?\s*", "$1\n\n", RegexOptions.IgnoreCase);
            s = NewParagraph.Replace(s, "\n\n");
            s = Regex.Replace(s, @"(,)\s*neue\s+zeile\b[,.;:]?\s*", "$1\n", RegexOptions.IgnoreCase);
            s = NewLine.Replace(s, "\n");
        }

        // Feinschliff: Leerzeichen, Grossschreibung am Satz- und Zeilenanfang.
        s = Regex.Replace(s, @"[ \t]{2,}", " ");
        s = Regex.Replace(s, @"[ \t]*\n[ \t]*", "\n");
        s = s.Trim();
        s = Regex.Replace(s, @"(^|\n|[.!?]\s+)(\p{Ll})", m => m.Groups[1].Value + m.Groups[2].Value.ToUpperInvariant());
        return s;
    }
}
