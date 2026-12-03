using TalkMe.Core;

namespace TalkMe.Tests;

public class HistoryTests : IDisposable
{
    private readonly string _file = Path.Combine(Path.GetTempPath(), "talkme-hist-" + Guid.NewGuid().ToString("N") + ".json");
    public void Dispose() { foreach (var f in new[] { _file, _file + ".tmp" }) if (File.Exists(f)) File.Delete(f); }

    [Fact]
    public void Adds_newest_first_and_persists()
    {
        var h = new History(_file);
        h.Add("erster", new DateTime(2026, 10, 1));
        h.Add("zweiter", new DateTime(2026, 10, 2));
        var again = new History(_file);
        Assert.Equal(new[] { "zweiter", "erster" }, again.Entries.Select(e => e.Text));
    }

    [Fact]
    public void Keeps_raw_text_only_when_it_differs_from_final_text()
    {
        var h = new History(_file);
        h.Add("Ich fahre mit dem E-Scooter.", new DateTime(2026, 10, 1), raw: "ich fahre mit dem e schoter");
        h.Add("Gleicher Text.", new DateTime(2026, 10, 2), raw: "Gleicher Text.");
        var e = new History(_file).Entries; // neueste zuerst, nach Neuladen aus der Datei
        Assert.Null(e[0].Raw);
        Assert.Equal("ich fahre mit dem e schoter", e[1].Raw);
    }

    [Fact]
    public void Prune_removes_entries_older_than_retention()
    {
        var h = new History(_file);
        h.Add("alt", new DateTime(2026, 1, 1));
        h.Add("neu", new DateTime(2026, 10, 1));
        h.Prune(retentionDays: 30, now: new DateTime(2026, 10, 6));
        Assert.Equal(new[] { "neu" }, h.Entries.Select(e => e.Text));
    }

    [Fact]
    public void Empty_text_is_not_stored()
    {
        var h = new History(_file);
        h.Add("   ", DateTime.Now);
        Assert.Empty(h.Entries);
    }

    [Fact]
    public void Empty_text_with_audio_is_kept_as_not_recognized()
    {
        var h = new History(_file);
        h.Add("", DateTime.Now, @"C:\x\aufnahme.wav");
        var e = Assert.Single(new History(_file).Entries);
        Assert.True(e.NotRecognized);
        Assert.Equal(@"C:\x\aufnahme.wav", e.Audio);
    }

    [Fact]
    public void Update_text_after_re_recognition()
    {
        var h = new History(_file);
        h.Add("", new DateTime(2026, 10, 6), "a.wav");
        h.UpdateText(h.Entries[0], "Jetzt erkannt.");
        var e = Assert.Single(new History(_file).Entries);
        Assert.Equal("Jetzt erkannt.", e.Text);
        Assert.False(e.NotRecognized);
    }

    [Fact]
    public void Broken_file_starts_empty()
    {
        File.WriteAllText(_file, "kaputt");
        Assert.Empty(new History(_file).Entries);
    }

    [Fact]
    public void Clear_removes_everything()
    {
        var h = new History(_file);
        h.Add("x", DateTime.Now);
        h.Clear();
        Assert.Empty(new History(_file).Entries);
    }
}
