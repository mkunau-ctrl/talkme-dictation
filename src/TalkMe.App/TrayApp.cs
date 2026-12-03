using System.Diagnostics;
using TalkMe.Asr;
using TalkMe.Core;

namespace TalkMe.App;

/// <summary>Tray-Anwendung: haelt Hook, Recorder, Erkennung, Einstellungen und Verlauf zusammen.</summary>
internal sealed class TrayApp : ApplicationContext
{
    private Settings _settings = Settings.Load(Paths.SettingsFile);
    private readonly History _history = new(Paths.HistoryFile);
    private readonly NotifyIcon _tray;
    private readonly KeyboardHook _hook;
    private readonly Recorder _recorder = new();
    private readonly SynchronizationContext _ui = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
    private readonly StatusPill _pill = new();
    private ModelHost? _host;
    private LiveSession? _session;
    private AudioArchive? _archive;
    private CloudRecording? _cloudRec; // nur bei gewaehlter Cloud-Stufe MIT Schluessel
    private FileSystemWatcher? _settingsWatcher;
    private SettingsForm? _settingsForm;
    private HistoryForm? _historyForm;
    private readonly HoldToTalk _machine; // wird nie ausgetauscht, nur per Configure umgestellt
    private IntPtr _target;
    private bool _recording;
    private readonly Stopwatch _recordingTime = new();
    /// <summary>Ab dieser Laenge wird ein abgebrochenes Diktat trotzdem erkannt und im Verlauf gesichert.</summary>
    private static readonly TimeSpan RescueAfter = TimeSpan.FromSeconds(5);
    private static readonly bool NoInsert = Environment.GetEnvironmentVariable("TALKME_NO_INSERT") == "1";
    private readonly Icon _idle = MakeIcon(Color.FromArgb(70, 130, 220));
    private readonly Icon _rec = MakeIcon(Color.FromArgb(220, 60, 60));

    private readonly System.Windows.Forms.Timer? _quitTimer;

    public TrayApp(EventWaitHandle? quit = null)
    {
        if (quit != null)
        {
            // "--quit" von aussen: alle 0,5 s im UI-Thread nachsehen, dann sauber beenden
            _quitTimer = new System.Windows.Forms.Timer { Interval = 500 };
            _quitTimer.Tick += (_, _) => { if (quit.WaitOne(0)) { _quitTimer.Stop(); ExitThread(); } };
            _quitTimer.Start();
        }
        Task.Run(() => { try { TalkMe.Core.Rules.PolishPipeline.WarmUp(); } catch { } }); // erster Diktat-Aufruf soll nicht 1,5 s kosten
        _pill.Clicked += OpenSettings; // Klick auf den Button am linken Rand
        _pill.Notice += text => { try { _tray?.ShowBalloonTip(2500, "TalkMe", text, ToolTipIcon.None); } catch { } }; // Texte stehen nicht im Button
        _tray = new NotifyIcon
        {
            Icon = _idle,
            Text = "TalkMe",
            Visible = true,
            ContextMenuStrip = BuildMenu(),
        };
        _tray.DoubleClick += (_, _) => OpenSettings();

        _machine = CreateMachine();
        _hook = new KeyboardHook(_machine);
        ApplyToRuntime();
        _history.Prune(_settings.HistoryRetentionDays, DateTime.Now);
        AudioArchive.Prune(_settings.RecordingRetentionDays);
        WatchSettings();

        if (ModelDownloader.IsComplete(_settings.Model)) StartModel();
        else _ = DownloadThenStart();
    }

    // ---------- Modell ----------

    private async Task DownloadThenStart()
    {
        _tray.Text = "TalkMe – lädt Sprachmodell …";
        try
        {
            await ModelDownloader.EnsureAsync(_settings.Model,
                (what, pct) => _ui.Post(_ => _pill.ShowState($"{what} … {pct} %"), null));
            _ui.Post(_ => { StartModel(); _pill.Flash("TalkMe ist bereit – rechte Strg halten und sprechen"); }, null);
        }
        catch (Exception ex)
        {
            Paths.Log("Download-Fehler: " + ex.Message);
            _ui.Post(_ =>
            {
                _pill.Idle();
                _tray.Text = "TalkMe – Sprachmodell fehlt";
                MessageBox.Show("Das Sprachmodell konnte nicht geladen werden:\n" + ex.Message +
                                "\n\nBitte Internetverbindung prüfen und TalkMe neu starten.", "TalkMe");
            }, null);
        }
    }

    /// <summary>
    /// Nur fuer Tests (TALKME_SIMULATE=doppeltippen:&lt;sekunden&gt;): spielt Tastenfolgen direkt in den Automaten,
    /// ohne echte Windows-Tasten - stoert den Nutzer nicht. Zusammen mit TALKME_NO_INSERT=1 wird nichts eingefuegt.
    /// </summary>
    private async Task SimulateAsync(string script)
    {
        const int RCtrl = 0xA3;
        var clock = Stopwatch.StartNew();
        long T() => clock.ElapsedMilliseconds + 1_000_000; // weit weg von echten Hook-Zeiten
        await Task.Delay(3000);
        var parts = script.Split(':');
        int seconds = parts.Length > 1 ? int.Parse(parts[1]) : 10;
        Paths.Log($"SIMULATION {script}");
        if (parts[0] == "doppeltippen")
        {
            _machine.KeyDown(RCtrl, T()); await Task.Delay(100); _machine.KeyUp(RCtrl, T());
            await Task.Delay(150);
            _machine.KeyDown(RCtrl, T()); await Task.Delay(80); _machine.KeyUp(RCtrl, T());
            await Task.Delay(seconds * 1000);
            _machine.KeyDown(RCtrl, T()); await Task.Delay(60); _machine.KeyUp(RCtrl, T());
        }
        else if (parts[0] == "halten")
        {
            _machine.KeyDown(RCtrl, T()); await Task.Delay(seconds * 1000); _machine.KeyUp(RCtrl, T());
        }
        else if (parts[0] == "abbruch") // halten, dann andere Taste (Shortcut) -> Sicherheitsnetz
        {
            _machine.KeyDown(RCtrl, T()); await Task.Delay(seconds * 1000); _machine.KeyDown(0x43, T());
            _machine.KeyUp(0x43, T()); _machine.KeyUp(RCtrl, T());
        }
        await Task.Delay(8000);
        Paths.Log("SIMULATION ENDE");
    }

    /// <summary>Verbindungen zu Erkennung und KI schon waehrend des Sprechens aufbauen.</summary>
    private void WarmConnections()
    {
        try
        {
            if (_settings.AsrProvider == AsrProvider.Groq) TalkMe.Polish.GroqAsr.Warm("https://api.groq.com/openai/v1/models");
            if (_settings.PolishMode == PolishMode.Ki) TalkMe.Polish.DeepSeekPolisher.Warm();
        }
        catch { }
    }

    /// <summary>Cloud-Erkennung gewaehlt UND Schluessel vorhanden: lokales Modell nur als spaeter Rueckfall.</summary>
    private bool CloudMode() => CloudRecording.Create(_settings) != null;

    private void StartModel()
    {
        string modelDir = Paths.ModelDir(_settings.Model);
        int threads = Math.Clamp(Environment.ProcessorCount / 2, 2, 8);
        string model = _settings.Model;
        _host = new ModelHost(() =>
        {
            var sw = Stopwatch.StartNew();
            var t = new Transcriber(modelDir, threads);
            Paths.Log($"Modell {model} geladen in {sw.ElapsedMilliseconds} ms");
            return t;
        }, TimeSpan.FromMinutes(_settings.ModelUnloadMinutes));
        // RAM sparen: mit Cloud-Erkennung wird das lokale Modell (ca. 1 GB) erst bei einem Rueckfall geladen.
        if (!CloudMode()) _host.Preload();
        _tray.Text = "TalkMe – bereit (" + HotkeyLabel() + " halten)";
        SetWorkspaceStatus("Bereit", "Halte deine TalkMe-Taste und sprich in jedes Textfeld.");
        if (Environment.GetEnvironmentVariable("TALKME_SIMULATE") is { Length: > 0 } sim) _ = SimulateAsync(sim);
    }

    // ---------- Einstellungen ----------

    private HoldToTalk CreateMachine()
    {
        var m = new HoldToTalk(_settings.Hotkey, 300, _settings.DoubleTapHandsFree, customVk: _settings.CustomHotkeyVk);
        // Der Hook laeuft auf eigenem Thread; alles Weitere passiert im UI-Thread (Reihenfolge bleibt erhalten).
        m.Started += () => _ui.Post(_ => OnStarted(m.IsHandsFree), null);
        m.Finished += () => _ui.Post(_ => OnFinished(), null);
        m.Cancelled += () => _ui.Post(_ => OnCancelled(), null);
        return m;
    }

    /// <summary>Uebernimmt die Einstellungen in die laufende App (ohne Neustart).</summary>
    private void ApplyToRuntime()
    {
        _recorder.Microphone = _settings.Microphone;
        _recorder.Gain.Enabled = _settings.QuietSpeechBoost;
        _pill.AlwaysVisible = _settings.PillAlwaysVisible;
        Autostart.Apply(_settings.StartWithWindows);
        if (_host != null) _host.IdleUnload = TimeSpan.FromMinutes(_settings.ModelUnloadMinutes);
        _machine.Configure(_settings.Hotkey, _settings.DoubleTapHandsFree, _settings.CustomHotkeyVk); // gilt ab dem naechsten Ruhezustand
        if (_host != null) _tray.Text = "TalkMe – bereit (" + HotkeyLabel() + " halten)";
    }

    private string HotkeyLabel() => _settings.Hotkey switch
    {
        HotkeyChoice.RechteStrg => "rechte Strg",
        HotkeyChoice.StrgWin => "Strg+Win",
        HotkeyChoice.RechteAlt => "rechte Alt",
        HotkeyChoice.Eigene => _settings.CustomHotkeyName.Length > 0 ? _settings.CustomHotkeyName : "gewählte Taste",
        var f => f.ToString(),
    };

    private void OpenSettings()
    {
        if (_settingsForm is { IsDisposed: false }) { _settingsForm.Activate(); return; }
        _settingsForm = new SettingsForm(Settings.Load(Paths.SettingsFile));
        _settingsForm.HistoryRequested += OpenHistory;
        _settingsForm.SetRuntimeStatus(_host == null ? "Wird gestartet" : "Bereit", _host == null ? "TalkMe lädt das lokale Sprachmodell." : "Halte deine TalkMe-Taste und sprich in jedes Textfeld.");
        _settingsForm.Saved += s =>
        {
            s.Save(Paths.SettingsFile); // Watcher uebernimmt; zusaetzlich direkt anwenden
            _settings = s;
            ApplyToRuntime();
            Paths.Log("Einstellungen gespeichert");
        };
        _settingsForm.Show();
    }

    private void OpenHistory()
    {
        if (_historyForm is { IsDisposed: false }) { _historyForm.Activate(); return; }
        _historyForm = new HistoryForm(_history, Rerecognize);
        _historyForm.Show();
    }

    /// <summary>Aenderungen an settings.json von aussen (z. B. Tool-Hub) wirken sofort. Modellwechsel erst nach Neustart.</summary>
    private void WatchSettings()
    {
        Directory.CreateDirectory(Paths.Root);
        _settingsWatcher = new FileSystemWatcher(Paths.Root, "settings.json")
        {
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName,
            EnableRaisingEvents = true,
        };
        void Reload()
        {
            try
            {
                Thread.Sleep(150); // Schreiber fertig werden lassen
                var fresh = Settings.Load(Paths.SettingsFile);
                _ui.Post(_ => { _settings = fresh; ApplyToRuntime(); }, null);
            }
            catch (IOException) { /* naechstes Ereignis versucht es erneut */ }
        }
        _settingsWatcher.Changed += (_, _) => Reload();
        _settingsWatcher.Created += (_, _) => Reload();
        _settingsWatcher.Renamed += (_, _) => Reload();
    }

    // ---------- Diktat ----------

    private void OnStarted(bool handsFree)
    {
        if (_host == null) { _pill.Flash("Sprachmodell wird noch geladen …"); SetWorkspaceStatus("Wird gestartet", "Das lokale Sprachmodell wird geladen."); return; }
        if (_recording)
        {
            // Darf nie eine laufende Aufnahme ersetzen (sonst geht sie verloren)
            Paths.Log("Start ignoriert: Aufnahme läuft bereits");
            return;
        }
        _target = Native.GetForegroundWindow();
        _recordingTime.Restart();
        try
        {
            _cloudRec = CloudRecording.Create(_settings);
            if (_cloudRec != null) WarmConnections();
            // Mit Cloud: kein lokales Mitlaufen (spart ca. 1 GB RAM und CPU); Rueckfall erkennt spaeter aus dem gespeicherten Audio.
            // Ohne Cloud: wie bisher lokal live.
            _session = _cloudRec == null ? new LiveSession(_host, Paths.VadModel) : null;
            if (_cloudRec == null) _host.Preload();
            _archive = TryCreateArchive();
            var session = _session;
            var archive = _archive;
            var cloudRec = _cloudRec;
            _recorder.Start(samples =>
            {
                archive?.Write(samples); // zuerst sichern, dann erkennen
                cloudRec?.Add(samples);  // ganzes Audio fuer die Cloud (nur RAM)
                _pill.SetLevel(Rms(samples)); // Button am Rand bewegt sich zur Stimme
                session?.Feed(samples);
            });
            _recording = true;
            Paths.Log(handsFree ? "Aufnahme gestartet (freihändig)" : "Aufnahme gestartet");
            _tray.Icon = _rec;
            _pill.ShowState(handsFree ? "● Freihändig – " + HotkeyLabel() + " = fertig, Esc = abbrechen" : "● Aufnahme");
            SetWorkspaceStatus("Aufnahme", handsFree ? "Freihändig diktieren · erneut drücken zum Beenden" : "Sprich jetzt; lasse die Taste zum Beenden los.");
        }
        catch (Exception ex)
        {
            Paths.Log("Start-Fehler: " + ex.Message);
            _session?.Dispose();
            _session = null;
            _archive?.Dispose();
            DeleteQuietly(_archive?.Path_);
            _archive = null;
            _cloudRec = null;
            _pill.Flash("Kein Mikrofon verfügbar");
            SetWorkspaceStatus("Mikrofon nicht verfügbar", "Prüfe die Mikrofon-Auswahl in TalkMe.");
        }
    }

    private static float Rms(float[] x)
    {
        if (x.Length == 0) return 0;
        double sum = 0;
        foreach (var v in x) sum += v * v;
        return (float)Math.Sqrt(sum / x.Length);
    }

    private static AudioArchive? TryCreateArchive()
    {
        try { return new AudioArchive(); }
        catch (Exception ex) { Paths.Log("Aufnahme-Sicherung nicht möglich: " + ex.Message); return null; }
    }

    private void OnCancelled()
    {
        if (!_recording) return;
        _recording = false;
        _recorder.Stop();
        var session = _session;
        var archive = _archive;
        var cloudRec = _cloudRec;
        _session = null;
        _archive = null;
        _cloudRec = null;
        archive?.Dispose();
        _tray.Icon = _idle;
        SetWorkspaceStatus("Bereit", "Aufnahme abgebrochen.");
        var duration = _recordingTime.Elapsed;
        if (session == null && cloudRec == null) { _pill.Idle(); return; }

        if (duration < RescueAfter)
        {
            Paths.Log("Aufnahme abgebrochen (kurz angetippt, andere Taste oder Esc)");
            session?.Dispose();
            DeleteQuietly(archive?.Path_); // kurzes Antippen: nichts aufzuheben
            _pill.Idle();
            return;
        }

        // Sicherheitsnetz: laengeres Diktat nie wegwerfen - erkennen und im Verlauf sichern (nicht einfuegen).
        // Gilt auch bei ausgeschaltetem Verlauf: Datenverlust ist schlimmer als ein ungewollter Eintrag.
        Paths.Log($"Aufnahme nach {duration.TotalSeconds:F0} s abgebrochen – wird im Verlauf gesichert");
        _pill.ShowState("Abgebrochen – sichere Text im Verlauf …");
        SetWorkspaceStatus("Erkennung", "Sichere das Diktat im Verlauf.");
        Task.Run(async () =>
        {
            var (text, raw) = await RecognizeSafelyAsync(session, cloudRec, archive?.Path_);
            _ui.Post(_ =>
            {
                _history.Add(text, DateTime.Now, archive?.Path_, raw);
                _pill.Flash(text.Length > 0
                    ? "Abgebrochen – Text liegt im Verlauf (Rechtsklick › Verlauf)"
                    : "Abgebrochen – Aufnahme im Verlauf gesichert");
                SetWorkspaceStatus("Bereit", "Abgebrochenes Diktat wurde im Verlauf gesichert.");
            }, null);
        });
    }

    private void OnFinished()
    {
        if (!_recording) return;
        _recording = false;
        _recorder.Stop();
        var session = _session;
        var archive = _archive;
        var cloudRec = _cloudRec;
        _session = null;
        _archive = null;
        _cloudRec = null;
        archive?.Dispose();
        var target = _target;
        var settings = _settings;
        var released = Stopwatch.StartNew();
        _tray.Icon = _idle;
        _pill.ShowState("… erkenne");
        SetWorkspaceStatus("Erkennung", "Erkanntes Diktat wird verarbeitet.");

        Task.Run(async () =>
        {
            var (text, raw) = await RecognizeSafelyAsync(session, cloudRec, archive?.Path_);
            long waitMs = released.ElapsedMilliseconds;

            _ui.Post(_ =>
            {
                string method = text.Length == 0 ? "leer"
                    : NoInsert ? "test-kein-einfügen"
                    : Inserter.Insert(text, target, settings.KeepInClipboard);
                Paths.Log($"Diktat: Wartezeit nach Loslassen {waitMs} ms, Einfügen={method}, {text.Length} Zeichen");
                bool failed = text.Length == 0 || method == "fenster-gewechselt";
                // Verlauf: normal nur wenn eingeschaltet; Fehlschlaege IMMER (mit Aufnahme), damit nichts verloren geht
                if (settings.HistoryEnabled || failed) _history.Add(text, DateTime.Now, archive?.Path_, raw);
                else DeleteQuietly(archive?.Path_);
                if (method == "fenster-gewechselt") _pill.Flash("Fenster gewechselt – Text liegt im Verlauf");
                else if (method == "kein-textfeld") _pill.Flash("Kein Textfeld – Text liegt in der Zwischenablage (Strg+V)");
                else if (text.Length == 0) _pill.Flash("Nichts erkannt – Aufnahme im Verlauf gesichert");
                else _pill.Idle();
                SetWorkspaceStatus(failed ? "Bereit" : "Bereit", failed ? "Diktat abgeschlossen; Details findest du im Verlauf." : "Text wurde am Cursor eingefügt.");
            }, null);
        });
    }

    /// <summary>
    /// Erkennung, die nie wirft: Fehler werden geloggt, das Ergebnis ist dann leer (Aufnahme bleibt gesichert).
    /// Mit Cloud-Stufe: ganzes Audio online (genauer), parallel lief die lokale Erkennung schon; jeder Fehler/Timeout -> sofort lokal.
    /// </summary>
    private async Task<(string Text, string Raw)> RecognizeSafelyAsync(LiveSession? session, CloudRecording? cloudRec, string? archivePath)
    {
        try
        {
            string raw = session != null
                ? await RecognizeRawAsync(session.Finish, cloudRec, session.Dispose, lazyLocal: false).ConfigureAwait(false)
                : await RecognizeRawAsync(() => LocalFromSaved(cloudRec, archivePath), cloudRec, () => { }, lazyLocal: true).ConfigureAwait(false);
            string text = await DictationText.FinishAsync(raw, _settings, Ki.AusEinstellungen(_settings, _history), default, Ki.PromptBauer(_settings)).ConfigureAwait(false);
            return (text, raw); // Rohtext fuer den Verlauf: so sieht man, was Woerterbuch/Glaettung geaendert haben
        }
        catch (Exception ex) { Paths.Log("Erkennungsfehler: " + ex.Message); try { session?.Dispose(); } catch { } return ("", ""); }
    }

    /// <summary>Lokaler Rueckfall ohne Mitlaufen: Modell wird jetzt geladen, Audio kommt aus dem RAM-Puffer oder der gesicherten Datei.</summary>
    private string LocalFromSaved(CloudRecording? cloudRec, string? archivePath)
    {
        if (_host == null) return "";
        float[]? samples = cloudRec?.Samples();
        if (samples == null && archivePath != null && File.Exists(archivePath)) samples = AudioFile.Load16kMono(archivePath);
        if (samples == null || samples.Length == 0) return "";
        using var s = new LiveSession(_host, Paths.VadModel);
        for (int i = 0; i < samples.Length; i += 16000)
            s.Feed(samples.AsSpan(i, Math.Min(16000, samples.Length - i)).ToArray());
        return s.Finish();
    }

    private async Task<string> RecognizeRawAsync(Func<string> local, CloudRecording? cloudRec, Action onLocalDone, bool lazyLocal)
    {
        byte[]? pcm = cloudRec?.ToPcm();
        var outcome = await AsrFlow.RecognizeAsync(
            local, cloudRec?.Cloud, pcm, Ki.Wortschatz(_settings, _history), _settings.AsrTimeoutMs, Paths.Log, onLocalDone, default, lazyLocal).ConfigureAwait(false);
        CountCloud(cloudRec, pcm, outcome);
        return outcome.Text;
    }

    /// <summary>Kostenzaehler nur zur Info (Sekunden, geschaetzte Cent), nie eine Sperre; kein Text, kein Audio.</summary>
    private void CountCloud(CloudRecording? cloudRec, byte[]? pcm, AsrOutcome outcome)
    {
        if (cloudRec == null || pcm == null || outcome.Source != AsrSource.Cloud) return;
        try
        {
            double sec = WavPcm.Seconds(pcm.Length);
            double cent = CloudPreise.Cent(cloudRec.Provider, sec, _settings.Vocabulary.Count > 0);
            KiNutzung.ZaehleAsr(Paths.KiNutzungFile, sec, cent);
            TalkMe.Polish.DashboardKosten.Melde("erkennung", cent, sec);
            Paths.Log($"Cloud-Kosten dieses Diktats ca. {cent:F3} ct ({sec:F1} s, {cloudRec.Provider})");
        }
        catch { /* Zaehler ist nur Info */ }
    }

    /// <summary>Fuer "Neu erkennen" im Verlauf: gesicherte Aufnahme komplett neu erkennen.</summary>
    private string Rerecognize(string wav)
    {
        if (_host == null) throw new InvalidOperationException("Sprachmodell noch nicht geladen");
        var samples = AudioFile.Load16kMono(wav);
        using var session = new LiveSession(_host, Paths.VadModel);
        for (int i = 0; i < samples.Length; i += 16000)
            session.Feed(samples.AsSpan(i, Math.Min(16000, samples.Length - i)).ToArray());
        // Laeuft bereits auf einem Hintergrund-Thread (HistoryForm). Cloud (falls gewaehlt) mit Rueckfall lokal, dann KI-Glaettung mit Zeitlimit, sonst Regeln.
        var rec = CloudRecording.Create(_settings);
        rec?.Add(samples);
        string raw = RecognizeRawAsync(session.Finish, rec, () => { }, lazyLocal: false).GetAwaiter().GetResult();
        return DictationText.FinishAsync(raw, _settings, Ki.AusEinstellungen(_settings, _history), default, Ki.PromptBauer(_settings)).GetAwaiter().GetResult();
    }

    private static void DeleteQuietly(string? path)
    {
        try { if (path != null && File.Exists(path)) File.Delete(path); } catch { }
    }

    // ---------- Tray ----------

    private ContextMenuStrip BuildMenu()
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add("TalkMe öffnen", null, (_, _) => OpenSettings());
        menu.Items.Add("Einstellungen …", null, (_, _) => OpenSettings());
        menu.Items.Add("Verlauf …", null, (_, _) => OpenHistory());
        menu.Items.Add("Log öffnen", null, (_, _) =>
        {
            if (File.Exists(Paths.LogFile)) Process.Start(new ProcessStartInfo(Paths.LogFile) { UseShellExecute = true });
        });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Beenden", null, (_, _) => ExitThread());
        return menu;
    }

    private void SetWorkspaceStatus(string status, string detail)
        => _ui.Post(_ => _settingsForm?.SetRuntimeStatus(status, detail), null);

    protected override void ExitThreadCore()
    {
        _quitTimer?.Dispose();
        _settingsWatcher?.Dispose();
        _hook.Dispose();
        _recorder.Dispose();
        _archive?.Dispose(); // laufende Aufnahme bleibt als Datei erhalten
        _session?.Dispose();
        _host?.Dispose();
        _tray.Visible = false;
        _tray.Dispose();
        base.ExitThreadCore();
    }

    private static Icon MakeIcon(Color c)
    {
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using var b = new SolidBrush(c);
            g.FillEllipse(b, 3, 3, 26, 26);
        }
        return Icon.FromHandle(bmp.GetHicon());
    }
}
