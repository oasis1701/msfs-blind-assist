using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.Aircraft.A350;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>
/// The A350's doors, as the A380's (its _doorDefs): each door is the stock INTERACTIVE POINT OPEN:n (0 to 1, open past
/// 0.05; the same points 0 to 12 in all six presets' flight_model.cfg), shown on the Doors and Hatches panel, said "open"
/// or "closed" once per transition by whatever moved it (the EFB tablet's ground page on 2.0.0, 1.2.8's OIS GROUND page, GSX),
/// each with its own Ctrl+M row, the cabin doors named as the 2.0.0 tablet and the SD name them ("Door 1L"), the cargo doors as
/// before ("Forward cargo door").
/// </summary>
public class A350DoorsTests
{
    private long _now = 100_000;
    private readonly SpeechCapture _speech = new();
    private readonly HashSet<string> _muted = new(StringComparer.Ordinal);
    private readonly Dictionary<string, double> _cache = new(StringComparer.Ordinal);
    private readonly IniBuildsA350Definition _def;

    public A350DoorsTests()
    {
        _def = new IniBuildsA350Definition
        {
            Clock = () => _now,
            CanLand = _ => true,
            Send = (_, _) => { },
            ReRead = (_, _) => { },
            Delay = _ => new TaskCompletionSource().Task,
            ReadFresh = (_, _, _) => Task.FromResult<double?>(null),
            Cached = (_, key) => _cache.TryGetValue(key, out var v) ? v : null,
            IsMuted = key => _muted.Contains(key),
            ActiveBatches = _ => new[] { 0 },
        };
        _def.Attach(new SimConnectManager(IntPtr.Zero));
        _ = _def.GetVariables();   // MainForm registers them before any value arrives
    }

    private static string Key(string name) => A350Doors.All.Single(d => d.Name == name).Key;

    private void Deliver(string key, double value)
    {
        _cache[key] = value;
        Assert.True(_def.ProcessSimVarUpdate(key, value, _speech));   // consumed: never MainForm's generic announce
    }

    /// <summary>The deliveries after a connect settle: a first whole cycle, then the seed's ceiling (nothing seedable
    /// moves here, so only the ceiling releases it), seeding what was never delivered from the cache.</summary>
    private void Settle()
    {
        _now += 1000;
        _def.OnContinuousBatchDelivered(0);
        _now += MSFSBlindAssist.Aircraft.MD11.Md11SeedGate.CeilingMs;
        _def.OnContinuousBatchDelivered(0);
    }

    [Theory]
    [InlineData(0, "Door 1L")]
    [InlineData(1, "Door 1R")]
    [InlineData(2, "Door 2L")]
    [InlineData(3, "Door 2R")]
    [InlineData(4, "Door 3L")]
    [InlineData(5, "Door 3R")]
    [InlineData(9, "Door 4L")]
    [InlineData(8, "Door 4R")]
    [InlineData(7, "Forward cargo door")]
    [InlineData(6, "Aft cargo door")]
    [InlineData(12, "Bulk cargo door")]
    [InlineData(11, "Fuel truck")]
    public void Each_door_is_its_interactive_point_with_its_own_row_and_display(int point, string name)
    {
        var vars = _def.GetVariables();
        var def = vars[Key(name)];
        Assert.Equal(($"INTERACTIVE POINT OPEN:{point}", "percent over 100", SimVarType.SimVar), (def.Name, def.Units, def.Type));
        Assert.Equal(name, Assert.Single(MSFSBlindAssist.Services.MonitorRowBuilder.Build(vars), r => r.Key == Key(name)).Label);
        var panel = _def.GetPanelDisplayVariables().Single(p => p.Value.Contains(Key(name)));
        Assert.Contains("A350_COCKPIT_DOOR_LOCK", _def.GetPanelControls()[panel.Key]);   // the Doors and Hatches panel
        Assert.True(_def.TryGetDisplayOverride(Key(name), 1, out var open));
        Assert.True(_def.TryGetDisplayOverride(Key(name), 0, out var closed));
        Assert.Equal(point == 11 ? ("Connected", "Disconnected") : ("Open", "Closed"), (open, closed));
    }

    [Fact]
    public void A_door_moved_after_the_settle_is_said_once_per_transition()
    {
        _cache[Key("Door 1L")] = 0;
        Settle();
        Deliver(Key("Door 1L"), 0.02);   // still closed
        Deliver(Key("Door 1L"), 0.4);    // opening: open
        Deliver(Key("Door 1L"), 1);
        Deliver(Key("Door 1L"), 0);
        Assert.Equal(new[] { "Door 1L open", "Door 1L closed" }, _speech.All);
    }

    // Owner check 32 (2026-12-20, "Say 1L"): the call-out said "Door L1 open", the 1.2.x tablet's names, while the 2.0.0 tablet and the
    // SD's DOOR page say 1L. The cabin doors take the aircraft's names; the cargo doors and the fuel truck keep theirs. The keys stay,
    // so a door muted on its Ctrl+M row stays muted.
    [Fact]
    public void The_cabin_doors_are_named_as_the_2_0_0_tablet_and_the_sd_name_them()
    {
        Assert.Equal(new[]
        {
            ("A350_DOOR_L1", "Door 1L"), ("A350_DOOR_R1", "Door 1R"), ("A350_DOOR_L2", "Door 2L"), ("A350_DOOR_R2", "Door 2R"),
            ("A350_DOOR_L3", "Door 3L"), ("A350_DOOR_R3", "Door 3R"), ("A350_DOOR_L4", "Door 4L"), ("A350_DOOR_R4", "Door 4R"),
            ("A350_DOOR_CARGO_FWD", "Forward cargo door"), ("A350_DOOR_CARGO_AFT", "Aft cargo door"),
            ("A350_DOOR_CARGO_BULK", "Bulk cargo door"), ("A350_FUEL_TRUCK", "Fuel truck"),
        }, A350Doors.All.Select(d => (d.Key, d.Name)));
        var door4R = A350Doors.All.Single(d => d.Key == "A350_DOOR_R4");
        Assert.Equal(("Door 4R open", "Door 4R closed"), (A350Doors.Said(door4R, true), A350Doors.Said(door4R, false)));
    }

    // MainForm hands a definition no first snapshot: the seed takes a door's settled value from the cache, so its first
    // change after a connect or a load is heard.
    [Fact]
    public void A_door_never_delivered_is_seeded_so_its_first_change_is_heard()
    {
        _cache[Key("Forward cargo door")] = 0;
        Settle();
        Deliver(Key("Forward cargo door"), 1);
        Assert.Equal(new[] { "Forward cargo door open" }, _speech.All);
    }

    [Fact]
    public void Nothing_is_said_while_the_seed_settles_or_for_a_muted_door()
    {
        Deliver(Key("Door 2R"), 1);   // during the settle: the new flight's state
        _muted.Add(Key("Door 1L"));
        _cache[Key("Door 1L")] = 0;
        Settle();
        Deliver(Key("Door 1L"), 1);
        Assert.Empty(_speech.All);
    }

    // Plan 11 Task 4 (the owner's backlog): the rudder trim said as it moves, as the doors are: seeded from the cache, silent
    // while a load settles and while muted; its Ctrl+M row is its status line's.
    // The pitch trim, said as it moves by the shared elevator trim call-out (MON_ElevatorTrim), as on every aircraft: live
    // 2026-11-03 on 1.2.8 the THS moved under the nudges (0.9 to 1.7 degrees) and nothing was said.
    [Fact]
    public void The_pitch_trim_is_said_as_it_moves()
    {
        _cache["MON_ElevatorTrim"] = 0.9;
        Settle();
        Deliver("MON_ElevatorTrim", 0.9);
        Deliver("MON_ElevatorTrim", 1.66);
        Assert.Single(_speech.All);
    }

    [Fact]
    public void The_rudder_trim_is_said_as_it_moves_after_the_settle()
    {
        _cache[A350RudderTrimCallout.Key] = 0;
        Settle();
        Deliver(A350RudderTrimCallout.Key, -0.5);
        Deliver(A350RudderTrimCallout.Key, -0.52);   // within its tenth
        Deliver(A350RudderTrimCallout.Key, 0);
        Assert.Equal(new[] { "Rudder trim 0.5 degrees left", "Rudder trim neutral" }, _speech.All);
        Assert.Equal("Rudder trim", Assert.Single(MSFSBlindAssist.Services.MonitorRowBuilder.Build(_def.GetVariables()),
            r => r.Key == A350RudderTrimCallout.Key).Label);
    }

    [Fact]
    public void The_rudder_trim_says_nothing_while_the_seed_settles_or_muted()
    {
        Deliver(A350RudderTrimCallout.Key, 1.5);   // during the settle: the new flight's trim
        _muted.Add(A350RudderTrimCallout.Key);
        Settle();
        Deliver(A350RudderTrimCallout.Key, 0);
        Assert.Empty(_speech.All);
    }

    [Fact]
    public void The_fuel_truck_connects_and_disconnects()
    {
        _cache[Key("Fuel truck")] = 0;
        Settle();
        Deliver(Key("Fuel truck"), 1);
        Deliver(Key("Fuel truck"), 0);
        Assert.Equal(new[] { "Fuel truck connected", "Fuel truck disconnected" }, _speech.All);
    }
}
