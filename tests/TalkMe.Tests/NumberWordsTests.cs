using TalkMe.Core.Rules;

namespace TalkMe.Tests;

public class NumberWordsTests
{
    [Theory]
    [InlineData("null", 0)]
    [InlineData("zwölf", 12)]
    [InlineData("dreizehn", 13)]
    [InlineData("siebzehn", 17)]
    [InlineData("achtundvierzig", 48)]
    [InlineData("einundzwanzig", 21)]
    [InlineData("dreißig", 30)]
    [InlineData("hundert", 100)]
    [InlineData("einhundert", 100)]
    [InlineData("neunhundertsechzig", 960)]
    [InlineData("zweihundertsiebenzig", 270)] // "siebenzig" kommt in der Erkennung vor
    [InlineData("zweitausendvierundzwanzig", 2024)]
    [InlineData("tausendfünfhundert", 1500)]
    [InlineData("dreihunderteins", 301)]
    public void Parses_german_number_words(string word, int expected) => Assert.Equal(expected, NumberWords.Parse(word));

    [Theory]
    [InlineData("Wasser")]
    [InlineData("einer")]
    [InlineData("hundertmal")]
    [InlineData("zwanzigste")]
    public void Rejects_non_numbers(string word) => Assert.Null(NumberWords.Parse(word));

    [Theory]
    [InlineData("Der Akku hat achtundvierzig Volt und zwanzig Amperestunden.", "Der Akku hat 48 Volt und 20 Amperestunden.")]
    [InlineData("Das sind ungefähr neunhundertsechzig Watt Stunden.", "Das sind ungefähr 960 Wattstunden.")]
    [InlineData("Wir treffen uns um drei Uhr.", "Wir treffen uns um 3 Uhr.")]
    [InlineData("Es sind zwanzig Prozent mehr.", "Es sind 20 Prozent mehr.")]
    [InlineData("Das kostet zweihundertfünfzig Euro.", "Das kostet 250 Euro.")]
    [InlineData("Ich war dreiundzwanzig Jahre alt.", "Ich war 23 Jahre alt.")]
    [InlineData("Die Dauerleistung ist zweiundfünfzig.", "Die Dauerleistung ist 52.")]
    [InlineData("Das sind drei komma fünf Kilo.", "Das sind 3,5 Kilo.")]
    public void Converts_numbers_in_text(string input, string expected) => Assert.Equal(expected, NumberWords.Apply(input));

    [Theory]
    [InlineData("Ich habe drei Kinder und zwei Hunde.")] // kleine Zahlen ohne Einheit bleiben Wörter
    [InlineData("Das ist ein Problem und eine Frage.")]
    [InlineData("Er hat es mir hundertmal gesagt.")]
    [InlineData("Wir kommen um halb drei.")]
    public void Leaves_ordinary_small_numbers_and_articles(string input) => Assert.Equal(input, NumberWords.Apply(input));

    [Theory]
    [InlineData("Wie viel Kältemittel R zwei neun null ist drin?", "Wie viel Kältemittel R290 ist drin?")]
    [InlineData("Das Display zeigt Fehler E zwölf an.", "Das Display zeigt Fehler E12 an.")]
    [InlineData("Papier im Format A vier.", "Papier im Format A4.")]
    public void Joins_codes_of_letter_and_digits(string input, string expected) => Assert.Equal(expected, NumberWords.Apply(input));

    [Theory]
    [InlineData("Wir heben auf dreihundert Wart an.", "Wir heben auf 300 Watt an.")]
    [InlineData("Und hundert Fad zusätzlich.", "Und 100 Watt zusätzlich.")]
    [InlineData("Ein Motor mit fünfhundert Wat.", "Ein Motor mit 500 Watt.")]
    public void Fixes_misheard_units_after_numbers(string input, string expected) => Assert.Equal(expected, NumberWords.Apply(input));

    [Fact]
    public void Capitalized_number_word_at_sentence_start_is_converted_too()
        => Assert.Equal("48 Volt hat der Akku.", NumberWords.Apply("Achtundvierzig Volt hat der Akku."));
}
