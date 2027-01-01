namespace MSFSBlindAssist.Aircraft.A350.Display;

/// <summary>One A: var the A350's displays show straight from the sim: its ask as the display component puts it
/// ("TURB ENG N2:1|Percent"), the definition key MSFSBA streams it under, its stock name and unit.</summary>
public sealed record A350AVar(string Ask, string Key, string Name, string Units);

/// <summary>
/// The A: vars the A350's displays show straight from the sim (engine N2 on the E/WD, the baro settings on the PFDs and the
/// ISIS, the aircraft's position in flight). The definition streams each as a stock variable and the display component is
/// answered from the cache. An ask not listed here answers 0 and is logged once, so a flight can show what else is asked.
/// </summary>
public static class A350AVars
{
    public static readonly IReadOnlyList<A350AVar> All = new A350AVar[]
    {
        Var("TURB ENG N2", 1, "Percent"), Var("TURB ENG N2", 2, "Percent"),
        Var("KOHLSMAN SETTING HG", 1, "inches of mercury"), Var("KOHLSMAN SETTING HG", 2, "inches of mercury"),
        Var("KOHLSMAN SETTING HG", 3, "inches of mercury"),
        // Asked in flight by the EFIS (2026-10-27).
        Var("PLANE LATITUDE", 0, "Degrees"), Var("PLANE LONGITUDE", 0, "Degrees"),
        // Asked by the SD's F/CTL page for its rudder index (2026-10-28): unanswered, full rudder read "centred".
        Var("RUDDER POSITION", 0, "POSITION"),
        // Asked by the ND on the stand (2026-10-30, every display drawn): unanswered, they read 0.
        Var("TOTAL WEIGHT", 0, "kg"), Var("AMBIENT PRESSURE", 0, "hectopascal"),
        // Asked by the PFD from the first draw: the slip index's.
        Var("ACCELERATION BODY X", 0, "G Force"),
        // Asked by none of them: what the ND's bearing pointers are worked out from (A350NdBeams).
        Var(MagneticHeading, 0, "degrees"), Var(MagneticVariation, 0, "degrees"),
    // Asked by the EFIS on ROSE VOR and ROSE LS (2026-12-25, a VOR tuned by hand on the stand): unanswered, the ND's receiver read "0.00"
    // for 115.20.
    }.Concat(new[] { 1, 2, 3 }.SelectMany(Receiver)).ToArray();

    internal const string MagneticHeading = "PLANE HEADING DEGREES MAGNETIC", MagneticVariation = "MAGVAR", RelativeBearing = "NAV RELATIVE BEARING TO STATION";

    /// <summary>What the EFIS asks of one radio (VOR 1, VOR 2 and the LS), and its two angles, which the ND's bars and pointers are read
    /// from (<see cref="A350NdBeams"/>).</summary>
    private static IEnumerable<A350AVar> Receiver(int nav) => new[]
    {
        Frequency(nav, "Megahertz"), Frequency(nav, "Hz"),
        Var("NAV HAS NAV", nav, "BOOL"), Var("NAV HAS LOCALIZER", nav, "BOOL"), Var("NAV HAS GLIDE SLOPE", nav, "BOOL"), Var("NAV HAS DME", nav, "BOOL"),
        Var("NAV RADIAL ERROR", nav, "degrees"), Var(RelativeBearing, nav, "degrees"),
    };

    /// <summary>"NAV FREQUENCY" is the aircraft's name for it; SimConnect knows it as NAV ACTIVE FREQUENCY.</summary>
    private static A350AVar Frequency(int nav, string units) => new($"NAV FREQUENCY:{nav}|{units}", $"A350_AVAR_NAV_FREQUENCY_{nav}_{units.ToUpperInvariant()}",
        $"NAV ACTIVE FREQUENCY:{nav}", units);

    /// <summary>Index 0 is a variable with no index ("PLANE LATITUDE:0" asks for PLANE LATITUDE).</summary>
    private static A350AVar Var(string name, int index, string units) =>
        new($"{name}:{index}|{units}", KeyOf(name, index), index == 0 ? name : $"{name}:{index}", units);

    /// <summary>The definition key a variable is streamed under.</summary>
    internal static string KeyOf(string name, int index) => $"A350_AVAR_{name.Replace(' ', '_')}_{index}";

    /// <summary>One inch of mercury in millibars: a baro asked in millibars is answered from the inches.</summary>
    public const double MillibarsPerInch = AltimeterPhrase.HpaPerInHg;

    private static readonly Dictionary<string, string> KeyByAsk = All.ToDictionary(a => a.Ask, a => a.Key, StringComparer.Ordinal);

    public static bool TryKey(string ask, out string key) => KeyByAsk.TryGetValue(ask, out key!);
}

/// <summary>Answers the display component's A: var asks from a cache read (SimConnect's, by definition key); an ask
/// MSFSBA does not stream is reported once. Safe from the display thread: the cache is concurrent.</summary>
public sealed class A350AVarAnswers
{
    private readonly Func<string, double?> _cached;
    private readonly Action<string> _unknown;
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, bool> _reported = new();

    public A350AVarAnswers(Func<string, double?> cached, Action<string> unknown)
    {
        _cached = cached;
        _unknown = unknown;
    }

    public double? Answer(string ask)
    {
        if (A350AVars.TryKey(ask, out var key)) return _cached(key);
        // A baro asked in millibars (the EFIS asks KOHLSMAN SETTING HG:2|millibar too): from its inches.
        const string Millibar = "|millibar";
        if (ask.EndsWith(Millibar, StringComparison.Ordinal)
            && A350AVars.TryKey(ask[..^Millibar.Length] + "|inches of mercury", out var inches))
            return _cached(inches) * A350AVars.MillibarsPerInch;
        if (_reported.TryAdd(ask, true)) _unknown(ask);
        return null;
    }
}

/// <summary>
/// The idents the ND and the PFD show, asked for as calculator code (live, in flight: <c>(A:NAV IDENT:2, String)</c> and both
/// ADF idents; the PFD's landing system, on receiver 3: unanswered it drew the frequency for the ident), answered as strings from MSFSBA's NAV radio read. Safe from the display thread: each value is
/// replaced whole.
/// </summary>
public sealed class A350CalcStrings
{
    private readonly Action<string>? _unknown;
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, bool> _reported = new();
    private volatile IReadOnlyDictionary<string, string>? _values;

    /// <param name="unknown">Told once of each code asked that is none of the idents, as <see cref="A350AVarAnswers"/> tells of a number.</param>
    public A350CalcStrings(Action<string>? unknown = null) => _unknown = unknown;

    /// <summary>The latest idents from the sim (an empty string: no station).</summary>
    public void Update(string nav1, string nav2, string adf1, string adf2, string nav3) =>
        _values = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["(A:NAV IDENT:1, String)"] = nav1, ["(A:NAV IDENT:2, String)"] = nav2, ["(A:NAV IDENT:3, String)"] = nav3,
            ["(A:ADF IDENT:1, String)"] = adf1, ["(A:ADF IDENT:2, String)"] = adf2,
        };

    /// <summary>The string a calculator code asks for, or null when it is not one of the idents or none is read yet.</summary>
    public string? Answer(string code)
    {
        if (_values is not { } v) return null;
        if (v.TryGetValue(code, out var s)) return s;
        if (_reported.TryAdd(code, true)) _unknown?.Invoke(code);
        return null;
    }
}

/// <summary>
/// When the idents are asked of the sim again (whole-branch review 2026-11-13): each ask leaves a handler waiting for its answer,
/// and asked every 2 s of a sim that does not answer they collected without end. One ask is out at a time; one not answered
/// within <see cref="GiveUpAfter"/> is given up, and its answer, should it come late, is dropped.
/// </summary>
public sealed class A350IdentPoll
{
    public static readonly TimeSpan GiveUpAfter = TimeSpan.FromSeconds(30);

    private readonly object _gate = new();
    private DateTime? _askedAt;
    private int _ticket;

    /// <summary>The ticket to ask with now, or null while an ask is still out.</summary>
    public int? Ask(DateTime now)
    {
        lock (_gate)
        {
            if (_askedAt is { } at && now - at < GiveUpAfter) return null;
            _askedAt = now;
            return ++_ticket;
        }
    }

    /// <summary>Whether <paramref name="ticket"/>'s answer is the one waited for; it then lets the next ask go.</summary>
    public bool Answered(int ticket)
    {
        lock (_gate)
        {
            if (ticket != _ticket) return false;
            _askedAt = null;
            return true;
        }
    }
}
