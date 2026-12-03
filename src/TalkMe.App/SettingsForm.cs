using TalkMe.Core;

namespace TalkMe.App;

/// <summary>Einstellungsfenster (Gruppe A aus dem Flow-Vergleich). Speichern schreibt settings.json und meldet Saved.</summary>
internal sealed class SettingsForm : Form
{
    public event Action<Settings>? Saved;

    private static readonly (HotkeyChoice Key, string Label)[] Hotkeys =
    {
        (HotkeyChoice.RechteStrg, "Rechte Strg"), (HotkeyChoice.StrgWin, "Strg + Win"), (HotkeyChoice.RechteAlt, "Rechte Alt (AltGr)"),
        (HotkeyChoice.F6, "F6"), (HotkeyChoice.F7, "F7"), (HotkeyChoice.F8, "F8"), (HotkeyChoice.F9, "F9"),
        (HotkeyChoice.F10, "F10"), (HotkeyChoice.F11, "F11"), (HotkeyChoice.F12, "F12"),
    };

    // An eigenen Diktaten (Aufnahmen vom 14.-21.10.2026) klar genauer: Parakeet v3; auf dem Testkorpus MLS war es umgekehrt. Siehe Log.
    private static readonly (string Id, string Label)[] Models =
    {
        ("sherpa-onnx-nemo-parakeet-tdt-0.6b-v3-int8", "Genau (Parakeet v3, ca. 700 MB Arbeitsspeicher)"),
        (Settings.DefaultModel, "Leicht (FastConformer, ca. 200 MB Arbeitsspeicher)"),
    };

    private readonly ComboBox _model = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 420 };
    private readonly Settings _s;
    private readonly ComboBox _hotkey = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 220 };
    private readonly CheckBox _doubleTap = Box("Doppelt tippen = freihändig diktieren (erneut drücken = fertig, Esc = abbrechen)");
    private readonly ComboBox _mic = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 320 };
    private readonly CheckBox _quiet = Box("Leise und undeutliche Sprache automatisch lauter aufnehmen");
    private readonly TextBox _vocab = new() { Multiline = true, Height = 100, Width = 520, ScrollBars = ScrollBars.Vertical, AcceptsReturn = true };
    private readonly CheckBox _fillers = Box("Füllwörter entfernen (ähm, äh, hm)");
    private readonly CheckBox _commands = Box("Sprachbefehle: „neue Zeile“, „neuer Absatz“");
    private readonly CheckBox _promptMode = Box("Prompt-Modus: „Prompt: …“ am Anfang macht aus dem Diktat einen gegliederten Auftrag");
    private static readonly (PolishMode Mode, string Label)[] PolishModes =
    {
        (PolishMode.Aus, "Aus (nur bereinigen)"),
        (PolishMode.Regeln, "Regeln (offline, Standard)"),
        (PolishMode.Ki, "KI (DeepSeek, online)"),
    };

    private static readonly (AsrProvider Provider, string Label)[] AsrStufen =
    {
        (AsrProvider.Lokal, "Lokal (offline, nichts verlässt den PC)"),
        (AsrProvider.ElevenLabs, "ElevenLabs Scribe v2 (online, genauste Stufe)"),
        (AsrProvider.OpenAI, "OpenAI gpt-transcribe (online)"),
        (AsrProvider.Groq, "Groq Whisper large-v3-turbo (online, billigste Stufe) – Standard"),
    };

    private readonly ComboBox _asr = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 420 };
    private readonly Label _asrHint = new()
    {
        AutoSize = true, MaximumSize = new Size(850, 0), ForeColor = SystemColors.GrayText, Margin = new Padding(3, 0, 3, 6),
    };
    private readonly ComboBox _polishMode = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 300 };
    private readonly TextBox _kiModel = new() { Width = 300 };
    private readonly NumericUpDown _kiTimeout = new() { Minimum = 500, Maximum = 10000, Increment = 100, Width = 80 };
    private readonly Label _kiHint = new()
    {
        AutoSize = true, ForeColor = SystemColors.GrayText, Margin = new Padding(3, 0, 3, 6),
        Text = "Umgebungsvariable TALKME_OPENROUTER_KEY fehlt – es gilt die Regel-Glättung.",
    };
    private readonly CheckBox _clipboard = Box("Diktat bleibt nach dem Einfügen in der Zwischenablage");
    private readonly CheckBox _autostart = Box("Mit Windows starten");
    private readonly CheckBox _pill = Box("Kleine Statusanzeige immer sichtbar");
    private readonly CheckBox _history = Box("Verlauf speichern (nur auf diesem PC)");
    private readonly NumericUpDown _days = new() { Minimum = 1, Maximum = 3650, Width = 70 };
    private readonly NumericUpDown _unload = new() { Minimum = 0, Maximum = 1440, Width = 70 };
    private readonly NumericUpDown _recDays = new() { Minimum = 1, Maximum = 365, Width = 70 };
    private readonly DataGridView _dict = new()
    {
        Height = 170, Width = 520, AllowUserToAddRows = true, AllowUserToDeleteRows = true, RowHeadersWidth = 24,
        BackgroundColor = SystemColors.Window, BorderStyle = BorderStyle.FixedSingle,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
    };
    private readonly DataGridView _snippets = CreateGrid();
    private readonly DataGridView _profiles = CreateGrid();
    private readonly ComboBox _selectedProfile = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 300 };
    private readonly Label _liveStatus = new() { AutoSize = true, Font = new Font("Segoe UI Semibold", 12f), Text = "Bereit" };
    private readonly Label _statusDetail = new() { AutoSize = true, ForeColor = SystemColors.GrayText, Text = "Halte deine TalkMe-Taste und sprich in jedes Textfeld." };
    private readonly Button _openHistory = new() { Text = "Diktatverlauf öffnen", AutoSize = true };

    public event Action? HistoryRequested;

    public void SetRuntimeStatus(string status, string detail)
    {
        if (IsDisposed) return;
        _liveStatus.Text = status;
        _statusDetail.Text = detail;
        _liveStatus.ForeColor = status.Contains("Aufnahme", StringComparison.OrdinalIgnoreCase) ? Color.Firebrick : TalkMeColors.Accent;
    }

    private static DataGridView CreateGrid() => new()
    {
        AllowUserToAddRows = true, AllowUserToDeleteRows = true, RowHeadersWidth = 24,
        BackgroundColor = SystemColors.Window, BorderStyle = BorderStyle.FixedSingle,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, Dock = DockStyle.Fill,
    };

    public SettingsForm(Settings current)
    {
        _s = current;
        Text = "TalkMe";
        Font = new Font("Segoe UI", 9.5f);
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(850, 620);
        Size = new Size(1020, 740);
        BackColor = TalkMeColors.Canvas;
        Padding = new Padding(14);

        var shell = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
        shell.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        shell.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var tabs = new TabControl { Dock = DockStyle.Fill, Padding = new Point(18, 6) };
        shell.Controls.Add(tabs, 0, 0);
        Controls.Add(shell);

        var start = Page(tabs, "Start");
        start.Controls.Add(Header("TalkMe"));
        start.Controls.Add(_liveStatus);
        start.Controls.Add(_statusDetail);
        start.Controls.Add(new Label
        {
            Text = "Halte deine TalkMe-Taste und sprich in jedes Textfeld. Die Spracherkennung läuft lokal oder – mit Schlüssel und gewählter Erkennungsstufe – über einen Cloud-Anbieter (dann geht das ganze Audio online); bei Fehlern gilt sofort die lokale Erkennung. Die optionale KI-Glättung erhält nur erkannten Text; ohne Schlüssel greifen die lokalen Regeln.",
            AutoSize = true, MaximumSize = new Size(850, 0), Margin = new Padding(3, 12, 3, 16),
        });
        _openHistory.Click += (_, _) => HistoryRequested?.Invoke();
        start.Controls.Add(_openHistory);

        var dictation = Page(tabs, "Diktat");
        dictation.Controls.Add(Header("Sprechen"));
        var pickKey = new Button { Text = "Taste antippen ...", AutoSize = true };
        pickKey.Click += (_, _) => PickKey();
        dictation.Controls.Add(Row("Taste halten:", _hotkey, pickKey));
        dictation.Controls.Add(_doubleTap);
        dictation.Controls.Add(Row("Mikrofon:", _mic));
        dictation.Controls.Add(_quiet);
        dictation.Controls.Add(Header("Erkennungsstufe"));
        dictation.Controls.Add(Row("Erkennung:", _asr));
        dictation.Controls.Add(_asrHint);
        dictation.Controls.Add(Header("Offline-Spracherkennung (Rückfall und lokale Stufe)"));
        dictation.Controls.Add(Row("Modell:", _model));
        dictation.Controls.Add(new Label { Text = "Ein Modellwechsel wirkt nach TalkMe-Neustart. Fehlende Modelle lädt TalkMe beim Start.", AutoSize = true });

        var textPage = Page(tabs, "Text & Wörterbuch");
        textPage.Controls.Add(Header("Textbereinigung"));
        textPage.Controls.Add(_fillers);
        textPage.Controls.Add(_commands);
        textPage.Controls.Add(_promptMode);
        textPage.Controls.Add(_clipboard);
        textPage.Controls.Add(new Label { Text = "Wörterbuch: erkannte Form → gewünschte Schreibweise", AutoSize = true, Margin = new Padding(3, 10, 3, 2) });
        _dict.Height = 210;
        textPage.Controls.Add(_dict);
        textPage.Controls.Add(new Label { Text = "Fachwörter (ein Begriff pro Zeile)", AutoSize = true, Margin = new Padding(3, 10, 3, 2) });
        _vocab.Width = 820;
        textPage.Controls.Add(_vocab);

        var snippetPage = Page(tabs, "Textbausteine");
        snippetPage.Controls.Add(Header("Textbausteine"));
        snippetPage.Controls.Add(new Label { Text = "Sprich einen Auslöser, um ihn durch den vollständigen Text zu ersetzen. Der längste passende Auslöser gewinnt.", AutoSize = true });
        _snippets.Columns.Add("trigger", "Gesprochener Auslöser");
        _snippets.Columns.Add("expansion", "Einzufügender Text");
        _snippets.Height = 480;
        snippetPage.Controls.Add(_snippets);

        var stylePage = Page(tabs, "Stile & KI");
        stylePage.Controls.Add(Header("Glättung nach der Erkennung"));
        stylePage.Controls.Add(Row("Modus:", _polishMode));
        _kiModel.ReadOnly = true;
        _kiModel.Text = Settings.AllowedKiModel;
        stylePage.Controls.Add(Row("Festes Modell:", _kiModel));
        stylePage.Controls.Add(Row("Zeitlimit (ms; danach lokale Regeln):", _kiTimeout));
        stylePage.Controls.Add(_kiHint);
        stylePage.Controls.Add(Header("Stilprofile"));
        stylePage.Controls.Add(Row("Für KI-Glättung verwenden:", _selectedProfile));
        stylePage.Controls.Add(new Label { Text = "Profile enthalten kurze Schreibvorgaben für die optionale KI-Glättung.", AutoSize = true });
        _profiles.Columns.Add("name", "Profilname");
        _profiles.Columns.Add("instruction", "Schreibvorgabe");
        _profiles.Height = 300;
        stylePage.Controls.Add(_profiles);

        var program = Page(tabs, "Programm");
        program.Controls.Add(Header("TalkMe-Verhalten"));
        program.Controls.Add(_autostart);
        program.Controls.Add(_pill);
        program.Controls.Add(Row("", _history, new Label { Text = "Verlaufstage:", AutoSize = true, Margin = new Padding(12, 6, 3, 0) }, _days));
        program.Controls.Add(Row("Aufnahmen als Sicherung (Tage):", _recDays));
        program.Controls.Add(Row("Sprachmodell nach Leerlauf entladen (Minuten, 0 = nie):", _unload));

        var save = new Button { Text = "Speichern", AutoSize = true, DialogResult = DialogResult.OK };
        var cancel = new Button { Text = "Abbrechen", AutoSize = true, DialogResult = DialogResult.Cancel };
        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(0, 8, 0, 0) };
        actions.Controls.Add(cancel);
        actions.Controls.Add(save);
        shell.Controls.Add(actions, 0, 1);
        AcceptButton = save;
        CancelButton = cancel;
        save.Click += (_, _) => Save();

        Fill();
    }

    private static FlowLayoutPanel Page(TabControl tabs, string title)
    {
        var page = new TabPage(title) { Padding = new Padding(18), AutoScroll = true };
        var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true };
        page.Controls.Add(flow);
        tabs.TabPages.Add(page);
        return flow;
    }
    /// <summary>Fuer den Render-Test: aktuell gewaehlter Hotkey-Text.</summary>
    public string HotkeyText => _hotkey.Text;
    public bool WorkspaceControlsReady => _snippets.Columns.Count == 2 && _profiles.Columns.Count == 2 && _selectedProfile.Items.Count > 0;

    private void Fill()
    {
        foreach (var h in Hotkeys) _hotkey.Items.Add(h.Label);
        _customVk = _s.CustomHotkeyVk;
        _customName = _s.CustomHotkeyName;
        _hotkey.Items.Add(CustomLabel());
        _hotkey.SelectedIndex = _s.Hotkey == HotkeyChoice.Eigene ? Hotkeys.Length : Math.Max(0, Array.FindIndex(Hotkeys, h => h.Key == _s.Hotkey));
        _doubleTap.Checked = _s.DoubleTapHandsFree;

        _mic.Items.Add("Windows-Standard");
        foreach (var n in Recorder.DeviceNames()) _mic.Items.Add(n);
        int mi = _mic.Items.IndexOf(_s.Microphone);
        _mic.SelectedIndex = string.IsNullOrEmpty(_s.Microphone) || mi < 0 ? 0 : mi;

        foreach (var m in Models) _model.Items.Add(m.Label);
        int mdl = Array.FindIndex(Models, m => m.Id == _s.Model);
        if (mdl < 0) { _model.Items.Add(_s.Model); mdl = Models.Length; } // unbekanntes Modell bleibt erhalten
        _model.SelectedIndex = mdl;
        _quiet.Checked = _s.QuietSpeechBoost;
        _vocab.Text = string.Join(Environment.NewLine, _s.Vocabulary);
        _fillers.Checked = _s.RemoveFillers;
        _commands.Checked = _s.VoiceCommands;
        _promptMode.Checked = _s.PromptModeEnabled;

        foreach (var m in AsrStufen) _asr.Items.Add(m.Label);
        _asr.SelectedIndex = Math.Max(0, Array.FindIndex(AsrStufen, m => m.Provider == _s.AsrProvider));
        _asr.SelectedIndexChanged += (_, _) => UpdateAsrHint();
        UpdateAsrHint();

        foreach (var m in PolishModes) _polishMode.Items.Add(m.Label);
        _polishMode.SelectedIndex = Math.Max(0, Array.FindIndex(PolishModes, m => m.Mode == _s.PolishMode));
        _polishMode.SelectedIndexChanged += (_, _) => UpdateKiAvailability();
        _kiModel.Text = Settings.AllowedKiModel;
        _kiTimeout.Value = Math.Clamp(_s.KiTimeoutMs, (int)_kiTimeout.Minimum, (int)_kiTimeout.Maximum);
        _kiHint.Visible = !Ki.SchluesselVorhanden;
        UpdateKiAvailability();

        _clipboard.Checked = _s.KeepInClipboard;
        _autostart.Checked = _s.StartWithWindows;
        _pill.Checked = _s.PillAlwaysVisible;
        _history.Checked = _s.HistoryEnabled;
        _days.Value = _s.HistoryRetentionDays;
        _unload.Value = Math.Min(_unload.Maximum, _s.ModelUnloadMinutes);
        _recDays.Value = _s.RecordingRetentionDays;

        _dict.Columns.Add("heard", "Erkannt (z. B. klot)");
        _dict.Columns.Add("write", "Schreiben (z. B. Claude)");
        foreach (var d in _s.Dictionary) _dict.Rows.Add(d.Heard, d.Write);

        _snippets.Rows.Clear();
        foreach (var snippet in _s.Snippets) _snippets.Rows.Add(snippet.Trigger, snippet.Expansion);

        _profiles.Rows.Clear();
        _selectedProfile.Items.Clear();
        foreach (var profile in _s.StyleProfiles)
        {
            int row = _profiles.Rows.Add(profile.Name, profile.Instruction);
            _profiles.Rows[row].Tag = profile.Id;
            _selectedProfile.Items.Add(profile);
        }
        _selectedProfile.DisplayMember = nameof(StyleProfile.Name);
        _selectedProfile.SelectedIndex = Math.Max(0, _s.StyleProfiles.FindIndex(p => p.Id == _s.SelectedStyleProfileId));
    }

    private void Save()
    {
        bool custom = _hotkey.SelectedIndex >= Hotkeys.Length;
        _s.Hotkey = custom && _customVk > 0 ? HotkeyChoice.Eigene : Hotkeys[Math.Min(_hotkey.SelectedIndex, Hotkeys.Length - 1)].Key;
        _s.CustomHotkeyVk = _customVk;
        _s.CustomHotkeyName = _customName;
        _s.DoubleTapHandsFree = _doubleTap.Checked;
        _s.Microphone = _mic.SelectedIndex <= 0 ? "" : (string)_mic.SelectedItem!;
        if (_model.SelectedIndex >= 0 && _model.SelectedIndex < Models.Length) _s.Model = Models[_model.SelectedIndex].Id;
        if (_asr.SelectedIndex >= 0) _s.AsrProvider = AsrStufen[_asr.SelectedIndex].Provider;
        _s.QuietSpeechBoost = _quiet.Checked;
        _s.Vocabulary = _vocab.Lines.Select(l => l.Trim()).Where(l => l.Length > 0).Distinct().ToList();
        _s.RemoveFillers = _fillers.Checked;
        _s.VoiceCommands = _commands.Checked;
        _s.PromptModeEnabled = _promptMode.Checked;
        if (_polishMode.SelectedIndex >= 0) _s.PolishMode = PolishModes[_polishMode.SelectedIndex].Mode;
        _s.KiModel = Settings.AllowedKiModel;
        _s.KiTimeoutMs = (int)_kiTimeout.Value;
        _s.KeepInClipboard = _clipboard.Checked;
        _s.StartWithWindows = _autostart.Checked;
        _s.PillAlwaysVisible = _pill.Checked;
        _s.HistoryEnabled = _history.Checked;
        _s.HistoryRetentionDays = (int)_days.Value;
        _s.ModelUnloadMinutes = (int)_unload.Value;
        _s.RecordingRetentionDays = (int)_recDays.Value;
        _s.Dictionary = _dict.Rows.Cast<DataGridViewRow>()
            .Where(r => !r.IsNewRow)
            .Select(r => new DictEntry { Heard = r.Cells[0].Value?.ToString()?.Trim() ?? "", Write = r.Cells[1].Value?.ToString() ?? "" })
            .Where(d => d.Heard.Length > 0)
            .ToList();
        _s.Snippets = _snippets.Rows.Cast<DataGridViewRow>()
            .Where(r => !r.IsNewRow)
            .Select(r => new TextSnippet { Trigger = r.Cells[0].Value?.ToString()?.Trim() ?? "", Expansion = r.Cells[1].Value?.ToString() ?? "" })
            .Where(x => x.Trigger.Length > 0 && x.Expansion.Length > 0)
            .GroupBy(x => x.Trigger, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).Take(200).ToList();
        var usedIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        _s.StyleProfiles = _profiles.Rows.Cast<DataGridViewRow>()
            .Where(r => !r.IsNewRow)
            .Select(r =>
            {
                string name = r.Cells[0].Value?.ToString()?.Trim() ?? "";
                string instruction = r.Cells[1].Value?.ToString()?.Trim() ?? "";
                string id = r.Tag?.ToString() ?? Slug(name);
                if (!usedIds.Add(id)) id = Slug(name + "-" + usedIds.Count);
                return new StyleProfile { Id = id, Name = name, Instruction = instruction };
            })
            .Where(p => p.Name.Length > 0).Take(50).ToList();
        if (_s.StyleProfiles.Count == 0) _s.StyleProfiles = StyleProfile.Defaults();
        string selectedName = (_selectedProfile.SelectedItem as StyleProfile)?.Name ?? "Standard";
        _s.SelectedStyleProfileId = _s.StyleProfiles.FirstOrDefault(p => p.Name == selectedName)?.Id ?? _s.StyleProfiles[0].Id;
        Saved?.Invoke(_s);
    }

    private static string Slug(string value)
    {
        string slug = string.Concat(value.ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : '-'));
        slug = string.Join('-', slug.Split('-', StringSplitOptions.RemoveEmptyEntries));
        return string.IsNullOrEmpty(slug) ? "stil" : slug[..Math.Min(80, slug.Length)];
    }

    private int _customVk;
    private string _customName = "";

    private void UpdateAsrHint()
    {
        var p = _asr.SelectedIndex >= 0 ? AsrStufen[_asr.SelectedIndex].Provider : AsrProvider.Lokal;
        if (p == AsrProvider.Lokal)
        {
            _asrHint.Text = "Die Erkennung läuft offline auf diesem PC (sherpa-onnx).";
            return;
        }
        string var = AsrKeys.VariableFor(p);
        string kosten = $"ca. {CloudPreise.Cent(p, 600, true):F1} Cent je 10 Minuten Sprache, kein Tageslimit";
        _asrHint.Text = CloudRecording.KeyMissing(p)
            ? $"Umgebungsvariable {var} (oder {AsrKeys.Generic}) fehlt – es gilt die lokale Erkennung."
            : $"Das ganze Audio geht beim Loslassen an den Anbieter ({kosten}). Bei Netzfehler oder Zeitlimit gilt sofort die lokale Erkennung.";
    }

    private void UpdateKiAvailability()
    {
        bool ki = _polishMode.SelectedIndex >= 0 && PolishModes[_polishMode.SelectedIndex].Mode == PolishMode.Ki;
        _kiModel.Enabled = ki;
        _kiTimeout.Enabled = ki;
    }

    private string CustomLabel() => _customVk > 0 ? "Eigene Taste: " + _customName : "Eigene Taste (noch nicht gewählt)";

    private void PickKey()
    {
        using var dlg = new KeyCaptureForm();
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        _customVk = dlg.Vk;
        _customName = dlg.KeyName;
        int last = Hotkeys.Length;
        _hotkey.Items[last] = CustomLabel();
        _hotkey.SelectedIndex = last;
    }

    private static CheckBox Box(string text) => new() { Text = text, AutoSize = true, Margin = new Padding(3, 4, 3, 2) };

    private static Label Header(string text) => new()
    {
        Text = text, AutoSize = true, Font = new Font("Segoe UI Semibold", 11f), Margin = new Padding(0, 10, 0, 4),
    };

    private static FlowLayoutPanel Row(string label, params Control[] controls)
    {
        var p = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 2, 0, 2) };
        if (label.Length > 0) p.Controls.Add(new Label { Text = label, AutoSize = true, Margin = new Padding(3, 6, 6, 0) });
        p.Controls.AddRange(controls);
        return p;
    }
}
