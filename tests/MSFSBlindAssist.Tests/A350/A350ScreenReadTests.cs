using System.Text.Json;
using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>The display service answers by screen (plan v2-01 Task 7): the six units' facts say where each screen is, only the
/// units that show an asked screen are drawn, and each screen is read in its own coordinates. The units' rows and draws are the
/// ones measured in the sim.</summary>
public class A350ScreenReadTests
{
    /// <summary>One row of a v2_units_*.json fixture: one unit's facts and the class of each display it names.</summary>
    internal sealed record Row(int Ptr, int Type, int State, int LeftType, int RightType, int LeftDisplay, int RightDisplay,
                               string LeftClass, string RightClass);

    internal static List<Row> Rows(string file) =>
        JsonSerializer.Deserialize<List<Row>>(File.ReadAllText(Path.Combine(A350Fixtures.Dir, file + ".json")))!;

    // The units' ids in the measured readings (types 6, 1, 4, 3, 5, 2).
    private const int OuterRight = 34097120, OuterLeft = 35227616, CenterLower = 40153200, CenterUpper = 46559632,
                      InnerRight = 48583552, InnerLeft = 62679968;

    private static readonly DateTime T0 = new(2026, 12, 18, 12, 0, 0, DateTimeKind.Utc);

    /// <summary>A component on measured units, scripted: the rows' facts, the classes they name, a capture per unit, and what is
    /// torn by reading (the first is 1).</summary>
    internal sealed class Scripted : A350FakeEngine
    {
        public List<Row> Rows;
        public readonly Dictionary<int, A350DrawCapture> Draws = new();
        public Func<int, bool> FactsTorn { get; set; } = _ => false;
        public Func<int, int, bool> DrawTorn { get; set; } = (_, _) => false;
        public List<int> DrawnUnits { get; } = new();

        public Scripted(List<Row> rows) => Rows = rows;

        public override IReadOnlyList<A350UnitFacts> Units() =>
            FactsTorn(Taken) ? throw new A350TornReadingException("the units could not be read", "detail")
                : Rows.Select(r => new A350UnitFacts(r.Ptr, r.Type, r.State, r.LeftType, r.RightType, r.LeftDisplay, r.RightDisplay)).ToList();

        /// <summary>The class a reading has for a display, given the rows' class (a torn reading's another, or none).</summary>
        public Func<int, int, string?, string?> ClassAt { get; set; } = (_, _, cls) => cls;

        public override string? DisplayClassOf(int display) =>
            display == 0 ? null
            : ClassAt(Taken, display, Rows.Where(r => r.LeftDisplay == display).Select(r => r.LeftClass)
                .Concat(Rows.Where(r => r.RightDisplay == display).Select(r => r.RightClass)).FirstOrDefault());

        public override A350DrawCapture Draw(string display, int index)
        {
            int unit = Rows[index].Ptr;
            DrawnUnits.Add(unit);
            return DrawTorn(Taken, unit) ? Failed(display) : Draws.TryGetValue(unit, out var cap) ? cap : Drawn(display);
        }
    }

    private static Scripted Units(string rows, params (int Obj, string Capture)[] draws)
    {
        var units = new Scripted(Rows(rows));
        foreach (var (obj, capture) in draws) units.Draws[obj] = A350Fixtures.Capture(capture + ".json");
        return units;
    }

    private static A350DisplayService Service(Scripted units, List<string>? warned = null) =>
        new(units) { Warned = line => { if (warned != null) lock (warned) warned.Add(line); }, Clock = () => T0 };

    private static async Task<A350ScreenReading> Read(A350DisplayService service, A350Screen screen) =>
        Assert.Single((await service.ReadAsync(screen))!);

    // Live 2026-12-26: a flight with another A350 loaded, the reader found the aircraft a second before its screens were all built. It
    // kept the one unit there was, and every display stayed "not available yet" until MSFSBA was restarted.
    [Fact]
    public async Task An_A350_found_before_its_screens_were_built_is_looked_for_again()
    {
        var units = Units("v2_units_ground", (InnerLeft, "v2_unit_inner_left_ground"));
        var all = units.Rows;
        units.Rows = all.Where(r => r.Ptr == OuterRight).ToList();
        units.AttachWith = () => { units.Rows = all; return null; };
        using var service = Service(units);
        Assert.True((await Read(service, A350Screen.CaptainPfd)).Failed);
        Assert.Equal(0, units.Attaches);   // the next read looks, so one read costs one look at most
        Assert.NotNull((await Read(service, A350Screen.CaptainPfd)).Shown);
        await Read(service, A350Screen.CaptainPfd);
        Assert.Equal(1, units.Attaches);   // all six there: never again
    }

    [Fact]
    public async Task While_screens_stay_missing_the_looks_come_further_apart()
    {
        var units = Units("v2_units_ground");
        units.Rows = units.Rows.Take(1).ToList();
        var now = T0;
        using var service = new A350DisplayService(units) { Clock = () => now };
        var looks = new List<int>();
        for (int second = 0; second <= 80; second++)
        {
            now = T0.AddSeconds(second);
            int before = units.Attaches;
            await Read(service, A350Screen.CaptainPfd);
            if (units.Attaches > before) looks.Add(second);
        }
        Assert.Equal(new[] { 1, 4, 10, 22, 46, 76 }, looks);   // 3, 6, 12, 24, then every 30 seconds
    }

    // The menu and a flight still loading have no whole aircraft to find: the look waits for the flight.
    [Fact]
    public async Task Without_a_flight_missing_screens_are_not_looked_for()
    {
        var units = Units("v2_units_ground");
        units.Rows = units.Rows.Take(1).ToList();
        bool flight = false;
        using var service = new A350DisplayService(units) { Clock = () => T0, A350Flight = () => flight };
        for (int n = 0; n < 3; n++) await Read(service, A350Screen.CaptainPfd);
        Assert.Equal(0, units.Attaches);
        flight = true;
        await Read(service, A350Screen.CaptainPfd);
        Assert.Equal(1, units.Attaches);
    }

    // The gauges that are no unit (three RMPs, two HUDs) are built one by one too. A torn draw is no missing one.
    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 0)]
    public async Task A_gauge_not_built_yet_is_looked_for_as_a_unit_is(bool torn, int looks)
    {
        var units = new A350FakeEngine();
        units.DrawWith = (_, display, index) =>
            index == 2 && units.Attaches == 0 ? A350FakeEngine.Failed(display, torn) : A350FakeEngine.Drawn(display);
        using var service = new A350DisplayService(units) { Clock = () => T0 };
        await service.DrawAsync(("RMP", 2));
        var second = Assert.Single((await service.DrawAsync(("RMP", 2)))!);
        Assert.Equal((looks == 1, looks), (second.Ok, units.Attaches));
    }

    // An A350 built without the first officer's standby display never has its gauge: a look every 30 seconds went on all flight.
    [Fact]
    public async Task A_gauge_the_A350_is_built_without_is_looked_for_only_so_often_a_flight()
    {
        var units = new A350FakeEngine();
        (string, int)? late = null;
        units.DrawWith = (_, display, index) => index == 1 || (display, index) == late ? A350FakeEngine.Failed(display, false) : A350FakeEngine.Drawn(display);
        var now = T0;
        bool flight = true;
        using var service = new A350DisplayService(units) { Clock = () => now, A350Flight = () => flight };
        async Task<int> LooksOver(int minutes)
        {
            int before = units.Attaches;
            for (int n = 0; n < minutes * 12; n++, now = now.AddSeconds(5)) await service.DrawAsync(("ISIS", 0), ("ISIS", 1));
            return units.Attaches - before;
        }
        Assert.Equal(A350DisplayService.GaugeLooks, await LooksOver(10));
        Assert.Equal(0, await LooksOver(10));
        // Another one that goes missing later is looked for all the same, and at once.
        late = ("ISIS", 0);
        await LooksOver(1);
        late = null;
        now = now.AddSeconds(30);
        await service.DrawAsync(("ISIS", 0), ("ISIS", 1));   // that it is back is known only after this draw
        Assert.InRange(units.Attaches, A350DisplayService.GaugeLooks + 3, A350DisplayService.GaugeLooks + 6);
        Assert.Equal(0, await LooksOver(10));
        // The next flight's A350 may have it.
        flight = false;
        Assert.Equal(0, await LooksOver(1));
        flight = true;
        Assert.Equal(A350DisplayService.GaugeLooks, await LooksOver(10));
    }

    [Fact]
    public async Task A_screen_at_home_reads_without_a_place()
    {
        using var service = Service(Units("v2_units_ground", (InnerLeft, "v2_unit_inner_left_ground")));
        var pfd = await Read(service, A350Screen.CaptainPfd);
        Assert.Null(pfd.Said);
        Assert.False(pfd.Dark);
        Assert.Equal(A350UnitState.On, pfd.State);
        var shown = pfd.Shown!;
        Assert.Equal((A350Unit.InnerLeft, A350Half.Left), (shown.Unit, shown.Half));
        Assert.Equal((-9f, 0f, 1f), (shown.OriginX, shown.OriginY, shown.Scale));
        var spd = shown.Capture.Texts.Single(t => t.Text == "SPD");
        Assert.Equal((117f, 396f), (spd.X, spd.Y));   // its own coordinates, as measured
        Assert.All(shown.Capture.Texts, t => Assert.Equal(60814352, t.Display));
    }

    [Fact]
    public async Task A_display_that_drew_nothing_reads_dark()
    {
        // The captain's PFD started on its unit but recorded nothing: shown, and dark; its ND beside it still reads.
        const int pfd = 60814352;
        var units = Units("v2_units_ground");
        var unit = A350Fixtures.Capture("v2_unit_inner_left_ground.json");
        units.Draws[InnerLeft] = unit with
        {
            Texts = unit.Texts.Where(t => t.Display != pfd).ToList(),
            Frames = unit.Frames.Where(f => f.Display != pfd).ToList(),
            Elements = unit.Elements.Where(e => e.Display != pfd).ToList(),
            Shapes = unit.Shapes?.Where(s => s.Display != pfd).ToList(),
        };
        using var service = Service(units);
        var readings = (await service.ReadAsync(A350Screen.CaptainPfd, A350Screen.CaptainNd))!;
        Assert.Equal((true, A350Unit.InnerLeft), (readings[0].Dark, readings[0].Shown!.Unit));
        Assert.False(readings[1].Dark);

        // A unit that answers On whose draw started no display: dark, nothing shown.
        units.Draws[InnerLeft] = A350Fixtures.Capture("v2_unit_inner_left_off.json");
        var none = await Read(service, A350Screen.CaptainPfd);
        Assert.Equal(((A350ShownDisplay?)null, true, A350UnitState.On), (none.Shown, none.Dark, none.State));
    }

    [Fact]
    public async Task A_screen_on_another_unit_says_where()
    {
        using var service = Service(Units("v2_units_inner_left_off", (OuterLeft, "v2_unit_outer_left_inner_left_off")));
        var pfd = await Read(service, A350Screen.CaptainPfd);
        Assert.Equal("On the captain's outer screen.", pfd.Said);
        Assert.False(pfd.Dark);
        Assert.Equal(A350UnitState.On, pfd.State);
        Assert.Equal((A350Unit.OuterLeft, A350Half.Right), (pfd.Shown!.Unit, pfd.Shown.Half));
        var spd = pfd.Shown.Capture.Texts.Single(t => t.Text == "SPD");
        Assert.Equal((117f, 396f), (spd.X, spd.Y));   // the same own coordinates as at home
    }

    [Fact]
    public async Task A_display_on_two_units_reads_from_its_home()
    {
        // OIS ON CENTER: the captain's MFD (7) is on the center lower unit's left half and on the captain's outer unit's right.
        var units = Units("v2_units_ois_on_center_left",
            (CenterLower, "v2_unit_center_lower_ois_on_center"), (OuterLeft, "v2_unit_outer_left_ois_on_center"));
        using var service = Service(units);
        var readings = (await service.ReadAsync(A350Screen.CaptainMfd, A350Screen.CaptainOuterMfd))!;
        var mfd = readings[0];
        Assert.Null(mfd.Said);
        Assert.Equal((A350Unit.CenterLower, A350Half.Left), (mfd.Shown!.Unit, mfd.Shown.Half));
        Assert.Contains(mfd.Shown.Capture.Texts, t => t.Text == "POSITION" && t.X == 307.5f && t.Y == 85.5f);
        var outer = readings[1];   // the third MFD display (10), at its home on the captain's outer unit
        Assert.Null(outer.Said);
        Assert.Equal((A350Unit.OuterLeft, A350Half.Left), (outer.Shown!.Unit, outer.Shown.Half));

        // Neither unit showing it its home: the first in unit order.
        units.Rows = Rows("v2_units_ois_on_center_left").Select(r => r.Ptr switch
        {
            CenterLower => r with { State = 0 },
            InnerRight => r with { LeftType = 7, LeftDisplay = 35376576, LeftClass = "FMGS" },
            _ => r,
        }).ToList();
        var away = await Read(service, A350Screen.CaptainMfd);
        Assert.Equal("On the captain's outer screen.", away.Said);
        Assert.Equal((A350Unit.OuterLeft, A350Half.Right), (away.Shown!.Unit, away.Shown.Half));
    }

    [Fact]
    public async Task A_screen_on_no_unit_says_so()
    {
        // The center upper unit off: its displays go to the center lower unit, and the two MFDs are on no unit.
        using var service = Service(Units("v2_units_center_upper_off"));
        var mfd = await Read(service, A350Screen.FirstOfficerMfd);
        Assert.Equal(("Not shown on any screen.", (A350ShownDisplay?)null, false, A350UnitState.On), (mfd.Said, mfd.Shown, mfd.Dark, mfd.State));
        // The third MFD display (10) normally.
        var outer = await Read(service, A350Screen.CaptainOuterMfd);
        Assert.Equal(A350ScreenReading.NotShown, outer.Said);
    }

    [Fact]
    public async Task An_off_unit_reads_dark()
    {
        var units = Units("v2_units_center_lower_off");
        using var service = Service(units);
        var mfd = await Read(service, A350Screen.CaptainMfd);
        Assert.Equal(((A350ShownDisplay?)null, true, (string?)null, A350UnitState.Off), (mfd.Shown, mfd.Dark, mfd.Said, mfd.State));
        Assert.Empty(units.DrawnUnits);
    }

    [Fact]
    public async Task A_failed_unit_reads_dark()
    {
        using var service = Service(Units("v2_units_outer_right_failed"));
        var outer = await Read(service, A350Screen.FirstOfficerOuterMfd);
        Assert.Equal(((A350ShownDisplay?)null, true, (string?)null, A350UnitState.Failed), (outer.Shown, outer.Dark, outer.Said, outer.State));
    }

    [Fact]
    public async Task A_switched_off_unit_that_still_names_a_screen_hosts_nothing()
    {
        // The center upper unit switched off still answers 5 / 6; the center lower unit shows both.
        var units = Units("v2_units_center_upper_off", (CenterLower, "v2_unit_center_lower_center_upper_off"));
        using var service = Service(units);
        var readings = (await service.ReadAsync(A350Screen.EngineWarning, A350Screen.SystemDisplay))!;
        Assert.Equal("On the center lower screen.", readings[0].Said);
        Assert.Equal((A350Unit.CenterLower, A350Half.Left), (readings[0].Shown!.Unit, readings[0].Shown!.Half));
        Assert.Equal((A350Unit.CenterLower, A350Half.Right), (readings[1].Shown!.Unit, readings[1].Shown!.Half));
        Assert.False(readings[0].Dark);
        Assert.NotEmpty(readings[0].Shown!.Capture.Texts);
        Assert.Equal(new[] { CenterLower }, units.DrawnUnits);
    }

    [Fact]
    public async Task An_OIS_screen_answers_from_its_outer_unit()
    {
        var units = Units("v2_units_ground");
        using var service = Service(units);
        var on = await Read(service, A350Screen.CaptainOis);
        Assert.Equal(((A350ShownDisplay?)null, false, (string?)null, A350UnitState.On), (on.Shown, on.Dark, on.Said, on.State));
        Assert.Empty(units.DrawnUnits);

        units.Rows = Rows("v2_units_outer_left_off");
        var off = await Read(service, A350Screen.CaptainOis);
        Assert.Equal((true, A350UnitState.Off), (off.Dark, off.State));

        units.Rows = Rows("v2_units_outer_right_failed");
        var failed = await Read(service, A350Screen.FirstOfficerOis);
        Assert.Equal((true, A350UnitState.Failed), (failed.Dark, failed.State));

        units.Rows = Rows("v2_units_ground").Select(r => r.Ptr == OuterLeft ? r with { State = 1 } : r).ToList();
        units.Draws[OuterLeft] = A350Fixtures.Capture("v2_unit_inner_left_starting.json");
        var starting = await Read(service, A350Screen.CaptainOis);
        Assert.Equal(("SAFETY TEST IN PROGRESS (MAX 30 SECONDS)", A350UnitState.Starting), (starting.Said, starting.State));
        Assert.Equal(new[] { OuterLeft }, units.DrawnUnits);
    }

    [Fact]
    public async Task An_unknown_display_type_is_not_available_and_logged_once()
    {
        // A later version's display type 12 on the first officer's outer unit: it names no screen; every other screen reads.
        var warned = new List<string>();
        var units = Units("v2_units_ground", (InnerLeft, "v2_unit_inner_left_ground"));
        units.Rows = units.Rows.Select(r => r.Ptr == OuterRight ? r with { LeftType = 12, LeftDisplay = 34507600, LeftClass = "FMGS" } : r).ToList();
        using var service = Service(units, warned);
        for (int n = 0; n < 3; n++)
        {
            var readings = (await service.ReadAsync(A350Screen.CaptainPfd, A350Screen.FirstOfficerOuterMfd))!;
            Assert.Equal(A350Unit.InnerLeft, readings[0].Shown!.Unit);
            Assert.Equal(A350ScreenReading.NotShown, readings[1].Said);
        }
        var line = Assert.Single(warned);
        Assert.Contains("display type 12", line);
        Assert.Contains("first officer's outer", line);
    }

    [Theory]
    [InlineData(7, 2)]   // a unit type no table knows
    [InlineData(2, 4)]   // a state no table knows
    public async Task An_unknown_unit_or_state_number_leaves_every_screen_unread_and_is_logged_once(int type, int state)
    {
        var warned = new List<string>();
        var units = Units("v2_units_ground", (InnerLeft, "v2_unit_inner_left_ground"));
        units.Rows = units.Rows.Select(r => r.Ptr == InnerLeft ? r with { Type = type, State = state } : r).ToList();
        using var service = Service(units, warned);
        for (int n = 0; n < 2; n++)
            Assert.All((await service.ReadAsync(A350Screen.EngineWarning, A350Screen.CaptainOis))!, r =>
                Assert.Equal(("The A350's display units could not be read.", (A350ShownDisplay?)null, A350UnitState.Unknown), (r.Said, r.Shown, r.State)));
        Assert.Single(warned);
        Assert.Empty(units.DrawnUnits);
    }

    private const int CaptainPfdObject = 60814352;

    [Fact]
    public async Task A_class_that_does_not_match_its_type_is_read_again_from_a_fresh_reading()
    {
        // The first reading has the captain's PFD as an ND (torn): the request is read again, and reads.
        var warned = new List<string>();
        var units = Units("v2_units_ground", (InnerLeft, "v2_unit_inner_left_ground"));
        units.ClassAt = (load, ptr, cls) => load == 1 && ptr == CaptainPfdObject ? "ND" : cls;
        using var service = Service(units, warned);
        var readings = (await service.ReadAsync(A350Screen.CaptainPfd, A350Screen.CaptainNd))!;
        Assert.Equal((A350Unit.InnerLeft, (string?)null), (readings[0].Shown!.Unit, readings[0].Said));
        Assert.Equal(A350Unit.InnerLeft, readings[1].Shown!.Unit);
        Assert.Equal(2, units.Taken);
        Assert.Equal("the captain's inner unit's left half answers display type 1 on class ND, not the PFD that type has: a torn or half-loaded reading",
            Assert.Single(warned));
    }

    [Fact]
    public async Task A_class_mismatch_that_stays_leaves_only_that_screen_unread()
    {
        var warned = new List<string>();
        var units = Units("v2_units_ground", (InnerLeft, "v2_unit_inner_left_ground"), (CenterUpper, "v2_unit_center_upper_ground"));
        units.ClassAt = (_, ptr, cls) => ptr == CaptainPfdObject ? null : cls;
        using var service = Service(units, warned);
        for (int n = 0; n < 2; n++)
        {
            var readings = (await service.ReadAsync(A350Screen.CaptainPfd, A350Screen.CaptainNd, A350Screen.EngineWarning))!;
            Assert.Equal((A350ScreenReading.Unreadable, (A350ShownDisplay?)null, A350UnitState.On), (readings[0].Said, readings[0].Shown, readings[0].State));
            Assert.Equal(A350Unit.InnerLeft, readings[1].Shown!.Unit);
            Assert.Equal(A350Unit.CenterUpper, readings[2].Shown!.Unit);
        }
        Assert.Equal(4, units.Taken);   // each request once more, never a third time
        Assert.Equal("the captain's inner unit's left half answers display type 1 on no class, not the PFD that type has: a torn or half-loaded reading",
            Assert.Single(warned));

        // Another On unit showing the screen with its own class: read from there, from the first reading.
        units.Rows = units.Rows.Select(r => r.Ptr == OuterLeft ? r with { RightType = 1, RightDisplay = 7777, RightClass = "PFD" } : r).ToList();
        units.Draws[OuterLeft] = A350Fixtures.Capture("v2_unit_outer_left_ground.json");
        var elsewhere = await Read(service, A350Screen.CaptainPfd);
        Assert.Equal("On the captain's outer screen.", elsewhere.Said);
        Assert.Equal(5, units.Taken);
    }

    [Fact]
    public async Task A_blank_half_on_another_class_is_logged_and_changes_nothing()
    {
        var warned = new List<string>();
        var units = Units("v2_units_ground", (InnerLeft, "v2_unit_inner_left_ground"));
        units.ClassAt = (_, ptr, cls) => ptr == 2652092 ? "FMGS" : cls;
        using var service = Service(units, warned);
        Assert.Equal(A350Unit.InnerLeft, (await Read(service, A350Screen.CaptainPfd)).Shown!.Unit);
        Assert.Equal(A350ScreenReading.NotShown, (await Read(service, A350Screen.CaptainOuterMfd)).Said);
        Assert.Equal(2, units.Taken);
        Assert.Equal("the captain's outer unit's left half answers display type 9 on class FMGS, not the BLANK that type has: a torn or half-loaded reading",
            Assert.Single(warned));
    }

    [Fact]
    public async Task Torn_facts_are_read_again_once()
    {
        var units = Units("v2_units_ground", (InnerLeft, "v2_unit_inner_left_ground"));
        units.FactsTorn = load => load == 1;
        using var service = Service(units);
        var pfd = await Read(service, A350Screen.CaptainPfd);
        Assert.Equal(A350Unit.InnerLeft, pfd.Shown!.Unit);
        Assert.Equal(2, units.Taken);

        // Both readings torn: not read, and no third reading.
        units.FactsTorn = _ => true;
        var unread = await Read(service, A350Screen.CaptainPfd);
        Assert.Equal((A350ScreenReading.Unreadable, (A350ShownDisplay?)null), (unread.Said, unread.Shown));
        Assert.Equal(4, units.Taken);
        Assert.Null(await service.UnitsAsync());
        Assert.Equal(6, units.Taken);

        // A torn draw takes another reading too, and the whole request is read again from it.
        units.FactsTorn = _ => false;
        int before = units.Taken;
        units.DrawTorn = (load, _) => load == before + 1;
        var retried = await Read(service, A350Screen.CaptainPfd);
        Assert.Equal(A350Unit.InnerLeft, retried.Shown!.Unit);
        Assert.Equal(8, units.Taken);
    }

    [Fact]
    public async Task Only_the_units_that_host_a_requested_screen_are_drawn()
    {
        var units = Units("v2_units_ground", (InnerLeft, "v2_unit_inner_left_ground"), (CenterUpper, "v2_unit_center_upper_ground"));
        using var service = Service(units);
        var readings = (await service.ReadAsync(A350Screen.CaptainPfd, A350Screen.CaptainNd, A350Screen.EngineWarning))!;
        Assert.Equal(new[] { A350Unit.InnerLeft, A350Unit.InnerLeft, A350Unit.CenterUpper }, readings.Select(r => r.Shown!.Unit));
        Assert.Equal(new[] { CenterUpper, InnerLeft }, units.DrawnUnits);   // each once, in the component's order
        Assert.Equal(1, units.Taken);   // one reading for all
    }

    [Theory]
    [InlineData("EFIS")]
    [InlineData("CTR")]
    [InlineData("MFD")]
    public void The_three_old_gauges_are_refused(string gauge)
    {
        using var service = Service(Units("v2_units_ground"));
        // Refused as it is asked, before anything is queued or drawn.
        Assert.Throws<ArgumentException>(() => { _ = service.DrawAsync(("FCU", 0), (gauge, 0)); });
    }

    [Fact]
    public async Task A_starting_unit_reads_what_it_draws()
    {
        // Measured: the captain's inner unit starting answers 9 / 9 and draws only its self test; its PFD and ND are on the
        // captain's outer unit, and the starting unit is not drawn for them.
        var units = Units("v2_units_inner_left_starting", (OuterLeft, "v2_unit_outer_left_inner_left_off"), (InnerLeft, "v2_unit_inner_left_starting"));
        using var service = Service(units);
        var moved = await Read(service, A350Screen.CaptainPfd);
        Assert.Equal(("On the captain's outer screen.", A350UnitState.On), (moved.Said, moved.State));
        Assert.Equal(new[] { OuterLeft }, units.DrawnUnits);

        // No other unit showing them: the starting unit's own texts.
        units.Rows = Rows("v2_units_inner_left_starting").Select(r => r.Ptr == OuterLeft ? r with
            { LeftType = 9, RightType = 9, LeftDisplay = 2652092, RightDisplay = 2652092, LeftClass = "BLANK", RightClass = "BLANK" } : r).ToList();
        units.DrawnUnits.Clear();
        var starting = await Read(service, A350Screen.CaptainPfd);
        Assert.Equal(("SAFETY TEST IN PROGRESS (MAX 30 SECONDS)", (A350ShownDisplay?)null, false, A350UnitState.Starting),
            (starting.Said, starting.Shown, starting.Dark, starting.State));
        Assert.Equal(new[] { InnerLeft }, units.DrawnUnits);
    }

    [Fact]
    public async Task Every_reading_of_the_units_raises_UnitsRead()
    {
        var units = Units("v2_units_ground");
        using var service = Service(units);
        var seen = new List<(IReadOnlyList<A350UnitFacts> Facts, DateTime At)>();
        service.UnitsRead += (facts, at) => { lock (seen) seen.Add((facts, at)); };
        service.UnitsRead += (_, _) => throw new InvalidOperationException("a reader that throws");

        await service.ReadAsync(A350Screen.CaptainOis);
        var facts = Assert.Single(seen).Facts;
        Assert.Equal<A350UnitFacts>(Rows("v2_units_ground").Select(r => new A350UnitFacts(r.Ptr, r.Type, r.State, r.LeftType, r.RightType, r.LeftDisplay, r.RightDisplay)), facts);
        Assert.Equal(T0, seen[0].At);

        Assert.Equal<A350UnitFacts>(facts, (await service.UnitsAsync())!);
        Assert.Equal(2, seen.Count);

        // A reading whose draw then fails still raised it.
        units.DrawTorn = (_, _) => true;
        var unread = await Read(service, A350Screen.CaptainPfd);
        Assert.Equal(A350ScreenReading.Unreadable, unread.Said);
        Assert.Equal(4, seen.Count);   // the reading and its retry
    }

    // Review of the service's worker (plan v2-01 Task 7): it reported the reader healthy whatever its screens read. A screen whose
    // reading is "could not be read" counts as a failed read of that screen, with the gauges' own wording and timing; every screen of
    // a read failing together (the units' facts unreadable) is one line, not one for each.
    [Fact]
    public async Task Screens_that_cannot_be_read_together_are_said_unreadable_once_and_again_when_they_read()
    {
        var units = Units("v2_units_ground", (InnerLeft, "v2_unit_inner_left_ground"));
        var now = T0;
        var said = new List<string>();
        using var service = new A350DisplayService(units) { Warned = _ => { }, Clock = () => now };
        service.Spoken += line => { lock (said) said.Add(line); };

        units.FactsTorn = _ => true;   // every reading torn: every screen unreadable
        for (int read = 0; read < 5; read++)
        {
            var readings = (await service.ReadAsync(A350Screen.CaptainPfd, A350Screen.CaptainNd))!;
            Assert.All(readings, r => Assert.Equal(A350ScreenReading.Unreadable, r.Said));
            now += TimeSpan.FromSeconds(4);
        }
        // The fourth failed read, at 12 s, is ten seconds past the first: one line for both screens.
        Assert.Equal(new[] { "A350 displays cannot be read at the moment" }, said);

        units.FactsTorn = _ => false;
        said.Clear();
        for (int read = 0; read < 4; read++)
        {
            await service.ReadAsync(A350Screen.CaptainPfd, A350Screen.CaptainNd);
            now += TimeSpan.FromSeconds(4);
        }
        Assert.Equal(new[] { "A350 displays readable again" }, said);
    }

    [Fact]
    public async Task A_screen_that_cannot_be_read_alone_is_said_by_its_name()
    {
        // The captain's inner unit's draw fails, the center upper unit's does not: the PFD fails alone, the E/WD reads.
        var units = Units("v2_units_ground", (InnerLeft, "v2_unit_inner_left_ground"));
        var now = T0;
        var said = new List<string>();
        using var service = new A350DisplayService(units) { Warned = _ => { }, Clock = () => now };
        service.Spoken += line => { lock (said) said.Add(line); };

        units.DrawTorn = (_, obj) => obj == InnerLeft;
        for (int read = 0; read < 5; read++)
        {
            var readings = (await service.ReadAsync(A350Screen.CaptainPfd, A350Screen.EngineWarning))!;
            Assert.Equal(A350ScreenReading.Unreadable, readings[0].Said);
            Assert.NotEqual(A350ScreenReading.Unreadable, readings[1].Said);
            now += TimeSpan.FromSeconds(4);
        }
        Assert.Equal(new[] { "A350 captain PFD cannot be read at the moment" }, said);

        units.DrawTorn = (_, _) => false;
        said.Clear();
        for (int read = 0; read < 4; read++)
        {
            await service.ReadAsync(A350Screen.CaptainPfd, A350Screen.EngineWarning);
            now += TimeSpan.FromSeconds(4);
        }
        Assert.Equal(new[] { "A350 captain PFD readable again" }, said);
    }

    // A dark screen, one on a Starting unit and one shown on no screen are good reads: nothing is wrong with the reader.
    [Fact]
    public async Task A_dark_starting_or_unshown_screen_is_a_good_read()
    {
        var now = T0;
        var said = new List<string>();
        var starting = Units("v2_units_inner_left_starting", (OuterLeft, "v2_unit_outer_left_inner_left_off"), (InnerLeft, "v2_unit_inner_left_starting"));
        starting.Rows = Rows("v2_units_inner_left_starting").Select(r => r.Ptr == OuterLeft ? r with
            { LeftType = 9, RightType = 9, LeftDisplay = 2652092, RightDisplay = 2652092, LeftClass = "BLANK", RightClass = "BLANK" } : r).ToList();
        var scenarios = new (Scripted Units, A350Screen Screen, Action<A350ScreenReading> Is)[]
        {
            (Units("v2_units_center_lower_off"), A350Screen.CaptainMfd, r => Assert.True(r.Dark)),
            (starting, A350Screen.CaptainPfd, r => Assert.Equal(A350UnitState.Starting, r.State)),
            (Units("v2_units_center_upper_off"), A350Screen.FirstOfficerMfd, r => Assert.Equal(A350ScreenReading.NotShown, r.Said)),
        };
        foreach (var (units, screen, assertKind) in scenarios)
        {
            using var service = new A350DisplayService(units) { Warned = _ => { }, Clock = () => now };
            service.Spoken += line => { lock (said) said.Add(line); };
            for (int read = 0; read < 8; read++)
            {
                var reading = Assert.Single((await service.ReadAsync(screen, screen))!.Take(1));
                if (read == 0) assertKind(reading);   // the fixture gives the kind of reading this test says
                Assert.NotEqual(A350ScreenReading.Unreadable, reading.Said);
                now += TimeSpan.FromSeconds(4);
            }
        }
        Assert.Empty(said);
    }

    // The monitor's tick (plan v2-01 Task 8 fix round 1): the asked screens and the asked gauges from ONE reading.
    private static int IndexOf(Scripted units, int ptr) => units.Rows.FindIndex(r => r.Ptr == ptr);

    [Fact]
    public async Task One_call_with_screens_and_gauges_takes_one_reading_and_reads_as_the_two_calls_do()
    {
        var units = Units("v2_units_ground", (InnerLeft, "v2_unit_inner_left_ground"), (OuterLeft, "v2_unit_outer_left_inner_left_off"));
        using var service = new A350DisplayService(units) { Warned = _ => { }, Clock = () => T0 };
        var screens = new[] { A350Screen.CaptainPfd, A350Screen.EngineWarning };
        var gauges = new[] { ("DU_A350", IndexOf(units, OuterLeft)), ("DU_A350", IndexOf(units, InnerLeft)) };

        var tick = (await service.ReadAsync(screens, gauges))!;
        Assert.Equal(1, units.Taken);
        var alone = (await service.ReadAsync(screens))!;
        Assert.Equal(2, units.Taken);
        Assert.Equal(alone.Count, tick.Screens!.Count);
        for (int n = 0; n < alone.Count; n++)
        {
            Assert.Equal((alone[n].Screen, alone[n].Said, alone[n].Dark, alone[n].State), (tick.Screens[n].Screen, tick.Screens[n].Said, tick.Screens[n].Dark, tick.Screens[n].State));
            Assert.Equal(alone[n].Shown?.Capture.Texts.Count, tick.Screens[n].Shown?.Capture.Texts.Count);
        }
        // Each gauge is the draw DrawAsync gives: the unit's own capture.
        Assert.Same(units.Draws[OuterLeft], tick.Gauges[0]);
        Assert.Same(units.Draws[InnerLeft], tick.Gauges[1]);
    }

    [Theory]
    [InlineData("EFIS")]
    [InlineData("CTR")]
    [InlineData("MFD")]
    public void A_unit_gauge_is_refused_in_the_tick_too(string gauge)
    {
        using var service = Service(Units("v2_units_ground"));
        Assert.Throws<ArgumentException>(() => { _ = service.ReadAsync(new[] { A350Screen.CaptainPfd }, new[] { (gauge, 0) }); });
    }

    // Torn facts take a fresh reading for the screens, and the gauges are drawn from that one: two readings at most.
    [Fact]
    public async Task A_retry_of_the_screens_never_costs_the_tick_a_third_reading()
    {
        var units = Units("v2_units_ground", (InnerLeft, "v2_unit_inner_left_ground"), (OuterLeft, "v2_unit_outer_left_inner_left_off"));
        units.FactsTorn = taken => taken == 1;   // the first reading torn
        using var service = new A350DisplayService(units) { Warned = _ => { }, Clock = () => T0 };
        var tick = (await service.ReadAsync(new[] { A350Screen.CaptainPfd }, new[] { ("DU_A350", IndexOf(units, OuterLeft)) }))!;
        Assert.Equal(2, units.Taken);
        Assert.Null(tick.Screens![0].Said);
        Assert.Same(units.Draws[OuterLeft], tick.Gauges[0]);
    }

    // A gauge whose draw failed is null in its place (tried again on a fresh reading only when the screens took one), never a throw.
    [Fact]
    public async Task A_gauge_whose_draw_failed_is_null_in_its_place()
    {
        var units = Units("v2_units_ground", (InnerLeft, "v2_unit_inner_left_ground"), (OuterLeft, "v2_unit_outer_left_inner_left_off"));
        units.DrawTorn = (_, obj) => obj == OuterLeft;
        using var service = new A350DisplayService(units) { Warned = _ => { }, Clock = () => T0 };
        var tick = (await service.ReadAsync(new[] { A350Screen.CaptainPfd },
            new[] { ("DU_A350", IndexOf(units, OuterLeft)), ("DU_A350", IndexOf(units, InnerLeft)) }))!;
        Assert.Null(tick.Gauges[0]);
        Assert.Same(units.Draws[InnerLeft], tick.Gauges[1]);
        Assert.InRange(units.Taken, 1, 2);
        Assert.Null(tick.Screens![0].Said);
    }
}
