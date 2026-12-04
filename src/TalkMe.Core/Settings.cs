using System.Text.Json;
using System.Text.Json.Serialization;

namespace TalkMe.Core;

/// <summary>
/// Einstellungen in %APPDATA%\TalkMe\settings.json. Absichtlich eine schlichte JSON-Datei,
/// damit der spaetere gemeinsame Tool-Hub sie lesen und schreiben kann. Vorbild: Flow (settings.ts), Gruppe A.
/// </summary>
public sealed class Settings
{
    public const string AllowedKiModel = "deepseek/deepseek-v4.1-flash-1017";
    // Benchmark 2026-10-06 (60 MLS-Saetze): 3,6 % WER, 182 MB geladen - genauer, schneller und kleiner als Parakeet v3.
    public const string DefaultModel = "sherpa-onnx-nemo-transducer-stt_de_fastconformer_hybrid_large_pc-int8";

    public HotkeyChoice Hotkey { get; set; } = HotkeyChoice.RechteStrg;
    /// <summary>Virtual-Key-Code der selbst gewaehlten Taste (gilt bei Hotkey = Eigene; im Einstellungsfenster per Antippen erfasst).</summary>
    public int CustomHotkeyVk { get; set; }
    /// <summary>Anzeigename der selbst gewaehlten Taste.</summary>
    public string CustomHotkeyName { get; set; } = "";
    /// <summary>Zweimal kurz antippen = freihaendig diktieren, erneut druecken = fertig, Esc = abbrechen.</summary>
    public bool DoubleTapHandsFree { get; set; } = true;
    /// <summary>Name des Mikrofons; leer = Windows-Standardgeraet.</summary>
    public string Microphone { get; set; } = "";
    /// <summary>Leise oder undeutliche Sprache automatisch anheben (Core/AutoGain.cs). Gemessen: hilft bei sehr leiser Sprache, schadet bei normaler nicht.</summary>
    public bool QuietSpeechBoost { get; set; } = true;
    /// <summary>Prompt-Modus: "Prompt: bau mir ..." wird zu einem gegliederten Auftrag fuer Coding-Agenten (Prompt/PromptMode.cs, offline, Port aus Flow).</summary>
    public bool PromptModeEnabled { get; set; } = true;
    public bool RemoveFillers { get; set; } = true;
    /// <summary>"neue Zeile" / "neuer Absatz".</summary>
    public bool VoiceCommands { get; set; } = true;
    /// <summary>Diktat bleibt nach dem Einfuegen in der Zwischenablage (sonst wird die alte wiederhergestellt).</summary>
    public bool KeepInClipboard { get; set; }
    public bool StartWithWindows { get; set; } = true;
    /// <summary>Kleine Anzeige "TalkMe bereit" bleibt unten sichtbar.</summary>
    public bool PillAlwaysVisible { get; set; } = true;
    public bool HistoryEnabled { get; set; } = true;
    public int HistoryRetentionDays { get; set; } = 90;
    /// <summary>Jede Aufnahme wird als WAV gesichert (Schutz vor Verlust); nach so vielen Tagen geloescht.</summary>
    public int RecordingRetentionDays { get; set; } = 7;
    /// <summary>Modellordner unter %APPDATA%\TalkMe\models.</summary>
    public string Model { get; set; } = DefaultModel;
    /// <summary>Modell nach so vielen Minuten ohne Diktat entladen. 0 = nie (Modell bleibt geladen).</summary>
    public int ModelUnloadMinutes { get; set; }
    public List<DictEntry> Dictionary { get; set; } = new();
    /// <summary>Persoenlicher Fachwortschatz: falsch gehoerte Woerter, die so klingen/aussehen, werden korrigiert (Rules/Vocabulary.cs).</summary>
    public List<string> Vocabulary { get; set; } = new() { "Wispr Flow", "E-Scooter", "Supabase", "Kältemittel", "Nennleistung", "Claude", "GitHub", "Vercel", "TalkMe", "DeepSeek", "OpenRouter", "Supabase", "AURORA" };
    /// <summary>Gesprochene Auslöser und ihre vollständige Einfügung.</summary>
    public List<TextSnippet> Snippets { get; set; } = new();
    /// <summary>Kurze zusätzliche Schreibvorgaben für die ausgewählte KI-Glättung.</summary>
    public List<StyleProfile> StyleProfiles { get; set; } = StyleProfile.Defaults();
    public string SelectedStyleProfileId { get; set; } = "standard";

    // --- Glaetten (gesprochenes Chaos -> sauberer Text): Aus | Regeln (offline, Standard) | Claude (online, optional) ---
    public PolishMode PolishMode { get; set; } = PolishMode.Regeln;
    public PolishStyle PolishStyle { get; set; } = PolishStyle.Behutsam;
    /// <summary>Claude-API-Schluessel, mit Windows-DPAPI fuer diesen Benutzer verschluesselt (nie im Klartext gespeichert).</summary>
    public string ClaudeApiKeyProtected { get; set; } = "";
    public string ClaudeModel { get; set; } = "claude-opus-5-5";
    /// <summary>Laenger als so viele Sekunden glaetten -> unbearbeiteten Text einfuegen.</summary>
    public int PolishTimeoutSeconds { get; set; } = 20;
    /// <summary>KI-Glaettung (PolishMode.Ki): Zeitlimit je Diktat in Millisekunden; danach gilt sofort die Regel-Glaettung.</summary>
    public int KiTimeoutMs { get; set; } = 6000; // Sail (billigster Anbieter) braucht ca. 1-2 s, Ausreisser mehr
    /// <summary>KI-Modell bei OpenRouter; Schluessel kommt aus der Umgebungsvariable TALKME_OPENROUTER_KEY.</summary>
    public string KiModel { get; set; } = "deepseek/deepseek-v4.1-flash-1017";
    /// <summary>Prompt-Modus ("ich möchte einen Prompt machen"): ein Claude-Modell (OpenRouter, gleicher Schluessel) formuliert den ausfuehrlichen Prompt; sonst/bei Fehler die Offline-Gliederung.</summary>
    public bool PromptWithClaude { get; set; } = true;
    public string PromptKiModel { get; set; } = "anthropic/claude-haiku-5.5";
    public int PromptKiTimeoutMs { get; set; } = 12000; // Haiku 5.5: ca. 5 s
    /// <summary>Stil-Gedaechtnis: aehnliche fruehere Diktate (history.json) als Vorbild fuer die KI und gelernte Fachwoerter fuer die Erkennung.</summary>
    public bool LearnStyle { get; set; } = true;
    public int StyleExamples { get; set; } = 3;
    // Kein Tageslimit mehr (2026-12-02, Nutzerentscheid): ki-nutzung.json zaehlt nur noch zur Info (Aufrufe, Zeichen, Audiosekunden), sperrt nie.

    // --- Erkennungsstufe: Lokal (sherpa-onnx, offline) oder Cloud (ganzes Audio online, danach KI-Glaettung wie bei Wispr Flow) ---
    /// <summary>Standard Groq Whisper large-v3-turbo. Ohne Schluessel (Umgebungsvariable) oder bei jedem Fehler gilt sofort die lokale Erkennung.</summary>
    public AsrProvider AsrProvider { get; set; } = AsrProvider.Groq;
    /// <summary>Cloud-Erkennung: Grundwert des Zeitlimits in ms (dazu 0,15 s je Audiosekunde); danach lokal.</summary>
    public int AsrTimeoutMs { get; set; } = 8000;

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping, // Umlaute lesbar speichern
    };

    public TextCleaner.Options CleanerOptions() => new()
    {
        RemoveFillers = RemoveFillers,
        VoiceCommands = VoiceCommands,
        Dictionary = Dictionary,
    };

    public StyleProfile? SelectedStyleProfile()
        => StyleProfiles.FirstOrDefault(p => string.Equals(p.Id, SelectedStyleProfileId, StringComparison.OrdinalIgnoreCase));

    public static Settings Load(string path)
    {
        Settings s;
        try
        {
            s = File.Exists(path)
                ? JsonSerializer.Deserialize<Settings>(File.ReadAllText(path), Json) ?? new Settings()
                : new Settings();
        }
        catch (JsonException)
        {
            File.Copy(path, path + ".kaputt", overwrite: true); // nichts stillschweigend wegwerfen
            s = new Settings();
        }
        s.Sanitize();
        if (!File.Exists(path)) s.Save(path);
        return s;
    }

    private void Sanitize()
    {
        if (ModelUnloadMinutes < 0) ModelUnloadMinutes = 0;
        HistoryRetentionDays = Math.Clamp(HistoryRetentionDays, 1, 3650);
        RecordingRetentionDays = Math.Clamp(RecordingRetentionDays, 1, 365);
        PolishTimeoutSeconds = Math.Clamp(PolishTimeoutSeconds, 3, 120);
        KiTimeoutMs = Math.Clamp(KiTimeoutMs, 500, 10000);
        AsrTimeoutMs = Math.Clamp(AsrTimeoutMs, 1000, 30000);
        PromptKiTimeoutMs = Math.Clamp(PromptKiTimeoutMs, 3000, 90000);
        StyleExamples = Math.Clamp(StyleExamples, 0, 6);
        if (string.IsNullOrWhiteSpace(PromptKiModel) || !PromptKiModel.StartsWith("anthropic/", StringComparison.Ordinal))
            PromptKiModel = "anthropic/claude-haiku-5.5";
        if (!Enum.IsDefined(AsrProvider)) AsrProvider = AsrProvider.Groq;
        if (!string.Equals(KiModel, AllowedKiModel, StringComparison.Ordinal))
            KiModel = AllowedKiModel;
        if (PolishMode == PolishMode.Claude) PolishMode = PolishMode.Regeln;
        if (!Enum.IsDefined(PolishMode)) PolishMode = PolishMode.Regeln;
        if (!Enum.IsDefined(PolishStyle)) PolishStyle = PolishStyle.Behutsam;
        if (string.IsNullOrWhiteSpace(ClaudeModel)) ClaudeModel = "claude-opus-5-5";
        ClaudeApiKeyProtected ??= "";
        if (string.IsNullOrWhiteSpace(Model)) Model = DefaultModel;
        if (!Enum.IsDefined(Hotkey)) Hotkey = HotkeyChoice.RechteStrg;
        CustomHotkeyName ??= "";
        if (Hotkey == HotkeyChoice.Eigene && CustomHotkeyVk is < 8 or > 254) Hotkey = HotkeyChoice.RechteStrg;
        Microphone ??= "";
        Dictionary = (Dictionary ?? new())
            .Where(d => d != null && !string.IsNullOrWhiteSpace(d.Heard))
            .GroupBy(d => d.Heard.Trim().ToLowerInvariant()).Select(g => g.First())
            .Take(2000).ToList();
        Snippets = (Snippets ?? new())
            .Where(s => s is not null && !string.IsNullOrWhiteSpace(s.Trigger) && !string.IsNullOrWhiteSpace(s.Expansion))
            .Select(s => new TextSnippet
            {
                Trigger = s.Trigger.Trim()[..Math.Min(s.Trigger.Trim().Length, 100)],
                Expansion = s.Expansion.Trim()[..Math.Min(s.Expansion.Trim().Length, 10000)],
            })
            .GroupBy(s => s.Trigger, StringComparer.OrdinalIgnoreCase).Select(g => g.First())
            .Take(200).ToList();
        StyleProfiles = (StyleProfiles ?? new())
            .Where(p => p is not null && !string.IsNullOrWhiteSpace(p.Id) && !string.IsNullOrWhiteSpace(p.Name))
            .Select(p => new StyleProfile
            {
                Id = p.Id.Trim()[..Math.Min(p.Id.Trim().Length, 80)],
                Name = p.Name.Trim()[..Math.Min(p.Name.Trim().Length, 80)],
                Instruction = (p.Instruction ?? "").Trim()[..Math.Min((p.Instruction ?? "").Trim().Length, 1000)],
            })
            .GroupBy(p => p.Id, StringComparer.OrdinalIgnoreCase).Select(g => g.First())
            .Take(30).ToList();
        if (StyleProfiles.Count == 0) StyleProfiles = StyleProfile.Defaults();
        SelectedStyleProfileId ??= "standard";
        if (!StyleProfiles.Any(p => string.Equals(p.Id, SelectedStyleProfileId, StringComparison.OrdinalIgnoreCase)))
            SelectedStyleProfileId = StyleProfiles[0].Id;
    }

    public void Save(string path)
    {
        Sanitize();
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(this, Json));
        File.Move(tmp, path, overwrite: true); // atomar: nie halb geschriebene Datei
    }
}
