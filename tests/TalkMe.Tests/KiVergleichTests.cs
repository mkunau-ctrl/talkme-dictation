using TalkMe.Core;

namespace TalkMe.Tests;

public class KiVergleichTests
{
    private const string Roh = "also ich will wissen wie schnell das ding ist und äh wie viel watt der motor hat und so";
    private const string Soll = "Ich will wissen, wie schnell das Ding ist, und wie viel Watt der Motor hat.";

    private sealed class FakeKi : IKiPolisher
    {
        private readonly string? _result;
        public string? LastStyleInstruction { get; private set; }
        public FakeKi(string? result) => _result = result;
        public Task<string?> PolishAsync(string text, PolishStyle style, string? styleInstruction, CancellationToken ct)
        {
            LastStyleInstruction = styleInstruction;
            return Task.FromResult(_result);
        }
    }

    [Fact]
    public void Parse_splits_at_first_tab_and_skips_noise()
    {
        var z = KiVergleich.Parse(new[]
        {
            "# Kopfzeile",
            "",
            "roh text\tsoll text",
            "mit\ttab\tinnen",
            "ohne tab",
        });
        Assert.Equal(2, z.Count);
        Assert.Equal(new KiZeile("roh text", "soll text"), z[0]);
        Assert.Equal(new KiZeile("mit", "tab\tinnen"), z[1]);
    }

    [Fact]
    public async Task Ki_with_perfect_result_beats_rules()
    {
        var settings = new Settings { PolishMode = PolishMode.Ki, StyleProfiles = new() { new StyleProfile { Id = "email", Name = "E-Mail", Instruction = "Schreibe freundlich." } }, SelectedStyleProfileId = "email" };
        var ki = new FakeKi(Soll);
        var r = await KiVergleich.RunAsync(new[] { new KiZeile(Roh, Soll) }, ki, settings);
        Assert.Equal(1, r.Zeilen);
        Assert.Equal(0, r.KiWer);
        Assert.Equal(0, r.Rueckfaelle);
        Assert.True(r.RegelnWer > 0, "Regeln sollten hier nicht perfekt sein");
        Assert.True(r.KiWer < r.RegelnWer);
        Assert.Equal("Schreibe freundlich.", ki.LastStyleInstruction);
    }

    [Fact]
    public async Task Failed_ki_wird_als_rueckfall_gezaehlt()
    {
        var settings = new Settings { PolishMode = PolishMode.Ki };
        var r = await KiVergleich.RunAsync(new[] { new KiZeile(Roh, Soll) }, new FakeKi(null), settings);
        Assert.Equal(1, r.Rueckfaelle);
        Assert.Equal(r.RegelnWer, r.KiWer, 6);
    }

    [Fact]
    public async Task Without_polisher_rules_and_ki_are_equal()
    {
        var settings = new Settings { PolishMode = PolishMode.Ki };
        var r = await KiVergleich.RunAsync(new[] { new KiZeile(Roh, Soll) }, null, settings);
        Assert.Equal(r.RegelnWer, r.KiWer, 6);
        Assert.Equal(0, r.KiMsSchnitt);
    }

    [Fact]
    public async Task Empty_input_gives_zero_without_nan()
    {
        var r = await KiVergleich.RunAsync(Array.Empty<KiZeile>(), new FakeKi(Soll), new Settings());
        Assert.Equal(0, r.Zeilen);
        Assert.Equal(0, r.RegelnWer);
        Assert.Equal(0, r.KiWer);
    }
}
