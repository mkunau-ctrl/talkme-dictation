using TalkMe.Core;

namespace TalkMe.Tests;

/// <summary>Seit 2026-12-02 ist die Nutzung nur noch ein Zaehler zur Info: keine Sperre, kein Tageslimit.</summary>
public class KiNutzungTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "talkme-ki-" + Guid.NewGuid().ToString("N"));
    private string File_ => Path.Combine(_dir, "ki-nutzung.json");

    public void Dispose() { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); }

    private sealed class FakeKi : IKiPolisher
    {
        public int Calls { get; private set; }
        public string? LastStyleInstruction { get; private set; }
        public Task<string?> PolishAsync(string text, PolishStyle style, string? styleInstruction, CancellationToken ct)
        {
            Calls++;
            LastStyleInstruction = styleInstruction;
            return Task.FromResult<string?>("sauber");
        }
    }

    [Fact]
    public void Counts_calls_and_characters_without_text()
    {
        var tag = new DateTime(2026, 11, 22, 10, 0, 0);
        KiNutzung.Zaehle(File_, 10, tag);
        KiNutzung.Zaehle(File_, 25, tag);

        var n = KiNutzung.Stand(File_, tag);
        Assert.Equal(2, n.Aufrufe);
        Assert.Equal(35, n.Zeichen);
        string json = File.ReadAllText(File_);
        Assert.Contains("2026-11-22", json);
        Assert.DoesNotContain("diktat", json);
    }

    [Fact]
    public void Counts_cloud_recognition_seconds_and_cents()
    {
        var tag = new DateTime(2026, 12, 2, 10, 0, 0);
        KiNutzung.ZaehleAsr(File_, 30, 0.2, tag);
        KiNutzung.ZaehleAsr(File_, 15, 0.1, tag);
        var n = KiNutzung.Stand(File_, tag);
        Assert.Equal(2, n.AsrAufrufe);
        Assert.Equal(45, n.AsrSekunden, 3);
        Assert.Equal(0.3, n.AsrCent, 3);
    }

    [Fact]
    public void New_day_starts_with_fresh_counter()
    {
        var tag1 = new DateTime(2026, 11, 22, 23, 0, 0);
        KiNutzung.Zaehle(File_, 10, tag1);
        KiNutzung.ZaehleAsr(File_, 10, 1, tag1);
        var n = KiNutzung.Stand(File_, tag1.AddDays(1));
        Assert.Equal(0, n.Aufrufe);
        Assert.Equal(0, n.AsrAufrufe);
        Assert.Equal(0, n.AsrSekunden);
    }

    [Fact]
    public void Broken_file_does_not_block()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(File_, "{ kaputt");
        KiNutzung.Zaehle(File_, 3);
        Assert.Equal(1, KiNutzung.Stand(File_).Aufrufe);
    }

    [Fact]
    public async Task Counter_never_blocks_however_many_calls()
    {
        var inner = new FakeKi();
        var z = new KiZaehler(inner, File_);
        for (int i = 0; i < 1600; i++) // frueher: Sperre ab 1500 pro Tag
            Assert.Equal("sauber", await z.PolishAsync("Hallo Welt", PolishStyle.Behutsam, null, CancellationToken.None));
        Assert.Equal(1600, inner.Calls);
        Assert.Equal(1600, KiNutzung.Stand(File_).Aufrufe);
    }

    [Fact]
    public async Task Counter_passes_style_instruction_through()
    {
        var inner = new FakeKi();
        var z = new KiZaehler(inner, File_);
        await z.PolishAsync("eins", PolishStyle.Behutsam, "locker", CancellationToken.None);
        Assert.Equal("locker", inner.LastStyleInstruction);
    }
}
