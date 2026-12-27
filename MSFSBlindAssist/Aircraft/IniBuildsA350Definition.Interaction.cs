using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.Aircraft.A350;
using MSFSBlindAssist.Aircraft.A350.Display;
using MSFSBlindAssist.SimConnect;
using MSFSBlindAssist.Utils.Logging;

namespace MSFSBlindAssist.Aircraft;

/// <summary>
/// Writes: every panel row is claimed here, so MainForm's generic paths (SetLVar's data-definition write) never touch an
/// A350 control. What the pilot does is confirmed once, only with what the screen reader cannot say ([CORE-7]): a press
/// whose label shows no state says "&lt;name&gt; pressed", as the A380's momentary buttons and MainForm's generic button do; a
/// step of an encoder with a value line says the value it left; errors, and a switch the aircraft did not move, are said.
/// </summary>
public partial class IniBuildsA350Definition
{
    /// <summary>How long a switch pick waits before it is read back: one batch period plus the aircraft applying it.
    /// The iniBuilds A300's judgment; the A350's own read-back measured 1.5 s for GALLEY (2026-10-26).</summary>
    public const int ToggleReadBackMs = 1500;

    /// <summary>How long a read-back waits for a fresh value.</summary>
    public const int ReadoutTimeoutMs = 2500;

    private readonly A350CommandedState _commanded = new();

    /// <summary>Steps still owed after a wait that has not finished (a hold button's release, a spring switch's
    /// return), keyed by run, so <see cref="Dispose"/> can let go first.</summary>
    private readonly Dictionary<int, IReadOnlyList<A350Step>> _owed = new();
    private int _nextRunId;

    /// <summary>Each row's latest run: an earlier run of the same row stops at its next wait.</summary>
    private readonly Dictionary<string, int> _latestRunByRow = new(StringComparer.Ordinal);

    /// <summary>Each row's latest pick, its target, and whether a delivery has reached it since.</summary>
    private readonly Dictionary<string, (int Pick, double Target, bool Reached)> _pendingPicks = new(StringComparer.Ordinal);
    private int _pickSeq;

    /// <summary>Where the press being handled came from: <see cref="A350PressOrigin.Panel"/> (the main window's panel, which calls
    /// <see cref="HandleUIVariableSet"/> directly) unless <see cref="PressRow"/> or the First Officer's write set another for its
    /// press; back to Panel after each.</summary>
    internal A350PressOrigin CurrentOrigin { get; private set; } = A350PressOrigin.Panel;

    public override bool HandleUIVariableSet(string varKey, double value, SimVarDefinition varDef,
        SimConnectManager simConnect, ScreenReaderAnnouncer announcer) =>
        PanelWrite(varKey, value, simConnect, announcer) != A350WriteOutcome.NoSuchRow;   // no row is a base variable: MainForm's generic path

    /// <summary>The panel's write path (the panel's, a window's or a hotkey's press) and what it came to.</summary>
    private A350WriteOutcome PanelWrite(string varKey, double value, SimConnectManager simConnect, ScreenReaderAnnouncer announcer)
    {
        if (IsEcamKey(varKey)) SdKeyPressed();   // the SD's page may change: the display windows' reader holds STATUS (re-review M1)
        return WriteRow(varKey, value, simConnect, announcer);
    }

    /// <summary>A row's name as the press's own words say it: its label in the panel for a press on the main window's panel, which
    /// names its side already (D5), else its full name.</summary>
    private string SaidName(string key, string fullName) =>
        CurrentOrigin == A350PressOrigin.Panel && GetVariables().TryGetValue(key, out var def) ? def.LabelInPanel : fullName;

    /// <summary>An RMP tuning panel's standby field (<see cref="A350RmpTuning"/>) takes the pilot's text as typed, so its decimal separator
    /// and its digit count stay ("121,9" on a German Windows, "21900" with the leading 1 left out); every other field is parsed by MainForm.</summary>
    public override bool HandleUITypedText(string varKey, string text, SimVarDefinition varDef, SimConnectManager simConnect,
        ScreenReaderAnnouncer announcer)
    {
        if (!_rows.TryGetValue(varKey, out var row) || !A350RmpTuning.TryParse(varKey, out int rmp, out int line, out bool swap) || swap)
            return base.HandleUITypedText(varKey, text, varDef, simConnect, announcer);
        TuneStandby(row, rmp, line, text, simConnect, announcer);
        return true;
    }

    /// <summary>A typed standby frequency: refused aloud when it is none in the band, else tuned on the panel's own RMP.</summary>
    private A350WriteOutcome TuneStandby(A350PlacedRow row, int rmp, int line, string text, SimConnectManager sim, ScreenReaderAnnouncer announcer)
    {
        if (!A350RmpTuning.TryParseFrequency(text, out int hz))
        {
            announcer.Announce(A350RmpTuning.RangeRefusal);
            return A350WriteOutcome.Refused;
        }
        return StartPanelTune(row, rmp, line, hz, sim, announcer);
    }

    /// <summary>A panel row's write and what it came to; a refusal is spoken, and is a claimed row to MainForm but no write to the First
    /// Officer (<see cref="ApplyForFirstOfficer"/>).</summary>
    internal virtual A350WriteOutcome WriteRow(string varKey, double value, SimConnectManager simConnect, ScreenReaderAnnouncer announcer)
    {
        // An RMP's tuning row (A350RmpTuning): its swap, or a standby given as a number rather than as the text typed in the panel's field
        // (HandleUITypedText), read back into the digits it was.
        if (_rows.TryGetValue(varKey, out var tuningRow) && A350RmpTuning.TryParse(varKey, out int rmp, out int line, out bool swap))
            return swap
                ? StartPanelTune(tuningRow, rmp, line, null, simConnect, announcer)
                : TuneStandby(tuningRow, rmp, line, double.IsFinite(value) ? value.ToString("R", System.Globalization.CultureInfo.InvariantCulture) : "",
                    simConnect, announcer);
        if (!_rows.TryGetValue(varKey, out var row) || row.Control is not { } control)
            return A350WriteOutcome.NoSuchRow;
        _sim = simConnect;

        // The runway condition knob's pull, its turn and its push ([A350-41]): the knob's own pump, never a plan.
        if (IsRunwayConditionRow(varKey))
            return WorkRunwayConditionKnob(row, value, simConnect, announcer);
        if (_typed.TryGetValue(varKey, out var field))
            return HandleTyped(row, field, value, simConnect, announcer);
        if (varKey is CaptainPullRow or FirstOfficerPullRow)
            _baroPulls++;   // a side the pilot pulls has not left STD unasked
        if (MovesIsisStd(varKey, simConnect) && DisplayPanels.FirstOrDefault(d => d.Key == SfdDisplay) is { Gauge: { } sfd } isis)
            Pfd?.Pressed(sfd, isis.Index);   // the ISIS's draw from before it says nothing of its STD now
        int standbyUnit = StandbyUnitOf(varKey);

        // An option the aircraft is built without: the cockpit hides its controls and clears their variables.
        if (A350Options.For(control.Id) is { } option && Cached(simConnect, option.Key) is double fitted && fitted < 0.5)
        {
            announcer.Announce(option.NotFitted);
            ReRead(row.Key, simConnect);
            return A350WriteOutcome.NotFitted;
        }

        if (row.Action == A350RowAction.Press && A350WritePlan.IsLatched(control))
            return HandleLatched(row, control, simConnect, announcer);

        // An ND mode or range knob steps to the pick (2.0.0 encoders): its own run, never a plan of one write.
        if (row.Action == A350RowAction.Set && A350SteppedSelector.ForRow(row.Key) is { } stepped)
        {
            var steppedOutcome = HandleStepped(row, stepped, value, simConnect, announcer);
            if (steppedOutcome == A350WriteOutcome.Sent)
                NoteOwnLamps(control);
            return steppedOutcome;
        }

        var plan = row.Action switch
        {
            A350RowAction.Set => A350WritePlan.ForSet(control, value, CurrentValue(row.Key, simConnect)),
            A350RowAction.Press => A350WritePlan.ForPress(control),
            A350RowAction.Increase => A350WritePlan.ForStep(control, increase: true),
            A350RowAction.Decrease => A350WritePlan.ForStep(control, increase: false),
            _ => A350Plan.Refused(A350WritePlan.NotSettableRefusal),
        };
        // A spring switch returns to its rest, so the position to remember is the rest.
        double? commanded = row.Action != A350RowAction.Set ? null
            : control.Kind == A350Kinds.Spring ? control.StateForPosition(control.Rest ?? 1)
            : value;
        if (row.Action is A350RowAction.Press or A350RowAction.Set)
            ArmUnitButtonEcho(control);   // the baro unit selector's pick: before the write, so its echo can never arrive first
        var outcome = Execute(row, plan, simConnect, announcer, commanded);
        if (outcome != A350WriteOutcome.Sent)
            return outcome;   // refused, already there or unavailable: nothing was written
        NoteClearPress(row.Key);
        DisplayKeyPress.Note(row.Key, DateTime.UtcNow);   // a display key's press: the move that follows is its own echo (A350UnitChangeCallout)
        NoteOwnLamps(control);   // its lights follow the pilot's own press or pick: its label says them
        if (CurrentOrigin == A350PressOrigin.FirstOfficer)
            _modes.HoldFirstOfficerPress(row.Key, Clock());   // R24: the First Officer's step line says a knob's new mode

        if (standbyUnit > 0 && ReadStandbyKeyBack(standbyUnit, row, announcer)) { }   // said once its screen shows it
        else if (row.Action == A350RowAction.Press && A350UnitStates.PowerKeys.TryGetValue(row.Key, out var powered))
            _ = ConfirmPowerKeyAsync(row, powered, announcer, ++_powerSeq);
        else if (row.Action == A350RowAction.Press && !IsConfirmedOtherThanPressed(row.Key))
            announcer.Announce($"{SaidName(row.Key, row.Name)} pressed");
        else if (row.Action is A350RowAction.Increase or A350RowAction.Decrease)
            ConfirmStep(row, control, announcer);

        if (_movedReadBack && commanded is double target && control.Kind is A350Kinds.Toggle or A350Kinds.Command or A350Kinds.Selector)
            _ = CheckMovedAsync(row, target, simConnect, announcer, ++_pickSeq);
        return A350WriteOutcome.Sent;
    }

    /// <summary>Whether a press row is confirmed by something other than "&lt;name&gt; pressed" (review 2026-10-29, panels minor 3): its
    /// label's state, which the screen reader says (its lights, its held record, its button state), or, for an FCU knob's push and pull,
    /// whose labels show no state (the owner, 2026-11-25), the mode call-out or the First Officer's step line (R24). Otherwise the press
    /// is confirmed "&lt;name&gt; pressed". A knob row being here is deliberate: do not take it out because its label shows nothing.</summary>
    private bool IsConfirmedOtherThanPressed(string rowKey) =>
        _held.ContainsKey(rowKey) || _buttonLamps.ContainsKey(rowKey) || _buttonStates.ContainsKey(rowKey);

    /// <summary>How long a pressed display power key waits for its unit to change state, and how often it looks. The display service
    /// reads the units every tick of <see cref="A350PfdMonitor.PeriodMs"/> (500 ms, set there), so the wait spans two readings and a
    /// margin: 2 s, never more than 3 s, so a press that changes nothing is confirmed promptly.</summary>
    public const int PowerKeyWaitMs = 2 * A350PfdMonitor.PeriodMs + 1000, PowerKeyPollMs = 250;

    private readonly Dictionary<string, int> _powerPress = new(StringComparer.Ordinal);   // the UI thread's own: each key's latest press
    private int _powerSeq;

    /// <summary>A display power key's press: whether "&lt;name&gt; pressed" is still owed. When the unit's state changes within the wait
    /// (any other state, Starting included) the label's repaint is the read-back, which the screen reader says (as for every button whose
    /// label shows its state, <see cref="IsConfirmedOtherThanPressed"/>), so nothing is spoken here; when it does not change (a failed
    /// unit that stays failed), or no state was ever read, the press says "&lt;name&gt; pressed". A newer press of the key supersedes this one.</summary>
    private async Task ConfirmPowerKeyAsync(A350PlacedRow row, A350Unit unit, ScreenReaderAnnouncer announcer, int press)
    {
        string name = SaidName(row.Key, row.Name);   // taken now, as the toggle read-back takes it
        var before = UnitStateNow(unit);   // a state whose readings have lapsed is nothing read: "pressed" at once
        _powerPress[row.Key] = press;
        try
        {
            if (before is null)
            {
                announcer.Announce($"{name} pressed");   // nothing read yet: no state to say, never a guess
                return;
            }
            for (int waited = 0; waited < PowerKeyWaitMs; waited += PowerKeyPollMs)
            {
                await Delay(PowerKeyPollMs);
                if (_disposed || _powerPress.GetValueOrDefault(row.Key) != press)
                    return;
                if (UnitStateNow(unit) is not { } now)
                    break;   // the readings lapsed mid-wait: no state the label shows, so "pressed" below
                if (now != before)
                    return;   // the label repainted with its unit's new state: that is what the reader says
            }
            announcer.Announce($"{name} pressed");
        }
        catch (Exception ex)
        {
            Log.Warn("A350", $"Read-back of {row.Key} failed: {ex.Message}");
        }
        finally
        {
            if (_powerPress.GetValueOrDefault(row.Key) == press) _powerPress.Remove(row.Key);
        }
    }

    /// <summary>An encoder step: the value it leaves is said once the run of steps settles (<see cref="ReleaseStepReadbacks"/>);
    /// an encoder whose value nothing reads says "&lt;name&gt; pressed" at once.</summary>
    private void ConfirmStep(A350PlacedRow row, A350Control control, ScreenReaderAnnouncer announcer)
    {
        string valueKey = A350Readouts.KeyFor(control);
        if (_values.TryGetValue(valueKey, out var line))
        {
            // The name is taken now: the value is said once the steps settle, after this press's origin is gone.
            _stepReadbacks[valueKey] = (Clock(), _sim is { } sim ? Cached(sim, valueKey) : null, false, SaidName(valueKey, line.Name));
            _stepAnnouncer = announcer;
        }
        else
            announcer.Announce($"{SaidName(row.Key, row.Name)} pressed");
    }

    /// <summary>The FCU's AP 1 row, which the universal auto-autopilot engage presses.</summary>
    private const string Ap1Row = "A350_FCU_AP_1";

    /// <summary>Either autopilot engaged, as the FCU's AP 1 and AP 2 lights read it (their rules' <c>L:INI_ap1_on</c>,
    /// <c>L:INI_ap2_on</c>): an engaged one known is engaged; both read off is not; anything else is unknown
    /// ([FO-18]: unread is null, never false).</summary>
    public override bool? IsAutopilotEngaged(SimConnectManager simConnect)
    {
        double? ap1 = Cached(simConnect, KeyForInput("INI_ap1_on")), ap2 = Cached(simConnect, KeyForInput("INI_ap2_on"));
        if (ap1 >= 0.5 || ap2 >= 0.5)
            return true;
        return ap1 is double && ap2 is double ? false : null;
    }

    /// <summary>The universal auto-autopilot engage: the press the FCU's own AP 1 row makes, its lights then the pilot's
    /// (the FMA call-out says the engagement), and only on a definite OFF: the button flips, so a press while engaged would
    /// disconnect it ([FO-17], [FO-18]). No floor of its own: the A380 sets none, and the closed loop reports a press the
    /// aircraft refuses (the A350's own lowest engage height is on the sim list).</summary>
    public override void EngageAutopilot(SimConnectManager simConnect)
    {
        if (IsAutopilotEngaged(simConnect) != false || !_rows.TryGetValue(Ap1Row, out var row) || row.Control is not { } control
            || !CanLand(simConnect))
            return;
        var plan = A350WritePlan.ForPress(control);
        if (plan.Refusal != null || plan.IsEmpty)
            return;
        _sim = simConnect;
        _ = RunAsync(RunKey(row), plan.Steps, simConnect);
        NoteOwnLamps(control);
    }

    /// <summary>A toggle: retried at the toggle aircraft's pace, never on an unread state.</summary>
    public override int AutopilotEngageRetryIntervalMs => ToggleAutopilotEngageRetryIntervalMs;
    public override bool AutopilotEngageWaitsForState => true;

    /// <summary>Latched hold buttons MSFSBA pressed down, by row, with the run their release is owed under (sent if the
    /// aircraft is switched away or the app closes while one is held).</summary>
    private readonly Dictionary<string, int> _heldRows = new(StringComparer.Ordinal);

    /// <summary>A button the pilot presses and holds (<see cref="A350WritePlan.IsLatched"/>): a press holds it down when
    /// the cockpit shows it released, and lets it go when the cockpit shows it held (after a flight load, or a hold made
    /// in the cockpit, the cockpit is the record), never on a timer. Its label says which once the cockpit's record
    /// arrives, asked for at once so the reader says it.</summary>
    /// <param name="hold">Down or up whatever the cockpit reads (the First Officer's held tests), else as the cockpit shows it.</param>
    private A350WriteOutcome HandleLatched(A350PlacedRow row, A350Control control, SimConnectManager sim, ScreenReaderAnnouncer announcer, bool? hold = null)
    {
        if (!CanLand(sim))
        {
            announcer.Announce($"{SaidName(row.Key, row.Name)} unavailable");
            return A350WriteOutcome.Unavailable;
        }
        string heldKey = KeyForInput(A350WritePlan.HeldVarFor(control)!);
        bool down = hold ?? !(_commanded.Resolve(heldKey, Cached(sim, heldKey), Clock()) is double now && A350WritePlan.IsHeldDown(control, now));
        foreach (var step in (down ? A350WritePlan.ForHoldDown(control) : A350WritePlan.ForHoldUp(control)).Steps)
            if (step is A350CalcStep calc)
                Send(sim, calc.Rpn);
        _commanded.Record(heldKey, A350WritePlan.HeldValue(control, down), Clock());   // a second press before the record arrives lets go
        if (_heldRows.Remove(row.Key, out int earlier))
            _owed.Remove(earlier);   // one release owed per button at most
        if (down)
        {
            int run = ++_nextRunId;
            _heldRows[row.Key] = run;
            _owed[run] = A350WritePlan.ForHoldUp(control).Steps;
        }
        if (control.Id.StartsWith("MSFSBA_REFUEL_PRESELECT_", StringComparison.Ordinal))
        {
            _preselectMoves++;
            if (!down) _ = SayPreselectedAsync(announcer);
        }
        NoteClearPress(row.Key);
        NoteOwnLamps(control);
        ReRead(heldKey, sim);
        return A350WriteOutcome.Sent;
    }

    /// <summary>The ECAM panel's keys that take a line off the E/WD: CLR, EMER CANCEL, and C/L, which validating a procedure's CLEAR
    /// line takes the alert off with (the owner, 2026-11-26: "Yes, quiet").</summary>
    private static readonly IReadOnlySet<string> ClearRows = new HashSet<string>(StringComparer.Ordinal)
    {
        "A350_ECAM_CLEAR_LEFT", "A350_ECAM_CLEAR_RIGHT", "A350_ECAM_EMER_CANCEL", "A350_ECAM_CHECKLIST_LEFT", "A350_ECAM_CHECKLIST_RIGHT",
    };

    /// <summary>A press of CLR, EMER CANCEL or C/L sent, whoever pressed it (the panel, a window, a hotkey, the First Officer): a line the
    /// E/WD drops now is not said cleared (plan 28, D12).</summary>
    private void NoteClearPress(string rowKey)
    {
        if (ClearRows.Contains(rowKey)) Ecam?.NoteClearPress();
    }

    /// <summary>How long a typed value's click is given to land before it is read back.</summary>
    public const int TypedReadBackMs = 600;

    /// <summary>A typed value (<see cref="A350TypedEntry"/>): refused aloud, or written one step short and clicked to,
    /// then read back, corrected when the click landed elsewhere, and confirmed as the cockpit shows it (a numeric
    /// confirmation always speaks, [CORE-7]).</summary>
    private A350WriteOutcome HandleTyped(A350PlacedRow row, A350TypedField field, double value, SimConnectManager sim,
        ScreenReaderAnnouncer announcer)
    {
        double? Read(string name) => Cached(sim, KeyForInput(name));
        var plan = A350TypedEntry.Plan(field, value, Read);
        if (plan.Refusal != null)
        {
            announcer.Announce(plan.Refusal);
            return A350WriteOutcome.Refused;
        }
        // On its own STD the ISIS moves for nothing written ([A350-14]): say so, as the Altimeter entry does, never a write that reads back unchanged.
        bool? isisStd = field == A350TypedEntry.IsisQnh ? IsisOnStd() : null;
        if (isisStd == true)
        {
            announcer.Announce(A350BaroEntry.IsisOnStdRefusal);
            return A350WriteOutcome.Refused;
        }
        if (field == A350TypedEntry.IsisQnh && IsisKnobTaken() is { } taken)
        {
            announcer.Announce(taken);
            return A350WriteOutcome.Refused;
        }
        if (!CanLand(sim))
        {
            announcer.Announce($"{SaidName(row.Key, row.Name)} unavailable");
            return A350WriteOutcome.Unavailable;
        }
        if (field == A350TypedEntry.IsisQnh && isisStd == null && IsisDrawPending())
        {
            int run = ++_nextRunId;   // the row's run from now: a newer entry, waiting or not, supersedes this one while it waits
            _latestRunByRow[row.Key] = run;
            _ = IsisTypedAfterDrawAsync(row, field, value, run, Read, sim, announcer);
        }
        else
            _ = TypedAsync(row, value, plan, Read, sim, announcer);
        return A350WriteOutcome.Sent;
    }

    /// <summary>The ISIS QNH typed just after MSFSBA pressed a key that moves the ISIS's STD: planned again, and refused or sent, once the
    /// ISIS is drawn since (<see cref="IsisOnStdSettledAsync"/>; review 2026-11-17: writing blind could read back unchanged). Stands down
    /// quietly when a newer entry took the row or the aircraft went while it waited (review 3).</summary>
    private async Task IsisTypedAfterDrawAsync(A350PlacedRow row, A350TypedField field, double value, int run, Func<string, double?> read,
        SimConnectManager sim, ScreenReaderAnnouncer announcer)
    {
        string name = SaidName(row.Key, row.Name);   // taken before the wait, while the press's origin stands
        try
        {
            bool? onStd = await IsisOnStdSettledAsync();
            if (_disposed || _latestRunByRow.GetValueOrDefault(row.Key) != run)
                return;
            if (onStd == true)
            {
                announcer.Announce(A350BaroEntry.IsisOnStdRefusal);
                return;
            }
            if (IsisKnobTaken() is { } taken)
            {
                announcer.Announce(taken);
                return;
            }
            var plan = A350TypedEntry.Plan(field, value, read);   // leaving STD brings back the setting underneath
            if (plan.Refusal != null)
            {
                announcer.Announce(plan.Refusal);
                return;
            }
            if (!CanLand(sim))
            {
                announcer.Announce($"{name} unavailable");
                return;
            }
            await TypedAsync(row, value, plan, read, sim, announcer);
        }
        catch (Exception ex)
        {
            Log.Warn("A350", $"The ISIS QNH entry after the ISIS's draw failed: {ex.Message}");
        }
    }

    /// <param name="echoRows">The rows whose windows this run can move, when more than its own (a linked entry's copies).</param>
    /// <param name="pulled">Whether the pilot pulled a baro since the run began (an altimeter entry's), so a preset gone from view is no news.</param>
    private async Task TypedAsync(A350PlacedRow row, double typed, A350TypedPlan plan, Func<string, double?> read,
        SimConnectManager sim, ScreenReaderAnnouncer announcer, IReadOnlyList<string>? echoRows = null, Func<bool>? pulled = null)
    {
        int run = ++_nextRunId;
        _latestRunByRow[row.Key] = run;
        bool Superseded() => _disposed || _latestRunByRow.GetValueOrDefault(row.Key) != run;
        void ArmEcho()
        {
            foreach (var key in echoRows ?? new[] { row.Key })
                ArmTypedEcho(key);
            if (echoRows == null)
                ArmQnhFollow(row.Key);   // one side's QNH: the other side following it to the same setting stays quiet (owner check 41)
        }
        try
        {
            ArmEcho();
            foreach (var step in plan.Steps)
            {
                if (step is A350CalcStep calc)
                    Send(sim, calc.Rpn);
                else if (step is A350DelayStep delay)
                {
                    await Delay(delay.Milliseconds);
                    if (Superseded())
                        return;
                }
            }
            if (plan.Stepper is { } stepper)
            {
                await StepAsync(row, typed, plan, stepper, read, sim, announcer, Superseded, ArmEcho, pulled);
                return;
            }
            string key = KeyForInput(plan.ReadBackVar);
            await Delay(TypedReadBackMs);
            if (Superseded())
                return;
            double? shown = await ReadFresh(sim, key, ReadoutTimeoutMs);
            if (shown is double landed && !plan.Reached(landed) && !Superseded())
            {
                Log.Debug("A350", $"{row.Key}: the click landed {A350WritePlan.Format(landed)}, not {A350WritePlan.Format(plan.Target)}; corrected");
                ArmEcho();
                Send(sim, plan.Correction.Rpn);   // e.g. a 1000 ft altitude step, or the managed speed's own preset
                await Delay(TypedReadBackMs);
                if (Superseded())
                    return;
                shown = await ReadFresh(sim, key, ReadoutTimeoutMs);
            }
            if (Superseded())
                return;
            ArmEcho();   // the confirmation is the value's one sentence: a late echo stays quiet
            if (shown is not double now)
                announcer.Announce(NotConfirmed(row, typed));   // no read-back: sent, never "selected"
            else if (plan.Reached(now))
                announcer.Announce(plan.Confirm(now, read));
            else
                announcer.Announce($"{LineName(row.Name)} did not take {A350WritePlan.Format(typed)}. {plan.Confirm(now, read)}");
        }
        catch (Exception ex)
        {
            Log.Warn("A350", $"A typed value for {row.Key} failed: {ex.Message}");
        }
    }

    /// <summary>Clicks toward a value read between clicks (<see cref="A350TypedStepper"/>): said when the knob shows none,
    /// else confirmed as the cockpit shows it once reached, or what it shows after the last round.</summary>
    private async Task StepAsync(A350PlacedRow row, double typed, A350TypedPlan plan, A350TypedStepper stepper,
        Func<string, double?> read, SimConnectManager sim, ScreenReaderAnnouncer announcer, Func<bool> superseded, Action armEcho,
        Func<bool>? pulled)
    {
        double? now = null;
        for (int round = 0; round <= A350TypedStepper.MaxRounds; round++)
        {
            await Delay(A350TypedStepper.SettleMs);
            if (superseded())
                return;
            // An unread flag or value is no answer: never "shows no preset", never silence (review 2026-10-29).
            if (await ReadFresh(sim, KeyForInput(stepper.ShowVar), ReadoutTimeoutMs) is not double shownFlag)
            {
                if (!superseded())
                    announcer.Announce(NotConfirmed(row, typed));
                return;
            }
            if (shownFlag < 0.5)
            {
                if (pulled?.Invoke() != true)   // pulled meanwhile: the preset went out of view because the pilot used it
                    announcer.Announce(stepper.NotShown);
                return;
            }
            now = await ReadFresh(sim, KeyForInput(stepper.ValueVar), ReadoutTimeoutMs);
            if (superseded())
                return;
            if (now is not double value)
            {
                announcer.Announce(NotConfirmed(row, typed));
                return;
            }
            int clicks = (int)Math.Round(stepper.Target - value);
            if (clicks == 0 || round == A350TypedStepper.MaxRounds)
                break;
            for (int i = 0; i < Math.Abs(clicks); i++)
            {
                armEcho();
                Send(sim, stepper.Click(Math.Sign(clicks)).Rpn);
                await Delay(A350TypedStepper.GapMs);
                if (superseded())
                    return;
            }
        }
        if (now is not double shown)
            return;
        armEcho();
        announcer.Announce(plan.Reached(shown)
            ? plan.Confirm(shown, read)
            : $"{LineName(row.Name)} did not take {A350WritePlan.Format(typed)}. {plan.Confirm(shown, read)}");
    }

    private const string CaptainQnhRow = "A350_CAPT_QNH_SET", FirstOfficerQnhRow = "A350_FO_QNH_SET", SfdDisplay = "A350_DISP_SFD";

    private const string CaptainPullRow = "A350_EFIS_QNH_PRESSURE_SELECTOR_LEFT_PULL", FirstOfficerPullRow = "A350_EFIS_QNH_PRESSURE_SELECTOR_RIGHT_PULL";

    /// <summary>Each entry's number: a newer entry stops an older one's remaining targets.</summary>
    private int _baroEntry;

    /// <summary>The baro pulls the pilot asked for (either side's pull row), counted so an entry knows one came while it ran.</summary>
    private int _baroPulls;

    /// <summary>The ISIS's own STD, from its display; tests replace it.</summary>
    internal Func<bool?>? IsisStdRead { get; set; }

    /// <summary>The ISIS's STD/CHANGE key: after its press the ISIS's STD is unknown until its display is drawn again (review 2026-11-17).</summary>
    internal const string IsisStdKeyRow = "A350_ISIS_KNOB_BUTTON_1";

    private const string CaptainPushRow = "A350_EFIS_QNH_PRESSURE_SELECTOR_LEFT_PUSH", FirstOfficerPushRow = "A350_EFIS_QNH_PRESSURE_SELECTOR_RIGHT_PUSH";

    /// <summary>Whether a row moves the ISIS's own STD: its STD/CHANGE key, and at LINKED INSTR 2 (or unread) a side's push, which puts it on
    /// STD, or pull, which takes it off ([A350-13]; review 2026-11-17, 2).</summary>
    private bool MovesIsisStd(string varKey, SimConnectManager sim)
    {
        if (varKey == IsisStdKeyRow) return true;
        if (varKey is not (CaptainPushRow or FirstOfficerPushRow or CaptainPullRow or FirstOfficerPullRow)) return false;
        return Cached(sim, KeyForInput(A350BaroEntry.LinkedVar)) is not double link || Math.Abs(link - 2) < 0.5;
    }

    private bool? IsisOnStd() => IsisStdRead != null ? IsisStdRead() : A350BaroEntry.IsisOnStd(DisplayLines(SfdDisplay, sincePress: true));

    /// <summary>How long an ISIS entry waits at most, after MSFSBA pressed a key that moves the ISIS's STD, for the ISIS drawn since: the
    /// monitor draws it every tick while a press waits (500 ms plus the reading, a tick about 1.2 s at worst), the
    /// first draw counting 600 ms after the press; the bound is for a reader that stalled (review 2026-11-17, 3).</summary>
    internal const int IsisStdWaitMs = 6000;

    /// <summary>Whether the ISIS has a draw, but none since MSFSBA's last press of a key that moves its STD.</summary>
    private bool IsisDrawPending() => IsisStdRead == null && DisplayPanels.FirstOrDefault(d => d.Key == SfdDisplay) is { Gauge: { } gauge } sfd
        && !IsDark(sfd) && Pfd?.Latest(gauge, sfd.Index) != null && Pfd.LatestSincePress(gauge, sfd.Index) == null;

    /// <summary>The ISIS's STD (<see cref="IsisOnStd"/>), waiting up to <see cref="IsisStdWaitMs"/> for a draw since such a press.</summary>
    private async Task<bool?> IsisOnStdSettledAsync()
    {
        for (int waited = 0; IsisDrawPending() && waited < IsisStdWaitMs; waited += 100)
            await Delay(100);
        return IsisOnStd();
    }

    /// <summary>The ISIS's line in the Altimeter window: STD where its display shows it (the setting then holds 1013.25, which says nothing),
    /// else the setting the sim holds.</summary>
    internal string? IsisBaroText(SimConnectManager simConnect) =>
        IsisOnStd() == true ? "STD" : FcuWindowText("ISIS QNH setting", simConnect);

    /// <summary>A side's baro unit read fresh, never from the 1 Hz cache (every decision of the Altimeter window's Unit pick, final
    /// review I2 and follow-up R17): true for inches (0), false for hectopascals (1, measured on 2.0.0 as <see cref="A350ButtonStates"/> reads it), null while unread.
    /// The read is also what the side's unit row plans its set from while it is fresh, so a press the read decided is never judged
    /// against an older cache.</summary>
    internal async Task<bool?> BaroUnitInchesFreshAsync(int side, SimConnectManager sim)
    {
        if (_disposed)
            return null;
        // The definition's read-out timeout, as every other fresh read here: a batch-covered variable answers on its next batch,
        // up to one 1 s stream period, so a shorter wait could miss it (follow-up R17.1).
        if (await ReadFresh(sim, KeyForInput($"XMLVAR_Baro_Selector_HPA_{side}"), ReadoutTimeoutMs) is not double unit)
            return null;
        _commanded.Record(CommandKey(UnitRows[side - 1]), unit, Clock());
        return unit < 0.5;
    }

    /// <summary>The Altimeter window's QNH, as one entry (<see cref="A350BaroEntry"/>): a refusal is said once and nothing is sent; else each
    /// target runs after the one before it has finished, the windows it can move quiet for its own confirmation, and afterwards a side that was on
    /// STD and no longer is, with no pull asked, is said. The next Enter stops what is left of this one.</summary>
    internal async Task PressBaroEntry(double typed, SimConnectManager sim, ScreenReaderAnnouncer announcer)
    {
        _sim = sim;
        int entry = ++_baroEntry, pulls = _baroPulls;
        double? Read(string name) => Cached(sim, KeyForInput(name));
        bool? isisStd;
        try { isisStd = await IsisOnStdSettledAsync(); }
        catch (Exception ex)
        {
            Log.Warn("A350", $"The altimeter entry's ISIS read failed: {ex.Message}");
            isisStd = null;
        }
        if (_disposed || entry != _baroEntry)
            return;   // a newer entry, or the aircraft gone, while it waited for the ISIS (review 2026-11-17, 3)
        var plan = A350BaroEntry.Plan(typed, Read, isisStd, IsisKnobTaken());
        if (plan.Refusal != null)
        {
            announcer.Announce(plan.Refusal);
            return;
        }
        if (!CanLand(sim))
        {
            announcer.Announce("Altimeter unavailable");
            return;
        }
        IReadOnlyList<string>? echoRows = plan.Linked ? new[] { CaptainQnhRow, FirstOfficerQnhRow } : null;
        try
        {
            foreach (var target in plan.Targets)
            {
                if (_disposed || entry != _baroEntry)
                    return;
                await TypedAsync(_rows[target.Field.Key], typed, target.Plan, Read, sim, announcer,
                    target.Field == A350TypedEntry.IsisQnh ? null : echoRows, () => _baroPulls != pulls);
            }
            foreach (int side in plan.SidesOnStd)
            {
                if (_disposed || entry != _baroEntry)
                    return;
                if (await ReadFresh(sim, KeyForInput($"XMLVAR_Baro{side}_Mode"), ReadoutTimeoutMs) is not double mode || Math.Abs(mode - 3) < 0.5)
                    continue;   // unread: nothing is known to have left it
                if (await ReadFresh(sim, KeyForInput($"KOHLSMAN SETTING MB:{side}"), ReadoutTimeoutMs) is double mb
                    && Read($"XMLVAR_Baro_Selector_HPA_{side}") is double unit && !_disposed && entry == _baroEntry)
                {
                    // A pull asked meanwhile (with LINKED INSTR one pull moves both): the side's QNH, which the entry's own echo kept quiet.
                    ArmTypedEcho(side == 1 ? CaptainQnhRow : FirstOfficerQnhRow);
                    announcer.Announce(A350BaroEntry.AfterStd(side, mb, unit, pulled: _baroPulls != pulls));
                }
            }
            if (plan.Notice != null && !_disposed && entry == _baroEntry)
                announcer.Announce(plan.Notice);
        }
        catch (Exception ex)
        {
            Log.Warn("A350", $"The altimeter entry failed: {ex.Message}");
        }
    }

    /// <summary>A typed value whose read-back never came: sent, never confirmed as taken (review 2026-10-29: a lost read
    /// after a missed click left the dial at 11900 and confirmed 12000).</summary>
    private static string NotConfirmed(A350PlacedRow row, double typed) =>
        $"{LineName(row.Name)} {A350WritePlan.Format(typed)} sent, not confirmed";

    /// <summary>The value to plan from: what MSFSBA just commanded while it is fresh, else the cache. "All thrust levers"
    /// is both levers, each so read: one position only while they agree, none while they are split, so a pick always
    /// writes (review 2026-10-29: its state variable is lever 1's angle, and with lever 2 elsewhere a pick sent nothing).</summary>
    private double? CurrentValue(string key, SimConnectManager sim)
    {
        if (key == A350LeverSpeech.AllLevers)
            return CurrentValue(A350LeverSpeech.Lever1, sim) is double one && CurrentValue(A350LeverSpeech.Lever2, sim) is double two
                && Math.Abs(one - two) < A350WritePlan.SameValueTolerance ? one : null;
        return _commanded.Resolve(CommandKey(key), Cached(sim, key), Clock());
    }

    /// <summary>What a row's commanded position is kept under: its state variable, so two rows that flip one variable
    /// share one hold (a hold kept per row let the second plan from a stale cache and flip the first back).</summary>
    private string CommandKey(string rowKey) =>
        _rows.TryGetValue(rowKey, out var row) && row.Control?.StateVar is { Length: > 0 } stateVar ? stateVar : rowKey;

    /// <summary>The holds a pick of a row sets: its own, and for "All thrust levers" each lever's.</summary>
    private IEnumerable<string> CommandKeys(string rowKey) => rowKey == A350LeverSpeech.AllLevers
        ? new[] { CommandKey(A350LeverSpeech.Lever1), CommandKey(A350LeverSpeech.Lever2) }
        : new[] { CommandKey(rowKey) };

    /// <summary>Runs a plan, or refuses it aloud; true when its steps were sent.</summary>
    private A350WriteOutcome Execute(A350PlacedRow row, A350Plan plan, SimConnectManager sim, ScreenReaderAnnouncer announcer,
        double? commandedValue)
    {
        if (plan.Refusal != null)
        {
            announcer.Announce(A350WritePlan.SpokenRefusal(row.Name, plan.Refusal));
            ReRead(row.Key, sim);
            return A350WriteOutcome.Refused;
        }
        if (plan.IsEmpty)
            return A350WriteOutcome.AlreadyThere;   // the screen reader has said so
        if (!CanLand(sim))
        {
            announcer.Announce($"{SaidName(row.Key, row.Name)} unavailable");
            ReRead(row.Key, sim);
            return A350WriteOutcome.Unavailable;
        }
        if (commandedValue is double target)
            foreach (var key in CommandKeys(row.Key))
                _commanded.Record(key, target, Clock());
        _ = RunAsync(RunKey(row), plan.Steps, sim);
        return A350WriteOutcome.Sent;
    }

    /// <summary>What a run takes over: the switch its control writes, so both nudges of one trim switch are one switch (review
    /// 2026-10-29: the first nudge's release cut a second nudge short); a row whose control names no event, itself.</summary>
    private static string RunKey(A350PlacedRow row) => row.Control?.Event is { Length: > 0 } evt ? evt : row.Key;

    /// <summary>Runs a plan's steps on the UI thread (each await resumes there, so SimConnect is never used from a
    /// pool thread, [SIM-20]). A later run of the same switch (<see cref="RunKey"/>) takes over: the earlier run's steps
    /// after its wait are dropped.</summary>
    private async Task RunAsync(string rowKey, IReadOnlyList<A350Step> steps, SimConnectManager sim)
    {
        int run = ++_nextRunId;
        _latestRunByRow[rowKey] = run;
        try
        {
            for (int i = 0; i < steps.Count; i++)
            {
                if (_disposed)
                    return;
                switch (steps[i])
                {
                    case A350CalcStep calc:
                        Send(sim, calc.Rpn);
                        break;
                    case A350DelayStep delay:
                        if (delay.OwesRest)
                            _owed[run] = steps.Skip(i + 1).ToList();   // a hold's release, sent if the definition goes
                        else
                            _owed.Remove(run);                          // a menu walk's next clicks: abandoned, never burst
                        await Delay(delay.Milliseconds);
                        _owed.Remove(run);
                        if (_latestRunByRow.GetValueOrDefault(rowKey) != run)
                            return;
                        break;
                }
            }
        }
        catch (Exception ex)
        {
            Log.Warn("A350", $"A control write failed: {ex.Message}");
        }
        finally
        {
            _owed.Remove(run);
        }
    }

    /// <summary>Sends every owed step at once (the aircraft is switched away or the app is closing).</summary>
    private void ReleaseOwedSteps()
    {
        var sim = _sim;
        if (sim == null)
            return;
        foreach (var steps in _owed.Values.ToList())
            foreach (var step in steps)
                if (step is A350CalcStep calc)
                    Send(sim, calc.Rpn);
        _owed.Clear();
    }

    /// <summary>A delivery that reaches a pending pick's target: the switch moved, whatever it does next.</summary>
    private void NotePickReached(string key, double value)
    {
        if (_pendingPicks.TryGetValue(key, out var p) && !p.Reached && Math.Abs(value - p.Target) < A350WritePlan.SameValueTolerance)
            _pendingPicks[key] = p with { Reached = true };
    }

    /// <summary>
    /// Reads a picked switch back once it has had time to move. When the aircraft ignored the write, the combo would
    /// keep the pick while the switch stayed put, and the next pick would be planned from it: so the row is read again,
    /// the stayed position is remembered, and it is said once, as the MD-11, the iFly 737 and the A300 say it
    /// ("BAT 1 did not move"). A reading that is none of the switch's positions is neither said nor remembered.
    /// </summary>
    private async Task CheckMovedAsync(A350PlacedRow row, double target, SimConnectManager sim,
        ScreenReaderAnnouncer announcer, int pick)
    {
        if (row.Key == A350LeverSpeech.AllLevers)
        {
            await CheckLeversMovedAsync(target, sim, announcer, pick);
            return;
        }
        _pendingPicks[row.Key] = (pick, target, false);
        string name = SaidName(row.Key, row.Name);   // taken now: the read-back comes after the press's origin is reset (deferred 9)
        bool Superseded() => !_pendingPicks.TryGetValue(row.Key, out var p) || p.Pick != pick || p.Reached;
        try
        {
            await Delay(ToggleReadBackMs);
            if (_disposed || Superseded())
                return;
            if (await ReadFresh(sim, row.Key, ReadoutTimeoutMs) is not double now
                || _disposed
                || Superseded()
                || row.Control!.PositionForState(now) is null
                || Math.Abs(now - target) < A350WritePlan.SameValueTolerance)
                return;
            _commanded.Record(CommandKey(row.Key), now, Clock());
            ReRead(row.Key, sim);
            announcer.Announce($"{name} did not move" + (GuardBlocks(row, target, sim) ? ": its guard is closed" : ""));
        }
        catch (Exception ex)
        {
            Log.Warn("A350", $"Read-back of {row.Key} failed: {ex.Message}");
        }
        finally
        {
            if (_pendingPicks.TryGetValue(row.Key, out var p) && p.Pick == pick)
                _pendingPicks.Remove(row.Key);
        }
    }

    /// <summary>The switches a closed guard holds, and the states it holds them from: the ELT's set code puts TEST/RESET (0) back while its
    /// guard is shut and takes ARM and ON whatever the guard (2026-11-17). EMER CANCEL's guard covers a held button, never read back here.</summary>
    private static readonly IReadOnlyDictionary<string, (string Guard, double[] Blocked)> Guards = new Dictionary<string, (string, double[])>
    {
        ["A350_ELT"] = ("A350_ELT_GUARD", new[] { 0.0 }),
    };

    /// <summary>Whether the guard over a switch reads closed and holds it from <paramref name="target"/> (<see cref="Guards"/>), the
    /// guard's state read by its own spoken position, as a sighted pilot sees the guard over the switch.</summary>
    private bool GuardBlocks(A350PlacedRow row, double target, SimConnectManager sim) =>
        Guards.TryGetValue(row.Key, out var g)
        && g.Blocked.Any(b => Math.Abs(b - target) < A350WritePlan.SameValueTolerance)
        && _rows.TryGetValue(g.Guard, out var guard) && guard.Control is { } control
        && Cached(sim, guard.Key) is double state && control.PositionForState(state) is double position
        && A350PanelLayout.PositionWords(control).TryGetValue(control.StateForPosition(position), out var word) && word == "Closed";

    /// <summary>"All thrust levers" read back as both levers: the one that stayed is named ("Thrust lever 2 did not move"),
    /// both "All thrust levers did not move", and each stayed lever's position is remembered. Never cut short by a delivery
    /// reaching the pick: the row's own variable is lever 1's angle, which says nothing of lever 2 (review 2026-10-29: a
    /// lever 2 that did not follow was never said); only a newer pick of the row supersedes it.</summary>
    private async Task CheckLeversMovedAsync(double target, SimConnectManager sim, ScreenReaderAnnouncer announcer, int pick)
    {
        string all = A350LeverSpeech.AllLevers;
        _pendingPicks[all] = (pick, target, false);
        bool Superseded() => !_pendingPicks.TryGetValue(all, out var p) || p.Pick != pick;
        try
        {
            await Delay(ToggleReadBackMs);
            if (_disposed || Superseded())
                return;
            var stayed = new List<int>();
            foreach (var (lever, number) in new[] { (A350LeverSpeech.Lever1, 1), (A350LeverSpeech.Lever2, 2) })
            {
                if (await ReadFresh(sim, lever, ReadoutTimeoutMs) is not double now || _disposed || Superseded())
                    return;   // unread: nothing is known to have stayed
                if (Math.Abs(now - target) >= A350WritePlan.SameValueTolerance)
                {
                    stayed.Add(number);
                    _commanded.Record(CommandKey(lever), now, Clock());
                    ReRead(lever, sim);
                }
            }
            if (stayed.Count == 0)
                return;
            ReRead(all, sim);
            announcer.Announce(stayed.Count == 2 ? "All thrust levers did not move" : $"Thrust lever {stayed[0]} did not move");
        }
        catch (Exception ex)
        {
            Log.Warn("A350", $"Read-back of the thrust levers failed: {ex.Message}");
        }
        finally
        {
            if (_pendingPicks.TryGetValue(all, out var p) && p.Pick == pick)
                _pendingPicks.Remove(all);
        }
    }
}
