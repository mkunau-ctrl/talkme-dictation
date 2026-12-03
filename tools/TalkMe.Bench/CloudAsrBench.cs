using System.Diagnostics;
using TalkMe.Core;
using TalkMe.Polish;

namespace TalkMe.Bench;

/// <summary>
/// cloud-asr &lt;wav-ordner&gt; [Anbieter] [referenz.txt]: schickt jede WAV an einen Cloud-Erkenner und misst Wartezeit und geschaetzte Kosten.
/// Schluessel kommt aus der Umgebungsvariable (TALKME_&lt;ANBIETER&gt;_KEY oder TALKME_ASR_KEY), nie als Argument. Ohne Schluessel passiert nichts.
/// Referenz (optional): eine Zeile je WAV in Dateinamen-Reihenfolge; daraus die Wortfehlerquote. Ausgabe enthaelt nur Zeiten/Zahlen, keinen Text.
/// </summary>
public static class CloudAsrBench
{
    public static async Task<int> Run(string wavDir, AsrProvider provider, string? referenceFile)
    {
        var asr = CloudAsrFactory.Create(provider);
        if (asr == null)
        {
            Console.WriteLine($"Kein Schluessel fuer {provider} ({AsrKeys.VariableFor(provider)} oder {AsrKeys.Generic}) - nichts gemessen.");
            return 1;
        }
        var vocab = new Settings().Vocabulary;
        var refs = referenceFile != null && File.Exists(referenceFile) ? File.ReadAllLines(referenceFile) : Array.Empty<string>();
        var pairs = new List<(string, string)>();
        double totalSec = 0, totalMs = 0;
        int n = 0, failed = 0, i = 0;
        foreach (var path in Directory.GetFiles(wavDir, "*.wav").OrderBy(p => p))
        {
            float[] x = Runner.LoadWav(path);
            byte[] pcm = WavPcm.ToPcm16(x);
            double sec = WavPcm.Seconds(pcm.Length);
            var sw = Stopwatch.StartNew();
            string? text = await asr.TranscribeAsync(pcm, vocab, CancellationToken.None);
            sw.Stop();
            n++;
            if (text == null) { failed++; Console.WriteLine($"{Path.GetFileName(path)}: {sec:F1} s Audio, FEHLGESCHLAGEN nach {sw.ElapsedMilliseconds} ms"); i++; continue; }
            totalSec += sec; totalMs += sw.ElapsedMilliseconds;
            Console.WriteLine($"{Path.GetFileName(path)}: {sec:F1} s Audio, {sw.ElapsedMilliseconds} ms Wartezeit");
            if (i < refs.Length && refs[i].Length > 0) pairs.Add((refs[i], text));
            i++;
        }
        Console.WriteLine($"Dateien: {n}, fehlgeschlagen: {failed}, Wartezeit im Schnitt: {(n - failed == 0 ? 0 : totalMs / (n - failed)):F0} ms");
        Console.WriteLine($"Kosten je 10 min Sprache (geschaetzt): {CloudPreise.Cent(provider, 600, true):F2} ct; gemessen {CloudPreise.Cent(provider, totalSec, true):F3} ct fuer {totalSec:F0} s");
        if (pairs.Count > 0) Console.WriteLine($"Wortfehlerquote: {Wer.Rate(pairs):P1} ({pairs.Count} Saetze)");
        return 0;
    }
}
