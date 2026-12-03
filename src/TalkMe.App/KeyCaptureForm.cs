using System.Runtime.InteropServices;

namespace TalkMe.App;

/// <summary>
/// Kleiner Dialog "Taste antippen": wartet auf die naechste gedrueckte Taste (auch Strg/Alt/Umschalt, links und rechts getrennt)
/// und gibt ihren Virtual-Key-Code samt Namen zurueck. Fragt nur ab, solange der Dialog offen ist; speichert nur diese eine Taste.
/// Esc bricht ab (und kann deshalb nicht als Diktat-Taste gewaehlt werden).
/// </summary>
internal sealed class KeyCaptureForm : Form
{
    public int Vk { get; private set; }
    public string KeyName { get; private set; } = "";

    private readonly System.Windows.Forms.Timer _poll = new() { Interval = 25 };
    private readonly Label _hint = new() { AutoSize = true, MaximumSize = new Size(380, 0) };
    private readonly HashSet<int> _heldAtStart = new();

    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int vk);

    public KeyCaptureForm()
    {
        Text = "Taste wählen";
        Font = new Font("Segoe UI", 10f);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(16);
        _hint.Text = "Tippe jetzt die Taste an, mit der du diktieren möchtest (zum Beispiel rechte Strg, Alt Gr, eine F-Taste oder eine Zusatztaste deiner Tastatur).\n\nEsc = abbrechen.\n\nBuchstaben-, Zahlen- und Leertaste tippen weiterhin ihr Zeichen; besser sind Sondertasten.";
        Controls.Add(_hint);
        // Beim Oeffnen schon gedrueckte Tasten (z. B. Enter vom Klick) zaehlen erst nach dem Loslassen.
        for (int vk = 8; vk <= 254; vk++) if (IsDown(vk)) _heldAtStart.Add(vk);
        _poll.Tick += (_, _) => Poll();
        Shown += (_, _) => _poll.Start();
        FormClosed += (_, _) => _poll.Dispose();
    }

    private static bool IsDown(int vk) => (GetAsyncKeyState(vk) & 0x8000) != 0;

    private void Poll()
    {
        _heldAtStart.RemoveWhere(vk => !IsDown(vk));
        var pressed = new List<int>();
        for (int vk = 8; vk <= 254; vk++)
        {
            if (vk is 0x10 or 0x11 or 0x12) continue; // allgemeine Strg/Umschalt/Alt: wir wollen links/rechts getrennt (0xA0-0xA5)
            if (!_heldAtStart.Contains(vk) && IsDown(vk)) pressed.Add(vk);
        }
        if (pressed.Count == 0) return;
        if (pressed.Contains(0x1B)) { DialogResult = DialogResult.Cancel; return; }
        // Alt Gr meldet Windows als linke Strg + rechte Alt: dann zaehlt nur rechte Alt.
        int pick = pressed.Contains(0xA5) ? 0xA5 : pressed[0];
        Vk = pick;
        KeyName = NameOf(pick);
        DialogResult = DialogResult.OK;
    }

    public static string NameOf(int vk) => vk switch
    {
        0xA0 => "Linke Umschalt", 0xA1 => "Rechte Umschalt", 0xA2 => "Linke Strg", 0xA3 => "Rechte Strg",
        0xA4 => "Linke Alt", 0xA5 => "Rechte Alt (AltGr)", 0x5B => "Linke Windows", 0x5C => "Rechte Windows", 0x5D => "Menütaste",
        0x14 => "Feststelltaste", 0x13 => "Pause", 0x91 => "Rollen", 0x2C => "Druck", 0x2D => "Einfg", 0x2E => "Entf",
        0x24 => "Pos1", 0x23 => "Ende", 0x21 => "Bild auf", 0x22 => "Bild ab", 0x20 => "Leertaste", 0x09 => "Tab", 0x0D => "Enter",
        >= 0x70 and <= 0x87 => "F" + (vk - 0x6F),
        >= 0xA6 and <= 0xB7 => "Sondertaste " + vk, // Browser-/Medientasten
        _ => ((Keys)vk).ToString(),
    };
}
