using System.Globalization;

namespace MSFSBlindAssist.Aircraft.A350;

/// <summary>One of the four ND knobs (a side's mode, a side's range): an encoder in 2.0.0, which steps and takes no position, kept as
/// one selector row with named positions.</summary>
/// <param name="Side">0 the captain's, 1 the first officer's.</param>
public sealed record A350SteppedKnob(string ControlId, string RowKey, bool IsMode, int Side, IReadOnlyDictionary<double, string> Words)
{
    /// <summary>The position names, in position order.</summary>
    public IReadOnlyList<string> Names { get; } = Words.OrderBy(w => w.Key).Select(w => w.Value).ToList();

    public int Positions => Names.Count;

    /// <summary>The side's EFIS availability: the knob moves only while it reads 1.</summary>
    public string AvailableVar => Side == 0 ? "INI_EFIS_L_AVAIL" : "INI_EFIS_R_AVAIL";

    /// <summary>The FMS source selector position (<c>L:INI_FMS_SELECTOR</c>) that holds this side's knob to a short travel: the
    /// captain's with it at 0 (BOTH ON 2), the first officer's at 2 (BOTH ON 1).</summary>
    public int HoldingSource => Side == 0 ? 0 : 2;

    public string HoldingSourceWord => Side == 0 ? "Both on 2" : "Both on 1";

    /// <summary>The last position of the held travel: mode 1 (VOR), range 4 (the fifth zoom position).</summary>
    public int HeldLast => IsMode ? 1 : 4;

    public string SideWord => Side == 0 ? "captain's" : "first officer's";
}

/// <summary>
/// A knob the cockpit turns in steps to named positions (2.0.0: the ND mode and range knobs' <c>_Set</c> no longer takes a position, a
/// value above 0 steps up and anything else down): plans the steps from the read state to a target, one knob to a calculator string,
/// and says where a run that did not get there stopped. Pure: no SimConnect, no clock.
/// </summary>
public static class A350SteppedSelector
{
    /// <summary>The most step events one pick sends, the first steps and every correction together.</summary>
    public const int MaxSteps = 12;

    /// <summary>The knobs by control id (without the <c>AIRLINER_</c> prefix), in the panel's order.</summary>
    private static readonly IReadOnlyList<A350SteppedKnob> Knobs = new[]
    {
        new A350SteppedKnob("EFIS_MODE_LEFT", "A350_EFIS_MODE_LEFT", true, 0, A350PanelLayout.NdModes),
        new A350SteppedKnob("EFIS_RANGE_LEFT", "A350_EFIS_RANGE_LEFT", false, 0, A350PanelLayout.NdRanges),
        new A350SteppedKnob("EFIS_MODE_RIGHT", "A350_EFIS_MODE_RIGHT", true, 1, A350PanelLayout.NdModes),
        new A350SteppedKnob("EFIS_RANGE_RIGHT", "A350_EFIS_RANGE_RIGHT", false, 1, A350PanelLayout.NdRanges),
    };

    /// <summary>The variables a run reads besides the knob's own state: each side's availability and the FMS source selector.</summary>
    public static readonly IReadOnlyList<string> InputVars = new[] { "INI_EFIS_L_AVAIL", "INI_EFIS_R_AVAIL", "INI_FMS_SELECTOR" };

    public const string FmsSourceVar = "INI_FMS_SELECTOR";

    /// <summary>The knob a map control is, by its id (with or without the <c>AIRLINER_</c> prefix); null for any other control.</summary>
    public static A350SteppedKnob? ForControl(string controlId)
    {
        string id = A350PanelLayout.Short(controlId);
        return Knobs.FirstOrDefault(k => k.ControlId == id);
    }

    /// <summary>The knob a panel row is, by its key; null for any other row.</summary>
    public static A350SteppedKnob? ForRow(string rowKey) => Knobs.FirstOrDefault(k => k.RowKey == rowKey);

    /// <summary>The presses from <paramref name="state"/> to <paramref name="target"/>: +1 for each step up, -1 for each step down.
    /// Null when the state is unread, is not one of the knob's <paramref name="positions"/>, or the target is not one: nothing is to be
    /// sent on a guess. Empty when the knob is there already.</summary>
    public static IReadOnlyList<int>? Plan(double? state, int target, int positions)
    {
        if (state is not double read || !double.IsFinite(read))
            return null;
        int at = (int)Math.Round(read);
        if (at < 0 || at >= positions || target < 0 || target >= positions)
            return null;
        int direction = Math.Sign(target - at);
        return Enumerable.Repeat(direction, Math.Abs(target - at)).ToList();
    }

    /// <summary>The calculator string for steps of ONE knob, the cockpit's own <c>_Inc</c> and <c>_Dec</c> events: a mode step and a range
    /// step never share a string (measured: the range moved on with the mode step), and <c>_Set</c> is never used.</summary>
    public static string Rpn(A350Control control, IReadOnlyList<int> steps)
    {
        string baseEvent = control.Event.EndsWith("_Set", StringComparison.Ordinal) ? control.Event[..^"_Set".Length] : control.Event;
        return string.Join(' ', steps.Select(s => string.Create(CultureInfo.InvariantCulture, $"1 (>B:{baseEvent}{(s > 0 ? "_Inc" : "_Dec")})")));
    }

    /// <summary>The last position the knob's travel reaches with the FMS source selector at <paramref name="fmsSource"/>: held to
    /// <see cref="A350SteppedKnob.HeldLast"/> with the selector at the knob's own side, the whole travel otherwise (or unread).</summary>
    public static int LastPosition(A350SteppedKnob knob, double? fmsSource) =>
        fmsSource is double source && Math.Abs(source - knob.HoldingSource) < 0.5 ? knob.HeldLast : knob.Positions - 1;

    /// <summary>What a pick is refused with before any step is sent, or null: the knob's side is not available, or the target lies beyond
    /// the held travel. An availability or a source that reads nothing refuses nothing (the run's read-back bounds it).</summary>
    public static string? Refusal(A350SteppedKnob knob, string rowName, int target, double? available, double? fmsSource)
    {
        if (available is double avail && avail < 0.5)
            return $"{rowName}: the {knob.SideWord} EFIS is not available";
        int last = LastPosition(knob, fmsSource);
        if (target > last && last < knob.Positions - 1)
            return $"{rowName}: with the FMS source at {knob.HoldingSourceWord} the knob stops at {Name(knob.Names, last)}, not {Name(knob.Names, target)}";
        return null;
    }

    /// <summary>Where a run that did not reach its pick stopped, to follow the row's name ("ND mode stopped at Arc").</summary>
    public static string Reached(int position, IReadOnlyList<string> names) => $"stopped at {Name(names, position)}";

    private static string Name(IReadOnlyList<string> names, int position) =>
        position >= 0 && position < names.Count ? names[position] : $"position {position.ToString(CultureInfo.InvariantCulture)}";
}
