using TalkMe.Core;

namespace TalkMe.Tests;

public class WerTests
{
    [Fact]
    public void Identical_text_has_no_errors()
        => Assert.Equal(0, Wer.Edits("das ist gut", "das ist gut"));

    [Fact]
    public void Punctuation_and_case_are_ignored()
        => Assert.Equal(0, Wer.Edits("das ist gut", "Das ist gut."));

    [Fact]
    public void Counts_substitution_insertion_deletion()
    {
        Assert.Equal(1, Wer.Edits("das ist gut", "das war gut"));       // Ersetzung
        Assert.Equal(1, Wer.Edits("das ist gut", "das ist sehr gut"));  // Einfuegung
        Assert.Equal(1, Wer.Edits("das ist gut", "das gut"));           // Auslassung
    }

    [Fact]
    public void Umlauts_and_eszett_are_kept_distinct()
        => Assert.Equal(1, Wer.Edits("straße", "strasse"));

    [Fact]
    public void Normalize_splits_on_hyphens_and_quotes()
        => Assert.Equal(new[] { "e", "mail", "sagt", "er" }, Wer.Normalize("E-Mail, „sagt“ er!"));

    [Fact]
    public void Rate_is_edits_over_reference_words()
        => Assert.Equal(0.25, Wer.Rate(new[] { ("a b c d", "a b c x") }), 3);
}
