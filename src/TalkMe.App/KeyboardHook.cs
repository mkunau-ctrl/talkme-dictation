using System.Diagnostics;
using System.Runtime.InteropServices;
using TalkMe.Core;

namespace TalkMe.App;

/// <summary>
/// Globaler Low-Level-Hook. Beobachtet nur (schluckt keine Tasten) und fuettert HoldToTalk.
/// Laeuft auf einem eigenen Thread mit eigener Nachrichtenschleife und hoher Prioritaet: Antwortet ein Hook
/// nicht schnell genug (z. B. weil der UI-Thread beschaeftigt oder die CPU gedrosselt ist), entfernt Windows ihn
/// still - danach reagiert die Taste nie wieder. Die HoldToTalk-Ereignisse kommen deshalb auf diesem Thread an;
/// der Empfaenger muss selbst in den UI-Thread wechseln.
/// </summary>
internal sealed class KeyboardHook : IDisposable
{
    private const uint WM_QUIT = 0x0012;
    private volatile HoldToTalk _machine;
    /// <summary>Austauschbar (z. B. wenn in den Einstellungen ein anderer Hotkey gewaehlt wird).</summary>
    public HoldToTalk Machine { get => _machine; set => _machine = value; }
    private readonly Native.LowLevelKeyboardProc _proc; // Referenz halten, sonst raeumt der GC den Delegate weg
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly Thread _thread;
    private uint _threadId;
    private IntPtr _hook;
    // Nur fuer automatische Tests: auch per Skript simulierte Tasten akzeptieren.
    private static readonly bool AcceptInjected = Environment.GetEnvironmentVariable("TALKME_ACCEPT_INJECTED") == "1";
    // Nur zur Fehlersuche: loggt ausschliesslich die Hotkey-Taste (rechte Strg), nie andere Tasten.
    private static readonly bool DebugHotkey = Environment.GetEnvironmentVariable("TALKME_DEBUG_HOTKEY") == "1";

    public KeyboardHook(HoldToTalk machine)
    {
        _machine = machine;
        _proc = Callback;
        var ready = new ManualResetEventSlim();
        Exception? error = null;
        _thread = new Thread(() =>
        {
            _threadId = GetCurrentThreadId();
            using (var module = Process.GetCurrentProcess().MainModule!)
                _hook = Native.SetWindowsHookEx(Native.WH_KEYBOARD_LL, _proc, Native.GetModuleHandle(module.ModuleName), 0);
            if (_hook == IntPtr.Zero)
                error = new InvalidOperationException("Tastatur-Hook fehlgeschlagen (Win32-Fehler " + Marshal.GetLastWin32Error() + ")");
            ready.Set();
            if (_hook == IntPtr.Zero) return;
            while (GetMessage(out var msg, IntPtr.Zero, 0, 0) > 0)
            {
                TranslateMessage(ref msg);
                DispatchMessage(ref msg);
            }
            Native.UnhookWindowsHookEx(_hook);
            _hook = IntPtr.Zero;
        })
        {
            IsBackground = true,
            Name = "TalkMe-Hotkey",
            Priority = ThreadPriority.Highest,
        };
        _thread.Start();
        ready.Wait();
        if (error != null) throw error;
        Paths.Log("Tastatur-Hook aktiv (eigener Thread)");
    }

    private IntPtr Callback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            var info = Marshal.PtrToStructure<Native.KBDLLHOOKSTRUCT>(lParam);
            if (DebugHotkey && info.vkCode == Native.VK_RCONTROL)
                Paths.Log($"Hook: rechte Strg msg=0x{wParam.ToInt32():X} injiziert={(info.flags & Native.LLKHF_INJECTED) != 0}");
            // Eigene SendInput-Tasten (Strg+V beim Einfuegen) duerfen die Maschine nicht stoeren.
            if ((info.flags & Native.LLKHF_INJECTED) == 0 || AcceptInjected)
            {
                int msg = wParam.ToInt32();
                int vk = (int)info.vkCode;
                // AltGr schickt Windows als Scheintaste "linke Strg" (Scancode 0x21D) vor der rechten Alt, auch bei jeder Wiederholung:
                // ohne diesen Filter wuerde sie das Halten von rechte Alt als "andere Taste" abbrechen.
                if (vk == Native.VK_LCONTROL && info.scanCode == 0x21D) return Native.CallNextHookEx(_hook, nCode, wParam, lParam);
                try
                {
                    if (msg is Native.WM_KEYDOWN or Native.WM_SYSKEYDOWN) _machine.KeyDown(vk, _clock.ElapsedMilliseconds);
                    else if (msg is Native.WM_KEYUP or Native.WM_SYSKEYUP) _machine.KeyUp(vk, _clock.ElapsedMilliseconds);
                }
                catch (Exception ex) { Paths.Log("Hook-Fehler: " + ex.GetType().Name); }
            }
        }
        return Native.CallNextHookEx(_hook, nCode, wParam, lParam);
    }

    public void Dispose()
    {
        if (_threadId != 0) PostThreadMessage(_threadId, WM_QUIT, IntPtr.Zero, IntPtr.Zero);
        _thread.Join(1000);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MSG { public IntPtr hwnd; public uint message; public IntPtr wParam, lParam; public uint time; public int x, y; }

    [DllImport("user32.dll")] private static extern int GetMessage(out MSG msg, IntPtr hWnd, uint min, uint max);
    [DllImport("user32.dll")] private static extern bool TranslateMessage(ref MSG msg);
    [DllImport("user32.dll")] private static extern IntPtr DispatchMessage(ref MSG msg);
    [DllImport("user32.dll")] private static extern bool PostThreadMessage(uint threadId, uint msg, IntPtr w, IntPtr l);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
}
