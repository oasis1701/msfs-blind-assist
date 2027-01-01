using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Aircraft.Citation680;

/// <summary>
/// The readings that speak through the definition's own settle rather than the generic path: values that move
/// while they are set (radios, squawk, selected values, courses, baros, trims, the reverser doors; [C680-45])
/// and the gear gauge's one line ([C680-46]). Also the fire lights the CAS already says ([C680-47]).
/// Each such reading keeps its own Ctrl+M row, which its flush checks itself: it speaks from a timer, outside
/// MainForm's mute wrap.
/// </summary>
public partial class SkywardC680Definition
{
    // ==================================================================================
    // Settled readings ([C680-45])
    // ==================================================================================

    // Filled as each definition builds its variables (definitions can be built on several threads at once).
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, byte> SettledReadouts = new(StringComparer.Ordinal);
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, byte> TouchscreenSetReadouts = new(StringComparer.Ordinal);

    /// <summary>The keys spoken after the settle, for the tests.</summary>
    public static IReadOnlyCollection<string> SettledReadoutKeys => SettledReadouts.Keys.ToArray();

    /// <summary>
    /// Marks a reading that SPEAKS once its value has settled ("COM 1 Active: 118.300"): Continuous and announced
    /// (so it is in the batch for the hotkeys and has its own Ctrl+M row), spoken by <see cref="C680Settle"/>, never
    /// by the generic path. <paramref name="touchscreen"/>: a touchscreen window reads back its own change of it,
    /// so a change inside that window's read-back is not said twice.
    /// </summary>
    private static void Settle(Dictionary<string, SimVarDefinition> v, string key, bool touchscreen = false)
    {
        if (!v.TryGetValue(key, out var def)) throw new ArgumentException($"no variable {key} to settle", nameof(key));
        def.UpdateFrequency = UpdateFrequency.Continuous;
        def.IsAnnounced = true;
        SettledReadouts.TryAdd(key, 0);
        if (touchscreen) TouchscreenSetReadouts.TryAdd(key, 0);
    }

    private readonly C680Settle _settle = new();
    private readonly System.Diagnostics.Stopwatch _settleClock = System.Diagnostics.Stopwatch.StartNew();
    private System.Windows.Forms.Timer? _settleTimer;
    private ScreenReaderAnnouncer? _settleAnnouncer;

    /// <summary>How long after BA spoke a value itself (Ctrl+A, Ctrl+B …) its settle stays quiet, and how long a touchscreen read-back covers.</summary>
    internal const int OwnWriteGraceMs = 3000;
    private readonly Dictionary<string, DateTime> _spokenByUs = new(StringComparer.Ordinal);

    /// <summary>A dialog just confirmed these values out loud; their settle does not say them again (CORE-7).</summary>
    internal void MarkSpokenByUs(params string[] keys)
    {
        foreach (var k in keys) _spokenByUs[k] = DateTime.UtcNow;
    }

    private bool SpokenByUs(string key, DateTime now)
        => _spokenByUs.TryGetValue(key, out var at) && (now - at).TotalMilliseconds < OwnWriteGraceMs;

    /// <summary>A settled reading or a gear leg: staged for the settle, never the generic path. False for any other key.</summary>
    /// <remarks><paramref name="adoptSilently"/>: the re-baseline after a flight load or a reconnect
    /// (<see cref="OnSimContextReset"/>): the reading becomes what was last said, unspoken.</remarks>
    private bool StageAnnouncement(string key, double value, ScreenReaderAnnouncer announcer, bool adoptSilently = false)
    {
        if (IsGearLeg(key))
        {
            _settleAnnouncer = announcer;
            bool allRead = Has(GearLegKeys[0]) && Has(GearLegKeys[1]) && Has(GearLegKeys[2]);
            if (allRead && adoptSilently)
                _settle.Adopt(GearMuteKey, C680GearIndication.Compose(Live(GearLegKeys[0]), Live(GearLegKeys[1]), Live(GearLegKeys[2])));
            else if (allRead
                && C680GearIndication.Feed(_settle, GearMuteKey, Live(GearLegKeys[0]), Live(GearLegKeys[1]), Live(GearLegKeys[2]), _settleClock.ElapsedMilliseconds) is { } now
                && !IsMuted(GearMuteKey))
                announcer.Announce(now);
            RunSettleTimer();
            return true;
        }
        if (!SettledReadouts.ContainsKey(key)) return false;
        _settleAnnouncer = announcer;
        if (adoptSilently) { _settle.Adopt(key, SettledText(key, value)); return true; }
        _settle.Stage(key, SettledText(key, value), _settleClock.ElapsedMilliseconds);
        // A press this row confirms: once its words move, the settle's line is the confirmation. Unchanged words decide
        // nothing (the delivery can predate the press: the courses come through the 1 Hz mirror); the deadline does.
        _pressAwait.Delivered(key, willSpeak: _settle.IsPending(key));
        RunSettleTimer();
        return true;
    }

    // ==================================================================================
    // A press a settled row confirms ([C680-25], [C680-45])
    // ==================================================================================

    private readonly C680PressAwait _pressAwait = new();

    /// <summary>
    /// A press whose confirmation is a settled row's change (a standby knob click, a course knob, a trim button): if
    /// no delivery moves the row's words within <see cref="C680PressAwait.NoDeliveryMs"/> (a 0.3125 hPa click the
    /// whole-hPa display does not show, a sync onto the same course, a knob at its stop), "&lt;name&gt; pressed" is
    /// said instead, so every press gives feedback, once.
    /// </summary>
    private void AwaitPressConfirmation(string buttonKey, ScreenReaderAnnouncer announcer)
    {
        if (PressReadBackNow(buttonKey) is not { } row) return;
        if (!SettledReadouts.ContainsKey(row)) { AwaitStateRowConfirmation(buttonKey, row, announcer); return; }
        if (!GetVariables().TryGetValue(buttonKey, out var def)) return;
        _settleAnnouncer = announcer;
        long token = _pressAwait.Await(row, $"{def.DisplayName} pressed");
        After(C680PressAwait.NoDeliveryMs, () =>
        {
            if (_pressAwait.Expire(row, token) is { } pressed) announcer.Announce(pressed);
        });
    }

    /// <summary>
    /// A press whose confirmation is a state row's change (AT and the autothrottle state, a STARTER and its starter, an
    /// acknowledge and its master lamp, EXT PWR and its light): if the row's value has not moved within
    /// <see cref="C680PressAwait.NoDeliveryMs"/>, "&lt;name&gt; pressed" is said, as for a settled row, so a press the
    /// aircraft refuses (AT with the engines off, live check 2026-12-14) is still heard once ([C680-25]). Left out: a
    /// button that speaks its own result or has its own unchanged line (Speed Units, <see cref="SpeedUnitsUnchangedLine"/>),
    /// the FMA's pseudo row, a row the batch does not keep current, an unread row, and a First Officer write
    /// (<see cref="ScreenReaderAnnouncer.OwnerMute"/>: the step's line is the one voice).
    /// </summary>
    private void AwaitStateRowConfirmation(string buttonKey, string row, ScreenReaderAnnouncer announcer)
    {
        if (announcer.OwnerMute || !AwaitsStateRow(buttonKey, row) || !GetVariables().TryGetValue(buttonKey, out var def)) return;
        if (RowNow(row) is not { } before) return;
        long token = _pressAwait.Await(row, $"{def.DisplayName} pressed", before);
        After(C680PressAwait.NoDeliveryMs, () =>
        {
            if (_pressAwait.Expire(row, token) is { } pressed) announcer.Announce(pressed);
        });
    }

    /// <summary>Whether a press confirmed by <paramref name="row"/> waits on its value (<see cref="AwaitStateRowConfirmation"/>). For the tests too.</summary>
    internal bool AwaitsStateRow(string buttonKey, string row)
        => row != buttonKey && row != FmaMuteKey && buttonKey != SpeedUnitsKey && !SettledReadouts.ContainsKey(row)
           && GetVariables().TryGetValue(row, out var rowDef) && rowDef.UpdateFrequency == UpdateFrequency.Continuous;

    // ==================================================================================
    // The standby baro in the unit the standby shows ([C680-45])
    // ==================================================================================

    internal const string StandbyBaroUnitsKey = "C680_SAI_UNITS";

    /// <summary>
    /// The standby baro as C680_SAI.js draws it (updateBaroPressure): whole hPa ("1014 hPa", JavaScript's toFixed(0)
    /// rounds half up) or, with L:SW_SOV_GH3900_QNH at 1, inHg to hundredths ("29.96 inHg"). Invariant culture. Pure.
    /// </summary>
    internal static string StandbyBaroWords(double millibars, bool inHg)
        => inHg
            ? FormattableString.Invariant($"{Math.Round(millibars / AltimeterPhrase.HpaPerInHg, 2, MidpointRounding.AwayFromZero):0.00} inHg")
            : FormattableString.Invariant($"{Math.Round(millibars, MidpointRounding.AwayFromZero):0} hPa");

    private bool TryStandbyBaroDisplay(string varKey, double value, out string displayText)
    {
        displayText = varKey == "C680_SAI_BARO" ? StandbyBaroWords(value, Live(StandbyBaroUnitsKey) >= 0.5) : string.Empty;
        return displayText.Length > 0;
    }

    private void RunSettleTimer()
    {
        if (!_settle.HasPending) return;
        if (_settleTimer == null)
        {
            _settleTimer = new System.Windows.Forms.Timer { Interval = 200 };
            _settleTimer.Tick += (_, _) => FlushSettled();
        }
        if (!_settleTimer.Enabled) _settleTimer.Start();
    }

    private void FlushSettled()
    {
        var due = _settle.Flush(_settleClock.ElapsedMilliseconds);
        if (!_settle.HasPending) _settleTimer?.Stop();
        if (due.Count == 0 || _settleAnnouncer == null) return;
        var now = DateTime.UtcNow;
        var readBacks = TouchscreenReadBacksWithin(now);
        string said = ComposeSettled(MergeSharedCourse(due.Where(d => SettledSpeaks(d.key, d.text, now, readBacks))), _ => true, SettledName);
        if (said.Length > 0) _settleAnnouncer.Announce(said);
    }

    private const string CourseLeftKey = "C680_CRS1", CourseRightKey = "C680_CRS2", CourseBothKey = "C680_CRS_BOTH";

    /// <summary>
    /// Both PFDs on their FMS show the one GPS OBS course (C680SwitchMirror.CourseOf), so either knob moves both rows
    /// together: said once as "Both PFD Courses: 009", never as the side the pilot did not turn (live check 2026-12-06,
    /// 9b). Two courses that moved to different values (each on its own NAV) stay apart. Pure.
    /// </summary>
    internal static IReadOnlyList<(string key, string text)> MergeSharedCourse(IEnumerable<(string key, string text)> due)
    {
        var list = due.ToList();
        int l = list.FindIndex(d => d.key == CourseLeftKey), r = list.FindIndex(d => d.key == CourseRightKey);
        if (l < 0 || r < 0 || list[l].text != list[r].text) return list;
        list[Math.Min(l, r)] = (CourseBothKey, list[l].text);
        list.RemoveAt(Math.Max(l, r));
        return list;
    }

    /// <summary>
    /// The settled readings as ONE line, in the order they moved: a swap moves active and standby together, and two
    /// lines a breath apart lose the first. "Name: value" each; the gear's line is already whole. Pure, for the tests.
    /// </summary>
    internal static string ComposeSettled(IEnumerable<(string key, string text)> due, Func<string, bool> speaks, Func<string, string?> name)
        => string.Join(". ", due.Where(d => speaks(d.key)).Select(d => name(d.key) is { } n ? $"{n}: {d.text}" : d.text));

    private string? SettledName(string key) => key == GearMuteKey ? null : key == CourseBothKey ? "Both PFD Courses"
        : GetVariables().TryGetValue(key, out var def) ? def.DisplayName : key;

    /// <summary>Whether a settled reading is said: not muted in Ctrl+M, not just said by BA itself, not just read back by a touchscreen window, and in use.</summary>
    private bool SettledSpeaks(string key, string text, DateTime now, IReadOnlyList<string> readBacks)
        => !IsMuted(key) && !SpokenByUs(key, now)
           && !(TouchscreenSetReadouts.ContainsKey(key) && readBacks.Any(r => ReadBackSaid(r, text)))
           && SpeedTargetInUse(key, Live("C680_AP_SPD_IS_MACH") >= 0.5);

    /// <summary>
    /// Whether a touchscreen read-back said this settled value itself: the value's words stand in it as a whole number
    /// (no digit or decimal point either side), so "STBY 118.305" covers "118.305" but not "118.30", and a knob's name
    /// ("COM1 Freq, push: COM 1 or 2, hold: swap"), a page title ("PFD Home") or a field typed before the Enter covers nothing.
    /// Of presses and typed keys only the window's LAST read-back counts: the digits of a squawk heard while typing
    /// are not the set. Of knob turns every read-back within the grace counts (<see cref="TouchscreenReadBacksWithin"/>):
    /// a held knob says many values, and one it paused on settles after the knob has moved on ("COM 1 Standby:
    /// 128.600" while the knob read 128.575, 2026-12-17). Pure.
    /// </summary>
    internal static bool ReadBackSaid(string readBack, string settledText)
    {
        if (string.IsNullOrEmpty(readBack) || string.IsNullOrEmpty(settledText)) return false;
        for (int at = readBack.IndexOf(settledText, StringComparison.OrdinalIgnoreCase); at >= 0;
             at = readBack.IndexOf(settledText, at + 1, StringComparison.OrdinalIgnoreCase))
        {
            int end = at + settledText.Length;
            bool openLeft = at == 0 || !IsNumberChar(readBack[at - 1]);
            bool openRight = end == readBack.Length || !IsNumberChar(readBack[end]) || (readBack[end] == '.' && (end + 1 == readBack.Length || !char.IsDigit(readBack[end + 1])));
            if (openLeft && openRight) return true;
        }
        return false;
    }

    private static bool IsNumberChar(char c) => char.IsDigit(c) || c == '.';

    /// <summary>The speed target in use: knots while the units are knots, Mach while Mach; the other one follows by conversion and is not news. Pure.</summary>
    internal static bool SpeedTargetInUse(string key, bool isMach) => key switch
    {
        "C680_AP_SPD_TGT" => !isMach,
        "C680_AP_MACH_TGT" => isMach,
        _ => true
    };

    private static bool IsMuted(string key) => Settings.SettingsManager.Current.C680DisabledMonitorVariablesSet.Contains(key);

    /// <summary>Each open touchscreen window's last read-back and its knob turns' read-backs, when they came within the grace: the settle checks whether one said the value.</summary>
    private IReadOnlyList<string> TouchscreenReadBacksWithin(DateTime now)
        => _windows.Values.OfType<Forms.Citation680.C680GtcForm>()
            .Where(f => !f.IsDisposed)
            .SelectMany(f => ((now - f.LastReadBackUtc).TotalMilliseconds < OwnWriteGraceMs ? new[] { f.LastReadBackText } : Array.Empty<string>())
                .Concat(f.TurnReadBacksWithin(now, OwnWriteGraceMs)))
            .ToList();

    /// <summary>A settled reading's words, as its panel row shows it: the display override, else its own format.</summary>
    internal string SettledText(string key, double value)
        => TryGetDisplayOverride(key, value, out var shown) ? shown : OwnFormat(GetVariables()[key], value);

    // ==================================================================================
    // Rows in their own format: the spoken line and the panel row from one helper
    // ==================================================================================

    // Filled as each definition builds its variables (definitions can be built on several threads at once).
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, byte> OwnFormatRows = new(StringComparer.Ordinal);

    /// <summary>
    /// Marks a numeric status row the panel's status list shows in its own <see cref="SimVarDefinition.Format"/>, as a
    /// settled reading is: the status list's numeric default for a unit it has no case for is a whole number, so the
    /// pitch trim's -0.04 % read "-0".
    /// </summary>
    private static void ShowOwnFormat(Dictionary<string, SimVarDefinition> v, string key)
    {
        if (!v.ContainsKey(key)) throw new ArgumentException($"no variable {key} to format", nameof(key));
        OwnFormatRows.TryAdd(key, 0);
    }

    /// <summary>
    /// The units MainForm's status list already shows with their unit and decimals (its numeric switch in
    /// MainForm.Announcers.cs: volts, millibars, inHg, kHz). Those rows stay its own: the pilot and copilot baros keep "1013.25 hPa".
    /// </summary>
    private static readonly HashSet<string> StatusListUnitRows = new(StringComparer.Ordinal) { "volts", "millibars", "inHg", "kHz" };

    /// <summary>
    /// A settled reading (or a <see cref="ShowOwnFormat"/> row) on the panel's status list in the words its settle
    /// speaks: "Aileron Trim: -0.1", never the list's whole-number "-0". Not a described row, nor a unit the list formats itself.
    /// </summary>
    private bool TryOwnFormatDisplay(string key, double value, out string displayText)
    {
        displayText = string.Empty;
        // The variables first: building them fills the two sets.
        if (!GetVariables().TryGetValue(key, out var def) || (!SettledReadouts.ContainsKey(key) && !OwnFormatRows.ContainsKey(key))) return false;
        if (def.ValueDescriptions is { Count: > 0 } || StatusListUnitRows.Contains(def.Units)) return false;
        displayText = OwnFormat(def, value);
        return true;
    }

    /// <summary>
    /// A row's value in its own format (<c>value × Scale + Offset</c>), invariant culture, with no minus sign left on a
    /// zero: the trims come back to -4.7e-9 and "-0.0" is not a number a pilot reads. Pure.
    /// </summary>
    internal static string OwnFormat(SimVarDefinition def, double value)
    {
        string text = (value * def.Scale + def.Offset).ToString(string.IsNullOrEmpty(def.Format) ? "0.##" : def.Format,
            System.Globalization.CultureInfo.InvariantCulture);
        return text.StartsWith('-') && !text.Any(c => c is >= '1' and <= '9') ? text[1..] : text;
    }

    // ==================================================================================
    // Resets: one path for an aircraft switch, a flight load and a reconnect ([C680-45] "baseline first")
    // ==================================================================================

    /// <summary>
    /// After a flight load or a reconnect the definition's own announcers (the settled readings, the gear, the mode rows,
    /// the CAS-voiced lights) record without speaking until the aircraft has published and those rows have gone quiet
    /// (<see cref="C680LoadSettle"/>). The stall warning is not among them: it speaks at once. The baselines are KEPT and brought up to date, never
    /// wiped, as a value a flight load does not change is never delivered again and its next real change would be taken
    /// for a first reading. Wiping them in <see cref="ResetAnnouncementBaselines"/> instead would eat the next change:
    /// it runs after the reconnect's first batch (IAircraftDefinition).
    /// </summary>
    private readonly C680LoadSettle _rebaseline = new();

    /// <summary>
    /// Whether this delivery moves something the re-baselined announcers speak: a gear leg, a mode row, a CAS-voiced light,
    /// or a settled reading whose words change (a value drifting below its last digit is no move). Asked before the reading is adopted.
    /// </summary>
    private bool SpokenRowMoves(string key, double value)
        => IsGearLeg(key) || FmaModeRows.Contains(key) || CasVoicedLamps.ContainsKey(key)
           || (SettledReadouts.ContainsKey(key) && _settle.Spoken(key) != SettledText(key, value));

    /// <summary>A flight load or a connection drop: what waits to be said goes, and the next readings re-baseline silently.</summary>
    public override void OnSimContextReset()
    {
        base.OnSimContextReset();
        CancelPendingAnnouncements();
        _rebaseline.Begin();
    }

    /// <summary>The drop cleared the cache: the reconnect re-fires every value, each re-baselined silently.</summary>
    public override void OnVariableCacheCleared()
    {
        base.OnVariableCacheCleared();
        _rebaseline.Begin();
    }

    /// <summary>
    /// What is waiting or latched, which must not outlive the flight it belongs to: lines waiting on the settle, presses
    /// waiting on their rows, lights waiting on their CAS message, BA's own just-said marks, the yaw-damper and
    /// stall-warning latches. The baselines stay (<see cref="_rebaseline"/>).
    /// </summary>
    private void CancelPendingAnnouncements()
    {
        try { _settleTimer?.Stop(); _settleTimer?.Dispose(); } catch { }
        _settleTimer = null;
        _settle.CancelPending();
        _pressAwait.Reset();
        _yawDamperGround.Reset();
        _casLamps.CancelWaiting();
        try { _casLampTimer?.Stop(); _casLampTimer?.Dispose(); } catch { }
        _casLampTimer = null;
        _spokenByUs.Clear();
        // The shakers' last readings go with the latch: a warning cut off by the drop would otherwise be said again
        // when the first shaker comes back off while the other still reads on from before.
        _stallWarningSaid = false;
        foreach (var key in StallWarningKeys) _live.Remove(key);
    }

    /// <summary>An aircraft switch: everything above, and the baselines too: the next reading of each value is a baseline again.</summary>
    private void StopSettle()
    {
        CancelPendingAnnouncements();
        _settle.Reset();
        _casLamps.Reset();
        _modeRowBaseline.Clear();
    }

    // ==================================================================================
    // Thrust reversers: the vendor's door position, as the EIS shows it ([C680-48])
    // ==================================================================================

    /// <summary>
    /// The plugin's door position (L:SW_SOV_LH/RH_THRUST_REV_ASSY: -1 overstowed, 0 stowed, 100 deployed), which the
    /// EIS reads for T/R DEPLOY (the full-deploy switch, at 100) and the model animates the doors from.
    /// </summary>
    internal static string ReverserWords(double position)
        => Math.Round(position) >= 100 ? "Deployed" : Math.Round(position) <= 0 ? "Stowed" : "In transit";

    private static bool TryAnnounceDisplay(string varKey, double value, out string displayText)
    {
        displayText = varKey switch
        {
            "C680_REV_L_DOOR" or "C680_REV_R_DOOR" => ReverserWords(value),
            SpeedbrakeKey => SpeedbrakeWords(value),
            _ => string.Empty
        };
        return displayText.Length > 0;
    }

    // ==================================================================================
    // Speedbrakes: where they settle, whoever moved them ([C680-45])
    // ==================================================================================

    /// <summary>SPOILERS HANDLE POSITION, which the plugin drives from its hydraulic model: the speedbrakes as they are.</summary>
    internal const string SpeedbrakeKey = "C680_SPOILER";

    /// <summary>
    /// The speedbrakes in the words the panel row shows and the settle speaks: "Retracted" at 0 (whole percent, as the
    /// row's F0), else "50 percent". Invariant culture (CORE-21). Pure.
    /// </summary>
    internal static string SpeedbrakeWords(double percent)
    {
        double whole = Math.Round(percent, MidpointRounding.AwayFromZero);
        return whole <= 0 ? "Retracted" : FormattableString.Invariant($"{whole:0} percent");
    }

    // ==================================================================================
    // The gear gauge ([C680-46])
    // ==================================================================================

    private const string GearMuteKey = "C680_GEAR_IND", GearStateKey = "C680_GEAR_STATE";

    /// <summary>Nose, left, right: GEAR CENTER / LEFT / RIGHT POSITION, the gauge's three boxes.</summary>
    private static readonly string[] GearLegKeys = { "C680_GEAR_C", "C680_GEAR_L", "C680_GEAR_R" };

    private static bool IsGearLeg(string key) => Array.IndexOf(GearLegKeys, key) >= 0;

    /// <summary>A gear leg speaks the "Gear" row's line and checks that row itself ([VAR-8]), as the 757's legs do.</summary>
    public override bool IsMuteWrapExempt(string varName) => IsGearLeg(varName) || base.IsMuteWrapExempt(varName);

    private static Dictionary<string, SimVarDefinition> BuildAnnounceVariables()
    {
        var v = new Dictionary<string, SimVarDefinition>
        {
            // Never fed by the sim (its Name is its own key): it carries the gear line's mute, like the FMA row.
            [GearMuteKey] = new SimVarDefinition
            {
                Name = GearMuteKey, DisplayName = "Gear", Type = SimVarType.LVar, Units = "number",
                UpdateFrequency = UpdateFrequency.Continuous, IsAnnounced = true, ExcludeFromBatch = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Quiet", [1] = "Changed" }
            },
            // Likewise the mute of the yaw-damper ground line ([C680-50]).
            [YawDamperGroundKey] = new SimVarDefinition
            {
                Name = YawDamperGroundKey, DisplayName = "Yaw damper on the ground", Type = SimVarType.LVar, Units = "number",
                UpdateFrequency = UpdateFrequency.Continuous, IsAnnounced = true, ExcludeFromBatch = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Quiet", [1] = "Said" }
            },
            // Likewise the one mute of the stall warning, which both shakers speak (SkywardC680Definition.StallWarning.cs).
            [StallWarningMuteKey] = new SimVarDefinition
            {
                Name = StallWarningMuteKey, DisplayName = "Stall Warning", Type = SimVarType.LVar, Units = "number",
                UpdateFrequency = UpdateFrequency.Continuous, IsAnnounced = true, ExcludeFromBatch = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Quiet", [1] = "Said" }
            },
            // Likewise the mute of the waypoint passing call (SkywardC680Definition.Waypoint.cs).
            [WaypointPassingKey] = new SimVarDefinition
            {
                Name = WaypointPassingKey, DisplayName = "Waypoint Passing Call", Type = SimVarType.LVar, Units = "number",
                UpdateFrequency = UpdateFrequency.Continuous, IsAnnounced = true, ExcludeFromBatch = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Quiet", [1] = "Said" }
            },
            // Likewise the mute of the PFD message indicator's lines (SkywardC680Definition.MessageIndicator.cs).
            [MessageIndicatorKey] = new SimVarDefinition
            {
                Name = MessageIndicatorKey, DisplayName = "PFD Message Indicator", Type = SimVarType.LVar, Units = "number",
                UpdateFrequency = UpdateFrequency.Continuous, IsAnnounced = true, ExcludeFromBatch = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Quiet", [1] = "Said" }
            }
        };
        AddDerived(v, GearStateKey, "Gear Indication");
        return v;
    }

    private static bool IsAnnouncePseudoVariable(string key) => key is GearMuteKey or YawDamperGroundKey or StallWarningMuteKey or WaypointPassingKey or MessageIndicatorKey;

    // ==================================================================================
    // The yaw damper holding the rudder on the ground ([C680-50])
    // ==================================================================================

    internal const string YawDamperGroundKey = "C680_YD_GROUND";

    /// <summary>The rows the line is judged from: the YD button and the base class's ground state and ground speed.</summary>
    internal const string YawDamperKey = "C680_AP_YD", OnGroundKey = "SIM_ON_GROUND", GroundSpeedKey = "GROUND_VELOCITY";

    private readonly C680YawDamperGround _yawDamperGround = new();

    /// <summary>The announcer <see cref="Start"/> was given, for lines the definition says from the batch's own beat.</summary>
    private ScreenReaderAnnouncer? _backgroundAnnouncer;

    /// <summary>
    /// "Yaw damper on, rudder won't steer", once per roll or touchdown with the YD on ([C680-50]). Judged on every batch
    /// delivery from the cache: the ground speed never reaches <see cref="ProcessSimVarUpdate"/> (MainForm's
    /// ground-speed announcer takes it first and ends its handling there). Said from the batch's beat, outside
    /// MainForm's mute wrap, so it checks its own Ctrl+M row. Never touches the YD.
    /// </summary>
    private void CheckYawDamperOnGround()
    {
        if (_mirrorTarget is not { IsConnected: true } sc || _backgroundAnnouncer == null) return;
        if (sc.GetCachedVariableValue(YawDamperKey) is not { } yd
            || sc.GetCachedVariableValue(OnGroundKey) is not { } ground
            || sc.GetCachedVariableValue(GroundSpeedKey) is not { } speed) return;
        if (_yawDamperGround.Feed(yd >= 0.5, ground >= 0.5, speed) && !IsMuted(YawDamperGroundKey))
            _backgroundAnnouncer.Announce(C680YawDamperGround.Line);
    }

    private bool TryGearDisplay(string varKey, out string displayText)
    {
        if (varKey != GearStateKey) { displayText = string.Empty; return false; }
        displayText = GearLegKeys.All(Has)
            ? C680GearIndication.Compose(Live(GearLegKeys[0]), Live(GearLegKeys[1]), Live(GearLegKeys[2]))
            : "not yet read";
        return true;
    }

    // ==================================================================================
    // Fire lights the CAS says ([C680-47])
    // ==================================================================================

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (string message, string? suffix)> CasVoicedLamps = new(StringComparer.Ordinal);

    /// <summary>The lights whose message the CAS posts, each with that message and its suffix, for the tests.</summary>
    public static IReadOnlyDictionary<string, (string message, string? suffix)> CasVoicedLampKeys
        => new Dictionary<string, (string message, string? suffix)>(CasVoicedLamps);

    /// <summary>
    /// Marks a light whose condition the CAS posts as <paramref name="message"/> (with <paramref name="suffix"/>, its side,
    /// as SovereignMfdPlugins.js registers it): the CAS line is the one voice, as the pilot sees it on the PFD, and the
    /// light stays readable. The light speaks when the CAS cannot (unread, Ctrl+E off, that line's class muted), or does
    /// not post the message within <see cref="C680CasLampVoice.WaitMs"/> (a self-test that lights it with no message).
    /// </summary>
    private static void SaidByCas(Dictionary<string, SimVarDefinition> v, string lampKey, string message, string? suffix = null)
    {
        if (!v.TryGetValue(lampKey, out var def) || !def.IsAnnounced) throw new ArgumentException($"no announced light {lampKey}", nameof(lampKey));
        CasVoicedLamps[lampKey] = (message, suffix);
    }

    private readonly C680CasLampVoice _casLamps = new();
    private System.Windows.Forms.Timer? _casLampTimer;

    /// <summary>What the CAS does about a light's message now: cannot say it, shows it (in an unmuted class), or does not show it.</summary>
    private C680CasView CasViewFor(string key)
    {
        if (!CasVoicedLamps.TryGetValue(key, out var pair)) return C680CasView.CannotSpeak;
        if (_casMonitor is { Enabled: true, AwaitingFirstRead: true }) return C680CasView.NotYetRead;
        if (_casMonitor is not { IsReading: true, Enabled: true } cas) return C680CasView.CannotSpeak;
        return CasViewOf(cas.Current, pair.message, pair.suffix, IsCasClassMuted);
    }

    /// <summary>The view from the CAS list as read. Pure.</summary>
    internal static C680CasView CasViewOf(IEnumerable<(string cls, string text)> casLines, string message, string? suffix, Func<string, bool> classMuted)
    {
        foreach (var (cls, text) in casLines)
            if (C680CasLampVoice.Matches(text, message, suffix))
                return classMuted(cls) ? C680CasView.CannotSpeak : C680CasView.Shows;
        return C680CasView.DoesNotShow;
    }

    /// <summary>
    /// A light the CAS has a message for: spoken here, against its own last state, never on the generic path (its
    /// baseline missed the changes consumed while the CAS spoke, so a Lit after them was lost, live check 21b).
    /// False for any other key. MainForm's mute wrap covers what is said here; a Lit said after its wait checks the
    /// row's mute itself.
    /// </summary>
    private bool AnnounceCasVoicedLamp(string key, double value, ScreenReaderAnnouncer announcer)
    {
        if (!CasVoicedLamps.ContainsKey(key)) return false;
        _settleAnnouncer = announcer;
        foreach (var say in _casLamps.Deliver(key, value >= 0.5, CasViewFor(key), _settleClock.ElapsedMilliseconds))
            announcer.Announce(LampLine(key, say));
        if (_casLamps.HasWaiting && _casLampTimer == null)
        {
            _casLampTimer = new System.Windows.Forms.Timer { Interval = 250 };
            _casLampTimer.Tick += (_, _) => TickCasLamps();
        }
        if (_casLamps.HasWaiting) _casLampTimer?.Start();
        return true;
    }

    private void TickCasLamps()
    {
        foreach (var key in _casLamps.Tick(_settleClock.ElapsedMilliseconds, CasViewFor))
            if (!IsMuted(key)) _settleAnnouncer?.Announce(LampLine(key, C680LampSay.Lit));
        if (!_casLamps.HasWaiting) _casLampTimer?.Stop();
    }

    /// <summary>"Left ENG FIRE Light: Lit", in the row's own words; "APU FIRE Light: flashed" for a light on and out inside its wait.</summary>
    private string LampLine(string key, C680LampSay say)
    {
        var def = GetVariables()[key];
        if (say == C680LampSay.Flashed) return $"{def.DisplayName}: flashed";
        return def.ValueDescriptions.TryGetValue(say == C680LampSay.Lit ? 1 : 0, out var word) ? $"{def.DisplayName}: {word}" : def.DisplayName;
    }
}
