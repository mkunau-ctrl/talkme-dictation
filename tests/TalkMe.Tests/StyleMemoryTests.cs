using TalkMe.Core;

namespace TalkMe.Tests;

public class StyleMemoryTests
{
    private static HistoryEntry E(string raw, string text, int minute = 0) =>
        new() { Time = new DateTime(2026, 12, 1, 10, minute, 0), Raw = raw, Text = text };

    [Fact]
    public void Similar_prefers_overlapping_examples()
    {
        var h = new[]
        {
            E("wir müssen den kunden angebot schicken bis morgen früh", "Wir müssen dem Kunden bis morgen früh das Angebot schicken."),
            E("das wetter ist heute wirklich sehr schön draußen", "Das Wetter ist heute wirklich sehr schön."),
        };
        var r = StyleMemory.Similar(h, "kannst du dem kunden das angebot noch heute schicken", 1);
        Assert.Single(r);
        Assert.Contains("Angebot", r[0].Text);
    }

    [Fact]
    public void Similar_skips_unusable_and_identical_entries()
    {
        var h = new[]
        {
            E("kurz", "Kurz."),
            new HistoryEntry { Time = DateTime.Now, Raw = null, Text = "Ein Text ohne Rohfassung, aber lang genug hier." },
            new HistoryEntry { Time = DateTime.Now, Raw = "x y z a b c", Text = "", NotRecognized = true },
            E("das ist derselbe satz wie die eingabe hier", "Das ist derselbe Satz wie die Eingabe hier."),
        };
        Assert.Empty(StyleMemory.Similar(h, "das ist derselbe satz wie die eingabe hier", 3));
    }

    [Fact]
    public void Similar_ties_go_to_newest()
    {
        var h = new[]
        {
            E("alpha beta gamma delta epsilon zeta", "Alpha beta gamma delta epsilon zeta (alt).", 1),
            E("alpha beta gamma delta epsilon zeta", "Alpha beta gamma delta epsilon zeta (neu).", 9),
        };
        var r = StyleMemory.Similar(h, "völlig anderer inhalt hier", 1);
        Assert.Contains("(neu)", r[0].Text);
    }

    [Fact]
    public void LearnedTerms_finds_repeated_corrections()
    {
        var h = new[]
        {
            E("wir bauen das mit cloud code für den kunden heute", "Wir bauen das mit Claude Code für den Kunden heute."),
            E("ich frage cloud ob das so geht mit dem plan", "Ich frage Claude, ob das so geht mit dem Plan."),
            E("der motor hat zweiundfünfzig wart leistung laut datenblatt", "Der Motor hat 52 Watt Leistung laut Datenblatt."),
        };
        var t = StyleMemory.LearnedTerms(h, minCount: 2);
        Assert.Contains("Claude", t);
        Assert.DoesNotContain("Watt", t); // nur einmal gesehen
    }

    [Fact]
    public void LearnedTerms_ignores_plain_capitalisation()
    {
        var h = new[]
        {
            E("ich will das ding heute noch fertig machen bitte", "Ich will das Ding heute noch fertig machen, bitte."),
            E("das ding muss morgen früh raus zum kunden hin", "Das Ding muss morgen früh raus zum Kunden hin."),
        };
        Assert.Empty(StyleMemory.LearnedTerms(h, minCount: 2));
    }

    [Fact]
    public void Merge_keeps_fixed_first_and_drops_duplicates()
    {
        var m = StyleMemory.Merge(new[] { "Claude", "Supabase" }, new[] { "claude", "Vercel" });
        Assert.Equal(new[] { "Claude", "Supabase", "Vercel" }, m);
    }
}

public class KiTimeoutTests
{
    [Fact]
    public void Timeout_grows_with_length_and_is_capped()
    {
        var s = new Settings { KiTimeoutMs = 4000 };
        Assert.Equal(4000, DictationText.KiTimeoutFor("kurzer satz", s));
        Assert.Equal(4000 + 60 * 80, DictationText.KiTimeoutFor(string.Join(' ', Enumerable.Repeat("wort", 100)), s));
        Assert.Equal(25000, DictationText.KiTimeoutFor(string.Join(' ', Enumerable.Repeat("wort", 2000)), s));
    }
}
