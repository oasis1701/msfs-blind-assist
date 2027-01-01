using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>A display component a test scripts (the real one is closed and not in this repository): always attached, every draw
/// empty and good, until told otherwise. Each answer is given the number of the reading it belongs to (the first is 1).</summary>
internal class A350FakeEngine : IA350DisplayEngine
{
    /// <summary>How many readings were taken.</summary>
    public int Taken { get; private set; }
    public int Attaches { get; private set; }
    public bool Disposed { get; private set; }

    public Func<Action, bool> PrepareWith { get; set; } = _ => false;
    public Func<A350ReaderFailure?> AttachWith { get; set; } = () => null;
    public Func<int, string, int, A350DrawCapture> DrawWith { get; set; } = (_, display, _) => Drawn(display);
    public Func<int, int, bool?> MouseWith { get; set; } = (_, _) => null;
    public Func<IReadOnlySet<string>, Func<string, double?>, DateTime, A350Mismatch> CheckWith { get; set; } = (_, _, _) => A350Mismatch.None;

    public Func<string, double?> AVarAnswer { get; set; } = _ => null;
    public Func<string, string?> CalcStringAnswer { get; set; } = _ => null;
    public bool AircraftChanged { get; set; }
    public bool Attached { get; set; } = true;

    public bool Prepare(Action gettingReady) => PrepareWith(gettingReady);

    public A350ReaderFailure? Attach()
    {
        Attaches++;
        var failure = AttachWith();
        Attached = failure == null;
        return failure;
    }

    public void Take() => Taken++;

    public virtual IReadOnlyList<A350UnitFacts> Units() => Array.Empty<A350UnitFacts>();
    public virtual string? DisplayClassOf(int display) => null;
    public virtual A350DrawCapture Draw(string display, int index) => DrawWith(Taken, display, index);

    public A350TakeoffSpeeds? TakeoffSpeeds { get; set; }
    public A350Minimums? Minimums { get; set; }
    public A350BtvRollout? BtvRollout { get; set; }
    public A350SimPause? Pause { get; set; }
    public A350LandingExits? Exits { get; set; }
    public A350ArrivalRunways? Runways { get; set; }

    public bool? MfdMouseOn(int side) => MouseWith(Taken, side);
    public A350LandingExits? LandingExits() => Exits;
    public A350ArrivalRunways? ArrivalRunways() => Runways;

    public A350Mismatch Check(IReadOnlySet<string> streamed, Func<string, double?> cached, DateTime utc) => CheckWith(streamed, cached, utc);
    public string MinuteWords() => "";
    public void Dispose() => Disposed = true;

    /// <summary>A good draw of a display with these texts.</summary>
    public static A350DrawCapture Drawn(string display, params DrawnText[] texts) =>
        new(display, texts, Array.Empty<DrawnFrame>(), Array.Empty<DrawnElement>(), null, 1) { Displays = Array.Empty<DrawnDisplay>() };

    /// <summary>A draw that failed; torn when a fresh reading may draw it.</summary>
    public static A350DrawCapture Failed(string display, bool torn = true) =>
        new(display, Array.Empty<DrawnText>(), Array.Empty<DrawnFrame>(), Array.Empty<DrawnElement>(), "the draw failed", 1)
            { Displays = Array.Empty<DrawnDisplay>(), Torn = torn };
}
