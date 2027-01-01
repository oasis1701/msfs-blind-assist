using System.Collections.Concurrent;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Aircraft;

/// <summary>
/// Decides WHEN a hardware-dialled FCU/MCP selected value is spoken — the FlyByWire jets' half of the
/// PMDG 777's MCP callouts (PR #140). Pure: no SimConnect, no speech, an injected clock. The definition
/// hands it the PHRASE for every delivery of a value var (<see cref="FcuValuePhrases"/>: null while the
/// window shows dashes, <see cref="FcuValuePhrases.Unavailable"/> while the FCU itself is off) and speaks
/// whatever <see cref="OnBatchDelivered"/> releases.
///
/// A change is STAGED, never spoken on delivery: whether it is a knob turn depends on the whole sample
/// (the FCU health var rides the same batch, sorting after the heading/speed shims but before the
/// FCU_SELECTED_* and PRIM words), so it is judged when the batch has finished dispatching — which makes
/// either order safe: a health drop clears what was staged and blocks later staging, a return settles. Comparing PHRASES, not numbers, is what makes dashes an ordinary state.
///
/// Thread use: everything runs on the UI thread except <see cref="SuppressEcho"/> (the A32NX altitude
/// setter arms it from a deferred continuation), so the echo maps are the only concurrent state.
/// Pinned by FcuValueAnnouncerTests.
/// </summary>
internal sealed class FcuValueAnnouncer
{
    /// <summary>How long after MSFSBA itself sets a value its echo is absorbed. The set method speaks
    /// its own confirmation, so the change arriving back from the sim must not repeat it.</summary>
    internal const long EchoWindowMs = 2500;

    /// <summary>Consecutive first-batch deliveries with no FCU value moving that end a settle once the
    /// aircraft has published since it began. Five, as Md11SeedGate: an FBW load can publish its FCU
    /// values in more than one burst.</summary>
    internal const int SettleQuietDeliveries = 5;

    /// <summary>First-batch deliveries after which a settle ends whatever happened (~30 s, the MD-11
    /// gate's ceiling). Batches keep arriving with the OLD values while a flight loads (the MD-11
    /// measured its first publish 8.5 s after AircraftLoaded), so this is the one bound that behaves
    /// like a clock and it must outlast a slow load.</summary>
    internal const int SettleMaxDeliveries = 30;

    private readonly Dictionary<string, string?> _lastPhrase = new(StringComparer.Ordinal);
    private readonly List<(string Key, string Phrase)> _staged = new();
    private readonly HashSet<string> _seenSinceSettle = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, long> _echoUntilMs = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, string[]> _echoKeysByEvent = new(StringComparer.Ordinal);

    private bool _settling;
    private bool _refireIsEvidence;
    private bool _publishedSinceReset;
    private bool _movedSinceDelivery;
    private int _quietDeliveries;
    private int _settleDeliveries;
    private bool? _fcuHealthy;
    private bool _healthSeenTrue;

    /// <summary>A settle is still absorbing changes.</summary>
    public bool IsSettling => _settling;

    /// <summary>False once the FCU health var, having read healthy, reads unhealthy.</summary>
    public bool IsFcuAvailable => !(_healthSeenTrue && _fcuHealthy == false);

    /// <summary>
    /// Record <paramref name="phrase"/> as <paramref name="key"/>'s state and stage it when it should be
    /// spoken. The baseline is committed first, whatever the verdict. <paramref name="countsAsLoadEvidence"/>
    /// is false for a value the sim core can write itself (a stock SimVar restored from the flight file).
    /// </summary>
    public void Observe(string key, string? phrase, bool muted, long nowMs, bool countsAsLoadEvidence = true)
    {
        bool seen = _lastPhrase.TryGetValue(key, out string? previous);
        _lastPhrase[key] = phrase;
        bool moved = !seen || !string.Equals(previous, phrase, StringComparison.Ordinal);
        Unstage(key);   // the latest sample of a key replaces anything still staged for it

        if (_settling)
        {
            bool refire = _refireIsEvidence && _seenSinceSettle.Add(key);
            if (moved || refire)
            {
                if (countsAsLoadEvidence && ((seen && moved) || refire)) _publishedSinceReset = true;
                _movedSinceDelivery = true;
            }
            return;
        }

        if (!seen || !moved) return;                                     // baseline / no change
        // The FCU coming back is evidence it published, whether it returns showing a value or dashes
        // (phrase != Unavailable is implied here: moved is true, so previous == Unavailable rules it out).
        if (previous == FcuValuePhrases.Unavailable) { BeginPowerUpSettle(); return; }
        if (phrase == null || phrase == FcuValuePhrases.Unavailable) return;   // dashes / FCU off: recorded
        if (!IsFcuAvailable || muted) return;
        if (IsEchoing(key, nowMs)) return;
        _staged.Add((key, phrase));
    }

    /// <summary>The FCU health var was delivered (A32NX_FCU_HEALTHY / A32NX_FCU_AFS_CP_ACTIVE).</summary>
    public void ObserveFcuHealth(bool healthy)
    {
        bool cameBack = healthy && _fcuHealthy == false;
        _fcuHealthy = healthy;
        if (healthy) _healthSeenTrue = true;
        if (cameBack) BeginPowerUpSettle();              // power-up: absorb the FCU's start-up values
        else if (!IsFcuAvailable) _staged.Clear();       // power-down: this sample is the FCU going dark
    }

    /// <summary>A settle begun because the FCU itself just came back (a health flip, or a source
    /// leaving <see cref="FcuValuePhrases.Unavailable"/>) IS the aircraft publishing — unlike an
    /// ordinary reset, whose baselines say nothing yet. Ending it must therefore wait only for
    /// <see cref="SettleQuietDeliveries"/> quiet deliveries, never the full <see cref="SettleMaxDeliveries"/>.
    /// The delivery that carries the power-up sample itself counts as moved, not quiet.</summary>
    private void BeginPowerUpSettle()
    {
        BeginSettle();
        _publishedSinceReset = true;
        _movedSinceDelivery = true;
    }

    /// <summary>Absorb every change of each named key for <see cref="EchoWindowMs"/>. Name only the keys
    /// the write moves. <paramref name="forEvent"/> remembers which keys that event armed, so
    /// <see cref="RearmEcho"/> can restart the window when a QUEUED event is finally sent — the latest
    /// arm wins, an EMPTY one included, so an older wider arm never comes back on the send.</summary>
    public void SuppressEcho(IEnumerable<string> keys, long nowMs, string? forEvent = null)
    {
        string[] list = keys.ToArray();
        long until = nowMs + EchoWindowMs;
        foreach (string key in list) _echoUntilMs[key] = until;
        if (forEvent != null)
        {
            _echoKeysByEvent[forEvent] = list;
            NoteWrite(nowMs);
        }
    }

    /// <summary>Whether a change of <paramref name="key"/> arriving now is the echo of MSFSBA's own write.</summary>
    public bool IsEchoing(string key, long nowMs) => _echoUntilMs.TryGetValue(key, out long until) && nowMs < until;

    /// <summary>A queued event has just been sent: restart the echo window it was armed with.</summary>
    public void RearmEcho(string evt, long nowMs)
    {
        if (!_echoKeysByEvent.TryGetValue(evt, out string[]? keys)) return;
        SuppressEcho(keys, nowMs);
        NoteWrite(nowMs);
    }

    // ---- A readout that follows an MSFSBA FCU event ([A320-42]) ----
    // A readout's numbers are read on request and answer within a frame, but its WORDS still come
    // from what the once-a-second batches last delivered (StateOf: dashes or a value; the A380's
    // derived altitude mode), and the FCU needs a frame or two to act on an event at all. Read
    // straight after a push or pull, a readout spoke the state from before the press. So after an
    // MSFSBA event the readout's reads are held until the FCU has had WriteSettleMs and every
    // continuous batch has then delivered once: the state is then as new as the numbers.

    /// <summary>How long the FCU is given to act on an MSFSBA event before a batch counts as carrying
    /// its result (the A32NX's old fixed read-back delay).</summary>
    internal const long WriteSettleMs = 300;

    /// <summary>After this long an event holds no readout, whatever was delivered: batches arrive
    /// once a second, so three seconds without them is a stream that has stopped.</summary>
    internal const long WriteHoldMaxMs = 3000;

    private long _writeAtMs;
    private bool _writePending;
    private int _batchesKnown;        // bit n: continuous batch n has ever been delivered
    private int _batchesSinceWrite;   // bit n: batch n has been delivered since the event settled

    /// <summary>MSFSBA has just sent an FCU event. Holds nothing before the first batch of the
    /// session: there is no stream yet to wait for.</summary>
    private void NoteWrite(long nowMs)
    {
        _writeAtMs = nowMs;
        _batchesSinceWrite = 0;
        _writePending = _batchesKnown != 0;
    }

    /// <summary>True while a readout would speak the state from before MSFSBA's last FCU event.</summary>
    public bool IsWriteUnsettled(long nowMs) => _writePending && nowMs - _writeAtMs < WriteHoldMaxMs;

    /// <summary>A continuous batch was delivered. True when it is the one that completes the settle
    /// of MSFSBA's last FCU event: the held readouts may read now.</summary>
    public bool OnBatchAfterWrite(int batchNum, long nowMs)
    {
        if (batchNum is < 1 or > 30) return false;
        _batchesKnown |= 1 << batchNum;
        if (!_writePending) return false;
        long since = nowMs - _writeAtMs;
        if (since < WriteSettleMs) return false;
        _batchesSinceWrite |= 1 << batchNum;
        if (_batchesSinceWrite != _batchesKnown && since < WriteHoldMaxMs) return false;
        _writePending = false;
        return true;
    }

    /// <summary>A flight load or a dropped connection: nothing is waiting on an event any more.</summary>
    public void ForgetWrite() => _writePending = false;

    /// <summary>Record a phrase silently (the words changed but the value did not — MTRS).</summary>
    public void Rebaseline(string key, string? phrase)
    {
        _lastPhrase[key] = phrase;
        Unstage(key);
    }

    /// <summary>What the FCU window for <paramref name="key"/> last showed, for the readouts.</summary>
    public FcuWindowState StateOf(string key)
    {
        if (!IsFcuAvailable) return FcuWindowState.Unavailable;
        if (!_lastPhrase.TryGetValue(key, out string? phrase)) return FcuWindowState.Unknown;
        if (phrase == null) return FcuWindowState.Dashes;
        return phrase == FcuValuePhrases.Unavailable ? FcuWindowState.Unavailable : FcuWindowState.Value;
    }

    /// <summary>
    /// The values about to arrive describe a different situation. Absorb changes until the aircraft has
    /// published and gone quiet. Baselines are KEPT. <paramref name="refireIsEvidence"/>: the variable
    /// cache was cleared (a SimConnect drop), so each key's first delivery since now IS the aircraft
    /// publishing. A plain settle begun while a re-fire settle runs keeps the re-fire rule.
    /// </summary>
    public void BeginSettle(bool refireIsEvidence = false)
    {
        if (refireIsEvidence || !_settling)
        {
            _refireIsEvidence = refireIsEvidence;
            _seenSinceSettle.Clear();
        }
        _settling = true;
        _publishedSinceReset = false;
        _movedSinceDelivery = false;
        _quietDeliveries = 0;
        _settleDeliveries = 0;
        _staged.Clear();
    }

    /// <summary>
    /// A continuous batch finished dispatching: every value it carried, and the health var, are current.
    /// Returns the phrases to speak now (arrival order) and clears them. Only batch 1 counts toward a
    /// settle, so it is measured in samples of the sim, never on a wall clock.
    /// </summary>
    public IReadOnlyList<string> OnBatchDelivered(int batchNum)
    {
        if (_settling)
        {
            if (batchNum == 1) CountSettleDelivery();
            _staged.Clear();
            return Array.Empty<string>();
        }
        if (_staged.Count == 0) return Array.Empty<string>();
        string[] due = IsFcuAvailable ? _staged.Select(s => s.Phrase).ToArray() : Array.Empty<string>();
        _staged.Clear();
        return due;
    }

    private void CountSettleDelivery()
    {
        _settleDeliveries++;
        if (_movedSinceDelivery)
        {
            _movedSinceDelivery = false;
            _quietDeliveries = 0;
        }
        else
        {
            _quietDeliveries++;
        }
        if ((_publishedSinceReset && _quietDeliveries >= SettleQuietDeliveries)
            || _settleDeliveries >= SettleMaxDeliveries)
        {
            _settling = false;
        }
    }

    private void Unstage(string key) => _staged.RemoveAll(s => s.Key == key);
}

/// <summary>What an FCU window last showed, as the announcer recorded it.</summary>
internal enum FcuWindowState { Unknown, Dashes, Value, Unavailable }

/// <summary>
/// The words the FCU hardware-dial announcer speaks for each selected value. Every input maps to
/// one of three answers: a phrase (the window shows a selection), null (the window shows dashes,
/// or the word belongs to the other mode), or <see cref="Unavailable"/> (the FCU itself produces
/// no value — off, failed or self-testing). Pinned by FcuValuePhrasesTests.
///
/// ⚠️ Every input here is one that says ON ITS OWN whether the window shows a selection, and it
/// must stay that way. The FCU's plain display values do not: while a window shows dashes, FBW's
/// A320 FCU keeps copying the aircraft's LIVE heading, airspeed (clamped 100-399) and vertical
/// speed into them (FcuComputer: the dashes branches), and pairing them with a separate dashes flag
/// races — the two arrive on different SimConnect deliveries. So heading and speed come from the
/// shim L:vars the FCU writes as -1 while dashed, and V/S and FPA from ARINC429 words that are
/// Normal Operation only while the window shows a selection in that word's own mode.
///
/// Display units throughout (degrees, knots or Mach, feet per minute) — FBW #10855. No SI
/// conversion belongs here. Numbers format in the current culture, as the readouts do, so the dial
/// and the readout hotkey never describe one number two ways.
/// </summary>
internal static class FcuValuePhrases
{
    /// <summary>The phrase a source composes when the FCU itself produces no value — unpowered, failed
    /// or in self-test. Recorded, never spoken: it marks the window unavailable so the FCU coming back
    /// is a power-up (a settle), not a knob turn.</summary>
    public const string Unavailable = "\u0001FCU unavailable";

    /// <summary>A selected heading/track in whole degrees 0-359, or null while dashed (-1). The one
    /// normalisation the callout and both readouts use.</summary>
    public static double? HeadingDegrees(double shim)
    {
        if (shim < 0) return null;
        double degrees = Math.Round(shim) % 360;
        return degrees == 0 ? 0 : degrees;   // -0 would otherwise format as "-000"
    }

    /// <summary>A32NX_AUTOPILOT_HEADING_SELECTED: whole degrees; -1 while dashed (or the FCU failed).</summary>
    public static string? Heading(double shim) =>
        HeadingDegrees(shim) is double degrees ? $"Heading {degrees:000} degrees" : null;

    /// <summary>The Shift+H heading readout: dashes are said in words, never as a number.</summary>
    public static string HeadingReadout(double shim, bool managed) =>
        HeadingDegrees(shim) is double degrees
            ? $"FCU heading {degrees:000} degrees, {(managed ? "managed" : "selected")}"
            : "FCU heading managed";

    /// <summary>The Shift+S speed readout from a displayed target: Mach below 10, else knots. 0 (or
    /// less) is the FCU publishing nothing — never "mach 0.00".</summary>
    public static string SpeedReadout(double value, string status) =>
        value <= 0 ? NotAvailableReadout("speed")
        : value < 10 ? FormattableString.Invariant($"FCU speed mach {value:0.00}, {status}")
        : $"FCU speed {value:000} knots, {status}";

    /// <summary>The Shift+V readout while the V/S (or FPA) window shows dashes.</summary>
    public static string ManagedVerticalReadout(bool fpaMode) =>
        fpaMode ? "FCU flight path angle managed" : "FCU vertical speed managed";

    /// <summary>A readout while the FCU itself publishes no value.</summary>
    public static string NotAvailableReadout(string window) => $"FCU {window} not available";

    /// <summary>A32NX_AUTOPILOT_SPEED_SELECTED: the target itself — Mach below 10, else knots;
    /// -1 while dashed. 0 is the FCU being off (the A380 zeroes every output then) — never a
    /// selection, since the FCU clamps its target to at least 100 kt / Mach 0.10.</summary>
    public static string? Speed(double shim)
    {
        if (shim < 0) return null;
        if (shim == 0) return Unavailable;
        return shim < 10 ? FormattableString.Invariant($"Mach {shim:F2}") : $"Speed {Math.Round(shim):0} knots";
    }

    /// <summary>The FCU altitude, already in the unit the pilot reads it in.</summary>
    public static string Altitude(double value, string unit) => $"Altitude {value:0} {unit}";

    /// <summary>A selected-altitude ARINC429 word, feet. Normal Operation whenever the FCU is
    /// working (the altitude window never shows dashes); a failed or self-testing FCU publishes
    /// Failure Warning / Functional Test, which reads as <see cref="Unavailable"/> rather than as
    /// "Altitude 0 feet". No Computed Data is null.</summary>
    public static string? AltitudeWord(double arincWord)
    {
        var word = new Arinc429Word(arincWord);
        if (word.IsNormalOperation) return Altitude(Math.Round(word.Value), "feet");
        return WordWithoutSelection(word);
    }

    /// <summary>A selected-V/S ARINC429 word, feet per minute, snapped to the FCU's 100-fpm detent.
    /// No Computed Data (dashes, or FPA mode) is null; Failure Warning / Functional Test (the FCU
    /// dead or self-testing) is <see cref="Unavailable"/>.</summary>
    public static string? VerticalSpeed(double arincWord)
    {
        var word = new Arinc429Word(arincWord);
        if (!word.IsNormalOperation) return WordWithoutSelection(word);
        double fpm = Math.Round(word.Value / 100.0) * 100.0;
        if (fpm == 0) fpm = 0;   // -0 → 0
        return $"Vertical speed {fpm:0} feet per minute";
    }

    /// <summary>A selected-FPA ARINC429 word, degrees to one decimal. No Computed Data (dashes, or
    /// V/S mode) is null; Failure Warning / Functional Test is <see cref="Unavailable"/>.</summary>
    public static string? FlightPathAngle(double arincWord)
    {
        var word = new Arinc429Word(arincWord);
        if (!word.IsNormalOperation) return WordWithoutSelection(word);
        double degrees = Math.Round(word.Value, 1);
        if (degrees == 0) degrees = 0;   // -0.0 would otherwise format as "-0.0"
        return FormattableString.Invariant($"FPA {degrees:0.0} degrees");
    }

    /// <summary>A word that is not Normal Operation: No Computed Data is the window showing no
    /// selection in this word's mode (null); Failure Warning or Functional Test is the FCU itself
    /// producing nothing (<see cref="Unavailable"/>).</summary>
    private static string? WordWithoutSelection(Arinc429Word word) =>
        word.IsNoComputedData ? null : Unavailable;
}
