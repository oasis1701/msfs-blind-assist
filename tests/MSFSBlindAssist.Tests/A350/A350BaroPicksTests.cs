using MSFSBlindAssist.Forms.A350;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>Plan 28 task 3: what the altimeter window's Mode and Unit picks press.</summary>
public class A350BaroPicksTests
{
    /// <summary>The two sides' unit keys as the cockpit answers them: a press moves its side, or both when linked; a fresh read can
    /// still show the value from before the last press for <see cref="Lag"/> more reads, and takes <see cref="ReadMs"/> of the
    /// clock; the poll's delay moves the clock too.</summary>
    private sealed class Cockpit
    {
        public readonly bool?[] Unit;
        public bool Linked;
        public int Lag;
        public readonly bool[] Moves = { true, true };
        /// <summary>A side unread after a press (its fresh reads answer nothing).</summary>
        public int UnreadAfterPress;
        public readonly List<int> Pressed = new();
        public readonly List<string> Said = new();
        public int Waits;
        public long Now;
        public int ReadMs;
        public bool Closed;
        /// <summary>The next fresh read after a press waits until <see cref="Release"/>: a run in flight.</summary>
        public bool HoldNextRead;
        private TaskCompletionSource? _held;
        private bool?[] _before;
        private int _lagLeft;
        private A350UnitPicker? _picker;

        public Cockpit(bool? captain, bool? firstOfficer)
        {
            Unit = new[] { captain, firstOfficer };
            _before = (bool?[])Unit.Clone();
        }

        /// <summary>Every fresh read, by side, in order.</summary>
        public readonly List<int> Reads = new();

        public async Task<bool?> Fresh(int side)
        {
            Reads.Add(side);
            if (HoldNextRead && Pressed.Count > 0)
            {
                HoldNextRead = false;
                _held = new TaskCompletionSource();
                await _held.Task;
            }
            Now += ReadMs;
            if (Pressed.Count > 0 && side == UnreadAfterPress) return null;
            if (_lagLeft > 0)
            {
                _lagLeft--;
                return _before[side - 1];
            }
            return Unit[side - 1];
        }

        public void Release() => _held!.SetResult();

        /// <summary>The held read fails: the run in flight throws.</summary>
        public void Fail() => _held!.SetException(new InvalidOperationException("read failed"));

        /// <summary>A set of a side's unit selector (2.0.0: 0 inches, 1 hectopascals): the side shows the unit set, or both when linked.</summary>
        public void Press(int side, bool inches)
        {
            Pressed.Add(side);
            _before = (bool?[])Unit.Clone();
            _lagLeft = Lag;
            if (!Moves[side - 1]) return;
            foreach (int s in Linked ? new[] { 1, 2 } : new[] { side })
                Unit[s - 1] = inches;
        }

        public Task Delay(int ms)
        {
            Assert.Equal(A350BaroPicks.UnitPollMs, ms);
            Waits++;
            Now += ms;
            return Task.CompletedTask;
        }

        public Task<string?> Pick(bool inches) => A350BaroPicks.SetUnitAsync(inches, Fresh, Press, Delay, () => Now, () => Closed);

        /// <summary>The window's way: picks serialized and coalesced, what the last pick's run says said.</summary>
        public A350UnitPicker Picker => _picker ??= new A350UnitPicker(Fresh, Press, Delay, () => Now, () => Closed, Said.Add);
    }

    // Follow-up R17.2: two picks in quick succession (inches, then back) run one after the other and end on the last pick; the
    // superseded run says nothing and presses nothing more.
    [Fact]
    public async Task Two_quick_picks_end_on_the_last_one()
    {
        var cockpit = new Cockpit(false, false) { HoldNextRead = true };
        var first = cockpit.Picker.PickAsync(true);   // presses side 1, then waits for its read
        Assert.Equal(new[] { 1 }, cockpit.Pressed);
        var second = cockpit.Picker.PickAsync(false);   // coalesced: no second run while the first is in flight
        Assert.True(second.IsCompleted);
        Assert.Equal(new[] { 1 }, cockpit.Pressed);
        cockpit.Release();
        await first;
        Assert.Equal(new bool?[] { false, false }, cockpit.Unit);
        Assert.Equal(new[] { 1, 1 }, cockpit.Pressed);   // side 2 never pressed for the superseded pick
        Assert.True(cockpit.Said.Count <= 1);
        Assert.Equal(2, cockpit.Picker.Runs);
    }

    // R18.2: a superseded run stops before side 2's fresh read, so the last pick's run is not kept waiting by it.
    [Fact]
    public async Task A_superseded_run_reads_nothing_after_its_stop_point()
    {
        var cockpit = new Cockpit(false, false) { HoldNextRead = true };
        var first = cockpit.Picker.PickAsync(true);
        _ = cockpit.Picker.PickAsync(false);
        cockpit.Release();
        await first;
        // Run 1: the decision read of side 1 and its wait after the press; run 2: side 1's decision, its wait, then side 2.
        Assert.Equal(new[] { 1, 1, 1, 1, 2 }, cockpit.Reads);
    }

    // R18.1 and R18.3: the picker is busy while a run is in flight or a pick waits; a run that throws takes the waiting pick with
    // it (nothing sits in the picker with nothing running), and the next pick runs as usual.
    [Fact]
    public async Task A_run_that_throws_clears_the_waiting_pick()
    {
        var cockpit = new Cockpit(false, false) { HoldNextRead = true };
        Assert.False(cockpit.Picker.Busy);
        var first = cockpit.Picker.PickAsync(true);
        Assert.True(cockpit.Picker.Busy);
        _ = cockpit.Picker.PickAsync(false);
        cockpit.Fail();
        await Assert.ThrowsAsync<InvalidOperationException>(() => first);
        Assert.False(cockpit.Picker.Busy);
        Assert.Equal(1, cockpit.Picker.Runs);
        Assert.Empty(cockpit.Said);
        await cockpit.Picker.PickAsync(false);   // the cockpit shows side 1 on inches: the new pick presses it back
        Assert.Equal(2, cockpit.Picker.Runs);
        Assert.Equal(new[] { 1, 1 }, cockpit.Pressed);
        Assert.Equal(new bool?[] { false, false }, cockpit.Unit);
        Assert.False(cockpit.Picker.Busy);
    }

    [Fact]
    public async Task Picks_made_while_a_run_waits_are_coalesced()
    {
        var cockpit = new Cockpit(false, false) { HoldNextRead = true };
        var first = cockpit.Picker.PickAsync(true);
        _ = cockpit.Picker.PickAsync(false);
        _ = cockpit.Picker.PickAsync(true);
        cockpit.Release();
        await first;
        Assert.Equal(2, cockpit.Picker.Runs);   // the first, then one for the last pick
        Assert.Equal(new bool?[] { true, true }, cockpit.Unit);
        Assert.Equal(new[] { 1, 2 }, cockpit.Pressed);
        Assert.Empty(cockpit.Said);
    }

    // Only the run for the last pick speaks: a superseded run's words are dropped.
    [Fact]
    public async Task Only_the_last_picks_run_says_its_outcome()
    {
        var cockpit = new Cockpit(false, false) { HoldNextRead = true };
        cockpit.Moves[0] = false;
        var first = cockpit.Picker.PickAsync(true);
        _ = cockpit.Picker.PickAsync(true);
        cockpit.Release();
        await first;
        Assert.Equal(new[] { "Baro unit not changed" }, cockpit.Said);
    }

    [Fact]
    public async Task A_closed_window_presses_nothing_more_and_says_nothing()
    {
        var cockpit = new Cockpit(false, false) { HoldNextRead = true };
        var run = cockpit.Picker.PickAsync(true);
        cockpit.Closed = true;
        cockpit.Release();
        await run;
        Assert.Equal(new[] { 1 }, cockpit.Pressed);
        Assert.Empty(cockpit.Said);
        await cockpit.Picker.PickAsync(false);
        Assert.Equal(new[] { 1 }, cockpit.Pressed);
    }

    // R17.1: a read that answers late, inside its timeout, is used; each side's wait is bounded by the clock, not by counting
    // the poll's delays.
    [Fact]
    public async Task A_late_read_is_used_and_the_wait_is_bounded_by_the_clock()
    {
        var late = new Cockpit(false, false) { ReadMs = 1500 };
        Assert.Null(await late.Pick(true));
        Assert.Equal(new bool?[] { true, true }, late.Unit);

        var stuck = new Cockpit(false, false) { ReadMs = 1000 };
        stuck.Moves[0] = false;
        Assert.Equal("Baro unit not changed", await stuck.Pick(true));
        // The decision read (1 s), then reads after the press until 2.5 s have passed since it: the last read began before then.
        Assert.InRange(stuck.Now, 1000 + A350BaroPicks.UnitWaitMs, 1000 + A350BaroPicks.UnitWaitMs + 1000 + A350BaroPicks.UnitPollMs);
    }

    [Fact]
    public void The_panels_words_map_to_a_pick_and_unread_maps_to_none()
    {
        Assert.True(A350BaroPicks.IsStd("STD"));
        Assert.False(A350BaroPicks.IsStd("QNH"));
        Assert.Null(A350BaroPicks.IsStd(null));
        Assert.True(A350BaroPicks.IsInches("Inches"));
        Assert.False(A350BaroPicks.IsInches("Hectopascals"));
        Assert.Null(A350BaroPicks.IsInches("Off"));
    }

    [Fact]
    public async Task Both_sides_on_the_other_unit_and_unlinked_press_both()
    {
        var cockpit = new Cockpit(false, false);
        Assert.Null(await cockpit.Pick(true));
        Assert.Equal(new[] { 1, 2 }, cockpit.Pressed);
        Assert.Equal(new bool?[] { true, true }, cockpit.Unit);
    }

    [Fact]
    public async Task A_linked_pair_is_pressed_once()
    {
        var cockpit = new Cockpit(false, false) { Linked = true };
        Assert.Null(await cockpit.Pick(true));
        Assert.Equal(new[] { 1 }, cockpit.Pressed);
    }

    // Final review I2: the cockpit's reads lag a press (the 1 Hz stream); with LINKED INSTR one press moved both sides, and a
    // read of the first officer's side planned from a stale value pressed it again and flipped both back.
    [Fact]
    public async Task A_linked_pair_read_stale_after_its_press_is_pressed_once()
    {
        var cockpit = new Cockpit(false, false) { Linked = true, Lag = 3 };
        Assert.Null(await cockpit.Pick(true));
        Assert.Equal(new[] { 1 }, cockpit.Pressed);
        Assert.Equal(new bool?[] { true, true }, cockpit.Unit);
        Assert.Equal(3, cockpit.Waits);   // read again until the captain's side showed the unit
    }

    [Fact]
    public async Task An_unlinked_pair_read_stale_presses_each_side_once()
    {
        var cockpit = new Cockpit(true, true) { Lag = 2 };
        Assert.Null(await cockpit.Pick(false));
        Assert.Equal(new[] { 1, 2 }, cockpit.Pressed);
        Assert.Equal(new bool?[] { false, false }, cockpit.Unit);
    }

    [Fact]
    public async Task Sides_already_on_the_unit_press_nothing()
    {
        var cockpit = new Cockpit(false, false);
        Assert.Null(await cockpit.Pick(false));
        Assert.Empty(cockpit.Pressed);
    }

    [Fact]
    public async Task An_unread_side_presses_nothing_and_says_so()
    {
        var unread = new Cockpit(null, null);
        Assert.Equal("Baro unit not available", await unread.Pick(true));
        Assert.Empty(unread.Pressed);
        // Side 1 reads, side 2 does not: side 1 is pressed (it was read), side 2 is not.
        var half = new Cockpit(false, null);
        Assert.Equal("Baro unit not available", await half.Pick(true));
        Assert.Equal(new[] { 1 }, half.Pressed);
    }

    // Deferred 4: side 1 unread after its own press: nothing is known of it, so side 2 is left alone.
    [Fact]
    public async Task Side_one_unread_after_its_press_leaves_side_two_unpressed()
    {
        var cockpit = new Cockpit(false, false) { UnreadAfterPress = 1 };
        Assert.Equal("Baro unit not available", await cockpit.Pick(true));
        Assert.Equal(new[] { 1 }, cockpit.Pressed);
    }

    [Fact]
    public async Task A_side_that_never_moves_is_said_and_nothing_more_is_pressed()
    {
        var stuck = new Cockpit(false, false);
        stuck.Moves[0] = false;
        Assert.Equal("Baro unit not changed", await stuck.Pick(true));
        Assert.Equal(new[] { 1 }, stuck.Pressed);
        Assert.Equal(A350BaroPicks.UnitWaitMs / A350BaroPicks.UnitPollMs, stuck.Waits);   // about 2.5 s of reads

        var second = new Cockpit(false, false);
        second.Moves[1] = false;
        Assert.Equal("Baro unit not changed", await second.Pick(true));
        Assert.Equal(new[] { 1, 2 }, second.Pressed);
    }

    // Deferred 5: the 500 ms follow leaves the boxes alone while a list is dropped down, and just after a pick.
    [Fact]
    public void The_follow_waits_for_a_closed_list_and_a_settled_pick()
    {
        Assert.True(A350BaroPicks.MaySeed(false, TimeSpan.FromSeconds(1.5)));
        Assert.False(A350BaroPicks.MaySeed(true, TimeSpan.FromSeconds(60)));
        Assert.False(A350BaroPicks.MaySeed(false, TimeSpan.FromSeconds(1.4)));
    }

    [Fact]
    public void Std_pushes_both_sides_and_qnh_pulls_both()
    {
        var rows = new List<string>();
        A350BaroPicks.SetMode(true, rows.Add);
        A350BaroPicks.SetMode(false, rows.Add);
        Assert.Equal(new[]
        {
            "A350_EFIS_QNH_PRESSURE_SELECTOR_LEFT_PUSH", "A350_EFIS_QNH_PRESSURE_SELECTOR_RIGHT_PUSH",
            "A350_EFIS_QNH_PRESSURE_SELECTOR_LEFT_PULL", "A350_EFIS_QNH_PRESSURE_SELECTOR_RIGHT_PULL",
        }, rows);
    }
}
