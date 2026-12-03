namespace TalkMe.Asr;

/// <summary>
/// Haelt das Sprachmodell im RAM, solange es gebraucht wird, und entlaedt es nach Leerlauf (spart ~700 MB).
/// Beim naechsten Diktat laedt <see cref="Preload"/> es im Hintergrund, waehrend der Nutzer noch spricht.
/// </summary>
public sealed class ModelHost : IDisposable
{
    private readonly Func<Transcriber> _factory;
    private TimeSpan _idle;
    private readonly object _lock = new();
    private readonly Timer _timer;
    private Transcriber? _t;
    private DateTime _lastUse = DateTime.UtcNow;

    public ModelHost(Func<Transcriber> factory, TimeSpan idleUnload)
    {
        _factory = factory;
        _idle = idleUnload;
        _timer = new Timer(_ => UnloadIfIdle(), null, TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(15));
    }

    public bool IsLoaded { get { lock (_lock) return _t != null; } }

    /// <summary>Leerlaufzeit bis zum Entladen; TimeSpan.Zero = nie entladen. Darf jederzeit geaendert werden.</summary>
    public TimeSpan IdleUnload
    {
        get { lock (_lock) return _idle; }
        set { lock (_lock) _idle = value; }
    }

    public void Preload() => Task.Run(() => Use(_ => 0));

    /// <summary>Fuehrt eine Erkennung aus (laedt das Modell bei Bedarf). Serialisiert alle Aufrufe.</summary>
    public T Use<T>(Func<Transcriber, T> work)
    {
        lock (_lock)
        {
            _t ??= _factory();
            _lastUse = DateTime.UtcNow;
            try { return work(_t); }
            finally { _lastUse = DateTime.UtcNow; }
        }
    }

    private void UnloadIfIdle()
    {
        if (!Monitor.TryEnter(_lock)) return; // gerade in Benutzung
        try
        {
            if (_t != null && _idle > TimeSpan.Zero && DateTime.UtcNow - _lastUse > _idle)
            {
                _t.Dispose();
                _t = null;
                GC.Collect();
            }
        }
        finally { Monitor.Exit(_lock); }
    }

    public void Dispose()
    {
        _timer.Dispose();
        lock (_lock) { _t?.Dispose(); _t = null; }
    }
}
