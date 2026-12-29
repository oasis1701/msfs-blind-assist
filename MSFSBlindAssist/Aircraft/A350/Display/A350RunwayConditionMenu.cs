namespace MSFSBlindAssist.Aircraft.A350.Display;

/// <summary>What a reading of the E/WD says of the RWY COND / BRAKING ACTION knob's menu.</summary>
public enum A350RunwayMenuState
{
    /// <summary>No reading: the reader does not run, the E/WD is shown on no unit, or its draw failed.</summary>
    NotRead,
    /// <summary>The E/WD is dark ([A350-31]).</summary>
    Dark,
    /// <summary>The E/WD is read and draws no menu.</summary>
    Closed,
    /// <summary>The menu is drawn. Its code is the cyan row's, null when no single row is cyan.</summary>
    Open,
}

/// <summary>
/// The RWY COND / BRAKING ACTION knob's menu as the E/WD draws it: the only place the selected runway condition can be read (no
/// variable gives it). 2.0.0 draws it on the engine and warning display (class EWD), in place
/// of the system page: the title, then six rows (code, typical description, braking action), the selected row cyan, the others
/// white (the center upper unit read on the ground 2026-12-20, the knob pulled, DRY selected; the one capture there is).
/// <para>Pure: a draw in, "open?" and the selected code out. The six rows are found by their description's words under the title; a
/// row is the selected one when every word of its description is cyan. Anything else is not known, never a guess: a menu missing a
/// row's words, no cyan row, two cyan rows, a row only partly cyan (a torn reading).</para>
/// </summary>
public sealed record A350RunwayConditionMenu(A350RunwayMenuState State, int? Code = null)
{
    /// <summary>The menu's title, as drawn.</summary>
    public const string Title = "RWY CONDITION / BRAKING ACTION";

    /// <summary>Each code's description as the menu draws it, one text a line (the "(TYPICAL DESCRIPTION)" column), from DRY at the
    /// top to ICE at the bottom. "DRY" is also row 6's braking action, the only word here drawn twice.</summary>
    public static readonly IReadOnlyList<(int Code, string[] Words)> Rows = new (int, string[])[]
    {
        (6, new[] { "DRY" }),
        (5, new[] { "WET" }),
        (4, new[] { "COMPACTED SNOW" }),
        (3, new[] { "SNOW", "OR SLIPPERY WHEN WET" }),
        (2, new[] { "STANDING WATER", "OR SLUSH" }),
        (1, new[] { "ICE" }),
    };

    // Each result is an instance of its own, never a shared one: A350RunwayConditionKnob tells one reading from the next by
    // the instance (two readings that agree are two instances that are equal), so two readings must never give the same one.
    private static A350RunwayConditionMenu NotReadMenu => new(A350RunwayMenuState.NotRead);
    private static A350RunwayConditionMenu OpenUnknown => new(A350RunwayMenuState.Open);

    /// <summary>The menu in a reading of the engine and warning display, as a display tick hands it over: a dark screen is dark, one
    /// that could not be read or is shown on no unit is not read, else what its own capture draws (<see cref="Read"/>).</summary>
    public static A350RunwayConditionMenu Of(A350ScreenReading? reading)
    {
        if (reading is null || reading.Failed) return NotReadMenu;
        if (reading.Dark) return new A350RunwayConditionMenu(A350RunwayMenuState.Dark);
        return reading.Shown is { } shown ? Read(shown.Capture) : NotReadMenu;
    }

    /// <summary>The menu in the engine and warning display's own capture: not read for no draw or a failed one, closed when the
    /// title is not drawn, else open with the cyan row's code (null when it cannot be told).</summary>
    public static A350RunwayConditionMenu Read(A350DrawCapture? ewd)
    {
        if (ewd is null || !ewd.Ok) return NotReadMenu;
        var title = ewd.Texts.FirstOrDefault(t => !t.Clipped && t.Text.Trim() == Title);
        if (title is null) return new A350RunwayConditionMenu(A350RunwayMenuState.Closed);
        var under = ewd.Texts.Where(t => !t.Clipped && t.Y > title.Y).ToList();
        int? selected = null;
        foreach (var (code, words) in Rows)
        {
            var drawn = under.Where(t => words.Contains(t.Text.Trim())).ToList();
            if (words.Any(w => drawn.All(t => t.Text.Trim() != w)))
                return OpenUnknown;   // a row's words are not all there: no menu this reader knows
            int cyan = drawn.Count(t => t.ColourName == "cyan");
            if (cyan == 0) continue;
            if (cyan != drawn.Count || selected != null)
                return OpenUnknown;   // a row partly cyan, or a second cyan row
            selected = code;
        }
        return selected is int found ? new A350RunwayConditionMenu(A350RunwayMenuState.Open, found) : OpenUnknown;
    }
}
