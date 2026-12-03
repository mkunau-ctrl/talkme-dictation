namespace TalkMe.Polish;

/// <summary>Verbindungs-Vorwaermen: ein leichter HEAD-Aufruf im Hintergrund; jeder Fehler ist egal.</summary>
internal static class Connections
{
    public static void Warm(HttpClient http, string url)
    {
        _ = Task.Run(async () =>
        {
            try
            {
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                using var req = new HttpRequestMessage(HttpMethod.Head, url);
                using var _ = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, cts.Token).ConfigureAwait(false);
            }
            catch { /* nur eine Optimierung */ }
        });
    }
}
