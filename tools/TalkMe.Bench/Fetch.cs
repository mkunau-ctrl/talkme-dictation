using System.Text.Json;
using Concentus.Oggfile;
using Concentus.Structs;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace TalkMe.Bench;

/// <summary>
/// Laedt deutsche Testsaetze (Multilingual LibriSpeech, Test-Split, CC BY 4.0) ueber die Hugging-Face-Datasets-API,
/// verteilt ueber den ganzen Split (= viele Sprecher), und speichert 16-kHz-WAV + Referenztext.
/// </summary>
internal static class Fetch
{
    public static async Task Run(string outDir, int count)
    {
        Directory.CreateDirectory(outDir);
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
        const string api = "https://datasets-server.huggingface.co/rows?dataset=facebook/multilingual_librispeech&config=german&split=test";
        const int total = 3394;
        string refsPath = Path.Combine(outDir, "refs.tsv");
        var done = File.Exists(refsPath)
            ? File.ReadAllLines(refsPath).Select(l => l.Split('\t')[0]).ToHashSet()
            : new HashSet<string>();
        for (int i = 0; i < count; i++)
        {
            if (done.Contains($"mls-de-{i:D3}")) continue;
            int offset = (int)((long)i * total / count);
            var json = await WithRetry(() => http.GetStringAsync($"{api}&offset={offset}&length=1"));
            using var doc = JsonDocument.Parse(json);
            var row = doc.RootElement.GetProperty("rows")[0].GetProperty("row");
            string text = row.GetProperty("transcript").GetString()!;
            string src = row.GetProperty("audio")[0].GetProperty("src").GetString()!;
            byte[] opus = await WithRetry(() => http.GetByteArrayAsync(src));

            string name = $"mls-de-{i:D3}";
            float[] samples = DecodeOpusTo16k(opus);
            WriteWav(Path.Combine(outDir, name + ".wav"), samples);
            File.AppendAllText(refsPath, $"{name}\t{text}{Environment.NewLine}");
            Console.WriteLine($"{name}  {samples.Length / 16000.0:F1} s");
            await Task.Delay(1500); // freundlich zur API
        }
    }

    private static async Task<T> WithRetry<T>(Func<Task<T>> call)
    {
        for (int attempt = 1; ; attempt++)
        {
            try { return await call(); }
            catch (HttpRequestException ex) when (attempt < 6)
            {
                Console.WriteLine($"  Netzfehler ({ex.StatusCode}), warte {attempt * 10} s …");
                await Task.Delay(attempt * 10_000);
            }
        }
    }

    private static float[] DecodeOpusTo16k(byte[] opus)
    {
        var decoder = new OpusDecoder(48000, 1);
        var ogg = new OpusOggReadStream(decoder, new MemoryStream(opus));
        var pcm48 = new List<float>();
        while (ogg.HasNextPacket)
        {
            short[]? packet = ogg.DecodeNextPacket();
            if (packet == null) continue;
            foreach (var s in packet) pcm48.Add(s / 32768f);
        }
        var provider = new BufferProvider(pcm48.ToArray(), 48000);
        var resampled = new WdlResamplingSampleProvider(provider, 16000);
        var outList = new List<float>();
        var buf = new float[16000];
        int n;
        while ((n = resampled.Read(buf, 0, buf.Length)) > 0) outList.AddRange(buf.AsSpan(0, n).ToArray());
        return outList.ToArray();
    }

    private static void WriteWav(string path, float[] samples)
    {
        using var w = new WaveFileWriter(path, new WaveFormat(16000, 16, 1));
        foreach (var s in samples) w.WriteSample(Math.Clamp(s, -1f, 1f));
    }

    private sealed class BufferProvider : ISampleProvider
    {
        private readonly float[] _data;
        private int _pos;
        public BufferProvider(float[] data, int rate) { _data = data; WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(rate, 1); }
        public WaveFormat WaveFormat { get; }
        public int Read(float[] buffer, int offset, int count)
        {
            int n = Math.Min(count, _data.Length - _pos);
            Array.Copy(_data, _pos, buffer, offset, n);
            _pos += n;
            return n;
        }
    }
}
