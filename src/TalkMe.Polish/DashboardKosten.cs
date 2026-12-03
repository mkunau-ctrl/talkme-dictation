using System.Text;
using System.Text.Json;

namespace TalkMe.Polish;

/// <summary>
/// Optional: meldet die Kosten jedes Diktats (Zahl in Cent, Art, Menge) an ein eigenes Dashboard (Supabase-Funktion talkme_kosten_eintragen).
/// Nie Text, nie Audio. Ohne die Umgebungsvariablen TALKME_DASHBOARD_TOKEN, TALKME_DASHBOARD_URL und TALKME_DASHBOARD_APIKEY passiert nichts;
/// Fehler werden verschluckt (ein Diktat darf daran nie scheitern). Token und Schluessel stehen nur in Umgebungsvariablen und in keiner Meldung.
/// </summary>
public static class DashboardKosten
{
    public const string TokenVariable = "TALKME_DASHBOARD_TOKEN";
    public const string UrlVariable = "TALKME_DASHBOARD_URL";
    public const string ApiKeyVariable = "TALKME_DASHBOARD_APIKEY";

    private static readonly HttpClient Shared = new() { Timeout = TimeSpan.FromSeconds(8) };

    /// <summary>Liest die Kosten (US-Dollar) aus der OpenRouter-Antwort (usage.cost); fehlt sie, null.</summary>
    public static double? CentAusAntwort(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("usage", out var u) && u.TryGetProperty("cost", out var c) && c.TryGetDouble(out double usd) && usd >= 0)
                return usd * 100.0;
        }
        catch { }
        return null;
    }

    public static string Body(string token, string art, double cent, double? menge) =>
        JsonSerializer.Serialize(new { p_token = token, p_art = art, p_cent = Math.Round(cent, 4), p_menge = menge });

    /// <summary>Feuert die Meldung im Hintergrund ab und wartet nicht darauf.</summary>
    public static void Melde(string art, double cent, double? menge = null, HttpClient? http = null, string? token = null)
    {
        token ??= Environment.GetEnvironmentVariable(TokenVariable);
        string? url = Environment.GetEnvironmentVariable(UrlVariable);
        string? apiKey = Environment.GetEnvironmentVariable(ApiKeyVariable);
        if (string.IsNullOrWhiteSpace(token) || string.IsNullOrWhiteSpace(url) || cent < 0 || double.IsNaN(cent)) return;
        var client = http ?? Shared;
        _ = Task.Run(async () =>
        {
            try
            {
                using var req = new HttpRequestMessage(HttpMethod.Post, url.Trim());
                if (!string.IsNullOrWhiteSpace(apiKey)) req.Headers.TryAddWithoutValidation("apikey", apiKey.Trim());
                req.Content = new StringContent(Body(token.Trim(), art, cent, menge), Encoding.UTF8, "application/json");
                using var resp = await client.SendAsync(req).ConfigureAwait(false);
            }
            catch { /* Dashboard nicht erreichbar: egal */ }
        });
    }
}
