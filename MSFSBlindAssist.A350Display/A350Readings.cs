namespace MSFSBlindAssist.Aircraft.A350.Display;

/// <summary>Why the displays could not be read at all: no sim process, no access to it, no A350 in it, or an error.</summary>
public enum A350ReaderFailure { NoSim, AccessDenied, NotFound, Error }

/// <summary>One of the A350's six display units as the aircraft reports it: its number, its state's number, and the display
/// type and the display on each half (<see cref="IA350DisplayEngine.DisplayClassOf"/> names a display's class).</summary>
public sealed record A350UnitFacts(int Ptr, int Type, int State, int LeftType, int RightType, int LeftDisplay, int RightDisplay);

/// <summary>
/// The take-off speeds the A350's FMS holds, in knots, 0 while not set: what PERF T.O shows in cyan and the PFD's speed
/// tape marks. The aircraft publishes them nowhere else: nothing writes INI_V1, INI_VR and INI_V2 (sim 2026-10-30: 142, 143 and
/// 148 on PERF, on the PFD and in the flight plan, the three variables 0). One reading can catch the aircraft mid-change
/// [A350-2], so the definition believes a value only once the next agrees. The FLEX temperature beside them is what arms a
/// FLX take-off (without one the levers at FLX give MCT and no SRS; live 2026-10-30, and the manual's p.108).
/// </summary>
public readonly record struct A350TakeoffSpeeds(int V1, int Vr, int V2, int Flex = 0);

/// <summary>
/// The approach minimums PERF APPR holds, in feet: BARO (0 not set) and RADIO (0 not set, -1 NO DH). Live 2026-10-30:
/// entering one clears the other; CLR is refused on both; an approach change clears both, a departure change does not.
/// <c>INI_FMS_MDA</c> stayed 0 with BARO 300 entered. Believed once the next reading agrees.
/// </summary>
public readonly record struct A350Minimums(int Baro, int Radio);

/// <summary>
/// BTV's rollout as the aircraft holds it: the A350 publishes no variable for it. On the ground it works out the distance to the
/// runway's far end, and from it what is left to the exit, in metres, short of a margin (60 m).
/// </summary>
public readonly record struct A350BtvRollout(double RunwayEndLat, double RunwayEndLon, double RunwayLength, float ExitOffset, float Remaining, float Margin, double AutobrakeLevel)
{
    /// <summary>The autobrake's level on BTV.</summary>
    public const int BtvLevel = 1;

    /// <summary>A runway set and the autobrake on BTV.</summary>
    public bool Active => RunwayEndLat != -1 && RunwayEndLon != -1 && AutobrakeLevel == BtvLevel;

    /// <summary>The metres to the exit, null with no exit (its distance is then 0).</summary>
    public double? ToExit => ExitOffset > 0 ? Remaining + Margin : null;

    /// <summary>The metres to the runway's far end, null with no runway set.</summary>
    public double? RunwayRemaining => RunwayLength > 0 ? RunwayLength - ExitOffset + Remaining + Margin : null;
}

/// <summary>
/// Whether the sim is paused and why, as the OIS asks: 1 the top of descent, 2 the autopilot dropping under time compression, 0
/// anything else. Nothing says the aircraft's own pause through the sim's stream while it is paused.
/// </summary>
public readonly record struct A350SimPause(bool IsPaused, int Type)
{
    public const int TopOfDescent = 1, AutopilotDisconnect = 2;
}

/// <summary>One exit line of the landing runway as the aircraft judges and measures it: the distance BTV takes for it, how far
/// its runway end lies from the runway's line, the angle it leaves at, whether the aircraft lets it be selected, and whether it
/// lies ahead of the landing threshold.</summary>
public sealed record A350ExitLine(string Name, double Metres, double LateralMetres, double AngleDegrees, bool Selectable, bool Ahead);

/// <summary>The exit lines of BTV's landing runway at the airport whose map holds them [A350-23].</summary>
public sealed record A350LandingExits(string Airport, string Runway, IReadOnlyList<A350ExitLine> Lines)
{
    /// <summary>The exit line that is the runway's end.</summary>
    public const string RunwayEnd = "END";

    /// <summary>What a pilot can pick: the lines the aircraft lets be selected, ahead of the landing threshold, nearest first.</summary>
    public IReadOnlyList<A350ExitLine> Offered => Lines.Where(l => l.Selectable && l.Ahead).OrderBy(l => l.Metres).ToList();
}

/// <summary>The runways of the flight plan's arrival airport, each end as the aircraft's airport map names it, in order, and
/// BTV's landing runway where it is one of them (null with none set).</summary>
public sealed record A350ArrivalRunways(string Airport, IReadOnlyList<string> Runways, string? Landing);
