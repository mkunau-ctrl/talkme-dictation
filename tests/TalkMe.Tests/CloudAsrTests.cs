using System.Net;
using System.Text;
using TalkMe.Core;
using TalkMe.Polish;

namespace TalkMe.Tests;

public class CloudAsrTests
{
    private static byte[] Pcm(double seconds) => new byte[(int)(seconds * 32000)];

    private sealed class FakeCloud : ICloudAsr
    {
        private readonly Func<CancellationToken, Task<string?>> _fn;
        public int Calls { get; private set; }
        public IReadOnlyList<string>? Terms { get; private set; }
        public FakeCloud(Func<CancellationToken, Task<string?>> fn) => _fn = fn;
        public string Name => "Fake";
        public Task<string?> TranscribeAsync(byte[] pcm, IReadOnlyList<string> keyterms, CancellationToken ct)
        {
            Calls++;
            Terms = keyterms;
            return _fn(ct);
        }
    }

    private sealed class FakeHandler : HttpMessageHandler
    {
        private readonly HttpStatusCode _code;
        private readonly string _body;
        public HttpRequestMessage? Request { get; private set; }
        public string? Body { get; private set; }
        public FakeHandler(string body, HttpStatusCode code = HttpStatusCode.OK) { _body = body; _code = code; }
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Request = request;
            Body = request.Content == null ? null : Encoding.UTF8.GetString(await request.Content.ReadAsByteArrayAsync(ct)).Replace('\0', ' ');
            return new HttpResponseMessage(_code) { Content = new StringContent(_body, Encoding.UTF8, "application/json") };
        }
    }

    // ---------- Hinweise ----------

    [Fact]
    public void Keyterms_respect_limits_and_drop_forbidden_characters()
    {
        var terms = AsrHints.Keyterms(new[]
        {
            "Supabase", "supabase", "Wispr Flow", "a b c d e f", new string('x', 51), "  ", "<Skript>", "Ke[rn]", "E-Scooter",
        });
        Assert.Equal(new[] { "Supabase", "Wispr Flow", "Skript", "Kern", "E-Scooter" }, terms);
    }

    [Fact]
    public void Keyterms_are_capped()
    {
        var many = Enumerable.Range(0, 300).Select(i => "Wort" + i);
        Assert.Equal(100, AsrHints.Keyterms(many).Count);
        Assert.Equal(5, AsrHints.Keyterms(many, 5).Count);
    }

    [Fact]
    public void Whisper_prompt_is_short_and_empty_without_vocabulary()
    {
        Assert.Equal("", AsrHints.WhisperPrompt(Array.Empty<string>()));
        string p = AsrHints.WhisperPrompt(Enumerable.Range(0, 200).Select(i => "Begriff" + i));
        Assert.True(p.Length <= 402);
        Assert.StartsWith("Diktat auf Deutsch. Begriffe: Begriff0, Begriff1", p);
        Assert.EndsWith(".", p);
    }

    // ---------- Schluessel ----------

    [Fact]
    public void Key_prefers_provider_variable_then_generic_and_never_for_local()
    {
        var env = new Dictionary<string, string?> { ["TALKME_ASR_KEY"] = "generisch", ["TALKME_GROQ_KEY"] = " gsk-1 " };
        Assert.Equal("gsk-1", AsrKeys.Resolve(AsrProvider.Groq, n => env.GetValueOrDefault(n)));
        Assert.Equal("generisch", AsrKeys.Resolve(AsrProvider.ElevenLabs, n => env.GetValueOrDefault(n)));
        Assert.Null(AsrKeys.Resolve(AsrProvider.Lokal, n => env.GetValueOrDefault(n)));
        Assert.Null(AsrKeys.Resolve(AsrProvider.OpenAI, _ => "  "));
    }

    [Fact]
    public void Factory_returns_null_without_key_and_right_provider_with_key()
    {
        Assert.Null(CloudAsrFactory.Create(AsrProvider.ElevenLabs, _ => null));
        Assert.Null(CloudAsrFactory.Create(AsrProvider.Lokal, _ => "k"));
        Assert.IsType<ElevenLabsAsr>(CloudAsrFactory.Create(AsrProvider.ElevenLabs, _ => "k"));
        Assert.IsType<OpenAiAsr>(CloudAsrFactory.Create(AsrProvider.OpenAI, _ => "k"));
        Assert.IsType<GroqAsr>(CloudAsrFactory.Create(AsrProvider.Groq, _ => "k"));
    }

    // ---------- Audio ----------

    [Fact]
    public void Pcm_conversion_clamps_and_is_little_endian()
    {
        var b = WavPcm.ToPcm16(new[] { 0f, 1f, -1f, 2f, 0.5f });
        Assert.Equal(10, b.Length);
        Assert.Equal(0, BitConverter.ToInt16(b, 0));
        Assert.Equal(32767, BitConverter.ToInt16(b, 2));
        Assert.Equal(-32767, BitConverter.ToInt16(b, 4));
        Assert.Equal(32767, BitConverter.ToInt16(b, 6));
        Assert.InRange(BitConverter.ToInt16(b, 8), 16383, 16384);
    }

    [Fact]
    public void Wav_header_is_valid_16k_mono_16bit()
    {
        var wav = WavPcm.ToWav(new byte[3200]);
        Assert.Equal("RIFF", Encoding.ASCII.GetString(wav, 0, 4));
        Assert.Equal(36 + 3200, BitConverter.ToInt32(wav, 4));
        Assert.Equal(1, BitConverter.ToInt16(wav, 20));
        Assert.Equal(1, BitConverter.ToInt16(wav, 22));
        Assert.Equal(16000, BitConverter.ToInt32(wav, 24));
        Assert.Equal(16, BitConverter.ToInt16(wav, 34));
        Assert.Equal(3200, BitConverter.ToInt32(wav, 40));
        Assert.Equal(44 + 3200, wav.Length);
    }

    // ---------- Preise (nur Info) ----------

    [Fact]
    public void Prices_match_researched_values_per_ten_minutes()
    {
        Assert.Equal(3.7, CloudPreise.Cent(AsrProvider.ElevenLabs, 600, false), 2);
        Assert.Equal(4.44, CloudPreise.Cent(AsrProvider.ElevenLabs, 600, true), 2);
        Assert.Equal(4.5, CloudPreise.Cent(AsrProvider.OpenAI, 600, false), 2);
        Assert.Equal(0.67, CloudPreise.Cent(AsrProvider.Groq, 600, false), 2);
        Assert.Equal(0, CloudPreise.Cent(AsrProvider.Lokal, 600, false));
    }

    // ---------- Anbieter-Anfragen ----------

    [Fact]
    public async Task ElevenLabs_request_has_model_language_raw_pcm_keyterms_and_key_only_in_header()
    {
        var h = new FakeHandler("{\"text\":\"Hallo Welt.\",\"language_code\":\"deu\"}");
        var asr = new ElevenLabsAsr("el-geheim-123", new HttpClient(h));
        string? r = await asr.TranscribeAsync(Pcm(1), new[] { "Supabase", "Wispr Flow" }, CancellationToken.None);

        Assert.Equal("Hallo Welt.", r);
        Assert.Equal("https://api.elevenlabs.io/v1/speech-to-text", h.Request!.RequestUri!.ToString());
        Assert.Equal("el-geheim-123", h.Request.Headers.GetValues("xi-api-key").Single());
        Assert.Contains("scribe_v2", h.Body);
        Assert.Contains("pcm_s16le_16", h.Body);
        Assert.Contains("name=keyterms", h.Body);
        Assert.Contains("Wispr Flow", h.Body);
        Assert.DoesNotContain("el-geheim-123", h.Body);
    }

    [Fact]
    public async Task OpenAi_request_uses_gpt_transcribe_languages_and_keywords()
    {
        var h = new FakeHandler("{\"text\":\"Guten Tag\",\"languages\":[{\"code\":\"de\"}]}");
        var asr = new OpenAiAsr("sk-geheim-1", new HttpClient(h));
        string? r = await asr.TranscribeAsync(Pcm(1), new[] { "Claude" }, CancellationToken.None);

        Assert.Equal("Guten Tag", r);
        Assert.Equal("https://api.openai.com/v1/audio/transcriptions", h.Request!.RequestUri!.ToString());
        Assert.Equal("Bearer sk-geheim-1", h.Request.Headers.Authorization!.ToString());
        Assert.Contains("gpt-transcribe", h.Body);
        Assert.Contains("name=\"languages[]\"", h.Body);
        Assert.Contains("name=\"keywords[]\"", h.Body);
        Assert.Contains("RIFF", h.Body);
        Assert.DoesNotContain("whisper-1", h.Body);
    }

    [Fact]
    public async Task Groq_request_uses_turbo_german_and_vocabulary_prompt()
    {
        var h = new FakeHandler("{\"text\":\"Tach\"}");
        var asr = new GroqAsr("gsk-geheim-1", new HttpClient(h));
        string? r = await asr.TranscribeAsync(Pcm(1), new[] { "Vercel" }, CancellationToken.None);

        Assert.Equal("Tach", r);
        Assert.Equal("https://api.groq.com/openai/v1/audio/transcriptions", h.Request!.RequestUri!.ToString());
        Assert.Contains("whisper-large-v3-turbo", h.Body);
        Assert.Contains("Begriffe: Vercel.", h.Body);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "{\"detail\":\"bad key\"}")]
    [InlineData(HttpStatusCode.TooManyRequests, "{}")]
    [InlineData(HttpStatusCode.InternalServerError, "oops")]
    [InlineData(HttpStatusCode.OK, "kein json")]
    [InlineData(HttpStatusCode.OK, "{\"text\":\"   \"}")]
    [InlineData(HttpStatusCode.OK, "{\"nichts\":1}")]
    public async Task Every_failure_returns_null_for_all_providers(HttpStatusCode code, string body)
    {
        foreach (var asr in new ICloudAsr[]
        {
            new ElevenLabsAsr("k", new HttpClient(new FakeHandler(body, code))),
            new OpenAiAsr("k", new HttpClient(new FakeHandler(body, code))),
            new GroqAsr("k", new HttpClient(new FakeHandler(body, code))),
        })
            Assert.Null(await asr.TranscribeAsync(Pcm(1), Array.Empty<string>(), CancellationToken.None));
    }

    private sealed class ThrowingHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
            => throw new HttpRequestException("kaputt");
    }

    [Fact]
    public async Task Network_error_returns_null_and_does_not_throw()
    {
        var h = new HttpClient(new ThrowingHandler());
        Assert.Null(await new ElevenLabsAsr("k", h).TranscribeAsync(Pcm(1), Array.Empty<string>(), CancellationToken.None));
    }

    [Fact]
    public async Task Without_key_nothing_is_sent()
    {
        var h = new FakeHandler("{\"text\":\"x\"}");
        Assert.Null(await new ElevenLabsAsr("  ", new HttpClient(h)).TranscribeAsync(Pcm(1), Array.Empty<string>(), CancellationToken.None));
        Assert.Null(h.Request);
    }

    // ---------- Ablauf mit Rueckfall ----------

    [Fact]
    public async Task Cloud_text_wins_and_local_cleanup_still_runs()
    {
        var cloud = new FakeCloud(_ => Task.FromResult<string?>("Cloud-Text."));
        bool cleaned = false;
        var o = await AsrFlow.RecognizeAsync(() => "lokaler text", cloud, Pcm(3), new[] { "A" }, 8000, onLocalDone: () => cleaned = true);
        Assert.Equal("Cloud-Text.", o.Text);
        Assert.Equal(AsrSource.Cloud, o.Source);
        Assert.Equal(new[] { "A" }, cloud.Terms);
        SpinWait.SpinUntil(() => cleaned, 2000);
        Assert.True(cleaned);
    }

    [Fact]
    public async Task Lazy_local_is_not_started_when_cloud_wins()
    {
        var cloud = new FakeCloud(_ => Task.FromResult<string?>("Cloud-Text."));
        int calls = 0;
        var o = await AsrFlow.RecognizeAsync(() => { calls++; return "lokal"; }, cloud, Pcm(3), Array.Empty<string>(), 8000, lazyLocal: true);
        Assert.Equal(AsrSource.Cloud, o.Source);
        await Task.Delay(100);
        Assert.Equal(0, calls);
    }

    [Fact]
    public async Task Lazy_local_runs_after_cloud_failure_and_without_cloud()
    {
        var failing = new FakeCloud(_ => Task.FromResult<string?>(null));
        var o = await AsrFlow.RecognizeAsync(() => "lokal", failing, Pcm(3), Array.Empty<string>(), 8000, lazyLocal: true);
        Assert.Equal("lokal", o.Text);
        Assert.Equal(AsrSource.LokalNachFehler, o.Source);
        var p = await AsrFlow.RecognizeAsync(() => "nur lokal", null, Pcm(3), Array.Empty<string>(), 8000, lazyLocal: true);
        Assert.Equal(AsrSource.Lokal, p.Source);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("leer")]
    [InlineData("wirft")]
    public async Task Cloud_failure_falls_back_to_local_text(string fall)
    {
        var cloud = new FakeCloud(_ => fall switch
        {
            "null" => Task.FromResult<string?>(null),
            "leer" => Task.FromResult<string?>("  "),
            _ => throw new InvalidOperationException("geheimer-schluessel-im-text"),
        });
        var logs = new List<string>();
        var o = await AsrFlow.RecognizeAsync(() => "lokaler text", cloud, Pcm(3), Array.Empty<string>(), 8000, logs.Add);
        Assert.Equal("lokaler text", o.Text);
        Assert.Equal(AsrSource.LokalNachFehler, o.Source);
        Assert.DoesNotContain(logs, l => l.Contains("geheimer-schluessel"));
    }

    [Fact]
    public async Task Timeout_falls_back_to_local_quickly()
    {
        var cloud = new FakeCloud(async ct => { await Task.Delay(Timeout.Infinite, ct); return "nie"; });
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var o = await AsrFlow.RecognizeAsync(() => "lokal", cloud, Pcm(1), Array.Empty<string>(), 500);
        Assert.Equal("lokal", o.Text);
        Assert.Equal(AsrSource.LokalNachFehler, o.Source);
        Assert.True(sw.ElapsedMilliseconds < 3000, $"Rueckfall dauerte {sw.ElapsedMilliseconds} ms");
    }

    [Fact]
    public async Task No_cloud_or_too_short_or_too_long_audio_uses_local_without_calling_cloud()
    {
        var cloud = new FakeCloud(_ => Task.FromResult<string?>("cloud"));
        Assert.Equal(AsrSource.Lokal, (await AsrFlow.RecognizeAsync(() => "l", null, Pcm(3), Array.Empty<string>(), 8000)).Source);
        Assert.Equal(AsrSource.Lokal, (await AsrFlow.RecognizeAsync(() => "l", cloud, Pcm(0.1), Array.Empty<string>(), 8000)).Source);
        Assert.Equal(AsrSource.Lokal, (await AsrFlow.RecognizeAsync(() => "l", cloud, Pcm(AsrFlow.MaxCloudSeconds + 1), Array.Empty<string>(), 8000)).Source);
        Assert.Equal(0, cloud.Calls);
    }

    [Fact]
    public async Task Empty_everywhere_is_reported_as_empty()
    {
        var cloud = new FakeCloud(_ => Task.FromResult<string?>(null));
        var o = await AsrFlow.RecognizeAsync(() => "", cloud, Pcm(2), Array.Empty<string>(), 8000);
        Assert.Equal("", o.Text);
        Assert.Equal(AsrSource.Leer, o.Source);
    }

    [Fact]
    public async Task Throwing_local_recognition_never_breaks_cloud_result()
    {
        var cloud = new FakeCloud(_ => Task.FromResult<string?>("Cloud."));
        var o = await AsrFlow.RecognizeAsync(() => throw new InvalidOperationException("lokal kaputt"), cloud, Pcm(2), Array.Empty<string>(), 8000);
        Assert.Equal("Cloud.", o.Text);
    }

    [Fact]
    public void Timeout_grows_with_audio_and_is_capped()
    {
        Assert.Equal(8000, AsrFlow.TimeoutMs(8000, 0));
        Assert.Equal(9500, AsrFlow.TimeoutMs(8000, 10));
        Assert.Equal(60000, AsrFlow.TimeoutMs(30000, 600));
    }
}
