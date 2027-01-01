using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Aircraft.DA40;

/// <summary>
/// Instrument Panel → Standby Instruments.
///
/// AFM legend items 17-20: the backup airspeed indicator, backup artificial horizon,
/// backup altimeter and the emergency compass. Only two of those are adjustable — the
/// altimeter's subscale and the horizon's cage knob — so they are the controls, and the
/// rest of the standby panel is reported.
///
/// THE GYRO IS PROPERLY MODELLED, which is why it gets more than an on/off readout. The
/// airframe simulates spin-up and topple: ATT_GYRO_SPEED runs 0 to 1 as the rotor comes
/// up (measured 0.936 on a running engine), ATT_GYRO_RIGID is its rigidity, and
/// ATT_GYRO_TOPPLE rises when it is tumbled. A vacuum-less electric standby horizon that
/// has toppled reads a lie, and a blind pilot has no other way to notice, so all three
/// are on the scan next to the attitude it is showing.
///
/// The cage knob is a HELD control (ASOBO_GT_Push_Button_Held on ATT_CAGE). The airframe
/// zeroes ATT_CAGE every frame, so a single write is discarded (measured: written once it
/// read back 0; re-written every 40 ms it held at 1 and drove ATT_GYRO_CAGE_SET from 0 to
/// 1). It therefore goes through HoldLVar like the ECU test.
///
/// The backup altimeter has its OWN subscale, L:KOHLSMAN SETTING HG:2, stepping 0.01 inHg
/// between 28.00 and 31.50 — a separate setting from the G1000's, which is exactly why
/// the AFM's descent checklist says "Altimeters (2) ... SET". Both must be set.
///
/// The Display Backup button's variable and write are here; it is on the Audio panel, under
/// whose keys it is mounted.
/// </summary>
public partial class CowsDA40Definition
{
    private const string StandbyPanel = "Standby Instruments";

    /// <summary>
    /// Kept SHORT. The held writer re-writes at 40 ms and the airframe plays the knob
    /// click on every write, so a long hold is audible as a burst of clicking.
    /// ATT_GYRO_CAGE_SET was observed set within about 400 ms, so this is enough.
    /// </summary>
    private const int GyroCageHoldMs = 700;

    private static Dictionary<string, SimVarDefinition> BuildStandbyVariables()
    {
        var v = new Dictionary<string, SimVarDefinition>();

        // ---------- Controls ----------

        v["DA40_STBY_ALTIMETER_SET"] = new SimVarDefinition
        {
            // Reads the mirror, writes the input (DA40A-10). L:STATE_BARO2 is the airframe's
            // own read-only mirror of the subscale, with a clean name that reads through the
            // ordinary path. The input is "L:KOHLSMAN SETTING HG:2", whose space and colon
            // make it a trap for a data definition; SetStandbyBaro writes it.
            Name = "STATE_BARO2",
            DisplayName = "Standby Altimeter Setting",
            Type = SimVarType.LVar,
            // "number", never "inHg": an L:var holds a raw number and a pressure unit here
            // makes SimConnect convert it. Same trap as the A380's TCAS vertical-speed
            // L:vars, which must be "number" and not "feet per minute".
            Units = "number",
            UpdateFrequency = UpdateFrequency.Continuous,
            IsAnnounced = true,
            // SIM_FRAME, not the 1 Hz batch: a subscale the pilot is turning moves faster than
            // the batch samples it, and BaroSettleMs relies on the per-frame feed. CHANGED
            // means a still altimeter costs nothing.
            ExcludeFromBatch = true,
            HighFrequency = true,
            // A text field, never RenderAsSlider (DA40S-6): MainForm's TrackBar is hardcoded
            // 0-100 and maps the value as a percentage of it, so it would report "0 to 100"
            // instead of 28 to 31.5. The key ends in _SET, which gives a typed entry.
            Format = "F2"
        };

        // ---------- The main altimeter ----------
        //
        // Beside the standby, so the two can be set differently, or a disagreement noticed,
        // from one panel.
        //
        // ⚠️ The "_SET" in the key is load-bearing. MainForm.PanelBuilder gives a text box and
        // a Set button to a key that contains "_SET" and to nothing else; a numeric control
        // without it becomes a plain button, which fires the setter with no value chosen.
        //
        // It is write-only (Never, no SimVar of its own) so it does NOT duplicate
        // DA40_G1000_BARO's data definition; CurrentValueSourceKey is what puts the live
        // value in the box when the pilot tabs into it.
        v["DA40_G1000_BARO_SET"] = new SimVarDefinition
        {
            Name = "DA40_G1000_BARO_SET",
            DisplayName = "Altimeter Setting",
            Type = SimVarType.LVar,
            UpdateFrequency = UpdateFrequency.Never,
            IsAnnounced = false,
            ExcludeFromMonitorManager = true,
            CurrentValueSourceKey = "DA40_G1000_BARO"
        };

        v["DA40_STBY_GYRO_CAGE"] = new SimVarDefinition
        {
            Name = "DA40_STBY_GYRO_CAGE",
            DisplayName = "Cage Attitude Indicator",
            Type = SimVarType.LVar,
            UpdateFrequency = UpdateFrequency.Never,
            RenderAsButton = true,
            SuppressRestingButtonState = true,
            IsAnnounced = false
        };

        v["DA40_STBY_DISPLAY_BACKUP"] = new SimVarDefinition
        {
            Name = "G1000_REV_FORCE",
            DisplayName = "Display Backup",
            Type = SimVarType.LVar,
            UpdateFrequency = UpdateFrequency.Continuous,
            RenderAsButton = true,   // the red push under the GMA 1347 (AS1000_MID_Push_Display_Backup_1)
            IsAnnounced = true,
            ValueDescriptions = new Dictionary<double, string>
            {
                [0] = "Normal",
                [1] = "Reversionary"
            }
        };

        // ---------- Status ----------

        // No separate "Standby Subscale" readout: the setting control above reads STATE_BARO2
        // itself, so a second row would report the same number under two names.

        AddFlag(v, "DA40_STBY_GYRO_CAGED", "ATT_GYRO_CAGE_SET", "Gyro Caged", "No", "Yes");

        // What the standby horizon is SHOWING - the instrument's own indication, not the
        // aeroplane's attitude, which it drifts away from.
        //
        // ⚠️ The two ANIMATION values the horizon is drawn from, never ATT_GYRO_REL_PITCH/_BANK:
        // the model writes those only at the moment the cage knob is pulled (IN.xml 382), so they
        // hold the attitude of the last caging. Seen live 2026-12-30: 18.46 / 14.39 there against
        // an aeroplane 2 degrees nose up with its wings level.
        AddReadout(v, "DA40_STBY_GYRO_PITCH", "PITCH_INDICATOR", "Standby Horizon Pitch", "number", "F1");
        AddReadout(v, "DA40_STBY_GYRO_BANK", "ROLL_INDICATOR", "Standby Horizon Bank", "number", "F1");

        // The TRUE attitude, so the drift above is visible rather than implied. A sighted
        // pilot spots a leaning standby horizon by comparing it against the PFD; this is
        // that comparison, in numbers.
        // ⚠️ The aeroplane, not an instrument: never ATTITUDE INDICATOR PITCH/BANK DEGREES,
        // the stock attitude instrument, which sits at -20 / +29 with no power (measured
        // parked, against a level aeroplane). And in the standby horizon rows' own sign, so each
        // pair compares like for like: pitch nose up positive, bank LEFT positive as the sim has
        // it (StandbyHorizonDegrees, TrueAttitudeText).
        AddTrueAttitude(v, "DA40_STBY_TRUE_PITCH", "PLANE PITCH DEGREES", "Actual Pitch");
        AddTrueAttitude(v, "DA40_STBY_TRUE_BANK", "PLANE BANK DEGREES", "Actual Bank");

        // Rotor speed as a percentage. The model spins it 0 to 1 from the EMERGENCY bus
        // (ELEC_BUS_EMER_VOLT / 30), which is why the standby horizon keeps working when
        // the main bus is dead. Below about 10 percent it is not usable.
        v["DA40_STBY_GYRO_SPEED"] = new SimVarDefinition
        {
            Name = "ATT_GYRO_SPEED",
            DisplayName = "Gyro Spin",
            Type = SimVarType.LVar,
            // "number", with Scale doing the 0-1 to percent conversion and PilotUnits naming it.
            // Asking a data definition for an L:var in "percent" invites SimConnect to convert it
            // as well, which would scale the same number twice (DA40S-3).
            Units = "number",
            UpdateFrequency = UpdateFrequency.OnRequest,
            IsAnnounced = false,
            RenderAsReadOnlyStatus = true,
            Scale = 100.0,
            Format = "F0"
        };

        // Toppled means the instrument has tumbled and is showing a plausible lie. The model
        // writes 1 when it goes over nose down and -1 nose up; both are toppled.
        AddFlag(v, "DA40_STBY_GYRO_TOPPLE", "ATT_GYRO_TOPPLE", "Gyro Toppled", "No", "Yes, toppled");
        v["DA40_STBY_GYRO_TOPPLE"].ValueDescriptions[-1] = "Yes, toppled";

        // The remaining standby instruments, which have no controls of their own.
        //
        // ⚠️ L:CALC_IAS, what the needle is driven from, never the stock AIRSPEED INDICATED: that is
        // the G1000's, and does not carry the standby's own pitot failures and blockage, the
        // alternate static source or its instrument error (Inputs.xml, NG 1099 / XLS 1263).
        v["DA40_STBY_AIRSPEED"] = new SimVarDefinition
        {
            Name = "CALC_IAS",
            DisplayName = "Backup Airspeed",
            Type = SimVarType.LVar,
            Units = "number",
            UpdateFrequency = UpdateFrequency.OnRequest,
            IsAnnounced = false,
            RenderAsReadOnlyStatus = true,
            Format = "F0"
        };

        // ⚠️ Never the stock INDICATED ALTITUDE, which the sim drives from KOHLSMAN SETTING
        // HG:1, the G1000's subscale: it would report the main altimeter under the standby's
        // name and hide a disagreement between the two. Measured, ten clicks of the standby
        // subscale (+0.10 inHg) on the ground:
        //     L:PRESSURE_ALT_INDI   67.8 ft -> 155.5 ft
        //     A:INDICATED ALTITUDE  47.3 ft -> 47.3 ft   (unchanged)
        //
        // L:PRESSURE_ALT_INDI carries the instrument's simulated LAG, which is what a mechanical
        // altimeter actually shows. The three needles are then drawn with this instrument's own
        // error on top, (value + SPREAD_ALT_OFF) * SPREAD_ALT, up to about 30 feet and 0.3 percent
        // (IN.xml, NG 538 / XLS 560), which StandbyAltitudeFeet applies.
        v["DA40_STBY_ALTITUDE"] = new SimVarDefinition
        {
            Name = "PRESSURE_ALT_INDI",
            DisplayName = "Backup Altitude",
            Type = SimVarType.LVar,
            Units = "number",
            UpdateFrequency = UpdateFrequency.OnRequest,
            IsAnnounced = false,
            RenderAsReadOnlyStatus = true,
            Format = "F0"
        };

        // The altimeter's own error, for the row above and Alt+I. Cached, silent, on no panel.
        AddCachedReadout(v, "DA40_STBY_ALT_FACTOR", "SPREAD_ALT", "Standby Altimeter Factor", "number", "F3");
        AddCachedReadout(v, "DA40_STBY_ALT_OFFSET", "SPREAD_ALT_OFF", "Standby Altimeter Error", "number", "F0");

        v["DA40_STBY_COMPASS"] = new SimVarDefinition
        {
            Name = "MAGNETIC COMPASS",
            DisplayName = "Emergency Compass",
            Type = SimVarType.SimVar,
            Units = "degrees",
            UpdateFrequency = UpdateFrequency.OnRequest,
            IsAnnounced = false,
            RenderAsReadOnlyStatus = true,
            Format = "F0"
        };

        return v;
    }

    private static void AddTrueAttitude(Dictionary<string, SimVarDefinition> v, string key,
        string simvar, string display)
    {
        v[key] = new SimVarDefinition
        {
            Name = simvar,
            DisplayName = display,
            Type = SimVarType.SimVar,
            Units = "degrees",
            UpdateFrequency = UpdateFrequency.OnRequest,
            IsAnnounced = false,
            RenderAsReadOnlyStatus = true,
            Format = "F1"
        };
    }

    private static readonly List<string> StandbyControls = new()
    {
        // Both altimeters, main first, each with its typed box. They sit together because the
        // question a standby answers is whether the two AGREE.
        //
        // ⚠️ Never add up/down buttons here (the pilot's ruling): each value can be typed, and
        // four more buttons is clutter to tab through. A step button earns its place only
        // where nothing else can turn the knob, as with the GFC 700's five selected values.
        "DA40_G1000_BARO_SET",
        "DA40_STBY_ALTIMETER_SET",
        "DA40_STBY_GYRO_CAGE"
    };

    private static readonly List<string> StandbyDisplay = new()
    {
        "DA40_STBY_ALTITUDE",
        "DA40_STBY_AIRSPEED",
        "DA40_STBY_COMPASS",
        "DA40_STBY_GYRO_PITCH",
        "DA40_STBY_GYRO_BANK",
        "DA40_STBY_TRUE_PITCH",
        "DA40_STBY_TRUE_BANK",
        "DA40_STBY_GYRO_CAGED",
        "DA40_STBY_GYRO_SPEED",
        "DA40_STBY_GYRO_TOPPLE"
    };

    /// <summary>
    /// The unit a pilot hears for the standby rows.
    ///
    /// ⚠️ Units is the data-definition unit, not a label. A read-only readout renders
    /// "{value:Format} {Units}", and an L:var must be registered Units = "number" (DA40S-3),
    /// so without this Backup Altitude would read "1453 number".
    /// </summary>
    private bool TryGetStandbyDisplayOverride(string varKey, double value, out string text)
    {
        if (varKey == "DA40_STBY_ALTITUDE")
        {
            text = FormattableString.Invariant(
                $"{StandbyAltitudeFeet(value, _stbyAltFactor, _stbyAltOffset):0} feet");
            return true;
        }

        if (varKey == "DA40_STBY_AIRSPEED")
        {
            // The XLS's figure rests below zero (its formula ends in -11), and the needle on its stop.
            if (!TryUnitText("knots", Math.Max(0, value), "F0", out text))
                text = FormattableString.Invariant($"{Math.Max(0, value):0} knots");
            return true;
        }

        if (varKey is "DA40_STBY_GYRO_PITCH" or "DA40_STBY_GYRO_BANK")
        {
            text = FormattableString.Invariant($"{StandbyHorizonDegrees(varKey, value):0.0} degrees");
            return true;
        }

        if (varKey is "DA40_STBY_TRUE_PITCH" or "DA40_STBY_TRUE_BANK")
        {
            text = TrueAttitudeText(varKey, value);
            return true;
        }

        text = "";
        return false;
    }

    /// <summary>
    /// The attitude the standby horizon is drawing, in degrees: pitch nose up positive, bank LEFT
    /// positive (the sim's PLANE BANK sign, which Alt+I and the Actual Bank row share). The model's
    /// two animation values are <c>pitch difference * 2.5 + 50</c> and <c>bank difference * 0.2777 + 50</c>,
    /// both differences in the sim's signs (nose down and left positive).
    /// </summary>
    internal static double StandbyHorizonDegrees(string varKey, double indicator)
        => varKey == "DA40_STBY_GYRO_PITCH" ? -(indicator - 50.0) / 2.5 : (indicator - 50.0) / 0.2777;

    private double _stbyAltFactor = 1.0;
    private double _stbyAltOffset;

    /// <summary>Captures the standby altimeter's own error as the batch delivers it.</summary>
    private void NoteStandbyAltimeterError(string varKey, double value)
    {
        if (varKey == "DA40_STBY_ALT_FACTOR") _stbyAltFactor = value;
        else if (varKey == "DA40_STBY_ALT_OFFSET") _stbyAltOffset = value;
    }

    /// <summary>Where the standby altimeter's needles point, error included.</summary>
    internal static double StandbyAltitudeFeet(double indicated, double factor, double offsetFeet)
        => (indicated + offsetFeet) * factor;

    /// <summary>
    /// The Actual Pitch and Bank rows in the standby horizon's own sign: the sim's pitch is
    /// nose-down positive, so it is negated; the bank keeps the sim's sign, as the horizon's
    /// does. Rounded before the sign is settled, so level reads "0.0", never "-0.0".
    /// </summary>
    internal static string TrueAttitudeText(string varKey, double simDegrees)
    {
        double shown = varKey == "DA40_STBY_TRUE_PITCH" ? -simDegrees : simDegrees;
        return FormattableString.Invariant($"{Math.Round(shown, 1) + 0.0:0.0} degrees");
    }

    /// <summary>
    /// Standby writes. The subscale is a plain latching L:var clamped to the knob's own
    /// travel; the cage knob is held, because the airframe zeroes it every frame.
    /// </summary>
    private bool HandleStandbySet(string varKey, double value, SimConnectManager simConnect,
        Accessibility.ScreenReaderAnnouncer announcer)
    {
        switch (varKey)
        {
            case "DA40_STBY_ALTIMETER_SET":
            {
                // Accept hectopascals or inches. The ranges cannot overlap - inHg runs
                // 28.00 to 31.50 and hPa 948 to 1066 - so magnitude disambiguates.
                double inHg = Math.Clamp(value > 100 ? value / 33.8639 : value, 28.00, 31.50);
                SetStandbyBaro(simConnect, inHg);
                MarkBaroSetByUs();

                // A typed numeric entry gets a spoken confirmation — the pilot needs the
                // exact value back, and it is the one announcement CLAUDE.md explicitly
                // asks for. In BOTH units, since either could have been typed.
                announcer.AnnounceImmediate(
                    FormattableString.Invariant($"Standby altimeter {inHg * 33.8639:0} hectopascals, {inHg:0.00} inches"));
                return true;
            }

            // The G1000 subscale, typed. Same unit convention as everywhere else on this
            // aeroplane - the ranges cannot overlap, so magnitude says which was meant -
            // and the same K:KOHLSMAN_SET write Ctrl+B makes, in millibars times sixteen.
            //
            // ⚠️ MarkBaroSetByUs is only for a setter that speaks the value itself, as these
            // two do: it opens the own-write grace in which FlushBaroSettle says nothing, so
            // a write that announces nothing and calls it is silent.
            case "DA40_G1000_BARO_SET":
            {
                double inHg = Math.Clamp(value > 100 ? value / 33.8639 : value, 28.00, 31.50);
                double mb = inHg * 33.8639;
                simConnect.ExecuteCalculatorCodeUnique(
                    FormattableString.Invariant($"{mb * 16:0.###} (>K:KOHLSMAN_SET)"));
                MarkBaroSetByUs();
                announcer.AnnounceImmediate(
                    FormattableString.Invariant($"Altimeter {mb:0} hectopascals, {inHg:0.00} inches"));
                return true;
            }

            case "DA40_STBY_GYRO_CAGE":
                // Say what it did. A button that makes a noise and reports nothing is
                // indistinguishable from a button that does nothing.
                HoldLVar("ATT_CAGE", GyroCageHoldMs, simConnect, value: HeldButtonPressValue);
                announcer.AnnounceImmediate("Caging standby horizon");
                return true;

            case "DA40_STBY_DISPLAY_BACKUP":
            {
                double target = KeyPressTarget(varKey, simConnect);
                simConnect.SetLVar("G1000_REV_FORCE", target);
                NoteKeyPress(varKey, varKey, target, simConnect, announcer);
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Writes the standby altimeter's subscale.
    ///
    /// ⚠️ NOT through SetLVar. This L:var's name carries a SPACE AND A COLON, and SetLVar
    /// deliberately refuses the calculator path for such names because that shape is
    /// normally a stock SimVar ("TRANSPONDER STATE:1"). It falls back to a native
    /// data-definition write against "L:KOHLSMAN SETTING HG:2" — which lands on the STOCK
    /// SimVar of that name instead, a different variable entirely.
    ///
    /// Measured: writing the L:var through the calculator moved it to 30.11 while the
    /// stock KOHLSMAN SETTING HG:2 stayed at 29.85. So this aeroplane really does have a
    /// standby subscale that only the L:var reaches, exactly as the vendor's own bindings
    /// document says — and the general rule about space/colon names has a real exception
    /// here, which is why this write is spelt out rather than routed.
    ///
    /// Unique, because a pilot setting the same value twice must not have the second write
    /// coalesced away by MobiFlight.
    /// </summary>
    private static void SetStandbyBaro(SimConnectManager simConnect, double inHg)
    {
        simConnect.ExecuteCalculatorCodeUnique(
            inHg.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)
            + " (>L:KOHLSMAN SETTING HG:2)");
    }

}
