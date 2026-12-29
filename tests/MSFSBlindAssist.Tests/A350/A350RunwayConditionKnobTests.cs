using MSFSBlindAssist.Aircraft.A350;
using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>
/// The runway condition rows follow the cockpit's own knob (the owner's design, 2026-12-20): pull opens the menu, each step in the
/// combo is one click, push takes the item. Nothing but the E/WD's menu says what the aircraft holds, so every state here comes
/// from a reading of it (<see cref="A350RunwayConditionMenu"/>), the app's own sends included: nothing is assumed to have landed.
/// <para>The cockpit here is a model of what was measured on 2.0.0 (a pull opens the menu, a click moves the highlight by one while
/// it is open and does nothing while it is closed, a push closes it); how the real aircraft answers each send is for a run in the
/// aircraft.</para>
/// </summary>
public class A350RunwayConditionKnobTests
{
    private const string Pull = "1 (>B:AIRLINER_LDG_RWY_COND_BRK_ACTION_SELECTOR_PULL_Set)";
    private const string Push = "1 (>B:AIRLINER_LDG_RWY_COND_BRK_ACTION_SELECTOR_PUSH_Set)";
    private const string TowardDry = "1 (>B:AIRLINER_LDG_RWY_COND_BRK_ACTION_SELECTOR_Set)";
    private const string TowardIce = "-1 (>B:AIRLINER_LDG_RWY_COND_BRK_ACTION_SELECTOR_Set)";
    private const string PushPressed = "Runway condition knob push pressed";

    /// <summary>Time the test moves: each wait ends when the test has advanced past it, in the order they fall due.</summary>
    private sealed class FakeTime
    {
        private readonly List<(long Due, TaskCompletionSource Wait)> _waits = new();
        public long Now { get; private set; }

        public Task Delay(int ms)
        {
            var wait = new TaskCompletionSource();
            _waits.Add((Now + ms, wait));
            return wait.Task;
        }

        public void Advance(int ms)
        {
            long end = Now + ms;
            while (_waits.Where(w => w.Due <= end).OrderBy(w => w.Due).Select(w => ((long, TaskCompletionSource)?)w).FirstOrDefault() is { } next)
            {
                _waits.Remove(next);
                Now = next.Item1;
                next.Item2.SetResult();
            }
            Now = end;
        }
    }

    /// <summary>The knob and the E/WD as measured: what each send does, and what a display tick then reads.</summary>
    private sealed class Cockpit
    {
        private readonly FakeTime _time;
        public Cockpit(FakeTime time) => _time = time;

        public bool Open, Dark, NoCyan, Stalled, NoReader, IgnorePull, IgnorePush, LoseNextClick;
        public int Code = 6;
        public readonly List<(string Rpn, long At)> Sends = new();

        /// <summary>What the next tick's reading shows in place of the E/WD as it is: a reading that spans two frames ([A350-2]),
        /// so the title, a row's words or the whole draw are missing from it. That one tick only.</summary>
        public A350RunwayConditionMenu? Torn;

        /// <summary>The reading the last tick kept; none since the last send until a tick reads again.</summary>
        private A350RunwayConditionMenu? _reading;

        public IEnumerable<string> Sent => Sends.Select(s => s.Rpn);

        public void Send(string rpn)
        {
            Sends.Add((rpn, _time.Now));
            _reading = null;
            switch (rpn)
            {
                case Pull: Open |= !IgnorePull; break;
                case Push: Open &= IgnorePush; break;
                case TowardDry or TowardIce when Open && LoseNextClick: LoseNextClick = false; break;
                case TowardDry when Open: Code = Math.Min(6, Code + 1); break;   // stops at each end
                case TowardIce when Open: Code = Math.Max(1, Code - 1); break;
            }
        }

        /// <summary>A display tick read the E/WD: a new reading, kept until the next one.</summary>
        public void Tick()
        {
            if (Stalled) return;
            _reading = Torn
                ?? (Dark ? new A350RunwayConditionMenu(A350RunwayMenuState.Dark)
                : !Open ? new A350RunwayConditionMenu(A350RunwayMenuState.Closed)
                : new A350RunwayConditionMenu(A350RunwayMenuState.Open, NoCyan ? null : Code));
            Torn = null;
        }

        /// <summary>The kept reading, the same one each time it is asked for, as the display monitor hands it.</summary>
        public A350RunwayConditionMenu? Read() => NoReader ? new A350RunwayConditionMenu(A350RunwayMenuState.NotRead) : _reading;
    }

    private readonly FakeTime _time = new();
    private readonly Cockpit _cockpit;
    private readonly List<string> _said = new();
    /// <summary>What was said of a pull, turn or push nobody made from the app's rows: the call-outs their Ctrl+M row mutes.</summary>
    private readonly List<string> _calledOut = new();
    private int _comboChanges;
    private readonly A350RunwayConditionKnob _knob;

    public A350RunwayConditionKnobTests()
    {
        _cockpit = new Cockpit(_time);
        _knob = new A350RunwayConditionKnob(_cockpit.Send, _cockpit.Read, _time.Delay,
            (line, own) => { _said.Add(line); if (!own) _calledOut.Add(line); }, () => _comboChanges++);
    }

    /// <summary>One display tick: the E/WD read, then handed to the knob, as MainForm does.</summary>
    private void Tick()
    {
        _cockpit.Tick();
        _knob.Follow();
    }

    /// <summary>The menu read closed, by two readings that agree: one alone is not taken.</summary>
    private void ReadClosed()
    {
        Tick();
        Tick();
        Assert.Empty(_said);
    }

    private static A350RunwayConditionMenu Reading(A350RunwayMenuState state) => new(state);

    private string[] Items => _knob.Items.Select(i => i.Value).ToArray();

    private static readonly string[] SixCodes =
    {
        "6, dry", "5, wet, good", "4, compacted snow, good to medium", "3, snow or slippery when wet, medium",
        "2, standing water or slush, medium to poor", "1, ice, poor",
    };

    /// <summary>The menu open and read, on <paramref name="code"/>, with nothing said or sent yet.</summary>
    private void OpenOn(int code)
    {
        _cockpit.Open = true;
        _cockpit.Code = code;
        Tick();   // a new flight's first reading: its baseline
        Assert.Empty(_said);
        Assert.Equal(code, _knob.Selected);
        _comboChanges = 0;
    }

    [Fact]
    public void With_the_menu_closed_the_combo_is_empty()
    {
        Tick();
        Tick();
        Assert.Empty(Items);
        Assert.Null(_knob.Selected);
        Assert.Empty(_said);
        Assert.Empty(_cockpit.Sent);
        Assert.Equal(0, _comboChanges);
    }

    [Theory]
    [InlineData(6, "Runway condition menu open: 6, dry")]
    [InlineData(3, "Runway condition menu open: 3, snow or slippery when wet, medium")]
    public void A_pull_opens_the_menu_and_the_combo_stands_on_the_code_the_aircraft_holds(int held, string said)
    {
        _cockpit.Code = held;
        ReadClosed();
        _knob.Pull();
        Assert.Equal(new[] { Pull }, _cockpit.Sent);
        Assert.Empty(Items);   // nothing read since the pull yet: nothing is assumed
        Tick();
        Assert.Equal(SixCodes, Items);   // as the menu lists them, DRY at the top
        Assert.Equal(held, _knob.Selected);
        Assert.Equal(new[] { said }, _said);
        Assert.Empty(_calledOut);   // the answer to the row's own press: no Ctrl+M row mutes it
        Assert.Equal(1, _comboChanges);
        Tick();
        Assert.Single(_said);   // once
    }

    [Fact]
    public void A_pull_made_in_the_cockpit_fills_the_combo_the_same_way()
    {
        ReadClosed();
        _cockpit.Open = true;   // nobody pressed the app's row
        Tick();
        Assert.Equal(SixCodes, Items);
        Assert.Equal(new[] { "Runway condition menu open: 6, dry" }, _said);
        Assert.Equal(_said, _calledOut);   // a call-out of what the pilot did not do from the app
        Assert.Empty(_cockpit.Sent);
    }

    [Fact]
    public void A_new_flights_first_reading_is_its_baseline()
    {
        _cockpit.Open = true;
        _cockpit.Code = 4;
        Tick();
        Assert.Equal(SixCodes, Items);
        Assert.Equal(4, _knob.Selected);
        Assert.Empty(_said);
    }

    [Fact]
    public void Each_step_in_the_combo_is_one_click_and_a_step_that_landed_says_nothing()
    {
        OpenOn(6);
        _knob.Pick(5);
        Assert.Equal(new[] { TowardIce }, _cockpit.Sent);
        Assert.Equal(5, _knob.Selected);   // the combo keeps the pick while its click is not read back
        _time.Advance(2000);
        Assert.Single(_cockpit.Sent);
        Tick();
        Assert.Equal(5, _knob.Selected);
        Assert.Equal(5, _cockpit.Code);
        Assert.Empty(_said);   // the screen reader read the combo's new item
        Assert.Equal(0, _comboChanges);
        _knob.Pick(6);
        Assert.Equal(new[] { TowardIce, TowardDry }, _cockpit.Sent);
        Tick();
        Assert.Equal(6, _cockpit.Code);
        Assert.Empty(_said);
    }

    // A jump (Home, End, a letter key, the open list) is as many clicks, one after another, never a pull or a push.
    [Fact]
    public void A_jump_of_several_items_is_that_many_clicks_each_300_ms_after_the_last()
    {
        OpenOn(6);
        _knob.Pick(1);
        Assert.Single(_cockpit.Sent);
        _time.Advance(299);
        Assert.Single(_cockpit.Sent);
        _time.Advance(1);
        Assert.Equal(2, _cockpit.Sent.Count());
        _time.Advance(5000);
        Assert.Equal(Enumerable.Repeat(TowardIce, 5), _cockpit.Sent);
        Assert.Equal(new long[] { 0, 300, 600, 900, 1200 }, _cockpit.Sends.Select(s => s.At));
        Tick();
        Assert.Equal(1, _cockpit.Code);
        Assert.Equal(1, _knob.Selected);
        Assert.Empty(_said);
    }

    [Fact]
    public void A_click_that_was_lost_puts_the_combo_back_on_what_the_aircraft_holds_said_once()
    {
        OpenOn(6);
        _cockpit.LoseNextClick = true;
        _knob.Pick(5);
        _time.Advance(300);
        Tick();
        Assert.Equal(6, _knob.Selected);
        Assert.Equal(1, _comboChanges);
        Assert.Equal(new[] { "Runway condition menu shows 6, dry" }, _said);
        Assert.Empty(_calledOut);   // the correction of the pilot's own step: always said
        Assert.Single(_cockpit.Sent);   // no click of the app's own to make up for it
        Tick();
        Assert.Single(_said);
    }

    [Fact]
    public void One_click_lost_in_a_jump_leaves_the_combo_on_the_item_reached()
    {
        OpenOn(6);
        _cockpit.LoseNextClick = true;
        _knob.Pick(3);
        _time.Advance(2000);
        Tick();
        Assert.Equal(4, _knob.Selected);
        Assert.Equal(new[] { "Runway condition menu shows 4, compacted snow, good to medium" }, _said);
    }

    // The failure of 2026-12-20: picks about 2.5 s apart cut each other's click sequences short. A later pick only moves the
    // target the clicks walk to.
    [Fact]
    public void A_later_pick_takes_the_walk_over_and_no_click_is_sent_twice()
    {
        OpenOn(6);
        _knob.Pick(2);
        _time.Advance(300);   // two clicks out, on the way to 2
        _knob.Pick(5);
        _time.Advance(5000);
        Assert.Equal(new[] { TowardIce, TowardIce, TowardDry }, _cockpit.Sent);
        Tick();
        Assert.Equal(5, _cockpit.Code);
        Assert.Equal(5, _knob.Selected);
        Assert.Empty(_said);
    }

    [Fact]
    public void The_knob_turned_in_the_cockpit_moves_the_combo_and_is_said()
    {
        OpenOn(6);
        _cockpit.Code = 4;
        Tick();
        Assert.Equal(4, _knob.Selected);
        Assert.Equal(1, _comboChanges);
        Assert.Equal(new[] { "Runway condition menu shows 4, compacted snow, good to medium" }, _said);
        Assert.Equal(_said, _calledOut);
    }

    [Fact]
    public void A_push_closes_the_menu_empties_the_combo_and_says_the_code_the_aircraft_holds()
    {
        OpenOn(6);
        _knob.Pick(5);
        _time.Advance(1000);
        Tick();
        _knob.Push(PushPressed);
        Assert.Equal(Push, _cockpit.Sent.Last());   // the step was read: nothing to wait for
        Assert.Equal(SixCodes, Items);   // not read closed yet
        Tick();   // closed is what the push just sent explains: taken from this one reading
        Assert.Empty(Items);
        Assert.Null(_knob.Selected);
        Assert.Equal(new[] { "Runway condition 5, wet, good" }, _said);   // in place of "... knob push pressed"
        Assert.Empty(_calledOut);
        Tick();
        Tick();
        Assert.Single(_said);
    }

    // The code a push takes is only known from the menu while it is open: a push right after a step goes out once that step is read.
    [Fact]
    public void A_push_right_after_a_step_waits_until_the_step_is_read_on_the_EWD()
    {
        OpenOn(6);
        _knob.Pick(5);
        _knob.Push(PushPressed);
        _time.Advance(2000);
        Assert.Equal(new[] { TowardIce }, _cockpit.Sent);
        Tick();
        Assert.Equal(new[] { TowardIce, Push }, _cockpit.Sent);
        Assert.Empty(_said);
        Tick();
        Assert.Equal(new[] { "Runway condition 5, wet, good" }, _said);
    }

    [Fact]
    public void A_push_after_a_lost_click_says_first_what_the_menu_shows_then_what_was_taken()
    {
        OpenOn(6);
        _cockpit.LoseNextClick = true;
        _knob.Pick(5);
        _knob.Push(PushPressed);
        _time.Advance(300);
        Tick();
        Tick();
        Assert.Equal(new[] { "Runway condition menu shows 6, dry", "Runway condition 6, dry" }, _said);
    }

    [Fact]
    public void A_push_made_in_the_cockpit_says_the_code_too()
    {
        OpenOn(5);
        _cockpit.Open = false;
        Tick();   // closed, and nothing the app sent explains it: one reading alone is not taken
        Assert.Equal(SixCodes, Items);
        Assert.Empty(_said);
        Tick();   // the next reading agrees
        Assert.Empty(Items);
        Assert.Equal(1, _comboChanges);
        Assert.Equal(new[] { "Runway condition 5, wet, good" }, _said);
        Assert.Equal(_said, _calledOut);
        Assert.Empty(_cockpit.Sent);
        Tick();
        Assert.Single(_said);
    }

    // The failure of 2026-12-20: a PULL sent 19 ms after a PUSH left the menu closed. A pull is held until a reading since the
    // push shows what the push did, whatever the time between the presses.
    [Fact]
    public void A_pull_right_after_a_push_waits_until_the_EWD_is_read_since_the_push()
    {
        OpenOn(6);
        _knob.Push(PushPressed);
        _knob.Pull();
        _time.Advance(5000);
        Assert.Equal(new[] { Push }, _cockpit.Sent);   // no timer lets it go
        Tick();
        Assert.Equal(new[] { Push, Pull }, _cockpit.Sent);
        Tick();
        Assert.Equal(new[] { "Runway condition 6, dry", "Runway condition menu open: 6, dry" }, _said);
        Assert.Equal(SixCodes, Items);
    }

    // "Did not open" is said of two readings that agree: one reading with no title may be torn across two frames.
    [Fact]
    public void A_pull_that_opens_no_menu_is_said_once_two_readings_agree()
    {
        ReadClosed();
        _cockpit.IgnorePull = true;
        _knob.Pull();
        Tick();
        Assert.Empty(_said);
        Tick();
        Assert.Equal(new[] { "Runway condition menu did not open." }, _said);
        Assert.Empty(_calledOut);
        Assert.Empty(Items);
        Assert.Single(_cockpit.Sent);   // never pulled again unasked
        Tick();
        Assert.Single(_said);
    }

    [Fact]
    public void A_pull_with_the_EWD_dark_says_why_once_and_the_combo_stays_empty()
    {
        _cockpit.Dark = true;
        Tick();
        Tick();
        _knob.Pull();
        Tick();
        Assert.Empty(_said);   // one dark reading alone is not taken
        Tick();
        Assert.Equal(new[] { "Runway condition menu not readable: the E/WD is dark." }, _said);
        Assert.Empty(Items);
        Tick();
        Tick();
        Assert.Single(_said);
    }

    [Fact]
    public void A_menu_that_shows_no_selected_row_leaves_the_combo_empty_and_says_why()
    {
        ReadClosed();
        _cockpit.NoCyan = true;
        _knob.Pull();
        Tick();
        Assert.Empty(_said);   // a row drawn in part reads the same: the next reading settles it
        Tick();
        Assert.Equal(new[] { "Runway condition menu not readable: no selected row was found." }, _said);
        Assert.Empty(Items);
    }

    // ---- one reading may be half updated ([A350-2], A350StableValue): only what such a reading cannot make up is taken
    // from one reading (the menu open with one whole cyan row; closed, when a push was just sent). Anything else is taken
    // when the next reading agrees, and until then nothing is said and the combo stays as it was. ----

    public static TheoryData<A350RunwayMenuState> TornCopies => new()
    {
        A350RunwayMenuState.Closed,    // the title missing from the reading
        A350RunwayMenuState.Open,      // a row drawn in part: open, no selected row
        A350RunwayMenuState.Dark,      // nothing drawn
        A350RunwayMenuState.NotRead,
    };

    [Theory]
    [MemberData(nameof(TornCopies))]
    public void A_torn_reading_between_two_good_ones_says_nothing_and_leaves_the_combo_as_it_was(A350RunwayMenuState torn)
    {
        OpenOn(5);
        _cockpit.Torn = Reading(torn);
        Tick();
        Assert.Equal(SixCodes, Items);
        Assert.Equal(5, _knob.Selected);
        Tick();   // the E/WD as it is: the menu open on 5, as before
        Tick();
        Assert.Empty(_said);
        Assert.Equal(SixCodes, Items);
        Assert.Equal(5, _knob.Selected);
        Assert.Equal(0, _comboChanges);
        Assert.Empty(_cockpit.Sent);
    }

    [Theory]
    [InlineData(A350RunwayMenuState.Open)]
    [InlineData(A350RunwayMenuState.Dark)]
    [InlineData(A350RunwayMenuState.NotRead)]
    public void A_torn_reading_with_the_menu_closed_says_nothing_either(A350RunwayMenuState torn)
    {
        ReadClosed();
        _cockpit.Torn = Reading(torn);
        Tick();
        Tick();
        Tick();
        Assert.Empty(_said);
        Assert.Empty(Items);
        Assert.Equal(0, _comboChanges);
    }

    // Review 2026-12-20: a row drawn in part after a step that landed said "no selected row was found".
    [Fact]
    public void A_row_drawn_in_part_after_a_step_that_landed_says_nothing()
    {
        OpenOn(6);
        _knob.Pick(5);
        _time.Advance(300);
        _cockpit.Torn = Reading(A350RunwayMenuState.Open);
        Tick();
        Assert.Empty(_said);
        Assert.Equal(5, _knob.Selected);   // the pick stands while its click is not read back
        Assert.Equal(SixCodes, Items);
        Tick();
        Assert.Empty(_said);
        Assert.Equal(5, _knob.Selected);
        Assert.Equal(0, _comboChanges);
    }

    [Fact]
    public void No_selected_row_after_a_step_is_said_once_the_next_reading_agrees()
    {
        OpenOn(6);
        _knob.Pick(5);
        _cockpit.NoCyan = true;
        Tick();
        Assert.Empty(_said);
        Assert.Equal(SixCodes, Items);
        Tick();
        Assert.Equal(new[] { "Runway condition menu not readable: no selected row was found." }, _said);
        Assert.Empty(Items);
    }

    // A tick that could not read the E/WD hands the reading before it on again: that is one reading, not two that agree.
    [Fact]
    public void The_same_reading_handed_on_again_is_not_a_second_reading()
    {
        OpenOn(5);
        _cockpit.Open = false;
        Tick();
        _knob.Follow();
        _knob.Follow();
        Assert.Empty(_said);
        Assert.Equal(SixCodes, Items);
        Tick();
        Assert.Equal(new[] { "Runway condition 5, wet, good" }, _said);
    }

    // A reading made before a send says nothing of what the send did: it agrees with no reading made after it.
    [Fact]
    public void A_reading_from_before_a_send_does_not_agree_with_one_after_it()
    {
        Tick();   // closed, one reading: not taken yet
        _cockpit.IgnorePull = true;
        _knob.Pull();
        Tick();   // closed again, the first reading since the pull
        Assert.Empty(_said);
        Tick();
        Assert.Equal(new[] { "Runway condition menu did not open." }, _said);
    }

    // A press that waits for the reading of the send before it is not let go by a reading that is not taken.
    [Fact]
    public void A_push_is_not_let_go_by_a_torn_reading_of_the_step_before_it()
    {
        OpenOn(6);
        _knob.Pick(5);
        _knob.Push(PushPressed);
        _time.Advance(1000);
        _cockpit.Torn = Reading(A350RunwayMenuState.Closed);
        Tick();
        Assert.Equal(new[] { TowardIce }, _cockpit.Sent);
        Assert.Empty(_said);
        Tick();   // the menu open on 5: the step is read
        Assert.Equal(new[] { TowardIce, Push }, _cockpit.Sent);
        Tick();
        Assert.Equal(new[] { "Runway condition 5, wet, good" }, _said);
    }

    // ---- a code is said only when the menu was read open on it until it closed (review 2026-12-20) ----

    [Theory]
    [InlineData(true, false)]    // the E/WD went dark with the menu open
    [InlineData(false, true)]    // the menu lost its selected row
    public void A_code_read_before_the_menu_could_no_longer_be_read_is_not_said_when_it_is_later_read_closed(bool dark, bool noCyan)
    {
        OpenOn(5);
        _cockpit.Dark = dark;
        _cockpit.NoCyan = noCyan;
        Tick();
        Tick();
        Assert.Empty(Items);
        _cockpit.Dark = _cockpit.NoCyan = false;
        _cockpit.Open = false;   // closed since, on whatever row: not read
        Tick();
        Tick();
        Tick();
        Assert.Empty(_said);
    }

    [Fact]
    public void A_code_read_before_the_EWD_could_not_be_read_is_not_said_after_a_push_either()
    {
        OpenOn(5);
        _cockpit.Stalled = true;
        _knob.Pick(4);
        _time.Advance(6000);   // no reading followed the click: given up
        Assert.Equal(new[] { "Runway condition menu not readable: the E/WD could not be read." }, _said);
        _cockpit.Stalled = false;
        _knob.Push(PushPressed);
        Tick();
        Assert.Equal(PushPressed, _said.Last());   // no code: whether the click landed was never read
    }

    [Fact]
    public void A_pull_no_reading_follows_gives_up_after_six_seconds_and_says_so()
    {
        Tick();
        _cockpit.Stalled = true;   // the reader stopped reading the E/WD
        _knob.Pull();
        Tick();
        _time.Advance(5999);
        Assert.Empty(_said);
        _time.Advance(1);
        Assert.Equal(new[] { "Runway condition menu not readable: the E/WD could not be read." }, _said);
        Assert.Empty(Items);
    }

    [Fact]
    public void With_nothing_reading_the_EWD_at_all_a_pull_says_so_at_once()
    {
        _cockpit.NoReader = true;
        _knob.Pull();
        Assert.Equal(new[] { Pull }, _cockpit.Sent);   // the knob is still pulled: it is the cockpit's
        Assert.Equal(new[] { "Runway condition menu not readable: the E/WD could not be read." }, _said);
        _time.Advance(10000);
        Assert.Single(_said);
    }

    [Fact]
    public void A_push_with_no_menu_read_open_is_confirmed_as_any_press()
    {
        ReadClosed();
        _knob.Push(PushPressed);
        Assert.Equal(new[] { Push }, _cockpit.Sent);
        Tick();
        Assert.Equal(new[] { PushPressed }, _said);
    }

    [Fact]
    public void A_push_that_leaves_the_menu_open_is_said()
    {
        OpenOn(4);
        _cockpit.IgnorePush = true;
        _knob.Push(PushPressed);
        Tick();
        Assert.Equal(new[] { "Runway condition menu did not close." }, _said);
        Assert.Equal(SixCodes, Items);
        Assert.Equal(4, _knob.Selected);
    }

    [Fact]
    public void A_pull_with_the_menu_already_open_says_what_it_is_open_on()
    {
        OpenOn(2);
        _knob.Pull();
        Tick();
        Assert.Equal(new[] { "Runway condition menu open: 2, standing water or slush, medium to poor" }, _said);
    }

    [Fact]
    public void The_empty_combo_offers_nothing_to_pick()
    {
        Tick();
        _knob.Pick(3);
        Assert.Empty(_cockpit.Sent);
    }

    // A push on its way closes the menu: a step made before the E/WD is read again is not sent, and the combo is put back.
    [Fact]
    public void A_step_made_while_a_push_is_on_its_way_is_not_sent()
    {
        OpenOn(6);
        _knob.Push(PushPressed);
        _knob.Pick(4);
        _time.Advance(2000);
        Assert.Equal(new[] { Push }, _cockpit.Sent);
        Assert.Equal(6, _knob.Selected);
        Assert.Equal(1, _comboChanges);
        Tick();
        Assert.Equal(new[] { "Runway condition 6, dry" }, _said);
    }

    // The menu closed in the cockpit while a step's click was still unread: the code it held is not known, so none is said.
    [Fact]
    public void A_menu_closed_before_a_step_was_read_says_no_code()
    {
        OpenOn(6);
        _knob.Pick(5);
        _cockpit.Open = false;
        Tick();
        Assert.Empty(_said);
        Tick();
        Assert.Equal(new[] { "Runway condition menu closed." }, _said);
        Assert.Empty(Items);
    }

    [Fact]
    public void An_EWD_going_dark_with_the_menu_open_empties_the_combo_without_a_word()
    {
        OpenOn(6);
        _cockpit.Dark = true;
        Tick();
        Assert.Equal(SixCodes, Items);   // one dark reading alone is not taken
        Tick();
        Assert.Empty(Items);
        Assert.Equal(1, _comboChanges);
        Assert.Empty(_said);
    }

    [Fact]
    public void A_steps_reading_that_never_comes_empties_the_combo_and_says_why()
    {
        OpenOn(6);
        _cockpit.Stalled = true;
        _knob.Pick(5);
        _time.Advance(6000);
        Assert.Empty(Items);
        Assert.Equal(new[] { "Runway condition menu not readable: the E/WD could not be read." }, _said);
    }

    // The cockpit's knob cannot be pulled twice without a push between, nor pushed twice: the pull row pressed again while its
    // pull is not read back yet is that pull, never a second PULL sent into the menu it opened (review 2026-12-20).
    [Fact]
    public void A_pull_pressed_again_before_it_is_read_back_is_that_one_pull()
    {
        ReadClosed();
        _knob.Pull();
        _knob.Pull();
        _knob.Pull();
        _knob.Pull();
        Assert.Equal(new[] { Pull }, _cockpit.Sent);
        _time.Advance(1000);
        Tick();
        _time.Advance(1000);
        Tick();
        Tick();
        Assert.Equal(new[] { Pull }, _cockpit.Sent);
        Assert.Equal(new[] { "Runway condition menu open: 6, dry" }, _said);
    }

    [Fact]
    public void A_push_pressed_again_before_it_is_read_back_is_that_one_push()
    {
        OpenOn(4);
        _knob.Push(PushPressed);
        _knob.Push(PushPressed);
        _knob.Push(PushPressed);
        _time.Advance(1000);
        Tick();
        _time.Advance(1000);
        Tick();
        Assert.Equal(new[] { Push }, _cockpit.Sent);
        Assert.Equal(new[] { "Runway condition 4, compacted snow, good to medium" }, _said);
    }

    [Fact]
    public void Presses_of_one_kind_still_waiting_are_one_press()
    {
        OpenOn(6);
        _knob.Pick(5);   // a click out, not read back: what follows waits
        _knob.Push(PushPressed);
        _knob.Push(PushPressed);
        _knob.Pull();
        _knob.Pull();
        _knob.Pull();
        for (int n = 0; n < 6; n++)
        {
            _time.Advance(1000);
            Tick();
        }
        Assert.Equal(new[] { TowardIce, Push, Pull }, _cockpit.Sent);
    }

    // A pull, a push and a pull again are three presses of the cockpit's knob: each one is sent.
    [Fact]
    public void A_pull_after_a_push_after_a_pull_is_sent()
    {
        ReadClosed();
        _knob.Pull();
        _knob.Push(PushPressed);
        _knob.Pull();
        for (int n = 0; n < 6; n++)
        {
            _time.Advance(1000);
            Tick();
        }
        Assert.Equal(new[] { Pull, Push, Pull }, _cockpit.Sent);
        Assert.Equal(new[] { "Runway condition menu open: 6, dry", "Runway condition 6, dry", "Runway condition menu open: 6, dry" }, _said);
    }

    [Fact]
    public void Disposing_abandons_the_clicks_still_to_send()
    {
        OpenOn(6);
        _knob.Pick(1);
        Assert.Single(_cockpit.Sent);
        _knob.Dispose();
        _time.Advance(10000);
        Assert.Single(_cockpit.Sent);   // never sent in a burst, which one frame takes as one click
        Assert.Empty(_said);
    }

    [Fact]
    public void A_flight_load_empties_the_combo_and_drops_what_was_still_to_do()
    {
        OpenOn(6);
        _knob.Pick(1);
        _knob.Push(PushPressed);
        _knob.Reset();
        Assert.Empty(Items);
        Assert.Equal(1, _comboChanges);
        _time.Advance(10000);
        Assert.Single(_cockpit.Sent);
        Tick();   // the new flight's first reading: its baseline
        Assert.Equal(SixCodes, Items);
        Assert.Empty(_said);
    }

    // Whatever the pilot does and however fast, no two sends are closer than the gap a click needs (one of five was lost at 150 ms,
    // 2026-10-26; 300 ms held).
    // Every kind of send follows every other here, each pressed the moment the one before it went out, and the E/WD is read
    // every 50 ms, so each press is let go as early as it can be: inside the gap of the send before it.
    [Fact]
    public void No_two_sends_are_ever_closer_than_300_ms()
    {
        ReadClosed();
        void Run(int ms)
        {
            for (int n = 0; n < ms / 50; n++)
            {
                _time.Advance(50);
                Tick();
            }
        }

        _knob.Pull();              // sent at once
        Run(50);                   // read open 50 ms later
        _knob.Pick(3);             // three clicks, the first still inside the pull's gap
        _knob.Push(PushPressed);   // waits for the clicks' reading, which comes inside the last click's gap
        _knob.Pull();              // waits for the push's reading, which comes inside the push's gap
        Run(3000);
        _knob.Pick(5);             // the menu is open again, on 3: two clicks toward DRY
        _knob.Push(PushPressed);
        Run(3000);

        Assert.Equal(new[] { Pull, TowardIce, TowardIce, TowardIce, Push, Pull, TowardDry, TowardDry, Push }, _cockpit.Sent);
        var at = _cockpit.Sends.Select(s => s.At).ToList();
        Assert.All(at.Zip(at.Skip(1)), pair => Assert.True(pair.Second - pair.First >= A350RunwayCondition.ClickGapMs,
            $"{pair.First} then {pair.Second}"));
        // Held back by the gap alone: each of the first six went out exactly 300 ms after the one before it.
        Assert.Equal(new long[] { 0, 300, 600, 900, 1200, 1500 }, at.Take(6));
        Assert.Equal(new[]
        {
            "Runway condition menu open: 6, dry", "Runway condition 3, snow or slippery when wet, medium",
            "Runway condition menu open: 3, snow or slippery when wet, medium", "Runway condition 5, wet, good",
        }, _said);
    }
}
