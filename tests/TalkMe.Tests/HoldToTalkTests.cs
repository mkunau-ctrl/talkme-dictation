using TalkMe.Core;

namespace TalkMe.Tests;

public class HoldToTalkTests
{
    private const int RCtrl = 0xA3, LCtrl = 0xA2, LWin = 0x5B, KeyC = 0x43, Esc = 0x1B, F8 = 0x77;

    private static (HoldToTalk h, List<string> log) Make(HotkeyChoice key = HotkeyChoice.RechteStrg, bool doubleTap = true)
    {
        var h = new HoldToTalk(key, minHoldMs: 300, doubleTapHandsFree: doubleTap);
        var log = new List<string>();
        h.Started += () => log.Add(h.IsHandsFree ? "start-freihand" : "start");
        h.Finished += () => log.Add("finish");
        h.Cancelled += () => log.Add("cancel");
        return (h, log);
    }

    [Fact]
    public void Hold_longer_than_min_starts_and_finishes()
    {
        var (h, log) = Make();
        h.KeyDown(RCtrl, 0);
        h.KeyUp(RCtrl, 600);
        Assert.Equal(new[] { "start", "finish" }, log);
    }

    [Fact]
    public void Right_alt_hold_works_like_right_ctrl()
    {
        // Die Schein-Strg von AltGr (Scancode 0x21D) filtert der Hook vorher heraus (KeyboardHook.Callback).
        var (h, log) = Make(HotkeyChoice.RechteAlt);
        h.KeyDown(0xA5, 0); h.KeyDown(0xA5, 50);
        h.KeyUp(0xA5, 700);
        Assert.Equal(new[] { "start", "finish" }, log);
    }

    [Fact]
    public void Custom_key_hold_works()
    {
        var h = new HoldToTalk(HotkeyChoice.Eigene, minHoldMs: 300, doubleTapHandsFree: false, customVk: 0xA1); // rechte Umschalt
        var log = new List<string>();
        h.Started += () => log.Add("start");
        h.Finished += () => log.Add("finish");
        h.KeyDown(0xA1, 0);
        h.KeyUp(0xA1, 700);
        Assert.Equal(new[] { "start", "finish" }, log);
    }

    [Fact]
    public void Custom_key_invalid_falls_back_to_right_ctrl()
        => Assert.Equal(new[] { new[] { 0xA3 } }, HoldToTalk.Groups(HotkeyChoice.Eigene, 0));

    [Fact]
    public void Key_repeat_does_not_restart()
    {
        var (h, log) = Make();
        h.KeyDown(RCtrl, 0); h.KeyDown(RCtrl, 50); h.KeyDown(RCtrl, 100);
        h.KeyUp(RCtrl, 700);
        Assert.Equal(new[] { "start", "finish" }, log);
    }

    [Fact]
    public void Short_tap_cancels()
    {
        var (h, log) = Make();
        h.KeyDown(RCtrl, 0);
        h.KeyUp(RCtrl, 120);
        Assert.Equal(new[] { "start", "cancel" }, log);
    }

    [Fact]
    public void Other_key_while_held_is_a_shortcut_and_cancels()
    {
        var (h, log) = Make();
        h.KeyDown(RCtrl, 0); h.KeyDown(KeyC, 200); h.KeyUp(KeyC, 250); h.KeyUp(RCtrl, 900);
        Assert.Equal(new[] { "start", "cancel" }, log);
    }

    [Fact]
    public void Escape_cancels_and_release_afterwards_does_nothing()
    {
        var (h, log) = Make();
        h.KeyDown(RCtrl, 0); h.KeyDown(Esc, 400); h.KeyUp(RCtrl, 900);
        Assert.Equal(new[] { "start", "cancel" }, log);
    }

    [Fact]
    public void Can_dictate_again_after_finish()
    {
        var (h, log) = Make();
        h.KeyDown(RCtrl, 0); h.KeyUp(RCtrl, 500);
        h.KeyDown(RCtrl, 1000); h.KeyUp(RCtrl, 1600);
        Assert.Equal(new[] { "start", "finish", "start", "finish" }, log);
    }

    [Fact]
    public void Unrelated_keys_without_hotkey_do_nothing()
    {
        var (h, log) = Make();
        h.KeyDown(KeyC, 0); h.KeyUp(KeyC, 50);
        Assert.Empty(log);
    }

    // --- Doppeltippen = freihaendig ---

    [Fact]
    public void Double_tap_starts_hands_free_and_next_press_finishes()
    {
        var (h, log) = Make();
        h.KeyDown(RCtrl, 0); h.KeyUp(RCtrl, 100);       // 1. Antippen
        h.KeyDown(RCtrl, 250);                           // 2. Antippen kurz danach -> freihaendig
        h.KeyUp(RCtrl, 330);                             // Loslassen beendet NICHT
        h.KeyDown(KeyC, 2000); h.KeyUp(KeyC, 2050);      // andere Tasten stoeren freihaendig nicht
        h.KeyDown(RCtrl, 5000);                          // erneut druecken = fertig
        h.KeyUp(RCtrl, 5080);
        Assert.Equal(new[] { "start", "cancel", "start-freihand", "finish" }, log);
    }

    [Fact]
    public void Escape_cancels_hands_free()
    {
        var (h, log) = Make();
        h.KeyDown(RCtrl, 0); h.KeyUp(RCtrl, 100);
        h.KeyDown(RCtrl, 250); h.KeyUp(RCtrl, 330);
        h.KeyDown(Esc, 3000);
        Assert.Equal(new[] { "start", "cancel", "start-freihand", "cancel" }, log);
    }

    [Fact]
    public void Slow_second_tap_is_a_normal_new_press()
    {
        var (h, log) = Make();
        h.KeyDown(RCtrl, 0); h.KeyUp(RCtrl, 100);
        h.KeyDown(RCtrl, 1500); h.KeyUp(RCtrl, 2200);
        Assert.Equal(new[] { "start", "cancel", "start", "finish" }, log);
    }

    [Fact]
    public void Double_tap_disabled_means_no_hands_free()
    {
        var (h, log) = Make(doubleTap: false);
        h.KeyDown(RCtrl, 0); h.KeyUp(RCtrl, 100);
        h.KeyDown(RCtrl, 250); h.KeyUp(RCtrl, 330);
        Assert.Equal(new[] { "start", "cancel", "start", "cancel" }, log);
    }

    // --- Einstellungen aendern, ohne den Automaten auszutauschen (Bug 2026-10-06: 5 Minuten Diktat verloren) ---

    [Fact]
    public void Configure_while_hands_free_waits_until_idle()
    {
        var (h, log) = Make();
        h.KeyDown(RCtrl, 0); h.KeyUp(RCtrl, 100);
        h.KeyDown(RCtrl, 250); h.KeyUp(RCtrl, 330);       // freihaendig laeuft
        h.Configure(HotkeyChoice.RechteStrg, doubleTapHandsFree: true); // z. B. Einstellungen gespeichert
        h.KeyDown(RCtrl, 300_000); h.KeyUp(RCtrl, 300_050); // nach 5 Minuten beenden
        Assert.Equal(new[] { "start", "cancel", "start-freihand", "finish" }, log);
    }

    [Fact]
    public void Configure_new_hotkey_applies_after_current_dictation()
    {
        var (h, log) = Make();
        h.KeyDown(RCtrl, 0);
        h.Configure(HotkeyChoice.F8, doubleTapHandsFree: true);
        h.KeyUp(RCtrl, 600);                                 // laufendes Diktat endet normal
        h.KeyDown(RCtrl, 1000); h.KeyUp(RCtrl, 1600);        // alte Taste zaehlt nicht mehr
        h.KeyDown(F8, 2000); h.KeyUp(F8, 2600);              // neue Taste
        Assert.Equal(new[] { "start", "finish", "start", "finish" }, log);
    }

    // --- andere Hotkeys ---

    [Fact]
    public void Function_key_works_as_hotkey()
    {
        var (h, log) = Make(HotkeyChoice.F8);
        h.KeyDown(RCtrl, 0); h.KeyUp(RCtrl, 600);        // rechte Strg ist jetzt egal
        h.KeyDown(F8, 1000); h.KeyUp(F8, 1600);
        Assert.Equal(new[] { "start", "finish" }, log);
    }

    [Fact]
    public void Ctrl_win_combo_needs_both_keys_in_any_order()
    {
        var (h, log) = Make(HotkeyChoice.StrgWin);
        h.KeyDown(LWin, 0);
        Assert.Empty(log);
        h.KeyDown(LCtrl, 50);                            // jetzt beide gedrueckt
        h.KeyUp(LWin, 700);                              // eine loslassen beendet
        h.KeyUp(LCtrl, 720);
        Assert.Equal(new[] { "start", "finish" }, log);
    }
}
