using TalkMe.Core;

namespace TalkMe.Tests;

public class TextCleanerTests
{
    private static string Clean(string s, bool fillers = true, bool commands = true, params (string heard, string write)[] dict)
        => TextCleaner.Clean(s, new TextCleaner.Options
        {
            RemoveFillers = fillers,
            VoiceCommands = commands,
            Dictionary = dict.Select(d => new DictEntry { Heard = d.heard, Write = d.write }).ToList(),
        });

    [Theory]
    [InlineData("Ähm, ich komme morgen.", "Ich komme morgen.")]
    [InlineData("Ich komme, äh, morgen.", "Ich komme morgen.")]
    [InlineData("Das ist ähm gut.", "Das ist gut.")]
    [InlineData("Hm, ja.", "Ja.")]
    [InlineData("Ich, ähm, also, äh, weiß nicht.", "Ich also weiß nicht.")]
    public void Removes_fillers(string input, string expected) => Assert.Equal(expected, Clean(input));

    [Fact]
    public void Keeps_words_that_only_contain_filler_letters()
        => Assert.Equal("Ähnlich wie Ähre.", Clean("Ähnlich wie Ähre."));

    [Fact]
    public void Fillers_can_be_switched_off()
        => Assert.Equal("Ähm, ich komme.", Clean("Ähm, ich komme.", fillers: false));

    [Theory]
    [InlineData("Hallo neue Zeile wie geht's", "Hallo\nWie geht's")]
    [InlineData("Erster Punkt. Neuer Absatz. Zweiter Punkt.", "Erster Punkt.\n\nZweiter Punkt.")]
    [InlineData("Liebe Grüße, neue Zeile, Max", "Liebe Grüße,\nMax")]
    public void Voice_commands_insert_line_breaks(string input, string expected) => Assert.Equal(expected, Clean(input));

    [Fact]
    public void Voice_commands_can_be_switched_off()
        => Assert.Equal("Hallo neue Zeile Welt", Clean("Hallo neue Zeile Welt", commands: false));

    [Fact]
    public void Dictionary_replaces_whole_words_case_insensitive()
        => Assert.Equal("Ich nutze Claude und TalkMe.", Clean("Ich nutze Klot und talk me.", true, true, ("klot", "Claude"), ("talk me", "TalkMe")));

    [Fact]
    public void Dictionary_does_not_touch_parts_of_words()
        => Assert.Equal("Klotzen statt kleckern.", Clean("Klotzen statt kleckern.", true, true, ("klot", "Claude")));

    [Fact]
    public void Dictionary_keeps_sentence_start_capital()
        => Assert.Equal("Kältemittel R290 ist brennbar.", Clean("kältemittel r 290 ist brennbar.", true, true, ("r 290", "R290")));

    [Fact]
    public void Empty_input_stays_empty() => Assert.Equal("", Clean("  ähm  "));
}
