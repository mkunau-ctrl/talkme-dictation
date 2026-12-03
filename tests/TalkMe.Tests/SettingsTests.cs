using TalkMe.Core;

namespace TalkMe.Tests;

public class SettingsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "talkme-test-" + Guid.NewGuid().ToString("N"));
    private string File_ => Path.Combine(_dir, "settings.json");

    public void Dispose() { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); }

    [Fact]
    public void Missing_file_gives_defaults_and_writes_them()
    {
        var s = Settings.Load(File_);
        Assert.Equal(0, s.ModelUnloadMinutes); // Standard: Modell bleibt geladen
        Assert.False(string.IsNullOrEmpty(s.Model));
        Assert.True(File.Exists(File_));
    }

    [Fact]
    public void Roundtrip_keeps_values()
    {
        var s = Settings.Load(File_);
        s.ModelUnloadMinutes = 7;
        s.Model = "anderes-modell";
        s.Save(File_);
        var again = Settings.Load(File_);
        Assert.Equal(7, again.ModelUnloadMinutes);
        Assert.Equal("anderes-modell", again.Model);
    }

    [Fact]
    public void Broken_file_falls_back_to_defaults_and_keeps_a_backup()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(File_, "{ kaputt");
        var s = Settings.Load(File_);
        Assert.Equal(0, s.ModelUnloadMinutes);
        Assert.True(File.Exists(File_ + ".kaputt"));
    }

    [Fact]
    public void Defaults_match_flow_group_a()
    {
        var s = Settings.Load(File_);
        Assert.Equal(HotkeyChoice.RechteStrg, s.Hotkey);
        Assert.True(s.DoubleTapHandsFree);
        Assert.True(s.RemoveFillers);
        Assert.True(s.VoiceCommands);
        Assert.False(s.KeepInClipboard);
        Assert.True(s.StartWithWindows);
        Assert.True(s.HistoryEnabled);
        Assert.Equal(90, s.HistoryRetentionDays);
    }

    [Fact]
    public void Hotkey_is_saved_as_readable_text_and_dictionary_roundtrips()
    {
        var s = Settings.Load(File_);
        s.Hotkey = HotkeyChoice.F8;
        s.Dictionary.Add(new DictEntry { Heard = "klot", Write = "Claude" });
        s.Dictionary.Add(new DictEntry { Heard = "KLOT", Write = "doppelt" }); // Duplikat fliegt raus
        s.Save(File_);
        Assert.Contains("\"F8\"", File.ReadAllText(File_));
        var again = Settings.Load(File_);
        Assert.Equal(HotkeyChoice.F8, again.Hotkey);
        Assert.Single(again.Dictionary);
        Assert.Equal("Claude", again.Dictionary[0].Write);
    }

    [Fact]
    public void Unknown_hotkey_text_falls_back_to_defaults()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(File_, "{\"Hotkey\": \"Quatsch\"}");
        Assert.Equal(HotkeyChoice.RechteStrg, Settings.Load(File_).Hotkey);
    }

    [Fact]
    public void Polish_defaults_are_rules_and_gentle()
    {
        var s = Settings.Load(File_);
        Assert.Equal(PolishMode.Regeln, s.PolishMode);
        Assert.Equal(PolishStyle.Behutsam, s.PolishStyle);
        Assert.Equal("", s.ClaudeApiKeyProtected);
        Assert.Equal("claude-opus-5-5", s.ClaudeModel);
    }

    [Fact]
    public void Old_settings_without_ki_fields_get_ki_defaults()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(File_, "{\"PolishMode\": \"Regeln\", \"ModelUnloadMinutes\": 3}");
        var s = Settings.Load(File_);
        Assert.Equal(PolishMode.Regeln, s.PolishMode);
        Assert.Equal(3, s.ModelUnloadMinutes);
        Assert.Equal("deepseek/deepseek-v4.1-flash-1017", s.KiModel);
        Assert.Equal(6000, s.KiTimeoutMs);
        Assert.Equal(AsrProvider.Groq, s.AsrProvider);
        Assert.Equal(8000, s.AsrTimeoutMs);
    }

    [Fact]
    public void Ki_mode_roundtrips_and_limits_are_clamped()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(File_, "{\"PolishMode\": \"Ki\", \"KiTimeoutMs\": 20, \"KiMaxAufrufeProTag\": 5, \"AsrProvider\": \"Groq\", \"AsrTimeoutMs\": 5, \"KiModel\": \"  \"}");
        var s = Settings.Load(File_);
        Assert.Equal(PolishMode.Ki, s.PolishMode);
        Assert.Equal(500, s.KiTimeoutMs);
        Assert.Equal(AsrProvider.Groq, s.AsrProvider);
        Assert.Equal(1000, s.AsrTimeoutMs);
        Assert.Equal("deepseek/deepseek-v4.1-flash-1017", s.KiModel);
        s.Save(File_);
        Assert.Equal(PolishMode.Ki, Settings.Load(File_).PolishMode);
    }

    [Theory]
    [InlineData("deepseek/deepseek-v4-flash")]
    [InlineData("provider/teures-modell")]
    public void Legacy_or_unknown_ki_model_is_pinned_to_the_approved_model(string model)
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(File_, System.Text.Json.JsonSerializer.Serialize(new { KiModel = model }));

        Assert.Equal("deepseek/deepseek-v4.1-flash-1017", Settings.Load(File_).KiModel);
    }

    [Fact]
    public void Legacy_claude_polish_mode_migrates_to_local_rules()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(File_, "{\"PolishMode\": \"Claude\"}");

        Assert.Equal(PolishMode.Regeln, Settings.Load(File_).PolishMode);
    }

    [Fact]
    public void Snippets_and_style_profiles_roundtrip_and_invalid_entries_are_ignored()
    {
        var s = Settings.Load(File_);
        s.Snippets = new()
        {
            new TextSnippet { Trigger = "  Kalendertermin  ", Expansion = "Termintext" },
            new TextSnippet { Trigger = "kalendertermin", Expansion = "Duplikat" },
            new TextSnippet { Trigger = "leer", Expansion = " " },
        };
        s.StyleProfiles = new()
        {
            new StyleProfile { Id = "email", Name = "E-Mail", Instruction = "Schreibe freundlich." },
            new StyleProfile { Id = "", Name = "ungÃ¼ltig", Instruction = "" },
        };
        s.SelectedStyleProfileId = "email";
        s.Save(File_);

        var loaded = Settings.Load(File_);
        var snippet = Assert.Single(loaded.Snippets);
        Assert.Equal("Kalendertermin", snippet.Trigger);
        Assert.Equal("Termintext", snippet.Expansion);
        var profile = Assert.Single(loaded.StyleProfiles);
        Assert.Equal("email", profile.Id);
        Assert.Equal("E-Mail", profile.Name);
        Assert.Equal("Schreibe freundlich.", profile.Instruction);
        Assert.Equal("email", loaded.SelectedStyleProfileId);
    }

    [Fact]
    public void Retention_days_are_clamped()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(File_, "{\"HistoryRetentionDays\": 0}");
        Assert.Equal(1, Settings.Load(File_).HistoryRetentionDays);
    }

    [Fact]
    public void Negative_minutes_are_clamped_to_zero()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(File_, "{\"ModelUnloadMinutes\": -5}");
        Assert.Equal(0, Settings.Load(File_).ModelUnloadMinutes);
    }
}
