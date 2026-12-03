using System.Text;
using System.Text.RegularExpressions;
using TalkMe.Core.Rules;

namespace TalkMe.Core.Prompt;

// Prompt-Modus: aus einem gesprochenen Auftrag ("Prompt: bau mir ...") einen sauber gegliederten Auftrag fuer Coding-Agenten machen.
// Port von Flow (leonschmidt020-bot/flow, MIT): windows/src/agentPrompt/core.ts (Auslöser `match`, Regel-Gliederung `structure`).
// Weggelassen: automatische Erkennung langer Auftraege (detect), Ziel-App/Fenstertitel-Kontext, Claude-CLI-Anbindung (spaeter, optional).
// Alles offline und ohne KI; der Text verlaesst den Rechner nicht.

/// <summary>Ergebnis der Ausloeser-Erkennung: Diktat ohne Ausloeser, erkannter Ausloeser, stand er am Ende.</summary>
public sealed record TriggerMatch(string Body, string Phrase, bool AtEnd);

internal static class PromptText
{
    public static int Words(string s) => s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;

    public static string CapFirst(string s)
    {
        if (s.Length == 0 || !char.IsLower(s[0])) return s;
        return char.ToUpperInvariant(s[0]) + s.Substring(1);
    }

    /// <summary>Swift trimmingCharacters(whitespacesAndNewlines + punctuationCharacters)</summary>
    public static string TrimWsPunct(string s) => Regex.Replace(s, @"^[\s\p{P}]+|[\s\p{P}]+$", "");

    public static string TrimSet(string s, string set)
    {
        int lo = 0, hi = s.Length;
        while (lo < hi && set.IndexOf(s[lo]) >= 0) lo++;
        while (hi > lo && set.IndexOf(s[hi - 1]) >= 0) hi--;
        return s.Substring(lo, hi - lo);
    }
}

/// <summary>Erkennt "Prompt: ...", "Ich mache jetzt einen Prompt ...", "... mach daraus einen Prompt" (DE/EN, mit typischen Hoerfehlern).</summary>
public static class PromptTrigger
{
    private const RegexOptions I = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    // "Prompt" inkl. Hoerfehler ("Promt", "Brompt", "Prompf" ...)
    private const string P = @"(?:prompts?|promts?|prompd|prompt[ea]|brompts?|bromts?|prompf|promp|pomt|prompt's)";
    // "Agent" inkl. Hoerfehler ("Agenten", "Eigent", "Agend", "Aegent")
    private const string AGENT = @"(?:agent(?:en|s)?|agend|eigent|ägent|aged)";
    // an wen sich der Prompt richtet
    private const string WHO = @"(?:(?:den|die|das|meinen|meine|unseren|my|the)\s+)?(?:" + AGENT + @"|claude(?:\s+code)?|cloud(?:\s+code)?|codex|ki|chat\s*gpt|cursor)";
    // Fuellwoerter vor dem Ausloeser
    private const string LEAD = @"^(?:(?:okay|ok|also|so|gut|ja|äh|ähm|hm|und|well|alright|right|hey|jetzt|genau|nun)[\s,.:!…-]+){0,3}";
    private const string SEP = @"(?:\s*[:,.;!?…–—-]+\s*|\s+|$)";

    private static readonly string[] StrongStart =
    {
        // Ich mache jetzt (mal) einen (neuen) (Agent-)Prompt / ich diktier dir einen Prompt
        @"ich\s+(?:mach(?:e)?|schreib(?:e)?|bau(?:e)?|diktier(?:e)?|sprech(?:e)?)\s+(?:dir\s+|euch\s+)?(?:jetzt\s+)?(?:mal\s+)?(?:schnell\s+)?(?:einen|ein|nen|'nen|n)\s+(?:neuen\s+|kurzen\s+|langen\s+)?(?:" + AGENT + @"[\s-]*)?" + P + @"(?:\s+(?:für|an)\s+" + WHO + @")?",
        // Ich moechte / will / muss (jetzt) einen Prompt machen/schreiben/erstellen
        @"ich\s+(?:möchte|moechte|will|muss|würde\s+gerne?|wuerde\s+gerne?|brauche)\s+(?:jetzt\s+)?(?:mal\s+)?(?:schnell\s+)?(?:einen|ein|nen|'nen|n)\s+(?:neuen\s+|kurzen\s+|langen\s+|ausführlichen\s+)?(?:" + AGENT + @"[\s-]*)?" + P + @"(?:\s+(?:für|an)\s+" + WHO + @")?(?:\s+(?:machen|schreiben|bauen|erstellen|diktieren|formulieren))?",
        // Jetzt kommt ein Prompt
        @"(?:jetzt\s+)?(?:kommt|folgt)\s+(?:jetzt\s+)?(?:ein(?:en)?|der|mein)\s+(?:neuer\s+)?(?:" + AGENT + @"[\s-]*)?" + P + @"(?:\s+(?:für|an)\s+" + WHO + @")?",
        // Agent-Prompt / Agenten Prompt (fuer Claude)
        AGENT + @"[\s-]*" + P + @"(?:\s+(?:für|an|for)\s+" + WHO + @")?",
        // Prompt fuer den Agenten / Prompt an Claude Code
        P + @"\s+(?:für|an|for|to)\s+" + WHO,
        // Mach (mir) daraus einen Prompt / Mach mir einen Prompt
        @"(?:mach|mache|bau|baue|schreib|schreibe)\s+(?:mir\s+|uns\s+)?(?:bitte\s+)?(?:daraus\s+|draus\s+|hieraus\s+|davon\s+)?(?:bitte\s+)?(?:einen|ein|nen)\s+(?:guten\s+|starken\s+)?(?:" + AGENT + @"[\s-]*)?" + P + @"(?:\s+(?:daraus|draus))?",
        // Neuer Prompt / Prompt-Modus
        @"(?:neuer|neuen|new)\s+(?:" + AGENT + @"[\s-]*)?" + P,
        P + @"[\s-]*(?:modus|mode)",
        // I'm (going to) make a prompt / let me write a prompt / here's a prompt
        @"(?:i'?m|i\s+am)\s+(?:going\s+to\s+|gonna\s+|about\s+to\s+)?(?:make|making|write|writing|do|doing|dictate|dictating|build|building)\s+(?:a|an|the)\s+(?:new\s+|quick\s+)?(?:agent\s+)?" + P + @"(?:\s+(?:for|to)\s+" + WHO + @")?",
        @"(?:let\s+me|let's|lets)\s+(?:make|write|do|dictate|build)\s+(?:a|an)\s+(?:new\s+|quick\s+)?(?:agent\s+)?" + P + @"(?:\s+(?:for|to)\s+" + WHO + @")?",
        @"(?:make|turn)\s+(?:this|that|it)\s+(?:into\s+)?(?:a|an)\s+(?:agent\s+)?" + P,
        @"here'?s\s+(?:a|an|the)\s+(?:new\s+)?(?:agent\s+)?" + P,
    };

    // Ausloeser am Ende ("..., mach daraus einen Prompt.")
    private static readonly string[] StrongEnd =
    {
        @"(?:und\s+)?(?:bitte\s+)?(?:mach|mache|bau|baue)\s+(?:mir\s+|uns\s+)?(?:bitte\s+)?(?:daraus|draus|davon|hieraus)\s+(?:bitte\s+)?(?:einen|ein|nen)\s+(?:guten\s+|starken\s+|sauberen\s+)?(?:" + AGENT + @"[\s-]*)?" + P + @"(?:\s+(?:für|an)\s+" + WHO + @")?(?:\s+bitte)?",
        @"(?:and\s+)?(?:please\s+)?(?:make|turn)\s+(?:this|that|it)\s+into\s+(?:a|an)\s+(?:good\s+|strong\s+|clean\s+)?(?:agent\s+)?" + P + @"(?:\s+(?:for|to)\s+" + WHO + @")?(?:\s+please)?",
        @"(?:das\s+)?(?:bitte\s+)?als\s+(?:" + AGENT + @"[\s-]*)?" + P + @"(?:\s+(?:für|an)\s+" + WHO + @")?(?:\s+bitte)?",
    };

    // Nach einem nackten "Prompt" am Anfang heissen diese Woerter: es geht UEBER Prompts, nicht um den Prompt-Modus
    private static readonly HashSet<string> BareBlock = new(StringComparer.Ordinal)
    {
        "ist", "war", "hat", "wird", "wurde", "sind", "waren", "engineering", "injection", "injections",
        "design", "library", "bibliothek", "vorlage", "vorlagen", "template", "templates", "is", "was",
        "has", "will", "are", "were", "der", "die", "das", "des", "caching", "cache", "länge", "fenster",
        "window", "tuning", "optimierung", "technik", "techniken", "beispiele", "examples", "ly",
    };

    private static readonly Regex LeadRe = new(LEAD, I);
    private static readonly Regex[] StartRes = StrongStart.Select(p => new Regex("^(?:" + p + ")" + SEP, I)).ToArray();
    private static readonly Regex[] EndRes = StrongEnd.Select(p => new Regex(@"(?:^|[\s,.;:!?–—-]+)(?:" + p + @")\s*[.!…]*\s*$", I)).ToArray();
    private static readonly Regex BareRe = new("^(" + P + @")\b\s*([:,.;!–—-]*)\s*", I);

    public static TriggerMatch? Match(string text)
    {
        string t = text.Trim();
        if (t.Length == 0) return null;
        int leadLen = LeadRe.Match(t) is { Success: true } lm ? lm.Length : 0;
        string rest = t.Substring(leadLen);

        // 1) starke Ausloeser am Anfang
        foreach (var re in StartRes)
        {
            var m = re.Match(rest);
            if (m.Success && m.Index == 0)
            {
                var r = Finish(rest.Substring(m.Length), PromptText.TrimWsPunct(m.Value), false);
                if (r != null) return r;
            }
        }
        // 2) starke Ausloeser am Ende
        foreach (var re in EndRes)
        {
            var m = re.Match(t);
            if (m.Success)
            {
                var r = Finish(t.Substring(0, m.Index), PromptText.TrimWsPunct(m.Value), true);
                if (r != null) return r;
            }
        }
        // 3) nacktes "Prompt" am Anfang: nur mit Satzzeichen danach ("Prompt: ...", "Promt, ...") oder einer echten Aufgabe dahinter
        var b = BareRe.Match(rest);
        if (b.Success)
        {
            string punct = b.Groups[2].Value;
            string body = rest.Substring(b.Length);
            string next = Regex.Split(body, @"[\s,.;:!?]+").FirstOrDefault(x => x.Length > 0)?.ToLowerInvariant() ?? "";
            string phrase = b.Groups[1].Value;
            if (punct.Length > 0 && !punct.All(c => c == '-'))
            {
                var r = Finish(body, phrase, false, 3);
                if (r != null) return r;
            }
            else if (!BareBlock.Contains(next) && PromptText.Words(body) >= 6)
            {
                var r = Finish(body, phrase, false, 6);
                if (r != null) return r;
            }
        }
        return null;
    }

    private static TriggerMatch? Finish(string body, string phrase, bool atEnd, int minWords = 3)
    {
        string b = body.Trim();
        b = Regex.Replace(b, @"^[\s,.;:!?…–—-]+", "");
        b = Regex.Replace(b, @"[\s,;:–—-]+$", "");
        if (PromptText.Words(b) < minWords) return null;
        if (atEnd && b.Length > 0 && ".!?".IndexOf(b[^1]) < 0) b += ".";
        return new TriggerMatch(PromptText.CapFirst(b), phrase, atEnd);
    }
}

/// <summary>Sortiert ein Diktat ohne KI in Ziel / Kontext / Aufgabe / Akzeptanzkriterien / Regeln / Offene Punkte.</summary>
public static class PromptStructurer
{
    private const RegexOptions I = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    private static readonly Regex DeWords = new(@"\b(und|der|die|das|ich|nicht|bitte|ist|mit|auf|für|dass|wir|soll|auch|mal|noch|den|dem|ein|eine|einen)\b", I);
    private static readonly Regex EnWords = new(@"\b(and|the|is|i|not|please|with|for|that|we|should|also|this|to|of|a|an|it|you)\b", I);

    private static readonly Regex Imperative = new(@"\b(bau|baue|bauen|baust|fix|fixe|fixen|fixt|implementier(?:e|en|st)?|prüf(?:e|en|st)?|pruef(?:e|en)?|check(?:e|en|st)?|teste|testen|recherchier(?:e|en)?|erstell(?:e|en)?|ergänz(?:e|en)?|änder(?:e|n)|entfern(?:e|en)?|lösch(?:e|en)?|refactor(?:e|n)?|refaktorier(?:e|en)?|analysier(?:e|en)?|debug(?:ge|gen)?|untersuch(?:e|en)?|migrier(?:e|en)?|installier(?:e|en)?|deploy(?:e|en)?|richte|stell\s+sicher|sorg(?:e)?\s+dafür|achte\s+darauf|schau\s+(?:dir\s+)?(?:mal\s+)?|guck\s+(?:dir\s+)?|lies|räum|ersetz(?:e|en)?|verschieb(?:e|en)?|benenn(?:e)?|füg(?:e)?|pass\s+(?:\w+\s+){0,3}an|build|implement|add|remove|delete|refactor|verify|investigate|research|rename|migrate|ensure|make\s+sure|look\s+into|figure\s+out|update|create|write|fix|summari[sz]e|propose|compare|evaluate|look\s+at|fass\s+(?:\w+\s+){0,4}zusammen|vergleich(?:e|en)?|schlag\s+(?:\w+\s+){0,3}vor|bewerte|dokumentier(?:e|en)?)\b", I);
    private static readonly Regex Modal = new(@"\b(bitte|soll(?:st|en|te)?|musst|müssen|muss|brauche|brauchen|ich\s+will|ich\s+möchte|wir\s+wollen|please|should|must|need\s+to|needs\s+to|i\s+want|i\s+need\s+you\s+to|kannst\s+du)\b", I);

    private static readonly Regex DiscourseRe = new(@"^(?:(?:okay|ok|also|ja|und|so|genau|naja|ach\s+ja|äh|ähm|hm|well|so\s+yeah|alright|right|und\s+dann|dann|außerdem|übrigens|also\s+quasi|quasi|sozusagen|irgendwie|halt|eben)[\s,.:!…-]+)+", I);
    private static readonly Regex PreambleRe = new(@"^(?:ich\s+mach(?:e)?\s+(?:jetzt\s+)?mal|pass\s+auf|hör\s+zu|also\s+pass\s+auf|so\s+pass\s+auf|okay\s+listen|listen|here\s+we\s+go|los\s+geht'?s)\b[\s,.:!…-]*", I);
    private static readonly Regex FillerWords = new(@"\s*\b(?:quasi|sozusagen|irgendwie|halt|eigentlich\s+so|so\s+ein\s+bisschen|like|you\s+know|kind\s+of|sort\s+of)\b(?=[\s,.])", I);

    private static readonly Regex OpenRe = new(@"(\?\s*$|\bich\s+weiß\s+(?:noch\s+)?nicht\s*(?:genau|so\s+recht)?[\s,]+(?:ob|wie|wann|welche|was|wo)\b|\bweiß\s+nicht\s*(?:genau)?[\s,]+ob\b|\bbin\s+mir\s+(?:noch\s+)?nicht\s+sicher\b|\bkeine\s+ahnung\b|\bunklar\b|\bnot\s+sure\b|\bi\s+don'?t\s+know\s+(?:if|whether|how|which)\b|\bunsure\b|\bmaybe\s+we\b|\bvielleicht\s+sollten\b|\bmüssen\s+wir\s+noch\s+(?:klären|entscheiden)\b)", I);
    private static readonly Regex RuleRe = new(@"\b(nicht|kein|keine|keinen|keinesfalls|nie|niemals|ohne|auf\s+keinen\s+fall|don'?t|do\s+not|never|without|avoid|vermeide|nichts)\b", I);
    private static readonly Regex AcceptRe = new(@"((?:tests?|build|linter|ci)\b.{0,60}\b(grün|green|laufen|durchlaufen|bestehen|pass(?:en|t)?|fehlerfrei)|\b(?:am\s+ende|danach|zum\s+schluss)\b.{0,40}\b(soll|muss|müssen|sollen)\b|\bfertig\s+ist\s+es,?\s+wenn\b|\bakzeptanz|\bdone\s+when\b|\bmust\s+pass\b|\bshould\s+pass\b|\bis\s+done\s+if\b)", I);
    private static readonly Regex ContextRe = new(@"^(es\s+geht\s+um|das\s+ist|das\s+sind|gerade|aktuell|momentan|im\s+moment|ich\s+glaube|ich\s+denke|das\s+liegt|das\s+problem|der\s+fehler|wir\s+haben|es\s+gibt|die\s+[\wäöüß-]+\s+(?:ist|sind|hat|haben)|der\s+[\wäöüß-]+\s+(?:ist|hat)|das\s+[\wäöüß-]+\s+(?:ist|hat)|it'?s|this\s+is|currently|right\s+now|the\s+problem|there\s+is|there\s+are|we\s+have|i\s+think)\b", I);
    private static readonly Regex NegStart = new(@"^(nicht|kein|keine|keinen|nie|niemals|bitte\s+nicht|bitte\s+kein\w*|don'?t|do\s+not|never|avoid|vermeide)\b", I);
    private static readonly Regex NewThought = new(@",?\s+(ach\s+ja|außerdem|übrigens|und\s+noch\s+was|by\s+the\s+way|oh\s+and|also,)\s+", I);

    /// <summary>Sprache des Diktats (nur DE/EN) - fuer Ueberschriften. Bei zu wenig Hinweisen: Deutsch.</summary>
    public static bool IsEnglish(string s)
    {
        string t = s.ToLowerInvariant();
        int de = DeWords.Matches(t).Count, en = EnWords.Matches(t).Count;
        if (de + en < 3) return false;
        return en > de * 2;
    }

    /// <summary>Diktat aufraeumen (Selbstkorrekturen, Wiederholungen, Fehlstarts, Fuellwoerter) - ohne Inhalt zu verlieren.</summary>
    public static string Clean(string s)
    {
        string t = ResolveCorrections(s);
        t = QuickPolish.CollapseRepeats(t, out _);
        t = QuickPolish.DropFalseStarts(t, out _);
        t = FillerWords.Replace(t, "");
        return Tidy.Apply(t);
    }

    // Selbstkorrektur nur aufloesen, wenn hoechstens EIN Inhaltswort (der korrigierte Wert) verschwindet; sonst alles stehen lassen,
    // damit kein Detail verloren geht (Flow haengt dann "- korrigiert: ..." an; hier vereinfacht: Originaltext behalten).
    private static readonly HashSet<string> MarkerWords = new(StringComparer.Ordinal)
    {
        "nein", "warte", "sorry", "doch", "lieber", "ich", "meine", "meinte", "eher", "besser", "also",
        "streich", "das", "no", "wait", "mean", "meant", "actually", "rather", "scratch", "that", "oder",
    };

    public static string ResolveCorrections(string s)
    {
        string r = QuickPolish.ResolveCorrections(s, out int n);
        if (n <= 0) return s;
        var before = Bag(s);
        var after = Bag(r);
        int lost = 0;
        foreach (var (k, v) in before) lost += Math.Max(0, v - (after.TryGetValue(k, out var a) ? a : 0));
        return lost <= 1 ? r : s;
    }

    private static Dictionary<string, int> Bag(string x)
    {
        var d = new Dictionary<string, int>();
        foreach (var w in x.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            string b = QuickPolish.Bare(w).ToLowerInvariant();
            if (b.Length == 0 || MarkerWords.Contains(b) || !(b.Length >= 3 || b.Any(char.IsDigit))) continue;
            d[b] = d.TryGetValue(b, out var c) ? c + 1 : 1;
        }
        return d;
    }

    public static List<string> Sentences(string s)
    {
        // Satzenden + "Ach ja"/"Außerdem" als neue Gedanken
        string t = Regex.Replace(s, @"\s*\n+\s*", ". ");
        t = NewThought.Replace(t, ". $1 ");
        var parts = new List<string>();
        var cur = new StringBuilder();
        for (int i = 0; i < t.Length; i++)
        {
            char ch = t[i];
            cur.Append(ch);
            if (ch is '.' or '!' or '?')
            {
                char next = i + 1 < t.Length ? t[i + 1] : ' ';
                // kein Schnitt in 1.7.16, 3.5, z.B., index.ts
                if (ch == '.' && !char.IsWhiteSpace(next)) continue;
                parts.Add(cur.ToString());
                cur.Clear();
            }
        }
        if (cur.ToString().Trim().Length > 0) parts.Add(cur.ToString());
        var result = new List<string>();
        foreach (var p in parts)
        {
            string x = p.Trim();
            for (int k = 0; k < 2; k++)
            {
                x = DiscourseRe.Replace(x, "");
                x = PreambleRe.Replace(x, "");
            }
            x = PromptText.CapFirst(x.Trim());
            if (PromptText.Words(x) >= 2 || x.Any(char.IsDigit)) result.Add(x);
        }
        return result;
    }

    public sealed class Sections
    {
        public string Goal = "";
        public List<string> Context = new(), Tasks = new(), Criteria = new(), Rules = new(), Open = new();
    }

    public static Sections Classify(IEnumerable<string> xs)
    {
        var s = new Sections();
        foreach (var x in xs)
        {
            bool isOpen = OpenRe.IsMatch(x);
            bool imperative = Imperative.IsMatch(x) || Modal.IsMatch(x);
            if (isOpen) { s.Open.Add(x.EndsWith('?') ? x : Regex.Replace(x, @"[.!]+$", "") + "?"); continue; }
            if (AcceptRe.IsMatch(x)) { s.Criteria.Add(x); continue; }
            bool negStart = NegStart.IsMatch(x);
            if (RuleRe.IsMatch(x) && (imperative || negStart || x.ToLowerInvariant().Contains("fass"))) { s.Rules.Add(x); continue; }
            if (!imperative && (ContextRe.IsMatch(x) || (s.Tasks.Count == 0 && s.Context.Count < 3 && !x.EndsWith('!'))))
            {
                s.Context.Add(x); continue;
            }
            s.Tasks.Add(x);
        }
        // alles war "Kontext"? Dann sind die Saetze die Aufgabe
        if (s.Tasks.Count == 0 && s.Context.Count > 0) { s.Tasks = s.Context; s.Context = new(); }
        s.Goal = Goal(s.Tasks.FirstOrDefault() ?? s.Criteria.FirstOrDefault() ?? s.Open.FirstOrDefault() ?? "");
        return s;
    }

    /// <summary>Zielsatz: die erste Aufgabe, auf eine Zeile gekuerzt (am ersten Komma nach 6 Woertern).</summary>
    public static string Goal(string s)
    {
        string g = Regex.Replace(s, @"^(bitte|please)\s+", "", I);
        var w = g.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (w.Length > 16)
        {
            var acc = new List<string>();
            foreach (var x in w)
            {
                acc.Add(x);
                if (acc.Count >= 6 && (x.EndsWith(',') || acc.Count >= 16)) break;
            }
            g = PromptText.TrimSet(string.Join(' ', acc), ", ") + " …";
        }
        return PromptText.CapFirst(g);
    }

    public static string Structure(string transcript)
    {
        bool en = IsEnglish(transcript);
        var sec = Classify(Sentences(Clean(transcript)));
        var (hGoal, hCtx, hTask, hCrit, hRules, hOpen) = en
            ? ("Goal", "Context", "Task", "Acceptance criteria", "Rules", "Open questions")
            : ("Ziel", "Kontext", "Aufgabe", "Akzeptanzkriterien", "Regeln", "Offene Punkte");

        var sb = new StringBuilder();
        sb.Append($"**{hGoal}:** {(sec.Goal.Length > 0 ? sec.Goal : (en ? "See task" : "Siehe Aufgabe"))}\n");
        if (sec.Context.Count > 0) sb.Append($"\n## {hCtx}\n").Append(string.Join('\n', sec.Context.Select(x => "- " + x))).Append('\n');
        var tasks = sec.Tasks.Count > 0 ? sec.Tasks : new List<string> { transcript.Trim() };
        sb.Append($"\n## {hTask}\n").Append(string.Join('\n', tasks.Select((x, i) => $"{i + 1}. {x}"))).Append('\n');
        var crit = sec.Criteria.Count > 0 ? sec.Criteria : new List<string> { en ? $"All items under “{hTask}” are done." : $"Alle Punkte unter „{hTask}“ sind umgesetzt." };
        sb.Append($"\n## {hCrit}\n").Append(string.Join('\n', crit.Select(x => "- " + x))).Append('\n');
        if (sec.Rules.Count > 0) sb.Append($"\n## {hRules}\n").Append(string.Join('\n', sec.Rules.Select(x => "- " + x))).Append('\n');
        if (sec.Open.Count > 0) sb.Append($"\n## {hOpen}\n").Append(string.Join('\n', sec.Open.Select(x => "- " + x))).Append('\n');
        return sb.ToString().Trim();
    }
}
