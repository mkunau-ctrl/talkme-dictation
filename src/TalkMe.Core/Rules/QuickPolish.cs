// Teile dieser Datei sind ein Port von "quickPolish.ts"/"textCleaner.ts" aus https://github.com/leonschmidt020-bot/flow
// (windows/src/core, MIT-Lizenz, Copyright (c) 2026 The Flow authors). Anpassungen: C#, kein Wortarten-Tagger
// (stattdessen kleine Wortklassen-Heuristik in WordClass), Erweiterungen siehe Kommentare.
using System.Text;
using System.Text.RegularExpressions;

namespace TalkMe.Core.Rules;

/// <summary>
/// Regelbasiertes Glaetten (offline, &lt; 5 ms): Selbstkorrekturen ("am Dienstag, nein warte, am Freitag"),
/// Wiederholungen, Fehlstarts, "erstens ..."-Listen, Schlusszeichen. Prinzip: lieber nichts aendern als falsch aendern.
/// </summary>
public static class QuickPolish
{
    public sealed record Report(int Corrections, int Repeats, int FalseStarts, int Lists, int Punctuation)
    {
        public bool Changed => Corrections + Repeats + FalseStarts + Lists + Punctuation > 0;
    }

    public static string Apply(string input) => Apply(input, out _);

    public static string Apply(string input, out Report report)
    {
        string s = input;
        s = ResolveCorrections(s, out int corr);
        s = CollapseRepeats(s, out int rep);
        s = DropFalseStarts(s, out int fs);
        s = FormatLists(s, out int lists);
        s = FinalPunctuation(s, out int punct);
        report = new Report(corr, rep, fs, lists, punct);
        return report.Changed ? Tidy.Apply(s) : input;
    }

    // ---------- Woerter ----------
    private const string PunctBare = ",.;:!?…–—-\"'„“”»«()";
    internal static string Bare(string w) => w.Trim(PunctBare.ToCharArray());
    private static string LowerOf(string t) => Bare(t).ToLowerInvariant();
    internal static List<string> Tokens(string s) => s.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
    private static string Join(IEnumerable<string> t) => string.Join(' ', t);
    private static bool EndsClause(string t) => t.Length > 0 && ",;:.!?…–—".Contains(t[^1]);
    private static bool EndsSentence(string t) => t.Length > 0 && ".!?".Contains(t[^1]);
    private static string CapFirst(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];
    private static string LowerFirst(string s) => s.Length == 0 ? s : char.ToLowerInvariant(s[0]) + s[1..];

    // ---------- Selbstkorrekturen ----------
    private enum Kind { Replace, DeletePrevious }
    private sealed record Marker(string[] Words, Kind Kind, bool NeedsCommaBefore);
    private static Marker M(string s, Kind k = Kind.Replace, bool comma = false) => new(s.Split(' '), k, comma);

    private static readonly Marker[] Markers = new[]
    {
        M("nein warte"), M("nee warte"), M("nein moment"), M("moment nein"), M("warte nein"), M("äh nein"), M("ähm nein"),
        M("oder nein"), M("nein sorry"), M("nein ich meine"), M("nein ich meinte"), M("ich meinte"), M("korrektur"),
        M("oder besser gesagt"), M("besser gesagt"), M("oder besser", Kind.Replace, true), M("ich meine", Kind.Replace, true),
        M("sorry", Kind.Replace, true),
        // Erweiterung (nicht in Flow): weitere eindeutige deutsche Signale (nur Formen, die kaum in normalen Saetzen vorkommen)
        M("nee ich meine"), M("pardon ich meine"), M("nein doch nicht"), M("ne warte"), M("nee moment"), M("verbesserung"),
        M("no wait"), M("wait no"), M("no sorry"), M("sorry i mean"), M("no i mean"), M("i meant"), M("actually make that"),
        M("actually no"), M("no actually"), M("or rather"), M("make that", Kind.Replace, true), M("i mean", Kind.Replace, true),
        M("correction", Kind.Replace, true),
        M("streich das", Kind.DeletePrevious), M("vergiss das", Kind.DeletePrevious), M("lösch das", Kind.DeletePrevious),
        M("vergiss den satz", Kind.DeletePrevious), M("lösch den satz", Kind.DeletePrevious), M("streich den satz", Kind.DeletePrevious),
        M("scratch that", Kind.DeletePrevious), M("forget that", Kind.DeletePrevious), M("delete that", Kind.DeletePrevious),
    }.OrderByDescending(x => x.Words.Length).ToArray(); // stabil

    private static readonly HashSet<string> SpeechVerbs = new() { "said", "says", "say", "asked", "told", "sagte", "sagt", "meinte", "fragte", "schrieb", "rief" };
    private static readonly HashSet<string> Particles = new() { "da", "mit", "an", "auf", "ab", "zu", "vor", "hin", "her", "los", "weg", "zurück", "vorbei", "ein", "aus" };
    private static readonly HashSet<string> SoftLead = new() { "lieber", "doch", "eher", "besser", "also", "eigentlich", "rather", "actually", "better", "instead", "maybe", "vielleicht" };

    private static (int lo, int hi, Kind kind)? FindMarker(List<string> t, int from = 1)
    {
        if (t.Count < 3) return null;
        for (int i = Math.Max(1, from); i < t.Count; i++)
        {
            foreach (var mk in Markers)
            {
                if (i + mk.Words.Length > t.Count) continue;
                bool ok = true;
                for (int k = 0; k < mk.Words.Length; k++)
                    if (LowerOf(t[i + k]) != mk.Words[k]) { ok = false; break; }
                if (!ok) continue;
                bool inner = false;
                for (int k = 0; k < mk.Words.Length - 1; k++) if (EndsSentence(t[i + k])) inner = true;
                if (inner) continue;
                bool before = mk.NeedsCommaBefore ? t[i - 1].EndsWith(',') : EndsClause(t[i - 1]);
                bool after = EndsClause(t[i + mk.Words.Length - 1]) || i + mk.Words.Length == t.Count;
                if (mk.NeedsCommaBefore ? !before : !(before || after)) continue;
                if (mk.Kind == Kind.DeletePrevious && !after) continue;
                if (mk.NeedsCommaBefore && SpeechVerbs.Contains(LowerOf(t[i - 1]))) continue;
                return (i, i + mk.Words.Length, mk.Kind);
            }
        }
        return null;
    }

    private static int LastIndexWhere(List<string> a, Func<string, bool> f)
    {
        for (int i = a.Count - 1; i >= 0; i--) if (f(a[i])) return i;
        return -1;
    }

    public static string ResolveCorrections(string input, out int count)
    {
        var t = Tokens(input);
        int done = 0, from = 1;
        for (int round = 0; round < 4; round++)
        {
            var mk = FindMarker(t, from);
            if (mk is null) break;
            var (lo, hi, kind) = mk.Value;
            var a = t.Take(lo).ToList();
            var b = t.Skip(hi).ToList();
            bool afterSentence = a.Count > 0 && EndsSentence(a[^1]);
            if (afterSentence) a[^1] = a[^1][..^1];
            int ls = LastIndexWhere(a, EndsSentence);
            int sentStart = ls >= 0 ? ls + 1 : 0;
            if (kind == Kind.DeletePrevious)
            {
                var kept = a.Take(sentStart).ToList();
                if (b.Count == 0 && kept.Count > 0 && !EndsSentence(kept[^1])) kept[^1] += ".";
                t = kept.Concat(b).ToList();
                done++; from = Math.Max(1, kept.Count); continue;
            }
            if (b.Count == 0 || !(sentStart < a.Count)) { from = hi; continue; }
            int? cut = ReplaceStart(a, sentStart, b, !(afterSentence && b.Count >= 3));
            if (cut is null && afterSentence && b.Count >= 3) cut = sentStart;
            if (cut is null) { from = hi; continue; }
            var head = a.Take(cut.Value).ToList();
            if (head.Count > 0 && !EndsSentence(head[^1])) head[^1] = head[^1].Trim(",;:–—".ToCharArray());
            var tail = b.ToList();
            string lastA = a[^1];
            if (cut > sentStart && cut < a.Count - 1 && Particles.Contains(LowerOf(lastA)) && !b.Any(x => LowerOf(x) == LowerOf(lastA)) && tail.Count > 0)
            {
                string end = tail[^1];
                int p = 0;
                while (p < end.Length && ".!?,;".Contains(end[end.Length - 1 - p])) p++;
                string punct = end[(end.Length - p)..];
                tail[^1] = end[..(end.Length - p)];
                tail.Add(Bare(lastA) + punct);
            }
            if (tail.Count > 0)
            {
                string first = tail[0];
                if (first.Length > 0)
                {
                    if (cut == sentStart) tail[0] = CapFirst(first);
                    else if (char.IsUpper(first[0]) && !ProperLike(Bare(first)) && Bare(a[cut.Value]).Length > 0 && char.IsLower(Bare(a[cut.Value])[0]))
                        tail[0] = LowerFirst(first);
                }
            }
            t = head.Concat(tail).ToList();
            done++;
            from = Math.Max(1, head.Count);
        }
        count = done;
        return done > 0 ? Join(t) : input;
    }

    /// <summary>sieht wie Name/Kennung aus (Grossbuchstabe im Wort)</summary>
    private static bool ProperLike(string w) => w.Skip(1).Any(char.IsUpper);

    private static int? ReplaceStart(List<string> a, int sentStart, List<string> b, bool byClass = true)
    {
        if (!(sentStart < a.Count)) return null;
        // 1) Anker: B beginnt mit einem Wort aus A
        var bp = b.Take(2).ToList();
        for (int k = 0; k < bp.Count; k++)
        {
            string bw = bp[k];
            if (k == 1 && !SoftLead.Contains(LowerOf(b[0]))) break;
            for (int i = a.Count - 1; i >= sentStart; i--)
                if (LowerOf(a[i]) == LowerOf(bw) && LowerOf(bw) != "") return i;
        }
        // 1b) rechtsbuendig: B endet wie A
        var bHead = new List<string>();
        foreach (var x in b) { bHead.Add(x); if (EndsSentence(x)) break; }
        if (bHead.Count >= 2 && bHead.Count <= 4)
        {
            string lastB = LowerOf(bHead[^1]);
            int j = -1;
            for (int i = a.Count - 1; i >= sentStart; i--) if (LowerOf(a[i]) == lastB) { j = i; break; }
            if (j >= 0 && j >= a.Count - 2)
            {
                int c = j - (bHead.Count - 1);
                if (c >= sentStart) return c;
            }
        }
        // 2) gleiche Wortklasse am Ende von A
        if (!byClass) return null;
        string? bc = WordClass(b[0], false);
        if (bc is null) return null;
        int lo = Math.Max(sentStart, a.Count - 4);
        for (int i = a.Count - 1; i >= lo; i--)
            if (WordClass(a[i], i == sentStart) == bc) return i;
        return null;
    }

    private static readonly HashSet<string> TimeWords = new()
    {
        "heute", "morgen", "übermorgen", "gestern", "vorgestern", "jetzt", "später", "gleich", "bald", "nachher", "montag", "dienstag", "mittwoch",
        "donnerstag", "freitag", "samstag", "sonntag", "januar", "februar", "märz", "april", "mai", "juni", "juli", "august", "september", "oktober",
        "november", "dezember", "today", "tomorrow", "yesterday", "tonight", "later", "now", "soon",
    };
    private static readonly HashSet<string> EnNumbers = new() { "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven", "twelve", "twenty", "thirty", "forty", "fifty", "hundred", "thousand" };
    private static readonly HashSet<string> Dets = new() { "der", "die", "das", "den", "dem", "des", "ein", "eine", "einen", "einem", "einer", "mein", "meine", "meinen", "dein", "deine", "the", "a", "an" };
    private static readonly HashSet<string> Preps = new() { "an", "auf", "aus", "bei", "bis", "durch", "für", "gegen", "in", "mit", "nach", "ohne", "seit", "über", "um", "unter", "von", "vor", "zu", "zum", "zur", "im", "am", "beim", "vom" };
    private static readonly HashSet<string> Prons = new() { "ich", "du", "er", "sie", "es", "wir", "ihr", "man" };

    /// <summary>Grobe Wortklasse (Ersatz fuer den Tagger von Flow): zeit, zahl, art, praep, pron, nomen oder null.</summary>
    private static string? WordClass(string tok, bool atSentenceStart)
    {
        string w = Bare(tok);
        if (w.Length == 0) return null;
        string l = w.ToLowerInvariant();
        if (TimeWords.Contains(l)) return "zeit";
        if (w.All(char.IsDigit) || NumberWords.Parse(l) is not null || EnNumbers.Contains(l)) return "zahl";
        if (Dets.Contains(l)) return "art";
        if (Preps.Contains(l)) return "präp";
        if (Prons.Contains(l)) return "pron";
        if (char.IsUpper(w[0]) && !atSentenceStart) return "nomen";
        return null;
    }

    // ---------- Wiederholungen und Fehlstarts ----------
    public static string CollapseRepeats(string input, out int count)
    {
        var t = Tokens(input);
        int n = 0;
        bool again = true;
        while (again)
        {
            again = false;
            for (int len = 4; len >= 2 && !again; len--)
            {
                if (t.Count < 2 * len) continue;
                for (int i = 0; i <= t.Count - 2 * len; i++)
                {
                    var a = t.Skip(i).Take(len).Select(LowerOf).ToList();
                    var b = t.Skip(i + len).Take(len).Select(LowerOf).ToList();
                    if (!a.SequenceEqual(b) || !a.Any(x => x.Length >= 2)) continue;
                    if (EndsSentence(t[i + len - 1])) continue;
                    var keep = t.Skip(i + len).ToList();
                    if ((i == 0 || EndsSentence(t[i - 1])) && keep.Count > 0 && char.IsUpper(t[i][0])) keep[0] = CapFirst(keep[0]);
                    t = t.Take(i).Concat(keep).ToList();
                    n++; again = true;
                    break;
                }
            }
        }
        count = n;
        return n > 0 ? Join(t) : input;
    }

    public static string DropFalseStarts(string input, out int count)
    {
        var t = Tokens(input);
        int n = 0, i = 0;
        while (i < t.Count)
        {
            bool atStart = i == 0 || EndsSentence(t[i - 1]);
            if (!atStart) { i++; continue; }
            bool removed = false;
            for (int len = 1; len <= 4; len++)
            {
                if (!(i + len < t.Count)) continue;
                var frag = t.Skip(i).Take(len).ToList();
                string last = frag[^1];
                if (!(EndsClause(last) && !EndsSentence(last))) continue;
                if (frag.Take(len - 1).Any(EndsClause)) break;
                var rest = t.Skip(i + len).ToList();
                if (!(rest.Count > len && LowerOf(rest[0]) == LowerOf(frag[0]))) continue;
                bool sim = true;
                for (int k = 1; k < len; k++) if (!SimilarWord(LowerOf(frag[k]), LowerOf(rest[k]))) { sim = false; break; }
                if (!sim) continue;
                if (rest.Count > 0 && char.IsUpper(frag[0][0])) rest[0] = CapFirst(rest[0]);
                t = t.Take(i).Concat(rest).ToList();
                n++; removed = true;
                break;
            }
            if (!removed) i++;
        }
        count = n;
        return n > 0 ? Join(t) : input;
    }

    private static bool SimilarWord(string a, string b)
    {
        if (a == b) return true;
        if (a.Length >= 2 && b.StartsWith(a, StringComparison.Ordinal)) return true;
        if (b.Length >= 2 && a.StartsWith(b, StringComparison.Ordinal)) return true;
        return a.Length >= 3 && b.Length >= 3 && Levenshtein(a, b) <= 1;
    }

    internal static int Levenshtein(string a, string b)
    {
        if (a.Length == 0) return b.Length;
        if (b.Length == 0) return a.Length;
        var prev = Enumerable.Range(0, b.Length + 1).ToArray();
        var cur = new int[b.Length + 1];
        for (int i = 1; i <= a.Length; i++)
        {
            cur[0] = i;
            for (int j = 1; j <= b.Length; j++)
                cur[j] = Math.Min(Math.Min(prev[j] + 1, cur[j - 1] + 1), prev[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
            (prev, cur) = (cur, prev);
        }
        return prev[b.Length];
    }

    // ---------- "erstens ..."-Listen ----------
    private sealed record Family(string[][] Words, bool FirstAnywhere, bool Loose = false);
    private static readonly Family[] Families =
    {
        new(new[] { new[] { "erstens" }, new[] { "zweitens" }, new[] { "drittens" }, new[] { "viertens" }, new[] { "fünftens" }, new[] { "sechstens" }, new[] { "siebtens" } }, true, true),
        new(new[] { new[] { "punkt eins", "punkt 1" }, new[] { "punkt zwei", "punkt 2" }, new[] { "punkt drei", "punkt 3" }, new[] { "punkt vier", "punkt 4" }, new[] { "punkt fünf", "punkt 5" }, new[] { "punkt sechs", "punkt 6" } }, true),
        new(new[] { new[] { "nummer eins", "nummer 1" }, new[] { "nummer zwei", "nummer 2" }, new[] { "nummer drei", "nummer 3" }, new[] { "nummer vier", "nummer 4" }, new[] { "nummer fünf", "nummer 5" } }, true),
        new(new[] { new[] { "als erstes" }, new[] { "als zweites" }, new[] { "als drittes" }, new[] { "als viertes" }, new[] { "als fünftes" } }, false),
        new(new[] { new[] { "firstly" }, new[] { "secondly" }, new[] { "thirdly" }, new[] { "fourthly" }, new[] { "fifthly" } }, true, true),
        new(new[] { new[] { "first" }, new[] { "second" }, new[] { "third" }, new[] { "fourth" }, new[] { "fifth" }, new[] { "sixth" } }, false),
        new(new[] { new[] { "number one", "number 1" }, new[] { "number two", "number 2" }, new[] { "number three", "number 3" }, new[] { "number four", "number 4" }, new[] { "number five", "number 5" } }, true),
    };

    private static readonly Dictionary<string, Regex> ListRegexCache = new();
    private static Regex ListRegex(string pattern)
    {
        lock (ListRegexCache)
        {
            if (!ListRegexCache.TryGetValue(pattern, out var rx))
                ListRegexCache[pattern] = rx = new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            return rx;
        }
    }

    private static string WordAlt(string phrase) => string.Join(@"\s+", phrase.Split(' ').Select(Regex.Escape));

    internal static List<(int loc, int len)> ListMarkers(string s)
    {
        var best = new List<(int, int)>();
        const string boundary = @"(?:^|(?<=[,.;:!?])\s*|\s(?:und|and|dann|then|sowie)\s+)";
        foreach (var fam in Families)
        {
            var found = new List<(int, int)>();
            int from = 0;
            foreach (var alts in fam.Words)
            {
                string alt = string.Join("|", alts.Select(WordAlt));
                string lead = found.Count == 0 && fam.FirstAnywhere ? @"(?:^|(?<=[\s,.;:!?]))" : fam.Loose ? @"(?<=\s|^)" : boundary;
                var re = ListRegex($@"{lead}({alt})(?![\p{{L}}\p{{N}}])[,:.]?");
                var m = re.Match(s[from..]);
                if (!m.Success) break;
                found.Add((from + m.Groups[1].Index, m.Groups[1].Length));
                from += m.Index + m.Length;
            }
            if (found.Count >= 2 && found.Count > best.Count) best = found;
        }
        return best.Count >= 2 ? best : new();
    }

    public static string FormatLists(string input, out int count)
    {
        count = 0;
        var ms = ListMarkers(input);
        if (ms.Count < 2) return input;
        int L = input.Length;
        int MarkerEnd((int loc, int len) r)
        {
            int e = r.loc + r.len;
            while (e < L && ",:.".Contains(input[e])) e++;
            return e;
        }
        var items = new List<string>();
        for (int k = 0; k < ms.Count; k++)
        {
            int start = MarkerEnd(ms[k]);
            int end = k + 1 < ms.Count ? ms[k + 1].loc : L;
            items.Add(input.Substring(start, Math.Max(0, end - start)));
        }
        string tail = "";
        string lastItem = items[^1];
        var mt = Regex.Match(lastItem, @"[.!?](\s+)(?=\p{Lu})");
        if (mt.Success)
        {
            tail = lastItem[(mt.Index + 1)..].Trim(' ', '\t');
            lastItem = lastItem[..(mt.Index + 1)];
        }
        items[^1] = lastItem;
        string Clean(string x)
        {
            x = x.Trim();
            x = Regex.Replace(x, @"[,;]?\s+(und|and|dann|then|sowie)[,.;]?$", "", RegexOptions.IgnoreCase);
            x = x.Trim(' ', ',', ';', ':', '.', '\n');
            x = Regex.Replace(x, @"^(ist|is|sind|are)\s+", "", RegexOptions.IgnoreCase);
            return CapFirst(x);
        }
        var cleaned = items.Select(Clean).ToList();
        if (!cleaned.All(x => x.Length > 0 && x.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length <= 30)) return input;
        string intro = input[..ms[0].loc].Trim();
        intro = Regex.Replace(intro, @"[,;]?\s*(und|and)$", "", RegexOptions.IgnoreCase).Trim(' ', ',', ';');
        if (intro.Length > 0 && !":?!".Contains(intro[^1])) intro = intro.Trim('.') + ":";
        var sb = new StringBuilder();
        if (intro.Length > 0) sb.Append(intro).Append('\n');
        sb.Append(string.Join("\n", cleaned.Select((x, i) => $"{i + 1}. {x}")));
        if (tail.Length > 0) sb.Append("\n\n").Append(tail);
        count = 1;
        return sb.ToString();
    }

    // ---------- Schlusszeichen ----------
    private static readonly HashSet<string> QuestionStarts = new()
    {
        "wer", "was", "wann", "wo", "wie", "warum", "wieso", "weshalb", "welche", "welcher", "welches", "kannst", "könntest", "hast", "bist",
        "willst", "möchtest", "sollen", "sollten", "soll", "können", "kann", "hat", "ist", "gibt", "habt", "seid", "wollen", "wollt", "darf",
        "dürfen", "würdest", "würde", "wird", "wirst", "habe", "sind", "muss", "musst", "müssen", "weißt", "wisst", "gehst", "kommst", "hättest",
        "what", "when", "where", "who", "why", "how", "which", "can", "could", "would", "should", "do", "does", "did", "is", "are", "were", "have",
        "has", "will", "shall",
    };

    public static string FinalPunctuation(string s, out int count)
    {
        count = 0;
        var lines = s.Split('\n');
        string lastLine = lines[^1];
        if (lastLine.Length == 0) return s;
        char last = lastLine[^1];
        if (!(char.IsLetter(last) || char.IsNumber(last))) return s;
        if (Regex.IsMatch(lastLine, @"^(\d+\.|[-•]|- \[ \])\s")) return s;
        if (lastLine.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length < 3) return s;
        if (s.Contains('`') || s.Contains('{') || s.Contains("()")) return s;
        var parts = lastLine.Split('.', '!', '?');
        string sentence = parts[^1];
        string? fw = sentence.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        string first = fw is not null ? Bare(fw).ToLowerInvariant() : "";
        count = 1;
        return s + (QuestionStarts.Contains(first) ? "?" : ".");
    }
}

/// <summary>Leerzeichen und Satzzeichen aufraeumen, Satzanfaenge gross schreiben (Port von tidy() aus Flow).</summary>
public static class Tidy
{
    public static string Apply(string input)
    {
        string s = input;
        s = Regex.Replace(s, @"[ \t]{2,}", " ");
        s = Regex.Replace(s, @"(\p{Ll}{2,})(\d)", "$1 $2");        // "ungefähr3000" -> "ungefähr 3000" ("M4", "MP3" bleiben)
        s = Regex.Replace(s, @" +([,.!?;:])", "$1");
        s = Regex.Replace(s, @"(\p{L})([.!?;:])(?=\d|\p{Lu})", "$1$2 "); // "Hallo.Wie" -> "Hallo. Wie"
        s = Regex.Replace(s, @"^[\s,.;:]+", "");
        s = Regex.Replace(s, @",\s*([.!?])", "$1");
        s = Regex.Replace(s, @"\n[ \t]+", "\n");
        var sb = new StringBuilder(s.Length);
        bool capNext = true;
        for (int i = 0; i < s.Length; i++)
        {
            char ch = s[i];
            if (capNext && char.IsLetter(ch)) { sb.Append(char.ToUpperInvariant(ch)); capNext = false; continue; }
            sb.Append(ch);
            bool endsSentence = ".!?".Contains(ch) && (i + 1 == s.Length || char.IsWhiteSpace(s[i + 1]));
            if (endsSentence || ch == '\n') capNext = true;
            else if (!char.IsWhiteSpace(ch)) capNext = false;
        }
        return sb.ToString().Trim();
    }
}
