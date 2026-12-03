using System.Text.RegularExpressions;

namespace TalkMe.Core.Rules;

/// <summary>
/// Eigene Regeln (nicht aus Flow): Umgangssprache zu Schriftsprache, E-Komposita, typische Erkennungsfehler,
/// Fuellphrasen im Stil "Stark". Nur eindeutige Faelle, damit nichts Richtiges kaputtgeht.
/// </summary>
public static class SpeechCleanup
{
    // ganze Woerter; der erste Buchstabe uebernimmt die Gross-/Kleinschreibung des Originals
    private static readonly (string from, string to)[] Words =
    {
        ("hab", "habe"), ("nich", "nicht"), ("nix", "nichts"), ("nen", "einen"), ("nem", "einem"), ("ner", "einer"),
        ("daß", "dass"), ("gibts", "gibt es"), ("ma", "mal"), ("ham", "haben"), ("isses", "ist es"), ("wars", "war es"),
        ("hats", "hat es"), ("wirds", "wird es"), ("gehts", "geht es"), ("kanns", "kann es"), ("willste", "willst du"),
        ("haste", "hast du"), ("biste", "bist du"), ("kannste", "kannst du"), ("musste", "musst du"), ("sollste", "sollst du"),
    };

    // Erkennungsfehler und Komposita (Phrase -> richtig)
    private static readonly (string from, string to)[] Phrases =
    {
        ("e schoter", "E-Scooter"), ("e scooter", "E-Scooter"), ("e scooters", "E-Scooter"), ("e bike", "E-Bike"), ("e bikes", "E-Bikes"),
        ("e mail", "E-Mail"), ("e mails", "E-Mails"), ("e auto", "E-Auto"), ("e roller", "E-Roller"), ("e book", "E-Book"),
        ("e commerce", "E-Commerce"), ("e learning", "E-Learning"), ("e akku", "E-Akku"),
        ("kühl schrank", "Kühlschrank"), ("kälte mittel", "Kältemittel"), ("ver dichter", "Verdichter"),
        ("ampere stunden", "Amperestunden"), ("watt stunden", "Wattstunden"), ("kilowatt stunden", "Kilowattstunden"),
    };

    // Fuellwoerter/-phrasen, die nur im Stil "Stark" entfernt werden
    private static readonly string[] StrongFillers =
    {
        "halt", "irgendwie", "sozusagen", "quasi", "naja", "na ja", "ja also", "oder so", "ich sag mal", "sag ich mal",
        "ehrlich gesagt", "im Grunde genommen", "im Prinzip",
    };

    private static readonly HashSet<string> KeepDoubled = new() { "sehr", "ja", "nein", "nee", "so", "doch", "bla", "mehr", "immer", "ganz", "viel", "wirklich", "bye", "hallo", "gut", "klar", "toll", "super", "lang" };

    private const RegexOptions Opt = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    private static string Phrase(string p) => string.Join(@"\s+", p.Split(' ').Select(Regex.Escape));

    private static readonly (Regex rx, string to)[] PhraseRx =
        Phrases.Select(x => (new Regex(@"(?<![\p{L}\p{N}])" + Phrase(x.from) + @"(?![\p{L}\p{N}])", Opt), x.to)).ToArray();

    private static readonly (Regex rx, string to)[] WordRx =
        Words.Select(x => (new Regex(@"(?<![\p{L}\p{N}'’])" + Regex.Escape(x.from) + @"(?![\p{L}\p{N}'’])", Opt), x.to)).ToArray();

    private static readonly Regex RepeatRx = new(@"(?<![\p{L}\p{N}])(\p{L}{2,12})(?:\s+\1(?![\p{L}\p{N}]))+", Opt);
    private static readonly Regex NeNoun = new(@"(?<![\p{L}\p{N}'’])ne(?= \p{Lu}\p{Ll})", RegexOptions.None);
    private static readonly Regex SoN = new(@"(?<![\p{L}\p{N}])so\s?['’]n(?![\p{L}])", Opt);
    private static readonly Regex Ne = new(@"(?<![\p{L}\p{N}])['’]ne(?![\p{L}])", Opt);
    private static readonly Regex N = new(@"(?<![\p{L}\p{N}])['’]n(?![\p{L}])", Opt);
    private static readonly Regex SpaceBeforePunct = new(@"\s+([.,!?])", Opt);

    private static readonly (Regex between, Regex plain)[] FillerRx =
        StrongFillers.Select(f => (new Regex(@",\s*" + Phrase(f) + @"\s*,", Opt),
                                   new Regex(@"(?<![\p{L}\p{N}])" + Phrase(f) + @"(?![\p{L}\p{N}]),?\s*", Opt))).ToArray();

    public static string Apply(string text, PolishStyle style)
    {
        if (string.IsNullOrWhiteSpace(text)) return text;
        string s = text;

        foreach (var (rx, to) in PhraseRx) s = rx.Replace(s, to);
        foreach (var (rx, to) in WordRx)
            s = rx.Replace(s, m => char.IsUpper(m.Value[0]) ? char.ToUpperInvariant(to[0]) + to[1..] : to);

        // Einzelwort-Wiederholungen: "den den Kunden" -> "den Kunden" (Betonungen wie "sehr sehr" bleiben)
        s = RepeatRx.Replace(s, m => KeepDoubled.Contains(m.Groups[1].Value.ToLowerInvariant()) ? m.Value : m.Groups[1].Value);

        // so'n -> so ein, 'ne -> eine, 'n -> ein (nur mit Apostroph, sonst zu mehrdeutig)
        s = NeNoun.Replace(s, "eine");
        s = SoN.Replace(s, "so ein");
        s = Ne.Replace(s, "eine");
        s = N.Replace(s, "ein");

        if (style == PolishStyle.Stark)
        {
            foreach (var (between, plain) in FillerRx)
            {
                s = between.Replace(s, ",");
                s = plain.Replace(s, "");
            }
            s = SpaceBeforePunct.Replace(s, "$1").Trim();
        }
        return s;
    }
}
