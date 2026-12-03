using TalkMe.Core.Rules;
using Xunit;

namespace TalkMe.Tests;

public class VocabularyTests
{
    private static readonly string[] Terms = { "E-Scooter", "Wispr Flow", "Supabase", "Kältemittel", "Nennleistung", "Claude" };

    [Theory]
    [InlineData("Köln", "456")]
    [InlineData("Müller-Lüdenscheidt", "65752682")]
    [InlineData("Breschnew", "17863")]
    [InlineData("Wikipedia", "3412")]
    public void Cologne_phonetic_matches_reference_codes(string word, string code) =>
        Assert.Equal(code, ColognePhonetic.Encode(word));

    [Fact]
    public void Cologne_phonetic_ignores_case_umlauts_and_non_letters() =>
        Assert.Equal(ColognePhonetic.Encode("kaeltemittel"), ColognePhonetic.Encode("Kältemittel"));

    [Theory]
    [InlineData("Ich fahre mit dem E Schoter zur Arbeit.", "Ich fahre mit dem E-Scooter zur Arbeit.")]
    [InlineData("Dieses Wisper floh ist gut.", "Dieses Wispr Flow ist gut.")]
    [InlineData("Die Datenbank liegt bei Superbase.", "Die Datenbank liegt bei Supabase.")]
    [InlineData("Das Kältemitel ist leer.", "Das Kältemittel ist leer.")]
    [InlineData("Die Nennleistungen sind niedrig.", "Die Nennleistungen sind niedrig.")]
    public void Fixes_misheard_domain_words(string input, string expected) =>
        Assert.Equal(expected, Vocabulary.Apply(input, Terms));

    [Theory]
    [InlineData("Das ist ein ganz normaler Satz mit Motor und Akku.")]
    [InlineData("Ich möchte das heute noch machen und dann schlafen.")]
    [InlineData("Er sagte, dass die Kälte zu groß sei.")]
    public void Leaves_ordinary_sentences_untouched(string input) =>
        Assert.Equal(input, Vocabulary.Apply(input, Terms));

    [Fact]
    public void Exact_term_is_kept_with_its_spelling() =>
        Assert.Equal("Das E-Scooter fährt.", Vocabulary.Apply("Das E-Scooter fährt.", Terms));

    [Fact]
    public void Does_not_touch_other_forms_of_a_term() =>
        Assert.Equal("Claudes Antwort.", Vocabulary.Apply("Claudes Antwort.", Terms));

    [Fact]
    public void Short_terms_are_only_matched_exactly() =>
        Assert.Equal("Der Wald ist grün.", Vocabulary.Apply("Der Wald ist grün.", new[] { "Watt" }));

    [Fact]
    public void Dictation_finish_uses_vocabulary_from_settings()
    {
        var s = new TalkMe.Core.Settings();
        string result = TalkMe.Core.DictationText.Finish("ich fahre mit dem e schoter zur arbeit", s);
        Assert.Contains("E-Scooter", result);
    }

    [Fact]
    public void Empty_inputs_are_safe()
    {
        Assert.Equal("", Vocabulary.Apply("", Terms));
        Assert.Equal("Hallo Welt.", Vocabulary.Apply("Hallo Welt.", Array.Empty<string>()));
    }
}
