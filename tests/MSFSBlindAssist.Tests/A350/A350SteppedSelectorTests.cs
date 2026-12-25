using System.Globalization;
using System.Text.RegularExpressions;
using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.Aircraft.A350;
using MSFSBlindAssist.FirstOfficer.A350;
using MSFSBlindAssist.SimConnect;
using MSFSBlindAssist.Tests.FirstOfficer;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>
/// Plan v2-02 task 5: the ND mode and range knobs are encoders in 2.0.0 (a step, no position), kept as selector rows with named
/// positions; a pick steps the knob with its own increase and decrease events, one knob to a calculator string, reads the state on
/// its next update and steps again within <see cref="A350SteppedSelector.MaxSteps"/>.
/// </summary>
public class A350SteppedSelectorTests
{
    private const string ModeLeft = "A350_EFIS_MODE_LEFT", RangeLeft = "A350_EFIS_RANGE_LEFT";
    private const string ModeRight = "A350_EFIS_MODE_RIGHT", RangeRight = "A350_EFIS_RANGE_RIGHT";

    [Fact]
    public void A_plan_steps_up_and_down_to_the_target()
    {
        Assert.Equal(new[] { 1, 1, 1 }, A350SteppedSelector.Plan(1, 4, 5));
        Assert.Equal(new[] { -1, -1, -1 }, A350SteppedSelector.Plan(4, 1, 5));
        Assert.Equal(new[] { 1 }, A350SteppedSelector.Plan(2.4, 3, 5));   // a reading is rounded to its position
        Assert.Empty(A350SteppedSelector.Plan(2, 2, 5)!);
        Assert.Equal(11, A350SteppedSelector.Plan(0, 11, 12)!.Count);
        // A target or a reading that is none of the positions plans nothing at all.
        Assert.Null(A350SteppedSelector.Plan(1, 5, 5));
        Assert.Null(A350SteppedSelector.Plan(1, -1, 5));
        Assert.Null(A350SteppedSelector.Plan(7, 2, 5));
    }

    [Fact]
    public void An_unread_state_sends_nothing()
    {
        Assert.Null(A350SteppedSelector.Plan(null, 3, 5));
        Assert.Null(A350SteppedSelector.Plan(double.NaN, 3, 5));

        var cockpit = new Cockpit();
        cockpit.State.Clear();   // no state read at all
        cockpit.Pick(ModeLeft, 3);
        Assert.Empty(cockpit.Sent);
        Assert.Equal(new[] { A350WritePlan.UnknownPositionRefusal }, cockpit.Speech.All);
    }

    [Fact]
    public async Task A_step_run_stops_at_its_bound()
    {
        var cockpit = new Cockpit { Moves = false };   // the aircraft follows nothing
        cockpit.Pick(ModeLeft, 3);
        // Every string is one knob's steps toward the pick; all of them together are the bound and no more.
        Assert.Equal(A350SteppedSelector.MaxSteps, cockpit.EventsSent);
        Assert.All(cockpit.Sent, rpn => Assert.DoesNotContain("RANGE", rpn));
        // The knob's place is said once, with the row's name in the panel.
        Assert.Equal(new[] { "ND mode stopped at Rose LS" }, cockpit.Speech.All);

        // A flow's pick reports failure, and says nothing.
        var flow = new Cockpit { Moves = false };
        Assert.False(await flow.FirstOfficerSet(ModeLeft, 3));
        Assert.Equal(A350SteppedSelector.MaxSteps, flow.EventsSent);
        Assert.Empty(flow.Speech.All);
    }

    [Fact]
    public void A_pick_the_knob_reaches_says_nothing_and_a_pick_it_stops_short_of_says_where()
    {
        var reaches = new Cockpit();
        reaches.State[ModeLeft] = 0;
        reaches.Pick(ModeLeft, 3);
        Assert.Equal(new[] { "1 (>B:AIRLINER_EFIS_MODE_LEFT_Inc) 1 (>B:AIRLINER_EFIS_MODE_LEFT_Inc) 1 (>B:AIRLINER_EFIS_MODE_LEFT_Inc)" }, reaches.Sent);
        Assert.Equal(3, reaches.State[ModeLeft]);
        Assert.Empty(reaches.Speech.All);   // the screen reader said the pick; the intermediate positions never speak

        // The aircraft holds the knob at VOR (position 1): the position reached is said, in the cockpit's own words.
        var stops = new Cockpit { Ceiling = 1 };
        stops.Pick(ModeLeft, 3);
        Assert.Equal(new[] { "ND mode stopped at Rose VOR" }, stops.Speech.All);
    }

    [Fact]
    public void The_position_names_are_the_measured_ones()
    {
        // Measured live: mode 0 LS, 1 VOR, 2 NAV, 3 ARC, 4 PLAN; range 0 to 4 ZOOM, 5 = 10 NM up to 11 = 640 NM.
        Assert.Equal(new[] { "Rose LS", "Rose VOR", "Rose NAV", "Arc", "Plan" }, A350SteppedSelector.ForRow(ModeLeft)!.Names);
        Assert.Equal(new[] { "Zoom 0.2 NM", "Zoom 0.5 NM", "Zoom 1 NM", "Zoom 2 NM", "Zoom 5 NM", "10 NM", "20 NM", "40 NM", "80 NM", "160 NM",
            "320 NM", "640 NM" }, A350SteppedSelector.ForRow(RangeLeft)!.Names);
        Assert.Equal(5, A350SteppedSelector.ForRow(ModeRight)!.Positions);
        Assert.Equal(12, A350SteppedSelector.ForRow(RangeRight)!.Positions);

        // The panel rows carry them: one selector row each, no increase and decrease rows, the markers' lamps no rows.
        var placement = A350PanelLayout.Place(A350ControlMap.Load());
        var rows = placement.RowsByPanel.Values.SelectMany(r => r).ToList();
        foreach (var key in new[] { ModeLeft, RangeLeft, ModeRight, RangeRight })
        {
            var row = rows.Single(r => r.Key == key);
            Assert.Equal(A350RowAction.Set, row.Action);
            Assert.Equal(A350SteppedSelector.ForRow(key)!.Names, row.Positions.OrderBy(p => p.Key).Select(p => p.Value));
            Assert.DoesNotContain(rows, r => r.Key.StartsWith(key + "#", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void The_baro_unit_row_has_two_positions()
    {
        // Measured on 2.0.0: 1 is hectopascals (the FCU's own baro windows read "QNH 1013" at it), 0 inches of mercury; the package's
        // tooltip words are the other way round, so the layout overrides them.
        var placement = A350PanelLayout.Place(A350ControlMap.Load());
        foreach (var key in new[] { "A350_EFIS_QNH_UNIT_SELECTOR_LEFT", "A350_EFIS_QNH_UNIT_SELECTOR_RIGHT" })
        {
            var row = placement.RowsByPanel.Values.SelectMany(r => r).Single(r => r.Key == key);
            Assert.Equal(A350RowAction.Set, row.Action);
            Assert.Equal(new Dictionary<double, string> { [0] = "in Hg", [1] = "hPa" }, row.Positions);
        }
    }

    [Fact]
    public void A_mode_step_and_a_range_step_never_share_a_string()
    {
        var map = A350ControlMap.Load();
        var mode = map.Controls.Single(c => c.Key == ModeRight);
        var range = map.Controls.Single(c => c.Key == RangeRight);
        // One knob's steps share a string, in the cockpit's own _Inc and _Dec events, never _Set.
        Assert.Equal("1 (>B:AIRLINER_EFIS_MODE_RIGHT_Dec) 1 (>B:AIRLINER_EFIS_MODE_RIGHT_Dec)", A350SteppedSelector.Rpn(mode, new[] { -1, -1 }));
        Assert.Equal("1 (>B:AIRLINER_EFIS_RANGE_RIGHT_Inc)", A350SteppedSelector.Rpn(range, new[] { 1 }));

        // Both of one side's knobs picked one after the other: every string holds the events of one knob.
        var cockpit = new Cockpit();
        cockpit.State[ModeRight] = 4;
        cockpit.State[RangeRight] = 6;
        cockpit.Pick(ModeRight, 2);
        cockpit.Pick(RangeRight, 8);
        Assert.Equal(2, cockpit.Sent.Count);   // one string per knob
        Assert.All(cockpit.Sent, rpn => Assert.False(rpn.Contains("MODE") && rpn.Contains("RANGE")));
        Assert.All(cockpit.Sent, rpn => Assert.DoesNotContain("_Set", rpn));
        Assert.Equal((2.0, 8.0), (cockpit.State[ModeRight], cockpit.State[RangeRight]));
    }

    [Fact]
    public void A_state_off_target_after_the_steps_is_stepped_again_within_the_bound()
    {
        var cockpit = new Cockpit { DropFirst = 1 };   // the first string's last step is lost
        cockpit.Pick(RangeLeft, 9);
        Assert.Equal(9, cockpit.State[RangeLeft]);
        Assert.Equal(2, cockpit.Sent.Count);   // the steps, then the one that was missing, in a string of its own
        Assert.Single(Regex.Matches(cockpit.Sent[1], "_Inc"));
        Assert.Equal(5, cockpit.EventsSent);
        Assert.Empty(cockpit.Speech.All);
    }

    [Fact]
    public async Task A_knob_whose_side_is_not_available_is_not_stepped_and_says_so()
    {
        var cockpit = new Cockpit();
        cockpit.Avail[0] = 0;   // the captain's EFIS
        cockpit.Pick(ModeLeft, 3);
        Assert.Empty(cockpit.Sent);
        Assert.Equal(new[] { "ND mode: the captain's EFIS is not available" }, cockpit.Speech.All);

        // The other side's own availability decides its knob.
        cockpit.Speech.All.Clear();
        cockpit.Pick(ModeRight, 3);
        Assert.Single(cockpit.Sent);
        Assert.Empty(cockpit.Speech.All);

        var firstOfficer = new Cockpit();
        firstOfficer.Avail[1] = 0;
        Assert.False(await firstOfficer.FirstOfficerSet(RangeRight, 7));
        Assert.Empty(firstOfficer.Sent);
        Assert.Empty(firstOfficer.Speech.All);   // the flow's step says it failed
    }

    [Fact]
    public void A_target_beyond_the_held_travel_is_refused_in_words()
    {
        // The FMS source selector at the knob's own side holds its travel: the captain's at 0 (Both on 2), the first officer's at 2
        // (Both on 1); mode 0 to 1, range 0 to 4. At 1 (NORM) the whole travel.
        var cockpit = new Cockpit();
        cockpit.FmsSource = 0;
        cockpit.Pick(ModeLeft, 3);
        cockpit.Pick(RangeLeft, 7);
        Assert.Empty(cockpit.Sent);
        Assert.Equal(new[]
        {
            "ND mode: with the FMS source at Both on 2 the knob stops at Rose VOR, not Arc",
            "ND range: with the FMS source at Both on 2 the knob stops at Zoom 5 NM, not 40 NM",
        }, cockpit.Speech.All);

        // A target inside the held travel is stepped, and the first officer's knob is held by the other source position.
        cockpit.Speech.All.Clear();
        cockpit.Pick(ModeLeft, 1);
        Assert.Single(cockpit.Sent);
        cockpit.FmsSource = 2;
        cockpit.Pick(ModeRight, 4);
        Assert.Single(cockpit.Sent);   // nothing more was sent: refused
        Assert.Equal(new[] { "ND mode: with the FMS source at Both on 1 the knob stops at Rose VOR, not Plan" }, cockpit.Speech.All);

        cockpit.FmsSource = 1;
        cockpit.Pick(ModeRight, 4);
        Assert.Equal(4, cockpit.State[ModeRight]);
    }

    [Fact]
    public async Task A_flow_pick_succeeds_only_when_a_later_read_shows_the_position()
    {
        var cockpit = new Cockpit();
        Assert.True(await cockpit.FirstOfficerSet(ModeLeft, 3));
        Assert.Equal(3, cockpit.State[ModeLeft]);
        Assert.True(await cockpit.FirstOfficerSet(ModeLeft, 3));   // already there: nothing sent again
        Assert.Single(cockpit.Sent);

        var held = new Cockpit { Ceiling = 2 };
        Assert.False(await held.FirstOfficerSet(ModeLeft, 3));
    }

    [Fact]
    public void The_position_reached_is_said_in_invariant_numbers_under_a_comma_decimal_culture()
    {
        var saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            var names = A350SteppedSelector.ForRow(RangeLeft)!.Names;
            Assert.Equal("stopped at Zoom 0.2 NM", A350SteppedSelector.Reached(0, names));
            Assert.Equal("stopped at 640 NM", A350SteppedSelector.Reached(11, names));
            Assert.Equal("stopped at position 12", A350SteppedSelector.Reached(12, names));

            var cockpit = new Cockpit { Ceiling = 0 };
            cockpit.State[RangeLeft] = 0;
            cockpit.Pick(RangeLeft, 2);
            Assert.Equal(new[] { "ND range stopped at Zoom 0.2 NM" }, cockpit.Speech.All);
            Assert.Equal("1 (>B:AIRLINER_EFIS_RANGE_LEFT_Inc)", A350SteppedSelector.Rpn(
                A350ControlMap.Load().Controls.Single(c => c.Key == RangeLeft), new[] { 1 }));
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }
    }

    /// <summary>A definition against a cockpit that follows the step events it is sent: each knob's state in <see cref="State"/>,
    /// moved by one per <c>_Inc</c> or <c>_Dec</c> and held to 0 and the knob's last position (or <see cref="Ceiling"/>).</summary>
    private sealed class Cockpit
    {
        public readonly Dictionary<string, double> State = new(StringComparer.Ordinal)
        {
            [ModeLeft] = 0, [RangeLeft] = 5, [ModeRight] = 0, [RangeRight] = 5,
        };

        /// <summary>The captain's and the first officer's EFIS availability, and the FMS source selector (1 NORM).</summary>
        public readonly double[] Avail = { 1, 1 };
        public double FmsSource = 1;

        /// <summary>False: the aircraft follows no step. Ceiling: no knob goes above it. DropFirst: events lost from the first string.</summary>
        public bool Moves = true;
        public int Ceiling = int.MaxValue;
        public int DropFirst;

        public readonly List<string> Sent = new();
        public readonly SpeechCapture Speech = new();
        private readonly IniBuildsA350Definition _def;
        private readonly SimConnectManager _sim = new(IntPtr.Zero);

        public Cockpit()
        {
            _def = new IniBuildsA350Definition
            {
                Clock = () => 100_000,
                CanLand = _ => true,
                ReRead = (_, _) => { },
                Delay = _ => Task.CompletedTask,
                Send = (_, rpn) => Apply(rpn),
                Cached = (_, key) => Read(key),
                ReadFresh = (_, key, _) => Task.FromResult(Read(key)),
            };
            _def.Attach(_sim);
        }

        public int EventsSent => Sent.Sum(rpn => Regex.Matches(rpn, @"\(>B:").Count);

        private double? Read(string key)
        {
            if (key == _def.KeyForInput("INI_EFIS_L_AVAIL")) return Avail[0];
            if (key == _def.KeyForInput("INI_EFIS_R_AVAIL")) return Avail[1];
            if (key == _def.KeyForInput("INI_FMS_SELECTOR")) return FmsSource;
            return State.TryGetValue(key, out var value) ? value : null;
        }

        private void Apply(string rpn)
        {
            Sent.Add(rpn);
            int drop = Sent.Count == 1 ? DropFirst : 0;
            var events = Regex.Matches(rpn, @"\(>B:AIRLINER_EFIS_(MODE|RANGE)_(LEFT|RIGHT)_(Inc|Dec)\)").ToList();
            foreach (var e in events.Take(events.Count - drop))
            {
                string key = $"A350_EFIS_{e.Groups[1].Value}_{e.Groups[2].Value}";
                if (!Moves || !State.TryGetValue(key, out double now)) continue;
                int last = Math.Min(Ceiling, key.Contains("MODE") ? 4 : 11);
                State[key] = Math.Clamp(now + (e.Groups[3].Value == "Inc" ? 1 : -1), 0, last);
            }
        }

        /// <summary>The panel's pick of a row's position.</summary>
        public void Pick(string row, double position) =>
            _def.HandleUIVariableSet(row, position, _def.GetVariables()[row], _sim, Speech);

        /// <summary>The First Officer's pick through the executor, as a flow's step makes it.</summary>
        public Task<bool> FirstOfficerSet(string row, int position)
        {
            var executor = new A350ActionExecutor();
            executor.SetSimConnect(SeededSimConnectCache.ConnectedWith(Array.Empty<(string, double)>()));
            executor.SetDefinition(_def);
            executor.SetAnnouncer(Speech);
            return executor.Set(row, position);
        }
    }
}
