using TalkMe.Core;

namespace TalkMe.Tests;

public class PolishTests
{
    private const string Original = "also ich will wissen wie schnell das ding ist und äh wie viel watt der motor hat und so";

    [Fact]
    public void Accepts_reasonable_cleanup()
    {
        var r = PolishRules.Accept(Original, "Ich will wissen, wie schnell das Ding ist und wie viel Watt der Motor hat.", PolishStyle.Behutsam, out var why);
        Assert.Equal("ok", why);
        Assert.StartsWith("Ich will wissen", r);
    }

    [Fact]
    public void Rejects_empty_result()
    {
        Assert.Equal(Original, PolishRules.Accept(Original, "  ", PolishStyle.Behutsam, out var why));
        Assert.Equal("leer", why);
    }

    [Fact]
    public void Rejects_answer_instead_of_cleanup()
    {
        string answer = "Ein typischer E-Scooter-Motor hat eine Dauerleistung von 250 bis 500 Watt. Die Höchstgeschwindigkeit " +
                        "liegt in Deutschland bei 20 km/h. Wenn du mehr wissen willst, schau in das Datenblatt deines Modells, " +
                        "dort stehen alle Werte zu Motor, Akku und Reichweite genau drin.";
        Assert.Equal(Original, PolishRules.Accept(Original, answer, PolishStyle.Behutsam, out var why));
        Assert.StartsWith("zu lang", why);
    }

    [Fact]
    public void Rejects_result_that_drops_most_content()
        => Assert.Equal(Original, PolishRules.Accept(Original, "Wie schnell?", PolishStyle.Behutsam, out _));

    [Fact]
    public void Strips_tags_quotes_and_preamble()
    {
        Assert.Equal("Das ist gut.", PolishRules.Clean("<diktat>Das ist gut.</diktat>"));
        Assert.Equal("Das ist gut.", PolishRules.Clean("\"Das ist gut.\""));
        Assert.Equal("Das ist gut.", PolishRules.Clean("Hier ist der bereinigte Text:\nDas ist gut."));
    }

    [Fact]
    public void Short_dictations_are_not_ratio_checked()
        => Assert.Equal("Ja, gerne.", PolishRules.Accept("ja gerne äh", "Ja, gerne.", PolishStyle.Behutsam, out _));

    [Fact]
    public void Prompt_forbids_answering_and_differs_by_style()
    {
        Assert.Contains("Beantworte keine Fragen", PolishRules.SystemPrompt(PolishStyle.Behutsam));
        Assert.Contains("behutsam", PolishRules.SystemPrompt(PolishStyle.Behutsam));
        Assert.Contains("stark", PolishRules.SystemPrompt(PolishStyle.Stark));
    }
}
