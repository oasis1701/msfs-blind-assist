using System.Globalization;

namespace MSFSBlindAssist.Aircraft.Citation680;

/// <summary>
/// The MFD Traffic Map pane's intruders as Display stop lines, from the MFD agent's pane() reply (its <c>traffic</c>
/// part, read from the map that draws them: coherent-c680-mfd-agent.js <c>trafficRead</c>). One line per intruder the
/// pane draws, highest alert first, then nearest: "traffic advisory, 1 o'clock, 3.0 NM, +5, descending". Pure, so it is
/// testable without the aircraft. Numbers are invariant ([CORE-21]).
/// </summary>
public static class C680TrafficText
{
    /// <summary>The agent's reading of the pane's traffic (JSON names as the agent writes them).</summary>
    public sealed class Traffic
    {
        /// <summary>Whether the map's traffic layer draws at all (TA ONLY, TA/RA or TEST).</summary>
        public bool shown { get; set; }
        /// <summary>Whether the map draws each intruder's altitude label and vertical speed arrow.</summary>
        public bool labels { get; set; } = true;
        /// <summary>Whether the altitude label is relative to the own airplane (else pressure altitude).</summary>
        public bool relative { get; set; } = true;
        public List<Intruder>? intruders { get; set; }
    }

    public sealed class Intruder
    {
        /// <summary>The msfssdk <c>TcasAlertLevel</c> enum's name: None, ProximityAdvisory, TrafficAdvisory, ResolutionAdvisory.</summary>
        public string? level { get; set; }
        /// <summary>Distance from the own airplane, nautical miles.</summary>
        public double nm { get; set; }
        /// <summary>Angle on the heading-up screen from the airplane's nose, degrees, negative left.</summary>
        public double deg { get; set; }
        /// <summary>The altitude label in hundreds of feet, as the map rounds it.</summary>
        public int alt { get; set; }
        /// <summary>The vertical speed arrow: 1 up, -1 down, 0 none drawn.</summary>
        public int trend { get; set; }
        /// <summary>A traffic or resolution advisory beyond the outer range ring, drawn at the ring.</summary>
        public bool offScale { get; set; }
    }

    /// <summary>The line when the pane draws no intruder.</summary>
    public const string NoTraffic = "No traffic shown";

    // The alert levels' words (as the A380's, Fenix's and 757's map traffic) and their order, highest alert first.
    private static readonly (string Level, string Words)[] Levels =
    {
        ("ResolutionAdvisory", "resolution advisory"),
        ("TrafficAdvisory", "traffic advisory"),
        ("ProximityAdvisory", "proximate traffic"),
        ("None", "other traffic"),
    };

    /// <summary>The pane's traffic lines; empty when the agent could not read the map (nothing is guessed).</summary>
    public static List<string> Compose(Traffic? traffic)
    {
        if (traffic == null) return new List<string>();
        var shown = traffic.shown ? traffic.intruders ?? new List<Intruder>() : new List<Intruder>();
        if (shown.Count == 0) return new List<string> { NoTraffic };
        return shown
            .OrderBy(i => Rank(i.level))
            .ThenBy(i => i.nm)
            .Select(i => Line(i, traffic))
            .ToList();
    }

    private static int Rank(string? level)
    {
        for (int k = 0; k < Levels.Length; k++) if (Levels[k].Level == level) return k;
        return Levels.Length;
    }

    private static string Words(string? level)
    {
        foreach (var (l, w) in Levels) if (l == level) return w;
        return string.IsNullOrEmpty(level) ? "traffic" : level;
    }

    private static string Line(Intruder i, Traffic t)
    {
        var parts = new List<string> { Words(i.level) };
        if (i.offScale) parts.Add("off scale");
        parts.Add(Where(i.nm, i.deg));
        if (t.labels)
        {
            parts.Add(AltitudeLabel(i.alt, t.relative));
            if (i.trend > 0) parts.Add("climbing");
            else if (i.trend < 0) parts.Add("descending");
        }
        return string.Join(", ", parts);
    }

    /// <summary>
    /// "1 o'clock, 3.0 NM": where the symbol sits around the airplane on the heading-up screen, as a pilot calls
    /// traffic, then its distance (<see cref="Services.RelativeDirection.ClockPosition"/>, BA's traffic call form).
    /// </summary>
    public static string Where(double nm, double deg)
        => Services.RelativeDirection.ClockPosition(deg).ToString(CultureInfo.InvariantCulture) + " o'clock, "
           + FormattableString.Invariant($"{nm:F1}") + " NM";

    /// <summary>
    /// The altitude label as the G3000 draws it (garminsdk MapTrafficIntruderIcon.drawIconAltitudeLabel): relative,
    /// a sign and the hundreds of feet with no padding ("+5", "-12", "+0"); absolute, the hundreds of feet ("altitude 120").
    /// </summary>
    public static string AltitudeLabel(int hundreds, bool relative)
    {
        string n = Math.Abs(hundreds).ToString(CultureInfo.InvariantCulture);
        if (!relative) return "altitude " + (hundreds < 0 ? "-" : "") + n;
        return (hundreds < 0 ? "-" : "+") + n;
    }
}
