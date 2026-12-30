using System.Text.RegularExpressions;

namespace MSFSBlindAssist.Aircraft.G1000.Window;

/// <summary>
/// What a key changed on the display: the first line that reads differently, a line that moves with the
/// clock or the aeroplane left out (DA40G-2). Lines are matched by their control, else by their name and
/// which line of that name they are, never by position, because a key can add a line above.
/// </summary>
public static class G1000Changes
{
    public static string First(G1000Screen before, G1000Screen after)
    {
        var old = Named(before).ToDictionary(p => p.Key, p => p.Line.Text);
        foreach (var (key, line) in Named(after))
            if (!MovesByItself(line) && old.TryGetValue(key, out string? was) && WithoutStation(was) != WithoutStation(line.Text)) return line.Text;
        return "";
    }

    /// <summary>A radio's line without the station beside its active frequency ("NAV 1 active 111.90 ISPT"): one comes in and goes out
    /// with the signal, so it is no key's doing.</summary>
    private static string WithoutStation(string line) => Regex.Replace(line, @"^(NAV [12] active [\d.]+) [^,]+", "$1");

    /// <summary>The radio whose standby frequency changed, as a page's frequency loaded with ENT does, and the key the aircraft knows
    /// it by (<see cref="IG1000DisplayOwner.MarkRadioTunedByWindow"/>); "" when none did.</summary>
    public static (string Said, string VarKey) Standby(G1000Screen before, G1000Screen after)
    {
        var old = Standbys(before);
        foreach (var (radio, mhz) in Standbys(after))
            if (old.TryGetValue(radio, out string? was) && was != mhz)
                return ($"{radio} standby {mhz}", $"DA40_RADIO_{radio.Replace(" ", "")}_SET");
        return ("", "");
    }

    private static Dictionary<string, string> Standbys(G1000Screen screen)
    {
        var found = new Dictionary<string, string>();
        foreach (var line in screen.Extra)
            if (Regex.Match(line.Text, @"^((?:COM|NAV) [12]) (?:.*, )?standby ([\d.]+)") is { Success: true } m)
                found[m.Groups[1].Value] = m.Groups[2].Value;
        return found;
    }

    /// <summary>A leg's and a nearest airport's distance change as the aeroplane flies, and a timer runs.</summary>
    private static bool MovesByItself(G1000Line line) =>
        line.State == "moving" || line.Kind is G1000Kind.Leg or G1000Kind.Item
        || line.Kind == G1000Kind.Digits && Regex.IsMatch(line.Text, @"\d:\d\d")
        || line.Id == 0 && G1000Screen.NameOf(line) is { } name && ChangesOnItsOwn(name);

    private static IEnumerable<(string Key, G1000Line Line)> Named(G1000Screen screen)
    {
        var seen = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var line in screen.Lines.Concat(screen.Extra))
        {
            // A control's swap line has an id of its own, so an id names one line.
            string? name = line.Id > 0 ? FormattableString.Invariant($"id {line.Id}") : G1000Screen.NameOf(line);
            if (name == null) continue;
            int n = seen.GetValueOrDefault(name);
            seen[name] = n + 1;
            yield return (FormattableString.Invariant($"{name}#{n}"), line);
        }
    }

    /// <summary>Rows that move with the clock or the aeroplane and that no key sets.</summary>
    public static bool ChangesOnItsOwn(string name) => name switch
    {
        "Time" or "Airspeed" or "Speed trend" or "Information bar" or "Data bar" or "Active waypoint" or "Wind" or "Cross track"
            or "Localizer" or "Course" or "Vertical deviation" or "Glideslope" or "Glidepath" or "Glidepath preview" or "Vertical path"
            or "DME" or "CAS messages" or "Alert messages" or "Waypoint alert"   // the last, a turn countdown
            or "Selected Waypoint Weather" or "Waypoint" or "Top of descent" or "Bottom of descent" or "Target vertical speed" or "Required vertical speed" => true,   // the VNV profile's
        _ => name.StartsWith("Bearing pointer", StringComparison.Ordinal)
    };
}
