using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Aircraft.DA40;

/// <summary>
/// Autopilot → GFC 700 and Flight Director. Both variants.
///
/// The DA40's autopilot is a Garmin GFC 700, and it has no airframe variables of its own:
/// the mode controller is part of the G1000, so its buttons are stock MSFS autopilot events
/// and its lights stock autopilot SimVars, plus the G1000's own L:vars (DA40A-3).
///
/// Why it is a panel and not the display window: anything doable inside a G1000 display does
/// not get a panel (DA40-22), but the GFC 700's buttons are not on the PFD or MFD bezel. They
/// are a separate mode controller between the two screens, so there is no display page to
/// drive them from. What the autopilot is doing still belongs to the display (the FMA, read
/// by the PFD window's Autopilot, Lateral and Vertical lines), and is not repeated here.
///
/// Approach is a push button, like the real key (DA40A-28). It sends the plain AP_APR_HOLD,
/// so the G1000 decides what the press means against its own approach flag, and it reads
/// that flag back. Never AP_APR_HOLD_ON: the G1000 refuses it while its flag is stuck on
/// after the CDI left the localiser. The other mode keys press the same way; the autopilot
/// master and flight director keep their on and off.
///
/// The heading bug and course are physically PFD bezel knobs, but they are what the autopilot
/// flies, so they are here and not on the Radios panel: a pilot selecting HDG mode needs the
/// bug in the same place. Never on both (DA40A-4).
///
/// The autopilot disconnect is deliberately not here. It is on the Stick panel, as the red
/// button on the control stick, next to the trim switch it also interrupts.
/// </summary>
public partial class CowsDA40Definition
{
    private const string AutopilotPanel = "GFC 700";
    private const string FlightDirectorPanel = "Flight Director";

    private static Dictionary<string, SimVarDefinition> BuildAutopilotVariables()
    {
        var v = new Dictionary<string, SimVarDefinition>();

        // ---------- TO/GA ----------
        //
        // The go-around button on the power lever, so it is on the Power and Levers panel (AFM
        // supplement A30: "a power lever mounted GA (go-around) switch"; COWS models no button to
        // click), and in the autopilot window with the mode keys. A press like theirs
        // (ApPressKeys): the event goes out and the FMA answers, "GA" in the air and "TO" on the
        // ground, which is also the button's label.
        v["DA40_AP_TOGA"] = new SimVarDefinition
        {
            Name = "DA40_AP_TOGA",
            DisplayName = "Go Around (TO/GA)",
            Type = SimVarType.LVar,
            UpdateFrequency = UpdateFrequency.Never,
            RenderAsButton = true,
            SuppressRestingButtonState = true,
            IsAnnounced = false
        };

        AddApMode(v, "DA40_AP_MASTER", "AUTOPILOT MASTER", "Autopilot");
        // Never add a yaw damper control: this aeroplane has none. Measured in flight,
        // K:YAW_DAMPER_ON leaves AUTOPILOT YAW DAMPER at 0, and systems.cfg carries
        // `yaw_damper_gain = 0`. The G1000 draws a YD slot on the FMA because the stock strip
        // has one; the label scrapes empty.

        // ---------- Lateral modes ----------
        AddApMode(v, "DA40_AP_HDG", "AUTOPILOT HEADING LOCK", "Heading Mode");
        AddApMode(v, "DA40_AP_NAV", "AUTOPILOT NAV1 LOCK", "Navigation Mode");
        // ⚠️ The G1000's own approach flag, never AUTOPILOT APPROACH HOLD (DA40A-28): the stock
        // var drops to 0 while the G1000 still has approach mode on. A push button: the press
        // is AP_APR_HOLD.
        AddApMode(v, "DA40_AP_APR", "WTAP_Garmin_Approach_Mode_On", "Approach Mode",
            SimVarType.LVar, "number");
        AddApMode(v, "DA40_AP_BC", "AUTOPILOT BACKCOURSE HOLD", "Backcourse Mode");

        // ---------- Vertical modes ----------
        AddApMode(v, "DA40_AP_ALT", "AUTOPILOT ALTITUDE LOCK", "Altitude Hold");
        // The VNV key, beside ALT on the bezel. ⚠️ Its state is the G1000's own VNAV state, never
        // L:XMLVAR_VNAVButtonValue, the only thing the key itself flips (DA40A-30): 2 is on, 1 is
        // enabled and off, 0 is disabled (VNavState).
        AddApMode(v, VnvKey, "WTAP_VNav_State", VnvName,
            SimVarType.LVar, "number");
        v[VnvKey].ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "Off", [2] = "On" };
        AddApMode(v, "DA40_AP_VS", "AUTOPILOT VERTICAL HOLD", "Vertical Speed Mode");
        AddApMode(v, "DA40_AP_FLC", "AUTOPILOT FLIGHT LEVEL CHANGE", "Flight Level Change");

        // ---------- Selected values ----------
        AddApValue(v, "DA40_AP_ALT_SET", "AUTOPILOT ALTITUDE LOCK VAR", "Selected Altitude",
            "feet", "F0");
        AddApValue(v, "DA40_AP_VS_SET", "AUTOPILOT VERTICAL HOLD VAR", "Selected Vertical Speed",
            "feet per minute", "F0");
        AddApValue(v, "DA40_AP_IAS_SET", "AUTOPILOT AIRSPEED HOLD VAR", "Selected Airspeed",
            "knots", "F0");
        AddApValue(v, "DA40_AP_HDG_SET", "AUTOPILOT HEADING LOCK DIR", "Heading Bug",
            "degrees", "F0");
        AddApValue(v, "DA40_AP_CRS_SET", "NAV OBS:1", "Course",
            "degrees", "F0");

        // ⚠️ The course is the CDI's, not NAV 1's (DA40A-20). The CRS knob sets the course of
        // whatever the CDI is on (measured live on the NG, 2026-10-06, one AS1000_PFD_CRS_INC
        // each): CDI on NAV 2 moved NAV OBS:2 and left NAV OBS:1 alone; CDI on GPS moved GPS
        // OBS VALUE, the course OBS mode will fly. The two other courses ride the same settle
        // announcer, and only the CDI's own course speaks.
        AddApValue(v, "DA40_AP_CRS_NAV2", "NAV OBS:2", "NAV 2 Course", "degrees", "F0");
        AddApValue(v, "DA40_AP_CRS_GPS", "GPS OBS VALUE", "GPS OBS Course", "degrees", "F0");

        // Which source the CDI is on: GPS DRIVES NAV1 is 1 on GPS, otherwise AUTOPILOT NAV
        // SELECTED names the NAV radio (measured stepping the PFD's CDI softkey GPS, LOC1,
        // LOC2: 1/1, 0/1, 0/2). Cached, silent, never a Ctrl+M row.
        v["DA40_CDI_GPS"] = new SimVarDefinition
        {
            Name = "GPS DRIVES NAV1",
            DisplayName = "CDI on GPS",
            Type = SimVarType.SimVar,
            Units = "bool",
            UpdateFrequency = UpdateFrequency.Continuous,
            IsAnnounced = true,
            ExcludeFromMonitorManager = true,
            ExcludeFromBatch = true,   // per frame, with the courses it re-syncs
            HighFrequency = true
        };
        v["DA40_CDI_NAV"] = new SimVarDefinition
        {
            Name = "AUTOPILOT NAV SELECTED",
            DisplayName = "CDI NAV radio",
            Type = SimVarType.SimVar,
            Units = "number",
            UpdateFrequency = UpdateFrequency.Continuous,
            IsAnnounced = true,
            ExcludeFromMonitorManager = true,
            ExcludeFromBatch = true,
            HighFrequency = true
        };

        // No step buttons for the five selected values, by the pilot's ruling: the panel has the
        // typed fields, and the knobs are on the pilot's hardware and on Ctrl+A / S / H / V. The
        // measured step events and sizes (VOR1_OBI_INC, HEADING_BUG_INC, AP_ALT_VAR_INC,
        // AP_VS_VAR_INC, AP_SPD_VAR_INC) are in docs/da40.md.

        // ---------- The GFC 700's pre-flight test ----------
        //
        // On a real GFC 700 this says whether the autopilot may be relied on at all; the PFD
        // annunciates PFT while it runs. The state machine is the model's own:
        //
        //   AFCS_TEST   0 idle, 1 running (10 s), 2 complete, -1 the AFCS itself failed
        //   AFCS_PFT    0 not started, 1 running, 2 passed, 3 passed and latched,
        //               -1 failed, -2 failed and latched
        //
        // Pressing the disconnect during the test fails it: while AFCS_PFT is 1, INPUT_AP_DISC
        // - or an elevator, aileron or trim servo failure reaching 2 - drives it to -1. It
        // needs five seconds undisturbed.
        v["DA40_AP_PFT"] = new SimVarDefinition
        {
            Name = "AFCS_PFT",
            DisplayName = "Autopilot Pre-flight Test",
            Type = SimVarType.LVar,
            Units = "number",
            UpdateFrequency = UpdateFrequency.Continuous,
            IsAnnounced = true,
            ValueDescriptions = new Dictionary<double, string>
            {
                [-2] = "FAILED",
                [-1] = "FAILED",
                [0] = "not started",
                // "running" alone, never what not to touch while it runs: a state announcement
                // does not coach (DA40-8). That the disconnect fails the test is in docs/da40.md.
                [1] = "running",
                [2] = "passed",
                [3] = "passed"
            }
        };

        v["DA40_AP_SELFTEST"] = new SimVarDefinition
        {
            Name = "AFCS_TEST",
            DisplayName = "Autopilot Self Test",
            Type = SimVarType.LVar,
            Units = "number",
            UpdateFrequency = UpdateFrequency.Continuous,
            IsAnnounced = true,
            ValueDescriptions = new Dictionary<double, string>
            {
                [-1] = "FAILED - partial panel",
                [0] = "not started",
                [1] = "running",
                [2] = "complete"
            }
        };

        // Not AddFlag: that helper leaves a flag OnRequest and unannounced (DA40-11), and an
        // autopilot failure must interrupt the pilot.
        v["DA40_AP_FAILED"] = new SimVarDefinition
        {
            Name = "AFCS_FAILED",
            DisplayName = "Autopilot Failed",
            Type = SimVarType.LVar,
            Units = "number",
            UpdateFrequency = UpdateFrequency.Continuous,
            IsAnnounced = true,
            ValueDescriptions = new Dictionary<double, string> { [0] = "No", [1] = "YES" }
        };

        // ---------- Flight Director ----------
        v["DA40_AP_FD"] = new SimVarDefinition
        {
            Name = "AUTOPILOT FLIGHT DIRECTOR ACTIVE:1",
            DisplayName = "Flight Director",
            Type = SimVarType.SimVar,
            Units = "bool",
            UpdateFrequency = UpdateFrequency.Continuous,
            IsAnnounced = true,
            ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "On" },
            // On is said by the FMA (its modes appear); Off is said here, like the master's.
            RefreshControlWhenDefHandled = _ => true,
            // The FD key, on the GFC 700 panel beside AP (ApSwitchIsPress).
            RenderAsButton = true
        };

        // The command attitude the bars are showing: for a blind pilot the numbers are the
        // bars, and they make a hand-flown departure to an FD command possible.
        // ⚠️ Both are rendered through TryGetDisplayOverride, never as a raw signed number:
        // MSFS reports pitch negative for nose up (the DA40 on its gear sits nose up and reads
        // PLANE PITCH DEGREES -2.90, ATTITUDE INDICATOR PITCH DEGREES the same), so a commanded
        // -3.0 is three degrees nose up, and a pilot flying the raw number would push when they
        // should pull.
        AddApValue(v, "DA40_AP_FD_PITCH", "AUTOPILOT FLIGHT DIRECTOR PITCH", "Commanded Pitch",
            "degrees", "F1");
        AddApValue(v, "DA40_AP_FD_BANK", "AUTOPILOT FLIGHT DIRECTOR BANK", "Commanded Bank",
            "degrees", "F1");

        return v;
    }

    /// <summary>
    /// The flight director bars, as words rather than a signed number.
    ///
    /// Sign: MSFS reports pitch negative for nose up and bank left-positive - the same
    /// left-positive convention the visual-guidance tone has to undo.
    ///
    /// Denormals: a level bank command can read 1.43e-305 (measured live), so anything under a
    /// twentieth of a degree is level.
    /// </summary>
    private static string DescribeFlightDirector(string varKey, double value)
    {
        // Undo the sign here, once, so everything downstream reads naturally.
        double v = -value;
        if (Math.Abs(v) < 0.05) v = 0;

        string magnitude = Math.Abs(v).ToString("F1",
            System.Globalization.CultureInfo.InvariantCulture);

        if (varKey == "DA40_AP_FD_PITCH")
        {
            if (v == 0) return "level";
            return magnitude + " degrees nose " + (v > 0 ? "up" : "down");
        }

        if (v == 0) return "wings level";
        return magnitude + " degrees " + (v > 0 ? "right" : "left");
    }

    /// <summary>
    /// The GFC 700 mode keys, which send the real key's plain event (DA40A-28). The autopilot
    /// master and the flight director are panel buttons too (<see cref="ApSwitchIsPress"/>), but
    /// keep their ON/OFF events: BA reads the same state the sim keeps for them.
    /// </summary>
    internal static bool ApModeIsPress(string key) => Array.IndexOf(ApPressKeys, key) >= 0;

    /// <summary>
    /// The AP and FD keys, which a press turns the other way from the state BA reads. Buttons,
    /// never combos: a combo keeps showing "On" over a refused engage, since nothing moves to
    /// correct it.
    /// </summary>
    internal static bool ApSwitchIsPress(string key) => key is "DA40_AP_MASTER" or "DA40_AP_FD";

    private const string VnvKey = "DA40_AP_VNV", VnvName = "Vertical Navigation (VNV)";

    private static readonly string[] ApPressKeys =
    {
        "DA40_AP_HDG", "DA40_AP_NAV", "DA40_AP_APR", "DA40_AP_BC", "DA40_AP_ALT", VnvKey, "DA40_AP_VS",
        "DA40_AP_FLC", "DA40_AP_TOGA"
    };

    /// <summary>Whether a GFC 700 row's value means on: VNV's is the G1000's VNAV state, on at 2.</summary>
    internal static bool ApRowIsOn(string key, double value) => value >= (key == VnvKey ? 1.5 : 0.5);

    /// <summary>An autopilot mode or the master: a two-state row backed by a stock SimVar, rendered as a button.</summary>
    private static void AddApMode(Dictionary<string, SimVarDefinition> v, string key,
        string simvar, string display, SimVarType type = SimVarType.SimVar, string units = "bool")
    {
        v[key] = new SimVarDefinition
        {
            Name = simvar,
            DisplayName = display,
            Type = type,
            Units = units,
            UpdateFrequency = UpdateFrequency.Continuous,
            IsAnnounced = true,
            ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "On" },
            // The mode buttons speak through the FMA (ApModeIsSpokenByFma), so their rows are
            // def-handled - and their labels must still follow the aeroplane in an open panel.
            RefreshControlWhenDefHandled = _ => true,
            ExcludeFromMonitorManager = key != "DA40_AP_MASTER",
            // Per frame, like the selected values (AddApValue): the mode change and the target
            // it syncs (VS to the current rate, FLC to the current speed) then arrive in the
            // same frame, so the target's settle knows a mode engaged (ApModeSyncMs).
            ExcludeFromBatch = true,
            HighFrequency = true,
            RenderAsButton = true
        };
    }

    /// <summary>
    /// Refuses a typed value outside what the instrument accepts, saying the range, and
    /// returns true when it did. Nothing is sent: a value the pilot did not type is never
    /// put into the aeroplane on their behalf.
    /// </summary>
    internal static bool OutOfRange(Accessibility.ScreenReaderAnnouncer announcer, double value,
        double low, double high, string format, string what)
    {
        if (value >= low && value <= high) return false;
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        announcer.AnnounceImmediate(
            $"{value.ToString(format, inv)} is outside {what}, {low.ToString(format, inv)} to {high.ToString(format, inv)}. Not set.");
        return true;
    }

    // ---------- The AFCS's own health, settled ----------
    //
    // A power dip makes these churn: an in-flight restart's crank drops the AFCS bus, and the
    // rows change eight times in eight seconds (measured 2026-10-12) for one event whose outcome
    // is "running". So they settle and say where they came to rest, once, in one sentence; a
    // value back where it was says nothing. The test and its result are announced (DA40A-5).
    private static readonly string[] AfcsStatusKeys = { "DA40_AP_SELFTEST", "DA40_AP_PFT", "DA40_AP_FAILED" };

    /// <summary>
    /// How still the AFCS status must be. A batch-fed value (DA40S-2): over one 1 Hz period,
    /// and long enough for a crank's dip to come and go.
    /// </summary>
    private const int AfcsStatusSettleMs = 2500;

    private System.Windows.Forms.Timer? _afcsSettle;
    private Accessibility.ScreenReaderAnnouncer? _afcsAnnouncer;
    private readonly Dictionary<string, double> _afcsPending = new(StringComparer.Ordinal);
    private readonly Dictionary<string, double> _afcsSpoken = new(StringComparer.Ordinal);

    /// <summary>How long after a mode press the PFD is read (<c>G1000CasWatcher.ReadNowAsync</c>)
    /// and the FMA asked whether it moved. Measured 2026-10-27 (NG on the ground, 2020): the
    /// FMA showed HDG, VS, ALT and FLC 112-198 ms after the press, so 500 ms is 2.5 times the
    /// slowest.</summary>
    internal const int ApPressCheckMs = 500;

    /// <summary>If the read on demand got nothing (no socket), how much longer to wait for the
    /// watcher's own poll before giving up: two of its 1.5 s polls.</summary>
    internal const int ApPressFallbackMs = 3000;

    /// <summary>When a press the first read would answer with words is read again, and only then
    /// spoken. ⚠️ A mode key is a toggle (DA40A-28): a "no change" said over a press the G1000 is
    /// still drawing invites the second press that cancels it. The 500 ms read was measured only
    /// parked on MSFS 2020, and NAV arming a localizer has no row of its own to answer for it
    /// (`AUTOPILOT NAV1 LOCK` stays 0 with LOC armed). A refusal is said 1.5 s after the press.</summary>
    internal const int ApPressRecheckMs = 1500;

    /// <summary>The flight director is answered by its own state, which reaches BA about once a
    /// second (measured up to ~1 s), after a refused press's FMA flicker of ~0.4 s. The GFC 700
    /// refuses FD off while the autopilot flies, on MSFS 2020 and 2024 (2026-10-27).</summary>
    internal const int ApFdCheckMs = 1500;

    /// <summary>
    /// Whether a mode press went unanswered: the FMA did not move, and the PFD has been read
    /// since (at least <see cref="ApPressCheckMs"/> after the press). The GFC 700 refuses presses
    /// silently - APR from HDG after a go-around, NAV and APR in a quick run, AP while in GA
    /// (measured 2026-10-19). Without fresh rows nothing is known, so nothing is said.
    /// ⚠️ Its own row moving is an answer too: the G1000 keeps "AP" flashing on the FMA for
    /// seconds after a disconnect, so on the FMA alone AP OFF would say "Autopilot: no change"
    /// over an autopilot that had just let go.
    /// </summary>
    internal static bool ApPressUnanswered(int changesBefore, int changesNow, DateTime lastRowsAt,
        DateTime pressedAt, bool rowMoved)
        => !rowMoved && changesNow == changesBefore && RowsReadSince(lastRowsAt, pressedAt);

    /// <summary>Whether rows were read late enough after a press to show it.</summary>
    internal static bool RowsReadSince(DateTime lastRowsAt, DateTime pressedAt)
        => lastRowsAt >= pressedAt.AddMilliseconds(ApPressCheckMs);

    internal static string ApPressNoChangeText(string control) => control + ": no change";

    /// <summary>
    /// What an Approach press says once <see cref="ApPressCheckMs"/> has passed: "no change" when
    /// the G1000's own flag did not move, else nothing (DA40A-28). Its answer is the flag, never
    /// the FMA counter: a refused press that also turns the flight director on moves the FMA. The
    /// flag is compared by value at the press and now, not by edges. A flag that moved is said by
    /// <see cref="ApproachFlagNews"/>, whoever pressed. Pure so the suite can pin it.
    /// </summary>
    internal static string? ApproachPressAnswer(double? flagBefore, double? flagNow)
        => flagBefore is double b && flagNow is double n && (b >= 0.5) == (n >= 0.5)
            ? ApPressNoChangeText("Approach Mode") : null;

    /// <summary>
    /// What the approach flag moving says, or null for nothing (DA40A-28). Spoken only when the
    /// FMA's approach modes did not show it on rows read since: clearing a stuck flag moves
    /// nothing on the FMA, and without fresh rows the flag is the only answer there is. It is said
    /// whoever pressed APR, BA or a hardware panel BA never sees. Pure so the suite can pin it.
    /// </summary>
    internal static string? ApproachFlagNews(bool on, string approachBefore, string approachNow, bool rowsFresh)
        => rowsFresh && approachBefore != approachNow ? null : "Approach Mode: " + (on ? "On" : "Off");

    /// <summary>
    /// What the G1000's VNAV state moving says, or null for nothing (DA40A-30): "On, nothing armed"
    /// or "Off", whoever pressed VNV. Silent whenever the FMA has changed since or shows VNV's own
    /// modes, since the FMA is then what is said: arming and disarming the path, and a glidepath
    /// capture, which turns VNAV off by itself. Pure so the suite can pin it.
    /// </summary>
    internal static string? VnvStateNews(bool on, bool fmaChanged, string fma, bool rowsFresh)
    {
        string state = DescribeVnvState(on, fma, rowsFresh);
        return fmaChanged || state is not ("Off" or "On" or OnNothingArmed) ? null : VnvName + ": " + state;
    }

    /// <summary>
    /// The approach modes on an FMA string ("ROL, LOC armed, PIT, ALTS armed, GS armed" gives
    /// "LOC armed, GS armed"): LOC, BC, VAPP, GS and GP, and GPS only beside GP, since GPS
    /// alone is the ordinary lateral mode. Pure so the suite can pin it.
    /// </summary>
    internal static string ApproachModesOnFma(string fma)
    {
        var tokens = FmaTokens(fma);
        bool gp = tokens.Any(t => ModeBase(t) == "GP");
        return string.Join(", ", tokens.Where(t => ModeBase(t) switch
        {
            "LOC" or "BC" or "VAPP" or "GS" or "GP" => true,
            "GPS" => gp,
            _ => false
        }));
    }

    /// <summary>
    /// The FMA's modes one by one. ⚠️ "GS/V" and "GP/V" are two armed modes in one slot (the G1000's
    /// Fma.tsx, getVerticalApproachArmedString): the approach's GS or GP, and VNV's VPTH.
    /// </summary>
    private static string[] FmaTokens(string fma) => G1000.G1000CasWatcher.FmaModes(fma)
        .Split(", ", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .SelectMany(t => t is "GS/V armed" or "GP/V armed" ? new[] { t[..2] + " armed", "VPTH armed" } : new[] { t })
        .ToArray();

    /// <summary>An FMA mode without its " armed" ("GS armed" gives "GS").</summary>
    private static string ModeBase(string token)
        => token.EndsWith(" armed", StringComparison.Ordinal) ? token[..^6] : token;

    /// <summary>
    /// The Approach button's state in the autopilot window: the flag, and while it is on the
    /// approach modes the FMA shows ("LOC armed, GS armed"), or "On, nothing armed" when the
    /// flag is on and the FMA shows none. An FMA not read lately says plain "On", never a false
    /// "nothing armed". ⚠️ An FMA read before the flag moved keeps the label it had
    /// (<paramref name="shownBefore"/>, else "On"): the flag moves within a frame of the press,
    /// the FMA only when the PFD is next read, and a label computed in between would say "On,
    /// nothing armed" over an approach being armed. The flag going off is "Off" at once. Pure so
    /// the suite can pin it.
    /// </summary>
    internal static string DescribeApproachState(double? flag, string fma, bool fmaFresh,
        bool fmaPredatesFlag = false, string? shownBefore = null)
        => DescribeFlaggedMode(flag is double f ? f >= 0.5 : null, ApproachModesOnFma(fma), fmaFresh, fmaPredatesFlag, shownBefore);

    /// <summary>
    /// The VNV button's state: the G1000's VNAV state, and while it is on what the FMA shows for it,
    /// "VPTH armed", "VPTH", or "ALTV" (the altitude the flight plan asks for), alone or together.
    /// "On, nothing armed" is VNAV on with the path not armed (below 30 knots, or the selected
    /// altitude not more than 75 feet below the aeroplane): it arms by itself, and a press turns it off.
    /// ALTS is the selected altitude's, never VNV's. Pure so the suite can pin it.
    /// </summary>
    internal static string DescribeVnvState(bool? on, string fma, bool fmaFresh,
        bool fmaPredatesFlag = false, string? shownBefore = null)
        => DescribeFlaggedMode(on, string.Join(", ", FmaTokens(fma).Where(t => ModeBase(t) is "VPTH" or "ALTV").Distinct()),
            fmaFresh, fmaPredatesFlag, shownBefore);

    /// <summary>A key whose on and off is the G1000's own flag, and whose modes are the FMA's.</summary>
    private static string DescribeFlaggedMode(bool? on, string modes, bool fmaFresh, bool fmaPredatesFlag, string? shownBefore)
    {
        if (on is not bool o) return "";
        if (!o) return "Off";
        if (!fmaFresh) return "On";
        if (fmaPredatesFlag) return string.IsNullOrEmpty(shownBefore) ? "On" : shownBefore;
        return modes.Length > 0 ? modes : OnNothingArmed;
    }

    private const string OnNothingArmed = "On, nothing armed";

    /// <summary>
    /// A mode key's state as the FMA shows it ("GPS armed", "GPS", "Off"), for its button label.
    /// ⚠️ Never the stock row: `AUTOPILOT NAV1 LOCK` reads 0 with LOC/BC armed and 1 with GPS
    /// armed (measured 2026-10-27). NAV owns GPS, VOR, LOC and BC, less whatever the approach is
    /// using while the approach flag is on (<see cref="ApproachModesOnFma"/>), never less all
    /// four: GPS flying with LOC and GS armed for an ILS is NAV's; GPS beside GP is the RNAV
    /// approach's. An FMA not read lately falls back to the row's On/Off.
    /// Approach has its own (DescribeApproachState). Pure so the suite can pin it.
    /// </summary>
    internal static string DescribeModeState(string key, bool? rowOn, string fma, bool fmaFresh, bool approachOn)
    {
        if (!fmaFresh) return rowOn is bool on ? (on ? "On" : "Off") : "";
        var approachModes = approachOn ? FmaTokens(ApproachModesOnFma(fma)).Select(ModeBase).ToHashSet() : new HashSet<string>();
        string[] mine = key switch
        {
            "DA40_AP_HDG" => new[] { "HDG" },
            "DA40_AP_NAV" => new[] { "GPS", "VOR", "LOC", "BC" }.Where(m => !approachModes.Contains(m)).ToArray(),
            "DA40_AP_BC" => new[] { "BC" },
            "DA40_AP_ALT" => new[] { "ALT" },
            "DA40_AP_VS" => new[] { "VS" },
            "DA40_AP_FLC" => new[] { "FLC" },
            "DA40_AP_TOGA" => new[] { "GA", "TO" },
            _ => Array.Empty<string>()
        };
        // Distinct: a go-around is the lateral and the vertical mode at once, "GA, GA".
        string s = string.Join(", ", FmaTokens(fma).Where(t => mine.Contains(ModeBase(t))).Distinct());
        return s.Length > 0 ? s : "Off";
    }

    /// <summary>A mode key's label state now, from the FMA (Approach and VNV from their flag and the FMA).</summary>
    private string ModeLabelState(string key)
    {
        bool fresh = FmaIsFresh();
        bool? row = _apRowState.TryGetValue(key, out bool r) ? r : null;
        if (key is "DA40_AP_APR" or VnvKey)
        {
            bool predates = _apRowMovedAt.TryGetValue(key, out DateTime moved) && Cas.LastRowsAt < moved;
            _flagLabels.TryGetValue(key, out string? before);
            return _flagLabels[key] = key == VnvKey
                ? DescribeVnvState(row, Cas.CurrentFma, fresh, predates, before)
                : DescribeApproachState(row is bool on ? (on ? 1 : 0) : null, Cas.CurrentFma, fresh, predates, before);
        }
        bool apr = _apRowState.TryGetValue("DA40_AP_APR", out bool a) && a;
        return DescribeModeState(key, row, Cas.CurrentFma, fresh, apr);
    }

    /// <summary>When each mode row last moved, and the label last given to a key with a flag of its
    /// own: held while the FMA predates the flag (<see cref="DescribeApproachState"/>).</summary>
    private readonly Dictionary<string, DateTime> _apRowMovedAt = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _flagLabels = new(StringComparer.Ordinal);

    /// <summary>
    /// Every PFD read relabels the panel's mode buttons (<see cref="RelabelControl"/>): they are
    /// labelled from the FMA, and a press's own row arrives about 70 ms after it, before the FMA
    /// is next read, so the relabel the row triggers uses the FMA from before the press ("Heading
    /// Mode: Off" with HDG flying) (DA40A-29). The autopilot window polls its labels itself.
    /// </summary>
    private void RelabelApModeButtons()
    {
        if (RelabelControl is not { } relabel) return;
        foreach (string key in ApPressKeys) relabel(key);
    }

    /// <summary>The panel's mode buttons are labelled the same way as the autopilot window's; a MIC key shows its light.</summary>
    public override bool TryDescribeControlState(string varKey, out string stateText)
    {
        stateText = ApModeIsPress(varKey) ? ModeLabelState(varKey) : MicKeyState(varKey, _transmitRadio);
        return stateText.Length > 0;
    }

    /// <summary>Whether the FMA was read recently enough to describe (two of the watcher's polls).</summary>
    private bool FmaIsFresh() => Cas.LastRowsAt >= Cas.Now().AddSeconds(-4);

    // One per key: a press of another mode inside the check must not cancel this one's answer.
    private readonly Dictionary<string, System.Windows.Forms.Timer> _apPressTimers = new(StringComparer.Ordinal);

    /// <summary>Each GFC 700 mode row's last state and how often it has moved, for the press check.</summary>
    private readonly Dictionary<string, bool> _apRowState = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _apRowMoves = new(StringComparer.Ordinal);

    private static readonly HashSet<string> ApModeRows = new(StringComparer.Ordinal)
    {
        "DA40_AP_MASTER", "DA40_AP_FD", "DA40_AP_HDG", "DA40_AP_NAV", "DA40_AP_APR", "DA40_AP_BC",
        "DA40_AP_ALT", VnvKey, "DA40_AP_VS", "DA40_AP_FLC", "DA40_AP_TOGA"
    };

    private void NoteApRowForPress(string varKey, double value, ScreenReaderAnnouncer announcer)
    {
        // The go-around button has no variable of its own; its read-back is a row beside it.
        if (varKey == "DA40_AP_TOGA_ACTIVE") varKey = "DA40_AP_TOGA";
        if (!ApModeRows.Contains(varKey)) return;
        bool on = ApRowIsOn(varKey, value);
        if (_apRowState.TryGetValue(varKey, out bool was) && was != on)
        {
            _apRowMoves[varKey] = _apRowMoves.GetValueOrDefault(varKey) + 1;
            _apRowMovedAt[varKey] = Cas.Now();
            if (varKey is "DA40_AP_APR" or VnvKey) WatchFlag(varKey, on, announcer);
        }
        _apRowState[varKey] = on;
    }

    // Approach's and VNV's check in progress: the flag moving again supersedes it.
    private readonly Dictionary<string, System.Windows.Forms.Timer> _apFlagTimers = new(StringComparer.Ordinal);

    /// <summary>
    /// The approach flag or the VNAV state moved, whoever pressed the key: BA's buttons, or a
    /// hardware panel BA never sees. Read the PFD at <see cref="ApPressCheckMs"/> and say the flag if
    /// the FMA does not show it (<see cref="ApproachFlagNews"/>, <see cref="VnvStateNews"/>), read
    /// again at <see cref="ApPressRecheckMs"/> first, as a press is. Clearing a stuck approach flag,
    /// or turning VNAV on or off with no path to arm, moves nothing on the FMA, so without this
    /// the press is silent.
    /// </summary>
    private void WatchFlag(string key, bool on, ScreenReaderAnnouncer announcer)
    {
        DateTime movedAt = Cas.Now();
        string approachBefore = ApproachModesOnFma(Cas.CurrentFma);
        int fmaBefore = Cas.FmaChanges;
        if (_apFlagTimers.Remove(key, out var old)) { old.Stop(); old.Dispose(); }
        var timer = new System.Windows.Forms.Timer { Interval = ApPressCheckMs };
        _apFlagTimers[key] = timer;
        int generation = _apPressGeneration;
        bool Current() => _apPressGeneration == generation
            && _apFlagTimers.TryGetValue(key, out var mine) && ReferenceEquals(mine, timer);
        timer.Tick += async (_, _) =>
        {
            timer.Stop();
            if (!await Cas.ReadNowAsync() || !RowsReadSince(Cas.LastRowsAt, movedAt))
                await Task.Delay(ApPressFallbackMs);
            if (!Current()) return;

            string? say = News();
            if (say != null)
            {
                TimeSpan wait = movedAt.AddMilliseconds(ApPressRecheckMs) - Cas.Now();
                if (wait > TimeSpan.Zero) await Task.Delay(wait);
                await Cas.ReadNowAsync();
                if (!Current()) return;
                say = News();
            }
            // A flight load re-sets the flag with everything else: recorded, never spoken (DA40-14).
            if (say != null) UnderLoadSettle(announcer, () => announcer.AnnounceImmediate(say));

            string? News()
            {
                bool rowsFresh = RowsReadSince(Cas.LastRowsAt, movedAt);
                return key == VnvKey
                    ? VnvStateNews(on, Cas.FmaChanges != fmaBefore, Cas.CurrentFma, rowsFresh)
                    : ApproachFlagNews(on, approachBefore, ApproachModesOnFma(Cas.CurrentFma), rowsFresh);
            }
        };
        timer.Start();
    }

    private void WatchApPress(string varKey, ScreenReaderAnnouncer announcer)
    {
        if (!GetVariables().TryGetValue(varKey, out var def)) return;
        int before = Cas.FmaChanges;
        int rowBefore = _apRowMoves.GetValueOrDefault(varKey);
        DateTime pressedAt = Cas.Now();
        double? flagBefore = _apRowState.TryGetValue(varKey, out bool st) ? (st ? 1 : 0) : null;

        if (_apPressTimers.Remove(varKey, out var old)) { old.Stop(); old.Dispose(); }
        bool fd = varKey == "DA40_AP_FD";
        var timer = new System.Windows.Forms.Timer { Interval = fd ? ApFdCheckMs : ApPressCheckMs };
        _apPressTimers[varKey] = timer;
        int generation = _apPressGeneration;
        // Only the last press in a quick run is answered, and none after the watch is stopped.
        bool Current() => _apPressGeneration == generation && !_apPressTimers.ContainsKey(varKey);
        timer.Tick += async (_, _) =>
        {
            timer.Stop();
            if (_apPressTimers.TryGetValue(varKey, out var mine) && mine == timer) _apPressTimers.Remove(varKey);
            timer.Dispose();

            // The director is answered by its own state, by value: a refused Off flickers the FMA
            // for one poll, which the counter would take for an answer. A change is said
            // by NVDA reading the button's new label and by the FMA, so nothing more here.
            if (fd)
            {
                if (flagBefore is double fb && _apRowState.TryGetValue(varKey, out bool fdNow)
                    && (fb >= 0.5) == fdNow)
                    announcer.AnnounceImmediate(ApPressNoChangeText(def.DisplayName));
                return;
            }

            // Read the PFD now rather than wait for the next poll; with no socket, give the
            // watcher's own poll time to land.
            if (!await Cas.ReadNowAsync() || !RowsReadSince(Cas.LastRowsAt, pressedAt))
                await Task.Delay(ApPressFallbackMs);
            if (!Current()) return;

            // ⚠️ READ AGAIN BEFORE SPEAKING (ApPressRecheckMs): a press is a toggle, and a "no
            // change" over a press still being drawn invites the press that cancels it.
            string? say = Answer();
            if (say != null)
            {
                TimeSpan wait = pressedAt.AddMilliseconds(ApPressRecheckMs) - Cas.Now();
                if (wait > TimeSpan.Zero) await Task.Delay(wait);
                await Cas.ReadNowAsync();
                if (!Current()) return;
                say = Answer();
            }
            if (say != null) announcer.AnnounceImmediate(say);

            string? Answer()
            {
                if (varKey == "DA40_AP_APR")
                    return ApproachPressAnswer(flagBefore,
                        _apRowState.TryGetValue(varKey, out bool now) ? (now ? 1 : 0) : null);
                bool rowMoved = _apRowMoves.GetValueOrDefault(varKey) != rowBefore;
                return ApPressUnanswered(before, Cas.FmaChanges, Cas.LastRowsAt, pressedAt, rowMoved)
                    ? ApPressNoChangeText(def.DisplayName) : null;
            }
        };
        timer.Start();
    }

    // Bumped when the watch stops, so a check still waiting on a read says nothing afterwards.
    private int _apPressGeneration;

    private void StopApPressWatch()
    {
        _apPressGeneration++;
        foreach (var t in _apPressTimers.Values)
            try { t.Stop(); t.Dispose(); } catch { }
        _apPressTimers.Clear();
        foreach (var t in _apFlagTimers.Values)
            try { t.Stop(); t.Dispose(); } catch { }
        _apFlagTimers.Clear();
    }

    /// <summary>
    /// Whether a settled AFCS status is worth saying. "Not started" never is (DA40A-27): the self
    /// test and pre-flight test return to 0 only when the AFCS loses power or resets, as at a
    /// shutdown, and it would read like a result. The power-up's "running" and its outcome still
    /// speak (DA40A-5); the failure flag keeps both edges.
    /// </summary>
    internal static bool AfcsStatusIsNews(string key, double was, double now)
    {
        if (Math.Abs(was - now) <= 0.01) return false;
        bool test = key == "DA40_AP_SELFTEST" || key == "DA40_AP_PFT";
        return !(test && Math.Round(now) == 0);
    }

    private bool NoteAfcsStatus(string varKey, double value, Accessibility.ScreenReaderAnnouncer announcer)
    {
        if (Array.IndexOf(AfcsStatusKeys, varKey) < 0) return false;
        _afcsAnnouncer = announcer;

        // The first reading is the baseline, never news.
        if (!_afcsSpoken.ContainsKey(varKey)) { _afcsSpoken[varKey] = value; return true; }

        _afcsPending[varKey] = value;
        if (_afcsSettle == null)
        {
            _afcsSettle = new System.Windows.Forms.Timer { Interval = AfcsStatusSettleMs };
            _afcsSettle.Tick += (_, _) => UnderLoadSettle(_afcsAnnouncer, FlushAfcsStatus);
        }
        _afcsSettle.Stop();
        _afcsSettle.Start();
        return true;
    }

    private void FlushAfcsStatus()
    {
        _afcsSettle?.Stop();
        if (_afcsAnnouncer == null) return;
        var muted = Settings.SettingsManager.Current.DA40DisabledMonitorVariablesSet;
        var vars = GetVariables();
        var parts = new List<string>();
        foreach (string key in AfcsStatusKeys)
        {
            if (!_afcsPending.TryGetValue(key, out double v)) continue;
            bool changed = !_afcsSpoken.TryGetValue(key, out double was) || AfcsStatusIsNews(key, was, v);
            _afcsSpoken[key] = v;
            if (!changed || muted.Contains(key) || !vars.TryGetValue(key, out var def)) continue;
            string state = def.ValueDescriptions.TryGetValue(Math.Round(v), out var d) ? d : v.ToString("0", System.Globalization.CultureInfo.InvariantCulture);
            parts.Add(def.DisplayName + ": " + state);
        }
        _afcsPending.Clear();
        if (parts.Count > 0) _afcsAnnouncer.AnnounceImmediate(string.Join(". ", parts));
    }

    /// <summary>
    /// The GFC 700 mode rows the FMA already speaks (DA40A-22). The FMA is what a sighted pilot
    /// reads, and the CAS watcher says its active and armed modes in one breath, so these rows
    /// are silent, or every mode change is said twice. The autopilot master and the flight
    /// director keep one word: going off. For the master the FMA deliberately does not say it
    /// (CasMonitor), and it interrupts a sighted pilot with its own tone.
    /// </summary>
    internal static bool ApModeIsSpokenByFma(string key, double value) => key switch
    {
        "DA40_AP_HDG" or "DA40_AP_NAV" or "DA40_AP_APR" or "DA40_AP_BC" or
        "DA40_AP_ALT" or VnvKey or "DA40_AP_VS" or "DA40_AP_FLC" or "DA40_AP_TOGA_ACTIVE" => true,
        "DA40_AP_MASTER" or "DA40_AP_FD" => value >= 0.5,
        _ => false
    };

    /// <summary>
    /// A selected value: a typed entry, never a slider. MainForm's TrackBar is hardcoded
    /// 0-100 and maps its value as a percentage of that range, which is meaningless for an
    /// altitude or a vertical speed; a key ending _SET renders as a typed field instead.
    /// </summary>
    private static void AddApValue(Dictionary<string, SimVarDefinition> v, string key,
        string simvar, string display, string units, string format)
    {
        v[key] = new SimVarDefinition
        {
            Name = simvar,
            DisplayName = display,
            Type = SimVarType.SimVar,
            Units = units,
            UpdateFrequency = UpdateFrequency.Continuous,
            // ⚠️ Required, and it is not about announcing. Only a Continuous and IsAnnounced
            // variable is delivered and cached (DA40S-1), so with this false output mode + A
            // answers "Selected not available" and the settle announcer never sees a knob move.
            // The generic announcer is kept out by NoteRadioChange returning true, not by this
            // flag.
            IsAnnounced = true,
            // ⚠️ FAST-SAMPLED, or a knob turned on external hardware is answered one to two
            // seconds late: the 1 Hz batch takes up to a second to notice the knob has stopped,
            // and the settle comes on top. A per-var SIM_FRAME subscription (seeded at connect,
            // so a static value is still cached) delivers within a frame, and ApSettleMs is sized
            // for that.
            ExcludeFromBatch = true,
            HighFrequency = true,
            Format = format
        };
    }


    /// <summary>
    /// The GFC 700's own health, which is read-only and belongs in the scan rather than
    /// among the controls: there is nothing for a pilot to press here, only something to
    /// check before relying on the autopilot.
    ///
    /// The selected values and modes never go on this Ctrl+3 status display. Each is a control
    /// that reads its own position when you tab to it, and a scan does not repeat controls
    /// (ScansDoNotRepeatControls). The values announce themselves on settle when anything moves
    /// them, and output mode + A, H, S and V answer with the current value and the selected one
    /// together.
    /// </summary>
    private static readonly List<string> AutopilotDisplayRows = new()
    {
        "DA40_AP_SELFTEST",
        "DA40_AP_PFT",
        "DA40_AP_FAILED",
        // Whether the G1000 shows the FMA at all: the model hides it whenever the autopilot
        // computer is dead (Options.cs).
        "DA40_OPT_KILL_FMA"
    };

    private static readonly List<string> AutopilotControls = new()
    {
        "DA40_AP_MASTER",
        // The FD key is a GFC 700 key beside AP, so it is here and not on the Flight Director
        // panel, which has the command bars (DA40A-4: never on both).
        "DA40_AP_FD",
        "DA40_AP_HDG",
        "DA40_AP_NAV",
        "DA40_AP_APR",
        "DA40_AP_BC",
        "DA40_AP_ALT",
        VnvKey,
        "DA40_AP_VS",
        "DA40_AP_FLC",
        "DA40_AP_ALT_SET",
        "DA40_AP_VS_SET",
        "DA40_AP_IAS_SET",
        "DA40_AP_HDG_SET",
        "DA40_AP_CRS_SET",
    };

    // Empty, but registered: a display-only panel needs its controls entry or it renders nothing
    // (HS-5). The FD key is on the GFC 700 panel.
    private static readonly List<string> FlightDirectorControls = new();

    private static readonly List<string> FlightDirectorDisplay = new()
    {
        "DA40_AP_FD_PITCH",
        "DA40_AP_FD_BANK"
    };

    // The CDI source as last delivered. Null until both have arrived: assuming GPS before then
    // would drop a NAV 2 course change turned on hardware right after a connect.
    private bool? _cdiOnGps;
    private int? _cdiNavRadio;

    private bool NoteCdiSource(string varName, double value)
    {
        switch (varName)
        {
            // A source change re-syncs the course to the new receiver's, and that course is
            // the CDI's own move, not a knob: it keeps its name (ApModeSyncMs), since a bare
            // "283" after a CDI change says nothing placeable.
            case "DA40_CDI_GPS":
                if (_cdiOnGps != (value >= 0.5)) _apModeChangedAt = DateTime.UtcNow;
                _cdiOnGps = value >= 0.5; return true;
            case "DA40_CDI_NAV":
                if (_cdiNavRadio != (value >= 1.5 ? 2 : 1)) _apModeChangedAt = DateTime.UtcNow;
                _cdiNavRadio = value >= 1.5 ? 2 : 1; return true;
            default: return false;
        }
    }

    /// <summary>The course key(s) the CRS knob is moving right now: one once the CDI source is
    /// known, all three before it is.</summary>
    private string[] CdiCourseKeys() => CdiCourseKeysFor(_cdiOnGps, _cdiNavRadio);

    internal static string[] CdiCourseKeysFor(bool? onGps, int? navRadio)
        => onGps is null || (onGps == false && navRadio is null)
            ? CourseKeys
            : new[] { CourseKeyFor(onGps.Value, navRadio ?? 1) };

    internal static string CourseKeyFor(bool onGps, int navRadio)
        => onGps ? "DA40_AP_CRS_GPS" : navRadio == 2 ? "DA40_AP_CRS_NAV2" : "DA40_AP_CRS_SET";

    /// <summary>The three courses the CRS knob can be moving; only the CDI's speaks.</summary>
    internal static readonly string[] CourseKeys = { "DA40_AP_CRS_SET", "DA40_AP_CRS_NAV2", "DA40_AP_CRS_GPS" };

    /// <summary>
    /// The course write, choosing the receiver in the sim at the moment it lands - the same
    /// choice the CRS knob makes (GPS: GPS OBS; NAV 2: NAV OBS:2; otherwise NAV OBS:1).
    /// </summary>
    internal static string CourseWrite(int degrees) => FormattableString.Invariant(
        $"(A:GPS DRIVES NAV1, Bool) if{{ {degrees} (>K:GPS_OBS_SET) }} els{{ (A:AUTOPILOT NAV SELECTED, number) 2 == if{{ {degrees} (>K:VOR2_SET) }} els{{ {degrees} (>K:VOR1_SET) }} }}");

    /// <summary>The exact preselect, once the knob step that marks it selected has landed.</summary>
    private static async Task WriteSelectedAltitudeAfterStepAsync(SimConnectManager simConnect, int feet)
    {
        // Measured: 250 ms between the two leaves the exact value and the selection marked.
        // Awaited on the caller's (UI) context, never Task.Run, like every other SimConnect
        // write from this definition.
        await Task.Delay(300);
        simConnect.ExecuteCalculatorCodeUnique(
            FormattableString.Invariant($"{feet} (>A:AUTOPILOT ALTITUDE LOCK VAR, feet)"));
    }

    /// <summary>One GFC 700 key's press: an H event as it is, anything else as a K event.</summary>
    internal static string ApKeyWrite(string ev)
        => ev.StartsWith("H:", StringComparison.Ordinal) ? $"(>{ev})" : $"1 (>K:{ev})";

    private bool HandleAutopilotSet(string varKey, double value, SimConnectManager simConnect,
        ScreenReaderAnnouncer announcer)
    {
        bool on = value >= 0.5;
        // A press turns the key the other way from where its row stands, whatever the value: a
        // panel button always presses with 1. That picks AP's and FD's ON or OFF, and VS's and
        // FLC's target sync (DA40A-24).
        if (ApModeIsPress(varKey) || ApSwitchIsPress(varKey))
            on = !(simConnect.GetCachedVariableValue(varKey) is double row && ApRowIsOn(varKey, row));

        string? onOff = varKey switch
        {
            "DA40_AP_MASTER" => on ? "AUTOPILOT_ON" : "AUTOPILOT_OFF",
            // ⚠️ The mode keys are presses, whatever the value (DA40A-28): the plain event,
            // which the G1000 toggles against its own state, exactly like the real key. An _ON
            // event is refused while that state disagrees with what BA reads.
            "DA40_AP_HDG" => "AP_HDG_HOLD",
            "DA40_AP_NAV" => "AP_NAV1_HOLD",
            "DA40_AP_APR" => "AP_APR_HOLD",
            "DA40_AP_BC" => "AP_BC_HOLD",
            "DA40_AP_ALT" => "AP_ALT_HOLD",
            // No K event exists: the G1000 listens for this H event (GarminAPStateManager).
            VnvKey => "H:AS1000_VNAV_TOGGLE",
            // ⚠️ AP_VS_HOLD, never AP_VS_HOLD_ON / _OFF: the Working Title GFC 700's state
            // manager has no case for the _HOLD_ pair, which leaves the autopilot in pitch hold
            // (measured live on the XLS, 2026-10-05). The plain AP_VS_HOLD is in its intercept
            // list (garminsdk.js:11731, 11861), like every other event here.
            "DA40_AP_VS" => "AP_VS_HOLD",
            "DA40_AP_FLC" => "FLIGHT_LEVEL_CHANGE",
            // The vendor's own name for the go-around button (KEY_AUTO_THROTTLE_TO_GA), on an
            // aeroplane with no autothrottle: it turns the flight director on and commands wings
            // level, 10 degrees nose up (measured; the SimVar reports -10, signed the other way).
            // The way out is another mode or a disconnect. Nothing fixed is said for the press:
            // the FMA is what says the G1000 took it.
            "DA40_AP_TOGA" => "AUTO_THROTTLE_TO_GA",
            _ => null
        };

        if (onOff != null)
        {
            NoteOwnApModePress(varKey, on);
            // Unique, because a mode selected twice running is the same string twice and
            // MobiFlight coalesces byte-identical consecutive commands. SendHVar is not unique, so
            // an H event goes this way too.
            simConnect.ExecuteCalculatorCodeUnique(ApKeyWrite(onOff));
            WatchApPress(varKey, announcer);
            return true;
        }

        switch (varKey)
        {
            // The flight director is a toggle with no ON/OFF pair, so it is compared in
            // RPN rather than read in C# and written back - the same shape the electrical
            // switches use, and for the same reason.
            case "DA40_AP_FD":
                simConnect.ExecuteCalculatorCodeUnique(
                    FormattableString.Invariant($"(A:AUTOPILOT FLIGHT DIRECTOR ACTIVE:1, Bool) {(on ? 0 : 1)} == if{{ 1 (>K:TOGGLE_FLIGHT_DIRECTOR) }}"));
                // The GFC 700 keeps the director on while the autopilot flies and refuses the
                // press silently, on MSFS 2020 and 2024 (2026-10-27): the press check says
                // "no change".
                WatchApPress(varKey, announcer);
                return true;

            case "DA40_AP_ALT_SET":
            {
                // ⚠️ The G1000's own range, refused outside it, never clamped: a clamp would confirm
                // a value the pilot did not type. The preselect holds -1,000 to 30,000 ft
                // (measured 2026-10-12: 60000 and -2000 written directly settled at 30000 and
                // -1000).
                if (OutOfRange(announcer, value, -1000, 30000, "0", "the selected altitude range, in feet")) return true;
                int feet = (int)(Math.Round(value / 100.0) * 100.0);
                MarkApTargetSpoken("DA40_AP_ALT_SET", feet);
                // ⚠️ Never AP_ALT_VAR_SET_ENGLISH: here it is an increment and ignores its
                // parameter (with the preselect at 0, 5000 left it at 100, one knob step).
                // Writing the SimVar directly reads back exactly.
                //
                // Altitude is the only one like this. AP_VS_VAR_SET_ENGLISH, AP_SPD_VAR_SET,
                // HEADING_BUG_SET and VOR1_SET all land on the value asked for (measured), so
                // do not "harmonise" them onto the A: form.
                //
                // ⚠️ A direct write alone never counts as selecting an altitude (DA40A-2). The
                // G1000's altitude-select manager marks the preselect "initialized" only when one
                // of its own key events passes through it, and the GFC 700 refuses FLC until it
                // is (G1000Autopilot.verticalPressed: !isAltSelectInitialized; measured live on
                // the NG). So one knob step first - it marks the selection - then, after it has
                // landed, the exact altitude. Sent together, the step lands after the write
                // and leaves the preselect 100 ft from the old value (measured).
                simConnect.ExecuteCalculatorCodeUnique("0 (>K:AP_ALT_VAR_INC)");
                _ = WriteSelectedAltitudeAfterStepAsync(simConnect, feet);
                announcer.AnnounceImmediate($"Selected altitude {feet} feet");
                return true;
            }

            case "DA40_AP_VS_SET":
            {
                // The GFC 700's range, measured: +1,500 fpm up (3000 settled at 1500) and at
                // least -3,000 down. Refused outside it, never clamped.
                if (OutOfRange(announcer, value, -3000, 1500, "0", "the vertical speed range, in feet per minute")) return true;
                int fpm = (int)(Math.Round(value / 100.0) * 100.0);
                MarkApTargetSpoken("DA40_AP_VS_SET", fpm);
                simConnect.ExecuteCalculatorCodeUnique(FormattableString.Invariant($"{fpm} (>K:AP_VS_VAR_SET_ENGLISH)"));
                announcer.AnnounceImmediate(fpm == 0
                    ? "Selected vertical speed level"
                    : $"Selected vertical speed {Math.Abs(fpm)} feet per minute {(fpm > 0 ? "up" : "down")}");
                return true;
            }

            case "DA40_AP_IAS_SET":
            {
                // The GFC 700's own FLC reference range, measured: 300 settled at 165 and 20 at
                // 70. Refused outside it, never clamped.
                if (OutOfRange(announcer, value, 70, 165, "0", "the flight level change speed range, in knots")) return true;
                int kt = (int)Math.Round(value);
                MarkApTargetSpoken("DA40_AP_IAS_SET", kt);
                simConnect.ExecuteCalculatorCodeUnique(FormattableString.Invariant($"{kt} (>K:AP_SPD_VAR_SET)"));
                announcer.AnnounceImmediate($"Selected airspeed {kt} knots");
                return true;
            }

            case "DA40_AP_HDG_SET":
            {
                // Refused outside 0-360, never wrapped: a typed 400 would set 040 and confirm it
                // as if typed (same rule as the altitude, VS and speed above). 0 and 360 are north.
                if (OutOfRange(announcer, value, 0, 360, "0", "the heading range, in degrees")) return true;
                int deg = ((int)Math.Round(value) % 360 + 360) % 360;
                MarkApTargetSpoken("DA40_AP_HDG_SET", deg);
                simConnect.ExecuteCalculatorCodeUnique(FormattableString.Invariant($"{deg} (>K:HEADING_BUG_SET)"));
                announcer.AnnounceImmediate("Heading bug " + HeadingWords(deg));
                return true;
            }

            case "DA40_AP_CRS_SET":
            {
                // The CDI's course, chosen in the sim at the moment of the write so a stale
                // cache cannot send it to the wrong receiver; the cache only says which
                // settle key to mark as ours.
                if (OutOfRange(announcer, value, 0, 360, "0", "the course range, in degrees")) return true;
                int deg = ((int)Math.Round(value) % 360 + 360) % 360;
                // The spoken value is recorded only for the one receiver the CDI is known to be
                // on: before that, all three are marked ours, and the two not written keep the
                // baseline they really have.
                var courseKeys = CdiCourseKeys();
                if (courseKeys.Length == 1) MarkApTargetSpoken(courseKeys[0], deg);
                else MarkRadioSetByUs(courseKeys);
                simConnect.ExecuteCalculatorCodeUnique(CourseWrite(deg));
                announcer.AnnounceImmediate("Course " + HeadingWords(deg));
                return true;
            }
        }

        return false;
    }

}
