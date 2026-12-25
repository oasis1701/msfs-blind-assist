using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.SimConnect;
using MSFSBlindAssist.Utils.Logging;

namespace MSFSBlindAssist.Aircraft.Citation680;

/// <summary>
/// Speaks the autopilot's FMA changes. The data is the WT autopilot's own fma_data on the MFD view,
/// polled about four times a second by the definition's one MFD client ([C680-4], DBG-9: no socket
/// of its own), which pushes the agent's rows here on the UI thread whenever they change. A 100 ms
/// UI timer feeds the latest reading to <see cref="C680FmaAnnouncer"/> (baseline-first, 300 ms
/// settle) and speaks through the non-interrupting announce, as the Fenix, PMDG 737 and 757 FMA
/// announcers do. The Ctrl+M row "FMA Changes" mutes it. When the page has no FMA (another WT
/// version, the MFD reloading) it says nothing and logs the reason once.
/// </summary>
public sealed class C680FmaMonitor : IDisposable
{
    private readonly ScreenReaderAnnouncer _announcer;
    private readonly CoherentDisplayClient _client;
    private readonly Func<bool> _isMuted;
    private readonly C680FmaFeed _feed = new(message => Log.Warn("C680", message));
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 100 };
    private readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();
    private bool _disposed;

    /// <summary>Created on the UI thread, with the client already started.</summary>
    public C680FmaMonitor(ScreenReaderAnnouncer announcer, CoherentDisplayClient client, Func<bool> isMuted)
    {
        _announcer = announcer;
        _client = client;
        _isMuted = isMuted;
        _client.RowsUpdated += OnRows;
        // A client created before the monitor (a reader called before Start) has already pushed its
        // rows, and pushes again only on a change: take what it holds now, or the FMA reads "not
        // available" until a change, and that change becomes the silent baseline.
        if (_client.CurrentRows is { Count: > 0 } held) _feed.Rows(held);
        _timer.Tick += (_, _) => Tick();
        _timer.Start();
    }

    /// <summary>The whole FMA as the readable row and the Ctrl+P window show it.</summary>
    public string StateLine => _feed.StateLine;

    /// <summary>The FMA is being read (a baseline is held): its line speaks the modes.</summary>
    public bool IsReading => _feed.IsReading;

    /// <summary>The FMA one row per slot, for the Ctrl+P window.</summary>
    public IReadOnlyList<string> StateRows => _feed.StateRows;

    /// <summary>The settled FMA reading the line speaks from, or null while it is not read.</summary>
    public C680FmaReading? Reading => _feed.Reading;

    /// <summary>A mode button pressed in the Ctrl+P window (see <see cref="C680FmaAnnouncer.NotePress"/>).</summary>
    public void NotePress(string label, bool turnedOn = false) => _feed.NotePress(label, _clock.ElapsedMilliseconds, turnedOn);

    /// <summary>A noted press the reader never read (see <see cref="C680FmaAnnouncer.ForgetPress"/>).</summary>
    public void ForgetPress(string label) => _feed.ForgetPress(label);

    private void OnRows(List<string> rows)
    {
        if (!_disposed) _feed.Rows(rows);
    }

    private void Tick()
    {
        if (_disposed) return;
        if (_feed.Sample(_client.IsConnected, _clock.ElapsedMilliseconds, _isMuted()) is { } line) _announcer.Announce(line);
        // The settled reading moved (or became read, or unread): what the mode buttons show follows it. On the UI thread.
        var reading = _feed.Reading;
        if (!Equals(reading, _lastReading)) { _lastReading = reading; ReadingChanged?.Invoke(); }
    }

    private C680FmaReading? _lastReading;

    /// <summary>Raised on the UI thread when the settled reading (<see cref="Reading"/>) changes.</summary>
    public event Action? ReadingChanged;

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _timer.Stop();
        _timer.Dispose();
        _client.RowsUpdated -= OnRows;
    }
}

/// <summary>
/// The monitor's logic without its timer and socket: takes the agent's rows, turns them into a reading,
/// logs once each thing it cannot name, and samples the announcer. Pure apart from the log callback.
/// </summary>
internal sealed class C680FmaFeed
{
    private readonly Action<string> _log;
    private readonly HashSet<string> _logged = new(StringComparer.Ordinal);
    private readonly C680FmaAnnouncer _fma = new();
    private C680FmaReading? _latest;
    private string _session = "";

    public C680FmaFeed(Action<string> log) => _log = log;

    public string StateLine => _fma.Current is { } r ? C680FmaSpeech.Line(r) : "FMA not available";

    public bool IsReading => _fma.Current is not null;

    public C680FmaReading? Reading => _fma.Current;

    public IReadOnlyList<string> StateRows => _fma.Current is { } r ? C680FmaSpeech.Rows(r) : new[] { "FMA not available" };

    public void NotePress(string label, long nowMs, bool turnedOn = false) => _fma.NotePress(label, nowMs, turnedOn);

    public void ForgetPress(string label) => _fma.ForgetPress(label);

    public void Rows(IReadOnlyList<string> rows)
    {
        var data = C680FmaData.Parse(rows, out var unavailable);
        if (data is null)
        {
            _latest = null;
            LogOnce("unavailable:" + unavailable, $"C680 FMA not readable on the MFD view: {unavailable}. The FMA is not announced until it is.");
            return;
        }
        if (!data.AtAvailable) LogOnce("at", "C680 FMA: the autothrottle's FMA data (g3000_at_fma_data) is not on the MFD bus; its modes are not announced.");
        foreach (var mode in new[] { data.LateralActive, data.LateralArmed, data.VerticalActive, data.VerticalArmed, data.VerticalApproachArmed })
            if (Unnamed(mode) && !C680FmaText.Abbreviation.ContainsKey(mode))
                LogOnce("mode:" + mode, $"C680 FMA: autopilot mode {mode} has no name on the page; it is spoken as the number.");
        // Without these names VNAV's V and an armed PATH are never drawn in the reading.
        if (Unnamed(data.VnavState)) LogOnce("vnav:" + data.VnavState, $"C680 FMA: VNAV state {data.VnavState} has no name on the page (FmaVNavState); VNAV's V is not announced.");
        if (Unnamed(data.VnavPathMode)) LogOnce("path:" + data.VnavPathMode, $"C680 FMA: VNAV path mode {data.VnavPathMode} has no name on the page (VNavPathMode); PATH armed is not announced.");
        _session = data.Session;
        _latest = C680FmaText.Read(data);
    }

    /// <summary>The text to speak now, or null; an unconnected client reads as no FMA.</summary>
    public string? Sample(bool connected, long nowMs, bool muted)
    {
        return _fma.Sample(connected ? _latest : null, _session, nowMs, muted);
    }

    private static bool Unnamed(string name) => name.StartsWith('#');

    private void LogOnce(string key, string message)
    {
        if (_logged.Add(key)) _log(message);
    }
}
