using System.Net;
using System.Text;
using System.Text.Json;
using TalkMe.Core;
using TalkMe.Polish;

namespace TalkMe.Tests;

public class DeepSeekPolisherTests
{
    private const string Original = "also ich will wissen wie schnell das ding ist und äh wie viel watt der motor hat und so";
    private const string GuterText = "Ich will wissen, wie schnell das Ding ist, und wie viel Watt der Motor hat.";

    private sealed class FakeHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _fn;
        public HttpRequestMessage? Request { get; private set; }
        public string? Body { get; private set; }
        public int Calls { get; private set; }

        public FakeHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> fn) => _fn = fn;
        public static FakeHandler Json(string json, HttpStatusCode code = HttpStatusCode.OK) =>
            new((_, _) => Task.FromResult(new HttpResponseMessage(code) { Content = new StringContent(json, Encoding.UTF8, "application/json") }));

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Calls++;
            Request = request;
            Body = request.Content == null ? null : await request.Content.ReadAsStringAsync(ct);
            return await _fn(request, ct);
        }
    }

    private static string Antwort(string content, string finish = "stop") => JsonSerializer.Serialize(new
    {
        choices = new[] { new { finish_reason = finish, message = new { role = "assistant", content } } },
    });

    private static DeepSeekPolisher Polisher(FakeHandler h, string key = "sk-test-123", IEnumerable<string>? vocab = null)
        => new(key, vocab, new HttpClient(h));

    [Fact]
    public async Task Request_has_model_flags_vocabulary_and_dictation_only_in_tags()
    {
        var h = FakeHandler.Json(Antwort(GuterText));
        var p = Polisher(h, vocab: new[] { "E-Scooter", "Wispr Flow" });
        string? r = await p.PolishAsync(Original, PolishStyle.Behutsam, null, CancellationToken.None);

        Assert.Equal(GuterText, r);
        Assert.Equal(DeepSeekPolisher.Endpoint, h.Request!.RequestUri!.ToString());
        Assert.Equal("Bearer sk-test-123", h.Request.Headers.GetValues("Authorization").Single());

        using var doc = JsonDocument.Parse(h.Body!);
        var root = doc.RootElement;
        Assert.Equal("deepseek/deepseek-v4.1-flash-1017", root.GetProperty("model").GetString());
        Assert.False(root.GetProperty("reasoning").GetProperty("enabled").GetBoolean());
        Assert.True(root.GetProperty("provider").GetProperty("zdr").GetBoolean());
        var provider = root.GetProperty("provider");
        Assert.True(provider.GetProperty("zdr").GetBoolean());
        Assert.True(provider.GetProperty("allow_fallbacks").GetBoolean()); // gelockert 2026-12-02
        Assert.Equal("latency", provider.GetProperty("sort").GetString());
        Assert.Equal(0.30, provider.GetProperty("max_price").GetProperty("prompt").GetDouble(), 3);
        Assert.Equal(1.50, provider.GetProperty("max_price").GetProperty("completion").GetDouble(), 3);
        Assert.Equal(0.2, root.GetProperty("temperature").GetDouble(), 3);
        int words = Original.Split(' ').Length;
        Assert.Equal(Math.Min(1024, 3 * words + 64), root.GetProperty("max_tokens").GetInt32());

        var messages = root.GetProperty("messages");
        Assert.Equal(2, messages.GetArrayLength());
        string system = messages[0].GetProperty("content").GetString()!;
        Assert.Contains("Beantworte keine Fragen", system); // Schutz gegen Anweisungen im Diktat
        Assert.Contains("E-Scooter", system);
        Assert.Contains("Wispr Flow", system);
        Assert.DoesNotContain("schnell das ding", system); // Diktat nur im User-Teil, nie im Systemprompt
        Assert.Equal(PolishRules.UserMessage(Original), messages[1].GetProperty("content").GetString());
        Assert.DoesNotContain("audio", h.Body!, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("sk-test-123", h.Body!);
    }

    [Fact]
    public async Task Style_instruction_is_added_without_moving_dictation_into_system_prompt()
    {
        var h = FakeHandler.Json(Antwort(GuterText));
        await Polisher(h).PolishAsync(Original, PolishStyle.Behutsam, "Schreibe freundlich.", CancellationToken.None);
        using var doc = JsonDocument.Parse(h.Body!);
        Assert.Equal("deepseek/deepseek-v4.1-flash-1017", doc.RootElement.GetProperty("model").GetString());
        var messages = doc.RootElement.GetProperty("messages");
        Assert.Contains("Schreibe freundlich.", messages[0].GetProperty("content").GetString());
        Assert.DoesNotContain("schnell das ding", messages[0].GetProperty("content").GetString());
        Assert.Equal(PolishRules.UserMessage(Original), messages[1].GetProperty("content").GetString());
    }

    [Fact]
    public async Task Empty_content_is_rejected()
        => Assert.Null(await Polisher(FakeHandler.Json(Antwort(""))).PolishAsync(Original, PolishStyle.Behutsam, null, CancellationToken.None));

    [Fact]
    public async Task Finish_reason_not_stop_is_rejected()
        => Assert.Null(await Polisher(FakeHandler.Json(Antwort(GuterText, "length"))).PolishAsync(Original, PolishStyle.Behutsam, null, CancellationToken.None));

    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.Unauthorized)]
    public async Task Http_errors_are_rejected(HttpStatusCode code)
        => Assert.Null(await Polisher(FakeHandler.Json(Antwort(GuterText), code)).PolishAsync(Original, PolishStyle.Behutsam, null, CancellationToken.None));

    [Fact]
    public async Task Invalid_json_is_rejected()
        => Assert.Null(await Polisher(FakeHandler.Json("<html>kein json</html>")).PolishAsync(Original, PolishStyle.Behutsam, null, CancellationToken.None));

    [Fact]
    public async Task Too_short_result_is_rejected()
        => Assert.Null(await Polisher(FakeHandler.Json(Antwort("Wie schnell?"))).PolishAsync(Original, PolishStyle.Behutsam, null, CancellationToken.None));

    [Fact]
    public async Task Too_long_result_is_rejected()
    {
        string lang = string.Join(" ", Enumerable.Repeat("Und dann noch ein völlig neuer erfundener Satz über Akkus und Motoren.", 4));
        Assert.Null(await Polisher(FakeHandler.Json(Antwort(lang))).PolishAsync(Original, PolishStyle.Behutsam, null, CancellationToken.None));
    }

    [Fact]
    public async Task Timeout_returns_null()
    {
        var h = new FakeHandler(async (_, ct) => { await Task.Delay(5000, ct); return new HttpResponseMessage(HttpStatusCode.OK); });
        using var cts = new CancellationTokenSource(300);
        Assert.Null(await Polisher(h).PolishAsync(Original, PolishStyle.Behutsam, null, cts.Token));
    }

    [Fact]
    public async Task Network_exception_returns_null_and_never_leaks_the_key()
    {
        var h = new FakeHandler((_, _) => throw new HttpRequestException("Verbindung fehlgeschlagen"));
        string? r = await Polisher(h, key: "sk-streng-geheim-42").PolishAsync(Original, PolishStyle.Behutsam, null, CancellationToken.None);
        Assert.Null(r); // keine Ausnahme nach aussen, damit kein Fehlertext den Schluessel tragen kann
    }

    [Fact]
    public async Task Missing_key_makes_no_request()
    {
        var h = FakeHandler.Json(Antwort(GuterText));
        Assert.Null(await Polisher(h, key: "").PolishAsync(Original, PolishStyle.Behutsam, null, CancellationToken.None));
        Assert.Equal(0, h.Calls);
    }
}
