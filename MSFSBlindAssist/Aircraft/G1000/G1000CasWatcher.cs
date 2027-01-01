using System.Linq;
using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.SimConnect;
using MSFSBlindAssist.Utils.Logging;

namespace MSFSBlindAssist.Aircraft.G1000;

/// <summary>
/// The always-on CAS and FMA watcher, for every aircraft on the stock G1000.
///
/// The PFD window is where a pilot READS the display; this is what tells them to look. It
/// runs whether or not that window is open, because a caution appearing is not something
/// you should have to be already watching for. On these aeroplanes the CAS window is the
/// ONLY place most failures are announced at all: the DA40 has four physical annunciator
/// lamps and the C172 none, and everything else the AFM calls an annunciation is drawn on
/// the G1000.
///
/// BASELINE-FIRST, like every other MSFSBA monitor. The first scrape after connecting is
/// absorbed silently: reconnecting mid-flight must not re-read every message that was
/// already standing.
///
/// ONE INSPECTOR SOCKET PER VIEW, so this client and the PFD window cannot both hold
/// AS1000_PFD. The window therefore takes the socket — but it FEEDS THIS DETECTOR with
/// the rows it reads rather than silencing it: an open window does not mean the pilot is
/// on the CAS block when a caution arrives. One detector, two sources, and the
/// known-message set carries across the handover in both directions so nothing is
/// announced twice.
///
/// A DARK SCREEN IS NOT A CLEARED MESSAGE. With the master off the G1000 draws nothing and
/// its CAS list is empty, which would read as every standing message clearing at once. The
/// agent says when the screen is unpowered (<see cref="IsDisplayDark"/>), and the watcher
/// then forgets what it knew and says nothing, WITHOUT dropping back to an unspoken baseline: when the power comes back,
/// every message the G1000 raises is new, and is spoken, which is how a pilot hears the
/// aeroplane come alive.
/// </summary>
internal sealed class G1000CasWatcher
{
    private readonly string _logCategory;
    private readonly Func<bool> _quiet;
    private readonly Action<List<string>>? _onRows;
    private readonly Func<bool>? _turnAlertOn;
    private readonly G1000TurnAlert _turn = new();

    private CoherentDisplayClient? _client;
    private ScreenReaderAnnouncer? _announcer;

    private System.Windows.Forms.Timer? _watchdog;
    private bool _sawRows;

    private readonly CasClearDebounce _debounce = new();
    /// <summary>The clock the clear debounce reads; the suite steps it past the hold.</summary>
    internal Func<DateTime> Now = () => DateTime.UtcNow;
    private string _lastFma = "";
    private string _lastNavSource = "";
    private DateTime _softkeyPressAt = DateTime.MinValue;
    private bool _baselined;

    /// <summary>
    /// How long after a PFD window softkey press a navigation source change is the press's own.
    /// The window reads it back 300 ms after the last press of a burst; this outlasts that plus
    /// a 1.5 s poll.
    /// </summary>
    internal const int SoftkeyQuietMs = 3000;

    // What the last scrape showed, for Alt+E (CurrentLines): in the display's order,
    // which the known SET does not keep, and replaced whole so the UI thread reads a finished list.
    private volatile IReadOnlyList<string> _current = Array.Empty<string>();
    private volatile bool _currentRead;
    private volatile bool _currentDark;

    private volatile bool _suspended;
    private Func<string, Task<string>>? _lender;

    /// <param name="logCategory">The aircraft's debug.log category.</param>
    /// <param name="quiet">True while the aircraft's own post-load quiet period runs: every scrape
    /// then only records (the G1000 restarts on a flight load and raises its start-up messages).</param>
    /// <param name="onRows">Every scrape, before anything is announced (the DA40's display units).</param>
    /// <param name="turnAlert">Whether a turn coming up is said now (<see cref="G1000TurnAlert"/>): the aircraft's
    /// Ctrl+M row and whether it is in the air. Null for never.</param>
    public G1000CasWatcher(string logCategory, Func<bool> quiet, Action<List<string>>? onRows = null, Func<bool>? turnAlert = null)
    {
        _turnAlertOn = turnAlert;
        _logCategory = logCategory;
        _quiet = quiet;
        _onRows = onRows;
    }

    public bool IsRunning => _client != null;

    /// <summary>
    /// How many times the FMA's modes have changed since the baseline, and when rows last
    /// arrived. A mode press the GFC 700 refuses changes nothing on the FMA, so the aircraft
    /// compares the count across its press to say so, and trusts the answer only while rows are
    /// fresh.
    /// </summary>
    public int FmaChanges { get; private set; }

    /// <summary>The FMA as last read ("" before the first read and on a dark screen).</summary>
    public string CurrentFma => _lastFma;

    /// <summary>
    /// Raised after every read, once <see cref="CurrentFma"/> and <see cref="LastRowsAt"/> are its
    /// own: the DA40's GFC 700 panel relabels its mode buttons from the FMA here, since a press's
    /// own row arrives before the FMA is next read. UI thread, as the rows are.
    /// </summary>
    public event Action? RowsRead;
    public DateTime LastRowsAt { get; private set; } = DateTime.MinValue;

    /// <summary>
    /// The PFD window's own rows, fed in while it holds the socket. Same detector, so a
    /// message seen through the window is not announced again when the monitor resumes.
    /// </summary>
    public void ProcessRows(List<string> rows) => OnRows(rows);

    /// <summary>
    /// Read the PFD once now, over whichever socket is live (<see cref="InvokeAsync"/>), and
    /// process the rows as a poll's. For a press check that must not wait for the next 1.5 s
    /// poll: one read costs ~2 ms in the page and ~12 ms round trip (measured 2026-10-27).
    /// False when nothing could be read. Call it on the UI thread, as the poll's rows are.
    /// </summary>
    public async Task<bool> ReadNowAsync()
    {
        string raw = await InvokeAsync("window.__MSFSBA_DISP ? __MSFSBA_DISP.scrape() : ''");
        if (string.IsNullOrEmpty(raw)) return false;
        List<string>? rows;
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(raw);
            var root = doc.RootElement;
            if (!root.TryGetProperty("ok", out var ok) || !ok.GetBoolean()
                || !root.TryGetProperty("rows", out var list)) return false;
            rows = list.EnumerateArray().Select(r => r.GetString() ?? "").ToList();
        }
        catch { return false; }
        OnRows(rows);
        return true;
    }

    /// <summary>
    /// The PFD window pressed a softkey. CDI steps the navigation source and the window's
    /// read-back already says the new one (CORE-7), so a change inside <see cref="SoftkeyQuietMs"/>
    /// is recorded without speaking.
    /// </summary>
    public void NoteSoftkeyPress() => _softkeyPressAt = Now();

    public void Start(ScreenReaderAnnouncer announcer)
    {
        if (_client != null) return;

        Arm(announcer);

        _client = new CoherentDisplayClient("AS1000_PFD", pollIntervalMs: 1500,
            agentFileName: "coherent-da40-g1000-agent.js");
        _client.RowsUpdated += OnRows;
        _client.Error += msg => Log.Debug(_logCategory, $"CAS monitor error: {msg}");
        _client.Start();
        // A PFD window that took the socket before this start keeps it (Suspend recorded it).
        if (_suspended) _client.SetActive(false);
        Log.Debug(_logCategory, "CAS monitor: started, waiting for AS1000_PFD");

        // Report the verdict: there is no window to show an error in, and "nothing was
        // announced" is indistinguishable from "nothing happened". If no rows arrive the log
        // says so, once, with the two things that would explain it.
        _watchdog = new System.Windows.Forms.Timer { Interval = 20000 };
        _watchdog.Tick += (_, _) =>
        {
            _watchdog!.Stop();
            if (_sawRows) return;
            Log.Warn(_logCategory, "CAS monitor: no rows after 20 s. Either the G1000 view was " +
                                   "not up yet, or something else holds the AS1000_PFD inspector " +
                                   "socket (only one per view is allowed).");
        };
        _watchdog.Start();
    }

    /// <summary>
    /// The announcer and a fresh baseline, without a socket. <see cref="Start"/> runs it first;
    /// the suite runs it alone and feeds <see cref="ProcessRows"/>.
    /// </summary>
    internal void Arm(ScreenReaderAnnouncer announcer)
    {
        _announcer = announcer;
        // Each start's watchdog judges that start: a second start (switched away and back)
        // must be able to report no rows again.
        _sawRows = false;
        _baselined = false;
        _debounce.Baseline(Array.Empty<string>());
        _turn.Forget();
        _lastFma = "";
        _lastNavSource = "";
        _current = Array.Empty<string>();
        _currentRead = false;
        _currentDark = false;
        Unacknowledged = "";
    }

    /// <summary>
    /// Output Alt+E's window: the CAS messages on the screen now, as the last scrape (the watcher's
    /// own, or the PFD window's) showed them, a line each. Never empty. The G1000's CAS window is
    /// these aircraft's E/WD.
    /// </summary>
    public IReadOnlyList<string> CurrentLines() => CasLines(_current, _currentDark, _currentRead);

    /// <summary>
    /// Each message as the G1000 words it, with its severity, and in its order (warnings on top), the
    /// way a new one is spoken; nothing appended (DA40-8). A dark screen and a screen not read yet
    /// say so, never "No CAS messages". Pure so the suite can pin it.
    /// </summary>
    internal static IReadOnlyList<string> CasLines(IReadOnlyList<string> cas, bool dark, bool read)
    {
        if (dark) return new[] { "The PFD is off" };
        if (!read) return new[] { "CAS messages not read yet" };
        return cas.Count > 0 ? cas : new[] { "No CAS messages" };
    }

    /// <summary>
    /// The most urgent message not acknowledged yet, as the last read showed it: "Warning", "Caution" or "Advisory",
    /// "" for none. It is what the PFD's softkey 12 says in place of "Alerts" (RootMenu in the G1000's pfd.js, from
    /// <c>cas_unacknowledged_alerts_level</c>), or the CAS window itself while another softkey menu is up.
    /// </summary>
    public string Unacknowledged { get; private set; } = "";
    private bool _softkeyAcknowledges;

    /// <summary>Both rows are a CONTRACT with <c>A.rows</c> in coherent-da40-g1000-agent.js.</summary>
    private const string AlertsKeyRow = "Softkey 12: ";
    private const string AlertsKeyAtRest = "Alerts";
    private const string ToAcknowledgeRow = "CAS to acknowledge: ";

    /// <summary>
    /// What waits to be acknowledged, "" for nothing. ⚠️ Never from the softkey alone: in PFD Opt, XPDR and Map/HSI
    /// key 12 reads "Alerts" whatever waits. Pure so the suite can pin it.
    /// </summary>
    internal static string UnacknowledgedOf(IReadOnlyCollection<string> rows)
    {
        if (SoftkeyAsks(rows) is { Length: > 0 } asked) return asked;
        string? row = rows.FirstOrDefault(r => r.StartsWith(ToAcknowledgeRow, StringComparison.Ordinal));
        return row == null ? "" : row[ToAcknowledgeRow.Length..].Trim();
    }

    /// <summary>
    /// What softkey 12 asks to be acknowledged, "" when it asks nothing. ⚠️ Only then does the key acknowledge: at rest
    /// it opens the Alerts window, and in another menu it does nothing.
    /// </summary>
    private static string SoftkeyAsks(IEnumerable<string> rows)
    {
        string? row = rows.FirstOrDefault(r => r.StartsWith(AlertsKeyRow, StringComparison.Ordinal));
        if (row == null) return "";
        string label = row[AlertsKeyRow.Length..].Split(',')[0].Trim();   // "Alerts, lit"
        return label is "" or "blank" or AlertsKeyAtRest ? "" : label;
    }

    /// <summary>
    /// Acknowledges the CAS messages the way the pilot does it on the PFD: softkey 12, one press for all of them
    /// (<c>acknowledgeMessages</c> in pfd.js). In another softkey menu, where that key does nothing, the page sends the
    /// key's event itself and the menu stays up. Read again first, as the last read can be 1.5 s old, and read back after.
    /// Returns what to say, as the press has no other answer. Call it on the UI thread.
    /// </summary>
    public async Task<string> AcknowledgeAsync(Action pressSoftkey12)
    {
        if (!await ReadNowAsync()) return "The PFD does not answer";
        if (_currentDark) return "The PFD is off";
        if (Unacknowledged.Length == 0) return "Nothing to acknowledge";
        if (_softkeyAcknowledges) pressSoftkey12();
        else await InvokeAsync("window.__MSFSBA_DA40G1000 && window.__MSFSBA_DA40G1000.acknowledge()");
        for (int i = 0; i < 6; i++)
        {
            await Task.Delay(250);
            if (await ReadNowAsync() && Unacknowledged.Length == 0) return "Acknowledged";
        }
        return "Not acknowledged";
    }

    public void Stop()
    {
        if (_client == null) return;

        _client.RowsUpdated -= OnRows;
        try { _watchdog?.Stop(); _watchdog?.Dispose(); } catch { }
        _watchdog = null;
        try { _client.Stop(); _client.Dispose(); } catch { /* teardown must not throw */ }
        _client = null;
        _announcer = null;
        _current = Array.Empty<string>();
        _currentRead = false;
        _currentDark = false;
    }

    /// <summary>
    /// Run one expression on the AS1000_PFD socket, or return empty.
    ///
    /// Shared rather than opening a second connection, because Coherent allows ONE inspector
    /// socket per view - a second would be refused, which is the whole reason the PFD window
    /// and this monitor hand the socket back and forth in the first place.
    ///
    /// ⚠️ While the PFD window holds the socket, the expression rides the window's client.
    /// <c>CoherentDisplayClient.InvokeAsync</c> reconnects whether or not the client is active,
    /// so sending through the suspended monitor client would take the socket from the window
    /// the pilot is reading. With no window client to borrow, nothing is sent at all.
    /// </summary>
    public async Task<string> InvokeAsync(string expression)
    {
        var c = _client;
        var lender = _lender;
        try
        {
            switch (RouteCasInvoke(_suspended, c != null, lender != null))
            {
                case CasInvokeRoute.Own: return await c!.InvokeAsync(expression);
                case CasInvokeRoute.Lender: return await lender!(expression);
                default: return "";
            }
        }
        catch { return ""; }
    }

    internal enum CasInvokeRoute { None, Own, Lender }

    /// <summary>Which socket a one-shot expression may use. Pure so the handover is pinned.</summary>
    internal static CasInvokeRoute RouteCasInvoke(bool suspended, bool hasOwnClient, bool hasLender)
    {
        if (suspended) return hasLender ? CasInvokeRoute.Lender : CasInvokeRoute.None;
        return hasOwnClient ? CasInvokeRoute.Own : CasInvokeRoute.None;
    }

    /// <summary>
    /// The PFD window calls this while it is open, to hand over the SOCKET only. The
    /// announcements do not stop - the window feeds <see cref="ProcessRows"/> instead -
    /// and one-shot expressions go through <paramref name="invokeWhileSuspended"/>, the
    /// window's own client.
    /// </summary>
    public void Suspend(bool suspended, Func<string, Task<string>>? invokeWhileSuspended = null)
    {
        // Only the SOCKET is handed over. The detector keeps running on the window's rows,
        // so there is no gap in coverage and deliberately NO re-baseline: the known set is
        // continuous across the handover, which is what stops a message that appeared
        // while the window was open being re-announced when the monitor takes back over.
        _lender = suspended ? invokeWhileSuspended : null;
        _suspended = suspended;
        _client?.SetActive(!suspended);
    }

    /// <summary>
    /// The CAS messages out of a scrape, and NOTHING ELSE.
    ///
    /// ⚠️ Indentation alone is not the test (DA40G-20). The scrape indents every nested list it
    /// emits — the PFD's popout panes, and the field list that every page carries — so an
    /// indentation-only rule announces "Weight: Pounds" as a caution. The block
    /// starts at the "CAS messages:" header and ends at the first row that is not part
    /// of it.
    ///
    /// Static and separate so the boundary can be tested without a live display.
    /// </summary>
    internal static List<string> ExtractCasMessages(IEnumerable<string> rows)
    {
        var cas = new List<string>();
        bool inCas = false;

        foreach (string row in rows)
        {
            if (row.StartsWith("CAS messages:", StringComparison.Ordinal)) { inCas = true; continue; }
            if (!row.StartsWith("  ", StringComparison.Ordinal)) { inCas = false; continue; }
            if (inCas) cas.Add(row.Trim());
        }

        return cas;
    }

    /// <summary>
    /// The row the agent puts first when the instrument has no power (its <c>#Electricity</c>
    /// element's state is "off"). A CONTRACT with <c>A.rows</c> in coherent-da40-g1000-agent.js.
    /// </summary>
    internal const string DisplayDarkRow = "Display power: off";

    /// <summary>
    /// The CDI's source from the agent's "Navigation source: GPS, TERM" row, without the
    /// sensitivity or SUSPENDED; "" when not shown. Pure so the suite can pin it.
    /// </summary>
    internal static string NavSourceOf(IEnumerable<string> rows)
    {
        const string prefix = "Navigation source: ";
        string? row = rows.FirstOrDefault(r => r.StartsWith(prefix, StringComparison.Ordinal));
        if (row == null) return "";
        string value = row.Substring(prefix.Length);
        int comma = value.IndexOf(", ", StringComparison.Ordinal);
        string source = (comma >= 0 ? value.Substring(0, comma) : value).Trim();
        return source == "not shown" ? "" : source;
    }

    /// <summary>Whether a scrape is of an unpowered screen. Pure so the suite can pin it.</summary>
    internal static bool IsDisplayDark(IEnumerable<string> rows) =>
        rows.Any(r => r.Equals(DisplayDarkRow, StringComparison.Ordinal));

    /// <summary>
    /// The PFD Alerts window's messages that are not already a CAS line, as "Alert: ..." so
    /// they ride the same appeared/cleared speech. A scheduler reminder ("SCHEDULER 1 - FUEL
    /// XFER") exists only there, and a sighted pilot learns of it from the Alerts softkey
    /// flashing; a CAS caution is listed there too, with its explanation ("PITOT HT OFF - Pitot
    /// heat is off."), and is already spoken from the CAS block, so it is left out. Pure so the
    /// suite can pin it.
    /// </summary>
    internal static List<string> AlertsNotOnCas(IEnumerable<string> rows, IEnumerable<string> cas)
    {
        var casTexts = new HashSet<string>(StringComparer.Ordinal);
        foreach (string c in cas)
        {
            int colon = c.IndexOf(": ", StringComparison.Ordinal);
            casTexts.Add(colon >= 0 ? c.Substring(colon + 2).Trim() : c.Trim());
        }

        var alerts = new List<string>();
        bool inAlerts = false;
        foreach (string row in rows)
        {
            if (row.StartsWith("Alert messages:", StringComparison.Ordinal)) { inAlerts = true; continue; }
            if (!row.StartsWith("  ", StringComparison.Ordinal)) { inAlerts = false; continue; }
            if (!inAlerts) continue;

            string message = row.Trim();
            int dash = message.IndexOf(" - ", StringComparison.Ordinal);
            string head = dash >= 0 ? message.Substring(0, dash).Trim() : message;
            if (casTexts.Contains(head)) continue;
            alerts.Add("Alert: " + message);
        }
        return alerts;
    }

    private void OnRows(List<string> rows)
    {
        // BEFORE the announcer guard: the units are not an announcement, and they must
        // still be picked up on a scrape that arrives before the monitor has one.
        _onRows?.Invoke(rows);

        if (_announcer is not { } announcer) return;
        ReadRows(rows, announcer);
        RowsRead?.Invoke();
    }

    private void ReadRows(List<string> rows, ScreenReaderAnnouncer announcer)
    {
        LastRowsAt = Now();
        bool dark = IsDisplayDark(rows);
        Unacknowledged = dark ? "" : UnacknowledgedOf(rows);
        _softkeyAcknowledges = !dark && SoftkeyAsks(rows).Length > 0;

        if (!_sawRows)
        {
            _sawRows = true;
            Log.Debug(_logCategory, $"CAS monitor: first rows in ({rows.Count} lines)");
        }

        // A dark screen: forget, say nothing, and stay baselined, so that what the G1000
        // raises when it powers up is spoken (see the class note).
        if (dark)
        {
            _baselined = true;
            _debounce.Baseline(Array.Empty<string>());
            _lastFma = "";
            _lastNavSource = "";
            _current = Array.Empty<string>();
            _currentDark = true;
            _currentRead = true;
            return;
        }

        List<string> cas;
        string fma = "";

        cas = ExtractCasMessages(rows);
        cas.AddRange(AlertsNotOnCas(rows, cas));

        // For Alt+E, before the baseline and quiet-period returns: what is on the screen is worth
        // saying when asked even while nothing is announced.
        _current = cas.ToArray();
        _currentDark = false;
        _currentRead = true;

        foreach (string row in rows)
        {
            if (row.StartsWith("Autopilot: ", StringComparison.Ordinal)) fma = FmaModes(row.Substring(11));
        }
        string nav = NavSourceOf(rows);
        // Stepped on every read, before the quiet return and the mute: a turn not said is still a turn seen.
        string? turn = _turn.Step(rows, Now());

        // First pass after a connect is the baseline and is never spoken — and so is every
        // pass in the quiet period after a flight load, when the G1000 restarts and raises its
        // start-up messages (DA40LoadSettle).
        if (!_baselined || _quiet())
        {
            // Unspoken, but still a change: a mode pressed in the quiet must not read as refused.
            if (_baselined && fma != _lastFma) FmaChanges++;
            _baselined = true;
            _debounce.Baseline(cas);
            _lastFma = fma;
            if (nav.Length > 0) _lastNavSource = nav;
            return;
        }

        // A message flickering on its threshold is one message (DA40G-32).
        var (appeared, cleared) = _debounce.Step(cas, Now());

        string? fmaChange = null;
        if (fma != _lastFma)
        {
            fmaChange = DescribeFmaChange(_lastFma, fma);
            _lastFma = fma;
            FmaChanges++;
        }

        // The G1000 switches the CDI by itself: approaching the final fix of an ILS it moves the
        // source from GPS to LOC, which drops GPS mode to ROL, so without this the pilot loses
        // the route without knowing why.
        // A source that drops out ("not shown") and comes back is not a change.
        string? navChange = null;
        if (nav.Length > 0 && nav != _lastNavSource)
        {
            if (_lastNavSource.Length > 0 && (Now() - _softkeyPressAt).TotalMilliseconds >= SoftkeyQuietMs)
                navChange = "Navigation source " + nav;
            _lastNavSource = nav;
        }

        if (_turnAlertOn?.Invoke() != true) turn = null;
        var (immediate, queued) = ComposeCasSpeech(appeared, cleared, fmaChange, navChange, turn);
        if (immediate.Length > 0) announcer.AnnounceImmediate(immediate);
        foreach (string line in queued) announcer.Announce(line);
    }

    /// <summary>
    /// Which CAS messages appeared and which cleared, with a message that flickers on its
    /// threshold held as ONE: fuel sloshing on the low line raises and drops L FUEL LOW twelve
    /// times in 25 s, and a starving engine flaps FUEL PRES and PTRM the same way. A message that goes is
    /// cleared only once it has stayed gone for <see cref="ClearSettleMs"/>; back inside that,
    /// it was never gone and nothing is said. Pure, so the suite can pin it (DA40G-32).
    /// </summary>
    internal sealed class CasClearDebounce
    {
        /// <summary>Outlasts the widest measured gap (3.1 s) plus half a ~1.5 s poll.</summary>
        internal const int ClearSettleMs = 4000;

        private readonly List<string> _known = new();
        private readonly Dictionary<string, DateTime> _goneSince = new(StringComparer.Ordinal);

        /// <summary>What is on the display as far as the pilot has been told, in order.</summary>
        internal IReadOnlyList<string> Known => _known;

        internal void Baseline(IEnumerable<string> current)
        {
            _known.Clear();
            _known.AddRange(current.Distinct(StringComparer.Ordinal));
            _goneSince.Clear();
        }

        internal (List<string> Appeared, List<string> Cleared) Step(IReadOnlyCollection<string> current, DateTime now)
        {
            var appeared = new List<string>();
            foreach (string message in current)
            {
                if (_known.Contains(message)) _goneSince.Remove(message);
                else { _known.Add(message); appeared.Add(message); }
            }

            var cleared = new List<string>();
            foreach (string known in _known.ToList())
            {
                if (current.Contains(known)) continue;
                if (!_goneSince.TryGetValue(known, out var since)) { _goneSince[known] = now; continue; }
                if ((now - since).TotalMilliseconds < ClearSettleMs) continue;
                _known.Remove(known);
                _goneSince.Remove(known);
                cleared.Add(known);
            }
            return (appeared, cleared);
        }
    }

    /// <summary>
    /// What one CAS/FMA poll says.
    ///
    /// ⚠️ One interrupting utterance, never one per message: each <c>AnnounceImmediate</c> cuts
    /// off the one before it, so of two cautions appearing together (a failure usually raises
    /// more than one) only the last would be heard.
    /// New messages and the mode change are one sentence, in display order (warnings sit on
    /// top); a message that CLEARED is queued behind it, because a caution going away is how a
    /// pilot learns that what they just did worked, and it must not cut off a new one.
    /// "off" is the autopilot's resting state and announcing it on every disconnect would be
    /// noise; the modes themselves are the news. <paramref name="fmaChange"/> is already worded
    /// (<see cref="DescribeFmaChange"/>), or null when the FMA did not change. A navigation source
    /// change comes before the mode change, which it usually caused.
    /// </summary>
    internal static (string Immediate, List<string> Queued) ComposeCasSpeech(
        IReadOnlyList<string> appeared, IReadOnlyList<string> cleared, string? fmaChange,
        string? navChange = null, string? turn = null)
    {
        var parts = new List<string>(appeared);
        var modes = new List<string>();
        // First of the queued ones: it has seconds to be heard in.
        if (!string.IsNullOrEmpty(turn)) modes.Add(turn);
        if (!string.IsNullOrEmpty(navChange)) modes.Add(navChange);
        if (!string.IsNullOrEmpty(fmaChange)) modes.Add(fmaChange);

        // ⚠️ A mode change alone is queued, never interrupting (DA40G-35): arming the approach, a
        // CDI change and the press read-back come seconds apart and would cut each other off.
        // With a new CAS message it joins that one sentence.
        var queued = new List<string>();
        if (appeared.Count > 0) parts.AddRange(modes);
        else if (modes.Count > 0) queued.Add(string.Join(". ", modes.Select(p => p.TrimEnd('.'))) + ".");
        foreach (string known in cleared)
            queued.Add(known.Replace("Caution: ", "").Replace("WARNING: ", "")
                            .Replace("Advisory: ", "").Replace("Status: ", "")
                            .Replace("Alert: ", "") + " cleared");

        return (string.Join(". ", parts.Select(p => p.TrimEnd('.'))) is { Length: > 0 } t ? t + "." : "", queued);
    }

    /// <summary>
    /// The FMA's MODES, without the vertical target the agent puts last ("AP, YD, GPS, FLC,
    /// ALTS armed, target 88 KT" gives "AP, YD, GPS, FLC, ALTS armed"). A target change is
    /// spoken once by the selected-value announcer, so it is not a mode change here. Pure so the suite can pin it.
    /// </summary>
    internal static string FmaModes(string fma)
    {
        int t = fma.LastIndexOf(", target ", StringComparison.Ordinal);
        return t >= 0 ? fma.Substring(0, t) : fma;
    }

    /// <summary>
    /// What an FMA change says, or "" for nothing. Pure so the suite can pin it.
    ///
    /// ⚠️ Modes without "AP" are the flight director's (DA40G-30): losing the autopilot can leave
    /// the director up in PIT with ALTS armed, and naming those the autopilot's would tell the
    /// pilot it is still flying. Losing "AP" with the director still up names the director's
    /// modes alone, since the autopilot master row already says "Autopilot: Off" (DA40A-22). A
    /// plain disconnect to "off" stays silent: that is the resting state, and the disconnect tone
    /// is the aeroplane's own.
    ///
    /// Only what changed (DA40G-35), as on every other aircraft. While the owner stays the same,
    /// the new modes are said ("LOC armed, GS armed", "GS" on capture, "HDG"), and armed modes that went without being captured are "disarmed": a dropped approach is never silent.
    /// A mode that only gave way to a new one in its column is not said; one that went with
    /// nothing in its place is "off". A new owner (the director
    /// coming up, the autopilot engaging or letting go) still reads the whole strip.
    /// </summary>
    internal static string DescribeFmaChange(string previous, string current)
    {
        static bool HasAp(string f) =>
            f == "AP" || f.StartsWith("AP, ", StringComparison.Ordinal);
        static bool IsOff(string f) => f.Length == 0 || f == "off";

        if (IsOff(current)) return "";
        string owner = HasAp(current) ? "Autopilot" : "Flight director";
        string[] Modes(string f) => f.Split(", ", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(t => t != "AP").ToArray();
        var now = Modes(current);

        if (IsOff(previous) || HasAp(previous) != HasAp(current))
            return now.Length > 0 ? owner + " " + string.Join(", ", now) : "Autopilot on";

        var before = Modes(previous);
        var added = now.Where(t => !before.Contains(t)).ToList();
        static bool IsArmed(string t) => t.EndsWith(" armed", StringComparison.Ordinal);
        // An armed mode is captured when its active form appears. ALTS and ALTV capture as
        // themselves and then ALT, and a poll can miss the first step, so ALT is a capture too.
        bool Captured(string armed)
        {
            string b = armed[..^6];
            return now.Contains(b) || (b.StartsWith("ALT", StringComparison.Ordinal) && now.Contains("ALT"));
        }
        // Each one carries its own "disarmed": "LOC, GS disarmed" reads as LOC captured.
        var disarmed = before
            .Where(t => IsArmed(t) && !now.Contains(t) && !Captured(t))
            .Select(t => t[..^6] + " disarmed").ToList();
        // An active mode that went with no new active mode in its place (YD) is "off"; one that
        // gave way to another (ROL to HDG) is covered by saying the new one.
        var off = added.Any(t => !IsArmed(t))
            ? new List<string>()
            : before.Where(t => !IsArmed(t) && !now.Contains(t)).ToList();

        var parts = new List<string>(added);
        parts.AddRange(disarmed);
        parts.AddRange(off.Select(t => t + " off"));
        return parts.Count > 0 ? owner + " " + string.Join(", ", parts) : "";
    }
}
