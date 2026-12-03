using System.Diagnostics;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using TalkMe.Asr;

namespace TalkMe.App;

internal static class Program
{
    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    private static extern bool AttachConsole(int pid);

    [STAThread]
    private static int Main(string[] args)
    {
        // Testmodus ohne UI: TalkMe.App.exe --transcribe datei.wav
        if (args.Length == 2 && args[0] == "--transcribe") return TranscribeFile(args[1]);

        if (args.Length == 1 && args[0] == "--insert-test") { AttachConsole(-1); return InsertTest(); }
        // Fenster unsichtbar als Bild zeichnen (Layout-Pruefung ohne den Bildschirm des Nutzers zu stoeren)
        if (args.Length == 2 && args[0] == "--render") { ApplicationConfiguration.Initialize(); return Render(args[1]); }
        // Ganze Diktat-Kette ohne Fenster/Einfuegen (stoert den Nutzer nicht): LiveSession -> TextCleaner -> Verlauf
        if (args.Length == 2 && args[0] == "--dictate-test") { AttachConsole(-1); return DictateTest(args[1]); }

        // Eigener Datenordner (Tests) = eigene Instanz, damit Tests neben dem installierten TalkMe laufen koennen
        string mutexName = Environment.GetEnvironmentVariable("TALKME_DATA") is { Length: > 0 } d
            ? "TalkMe.Test." + d.Aggregate(17, (a, c) => unchecked(a * 31 + c)).ToString("X")
            : "TalkMe.SingleInstance";
        // TalkMe.App.exe --quit beendet die laufende Instanz sauber (fuer den PC-Hub); ohne laufende Instanz passiert nichts
        string quitName = mutexName + ".Quit";
        if (args.Length == 1 && args[0] == "--quit")
        {
            if (EventWaitHandle.TryOpenExisting(quitName, out var h)) { h.Set(); h.Dispose(); }
            return 0;
        }
        using var mutex = new Mutex(true, mutexName, out bool first);
        if (!first) return 0;
        using var quit = new EventWaitHandle(false, EventResetMode.ManualReset, quitName);

        ApplicationConfiguration.Initialize();
        Application.Run(new TrayApp(quit));
        return 0;
    }

    /// <summary>Selbsttest fuers Einfuegen: eigenes Fenster mit Textfeld, beide Wege (Strg+V und Unicode) pruefen.</summary>
    private static int InsertTest()
    {
        ApplicationConfiguration.Initialize();
        var box = new TextBox { Multiline = true, Dock = DockStyle.Fill };
        var form = new Form { Width = 500, Height = 200, TopMost = true, StartPosition = FormStartPosition.CenterScreen };
        form.Controls.Add(box);
        int rc = 1;
        form.Shown += async (_, _) =>
        {
            form.Activate(); box.Focus();
            await Task.Delay(800);
            var target = Native.GetForegroundWindow();
            const string text = "Grüße, äöü ß – schön! 123";
            var m1 = Inserter.Insert(text, target);
            await Task.Delay(300);
            string got1 = box.Text;
            box.Clear();
            Clipboard.SetText("ALT");
            // Unicode-Weg direkt
            typeof(Inserter).GetMethod("TypeUnicode", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!
                .Invoke(null, new object[] { text });
            await Task.Delay(300);
            string got2 = box.Text;
            Console.WriteLine($"\nPaste-Weg ({m1}): {(got1 == text ? "OK" : "FEHLER '" + got1 + "'")}");
            Console.WriteLine($"Unicode-Weg:     {(got2 == text ? "OK" : "FEHLER '" + got2 + "'")}");
            Console.WriteLine($"Zwischenablage danach: {Clipboard.GetText()}");
            rc = got1 == text && got2 == text ? 0 : 1;
            form.Close();
        };
        Application.Run(form);
        return rc;
    }

    private static int Render(string dir)
    {
        Directory.CreateDirectory(dir);
        var settings = TalkMe.Core.Settings.Load(Paths.SettingsFile);
        settings.Dictionary.Add(new TalkMe.Core.DictEntry { Heard = "klot", Write = "Claude" });
        settings.Snippets.Add(new TalkMe.Core.TextSnippet { Trigger = "meine Adresse", Expansion = "Musterstraße 1, 12345 Berlin" });
        var workspace = new SettingsForm(settings);
        if (!workspace.WorkspaceControlsReady) return 3;
        File.WriteAllText(Path.Combine(dir, "hotkey.txt"), settings.Hotkey.ToString());
        foreach (var (name, form) in new (string, Form)[]
                 {
                     ("einstellungen.png", workspace),
                     ("verlauf.png", new HistoryForm(new TalkMe.Core.History(Paths.HistoryFile))),
                 })
        {
            // Nie anzeigen (sonst bekommt es den Fokus und Tastendruecke des Nutzers landen darin): nur Handles erzeugen.
            form.StartPosition = FormStartPosition.Manual;
            form.Location = new Point(-5000, -5000);
            form.ShowInTaskbar = false;
            _ = form.Handle;
            foreach (Control c in AllControls(form)) _ = c.Handle;
            form.PerformLayout();
            if (form is SettingsForm sf) File.WriteAllText(Path.Combine(dir, "auswahl.txt"), sf.HotkeyText);
            using var bmp = new Bitmap(form.Width, form.Height);
            form.DrawToBitmap(bmp, new Rectangle(0, 0, form.Width, form.Height));
            bmp.Save(Path.Combine(dir, name));
            form.Close();
        }
        return 0;
    }

    private static IEnumerable<Control> AllControls(Control root)
    {
        foreach (Control c in root.Controls)
        {
            yield return c;
            foreach (var child in AllControls(c)) yield return child;
        }
    }

    private static int DictateTest(string wav)
    {
        var settings = TalkMe.Core.Settings.Load(Paths.SettingsFile);
        using var host = new ModelHost(() => new Transcriber(Paths.ModelDir(settings.Model)), TimeSpan.Zero);
        var samples = AudioFile.Load16kMono(wav);
        using var session = new LiveSession(host, Paths.VadModel);
        var sw = Stopwatch.StartNew();
        for (int i = 0; i < samples.Length; i += 480) // 30-ms-Bloecke wie vom Mikro
            session.Feed(samples.AsSpan(i, Math.Min(480, samples.Length - i)).ToArray());
        var released = Stopwatch.StartNew();
        string text = TalkMe.Core.DictationText.FinishAsync(session.Finish(), settings, Ki.AusEinstellungen(settings))
            .GetAwaiter().GetResult(); // Konsolen-Testmodus, kein UI-Kontext
        Console.WriteLine($"[Audio {samples.Length / 16000.0:F1} s, Rest nach Ende {released.ElapsedMilliseconds} ms, gesamt {sw.ElapsedMilliseconds} ms]");
        Console.WriteLine(text);
        if (settings.HistoryEnabled) new TalkMe.Core.History(Paths.HistoryFile).Add(text, DateTime.Now);
        return 0;
    }

    private static int TranscribeFile(string path)
    {
        var sw = Stopwatch.StartNew();
        using var t = new Transcriber(Paths.ModelDir(TalkMe.Core.Settings.Load(Paths.SettingsFile).Model));
        Console.WriteLine($"[Modell geladen: {sw.ElapsedMilliseconds} ms]");

        using var reader = new AudioFileReader(path);
        ISampleProvider p = reader;
        if (p.WaveFormat.Channels > 1) p = new StereoToMonoSampleProvider(p);
        if (p.WaveFormat.SampleRate != 16000) p = new WdlResamplingSampleProvider(p, 16000);
        var all = new List<float>();
        var buf = new float[16000];
        int n;
        while ((n = p.Read(buf, 0, buf.Length)) > 0) all.AddRange(buf.AsSpan(0, n).ToArray());

        sw.Restart();
        var text = t.Transcribe(all.ToArray());
        Console.WriteLine($"[Audio {all.Count / 16000.0:F1} s, Erkennung {sw.ElapsedMilliseconds} ms]");
        Console.WriteLine(text);
        return 0;
    }
}
