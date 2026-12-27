namespace MSFSBlindAssist.Aircraft.A350;

/// <summary>One of an entry's targets, in the order it is run.</summary>
internal sealed record A350BaroTarget(A350TypedField Field, A350TypedPlan Plan);

/// <summary>A typed QNH planned for its targets together.</summary>
/// <param name="Refusal">Said once instead of anything being sent; then there are no targets.</param>
/// <param name="Targets">What to run, one after the other.</param>
/// <param name="Linked">LINKED INSTR copies between the sides, so the rows a target does not name can move too.</param>
/// <param name="SidesOnStd">The sides read on STD (1, 2), to check after the entry that they still are.</param>
/// <param name="Notice">Said once after the targets, when one was left out for a reason the pilot needs.</param>
internal sealed record A350BaroEntryPlan(string? Refusal, IReadOnlyList<A350BaroTarget> Targets, bool Linked,
    IReadOnlyList<int> SidesOnStd, string? Notice = null);

/// <summary>
/// The Altimeter window's QNH, planned as one entry from one read: every target or none, following the OIS's LINKED INSTR as one
/// knob turned in the cockpit does. Measured in flight on 1.2.8 (2026-11-02), the option's three settings: 0 NONE, each of the three
/// apart; 1 CPT &amp; FO, a side's click, pull, push or unit copies the other side, the ISIS apart; 2 CPT/FO &amp; ISIS, a click on any of the
/// three copies all, a side's pull brings the ISIS and its push puts the ISIS on STD, and the ISIS's click takes both sides off STD.
/// While the ISIS is on its own STD nothing moves its setting. Pure.
/// </summary>
internal static class A350BaroEntry
{
    public const string LinkedVar = "INI_LINKED_INSTRUMENTS";

    /// <summary>LINKED INSTR's CPT/FO &amp; ISIS: the captain's side carries the ISIS, and the ISIS's own click would carry the sides.</summary>
    private const double LinkedWithIsis = 1.5;

    /// <summary>The ISIS's own QNH row typed while the ISIS is on its own STD: a refusal of what was asked ([A350-14]).</summary>
    public const string IsisOnStdRefusal = "ISIS not set: it is on STD.";

    /// <summary>The Altimeter entry's notice when the ISIS stays behind on its own STD: what its display shows, never "not set", which
    /// read as the entry failing (the owner's flight of 2026-11-20, his ruling of 2026-11-21).</summary>
    public const string IsisStillOnStdNotice = "ISIS still on STD.";

    /// <summary>The ISIS's knob turns its menu while that is open, and the navigation display's while the unit shows it: a typed QNH's
    /// click would turn those ([A350-62]).</summary>
    public const string IsisMenuOpen = "ISIS not set: its menu is open. Press MENU to leave it.",
        IsisShowsNavigation = "ISIS not set: it shows the standby navigation display. Press MODE to swap back.";

    private static readonly A350TypedField[] Fields = { A350TypedEntry.CaptainQnh, A350TypedEntry.FirstOfficerQnh, A350TypedEntry.IsisQnh };

    /// <param name="typed">The value as the pilot typed it, in the sides' unit.</param>
    /// <param name="read">The cached reads, by the fields' <see cref="A350TypedEntry.Inputs"/>.</param>
    /// <param name="isisOnStd">The ISIS's own STD as its display shows it (it has no variable); null when its display cannot say.</param>
    /// <param name="isisKnobTaken">Why the ISIS's knob does not turn its QNH now (<see cref="IsisMenuOpen"/>), or null.</param>
    public static A350BaroEntryPlan Plan(double typed, Func<string, double?> read, bool? isisOnStd = null, string? isisKnobTaken = null)
    {
        if (Fields.SelectMany(A350TypedEntry.Inputs).Any(input => read(input) is null))
            return Refused(A350WritePlan.UnknownPositionRefusal);

        double captainUnit = read("XMLVAR_Baro_Selector_HPA_1")!.Value, firstOfficerUnit = read("XMLVAR_Baro_Selector_HPA_2")!.Value;
        if (captainUnit >= 0.5 != firstOfficerUnit >= 0.5)
            return Refused($"QNH not set: the captain's baro shows {UnitName(captainUnit)}, the first officer's {UnitName(firstOfficerUnit)}. Set both sides to one unit first.");

        var plans = Fields.Select(field => new A350BaroTarget(field, A350TypedEntry.Plan(field, typed, read))).ToList();
        if (plans.FirstOrDefault(p => p.Plan.Refusal != null) is { } refused)
            return Refused(refused.Plan.Refusal!);

        double link = read(LinkedVar)!.Value;
        bool linked = link >= 0.5, withIsis = link >= LinkedWithIsis;
        var targets = new List<A350BaroTarget> { plans[0] };
        if (!linked)
            targets.Add(plans[1]);
        if (!withIsis && isisOnStd != true && isisKnobTaken == null)
            targets.Add(plans[2]);
        var sidesOnStd = new[] { 1, 2 }.Where(side => Math.Abs(read($"XMLVAR_Baro{side}_Mode")!.Value - 3) < 0.5).ToList();
        // The ISIS on its own STD is said only when it stays behind. With LINKED INSTR at CPT/FO & ISIS and the captain's side on STD
        // the entry is a preset, and the pull that takes the sides off STD brings the ISIS with them: the pilot owes it nothing.
        bool comesWithTheSides = withIsis && sidesOnStd.Contains(1);
        return new A350BaroEntryPlan(null, targets, linked, sidesOnStd,
            isisOnStd == true ? comesWithTheSides ? null : IsisStillOnStdNotice : withIsis ? null : isisKnobTaken);
    }

    /// <summary>The ISIS's own STD as its display draws it: an STD line or a baro line; null when it shows neither (dark, not yet read).
    /// It has no variable, and while it is on STD its setting holds 1013.25 whatever is written.</summary>
    public static bool? IsisOnStd(IReadOnlyList<string>? lines)
    {
        if (lines == null)
            return null;
        if (lines.Any(l => l.StartsWith("STD,", StringComparison.Ordinal)))
            return true;
        return lines.Any(l => l.StartsWith("Baro:", StringComparison.Ordinal)) ? false : null;
    }

    /// <summary>A side that was on STD and no longer is, after the entry: "left STD, now" when nobody pulled it, else the QNH the pull set,
    /// in the A380's words (the background call-out's, which the entry's echo kept quiet); the setting as the cockpit reads it.</summary>
    public static string AfterStd(int side, double mb, double unit, bool pulled) =>
        $"{(side == 1 ? "Captain" : "First officer")} altimeter {(pulled ? "" : "left STD, now ")}" + (unit >= 0.5
            ? A350FcuWindows.Hectopascals(mb) + " hectopascals"
            : A350FcuWindows.Inches(mb / AltimeterPhrase.HpaPerInHg));

    private static string UnitName(double unit) => unit >= 0.5 ? "hectopascals" : "inches";

    private static A350BaroEntryPlan Refused(string why) =>
        new(why, Array.Empty<A350BaroTarget>(), false, Array.Empty<int>());
}
