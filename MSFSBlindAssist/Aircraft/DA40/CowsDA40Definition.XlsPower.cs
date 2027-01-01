using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Aircraft.DA40;

/// <summary>
/// Center Console → Power and Levers (DA40-XLS).
///
/// The Lycoming IO-360 pedestal: THREE levers — throttle, propeller, mixture — where the
/// NG has one. The panel name is shared with the NG's (it is the same place in the
/// cockpit); the keys are not, because the arcs and the meanings differ, and a shared key
/// would hand the XLS the Austro's 2300-rpm red line.
///
/// Every unit and every write path here was measured on the live aircraft through a cold
/// start and a run-up (docs/da40-xls-variables.md). What the variable list does not show:
///
///  • THE THROTTLE HAS NO WRITABLE VARIABLE. <c>L:THROTTLE_LEVER</c> is a read-only mirror
///    (stock position ÷ 100) and a write snaps back. The lever is driven through the stock
///    axis event and read back from the stock position — and COWS trims what is commanded
///    (12 % commanded read back 9.2 %), so the readback is the truth and the typed number
///    is a request.
///  • <c>INPUT_PROPELLER</c> and <c>INPUT_MIXTURE</c> are the vendor's documented inputs
///    (DA40 LVAR bindings.txt, 0–100), writable and holding. The stock propeller-lever
///    simvar is a COWS intermediate (0 % with the lever at 100, 54 % with it at 0) and the
///    stock mixture lever is rewritten by COWS every tick: neither is read here.
///  • The propeller lever maps LINEARLY onto the governor's target: <c>OP_PROP_TARGET_RPM</c>
///    runs from <c>PROP_SPREAD_LO</c> at 0 to <c>PROP_SPREAD_HI</c> at 100 — this engine's
///    1470 to 2676, and those two numbers are per-engine build variation, so the target is
///    read, never computed.
///  • Manifold pressure is <c>DISP_MAP</c>, the indication, already in inHg (the model's own
///    <c>TB_CALC_MAP</c> is in BAR; ×29.53 matches it to the hundredth). The stock
///    manifold-pressure simvar is the different value COWS injects for engine output and
///    reads ~2 inHg off; the stock EGT simvar is never written at all. Neither is used.
///  • The tachometer is <c>DISP_PROP_RPM</c>, the indication. It is ONE batched key, owned
///    here and shared with the Magnetos panel, because two batched keys on one SimVar name
///    corrupt the whole batch.
///  • <c>TB_FF_MIXTURE:n</c> is each cylinder's AIR/FUEL RATIO, and the POH leans by it (10:1
///    rich, 12.5:1 best power, 14.7:1 stoichiometric). It is the number a sighted pilot infers
///    from the EGT bars, so its average is on the scan, the figure COWS's own best-mixture walk
///    aims with. ⚠️ Never <c>EGT_MIXTURE</c>: that is the scratch input of the model's EGT and
///    power tables, rewritten for each cylinder in turn, so it reads cylinder 4 alone.
///
/// The three levers are NUMBERS, cached so the readout hotkeys can answer, and a typed entry
/// confirms once. None speaks as it moves: under hardware that would be a new percentage several
/// times a second. The propeller and mixture say where they come to rest
/// (CowsDA40Definition.XlsLevers.cs, DA40X-13); the throttle's answer is the manifold pressure (DA40-25).
/// </summary>
public partial class CowsDA40Definition
{
    private static Dictionary<string, SimVarDefinition> BuildXlsPowerVariables()
    {
        var v = new Dictionary<string, SimVarDefinition>();

        // ---------- Controls ----------

        v["DA40_XLS_THROTTLE_SET"] = new SimVarDefinition
        {
            Name = "GENERAL ENG THROTTLE LEVER POSITION:1",
            DisplayName = "Throttle",
            Type = SimVarType.SimVar,
            Units = "percent",
            UpdateFrequency = UpdateFrequency.Continuous,
            IsAnnounced = true,
            ExcludeFromMonitorManager = true,
            Format = "F0"
        };

        v["DA40_XLS_PROP_SET"] = new SimVarDefinition
        {
            Name = "INPUT_PROPELLER",
            DisplayName = "Propeller",
            Type = SimVarType.LVar,
            UpdateFrequency = UpdateFrequency.Continuous,
            IsAnnounced = true,   // its Ctrl+M row mutes the settled call (DA40X-13), as the mixture's does
            Format = "F0"
        };

        v["DA40_XLS_MIXTURE_SET"] = new SimVarDefinition
        {
            Name = "INPUT_MIXTURE",
            DisplayName = "Mixture",
            Type = SimVarType.LVar,
            UpdateFrequency = UpdateFrequency.Continuous,
            IsAnnounced = true,
            Format = "F0"
        };

        // Read per frame, not on the 1 Hz batch, so a tap is answered at once (DA40X-13).
        FastLever(v[PropLeverKey]);
        FastLever(v[MixtureLeverKey]);
        AddLeverFlags(v);

        // ---------- Status ----------

        // Where the three levers are, beside the NG's Lever Position. Keys of their own because a
        // control is never repeated on a scan, and OnRequest because the throttle control above holds
        // its name in the batch (VAR-7).
        v["DA40_XLS_THROTTLE_POS"] = new SimVarDefinition
        {
            Name = "GENERAL ENG THROTTLE LEVER POSITION:1",
            DisplayName = "Throttle Position",
            Type = SimVarType.SimVar,
            Units = "percent",
            UpdateFrequency = UpdateFrequency.OnRequest,
            IsAnnounced = false,
            RenderAsReadOnlyStatus = true,
            Format = "F0"
        };
        AddReadout(v, "DA40_XLS_PROP_POS", "INPUT_PROPELLER", "Propeller Position", "number", "F0");
        AddReadout(v, "DA40_XLS_MIXTURE_POS", "INPUT_MIXTURE", "Mixture Position", "number", "F0");

        // The one batched tachometer on the XLS. Shared with the Magnetos panel, which reads
        // the drop from it; never spoken on its own.
        v["DA40_XLS_RPM"] = new SimVarDefinition
        {
            // ⚠️ The indication; never carry the NG's RPM source over (DA40E-9). The NG reads
            // PROP_RPM_SENS because FAILURES_DISP_RPM does not exist on that model, so its
            // tachometer cannot fail. The XLS has FAILURES_DISP_RPM and no PROP_RPM_SENS.
            //
            // Injected live: FAILURES_DISP_RPM = 1 took DISP_PROP_RPM from 1020 to 0 while
            // (A:GENERAL ENG RPM:1, rpm) went on reading 1013, a perfect RPM off a dead
            // tachometer.
            //
            // The 10 RPM quantisation is the accepted cost; a magneto drop is 50-150 RPM.
            Name = "DISP_PROP_RPM",
            DisplayName = "RPM",
            Type = SimVarType.LVar,
            Units = "number",
            UpdateFrequency = UpdateFrequency.Continuous,
            IsAnnounced = true,
            RenderAsReadOnlyStatus = true,
            ExcludeFromMonitorManager = true,
            Format = "F0"
        };

        v["DA40_XLS_MAP"] = new SimVarDefinition
        {
            // ⚠️ The indication, never TB_CALC_MAP: that is the computed manifold pressure in
            // BAR and goes on reading correctly through a failed gauge. DISP_MAP is what the
            // screen draws, already in inHg, so it is not converted.
            Name = "DISP_MAP",
            DisplayName = "Manifold Pressure",
            Type = SimVarType.LVar,
            UpdateFrequency = UpdateFrequency.Continuous,
            IsAnnounced = true,
            RenderAsReadOnlyStatus = true,
            ExcludeFromMonitorManager = true,
            Units = "number",
            Format = "F1"
        };

        v["DA40_XLS_TARGET_RPM"] = new SimVarDefinition
        {
            Name = "OP_PROP_TARGET_RPM",
            DisplayName = "Governor Target",
            Type = SimVarType.LVar,
            UpdateFrequency = UpdateFrequency.OnRequest,
            IsAnnounced = false,
            RenderAsReadOnlyStatus = true,
            Units = "rpm",
            Format = "F0"
        };

        v["DA40_XLS_FUEL_FLOW"] = new SimVarDefinition
        {
            // The INDICATION. DISP_FF is already gallons per hour, the same number the
            // screen shows, and it zeroes with FAILURES_DISP_FF.
            Name = "DISP_FF",
            DisplayName = "Fuel Flow",
            Type = SimVarType.LVar,
            UpdateFrequency = UpdateFrequency.Continuous,
            IsAnnounced = true,
            RenderAsReadOnlyStatus = true,
            ExcludeFromMonitorManager = true,
            Units = "number",
            Format = "F1"
        };

        v["DA40_XLS_OIL_PRESSURE"] = new SimVarDefinition
        {
            // The INDICATION. DISP_OP is already PSI - measured 50.0 against the screen's
            // "50.0 PSI" - and it zeroes with FAILURES_DISP_OP.
            Name = "DISP_OP",
            DisplayName = "Oil Pressure",
            Type = SimVarType.LVar,
            Units = "number",
            UpdateFrequency = UpdateFrequency.Continuous,
            IsAnnounced = true,
            RenderAsReadOnlyStatus = true,
            ExcludeFromMonitorManager = true,
            Format = "F0"
        };

        v["DA40_XLS_OIL_TEMP"] = new SimVarDefinition
        {
            // The INDICATION. DISP_OT is in Fahrenheit, and a band is looked up from the raw
            // value, so its arcs in DA40InstrumentBands are in Fahrenheit too, read from the
            // XLS's own panel.xml (DA40X-6). Never convert the source or the arcs alone.
            Name = "DISP_OT",
            DisplayName = "Oil Temperature",
            Type = SimVarType.LVar,
            // An L:var carries no unit, and the continuous batch passes this string
            // STRAIGHT TO SimConnect - so a temperature unit here would have it converted
            // from a base it does not have. The override renders it through the units
            // layer with "fahrenheit" named explicitly, which is the same idiom the
            // cylinder-head rows use and keeps the pilot's G1000 choice working.
            Units = "number",
            UpdateFrequency = UpdateFrequency.Continuous,
            IsAnnounced = true,
            RenderAsReadOnlyStatus = true,
            ExcludeFromMonitorManager = true,
            Format = "F0"
        };

        v["DA40_XLS_AFR"] = new SimVarDefinition
        {
            // Composed from the four cylinders the red box captures; it hangs on cylinder 1's
            // variable only because a row needs a real one (OnRequest, so VAR-7 is kept).
            Name = "TB_FF_MIXTURE:1",
            DisplayName = "Air to Fuel Ratio",
            Type = SimVarType.LVar,
            UpdateFrequency = UpdateFrequency.OnRequest,
            IsAnnounced = false,
            RenderAsReadOnlyStatus = true,
            Format = "F1"
        };

        return v;
    }

    private static readonly List<string> XlsPowerControls = new()
    {
        "DA40_XLS_THROTTLE_SET",
        // The go-around button is on the throttle (CowsDA40Definition.Autopilot.cs).
        "DA40_AP_TOGA",
        "DA40_XLS_PROP_SET",
        "DA40_XLS_MIXTURE_SET"
    };

    // The levers, then the run-up scan in the order the Diamond checklist reads the EIS: what it
    // is making, what it is turning, what it is asking for, what it is burning, oil, mixture.
    private static readonly List<string> XlsPowerDisplay = new()
    {
        "DA40_XLS_THROTTLE_POS",
        "DA40_XLS_PROP_POS",
        "DA40_XLS_MIXTURE_POS",
        "DA40_XLS_MAP",
        "DA40_XLS_RPM",
        "DA40_XLS_TARGET_RPM",
        "DA40_XLS_FUEL_FLOW",
        "DA40_XLS_OIL_PRESSURE",
        "DA40_XLS_OIL_TEMP",
        "DA40_XLS_AFR"
    };

    /// <summary>
    /// The XLS readouts the generic renderer would get wrong. The DISP_ indications are
    /// L:vars, registered Units = "number" (DA40S-3), so it would say "1010 number"; each
    /// names its own unit here, and its band comes from the raw value. Both paths - the panel
    /// row and the hotkeys - come through here.
    /// </summary>
    // NOT static: the oil-temperature case renders through Fahrenheit(), which asks the
    // units layer what the pilot chose on the G1000.
    private bool TryGetXlsPowerDisplayOverride(string varKey, double value, out string displayText)
    {
        switch (varKey)
        {
            // The status rows, and the control keys E reads.
            case "DA40_XLS_THROTTLE_SET" or "DA40_XLS_THROTTLE_POS":
            case PropLeverKey or "DA40_XLS_PROP_POS":
            case MixtureLeverKey or "DA40_XLS_MIXTURE_POS":
                displayText = LeverPositionText(value);
                return true;

            // ⚠️ Never converted from bar: DISP_MAP is the drawn value, already inHg.
            case "DA40_XLS_MAP":
                // "inches", as both altimeters say it: a screen reader spells "inHg" out.
                displayText = FormattableString.Invariant($"{value:F1} inches");
                return true;

            case "DA40_XLS_RPM":
                displayText = DA40InstrumentBands.Annotate(varKey, value, $"{value:F0} rpm");
                return true;

            case "DA40_XLS_OIL_PRESSURE":
                displayText = DA40InstrumentBands.Annotate(varKey, value, $"{value:F0} psi");
                return true;

            case "DA40_XLS_OIL_TEMP":
                // The BAND comes from the raw Fahrenheit, because an arc is a physical span
                // of heat and does not move with the pilot's chosen scale; the FIGURE goes
                // through the units layer, so a pilot on celsius hears celsius.
                displayText = DA40InstrumentBands.Annotate(varKey, value, Fahrenheit(value));
                return true;

            case "DA40_XLS_FUEL_FLOW":
                displayText = DA40InstrumentBands.Annotate(
                    varKey, value, FormattableString.Invariant($"{value:F1} gallons per hour"));
                return true;


            case "DA40_XLS_AFR":
                displayText = AirFuelRatioText(_afr);
                return true;
        }

        displayText = string.Empty;
        return false;
    }

    /// <summary>
    /// The engine's air to fuel ratio, the average of its cylinders. A cylinder getting no fuel has
    /// no ratio (the model divides by its fuel flow), and neither has one not delivered yet.
    /// </summary>
    internal static string AirFuelRatioText(double[] perCylinder)
        => perCylinder.All(r => double.IsFinite(r) && r > 0 && r <= 100)
            ? FormattableString.Invariant($"{perCylinder.Average():F1} to 1")
            : "Not available";

    /// <summary>
    /// The three levers. Throttle goes to the stock axis event (0–16383) because there is
    /// nothing else that moves it; the other two go to their input variables through the
    /// calculator path, uniquified — the same position twice running is a byte-identical
    /// string and the second would be dropped. A typed numeric entry confirms once.
    /// </summary>
    private bool HandleXlsPowerSet(string varKey, double value, SimConnectManager simConnect,
        ScreenReaderAnnouncer announcer)
    {
        double pct = Math.Clamp(value, 0, 100);

        switch (varKey)
        {
            case "DA40_XLS_THROTTLE_SET":
                int axis = (int)Math.Round(pct / 100.0 * ThrottleAxisMax);
                simConnect.ExecuteCalculatorCodeUnique(FormattableString.Invariant($"{axis} (>K:THROTTLE1_SET)"));
                announcer.AnnounceImmediate($"Throttle {pct:0} percent");
                return true;

            case "DA40_XLS_PROP_SET":
                simConnect.ExecuteCalculatorCodeUnique(FormattableString.Invariant($"{LeverPercent(pct)} (>L:INPUT_PROPELLER)"));
                NoteLeverSetByUs(varKey, LeverPercent(pct), DateTime.UtcNow);
                announcer.AnnounceImmediate(PropellerWords(pct));
                return true;

            case "DA40_XLS_MIXTURE_SET":
                EndBestMixtureWalk();
                simConnect.ExecuteCalculatorCodeUnique(MixtureWrite(LeverPercent(pct)));
                NoteLeverSetByUs(varKey, LeverPercent(pct), DateTime.UtcNow);
                announcer.AnnounceImmediate(MixtureWords(pct));
                return true;
        }

        return false;
    }
}
