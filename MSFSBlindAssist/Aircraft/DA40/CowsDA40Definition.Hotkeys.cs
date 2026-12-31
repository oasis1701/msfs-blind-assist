using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.Aircraft.G1000;
using MSFSBlindAssist.Forms.DA40;
using MSFSBlindAssist.Hotkeys;
using MSFSBlindAssist.SimConnect;
using System.Windows.Forms;

namespace MSFSBlindAssist.Aircraft.DA40;

/// <summary>
/// The DA40's output-mode readouts.
///
/// These have to be here because BaseAircraftDefinition implements NONE of them — it does
/// a variable-map lookup and nothing else, so every aircraft answers its own readout keys.
///
/// Everything below answers in the aeroplane's own terms rather than an airliner's:
///   - Flaps read UP / T/O / LDG, the three positions this aeroplane has.
///   - Gear reports FIXED. The DA40 has fixed tricycle gear; saying "gear down" would be
///     technically true and completely useless, and saying nothing would look broken.
///   - Fuel is in US gallons AND litres, because the AFM quotes both and the aeroplane is
///     fuelled in either depending on where you are.
///   - The characteristic-speed keys carry the DA40's V-speeds instead of the Airbus green
///     dot / S / F set, which do not exist here.
///   - The altimeter reads BOTH subscales, because this aeroplane has two and the AFM
///     descent check says "Altimeters (2) SET". Reading only one would hide the other
///     being wrong.
/// </summary>
public partial class CowsDA40Definition
{
    private static readonly string[] FlapDetents = { "UP", "T/O", "LDG" };

    /// <summary>
    /// Which altimeters a Ctrl+B dialog result sets, in inches: <paramref name="setFieldIndex"/>
    /// is -1 for Set all, 0 for the main, 1 for the standby. Each field is read only when it is
    /// written; the units cannot overlap, so magnitude says which was meant (above 100 is
    /// hectopascals). Null when nothing that was asked for parses.
    /// </summary>
    internal static (double? MainInHg, double? StbyInHg)? PlanBaroSet(int setFieldIndex, string? main, string? standby)
    {
        static double? Parse(string? text) =>
            Utils.NumberParsing.TryParseTyped(text, out double v)
                ? Math.Clamp(v > 100 ? v / 33.8639 : v, 28.00, 31.50)
                : null;

        double? m = setFieldIndex is -1 or 0 ? Parse(main) : null;
        double? s = setFieldIndex is -1 or 1 ? Parse(standby) : null;

        // Set all with an unreadable standby: both take the main.
        if (setFieldIndex == -1 && m.HasValue && !s.HasValue) s = m;
        if (setFieldIndex is -1 or 0 && !m.HasValue) return null;
        if (setFieldIndex == 1 && !s.HasValue) return null;
        return (m, s);
    }

    /// <summary>
    /// Input mode + B: SET the altimeters. This aeroplane has two and the AFM descent check is
    /// "Altimeters (2) ... SET", so one window has both: each can be set alone, or both together.
    ///
    /// The G1000 subscale is NOT an L:var: it is the stock SimVar, and the aeroplane's own
    /// Logic.xml drives it with `(L:STATE_BARO1) 16 * (>K:KOHLSMAN_SET, Millibars)` — the
    /// UNINDEXED event, in millibars times sixteen. Verified live, including the two ways
    /// that do NOT work: writing `L:KOHLSMAN SETTING HG:1` (a name with a space and a
    /// colon is a stock SimVar, so that just creates a stray L:var nothing reads) and the
    /// indexed `K:2:KOHLSMAN_SET` both left the value untouched.
    ///
    /// The STANDBY one really is an L:var of that shape — `L:KOHLSMAN SETTING HG:2`,
    /// which the model reads back into STATE_BARO2 — so it is written as one. The two
    /// altimeters genuinely take different transports.
    /// </summary>
    private bool HandleDA40BaroSet(SimConnectManager simConnect, ScreenReaderAnnouncer announcer,
        Form? parentForm)
    {
        if (!simConnect.IsConnected)
        {
            announcer.AnnounceImmediate("Not connected to simulator.");
            return true;
        }

        // Two fields, one per altimeter, so a pilot can set them apart deliberately (a QFE
        // standby against a QNH main) and correct one without overwriting the other.
        //
        // Both are pre-filled with what the instrument currently reads, in INCHES to two
        // decimals, so opening the dialog is also how you READ them side by side - and the
        // box is selected on focus, so overtyping replaces rather than appends.
        string SeedOf(string key) =>
            ReadNow(simConnect, key) is double v && v > 0
                ? v.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)
                : "";

        var dialog = new Forms.ValueInputForm(
            "Set Altimeters",
            "Main altimeter setting",
            "948 to 1066 hectopascals, or 28.00 to 31.50 inches",
            announcer,
            ValidateBaroEntry,
            new List<Forms.ValueInputForm.ExtraFieldDef>
            {
                new()
                {
                    Label = "Standby altimeter setting",
                    InitialValue = SeedOf("DA40_STBY_ALTIMETER_SET"),
                    Validator = ValidateBaroEntry
                }
            });

        dialog.InitialValue = SeedOf("DA40_G1000_BARO");

        if (dialog.ShowDialog(parentForm) != DialogResult.OK || !dialog.IsValidInput) return true;

        // Write only what the pilot asked for: SetFieldIndex says which Set was pressed (-1 all,
        // 0 main, 1 standby), and each field is parsed only when it is being written, so an
        // empty main box never stops the standby's own Set.
        var plan = PlanBaroSet(dialog.SetFieldIndex, dialog.InputValue,
            dialog.ExtraValues.Count > 0 ? dialog.ExtraValues[0] : null);
        if (plan is null) return true;
        bool doMain = plan.Value.MainInHg.HasValue;
        bool doStby = plan.Value.StbyInHg.HasValue;
        double mainInHg = plan.Value.MainInHg ?? plan.Value.StbyInHg!.Value;
        double stbyInHg = plan.Value.StbyInHg ?? mainInHg;

        // Two different transports: see this method's summary.
        if (doMain) WriteMainBaro(simConnect, mainInHg);
        if (doStby) SetStandbyBaro(simConnect, stbyInHg);
        MarkBaroSetByUs();

        // Say them SEPARATELY when they differ, and as one phrase when they do not. A pilot
        // who deliberately set them apart needs to hear that it took; one who set them the
        // same does not need the same number read twice. A single-altimeter set names that
        // altimeter, because saying "both" over one write would be a lie.
        announcer.AnnounceImmediate(
            doMain && doStby ? BaroSetPhrase(mainInHg, stbyInHg)
            : doMain ? MainBaroSetPhrase(mainInHg)
                     : $"Standby altimeter set, {BaroBothUnits(stbyInHg)}");
        return true;
    }

    /// <summary>The G1000 subscale's own transport (see <see cref="HandleDA40BaroSet"/>).</summary>
    private static void WriteMainBaro(SimConnectManager simConnect, double inHg) =>
        simConnect.ExecuteCalculatorCodeUnique(string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"{inHg * 33.8639 * 16:0.###} (>K:KOHLSMAN_SET)"));

    private static string MainBaroSetPhrase(double inHg) => $"Main altimeter set, {BaroBothUnits(inHg)}";

    /// <summary>The G1000 window's altimeter line: Ctrl+B's main altimeter alone.</summary>
    void G1000.IG1000DisplayOwner.SetMainAltimeter(double inHg, SimConnectManager sim, ScreenReaderAnnouncer announcer)
    {
        WriteMainBaro(sim, inHg);
        MarkBaroSetByUs();
        announcer.AnnounceImmediate(MainBaroSetPhrase(inHg));
    }

    /// <summary>
    /// One setting in both units, the app-wide spelling. Shared so a single-altimeter set
    /// and a both-altimeter set can never drift into two renderings of one number.
    /// </summary>
    internal static string BaroBothUnits(double inHg) =>
        FormattableString.Invariant($"{inHg * 33.8639:0} hectopascals, {inHg:0.00} inches");

    /// <summary>
    /// What Ctrl+B says once both altimeters are set. Pure so the suite can pin it. Two altimeters
    /// set apart is either deliberate or a mistake, so both readings are spoken, never "both set".
    /// </summary>
    internal static string BaroSetPhrase(double mainInHg, double stbyInHg)
    {
        static string P(double inHg) => BaroBothUnits(inHg);

        // A hundredth of an inch is the knob's own detent, so anything smaller is rounding
        // rather than a real difference.
        if (Math.Abs(mainInHg - stbyInHg) < 0.005)
            return $"Both altimeters set, {P(mainInHg)}";

        return $"Main altimeter {P(mainInHg)}. Standby altimeter {P(stbyInHg)}.";
    }

    internal static (bool isValid, string message) ValidateBaroEntry(string text)
    {
        if (!Utils.NumberParsing.TryParseTyped(text, out double value))
        {
            return (false, "Enter a number.");
        }

        if (value > 100)
        {
            return value is >= 948 and <= 1066
                ? (true, "")
                : (false, "Hectopascals must be between 948 and 1066.");
        }

        return value is >= 28.00 and <= 31.50
            ? (true, "")
            : (false, "Inches must be between 28.00 and 31.50.");
    }

    /// <summary>
    /// What Ctrl+N writes: the radio and frequency of each box the pilot asked to set, in
    /// radio order. <paramref name="setFieldIndex"/> is the dialog's: -1 Set all, 0 NAV 1,
    /// 1 NAV 2. A box that does not read as a NAV frequency is left out. Pure so the suite
    /// can pin it, like <see cref="PlanBaroSet"/>.
    /// </summary>
    internal static List<(int Radio, double Mhz)> PlanNavSet(int setFieldIndex, string? nav1, string? nav2)
    {
        var plan = new List<(int, double)>();
        void Add(int radio, string? text)
        {
            if (Utils.NumberParsing.TryParseTyped(text, out double mhz) && mhz is >= 108.00 and <= 117.95)
                plan.Add((radio, mhz));
        }
        if (setFieldIndex is -1 or 0) Add(1, nav1);
        if (setFieldIndex is -1 or 1) Add(2, nav2);
        return plan;
    }

    /// <summary>
    /// Input mode + N: set the NAV standby frequencies.
    ///
    /// On the aeroplane these are tuned with the G1000's NAV knob, and that stays true —
    /// this is the same convenience Ctrl+B is for the altimeters, not a replacement for
    /// the bezel. Both radios are in ONE window, the Ctrl+B shape: a box per radio, seeded
    /// with its current standby, Enter or that box's Set writes that radio alone, and
    /// Set all writes both, in one window as on the PMDG 737 and iFly.
    ///
    /// The window stays open after a Set and carries Swap NAV 1 and Swap NAV 2, the Radios
    /// panel's own swaps, so a standby can be set and made active without leaving it: tune,
    /// then flip, as the G1000 is flown. One window, brought back to the front on a second
    /// Ctrl+N, like Ctrl+P.
    ///
    /// The event is NAV1_STBY_SET_HZ in RAW HERTZ. Verified live, including the two
    /// spellings that do not work: NAV1_STBY_SET with a BCD-ish 11030 left the value at
    /// its previous 113.90, and NAV1_STBY_SET_HZ with a "MHz" unit hint set it to ZERO.
    /// </summary>
    private bool HandleDA40NavRadios(SimConnectManager simConnect, ScreenReaderAnnouncer announcer,
        Form? parentForm)
    {
        if (!simConnect.IsConnected)
        {
            announcer.AnnounceImmediate("Not connected to simulator.");
            return true;
        }

        string SeedOf(string key) =>
            ReadNow(simConnect, key) is double v && v > 0
                ? v.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)
                : "";

        // A swap says "NAV 1 swapped" and the radio's own change speaks the new active
        // frequency, as from the panel; the window's 1.2 s read-back would be a third (CORE-7).
        // No state in the label for the same reason: NVDA reads a focused label's change.
        // Each swap sits beside its own radio's box and Set (Field), so tune-then-flip is one
        // Tab: NAV 1 box, Set, Swap NAV 1, then NAV 2's three, then Set all.
        Forms.ToggleButtonDef Swap(string label, string swapKey, int field) =>
            new(label, () => "", () => HandleRadioSet(swapKey, 1, simConnect, announcer))
            {
                SuppressStateAnnounce = () => true,
                Field = field
            };

        ShowTrackedWindow("DA40_NAV_RADIOS", () =>
        {
            Forms.ValueInputForm? dialog = null;
            dialog = new Forms.ValueInputForm(
                "Set NAV Standby",
                "NAV 1 standby frequency",
                "108.00 to 117.95 megahertz",
                announcer,
                ValidateNavFrequency,
                new List<Forms.ToggleButtonDef>
                {
                    Swap("Swap NAV &1", "DA40_RADIO_NAV1_SWAP", 0),
                    Swap("Swap NAV &2", "DA40_RADIO_NAV2_SWAP", 1)
                },
                _ =>
                {
                    var plan = PlanNavSet(dialog!.SetFieldIndex, dialog.InputValue,
                        dialog.ExtraValues.Count > 0 ? dialog.ExtraValues[0] : null);
                    if (plan.Count == 0) return;
                    foreach (var (radio, mhz) in plan) WriteNavStandby(simConnect, radio, mhz);
                    announcer.AnnounceImmediate(string.Join(", ",
                        plan.Select(p => FormattableString.Invariant($"NAV {p.Radio} standby {p.Mhz:0.00}"))));
                },
                null,
                new List<Forms.ValueInputForm.ExtraFieldDef>
                {
                    new()
                    {
                        Label = "NAV 2 standby frequency",
                        InitialValue = SeedOf("DA40_RADIO_NAV2_SET"),
                        Validator = ValidateNavFrequency
                    }
                });
            dialog.InitialValue = SeedOf("DA40_RADIO_NAV1_SET");
            dialog.ShowCancelButton = false;
            return dialog;
        }, w =>
        {
            if (!w.Visible) { w.Show(parentForm); return; }
            w.BringToFront();
            w.Activate();
            w.TopMost = true;
            w.TopMost = false;
        });
        return true;
    }

    private static (bool isValid, string message) ValidateNavFrequency(string text)
    {
        if (!Utils.NumberParsing.TryParseTyped(text, out double mhz))
        {
            return (false, "Enter a frequency in megahertz.");
        }

        return mhz is >= 108.00 and <= 117.95
            ? (true, "")
            : (false, "NAV frequencies run from 108.00 to 117.95.");
    }

    /// <summary>
    /// One variable, rendered the way the PANELS render it - the pilot's chosen units, the
    /// declared format, and the published arc where the gauge has one - and appended only
    /// if it could be read at all.
    ///
    /// Going through TryGetDisplayOverride rather than formatting here is the whole point:
    /// a hotkey answering "85 celsius" while the panel beside it says "85 degrees celsius,
    /// green" would be a second, worse answer to the same question.
    /// </summary>
    private void Add(List<string> bits, SimConnectManager simConnect, string varKey, string label)
        => AddValue(bits, varKey, ReadNow(simConnect, varKey), label);

    private void AddValue(List<string> bits, string varKey, double? value, string label)
    {
        if (value is null) return;

        string text = TryGetDisplayOverride(varKey, value.Value, out string rendered)
            ? rendered
            : value.Value.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);

        bits.Add(label.Length > 0 ? label + " " + text : text);
    }

    /// <summary>
    /// Output Shift+P, from what the cache holds.
    ///
    /// With the XLS's Lean Assist on, what the pilot leans by comes first (<see cref="LeanReadout"/>, then the exhaust,
    /// which is what climbs until a cylinder peaks): the key is pressed again and again while the lever moves, and each
    /// press cuts off the one before it.
    /// </summary>
    internal string EngineTempsReadout(Func<string, double?> read)
    {
        var bits = new List<string>();
        if (LeanReadout() is { } lean)
        {
            bits.Add(lean);
            AddValue(bits, "DA40_XLS_EGT_HOT", read("DA40_XLS_EGT_HOT"), "hottest exhaust");
            AddValue(bits, "DA40_XLS_CHT_HOT", read("DA40_XLS_CHT_HOT"), "hottest cylinder head");
            AddValue(bits, "DA40_XLS_OIL_TEMP", read("DA40_XLS_OIL_TEMP"), "oil");
            return string.Join(", ", bits) + ".";
        }

        AddValue(bits, "DA40_START_OIL_TEMP", read("DA40_START_OIL_TEMP"), "Oil");
        AddValue(bits, "DA40_XLS_OIL_TEMP", read("DA40_XLS_OIL_TEMP"), "Oil");
        AddValue(bits, "DA40_START_COOLANT_TEMP", read("DA40_START_COOLANT_TEMP"), "coolant");
        AddValue(bits, "DA40_START_GEARBOX_TEMP", read("DA40_START_GEARBOX_TEMP"), "gearbox");
        // The XLS's air-cooled Lycoming: the hottest cylinder head and exhaust,
        // the two temperatures leaning is judged by.
        AddValue(bits, "DA40_XLS_CHT_HOT", read("DA40_XLS_CHT_HOT"), "hottest cylinder head");
        AddValue(bits, "DA40_XLS_EGT_HOT", read("DA40_XLS_EGT_HOT"), "hottest exhaust");
        return bits.Count == 0 ? "Engine temperatures not available yet" : string.Join(", ", bits) + ".";
    }

    private bool HandleDA40Readout(HotkeyAction action, SimConnectManager simConnect,
        ScreenReaderAnnouncer announcer)
    {
        var speeds = DA40Speeds.For(_variant);

        switch (action)
        {
            // ---------- B: both altimeters ----------
            case HotkeyAction.ReadAltimeter:
            {
                // Both subscales, BY KEY. The standby one is the Standby panel's own
                // setting control, which is Continuous - not STATE_BARO2, whose mirror is
                // OnRequest and so reads nothing unless that panel happens to be open.
                double? g1000 = ReadNow(simConnect, "DA40_G1000_BARO");
                double? standby = ReadNow(simConnect, "DA40_STBY_ALTIMETER_SET");

                announcer.AnnounceImmediate(
                    $"Altimeter {BaroPhrase(g1000)}. Standby {BaroPhrase(standby)}.");
                return true;
            }

            // ---------- Output mode + Shift A, H, S, V: the SELECTED values ----------
            //
            // These four are the SELECTED values and nothing else. The registrations name
            // them for it - "Shift+A (FCU Altitude)", "Shift+H (FCU Heading)" - and the
            // CURRENT values already have their own keys in output mode: plain A is
            // altitude MSL, H magnetic heading, S indicated airspeed, V vertical speed.
            // Answering with both put the current value on a key that exists to say what
            // the autopilot is aiming at, and buried the number actually being asked for.
            case HotkeyAction.ReadAltitude:
                announcer.AnnounceImmediate(ComposeSelected(
                    "Selected altitude", ReadNow(simConnect, "DA40_AP_ALT_SET"), "feet"));
                return true;

            case HotkeyAction.ReadHeading:
                announcer.AnnounceImmediate(ComposeSelected(
                    "Heading bug", ReadNow(simConnect, "DA40_AP_HDG_SET"), "degrees"));
                return true;

            case HotkeyAction.ReadSpeed:
                announcer.AnnounceImmediate(ComposeSelected(
                    "Selected airspeed", ReadNow(simConnect, "DA40_AP_IAS_SET"), "knots"));
                return true;

            case HotkeyAction.ReadFCUVerticalSpeedFPA:
                announcer.AnnounceImmediate(ComposeSelected(
                    "Selected vertical speed", ReadNow(simConnect, "DA40_AP_VS_SET"),
                    "feet per minute"));
                return true;

            // ---------- L: flaps ----------
            case HotkeyAction.ReadFlaps:
            {
                double? f = ReadNow(simConnect, "DA40_FLAPS_POSITION");
                if (f is null)
                {
                    announcer.AnnounceImmediate("Flap position not available yet");
                    return true;
                }

                int i = (int)Math.Round(f.Value);
                announcer.AnnounceImmediate(i >= 0 && i < FlapDetents.Length
                    ? $"Flaps {FlapDetents[i]}"
                    : $"Flaps {i}");
                return true;
            }

            // ---------- Shift+G: gear ----------
            case HotkeyAction.ReadGear:
                // Answering honestly beats both silence and a meaningless "gear down".
                announcer.AnnounceImmediate("Fixed gear");
                return true;

            // ---------- F: how much fuel is in the tanks ----------
            //
            // On an airliner F and Shift+F are pounds and kilograms; this aeroplane is fuelled
            // in volume, so the second key answers a different question (DA40A-18): see
            // ReadFuelInfo below.
            case HotkeyAction.ReadFuelQuantity:
            {
                double? leftOpt = ReadNow(simConnect, "DA40_FUEL_MAIN_ACTUAL");
                double? rightOpt = ReadNow(simConnect, "DA40_FUEL_AUX_ACTUAL");
                if (leftOpt is null || rightOpt is null)
                {
                    announcer.AnnounceImmediate("Fuel quantity not available yet");
                    return true;
                }

                double left = leftOpt.Value;
                double right = rightOpt.Value;
                double total = left + right;

                // The NG's tanks are Main and Auxiliary, not left and right — the AFM is
                // explicit about it, and calling them left/right here would mislead.
                string a = IsNG ? "Main" : "Left";
                string b = IsNG ? "Auxiliary" : "Right";

                // THE PILOT'S OWN UNITS, from the G1000's Display Units. The AFM's second
                // unit is kept ONLY while the setting is the default gallons - the AFM
                // quotes both and the aeroplane is fuelled in either - because a pilot who
                // has explicitly chosen litres has already said which one they want.
                string totalText = TryUnitText("gallons", total, "0.0", out string tt)
                    ? tt : FormattableString.Invariant($"{total:0.0} gallons");
                string second = DisplayUnitFuel == "gallons"
                    ? $", {total * LitresPerGallon:0} litres" : "";
                string leftText = TryUnitText("gallons", left, "0.0", out string lt)
                    ? lt : FormattableString.Invariant($"{left:0.0} gallons");
                string rightText = TryUnitText("gallons", right, "0.0", out string rt)
                    ? rt : FormattableString.Invariant($"{right:0.0} gallons");

                announcer.AnnounceImmediate(
                    $"Fuel {totalText}{second}. {a} {leftText}, {b} {rightText}.");
                return true;
            }

            // ---------- Shift+F: how long that fuel lasts ----------
            //
            // The other half of the fuel question, and the half that matters in the air.
            // Endurance is computed from the CURRENT flow rather than a book figure,
            // because that is what the pilot can act on, and it is stated as the assumption
            // it is.
            //
            // ⚠️ IT IS NOT THE G1000's FUEL CALCULATOR AND MUST NOT BE CONFUSED WITH IT.
            // The MFD's Fuel Calculator is a TOTALIZER - a bookkeeping figure the pilot
            // sets with the INC/DEC/RST FUEL softkeys and which then counts down by fuel
            // USED. It reads differently from the tanks on purpose (measured live: tanks
            // 37.2 gallons, calculator 32.2 remaining), and that difference is the point of
            // having both. This key answers the TANKS.
            case HotkeyAction.ReadFuelInfo:
            {
                double? mainOpt = ReadNow(simConnect, "DA40_FUEL_MAIN_ACTUAL");
                double? auxOpt = ReadNow(simConnect, "DA40_FUEL_AUX_ACTUAL");
                double? flowOpt = ReadNow(simConnect, FuelFlowKey);

                if (mainOpt is null || auxOpt is null)
                {
                    announcer.AnnounceImmediate("Fuel quantity not available yet");
                    return true;
                }

                double onBoard = mainOpt.Value + auxOpt.Value;
                var fuelBits = new List<string>();

                double flow = flowOpt ?? 0;
                fuelBits.Add(TryUnitText("gallons per hour", flow, "0.0", out string ft)
                    ? "Flow " + ft : FormattableString.Invariant($"Flow {flow:0.0} gallons per hour"));

                if (flow >= 0.1)
                {
                    double hours = onBoard / flow;
                    int h = (int)hours;
                    int m = (int)Math.Round((hours - h) * 60);
                    if (m == 60) { h++; m = 0; }
                    fuelBits.Add($"Endurance {h} hours {m} minutes at this flow");
                }
                else
                {
                    fuelBits.Add("Engine not burning, no endurance figure");
                }

                // The tank DIFFERENCE is an AFM limit on this aeroplane, and on the NG the
                // fuel moves by itself - burnt from the main, returned through the aux - so
                // it drifts without the pilot doing anything.
                double diff = Math.Abs(mainOpt.Value - auxOpt.Value);
                fuelBits.Add(FormattableString.Invariant($"Tank difference {diff:0.0} of {FuelMaxTankDifferenceGal:0} gallons allowed") +
                             (diff > FuelMaxTankDifferenceGal ? ", OVER the limit" : ""));

                announcer.AnnounceImmediate(string.Join(". ", fuelBits) + ".");
                return true;
            }

            // ---------- P: RPM, and the propeller if there is one ----------
            //
            // The single most-asked number in a piston aeroplane, and it means different
            // things on the two variants. The NG's Austro is a FADEC diesel: there is no
            // propeller lever, the ECU governs the blade angle, and it publishes the RPM it
            // is TARGETING as well as the one the sensor reads - so the pilot can hear the
            // governor working. The XLS has a blue pitch lever and no target.
            case HotkeyAction.ReadEngineRpm:
            {
                var bits = new List<string>();
                Add(bits, simConnect, "DA40_POWER_RPM", "");
                Add(bits, simConnect, "DA40_XLS_RPM", "");

                // ⚠️ THE LEVER BELONGS WITH THE RPM ON THIS AEROPLANE, because it is the ONLY
                // engine control there is. A FADEC diesel has no mixture, no propeller lever
                // and no boost - the single power lever commands LOAD, and the governor picks
                // the RPM from it. So "2100 RPM" alone answers half a question: a pilot needs
                // to know what they asked for as well as what they got, and on a non-monotonic
                // curve (2150 at idle, 1800 at 20 percent, 2300 at full) the two cannot be
                // inferred from each other in either direction.
                double? lever = ReadNow(simConnect, "DA40_POWER_LEVER_SET");
                if (lever is not null) bits.Add($"lever {lever.Value:0} percent");

                if (IsNG)
                {
                    // Only worth saying when it DIFFERS - a target equal to the reading is
                    // the governor doing its job and needs no words.
                    double? target = ReadNow(simConnect, "DA40_POWER_TARGET_RPM");
                    double? actual = ReadNow(simConnect, "DA40_POWER_RPM");
                    if (target is not null && actual is not null &&
                        Math.Abs(target.Value - actual.Value) >= 25)
                    {
                        bits.Add($"governor targeting {target.Value:0} rpm");
                    }
                }
                else
                {
                    // The XLS has a blue pitch lever, and its position IS the RPM request:
                    // the governor target runs linearly from the lever's coarse stop to its
                    // fine stop. The lever is the half of the answer the tachometer omits.
                    double? prop = ReadNow(simConnect, "DA40_XLS_PROP_SET");
                    if (prop is not null) bits.Add($"prop lever {prop.Value:0} percent");
                }

                announcer.AnnounceImmediate(bits.Count == 0
                    ? "RPM not available yet"
                    : string.Join(", ", bits) + ".");
                return true;
            }

            // ---------- E: how much power the engine is making ----------
            //
            // On the NG this is LOAD PERCENT and the power lever position, because that is
            // what an Austro has - no manifold pressure gauge, no mixture, one lever. On a
            // carburetted or injected piston it would be manifold pressure and mixture,
            // which is why the ACTION is called ReadEnginePower rather than ReadLoad: the
            // question is the same on every aeroplane and only the answer changes.
            case HotkeyAction.ReadEnginePower:
            {
                var bits = new List<string>();
                Add(bits, simConnect, "DA40_POWER_LOAD", "Load");
                // On the XLS, power is manifold pressure and RPM - the two numbers every
                // Lycoming cruise table is written in. The fuel flow is Shift+F's alone.
                Add(bits, simConnect, "DA40_XLS_MAP", "Manifold pressure");
                Add(bits, simConnect, "DA40_XLS_RPM", "");

                if (IsNG) Add(bits, simConnect, "DA40_POWER_LEVER_SET", "power lever");
                else
                {
                    Add(bits, simConnect, "DA40_XLS_THROTTLE_SET", "throttle");
                    Add(bits, simConnect, "DA40_XLS_MIXTURE_SET", "mixture");
                }

                announcer.AnnounceImmediate(bits.Count == 0
                    ? "Engine power not available yet"
                    : string.Join(", ", bits) + ".");
                return true;
            }

            // ---------- Shift+P: the engine's temperatures ----------
            //
            // Beside P (RPM) and E (power). O reads the OUTSIDE air temperature. The Austro is
            // liquid-cooled and geared, so it has coolant and gearbox temperatures that no
            // air-cooled Lycoming has - and on a diesel the coolant temperature is the one
            // that limits climb power on a hot day.
            case HotkeyAction.ReadEngineTemps:
                announcer.AnnounceImmediate(EngineTempsReadout(key => ReadNow(simConnect, key)));
                return true;

            // ---------- Alt+E: the CAS messages and the engine ----------
            //
            // The E/WD key, and an E/WD is the engine gauges and the messages on one screen: here
            // the G1000's CAS window, from the CAS watcher's last scrape, and the EIS strip. Alt+S,
            // the system display's key, opens the MFD on its Engine page (MfdPageFor).
            case HotkeyAction.ReadDisplayUpperECAM:
                ShowCasWindow(simConnect, announcer);
                return true;

            // ---------- Alt+I: the standby instruments ----------
            //
            // The ISIS key, and on this aeroplane it is not a stand-in for anything: the
            // DA40 really does carry a standby airspeed indicator, altimeter, attitude gyro
            // and compass, and the AFM's own descent check is "Altimeters (2) SET". A
            // reversion to standbys is the one moment a pilot needs all four at once and
            // has no G1000 to read them from.
            case HotkeyAction.ReadDisplayISIS:
                announcer.AnnounceImmediate(StandbyInstrumentsReadout(key => ReadNow(simConnect, key)));
                return true;

            // ---------- X: squawk ----------
            case HotkeyAction.ReadSquawkCode:
            {
                double? code = ReadNow(simConnect, "DA40_XPDR_CODE");
                double? mode = ReadNow(simConnect, "DA40_XPDR_MODE");
                if (code is null)
                {
                    announcer.AnnounceImmediate("Squawk not available yet");
                    return true;
                }

                string modeText = mode switch
                {
                    0 => "off",
                    1 => "standby",
                    2 => "test",
                    3 => "on",
                    4 => "altitude reporting",
                    _ => "unknown mode"
                };
                announcer.AnnounceImmediate($"Squawk {code.Value:0000}, {modeText}");
                return true;
            }

            // ---------- D, Shift+D and Ctrl+W: destination, top of descent, waypoint ----------
            // Answered from the standing once-a-second GPS frame, so they are instant and cost no
            // round trip - and the SAME data drives the automatic passing call, so the key and
            // the call can never disagree about which waypoint is active.
            case HotkeyAction.ReadDistanceToDest:
                announcer.AnnounceImmediate(ComposeDestinationReadout());
                return true;

            case HotkeyAction.ReadDistanceToTOD:
                announcer.AnnounceImmediate(ComposeTopOfDescentReadout(simConnect));
                return true;

            case HotkeyAction.ReadNDWaypoint:
                _ = Waypoints.SayWaypointAsync(announcer);   // reads the plan first, some 12 ms
                return true;

            case HotkeyAction.ReadNavPath:
                _ = G1000PathReadout.SayAsync(simConnect.ReadG1000PathAsync, announcer, DistanceText);
                return true;

            // W in pounds and Shift+W in kilograms, each with the centre of gravity: the
            // convention every other aircraft keeps on these two keys.
            case HotkeyAction.ReadWaypointInfo:
                announcer.AnnounceImmediate(GrossWeightReadout(ReadNow(simConnect, "DA40_GROSS_WEIGHT"),
                    ReadNow(simConnect, "DA40_PAYLOAD_CG"), IsNG ? 2888 : 2646, kilograms: false));
                return true;

            case HotkeyAction.ReadGrossWeightKg:
                announcer.AnnounceImmediate(GrossWeightReadout(ReadNow(simConnect, "DA40_GROSS_WEIGHT"),
                    ReadNow(simConnect, "DA40_PAYLOAD_CG"), IsNG ? 2888 : 2646, kilograms: true));
                return true;

            // ---------- Characteristic speeds ----------
            // The Airbus set (green dot / S / F / VLS) does not exist on a DA40, so these
            // keys carry the speeds this aeroplane actually flies, off its airspeed tape, each on one key only.
            case HotkeyAction.ReadSpeedGD: return SaySpeeds(action, simConnect, announcer);
            case HotkeyAction.ReadSpeedS: return SaySpeeds(action, simConnect, announcer);
            case HotkeyAction.ReadSpeedF: return SaySpeeds(action, simConnect, announcer);
            case HotkeyAction.ReadSpeedVLS: return SaySpeeds(action, simConnect, announcer);
            case HotkeyAction.ReadSpeedVS: return SaySpeeds(action, simConnect, announcer);

            case HotkeyAction.ReadSpeedVFE:
                _speedKeyPresses++;   // an earlier speed key still waiting for the PFD stays quiet
                announcer.AnnounceImmediate(speeds.FlapLimitWords(ReadNow(simConnect, "DA40_FLAPS_POSITION")));
                return true;
        }

        return false;
    }

    /// <summary>How long a speed key waits for the PFD, which answers in some 20 ms, before it says the manual's.</summary>
    private const int SpeedTapeWaitMs = 1000;

    private int _speedKeyPresses;

    private bool SaySpeeds(HotkeyAction action, SimConnectManager simConnect, ScreenReaderAnnouncer announcer)
    {
        _ = SaySpeedsAsync(action, ReadNow(simConnect, "DA40_GROSS_WEIGHT"), announcer);
        return true;
    }

    /// <summary>Shift+1 to Shift+5 (<see cref="DA40SpeedWords"/>), the tape read as the key is pressed. Of two presses the
    /// later one speaks.</summary>
    private async Task SaySpeedsAsync(HotkeyAction action, double? weightLb, ScreenReaderAnnouncer announcer)
    {
        try
        {
            int press = ++_speedKeyPresses;
            G1000SpeedTape? tape = null;
            if (DA40SpeedWords.ReadsTheTape(action))
            {
                var read = InvokeOnCasClientAsync(G1000SpeedTape.Expression);
                if (await Task.WhenAny(read, Task.Delay(SpeedTapeWaitMs)) == read) tape = G1000SpeedTape.Parse(await read);
                if (press != _speedKeyPresses) return;
            }
            announcer.AnnounceImmediate(DA40SpeedWords.Compose(action, DA40Speeds.For(_variant), tape, weightLb));
        }
        catch (Exception ex) { Utils.Logging.Log.Debug("DA40", $"Speed readout: {ex.Message}"); }
    }

    /// <summary>
    /// What Alt+I says: the four standby instruments, from <paramref name="read"/> (the cache, by
    /// variable key).
    /// </summary>
    internal string StandbyInstrumentsReadout(Func<string, double?> read)
    {
        var bits = new List<string>();

        // Each from the standby's own needle, never the G1000's figure (AIRSPEED INDICATED,
        // INDICATED ALTITUDE): the two disagreeing is what the standbys are carried for.
        AddValue(bits, "DA40_STBY_AIRSPEED", read("DA40_STBY_AIRSPEED"), "Standby airspeed");
        AddValue(bits, "DA40_STBY_ALTITUDE", read("DA40_STBY_ALTITUDE"), "altitude");
        AddValue(bits, "DA40_STBY_COMPASS", read("DA40_STBY_COMPASS"), "compass");

        if (read("DA40_STBY_GYRO_PITCH") is double pitchIndicator && read("DA40_STBY_GYRO_BANK") is double bankIndicator)
        {
            // ⚠️ Pitch is nose-up positive, bank LEFT-positive, like PLANE BANK DEGREES.
            double pitch = StandbyHorizonDegrees("DA40_STBY_GYRO_PITCH", pitchIndicator);
            double bank = StandbyHorizonDegrees("DA40_STBY_GYRO_BANK", bankIndicator);
            // Under a degree is level, and level has no number beside it ("1 degrees bank level" was
            // said at 0.6, 2026-12-30).
            static string Degrees(double d) => Math.Round(Math.Abs(d)) == 1 ? "1 degree" : $"{Math.Abs(d):0} degrees";
            bits.Add("attitude " + (Math.Abs(pitch) < 1 ? "nose level" : $"{Degrees(pitch)} nose {(pitch > 0 ? "up" : "down")}")
                     + ", " + (Math.Abs(bank) < 1 ? "wings level" : $"{Degrees(bank)} bank {(bank > 0 ? "left" : "right")}"));
        }

        // Caged or toppled, the horizon is not showing the aeroplane's attitude.
        if (read("DA40_STBY_GYRO_CAGED") is > 0.5) bits.Add("gyro CAGED");
        // 1 or -1, by the way it went over.
        if (read("DA40_STBY_GYRO_TOPPLE") is > 0.5 or < -0.5) bits.Add("gyro TOPPLED");

        return bits.Count == 0 ? "Standby instruments not available yet" : string.Join(", ", bits) + ".";
    }

    /// <summary>
    /// An altimeter setting, LEADING with the unit the pilot set on the G1000.
    ///
    /// Both are still given, because this aeroplane has two altimeters and a pilot
    /// cross-checking a controller's QNH against a chart's field elevation wants whichever
    /// one is in front of them. But the order is not cosmetic: outside North America every
    /// clearance comes in hectopascals, and hearing inches first means doing the conversion
    /// in your head on every descent. The G1000's own setting (PFD Opt, ALT Units) says
    /// which the pilot is working in, so that is the one that comes first.
    /// </summary>
    private string BaroPhrase(double? inHg)
    {
        if (inHg is null) return "not available yet";

        string hpa = $"{inHg.Value * 33.8639:0} hectopascals";
        string inches = FormattableString.Invariant($"{inHg.Value:0.00} inches");
        return PressureInHectopascals ? $"{hpa}, {inches}" : $"{inches}, {hpa}";
    }

    /// <summary>
    /// Reads a variable straight from the cache. Readout hotkeys must answer immediately -
    /// a hotkey that silently queues a request and says nothing looks exactly like a
    /// broken key.
    ///
    /// The argument is an MSFSBA VARIABLE KEY, never a SimVar name (DA40S-1). It returns null
    /// rather than 0 for a miss: a missing reading and a genuine zero are different facts, and
    /// only the caller knows how to say which it has.
    /// </summary>
    private static double? ReadNow(SimConnectManager simConnect, string key)
        => simConnect.GetCachedVariableValue(key);

    /// <summary>
    /// One selected value, or an honest statement that it could not be read - never a
    /// zero standing in for a number the cache did not have.
    /// </summary>
    private static string ComposeSelected(string label, double? value, string unit)
    {
        if (value is null) return label + " not available.";

        return label + " " + Math.Round(value.Value).ToString("N0",
            System.Globalization.CultureInfo.InvariantCulture) + " " + unit + ".";
    }

    /// <summary>
    /// W and Shift+W: the gross weight and the maximum in one unit, with the centre of
    /// gravity. A CG the cache does not have yet is left out, never spoken as zero.
    /// </summary>
    internal static string GrossWeightReadout(double? lb, double? cgPercent, double maxLb, bool kilograms)
    {
        if (lb is null) return "Gross weight not available yet";

        double factor = kilograms ? KgPerLb : 1.0;
        string unit = kilograms ? "kilograms" : "pounds";
        string cg = cgPercent is null ? "" : CgMacPhrase(cgPercent.Value);

        return FormattableString.Invariant(
            $"Gross weight {lb.Value * factor:0} {unit}{cg}. Maximum {maxLb * factor:0} {unit}.");
    }

    /// <summary>
    /// The Alt+E window, opened once and re-shown thereafter, so a pilot pressing the key
    /// twice gets the window they already have rather than a stack of them.
    /// </summary>
    private CowsDA40CasForm? _casWindow;

    private void ShowCasWindow(SimConnectManager simConnect, ScreenReaderAnnouncer announcer)
    {
        if (_casWindow == null || _casWindow.IsDisposed)
        {
            _casWindow = new CowsDA40CasForm(Cas.CurrentLines, () => EngineGlanceRows(simConnect),
                () => Cas.Unacknowledged, () => _ = AcknowledgeCasAsync(simConnect, announcer));
            _casWindow.FormClosed += (_, _) => _casWindow = null;
        }

        // Not owned by BA's main window: owned, it comes up over BA rather than over the sim.
        _casWindow.ShowForm();
    }

    /// <summary>
    /// The window's Acknowledge button. The one G1000 softkey with a second control (DA40-22's exception, the user's
    /// decision, 2026-12-30): a pilot reading the warnings looks for the acknowledge beside them, where the C680 has it.
    /// It presses the softkey itself, and the answer is spoken: nothing else tells that it worked.
    /// </summary>
    private async System.Threading.Tasks.Task AcknowledgeCasAsync(SimConnectManager simConnect, ScreenReaderAnnouncer announcer)
    {
        string answer = await Cas.AcknowledgeAsync(
            () => simConnect.ExecuteCalculatorCodeUnique("1 (>H:AS1000_PFD_SOFTKEYS_12)"));
        _casWindow?.RefreshRows();
        announcer.AnnounceImmediate(answer);
    }

    /// <summary>
    /// Closes the Alt+E window. Called when the aircraft is switched away: the window reads
    /// through THIS definition, so left open it would keep refreshing against an aircraft that
    /// is no longer loaded and show nothing, or the other DA40 variant's empty keys.
    /// </summary>
    private void CloseCasWindow()
    {
        var f = _casWindow;
        _casWindow = null;
        try { if (f != null && !f.IsDisposed) f.Close(); } catch { /* teardown must not throw */ }
    }

    /// <summary>
    /// The engine at a glance, one row per reading, from the SAME keys and the SAME display
    /// overrides as the panels, so the two can never disagree, and every gauge with a
    /// published arc reports its arc, because the arc IS the reading a sighted pilot
    /// takes.
    ///
    /// Both variants' keys are listed and the missing ones simply do not add a row, so one list
    /// serves the Austro and the Lycoming.
    /// </summary>
    internal List<string> EngineGlanceRows(SimConnectManager simConnect)
    {
        var rows = new List<string>();

        Add(rows, simConnect, "DA40_POWER_LOAD", "Load");
        Add(rows, simConnect, "DA40_XLS_MAP", "Manifold pressure");
        Add(rows, simConnect, "DA40_POWER_RPM", "");
        Add(rows, simConnect, "DA40_XLS_RPM", "");
        Add(rows, simConnect, "DA40_START_OIL_PRESSURE", "Oil pressure");
        Add(rows, simConnect, "DA40_XLS_OIL_PRESSURE", "Oil pressure");
        Add(rows, simConnect, "DA40_START_OIL_TEMP", "Oil");
        Add(rows, simConnect, "DA40_XLS_OIL_TEMP", "Oil");
        Add(rows, simConnect, "DA40_START_COOLANT_TEMP", "Coolant");
        Add(rows, simConnect, "DA40_START_GEARBOX_TEMP", "Gearbox");
        Add(rows, simConnect, "DA40_POWER_FUEL_FLOW", "Fuel flow");
        Add(rows, simConnect, "DA40_XLS_FUEL_FLOW", "Fuel flow");
        Add(rows, simConnect, "DA40_ELEC_BUS_MAIN_VOLT", "Bus");
        Add(rows, simConnect, "DA40_ELEC_DISP_AMPS", "Amps");

        return rows;
    }
}
