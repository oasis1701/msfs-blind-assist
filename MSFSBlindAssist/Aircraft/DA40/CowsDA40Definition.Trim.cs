using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.SimConnect;
using MSFSBlindAssist.Utils.Logging;

namespace MSFSBlindAssist.Aircraft.DA40;

/// <summary>
/// Center Console → Elevator Trim (the wheel) and Flight Controls → Stick (the electric trim
/// switch and AP DISC). Both variants — the XLS model uses the same INPUT_TRIM_AXIS,
/// INPUT_TRIM_SPAD, INPUT_AP_DISC and circuit 37.
///
/// PITCH ONLY. The DA40 has no cockpit rudder or aileron trim: AFM 7.3.4 describes a
/// rudder trim TAB adjusted on the ground with a screwdriver, and the pre-flight
/// walkaround item is "Trim - tab ... visual inspection". Offering a rudder trim control
/// would be inventing one, and the panel says so rather than leaving a pilot hunting for
/// it.
///
/// TWO WAYS TO MOVE IT, and they are different things. The AFM calls the black wheel in
/// the centre console the trim CONTROL — it is mechanical, works with everything off, and
/// turning it forward is nose down. The electric trim on the stick is a separate path
/// that runs through circuit 37 and the autopilot. Both drive the same
/// L:INPUT_TRIM_AXIS, which spans -100 (fully nose down) to +100 (fully nose up) and maps
/// 1:1 onto ELEVATOR TRIM PCT — measured live, writing 25 gave exactly 25 % and 1.75
/// degrees, against the airframe's 7-degree limit.
///
/// So the wheel is a typed setting and the stick switch two held buttons, at the aeroplane's
/// own rate: INPUT_TRIM_SPEED is 1.0, which the model turns
/// into 10 units per second, so a full sweep takes about 20 seconds and a one-second
/// press is 10 % of the range.
///
/// ⚠️ THE STICK SWITCH IS ONE ROCKER INPUT THE MODEL NEVER RESETS: L:INPUT_TRIM_SPAD, +1
/// nose up, -1 nose down, and in the vendor's own binding notes "you must set 0 on release".
/// So the switch is held the way every momentary control on this airframe is (a repeating
/// write for the press's duration), at the direction's own value, and the release writes the
/// 0. <see cref="ReleaseAllHeldLVars"/> on the way out is load-bearing: without it a hold
/// interrupted by an aircraft switch would leave the trim running.
///
/// The model also stops all electric trim while the manual wheel is grabbed (L:TRIM_HELD, set
/// while the wheel is held with the mouse). This panel never sets it.
///
/// THE AFM PUBLISHES NO NUMBER FOR THE TAKE-OFF POSITION. It is a MARK on the wheel
/// ("A mark on the wheel shows the take-off (T/O) position"), and the checklist item is
/// "Electric elevator trim ... CHECKED, T/O SET". There is no constant for it anywhere in
/// the model or the manual, so this panel does NOT invent one — it gives the centre of
/// travel, which is a real defined reference, and reports the position precisely enough
/// to set the mark by. Making up a plausible number and calling it the T/O setting would
/// be worse than admitting the aeroplane does not publish one.
///
/// RUNAWAY TRIM IS MODELLED. FAILURES_AFCS_TRIM_RUN drives the axis at 10 units per
/// second regardless of what the pilot commands, and the AFM's remedy is the AP DISC
/// button, which the model honours by blocking all trim input while it is held. Both are
/// on the scan: a trim that is moving on its own is otherwise completely silent.
/// </summary>
public partial class CowsDA40Definition
{
    private const string TrimPanel = "Elevator Trim";

    /// <summary>What is on the control stick: the electric trim switch and AP DISC. A stick, in the
    /// AFM's word, though the model's nodes are named yoke_*.</summary>
    private const string StickPanel = "Stick";

    /// <summary>
    /// One press step for the held buttons. The model moves the axis at
    /// INPUT_TRIM_SPEED * 10 units per second and INPUT_TRIM_SPEED reads 1.0, so this is
    /// about a tenth of full travel — small enough to place accurately, long enough to
    /// hear as one action rather than a stutter.
    /// </summary>
    internal const int TrimNudgeHoldMs = 1000;

    /// <summary>
    /// How long after MSFSBA moves the trim (a nudge, the centre button, a typed setting) the
    /// shared trim announcer stays silent: the control confirms where the trim arrived itself,
    /// and the shared one would say the same movement again in other words ("Trim up 0.7"
    /// after "Trim 9 percent nose up, 0.7 degrees"). Outlasts the held nudge and its read-back
    /// at the end of the hold.
    /// </summary>
    internal const int TrimOwnWriteGraceMs = 3000;
    private DateTime _trimOwnWriteUntil = DateTime.MinValue;

    /// <summary>Whether a trim movement is MSFSBA's or the autopilot's, so the shared trim
    /// announcer only re-bases. Pure for the suite.</summary>
    internal static bool TrimMoveIsOurs(bool apEngaged, DateTime now, DateTime ownTrimUntil)
        => apEngaged || now < ownTrimUntil;

    /// <summary>
    /// How long after the autopilot lets go its last trimming is still its own (DA40F-15). ⚠️ The
    /// trim rides the 1 Hz batch, so what the GFC 700 moved in its last second arrives after AP
    /// has dropped and would be spoken as the pilot's. Over one batch period.
    /// </summary>
    internal const int ApDisconnectTrimQuietMs = 2500;

    /// <summary>The quiet the disconnect edge starts (never shortening one already running).</summary>
    internal static DateTime TrimQuietAfterApChange(bool wasEngaged, bool engaged, DateTime now, DateTime current)
    {
        if (!wasEngaged || engaged) return current;
        DateTime quiet = now.AddMilliseconds(ApDisconnectTrimQuietMs);
        return quiet > current ? quiet : current;
    }

    /// <summary>The stick trim switch's input: +1 nose up, -1 nose down, 0
    /// released — and it is NOT reset by the model, so the release must write the 0.</summary>
    internal const string TrimSwitchInput = "INPUT_TRIM_SPAD";

    /// <summary>
    /// How long the AP disconnect is held. Long enough for the pilot to command trim
    /// against it and hear that nothing moves, which is the whole point of the check.
    /// </summary>
    private const int TrimInterruptHoldMs = 3000;

    /// <summary>The airframe's trim limit, from flight_model.cfg (elevator_trim_limit).</summary>
    private const double TrimLimitDegrees = 7.0;

    private static Dictionary<string, SimVarDefinition> BuildTrimVariables()
    {
        var v = new Dictionary<string, SimVarDefinition>();

        // ---------- Controls ----------

        // A TYPED entry, not a slider: the range is -100 to +100 and MainForm's TrackBar
        // is hardcoded 0-100, mapping the value as a percentage of its own range (DA40S-6).
        v["DA40_TRIM_SET"] = new SimVarDefinition
        {
            Name = "ELEVATOR TRIM PCT",
            DisplayName = "Elevator Trim Setting",
            Type = SimVarType.SimVar,
            Units = "percent",
            UpdateFrequency = UpdateFrequency.Continuous,
            IsAnnounced = true,
            Format = "F0"
        };

        v["DA40_TRIM_NOSE_UP"] = new SimVarDefinition
        {
            Name = "DA40_TRIM_NOSE_UP",
            DisplayName = "Trim Nose Up",
            Type = SimVarType.LVar,
            UpdateFrequency = UpdateFrequency.Never,
            RenderAsButton = true,
            SuppressRestingButtonState = true,
            IsAnnounced = false
        };

        v["DA40_TRIM_NOSE_DOWN"] = new SimVarDefinition
        {
            Name = "DA40_TRIM_NOSE_DOWN",
            DisplayName = "Trim Nose Down",
            Type = SimVarType.LVar,
            UpdateFrequency = UpdateFrequency.Never,
            RenderAsButton = true,
            SuppressRestingButtonState = true,
            IsAnnounced = false
        };

        // The AP DISC button on the stick. Here for its other job, the trim interrupt, which
        // the before-takeoff check exercises: "DISCONN press, check electric trim not
        // working".
        v["DA40_TRIM_AP_DISC"] = new SimVarDefinition
        {
            Name = "DA40_TRIM_AP_DISC",
            DisplayName = "AP DISC",
            Type = SimVarType.LVar,
            UpdateFrequency = UpdateFrequency.Never,
            RenderAsButton = true,
            SuppressRestingButtonState = true,
            IsAnnounced = false
        };

        v["DA40_TRIM_CENTRE"] = new SimVarDefinition
        {
            Name = "DA40_TRIM_CENTRE",
            DisplayName = "Centre Trim",
            Type = SimVarType.LVar,
            UpdateFrequency = UpdateFrequency.Never,
            RenderAsButton = true,
            SuppressRestingButtonState = true,
            IsAnnounced = false
        };

        // ---------- Status ----------

        // The position row is the BASE's own MON_ElevatorTrim, not a second definition
        // of the same SimVar. MSFSBA already reads ELEVATOR TRIM POSITION for every
        // aircraft and announces it as "Trim up 1.74", so a DA40 copy would be a second key on
        // one quantity that can disagree with the announcement.

        // Is anything driving it right now, and is it the pilot? A runaway trim moves
        // with nobody touching it, which is otherwise completely silent.
        // 1 runs it nose up, -1 nose down (IN.xml 697, 710).
        AddFlag(v, "DA40_TRIM_RUNAWAY", "FAILURES_AFCS_TRIM_RUN",
            "Trim Runaway", "No", "YES — running nose up");
        v["DA40_TRIM_RUNAWAY"].ValueDescriptions[-1] = "YES — running nose down";

        AddFlag(v, "DA40_TRIM_AP_UP", "AUTOPILOT_TRIM_UP", "Autopilot Trimming Up", "No", "Yes");
        AddFlag(v, "DA40_TRIM_AP_DOWN", "AUTOPILOT_TRIM_DN", "Autopilot Trimming Down", "No", "Yes");

        // The AP DISC button (above) blocks all trim input while held — the before-takeoff
        // "DISCONN press, check electric trim not working" test; this row is how the test
        // is read. A cockpit or keyboard press writes 1.5 and it drains from there, and the model
        // blocks the trim on anything but 0, so the row does too (TryGetTrimDisplayOverride).
        AddFlag(v, "DA40_TRIM_INHIBITED", "INPUT_AP_DISC",
            "Trim Interrupt Held", "No, trim free", "Yes, trim inhibited");

        // Electric trim's own circuit. With it out the wheel still works — the wheel is
        // mechanical — so this distinguishes "the stick switch is dead" from "the trim is
        // jammed", which are very different problems.
        v["DA40_TRIM_CIRCUIT"] = new SimVarDefinition
        {
            Name = "CIRCUIT ON:37",
            DisplayName = "Electric Trim Circuit",
            Type = SimVarType.SimVar,
            Units = "bool",
            // ⚠️ Never OnRequest and silent. Circuit 37 powers the electric trim, and the GFC
            // 700 cannot engage without the ability to trim, so when it goes (with the avionics
            // master off, for one) the autopilot stops engaging and the stick trim switch stops
            // working, together, for one invisible reason. It is a described state, not a
            // number, so it announces (DA40-10).
            UpdateFrequency = UpdateFrequency.Continuous,
            IsAnnounced = true,
            RenderAsReadOnlyStatus = true,
            ValueDescriptions = new Dictionary<double, string>
            {
                // ⚠️ What happened, never what it means (DA40-8): no "autopilot will not
                // engage", which would also be only one of the things the circuit costs.
                [0] = "Electric trim circuit off",
                [1] = "Electric trim circuit powered"
            }
        };

        return v;
    }

    private static readonly List<string> TrimControls = new()
    {
        "DA40_TRIM_SET",
        "DA40_TRIM_CENTRE"
    };

    private static readonly List<string> TrimDisplay = new()
    {
        "MON_ElevatorTrim",
        "DA40_TRIM_RUNAWAY",
        "DA40_TRIM_AP_UP",
        "DA40_TRIM_AP_DOWN"
    };

    private static readonly List<string> StickControls = new()
    {
        "DA40_TRIM_NOSE_UP",
        "DA40_TRIM_NOSE_DOWN",
        "DA40_TRIM_AP_DISC"
    };

    // The position and the runaway are on both panels: they are what the switch and AP DISC are
    // pressed for, and they are readings, not controls.
    private static readonly List<string> StickDisplay = new()
    {
        "MON_ElevatorTrim",
        "DA40_TRIM_RUNAWAY",
        "DA40_TRIM_INHIBITED",
        "DA40_TRIM_CIRCUIT"
    };

    /// <summary>
    /// The trim position row. Rendered here rather than left to the generic formatter
    /// because SimVarDefinition.Format DEFAULTS to "F0" - whole numbers - and trim is a
    /// quantity where the fraction is the whole point.
    /// </summary>
    private bool TryGetTrimDisplayOverride(string varKey, double value, out string displayText)
    {
        displayText = value > 0 ? "Yes, trim inhibited" : "No, trim free";
        if (varKey == "DA40_TRIM_INHIBITED") return true;

        displayText = "";
        if (varKey != "MON_ElevatorTrim") return false;

        displayText = Math.Abs(value) < 0.005
            ? "centred"
            : FormattableString.Invariant($"{Math.Abs(value):0.00} degrees {(value > 0 ? "nose up" : "nose down")}");
        return true;
    }

    private bool HandleTrimSet(string varKey, double value, SimConnectManager simConnect,
        ScreenReaderAnnouncer announcer)
    {
        if (varKey is "DA40_TRIM_SET" or "DA40_TRIM_NOSE_UP" or "DA40_TRIM_NOSE_DOWN" or "DA40_TRIM_CENTRE")
            _trimOwnWriteUntil = DateTime.UtcNow.AddMilliseconds(
                TrimOwnWriteGraceMs + (varKey is "DA40_TRIM_NOSE_UP" or "DA40_TRIM_NOSE_DOWN" ? TrimNudgeHoldMs : 0));

        switch (varKey)
        {
            case "DA40_TRIM_SET":
            {
                double pct = Math.Clamp(value, -100, 100);
                simConnect.SetLVar("INPUT_TRIM_AXIS", pct);

                // A typed numeric entry confirms. Say the DIRECTION as well as the number:
                // a bare "minus 30" leaves the pilot to remember which way the sign goes,
                // and the sign convention is the one thing about trim that is easy to get
                // backwards.
                announcer.AnnounceImmediate($"Trim {DescribeTrim(pct)}");
                return true;
            }

            case "DA40_TRIM_NOSE_UP":
            case "DA40_TRIM_NOSE_DOWN":
                // The two directions are ONE rocker on ONE variable, so a press in the
                // other direction replaces the hold rather than adding a second one — the
                // same var held twice at once is not something a pilot's thumb can do.
                HoldLVar(TrimSwitchInput, TrimNudgeHoldMs, simConnect,
                    () => AnnounceTrimAfterNudge(simConnect, announcer),
                    varKey == "DA40_TRIM_NOSE_UP" ? 1 : -1);
                return true;

            case "DA40_TRIM_AP_DISC":
                // Held, like every other momentary control on this airframe. Long enough
                // to command trim against it and hear that nothing moves.
                HoldLVar("INPUT_AP_DISC", TrimInterruptHoldMs, simConnect);
                announcer.AnnounceImmediate("Trim interrupt held");
                return true;

            case "DA40_TRIM_CENTRE":
                simConnect.SetLVar("INPUT_TRIM_AXIS", 0);
                announcer.AnnounceImmediate("Trim centred");
                return true;
        }

        return false;
    }

    /// <summary>
    /// Says where the trim ended up after a held nudge. The button itself is silent while
    /// it runs — a screen reader already announced the press — but where it ARRIVED is a
    /// number the pilot cannot otherwise get without opening the status display, and the
    /// whole point of the nudge is to place the trim.
    ///
    /// ⚠️ A fresh read, never the cache. The trim is on the 1 Hz batch, so at the end of a
    /// one-second hold the cache is up to a second behind: a nose-down press can read back
    /// "nose up". The read waits a moment for the release to land, then asks the sim; the
    /// cache answers only if that read times out.
    /// </summary>
    private static async void AnnounceTrimAfterNudge(SimConnectManager simConnect,
        ScreenReaderAnnouncer announcer)
    {
        try
        {
            await Task.Delay(TrimReadBackDelayMs);
            double? pct = await simConnect.ReadFreshAsync("DA40_TRIM_SET", 1500)
                ?? simConnect.GetCachedVariableValue("DA40_TRIM_SET");
            if (pct is null) return;

            announcer.AnnounceImmediate($"Trim {DescribeTrim(pct.Value)}");
        }
        catch (Exception ex)
        {
            Log.Debug("DA40", $"Trim read-back failed: {ex.Message}");
        }
    }

    /// <summary>After a nudge's release, how long before the trim is read back: the axis
    /// stops on the frame the release lands. Not a settle (DA40S-2): the read that follows is
    /// a fresh <c>ReadFreshAsync</c>, never a batch delivery, so one frame plus margin is the
    /// whole wait.</summary>
    private const int TrimReadBackDelayMs = 150;

    /// <summary>
    /// A trim setting in words and numbers. The sign alone is ambiguous to hear, so the
    /// direction is spelled out, and the tab angle is given because that is what the
    /// aeroplane is actually doing.
    /// </summary>
    private static string DescribeTrim(double pct)
    {
        double degrees = Math.Abs(pct) / 100.0 * TrimLimitDegrees;

        if (Math.Abs(pct) < 0.5) return "centred";

        string direction = pct > 0 ? "nose up" : "nose down";
        return FormattableString.Invariant($"{Math.Abs(pct):0} percent {direction}, {degrees:0.0} degrees");
    }
}
