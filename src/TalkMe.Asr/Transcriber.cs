using SherpaOnnx;

namespace TalkMe.Asr;

/// <summary>
/// Lokale Spracherkennung ueber sherpa-onnx. Erkennt den Modelltyp am Ordnerinhalt:
/// NeMo-Transducer (Parakeet, FastConformer), NeMo-CTC, Canary, Streaming-Zipformer (Kroko).
/// Erwartet 16-kHz-Mono-Float-Samples.
/// </summary>
public sealed class Transcriber : IDisposable
{
    public const int SampleRate = 16000;
    private readonly OfflineRecognizer? _offline;
    private readonly OnlineRecognizer? _online;

    public string Kind { get; }

    public Transcriber(string modelDir, int threads = 4)
    {
        string? F(params string[] patterns)
        {
            foreach (var p in patterns)
            {
                var hit = Directory.GetFiles(modelDir, p).OrderBy(f => f.Length).FirstOrDefault();
                if (hit != null) return hit;
            }
            return null;
        }

        string tokens = F("tokens.txt") ?? throw new FileNotFoundException("tokens.txt fehlt", modelDir);
        string? encoder = F("encoder*.int8.onnx", "encoder*.onnx");
        string? decoder = F("decoder*.int8.onnx", "decoder*.onnx");
        string? joiner = F("joiner*.int8.onnx", "joiner*.onnx");
        string? single = F("model*.int8.onnx", "model*.onnx");
        string name = Path.GetFileName(modelDir.TrimEnd('\\', '/')).ToLowerInvariant();

        if (name.Contains("streaming") && encoder != null && decoder != null && joiner != null)
        {
            Kind = "streaming-transducer";
            var c = new OnlineRecognizerConfig();
            c.FeatConfig.SampleRate = SampleRate;
            c.FeatConfig.FeatureDim = 80;
            c.ModelConfig.Transducer.Encoder = encoder;
            c.ModelConfig.Transducer.Decoder = decoder;
            c.ModelConfig.Transducer.Joiner = joiner;
            c.ModelConfig.Tokens = tokens;
            c.ModelConfig.NumThreads = threads;
            c.DecodingMethod = "greedy_search";
            _online = new OnlineRecognizer(c);
            return;
        }

        var cfg = new OfflineRecognizerConfig();
        cfg.FeatConfig.SampleRate = SampleRate;
        cfg.FeatConfig.FeatureDim = 80;
        cfg.ModelConfig.Tokens = tokens;
        cfg.ModelConfig.NumThreads = threads;
        cfg.ModelConfig.Debug = 0;
        cfg.DecodingMethod = "greedy_search";

        if (name.Contains("canary") && encoder != null && decoder != null)
        {
            Kind = "canary";
            cfg.ModelConfig.Canary.Encoder = encoder;
            cfg.ModelConfig.Canary.Decoder = decoder;
            cfg.ModelConfig.Canary.SrcLang = "de";
            cfg.ModelConfig.Canary.TgtLang = "de";
            cfg.ModelConfig.Canary.UsePnc = 1;
        }
        else if (encoder != null && decoder != null && joiner != null)
        {
            Kind = "nemo-transducer";
            cfg.ModelConfig.Transducer.Encoder = encoder;
            cfg.ModelConfig.Transducer.Decoder = decoder;
            cfg.ModelConfig.Transducer.Joiner = joiner;
            cfg.ModelConfig.ModelType = "nemo_transducer";
        }
        else if (single != null)
        {
            Kind = "nemo-ctc";
            cfg.ModelConfig.NeMoCtc.Model = single;
        }
        else throw new InvalidOperationException("Unbekannter Modelltyp in " + modelDir);

        _offline = new OfflineRecognizer(cfg);
    }

    public string Transcribe(float[] samples)
    {
        if (samples.Length < SampleRate / 5) return ""; // < 0,2 s = nur Tastenrauschen

        if (_online != null)
        {
            using var s = _online.CreateStream();
            s.AcceptWaveform(SampleRate, samples);
            s.AcceptWaveform(SampleRate, new float[SampleRate / 2]); // Nachlauf, damit das letzte Wort fertig wird
            s.InputFinished();
            while (_online.IsReady(s)) _online.Decode(s);
            return _online.GetResult(s).Text.Trim();
        }

        using var stream = _offline!.CreateStream();
        stream.AcceptWaveform(SampleRate, samples);
        _offline.Decode(stream);
        return stream.Result.Text.Trim();
    }

    public void Dispose()
    {
        _offline?.Dispose();
        _online?.Dispose();
    }
}
