using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Aircraft;

/// <summary>
/// The Global's autopilot: the state the sim variables can show (measured in flight 2026-12-11,
/// docs/global-6000.md). The autothrottle, the yaw damper and the armed modes show in no sim
/// variable; they need the aircraft's data bus, which is project 2's package.
/// </summary>
public partial class IniBuildsGlobal6000Definition
{
    /// <summary>The autopilot state variables, announced from ProcessSimVarUpdate without the burst gate.</summary>
    internal static readonly IReadOnlyList<string> AutopilotStateKeys = new[]
    {
        "AP_MASTER_STATE", "AP_FD_STATE", "AP_HDG_STATE", "AP_NAV_STATE", "AP_APPR_STATE", "AP_BC_STATE",
        "AP_ALT_STATE", "AP_FLC_STATE", "AP_VS_STATE", "AP_GS_STATE", "AP_VNAV_STATE",
    };

    private static SimVarDefinition ApState(string simvar, string display, Dictionary<double, string> values) => new()
    {
        Name = simvar,
        DisplayName = display,
        Type = SimVarType.SimVar,
        Units = "bool",
        UpdateFrequency = UpdateFrequency.Continuous,
        IsAnnounced = true,
        ValueDescriptions = values,
    };

    private static void AddAutopilotStateVariables(Dictionary<string, SimVarDefinition> variables)
    {
        var offOn = V("Off", "On");
        variables["AP_MASTER_STATE"] = ApState("AUTOPILOT MASTER", "Autopilot", V("Disengaged", "Engaged"));
        variables["AP_FD_STATE"] = ApState("AUTOPILOT FLIGHT DIRECTOR ACTIVE:1", "Flight Director", offOn);
        variables["AP_HDG_STATE"] = ApState("AUTOPILOT HEADING LOCK", "Heading Mode", offOn);
        variables["AP_NAV_STATE"] = ApState("AUTOPILOT NAV1 LOCK", "Navigation Mode", offOn);
        variables["AP_APPR_STATE"] = ApState("AUTOPILOT APPROACH HOLD", "Approach Mode", offOn);
        variables["AP_BC_STATE"] = ApState("AUTOPILOT BACKCOURSE HOLD", "Back Course Mode", offOn);
        variables["AP_ALT_STATE"] = ApState("AUTOPILOT ALTITUDE LOCK", "Altitude Hold", offOn);
        variables["AP_FLC_STATE"] = ApState("AUTOPILOT FLIGHT LEVEL CHANGE", "Flight Level Change", offOn);
        variables["AP_VS_STATE"] = ApState("AUTOPILOT VERTICAL HOLD", "Vertical Speed Mode", offOn);
        // Reads 1 both armed and captured (measured), so it is named for what it can tell.
        variables["AP_GS_STATE"] = ApState("AUTOPILOT GLIDESLOPE HOLD", "Glideslope Armed or Captured", offOn);
        // 2 is active (measured); other values were never seen, so they stay silent.
        variables["AP_VNAV_STATE"] = new SimVarDefinition
        {
            Name = "WTAP_VNav_State",
            DisplayName = "VNAV",
            Type = SimVarType.LVar,
            UpdateFrequency = UpdateFrequency.Continuous,
            IsAnnounced = true,
            OnlyAnnounceValueDescriptionMatches = true,
            ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [2] = "On" },
        };
    }
}
