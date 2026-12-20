using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Aircraft.Citation680;

/// <summary>
/// Polls the pilot PFD's CAS once a second over its own Coherent client and speaks what changed: each newly posted
/// message, then each cleared one, as "Caution: FUEL IMBALANCE" / "Caution cleared: …". The agent reads the PFD's own
/// CAS system, so every active message is read (the screen shows 12, 11 split; a message scrolled out of view is still
/// on the CAS), each keyed by its alert ([C680-51]): a side change is one line, and a message an inhibit hides is
/// neither cleared nor re-posted (<see cref="C680CasTracker"/>). Baseline-first (the first successful read and the first
/// after a power loss say only their warnings and cautions, once; a reconnect keeps the baseline, so it never re-reads
/// the list), queued (never interrupts a callout), gated by the Ctrl+E switch and by the four Ctrl+M severity rows.
/// Created on the UI thread: the client marshals RowsUpdated there.
/// </summary>
public sealed class C680CasMonitor : IDisposable
{
    private readonly ScreenReaderAnnouncer _announcer;
    private readonly Func<string, bool> _isClassMuted;
    private CoherentDisplayClient? _client;
    private List<C680CasMessage> _shown = new();
    private readonly C680CasTracker _tracker = new();
    private bool _baselined;

    public C680CasMonitor(ScreenReaderAnnouncer announcer, Func<string, bool> isClassMuted, Func<bool?>? avionicsPowered = null)
    {
        _announcer = announcer;
        _isClassMuted = isClassMuted;
        _avionicsPowered = avionicsPowered;
    }

    /// <summary>The Ctrl+E switch. On by default.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>The messages the PFD shows (scrolled out of view included), as (severity, text).</summary>
    public IReadOnlyList<(string cls, string text)> Current => _shown.Select(m => (m.Cls, m.Text)).ToList();

    /// <summary>The messages the PFD shows, with their key and acknowledged state.</summary>
    public IReadOnlyList<C680CasMessage> Shown => _shown;

    /// <summary>The list has been read and the PFD is connected: a message posted now will be spoken (a fire light leaves its fire to it, [C680-47]).</summary>
    public bool IsReading => _baselined && !_unavailable && _client?.IsConnected == true;

    /// <summary>The PFD is connected and its list is about to be read: the first read, or the one after a power loss.
    /// A light paired with a CAS message waits for it; a CAS that cannot be read (never connected, lost, or its
    /// severities unnamed) never makes it wait.</summary>
    public bool AwaitingFirstRead => _client?.IsConnected == true && !_unavailable && (!_baselined || _rebaselineAfterPowerLoss);

    // The last read said the CAS system's severities cannot be named (C680CasSnapshot.Unavailable): nothing is spoken
    // from it, and the lights the CAS would say speak themselves ([C680-47]).
    private bool _unavailable;

    /// <summary>Raised on the UI thread after every change to the list.</summary>
    public event Action? Changed;

    public void Start()
    {
        if (_client != null) return;
        _client = new CoherentDisplayClient("WTG3000_PFD_1", 1000, "coherent-c680-cas-agent.js");
        _client.RowsUpdated += OnRows;
        _client.Start();
    }

    private void OnRows(List<string> rows) => Process(C680CasDiff.Parse(rows));

    /// <summary>One read of the CAS: the baseline, or what changed since the last.</summary>
    internal void Process(C680CasSnapshot snap)
    {
        _unavailable = snap.Unavailable;
        if (snap.Unavailable) return;   // the known list stays as it was: nothing was read
        var shown = snap.Shown.ToList();
        // After a power loss the list the displays bring back is a new baseline, as at first power-up: its messages are
        // the state the aircraft woke in, not news (live 2026-12-09: six lines at battery on).
        if (_rebaselineAfterPowerLoss || !_baselined)
        {
            _shown = shown;
            _tracker.Accept(snap);
            if (!_rebaselineAfterPowerLoss || shown.Count > 0) { _rebaselineAfterPowerLoss = false; SpeakBaseline(shown); }
            _baselined = true;
            Changed?.Invoke();
            return;
        }
        var changes = _tracker.Step(snap);
        _shown = shown;
        if (Enabled)
        {
            var cleared = changes.Where(c => !c.Posted).Select(c => c.Message).ToList();
            foreach (var p in changes.Where(c => c.Posted)) Say(p.Message, posted: true);
            // The whole list gone at once is either every message clearing or the displays losing power (battery off:
            // five "cleared" lines, live check 2026-12-06). Held until the avionics power row has had its delivery.
            if (snap.Messages.Count == 0 && cleared.Count > 1 && _avionicsPowered != null) HoldWholeListClear(cleared);
            else foreach (var c in cleared) Say(c, posted: false);
        }
        Changed?.Invoke();
    }

    private void Say(C680CasMessage m, bool posted)
    {
        if (!_isClassMuted(m.Cls)) _announcer.Announce(C680CasDiff.Phrase(m.Cls, m.Text, posted));
    }

    /// <summary>A baseline's warnings and cautions, said once as posts (<see cref="C680CasDiff.BaselineAlerts"/>): the
    /// list's other lines are the state the aircraft woke in, never news.</summary>
    private void SpeakBaseline(List<C680CasMessage> baseline)
    {
        if (!Enabled) return;
        foreach (var p in C680CasDiff.BaselineAlerts(baseline)) Say(p, posted: true);
    }

    /// <summary>How long a whole-list clear waits for the avionics power row: one batch (1 Hz) and a margin.</summary>
    internal const int PowerLossWaitMs = 1500;

    private readonly Func<bool?>? _avionicsPowered;

    /// <summary>A whole-list clear: said after <see cref="PowerLossWaitMs"/> unless the avionics have lost power by then, or
    /// the messages are back (a flicker); a clear the displays caused is no change on the aircraft (CORE-7).</summary>
    private void HoldWholeListClear(List<C680CasMessage> cleared)
    {
        var t = new System.Windows.Forms.Timer { Interval = PowerLossWaitMs };
        t.Tick += (_, _) =>
        {
            t.Stop(); t.Dispose();
            if (_client == null) return;
            if (!SpeaksClear(_avionicsPowered!())) { if (_shown.Count == 0) _rebaselineAfterPowerLoss = true; return; }
            if (Enabled) foreach (var c in cleared.Where(c => _shown.All(s => s.Key != c.Key))) Say(c, posted: false);
        };
        t.Start();
    }

    private bool _rebaselineAfterPowerLoss;

    /// <summary>Whether a held whole-list clear is said: not when the avionics read unpowered. Pure.</summary>
    internal static bool SpeaksClear(bool? avionicsPowered) => avionicsPowered != false;

    public List<string> Lines() => C680CasDiff.Lines(_shown);

    /// <summary>
    /// Runs <paramref name="expression"/> on the pilot PFD's view over this monitor's socket, the one the view allows
    /// ([C680-4]); "" when not connected or on failure. Shift+5's speed bands are read this way, and the pilot PFD
    /// touchscreen window's Display stop reads the rest of the PFD screen this way.
    /// </summary>
    public async Task<string> InvokeAsync(string expression)
    {
        if (_client is not { IsConnected: true } client) return "";
        try { return await client.InvokeAsync(expression); }
        catch (Exception) { return ""; }
    }

    public void Dispose()
    {
        if (_client != null) { _client.RowsUpdated -= OnRows; _client.Dispose(); _client = null; }
    }
}
