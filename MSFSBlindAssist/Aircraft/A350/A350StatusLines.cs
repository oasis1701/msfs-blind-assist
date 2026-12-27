using System.Globalization;

namespace MSFSBlindAssist.Aircraft.A350;

/// <summary>A status line on the panel of the row <see cref="Beside"/>: a variable read as the A380 reads it.</summary>
/// <param name="Unit">A stock sim variable's unit; null for an L:var.</param>
public sealed record A350StatusLine(string Key, string Beside, string Var, string Name, Func<double, string> Format, string? Unit = null)
{
    /// <summary>The other L:vars the line is made of, streamed silently; <see cref="Compose"/> gets their values, in this order.</summary>
    public IReadOnlyList<string> With { get; init; } = Array.Empty<string>();

    /// <summary>The line from its own value and <see cref="With"/>'s, instead of <see cref="Format"/>.</summary>
    public Func<double, IReadOnlyList<double>, string>? Compose { get; init; }
}

/// <summary>
/// What a nudge or a lever did, as the A380 reads it, shown beside the control on its panel and never spoken (a sighted
/// pilot reads these off the SD, which tells nobody anything on its own). The rudder trim is
/// <c>RUDDER_TRIM_ACTUAL_ANGLE</c>, negative nose left (live: a left nudge read -0.25); the speed brake handle
/// <c>INI_SPOILERS_HANDLE_POSITION</c>, 0 to 1; the pitch trim the stock <c>ELEVATOR TRIM POSITION</c>, which follows
/// the A350's own (<c>ELEV_TRIM_RATIO</c> 0.4 read <c>ELEVATOR TRIM PCT</c> 40, live), positive nose up. Pure.
/// </summary>
public static class A350StatusLines
{
    public static readonly IReadOnlyList<A350StatusLine> All = new[]
    {
        // Also said as it moves (A350RudderTrimCallout, its Ctrl+M row this line's).
        new A350StatusLine(A350RudderTrimCallout.Key, "A350_RUDDER_TRIM_RESET", "RUDDER_TRIM_ACTUAL_ANGLE", "Rudder trim", RudderTrim),
        new A350StatusLine("A350_STAT_SPEED_BRAKE", "A350_FCTL_SPD_BRK_LEVER", "INI_SPOILERS_HANDLE_POSITION", "Speed brake handle", Percent),
        new A350StatusLine("A350_STAT_PITCH_TRIM", "A350_PITCH_TRIM_UP", "ELEVATOR TRIM POSITION", "Pitch trim", PitchTrim, "degrees"),
        // The parking brake panel's accumulator gauges: each needle sweeps its INI_ACCU_*_PRESSURE_PERCENT, 0 to 1 of the
        // dial (the model's animation reads it times 100).
        new A350StatusLine("A350_STAT_ACCU_GREEN", "A350_PARK_BRK_ACCU_REINFLATE", "INI_ACCU_GREEN_PRESSURE_PERCENT",
            "Green brake accumulator pressure", Percent),
        new A350StatusLine("A350_STAT_ACCU_YELLOW", "A350_PARK_BRK_ACCU_REINFLATE", "INI_ACCU_YELLOW_PRESSURE_PERCENT",
            "Yellow brake accumulator pressure", Percent),
        // Each IR's alignment beside its pushbutton, as the A380 shows its ADIRUs' (parity task 8; the call-out is
        // A350IrsAlignment's). The time left, INI_IRSn_TIME_REMAIN, counts seconds (live 2026-11-03: 294 at NAV, all three
        // aligned together at 0 about five minutes on); the E/WD's memo says it ("IR IN ALIGN 6 MN"), which the ECAM reads.
        new A350StatusLine("A350_STAT_IR1_ALIGNED", "A350_IRS_IR_1", "INI_IRS1_ALIGNED", "IR 1 alignment", Alignment),
        new A350StatusLine("A350_STAT_IR2_ALIGNED", "A350_IRS_IR_2", "INI_IRS2_ALIGNED", "IR 2 alignment", Alignment),
        new A350StatusLine("A350_STAT_IR3_ALIGNED", "A350_IRS_IR_3", "INI_IRS3_ALIGNED", "IR 3 alignment", Alignment),
        // The printer's paper: out of the printer until torn off (INI_PRINTER_PAPER_OUT_PERCENT 50 after a print, 0 once torn), then
        // beside the seat until put away (INI_PRINTER_SIDE_PAPER_VIS 1 to 4 picks where, 0 none; live 2026-10-30).
        new A350StatusLine("A350_STAT_PRINTER_PAPER", "A350_PRINTER_PAPER_PED", "INI_PRINTER_PAPER_OUT_PERCENT", "Paper at the printer", PrinterPaper),
        new A350StatusLine("A350_STAT_TORN_PAPER", "A350_PRINTER_PAPER_SIDE_1_CS", "INI_PRINTER_SIDE_PAPER_VIS", "Torn paper", TornPaper),
        // Each seat's place along its travel, 0 to 100 (0 fully back, 100 fully forward; 0 fully down, 100 fully up).
        new A350StatusLine("A350_STAT_SEAT_CPT_FORE_AFT", "A350_SEAT_CPT_BACK", "INI_SEAT_CPT_BKFWD_ANIMATION", "Captain seat forward by", WholePercent),
        new A350StatusLine("A350_STAT_SEAT_CPT_HEIGHT", "A350_SEAT_CPT_DOWN", "INI_SEAT_CPT_UPDOWN_ANIMATION", "Captain seat height", WholePercent),
        new A350StatusLine("A350_STAT_SEAT_FO_FORE_AFT", "A350_SEAT_FO_BACK", "INI_SEAT_FO_BKFWD_ANIMATION", "First officer seat forward by", WholePercent),
        new A350StatusLine("A350_STAT_SEAT_FO_HEIGHT", "A350_SEAT_FO_DOWN", "INI_SEAT_FO_UPDOWN_ANIMATION", "First officer seat height", WholePercent),
        // Each chrono's time beside its key: the ND draws it as two bare numbers, minutes and seconds or hours and minutes,
        // which read alike; the aircraft keeps each in seconds, 0 once reset (live 2026-11-03).
        new A350StatusLine("A350_STAT_CHRONO_CPT", "A350_FCU_CHRONO_LEFT", "INI_CPT_CHRONO", "Captain chrono time", ChronoTime),
        new A350StatusLine("A350_STAT_CHRONO_FO", "A350_FCU_CHRONO_RIGHT", "INI_FO_CHRONO", "First officer chrono time", ChronoTime),
        // The sight gauge under each cowling (the model's ENG1_OIL_INDICATOR animation reads it).
        new A350StatusLine("A350_STAT_ENG1_OIL", "A350_EXT_COWL_LEFT", "INI_ENG1_OIL_QUANTITY", "Left engine oil level", Quarts),
        new A350StatusLine("A350_STAT_ENG2_OIL", "A350_EXT_COWL_RIGHT", "INI_ENG2_OIL_QUANTITY", "Right engine oil level", Quarts),
        // The refuel panel (2.0.0): the mode the module runs, a second after the selector rests on a position, and the tanks, the two center
        // ones together. The preselected quantity is in no variable: read from the panel's own display (IniBuildsA350Definition.Refuel.cs).
        new A350StatusLine("A350_STAT_REFUEL_DOOR", RefuelMode, "INI_Refuel_Door", "Door of the refuel panel", v => v >= 0.5 ? "Open" : "Closed"),
        new A350StatusLine("A350_STAT_REFUEL_MODE", RefuelMode, "INI_CURRENT_REFUEL_MODE", "Refueling mode in force", RefuelOperation),
        new A350StatusLine("A350_STAT_REFUEL_IN_PROGRESS", RefuelMode, "INI_REFUEL_IN_PROGRESS", "Refueling",
            v => v >= 0.5 ? "In progress" : "Not in progress"),
        new A350StatusLine("A350_STAT_REFUEL_PRESELECTED", RefuelMode, "INI_REFUEL_PANEL_PRESELECT_SW", "Preselected quantity",
            _ => Display.A350DisplayStatus.NotAvailableYet),
        Fuel("A350_STAT_REFUEL_LEFT", "INI_FUEL_WEIGHT_LEFT_INNER", "Left wing fuel"),
        Fuel("A350_STAT_REFUEL_CENTER", "INI_FUEL_WEIGHT_CENTER", "Center fuel", andTank: "INI_FUEL_WEIGHT_CENTER2"),
        Fuel("A350_STAT_REFUEL_RIGHT", "INI_FUEL_WEIGHT_RIGHT_INNER", "Right wing fuel"),
        Fuel("A350_STAT_REFUEL_TOTAL", "FUEL TOTAL QUANTITY WEIGHT", "Total fuel", unit: "kilograms"),
    };

    /// <summary>The refuel panel's mode selector, the row its lines stand beside.</summary>
    private const string RefuelMode = "A350_FUEL_PANEL_MODE_SELECT";

    /// <summary>The aircraft's unit setting: 1 kilograms, else pounds (the module asks it before each weight its displays draw).</summary>
    public const string MetricVar = "INI_IS_METRIC";

    /// <summary>A fuel weight, kilograms in its variables, with any other tank counted with it, in the aircraft's unit.</summary>
    private static A350StatusLine Fuel(string key, string var, string name, string? andTank = null, string? unit = null) =>
        new(key, RefuelMode, var, name, kg => Weight(kg, metric: true), unit)
        {
            With = andTank is null ? new[] { MetricVar } : new[] { MetricVar, andTank },
            Compose = (kg, with) => Weight(kg + with.Skip(1).Sum(), metric: Math.Abs(with[0] - 1) < 0.5),
        };

    /// <summary>A weight in the aircraft's unit, whole: "12346 kilograms", "2205 pounds".</summary>
    public static string Weight(double kilograms, bool metric) =>
        Math.Round(metric ? kilograms : kilograms * A350Hotkeys.PoundsPerKilogram, MidpointRounding.AwayFromZero)
            .ToString("0", CultureInfo.InvariantCulture) + (metric ? " kilograms" : " pounds");

    /// <summary>The refueling the module runs (<c>RefuelManager</c>'s operation), in the refuel panel's own placard words.</summary>
    public static string RefuelOperation(double operation) => Math.Round(operation) switch
    {
        0 => "Off",
        1 => "Auto refuel",
        2 => "Manual refuel",
        3 => "Defuel",
        var other => "Mode " + other.ToString("0", CultureInfo.InvariantCulture),
    };

    /// <summary>A chrono's seconds in the A380's words, whole seconds as the ND shows them: "Reset", "29 seconds", "1 minute 3
    /// seconds", "1 hour 2 minutes 5 seconds".</summary>
    public static string ChronoTime(double seconds)
    {
        int total = (int)Math.Floor(seconds);
        if (total <= 0) return "Reset";
        int h = total / 3600, m = total / 60 % 60, s = total % 60;
        static string Of(int n, string unit) => $"{n} {unit}{(n == 1 ? "" : "s")}";
        return h > 0 ? $"{Of(h, "hour")} {Of(m, "minute")} {Of(s, "second")}"
            : m > 0 ? $"{Of(m, "minute")} {Of(s, "second")}" : Of(s, "second");
    }

    /// <summary>A travel already in percent: "68 percent".</summary>
    public static string WholePercent(double percent) =>
        Math.Round(percent, MidpointRounding.AwayFromZero).ToString("0", CultureInfo.InvariantCulture) + " percent";

    /// <summary>"16.3 quarts", as the SD's oil quantity.</summary>
    public static string Quarts(double quantity) => quantity.ToString("0.0", CultureInfo.InvariantCulture) + " quarts";

    /// <summary>The paper out of the printer: "Hanging out" or "None".</summary>
    public static string PrinterPaper(double percent) => percent > 0 ? "Hanging out" : "None";

    /// <summary>The torn paper: "Beside the seat" or "None".</summary>
    public static string TornPaper(double position) => position > 0 ? "Beside the seat" : "None";

    /// <summary>An IR's alignment flag: "Aligned" or "Not aligned".</summary>
    public static string Alignment(double flag) => flag >= 0.5 ? "Aligned" : "Not aligned";

    /// <summary>A 0 to 1 travel as a whole percent: "37 percent".</summary>
    public static string Percent(double fraction) =>
        Math.Round(fraction * 100, MidpointRounding.AwayFromZero).ToString("0", CultureInfo.InvariantCulture) + " percent";

    /// <summary>"5.5 degrees up" or "1.2 degrees down" (the A380's "Pitch trim (THS)" words).</summary>
    public static string PitchTrim(double degrees) =>
        Math.Abs(degrees).ToString("0.0", CultureInfo.InvariantCulture) + (degrees >= 0 ? " degrees up" : " degrees down");

    /// <summary>"Neutral", or "0.4 degrees left" (the A380's words).</summary>
    public static string RudderTrim(double degrees) =>
        Math.Abs(degrees) < 0.05
            ? "Neutral"
            : Math.Abs(degrees).ToString("0.0", CultureInfo.InvariantCulture) + (degrees < 0 ? " degrees left" : " degrees right");
}
