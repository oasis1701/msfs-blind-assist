using System.Globalization;
using System.Text.RegularExpressions;

namespace MSFSBlindAssist.Aircraft.A350.Display;

/// <summary>What a standby unit draws: the flight display (SFD) or the navigation display (SND). Its MODE key swaps the two units'.</summary>
public enum A350StandbyPicture { Flight, Navigation }

/// <summary>
/// The two standby units as their screens show them ([A350-62]): which of the two pictures a draw is, told from the draw and never from
/// the unit (MODE swaps them), and the menu line, choice, waypoint or position entry at its bottom, first and in the aircraft's words;
/// then the picture's own lines (<see cref="A350GroundDisplays"/>). Measured live 2026-12-24 on the 300 by 300 gauge: the menu line at
/// y 265 (x 23 on the flight display, 63 on the navigation display), a choice's two options at y 265 and 288, the one a push takes
/// in a cyan frame. Pure.
/// </summary>
public static class A350StandbyDisplays
{
    /// <summary>Which picture a draw is: the navigation display has its GS and its heading source at the top. A draw showing neither
    /// picture's texts (dark, starting) is its gauge's own.</summary>
    public static A350StandbyPicture Picture(A350DrawCapture capture)
    {
        foreach (var t in capture.Texts)
        {
            string text = t.Text.Trim();
            if (t.Y < 60 && (text == "GS" && t.X < 40 || t.X > 100 && Regex.IsMatch(text, "^IR[1-3]$"))) return A350StandbyPicture.Navigation;
        }
        return capture.Gauge == "SND" && !capture.Texts.Any(t => IsAltitudeLabel(t)) ? A350StandbyPicture.Navigation : A350StandbyPicture.Flight;
    }

    /// <summary>A standby unit's lines, whichever picture it draws: the menu first while one is up, then the picture.</summary>
    public static IReadOnlyList<string> Read(A350DrawCapture capture)
    {
        bool flight = Picture(capture) == A350StandbyPicture.Flight;
        var used = new HashSet<DrawnText>(ReferenceEqualityComparer.Instance);
        // The navigation display's plan first: its TO waypoint stands where a menu line does.
        var plan = flight ? new List<string>() : NavigationExtras(capture, used);
        string? menu = MenuLine(capture, flight, used);
        var extra = flight ? FlightExtras(capture, used) : plan;
        var rest = capture with { Texts = capture.Texts.Where(t => !used.Contains(t)).ToList() };
        var lines = (flight ? A350GroundDisplays.SfdPicture(rest) : A350GroundDisplays.SndPicture(rest)).ToList();
        // Beside what they belong to: after the altitude on the flight display, after the position on the navigation display.
        int at = lines.FindLastIndex(l => l.StartsWith(flight ? "Altitude:" : "Position", StringComparison.Ordinal)) + 1;
        lines.InsertRange(at > 0 ? at : lines.Count, extra);
        if (menu != null) lines.Insert(0, menu);
        return lines;
    }

    /// <summary>What the unit's menu shows, or null while none is up.</summary>
    public static string? Menu(A350DrawCapture capture)
    {
        bool flight = Picture(capture) == A350StandbyPicture.Flight;
        var used = new HashSet<DrawnText>(ReferenceEqualityComparer.Instance);
        if (!flight) NavigationExtras(capture, used);
        return MenuLine(capture, flight, used);
    }

    private const float MenuTop = 240, LineY = 265, FlightTitleX = 23, NavigationTitleX = 63;

    private static bool Near(float a, float b, float within = 4) => MathF.Abs(a - b) <= within;
    private static bool Cyan(DrawnText t) => t.ColourName == "cyan";
    private static bool IsAltitudeLabel(DrawnText t) =>
        t.X is >= 235 and < 252 && t.Y < MenuTop && t.Text.Trim() is { Length: 3 } s && s.All(char.IsDigit);

    private static string? MenuLine(A350DrawCapture capture, bool flight, HashSet<DrawnText> used)
    {
        var low = capture.Texts.Where(t => t.Y >= MenuTop && !t.Clipped && !string.IsNullOrWhiteSpace(t.Text) && !used.Contains(t)).ToList();
        string? line = flight ? null : EntryPage(low, used);
        if (line != null) return line;

        // The title: the menu's own line, or above CONFIRM and CANCEL. The flight display draws a line's name and its value as two
        // texts on one place, the value padded with blanks ("SET SPD BUG 1:", "                100").
        var title = low.Where(t => flight ? Near(t.X, FlightTitleX) && Near(t.Y, LineY)
            : Near(t.X, NavigationTitleX) && Near(t.Y, LineY) && t.ColourName is "cyan" or "white" && Frame(capture, t) == null
              || Near(t.X, 150) && Near(t.Y, 246)).ToList();
        var options = low.Where(t => t.X >= 100 && (Near(t.Y, LineY) || Near(t.Y, LineY + 23)) && !title.Contains(t) && !IsMeters(t)).ToList();
        // The waypoint an edit or a clear is for, framed on its own.
        var picked = flight ? null : low.FirstOrDefault(t => Near(t.X, 60) && Frame(capture, t) == "cyan");
        if (title.Count == 0 && options.Count == 0 && picked == null) return null;

        used.UnionWith(title);
        used.UnionWith(options);
        string name = Title(title);
        if (picked != null)
        {
            used.Add(picked);
            return $"Menu: waypoint {picked.Text.Trim()} chosen";
        }
        // Where an insert goes: INSERT points at an empty cyan frame under the plan's last waypoint ("NEXT N2515/E05521"). The knob
        // does not move it (three turns, 2026-12-24).
        if (!flight && options is [var insert] && insert.Text.Trim() == "INSERT"
            && capture.Frames.FirstOrDefault(f => f.Y >= MenuTop && f.X < 100 && A350Rgba.NameOf(f.Colour) == "cyan") is { } place)
        {
            var beside = low.Where(t => t.X < 100 && !used.Contains(t)).OrderBy(t => t.Y).ThenBy(t => t.X).ToList();
            used.UnionWith(beside);
            var near = beside.GroupBy(t => t.Y < place.Y ? "below" : "above")
                .Select(g => $"{g.Key} {string.Join(" ", g.Select(t => t.Text.Trim()))}").ToList();
            return "Menu: INSERT" + (near.Count == 0 ? "" : " " + string.Join(" and ", near));
        }
        if (options.Count == 0) return "Menu: " + name;
        return (name.Length > 0 ? name + ": " : "") + Choice(capture, options, flight);
    }

    /// <summary>A menu line's name with its value: "SET SPD BUG 1: 100", "SET SPD BUG 2, OFF", "DISPLAY METERS, OFF".</summary>
    private static string Title(IEnumerable<DrawnText> texts)
    {
        // Name before value: the value is the text padded to the line's right.
        var parts = texts.OrderBy(t => t.Text.Length - t.Text.TrimStart().Length).Select(t => t.Text.Trim()).Distinct().ToList();
        string line = string.Join(" ", parts.Select(Value));
        line = Regex.Replace(line, @"\s*\[(.+?)\]", ", $1");
        return line.TrimEnd(':', ' ');
        // A bug's altitude is drawn with five digits ("00100"): read as the number, as the FCU's.
        static string Value(string s) => s.Length > 0 && s.All(char.IsDigit) ? s.TrimStart('0') is { Length: > 0 } n ? n : "0" : s;
    }

    /// <summary>A choice's two options, the one a push takes first. It is the one in the cyan frame, on both pictures. On the flight display
    /// the option's own cyan is the last one confirmed, which can be the other one, and it need not be in force (after DISPLAY FIX was
    /// chosen, DISPLAY METERS still drew ON cyan, its menu line OFF): each option's colour is said and nothing claimed. On CONFIRM /
    /// MODIFY no frame is drawn, and the cyan one is the chosen.</summary>
    private static string Choice(A350DrawCapture capture, List<DrawnText> options, bool flight)
    {
        var framed = options.FirstOrDefault(o => Frame(capture, o) == "cyan");
        var cyan = options.Where(Cyan).ToList();
        var chosen = framed ?? (cyan.Count == 1 ? cyan[0] : null);
        string Said(DrawnText o) => o.Text.Trim() + (o == chosen ? " chosen" : "") + (flight && framed != null ? $", {o.ColourName}" : "");
        return string.Join(", or ", options.OrderBy(o => o == chosen ? 0 : 1).ThenBy(o => o.Y).ThenBy(o => o.X).Select(Said));
    }

    /// <summary>The colour of the frame round a text's line, null with none: a frame's top is 15 above its text's line.</summary>
    private static string? Frame(A350DrawCapture capture, DrawnText t) =>
        capture.Frames.FirstOrDefault(f => f.H is > 10 and < 25 && Near(f.Y + 15, t.Y, 2) && t.X >= f.X && t.X <= f.X + f.W) is { } frame
            ? A350Rgba.NameOf(frame.Colour) : null;

    private static readonly string[] FieldNames = { "side", "degrees", "minutes", "tenths of a minute" };

    /// <summary>A waypoint's or fix's position being typed with the knob: two rows (y 264 the latitude, 284 the longitude) of four fields,
    /// the cyan one being set; after the last, CONFIRM and MODIFY in the title's place.</summary>
    private static string? EntryPage(List<DrawnText> low, HashSet<DrawnText> used)
    {
        var said = new List<string>();
        string? setting = null;
        var cells = new List<DrawnText>();
        foreach (var (y, name, sides, degreeDigits) in new[] { (264f, "latitude", "NS", 2), (284f, "longitude", "EW", 3) })
        {
            var row = low.Where(t => Near(t.Y, y, 2)).ToList();
            var fields = new[] { 54f, 99, 127, 138 }.Select(x => row.FirstOrDefault(t => Near(t.X, x, 3) && t.Text.Trim() != ".")).ToArray();
            if (fields.Any(f => f == null) || fields[0]!.Text.Trim() is not { Length: 1 } side || !sides.Contains(side[0])) return null;
            said.Add($"{side} {fields[1]!.Text.Trim().PadLeft(degreeDigits, '0')} {fields[2]!.Text.Trim()}.{fields[3]!.Text.Trim()}");
            if (Array.FindIndex(fields, f => Cyan(f!)) is >= 0 and var i) setting = $"setting the {name}'s {FieldNames[i]}";
            cells.AddRange(row);
        }
        var top = low.Where(t => Near(t.Y, 244, 2) && !cells.Contains(t)).OrderBy(t => t.X).ToList();
        used.UnionWith(cells);
        used.UnionWith(top);
        string position = string.Join(", ", said);
        if (top.Count == 2)   // CONFIRM and MODIFY
        {
            var chosen = top.Where(Cyan).ToList() is [var one] ? one : null;
            return position + ": " + string.Join(", or ", top.OrderBy(t => t == chosen ? 0 : 1).Select(t => t.Text.Trim() + (t == chosen ? " chosen" : "")));
        }
        return string.Join(" ", top.Select(t => t.Text.Trim())) is { Length: > 0 } title
            ? $"{title}: {position}{(setting == null ? "" : ", " + setting)}"
            : position + (setting == null ? "" : ", " + setting);
    }

    private static bool IsMeters(DrawnText t) => t.X >= 200 && Near(t.Y, 285, 2);

    /// <summary>The flight display's speed bugs, its altitude bug, its altitude in meters (DISPLAY METERS) and its fix (DISPLAY FIX: "FIX" and
    /// ": 359d / 59NM").</summary>
    private static List<string> FlightExtras(A350DrawCapture capture, HashSet<DrawnText> used)
    {
        var o = new List<string>();
        var visible = capture.Texts.Where(t => !t.Clipped && !used.Contains(t)).ToList();
        if (visible.FirstOrDefault(t => IsMeters(t) && t.Text.Trim() == "M") is { } unit
            && visible.FirstOrDefault(t => IsMeters(t) && Regex.IsMatch(t.Text.Trim(), @"^-?\d+$")) is { } meters)
        {
            used.Add(unit);
            used.Add(meters);
            o.Add($"Altitude in meters: {meters.Text.Trim()}, {meters.ColourName}");
        }
        foreach (int knots in SpeedBugs(capture))
            o.Add(string.Create(CultureInfo.InvariantCulture, $"Speed bug: {knots} knots, cyan"));
        if (AltitudeBug(capture) is { } bug)
            o.Add(string.Create(CultureInfo.InvariantCulture, $"Altitude bug: {bug} feet, cyan"));
        if (visible.FirstOrDefault(t => Near(t.X, 45) && Near(t.Y, 280) && t.Text.Trim() == "FIX") is { } fix
            && visible.FirstOrDefault(t => Near(t.X, 95) && Near(t.Y, fix.Y)) is { } where
            && Regex.Match(where.Text, @"^\s*:\s*(\d+)d\s*/\s*([\d.]+)\s*NM\s*$") is { Success: true } m)
        {
            used.Add(fix);
            used.Add(where);
            o.Add($"Fix: {m.Groups[1].Value} degrees, {m.Groups[2].Value} NM, {where.ColourName}");
        }
        return o;
    }

    private const double TapePxPerFoot = 0.14, LabelBelowMark = 7.5;

    /// <summary>The altitude bug on the tape: a short cyan stroke at x 238 to 254 level with its altitude, read against the tape's labels
    /// (70 px each 500 ft, a label's text 7.5 px under its mark). It is set in hundreds; a stroke that stands on none, or at the
    /// tape's end, is not read as a value.</summary>
    internal static int? AltitudeBug(A350DrawCapture capture)
    {
        var stroke = (capture.Shapes ?? Array.Empty<DrawnShape>()).FirstOrDefault(s => s.Kind == "stroke" && Near(s.X0, 238, 3) && Near(s.X1, 254, 3)
            && s.Y1 - s.Y0 < 8 && A350Rgba.NameOf(s.Colour) == "cyan");
        if (stroke == null || (stroke.Y0 + stroke.Y1) / 2 is not (> 12 and < 203) || TapeZero(capture) is not { } zero) return null;
        double feet = (zero - (stroke.Y0 + stroke.Y1) / 2) / TapePxPerFoot;
        double hundreds = Math.Round(feet / 100) * 100;
        return Math.Abs(feet - hundreds) <= 25 ? (int)hundreds : null;
    }

    private const double TapePxPerKnot = 2.2, SpeedLabelBelowMark = 7;

    /// <summary>The speed bugs on the tape, the highest first: short cyan strokes over its marks at x 39.5 to 49.5, read against the
    /// tape's labels (44 px each 20 knots, a label's text 7 px under its mark). They are set in whole knots; a stroke that stands
    /// between two, or at the tape's end, is not read as a value. Neither bears its number.</summary>
    internal static IReadOnlyList<int> SpeedBugs(A350DrawCapture capture)
    {
        if (capture.Texts.FirstOrDefault(t => Near(t.X, 42, 2) && t.Y < MenuTop && t.Text.Trim() is { Length: >= 2 and <= 3 } s && s.All(char.IsDigit)) is not { } label)
            return Array.Empty<int>();
        double zero = label.Y - SpeedLabelBelowMark + int.Parse(label.Text.Trim(), CultureInfo.InvariantCulture) * TapePxPerKnot;
        return (capture.Shapes ?? Array.Empty<DrawnShape>())
            .Where(s => s.Kind == "stroke" && Near(s.X0, 39.5f, 1) && Near(s.X1, 49.5f, 1) && s.Y1 - s.Y0 < 8 && A350Rgba.NameOf(s.Colour) == "cyan")
            .Select(s => (s.Y0 + s.Y1) / 2).Where(y => y is > 12 and < 218)
            .Select(y => (zero - y) / TapePxPerKnot).Where(knots => Math.Abs(knots - Math.Round(knots)) <= 0.25)
            .Select(knots => (int)Math.Round(knots)).Distinct().OrderByDescending(knots => knots).ToList();
    }

    /// <summary>Where the tape's zero feet lies, from two labels one above the other: below zero they count up again ("000" over "005").</summary>
    private static double? TapeZero(A350DrawCapture capture)
    {
        var labels = capture.Texts.Where(IsAltitudeLabel).OrderBy(t => t.Y)
            .Select(t => (t.Y, Value: int.Parse(t.Text.Trim(), CultureInfo.InvariantCulture))).ToList();
        foreach (var (upper, lower) in labels.Zip(labels.Skip(1)))
        {
            int step = upper.Value - lower.Value;
            if (Math.Abs(step) != 5) continue;
            return upper.Y - LabelBelowMark + (step > 0 ? upper.Value : -upper.Value) * 100 * TapePxPerFoot;
        }
        return null;
    }

    /// <summary>The navigation display's plan and fix: top right the bearing and distance to the TO waypoint; under the rose the waypoints,
    /// one under the other ("FROM N2515/E05521", "TO ...", "NEXT ..."), and right of them the leg from TO to NEXT, whose "T" is true
    /// (074 T drawn, 073.6 degrees true by the two positions); top left the fix: the name, and the distance over its unit. The
    /// numbers' colour is said; their units are cyan.</summary>
    private static List<string> NavigationExtras(A350DrawCapture capture, HashSet<DrawnText> used)
    {
        var o = new List<string>();
        var visible = capture.Texts.Where(t => !t.Clipped && !string.IsNullOrWhiteSpace(t.Text) && !used.Contains(t)).ToList();
        if (visible.FirstOrDefault(t => t.X > 150 && Near(t.Y, 31) && t.Text.Trim() == "TO WPT") is { } heading
            && Leg(280, 31, 49) is { } toWaypoint)
        {
            used.Add(heading);
            o.Add("To waypoint: " + toWaypoint);
        }
        // The waypoints' labels stand at x 20; the one an INSERT is for stands at 16 and is the menu's.
        foreach (float y in new[] { 248f, 265, 282 })
        {
            if (visible.FirstOrDefault(t => Near(t.X, 20, 2) && Near(t.Y, y, 2) && t.Text.Trim().All(char.IsLetter)) is not { } label
                || visible.FirstOrDefault(t => Near(t.X, 60) && Near(t.Y, label.Y, 2)) is not { } waypoint) continue;
            used.Add(label);
            used.Add(waypoint);
            o.Add($"{label.Text.Trim()}: {waypoint.Text.Trim()}, {waypoint.ColourName}");
        }
        if (Leg(217, 266, 279) is { } next) o.Add("Next leg: track " + next);
        if (visible.FirstOrDefault(t => t.X < 60 && Near(t.Y, 71) && t.ColourName == "magenta") is { } fix)
        {
            used.Add(fix);
            var distance = visible.FirstOrDefault(t => t.X < 60 && Near(t.Y, 90) && Regex.IsMatch(t.Text.Trim(), @"^[\d.]+$"));
            var unit = visible.FirstOrDefault(t => t.X < 60 && Near(t.Y, 103));
            if (distance != null) used.Add(distance);
            if (unit != null) used.Add(unit);
            o.Add($"{fix.Text.Trim()}: " + (distance == null ? $"shown, {fix.ColourName}"
                : $"{distance.Text.Trim()} {unit?.Text.Trim()}".TrimEnd() + $", {distance.ColourName}"));
        }
        return o;

        // A direction over a distance, each number ending where its unit starts: "270 degrees, 217 NM, green".
        string? Leg(float x, float directionY, float distanceY)
        {
            DrawnText? At(float y, string pattern) =>
                visible.FirstOrDefault(t => Near(t.X, x, 12) && Near(t.Y, y, 2) && Regex.IsMatch(t.Text.Trim(), pattern));
            if (At(directionY, @"^\d{1,3}$") is not { } direction || At(directionY, "^[dT]$") is not { } reference
                || At(distanceY, @"^[\d.]+$") is not { } distance || At(distanceY, "^NM$") is not { } unit) return null;
            used.UnionWith(new[] { direction, reference, distance, unit });
            return $"{direction.Text.Trim()} degrees{(reference.Text.Trim() == "T" ? " true" : "")}, {distance.Text.Trim()} NM, {distance.ColourName}";
        }
    }
}
