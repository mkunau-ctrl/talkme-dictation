using TalkMe.Core.Rules;

namespace TalkMe.Core;

/// <summary>Letzter Schritt vor dem Einfuegen: TextCleaner (Fuellwoerter, Sprachbefehle, Woerterbuch), dann je nach Modus die Regel-Glaettung.</summary>
public static class DictationText
{
    public static string Finish(string recognized, Settings settings)
    {
        var (cleaned, fertig) = Vorbereiten(recognized, settings);
        if (fertig || settings.PolishMode == PolishMode.Aus) return cleaned;
        return Rules(cleaned, settings);
    }

    /// <summary>
    /// Wie <see cref="Finish"/>, aber im Modus <see cref="PolishMode.Ki"/> mit Zeitlimit ueber <paramref name="ki"/>.
    /// Jeder Fehler, Timeout oder unbrauchbares KI-Ergebnis (null) -> sofort die Regel-Glaettung: ein Diktat darf nie verloren gehen.
    /// </summary>
    public static async Task<string> FinishAsync(string recognized, Settings settings, IKiPolisher? ki, CancellationToken ct = default,
        IPromptBuilder? prompts = null)
    {
        var (cleaned, fertig, promptBody) = VorbereitenMitPrompt(recognized, settings);
        if (promptBody != null && prompts != null && settings.PromptWithClaude && settings.PolishMode == PolishMode.Ki) // nur wenn Online-KI gewaehlt ist: im Modus Regeln/Aus verlaesst kein Text den PC
        {
            try
            {
                using var pc = CancellationTokenSource.CreateLinkedTokenSource(ct);
                pc.CancelAfter(settings.PromptKiTimeoutMs);
                string? built = await prompts.BuildAsync(promptBody, settings.SelectedStyleProfile()?.Instruction, pc.Token).ConfigureAwait(false);
                if (!string.IsNullOrWhiteSpace(built)) return built.Trim();
            }
            catch { /* Claude darf den Prompt-Modus nie kaputtmachen: unten gilt die Offline-Gliederung */ }
        }
        if (fertig || settings.PolishMode == PolishMode.Aus) return cleaned;
        if (settings.PolishMode == PolishMode.Ki && ki != null)
        {
            try
            {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                cts.CancelAfter(KiTimeoutFor(cleaned, settings));
                string? result = await ki.PolishAsync(cleaned, settings.PolishStyle, settings.SelectedStyleProfile()?.Instruction, cts.Token).ConfigureAwait(false);
                if (!string.IsNullOrWhiteSpace(result)) return result;
            }
            catch { /* KI darf nie ein Diktat verlieren: unten gilt die Regel-Glaettung */ }
        }
        return Rules(cleaned, settings);
    }

    /// <summary>
    /// Zeitlimit der KI-Glaettung: Grundwert fuer kurze Diktate, dazu 80 ms je Wort ueber 40 Woerter (lange Diktate brauchten sonst
    /// mehr als 4 s und fielen auf die Regeln zurueck), hoechstens 25 s.
    /// </summary>
    public static int KiTimeoutFor(string text, Settings settings)
    {
        int words = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;
        int basis = Math.Clamp(settings.KiTimeoutMs, 500, 10000);
        return Math.Min(25000, basis + Math.Max(0, words - 40) * 80);
    }

    /// <summary>Reinigung vor der Glaettung (TextCleaner, Fachwortschatz, ggf. Prompt-Modus). Fertig = nichts mehr zu glaetten.</summary>
    internal static (string Text, bool Fertig) Vorbereiten(string recognized, Settings settings)
    {
        var (t, f, _) = VorbereitenMitPrompt(recognized, settings);
        return (t, f);
    }

    /// <summary>Wie <see cref="Vorbereiten"/>; PromptBody ist der Auftrag ohne Ausloeser, wenn der Prompt-Modus erkannt wurde (Text ist dann die Offline-Gliederung).</summary>
    internal static (string Text, bool Fertig, string? PromptBody) VorbereitenMitPrompt(string recognized, Settings settings)
    {
        string cleaned = TextCleaner.Clean(recognized, settings.CleanerOptions());
        if (cleaned.Length == 0) return (cleaned, true, null);
        try { cleaned = Vocabulary.Apply(cleaned, settings.Vocabulary); }
        catch { /* Fachwortschatz darf nie ein Diktat verlieren */ }
        if (settings.PromptModeEnabled)
        {
            try
            {
                var trigger = Prompt.PromptTrigger.Match(cleaned);
                if (trigger != null) return (Prompt.PromptStructurer.Structure(trigger.Body), true, trigger.Body);
            }
            catch { /* Prompt-Modus darf nie ein Diktat verlieren: dann normal weiter */ }
        }
        try { cleaned = SnippetExpander.Expand(cleaned, settings.Snippets); }
        catch { /* Textbausteine dürfen kein Diktat verlieren. */ }
        return (cleaned, false, null);
    }

    internal static string Rules(string cleaned, Settings settings)
    {
        try
        {
            string polished = PolishPipeline.Run(cleaned, settings.PolishStyle);
            return polished.Length == 0 ? cleaned : polished;
        }
        catch
        {
            return cleaned; // Glaetten darf nie ein Diktat verlieren
        }
    }
}
