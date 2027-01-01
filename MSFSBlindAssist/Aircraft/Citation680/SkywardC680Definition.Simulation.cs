using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Aircraft.Citation680;

/// <summary>
/// The Crew Seat setting (which touchscreens the windows open on and which altimeter the readouts use), in the
/// Cabin and Options section. That section's Aircraft Options panel holds three of the vendor EFB's options, which no cockpit
/// switch has (lock throttle on autothrottle, separate tiller axis, second oxygen bottle; their variables are built
/// with the pedestal's and the oxygen's); the rest are set in the EFB window's Settings page.
/// </summary>
public partial class SkywardC680Definition
{
    private static Dictionary<string, SimVarDefinition> BuildSimulationVariables()
    {
        var v = new Dictionary<string, SimVarDefinition>();
        // An MSFSBA setting, not a sim variable: never read (nothing in the aircraft writes L:C680_SEAT,
        // whose 0 snapped the combo back to Pilot). The combo takes its value from the setting
        // (TryGetLocalControlValue) and a pick saves it (HandleSimulationSet).
        AddSelector(v, "C680_SEAT", "C680_SEAT", "Crew Seat", C680Seat.Positions);
        v["C680_SEAT"].UpdateFrequency = UpdateFrequency.Never;
        v["C680_SEAT"].IsAnnounced = false;

        return v;
    }

    /// <summary>A Crew Seat pick: saved, no sim write and no speech (the screen reader read the pick, CORE-7).</summary>
    private bool HandleSimulationSet(string varKey, double value, SimConnectManager sc)
    {
        if (varKey == "C680_SEAT")
        {
            Settings.SettingsManager.Current.C680CrewSeat = C680Seat.ToSetting(C680Seat.FromComboValue(value));
            Settings.SettingsManager.Save();
            return true;
        }
        return false;
    }

    public override bool TryGetLocalControlValue(string varKey, out double value)
    {
        if (varKey == "C680_SEAT")
        {
            value = C680Seat.ComboValue(CurrentSeat);
            return true;
        }
        return base.TryGetLocalControlValue(varKey, out value);
    }

    private bool TrySimulationDisplay(string varKey, out string displayText)
    {
        if (varKey == "C680_SEAT")
        {
            displayText = CurrentSeat.ToString();
            return true;
        }
        displayText = string.Empty;
        return false;
    }
}
