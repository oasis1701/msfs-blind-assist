using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tools.A350Capture;

/// <summary>One display of a capture and what Blind Assist's readers make of it.</summary>
/// <param name="Name">"PFD, left half", "RMP".</param>
/// <param name="Own">The display's own part of the capture, in its own coordinates.</param>
/// <param name="Lines">The lines the readers give; empty when there is no reader for it.</param>
/// <param name="Note">Why there are no lines to compare with (dark, no reader, a reader that threw), else null.</param>
internal sealed record ReadPart(string Name, A350DrawCapture Own, IReadOnlyList<string> Lines, string? Note);

/// <summary>Runs the app's own readers over a capture, as its windows and status displays do (pure). What needs more than the capture is
/// left out: the FCU's EFIS key states, the ND's "Selected track" for "Selected heading", the PFD's flashing, which side an MFD is.</summary>
internal static class CaptureText
{
    /// <summary>Whether a gauge's draw is a dark screen, by the app's rule (<see cref="IniBuildsA350Definition.DrewDark"/>), the BAT
    /// display's blank screen counted too: there is nothing on it to capture.</summary>
    public static bool IsDarkGauge(A350DrawCapture c) =>
        A350UnitSplit.DrewNothing(c) || A350GroundDisplays.DrewBackgroundOnly(c) || A350GroundDisplays.DrewDarkOverlay(c);

    /// <summary>The parts of a capture: a unit's displays, left half first (a unit starting its own words), or the one gauge.</summary>
    public static IReadOnlyList<ReadPart> Read(A350DrawCapture capture)
    {
        if (capture.Error is { } error) return new[] { new ReadPart(capture.Gauge, capture, Array.Empty<string>(), "the draw failed: " + error) };
        if (capture.Gauge != CaptureTargets.UnitGauge) return new[] { Part(capture.Gauge, capture) };
        if (IsDarkGauge(capture)) return new[] { new ReadPart("unit", capture, new[] { IniBuildsA350Definition.DarkScreen }, "dark") };

        var parts = new List<ReadPart>();
        var split = A350UnitSplit.Split(capture);
        for (int n = 0; n < split.Count; n++)
        {
            if (split[n].Display.Class == "BLANK") continue;
            parts.Add(Part(split[n].Display.Class, split[n].Own, (n == 0 ? ", left half" : ", right half")));
        }
        // What the unit draws itself, outside its displays: its self test while it starts.
        var own = capture.Texts.Where(t => t.Display == 0 && !string.IsNullOrWhiteSpace(t.Text)).Select(t => t.Text.Trim()).ToList();
        if (own.Count > 0) parts.Add(new ReadPart("unit's own words", capture, new[] { string.Join(" ", own) }, "a unit starting"));
        if (parts.Count == 0) parts.Add(new ReadPart("unit", capture, Array.Empty<string>(), "no display of its own"));
        return parts;
    }

    private static ReadPart Part(string cls, A350DrawCapture own, string half = "")
    {
        string name = (cls == "FMGS" ? "MFD" : cls) + half;
        if (ReaderOf(cls) is not { } reader) return new(name, own, Array.Empty<string>(), "Blind Assist has no reader for it");
        if (cls != "BAT" && (half.Length > 0 ? A350UnitSplit.DrewNothing(own) : IsDarkGauge(own)))
            return new(name, own, new[] { IniBuildsA350Definition.DarkScreen }, "dark");
        try { return new(name, own, reader(own), null); }
        catch (Exception ex) { return new(name, own, Array.Empty<string>(), $"the reader threw {ex.GetType().Name}: {ex.Message}"); }
    }

    /// <summary>What reads a display of this class or gauge: everything Blind Assist reads of it, in one list.</summary>
    public static Func<A350DrawCapture, IReadOnlyList<string>>? ReaderOf(string cls) => cls switch
    {
        "PFD" => A350Pfd.Read,
        // The status display's lines, then the ND window's, which has the map's controls too.
        "ND" => own => A350GroundDisplays.ReadNd(own).Concat(A350NdPage.Read(own).Select(l => "Window: " + l.Spoken)).ToList(),
        "FMGS" => own => A350MfdShapes.ReadCapture(own).Select(A350MfdPage.Shown).ToList(),
        A350Ewd.EngineWarningClass => own =>
        {
            var view = A350Ewd.Read(own);
            // The page the draw names; the app falls back on the aircraft's page variable, which a capture does not hold.
            if (A350SdText.PageToRead(view.SystemDisplay, null) is not { } page)
                return A350SdPage.ReadEngineBlock(view.Engine).Append("The SD page is not named on the draw: not read").Append("Permanent data:")
                    .Concat(A350SdPage.ReadPermanentData(view.PermanentData)).ToList();
            return A350SdPage.ReadEngineBlock(view.Engine).Concat(A350SdText.Build(own, view, page).Split("\r\n")).ToList();
        },
        A350Ewd.SystemDisplayClass => own => A350EwdText.FromView(own, A350Ewd.Read(own), engineWords: EngineElsewhere).Split('\n')
            .Where(l => l is not ("Engine display:" or EngineElsewhere)).ToList(),
        "ISIS" => A350GroundDisplays.ReadSfd,
        _ => IniBuildsA350Definition.DisplayPanels.FirstOrDefault(d => d.Gauge == cls)?.Read,
    };

    private const string EngineElsewhere = "(the engine display is the other half's)";

    /// <summary>The units' states in words, one line each, in the order across the panel.</summary>
    public static IReadOnlyList<string> Units(IReadOnlyList<UnitRow> units) =>
        units.OrderBy(u => u.Type).Select(u =>
        {
            string name = A350UnitTables.UnitOf(u.Type) is { } unit ? A350UnitTables.Name(unit) : $"unknown unit {u.Type}";
            var state = A350UnitTables.StateOf(u.State);
            return $"{name}: {(state == A350UnitState.Unknown ? $"unknown state {u.State}" : state.ToString().ToLowerInvariant())}; "
                + $"left {Half(u.LeftType, u.LeftClass)}, right {Half(u.RightType, u.RightClass)}";
        }).ToList();

    private static string Half(int type, string? cls) => type == 9 ? "blank"
        : cls is not null && A350UnitTables.ScreenOf(type, cls) is { } screen ? ScreenName(screen)
        : $"unknown display {type} ({cls ?? "no class"})";

    public static string ScreenName(A350Screen screen) => screen switch
    {
        A350Screen.CaptainPfd => "captain's PFD",
        A350Screen.CaptainNd => "captain's ND",
        A350Screen.FirstOfficerPfd => "first officer's PFD",
        A350Screen.FirstOfficerNd => "first officer's ND",
        A350Screen.EngineWarning => "engine and SD page",
        A350Screen.SystemDisplay => "warning display and mailbox",
        A350Screen.CaptainMfd => "captain's MFD",
        A350Screen.FirstOfficerMfd => "first officer's MFD",
        A350Screen.CaptainOuterMfd => "captain's outer MFD",
        A350Screen.FirstOfficerOuterMfd => "first officer's outer MFD",
        _ => screen.ToString(),
    };
}
