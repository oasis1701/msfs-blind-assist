using MSFSBlindAssist.Accessibility;

namespace MSFSBlindAssist.Aircraft.DA40;

/// <summary>
/// Announcing a radio frequency that somebody else changed (SayIntentions, the G1000's own
/// knob), and saying what a swap actually did.
///
/// Every frequency is Continuous and announced, so the value a pilot hears is the one the
/// radio reported. ⚠️ Never predict a swap's result from the cached standby: the prediction
/// is wrong whenever the cache is stale or the event was dropped. A swap says only that it
/// swapped, and the frequency that follows comes from the aircraft. The swap event goes
/// through <c>ExecuteCalculatorCodeUnique</c>, because two swaps of one radio in a row are
/// byte-identical calculator strings and MobiFlight drops the second.
///
/// Debounced, like the altimeter subscales: a knob sweeps many steps a second, and only the
/// frequency it comes to rest on is of any interest.
/// </summary>
public partial class CowsDA40Definition
{
    /// <summary>
    /// How still the tuning must be before the frequency is spoken: just over the one-second
    /// period of the frequencies' own PERIOD.SECOND subscriptions, so each delivery restarts
    /// it while the knob moves and only the resting value is spoken.
    ///
    /// ⚠️ Never shorten it below that period: it would expire between deliveries and announce
    /// every intermediate frequency (DA40S-2). Unlike the autopilot values below, these are
    /// not sampled per frame; AddStandbySet says why a frequency cannot ride SIM_FRAME.
    /// </summary>
    private const int RadioSettleMs = 1100;

    /// <summary>
    /// How still an autopilot selected value must be before it is spoken.
    ///
    /// FAST-SAMPLED: the selected values (AddApValue) run on per-var SIM_FRAME subscriptions,
    /// so a knob that is still moving delivers well inside this and only the value it stops
    /// on is said, within a third of a second of the pilot letting go.
    /// </summary>
    private const int ApSettleMs = 300;

    /// <summary>The autopilot's selected values, which settle on their own fast timer.</summary>
    private static bool IsApSelectedKey(string key) => key.StartsWith("DA40_AP_", StringComparison.Ordinal);

    /// <summary>How long after MSFSBA's own set or swap to stay quiet.</summary>
    private const int RadioOwnWriteGraceMs = 2500;

    /// <summary>
    /// The frequency readouts, and what to call each one. These are IsAnnounced so they
    /// reach the batch cache and this announcer sees them at all; the generic monitor is
    /// kept out of them by <see cref="NoteRadioChange"/> returning true.
    /// </summary>
    private static readonly Dictionary<string, string> RadioLabels = new(StringComparer.Ordinal)
    {
        ["DA40_RADIO_COM1_ACTIVE"] = "COM 1 active",
        ["DA40_RADIO_COM2_ACTIVE"] = "COM 2 active",
        ["DA40_RADIO_NAV1_ACTIVE"] = "NAV 1 active",
        ["DA40_RADIO_NAV2_ACTIVE"] = "NAV 2 active",
        ["DA40_RADIO_COM1_SET"] = "COM 1 standby",
        ["DA40_RADIO_COM2_SET"] = "COM 2 standby",
        ["DA40_RADIO_NAV1_SET"] = "NAV 1 standby",
        ["DA40_RADIO_NAV2_SET"] = "NAV 2 standby",

        // The autopilot's SELECTED values settle for the same reason, on their own timer
        // (ApSettleMs): an altitude preselect knob steps 100 ft at a time and a heading bug
        // one degree, so announcing every step buries the value the pilot stopped on.
        ["DA40_AP_ALT_SET"] = "Selected altitude",
        ["DA40_AP_VS_SET"] = "Selected vertical speed",
        ["DA40_AP_IAS_SET"] = "Selected airspeed",
        ["DA40_AP_HDG_SET"] = "Heading bug",
        // One knob, three courses: the CDI's own is the only one spoken (FlushRadioSettle),
        // so all three are simply "Course", as the knob is.
        ["DA40_AP_CRS_SET"] = "Course",
        ["DA40_AP_CRS_NAV2"] = "Course",
        ["DA40_AP_CRS_GPS"] = "Course"
    };

    /// <summary>
    /// Exposed for the suite. These carry IsAnnounced and sit in a panel display list, so
    /// the numeric-silence test would flag them - but they are not on the generic path at
    /// all, they are spoken by the settle timer below.
    /// </summary>
    public static IReadOnlyCollection<string> RadioAnnouncedKeys => RadioLabels.Keys;

    private System.Windows.Forms.Timer? _radioSettleTimer;
    private ScreenReaderAnnouncer? _radioAnnouncer;
    private DateTime _radioOwnWriteAt = DateTime.MinValue;

    private readonly Dictionary<string, double> _radioPending = new(StringComparer.Ordinal);
    private readonly Dictionary<string, double> _radioSpoken = new(StringComparer.Ordinal);

    /// <summary>
    /// Called by every path inside MSFSBA that tunes or swaps, so the settle timer knows
    /// the change was ours. The panel field and the swap button both confirm themselves.
    ///
    /// ⚠️ Suppress by KEY, never by a category such as "ends with _SET" or "radio standbys": a
    /// value MSFSBA wrote and already spoke is redundant, and any other value moving in the
    /// same window is somebody else's news.
    ///
    /// Every key written inside the grace is held, not only the last: altitude, heading and
    /// airspeed typed in a row would otherwise have the first two spoken again by the settle.
    /// </summary>
    internal void MarkRadioSetByUs(params string[] varKeys)
    {
        _radioOwnWriteAt = DateTime.UtcNow;
        foreach (var key in varKeys) _radioOwnWrites[key] = _radioOwnWriteAt;
    }

    /// <summary>The keys MSFSBA wrote, and when; each is ours for RadioOwnWriteGraceMs.</summary>
    private readonly Dictionary<string, DateTime> _radioOwnWrites = new(StringComparer.Ordinal);

    /// <summary>Whether <paramref name="key"/> was written by MSFSBA inside the grace.</summary>
    internal bool WrittenByUs(string key, DateTime now) =>
        _radioOwnWrites.TryGetValue(key, out var at) &&
        (now - at).TotalMilliseconds < RadioOwnWriteGraceMs;

    /// <summary>
    /// The selected value a GFC 700 mode OVERWRITES as it engages: VS syncs its reference to
    /// the current vertical speed, FLC to the current airspeed. Null for every other mode.
    /// </summary>
    internal static string? ApTargetSyncedBy(string modeKey, bool on) => !on ? null : modeKey switch
    {
        "DA40_AP_VS" => "DA40_AP_VS_SET",
        "DA40_AP_FLC" => "DA40_AP_IAS_SET",
        _ => null
    };

    /// <summary>
    /// MSFSBA pressed a mode button. ⚠️ A mode that syncs its target makes that target
    /// somebody else's news, even if MSFSBA typed it a moment ago (DA40A-24): type 500 feet
    /// per minute and press VS, and the GFC 700 syncs the reference to the current 0. Dropped
    /// as our own echo, that 0 would leave the aeroplane level on a climb the pilot heard set.
    /// </summary>
    internal void NoteOwnApModePress(string modeKey, bool on)
    {
        if (on) ForgetSyncedTarget(modeKey);
    }

    /// <summary>
    /// A GFC 700 mode row arrived (per frame). Stamps the mode change, and on the OFF-to-ON
    /// edge only does what <see cref="NoteOwnApModePress"/> does, so VS or FLC engaged from
    /// the bezel speaks its sync too. Never on a repeat: in VS already, a rate typed now is
    /// our own echo.
    /// </summary>
    internal void NoteApModeRow(string modeKey, double value)
    {
        bool on = value >= 0.5;
        bool was = _apModeOn.TryGetValue(modeKey, out bool w) && w;
        _apModeOn[modeKey] = on;
        _apModeChangedAt = DateTime.UtcNow;
        if (on && !was) ForgetSyncedTarget(modeKey);
    }

    private readonly Dictionary<string, bool> _apModeOn = new(StringComparer.Ordinal);

    private void ForgetSyncedTarget(string modeKey)
    {
        string? synced = ApTargetSyncedBy(modeKey, on: true);
        if (synced == null) return;
        _radioOwnWrites.Remove(synced);
        // Names kept on the sync's read-back ("Selected vertical speed 0"), as for any sync.
        _apModeChangedAt = DateTime.UtcNow;
    }

    /// <summary>
    /// The display window tuned a radio and has already spoken the result.
    ///
    /// Same grace as a typed set, reached from the one place that knows WHICH frequency a
    /// knob turn moved - the window reads the change off the Coherent socket, which is the
    /// only fast source, and the settle announcer would otherwise repeat it a second later
    /// off the 1 Hz batch.
    /// </summary>
    internal void MarkRadioTunedByWindow(string varKey) => MarkRadioSetByUs(varKey);

    /// <summary>
    /// A standby FREQUENCY the pilot typed, which the panel field already read back - never
    /// an autopilot selected value, which shares the "_SET" suffix and nothing else.
    /// </summary>
    /// <remarks>
    /// Used only by its test, which pins which keys are radio standbys. The suppression goes by
    /// key (see <see cref="MarkRadioSetByUs"/>), never by this category.
    /// </remarks>
    internal static bool IsRadioStandbyKey(string key)
        => key.StartsWith("DA40_RADIO_", StringComparison.Ordinal)
           && key.EndsWith("_SET", StringComparison.Ordinal);

    /// <summary>
    /// An autopilot setter just SPOKE <paramref name="value"/>: that is now what the pilot last
    /// heard, so the settle measures the next change from it.
    ///
    /// ⚠️ Without this a sync back to the old value is lost and the echo spoken instead
    /// (DA40A-25): with FLC on, 76 is typed and the GFC 700 syncs the reference back to the
    /// current 70. The 70 matches the last settled value and is dropped as noise, while the 76
    /// is still queued: "Selected airspeed 76" over a target of 70.
    /// </summary>
    internal void MarkApTargetSpoken(string varKey, double value)
    {
        MarkRadioSetByUs(varKey);
        _radioSpoken[varKey] = value;
    }

    /// <summary>A value queued for the settle, for the suite.</summary>
    internal double? PendingRadioValue(string varKey) =>
        _radioPending.TryGetValue(varKey, out double v) ? v : null;

    /// <summary>
    /// Queues a delivered value for the settle; false when there is nothing to say. Pure of the
    /// timer so the suite can drive it.
    /// </summary>
    internal bool StageRadioValue(string varKey, double value)
    {
        // A first reading is not a change. Without this, the first batch after a connect
        // reads all eight frequencies at a pilot who has touched nothing.
        if (!_radioSpoken.ContainsKey(varKey))
        {
            _radioSpoken[varKey] = value;
            return false;
        }

        // Below half a COM channel there is nothing to say - that is float noise on the
        // wire, not a tuning step. A value BACK where the pilot last heard it also takes any
        // queued value with it: a knob turned away and back, or a target synced back to the
        // value its setter had replaced, leaves nothing new, and the queued one is stale.
        if (Math.Abs(value - _radioSpoken[varKey]) < 0.005)
        {
            _radioPending.Remove(varKey);
            return false;
        }

        _radioPending[varKey] = value;
        return true;
    }

    private bool NoteRadioChange(string varKey, double value, ScreenReaderAnnouncer announcer)
    {
        if (!RadioLabels.ContainsKey(varKey)) return false;

        _radioAnnouncer = announcer;

        if (!StageRadioValue(varKey, value)) return true;

        // The autopilot's selected values settle on their own, shorter timer: their feed is
        // per-frame, the radios' is 1 Hz (see ApSettleMs and RadioSettleMs).
        bool ap = IsApSelectedKey(varKey);
        ref var timer = ref (ap ? ref _apSettleTimer : ref _radioSettleTimer);
        if (timer == null)
        {
            timer = new System.Windows.Forms.Timer { Interval = ap ? ApSettleMs : RadioSettleMs };
            timer.Tick += ap
                ? (_, _) => UnderLoadSettle(_radioAnnouncer, () => FlushRadioSettle(apOnly: true))
                : (_, _) => UnderLoadSettle(_radioAnnouncer, () => FlushRadioSettle(apOnly: false));
        }

        // Stop-then-start is what makes it a settle rather than a repeat.
        timer.Stop();
        timer.Start();
        return true;
    }

    private System.Windows.Forms.Timer? _apSettleTimer;

    private void FlushRadioSettle(bool apOnly)
    {
        (apOnly ? _apSettleTimer : _radioSettleTimer)?.Stop();

        var pending = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var kv in _radioPending)
            if (IsApSelectedKey(kv.Key) == apOnly) pending[kv.Key] = kv.Value;
        foreach (var key in pending.Keys) _radioPending.Remove(key);
        if (pending.Count == 0) return;

        bool ours = (DateTime.UtcNow - _radioOwnWriteAt).TotalMilliseconds < RadioOwnWriteGraceMs;
        foreach (var kv in pending) _radioSpoken[kv.Key] = kv.Value;
        if (_radioAnnouncer == null) return;

        // Only the keys MSFSBA wrote and already read back are dropped. A swap marks no key
        // (AnnounceSwap), so the ACTIVE frequency it moves is still spoken, and so is a
        // heading bug turned on hardware in the same window.
        if (ours)
        {
            var now = DateTime.UtcNow;
            foreach (var key in pending.Keys.ToList()) if (WrittenByUs(key, now)) pending.Remove(key);
            if (pending.Count == 0) return;
        }

        // A course the CDI is not on moved without the knob (a NAV 2 OBS while flying GPS):
        // nothing the pilot is flying changed, so it is not news. Until the CDI source has
        // been delivered every course may speak, never dropped on a guess.
        var cdiCourses = CdiCourseKeys();
        foreach (var key in CourseKeys)
            if (Array.IndexOf(cdiCourses, key) < 0) pending.Remove(key);
        if (pending.Count == 0) return;

        // The Ctrl+M mute is checked HERE, not left to the caller. This speaks from a
        // TIMER, and the generic monitor gate only wraps ProcessSimVarUpdate - a callback
        // outside that wrap would keep talking after the pilot un-ticked the row. Same
        // rule the altimeter settle and the A32NX armed-altitude flush follow.
        var muted = Settings.SettingsManager.Current.DA40DisabledMonitorVariablesSet;
        foreach (var key in RadioLabels.Keys)
            if (muted.Contains(key)) pending.Remove(key);
        if (pending.Count == 0) return;

        // Immediate, as the barometric settle is: this is the value the knob came to rest on,
        // moments after the pilot stopped turning, and must not queue behind the display
        // window's own read-backs (DA40A-9).
        // A target the autopilot moved itself as a mode engaged (VS syncs to the current
        // vertical speed, FLC to the current airspeed) keeps its name: a bare "0" right after
        // VS engages is nothing a pilot can place.
        // A sync is queued instead (SettledValueInterrupts): it follows the read-back of the press
        // that caused it rather than cutting it off.
        bool modeSync = (DateTime.UtcNow - _apModeChangedAt).TotalMilliseconds < ApModeSyncMs;
        string said = ComposeSettled(pending, keepNames: modeSync);
        if (said.Length == 0) return;
        if (SettledValueInterrupts(modeSync)) _radioAnnouncer.AnnounceImmediate(said);
        else _radioAnnouncer.Announce(said);
    }

    /// <summary>
    /// A heading or course as the G1000 draws it: three digits, and north as 360, never 000
    /// (the HDG box says 360°).
    /// </summary>
    internal static string HeadingWords(double degrees)
    {
        int d = ((int)Math.Round(degrees) % 360 + 360) % 360;
        return (d == 0 ? 360 : d).ToString("000", System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Whether a settled value interrupts (DA40A-9). A knob at rest does: the pilot is waiting for
    /// it. A value a mode or the CDI moved by itself (<see cref="ApModeSyncMs"/>) waits its turn,
    /// or "Course 206" would cut off the window's own "Navigation source LOC1" when the CDI is
    /// switched with the PFD softkey. Pure so the suite can pin it.
    /// </summary>
    internal static bool SettledValueInterrupts(bool modeSync) => !modeSync;

    /// <summary>How long after a GFC 700 mode change a target that moves is that mode's sync.</summary>
    private const int ApModeSyncMs = 2000;

    /// <summary>When a GFC 700 mode last changed (set from the mode rows as they arrive).</summary>
    private DateTime _apModeChangedAt = DateTime.MinValue;

    /// <summary>
    /// The settled values as one utterance. Pure so the suite can pin it.
    ///
    /// One utterance when several moved: a swap changes active AND standby together, and two
    /// announcements a breath apart is how a pilot loses the first.
    ///
    /// One autopilot value alone is just the value ("250", DA40A-21): the knob the pilot
    /// turned already says which value it is. Two selected values settling together keep
    /// their names, because two bare numbers would not say which was which. Radios always
    /// keep theirs - "COM 1 standby" is which radio, not decoration.
    /// </summary>
    internal static string ComposeSettled(IReadOnlyDictionary<string, double> pending, bool keepNames = false)
    {
        int apCount = 0;
        foreach (var key in pending.Keys) if (IsApSelectedKey(key)) apCount++;

        var parts = new List<string>();
        foreach (var kv in RadioLabels)
        {
            if (!pending.TryGetValue(kv.Key, out double f)) continue;

            // A COM frequency needs three decimals (8.33 kHz) and a NAV frequency two, the
            // same as the typed read-back ("NAV 1 standby 110.50"). A heading or course
            // is three digits, as the bug is read everywhere else ("005"); anything else is
            // whole.
            bool com = kv.Key.IndexOf("RADIO_COM", StringComparison.Ordinal) >= 0;
            bool nav = kv.Key.IndexOf("RADIO_NAV", StringComparison.Ordinal) >= 0;
            bool angle = kv.Key == "DA40_AP_HDG_SET" || kv.Value == "Course";
            string value = angle
                ? HeadingWords(f)
                : f.ToString(com ? "0.000" : nav ? "0.00" : "0", System.Globalization.CultureInfo.InvariantCulture);

            parts.Add(IsApSelectedKey(kv.Key) && apCount == 1 && !keepNames ? value : kv.Value + " " + value);
        }
        return string.Join(". ", parts);
    }

    /// <summary>Stops the settle timer. Called when the aircraft is switched away.</summary>
    private void StopRadioAnnounce()
    {
        try { _radioSettleTimer?.Stop(); _radioSettleTimer?.Dispose(); } catch { }
        _radioSettleTimer = null;
        try { _apSettleTimer?.Stop(); _apSettleTimer?.Dispose(); } catch { }
        _apSettleTimer = null;
        _radioPending.Clear();
    }
}
