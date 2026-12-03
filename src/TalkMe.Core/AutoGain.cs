namespace TalkMe.Core;

/// <summary>
/// Hebt leise oder undeutliche Sprache automatisch an, bevor sie zur Pausen-Erkennung und zum Modell geht.
/// Arbeitet stueckweise (Callback-Takt des Mikros, ca. 30 ms): Nur Sprachstuecke (Spitze ueber der Schwelle) steuern die Verstaerkung,
/// Rauschen und Stille bleiben unveraendert. Laut wird sofort zurueckgenommen, leise wird weich hochgeregelt; ein weicher Begrenzer verhindert Uebersteuern.
/// </summary>
public sealed class AutoGain
{
    public bool Enabled { get; set; } = true;
    /// <summary>Hoechste Verstaerkung (Faktor). 8 = +18 dB.</summary>
    public float MaxGain { get; set; } = 8f;
    /// <summary>Angestrebte Sprachspitze (0..1). 0,35 = ca. -9 dBFS.</summary>
    public float TargetPeak { get; set; } = 0.35f;
    /// <summary>Spitzen darunter gelten als Rauschen/Stille und aendern die Verstaerkung nicht.</summary>
    public float SpeechThreshold { get; set; } = 0.004f;

    private float _gain = 1f;
    private float _level;

    public float CurrentGain => _gain;

    public void Reset()
    {
        _gain = 1f;
        _level = 0f;
    }

    /// <summary>Veraendert die Samples im Puffer direkt.</summary>
    public void Process(float[] chunk)
    {
        if (!Enabled || chunk.Length == 0) return;

        float peak = 0f;
        foreach (float v in chunk) { float a = MathF.Abs(v); if (a > peak) peak = a; }

        float start = _gain;
        if (peak >= SpeechThreshold)
        {
            // Pegel: schnell hoch, langsam runter (ca. 1,5 s), damit kurze Pausen die Verstaerkung nicht hochjagen.
            _level = peak > _level ? peak : _level * 0.98f + peak * 0.02f;
            float desired = Math.Clamp(TargetPeak / _level, 1f, MaxGain);
            _gain = desired < _gain ? desired : _gain + (desired - _gain) * 0.15f;
        }

        if (start == 1f && _gain == 1f) { Limit(chunk); return; }
        int n = chunk.Length;
        for (int i = 0; i < n; i++)
        {
            float g = start + (_gain - start) * (i + 1) / n; // weich ueber das Stueck, keine Spruenge
            chunk[i] = Limit(chunk[i] * g);
        }
    }

    private static void Limit(float[] x)
    {
        for (int i = 0; i < x.Length; i++) x[i] = Limit(x[i]);
    }

    // Unter 0,8 unveraendert, darueber weich in Richtung 1,0 gedrueckt.
    private static float Limit(float v)
    {
        float a = MathF.Abs(v);
        if (a <= 0.8f) return v;
        float y = 0.8f + 0.2f * MathF.Tanh((a - 0.8f) / 0.2f);
        return v < 0 ? -y : y;
    }
}
