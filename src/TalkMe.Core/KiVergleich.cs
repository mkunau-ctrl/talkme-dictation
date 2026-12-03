using System.Diagnostics;

namespace TalkMe.Core;

/// <summary>Eine Zeile fuer den Vergleich: Rohtext und Wunschtext.</summary>
public sealed record KiZeile(string Roh, string Soll);

/// <summary>Ergebnis des Vergleichs Regeln vs. KI (Fehlerquote nach <see cref="Wer"/>, Zeit je KI-Aufruf).</summary>
public sealed record KiVergleichErgebnis(double RegelnWer, double KiWer, int Zeilen, int Rueckfaelle, double KiMsSchnitt);

/// <summary>
/// Messwerkzeug fuer die KI-Glaettung: rechnet dieselben Diktate einmal mit Regeln und einmal mit der KI
/// (Fake in Tests, echter Polisher im Bench). Rueckfaelle werden gezaehlt, nicht schoengerechnet.
/// </summary>
public static class KiVergleich
{
    /// <summary>Format je Zeile: roh TAB soll. Leerzeilen und Zeilen mit # werden uebersprungen.</summary>
    public static List<KiZeile> Parse(IEnumerable<string> zeilen)
    {
        var list = new List<KiZeile>();
        foreach (string line in zeilen)
        {
            if (string.IsNullOrWhiteSpace(line) || line.TrimStart().StartsWith("#")) continue;
            int tab = line.IndexOf('\t');
            if (tab <= 0) continue; // ohne TAB kein Paar
            list.Add(new KiZeile(line[..tab].Trim(), line[(tab + 1)..].Trim()));
        }
        return list;
    }

    public static async Task<KiVergleichErgebnis> RunAsync(IReadOnlyList<KiZeile> zeilen, IKiPolisher? ki, Settings settings, CancellationToken ct = default)
    {
        var regeln = new List<(string Reference, string Hypothesis)>(zeilen.Count);
        var kiPaare = new List<(string Reference, string Hypothesis)>(zeilen.Count);
        int rueckfaelle = 0, versuche = 0;
        double kiMs = 0;
        foreach (var z in zeilen)
        {
            var (cleaned, fertig) = DictationText.Vorbereiten(z.Roh, settings);
            string regelnText = fertig ? cleaned : DictationText.Rules(cleaned, settings);
            string kiText = regelnText;
            if (!fertig && ki != null)
            {
                var sw = Stopwatch.StartNew();
                string? result;
                try
                {
                    using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    cts.CancelAfter(Math.Clamp(settings.KiTimeoutMs, 500, 10000));
                    result = await ki.PolishAsync(cleaned, settings.PolishStyle, settings.SelectedStyleProfile()?.Instruction, cts.Token).ConfigureAwait(false);
                }
                catch { result = null; }
                kiMs += sw.Elapsed.TotalMilliseconds;
                versuche++;
                if (string.IsNullOrWhiteSpace(result)) rueckfaelle++;
                else kiText = result;
            }
            regeln.Add((z.Soll, regelnText));
            kiPaare.Add((z.Soll, kiText));
        }
        return new KiVergleichErgebnis(
            Wer.Rate(regeln), Wer.Rate(kiPaare), zeilen.Count, rueckfaelle,
            versuche == 0 ? 0 : kiMs / versuche);
    }
}
