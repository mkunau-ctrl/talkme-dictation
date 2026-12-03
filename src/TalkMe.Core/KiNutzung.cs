using System.Text.Json;

namespace TalkMe.Core;

/// <summary>
/// Reiner Nutzungszaehler (Info, KEINE Sperre seit 2026-12-02): je Tag nur Anzahl, Zeichen und Audiosekunden in ki-nutzung.json, nie Text oder Audio.
/// Die Cloud-Erkennung zaehlt Sekunden und geschaetzte Cent je Anbieter, damit die Kosten sichtbar bleiben.
/// </summary>
public sealed class KiNutzung
{
    public string Tag { get; set; } = "";
    public int Aufrufe { get; set; }
    public long Zeichen { get; set; }
    public int AsrAufrufe { get; set; }
    public double AsrSekunden { get; set; }
    public double AsrCent { get; set; }

    private static readonly object Gate = new();

    /// <summary>Zaehlt einen Versuch (auch wenn die KI danach scheitert: das kostet trotzdem).</summary>
    public static void Zaehle(string pfad, int zeichen, DateTime? jetzt = null)
    {
        lock (Gate)
        {
            var n = Heute(pfad, jetzt ?? DateTime.Now);
            n.Aufrufe++;
            n.Zeichen += Math.Max(0, zeichen);
            Save(pfad, n);
        }
    }

    /// <summary>Zaehlt einen Cloud-Erkennungsversuch (Audiosekunden + geschaetzte Cent).</summary>
    public static void ZaehleAsr(string pfad, double sekunden, double cent, DateTime? jetzt = null)
    {
        lock (Gate)
        {
            var n = Heute(pfad, jetzt ?? DateTime.Now);
            n.AsrAufrufe++;
            n.AsrSekunden += Math.Max(0, sekunden);
            n.AsrCent += Math.Max(0, cent);
            Save(pfad, n);
        }
    }

    /// <summary>Stand von heute (zur Anzeige).</summary>
    public static KiNutzung Stand(string pfad, DateTime? jetzt = null)
    {
        lock (Gate) return Heute(pfad, jetzt ?? DateTime.Now);
    }

    private static KiNutzung Heute(string pfad, DateTime jetzt)
    {
        var n = Load(pfad);
        string tag = jetzt.ToString("yyyy-MM-dd");
        if (n.Tag != tag) { n.Tag = tag; n.Aufrufe = 0; n.Zeichen = 0; n.AsrAufrufe = 0; n.AsrSekunden = 0; n.AsrCent = 0; }
        return n;
    }

    private static KiNutzung Load(string pfad)
    {
        try
        {
            return File.Exists(pfad)
                ? JsonSerializer.Deserialize<KiNutzung>(File.ReadAllText(pfad)) ?? new KiNutzung()
                : new KiNutzung();
        }
        catch { return new KiNutzung(); } // kaputte Datei darf nie ein Diktat verhindern
    }

    private static void Save(string pfad, KiNutzung n)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(pfad)!);
            string tmp = pfad + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(n));
            File.Move(tmp, pfad, overwrite: true);
        }
        catch { /* Zaehler ist nur ein Waechter */ }
    }
}

/// <summary>Zaehlt jeden KI-Aufruf (nur Anzahl/Zeichen), sperrt nie.</summary>
public sealed class KiZaehler : IKiPolisher
{
    private readonly IKiPolisher _inner;
    private readonly string _pfad;

    public KiZaehler(IKiPolisher inner, string pfad)
    {
        _inner = inner;
        _pfad = pfad;
    }

    public async Task<string?> PolishAsync(string text, PolishStyle style, string? styleInstruction, CancellationToken ct)
    {
        try { return await _inner.PolishAsync(text, style, styleInstruction, ct).ConfigureAwait(false); }
        finally { KiNutzung.Zaehle(_pfad, text.Length); }
    }
}
