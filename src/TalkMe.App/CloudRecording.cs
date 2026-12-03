using TalkMe.Core;
using TalkMe.Polish;

namespace TalkMe.App;

/// <summary>
/// Haelt waehrend einer Aufnahme das ganze Audio im Arbeitsspeicher, damit es nach dem Loslassen an den Cloud-Erkenner gehen kann.
/// Nur im RAM (nie im Log); wird nach der Erkennung verworfen. Zu lange Aufnahmen (&gt; AsrFlow.MaxCloudSeconds) gehen nur lokal.
/// Ohne Schluessel oder bei Erkennungsstufe "Lokal" gibt es keine Cloud-Aufnahme (Create liefert null).
/// </summary>
internal sealed class CloudRecording
{
    private const int MaxSamples = (int)(AsrFlow.MaxCloudSeconds * WavPcm.SampleRate);
    private readonly object _lock = new();
    private readonly List<float> _buf = new();
    private bool _overflow;

    public ICloudAsr Cloud { get; }
    public AsrProvider Provider { get; }

    private CloudRecording(ICloudAsr cloud, AsrProvider provider) { Cloud = cloud; Provider = provider; }

    public static CloudRecording? Create(Settings s)
    {
        var cloud = CloudAsrFactory.Create(s.AsrProvider);
        return cloud == null ? null : new CloudRecording(cloud, s.AsrProvider);
    }

    /// <summary>Hinweis fuer die Einstellungen: Cloud gewaehlt, aber kein Schluessel.</summary>
    public static bool KeyMissing(AsrProvider p) => p != AsrProvider.Lokal && AsrKeys.Resolve(p) == null;

    public void Add(float[] samples)
    {
        lock (_lock)
        {
            if (_overflow) return;
            if (_buf.Count + samples.Length > MaxSamples) { _overflow = true; _buf.Clear(); _buf.TrimExcess(); return; }
            _buf.AddRange(samples);
        }
    }

    /// <summary>16-kHz-Mono-PCM (16 Bit) des ganzen Diktats oder null bei zu langer Aufnahme.</summary>
    public byte[]? ToPcm()
    {
        lock (_lock) return _overflow ? null : WavPcm.ToPcm16(_buf.ToArray());
    }

    /// <summary>Das ganze Audio als Float-Samples (fuer den spaeten lokalen Rueckfall) oder null bei zu langer Aufnahme.</summary>
    public float[]? Samples()
    {
        lock (_lock) return _overflow ? null : _buf.ToArray();
    }

    /// <summary>Fuer "Neu erkennen" im Verlauf: Audio direkt aus einer gesicherten Datei.</summary>
    public static byte[] PcmFrom(float[] samples) => WavPcm.ToPcm16(samples);
}
