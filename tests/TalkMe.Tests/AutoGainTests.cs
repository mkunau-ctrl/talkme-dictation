using TalkMe.Core;
using Xunit;

namespace TalkMe.Tests;

public class AutoGainTests
{
    private const int Chunk = 480; // 30 ms bei 16 kHz, wie in der App

    // Sinus als Stand-in fuer Sprache; Spitze = amplitude.
    private static float[] Tone(double amplitude, int samples, int offset = 0)
    {
        var x = new float[samples];
        for (int i = 0; i < samples; i++) x[i] = (float)(amplitude * Math.Sin(2 * Math.PI * 200 * (i + offset) / 16000.0));
        return x;
    }

    private static float Peak(float[] x) => x.Length == 0 ? 0 : x.Max(Math.Abs);

    /// <summary>Spielt das Signal stueckweise durch und liefert die letzte Sekunde zurueck.</summary>
    private static float[] Run(AutoGain g, float[] input)
    {
        var output = new List<float>();
        for (int i = 0; i < input.Length; i += Chunk)
        {
            var c = input.AsSpan(i, Math.Min(Chunk, input.Length - i)).ToArray();
            g.Process(c);
            output.AddRange(c);
        }
        return output.TakeLast(16000).ToArray();
    }

    [Fact]
    public void Quiet_speech_is_raised()
    {
        var g = new AutoGain();
        var tail = Run(g, Tone(0.05, 16000 * 3)); // Spitze 5 %
        Assert.InRange(Peak(tail), 0.25f, 0.45f);  // Ziel ca. 35 %
    }

    [Fact]
    public void Gain_is_capped()
    {
        var g = new AutoGain { MaxGain = 4f };
        var tail = Run(g, Tone(0.02, 16000 * 4));
        Assert.True(Peak(tail) <= 0.02f * 4.01f);
    }

    [Fact]
    public void Normal_loud_speech_is_not_amplified()
    {
        var g = new AutoGain();
        var tail = Run(g, Tone(0.5, 16000 * 2));
        Assert.InRange(Peak(tail), 0.45f, 0.51f);
    }

    [Fact]
    public void Output_never_clips()
    {
        var g = new AutoGain();
        var tail = Run(g, Tone(0.99, 16000 * 2));
        Assert.True(Peak(tail) <= 1.0f);
    }

    [Fact]
    public void Background_noise_is_not_boosted()
    {
        var g = new AutoGain();
        var tail = Run(g, Tone(0.002, 16000 * 3)); // Rauschen unter der Sprachschwelle
        Assert.True(Peak(tail) <= 0.0021f);
    }

    [Fact]
    public void Loud_start_after_quiet_part_does_not_clip()
    {
        var g = new AutoGain();
        Run(g, Tone(0.04, 16000 * 2));                // erst leise (Gain steigt)
        var tail = Run(g, Tone(0.9, 16000));           // dann plötzlich laut
        Assert.True(Peak(tail) <= 1.0f);
        Assert.InRange(Peak(tail), 0.3f, 1.0f);
    }

    [Fact]
    public void Disabled_leaves_audio_untouched()
    {
        var g = new AutoGain { Enabled = false };
        var input = Tone(0.05, 4800);
        var copy = (float[])input.Clone();
        g.Process(input);
        Assert.Equal(copy, input);
    }

    [Fact]
    public void Reset_returns_to_unity_gain()
    {
        var g = new AutoGain();
        Run(g, Tone(0.03, 16000 * 2));
        g.Reset();
        var c = Tone(0.03, Chunk);
        var before = (float[])c.Clone();
        g.Process(c);
        Assert.InRange(Peak(c) / Peak(before), 0.99f, 2.5f); // nahe 1 (weich anlaufend), nicht mehr auf dem alten Hoechstwert 8
    }
}
