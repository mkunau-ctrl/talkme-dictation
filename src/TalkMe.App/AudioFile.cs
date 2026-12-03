using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace TalkMe.App;

internal static class AudioFile
{
    /// <summary>Liest eine Audiodatei als 16-kHz-Mono-Float.</summary>
    public static float[] Load16kMono(string path)
    {
        using var reader = new AudioFileReader(path);
        ISampleProvider p = reader;
        if (p.WaveFormat.Channels > 1) p = new StereoToMonoSampleProvider(p);
        if (p.WaveFormat.SampleRate != 16000) p = new WdlResamplingSampleProvider(p, 16000);
        var all = new List<float>();
        var buf = new float[16000];
        int n;
        while ((n = p.Read(buf, 0, buf.Length)) > 0) all.AddRange(buf.AsSpan(0, n).ToArray());
        return all.ToArray();
    }
}
