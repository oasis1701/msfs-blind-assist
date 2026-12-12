using System.Globalization;
using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.Hotkeys;
using MSFSBlindAssist.SimConnect;
using MSFSBlindAssist.Utils.Logging;

namespace MSFSBlindAssist.Aircraft;

/// <summary>
/// iniBuilds Global 6000 (MSFS 2024, package <c>fs24-inibuilds-aircraft-glex</c>, sim title
/// "iniBuilds Global Jet"). Every cockpit switch is an L:var listed in iniBuilds' own
/// "Interior Mappable LVars" sheet (v1.0); the sheet says to set the L:var AND fire the H: event
/// of the same name, so the switch animation and the system both follow. Measured 2026-12-11:
/// several systems (packs, trim air, crossfeed, pump 3A, ignition, wing lights, autobrake) follow
/// only the pair, so every switch write is the pair, unique per call (<see cref="SwitchRpn"/>).
/// The FCP takes the stock autopilot K: events (<see cref="KEventWrites"/>), the yoke and
/// thrust-lever buttons their own H: events (<see cref="HEventWrites"/>). The altitude writes the
/// stock simvar directly: the stock set event moves the preselector by one step.
/// Measurements and the control inventory: docs/global-6000.md. The panel tree: the .Panels.cs partial.
/// </summary>
public partial class IniBuildsGlobal6000Definition : BaseAircraftDefinition
{
    public const string Code = "INI_GLOBAL6000";

    public override string AircraftName => "iniBuilds Global 6000";
    public override string AircraftCode => Code;

    /// <summary>How long a momentary push-button is held before its release write.</summary>
    internal const int PressHoldMs = 250;

    /// <summary>How long a "Held" test button (CVR, oxygen) is held before its release write.</summary>
    internal const int TestHoldMs = 2000;

    /// <summary>How long a spring-loaded selector position (the manual pressurisation and pack
    /// temperature toggles) is held before the selector returns to its rest position.</summary>
    internal const int SpringHoldMs = 1000;

    /// <summary>Selectors whose positions are spring-loaded: the position written, the rest position
    /// it returns to, and how long it is held. Never <c>KNOB_APU</c>: the aircraft springs START back
    /// to RUN by itself, and a RUN written during the start cuts it short (APU state 1, RPM 0;
    /// measured 2026-12-11, docs/global-6000.md).</summary>
    internal static readonly IReadOnlyDictionary<string, (double Momentary, double RestValue)[]> SpringPositions =
        new Dictionary<string, (double, double)[]>
        {
            ["TOGGLE_L_TEMP"] = new[] { (0.0, 1.0), (2.0, 1.0) },
            ["TOGGLE_R_TEMP"] = new[] { (0.0, 1.0), (2.0, 1.0) },
            ["TOGGLE_PRESS_MAN_ALT"] = new[] { (0.0, 1.0), (2.0, 1.0) },
            ["TOGGLE_LDG_ELEV_UP"] = new[] { (0.0, 1.0), (2.0, 1.0) },
        };

    /// <summary>The "Held" test buttons, which get <see cref="TestHoldMs"/>.</summary>
    internal static readonly HashSet<string> TestButtons = new()
    {
        "BUTTON_CVR_TEST", "BUTTON_CVR_ERASE",
        "BUTTON_OXY_TEST_1", "BUTTON_OXY_MASK_TEST_1", "BUTTON_OXY_TEST_2", "BUTTON_OXY_MASK_TEST_2",
    };

    public override Dictionary<string, List<string>> GetPanelDisplayVariables() => new();

    public override Dictionary<string, string> GetButtonStateMapping() => new();

    public override FCUControlType GetAltitudeControlType() => FCUControlType.SetValue;
    public override FCUControlType GetHeadingControlType() => FCUControlType.SetValue;
    public override FCUControlType GetSpeedControlType() => FCUControlType.SetValue;
    public override FCUControlType GetVerticalSpeedControlType() => FCUControlType.SetValue;

    /// <summary>Stock autopilot events; the Global's FCP keys are not in iniBuilds' sheet.</summary>
    protected override Dictionary<HotkeyAction, string> GetHotkeyVariableMap() => new()
    {
        [HotkeyAction.ToggleAutopilot1] = "AP_MASTER",
        [HotkeyAction.ToggleApproachMode] = "AP_APR_HOLD",
        [HotkeyAction.ToggleAutothrust] = "AUTO_THROTTLE_ARM",
    };

    /// <summary>The RPN for one switch write: the L:var, then the H: event of the same name
    /// (iniBuilds' rule). The value is invariant-formatted (VAR-5). Run it through
    /// <c>ExecuteCalculatorCodeUnique</c>: the string is byte-identical for a repeated position.</summary>
    public static string SwitchRpn(string lvar, double value) =>
        string.Create(CultureInfo.InvariantCulture, $"{value:0.###} (>L:{lvar}) (>H:{lvar})");

    /// <summary>The RPN that sets the selected altitude: the stock AP_ALT_VAR_SET_ENGLISH event
    /// moves the Global's preselector one step instead, so write the simvar the stock autopilot reads.</summary>
    public static string AltitudeSetRpn(double feet) =>
        string.Create(CultureInfo.InvariantCulture, $"{Math.Round(feet):0} (>A:AUTOPILOT ALTITUDE LOCK VAR, feet)");

    /// <summary>Controls that take a stock K: event instead of the pair, keyed by their variable key.
    /// Measured in flight 2026-12-11 (docs/global-6000.md): these drive the Global's FCP. TOGA is the
    /// stock go-around event, since the thrust lever's H: event registers but flies no go-around.
    /// The stock <c>AUTO_THROTTLE_ARM</c> does nothing on the Global and is never mapped. The
    /// navigation, strobe and logo lights have no sheet L:var; their stock set events drive them
    /// (measured 2026-12-12).</summary>
    internal static readonly IReadOnlyDictionary<string, string> KEventWrites = new Dictionary<string, string>
    {
        ["FCP_AP"] = "AP_MASTER",
        ["FCP_FD"] = "TOGGLE_FLIGHT_DIRECTOR",
        ["FCP_HDG"] = "AP_PANEL_HEADING_HOLD",
        ["FCP_NAV"] = "AP_NAV1_HOLD",
        ["FCP_APPR"] = "AP_APR_HOLD",
        ["FCP_BC"] = "AP_BC_HOLD",
        ["FCP_FLC"] = "FLIGHT_LEVEL_CHANGE",
        ["FCP_ALT"] = "AP_ALT_HOLD",
        ["FCP_VS"] = "AP_PANEL_VS_HOLD",
        ["FCP_YD"] = "YAW_DAMPER_TOGGLE",
        ["FCP_TOGA"] = "AUTO_THROTTLE_TO_GA",
        ["LIGHT_NAV"] = "NAV_LIGHTS_SET",
        ["LIGHT_STROBE"] = "STROBES_SET",
        ["LIGHT_LOGO"] = "LOGO_LIGHTS_SET",
    };

    /// <summary>The RPN for a <see cref="KEventWrites"/> control, invariant-formatted (VAR-5), or null
    /// when the key takes the pair. Send it with <c>ExecuteCalculatorCodeUnique</c> (VAR-4): a
    /// toggle pressed twice is byte-identical.</summary>
    internal static string? KEventRpn(string key, double value) =>
        KEventWrites.TryGetValue(key, out var evt)
            ? string.Create(CultureInfo.InvariantCulture, $"{value:0.###} (>K:{evt})")
            : null;

    /// <summary>Push-buttons pressed by their own H: event alone, keyed by their variable key. The
    /// yoke autopilot disconnect (<c>INI_PUSH_MSTR_DISC_1</c> silenced the disconnect warning,
    /// 2026-12-11) and the EDM button (registered in flight) were measured this way; the others are
    /// their mirror images in the DU script's button map.</summary>
    internal static readonly IReadOnlyDictionary<string, string> HEventWrites = new Dictionary<string, string>
    {
        ["MASTER_DISCO_003"] = "INI_PUSH_MSTR_DISC_1",
        ["MASTER_DISCO_2"] = "INI_PUSH_MSTR_DISC_2",
        ["AT_DISCO_ENG_1"] = "INI_PUSH_AT_DISC_1",
        ["AT_DISCO_ENG_2"] = "INI_PUSH_AT_DISC_2",
        ["BUTTON_FCP_EDM"] = "BUTTON_FCP_EDM",
    };

    /// <summary>The RPN that presses a <see cref="HEventWrites"/> button, or null.</summary>
    internal static string? HEventPressRpn(string key) =>
        HEventWrites.TryGetValue(key, out var evt) ? $"1 (>H:{evt})" : null;

    /// <summary>Cancelled when the pilot switches to another aircraft, so a pending release write
    /// never reaches the aircraft that follows.</summary>
    private CancellationTokenSource _switchAway = new();

    public override void OnSwitchedAway()
    {
        _switchAway.Cancel();
        _switchAway.Dispose();
        _switchAway = new CancellationTokenSource();
        ResetAnnouncements();
        base.OnSwitchedAway();
    }

    /// <summary>How long a momentary write to <paramref name="lvar"/> holds before it returns to its
    /// rest value, or null when the write is not momentary.</summary>
    internal static (int HoldMs, double RestValue)? MomentaryHold(string lvar, double value, SimVarDefinition? def)
    {
        if (def?.IsMomentary == true)
            return (TestButtons.Contains(lvar) ? TestHoldMs : PressHoldMs, 0);
        if (SpringPositions.TryGetValue(lvar, out var positions))
            foreach (var (momentary, rest) in positions)
                if (momentary == value) return (SpringHoldMs, rest);
        return null;
    }

    public override bool HandleUIVariableSet(string varKey, double value, SimVarDefinition varDef,
        SimConnectManager simConnect, ScreenReaderAnnouncer announcer)
    {
        if (!GetVariables().TryGetValue(varKey, out var def))
            return base.HandleUIVariableSet(varKey, value, varDef, simConnect, announcer);

        // An InputEvent, when the definition names one the loaded aircraft has.
        if (def.InputEventName is { } inputEvent && simConnect.TrySetInputEvent(inputEvent, value))
            return true;

        string? kEvent = KEventRpn(varKey, value);
        string? hPress = HEventPressRpn(varKey);
        if (kEvent == null && hPress == null && def.Type != SimVarType.LVar)
            return base.HandleUIVariableSet(varKey, value, varDef, simConnect, announcer);

        if (!simConnect.CanExecuteCalculatorCode)
        {
            announcer.AnnounceImmediate("Cannot reach the aircraft: the MobiFlight WASM module is needed for the Global.");
            return true;
        }

        if (kEvent != null)
        {
            simConnect.ExecuteCalculatorCodeUnique(kEvent);
            return true;
        }

        if (hPress != null)
        {
            simConnect.ExecuteCalculatorCodeUnique(hPress);
            // CORE-7: no state to read back.
            announcer.Announce($"{def.DisplayName} pressed");
            return true;
        }

        if (def.IsMomentary) value = 1;
        NoteOwnWrite(varKey);
        simConnect.ExecuteCalculatorCodeUnique(SwitchRpn(def.Name, value));

        if (MomentaryHold(def.Name, value, def) is { } hold)
        {
            ReleaseAfter(varKey, def, hold.HoldMs, hold.RestValue, simConnect, _switchAway.Token);
            // CORE-7: a push-button has no state to read back, so say it was pressed.
            if (def.IsMomentary) announcer.Announce($"{def.DisplayName} pressed");
        }
        return true;
    }

    /// <summary>Returns a momentary write to its rest position after the hold. Awaited on the UI
    /// thread (no ConfigureAwait(false)), so the release write and the re-read stay there.</summary>
    private async void ReleaseAfter(string varKey, SimVarDefinition def, int holdMs, double rest, SimConnectManager simConnect,
        CancellationToken switchedAway)
    {
        try
        {
            await Task.Delay(holdMs, switchedAway);
            if (switchedAway.IsCancellationRequested) return;
            // MainForm's echo was used up by the press's own delivery: the release's is ours to hold back.
            NoteOwnWrite(varKey);
            simConnect.ExecuteCalculatorCodeUnique(SwitchRpn(def.Name, rest));
            if (!def.IsMomentary)
                simConnect.RequestVariable(def.Name, forceUpdate: true);
        }
        catch (OperationCanceledException)
        {
            // Switched to another aircraft during the hold: the release must not reach it.
        }
        catch (Exception ex)
        {
            Log.Debug("Global6000", $"Release of {def.Name} failed: {ex.Message}");
        }
    }

    public override bool HandleHotkeyAction(HotkeyAction action, SimConnectManager simConnect,
        ScreenReaderAnnouncer announcer, Form parentForm, HotkeyManager hotkeyManager)
    {
        switch (action)
        {
            case HotkeyAction.MonitorManager:
                hotkeyManager.ExitOutputHotkeyMode();
                (parentForm as MainForm)?.ShowGlobal6000MonitorManagerDialog();
                return true;

            case HotkeyAction.FCUSetHeading:
                ShowFCUInputDialog("Set Heading", "Heading", "0-359 degrees", "HEADING_BUG_SET",
                    simConnect, announcer, parentForm,
                    input => Utils.NumberParsing.TryParseTyped(input, out double h) && h >= 0 && h <= 360
                        ? (true, "") : (false, "Heading must be 0-359"),
                    h => (uint)(Math.Round(h) % 360));
                return true;
            case HotkeyAction.FCUSetSpeed:
                ShowFCUInputDialog("Set Speed", "Speed", "100-350 knots", "AP_SPD_VAR_SET",
                    simConnect, announcer, parentForm,
                    input => Utils.NumberParsing.TryParseTyped(input, out double s) && s >= 100 && s <= 350
                        ? (true, "") : (false, "Speed must be 100-350"),
                    s => (uint)Math.Round(s));
                return true;
            case HotkeyAction.FCUSetVS:
                ShowVerticalSpeedDialog(simConnect, announcer, parentForm);
                return true;
            case HotkeyAction.FCUSetAltitude:
                ShowAltitudeDialog(simConnect, announcer, parentForm);
                return true;
        }
        return base.HandleHotkeyAction(action, simConnect, announcer, parentForm, hotkeyManager);
    }

    private static void ShowAltitudeDialog(SimConnectManager simConnect, ScreenReaderAnnouncer announcer, Form parentForm)
    {
        if (!simConnect.IsConnected) { announcer.AnnounceImmediate("Not connected to simulator."); return; }
        if (!simConnect.CanExecuteCalculatorCode)
        {
            announcer.AnnounceImmediate("Cannot reach the aircraft: the MobiFlight WASM module is needed for the Global.");
            return;
        }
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
