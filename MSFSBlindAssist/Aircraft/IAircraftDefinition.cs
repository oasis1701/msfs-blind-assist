namespace MSFSBlindAssist.Aircraft;

/// <summary>
/// Defines the control type for FCU (Flight Control Unit) controls.
/// Different aircraft may use different interaction patterns.
/// </summary>
public enum FCUControlType
{
    /// <summary>
    /// Direct value input (e.g., A320 FCU with SET commands)
    /// </summary>
    SetValue,

    /// <summary>
    /// Increment/Decrement buttons (e.g., Boeing MCP with INC/DEC)
    /// </summary>
    IncrementDecrement
}

/// <summary>
/// Per-aircraft tunables for visual landing guidance. Defaults are A320 numbers; heavier
/// or smaller airframes should override <see cref="IAircraftDefinition.GetVisualGuidanceProfile"/>.
/// </summary>
public sealed class VisualGuidanceProfile
{
    /// <summary>Cap on commanded-pitch change rate (deg/sec): how fast the desired tone may move in
    /// pitch, the flare's cue included. 2.5 on every airliner, the value the approach harness measured
    /// (<c>VisualGuidanceToneRateTests</c>); in three recorded flights the cue reached 2.0 for 2 s of
    /// 2,251. Give an aircraft another value only once the harness has measured it there.</summary>
    public double MaxPitchRateDegPerSec { get; init; } = 2.5;

    /// <summary>Cap on commanded-bank change rate (deg/sec): how fast the desired tone may move in
    /// bank. It also sizes the room a turn takes (<c>VisualGuidanceJoin.TurnOntoCut</c>). 3 on every
    /// airliner, measured the same way; in the recorded flights the cue was at 2.5 or more for a fifth
    /// of the vectoring time, so a lower value rolls every turn in more slowly.</summary>
    public double MaxBankRateDegPerSec { get; init; } = 3.0;

    /// <summary>Minimum frequency (Hz) of the dual-tone pitch mapping. Saturates here at full
    /// nose-down. Defaults match a transport-jet attitude envelope (200 Hz). Light aircraft or
    /// fighters with wider attitude envelopes may want a different range so the tone does not
    /// saturate during normal manoeuvring.</summary>
    public float ToneMinFrequencyHz { get; init; } = 200f;

    /// <summary>Maximum frequency (Hz) of the dual-tone pitch mapping. Saturates here at full
    /// nose-up. Centre frequency is computed as the midpoint of min and max.</summary>
    public float ToneMaxFrequencyHz { get; init; } = 800f;

    /// <summary>Pitch (degrees) at which the tone frequency saturates to the min/max. Default
    /// is ±6°, which covers the transport-jet approach envelope (-3° glideslope, +6° flare
    /// AoA at the saturation edge) and gives a **50 Hz/° matching slope** — 67% more sensitive
    /// than the AudioToneGenerator's native nose-DOWN default (−10°, 30 Hz/°). That native
    /// default is ASYMMETRIC: its nose-up half is +20° at 15 Hz/°, widened for hand fly's
    /// liftoff auto-activation, so against that half the gain is larger still. This value is
    /// applied SYMMETRICALLY (Configure takes one pitch range), which is what keeps the
    /// visual-guidance mapping a single straight line. At this slope a 0.1° pitch
    /// error produces a 5 Hz beat (slow audible wobble); 0.5° produces a 25 Hz beat (clear
    /// fluttering). Wider envelopes (aerobatic, fighter) should raise this; tighter envelopes
    /// can lower it further for even finer resolution near zero (at the cost of earlier
    /// saturation outside the approach phase). Every aircraft uses 6 for now (the owner,
    /// 2026-11-09, until the tones themselves are redesigned; <c>VisualGuidanceToneSoundTests</c>):
    /// the 777 and the MD-11 had 10.</summary>
    public double TonePitchRangeDeg { get; init; } = 6.0;

    /// <summary>Bank (degrees) at which the tone pan saturates to ±1.0. Default ±10°, a 0.10 pan/°
    /// matching slope. It was ±5° (0.20 pan/°) from May 2026 for finer matching on final; the owner
    /// widened it again on 2026-11-06 after the first sim flight, where on the pattern's downwind at
    /// 230 kt the guidance asked 4 to 6° and any bank past 5° sounded the same as the target. Past
    /// the range both tones sit fully to one side and the spoken bank callouts ("3 left", "2 right")
    /// say how far.</summary>
    public double ToneBankRangeDeg { get; init; } = 10.0;

    /// <summary>Height (ft) by which VG's datum-referenced altitude (SimConnect PLANE ALTITUDE −
    /// threshold elevation) sits ABOVE the bare geometric distance×tan(3°) glidepath when the
    /// aircraft is correctly tracking the published ILS glideslope. It is the sum of two terms:
    /// the ILS reference datum height (~50 ft — ICAO Annex 10, the glideslope antenna's
    /// threshold crossing height), plus the airframe's SimConnect-datum-above-GS-antenna
    /// offset. Added to the ideal glidepath so VG's "on glideslope" coincides with the real
    /// ILS path instead of one ~50 ft TCH too low (which biased the commanded vertical speed
    /// into commanding extra descent). The 777 value (80) is measured against a coupled
    /// autoland; the A320 default is estimated (≈50 TCH + a smaller datum offset) and should
    /// be calibrated in-sim. Set to 0 to disable the correction.</summary>
    public double GlideslopeAltitudeBiasFt { get; init; } = 60.0;

    /// <summary>Height (ft) by which VG's datum-referenced altitude sits ABOVE true radio
    /// altitude (main-gear height over the runway) in the flare attitude. Subtracted from the
    /// measured altitude to get the wheel height the flare is timed by (its start, "Prepare to
    /// flare", "Flare" and F's height), so the flare starts at a real gear height rather than
    /// one offset late. Touchdown is the sim's on-ground flag, never this height: until
    /// 2026-11-09 a wheel height of 5 ft declared it and levelled the cue, early by however
    /// much this is set too large. Each aircraft's value is read from its flight_model.cfg: the
    /// lowest main wheel's contact point at 3° of pitch, -vertical × cos 3° - longitudinal × sin 3°
    /// (<c>VisualGuidanceWheelOffsetTests</c> lists them; docs/visual-guidance.md, "Reading the
    /// wheel offset"). The default (12, the A320 estimate from before) is for an aircraft not read
    /// yet. The landing flare assist reads this too.</summary>
    public double FlareAltitudeBiasFt { get; init; } = 12.0;

    /// <summary>True main-gear height (ft) by which the flare has started: the backstop of the
    /// time-based start (visual guidance stage 6). The flare starts about 4.3 s before touchdown
    /// (<c>VisualGuidanceFlare</c>), or at this height if that comes first, as it does in a slow
    /// descent. Per-aircraft because manufacturer flare-initiation guidance and autoland behaviour
    /// vary: the A320 FCTM specifies a 30 ft initiation (default); the PMDG 777's autoland begins
    /// flaring at ~40 ft RA, so VG's cue is timed to match — a hand-flying pilot using VG to mirror
    /// autoland gets the cue no later than the autopilot would have started its flare; a light
    /// aircraft rounds out at about 5 to 15 ft. Keep within 5–50 ft.</summary>
    public double FlareTriggerWheelHeightFt { get; init; } = 30.0;

    /// <summary>The largest bank (degrees) visual guidance asks for while it turns the aircraft onto
    /// final or vectors it there (<c>VisualGuidanceJoin</c>). Per-aircraft because a light aircraft
    /// on a tight circuit and an airliner on a wide one have different habitual banks. Default 25°,
    /// the bank today's intercept already asked for, and the standard-rate figure for an airliner at
    /// approach speeds; the precision track near the centreline keeps its own 10° limit.</summary>
    public double MaxApproachBankDeg { get; init; } = 25.0;

    /// <summary>The shortest final (nm from the threshold) visual guidance joins when it picks the
    /// route itself, and the nearest point at which a heading from ATC may meet final and still
    /// count as "Joining final" (<c>VisualGuidanceJoin.Decide</c>). Per-aircraft because an airliner
    /// wants several miles of final to be stable while a light aircraft's circuit joins final at
    /// about a mile. Default 6.0 nm, the owner's starting value for airliners (2026-11-04), to be
    /// revisited after testing.</summary>
    public double MinimumFinalNm { get; init; } = 6.0;

    /// <summary>The stable gate: the height (ft above the threshold) by which the aircraft should be
    /// on the path. Visual guidance says "Too high" when even its steepest cue cannot reach the path by
    /// here, and "Too low" once more if still low passing it; it never says "go around". Per-aircraft
    /// because airline rules set 1,000 ft (the default) while a light aircraft's circuit joins final
    /// at about 400 ft, so light aircraft take about 300 (the owner's choice, 2026-11-06).</summary>
    public double StableGateFt { get; init; } = 1000.0;
}

/// <summary>
/// Per-aircraft tunables for the synthetic Waypoint Flight Director (en-route hand-fly to the
/// tracked Shift+F slots). Defaults are A320 numbers; heavier/faster jets roll more slowly and
/// cover ground faster, so they use a gentler roll gain, larger capture radius and a longer
/// rate-lead. Override <see cref="IAircraftDefinition.GetWaypointFlightDirectorProfile"/> on those.
/// All fields feed <c>WaypointFlightDirectorGeometry</c> and the dual-tone renderer; the feature is
/// otherwise 100% stock-SimVar and aircraft-agnostic (no per-airframe code).
/// </summary>
public sealed class WaypointFlightDirectorProfile
{
    /// <summary>Degrees of commanded bank per degree of lateral track error (proportional roll
    /// law). Heavier jets roll slower → smaller gain to avoid overshoot. Capped by <see cref="MaxBankDeg"/>.</summary>
    public double KRollDegPerDegTrack { get; init; } = 1.1;

    /// <summary>Maximum commanded bank (degrees). A real FD caps around 25–30°.</summary>
    public double MaxBankDeg { get; init; } = 25.0;

    /// <summary>Maximum commanded pitch (degrees), nose-up positive. Clamps the FPA+AoA command.</summary>
    public double MaxPitchDeg { get; init; } = 12.0;

    /// <summary>Capture radius (NM) at which a fix counts as reached and the FD sequences to the
    /// next slot. Scales with speed (a fast jet covers more ground per second).</summary>
    public double CaptureRadiusNm { get; init; } = 0.5;

    /// <summary>Ground-speed floor (knots) below which GPS ground track is unreliable; the FD
    /// falls back to heading / holds the lateral command (taxi, very slow flight).</summary>
    public double LowSpeedFloorKts { get; init; } = 40.0;

    /// <summary>Rate-lead time (seconds) for the roll command: the track error is projected this
    /// far ahead by the yaw rate so turns roll out cleanly instead of overshooting. Mirrors the
    /// per-aircraft taxi-tone turn lead; heavier jets need more.</summary>
    public double BankRateLeadSec { get; init; } = 1.0;

    /// <summary>Fallback AoA (degrees) used only when the live INCIDENCE ALPHA reading has not
    /// arrived, is non-finite, or is outside the plausible band (see
    /// <c>WaypointFlightDirectorManager.EffectiveAoaDeg</c>). Live AoA is the normal case and
    /// encodes weight/flap/speed, which is what lets the FD command pitch with no performance
    /// model. Caveat: an addon that never publishes INCIDENCE ALPHA reads a constant 0.0, which is
    /// inside the band — that case is deliberately NOT second-guessed.</summary>
    public double TypicalApproachAoaDeg { get; init; } = 6.0;

    /// <summary>Course-tracking (option 3): maximum intercept angle (degrees) when far off a course
    /// line — the FD never commands a track more than this off the course while capturing.</summary>
    public double MaxInterceptDeg { get; init; } = 40.0;

    /// <summary>Course-tracking: intercept angle added per NM of cross-track error, capped by
    /// <see cref="MaxInterceptDeg"/>. 20°/NM → full intercept at 2 NM off, ~10° at 0.5 NM.</summary>
    public double InterceptDegPerNm { get; init; } = 20.0;

    /// <summary>Slew cap (deg/sec) on the commanded BANK between frames — stops the pan fluctuating
    /// on every track/heading wiggle. Larger = snappier but jumpier.</summary>
    public double MaxBankRateDegPerSec { get; init; } = 5.0;

    /// <summary>Slew cap (deg/sec) on the commanded PITCH between frames (anti-fluctuation).</summary>
    public double MaxPitchRateDegPerSec { get; init; } = 3.0;

    /// <summary>Descent-arm gate: a crossing-altitude DESCENT is only commanded once the required
    /// flight-path angle to the fix reaches this (a "normal" descent gradient) — so a far constrained
    /// fix doesn't nudge a premature descent at cruise. Climbs are never gated. Tone-only, not a spoken
    /// top-of-descent cue. Below this angle the vertical tone holds level until the descent is due.</summary>
    public double DescentArmFpaDeg { get; init; } = 3.0;

    /// <summary>Descent-arm fallback range (NM): a shallow descent that never reaches
    /// <see cref="DescentArmFpaDeg"/> still arms once within this distance of the fix, so a small
    /// at-or-below step isn't missed. Big descents arm earlier via the angle gate.</summary>
    public double VerticalArmRangeNm { get; init; } = 25.0;

    // Dual-tone mapping — same idiom as VisualGuidanceProfile (the pilot zero-beats desired vs
    // current), but the pitch range is sized differently; see TonePitchRangeDeg below.
    public float ToneMinFrequencyHz { get; init; } = 200f;
    public float ToneMaxFrequencyHz { get; init; } = 800f;

    /// <summary>
    /// Pitch (degrees) at which the tone frequency saturates. KEEP THIS EQUAL TO
    /// <see cref="MaxPitchDeg"/>: the FD clamps its pitch command to MaxPitchDeg, so a tone that
    /// saturates earlier cannot represent commands the FD itself generates. It previously inherited
    /// Visual Guidance's 6°, which meant every profile except the PMDG 777 pinned the tone at full
    /// frequency through any normal en-route climb — the pilot lost all pitch resolution above 6°
    /// in exactly the regime the FD exists for.
    ///
    /// Note this is deliberately NOT the same value as VisualGuidanceProfile.TonePitchRangeDeg.
    /// VG covers a narrow approach envelope (-3° glideslope to +6° flare), so its range is chosen
    /// for beat sensitivity rather than reach. The resulting slopes land in the same comfortable
    /// band either way: 12° gives 25 Hz/°, 10° gives 30 Hz/° — the figure the 777's in-sim
    /// calibration settled on after finding 50 Hz/° (a 6° range) too dissonant at small errors.
    /// </summary>
    public double TonePitchRangeDeg { get; init; } = 12.0;

    public double ToneBankRangeDeg { get; init; } = 5.0;

    /// <summary>
    /// The profile for an aircraft whose definition does not state its own, by
    /// <see cref="IAircraftDefinition.AircraftCode"/>; the A320 baseline for any other code.
    /// <para>
    /// This is where an aircraft added by ANOTHER open pull request keeps its numbers until both
    /// are merged (WFD-3): its definition cannot override a method this one introduces, and the
    /// numbers must not wait for the merge order. Once both are on main, move the entry into the
    /// definition's own override and delete it here.
    /// </para>
    /// </summary>
    public static WaypointFlightDirectorProfile ForAircraftCode(string? aircraftCode) => aircraftCode switch
    {
        "COWS_DA40NG" or "COWS_DA40XLS" => CowsDA40,
        _ => new()
    };

    /// <summary>
    /// COWS Diamond DA40 NG and XLS (PR #242), MEASURED from its own GFC 700 (2026-10-12, LOWG,
    /// 5,000 ft): four HDG turns of 90 degrees, right and left at 110 and 85 KIAS, bank and heading
    /// at 4 Hz. A pure proportional law: bank per degree of error 1.5-2.1 through the rollout
    /// (1.7), rollout onset 12 degrees out at 110 kt and 9 at 85 (cap / gain), overshoot under a
    /// degree, so no lead. Steady bank 18.0-18.5 at 110 kt and 14-14.5 at 85: the GFC 700 flies
    /// about standard rate, scaling with speed; the FD's one fixed cap is the cruise figure.
    /// Roll-in 4.3-4.5 deg/s. Flown closed-loop on the FD's own commands the same day: three fixes,
    /// two 90-degree turns and an at-or-below descent, each fix sequenced and every rollout within
    /// 2 degrees. Capture 0.4 NM: the turn radius at 110 kt and 18 degrees is about 0.6 NM.
    /// Vy is about 8 degrees nose up, so the pitch limit and tone range are 10 (WFD-2).
    /// </summary>
    public static WaypointFlightDirectorProfile CowsDA40 => new()
    {
        KRollDegPerDegTrack = 1.7,
        MaxBankDeg = 18.0,
        MaxPitchDeg = 10.0,
        TonePitchRangeDeg = 10.0,
        CaptureRadiusNm = 0.4,
        LowSpeedFloorKts = 30.0,
        BankRateLeadSec = 0.0,
        TypicalApproachAoaDeg = 4.0,
        MaxInterceptDeg = 45.0,
        InterceptDegPerNm = 30.0,
        MaxBankRateDegPerSec = 4.5,
        MaxPitchRateDegPerSec = 3.0,
        VerticalArmRangeNm = 10.0,
    };
}

/// <summary>
/// Interface for aircraft-specific definitions including variables, panels, and behavior.
/// Each supported aircraft should implement this interface to provide its configuration.
/// </summary>
public interface IAircraftDefinition
{
    /// <summary>
    /// Full display name of the aircraft (e.g., "FlyByWire Airbus A320neo")
    /// </summary>
    string AircraftName { get; }

    /// <summary>
    /// Short code for the aircraft (e.g., "A320", "B737")
    /// Used for settings persistence and internal identification
    /// </summary>
    string AircraftCode { get; }

    /// <summary>
    /// Gets the current flight phase for window title display.
    /// Returns null or empty string if aircraft doesn't track flight phases.
    /// Example: "TAKEOFF", "CLIMB", "CRUISE", "DESCENT", "APPROACH", "LANDING"
    /// </summary>
    string? CurrentFlightPhase { get; }

    /// <summary>
    /// Gets all simulator variables and controls for this aircraft.
    /// Maps variable keys to their definitions.
    /// </summary>
    Dictionary<string, SimConnect.SimVarDefinition> GetVariables();

    /// <summary>
    /// Gets the panel organization structure.
    /// Maps section names to lists of panel names within that section.
    /// Example: "Overhead Forward" -> ["ELEC", "ADIRS", "APU"]
    /// </summary>
    Dictionary<string, List<string>> GetPanelStructure();

    /// <summary>
    /// Gets the mapping of panels to their control variable keys.
    /// Maps panel names to lists of variable keys that appear in that panel.
    /// Example: "FCU" -> ["A32NX.FCU_HDG_SET", "A32NX.FCU_SPD_SET"]
    /// </summary>
    Dictionary<string, List<string>> GetPanelControls();

    /// <summary>
    /// Gets the mapping of panels to display-only variables.
    /// These variables update silently without triggering announcements.
    /// Optional - return empty dictionary if not used.
    /// </summary>
    Dictionary<string, List<string>> GetPanelDisplayVariables();

    /// <summary>
    /// Gets the button-to-state variable mapping for automatic announcements.
    /// Maps button event keys to their corresponding state variable keys.
    /// Example: "A32NX.FCU_AP_1_PUSH" -> "A32NX_FCU_AP_1_LIGHT_ON"
    /// </summary>
    Dictionary<string, string> GetButtonStateMapping();

    /// <summary>
    /// Gets the control type for altitude input in the FCU.
    /// </summary>
    FCUControlType GetAltitudeControlType();

    /// <summary>
    /// Gets the control type for heading input in the FCU.
    /// </summary>
    FCUControlType GetHeadingControlType();

    /// <summary>
    /// Gets the control type for speed input in the FCU.
    /// </summary>
    FCUControlType GetSpeedControlType();

    /// <summary>
    /// Gets the control type for vertical speed input in the FCU.
    /// </summary>
    FCUControlType GetVerticalSpeedControlType();

    /// <summary>
    /// Handles aircraft-specific hotkey actions.
    /// Allows aircraft to define custom behavior for hotkey inputs.
    /// </summary>
    /// <param name="action">The hotkey action to handle</param>
    /// <param name="simConnect">SimConnect manager for sending events and requesting data</param>
    /// <param name="announcer">Screen reader announcer for user feedback</param>
    /// <param name="parentForm">Parent form for showing dialogs</param>
    /// <param name="hotkeyManager">Hotkey manager for controlling hotkey modes</param>
    /// <returns>True if the action was handled, false if not supported by this aircraft</returns>
    bool HandleHotkeyAction(
        Hotkeys.HotkeyAction action,
        SimConnect.SimConnectManager simConnect,
        Accessibility.ScreenReaderAnnouncer announcer,
        System.Windows.Forms.Form parentForm,
        Hotkeys.HotkeyManager hotkeyManager);

    // FCU/MCP Request Methods (Flight Control Unit / Mode Control Panel)
    // Aircraft without FCU can use default (do-nothing) implementations

    /// <summary>
    /// Requests and announces the current FCU/MCP heading value.
    /// Aircraft without FCU should use the default implementation (does nothing).
    /// </summary>
    void RequestFCUHeading(SimConnect.SimConnectManager simConnect, Accessibility.ScreenReaderAnnouncer announcer);

    /// <summary>
    /// Requests and announces the current FCU/MCP speed value.
    /// Aircraft without FCU should use the default implementation (does nothing).
    /// </summary>
    void RequestFCUSpeed(SimConnect.SimConnectManager simConnect, Accessibility.ScreenReaderAnnouncer announcer);

    /// <summary>
    /// Requests and announces the current FCU/MCP altitude value.
    /// Aircraft without FCU should use the default implementation (does nothing).
    /// </summary>
    void RequestFCUAltitude(SimConnect.SimConnectManager simConnect, Accessibility.ScreenReaderAnnouncer announcer);

    /// <summary>
    /// Requests and announces the current FCU/MCP vertical speed value.
    /// Aircraft without FCU should use the default implementation (does nothing).
    /// </summary>
    void RequestFCUVerticalSpeed(SimConnect.SimConnectManager simConnect, Accessibility.ScreenReaderAnnouncer announcer);

    /// <summary>
    /// Called after a panel Event-type button is pressed, for an aircraft-specific
    /// post-press read-out (e.g. FCU knob push/pull buttons speak their value).
    /// </summary>
    void OnPanelButtonFired(string varKey, SimConnect.SimConnectManager simConnect, Accessibility.ScreenReaderAnnouncer announcer);

    /// <summary>Called just before a panel Event-type button's event is sent, so an aircraft can arm
    /// anything that must be in place before the sim can answer (the FCU value echo).</summary>
    void OnPanelButtonFiring(string varKey);

    /// <summary>
    /// Called once after a panel is built/shown, so an aircraft with a multi-page
    /// status box (driven by a page combo) can populate the box with the combo's
    /// CURRENT page immediately, without the user having to cycle the combo.
    /// </summary>
    void OnDisplayPanelShown(string panelKey, SimConnect.SimConnectManager simConnect);

    /// <summary>
    /// Lets an aircraft override the PANEL-DISPLAY string for a variable whose raw
    /// numeric value isn't directly presentable (e.g. an ARINC429 word that reads
    /// as ~14 billion, or a value that needs unit-aware decoding). Return true and
    /// set <paramref name="displayText"/> to use it; return false to fall through
    /// to the default ValueDescriptions / numeric formatting.
    /// </summary>
    bool TryGetDisplayOverride(string varKey, double value, out string displayText);

    /// <summary>
    /// Lets an aircraft compose the SPOKEN STATE of a panel control (a button's label suffix or a
    /// read-only status row's text) from several variables it reads itself — the TFDi MD-11's
    /// legend lamps plus latching var plus DC-power gate. Return true and set
    /// <paramref name="stateText"/> ("On", "Available, On", "unpowered"); return false to fall
    /// through to the StateVariable / ValueDescriptions labelling. Called on the UI thread when a
    /// panel is built and whenever a key in the control's
    /// <see cref="SimConnect.SimVarDefinition.StateVariables"/> updates; must read cached values
    /// only, never request.
    /// </summary>
    bool TryDescribeControlState(string varKey, out string stateText);

    // Variable Update Processing

    /// <summary>
    /// Processes aircraft-specific variable updates.
    /// Called for each variable update before generic processing in MainForm.
    /// Allows aircraft to implement custom logic for combining or interpreting multiple variables.
    /// Examples: A320 FCU display combining (value + managed mode), VS/FPA mode handling.
    /// </summary>
    /// <param name="varName">The variable name that was updated</param>
    /// <param name="value">The new value of the variable</param>
    /// <param name="announcer">Screen reader announcer for user feedback</param>
    /// <returns>True if the update was fully processed and no further generic processing needed, false otherwise</returns>
    bool ProcessSimVarUpdate(string varName, double value, Accessibility.ScreenReaderAnnouncer announcer);

    /// <summary>
    /// True when <see cref="ProcessSimVarUpdate"/> for <paramref name="varName"/> speaks a call-out that
    /// ANOTHER Ctrl+M row owns. MainForm's mute wrap (<see cref="Services.DefAnnounceMuteSets"/>)
    /// skips such a variable: applied there, muting this variable's row would also silence the
    /// other row's call-out. Its branch checks each call-out's own row itself, and anything the
    /// variable says for ITSELF either falls through to the generic monitor, which checks this row
    /// after the return, or checks it locally. Only the mute half of the wrap is skipped; the
    /// UI-echo half still applies.
    /// </summary>
    bool IsMuteWrapExempt(string varName);

    /// <summary>
    /// The per-SIM_FRAME airspeed feed of this aircraft's take-off roll callouts
    /// (<see cref="TakeoffVSpeedCallouts"/>), or null when it has none. MainForm pauses that one
    /// subscription while <see cref="TakeoffCalloutFeedNeeded"/> is false and resumes it when it turns
    /// true again, checked after every delivery of the feed and of <c>SIM_ON_GROUND</c>.
    /// </summary>
    string? TakeoffCalloutFeedKey { get; }

    /// <summary>Whether the callouts need the feed now — on the ground, or on a roll still armed
    /// (<see cref="TakeoffVSpeedCallouts.NeedsSamples"/>). Meaningless without a feed key.</summary>
    bool TakeoffCalloutFeedNeeded { get; }

    // UI Variable Setting (Panel Controls)

    /// <summary>
    /// Handles aircraft-specific variable setting from UI panel controls.
    /// Called when user changes a value in a panel control (ComboBox, TextBox+Button) before generic handling.
    /// Allows aircraft to implement custom validation, conversion, or multi-step logic for setting variables.
    /// Examples: A320 autobrake multi-event sending, baro conversion with unit detection, VS/FPA mode validation.
    /// </summary>
    /// <param name="varKey">The variable key being set</param>
    /// <param name="value">The value to set</param>
    /// <param name="varDef">The variable definition</param>
    /// <param name="simConnect">SimConnect manager for sending events and setting values</param>
    /// <param name="announcer">Screen reader announcer for user feedback</param>
    /// <returns>True if aircraft handled the set operation, false to continue with generic handling</returns>
    bool HandleUIVariableSet(string varKey, double value, SimConnect.SimVarDefinition varDef,
        SimConnect.SimConnectManager simConnect, Accessibility.ScreenReaderAnnouncer announcer);

    /// <summary>
    /// A typed panel field's raw text (Enter in a "_SET" box), offered before the text is parsed for
    /// <see cref="HandleUIVariableSet"/>. True when the aircraft handled it, and the numeric call is then
    /// not made. For a field whose words depend on what was typed, which the parsed double cannot tell
    /// apart (an empty box and letters both arrive as NaN): the BlueBird 757's squawk field. Default:
    /// not handled, so every other aircraft keeps the numeric path unchanged.
    /// </summary>
    bool HandleUITypedText(string varKey, string text, SimConnect.SimVarDefinition varDef,
        SimConnect.SimConnectManager simConnect, Accessibility.ScreenReaderAnnouncer announcer) => false;

    /// <summary>
    /// Engage the autopilot for the universal auto-AP-engage feature. The default fires the
    /// stock <c>AUTOPILOT_ON</c> event. Aircraft whose autopilot ignores or misreads that event
    /// override this to press their own engage switch: the PMDG jets (CMD A on the 737, A/P L on
    /// the 777), the FlyByWire family (AP 1 — FBW captures AUTOPILOT_ON into a flag nothing
    /// reads, FO-21), the iFly 737 (CMD A), the TFDi MD-11 (AUTO FLIGHT) and the Fenix (the FCU's
    /// AP1 pushbutton). Implementations should no-op unless the autopilot reads definitely off,
    /// so a toggle-style engage switch can't disconnect it.
    /// </summary>
    void EngageAutopilot(SimConnect.SimConnectManager simConnect);

    /// <summary>
    /// Hard floor (ft AGL) below which THIS aircraft's autopilot refuses to engage, so the
    /// universal auto-engage never presses into a rejection. 0 = no floor. The PMDG 737's
    /// AFDS inhibits CMD engagement below 400 ft RA after takeoff — pressing at the 350 ft
    /// default was silently rejected by the aircraft (the 2026-08 "AP never engages" bug).
    /// </summary>
    int MinimumAutopilotEngageAltitudeAgl { get; }

    /// <summary>
    /// Whether the autopilot is currently engaged: <c>true</c>/<c>false</c> when the aircraft
    /// can be read, <c>null</c> when it exposes no engaged state OR its data feed isn't ready
    /// yet. Never return <c>false</c> for "don't know" — the universal auto-engage retries a
    /// definitive <c>false</c>, and the PMDG engage switches are TOGGLES, so a guessed
    /// <c>false</c> over an engaged autopilot would disconnect it.
    /// </summary>
    bool? IsAutopilotEngaged(SimConnect.SimConnectManager simConnect);

    /// <summary>
    /// Minimum time (ms) the universal auto-engage waits after an attempt, a press or a wait for a
    /// reading, before trying again or giving up. 0 = retry every tick (the stock, idempotent
    /// <c>AUTOPILOT_ON</c>). An aircraft whose engage is a TOGGLE and whose engaged state reaches the
    /// cache no faster than the 1 Hz feed sets 3000 (the FlyByWire family, FO-21; the PMDG 737 and
    /// 777, the iFly 737, the TFDi MD-11 and the Fenix), so a retry never lands on an autopilot the
    /// previous press already engaged.
    /// </summary>
    int AutopilotEngageRetryIntervalMs { get; }

    /// <summary>
    /// True where the universal auto-engage must never press while <c>IsAutopilotEngaged</c> reads
    /// <c>null</c>. The service waits for a definite reading instead, and if none comes within its
    /// attempts it gives the Captain call. Every aircraft whose engage is a toggle sets it: the
    /// FlyByWire family (FO-21, the AP 1 push), the PMDG 737 and 777 (CMD A, A/P L, null until the
    /// first CDA snapshot), the iFly 737 (CMD A), the TFDi MD-11 (AUTO FLIGHT, whose own engage presses
    /// nothing on an unread state), the Fenix (AP1) and the HorizonSim 787 (its AP_MASTER engage, with
    /// an engaged read-back): a blind press could disconnect an autopilot that is already on, and their
    /// <c>null</c> means "not read yet". False (the default) takes the open-loop press-and-announce on a
    /// null reading, which only the stock <c>AUTOPILOT_ON</c> aircraft keep (any aircraft without an
    /// engage of its own).
    /// </summary>
    bool AutopilotEngageWaitsForState { get; }

    // Display System Monitoring (ECAM for Airbus, EICAS for Boeing, etc.)
    // Aircraft without these systems should use the default implementation (does nothing)

    /// <summary>
    /// Starts monitoring the aircraft's display system (ECAM, EICAS, etc.).
    /// This is called when the user enables display monitoring.
    /// Aircraft without display systems should use the default implementation (does nothing).
    /// </summary>
    void StartDisplayMonitoring(SimConnect.SimConnectManager simConnect);

    /// <summary>
    /// Stops monitoring the aircraft's display system (ECAM, EICAS, etc.).
    /// This is called when the user disables display monitoring.
    /// Aircraft without display systems should use the default implementation (does nothing).
    /// </summary>
    void StopDisplayMonitoring(SimConnect.SimConnectManager simConnect);

    /// <summary>
    /// Re-baseline the definition's "first reading is silent" trackers. Called on a
    /// SimConnect RECONNECT as well as an aircraft switch: the definition object survives
    /// a reconnect while SimConnect clears its value cache, so a tracker not reset here
    /// compares flight 2's first reading against a value spoken on flight 1 and announces
    /// a phantom change. MainForm resets its OWN trackers (ice, turbulence, SIGMET
    /// proximity, turnaround) at the same site; this is the definition-owned half. Aircraft
    /// with no such trackers should use the default implementation (does nothing).
    ///
    /// ⚠️ A definition that adds a tracker gated on a "not yet seen" sentinel — a -1, a
    /// bool?, a _prev*/_last* consulted before announcing, a ??= latch, an absent-key
    /// check on a Dictionary — MUST reset it. This list is maintained BY HAND, not
    /// generated: two separate review sweeps of FlyByWireA380Definition/
    /// FlyByWireA320Definition have each found it incomplete, so it is only ever as
    /// complete as the last person who remembered to extend it when they added a tracker.
    /// ⚠️ But reset it in <see cref="OnSimContextReset"/>, not here: this runs on the Connected
    /// branch AFTER the reconnect's first batch has re-fired every variable, so a sentinel reset
    /// here eats the next real change (see OnSimContextReset). What belongs here is what must not
    /// survive into the new session whatever the ordering — latches, pending timers, an armed
    /// state machine.
    /// </summary>
    void ResetAnnouncementBaselines();

    /// <summary>
    /// The values about to arrive describe a DIFFERENT situation from the ones before: the
    /// simulator connection has just dropped (SimConnectManager.ConnectionLost, raised on every
    /// drop — never on a failed connection attempt), or a flight or aircraft has just been
    /// loaded (the AircraftLoaded system event, which fires before the new aircraft's variables
    /// settle). This — not <see cref="ResetAnnouncementBaselines"/> — is
    /// where a baseline-first tracker (a "not yet seen" sentinel, a first-sample seed) is wiped,
    /// so the next delivery of each variable re-seeds it silently and the change AFTER that
    /// speaks. Ordering is the whole point: after a reconnect the cache is cleared, so every
    /// variable re-fires once into ProcessSimVarUpdate, and that first delivery lands BEFORE the
    /// Connected branch calls ResetAnnouncementBaselines; a tracker wiped there loses the
    /// baseline it has just taken and eats the NEXT real change as its baseline — on the MD-11
    /// that was the first master caution, the first COM tune, the first altimeter wind and the
    /// pilot's first perf entry of every reconnected session (found 2026-09-08). The base
    /// (BaseAircraftDefinition) starts the FCU hardware-dial announcer's settle here (a drop then
    /// upgrades it through <see cref="OnVariableCacheCleared"/>), so an override on an aircraft that
    /// uses AnnounceFcuValue must call base; otherwise definitions with no such trackers need not
    /// override it. ⚠️ The two callers differ: a
    /// disconnect clears the cache, so the reconnect re-fires EVERY variable and a wiped tracker
    /// re-seeds on delivery; a flight load clears nothing and the batch fires only on a CHANGED
    /// value, so a tracker wiped for it must be re-seeded from the cache once the values have
    /// settled (the MD-11's SeedFromCache, released by its Md11SeedGate on the batch deliveries'
    /// evidence — a full cycle, a change of the aircraft's own, then quiet — through
    /// <see cref="OnContinuousBatchDelivered"/>;
    /// never a wall clock) or the wipe eats its first change.
    ///
    /// ⚠️ Both halves of that ordering are shared code, so the finding APPLIES to the FBW and
    /// iFly definitions too: each sentinel they reset in ResetAnnouncementBaselines eats its
    /// first post-reconnect change (a COM tune, a baro wind, a squawk, a thrust detent…). Only
    /// the per-tracker consequences are unreviewed; moving those resets here is the fix.
    /// </summary>
    void OnSimContextReset();

    /// <summary>
    /// The SimConnect variable cache was cleared on a connection drop, so the reconnect re-fires every
    /// variable. Called right after <see cref="OnSimContextReset"/> by MainForm.OnConnectionLost. The base
    /// makes the FCU callouts' settle treat that re-fire as the aircraft publishing (Md11SeedGate's rule).
    /// </summary>
    void OnVariableCacheCleared();

    /// <summary>
    /// A continuous batch has finished dispatching: every SimVarUpdated it carried has reached
    /// ProcessSimVarUpdate, whether or not anything in it moved. Raised on the UI thread after
    /// that batch's updates, for every delivery the UI thread can vouch for — MainForm skips one
    /// it would be servicing off-thread or with updates still queued, and the next delivery of
    /// that batch is a period later — so it is evidence that the cache is current for a sample,
    /// not a guarantee of one call per period. The MD-11's context-reset seed pass waits on a
    /// full cycle of these and on the deliveries going quiet (Md11SeedGate);
    /// <see cref="DeferredFlushWatchVariable"/> is the narrower "the batch carrying THIS
    /// variable arrived" form. The base counts the delivery toward the FCU hardware-dial announcer's
    /// settle and speaks the FCU callouts staged while this batch dispatched (a callout is judged on
    /// the whole sample, with the FCU health var wherever it sorts in the batch), so an override on an
    /// aircraft that uses AnnounceFcuValue must call base.
    /// </summary>
    void OnContinuousBatchDelivered(int batchNum);

    /// <summary>
    /// An event SimConnectManager queued while the calc-path probe was pending has just been sent
    /// (SimConnectManager.QueuedEventDispatched). Default (base): restart that event's FCU echo window.
    /// </summary>
    void OnQueuedEventDispatched(string eventName);

    /// <summary>
    /// The monitored variable whose continuous-batch delivery completes an announcement this
    /// definition is currently HOLDING, or null when nothing is held.
    ///
    /// A definition's ProcessSimVarUpdate branch for variable A sometimes needs the value of a
    /// variable B that is dispatched later in the same 1 Hz sample; naming A inline then reads
    /// B's PREVIOUS value. Waiting on B's own branch does not work either, because that branch
    /// runs only when B CHANGED. Waiting on B's BATCH does work: the batch message arrives on
    /// schedule regardless, so once it has been dispatched, B is current for this sample
    /// whether or not it moved. Declare B here and the flush arrives through
    /// <see cref="OnDeferredFlushBatchDelivered"/>.
    ///
    /// Where B sorts into a LATER batch than A, this costs at most one batch period; where it
    /// shares A's batch, the flush lands at the end of that same message (no delay at all).
    /// Return the LAST-sorting variable when several must be current together — waiting on it
    /// waits on the others too, whether or not they share a batch.
    /// </summary>
    string? DeferredFlushWatchVariable { get; }

    /// <summary>
    /// The batch carrying <see cref="DeferredFlushWatchVariable"/> has finished dispatching.
    /// Speak the held announcement, if it is still worth speaking.
    ///
    /// ⚠ This runs OUTSIDE MainForm's <c>announcer.Suppressed</c> wrap around
    /// ProcessSimVarUpdate, so a definition muted centrally (the A32NX family) must consult its
    /// own Ctrl+M disabled set here.
    /// </summary>
    void OnDeferredFlushBatchDelivered(Accessibility.ScreenReaderAnnouncer announcer);

    /// <summary>
    /// Drop any held announcement without speaking it. Called when the context it belongs to is
    /// gone (SimConnect disconnect, aircraft swap, shutdown) — a held call-out must never be
    /// spoken at a different aircraft, or after the sim it describes has gone away.
    /// </summary>
    void CancelDeferredFlush();

    // Visual Landing Guidance Profile

    /// <summary>
    /// Returns the per-aircraft visual-guidance tunables (pitch/bank rate caps, height offsets, tone ranges).
    /// Default implementation in <c>BaseAircraftDefinition</c> returns A320 numbers; override on heavier
    /// or smaller airframes (e.g., 777, 747) for their own wheel offset and rate limits.
    /// </summary>
    VisualGuidanceProfile GetVisualGuidanceProfile();

    /// <summary>
    /// Returns the per-aircraft Waypoint Flight Director tunables (roll gain, bank/pitch caps,
    /// capture radius, low-speed floor, rate-lead, tone mapping). Default in
    /// <c>BaseAircraftDefinition</c> is the A320 baseline; heavier/faster jets override.
    /// </summary>
    WaypointFlightDirectorProfile GetWaypointFlightDirectorProfile();

    /// <summary>
    /// Taxi-turn rollout-anticipation lead, seconds. The steering tone's
    /// heading error is projected this far ahead by the yaw rate so the tone
    /// centres BEFORE the nose reaches the new heading (pilot reaction time +
    /// airframe yaw inertia). Per-aircraft because sim steering response
    /// differs sharply: FBW Airbuses overshoot chronically; PMDG Boeings
    /// barely at all. 0 disables the projection. On an aircraft that sets a different
    /// <see cref="TaxiSharpTurnLeadSeconds"/>, this is the lead for gentle turns.
    /// The runway lineup tone uses the same lead, sharp-turn lead and ceiling.
    /// </summary>
    double TaxiTurnLeadSeconds { get; }

    /// <summary>
    /// Taxi-turn lead, seconds, once a turn has swept past
    /// <c>GuidanceGeometry.SHARP_TURN_RAMP_END_DEG</c> of heading; the lead ramps from
    /// <see cref="TaxiTurnLeadSeconds"/> from <c>SHARP_TURN_RAMP_START_DEG</c>. For an airframe
    /// that carries more swing out of a big turn than a small one. Base default: equal to
    /// <see cref="TaxiTurnLeadSeconds"/>, a constant lead.
    /// </summary>
    double TaxiSharpTurnLeadSeconds { get; }

    /// <summary>
    /// Ceiling, degrees, on the heading the taxi-turn lead may anticipate
    /// (|yawRate × lead| is clamped to it). Per-aircraft because it binds only on an
    /// airframe that taxis at high yaw rates with a long lead: at 30° a 1.7 s lead stops
    /// growing above 17.6°/s. Base default 30.
    /// </summary>
    double TaxiTurnLeadMaxDegrees { get; }

    /// <summary>
    /// True when this aircraft announces its own ice accretion (e.g. the FBW A380's
    /// ice-stick announcer). MainForm's generic STRUCTURAL ICE PCT announcer is
    /// skipped entirely for such aircraft so an icing episode never speaks twice —
    /// the same one-condition-one-call-out rule as the PB-light/ECAM-memo invariant.
    /// </summary>
    bool HasOwnIcingAnnouncer { get; }

    /// <summary>
    /// True when this aircraft plays its own take-off speed callouts (the BlueBird 757 calls 80 knots,
    /// V1 and rotate itself). Takeoff Assist then does not call "80 knots" on it, so a roll never hears
    /// it twice; its "100 knots", which the aircraft does not call, its centerline tone and its pitch
    /// calls are unchanged. False (the default) keeps both speed calls, which every
    /// other aircraft does: the definition-owned V1 / Rotate / V2 machines
    /// (<see cref="TakeoffVSpeedCallouts"/>) are separate and are not governed by this.
    /// </summary>
    bool PlaysOwnTakeoffSpeedCallouts { get; }

    /// <summary>
    /// Null when this aircraft's COM 1 takes the stock tuning events (COM_STBY_RADIO_SET_HZ,
    /// COM1_RADIO_SWAP) the surroundings window's Frequencies list sends on Enter / Shift+Enter;
    /// otherwise the sentence to speak INSTEAD of sending them. The FBW A380 ignores them
    /// (live-verified: its radios tune only through the RMP).
    /// </summary>
    string? StockComTuningRefusal { get; }

    /// <summary>
    /// Null when this aircraft has no way of its own to tune COM 1; otherwise tunes it in place of the stock events and
    /// answers what that slot then holds, in Hz, or null when it did not report: the iniBuilds A350's RMP keys
    /// (it has no stock COM radio). Called on the UI thread.
    /// </summary>
    Task<double?>? TuneCom1Own(SimConnect.SimConnectManager sim, int frequencyHz, bool active);

    /// <summary>
    /// Null when <see cref="TuneCom1Own"/> can run now; otherwise the sentence to speak INSTEAD of calling it: the iniBuilds
    /// A350's RMPs busy with a tuning panel's tune, or no way to write to the aircraft. Asked right before it, on the UI thread.
    /// </summary>
    string? OwnComTuningRefusal(SimConnect.SimConnectManager sim);

    /// <summary>
    /// Null when this aircraft has no metric altitude mode (the A and Q read-outs speak the bare
    /// number); otherwise whether it is on: the FBW A380's FCU MTRS, the iniBuilds A350's METRIC ALT.
    /// While it is on, A and Q read metres and the altitude call-outs run in 300 m bands ([TKO-4]);
    /// while it is off, A and Q say "feet".
    /// </summary>
    bool? MetricAltitude { get; }
}
