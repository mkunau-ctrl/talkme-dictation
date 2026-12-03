using TalkMe.Core;
using TalkMe.Polish;

namespace TalkMe.Bench;

/// <summary>
/// ki-vergleich &lt;datei&gt; [Behutsam|Stark]: Rohtext und Wunschtext je Zeile (roh TAB soll).
/// Misst Fehlerquote der Regel-Glaettung gegen die KI und die Zeit je Aufruf. Ohne Schluessel nur Regeln.
/// </summary>
internal static class KiVergleichBench
{
    public static async Task<int> Run(string datei, PolishStyle style)
    {
        var zeilen = KiVergleich.Parse(File.ReadAllLines(datei));
        if (zeilen.Count == 0)
        {
            Console.WriteLine("Keine Zeilen im Format 'roh<TAB>soll' gefunden.");
            return 1;
        }
        var settings = new Settings { PolishMode = PolishMode.Ki, PolishStyle = style };
        IKiPolisher? ki = null;
        string? key = Environment.GetEnvironmentVariable(DeepSeekPolisher.KeyVariable);
        if (string.IsNullOrWhiteSpace(key))
            Console.WriteLine($"{DeepSeekPolisher.KeyVariable} fehlt – nur Regeln werden gemessen.");
        else
        {
            string nutzung = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TalkMe", "ki-nutzung.json");
            ki = new KiZaehler(new DeepSeekPolisher(key, settings.Vocabulary), nutzung);
        }
        var r = await KiVergleich.RunAsync(zeilen, ki, settings);
        Console.WriteLine($"Zeilen: {r.Zeilen}, Rückfälle: {r.Rueckfaelle}");
        Console.WriteLine($"Regeln: {r.RegelnWer:P1} Wortfehler");
        Console.WriteLine($"KI:     {r.KiWer:P1} Wortfehler");
        if (ki != null) Console.WriteLine($"KI-Zeit: {r.KiMsSchnitt:F0} ms je Aufruf");
        return 0;
    }
}
