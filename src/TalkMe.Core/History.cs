using System.Text.Json;

namespace TalkMe.Core;

public sealed class HistoryEntry
{
    public DateTime Time { get; set; }
    public string Text { get; set; } = "";
    /// <summary>Pfad der gesicherten Aufnahme (WAV), falls vorhanden - fuer "Neu erkennen".</summary>
    public string? Audio { get; set; }
    /// <summary>true, wenn die Erkennung fehlgeschlagen/leer war; Text ist dann leer, die Aufnahme ist gesichert.</summary>
    public bool NotRecognized { get; set; }
    /// <summary>Unbearbeiteter Text der Erkennung, falls er geglaettet wurde (sonst null).</summary>
    public string? Raw { get; set; }
}

/// <summary>Verlauf der Diktate (neueste zuerst) in %APPDATA%\TalkMe\history.json. Bleibt nur lokal.</summary>
public sealed class History
{
    private const int MaxEntries = 5000;
    private readonly string _path;
    private readonly object _lock = new();
    private List<HistoryEntry> _entries;

    public History(string path)
    {
        _path = path;
        try
        {
            _entries = File.Exists(path) ? JsonSerializer.Deserialize<List<HistoryEntry>>(File.ReadAllText(path)) ?? new() : new();
        }
        catch (JsonException) { _entries = new(); }
    }

    public IReadOnlyList<HistoryEntry> Entries { get { lock (_lock) return _entries.ToList(); } }

    /// <summary>Neuer Eintrag. Leerer Text wird nur gespeichert, wenn eine Aufnahme dazu existiert (dann "nicht erkannt").</summary>
    public void Add(string text, DateTime time, string? audio = null, string? raw = null)
    {
        bool empty = string.IsNullOrWhiteSpace(text);
        if (empty && audio == null) return;
        lock (_lock)
        {
            _entries.Insert(0, new HistoryEntry
            {
                Time = time, Text = empty ? "" : text, Audio = audio, NotRecognized = empty,
                Raw = raw != null && raw != text ? raw : null,
            });
            if (_entries.Count > MaxEntries) _entries.RemoveRange(MaxEntries, _entries.Count - MaxEntries);
            Save();
        }
    }

    public void Prune(int retentionDays, DateTime now)
    {
        lock (_lock)
        {
            int before = _entries.Count;
            _entries.RemoveAll(e => e.Time < now.AddDays(-retentionDays));
            if (_entries.Count != before) Save();
        }
    }

    /// <summary>Text eines Eintrags ersetzen (nach "Neu erkennen").</summary>
    public void UpdateText(HistoryEntry entry, string text)
    {
        lock (_lock)
        {
            var e = _entries.FirstOrDefault(x => x.Time == entry.Time && x.Audio == entry.Audio);
            if (e == null) return;
            e.Text = text;
            e.NotRecognized = string.IsNullOrWhiteSpace(text);
            Save();
        }
    }

    public void Clear()
    {
        lock (_lock) { _entries.Clear(); Save(); }
    }

    private void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        string tmp = _path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(_entries));
        File.Move(tmp, _path, overwrite: true);
    }
}
