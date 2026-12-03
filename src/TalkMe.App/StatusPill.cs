using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace TalkMe.App;

/// <summary>
/// TalkMe-Button wie bei Wispr Flow: eine winzige, immer sichtbare Kapsel am linken Bildschirmrand (Mitte), ohne Text.
/// Immer Balken: Ruhe = kleine atmende Balken, Aufnahme = Balken folgen dem Pegel der Stimme (auf/ab, lauter = laenger), Erkennung = laufende Welle.
/// Seit 0.4.3: um zwei Drittel groesser und um 90 Grad gedreht (hochkant am linken Rand, Balken waagerecht).
/// Texte (Meldungen) gehen ueber <see cref="Notice"/> an die Sprechblase der Tray-App. Klick oeffnet die Einstellungen.
/// Gezeichnet als Fenster mit pixelgenauer Transparenz (weiche Kanten), nimmt nie den Fokus (sonst landet der Text nicht im Zielfenster).
/// Alle Methoden ausser <see cref="SetLevel"/> nur aus dem UI-Thread aufrufen.
/// </summary>
internal sealed class StatusPill : Form
{
    private const int WS_EX_NOACTIVATE = 0x08000000, WS_EX_TOOLWINDOW = 0x80, WS_EX_TOPMOST = 0x8, WS_EX_LAYERED = 0x80000;
    private const int MarginLeft = 4, BarCount = 15;

    private enum Mode { Idle, Recording, Processing }

    private readonly System.Windows.Forms.Timer _anim = new() { Interval = 33 };
    private Mode _mode = Mode.Idle;
    private bool _handsFree;
    private bool _alwaysVisible = true;
    private bool _hover;
    private float _w = 50, _h = 13;          // aktuelle (animierte) Groesse vor dem Drehen (waagerecht gedacht)
    private volatile float _level;            // 0..1, vom Aufnahme-Thread
    private float _shown;                     // geglaetteter Pegel
    private readonly float[] _bars = new float[BarCount];
    private readonly Random _rnd = new();
    private readonly long _t0 = Environment.TickCount64;

    /// <summary>Klick auf den Button.</summary>
    public event Action? Clicked;
    /// <summary>Text, der nicht im Button steht (Meldung/Fortschritt); die Tray-App zeigt ihn als Sprechblase.</summary>
    public event Action<string>? Notice;

    public StatusPill()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        _anim.Tick += (_, _) => Tick();
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW | WS_EX_TOPMOST | WS_EX_LAYERED;
            return cp;
        }
    }

    public bool AlwaysVisible
    {
        get => _alwaysVisible;
        set { _alwaysVisible = value; if (_mode == Mode.Idle) Idle(); }
    }

    /// <summary>Lautstaerke der Stimme (RMS); darf aus dem Aufnahme-Thread kommen.</summary>
    public void SetLevel(float rms) => _level = Math.Clamp(MathF.Sqrt(rms * 12f), 0f, 1f);

    /// <summary>Zustand bis zum naechsten Aufruf: "●…" = Aufnahme, "…erkenne"/"sichere" = Erkennung, sonst nur Text als Meldung.</summary>
    public void ShowState(string text)
    {
        if (text.StartsWith('●')) { _mode = Mode.Recording; _handsFree = text.Contains("Freihändig"); }
        else if (text.Contains("erkenne") || text.Contains("sichere")) { _mode = Mode.Processing; _handsFree = false; }
        else { Notice?.Invoke(text); return; }
        Show_();
    }

    /// <summary>Kurze Meldung als Sprechblase; der Button selbst bleibt unveraendert.</summary>
    public void Flash(string text) => Notice?.Invoke(text);

    /// <summary>Ruhezustand: Punkte am Rand oder ganz weg.</summary>
    public void Idle()
    {
        _mode = Mode.Idle;
        _handsFree = false;
        _level = 0;
        if (_alwaysVisible) Show_();
        else { _anim.Stop(); Hide(); }
    }

    private void Show_()
    {
        if (!Visible) Show();
        if (!_anim.Enabled) _anim.Start();
        Tick();
    }

    // ---------- Maus ----------

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button == MouseButtons.Left) Clicked?.Invoke();
    }

    // ---------- Animation ----------

    private (float W, float H) Target() => _mode switch
    {
        // Seit 0.4.3 um zwei Drittel groesser (x5/3) und nach dem Zeichnen um 90 Grad gedreht (steht am linken Rand).
        Mode.Recording => (73, 37),
        Mode.Processing => (60, 23),
        _ => _hover ? (63, 20) : (50, 13),
    };

    private void Tick()
    {
        var (tw, th) = Target();
        _w += (tw - _w) * 0.3f;
        _h += (th - _h) * 0.3f;
        if (Math.Abs(tw - _w) < 0.3f) _w = tw;
        if (Math.Abs(th - _h) < 0.3f) _h = th;

        _shown += (_level - _shown) * 0.5f;
        double t = (Environment.TickCount64 - _t0) / 1000.0;
        for (int i = 0; i < _bars.Length; i++)
        {
            // Immer Balken (keine Punkte): Ruhe = kleine, langsam atmende Balken, Erkennung = laufende Welle, Aufnahme = Pegel der Stimme.
            float target = _mode == Mode.Processing
                ? (float)(0.25 + 0.2 * Math.Sin(t * 5 - i * 0.8) + 0.08 * Math.Sin(t * 8.3 + i * 1.9))
                : (float)(0.09 + 0.06 * Math.Sin(t * 1.6 + i * 0.9) + 0.04 * Math.Sin(t * 2.7 - i * 1.7));
            if (_mode == Mode.Recording)
            {
                // Jeder Strich schwingt anders; der Pegel bestimmt die Hoehe, die Mitte ist etwas hoeher (Welle).
                // Zwei Schwingungen je Strich mit eigener Frequenz: sieht lebendig und unregelmaessig aus statt wie eine glatte Welle.
                double wob = 0.5 + 0.3 * Math.Sin(t * (5.0 + (i * 7 % 11) * 0.9) + i * 1.3) + 0.2 * Math.Sin(t * (11.0 + (i * 5 % 7) * 1.4) - i * 0.7);
                float shape = 1f - Math.Abs(i - (_bars.Length - 1) / 2f) / _bars.Length * 0.9f;
                target = _shown * (float)(0.35 + 0.65 * wob) * shape + (float)(_rnd.NextDouble() * 0.06) * _shown;
            }
            _bars[i] += (target - _bars[i]) * 0.55f;
        }
        Render(t);
    }

    private void Render(double t)
    {
        int w = Math.Max(27, (int)Math.Round(_w)), h = Math.Max(10, (int)Math.Round(_h));
        using var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            using (var path = Capsule(new RectangleF(0.5f, 0.5f, w - 1, h - 1)))
            {
                bool rec = _mode == Mode.Recording;
                using var fill = new SolidBrush(Color.FromArgb(_mode == Mode.Idle && !_hover ? 205 : 235, 20, 20, 24));
                g.FillPath(fill, path);
                var edgeColor = rec ? (_handsFree ? Color.FromArgb(170, 110, 170, 255) : Color.FromArgb(150, 255, 90, 90)) : Color.FromArgb(60, 255, 255, 255);
                using var edge = new Pen(edgeColor, 1f);
                g.DrawPath(edge, path);
            }
            DrawBars(g, w, h, t);
        }
        bmp.RotateFlip(RotateFlipType.Rotate90FlipNone); // quer: hochkant am linken Rand
        Present(bmp, h, w);
    }

    /// <summary>Immer dieselben Striche: in Ruhe runde Punkte, bei Stimme wachsen sie zu senkrechten Linien.</summary>
    private void DrawBars(Graphics g, int w, int h, double t)
    {
        bool rec = _mode == Mode.Recording;
        int n = rec ? BarCount : 9;
        float bw = 2.3f, gap = 4.4f;
        float x0 = w / 2f - ((n - 1) * gap + bw) / 2f, cy = h / 2f;
        float maxH = h - 8;
        int off = (BarCount - n) / 2;
        for (int i = 0; i < n; i++)
        {
            float bh = Math.Max(bw * 1.8f, bw + _bars[off + i] * (maxH - bw)); // nie ein Punkt, mindestens ein kurzer Balken
            float alpha = _mode == Mode.Processing ? (float)(0.35 + 0.65 * (0.5 + 0.5 * Math.Sin(t * 6 - i * 0.9)))
                : _mode == Mode.Idle ? (_hover ? 1f : 0.6f) : 0.55f + 0.45f * Math.Min(1f, _bars[off + i] * 1.6f); // je lauter der Strich, desto heller
            using var b = new SolidBrush(Color.FromArgb((int)(255 * alpha), 255, 255, 255));
            using var p = Capsule(new RectangleF(x0 + i * gap, cy - bh / 2f, bw, bh));
            g.FillPath(b, p);
        }
    }

    private static GraphicsPath Capsule(RectangleF r)
    {
        var p = new GraphicsPath();
        float d = Math.Min(r.Height, r.Width);
        p.AddArc(r.X, r.Y, d, d, 90, 180);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 180);
        p.CloseFigure();
        return p;
    }

    // ---------- Fenster mit pixelgenauer Transparenz ----------

    private void Present(Bitmap bmp, int w, int h)
    {
        if (!IsHandleCreated) return;
        var wa = Screen.PrimaryScreen!.WorkingArea;
        var dst = new POINT { X = wa.Left + MarginLeft, Y = wa.Top + (wa.Height - h) / 2 }; // linker Rand, vertikal mittig
        var size = new SIZE { cx = w, cy = h };
        var src = new POINT();
        var blend = new BLENDFUNCTION { BlendOp = 0, BlendFlags = 0, SourceConstantAlpha = 255, AlphaFormat = 1 };
        IntPtr screenDc = GetDC(IntPtr.Zero), memDc = CreateCompatibleDC(screenDc), hBmp = IntPtr.Zero, old = IntPtr.Zero;
        try
        {
            hBmp = bmp.GetHbitmap(Color.FromArgb(0));
            old = SelectObject(memDc, hBmp);
            UpdateLayeredWindow(Handle, screenDc, ref dst, ref size, memDc, ref src, 0, ref blend, 2);
        }
        finally
        {
            ReleaseDC(IntPtr.Zero, screenDc);
            if (hBmp != IntPtr.Zero) { SelectObject(memDc, old); DeleteObject(hBmp); }
            DeleteDC(memDc);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _anim.Dispose();
        base.Dispose(disposing);
    }

    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct SIZE { public int cx, cy; }
    [StructLayout(LayoutKind.Sequential, Pack = 1)] private struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize, IntPtr hdcSrc, ref POINT pptSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);
    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr hDC);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr hDC);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr hDC, IntPtr h);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr h);
}
