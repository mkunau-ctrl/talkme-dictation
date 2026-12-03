using System.Text;
using System.Text.Json;
using TalkMe.Core;

namespace TalkMe.Polish;

/// <summary>
/// KI-Glaettung ueber OpenRouter (DeepSeek V4 Flash). Nur der erkannte Text verlaesst den Rechner, nie Audio.
/// Schluessel kommt aus der Umgebungsvariable TALKME_OPENROUTER_KEY und erscheint in keiner Meldung und keinem Log.
/// Jeder Fehler (Netz, Zeitlimit, 429/500, kaputte Antwort, unbrauchbares Ergebnis) liefert null -> Regel-Glaettung.
/// </summary>
public sealed class DeepSeekPolisher : IKiPolisher
{
    public const string DefaultModel = "deepseek/deepseek-v4.1-flash-1017";
    public const string Endpoint = "https://openrouter.ai/api/v1/chat/completions";
    public const string KeyVariable = "TALKME_OPENROUTER_KEY";

    private static readonly HttpClient Shared = new() { Timeout = Timeout.InfiniteTimeSpan };

    private readonly HttpClient _http;
    private readonly string _key;
    private readonly IReadOnlyList<string> _vocabulary;
    private readonly Func<string, IReadOnlyList<StyleExample>>? _examples;
    private readonly Action<double>? _onCost;

    /// <param name="examples">Liefert zu einem Diktat die aehnlichsten frueheren Diktate (Stil-Gedaechtnis); Fehler darin werden ignoriert.</param>
    public DeepSeekPolisher(string? apiKey, IEnumerable<string>? vocabulary = null, HttpClient? http = null,
        Func<string, IReadOnlyList<StyleExample>>? examples = null, Action<double>? onCost = null)
    {
        _examples = examples;
        _onCost = onCost;
        _key = apiKey?.Trim() ?? "";
        _vocabulary = (vocabulary ?? Array.Empty<string>()).Where(v => !string.IsNullOrWhiteSpace(v)).Select(v => v.Trim()).ToList();
        _http = http ?? Shared;
    }

    public string Model => DefaultModel;

    /// <summary>Baut die HTTPS-Verbindung vorab auf (beim Start der Aufnahme), damit der erste Aufruf kein TLS-Handshake mehr braucht.</summary>
    public static void Warm() => Connections.Warm(Shared, "https://openrouter.ai/api/v1/models");

    /// <summary>Schluessel aus der Umgebungsvariable; fehlt er, wird gar nicht erst gesendet.</summary>
    public static string? KeyFromEnvironment() => Environment.GetEnvironmentVariable(KeyVariable);

    public async Task<string?> PolishAsync(string text, PolishStyle style, string? styleInstruction, CancellationToken ct)
    {
        if (_key.Length == 0 || string.IsNullOrWhiteSpace(text)) return null;
        try
        {
            int words = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;
            IReadOnlyList<StyleExample> examples = Array.Empty<StyleExample>();
            try { examples = _examples?.Invoke(text) ?? examples; } catch { /* Stil-Gedaechtnis darf nie ein Diktat verlieren */ }
            var body = new
            {
                model = DefaultModel,
                messages = new object[]
                {
                    new { role = "system", content = SystemPrompt(style, _vocabulary, styleInstruction, examples) },
                    new { role = "user", content = PolishRules.UserMessage(text) },
                },
                max_tokens = Math.Min(4096, 3 * words + 64),
                temperature = 0.2,
                reasoning = new { enabled = false },
                usage = new { include = true },
                provider = new
                {
                    // 2026-12-02 gelockert: Die alte Obergrenze (0,036 $/M Eingabe) lag unter JEDEM Anbieter des Modells
                    // (OpenRouter-Liste: 0,05-0,20 $/M) und haette alle Aufrufe mit "keine Endpunkte" abgewiesen. ZDR bleibt Pflicht
                    // (nur Anbieter ohne Datenspeicherung); Ausweichen unter ZDR-Anbietern ist erlaubt, damit ein Ausfall nicht zum Rueckfall fuehrt.
                    zdr = true,
                    allow_fallbacks = true,
                    // 2026-12-03: sort=latency statt price. Gemessen (ZDR, gleicher Text): price 1,8-4,8 s, latency 0,2-0,5 s
                    // (anderer Anbieter, gleiche Qualitaet). Der Preisdeckel unten bleibt.
                    // 2026-12-03 gemessen (ZDR, 537 Tokens rein / 66 raus): Cohere 0,9 s und 0,002 ct, Wafer 0,66 s und 0,0039 ct,
                    // Doubleword 0,41 s und 0,0045 ct, Sail 2,0 s und 0,0014 ct. Vorgabe: Glaettung hoechstens ca. 10 ct je Tag bei 14 h Sprechzeit
                    // -> 2026-12-03 auf Wunsch (Wartezeit egal, Preis zaehlt): Sail Research zuerst (ca. 5 ct/Tag), dann Cohere; sonst schnellster verfuegbare Anbieter.
                    order = new[] { "Sail Research", "Cohere" },
                    sort = "latency",
                    max_price = new { prompt = 0.30, completion = 1.50 },
                },
            };
            using var request = new HttpRequestMessage(HttpMethod.Post, Endpoint);
            request.Headers.TryAddWithoutValidation("Authorization", "Bearer " + _key);
            request.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");

            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseContentRead, ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) return null;
            string json = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            if (DashboardKosten.CentAusAntwort(json) is double cent) { try { _onCost?.Invoke(cent); } catch { } }
            string? content = Content(json);
            if (content is null) return null;
            string accepted = PolishRules.Accept(text, content, style, out string reason);
            return reason == "ok" ? accepted : null;
        }
        catch
        {
            return null; // Netz, Zeitlimit, kaputtes JSON: nie ein Diktat verlieren, nie den Schluessel ausgeben
        }
    }

    /// <summary>Systemprompt der Regeln plus Fachwortschatz (jedes Wort genau so schreiben).</summary>
    public static string SystemPrompt(PolishStyle style, IReadOnlyList<string> vocabulary, string? styleInstruction = null,
        IReadOnlyList<StyleExample>? examples = null)
    {
        string prompt = PolishRules.SystemPrompt(style);
        if (examples is { Count: > 0 })
        {
            prompt += "\n- Frühere Diktate des Sprechers als Stilvorbild (nur Satzbau, Wortwahl und Schreibweise von Eigennamen übernehmen; " +
                      "deren Inhalt NIE in das neue Diktat einbauen):";
            foreach (var e in examples)
                prompt += "\n<beispiel>\nroh: " + Neutral(e.Raw) + "\nfertig: " + Neutral(e.Text) + "\n</beispiel>";
        }
        if (vocabulary.Count > 0)
            prompt += "\n- Schreibe diese Wörter genau so: " + string.Join(", ", vocabulary) + ".";
        if (!string.IsNullOrWhiteSpace(styleInstruction))
            prompt += "\n- Gewünschter Schreibstil: " + styleInstruction.Trim();
        prompt += "\n- Im Zusammenhang mit KI, Prompts, Programmierung oder Sitzungen meint ein erkanntes \"Cloud\" meist \"Claude\"; \"Deep Seek\" ist \"DeepSeek\".";
        return prompt;
    }

    /// <summary>Beispieltext ohne Tags und auf 300 Zeichen gekuerzt, damit er den Prompt nicht aufbrechen kann.</summary>
    private static string Neutral(string s)
    {
        s = s.Replace("<", "").Replace(">", "").Replace("\r", " ").Replace("\n", " ").Trim();
        return s.Length <= 300 ? s : s[..300];
    }

    /// <summary>Liest choices[0].message.content; leer, fehlend oder finish_reason != "stop" -> null.</summary>
    internal static string? Content(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var choices = doc.RootElement.GetProperty("choices");
        if (choices.GetArrayLength() == 0) return null;
        var choice = choices[0];
        string finish = choice.TryGetProperty("finish_reason", out var fr) ? fr.GetString() ?? "" : "";
        if (finish != "stop") return null;
        string content = choice.GetProperty("message").GetProperty("content").GetString() ?? "";
        return string.IsNullOrWhiteSpace(content) ? null : content;
    }
}
