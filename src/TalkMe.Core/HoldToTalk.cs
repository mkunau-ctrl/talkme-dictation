namespace TalkMe.Core;

public enum HotkeyChoice { RechteStrg, StrgWin, RechteAlt, F6, F7, F8, F9, F10, F11, F12, Eigene }

/// <summary>
/// Zustandsmaschine fuer "Taste halten, sprechen, loslassen" (plus Doppeltippen = freihaendig).
/// Kennt nur Tasten-Ereignisse mit Zeitstempel (ms), keine Windows-APIs - dadurch testbar.
/// Halten: Started beim Druecken; Finished beim Loslassen nach &gt;= minHoldMs; Cancelled bei kurzem Antippen,
/// bei jeder weiteren Taste (dann war es ein Shortcut wie Strg+C) oder bei Esc.
/// Freihaendig: zweimal kurz antippen (innerhalb doubleTapMs) startet; Loslassen beendet nicht;
/// erneutes Druecken = Finished, Esc = Cancelled. Andere Tasten stoeren nicht.
/// </summary>
public sealed class HoldToTalk
{
    private const int VkEscape = 0x1B;
    private int[][] _groups; // jede Gruppe: eine der Tasten muss gedrueckt sein
    private readonly int _minHoldMs;
    private readonly int _doubleTapMs;
    private bool _doubleTap;
    private (int[][] Groups, bool DoubleTap)? _pending; // neue Einstellungen, gelten ab dem naechsten Ruhezustand
    private readonly object _lock = new();
    private readonly HashSet<int> _down = new();
    private enum State { Idle, Holding, HandsFree, WaitRelease }
    private State _state;
    private long _downAt;
    private long _lastTapUpAt = long.MinValue / 2;

    public HoldToTalk(HotkeyChoice hotkey, int minHoldMs = 300, bool doubleTapHandsFree = true, int doubleTapMs = 400, int customVk = 0)
    {
        _groups = Groups(hotkey, customVk);
        _minHoldMs = minHoldMs;
        _doubleTap = doubleTapHandsFree;
        _doubleTapMs = doubleTapMs;
    }

    /// <summary>Alter Konstruktor: einzelne Taste per Virtual-Key-Code.</summary>
    public HoldToTalk(int hotkeyVk, int minHoldMs = 300) : this(HotkeyChoice.RechteStrg, minHoldMs, doubleTapHandsFree: false)
        => _groups = new[] { new[] { hotkeyVk } };

    public bool IsActive => _state is State.Holding or State.HandsFree;
    public bool IsHandsFree => _state == State.HandsFree;

    /// <summary>
    /// Neue Taste/Doppeltippen-Einstellung. Der Automat wird NIE ausgetauscht (ein Austausch mitten in einem
    /// Doppeltippen hat am 2026-10-06 ein 5-Minuten-Diktat verworfen); die Aenderung gilt ab dem naechsten Ruhezustand.
    /// Darf aus jedem Thread aufgerufen werden.
    /// </summary>
    public void Configure(HotkeyChoice hotkey, bool doubleTapHandsFree, int customVk = 0)
    {
        lock (_lock)
        {
            _pending = (Groups(hotkey, customVk), doubleTapHandsFree);
            if (_state == State.Idle) ApplyPending();
        }
    }

    private void ApplyPending()
    {
        if (_pending is not { } p) return;
        _groups = p.Groups;
        _doubleTap = p.DoubleTap;
        _pending = null;
        _down.Clear();
    }

    public event Action? Started;
    public event Action? Finished;
    public event Action? Cancelled;

    public static int[][] Groups(HotkeyChoice k, int customVk = 0) => k switch
    {
        HotkeyChoice.Eigene => new[] { new[] { customVk is >= 8 and <= 254 ? customVk : 0xA3 } }, // ungueltig -> rechte Strg
        HotkeyChoice.RechteStrg => new[] { new[] { 0xA3 } },
        HotkeyChoice.RechteAlt => new[] { new[] { 0xA5 } },
        HotkeyChoice.StrgWin => new[] { new[] { 0xA2, 0xA3 }, new[] { 0x5B, 0x5C } },
        _ => new[] { new[] { 0x75 + (k - HotkeyChoice.F6) } }, // VK_F6 = 0x75
    };

    private bool IsHotkeyKey(int vk) => _groups.Any(g => g.Contains(vk));
    private bool ComboDown => _groups.All(g => g.Any(_down.Contains));

    public void KeyDown(int vk, long nowMs)
    {
        lock (_lock) KeyDownCore(vk, nowMs);
    }

    public void KeyUp(int vk, long nowMs)
    {
        lock (_lock)
        {
            KeyUpCore(vk, nowMs);
            if (_state == State.Idle) ApplyPending();
        }
    }

    private void KeyDownCore(int vk, long nowMs)
    {
        bool repeat = !_down.Add(vk);
        bool hotkey = IsHotkeyKey(vk);

        switch (_state)
        {
            case State.Idle:
                if (hotkey && !repeat && ComboDown)
                {
                    bool quickSecondTap = _doubleTap && nowMs - _lastTapUpAt <= _doubleTapMs;
                    _state = quickSecondTap ? State.HandsFree : State.Holding;
                    _downAt = nowMs;
                    Started?.Invoke();
                }
                break;

            case State.Holding:
                if (hotkey) return; // Wiederholung oder zweite Kombitaste
                Cancel(nowMs, State.WaitRelease);
                break;

            case State.HandsFree:
                if (vk == VkEscape) { Cancel(nowMs, State.Idle); return; }
                if (hotkey && !repeat && ComboDown && nowMs - _downAt > _minHoldMs)
                {
                    _state = State.WaitRelease;
                    Finished?.Invoke();
                }
                break;
        }
    }

    private void KeyUpCore(int vk, long nowMs)
    {
        bool wasCombo = ComboDown;
        _down.Remove(vk);
        if (!IsHotkeyKey(vk)) return;

        switch (_state)
        {
            case State.Holding when wasCombo:
                _state = State.Idle;
                if (nowMs - _downAt >= _minHoldMs) Finished?.Invoke();
                else
                {
                    _lastTapUpAt = nowMs;
                    Cancelled?.Invoke();
                }
                break;

            case State.WaitRelease:
                if (!_groups.Any(g => g.Any(_down.Contains))) _state = State.Idle;
                break;
        }
    }

    private void Cancel(long nowMs, State next)
    {
        _state = next;
        _lastTapUpAt = long.MinValue / 2; // ein Abbruch zaehlt nie als erstes Antippen
        Cancelled?.Invoke();
    }
}
