using MSFSBlindAssist.Aircraft.A350;
using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>The display power keys show their display unit's state: the latest facts of the six units, as the display service
/// reads them.</summary>
public class A350UnitStatesTests
{
    private static readonly DateTime At = new(2026, 12, 19, 12, 0, 0, DateTimeKind.Utc);

    // Display types: 1 captain PFD, 2 first officer PFD, 3 captain ND, 4 first officer ND, 5 EWD, 6 SD, 7 captain MFD, 9 blank.
    private static A350UnitFacts Fact(int duType, int state, int left = 9, int right = 9) =>
        new(duType * 1000, duType, state, left, right, left * 10, right * 10);

    /// <summary>All six units, in one state, each showing its home displays.</summary>
    private static List<A350UnitFacts> Cockpit(int state = 2) => new()
    {
        Fact(1, state), Fact(2, state, 1, 3), Fact(3, state, 5, 6), Fact(4, state, 7, 9), Fact(5, state, 2, 4), Fact(6, state),
    };

    [Theory]
    [InlineData(2, "On", A350UnitState.On)] [InlineData(0, "Off", A350UnitState.Off)]
    [InlineData(1, "Starting", A350UnitState.Starting)] [InlineData(3, "Failed", A350UnitState.Failed)]
    public void A_power_key_reads_its_units_state(int duState, string word, A350UnitState state)
    {
        var states = new A350UnitStates();
        states.Note(Cockpit(duState), At);
        foreach (var (key, unit) in A350UnitStates.PowerKeys)
        {
            Assert.Equal(state, states.StateOf(unit));
            Assert.Equal(word, A350ButtonStates.PowerKeyState(key, states));
        }
    }

    [Fact]
    public void Each_power_key_reads_only_its_own_unit()
    {
        var facts = Cockpit();
        facts[1] = Fact(2, 0, 1, 3);   // the captain's inner unit off
        var states = new A350UnitStates();
        states.Note(facts, At);
        Assert.Equal("Off", A350ButtonStates.PowerKeyState("A350_DISPLAY_EFIS_LEFT_PWR", states));
        Assert.Equal("On", A350ButtonStates.PowerKeyState("A350_DISPLAY_EFIS_RIGHT_PWR", states));
        Assert.Equal("On", A350ButtonStates.PowerKeyState("A350_DISPLAY_SD_PWR", states));
    }

    [Fact]
    public void A_power_key_with_no_reading_shows_no_state()
    {
        var states = new A350UnitStates();
        foreach (var (key, unit) in A350UnitStates.PowerKeys)
        {
            Assert.Null(states.StateOf(unit));
            Assert.Null(A350ButtonStates.PowerKeyState(key, states));
        }
        // A reading whose state number is not one the tables know is no state either, never "Off".
        states.Note(new[] { Fact(1, 7) }, At);
        Assert.Null(states.StateOf(A350Unit.OuterLeft));
        Assert.Null(A350ButtonStates.PowerKeyState("A350_DISPLAY_OIS_LEFT_PWR", states));
        // A row that is no power key has none.
        Assert.Null(A350ButtonStates.PowerKeyState("A350_FCU_SPD_MACH", states));
    }

    private static List<string[]> Changes(A350UnitStates states)
    {
        var seen = new List<string[]>();
        states.Changed += keys => seen.Add(keys.OrderBy(k => k, StringComparer.Ordinal).ToArray());
        return seen;
    }

    [Fact]
    public void A_reading_that_changes_a_unit_names_its_power_key()
    {
        var states = new A350UnitStates();
        states.Note(Cockpit(), At);
        var seen = Changes(states);
        var facts = Cockpit();
        facts[1] = Fact(2, 0, 1, 3);   // the captain's inner unit goes off
        states.Note(facts, At);
        Assert.Equal(new[] { new[] { "A350_DISPLAY_EFIS_LEFT_PWR" } }, seen);
    }

    [Fact]
    public void A_reading_that_changes_nothing_names_no_key()
    {
        var states = new A350UnitStates();
        states.Note(Cockpit(), At);
        var seen = Changes(states);
        states.Note(Cockpit(), At.AddSeconds(1));
        states.Note(null!, At);
        Assert.Empty(seen);
    }

    [Fact]
    public void The_first_reading_names_every_key_that_has_a_state()
    {
        var states = new A350UnitStates();
        var seen = Changes(states);
        states.Note(new[] { Fact(1, 2), Fact(3, 7) }, At);   // a unit with a state number nobody knows has none to show
        Assert.Equal(new[] { new[] { "A350_DISPLAY_OIS_LEFT_PWR" } }, seen);
        seen.Clear();
        states.Note(Cockpit(), At);
        Assert.Equal(5, seen.Single().Length);   // the other five; the first stays as it was
    }

    [Fact]
    public void Every_power_key_of_the_map_has_a_unit()
    {
        var map = A350ControlMap.Load();
        var keys = map.Controls.Select(c => c.Key)
            .Where(k => k.StartsWith("A350_DISPLAY_", StringComparison.Ordinal) && k.EndsWith("_PWR", StringComparison.Ordinal))
            .OrderBy(k => k, StringComparer.Ordinal).ToList();
        Assert.Equal(6, keys.Count);
        Assert.Equal(keys, A350UnitStates.PowerKeys.Keys.OrderBy(k => k, StringComparer.Ordinal).ToList());
        Assert.Equal(6, A350UnitStates.PowerKeys.Values.Distinct().Count());
    }

    [Fact]
    public void The_power_keys_name_the_units_the_aircraft_powers()
    {
        Assert.Equal(A350Unit.OuterLeft, A350UnitStates.PowerKeys["A350_DISPLAY_OIS_LEFT_PWR"]);
        Assert.Equal(A350Unit.InnerLeft, A350UnitStates.PowerKeys["A350_DISPLAY_EFIS_LEFT_PWR"]);
        Assert.Equal(A350Unit.CenterUpper, A350UnitStates.PowerKeys["A350_DISPLAY_SD_PWR"]);
        Assert.Equal(A350Unit.CenterLower, A350UnitStates.PowerKeys["A350_DISPLAY_PFDND_MFD_PWR"]);
        Assert.Equal(A350Unit.InnerRight, A350UnitStates.PowerKeys["A350_DISPLAY_EFIS_RIGHT_PWR"]);
        Assert.Equal(A350Unit.OuterRight, A350UnitStates.PowerKeys["A350_DISPLAY_OIS_RIGHT_PWR"]);
    }

    [Fact]
    public void A_null_or_short_reading_never_breaks_the_cache()
    {
        var states = new A350UnitStates();
        states.Note(Cockpit(), At);
        states.Note(null!, At);   // a service that handed nothing: the last reading stays
        Assert.Equal(A350UnitState.On, states.StateOf(A350Unit.CenterUpper));

        states.Note(new[] { Fact(3, 0, 5, 6) }, At);   // a short list: only the unit it names has a state
        Assert.Equal(A350UnitState.Off, states.StateOf(A350Unit.CenterUpper));
        Assert.Null(states.StateOf(A350Unit.InnerLeft));

        states.Note(Array.Empty<A350UnitFacts>(), At);
        Assert.Null(states.StateOf(A350Unit.CenterUpper));
    }

    [Fact]
    public void A_reading_while_another_thread_asks_breaks_nothing()
    {
        var states = new A350UnitStates();
        var on = Cockpit(2);
        var off = Cockpit(0);
        int writing = 1;
        var writer = Task.Run(() =>
        {
            for (int i = 0; i < 20000; i++) states.Note(i % 2 == 0 ? on : off, At);
            Volatile.Write(ref writing, 0);
        });
        while (Volatile.Read(ref writing) == 1)
        {
            foreach (var unit in A350UnitStates.PowerKeys.Values) _ = states.StateOf(unit);
        }
        writer.Wait();
        Assert.Equal(A350UnitState.Off, states.StateOf(A350Unit.InnerLeft));   // the last write (an odd count) was the Off cockpit
    }
}
