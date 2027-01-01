using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Aircraft.Citation680;

/// <summary>
/// The cockpit's movable items: the side windows with their handles, the sun visors, the crew seats and their
/// armrests, the cabinet drawers and the divider curtain. Each is the vendor model's own L:var (SOV_Animations.xml,
/// template "Cabin"); what 0 and 1 look like was read from the model's animations and node positions (2026-12-25,
/// docs/citation680.md, "Cockpit furniture"). The cabin's own movable parts stay out ([C680-15]).
/// </summary>
public partial class SkywardC680Definition
{
    private static Dictionary<string, SimVarDefinition> BuildFurnitureVariables()
    {
        var v = new Dictionary<string, SimVarDefinition>();
        foreach (var (side, name) in new[] { ("L", "Left"), ("R", "Right") })
        {
            string window = $"{name} Side Window";
            AddSwitch(v, $"C680_WINDOW_{side}_UPPER", $"Window_Frame_Handle_2_{side}", $"{window} Upper Handle", "Locked", "Unlocked");
            AddSwitch(v, $"C680_WINDOW_{side}_LOWER", $"Window_Frame_Handle_1_{side}", $"{window} Lower Handle", "Locked", "Unlocked");
            AddSwitch(v, $"C680_WINDOW_{side}", $"Window_Frame_{side}", window, "Closed", "Open");
            AddSwitch(v, $"C680_VISOR_{side}", $"Sunvisor_{side}", $"{name} Sun Visor", "Stowed", "Deployed");
            // 0 fully aft, 100 fully forward: the range the seat lever's own click code holds.
            AddKnob(v, $"C680_SEAT_{side}_POS", $"Cockpit_Seat_{side}_Base", $"{name} Seat, Aft to Forward");
            AddSwitch(v, $"C680_SEAT_{side}_ARM_L", $"Cockpit_Seat_{side}_Armrest_L_2", $"{name} Seat Left Armrest", "Stowed", "Deployed");
            AddSwitch(v, $"C680_SEAT_{side}_ARM_R", $"Cockpit_Seat_{side}_Armrest_R_2", $"{name} Seat Right Armrest", "Stowed", "Deployed");
            AddSwitch(v, $"C680_CABINET_{side}", $"Cockpit_Cabinet_{side}", $"{name} Cabinet Drawer", "Closed", "Open");
        }
        // At 0 the model shows the curtain bunched at the right end of its rail, at 1 drawn across the doorway.
        AddSwitch(v, "C680_CURTAIN", "Curtain", "Cockpit Divider Curtain", "Open", "Closed");
        return v;
    }

    /// <summary>
    /// "Left Side Window Upper Handle locked, Left Side Window stays Closed": what the pilot hears when a side window
    /// is picked and the model's own click code keeps it where it is (<see cref="C680Commands.WindowHandles"/>); null
    /// for any other control, a pick the window already has, and while the window's own row is unread.
    /// </summary>
    private string? WindowStaysLine(string varKey, double value, SimConnectManager sc)
    {
        if (!C680Commands.WindowHandles.TryGetValue(varKey, out var handles)) return null;
        if (ReadNow(sc, varKey) is not { } now || Math.Round(now) == Math.Round(value)) return null;
        var vars = GetVariables();
        return WindowRefusal(vars[varKey], now, ReadNow(sc, OnGroundKey), handles.Select(h => (vars[h], ReadNow(sc, h))).ToArray());
    }

    /// <summary>Why a side window does not move, with where it stays; null when it moves. An unread value refuses nothing. Pure.</summary>
    internal static string? WindowRefusal(SimVarDefinition window, double now, double? onGround,
        IReadOnlyList<(SimVarDefinition row, double? value)> handles)
    {
        string stays = $"{window.DisplayName} stays {window.ValueDescriptions[Math.Round(now)]}";
        if (onGround is < 0.5) return $"In the air, {stays}";
        var locked = handles.Where(h => h.value is < 0.5)
            .Select(h => $"{h.row.DisplayName} {h.row.ValueDescriptions[0].ToLowerInvariant()}").ToList();
        return locked.Count > 0 ? $"{string.Join(", ", locked)}, {stays}" : null;
    }
}
