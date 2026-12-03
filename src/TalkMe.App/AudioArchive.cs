using NAudio.Wave;

namespace TalkMe.App;

/// <summary>
/// Schreibt jede Aufnahme schon waehrend des Sprechens als WAV nach %APPDATA%\TalkMe\aufnahmen.
/// Zweck: Kein Diktat geht verloren - auch wenn Erkennung, Einfuegen oder die App selbst scheitern.
/// Die Datei wird etwa jede Sekunde auf Platte gebracht (Header aktualisiert), damit sie einen Absturz uebersteht.
/// Bleibt nur lokal; alte Aufnahmen loescht <see cref="Prune"/>.
/// </summary>
internal sealed class AudioArchive : IDisposable
{
    public static string Dir => Path.Combine(Paths.Root, "aufnahmen");
    private readonly object _lock = new();
    private WaveFileWriter? _writer;
    private DateTime _lastFlush;

    public string Path_ { get; }

    public AudioArchive()
    {
        Directory.CreateDirectory(Dir);
        Path_ = Path.Combine(Dir, DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss") + ".wav");
        _writer = new WaveFileWriter(Path_, new WaveFormat(16000, 16, 1));
        _lastFlush = DateTime.UtcNow;
    }

    public void Write(float[] samples)
    {
        lock (_lock)
        {
            if (_writer == null) return;
            try
            {
                foreach (var s in samples) _writer.WriteSample(Math.Clamp(s, -1f, 1f));
                if (DateTime.UtcNow - _lastFlush > TimeSpan.FromSeconds(1))
                {
                    _writer.Flush(); // schreibt auch die Laengenangaben im Header
                    _lastFlush = DateTime.UtcNow;
                }
            }
            catch (IOException ex)
            {
                // Platte voll o. ae.: Diktat soll trotzdem weiterlaufen
                Paths.Log("Aufnahme-Sicherung gestoppt: " + ex.Message);
                _writer.Dispose();
                _writer = null;
            }
        }
    }

    public void Dispose()
    {
        lock (_lock) { _writer?.Dispose(); _writer = null; }
    }

    /// <summary>Loescht Aufnahmen, die aelter als die eingestellte Anzahl Tage sind.</summary>
    public static void Prune(int days)
    {
        try
        {
            if (!Directory.Exists(Dir)) return;
            foreach (var f in Directory.GetFiles(Dir, "*.wav"))
                if (File.GetLastWriteTime(f) < DateTime.Now.AddDays(-days)) File.Delete(f);
        }
        catch (Exception ex) { Paths.Log("Aufräumen der Aufnahmen: " + ex.GetType().Name); }
    }
}
