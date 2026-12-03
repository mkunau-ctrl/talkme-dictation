using System.Diagnostics;
using NAudio.Wave;
using TalkMe.Asr;
using TalkMe.Core;

namespace TalkMe.Bench;

/// <summary>Misst ein Modell: Ladezeit, Fehlerquote (WER), Echtzeitfaktor, laengste Wartezeit, RAM-Spitze.</summary>
internal static class Runner
{
    public static int Run(string modelId, string dataDir)
    {
        string modelDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TalkMe", "models", modelId);
        int threads = int.TryParse(Environment.GetEnvironmentVariable("TALKME_THREADS"), out var t) ? t : Math.Clamp(Environment.ProcessorCount / 2, 2, 8);
        var refs = File.ReadAllLines(Path.Combine(dataDir, "refs.tsv"))
            .Select(l => l.Split('\t', 2))
            .Take(int.TryParse(Environment.GetEnvironmentVariable("TALKME_LIMIT"), out var lim) ? lim : int.MaxValue)
            .ToDictionary(p => p[0], p => p[1]);

        var proc = Process.GetCurrentProcess();
        long ramBefore = proc.WorkingSet64;
        var sw = Stopwatch.StartNew();
        using var tr = new Transcriber(modelDir, threads);
        long loadMs = sw.ElapsedMilliseconds;
        proc.Refresh();
        long ramLoaded = proc.WorkingSet64;

        var pairs = new List<(string, string)>();
        double audioSec = 0, asrSec = 0, worstMs = 0;
        foreach (var (name, reference) in refs)
        {
            float[] samples = LoadWav(Path.Combine(dataDir, name + ".wav"));
            // Pegel-Test: Saetze kuenstlich leise machen (TALKME_ATTENUATE=0.08 = auf 8 %), optional mit AutoGain wie in der App.
            if (float.TryParse(Environment.GetEnvironmentVariable("TALKME_ATTENUATE"), System.Globalization.CultureInfo.InvariantCulture, out var att))
                for (int i = 0; i < samples.Length; i++) samples[i] *= att;
            if (Environment.GetEnvironmentVariable("TALKME_AUTOGAIN") == "1")
            {
                var gain = new AutoGain();
                for (int i = 0; i < samples.Length; i += 480)
                {
                    var c = samples.AsSpan(i, Math.Min(480, samples.Length - i)).ToArray();
                    gain.Process(c);
                    c.CopyTo(samples.AsSpan(i));
                }
            }
            sw.Restart();
            string hyp = Live
                ? LiveTranscribe(tr, samples, Path.Combine(Path.GetDirectoryName(modelDir)!, "silero_vad.onnx"))
                : tr.Transcribe(samples);
            double ms = sw.Elapsed.TotalMilliseconds;
            audioSec += samples.Length / 16000.0;
            asrSec += ms / 1000;
            worstMs = Math.Max(worstMs, ms);
            pairs.Add((reference, hyp));
            if (Environment.GetEnvironmentVariable("TALKME_VERBOSE") == "1")
                Console.WriteLine($"  {name}: {samples.Length / 16000.0:F1} s Audio, {ms:F0} ms, Fehler {Wer.Edits(reference, hyp)}");
        }
        proc.Refresh();

        double wer = Wer.Rate(pairs);
        string line = $"{modelId}\t{tr.Kind}\tthreads={threads}\tWER={wer:P1}\tRTF={asrSec / audioSec:F3}\t" +
                      $"laden={loadMs}ms\tlaengste={worstMs:F0}ms\tRAM_geladen={(ramLoaded - ramBefore) / 1048576}MB\t" +
                      $"RAM_spitze={proc.PeakWorkingSet64 / 1048576}MB\tsaetze={pairs.Count}\taudio={audioSec:F0}s";
        Console.WriteLine(line);
        File.AppendAllText(Path.Combine(dataDir, "..", "ergebnisse.tsv"), $"{DateTime.Now:yyyy-MM-dd HH:mm}\t{line}{Environment.NewLine}");

        // Drei Beispiele zum Hinschauen
        foreach (var (r, h) in pairs.Take(3)) Console.WriteLine($"  REF: {r}\n  HYP: {h}");
        return 0;
    }

    /// <summary>live-Modus: so stueckeln wie die App (LiveSession), um Schnittverluste zu messen.</summary>
    public static bool Live { get; set; }
    private static ModelHost? _host;

    private static string LiveTranscribe(Transcriber tr, float[] samples, string vad)
    {
        // Ein ModelHost um den schon geladenen Transcriber, nie entladen und nie disposed
        // (sonst wuerde er den Transcriber fuer die folgenden Saetze mit wegraeumen).
        _host ??= new ModelHost(() => tr, TimeSpan.Zero);
        using var session = new LiveSession(_host, vad);
        for (int i = 0; i < samples.Length; i += 480)
            session.Feed(samples.AsSpan(i, Math.Min(480, samples.Length - i)).ToArray());
        return session.Finish();
    }

    internal static float[] LoadWav(string path)
    {
        using var reader = new WaveFileReader(path);
        var sp = reader.ToSampleProvider();
        var all = new List<float>();
        var buf = new float[16000];
        int n;
        while ((n = sp.Read(buf, 0, buf.Length)) > 0) all.AddRange(buf.AsSpan(0, n).ToArray());
        return all.ToArray();
    }
}
