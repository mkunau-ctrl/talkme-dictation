using TalkMe.Core;

namespace TalkMe.Tests;

public class SnippetTests
{
    [Fact]
    public void Expands_case_insensitive_phrase_and_preserves_surrounding_punctuation()
    {
        var snippets = new[] { new TextSnippet { Trigger = "meine adresse", Expansion = "Beispielweg 12" } };

        string result = SnippetExpander.Expand("Bitte MEINE ADRESSE, heute.", snippets);

        Assert.Equal("Bitte Beispielweg 12, heute.", result);
    }

    [Fact]
    public void Chooses_the_longest_matching_trigger()
    {
        var snippets = new[]
        {
            new TextSnippet { Trigger = "status", Expansion = "Kurzstatus" },
            new TextSnippet { Trigger = "aktueller status", Expansion = "Ausführlicher Status" },
        };

        string result = SnippetExpander.Expand("Mein aktueller Status ist wichtig.", snippets);

        Assert.Equal("Mein Ausführlicher Status ist wichtig.", result);
    }

    [Fact]
    public void Does_not_expand_text_inserted_by_another_snippet()
    {
        var snippets = new[]
        {
            new TextSnippet { Trigger = "kurz", Expansion = "lang" },
            new TextSnippet { Trigger = "lang", Expansion = "darf nicht rekursiv ersetzt werden" },
        };

        Assert.Equal("lang", SnippetExpander.Expand("kurz", snippets));
    }

    [Fact]
    public void Does_not_match_inside_a_longer_word()
    {
        var snippets = new[] { new TextSnippet { Trigger = "app", Expansion = "mobile Anwendung" } };

        Assert.Equal("appelform und mobile Anwendung", SnippetExpander.Expand("appelform und App", snippets));
    }

    [Fact]
    public void Ignores_empty_or_invalid_snippets()
    {
        var snippets = new[]
        {
            new TextSnippet { Trigger = " ", Expansion = "nichts" },
            new TextSnippet { Trigger = "ersetzt", Expansion = " " },
        };

        Assert.Equal("ersetzt bleibt", SnippetExpander.Expand("ersetzt bleibt", snippets));
    }

    [Fact]
    public void Prompt_mode_keeps_priority_over_snippet_expansion()
    {
        const string prompt = "Prompt: Erstelle einen kurzen Plan.";
        var plain = new Settings { PromptModeEnabled = true };
        var withSnippet = new Settings
        {
            PromptModeEnabled = true,
            Snippets = new() { new TextSnippet { Trigger = "Prompt", Expansion = "ersetzt" } },
        };

        Assert.Equal(DictationText.Finish(prompt, plain), DictationText.Finish(prompt, withSnippet));
    }
}
