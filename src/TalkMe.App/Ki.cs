using System.Diagnostics;
using TalkMe.Core;
using TalkMe.Polish;

namespace TalkMe.App;

/// <summary>
/// Baut die KI-Glaettung aus den Einstellungen. Ohne Schluessel (TALKME_OPENROUTER_KEY) gibt es keinen Polisher,
/// dann gilt ueberall die Regel-Glaettung. Zaehlt Aufrufe je Tag (nur zur Info) und loggt nur Zeiten/Methoden, nie Text oder Schlüssel.
/// </summary>
internal static class Ki
{
    public static bool SchluesselVorhanden => !string.IsNullOrWhiteSpace(DeepSeekPolisher.KeyFromEnvironment());

    /// <summary>Fester Wortschatz plus aus dem Verlauf gelernte Begriffe (nur wenn Stil-Gedaechtnis an).</summary>
    public static List<string> Wortschatz(Settings s, History? h)
    {
        if (h == null || !s.LearnStyle) return s.Vocabulary;
        try { return StyleMemory.Merge(s.Vocabulary, StyleMemory.LearnedTerms(h.Entries)); }
        catch { return s.Vocabulary; }
    }

    public static IPromptBuilder? PromptBauer(Settings s)
    {
        string? key = DeepSeekPolisher.KeyFromEnvironment();
        return string.IsNullOrWhiteSpace(key) || !s.PromptWithClaude ? null : new OpenRouterPromptBuilder(key, s.PromptKiModel, onCost: c => DashboardKosten.Melde("prompt", c));
    }

    public static IKiPolisher? AusEinstellungen(Settings s, History? h = null)
    {
        string? key = DeepSeekPolisher.KeyFromEnvironment();
        if (string.IsNullOrWhiteSpace(key)) return null;
        Func<string, IReadOnlyList<StyleExample>>? examples = h == null || !s.LearnStyle || s.StyleExamples == 0
            ? null : text => StyleMemory.Similar(h.Entries, text, s.StyleExamples);
        var deepseek = new DeepSeekPolisher(key, Wortschatz(s, h), examples: examples, onCost: c => DashboardKosten.Melde("glaettung", c));
        // Kein Tageslimit (seit 2026-12-02): der Zaehler zaehlt nur zur Info, sperrt nie.
        return new LogPolisher(new KiZaehler(deepseek, Paths.KiNutzungFile));
    }

    /// <summary>Loggt Ergebnisdauer bzw. Rueckfallgrund, ohne Diktat oder Schluessel.</summary>
    private sealed class LogPolisher : IKiPolisher
    {
        private readonly IKiPolisher _inner;
        public LogPolisher(IKiPolisher inner) => _inner = inner;

        public async Task<string?> PolishAsync(string text, PolishStyle style, string? styleInstruction, CancellationToken ct)
        {
            var sw = Stopwatch.StartNew();
            string? result = await _inner.PolishAsync(text, style, styleInstruction, ct).ConfigureAwait(false);
            if (ct.IsCancellationRequested) Paths.Log($"KI Timeout nach {sw.ElapsedMilliseconds} ms -> Regeln");
            else if (result == null) Paths.Log($"KI ohne Ergebnis ({sw.ElapsedMilliseconds} ms, Netz/Antwort) -> Regeln");
            else Paths.Log($"KI ok {sw.ElapsedMilliseconds} ms, {text.Length} Zeichen");
            return result;
        }
    }
}
