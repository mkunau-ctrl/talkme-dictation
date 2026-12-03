using TalkMe.Core;

namespace TalkMe.Tests;

public class KiFinishTests
{
    private const string Original = "also ich will wissen wie schnell das ding ist und äh wie viel watt der motor hat und so";

    private sealed class FakeKi : IKiPolisher
    {
        private readonly Func<string, CancellationToken, Task<string?>> _fn;
        public int Calls { get; private set; }
        public string? LastStyleInstruction { get; private set; }
        public FakeKi(Func<string, CancellationToken, Task<string?>> fn) => _fn = fn;
        public FakeKi(string? result) : this((_, _) => Task.FromResult(result)) { }
        public Task<string?> PolishAsync(string text, PolishStyle style, string? styleInstruction, CancellationToken ct)
        {
            Calls++;
            LastStyleInstruction = styleInstruction;
            return _fn(text, ct);
        }
    }

    private static Settings Settings(PolishMode mode, int timeoutMs = 500) =>
        new() { PolishMode = mode, KiTimeoutMs = timeoutMs };

    [Fact]
    public async Task Ki_mode_uses_ki_result()
    {
        var ki = new FakeKi("Ich will wissen, wie schnell das Ding ist, und wie viel Watt der Motor hat.");
        string r = await DictationText.FinishAsync(Original, Settings(PolishMode.Ki), ki);
        Assert.Equal("Ich will wissen, wie schnell das Ding ist, und wie viel Watt der Motor hat.", r);
        Assert.Equal(1, ki.Calls);
    }

    [Fact]
    public async Task Selected_style_profile_is_passed_to_ki()
    {
        var s = Settings(PolishMode.Ki);
        s.StyleProfiles = new() { new StyleProfile { Id = "freundlich", Name = "Freundlich", Instruction = "Schreibe freundlich und knapp." } };
        s.SelectedStyleProfileId = "freundlich";
        var ki = new FakeKi("Das ist ein sauberer Satz.");

        await DictationText.FinishAsync("Das ist ein Satz.", s, ki);

        Assert.Equal("Schreibe freundlich und knapp.", ki.LastStyleInstruction);
    }

    [Fact]
    public async Task Ki_timeout_falls_back_to_rules_quickly()
    {
        var s = Settings(PolishMode.Ki, 500);
        string expected = DictationText.Finish(Original, Settings(PolishMode.Regeln));
        var ki = new FakeKi(async (_, ct) => { await Task.Delay(5000, ct); return "zu spät"; });
        var sw = System.Diagnostics.Stopwatch.StartNew();
        string r = await DictationText.FinishAsync(Original, s, ki);
        Assert.Equal(expected, r);
        Assert.True(sw.ElapsedMilliseconds < 2000, $"Rückfall hat {sw.ElapsedMilliseconds} ms gebraucht");
    }

    [Fact]
    public async Task Ki_exception_falls_back_to_rules()
    {
        var ki = new FakeKi((_, _) => throw new InvalidOperationException("Netz weg"));
        string r = await DictationText.FinishAsync(Original, Settings(PolishMode.Ki), ki);
        Assert.Equal(DictationText.Finish(Original, Settings(PolishMode.Regeln)), r);
    }

    [Fact]
    public async Task Ki_null_falls_back_to_rules()
    {
        string r = await DictationText.FinishAsync(Original, Settings(PolishMode.Ki), new FakeKi((string?)null));
        Assert.Equal(DictationText.Finish(Original, Settings(PolishMode.Regeln)), r);
    }

    [Fact]
    public async Task Ki_empty_result_falls_back_to_rules()
    {
        string r = await DictationText.FinishAsync(Original, Settings(PolishMode.Ki), new FakeKi("   "));
        Assert.Equal(DictationText.Finish(Original, Settings(PolishMode.Regeln)), r);
    }

    [Theory]
    [InlineData(PolishMode.Aus)]
    [InlineData(PolishMode.Regeln)]
    [InlineData(PolishMode.Claude)]
    public async Task Other_modes_never_call_ki(PolishMode mode)
    {
        var ki = new FakeKi((_, _) => throw new Xunit.Sdk.XunitException("KI darf hier nicht laufen"));
        string r = await DictationText.FinishAsync(Original, Settings(mode), ki);
        Assert.Equal(DictationText.Finish(Original, Settings(mode)), r);
        Assert.Equal(0, ki.Calls);
    }

    [Fact]
    public async Task Without_polisher_ki_mode_uses_rules()
    {
        string r = await DictationText.FinishAsync(Original, Settings(PolishMode.Ki), null);
        Assert.Equal(DictationText.Finish(Original, Settings(PolishMode.Regeln)), r);
    }

    [Fact]
    public async Task Prompt_mode_takes_priority_over_ki()
    {
        var s = Settings(PolishMode.Ki);
        s.PromptModeEnabled = true;
        var ki = new FakeKi((_, _) => throw new Xunit.Sdk.XunitException("Prompt-Modus braucht keine KI"));
        string r = await DictationText.FinishAsync("Prompt: Bau mir eine Funktion, die CSV-Dateien einliest.", s, ki);
        Assert.Contains("CSV", r);
        Assert.Equal(0, ki.Calls);
    }

    [Fact]
    public async Task Empty_recognition_stays_empty_and_skips_ki()
    {
        var ki = new FakeKi((_, _) => throw new Xunit.Sdk.XunitException("leer -> keine KI"));
        Assert.Equal("", await DictationText.FinishAsync("   ", Settings(PolishMode.Ki), ki));
        Assert.Equal(0, ki.Calls);
    }
}
