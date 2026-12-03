using System.Text.RegularExpressions;

namespace TalkMe.Core.Rules;

/// <summary>
/// Eigene Regeln (nicht aus Flow) gegen typische Fehler der Spracherkennung: falsche Satzenden mitten im Satz
/// ("Der Akku hat. Achtundvierzig Volt"), falsche Fragezeichen, "dass Es", fehlende Kommas vor Nebensatz-Woertern.
/// Prinzip wie bei QuickPolish: lieber nichts aendern als falsch aendern.
/// </summary>
public static class SentenceFix
{
    // Woerter, mit denen kein Satz endet -> der Punkt danach ist ein Erkennungsfehler.
    private static readonly HashSet<string> NoSentenceEnd = new()
    {
        "der", "die", "das", "den", "dem", "des", "ein", "eine", "einen", "einem", "einer", "mein", "meine", "meinen", "meinem", "dein", "deine",
        "seine", "unser", "unsere", "ihre", "diese", "dieser", "dieses", "diesen", "jede", "jeder", "jedes",
        "und", "oder", "aber", "denn", "weil", "dass", "wenn", "ob", "als", "obwohl", "damit", "sodass", "falls", "bevor", "nachdem", "sondern", "sowie",
        "bis", "durch", "für", "gegen", "in", "ohne", "seit", "über", "unter", "von", "zum", "zur", "im", "am", "beim", "vom",
        "sehr", "zwischen", "wegen", "während", "etwa", "ungefähr", "circa", "ca",
    };

    // Beenden auch echte Saetze ("..., die sie suchen muessen.", "Ich komme mit.", "alles schon."): nur vor einer Zahl ist der Punkt ein Fehler.
    private static readonly HashSet<string> NoSentenceEndBeforeNumber = new()
    {
        "hat", "habe", "haben", "hatte", "hatten", "wird", "werden", "wurde", "wurden", "kann", "können", "muss", "müssen", "soll", "sollen", "will", "wollen", "darf",
        "auch", "noch", "nur", "schon", "dann", "mal", "mehr", "an", "auf", "aus", "bei", "mit", "nach", "um", "vor", "zu",
    };

    private static bool StartsWithNumber(string token)
    {
        string b = QuickPolish.Bare(token);
        return b.Length > 0 && (char.IsDigit(b[0]) || NumberWords.Parse(b) != null);
    }

    // Satzanfaenge, die nach einem Fehl-Punkt klein weitergehen.
    private static readonly HashSet<string> FunctionWordStarts = new()
    {
        "der", "die", "das", "den", "dem", "des", "ein", "eine", "einen", "einem", "einer", "es", "er", "wir", "ich", "du", "ihr", "man",
        "und", "oder", "aber", "denn", "weil", "dass", "wenn", "ob", "als", "wie", "wo", "was", "wer", "wann", "warum", "obwohl", "damit", "falls",
        "mit", "von", "für", "auf", "in", "im", "am", "an", "zu", "zum", "zur", "bei", "nach", "vor", "über", "unter", "um", "aus", "nicht", "kein", "keine",
        "auch", "noch", "nur", "schon", "dann", "also", "ist", "sind", "war", "hat", "haben", "wird", "kann", "muss", "soll", "mein", "meine", "sein", "seine",
    };

    private static readonly HashSet<string> Subordinators = new() { "dass", "weil", "obwohl", "nachdem", "bevor", "falls", "sodass", "ob", "wenn" };

    // Davor steht normalerweise KEIN Komma (Konjunktion/Partikel verbindet).
    private static readonly HashSet<string> NoCommaBefore = new()
    {
        "und", "oder", "aber", "sondern", "denn", "auch", "nur", "selbst", "außer", "als", "wie", "gerade", "erst", "sowie", "sogar", "schon",
        "bis", "so", "vor", "nach", "seit", "bloß", "allein", "vielleicht", "mal", "zum", "beispiel",
    };

    private static readonly HashSet<string> LowerAfterSubordinator = new() { "es", "er", "wir", "ich", "du", "ihr", "man", "das", "der", "die", "dem", "den", "ein", "eine", "nicht", "kein", "keine" };

    private static readonly HashSet<string> QuestionWords = new()
    {
        "wer", "was", "wann", "wo", "wie", "warum", "wieso", "weshalb", "welche", "welcher", "welches", "welchen", "wohin", "woher", "womit", "wofür", "wozu",
        "kannst", "könntest", "hast", "bist", "willst", "möchtest", "sollen", "wollen", "soll", "können", "kann", "hat", "ist", "gibt", "habt", "seid", "sind",
        "darf", "dürfen", "würdest", "würde", "wird", "wirst", "habe", "muss", "musst", "müssen", "weißt", "wisst", "gehst", "kommst", "hättest", "ob", "stimmt",
        "war", "waren", "wäre", "wären", "hatte", "hätte", "wurde", "geht", "klappt", "funktioniert", "reicht", "passt", "lohnt", "gab", "braucht", "macht",
        "und", "oder", "aber", "ja", "nein", "also", "dann", "doch", "nicht", "what", "when", "where", "who", "why", "how", "which", "can", "could", "would", "should",
        "do", "does", "did", "is", "are", "were", "have", "has", "will", "shall",
    };

    private static readonly Regex InvertedQuestion = new(
        @"^(kannst|könntest|würdest|hast|bist|willst|möchtest|sollen|wollen|soll|können|habt|seid|darf|dürfen|muss|musst|gibt|ist|sind|hat|wird|wirst|hättest|gehst|kommst|weißt)\s+(du|ihr|wir|ich|sie|es|das|man|er|mal|bitte|uns|mir|dir)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly HashSet<string> KnowledgeVerbs = new()
    {
        "gucken", "schauen", "sagen", "fragen", "wissen", "weiß", "weißt", "sehen", "prüfen", "checken", "erklären", "zeigen", "erzählen",
        "klären", "nachsehen", "nachschauen", "überlegen", "herausfinden", "kontrollieren", "nachfragen", "mitteilen",
    };

    private static string LowerOf(string t) => QuickPolish.Bare(t).ToLowerInvariant();
    private static bool EndsAnyPunct(string w) => w.Length > 0 && ".!?…:;,–—".Contains(w[^1]);

    /// <summary>Falsche Satzenden mitten im Satz zusammenfuehren; wird VOR den Zahlen- und Korrekturregeln angewendet.</summary>
    public static string MergeFalseBreaks(string text)
    {
        var t = QuickPolish.Tokens(text);
        if (t.Count < 3) return text;
        var o = new List<string>(t.Count);
        for (int i = 0; i < t.Count; i++)
        {
            string w = t[i];
            if (w.EndsWith('.') && !w.EndsWith("..") && i + 1 < t.Count
                && (NoSentenceEnd.Contains(LowerOf(w)) || (NoSentenceEndBeforeNumber.Contains(LowerOf(w)) && StartsWithNumber(t[i + 1]))))
            {
                o.Add(w[..^1]);
                string next = t[i + 1];
                string nb = QuickPolish.Bare(next);
                // Funktionswoerter klein weiterfuehren, Nomen und Zahlen bleiben unveraendert
                if (nb.Length > 0 && char.IsUpper(nb[0]) && FunctionWordStarts.Contains(nb.ToLowerInvariant()))
                    t[i + 1] = char.ToLowerInvariant(next[0]) + next[1..];
                continue;
            }
            o.Add(w);
        }
        return string.Join(' ', o);
    }

    private static readonly Regex[] StrongMarkerRx = new[] { "nein warte", "nee warte", "nein moment", "nein sorry", "nein ich meine", "nein ich meinte", "oder besser gesagt" }
        .Select(m => new Regex(@"(?<=[\p{L}\p{N}])\s+(" + string.Join(@"\s+", m.Split(' ').Select(Regex.Escape)) + @")(?=\s+[\p{L}\p{N}])",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)).ToArray();

    private static readonly Regex SentenceSplit = new(@"(?<=[.!?])\s+", RegexOptions.None);

    /// <summary>Kommas um eindeutige Korrektur-Signale setzen, wenn die Erkennung keine Satzzeichen geliefert hat.</summary>
    public static string MarkCorrectionCommas(string text)
    {
        string s = text;
        foreach (var rx in StrongMarkerRx) s = rx.Replace(s, ", $1,");
        return s;
    }

    /// <summary>Nach der Glaettung: falsche "?" und "." korrigieren, Klein nach dass/weil, Kommas vor Nebensaetzen.</summary>
    public static string Fix(string text)
    {
        var lines = text.Split('\n');
        for (int li = 0; li < lines.Length; li++)
        {
            var parts = SentenceSplit.Split(lines[li]);
            for (int pi = 0; pi < parts.Length; pi++) parts[pi] = FixSentence(parts[pi]);
            lines[li] = string.Join(' ', parts);
        }
        return string.Join("\n", lines);
    }

    private static readonly Regex Greeting = new(
        @"^((?:Hallo|Hi|Hey|Moin|Servus|Liebe|Lieber|Sehr geehrte|Sehr geehrter|Guten (?:Morgen|Tag|Abend))(?: [A-ZÄÖÜ][\p{L}-]+){1,2}) (?=(?:ich|wir|du|ihr|es|das|kannst|könntest|hast|wollte|möchte|hier|bitte|vielen|danke|leider|heute|morgen|gestern)(?![\p{L}]))",
        RegexOptions.CultureInvariant);

    private static string FixSentence(string sentence)
    {
        sentence = Greeting.Replace(sentence, "$1, ");
        var t = QuickPolish.Tokens(sentence);
        if (t.Count < 3) return sentence;

        // Kleinschreibung nach Nebensatz-Woertern: "dass Es" -> "dass es"
        for (int i = 0; i + 1 < t.Count; i++)
        {
            if (!Subordinators.Contains(LowerOf(t[i]))) continue;
            string nb = QuickPolish.Bare(t[i + 1]);
            if (nb.Length > 1 && char.IsUpper(nb[0]) && LowerAfterSubordinator.Contains(nb.ToLowerInvariant()))
                t[i + 1] = char.ToLowerInvariant(t[i + 1][0]) + t[i + 1][1..];
        }

        // Komma vor Nebensatz-Woertern
        for (int i = 1; i < t.Count - 1; i++)
        {
            string w = LowerOf(t[i]);
            if (!Subordinators.Contains(w)) continue;
            string prev = t[i - 1];
            if (EndsAnyPunct(prev) || prev.EndsWith('(')) continue;
            if (NoCommaBefore.Contains(LowerOf(prev))) continue;
            if (i < 2 && w is "ob" or "wenn") continue;
            t[i - 1] = prev + ",";
        }

        // Komma vor "aber"/"sondern"/"denn" + Satzsubjekt: "klappt aber ich versuche es" -> "klappt, aber ich ..."
        for (int i = 3; i < t.Count - 1; i++)
        {
            if (LowerOf(t[i]) is not ("aber" or "sondern" or "denn")) continue;
            if (EndsAnyPunct(t[i - 1]) || LowerOf(t[i - 1]) is "und" or "oder" or "nicht" or "nur") continue;
            if (LowerOf(t[i + 1]) is "ich" or "du" or "er" or "sie" or "es" or "wir" or "ihr" or "man" or "das" or "der" or "die" or "dann" or "jetzt" or "ein" or "eine" or "kein" or "keine")
                t[i - 1] += ",";
        }

        // Komma vor indirekter Frage nach Wahrnehmungs-/Wissensverben: "gucken wie viel", "weiß wann"
        for (int i = 1; i < t.Count - 1; i++)
        {
            if (LowerOf(t[i]) is not ("wie" or "was" or "wann" or "wo" or "wer" or "warum" or "wieso" or "wohin" or "welche" or "welcher" or "welches")) continue;
            if (EndsAnyPunct(t[i - 1])) continue;
            if (KnowledgeVerbs.Contains(LowerOf(t[i - 1])) || (LowerOf(t[i - 1]) == "mal" && i >= 2 && KnowledgeVerbs.Contains(LowerOf(t[i - 2]))))
                t[i - 1] += ",";
        }

        string s = string.Join(' ', t);

        if (s.EndsWith('?'))
        {
            // Falsches "?": Satz beginnt nicht wie eine Frage
            string first = LowerOf(t[0]);
            bool questionLike = QuestionWords.Contains(first) || InvertedQuestion.IsMatch(s)
                || t.Take(3).Any(x => LowerOf(x) is "wer" or "was" or "wann" or "wo" or "wie" or "warum" or "wieso" or "welche" or "wohin");
            // Frage-Anhaengsel: "..., oder?", "..., ne?", "..., richtig?"
            if (!questionLike) questionLike = LowerOf(t[^1]) is "oder" or "ne" or "nicht" or "richtig" or "stimmt's" or "ja" or "okay" or "ok" or "gell" or "wahr" or "oder nicht" or "stimmts";
            if (!questionLike) s = s[..^1] + ".";
        }
        else if (s.EndsWith('.') && InvertedQuestion.IsMatch(s) && !s.Contains(','))
        {
            s = s[..^1] + "?"; // echte Frage ("Kannst du mir helfen.")
        }
        return s;
    }
}
