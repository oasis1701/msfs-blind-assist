using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.Aircraft.A350;
using MSFSBlindAssist.Aircraft.A350.Display;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>
/// Review 4, Minor 9 and review 3's open question: the definition's <c>UnitStates</c> kept the last reading for ever, through a
/// flight load and after the readings stopped (the display service not reading: an A350 refused, no A350 found, a unit that
/// cannot be read), so a power key's label kept a state that was no longer true beside its "pressed", and a stale "Off" could keep an OIS
/// page withheld. A flight load forgets the states with their neighbors (UnitStates.Changed fires); a reader takes them only while the
/// units were read within <see cref="A350PfdMonitor.MaxAge"/>, else it has no state, as before the first reading.
/// </summary>
public class A350UnitStatesFreshnessTests
{
    private long _now = 100_000;
    private readonly Dictionary<string, double> _cache = new(StringComparer.Ordinal);
    private readonly IniBuildsA350Definition _def;
    private readonly SimConnectManager _sim = new(IntPtr.Zero);
    private readonly Func<EfbGate?> _captainsOis;

    private const string PowerKey = "A350_DISPLAY_OIS_LEFT_PWR";   // the captain's outer unit, where the captain's OIS is at place 0

    public A350UnitStatesFreshnessTests()
    {
        _def = new IniBuildsA350Definition
        {
            Clock = () => _now,
            CanLand = _ => true,
            Send = (_, _) => { },
            ReRead = (_, _) => { },
            Cached = (_, key) => _cache.TryGetValue(key, out var v) ? v : null,
            IsMuted = _ => false,
        };
        _def.Attach(_sim);
        foreach (var name in IniBuildsA350Definition.AllOisPlaceVars())
            _cache[_def.KeyForInput(name)] = 0;   // the captain's OIS on its own outer screen, nothing else
        _captainsOis = _def.EfbOisGate(false, _sim, new SpeechCapture());
    }

    private string? State(string row) => _def.TryDescribeControlState(row, out var text) ? text : null;

    /// <summary>A reading of the six units, every one in <paramref name="duState"/> (0 off, 2 on), as the display service hands it on.</summary>
    private void Units(int duState)
    {
        _def.UnitStates.Note(Enumerable.Range(1, 6).Select(t => new A350UnitFacts(t * 1000, t, duState, 9, 9, 0, 0)).ToList(), DateTime.UtcNow);
        _def.NoteUnitsRead();
    }

    [Fact]
    public void A_flight_load_leaves_the_readers_no_state_and_raises_changed()
    {
        Units(0);
        Assert.Equal("Off", State(PowerKey));
        Assert.Equal(IniBuildsA350Definition.OisScreenOff, _captainsOis()?.Said);
        var changed = new List<string>();
        _def.UnitStates.Changed += keys => changed.AddRange(keys);

        _def.OnSimContextReset();

        Assert.Null(State(PowerKey));   // no state, as before the first reading: a press says "pressed"
        Assert.Null(_captainsOis());   // the gate open
        // The event fires for it. Whether the panel repaints is MainForm's: today RefreshDescribedState returns early when a row has
        // no state, so a painted label stays as it was (a deferred finding); this test proves only the event and the readers.
        Assert.Contains(PowerKey, changed);
        Units(2);
        Assert.Equal("On", State(PowerKey));
    }

    [Fact]
    public void A_state_is_not_read_once_the_readings_have_stopped()
    {
        Units(0);
        _now += (long)A350PfdMonitor.MaxAge.TotalMilliseconds;
        Assert.Equal("Off", State(PowerKey));   // still young enough
        Assert.Equal(IniBuildsA350Definition.OisScreenOff, _captainsOis()?.Said);

        _now += 1;   // no reading since: the readings have stopped
        Assert.Null(State(PowerKey));
        Assert.Null(_captainsOis());   // a stale "Off" withholds no OIS page

        Units(0);   // the readings come back
        Assert.Equal("Off", State(PowerKey));
        Assert.Equal(IniBuildsA350Definition.OisScreenOff, _captainsOis()?.Said);
    }

    [Fact]
    public void Before_any_reading_there_is_no_state()
    {
        Assert.Null(State(PowerKey));
        Assert.Null(_captainsOis());
    }
}
