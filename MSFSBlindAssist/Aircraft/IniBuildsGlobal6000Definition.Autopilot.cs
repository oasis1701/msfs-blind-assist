using System.Globalization;
using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.Hotkeys;
using MSFSBlindAssist.SimConnect;
using MSFSBlindAssist.Utils.Logging;

namespace MSFSBlindAssist.Aircraft;

/// <summary>One Flight Control Panel or thrust-lever control in the autopilot window: the key its
/// write goes by, its spoken name, and the variable key of its readable state (null: none).</summary>
internal sealed record FcpControl(string Key, string Name, string? StateVar);

/// <summary>
/// The Global's autopilot: the Flight Control Panel controls (the Ctrl+P window and the autopilot
/// hotkeys), the target dialogs, and the state the sim variables can show (measured in flight
/// 2026-12-11, docs/global-6000.md). The autothrottle, the yaw damper and the armed modes show in no
/// sim variable; they need the aircraft's data bus, which is project 2's package.
/// </summary>
public partial class IniBuildsGlobal6000Definition
{
    private const string FcpHeadingSync = "FCP_HDG_SYNC";
    private const string FcpBank = "FCP_BANK";
    private const string FcpVnav = "FCP_VNAV";

    /// <summary>The heading sync has no event of its own; the aircraft lists this InputEvent
    /// (the 2026-12-11 dump). Unmeasured: an owner check.</summary>
    internal const string HeadingSyncInputEvent = "AUTOPILOT_HEADING_SYNC";

    private const string NoMobiFlight = "Cannot reach the aircraft: the MobiFlight WASM module is needed for the Global.";

    /// <summary>The FCP in the manual's left-to-right order, then the thrust levers.</summary>
    internal static readonly IReadOnlyList<FcpControl> FcpOrder = new FcpControl[]
    {
        new("XMLVAR_SpeedIsManuallySet", "Speed Mode", "XMLVAR_SpeedIsManuallySet"),
        new("XMLVAR_AirSpeedIsInMach", "Speed Units", "XMLVAR_AirSpeedIsInMach"),
        new("FCP_FD", "Flight Director", "AP_FD_STATE"),
        new("FCP_HDG", "Heading", "AP_HDG_STATE"),
        new(FcpHeadingSync, "Heading Sync", null),
        new("FCP_NAV", "Navigation", "AP_NAV_STATE"),
        new("FCP_APPR", "Approach", "AP_APPR_STATE"),
        new("FCP_BC", "Back Course", "AP_BC_STATE"),
        new(FcpBank, "Half Bank", "AP_BANK_STATE"),
        new("FCP_AP", "Autopilot", "AP_MASTER_STATE"),
        new("FCP_YD", "Yaw Damper", null),
        new("FCP_CPL", "Coupled Side", "AP_CPL_STATE"),
        new("BUTTON_FCP_EDM_GUARD", "Emergency Descent Guard", "BUTTON_FCP_EDM_GUARD"),
        new("BUTTON_FCP_EDM", "Emergency Descent", null),
        new("XMLVAR_Autopilot_Altitude_Increment", "Altitude Step", "XMLVAR_Autopilot_Altitude_Increment"),
        new("INI_ALT_KNOB_MODE", "Altitude Units", "INI_ALT_KNOB_MODE"),
        new("FCP_FLC", "Flight Level Change", "AP_FLC_STATE"),
        new("FCP_ALT", "Altitude Hold", "AP_ALT_STATE"),
        new(FcpVnav, "VNAV", "AP_VNAV_STATE"),
        new("FCP_VS", "Vertical Speed", "AP_VS_STATE"),
        new("FCP_AT", "Autothrottle", null),
        new("AT_DISCO_ENG_1", "Autothrottle Disconnect", null),
        new("FCP_TOGA", "Go-Around", null),
    };

    /// <summary>The autopilot hotkeys press these FCP controls, through the same write path as the
    /// window: the stock <c>AUTO_THROTTLE_ARM</c> does nothing on the Global.</summary>
    internal static readonly IReadOnlyDictionary<HotkeyAction, string> HotkeyFcpKeys = new Dictionary<HotkeyAction, string>
    {
        [HotkeyAction.ToggleAutopilot1] = "FCP_AP",
        [HotkeyAction.ToggleApproachMode] = "FCP_APPR",
        [HotkeyAction.ToggleAutothrust] = "FCP_AT",
    };

    /// <summary>The autopilot state variables, announced from ProcessSimVarUpdate without the burst gate.</summary>
    internal static readonly IReadOnlyList<string> AutopilotStateKeys = new[]
    {
        "AP_MASTER_STATE", "AP_FD_STATE", "AP_HDG_STATE", "AP_NAV_STATE", "AP_APPR_STATE", "AP_BC_STATE",
        "AP_ALT_STATE", "AP_FLC_STATE", "AP_VS_STATE", "AP_GS_STATE", "AP_VNAV_STATE", "AP_BANK_STATE", "AP_CPL_STATE",
    };

    /// <summary>The mode lines of the autopilot window: the engaged modes each axis can show.</summary>
    internal static readonly IReadOnlyList<(string Name, string Key)> LateralModes = new[]
    {
        ("Heading", "AP_HDG_STATE"), ("Navigation", "AP_NAV_STATE"), ("Approach", "AP_APPR_STATE"), ("Back course", "AP_BC_STATE"),
    };

    internal static readonly IReadOnlyList<(string Name, string Key)> VerticalModes = new[]
    {
        ("Altitude hold", "AP_ALT_STATE"), ("Flight level change", "AP_FLC_STATE"), ("Vertical speed", "AP_VS_STATE"),
        ("Glideslope", "AP_GS_STATE"), ("VNAV", "AP_VNAV_STATE"),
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

    /// <summary>A target the window shows: read continuously, never spoken (the dialogs confirm a set).</summary>
    private static SimVarDefinition Target(string simvar, string display, string units) => new()
    {
        Name = simvar,
        DisplayName = display,
        Type = SimVarType.SimVar,
        Units = units,
        UpdateFrequency = UpdateFrequency.Continuous,
        ExcludeFromMonitorManager = true,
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
        // 0 is 30 degrees, 1 is 17 (the 1/2 BANK button, measured).
        variables["AP_BANK_STATE"] = new SimVarDefinition
        {
            Name = "AUTOPILOT MAX BANK ID",
            DisplayName = "Half Bank",
            Type = SimVarType.SimVar,
            Units = "number",
            UpdateFrequency = UpdateFrequency.Continuous,
            IsAnnounced = true,
            ValueDescriptions = offOn,
        };
        // The side the autopilot is coupled to (measured: the CPL button swaps it).
        variables["AP_CPL_STATE"] = new SimVarDefinition
        {
            Name = "BUTTON_FCP_cpl_SEQ1",
            DisplayName = "Coupled Side",
            Type = SimVarType.LVar,
            UpdateFrequency = UpdateFrequency.Continuous,
            IsAnnounced = true,
            ValueDescriptions = V("Captain", "First Officer"),
        };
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

        variables["AP_HDG_TARGET"] = Target("AUTOPILOT HEADING LOCK DIR", "Heading Target", "degrees");
        variables["AP_SPD_TARGET"] = Target("AUTOPILOT AIRSPEED HOLD VAR", "Speed Target", "knots");
        variables["AP_ALT_TARGET"] = Target("AUTOPILOT ALTITUDE LOCK VAR", "Altitude Target", "feet");
        variables["AP_VS_TARGET"] = Target("AUTOPILOT VERTICAL HOLD VAR", "Vertical Speed Target", "feet/minute");
    }

    /// <summary>Whether <paramref name="key"/> names an FCP control the definition can write.</summary>
    internal bool HasFcpWrite(string key) =>
        key is FcpHeadingSync or FcpBank or FcpVnav
        || KEventWrites.ContainsKey(key)
        || HEventWrites.ContainsKey(key)
        || GetVariables().ContainsKey(key);

    /// <summary>Presses one FCP control. Silent when its state can be read (the state's own
    /// announcement or the window's caption says it); "<name> pressed" when it cannot (CORE-7).</summary>
    internal void PressFcp(FcpControl control, SimConnectManager simConnect, ScreenReaderAnnouncer announcer)
    {
        if (!simConnect.IsConnected) { announcer.AnnounceImmediate("Not connected to simulator."); return; }

        if (control.Key == FcpHeadingSync)
        {
            announcer.Announce(simConnect.TrySetInputEvent(HeadingSyncInputEvent, 1)
                ? $"{control.Name} pressed" : $"{control.Name} is not available");
            return;
        }

        // A panel control (a toggle, or an H: or L: push-button): the panel's own write path.
        if (!KEventWrites.ContainsKey(control.Key) && GetVariables().TryGetValue(control.Key, out var def))
        {
            double next = def.IsMomentary || HEventWrites.ContainsKey(control.Key)
                ? 1 : NextPosition(def, simConnect.GetCachedVariableValue(control.Key));
            HandleUIVariableSet(control.Key, next, def, simConnect, announcer);
            return;
        }

        if (!simConnect.CanExecuteCalculatorCode) { announcer.AnnounceImmediate(NoMobiFlight); return; }

        string? rpn = control.Key switch
        {
            FcpBank => simConnect.GetCachedVariableValue("AP_BANK_STATE") == 1
                ? "0 (>K:AP_MAX_BANK_DEC)" : "0 (>K:AP_MAX_BANK_INC)",
            FcpVnav => simConnect.GetCachedVariableValue("AP_VNAV_STATE") == 2
                ? "0 (>L:XMLVAR_VNAVButtonValue)" : "1 (>L:XMLVAR_VNAVButtonValue)",
            // A toggle event's parameter is 0, as the event with none.
            _ => KEventRpn(control.Key, 0) ?? HEventPressRpn(control.Key),
        };
        if (rpn == null)
        {
            Log.Debug("Global6000", $"No write for FCP control {control.Key}");
            return;
        }
        simConnect.ExecuteCalculatorCodeUnique(rpn);
        if (control.StateVar == null) announcer.Announce($"{control.Name} pressed");
    }

    /// <summary>The position after <paramref name="current"/> in the listed order, wrapping; the
    /// first when the current one is unknown.</summary>
    internal static double NextPosition(SimVarDefinition def, double? current)
    {
        var keys = def.ValueDescriptions.Keys.OrderBy(k => k).ToList();
        if (keys.Count == 0) return 1;
        int at = current is double c ? keys.IndexOf(c) : -1;
        return at < 0 ? keys[0] : keys[(at + 1) % keys.Count];
    }

    /// <summary>The engaged modes, joined: "None" when none is, "Not available" before any is read.</summary>
    internal static string ActiveModes(IEnumerable<(string Name, double? Value)> modes)
    {
        var list = modes.ToList();
        if (list.All(m => m.Value == null)) return "Not available";
        var on = list.Where(m => m.Value is double v && v != 0).Select(m => m.Name).ToList();
        return on.Count == 0 ? "None" : string.Join(", ", on);
    }

    /// <summary>A target as the window shows it, invariant-formatted ("12,500 feet").</summary>
    internal static string TargetText(double? value, string unit) =>
        value is double v ? string.Create(CultureInfo.InvariantCulture, $"{Math.Round(v):N0} {unit}") : "Not available";

    public override bool HandleHotkeyAction(HotkeyAction action, SimConnectManager simConnect,
        ScreenReaderAnnouncer announcer, Form parentForm, HotkeyManager hotkeyManager)
    {
        if (HotkeyFcpKeys.TryGetValue(action, out var fcpKey))
        {
            PressFcp(FcpOrder.First(c => c.Key == fcpKey), simConnect, announcer);
            return true;
        }

        switch (action)
        {
            case HotkeyAction.MonitorManager:
                hotkeyManager.ExitOutputHotkeyMode();
                (parentForm as MainForm)?.ShowGlobal6000MonitorManagerDialog();
                return true;

            case HotkeyAction.FCUSetAutopilot:
                hotkeyManager.ExitInputHotkeyMode();
                ShowTrackedWindow(
                    () => new Forms.Global6000.Global6000AutopilotWindow(this, simConnect, announcer,
                        (key, v) => (parentForm as MainForm)?.SuppressUiEcho(key, v)),
                    w => w.ShowForm());
                return true;

            case HotkeyAction.FCUSetHeading:
            case HotkeyAction.FCUSetSpeed:
            case HotkeyAction.FCUSetVS:
            case HotkeyAction.FCUSetAltitude:
                OpenTargetDialog(action, simConnect, announcer, parentForm);
                return true;
        }
        return base.HandleHotkeyAction(action, simConnect, announcer, parentForm, hotkeyManager);
    }

    /// <summary>The heading, speed, vertical speed or altitude dialog (the hotkeys and the window's Set buttons).</summary>
    internal void OpenTargetDialog(HotkeyAction action, SimConnectManager simConnect, ScreenReaderAnnouncer announcer, Form parentForm)
    {
        switch (action)
        {
            case HotkeyAction.FCUSetHeading:
                ShowFCUInputDialog("Set Heading", "Heading", "0-359 degrees", "HEADING_BUG_SET",
                    simConnect, announcer, parentForm,
                    input => Utils.NumberParsing.TryParseTyped(input, out double h) && h >= 0 && h <= 360
                        ? (true, "") : (false, "Heading must be 0-359"),
                    h => (uint)(Math.Round(h) % 360));
                break;
            case HotkeyAction.FCUSetSpeed:
                ShowFCUInputDialog("Set Speed", "Speed", "100-350 knots", "AP_SPD_VAR_SET",
                    simConnect, announcer, parentForm,
                    input => Utils.NumberParsing.TryParseTyped(input, out double s) && s >= 100 && s <= 350
                        ? (true, "") : (false, "Speed must be 100-350"),
                    s => (uint)Math.Round(s));
                break;
            case HotkeyAction.FCUSetVS:
                ShowVerticalSpeedDialog(simConnect, announcer, parentForm);
                break;
            case HotkeyAction.FCUSetAltitude:
                ShowAltitudeDialog(simConnect, announcer, parentForm);
                break;
        }
    }

    private static void ShowAltitudeDialog(SimConnectManager simConnect, ScreenReaderAnnouncer announcer, Form parentForm)
    {
        if (!simConnect.IsConnected) { announcer.AnnounceImmediate("Not connected to simulator."); return; }
        if (!simConnect.CanExecuteCalculatorCode) { announcer.AnnounceImmediate(NoMobiFlight); return; }
        var dialog = new Forms.ValueInputForm("Set Altitude", "Altitude", "0-51000 feet", announcer,
            input => Utils.NumberParsing.TryParseTyped(input, out double a) && a >= 0 && a <= 51000
                ? (true, "") : (false, "Altitude must be 0-51000"));
        if (dialog.ShowDialog(parentForm) != DialogResult.OK || !dialog.IsValidInput) return;
        if (!Utils.NumberParsing.TryParseTyped(dialog.InputValue, out double feet))
        {
            announcer.AnnounceImmediate("Invalid number format");
            return;
        }
        double rounded = Math.Round(feet / 100) * 100;
        simConnect.ExecuteCalculatorCodeUnique(AltitudeSetRpn(rounded));
        announcer.AnnounceImmediate(string.Create(CultureInfo.InvariantCulture, $"Altitude set to {rounded:0}"));
    }

    private static void ShowVerticalSpeedDialog(SimConnectManager simConnect, ScreenReaderAnnouncer announcer, Form parentForm)
    {
        if (!simConnect.IsConnected) { announcer.AnnounceImmediate("Not connected to simulator."); return; }
        var dialog = new Forms.ValueInputForm("Set Vertical Speed", "Vertical speed", "-6000 to 6000 feet per minute", announcer,
            input => Utils.NumberParsing.TryParseTyped(input, out double v) && v >= -6000 && v <= 6000
                ? (true, "") : (false, "Vertical speed must be -6000 to 6000"));
        if (dialog.ShowDialog(parentForm) != DialogResult.OK || !dialog.IsValidInput) return;
        if (!Utils.NumberParsing.TryParseTyped(dialog.InputValue, out double fpm))
        {
            announcer.AnnounceImmediate("Invalid number format");
            return;
        }
        int rounded = (int)Math.Round(fpm / 100) * 100;
        // The event's parameter is a DWORD: a negative V/S goes as its two's-complement bit pattern.
        simConnect.SendEvent("AP_VS_VAR_SET_ENGLISH", unchecked((uint)rounded));
        announcer.AnnounceImmediate(string.Create(CultureInfo.InvariantCulture, $"Vertical speed set to {rounded}"));
    }

    public override void RequestFCUHeading(SimConnectManager simConnect, ScreenReaderAnnouncer announcer) =>
        simConnect.RequestSingleValue(300, "AUTOPILOT HEADING LOCK DIR", "degrees", "FCU_HEADING");

    public override void RequestFCUSpeed(SimConnectManager simConnect, ScreenReaderAnnouncer announcer) =>
        simConnect.RequestSingleValue(301, "AUTOPILOT AIRSPEED HOLD VAR", "knots", "FCU_SPEED");

    public override void RequestFCUAltitude(SimConnectManager simConnect, ScreenReaderAnnouncer announcer) =>
        simConnect.RequestSingleValue(302, "AUTOPILOT ALTITUDE LOCK VAR", "feet", "FCU_ALTITUDE");
}
