using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.Hotkeys;
using MSFSBlindAssist.Services;
using MSFSBlindAssist.SimConnect;
using System.Windows.Forms;

namespace MSFSBlindAssist.Aircraft.Citation680;

/// <summary>
/// The Sovereign's hotkeys on the house layout. Input mode: Alt+M (or Shift+M) the MFD touchscreen
/// and Alt+P (or Ctrl+Shift+R) the PFD touchscreen, both on the Crew Seat; Alt+Shift+M (or
/// Ctrl+Shift+M) and Alt+Shift+P (or Alt+Shift+R) the other seat's; Shift+T the vendor EFB; Ctrl+P the autopilot window; Ctrl+A/H/S/V/B the
/// target dialogs. Output mode: Alt+P and Alt+S the PFD and
/// MFD touchscreens on their Display stop;
/// the readouts speak from the definition's cached rows (a row not yet delivered says so).
/// </summary>
public partial class SkywardC680Definition
{
    private bool HandleC680Hotkey(HotkeyAction action, SimConnectManager sc, ScreenReaderAnnouncer ann, Form parent, HotkeyManager hk)
    {
        switch (action)
        {
            // ---- windows
            case HotkeyAction.ShowFenixMCDU:
            case HotkeyAction.ShowC680MfdTouchscreen: hk.ExitInputHotkeyMode(); ShowGtc(isMfd: true, CurrentSeat, sc, ann); return true;
            case HotkeyAction.ShowRMP:
            case HotkeyAction.ShowC680PfdTouchscreen: hk.ExitInputHotkeyMode(); ShowGtc(isMfd: false, CurrentSeat, sc, ann); return true;
            case HotkeyAction.ShowC680OtherMfdTouchscreen: hk.ExitInputHotkeyMode(); ShowGtc(isMfd: true, C680Seat.Other(CurrentSeat), sc, ann); return true;
            case HotkeyAction.ShowC680OtherPfdTouchscreen: hk.ExitInputHotkeyMode(); ShowGtc(isMfd: false, C680Seat.Other(CurrentSeat), sc, ann); return true;
            case HotkeyAction.FCUSetAutopilot: hk.ExitInputHotkeyMode(); ShowAutopilotWindow(sc, ann, parent); return true;
            case HotkeyAction.ShowPMDGEFB: hk.ExitInputHotkeyMode(); ShowEfb(ann); return true;   // Shift+T: the vendor EFB
            // Output Alt+P: the Crew Seat's PFD touchscreen window on its Display stop (the PFD readout, then the rest of
            // that PFD screen), the key the Fenix, 737, 757 and DA40 open their PFD windows on.
            case HotkeyAction.ReadDisplayPFD: hk.ExitOutputHotkeyMode(); ShowGtc(isMfd: false, CurrentSeat, sc, ann, focusDisplay: true); return true;

            // ---- output: autopilot targets
            case HotkeyAction.ReadAltitude: RequestFCUAltitude(sc, ann); return true;
            case HotkeyAction.ReadHeading: RequestFCUHeading(sc, ann); return true;
            case HotkeyAction.ReadSpeed: RequestFCUSpeed(sc, ann); return true;
            case HotkeyAction.ReadFCUVerticalSpeedFPA: RequestFCUVerticalSpeed(sc, ann); return true;

            // ---- output: speeds
            // Shift+1 and Shift+4: the V-speeds the PFD draws, from the G3000's own settings on the MFD view. Never the
            // vendor's SW_SOV_TOLD_* L:vars: its calculator rewrites them on every recalculation, accepted or not (live
            // 2026-12-11: they read 101/108 against the accepted 104/111).
            case HotkeyAction.ReadSpeedGD:
                _ = SpeakSpeedsAsync(sc, ann, C680Speeds.ComposeTakeoff);
                return true;
            case HotkeyAction.ReadSpeedS: ann.AnnounceImmediate(C680Speeds.ComposeLimits()); return true;
            case HotkeyAction.ReadSpeedF: ann.AnnounceImmediate(C680Speeds.ComposeFlapLimits()); return true;
            case HotkeyAction.ReadSpeedVLS:
                _ = SpeakSpeedsAsync(sc, ann, C680Speeds.ComposeLanding);
                return true;
            // Shift+5: the PFD's own low-speed bands, read from the pilot PFD's view.
            case HotkeyAction.ReadSpeedVS:
                _ = SpeakSpeedBandsAsync(ann);
                return true;
            case HotkeyAction.ReadSpeedVFE: ann.AnnounceImmediate(C680Speeds.ComposeVfto()); return true;

            // ---- output: engines
            // P: the engine gauges and the levers; fuel flow is on F and Shift+F with the fuel. E is not used (user, 2026-12-09).
            case HotkeyAction.ReadEngineRpm:
                _ = SpeakEnginesAsync(sc, ann);
                return true;
            case HotkeyAction.ReadEngineTemps:
                ann.AnnounceImmediate($"ITT {N(ReadNow(sc, "C680_ITT_L"))} and {N(ReadNow(sc, "C680_ITT_R"))} degrees, oil pressure {N(ReadNow(sc, "C680_OIL_P_L"))} and {N(ReadNow(sc, "C680_OIL_P_R"))} psi, oil temperature {N(ReadNow(sc, "C680_OIL_T_L"))} and {N(ReadNow(sc, "C680_OIL_T_R"))} degrees");
                return true;

            // ---- output: aircraft
            case HotkeyAction.ReadAltimeter:
            {
                double? mb = ReadNow(sc, C680Seat.PfdIndex(CurrentSeat) == 1 ? "C680_BARO_1" : "C680_BARO_2");
                if (mb == null) ann.AnnounceImmediate("Altimeter not yet read");
                else if (Math.Abs(mb.Value - 1013.25) < 0.6) ann.AnnounceImmediate("Altimeter standard, 1013");
                else ann.AnnounceImmediate(FormattableString.Invariant($"Altimeter {mb.Value:0} hectopascals, {mb.Value / AltimeterPhrase.HpaPerInHg:0.00} inches"));
                return true;
            }
            case HotkeyAction.ReadFlaps:
                ann.AnnounceImmediate(FlapsReadout(ReadNow(sc, FlapsKey), ReadNow(sc, "C680_FLAP_DEG")));
                return true;
            case HotkeyAction.ReadGear:
            {
                double? handle = ReadNow(sc, "C680_GEAR");
                string GearPos(string key) { var v = ReadNow(sc, key); return v == null ? "unknown" : v.Value >= 99 ? "down" : v.Value <= 1 ? "up" : $"{v.Value:0} percent"; }
                ann.AnnounceImmediate($"Gear handle {(handle == null ? "not yet read" : handle > 0.5 ? "down" : "up")}; nose {GearPos("C680_GEAR_C")}, left {GearPos("C680_GEAR_L")}, right {GearPos("C680_GEAR_R")}");
                return true;
            }
            case HotkeyAction.ReadFuelQuantity:
                ann.AnnounceImmediate($"Fuel left {N(ReadNow(sc, "C680_FUEL_L_LB"))}, right {N(ReadNow(sc, "C680_FUEL_R_LB"))}, total {N(ReadNow(sc, "C680_FUEL_TOTAL_LB"))} pounds; fuel flow {N(Floor(ReadNow(sc, "C680_FF_L")))} and {N(Floor(ReadNow(sc, "C680_FF_R")))} pounds per hour");
                return true;
            case HotkeyAction.ReadFuelInfo:
                ann.AnnounceImmediate($"Fuel left {Kg(ReadNow(sc, "C680_FUEL_L_LB"))}, right {Kg(ReadNow(sc, "C680_FUEL_R_LB"))}, total {Kg(ReadNow(sc, "C680_FUEL_TOTAL_LB"))} kilograms; fuel flow {N(Floor(KgValue(ReadNow(sc, "C680_FF_L"))))} and {N(Floor(KgValue(ReadNow(sc, "C680_FF_R"))))} kilograms per hour");
                return true;
            // W pounds, Shift+W kilograms, as on every other aircraft.
            case HotkeyAction.ReadWaypointInfo:
            {
                double? gross = ReadNow(sc, "C680_GROSS_WEIGHT");
                ann.AnnounceImmediate(gross == null ? "Gross weight not yet read" : $"Gross weight {N(gross)} pounds");
                return true;
            }
            case HotkeyAction.ReadGrossWeightKg:
            {
                double? gross = ReadNow(sc, "C680_GROSS_WEIGHT");
                ann.AnnounceImmediate(gross == null ? "Gross weight not yet read" : $"Gross weight {Kg(gross)} kilograms");
                return true;
            }
            case HotkeyAction.ReadSquawkCode:
                ann.AnnounceImmediate(SquawkReadout(ReadNow(sc, SquawkKey), ReadNow(sc, TransponderModeKey)));
                return true;
            case HotkeyAction.ReadDistanceToDest:
            {
                // The stock GPS FLIGHT PLAN TOTAL DISTANCE reads 0 (measured in flight 2026-09-15): the distance is the
                // avionics' own L:WT_LNavData_Destination_Distance, read with the plan on the MFD view, which also says
                // whether there is a plan ([C680-12]). Never gated on the stock GPS IS ACTIVE FLIGHT PLAN: it read 0
                // with a plan loaded over ACARS and flown on LNAV (live 2026-12-10).
                _ = SpeakDestinationAsync(sc, ann);
                return true;
            }
            case HotkeyAction.ReadNDWaypoint:   // Ctrl+W: the next waypoint
                _ = SpeakNextWaypointAsync(sc, ann);
                return true;
            case HotkeyAction.ReadDistanceToTOD:   // the WT VNAV's own distance, with the time as the VNAV page shows it
                _ = SpeakTopOfDescentAsync(sc, ann);
                return true;

            // ---- input: targets and toggles
            // Each window speaks the value it set, so that value's settle stays quiet ([C680-45], CORE-7), and carries
            // the GMC mode buttons that go with its target, each with an Alt letter (C680ModeButtons).
            case HotkeyAction.FCUSetAltitude:
                ShowTargetWindow(action, "Set Altitude Preselect", AltitudeWhat, "100 to 47000 feet",
                    s => Utils.NumberParsing.TryParseTyped(s, out var v) && v >= 100 && v <= 47000 ? (true, "") : (false, "Enter 100 to 47000"),
                    v => ApplyAltitudeTarget(v, sc), sc, ann, parent, hk);
                return true;
            case HotkeyAction.FCUSetHeading:
                ShowTargetWindow(action, "Set Heading Bug", HeadingWhat, "0 to 359 degrees",
                    s => Utils.NumberParsing.TryParseTyped(s, out var v) && v >= 0 && v <= 360 ? (true, "") : (false, "Enter 0 to 359"),
                    v => ApplyHeadingTarget(v, sc), sc, ann, parent, hk);
                return true;
            case HotkeyAction.FCUSetSpeed:
                // In the units the autopilot uses now, read at each entry: a value in the other units is refused, never
                // switched for the pilot (Speed Units is the deliberate change, owner 2026-12-10).
                ShowTargetWindow(action, "Set Speed Target", SpeedWhat, SpeedRangeText,
                    s => !Utils.NumberParsing.TryParseTyped(s, out var v) ? (false, SpeedEntryRefusal(double.NaN, SpeedUnitsAreMach(sc))!)
                        : SpeedEntryRefusal(v, SpeedUnitsAreMach(sc)) is { } refused ? (false, refused) : (true, ""),
                    v => ApplySpeedTarget(v, sc), sc, ann, parent, hk);
                return true;
            case HotkeyAction.FCUSetVS:
                ShowTargetWindow(action, "Set Vertical Speed Target", VerticalSpeedWhat, "-6000 to 6000 feet per minute",
                    s => Utils.NumberParsing.TryParseTyped(s, out var v) && v >= -6000 && v <= 6000 ? (true, "") : (false, "Enter -6000 to 6000"),
                    v => ApplyVerticalSpeedTarget(v, sc), sc, ann, parent, hk);
                return true;
            case HotkeyAction.FCUSetBaro: ShowAltimeterWindow(sc, ann, parent, hk); return true;
        }
        // The plain toggle hotkeys (Shift+A, Shift+P, Ctrl+L, Ctrl+J), built in C680Commands as every C680 write ([C680-1]).
        var toggle = C680Commands.ForHotkey(action);
        if (toggle.Count == 0) return false;
        Send(toggle, sc);
        return true;
    }

    // Ctrl+B's accepted altimeter range: the validator and the message it speaks both read these,
    // so the range the pilot hears is the range the dialog takes. They are the simulator's own measured
    // altimeter clamp (C680Commands.AltimeterMinHpa: 948 to 1084 hPa, 28.00 to 32.01 inHg; the G3000 has none).
    private const double BaroMinHpa = C680Commands.AltimeterMinHpa, BaroMaxHpa = C680Commands.AltimeterMaxHpa,
        BaroMinInHg = C680Commands.AltimeterMinInHg, BaroMaxInHg = C680Commands.AltimeterMaxInHg;
    internal static readonly string BaroRangeMessage = FormattableString.Invariant(
        $"Enter {BaroMinHpa:0} to {BaroMaxHpa:0} hPa, {BaroMinInHg:0.00} to {BaroMaxInHg:0.00} inches, or std");

    // ---- The speed and vertical speed targets: Ctrl+S / Ctrl+V and the Autopilot panel's typed fields set them
    // through the same code and confirm them in the same words, once, also when the value is the one already set (CORE-7).

    internal const string SpeedWhat = "Speed", VerticalSpeedWhat = "Vertical speed";
    private static readonly string[] SpeedTargetRows = { "C680_AP_SPD_TGT", "C680_AP_MACH_TGT", SpeedUnitsRowKey };

    // ---- Speed Units ([C680-15]): the button flips the autopilot's knots/Mach flag; its row says the change. A typed
    // target is taken only in the units in use (owner, 2026-12-10: "drop nonsensical entries, make it deliberate").

    internal const string SpeedUnitsKey = "C680_AP_SPD_UNITS", SpeedUnitsRowKey = "C680_AP_SPD_IS_MACH";
    // The typed target's range is the G5000 speed selector's own, measured 2026-12-10 (MSFS 2020, parked at ESSA, the
    // set written past BA's check): it CLAMPS every AP_SPD_VAR_SET to 80..324 knots and every AP_MACH_VAR_SET to Mach
    // 0.20..0.80, never refusing. These are the selector's limits, not the aircraft's (C680Speeds.Vmo / Mmo): a target
    // above Vmo is the pilot's call, as on the real selector.
    internal const double SpeedMinKnots = 80, SpeedMaxKnots = 324, SpeedMinMach = 0.20, SpeedMaxMach = 0.80;
    internal static readonly string SpeedRangeText =
        FormattableString.Invariant($"{SpeedMinKnots:0} to {SpeedMaxKnots:0} knots, or {SpeedMinMach:0.00} to {SpeedMaxMach:0.00} Mach, in the speed units in use");
    private static readonly string KnotsRange = FormattableString.Invariant($"{SpeedMinKnots:0} to {SpeedMaxKnots:0} knots");
    private static readonly string MachRange = FormattableString.Invariant($"{SpeedMinMach:0.00} to {SpeedMaxMach:0.00} Mach");

    /// <summary>How long after a Speed Units press its row is judged: two 1 Hz batches and a margin.</summary>
    internal const int SpeedUnitsReadBackMs = 2500;

    /// <summary>The units the autopilot uses now: true Mach, false knots, null unread.</summary>
    private bool? SpeedUnitsAreMach(SimConnectManager sc) => ReadNow(sc, SpeedUnitsRowKey) is { } m ? m >= 0.5 : null;

    /// <summary>
    /// Why a typed speed target is refused, or null when it is taken: a Mach number (below 1) while the units are knots
    /// or a speed in knots while they are Mach is refused, never sent, and so is a value outside the range of its units.
    /// With the units unread either range is taken, as before. Not a number (NaN) gets the range. Invariant. Pure.
    /// </summary>
    internal static string? SpeedEntryRefusal(double v, bool? unitsMach)
    {
        bool typedMach = v < 1;
        if (double.IsNaN(v)) return unitsMach switch { true => $"Enter {MachRange}", false => $"Enter {KnotsRange}", _ => $"Enter {KnotsRange} or {MachRange}" };
        if (unitsMach == true && !typedMach) return $"Speed units are Mach: enter a Mach number, {MachRange}, or change Speed Units first";
        if (unitsMach == false && typedMach) return $"Speed units are knots: enter {KnotsRange}, or change Speed Units first";
        bool inRange = typedMach ? v >= SpeedMinMach && v <= SpeedMaxMach : v >= SpeedMinKnots && v <= SpeedMaxKnots;
        if (inRange) return null;
        return unitsMach switch { true => $"Enter {MachRange}", false => $"Enter {KnotsRange}", _ => $"Enter {KnotsRange} or {MachRange}" };
    }

    /// <summary>
    /// What a Speed Units press says when the units did not change by <see cref="SpeedUnitsReadBackMs"/> ("Speed units
    /// did not change: still knots"), or null when they changed (their row said it) or are unread. The aircraft takes
    /// the press on the ground and in flight (2026-12-10), so this is only the fallback for a press that had no effect.
    /// Pure.
    /// </summary>
    internal static string? SpeedUnitsUnchangedLine(double? before, double? after)
    {
        if (before is not { } b || after is not { } a || (b >= 0.5) != (a >= 0.5)) return null;
        return $"Speed units did not change: still {(a >= 0.5 ? "Mach" : "knots")}";
    }

    /// <summary>A Speed Units press: the write, then, if the units have not moved by the read-back, that line once.</summary>
    private void PressSpeedUnits(SimConnectManager sc, ScreenReaderAnnouncer ann)
    {
        double? before = ReadNow(sc, SpeedUnitsRowKey);
        RunCommands(SpeedUnitsKey, 1, sc);
        After(SpeedUnitsReadBackMs, () =>
        {
            if (SpeedUnitsUnchangedLine(before, ReadNow(sc, SpeedUnitsRowKey)) is { } line)
                ann.Announce(line);
        });
    }

    /// <summary>"Speed set to 230 knots": the one confirmation of a typed target. Pure.</summary>
    internal static string TargetSetLine(string what, string words) => $"{what} set to {words}";

    /// <summary>"230 knots" or "Mach 0.78", as the set rounds it. Invariant culture. Pure.</summary>
    internal static string SpeedTargetWords(double v)
        => v < 1 ? FormattableString.Invariant($"Mach {v:0.00}") : FormattableString.Invariant($"{v:0} knots");

    /// <summary>"-1500 feet per minute", rounded to 100 as the set is (never "-0"). Invariant culture. Pure.</summary>
    internal static string VerticalSpeedWords(double v)
    {
        double rounded = Math.Round(v / 100) * 100 + 0.0;   // + 0.0 turns a -0 into 0
        return FormattableString.Invariant($"{rounded:0} feet per minute");
    }

    /// <summary>
    /// Sets the speed target and marks its rows said, so their settle does not say it again: now and when the set goes
    /// out after the Manual flag (<see cref="C680Commands.SpeedSetAfterManualMs"/>, [C680-5]). Returns the words.
    /// </summary>
    private string ApplySpeedTarget(double v, SimConnectManager sc)
    {
        // From FMS the set also switches the source to Manual ([C680-5]): the one line says so, and the Speed Source
        // row's own change stays quiet (CORE-7).
        bool fromFms = Has(SpeedSourceKey) && Live(SpeedSourceKey) < 0.5;
        RunCommands("C680_AP_SPD_SET", v, sc);
        string[] said = fromFms ? SpeedTargetRows.Append(SpeedSourceKey).ToArray() : SpeedTargetRows;
        MarkSpokenByUs(said);
        After(C680Commands.SpeedSetAfterManualMs, () => MarkSpokenByUs(said));
        return SpeedTargetWords(v, fromFms);
    }

    private const string SpeedSourceKey = "C680_AP_SPD_MANUAL";

    /// <summary>"230 knots", plus ", speed source Manual" when the set switched the source from FMS. Pure.</summary>
    internal static string SpeedTargetWords(double v, bool switchedToManual)
        => switchedToManual ? SpeedTargetWords(v) + ", speed source Manual" : SpeedTargetWords(v);

    /// <summary>Sets the vertical speed target and marks its row said. Returns the words.</summary>
    private string ApplyVerticalSpeedTarget(double v, SimConnectManager sc)
    {
        RunCommands("C680_AP_VS_SET", v, sc);
        MarkSpokenByUs("C680_AP_VS_TGT");
        return VerticalSpeedWords(v);
    }

    /// <summary>Output P: N1 and N2 from the cached engine rows (the values the MFD strip shows), the levers read
    /// fresh from the simulator (the batch caches them too, a second old at most).</summary>
    private async Task SpeakEnginesAsync(SimConnectManager sc, ScreenReaderAnnouncer ann)
    {
        var levers = new[] { "C680_THR_L", "C680_THR_R" }.Select(k => sc.ReadFreshAsync(k, PfdReadTimeoutMs)).ToArray();
        await Task.WhenAll(levers);
        ann.AnnounceImmediate(EnginesWords(ReadNow(sc, "C680_N1_L"), ReadNow(sc, "C680_N1_R"), ReadNow(sc, "C680_N2_L"),
            ReadNow(sc, "C680_N2_R"), levers[0].Result, levers[1].Result));
    }

    /// <summary>Output P's words: "N1 101.0 and 101.1 percent, N2 …, levers 85 and 85 percent". Pure.</summary>
    internal static string EnginesWords(double? n1L, double? n1R, double? n2L, double? n2R, double? leverL, double? leverR)
        => $"N1 {N(n1L, "0.0")} and {N(n1R, "0.0")} percent, N2 {N(n2L, "0.0")} and {N(n2R, "0.0")} percent, levers {N(leverL)} and {N(leverR)} percent";

    /// <summary>Output D: the MFD agent's FMS distance, spoken on the UI thread the hotkey came from.</summary>
    private async Task SpeakDestinationAsync(SimConnectManager sc, ScreenReaderAnnouncer ann)
    {
        string json = await ReadFmsReplyAsync();
        ann.AnnounceImmediate(C680Destination.Compose(json, ReadNow(sc, "C680_FMS_DEST_ETE")));
    }

    /// <summary>
    /// Output Ctrl+W: the next waypoint's name, distance, bearing and time, as the DA40 says it
    /// (GpsWaypointSequencer.ComposeReadout). Distance, bearing and time come from the standing GPS
    /// frame every aircraft has; the name from the FMS's active leg on the MFD view, because the
    /// stock GPS idents go blank on procedures (see G1000Waypoints), with those idents as fallback.
    /// Where the stock frame has no distance (parked, the plan loaded), the avionics' own leg distance
    /// and bearing from the same FMS reply (<see cref="C680Destination.WithFms"/>).
    /// </summary>
    private async Task SpeakNextWaypointAsync(SimConnectManager sc, ScreenReaderAnnouncer ann)
    {
        string json = await ReadFmsReplyAsync();
        string leg = C680Destination.ActiveLegName(json);
        var last = sc.LastGpsWaypoint;
        ann.AnnounceImmediate(last == null
            ? "Waypoint information not available yet."
            : GpsWaypointSequencer.ComposeReadout(C680Destination.WithFms(GpsWaypointSequencer.Read(last.Value, null, leg), json)));
    }

    private const string SpeedsCall = "__MSFSBA_C680_EIS && __MSFSBA_C680_EIS.speeds ? __MSFSBA_C680_EIS.speeds() : ''";

    private async Task SpeakSpeedsAsync(SimConnectManager sc, ScreenReaderAnnouncer ann, Func<C680SpeedsReading?, double?, string> compose)
    {
        string raw;
        try { raw = await MfdClient.InvokeAsync(SpeedsCall); }
        catch (Exception) { raw = ""; }
        ann.AnnounceImmediate(compose(C680SpeedsReading.Parse(raw), ReadNow(sc, "C680_GROSS_WEIGHT")));
    }

    private async Task SpeakSpeedBandsAsync(ScreenReaderAnnouncer ann)
    {
        string raw = _casMonitor == null ? "" : await _casMonitor.InvokeAsync("__MSFSBA_C680_CAS && __MSFSBA_C680_CAS.speedBands ? __MSFSBA_C680_CAS.speedBands() : ''");
        ann.AnnounceImmediate(C680SpeedBands.Compose(raw));
    }

    private async Task<string> ReadFmsReplyAsync()
    {
        try { return await MfdClient.InvokeAsync("__MSFSBA_C680_EIS && __MSFSBA_C680_EIS.dest ? __MSFSBA_C680_EIS.dest() : ''"); }
        catch (Exception) { return ""; }
    }

    // Fuel flow rounds down: a stopped engine reports a leftover 0.5 pounds per hour (2026-12-09), which rounded to "1".
    private static double? Floor(double? v) => v == null ? null : Math.Floor(v.Value);
    private static double? KgValue(double? lb) => lb / 2.20462;

    private static string Kg(double? lb) => lb == null ? "not read" : (lb.Value / 2.20462).ToString("0", System.Globalization.CultureInfo.InvariantCulture);

    internal const string FlapsKey = "C680_FLAPS", TransponderModeKey = "C680_XPDR_STATE";

    /// <summary>
    /// Output Shift+F's flaps: "Flaps up, 0 degrees", the position in the Flap Selector row's own words
    /// (<see cref="FlapsKey"/>'s ValueDescriptions), lower case as spoken mid-sentence. Invariant culture.
    /// </summary>
    internal string FlapsReadout(double? selector, double? degrees)
        => $"Flaps {(selector is { } s ? RowWords(FlapsKey, s)?.ToLowerInvariant() ?? "not yet read" : "not yet read")}, {N(degrees)} degrees";

    /// <summary>
    /// Output squawk: "Squawk 1200, alt", the code as the transponder shows it (<see cref="SquawkWords"/>, the row's own
    /// display) and the mode in the Transponder Mode row's own words, lower case; the mode left out while unread.
    /// </summary>
    internal string SquawkReadout(double? code, double? mode)
    {
        if (code is not { } c) return "Squawk not yet read";
        string? words = mode is { } m ? RowWords(TransponderModeKey, m)?.ToLowerInvariant() : null;
        return $"Squawk {SquawkWords(c)}{(words is { Length: > 0 } ? ", " + words : "")}";
    }

    /// <summary>A row's own word for a value (its ValueDescriptions), or null for none.</summary>
    private string? RowWords(string key, double value)
        => GetVariables().TryGetValue(key, out var def) && def.ValueDescriptions.TryGetValue(Math.Round(value), out var w) ? w : null;

    // ---- Ctrl+B: all three altimeters (both PFDs and the standby) from one entry, or standard from its button.

    internal const string AltimetersWhat = "Altimeters", StandardWords = "standard", StandardButtonText = "&Standard";
    internal static readonly string AltimeterRangeText = FormattableString.Invariant(
        $"{BaroMinHpa:0} to {BaroMaxHpa:0} hPa or {BaroMinInHg:0.00} to {BaroMaxInHg:0.00} inches, both PFDs and the standby");

    /// <summary>"1013, 29.91": a typed setting as the set takes it (held to the range), in both units as every aircraft says
    /// an altimeter (<see cref="AltimeterPhrase.BothUnits"/>). Invariant. Pure.</summary>
    internal static string AltimeterWords(double typed)
    {
        double hpa = C680Commands.ClampedHectopascals(typed);
        return AltimeterPhrase.BothUnits((int)Math.Round(hpa, MidpointRounding.AwayFromZero), hpa / AltimeterPhrase.HpaPerInHg);
    }

    /// <summary>Ctrl+B's validator: a setting in the simulator's range, in hPa or inches, or "std". Pure.</summary>
    internal static (bool isValid, string message) ValidateAltimeter(string s)
        => IsStdWord(s) || (Utils.NumberParsing.TryParseTyped(s, out var v) && ((v >= BaroMinInHg && v <= BaroMaxInHg) || (v >= BaroMinHpa && v <= BaroMaxHpa)))
            ? (true, "") : (false, BaroRangeMessage);

    private static bool IsStdWord(string s) => s.Trim().Equals("std", StringComparison.OrdinalIgnoreCase);

    // The rows that read an altimeter (the stock KOHLSMAN SETTING values and STD flags): Ctrl+B says the result, so
    // their settle or change stays quiet (CORE-7).
    private string[]? _altimeterRows;
    private string[] AltimeterRows => _altimeterRows ??= GetVariables()
        .Where(kv => kv.Value.Type == SimVarType.SimVar && kv.Value.Name.StartsWith("KOHLSMAN SETTING", StringComparison.Ordinal))
        .Select(kv => kv.Key).ToArray();

    /// <summary>
    /// Ctrl+B: Enter sets a typed value on both PFDs and the standby; the Standard button (Alt+S, or "std" typed) sets
    /// all three to standard. One line each, "Altimeters set to …" (CORE-7). The window stays open; Escape closes.
    /// </summary>
    private void ShowAltimeterWindow(SimConnectManager sc, ScreenReaderAnnouncer ann, Form parent, HotkeyManager hk)
    {
        if (!sc.IsConnected) { ann.AnnounceImmediate("Not connected to simulator."); return; }
        hk.ExitInputHotkeyMode();   // the mode's own Alt keys would take the window's letter
        const string id = "target:altimeters";
        if (_windows.TryGetValue(id, out var open) && !open.IsDisposed) open.Close();   // a fresh box each time
        void Standard() => ann.AnnounceImmediate(TargetSetLine(AltimetersWhat, ApplyAltimetersStandard(sc)));
        ShowWindow(id, () => new Forms.ValueInputForm("Set Altimeters", AltimetersWhat, AltimeterRangeText, ann, ValidateAltimeter,
            new List<Forms.ToggleButtonDef>
            {
                // No state of its own to show: the one confirmation is the line Standard() speaks.
                new(StandardButtonText, () => "", Standard) { SuppressStateAnnounce = () => true }
            },
            input =>
            {
                if (IsStdWord(input)) Standard();
                else if (Utils.NumberParsing.TryParseTyped(input, out double v)) ann.AnnounceImmediate(TargetSetLine(AltimetersWhat, ApplyAltimeters(v, sc)));
            })
        { ShowCancelButton = false });
    }

    /// <summary>Sets all three altimeters to a typed value and marks their rows said. Returns the words.</summary>
    private string ApplyAltimeters(double typed, SimConnectManager sc)
    {
        RunCommands(C680Commands.AltimetersSetKey, typed, sc);
        MarkAltimetersSpoken();
        return AltimeterWords(typed);
    }

    // The standby's STD flag can land past one grace (live 2026-12-07: 4.7 s after the press), so the mark is renewed once.
    private void MarkAltimetersSpoken()
    {
        MarkSpokenByUs(AltimeterRows);
        After(OwnWriteGraceMs, () => MarkSpokenByUs(AltimeterRows));
    }

    /// <summary>Sets all three altimeters to standard and marks their rows said. Returns the words.</summary>
    internal string ApplyAltimetersStandard(SimConnectManager sc)
    {
        RunCommands(C680Commands.AltimetersStdKey, 1, sc);
        MarkAltimetersSpoken();
        return StandardWords;
    }

    /// <summary>The First Officer's transition level: standard off on all three, each back to the pressure it held, and
    /// their rows marked said (the First Officer speaks its own line).</summary>
    internal void ApplyAltimetersOffStandard(SimConnectManager sc)
    {
        RunCommands(C680Commands.AltimetersOffStdKey, 0, sc);
        MarkAltimetersSpoken();
    }

    /// <summary>
    /// A touchscreen window, reused while open. Its Display stop reads the display that touchscreen drives: an MFD
    /// half for an MFD touchscreen, the seat's PFD for a PFD touchscreen (and the MFD's top strip on an MFD one).
    /// <paramref name="focusDisplay"/>: Alt+S and output Alt+P put the cursor there.
    /// A window is keyed by the unit it is on now: one switched to the other seat's touchscreen moves to that unit's key
    /// (and is refused when that unit has its own window), so a key for a unit brings its one window forward and a view
    /// never gets a second socket ([C680-4], DBG-9).
    /// </summary>
    private void ShowGtc(bool isMfd, C680Seat.Side seat, SimConnectManager sc, ScreenReaderAnnouncer ann, bool focusDisplay = false)
    {
        string id = Forms.Citation680.C680GtcWindowKeys.For(isMfd, seat);
        if (!_windows.TryGetValue(id, out var w) || w.IsDisposed)
        {
            var feed = isMfd
                ? new Forms.Citation680.C680GtcForm.DisplayFeed((_, side) => ReadMfdPaneAsync(side), ReadMfdTopStripAsync)
                : new Forms.Citation680.C680GtcForm.DisplayFeed((s, _) => ReadPfdDisplayAsync(sc, s), null);
            Forms.Citation680.C680GtcForm? created = null;
            created = new Forms.Citation680.C680GtcForm(isMfd, seat, ann,
                next => Forms.Citation680.C680GtcWindowKeys.TryMove(_windows, (Form)created!, Forms.Citation680.C680GtcWindowKeys.For(isMfd, next), f => !f.IsDisposed),
                feed);
            w = created;
            _windows[id] = w;
            w.FormClosed += (_, _) => Forms.Citation680.C680GtcWindowKeys.Forget(_windows, (Form)created);
        }
        BringForward(w);
        if (focusDisplay && w is Forms.Citation680.C680GtcForm f) f.FocusDisplay();
    }
}
