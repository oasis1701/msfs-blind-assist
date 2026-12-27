using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tools.A350Capture;

/// <summary>A unit's states as the fixtures "v2_units_…" hold them: its facts and each half's class.</summary>
internal sealed record UnitRow(int Ptr, int Type, int State, int LeftType, int RightType, int LeftDisplay, int RightDisplay,
    string? LeftClass, string? RightClass)
{
    public A350UnitFacts Facts => new(Ptr, Type, State, LeftType, RightType, LeftDisplay, RightDisplay);
}

/// <summary>One target's draw, or null with why there is none.</summary>
internal sealed record CaptureDraw(CaptureTarget Target, A350DrawCapture? Capture, string? Why, A350UnitState? State);

internal sealed record CaptureSet(IReadOnlyList<UnitRow>? Units, IReadOnlyList<CaptureDraw> Draws);

/// <summary>
/// Reads whole display units and gauges from the display component. The app's own service (A350DisplayService) hands out the displays
/// cut out of their unit; a fixture is the whole unit, so this asks the component itself, by the service's rules: everything from one
/// fresh reading, and what caught the aircraft mid-change asked once more of another ([A350-2]). One thread owns it.
/// </summary>
internal sealed class CaptureReader(IA350DisplayEngine engine)
{
    /// <summary>Takes a fresh reading and draws what <paramref name="choose"/> picks from the units it shows (null when they could not
    /// be read twice).</summary>
    public CaptureSet Read(Func<IReadOnlyList<UnitRow>?, IReadOnlyList<CaptureTarget>> choose)
    {
        engine.Take();
        var units = ReadUnits();
        if (units is null)
        {
            engine.Take();
            units = ReadUnits();
        }
        var draws = new List<CaptureDraw>();
        var now = units;   // the units of the reading the engine holds: a unit's place is asked of that one
        foreach (var target in choose(units))
        {
            var draw = Draw(target, now);
            if (draw.Capture is null || draw.Capture.Torn)
            {
                engine.Take();
                now = ReadUnits() ?? now;
                draw = Draw(target, now);
            }
            draws.Add(draw.Capture is { Ok: false } failed ? draw with { Capture = null, Why = failed.Error } : draw);
        }
        return new CaptureSet(units, draws);
    }

    private IReadOnlyList<UnitRow>? ReadUnits()
    {
        try
        {
            return engine.Units().Select(u => new UnitRow(u.Ptr, u.Type, u.State, u.LeftType, u.RightType, u.LeftDisplay, u.RightDisplay,
                engine.DisplayClassOf(u.LeftDisplay), engine.DisplayClassOf(u.RightDisplay))).ToList();
        }
        catch (A350TornReadingException) { return null; }
    }

    private CaptureDraw Draw(CaptureTarget target, IReadOnlyList<UnitRow>? units)
    {
        if (target.Unit is not { } unit) return new(target, engine.Draw(target.Gauge, target.Index), null, null);
        if (units is null) return new(target, null, "the units could not be read", null);
        for (int n = 0; n < units.Count; n++)
            if (A350UnitTables.UnitOf(units[n].Type) == unit)
                return new(target, engine.Draw(target.Gauge, n), null, A350UnitTables.StateOf(units[n].State));
        return new(target, null, "the reading holds no such unit", null);
    }

    /// <summary>Why there is nothing on a good draw worth a file, or null when there is.</summary>
    public static string? Nothing(CaptureDraw draw)
    {
        if (draw.Capture is not { } c) return draw.Why ?? "not drawn";
        if (draw.Target.Unit is not null)
        {
            if (draw.State is A350UnitState.Off or A350UnitState.Failed) return "dark: the unit is " + (draw.State == A350UnitState.Off ? "off" : "failed");
            if (c.Texts.Any(t => !string.IsNullOrWhiteSpace(t.Text))) return null;
            return c.Displays is { Count: > 0 } d && d.All(x => x.Class == "BLANK")
                ? "blank: no display of its own is on it (the OIS is a web page over it)"
                : A350UnitSplit.Split(c).Any(s => s.Display.Class != "BLANK" && !A350UnitSplit.DrewNothing(s.Own)) ? null : "dark: it draws nothing";
        }
        return CaptureText.IsDarkGauge(c) ? "dark: it draws nothing, or black over everything" : null;
    }

    /// <summary>The unit showing the first of <paramref name="screens"/> that is shown, by the app's own place rule.</summary>
    public static (A350Screen Screen, A350Host Host)? Place(IReadOnlyList<A350Screen> screens, IReadOnlyList<UnitRow> units, bool centerLowerShowsOis)
    {
        var facts = units.Select(u => u.Facts).ToList();
        foreach (var screen in screens)
            if (A350Placement.Place(screen, facts, centerLowerShowsOis) is { } host) return (screen, host);
        return null;
    }
}
