namespace TalkMe.Core.Rules;

/// <summary>
/// Reihenfolge der Regel-Glaettung (alles offline, ca. 20-150 ms je nach Laenge):
/// Umgangssprache -> falsche Satzenden -> Zahlen -> Korrektur-Kommas -> Flow-Regeln (Selbstkorrekturen, Wiederholungen,
/// Fehlstarts, Listen, Schlusszeichen) -> Satzzeichen/Kommas/Gross-Klein -> Feinschliff.
/// </summary>
public static class PolishPipeline
{
    static PolishPipeline() => System.Text.RegularExpressions.Regex.CacheSize = Math.Max(System.Text.RegularExpressions.Regex.CacheSize, 128);

    /// <summary>Erster Aufruf kostet ~1,5 s (JIT, Regex-Aufbau): beim App-Start im Hintergrund aufrufen.</summary>
    public static void WarmUp()
    {
        foreach (var style in new[] { PolishStyle.Behutsam, PolishStyle.Stark })
            Run("Ähm der Akku hat. Achtundvierzig Volt am Dienstag nein warte am Freitag erstens Milch zweitens Brot weil es regnet? Und E zwölf", style);
    }

    public static string Run(string raw, PolishStyle style)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "";
        string s = raw.Trim();
        s = SpeechCleanup.Apply(s, style);
        s = SentenceFix.MergeFalseBreaks(s);
        s = NumberWords.Apply(s);
        s = SentenceFix.MarkCorrectionCommas(s);
        s = Tidy.Apply(s);
        s = QuickPolish.Apply(s);
        s = SentenceFix.Fix(s);
        return Tidy.Apply(s);
    }
}
