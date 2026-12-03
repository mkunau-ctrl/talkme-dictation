namespace TalkMe.Core;

/// <summary>
/// Entscheidet anhand der Fensterklassen, ob dort ganz sicher KEIN Textfeld den Fokus hat (Desktop, Taskleiste, Listen, Schaltflaechen).
/// Im Zweifel (unbekannte Klasse, z. B. Browser) gilt: Textfeld moeglich, es wird normal eingefuegt.
/// </summary>
public static class TextTarget
{
    private static readonly HashSet<string> NoFieldWindows = new(StringComparer.OrdinalIgnoreCase)
    {
        "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd",
    };

    private static readonly HashSet<string> NoFieldFocus = new(StringComparer.OrdinalIgnoreCase)
    {
        "SysListView32", "SysTreeView32", "Button", "ToolbarWindow32", "SysHeader32", "msctls_statusbar32", "SysTabControl32", "DirectUIHWND",
    };

    /// <param name="foregroundClass">Klasse des Fensters im Vordergrund.</param>
    /// <param name="focusClass">Klasse des Fensters mit Tastaturfokus (leer = keines).</param>
    public static bool NoTextField(string? foregroundClass, string? focusClass)
    {
        if (!string.IsNullOrEmpty(foregroundClass) && NoFieldWindows.Contains(foregroundClass)) return true;
        if (string.IsNullOrEmpty(focusClass)) return true;
        return NoFieldFocus.Contains(focusClass);
    }
}
