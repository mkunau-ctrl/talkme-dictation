using System.Collections.Concurrent;
using SherpaOnnx;

namespace TalkMe.Asr;

/// <summary>
/// Erkennt waehrend der Aufnahme, damit die Wartezeit nach dem Loslassen nicht mit der Redelaenge waechst.
/// Das komplette Audio bleibt hier gepuffert; der Sprachpausen-Detektor (Silero VAD) liefert nur die Schnittstellen.
/// Geschnitten wird kurz nach dem Ende einer Sprechphase (nie mitten im Wort). Kommt zu lange keine Pause,
/// wird an der leisesten Stelle der letzten Sekunden geschnitten. Jedes fertige Stueck wird sofort im Hintergrund
/// erkannt; beim Loslassen bleibt nur der Rest. Frueher wurden die VAD-Segmente direkt erkannt - dabei gingen
/// an erzwungenen Schnitten Woerter verloren (siehe PROJEKT-LOG 2026-10-06).
/// </summary>
public sealed class LiveSession : IDisposable
{
    private const int Rate = Transcriber.SampleRate;
    private const int PadAfterSpeech = Rate * 15 / 100;   // 150 ms Luft nach dem letzten Wort
    private const int MinChunk = Rate * 6 / 10;            // Stuecke unter 0,6 s nicht einzeln abschicken
    private readonly int _maxChunk;                        // spaetestens hier zwangsweise schneiden
    private readonly VoiceActivityDetector _vad;
    private readonly object _lock = new();
    private readonly List<float> _audio = new();           // Audio ab _base (Bereits verschicktes wird verworfen)
    private long _base;                                    // absolute Position von _audio[0]
    private long _lastCut;                                 // absolute Position des letzten Schnitts
    private readonly BlockingCollection<float[]> _queue = new();
    private readonly List<string> _parts = new();
    private readonly Task _worker;
    private bool _closed;   // nach Finish/Dispose: keine Samples mehr annehmen
    private bool _disposed;

    public LiveSession(ModelHost host, string vadModelPath, double maxChunkSeconds = 15)
    {
        _maxChunk = (int)(maxChunkSeconds * Rate);
        var cfg = new VadModelConfig();
        cfg.SileroVad.Model = vadModelPath;
        cfg.SileroVad.Threshold = 0.5f;
        cfg.SileroVad.MinSilenceDuration = 0.6f; // nur echte Pausen: kuerzere Schnitte erzeugen falsche Satzenden
        cfg.SileroVad.MinSpeechDuration = 0.2f;
        cfg.SileroVad.MaxSpeechDuration = 60f; // Zwangsschnitte machen wir selbst (an leiser Stelle)
        cfg.SileroVad.WindowSize = 512;
        cfg.SampleRate = Rate;
        cfg.NumThreads = 1;
        cfg.Debug = 0;
        _vad = new VoiceActivityDetector(cfg, 120);

        _worker = Task.Run(() =>
        {
            foreach (var chunk in _queue.GetConsumingEnumerable())
            {
                var text = host.Use(t => t.Transcribe(chunk));
                if (text.Length > 0) lock (_parts) _parts.Add(text);
            }
        });
    }

    /// <summary>Neue Mikrofon-Samples (16 kHz mono). Darf aus dem Aufnahme-Thread kommen.</summary>
    public void Feed(float[] samples)
    {
        lock (_lock)
        {
            // Das Mikro kann nach dem Stoppen noch einen Block nachliefern - dann ist die Sitzung schon zu.
            if (_closed) return;
            _audio.AddRange(samples);
            _vad.AcceptWaveform(samples);
            CutAtPauses();
            ForceCutIfTooLong();
        }
    }

    /// <summary>Beendet die Aufnahme, wartet auf den Rest und liefert den ganzen Text.</summary>
    public string Finish()
    {
        lock (_lock)
        {
            if (_closed) return "";
            _closed = true;
            _vad.Flush();
            while (!_vad.IsEmpty()) _vad.Pop(); // Rest wird ohnehin komplett verschickt
            long end = _base + _audio.Count;
            if (end - _lastCut > Rate / 5) Enqueue(end);
        }
        _queue.CompleteAdding();
        _worker.Wait();
        lock (_parts) return string.Join(" ", _parts);
    }

    private void CutAtPauses()
    {
        while (!_vad.IsEmpty())
        {
            var seg = _vad.Front();
            long speechEnd = seg.Start + seg.Samples.Length;
            _vad.Pop();
            long cut = Math.Min(_base + _audio.Count, speechEnd + PadAfterSpeech);
            if (cut - _lastCut >= MinChunk) Enqueue(cut);
        }
    }

    private void ForceCutIfTooLong()
    {
        long end = _base + _audio.Count;
        if (end - _lastCut < _maxChunk) return;
        // leiseste 50-ms-Stelle in den letzten 3 Sekunden suchen
        const int win = Rate / 20;
        long searchFrom = Math.Max(_lastCut + MinChunk, end - 3 * Rate);
        long best = end;
        double bestEnergy = double.MaxValue;
        for (long p = searchFrom; p + win <= end; p += win / 2)
        {
            double e = 0;
            int off = (int)(p - _base);
            for (int i = 0; i < win; i++) { float v = _audio[off + i]; e += v * v; }
            if (e < bestEnergy) { bestEnergy = e; best = p + win / 2; }
        }
        Enqueue(best);
    }

    private void Enqueue(long cut)
    {
        int from = (int)(_lastCut - _base);
        int to = (int)(cut - _base);
        if (to <= from) return;
        _queue.Add(_audio.GetRange(from, to - from).ToArray());
        _lastCut = cut;
        // Verschicktes Audio verwerfen, damit der Puffer bei langen Diktaten nicht waechst
        _audio.RemoveRange(0, to);
        _base = cut;
    }

    public void Dispose()
    {
        lock (_lock)
        {
            if (_disposed) return;
            _disposed = true;
            _closed = true;
        }
        if (!_queue.IsAddingCompleted) _queue.CompleteAdding();
        try { _worker.Wait(2000); } catch { }
        _vad.Dispose();
    }
}
