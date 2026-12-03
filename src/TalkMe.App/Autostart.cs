using Microsoft.Win32;

namespace TalkMe.App;

/// <summary>Mit Windows starten: Eintrag unter HKCU\...\Run (kein Admin noetig).</summary>
internal static class Autostart
{
    private const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Name = "TalkMe";

    public static void Apply(bool enabled)
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(Key, writable: true) ?? Registry.CurrentUser.CreateSubKey(Key);
            if (enabled) k.SetValue(Name, $"\"{Environment.ProcessPath}\"");
            else if (k.GetValue(Name) != null) k.DeleteValue(Name);
        }
        catch (Exception ex) { Paths.Log("Autostart nicht gesetzt: " + ex.GetType().Name); }
    }
}
