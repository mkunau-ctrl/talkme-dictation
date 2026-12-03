using System.Diagnostics;
using System.Text;
using TalkMe.Core;
using TalkMe.Core.Rules;

namespace TalkMe.Bench;

/// <summary>
/// Regel-Glaettung an Beispieldiktaten pruefen: schreibt Vorher/Nachher + Zeit nach %APPDATA%\TalkMe\bench\polish-regeln-&lt;stil&gt;.txt
/// (bleibt lokal, nicht im Repo). Eingaben: tests/fixtures/polish-de.txt, optional eine Datei mit echten Diktaten (eine Zeile je Diktat).
/// </summary>
internal static class PolishBench
{
    public static int Run(string fixtures, string? extra, PolishStyle style)
    {
        var inputs = File.ReadAllLines(fixtures).Where(l => l.Length > 0 && !l.StartsWith('#')).ToList();
        if (extra != null && File.Exists(extra)) inputs.AddRange(File.ReadAllLines(extra).Where(l => l.Trim().Length > 0));
        var settings = new Settings { PolishStyle = style, PolishMode = PolishMode.Regeln };
        var report = new StringBuilder();
        DictationText.Finish("warmup", settings);
        double total = 0;
        foreach (var input in inputs)
        {
            var sw = Stopwatch.StartNew();
            string result = DictationText.Finish(input, settings);
            double ms = sw.Elapsed.TotalMilliseconds;
            total += ms;
            report.AppendLine($"[{ms:F1} ms]");
            report.AppendLine("  VORHER:  " + input);
            report.AppendLine("  NACHHER: " + result.Replace("\n", " ⏎ "));
            report.AppendLine();
        }
        string summary = $"Regeln\t{style}\t{inputs.Count} Diktate\tschnitt={total / inputs.Count:F2} ms";
        Console.WriteLine(summary);
        Console.WriteLine(report);
        string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TalkMe", "bench");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, $"polish-regeln-{style}.txt"), summary + "\n\n" + report, Encoding.UTF8);
        return 0;
    }
}
