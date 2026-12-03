using System.Runtime.InteropServices;

namespace TalkMe.App;

/// <summary>
/// Fuegt Text in das Fenster mit dem Fokus ein. Weg 1: Zwischenablage + Strg+V (schnell, auch bei langen Texten).
/// Weg 2 (Fallback): Zeichen einzeln als Unicode per SendInput (klappt auch dort, wo Strg+V nicht greift).
/// </summary>
internal static class Inserter
{
    public static string Insert(string text, IntPtr targetWindow, bool keepInClipboard = false)
    {
        if (text.Length == 0) return "leer";
        if (Native.GetForegroundWindow() != targetWindow) return "fenster-gewechselt";

        // Kein Textfeld (Desktop, Taskleiste, Liste ...): nicht Strg+V druecken, sondern den Text in der Zwischenablage lassen -> der Nutzer fuegt ihn selbst mit Strg+V ein.
        var (fg, focus) = Native.FocusClasses(targetWindow);
        if (focus != "?" && TalkMe.Core.TextTarget.NoTextField(fg, focus) && TrySetClipboard(text)) return "kein-textfeld";

        string? backup = null;
        bool hadText = false;
        try
        {
            if (Clipboard.ContainsText()) { backup = Clipboard.GetText(); hadText = true; }
        }
        catch { /* Zwischenablage gerade von anderer App gesperrt */ }

        if (TrySetClipboard(text) && SendCtrlV())
        {
            // Ziel-App braucht einen Moment, bis sie die Zwischenablage gelesen hat.
            Thread.Sleep(300);
            if (hadText && !keepInClipboard) TrySetClipboard(backup!);
            return "strg+v";
        }

        TypeUnicode(text);
        return "unicode";
    }

    private static bool TrySetClipboard(string s)
    {
        for (int i = 0; i < 5; i++)
        {
            try { Clipboard.SetDataObject(s, true); return true; }
            catch (ExternalException) { Thread.Sleep(30); }
        }
        return false;
    }

    private static bool SendCtrlV()
    {
        var inputs = new[]
        {
            Key(Native.VK_CONTROL, 0), Key(Native.VK_V, 0),
            Key(Native.VK_V, Native.KEYEVENTF_KEYUP), Key(Native.VK_CONTROL, Native.KEYEVENTF_KEYUP),
        };
        return Native.SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<Native.INPUT>()) == inputs.Length;
    }

    private static void TypeUnicode(string text)
    {
        var inputs = new List<Native.INPUT>();
        foreach (char c in text)
        {
            if (c == '\n') { inputs.Add(Key(0x0D, 0)); inputs.Add(Key(0x0D, Native.KEYEVENTF_KEYUP)); continue; }
            inputs.Add(Unicode(c, 0));
            inputs.Add(Unicode(c, Native.KEYEVENTF_KEYUP));
        }
        var arr = inputs.ToArray();
        Native.SendInput((uint)arr.Length, arr, Marshal.SizeOf<Native.INPUT>());
    }

    private static Native.INPUT Key(ushort vk, uint flags) => new()
    {
        type = Native.INPUT_KEYBOARD,
        u = new Native.INPUTUNION { ki = new Native.KEYBDINPUT { wVk = vk, dwFlags = flags } },
    };

    private static Native.INPUT Unicode(char c, uint flags) => new()
    {
        type = Native.INPUT_KEYBOARD,
        u = new Native.INPUTUNION { ki = new Native.KEYBDINPUT { wScan = c, dwFlags = Native.KEYEVENTF_UNICODE | flags } },
    };
}
