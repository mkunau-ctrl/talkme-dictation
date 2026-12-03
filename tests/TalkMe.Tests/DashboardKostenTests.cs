using System.Net;
using TalkMe.Polish;

namespace TalkMe.Tests;

public class DashboardKostenTests
{
    [Fact]
    public void Reads_cost_in_cent_from_openrouter_usage()
    {
        Assert.Equal(0.25, DashboardKosten.CentAusAntwort("{\"usage\":{\"cost\":0.0025}}")!.Value, 6);
        Assert.Null(DashboardKosten.CentAusAntwort("{\"usage\":{}}"));
        Assert.Null(DashboardKosten.CentAusAntwort("kein json"));
    }

    [Fact]
    public void Body_contains_token_art_cent_but_nothing_else()
    {
        string b = DashboardKosten.Body("tok", "glaettung", 0.1234567, null);
        Assert.Contains("\"p_art\":\"glaettung\"", b);
        Assert.Contains("0.1235", b);
        Assert.DoesNotContain("text", b);
    }

    private sealed class H : HttpMessageHandler
    {
        public int Calls; public string? Key;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken c) { Calls++; Key = r.Headers.GetValues("apikey").First(); return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NoContent)); }
    }

    [Fact]
    public async Task Does_nothing_without_token_and_sends_with_token()
    {
        string? old = Environment.GetEnvironmentVariable(DashboardKosten.UrlVariable);
        Environment.SetEnvironmentVariable(DashboardKosten.UrlVariable, "https://example.invalid/rpc/talkme_kosten_eintragen");
        try
        {
            var h = new H();
            DashboardKosten.Melde("erkennung", 1, 5, new HttpClient(h), token: "");
            await Task.Delay(150);
            Assert.Equal(0, h.Calls);
            DashboardKosten.Melde("erkennung", 1, 5, new HttpClient(h), token: "geheim");
            for (int i = 0; i < 40 && h.Calls == 0; i++) await Task.Delay(50);
            Assert.Equal(1, h.Calls);
        }
        finally { Environment.SetEnvironmentVariable(DashboardKosten.UrlVariable, old); }
    }
}
