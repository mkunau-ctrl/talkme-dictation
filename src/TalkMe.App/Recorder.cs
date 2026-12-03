using NAudio.Wave;

namespace TalkMe.App;

/// <summary>Nimmt vom Standard-Mikro 16 kHz mono auf und liefert die Samples laufend per Callback.</summary>
internal sealed class Recorder : IDisposable
{
    // Nur fuer automatische Tests: statt Mikro eine WAV-Datei in Echtzeit "sprechen".
    private static readonly string? FakeMic = Environment.GetEnvironmentVariable("TALKME_FAKE_MIC");

    private WaveInEvent? _waveIn;
    private CancellationTokenSource? _fakeCts;

    /// <summary>Namen aller Aufnahmegeraete (Windows kuerzt sie auf 31 Zeichen).</summary>
    public static List<string> DeviceNames()
    {
        var list = new List<string>();
        for (int i = 0; i < WaveInEvent.DeviceCount; i++) list.Add(WaveInEvent.GetCapabilities(i).ProductName);
        return list;
    }

    /// <summary>Gewuenschtes Mikrofon per Name; leer oder nicht gefunden = Windows-Standard.</summary>
    public string Microphone { get; set; } = "";

    private int DeviceNumber()
    {
        if (string.IsNullOrEmpty(Microphone)) return -1; // WAVE_MAPPER = Standardgeraet
        var names = DeviceNames();
        int i = names.FindIndex(n => n == Microphone);
        return i >= 0 ? i : -1;
    }

    /// <summary>Hebt leise Sprache an, bevor sie zu Sicherung, Pausen-Erkennung und Modell geht (nur beim echten Mikro).</summary>
    public TalkMe.Core.AutoGain Gain { get; } = new();

    public void Start(Action<float[]> onSamples)
    {
        Gain.Reset();
        if (FakeMic != null)
        {
            var all = AudioFile.Load16kMono(FakeMic);
            _fakeCts = new CancellationTokenSource();
            var ct = _fakeCts.Token;
            Task.Run(() =>
            {
                // Nach der Uhr einspeisen (nicht nach Sleep-Takt, der driftet): immer so viel, wie bis jetzt "gesprochen" waere.
                var clock = System.Diagnostics.Stopwatch.StartNew();
                int pos = 0;
                while (pos < all.Length && !ct.IsCancellationRequested)
                {
                    int due = (int)Math.Min(all.Length, clock.Elapsed.TotalSeconds * 16000);
                    if (due > pos)
                    {
                        onSamples(all.AsSpan(pos, due - pos).ToArray());
                        pos = due;
                    }
                    Thread.Sleep(30);
                }
            });
            return;
        }

        _waveIn = new WaveInEvent { WaveFormat = new WaveFormat(16000, 16, 1), BufferMilliseconds = 30, DeviceNumber = DeviceNumber() };
        _waveIn.DataAvailable += (_, e) =>
        {
            var chunk = new float[e.BytesRecorded / 2];
            for (int i = 0; i < chunk.Length; i++) chunk[i] = BitConverter.ToInt16(e.Buffer, i * 2) / 32768f;
            Gain.Process(chunk);
            onSamples(chunk);
        };
        _waveIn.StartRecording();
    }

    public void Stop()
    {
        _fakeCts?.Cancel();
        _fakeCts = null;
        var w = _waveIn;
        _waveIn = null;
        if (w != null)
        {
            try { w.StopRecording(); } catch { }
            w.Dispose();
        }
    }

    public void Dispose() => Stop();
}
