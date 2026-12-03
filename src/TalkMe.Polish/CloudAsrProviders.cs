using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using TalkMe.Core;

namespace TalkMe.Polish;

/// <summary>
/// Gemeinsame Basis der Cloud-Erkenner: ein Multipart-Upload des ganzen Diktats, Antwort-JSON mit "text".
/// Jeder Fehler liefert null (-> lokale Erkennung). Der Schluessel steht nur im Authorization-/xi-api-key-Header
/// und erscheint nie in einer Meldung, einem Log oder einer Datei; das Audio wird nie protokolliert.
/// </summary>
public abstract class CloudAsrBase : ICloudAsr
{
    private static readonly HttpClient Shared = new() { Timeout = Timeout.InfiniteTimeSpan };

    /// <summary>Verbindung zum Anbieter vorab aufbauen (spart den TLS-Handshake nach dem Loslassen).</summary>
    public static void Warm(string url) => Connections.Warm(Shared, url);

    protected readonly string Key;
    private readonly HttpClient _http;

    protected CloudAsrBase(string? apiKey, HttpClient? http)
    {
        Key = apiKey?.Trim() ?? "";
        _http = http ?? Shared;
    }

    public abstract string Name { get; }
    public abstract string Endpoint { get; }
    protected abstract void AddAuth(HttpRequestMessage request);
    protected abstract MultipartFormDataContent Build(byte[] pcm, IReadOnlyList<string> keyterms);

    public async Task<string?> TranscribeAsync(byte[] pcm16kMono, IReadOnlyList<string> keyterms, CancellationToken ct)
    {
        if (Key.Length == 0 || pcm16kMono == null || pcm16kMono.Length < WavPcm.SampleRate / 5 * 2) return null;
        try
        {
            using var form = Build(pcm16kMono, keyterms ?? Array.Empty<string>());
            using var request = new HttpRequestMessage(HttpMethod.Post, Endpoint) { Content = form };
            AddAuth(request);
            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseContentRead, ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) return null;
            string json = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            return ParseText(json);
        }
        catch
        {
            return null; // Netz, Zeitlimit, kaputtes JSON: nie ein Diktat verlieren, nie den Schluessel ausgeben
        }
    }

    /// <summary>Liest das Feld "text"; leer oder fehlend -> null.</summary>
    public static string? ParseText(string json)
    {
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.TryGetProperty("text", out var t)) return null;
        string text = t.GetString() ?? "";
        return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }

    protected static void Field(MultipartFormDataContent form, string name, string value)
    {
        var c = new StringContent(value, Encoding.UTF8);
        c.Headers.ContentType = null; // reine Formularfelder ohne Content-Type
        form.Add(c, name);
    }

    protected static void FileField(MultipartFormDataContent form, byte[] bytes, string mime, string fileName)
    {
        var c = new ByteArrayContent(bytes);
        c.Headers.ContentType = new MediaTypeHeaderValue(mime);
        form.Add(c, "file", fileName);
    }
}

/// <summary>
/// ElevenLabs Scribe v2 (Standard, genaueste Stufe im Vergleichstest). POST /v1/speech-to-text, Header xi-api-key.
/// Rohes PCM (file_format=pcm_s16le_16) = geringere Latenz. Fachwoerter als keyterms (laut Doku +20 % Preis).
/// </summary>
public sealed class ElevenLabsAsr : CloudAsrBase
{
    public const string Model = "scribe_v2";
    public override string Name => "ElevenLabs Scribe v2";
    public override string Endpoint => "https://api.elevenlabs.io/v1/speech-to-text";

    public ElevenLabsAsr(string? apiKey, HttpClient? http = null) : base(apiKey, http) { }

    protected override void AddAuth(HttpRequestMessage request) => request.Headers.TryAddWithoutValidation("xi-api-key", Key);

    protected override MultipartFormDataContent Build(byte[] pcm, IReadOnlyList<string> keyterms)
    {
        var form = new MultipartFormDataContent();
        Field(form, "model_id", Model);
        Field(form, "language_code", "de");
        Field(form, "file_format", "pcm_s16le_16");
        Field(form, "tag_audio_events", "false");
        Field(form, "timestamps_granularity", "none");
        foreach (var k in AsrHints.Keyterms(keyterms)) Field(form, "keyterms", k);
        FileField(form, pcm, "application/octet-stream", "diktat.pcm");
        return form;
    }
}

/// <summary>
/// OpenAI gpt-transcribe (ersetzt whisper-1 / gpt-4o-transcribe, die am 2027-02-26 abgeschaltet werden).
/// POST /v1/audio/transcriptions; languages[] statt language, keywords[] als Fachwort-Hinweise.
/// </summary>
public sealed class OpenAiAsr : CloudAsrBase
{
    public const string Model = "gpt-transcribe";
    public override string Name => "OpenAI gpt-transcribe";
    public override string Endpoint => "https://api.openai.com/v1/audio/transcriptions";

    public OpenAiAsr(string? apiKey, HttpClient? http = null) : base(apiKey, http) { }

    protected override void AddAuth(HttpRequestMessage request) => request.Headers.TryAddWithoutValidation("Authorization", "Bearer " + Key);

    protected override MultipartFormDataContent Build(byte[] pcm, IReadOnlyList<string> keyterms)
    {
        var form = new MultipartFormDataContent();
        Field(form, "model", Model);
        Field(form, "languages[]", "de");
        foreach (var k in AsrHints.Keyterms(keyterms)) Field(form, "keywords[]", k);
        FileField(form, WavPcm.ToWav(pcm), "audio/wav", "diktat.wav");
        return form;
    }
}

/// <summary>Groq Whisper large-v3-turbo (billigste Stufe, ca. 0,04 $/h). OpenAI-kompatibel; Fachwoerter als Whisper-Prompt.</summary>
public sealed class GroqAsr : CloudAsrBase
{
    public const string Model = "whisper-large-v3-turbo";
    public override string Name => "Groq Whisper large-v3-turbo";
    public override string Endpoint => "https://api.groq.com/openai/v1/audio/transcriptions";

    public GroqAsr(string? apiKey, HttpClient? http = null) : base(apiKey, http) { }

    protected override void AddAuth(HttpRequestMessage request) => request.Headers.TryAddWithoutValidation("Authorization", "Bearer " + Key);

    protected override MultipartFormDataContent Build(byte[] pcm, IReadOnlyList<string> keyterms)
    {
        var form = new MultipartFormDataContent();
        Field(form, "model", Model);
        Field(form, "language", "de");
        Field(form, "temperature", "0");
        Field(form, "response_format", "json");
        string prompt = AsrHints.WhisperPrompt(keyterms);
        if (prompt.Length > 0) Field(form, "prompt", prompt);
        FileField(form, WavPcm.ToWav(pcm), "audio/wav", "diktat.wav");
        return form;
    }
}

/// <summary>Baut den Cloud-Erkenner zur Einstellung; ohne Schluessel oder bei Lokal gibt es keinen (null -> lokale Erkennung).</summary>
public static class CloudAsrFactory
{
    public static ICloudAsr? Create(AsrProvider provider, Func<string, string?>? readEnv = null, HttpClient? http = null)
    {
        string? key = AsrKeys.Resolve(provider, readEnv);
        if (key == null) return null;
        return provider switch
        {
            AsrProvider.ElevenLabs => new ElevenLabsAsr(key, http),
            AsrProvider.OpenAI => new OpenAiAsr(key, http),
            AsrProvider.Groq => new GroqAsr(key, http),
            _ => null,
        };
    }
}
