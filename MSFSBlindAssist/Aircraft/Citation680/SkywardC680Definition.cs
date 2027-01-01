using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.Hotkeys;
using MSFSBlindAssist.SimConnect;
using MSFSBlindAssist.Utils.Logging;
using System.Windows.Forms;

namespace MSFSBlindAssist.Aircraft.Citation680;

/// <summary>
/// Skyward Simulations Cessna Citation Sovereign+ (C680, MSFS 2024). No WASM: every switch is a
/// plain L:SW_SOV_* written through the calculator path, batteries/starters/run-stop are the stock
/// B: inputs, the autopilot is the stock G3000 autopilot on K: events, the four touchscreens and
/// the EFB are Coherent HTML driven by DOM clicks and the Working Title GTC H: events.
///
/// STUDY-LEVEL, NOT SIMPLIFIED. Every control a sighted pilot can reach from either seat is
/// exposed, in the vendor checklist's own words; MSFSBA reports and never decides.
/// Assessed live 2026-09-09; see docs/citation680.md and docs/citation680-variables.md.
///
/// ⚠️ Reads during development are verified through a Coherent view (tools/coherent-eval.ps1),
/// never through the SimConnect MCP's MobiFlight list — GSX crowds the vendor's names out of it.
/// </summary>
public partial class SkywardC680Definition : BaseAircraftDefinition
{
    public override string AircraftName => "Skyward Citation Sovereign+";
    public override string AircraftCode => "SKYWARD_C680";

    // The panel tree (sections, panels and what each shows) is in SkywardC680Definition.Panels.cs.

    /// <summary>
    /// The shared base variables first, as every aircraft: the ground state, the 1,000-foot and ground-speed
    /// call-outs, the landing rate, the glideslope and pitch-trim call-outs, hand fly and visual guidance all
    /// read them ([C680-22]). A C680 row reading the same quantity points at the base key, never a second
    /// batched copy of its SimVar (VAR-7): the Gear panel's ground row is <c>SIM_ON_GROUND</c>.
    /// </summary>
    protected override Dictionary<string, SimVarDefinition> BuildVariables()
    {
        var vars = GetBaseVariables();
        void Add(Dictionary<string, SimVarDefinition> more) { foreach (var kv in more) vars[kv.Key] = kv.Value; }
        Add(BuildLeftTiltVariables());
        Add(BuildRightTiltVariables());
        Add(BuildGlareshieldVariables());
        Add(BuildPedestalVariables());
        Add(BuildAvionicsVariables());
        Add(BuildBreakerVariables());
        Add(BuildCabinVariables());
        Add(BuildFurnitureVariables());
        Add(BuildSimulationVariables());
        Add(BuildCasVariables());
        Add(BuildFmaVariables());
        Add(BuildAnnounceVariables());
        Add(BuildPfdReadoutVariables());
        Add(BuildFirstOfficerVariables());
        // Each latching push's panel button, named as its row (C680Pushes): after every row it reads is built.
        AddPushButtons(vars);
        // The Pitch Trim row is the base trim call-out's own ELEVATOR TRIM POSITION (VAR-7), named as the panel names it.
        vars[ElevatorTrimKey].DisplayName = "Pitch Trim";
        return vars;
    }

    public override Dictionary<string, string> GetButtonStateMapping() => new();

    /// <summary>
    /// Both simulators' keys of a per-simulator control sit in its panel's list; the panel shows the running
    /// simulator's one (<see cref="C680ElectricalSources.Switches"/>, Unknown as 2024), as the status rows do.
    /// </summary>
    public override bool IsPanelControlVisible(string varKey, SimConnectManager? simConnect)
        => C680ElectricalSources.IsShownIn(varKey, Sim);

    /// <summary>The variables Ctrl+M lists: the other simulator's per-simulator controls left out.</summary>
    public Dictionary<string, SimVarDefinition> MonitorVariables()
        => GetVariables().Where(kv => C680ElectricalSources.IsShownIn(kv.Key, Sim)).ToDictionary(kv => kv.Key, kv => kv.Value);

    // The G3000 autopilot takes values: preselect, bug, V/S and speed are all stock SET events.
    public override FCUControlType GetAltitudeControlType() => FCUControlType.SetValue;
    public override FCUControlType GetHeadingControlType() => FCUControlType.SetValue;
    public override FCUControlType GetSpeedControlType() => FCUControlType.SetValue;
    public override FCUControlType GetVerticalSpeedControlType() => FCUControlType.SetValue;

    /// <summary>
    /// Super-mid bizjet (Vref 110 in the vendor's landing V-speed group, Vapp 117). The two heights are the
    /// airframe's, not an airliner's (2026-12-07, C680-FINDINGS/takeoff-trim-and-vg-profile.md):
    /// <list type="bullet">
    /// <item>FlareAltitudeBiasFt 4: read from flight_model.cfg as every aircraft's is (docs/visual-guidance.md, "Reading
    /// the wheel offset"; package 1.0.7): the main gear's contact points are 4 ft below the datum and 4.86 ft aft, 4.2 ft
    /// at 3 degrees. The datum sits 3.0 ft above the ground parked (PLANE ALT ABOVE GROUND 3.01, live on 2020;
    /// static_cg_height 3).</item>
    /// <item>GlideslopeAltitudeBiasFt 50: the ICAO 50 ft threshold crossing height; the datum-to-nose-antenna offset of
    /// a bizjet is a few feet and unmeasured (the 40 it had was below the TCH alone), as the DA40.</item>
    /// </list>
    /// The flare law and trigger stay the jet defaults: at Vapp 117 kt a 3 degree path sinks ~620 fpm, what the 6 s law
    /// was sized for. To judge in the first flight.
    /// <list type="bullet">
    /// <item>No RadioHeightCalloutsFt: the model calls its own radio heights (its sound.xml has the WwiseEvents
    /// aural_10 to aural_50 and aural_100 to aural_500, male and female), so visual guidance would say them twice.</item>
    /// </list>
    /// </summary>
    public override VisualGuidanceProfile GetVisualGuidanceProfile() => new()
    {
        MaxPitchRateDegPerSec = 2.5, MaxBankRateDegPerSec = 4.0,
        GlideslopeAltitudeBiasFt = 50.0, FlareAltitudeBiasFt = 4.0, FlareTriggerWheelHeightFt = 30.0,
        TonePitchRangeDeg = 10.0,
    };

    /// <summary>Pilot / Copilot, from the saved setting.</summary>
    public C680Seat.Side CurrentSeat => C680Seat.FromSetting(Settings.SettingsManager.Current.C680CrewSeat);

    // ==================================================================================
    // Writes — C680Commands builds every one ([C680-1]); the router sends them and says what a press needs said.
    // ==================================================================================

    public override bool HandleUIVariableSet(string varKey, double value, SimVarDefinition varDef,
        SimConnectManager simConnect, ScreenReaderAnnouncer announcer)
    {
        if (FirstOfficerWriteKeys.Contains(varKey)) return HandleFirstOfficerWrite(varKey, value, simConnect);
        if (PitchTrimButtons.Contains(varKey) && value >= 0.5)
        {
            RunCommands(varKey, value, simConnect);
            ReadBackPitchTrim(announcer);
            return true;
        }
        bool handled = RouteUIVariableSet(varKey, value, varDef, simConnect, announcer);
        // The definition handles every press, so MainForm's "<name> pressed" fallback never runs: a momentary
        // button with no readable state says it here, once ([C680-25], CORE-7).
        if (handled && PressConfirmation(varKey, value, ReadBackSpeaks) is { } pressed) announcer.Announce(pressed);
        else if (handled && value >= 0.5) AwaitPressConfirmation(varKey, announcer);   // its settled row speaks, or "pressed" if its words do not move
        return handled;
    }

    private bool RouteUIVariableSet(string varKey, double value, SimVarDefinition varDef,
        SimConnectManager simConnect, ScreenReaderAnnouncer announcer)
    {
        // A mode set from the panel's combo or a focused window button: the screen reader has read the pick or the
        // button's new name, so the FMA leaves out the part that only repeats that mode (CORE-7). A button pressed by
        // its Alt letter is read by nothing, so the FMA says it in full (PressAutopilotButton).
        // Turned on, the button's name reads the FMA's own words for the mode ("APR: LOC armed, GS armed"), which the FMA
        // then leaves out as well (C680ModeButtons.EchoParts).
        if (FmaModeRows.Contains(varKey) && !_pressUnreadByReader) NoteFmaPress(FmaEchoLabel(varDef), turnedOn: value >= 0.5);
        // A mode's push button: the reader reads its new name ("HDG: On"), so the FMA leaves out that mode as for a pick.
        // A push toggles: it turns the mode on when its row reads off now.
        else if (C680Pushes.ByKey(varKey)?.StateKey is { } pushRow && FmaModeRows.Contains(pushRow) && value >= 0.5
                 && GetVariables().TryGetValue(pushRow, out var rowDef))
            NoteFmaPress(FmaEchoLabel(rowDef), turnedOn: !(RowNow(pushRow) > 0.5));
        if (varKey == "C680_GEAR" && C680Commands.GearRefusal(value, ReadNow(simConnect, "C680_GEAR_SOLENOID")) is { } refusal)
        {
            // The aircraft keeps the handle down; send the pilot's input anyway (it is the model's to refuse) and say why.
            RunCommands(varKey, value, simConnect);
            announcer.AnnounceImmediate(refusal);
            simConnect.RequestVariable("C680_GEAR", forceUpdate: true);
            return true;
        }
        if ((CoverClosedLine(varKey, value, simConnect) ?? WindowStaysLine(varKey, value, simConnect)) is { } covered)
        {
            // A guarded switch picked with its cover closed, or a side window that is locked: the write goes out (the model's own check refuses it,
            // [C680-28]), and BA says why nothing moved, with the switch's real position (CORE-7: the reader said only the pick).
            RunCommands(varKey, value, simConnect);
            announcer.AnnounceImmediate(covered);
            After(CoverReadBackMs, () => simConnect.RequestVariable(varKey, forceUpdate: true));
            return true;
        }
        // Any STBY PWR pick ends a running Test hold or closed loop at its next step: the hold's timer would write Test
        // over the pick, then Off.
        if (varKey == "C680_STBY_PWR") _standbyGeneration++;
        if (varKey == "C680_STBY_PWR" && value > 1.5) { HoldStandbyTest(simConnect); return true; }
        if (varKey == "C680_STBY_PWR") { SetStandbyClosedLoop(value > 0.5 ? 1 : 0, simConnect); return true; }
        // A typed squawk with an 8 or a 9 (or not a whole code) is refused and said, never sent (C680Commands.SquawkRefusal).
        if (varKey == "C680_XPDR_SET" && C680Commands.SquawkRefusal(value) is { } badSquawk) { announcer.AnnounceImmediate(badSquawk); return true; }
        if (varKey == "C680_TRIM_PITCH_SET")
        {
            RunCommands(varKey, value, simConnect);
            announcer.Announce(NoteTypedPitchTrim(value));
            return true;
        }
        // The typed speed and V/S targets confirm themselves in Ctrl+S's and Ctrl+V's words, once, also when the target
        // does not move (the settle speaks only a change; a typed value always speaks, CORE-7); their rows stay quiet.
        // A typed speed in the other units, or out of range, is refused and said, never sent (SpeedEntryRefusal).
        if (varKey == "C680_AP_SPD_SET" && SpeedEntryRefusal(value, SpeedUnitsAreMach(simConnect)) is { } refused) { announcer.AnnounceImmediate(refused); return true; }
        if (varKey == "C680_AP_SPD_SET") { announcer.Announce(TargetSetLine(SpeedWhat, ApplySpeedTarget(value, simConnect))); return true; }
        if (varKey == SpeedUnitsKey) { if (value >= 0.5) PressSpeedUnits(simConnect, announcer); return true; }
        if (varKey == "C680_AP_VS_SET") { announcer.Announce(TargetSetLine(VerticalSpeedWhat, ApplyVerticalSpeedTarget(value, simConnect))); return true; }
        var sent = RunCommands(varKey, value, simConnect);
        if (sent.Count > 0)
        {
            if (C680Commands.SpringsFromResetToOff(varKey) && value > 1.5) After(1000, () => RunCommands(varKey, 1, simConnect));
            // A 2020 GEN control shows the line, which the aircraft may keep as it was (the APU generator stays off
            // line while the left one is on): read it again once the plugin has acted, so the combo shows the line, not the pick.
            if (C680ElectricalSources.ShowsLineNotSwitch(varKey)) After(2000, () => simConnect.RequestVariable(varKey, forceUpdate: true));
            if (HeldDoneLine(varKey) is { } done) After(sent.Max(c => c.AfterMs) + HeldReleaseReadBackMs, () => announcer.AnnounceImmediate(done));
            return true;
        }
        if (HandleSimulationSet(varKey, value, simConnect)) return true;
        return base.HandleUIVariableSet(varKey, value, varDef, simConnect, announcer);
    }

    /// <summary>
    /// Sends <see cref="C680Commands"/>' writes for a key in the running simulator's form, each at its time; an empty
    /// list for a key it does not write. The one place a C680 control writes ([C680-1]).
    /// </summary>
    private IReadOnlyList<C680Command> RunCommands(string varKey, double value, SimConnectManager sc)
    {
        var commands = C680Commands.For(varKey, value, Sim, LVarOf);
        Send(commands, sc);
        // A selector the commands spring back themselves (the APU knob's Start returning to On): re-read the row once
        // the return has gone out, so its combo and MainForm's copy leave the picked position for the real one.
        if (C680CommandTiming.SpringBackMs(commands, LVarOf(varKey)) is { } back)
            After(back + SpringBackReadMs, () => sc.RequestVariable(varKey, forceUpdate: true));
        return commands;
    }

    /// <summary>After a pick a closed cover refused, how long until the row is re-read, so its combo leaves the pick.</summary>
    private const int CoverReadBackMs = 1000;

    /// <summary>
    /// "Left Engine Hydraulic Pump Cover closed, Left Engine Hydraulic Pump stays ON": for a two-position switch whose
    /// cover row (its key plus <c>_COVER</c>) reads closed while the pick differs from where the switch is; null otherwise,
    /// also when either row is unread or not shown in this simulator (the 2020 DUMP cover).
    /// </summary>
    private string? CoverClosedLine(string varKey, double value, SimConnectManager sc)
    {
        var vars = GetVariables();
        string coverKey = varKey + "_COVER";
        if (!vars.TryGetValue(coverKey, out var cover) || !vars.TryGetValue(varKey, out var sw)) return null;
        if (!C680ElectricalSources.IsShownIn(coverKey, Sim) || sw.ValueDescriptions is not { Count: 2 } words) return null;
        if (ReadNow(sc, coverKey) is not { } c || c >= 0.5 || ReadNow(sc, varKey) is not { } now) return null;
        double at = Math.Round(now);
        if (at == Math.Round(value) || !words.TryGetValue(at, out var word)) return null;
        string closed = cover.ValueDescriptions?.TryGetValue(0, out var w) == true ? w.ToLowerInvariant() : "closed";
        return $"{cover.DisplayName} {closed}, {sw.DisplayName} stays {word}";
    }

    /// <summary>After a spring-back write, how long until the row is re-read: past the write's own arrival.</summary>
    private const int SpringBackReadMs = 500;

    /// <summary>A row's own L:var name, for <see cref="C680Commands.For"/>'s plain switches; null for a SimVar row or an unknown key.</summary>
    private string? LVarOf(string key)
        => GetVariables().TryGetValue(key, out var def) && def.Type == SimVarType.LVar ? def.Name : null;

    /// <summary>Executes commands: each one unique ([C680-24]), at once in order or after its <see cref="C680Command.AfterMs"/>.</summary>
    private static void Send(IReadOnlyList<C680Command> commands, SimConnectManager sc)
    {
        foreach (var c in commands)
        {
            if (c.AfterMs <= 0) sc.ExecuteCalculatorCodeUnique(c.Code);
            else After(c.AfterMs, () => sc.ExecuteCalculatorCodeUnique(c.Code));
        }
    }

    /// <summary>
    /// STBY PWR TEST is spring-loaded: the aircraft reads it only while it is held, so the write
    /// repeats every 50 ms for three seconds (the green LED stays lit through a good test) and the
    /// switch is then released to OFF, where the spring leaves it.
    /// </summary>
    private void HoldStandbyTest(SimConnectManager sc)
    {
        int generation = ++_standbyGeneration;
        var started = DateTime.UtcNow;
        var t = new System.Windows.Forms.Timer { Interval = 50 };
        t.Tick += (_, _) =>
        {
            // A newer STBY PWR pick ends the hold without the release: that pick sets the switch.
            if (generation != _standbyGeneration) { t.Stop(); t.Dispose(); return; }
            if ((DateTime.UtcNow - started).TotalMilliseconds < 3000) { RunCommands("C680_STBY_PWR", 2, sc); return; }
            t.Stop(); t.Dispose();
            SetStandbyClosedLoop(1, sc);
        };
        RunCommands("C680_STBY_PWR", 2, sc);
        t.Start();
    }

    // Each STBY PWR pick (RouteUIVariableSet), Test hold and closed loop takes a new number; an older closed loop or hold stops at its next step.
    private int _standbyGeneration;

    /// <summary>
    /// STBY PWR On (0) or Off (1), closed-loop in both simulators (<see cref="C680StandbyPower"/>): the STBY template
    /// can write its own position back and undo a write (after a held TEST: measured on 2020, and on 2024 the first
    /// On after a Test was undone in 4 of 4 tries, 2026-12-23, the second stuck), so each write is read
    /// back after it settles and sent again until the switch and battery 3 agree, a few times at most. If it
    /// never takes, that is logged once and the switch is read again, so the combo shows the real position.
    /// Runs on the UI thread: each await resumes there, as every SimConnect write in this app must.
    /// </summary>
    private async void SetStandbyClosedLoop(int position, SimConnectManager sc)
    {
        int generation = ++_standbyGeneration;
        try
        {
            for (int sends = 1; ; sends++)
            {
                RunCommands("C680_STBY_PWR", position, sc);
                await Task.Delay(C680StandbyPower.SettleMs);
                if (generation != _standbyGeneration) return;
                double? sw = await sc.ReadFreshAsync("C680_STBY_PWR", 1000);
                double? batt = await sc.ReadFreshAsync("C680_STBY_BATT_FS2020", 1000);
                if (generation != _standbyGeneration) return;
                switch (C680StandbyPower.After(position, sw, batt, sends))
                {
                    case C680StandbyStep.Done:
                        if (sends > 1) Log.Info("C680", $"STBY PWR {(position == 0 ? "On" : "Off")} took on write {sends}");
                        return;
                    case C680StandbyStep.GiveUp:
                        Log.Warn("C680", $"STBY PWR {(position == 0 ? "On" : "Off")} did not take after {sends} writes: switch {sw?.ToString() ?? "unread"}, battery 3 {batt?.ToString() ?? "unread"}");
                        sc.RequestVariable("C680_STBY_PWR", forceUpdate: true);
                        return;
                }
            }
        }
        catch (Exception ex) { Log.Warn("C680", $"STBY PWR closed loop stopped: {ex.Message}"); }
    }

    /// <summary>One-shot on the UI thread's timer (SimConnect writes never come from a pool thread in this app).</summary>
    private static void After(int ms, Action action)
    {
        var t = new System.Windows.Forms.Timer { Interval = ms };
        t.Tick += (_, _) => { t.Stop(); t.Dispose(); action(); };
        t.Start();
    }

    // ==================================================================================
    // Readouts — the FCU-style dialogs speak the cached targets; derived rows render here.
    // ==================================================================================

    // Shift+A, H, S, V: the target, then the FMA row it belongs to, as the PFD shows it (C680FmaSpeech.WithMode): the
    // altitude preselect and vertical speed with the vertical modes (ALTS armed, ALT captured), the heading bug with
    // the lateral modes (HDG, or FMS / LOC when the bug is not flown), the speed target with its source and the
    // autothrottle's modes. The targets are on-request rows: read fresh, never a cache the batch does not keep.
    public override void RequestFCUAltitude(SimConnectManager sc, ScreenReaderAnnouncer a)
        => _ = SpeakTargetAsync(sc, a, async () => Compose("Altitude preselect", await ReadCurrentAsync(sc, "C680_AP_ALT_SEL"), "feet"), C680FmaSpeech.VerticalRow);
    public override void RequestFCUHeading(SimConnectManager sc, ScreenReaderAnnouncer a)
        => _ = SpeakTargetAsync(sc, a, async () => Compose("Heading bug", await ReadCurrentAsync(sc, "C680_AP_HDG_BUG"), "degrees"), C680FmaSpeech.LateralRow);
    public override void RequestFCUSpeed(SimConnectManager sc, ScreenReaderAnnouncer a)
        => _ = SpeakTargetAsync(sc, a, async () =>
        {
            var reads = new[] { "C680_AP_SPD_IS_MACH", "C680_AP_MACH_TGT", "C680_AP_SPD_TGT", SpeedSourceKey }.Select(k => ReadCurrentAsync(sc, k)).ToArray();
            await Task.WhenAll(reads);
            return C680PfdReadout.SpeedTarget(reads[0].Result is { } m ? m > 0.5 : null, reads[1].Result, reads[2].Result,
                reads[3].Result is { } s ? s > 0.5 : null);
        }, C680FmaSpeech.AutothrottleRow);
    public override void RequestFCUVerticalSpeed(SimConnectManager sc, ScreenReaderAnnouncer a)
        => _ = SpeakTargetAsync(sc, a, async () => Compose("Vertical speed target", await ReadCurrentAsync(sc, "C680_AP_VS_TGT"), "feet per minute"), C680FmaSpeech.VerticalRow);
    private static string Compose(string what, double? value, string units)
        => value is { } v && double.IsFinite(v) ? FormattableString.Invariant($"{what} {Math.Round(v, MidpointRounding.AwayFromZero):0} {units}") : $"{what} not yet read";

    private async Task SpeakTargetAsync(SimConnectManager sc, ScreenReaderAnnouncer a, Func<Task<string>> target, Func<C680FmaReading, string> row)
    {
        try { a.AnnounceImmediate(C680FmaSpeech.WithMode(await target(), _fmaMonitor?.Reading, row)); }
        catch (Exception ex) { Log.Warn("C680", $"Target readout failed: {ex.Message}"); }
    }

    /// <summary>A row now: from the cache when the batch keeps it current, else read fresh.</summary>
    private Task<double?> ReadCurrentAsync(SimConnectManager sc, string key)
        => GetVariables().TryGetValue(key, out var d) && d.UpdateFrequency == UpdateFrequency.Continuous
            ? Task.FromResult(ReadNow(sc, key)) : sc.ReadFreshAsync(key, PfdReadTimeoutMs);

    public override bool TryGetDisplayOverride(string varKey, double value, out string displayText)
    {
        switch (varKey)
        {
            // The FADEC publishes N1 targets as fractions of 100 percent.
            case "C680_FADEC_TGT_L": case "C680_FADEC_TGT_R": case "C680_FADEC_MAX_L": case "C680_FADEC_MAX_R":
                displayText = (value * 100).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " percent";
                return true;
        }
        if (TryAvionicsDisplay(varKey, value, out displayText)) return true;
        if (TrySimulationDisplay(varKey, out displayText)) return true;
        if (TryFmaDisplay(varKey, out displayText)) return true;
        if (TryAnnounceDisplay(varKey, value, out displayText)) return true;
        if (TryOxygenDisplay(varKey, value, out displayText)) return true;
        if (TryLandingElevationDisplay(varKey, out displayText)) return true;
        if (TryStandbyBaroDisplay(varKey, value, out displayText)) return true;
        if (TryGearDisplay(varKey, out displayText)) return true;
        if (TryTrimDisplay(varKey, value, out displayText)) return true;
        if (TryFuelFlowDisplay(varKey, value, out displayText)) return true;
        if (TryOwnFormatDisplay(varKey, value, out displayText)) return true;   // a settled row shows what its settle says
        return base.TryGetDisplayOverride(varKey, value, out displayText);
    }

    /// <summary>
    /// The Ctrl+P autopilot window; reused while open. Its presses write past the panel path that marks a pick in
    /// MainForm's echo window, so it marks them itself through <c>SuppressUiEcho</c>, the PMDG and MD-11 Ctrl+P
    /// windows' arrangement.
    /// </summary>
    public void ShowAutopilotWindow(SimConnectManager sc, ScreenReaderAnnouncer a, Form? parentForm = null)
        => ShowWindow("autopilot", () => new Forms.Citation680.C680AutopilotWindow(this, sc, a,
            (key, expected) => (parentForm as MainForm)?.SuppressUiEcho(key, expected)));

    // ==================================================================================
    // Updates — returning true means handled; the generic announcer never runs for that key.
    // ==================================================================================

    public override bool ProcessSimVarUpdate(string varName, double value, ScreenReaderAnnouncer announcer)
    {
        _live[varName] = value;
        _pressAwait.Delivered(varName, value);   // a press waiting on this state row: confirmed once it moves (AwaitStateRowConfirmation)
        double? modeRowBefore = TakeModeRowBaseline(varName, value);
        if (!C680ElectricalSources.IsShownIn(varName, Sim)) return true;   // the other simulator's control: a wrong reading here ([C680-37])
        if (IsCasPseudoVariable(varName)) return true;   // the Ctrl+M rows carry mutes only; the CAS monitor speaks
        if (IsFmaPseudoVariable(varName)) return true;   // likewise the FMA monitor
        if (IsAnnouncePseudoVariable(varName)) return true;   // likewise the gear line's mute row
        if (AnnounceStallWarning(varName, announcer)) return true;   // the shakers: the aircraft's own stall warning, said during the re-baseline below too
        // After a flight load or a reconnect the definition's own announcers re-baseline silently (OnSimContextReset);
        // the generic path below is MainForm's and stays as it is.
        bool rebaselining = _rebaseline.Settling;
        if (rebaselining) _rebaseline.NoteChange(SpokenRowMoves(varName, value));
        bool ownerMuteBefore = announcer.OwnerMute;
        if (rebaselining) announcer.OwnerMute = true;
        try
        {
            if (StageAnnouncement(varName, value, announcer, adoptSilently: rebaselining)) return true;   // a settled reading or a gear leg ([C680-45], [C680-46])
            if (IsSilentCachedReadout(varName)) return true;
            if (SpokenByUs(varName, DateTime.UtcNow)) return true;   // BA's own line just said it (the Speed Source a typed speed switched)
            if (FmaSpeaksFor(varName)) return true;          // a mode row: the FMA line says it, once (CORE-7)
            if (rebaselining && FmaModeRows.Contains(varName)) return true;   // its baseline moved on above, unspoken
            if (AnnounceModeRow(varName, modeRowBefore, value, announcer)) return true;   // the FMA muted or unread: the row says it
            if (AnnounceCasVoicedLamp(varName, value, announcer)) return true;   // a light the CAS has a message for: said once between them ([C680-47])
        }
        finally { announcer.OwnerMute = ownerMuteBefore; }
        return base.ProcessSimVarUpdate(varName, value, announcer);
    }

    // ==================================================================================
    // Hotkeys — the readouts and display windows live in .Hotkeys.cs.
    // ==================================================================================

    public override bool HandleHotkeyAction(HotkeyAction action, SimConnectManager simConnect,
        ScreenReaderAnnouncer announcer, Form parentForm, HotkeyManager hotkeyManager)
    {
        if (HandleC680Hotkey(action, simConnect, announcer, parentForm, hotkeyManager)) return true;
        if (HandleCasHotkey(action, announcer, hotkeyManager)) return true;
        if (HandleSynopticHotkey(action, simConnect, announcer, hotkeyManager)) return true;
        if (action == HotkeyAction.MonitorManager)
        {
            (parentForm as MainForm)?.ShowC680MonitorManagerDialog();
            return true;
        }
        return base.HandleHotkeyAction(action, simConnect, announcer, parentForm, hotkeyManager);
    }

    private readonly Dictionary<string, Form> _windows = new(StringComparer.Ordinal);

    /// <summary>Reuse an open window by id, else create, track and show it.</summary>
    private void ShowWindow(string id, Func<Form> factory)
    {
        if (_windows.TryGetValue(id, out var existing) && !existing.IsDisposed) { BringForward(existing); return; }
        var w = factory();
        _windows[id] = w;
        w.FormClosed += (_, _) => _windows.Remove(id);
        BringForward(w);
    }

    /// <summary>
    /// A hotkey fires while the sim has the foreground, so a plain Show() opens the window behind
    /// it, where the screen reader never sees it. Same sequence as BBS757DisplayForm.ShowForm and
    /// ValueInputForm's Load: the TopMost toggle is what lifts it over the sim.
    /// </summary>
    private static void BringForward(Form w)
    {
        if (w.WindowState == FormWindowState.Minimized) w.WindowState = FormWindowState.Normal;
        w.Show();
        w.BringToFront();
        w.Activate();
        w.TopMost = true;
        w.TopMost = false;
    }

    // The vendor EFB (Shift+T) in the shared tablet window, over the one inspector socket its view
    // takes (C680-4). The window hides on close and the socket stays open, idle, until the aircraft
    // is switched; the page is read only while the window shows.
    private CoherentPmdgEfbClient? _efbClient;
    private Forms.FBWA380.FbwEfbForm? _efbForm;

    private void ShowEfb(ScreenReaderAnnouncer ann)
    {
        if (_efbClient == null) { _efbClient = CoherentPmdgEfbClient.ForC680(); _efbClient.Start(); }
        if (_efbForm == null || _efbForm.IsDisposed)
        {
            var client = _efbClient;
            var f = new Forms.FBWA380.FbwEfbForm(client, ann, "Citation Sovereign+ EFB", "EFB", "EFB");
            f.VisibleChanged += (_, _) => client.SetActive(!f.IsDisposed && f.Visible);
            _efbForm = f;
        }
        _efbClient.SetActive(true);   // covers a re-show of a window already visible
        _efbForm.ShowForm();
    }

    /// <summary>Releases every window this definition opened; MainForm calls it on an aircraft switch.</summary>
    public void DisposeWindows()
    {
        StopCasMonitor();
        StopSettle();
        try { _efbForm?.Dispose(); } catch { }
        _efbForm = null;
        try { _efbClient?.Dispose(); } catch { }
        _efbClient = null;
        foreach (var w in _windows.Values)
        {
            try { if (!w.IsDisposed) w.Close(); } catch { }
            try { w.Dispose(); } catch { }
        }
        _windows.Clear();
    }
}
