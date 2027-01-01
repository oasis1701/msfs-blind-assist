using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Aircraft.DA40;

/// <summary>
/// Flight Controls → Control Surfaces. Both variants.
///
/// This panel exists for one checklist item: "Flight controls . . . CHECKED" in BEFORE TAKE
/// OFF CHECK on the aeroplane's own electronic checklist. It means moving the stick and the
/// pedals through their full travel and confirming the surfaces follow, freely, in the right
/// direction, which a sighted pilot does by looking out at the ailerons and feeling the stops.
///
/// So this is a readout panel and nothing else: three surfaces, live, on the scan. There are
/// no controls on it, deliberately — the aeroplane is flown with a stick and pedals, and it
/// has no buttons that drive the surfaces.
///
/// SURFACE POSITION, NOT INPUT POSITION. The COWS model publishes L:INPUT_ELEVATOR and
/// L:INPUT_AILERON, which are where the pilot's stick is. This panel reads the stock
/// ELEVATOR / AILERON / RUDDER POSITION SimVars instead, which are where the SURFACES
/// are, because that is the difference the check is FOR: a jammed or disconnected control
/// moves the stick and not the surface, and reading the input back would report the check
/// as passing in exactly the case it exists to catch.
///
/// The SimVars span -1 to +1 and are reported as a percentage with the direction named.
/// A bare "-100" leaves the pilot to remember which way the sign runs, and on the elevator
/// that is the one convention everybody gets backwards; the trim panel says the same.
/// </summary>
public partial class CowsDA40Definition
{
    private const string FlightControlsPanel = "Control Surfaces";

    private static Dictionary<string, SimVarDefinition> BuildFlightControlVariables()
    {
        var v = new Dictionary<string, SimVarDefinition>();

        AddSurface(v, "DA40_CTL_ELEVATOR", "ELEVATOR POSITION", "Elevator");
        AddSurface(v, "DA40_CTL_AILERON", "AILERON POSITION", "Ailerons");
        AddSurface(v, "DA40_CTL_RUDDER", "RUDDER POSITION", "Rudder");

        // The stick, so the surface can be checked against it (DA40F-7): a surface reading
        // alone cannot tell a jammed control from an off-centre axis.
        AddSurface(v, "DA40_CTL_YOKE_Y", "YOKE Y POSITION", "Elevator stick input");

        return v;
    }

    /// <summary>
    /// A control-surface readout. Continuous and announced so it reaches the shared batch
    /// cache — the batch takes a variable only when it is Continuous AND IsAnnounced —
    /// then silenced in ProcessSimVarUpdate, because a control check sweeps the stick and
    /// announcing every intermediate position would be a torrent over the one moment the
    /// pilot is concentrating.
    /// </summary>
    private static void AddSurface(Dictionary<string, SimVarDefinition> v, string key,
        string simvar, string display)
    {
        v[key] = new SimVarDefinition
        {
            Name = simvar,
            DisplayName = display,
            Type = SimVarType.SimVar,
            Units = "position",
            UpdateFrequency = UpdateFrequency.Continuous,
            IsAnnounced = true,
            RenderAsReadOnlyStatus = true,
            Format = "F0"
        };
    }

    private static readonly List<string> FlightControlDisplay = new()
    {
        "DA40_CTL_ELEVATOR",
        "DA40_CTL_AILERON",
        "DA40_CTL_RUDDER"
    };

    /// <summary>
    /// One surface as a percentage with its direction named. Rendered here rather than
    /// left to the generic formatter, which knows nothing about this unit and would put a
    /// bare signed fraction on the scan.
    /// </summary>
    private bool TryGetFlightControlDisplayOverride(string varKey, double value, out string displayText)
    {
        displayText = "";

        string low, high;
        switch (varKey)
        {
            case "DA40_CTL_ELEVATOR": low = "nose down"; high = "nose up"; break;
            case "DA40_CTL_AILERON": low = "left wing down"; high = "right wing down"; break;
            case "DA40_CTL_RUDDER": low = "left"; high = "right"; break;
            default: return false;
        }

        // ⚠️ Never subtract a neutral or bias (DA40F-7). The model's own chain puts a centred
        // stick at ELEVATOR_MATH_NEUTRAL, 4 of 30 degrees or 13.3 percent, but nothing shows
        // the stock `ELEVATOR POSITION` SimVar read here follows it: on an A380 it is
        // identical to `YOKE Y POSITION`, a pass-through of the axis. Subtracting would
        // announce "centred" over a deflected surface.
        //
        // The surface is reported as it reads, and the stick is named beside it whenever the
        // two disagree: a jammed or disconnected control moves the stick and not the surface,
        // and an off-centre axis moves both together.
        int pct = (int)Math.Round(Math.Abs(value) * 100.0);
        string basic = pct == 0
            ? "centred"
            : $"{pct} percent {(value > 0 ? high : low)}"
              + (pct >= 99 ? ", at the stop" : "");

        displayText = varKey == "DA40_CTL_ELEVATOR"
            ? basic + DescribeElevatorStickAgreement(value)
            : basic;
        return true;
    }

    /// <summary>
    /// The stick's last reading, captured as the batch delivers it. The display path has no
    /// SimConnectManager to ask, and this variable arrives on the same 1 Hz batch as the
    /// surface it is compared against.
    /// </summary>
    private double? _lastYokeY;

    /// <summary>Called from ProcessSimVarUpdate so the comparison always has a current stick.</summary>
    private void NoteFlightControlValue(string varKey, double value)
    {
        if (varKey == "DA40_CTL_YOKE_Y") _lastYokeY = value;
    }

    /// <summary>
    /// Where the elevator STICK is, named only when the elevator SURFACE disagrees with it.
    ///
    /// Silent when they agree, because a surface following its stick is the normal case. The
    /// surface deflected with a centred stick is a rigging offset or a jam; both moving together
    /// off centre is the axis, not the aeroplane.
    /// </summary>
    private string DescribeElevatorStickAgreement(double surface)
    {
        if (_lastYokeY is null) return "";
        double stick = _lastYokeY.Value;

        // Below this the two are the same reading; measured on an A380 they agree to every
        // digit, so anything above a rounding wobble is a real difference.
        const double AgreeWithin = 0.02;
        if (Math.Abs(surface - stick) <= AgreeWithin) return "";

        int stickPct = (int)Math.Round(Math.Abs(stick) * 100.0);
        return stickPct == 0
            ? ", stick centred"
            : $", stick {stickPct} percent {(stick > 0 ? "nose up" : "nose down")}";
    }
}
