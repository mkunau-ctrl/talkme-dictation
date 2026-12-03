namespace TalkMe.App;

internal static class Paths
{
    public static readonly string Root =
        Environment.GetEnvironmentVariable("TALKME_DATA")
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TalkMe");

    public static string ModelDir(string model) => Path.Combine(Root, "models", model);
    public static string SettingsFile => Path.Combine(Root, "settings.json");
    public static string HistoryFile => Path.Combine(Root, "history.json");
    /// <summary>Kostenwaechter der KI-Glaettung: nur Anzahl Aufrufe und Zeichen je Tag, nie Text.</summary>
    public static string KiNutzungFile => Path.Combine(Root, "ki-nutzung.json");
    public static string VadModel => Path.Combine(Root, "models", "silero_vad.onnx");
    public static string LogFile => Path.Combine(Root, "talkme.log");

    /// <summary>Loggt nur Zeiten/Methoden, nie diktierten Text.</summary>
    public static void Log(string line)
    {
        try
        {
            Directory.CreateDirectory(Root);
            File.AppendAllText(LogFile, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} {line}{Environment.NewLine}");
        }
        catch { /* Logging darf nie die App stoeren */ }
    }
}
