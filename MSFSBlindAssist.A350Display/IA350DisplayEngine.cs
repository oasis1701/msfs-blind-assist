namespace MSFSBlindAssist.Aircraft.A350.Display;

/// <summary>The version of what this library and the A350's display component agree on. Raise it whenever a type of this library
/// changes in a way a component built before cannot answer: a component of another version is refused, never half used. The
/// component for the new version goes into the layouts store before that change is merged (UPD-11).</summary>
public static class A350EngineContract
{
    public const int Version = 1;
}

/// <summary>On the component's assembly: the <see cref="A350EngineContract.Version"/> it was built against (a constant, so it
/// keeps the version of its own build).</summary>
[AttributeUsage(AttributeTargets.Assembly)]
public sealed class A350EngineContractAttribute(int version) : Attribute
{
    public int Version { get; } = version;
}

/// <summary>What the displays ask of the app that hosts them.</summary>
/// <param name="LocalAppData">The user's local application data folder, for what the component keeps.</param>
/// <param name="PackageFolders">The simulator's package folders, in the order the simulator prefers them.</param>
/// <param name="Info">A line for the app's log.</param>
/// <param name="Warn">A warning for the app's log.</param>
public sealed record A350EngineHost(string LocalAppData, Func<IReadOnlyList<string>> PackageFolders, Action<string> Info, Action<string> Warn);

/// <summary>The component's one entry point: a public class with a parameterless constructor.</summary>
public interface IA350DisplayEngineFactory
{
    /// <summary>Loads the component's own libraries and throws when one is missing or does not run here, so that is known before
    /// anything is read.</summary>
    void CheckLibraries();

    IA350DisplayEngine Create(A350EngineHost host);
}

/// <summary>Why the displays cannot be prepared, in words the pilot hears after "A350 displays not available: ".</summary>
public sealed class A350EngineException : Exception
{
    public A350EngineException(string message) : base(message) { }
    public A350EngineException(string message, Exception inner) : base(message, inner) { }
}

/// <summary>A reading that caught the aircraft mid-change [A350-2]: the same question asked of a fresh reading is usually
/// answered. <see cref="Detail"/> is for the log.</summary>
public sealed class A350TornReadingException : Exception
{
    public A350TornReadingException(string message, string? detail = null) : base(message) => Detail = detail;
    public string? Detail { get; }
}

/// <summary>What the component found out of step with the L:vars the app streams (<see cref="IA350DisplayEngine.Check"/>).</summary>
[Flags]
public enum A350Mismatch { None = 0, Pause = 1, Values = 2 }

/// <summary>
/// The A350's display component: reads what the aircraft's displays show and a few values it publishes nowhere else. It never
/// writes into the simulator [A350-1]. A closed component: its source is not public, and a build without it says the displays are
/// not available (<see cref="A350EngineLoader"/>). Not thread-safe: one thread owns it (<c>A350DisplayService</c>). What is read
/// comes from the last <see cref="Take"/>, so everything asked between two of them belongs to one moment.
/// </summary>
public interface IA350DisplayEngine : IDisposable
{
    /// <summary>The A: vars the displays ask for ("KOHLSMAN SETTING HG:1|inches of mercury").</summary>
    Func<string, double?> AVarAnswer { set; }

    /// <summary>The strings the displays ask through calculator code ("(A:NAV IDENT:2, String)").</summary>
    Func<string, string?> CalcStringAnswer { set; }

    /// <summary>Prepares for the installed A350, whatever was prepared before: true when that took the long way (the first time
    /// for an A350 version; <paramref name="gettingReady"/> is called as it starts). Throws <see cref="A350EngineException"/> with
    /// the reason to say.</summary>
    bool Prepare(Action gettingReady);

    /// <summary>Whether the installed A350 is no longer the one prepared (an update while the app was open).</summary>
    bool AircraftChanged { get; }

    /// <summary>Whether the A350 found by <see cref="Attach"/> is still there.</summary>
    bool Attached { get; }

    /// <summary>Looks for the A350 in the running simulator: null when it is found, else why not. A look that finds nothing takes
    /// over a second.</summary>
    A350ReaderFailure? Attach();

    /// <summary>Takes a fresh reading.</summary>
    void Take();

    /// <summary>The display units, in the component's own order (a unit is told by its number, never by its place). Throws
    /// <see cref="A350TornReadingException"/>.</summary>
    IReadOnlyList<A350UnitFacts> Units();

    /// <summary>The class of a display a unit names ("PFD", "FMGS"), null for 0 or one it does not know.</summary>
    string? DisplayClassOf(int display);

    /// <summary>What one display shows: <paramref name="display"/> "DU_A350" with a unit's place in <see cref="Units"/>, or a gauge
    /// that is no unit ("FCU", "HUD", "ISIS", "RMP", "BAT", "SFD", "SND") with its index. A draw that fails comes back with its
    /// <see cref="A350DrawCapture.Error"/>, never thrown.</summary>
    A350DrawCapture Draw(string display, int index);

    /// <summary>The FMS's take-off speeds; null when the reading does not hold them.</summary>
    A350TakeoffSpeeds? TakeoffSpeeds { get; }

    /// <summary>The FMS's approach minimums; null when the reading does not hold them.</summary>
    A350Minimums? Minimums { get; }

    /// <summary>BTV's rollout; null when the reading does not hold it.</summary>
    A350BtvRollout? BtvRollout { get; }

    /// <summary>The sim's pause; null when the reading does not hold it.</summary>
    A350SimPause? Pause { get; }

    /// <summary>Whether a side's MFD takes the mouse (0 the captain's, 1 the first officer's); null when that cannot be told,
    /// never "off".</summary>
    bool? MfdMouseOn(int side);

    /// <summary>The landing runway's exits as the aircraft has them; null while BTV has no runway or no loaded airport map holds a
    /// line on it.</summary>
    A350LandingExits? LandingExits();

    /// <summary>The arrival airport's runways as the aircraft has them; null while the flight plan has no arrival airport or the
    /// aircraft has not loaded its map.</summary>
    A350ArrivalRunways? ArrivalRunways();

    /// <summary>Holds this reading against the L:vars the app streams [A350-15]: <paramref name="cached"/> gives one's value, null
    /// when it was not read yet. What it newly finds out of step, each once; <see cref="A350Mismatch.None"/> while it is undecided
    /// and once it has decided.</summary>
    A350Mismatch Check(IReadOnlySet<string> streamed, Func<string, double?> cached, DateTime utc);

    /// <summary>The component's own numbers for the display log's line a minute; they then start again.</summary>
    string MinuteWords();
}
