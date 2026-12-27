namespace MSFSBlindAssist.Aircraft.A350.Display;

/// <summary>The menu of the SD's pages, which the ECP's ALL key brings up over the permanent data for a few seconds (live 2.0.0 at OMDB,
/// 2026-12-24): fourteen white labels in two rows on a grey box, the page it stands on in a cyan box. Read as one line of its own
/// ("Page menu: ENG, DOOR, ... C/B; on F/CTL"), its labels never mixed into the permanent data, and what it covers of them left out, as
/// it is on the screen. Everything here is in the engine and warning display's own coordinates.</summary>
public static class A350SdPageMenu
{
    /// <summary>The menu's labels as drawn, in the order ALL steps through the pages; none is a text of the permanent data.</summary>
    private static readonly string[] Labels =
        { "ENG", "DOOR", "WHEEL", "FUEL", "EL/AC", "EL/DC", "HYD", "F/CTL", "APU", "BLEED", "COND", "PRESS", "VIDEO", "C/B" };

    /// <summary>The baselines of its two rows.</summary>
    private const float FirstRow = 951, SecondRow = 982, Dy = 6;

    /// <summary>What its box covers: the first row the display's whole width (its lower edge at y 957), the second only to the end of C/B,
    /// its last label (the eight columns are about 94 px wide, C/B's the sixth). The box ends at y 989, over most of the clock drawn on
    /// 998 (its colons on 1003), and above the fuel on board and the ISA deviation, on 1015.</summary>
    private const float FirstRowReach = 970, SecondRowReach = 1008, SecondRowEnd = 596;

    private static bool IsLabel(DrawnText t) =>
        (Math.Abs(t.Y - FirstRow) <= Dy || Math.Abs(t.Y - SecondRow) <= Dy) && t.ColourName == "white" && Labels.Contains(t.Text.Trim());

    private static bool Covers(DrawnText t) => t.Y < FirstRowReach || (t.Y < SecondRowReach && t.X < SecondRowEnd);

    /// <summary>The permanent data's texts without the menu's labels: every value the draw holds, those under the menu too.</summary>
    public static IEnumerable<DrawnText> WithoutLabels(IEnumerable<DrawnText> permanentData) => permanentData.Where(t => !IsLabel(t));

    /// <summary>The permanent data's texts as they show: without the menu's labels, and while it is up without what it covers.</summary>
    public static IEnumerable<DrawnText> InSight(IReadOnlyList<DrawnText> permanentData) =>
        permanentData.Any(IsLabel) ? WithoutLabels(permanentData).Where(t => !Covers(t)) : permanentData;

    /// <summary>The menu's line, its pages as drawn and the one its cyan box is on (left out where no box is found); null while no menu
    /// is up.</summary>
    public static string? Line(A350DrawCapture engineWarning)
    {
        var labels = engineWarning.Texts.Where(IsLabel).OrderBy(t => t.Y > (FirstRow + SecondRow) / 2).ThenBy(t => t.X).ToList();
        if (labels.Count == 0) return null;
        var on = labels.FirstOrDefault(l => engineWarning.Shapes?.Any(s => IsBoxOn(s, l)) == true);
        return "Page menu: " + string.Join(", ", labels.Select(l => l.Text.Trim())) + (on == null ? "" : "; on " + on.Text.Trim());
    }

    /// <summary>The cyan outline of one entry (98 px wide, 35 high) around <paramref name="label"/>'s start.</summary>
    private static bool IsBoxOn(DrawnShape s, DrawnText label) =>
        s.Kind == "stroke" && A350Rgba.NameOf(s.Colour) == "cyan" && s.X1 - s.X0 < 150 && s.Y1 - s.Y0 is > 20 and < 50
            && s.X0 <= label.X && label.X <= s.X1 && s.Y0 <= label.Y && label.Y <= s.Y1;
}
