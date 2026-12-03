using Anthropic;
using Anthropic.Models.Beta.Messages;
using TalkMe.Core;

namespace TalkMe.Polish;

/// <summary>
/// Glaettet ueber die Claude API (online, beste Qualitaet). Nur aktiv, wenn der Nutzer den Modus "Claude" waehlt
/// und einen API-Schluessel eingetragen hat. Gesendet wird nur der erkannte Diktat-Text, nie Audio.
/// Serverseitige Ausweichloesung (Liste mit Opus 4.8; die SDK-Version kennt "default" noch nicht) ist an: lehnt das Modell eine Anfrage ab, antwortet
/// automatisch ein passendes anderes Modell, statt dass das Glaetten scheitert.
/// </summary>
public sealed class ClaudePolisher
{
    public const string DefaultModel = "claude-opus-5-5";
    private readonly AnthropicClient _client;
    private readonly string _model;

    public ClaudePolisher(string apiKey, string model)
    {
        _client = new AnthropicClient { ApiKey = apiKey };
        _model = string.IsNullOrWhiteSpace(model) ? DefaultModel : model;
    }

    public async Task<string> PolishAsync(string text, PolishStyle style, CancellationToken ct)
    {
        var parameters = new MessageCreateParams
        {
            Model = _model,
            MaxTokens = 4000,
            System = PolishRules.SystemPrompt(style),
            Messages = [new() { Role = Role.User, Content = PolishRules.UserMessage(text) }],
            // Glaetten ist eine einfache Aufgabe: wenig Denkaufwand = schnelle Antwort
            OutputConfig = new BetaOutputConfig { Effort = Effort.Low },
            Betas = ["server-side-fallback-2026-06-01"],
            Fallbacks = new BetaFallbacksParam([new BetaFallbackParam { Model = "claude-opus-4-8" }]),
        };
        var response = await _client.Beta.Messages.Create(parameters, ct);
        if (response.StopReason == "refusal") return "";
        return string.Concat(response.Content.Select(b => b.Value).OfType<BetaTextBlock>().Select(t => t.Text)).Trim();
    }
}


