using System.Text;

namespace TalkMe.Core;

/// <summary>Erkennungsstufe: lokal (sherpa-onnx, offline) oder ein Cloud-Anbieter (ganzes Audio geht online, wie bei Wispr Flow).</summary>
public enum AsrProvider { Lokal, ElevenLabs, OpenAI, Groq }

/// <summary>
/// Cloud-Spracherkennung. Implementierungen liegen in TalkMe.Polish (Core darf nicht von ihnen abhaengen).
/// Jeder Fehler (Netz, Zeitlimit, HTTP-Fehler, kaputte Antwort) liefert null -> der Aufrufer faellt auf die lokale Erkennung zurueck.
/// Der Schluessel darf in keiner Meldung, keinem Log und keiner Datei auftauchen, das Audio nie in ein Log.
/// </summary>
public interface ICloudAsr
{
    string Name { get; }
    /// <summary>Erkennt 16-kHz-Mono-PCM (16 Bit, little endian). <paramref name="keyterms"/> = Fachwortliste als Hinweis an den Anbieter.</summary>
    Task<string?> TranscribeAsync(byte[] pcm16kMono, IReadOnlyList<string> keyterms, CancellationToken ct);
}

/// <summary>Umgebungsvariablen fuer die Schluessel (nie in settings.json): erst anbieterspezifisch, dann TALKME_ASR_KEY.</summary>
public static class AsrKeys
{
    public const string Generic = "TALKME_ASR_KEY";

    public static string VariableFor(AsrProvider p) => p switch
    {
        AsrProvider.ElevenLabs => "TALKME_ELEVENLABS_KEY",
        AsrProvider.OpenAI => "TALKME_OPENAI_KEY",
        AsrProvider.Groq => "TALKME_GROQ_KEY",
        _ => "",
    };

    /// <summary>Schluessel fuer den Anbieter oder null. <paramref name="read"/> ist fuer Tests austauschbar.</summary>
    public static string? Resolve(AsrProvider p, Func<string, string?>? read = null)
    {
        if (p == AsrProvider.Lokal) return null;
        read ??= Environment.GetEnvironmentVariable;
        foreach (var name in new[] { VariableFor(p), Generic })
        {
            string? v = read(name)?.Trim();
            if (!string.IsNullOrEmpty(v)) return v;
        }
        return null;
    }
}

/// <summary>Fachwortliste -> Hinweise im Format des jeweiligen Anbieters (Grenzen laut offizieller Doku, Stand 2026-12-02).</summary>
public static class AsrHints
{
    private static readonly char[] Forbidden = { '<', '>', '{', '}', '[', ']', '\\' };

    /// <summary>ElevenLabs keyterms: max. 1000, je max. 50 Zeichen und 5 Woerter, ohne &lt; &gt; { } [ ] \. Hier knapp gehalten (mehr als 100 kostet Mindestdauer).</summary>
    public static List<string> Keyterms(IEnumerable<string>? vocabulary, int max = 100)
    {
        var result = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in vocabulary ?? Array.Empty<string>())
        {
            string t = new string((raw ?? "").Where(c => Array.IndexOf(Forbidden, c) < 0 && !char.IsControl(c)).ToArray()).Trim();
            if (t.Length == 0 || t.Length > 50) continue;
            if (t.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length > 5) continue;
            if (!seen.Add(t)) continue;
            result.Add(t);
            if (result.Count >= max) break;
        }
        return result;
    }

    /// <summary>Whisper-Prompt (Groq): Whisper liest nur etwa die letzten 224 Tokens, daher kurz halten (~400 Zeichen).</summary>
    public static string WhisperPrompt(IEnumerable<string>? vocabulary, int maxChars = 400)
    {
        var sb = new StringBuilder("Diktat auf Deutsch. Begriffe: ");
        bool any = false;
        foreach (var t in Keyterms(vocabulary, 200))
        {
            int add = t.Length + 2;
            if (sb.Length + add > maxChars) break;
            if (any) sb.Append(", ");
            sb.Append(t);
            any = true;
        }
        if (!any) return "";
        sb.Append('.');
        return sb.ToString();
    }
}

/// <summary>Rohes PCM (16 Bit LE, mono) aus Float-Samples; WAV-Kopf fuer Anbieter ohne Rohformat.</summary>
public static class WavPcm
{
    public const int SampleRate = 16000;

    public static byte[] ToPcm16(float[] samples)
    {
        var bytes = new byte[samples.Length * 2];
        for (int i = 0; i < samples.Length; i++)
        {
            short s = (short)Math.Clamp((int)MathF.Round(samples[i] * 32767f), short.MinValue, short.MaxValue);
            bytes[i * 2] = (byte)(s & 0xFF);
            bytes[i * 2 + 1] = (byte)((s >> 8) & 0xFF);
        }
        return bytes;
    }

    public static byte[] ToWav(byte[] pcm)
    {
        using var ms = new MemoryStream(44 + pcm.Length);
        using var w = new BinaryWriter(ms, Encoding.ASCII, leaveOpen: true);
        w.Write(Encoding.ASCII.GetBytes("RIFF"));
        w.Write(36 + pcm.Length);
        w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
        w.Write(16);
        w.Write((short)1);            // PCM
        w.Write((short)1);            // mono
        w.Write(SampleRate);
        w.Write(SampleRate * 2);      // Bytes pro Sekunde
        w.Write((short)2);            // Blockgroesse
        w.Write((short)16);           // Bit pro Sample
        w.Write(Encoding.ASCII.GetBytes("data"));
        w.Write(pcm.Length);
        w.Write(pcm);
        w.Flush();
        return ms.ToArray();
    }

    public static double Seconds(int pcmBytes) => pcmBytes / (double)(SampleRate * 2);
}

/// <summary>Reine Info-Preise (Euro-/Dollar-Cent je Audiominute, Stand 2026-12-02, Doku der Anbieter). Keine Sperre, nur Anzeige im Log.</summary>
public static class CloudPreise
{
    /// <summary>Cent je Minute. ElevenLabs Scribe v2 ca. 3,7 ct/10 min, +20 % mit keyterms; OpenAI gpt-transcribe 0,45 ct/min; Groq 0,04 $/h.</summary>
    public static double CentProMinute(AsrProvider p, bool mitKeyterms) => p switch
    {
        AsrProvider.ElevenLabs => 0.37 * (mitKeyterms ? 1.2 : 1.0),
        AsrProvider.OpenAI => 0.45,
        AsrProvider.Groq => 0.04 / 60.0 * 100.0,
        _ => 0,
    };

    public static double Cent(AsrProvider p, double sekunden, bool mitKeyterms) => CentProMinute(p, mitKeyterms) * sekunden / 60.0;
}

public enum AsrSource { Cloud, Lokal, LokalNachFehler, Leer }

public sealed record AsrOutcome(string Text, AsrSource Source, long CloudMs);

/// <summary>
/// Ablauf nach dem Loslassen: die lokale Erkennung lief schon waehrend des Sprechens; parallel geht das ganze Audio an die Cloud.
/// Cloud-Text gewinnt (genauer). Jeder Cloud-Fehler, Timeout oder leere Text -> sofort das lokale Ergebnis. Ein Diktat geht nie verloren.
/// </summary>
public static class AsrFlow
{
    /// <summary>Hoechste Audiolaenge fuer die Cloud (Upload-Grenzen, Zeitlimit); laenger -> lokal.</summary>
    public const double MaxCloudSeconds = 600;
    public const double MinCloudSeconds = 0.3;

    /// <summary>Zeitlimit fuer die Cloud: Grundwert plus 0,15 s je Audiosekunde (Upload+Erkennung), hoechstens 60 s.</summary>
    public static int TimeoutMs(int baseMs, double audioSeconds)
        => (int)Math.Min(60000, Math.Max(500, baseMs) + audioSeconds * 150);

    public static async Task<AsrOutcome> RecognizeAsync(
        Func<string> local,
        ICloudAsr? cloud,
        byte[]? pcm,
        IReadOnlyList<string> keyterms,
        int timeoutBaseMs,
        Action<string>? log = null,
        Action? onLocalDone = null,
        CancellationToken ct = default,
        bool lazyLocal = false)
    {
        double seconds = pcm == null ? 0 : WavPcm.Seconds(pcm.Length);
        bool cloudPath = cloud != null && pcm != null && seconds >= MinCloudSeconds && seconds <= MaxCloudSeconds;
        // lazyLocal (RAM sparen): die lokale Erkennung startet nur, wenn die Cloud nichts liefert; sonst laeuft sie wie bisher sofort.
        Task<string> StartLocal() => Task.Run(() =>
        {
            try { return local() ?? ""; }
            finally { try { onLocalDone?.Invoke(); } catch { } }
        });
        Task<string>? localTask = lazyLocal && cloudPath ? null : StartLocal();

        if (cloudPath && cloud != null && pcm != null)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            string? text = null;
            string why = "ohne Text";
            try
            {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                cts.CancelAfter(TimeoutMs(timeoutBaseMs, seconds));
                text = await cloud.TranscribeAsync(pcm, keyterms, cts.Token).ConfigureAwait(false);
                if (ct.IsCancellationRequested) why = "abgebrochen";
                else if (cts.IsCancellationRequested) why = "Zeitlimit";
            }
            catch (OperationCanceledException) { why = "Zeitlimit"; }
            catch (Exception ex) { why = ex.GetType().Name; } // nie ex.Message: koennte Adressen enthalten
            if (!string.IsNullOrWhiteSpace(text))
            {
                log?.Invoke($"Cloud-Erkennung ok ({cloud.Name}, {sw.ElapsedMilliseconds} ms, {seconds:F1} s Audio)");
                return new AsrOutcome(text.Trim(), AsrSource.Cloud, sw.ElapsedMilliseconds);
            }
            log?.Invoke($"Cloud-Erkennung ohne Ergebnis ({cloud.Name}, {why}, {sw.ElapsedMilliseconds} ms) -> lokal");
            localTask ??= StartLocal();
            string fallback = (await localTask.ConfigureAwait(false)).Trim();
            return new AsrOutcome(fallback, fallback.Length == 0 ? AsrSource.Leer : AsrSource.LokalNachFehler, sw.ElapsedMilliseconds);
        }

        string t = (await (localTask ?? StartLocal()).ConfigureAwait(false)).Trim();
        return new AsrOutcome(t, t.Length == 0 ? AsrSource.Leer : AsrSource.Lokal, 0);
    }
}
