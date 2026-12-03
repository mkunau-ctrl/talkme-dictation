using System.Net;
using System.Text;
using System.Text.Json;
using TalkMe.Core;
using TalkMe.Polish;

namespace TalkMe.Tests;

public class PromptBuilderTests
{
    private sealed class H : HttpMessageHandler
    {
        private readonly Func<HttpResponseMessage> _r;
        public string? Body;
        public H(Func<HttpResponseMessage> r) => _r = r;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken ct)
        {
            Body = req.Content == null ? null : await req.Content.ReadAsStringAsync(ct);
            return _r();
        }
    }

    private static HttpResponseMessage Ok(string content) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(JsonSerializer.Serialize(new { choices = new[] { new { finish_reason = "stop", message = new { content } } } }), Encoding.UTF8, "application/json"),
    };

    private const string Task = "baue mir eine kleine webseite für einen friseur mit terminbuchung und preisliste";

    [Fact]
    public async System.Threading.Tasks.Task Returns_prompt_and_sends_claude_model_with_zdr()
    {
        var h = new H(() => Ok("## Ziel\nEine Webseite für einen Friseur mit Terminbuchung und Preisliste erstellen.\n## Offene Punkte\nWelche Farben?"));
        var b = new OpenRouterPromptBuilder("sk-test", null, new HttpClient(h));
        string? r = await b.BuildAsync(Task, null, CancellationToken.None);
        Assert.StartsWith("## Ziel", r);
        Assert.Contains("anthropic/claude", h.Body);
        Assert.Contains("\"zdr\":true", h.Body);
        Assert.Contains("auftrag", h.Body);
        Assert.Contains("friseur", h.Body);
    }

    [Fact]
    public async System.Threading.Tasks.Task Null_without_key_or_on_error_or_when_too_short()
    {
        Assert.Null(await new OpenRouterPromptBuilder("", null, new HttpClient(new H(() => Ok("x")))).BuildAsync(Task, null, CancellationToken.None));
        Assert.Null(await new OpenRouterPromptBuilder("k", null, new HttpClient(new H(() => new HttpResponseMessage(HttpStatusCode.TooManyRequests)))).BuildAsync(Task, null, CancellationToken.None));
        Assert.Null(await new OpenRouterPromptBuilder("k", null, new HttpClient(new H(() => Ok("Zu kurz")))).BuildAsync(Task, null, CancellationToken.None));
    }

    private sealed class FakePrompts : IPromptBuilder
    {
        public string? Got; public string? Result;
        public Task<string?> BuildAsync(string spokenTask, string? styleInstruction, CancellationToken ct) { Got = spokenTask; return System.Threading.Tasks.Task.FromResult(Result); }
    }

    private const string Dictation = "ich möchte einen prompt machen baue mir eine kleine webseite für einen friseur mit terminbuchung und preisliste";

    [Fact]
    public async System.Threading.Tasks.Task Prompt_mode_uses_claude_result()
    {
        var p = new FakePrompts { Result = "## Ziel\nWebseite für einen Friseur." };
        string r = await DictationText.FinishAsync(Dictation, new Settings { PolishMode = PolishMode.Ki }, null, default, p);
        Assert.Equal("## Ziel\nWebseite für einen Friseur.", r);
        Assert.StartsWith("baue mir", p.Got, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async System.Threading.Tasks.Task Prompt_mode_stays_offline_when_ki_not_chosen()
    {
        var p = new FakePrompts { Result = "x" };
        await DictationText.FinishAsync(Dictation, new Settings { PolishMode = PolishMode.Regeln }, null, default, p);
        Assert.Null(p.Got);
    }

    [Fact]
    public async System.Threading.Tasks.Task Prompt_mode_falls_back_to_offline_structure()
    {
        var p = new FakePrompts { Result = null };
        string r = await DictationText.FinishAsync(Dictation, new Settings(), null, default, p);
        Assert.Equal(DictationText.Finish(Dictation, new Settings()), r);
        Assert.NotEmpty(r);
    }

    [Fact]
    public async System.Threading.Tasks.Task Normal_dictation_never_calls_prompt_builder()
    {
        var p = new FakePrompts { Result = "x" };
        await DictationText.FinishAsync("das ist ein ganz normales diktat ohne besonderen auftrag", new Settings(), null, default, p);
        Assert.Null(p.Got);
    }

    [Fact]
    public void Examples_and_serious_tone_are_in_system_prompt()
    {
        string sp = DeepSeekPolisher.SystemPrompt(PolishStyle.Stark, new List<string>(), null,
            new[] { new StyleExample("roh <b>eins", "Fertig eins.") });
        Assert.Contains("seriös", sp);
        Assert.Contains("fertig: Fertig eins.", sp);
        Assert.DoesNotContain("<b>", sp);
    }
}
