using System.Text;
using TalkMe.Asr;

namespace TalkMe.Bench;

/// <summary>
/// wavs &lt;modellordner&gt; &lt;wav-ordner&gt; &lt;ausgabedatei&gt;: erkennt jede Aufnahme eines Ordners (z. B. die gesicherten eigenen Diktate) mit einem Modell
/// und schreibt Name, Dauer, Spitzenpegel und Text in eine Datei, damit mehrere Modelle an echtem Audio verglichen werden koennen.
/// Die Ausgabe enthaelt Diktattext: sie bleibt lokal (nie ins Repo).
/// </summary>
public static class WavsBench
{
    public static int Run(string modelDir, string wavDir, string outFile)
    {
        using var tr = new Transcriber(modelDir, 4);
        var sb = new StringBuilder();
        foreach (var path in Directory.GetFiles(wavDir, "*.wav").OrderBy(p => p))
        {
            float[] x = Runner.LoadWav(path);
            float peak = x.Length == 0 ? 0 : x.Max(Math.Abs);
            string text;
            try { text = tr.Transcribe(x); } catch (Exception ex) { text = "FEHLER " + ex.GetType().Name; }
            sb.AppendLine($"{Path.GetFileName(path)}\t{x.Length / 16000.0:0.0}s\tSpitze {peak:P0}\t{text.Trim()}");
        }
        File.WriteAllText(outFile, sb.ToString(), Encoding.UTF8);
        Console.WriteLine("Fertig: " + outFile);
        return 0;
    }
}
