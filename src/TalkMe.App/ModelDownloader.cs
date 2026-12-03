using System.Diagnostics;

namespace TalkMe.App;

/// <summary>
/// Laedt beim ersten Start das Sprachmodell und den Sprachpausen-Detektor von den offiziellen sherpa-onnx-Releases.
/// Einmalig ~105 MB, danach alles offline. Entpacken mit dem in Windows 10/11 eingebauten tar.exe.
/// </summary>
internal static class ModelDownloader
{
    private const string Base = "https://github.com/k2-fsa/sherpa-onnx/releases/download/asr-models/";

    public static bool IsComplete(string model) =>
        File.Exists(Path.Combine(Paths.ModelDir(model), "tokens.txt")) && File.Exists(Paths.VadModel);

    /// <summary>Laedt, was fehlt. progress: (Text, Prozent 0-100).</summary>
    public static async Task EnsureAsync(string model, Action<string, int> progress, CancellationToken ct = default)
    {
        string modelsDir = Path.Combine(Paths.Root, "models");
        Directory.CreateDirectory(modelsDir);
        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(30) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("TalkMe/0.1");

        if (!File.Exists(Paths.VadModel))
            await DownloadAsync(http, Base + "silero_vad.onnx", Paths.VadModel, p => progress("Lade Sprachpausen-Erkennung", p), ct);

        if (!File.Exists(Path.Combine(Paths.ModelDir(model), "tokens.txt")))
        {
            string archive = Path.Combine(modelsDir, model + ".tar.bz2");
            await DownloadAsync(http, Base + model + ".tar.bz2", archive, p => progress("Lade Sprachmodell", p), ct);
            progress("Entpacke Sprachmodell", 100);
            var psi = new ProcessStartInfo("tar.exe", $"-xjf \"{archive}\" -C \"{modelsDir}\"")
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardError = true,
            };
            using var p = Process.Start(psi)!;
            string err = await p.StandardError.ReadToEndAsync(ct);
            await p.WaitForExitAsync(ct);
            File.Delete(archive);
            if (p.ExitCode != 0 || !File.Exists(Path.Combine(Paths.ModelDir(model), "tokens.txt")))
                throw new InvalidOperationException("Entpacken fehlgeschlagen: " + err.Trim());
        }
        Paths.Log("Modelle vollständig");
    }

    private static async Task DownloadAsync(HttpClient http, string url, string target, Action<int> progress, CancellationToken ct)
    {
        string part = target + ".part";
        using var resp = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
        resp.EnsureSuccessStatusCode();
        long total = resp.Content.Headers.ContentLength ?? -1;
        await using (var src = await resp.Content.ReadAsStreamAsync(ct))
        await using (var dst = File.Create(part))
        {
            var buf = new byte[1 << 16];
            long done = 0;
            int lastPct = -1, n;
            while ((n = await src.ReadAsync(buf, ct)) > 0)
            {
                await dst.WriteAsync(buf.AsMemory(0, n), ct);
                done += n;
                if (total > 0)
                {
                    int pct = (int)(done * 100 / total);
                    if (pct != lastPct) { progress(pct); lastPct = pct; }
                }
            }
            if (total > 0 && done != total)
                throw new IOException($"Download unvollständig ({done} von {total} Bytes)");
        }
        File.Move(part, target, overwrite: true);
    }
}
