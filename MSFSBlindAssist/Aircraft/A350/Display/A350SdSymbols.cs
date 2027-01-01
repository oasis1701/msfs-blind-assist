using System.Collections.Concurrent;
namespace MSFSBlindAssist.Aircraft.A350.Display;

/// <summary>What a system page symbol is: the rule that reads its state from the shapes at its place (<see cref="A350SdSymbols"/>).</summary>
public enum A350SymbolKind
{
    Valve, Pump, FlowLine, Contactor, Door, Brake, Marker, Surface, Supply, Computers, Outlet, Gear, Spoilers, Rudder, BrakePressure, Accumulator,
    Outflow, SpeedTarget, Reservoir,
}

/// <summary>A symbol read from a system page: its kind, its name, its state in the 1.2.8 reader's words ("open",
/// "running", "flow"; empty for a symbol whose colour alone is its state), and
/// its place in the display's own coordinates. <see cref="Colour"/> is the colour it is drawn in, said after the state ("closed,
/// green"); empty where nothing is drawn (a line the page draws only while it flows). <see cref="Held"/>: its shapes were caught between
/// two states and it says what the read before said (<see cref="A350SdSymbols.Read(string, A350DrawCapture?, IReadOnlyList{A350Symbol}?)"/>).</summary>
public sealed record A350Symbol(A350SymbolKind Kind, string Name, string State, float X, float Y)
{
    public string Colour { get; init; } = "";

    public bool Held { get; init; }

    /// <summary>Where the page draws the texts this symbol's line says (an actuator's letter in its box, a computer's number, the
    /// group's label), in the display's own coordinates: a text anchored in one is left out of the page's text lines
    /// (<see cref="A350SdPage.Read(IReadOnlyList{IReadOnlyList{DrawnCell}}, int, IReadOnlyList{A350Rect}?)"/>), so it is said once. Empty for a
    /// symbol read from shapes alone.</summary>
    public IReadOnlyList<A350Rect> Covers { get; init; } = Array.Empty<A350Rect>();
}

/// <summary>A symbol's place in a page's table (<see cref="A350SdSymbols"/>): its kind, its name as the 1.2.8 reader said it, the centre of
/// its shapes in the display's own coordinates and how far from it a shape's centre may be. <see cref="Line"/>: which way the flow line
/// runs through a valve or a pump (a valve on a slanted line is never read: a box cannot tell its bar's slant). <see cref="Width"/> and
/// <see cref="Height"/>: a flow line's box, telling it from other lines centred near it (0: any). <see cref="WhenAbsent"/>: what nothing
/// drawn at the place says (a line drawn only while it flows: "no flow"), null to say nothing. <see cref="Words"/>: the page's own words
/// for what the rule reads, by the rule's state, or by the colour for a symbol read by its colour alone (a TR's ring: white "normal",
/// amber "fault").</summary>
public sealed record A350SymbolPlace(A350SymbolKind Kind, string Name, float X, float Y, float Tolerance = A350SdSymbols.Tolerance)
{
    public A350Lie? Line { get; init; }

    public float Width { get; init; }

    public float Height { get; init; }

    public string? WhenAbsent { get; init; }

    public IReadOnlyDictionary<string, string>? Words { get; init; }

    /// <summary>Another name for the symbol in one colour, with no word of <see cref="Words"/> (ENG's frame round an engine: white its start
    /// sequence, amber its alert).</summary>
    public (string Colour, string Name)? NamedIn { get; init; }

    /// <summary>Whether a valve caught turning reads "in transit" (1.2.8's word for its valves); false for a valve 1.2.8 said only open
    /// or closed (the ENG start valves), which is held at its last state instead, as a pump is (<see cref="A350SdSymbols.Turning"/>).</summary>
    public bool SaysInTransit { get; init; } = true;

    /// <summary>A group's boxes (<see cref="A350SymbolKind.Supply"/>, <see cref="A350SymbolKind.Computers"/>): each one's top left corner,
    /// in the order they are said in the group's one line. The place's own X and Y are the first box's.</summary>
    public IReadOnlyList<(float X, float Y)>? Boxes { get; init; }

    /// <summary>The labels the page draws for a group, which the group's name says ("SLATS", "INNER", "PRIM"): left out of the page's
    /// text lines while the group is read and the label's colour says no more than the group's line does.</summary>
    public IReadOnlyList<SdLabel>? Labels { get; init; }

    /// <summary>Where the page draws a text in place of a supply's box (WHEEL: a pair of brakes' "Y ACCU" while its system has no
    /// pressure): said, with its colour, as the supply.</summary>
    public (float X, float Y)? TextInstead { get; init; }

    /// <summary>For a supply whose boxes take each its own form (WHEEL on the A350-1000: a bogie's brakes on the yellow and the green
    /// system, a box for the one at pressure beside the other's accumulator's name): where the page draws a text in place of each box,
    /// in the boxes' order. Each box is then said on its own (its box, else the text in its place, else nothing), never all or none.</summary>
    public IReadOnlyList<(float X, float Y)>? TextsInstead { get; init; }
}

/// <summary>
/// The system page's symbols as 2.0.0 draws them (pure): plain strokes and fills, no sprite atlas. A symbol is found by its page's table
/// (<see cref="A350SymbolPlace"/>: a name, an anchor point, a tolerance) and read by its kind's rule on the shapes centred there, each rule
/// proven on a pair of captures showing both states (plan v2-05 Task 5; the pairs in the rules' comments, fixtures <c>v2_sd_*</c>):
/// <list type="bullet">
/// <item>Valve: a ring (about 43 px) and a 3 px bar through it; the bar along the flow line is open, across it closed, slanted in transit
/// (held at its last state where its place never says in transit: <see cref="A350SymbolPlace.SaysInTransit"/>).</item>
/// <item>Pump: a ring and a bar; a full bar along the line is running; a short bar across it standby in a green ring, off in an amber
/// one; no bar and a "LO" drawn in the ring, LO.</item>
/// <item>Flow line: drawn green, flow; amber or white, no flow; not drawn, what its place says (<see cref="A350SymbolPlace.WhenAbsent"/>).</item>
/// <item>Marker and contactor: their colour alone (a filled or outlined bus indicator, a small ring), unless the page words it.</item>
/// <item>Door: a green outline closed, an amber fill open (plan v2-05 Task 8).</item>
/// <item>Surface and rudder: a flight control surface's bar on its scale, on the middle mark neutral, from it the way it runs and how
/// far of the half scale ("up 55 percent").</item>
/// <item>Spoilers, gear, outlet valve, brake pressure, accumulator: A350SdGauges.cs.</item>
/// <item>Supply: a group of the aircraft's hydraulic indication boxes (an actuator's on F/CTL, a gear's or a pair of brakes' on WHEEL),
/// each said as drawn: its system's letter or "electric" for the lightning symbol, its colour, "failed" in an amber frame (A350-38).</item>
/// <item>Computers: a group of flight control computers' boxes on F/CTL, each said as its number or X and its colour (A350-38).</item>
/// <item>Brake: the arc the WHEEL page draws over the hottest brake's wheel, green or amber; a brake with no arc says nothing (its
/// wheel is drawn one way, hot or cold).</item>
/// </list>
/// A generator has no symbol: ELEC AC draws its name, its figures or OFF, and its line contactor's ring (v2_sd_elac_engines,
/// v2_sd_elac_gen1a_fault; the same with an engine shut down in flight, 2026-12-26).
/// A symbol the rule cannot name with certainty is never said as something else: it reads nothing (one debug line a symbol), or the read
/// before's state where the caller gives that read. Shadows (the black outline under each stroke) are never read.
/// </summary>
public static partial class A350SdSymbols
{
    /// <summary>How far a shape's centre may be from a symbol's place by default: a ring's and its bar's centres agree within 1 px on every
    /// page, a neighbouring symbol's is 40 px away or more.</summary>
    public const float Tolerance = 4;

    // Sizes measured on the v2_sd_* captures: a valve's or a pump's ring is 41 to 45 px a side (the ENG page's start valve 55, its bar 53:
    // plan v2-05 Task 6, v2_sd_eng_start_t00 / _t15), a small ring (a contactor, a TR's feed) 19; a pump's full bar 41 long, its short
    // bar 27; a bar 3 px across (A350ShapeReader.ThinAcross). The APU page's dial needles, 57 px a side and more, are never a ring.
    private const float RingMin = 35, RingMax = 56, SmallRingMin = 12, SmallRingMax = 26, BarMin = 20, ShortOfFull = 8;

    // A straight bar 3 px across and L long turned between flat and upright: its box's sides add to (L + 3) times (cos + sin), from L + 3
    // flat to (L + 3) times 1.41 at 45 degrees, and each side is at most (L + 3) / 1.41 there. Every bar measured is its ring's side less 0
    // to 4 (41 in 43 and 45 px rings, 39 in 41, the ENG start valve's 53 in 55), so the band is taken from the ring at the place: sides
    // adding to its side less 1 up to 1.5 times its side, the shorter side under 0.85 of it (a ring's own box is its side both ways; a
    // small ring's sides add to 38, under the band of any valve ring). Task 6 fix round 1: one band for every ring size.
    private const float SlantedSumBelowSide = 1, SlantedSumTimesSide = 1.5f, SlantedShortTimesSide = 0.85f;

    /// <summary>A valve's or pump's ring at a place: the largest ring-sized box there, as the start valve's 53 px bar at 45 degrees has a
    /// 40 px square box of its own.</summary>
    private static DrawnShape? RingAt(IReadOnlyList<DrawnShape> near) =>
        near.Where(s => IsRing(s, RingMin, RingMax)).OrderByDescending(SideOf).FirstOrDefault();

    /// <summary>A ring's side: the shorter of its box's.</summary>
    private static float SideOf(DrawnShape ring) => Math.Min(A350ShapeReader.Width(ring), A350ShapeReader.Height(ring));

    /// <summary>The colours a system page symbol is drawn in as a state, said where drawn; any other names no state (grey, black; cyan,
    /// which these pages draw for units and labels, no pair showing a symbol in it).</summary>
    private static readonly HashSet<string> StateColours = new(StringComparer.Ordinal) { "green", "amber", "red", "white" };

    /// <summary>Why a symbol is not read when its bar is caught turning between its two proven lies: the one reason a reader holds the read
    /// before (<see cref="A350SymbolHold"/>). Every other reason (XX in a ring, a ring with no bar, two bars) is a draw that stays, and
    /// reads nothing.</summary>
    internal const string Turning = "its bar is turning";

    /// <summary>The pages' tables, by the page's title as drawn (<see cref="A350SdPage.TitleOfPage"/>): filled page by page in plan v2-05
    /// Tasks 6 to 8. A page with none reads no symbol. A place enters only where a pair of captures shows it in two states (each named
    /// beside it); a symbol drawn in one state only reads nothing.</summary>
    internal static readonly IReadOnlyDictionary<string, A350SymbolPlace[]> Tables = new Dictionary<string, A350SymbolPlace[]>(StringComparer.Ordinal)
    {
        // ENG, each engine's start: engine 2's v2_sd_eng_start_t00 / _t15, engine 1's v2_sd_eng_start1_t00 / _t05 (plan v2-05 Task 7,
        // measured, not taken by symmetry). The start valve on its upright duct (a flat bar closed, an upright one open); the start box, a
        // white outline round the engine's column, drawn while it starts (1.2.8's "start sequence: in progress"), amber on engine 1 with its
        // fire or its failure (v2_sd_eng_fire1).
        ["ENG"] = new[]
        {
            // 1.2.8 said them only open or closed: caught turning, each is held at its last state (fix round 1).
            new A350SymbolPlace(A350SymbolKind.Valve, "Engine 1 start valve", 196, 849) { Line = A350Lie.Vertical, SaysInTransit = false },
            new A350SymbolPlace(A350SymbolKind.Marker, "Engine 1 start sequence", 196, 609) { Words = Say(("white", "in progress")), NamedIn = ("amber", "Engine 1 alert frame") },
            new A350SymbolPlace(A350SymbolKind.Valve, "Engine 2 start valve", 616, 849) { Line = A350Lie.Vertical, SaysInTransit = false },
            new A350SymbolPlace(A350SymbolKind.Marker, "Engine 2 start sequence", 616, 609) { Words = Say(("white", "in progress")), NamedIn = ("amber", "Engine 2 alert frame") },
        },
        // APU: the generator's supply mark over its box (v2_sd_apu_apu green, v2_sd_apu_engines white: 1.2.8's "supplying" and "not
        // supplying") and the bleed valve on its upright duct (v2_sd_apu_apu / _switched).
        ["APU"] = new[]
        {
            new A350SymbolPlace(A350SymbolKind.Contactor, "APU generator supply", 201, 326.7f)
            {
                Words = Say(("green", "supplying"), ("white", "not supplying")),
            },
            new A350SymbolPlace(A350SymbolKind.Valve, "APU bleed valve", 643, 364) { Line = A350Lie.Vertical },
        },
        // BLEED. Each pack's outlet arrow, drawn green or not at all (v2_sd_bleed_apu / _switched; pack 2 again _eng1_only); the pack
        // valves on their upright ducts (pack 1 _apu / _switched, pack 2 _apu / _eng1_only); the crossbleed on the horizontal duct (_apu
        // open / _engines closed); the APU bleed valve (_apu / _switched); the wing anti-ice marks, not drawn with it off and amber with it
        // on and its pressure low (_apu / _switched: 1.2.8's "on"); each engine's IP and HP valves on their upright ducts (_apu amber and
        // across, _engines green and along).
        ["BLEED"] = new[]
        {
            // The arrow is 51 px tall; its box is 47 (within the size slack) so that it ends below the MIX AIR box (to y 313.25), drawn
            // in every state, and an empty box can say "no flow".
            new A350SymbolPlace(A350SymbolKind.FlowLine, "Pack 1 outlet", 204, 337) { Width = 18.7f, Height = 47, WhenAbsent = "no flow" },
            new A350SymbolPlace(A350SymbolKind.FlowLine, "Pack 2 outlet", 614, 337) { Width = 18.7f, Height = 47, WhenAbsent = "no flow" },
            new A350SymbolPlace(A350SymbolKind.Valve, "Pack 1 valve", 202, 535) { Line = A350Lie.Vertical },
            new A350SymbolPlace(A350SymbolKind.Valve, "Pack 2 valve", 612, 535) { Line = A350Lie.Vertical },
            new A350SymbolPlace(A350SymbolKind.Valve, "Crossbleed valve", 470, 610) { Line = A350Lie.Horizontal },
            new A350SymbolPlace(A350SymbolKind.Valve, "APU bleed valve", 410, 665) { Line = A350Lie.Vertical },
            new A350SymbolPlace(A350SymbolKind.Contactor, "Left wing anti-ice", 167.4f, 610) { Words = Say(("amber", "on")) },
            new A350SymbolPlace(A350SymbolKind.Contactor, "Right wing anti-ice", 646.6f, 610) { Words = Say(("amber", "on")) },
            new A350SymbolPlace(A350SymbolKind.Valve, "Ram air valve", 757, 393) { Line = A350Lie.Vertical },   // v2_sd_bleed_ram_air open / _apu shut
            new A350SymbolPlace(A350SymbolKind.Valve, "Engine 1 IP valve", 203, 767) { Line = A350Lie.Vertical },
            new A350SymbolPlace(A350SymbolKind.Valve, "Engine 1 HP valve", 235, 835) { Line = A350Lie.Vertical },
            new A350SymbolPlace(A350SymbolKind.Valve, "Engine 2 IP valve", 612, 767) { Line = A350Lie.Vertical },
            new A350SymbolPlace(A350SymbolKind.Valve, "Engine 2 HP valve", 644, 835) { Line = A350Lie.Vertical },
        },
        // COND: the hot air valves on their upright ducts (v2_sd_cond_apu / _switched; hot air 2 again _engines / _eng1_only) and each
        // one's outlet, a duct drawn green while it is open and not drawn while shut. Not drawn says nothing: the outlet's box crosses the
        // cabin's own duct, drawn in every state, so its absence is never proven by an empty box.
        ["COND"] = new[]
        {
            new A350SymbolPlace(A350SymbolKind.Valve, "Hot air 1 valve", 86, 759) { Line = A350Lie.Vertical },
            new A350SymbolPlace(A350SymbolKind.Valve, "Hot air 2 valve", 708, 759) { Line = A350Lie.Vertical },
            new A350SymbolPlace(A350SymbolKind.FlowLine, "Hot air 1 outlet", 241, 730) { Width = 313, Height = 20.9f },
            new A350SymbolPlace(A350SymbolKind.FlowLine, "Hot air 2 outlet", 553, 730) { Width = 313, Height = 20.9f },
            new A350SymbolPlace(A350SymbolKind.Valve, "Ram air valve", 613, 846) { Line = A350Lie.Vertical },   // v2_sd_cond_ram_air open / _apu shut
            OutletPlace("Avionics front skin valve", 49, 642, 67, 652), OutletPlace("Avionics lower skin valve", 156, 669, 180, 669),
            OutletPlace("Forward cargo outlet valve", 256, 627, 279, 627), OutletPlace("Aft cargo outlet valve", 549, 627, 572, 627),
            OutletPlace("Bulk cargo outlet valve", 665, 627, 688, 627),
            // A hold's extract fan, drawn amber alone (its smoke, v2_sd_cond_smoke_cargo) and not drawn while it is well.
            new A350SymbolPlace(A350SymbolKind.Marker, "Forward cargo extract fan", 275, 613), new A350SymbolPlace(A350SymbolKind.Marker, "Aft cargo extract fan", 568, 613),
            new A350SymbolPlace(A350SymbolKind.Marker, "Bulk cargo extract fan", 684, 613),
        },
        // CAB PRESS: each pack's inlet arrow, drawn green while the pack runs, not drawn while it is off (v2_sd_press_apu / _switched;
        // pack 2 again _engines / _eng1_only).
        ["CAB PRESS"] = new[]
        {
            new A350SymbolPlace(A350SymbolKind.FlowLine, "Pack 1 inlet", 103, 862.9f) { Width = 18.6f, Height = 47.3f, WhenAbsent = "no flow" },
            new A350SymbolPlace(A350SymbolKind.FlowLine, "Pack 2 inlet", 688, 862.9f) { Width = 18.6f, Height = 47.3f, WhenAbsent = "no flow" },
            new A350SymbolPlace(A350SymbolKind.SpeedTarget, "Cabin vertical speed target", 639.5f, 521),
            new A350SymbolPlace(A350SymbolKind.Outflow, "Forward outflow valve", 323, 826),
            new A350SymbolPlace(A350SymbolKind.Outflow, "Aft outflow valve", 587, 826),
            OutletPlace("Avionics extract overboard valve", 157, 822, 176.5f, 824) with
                { Labels = new[] { new SdLabel("AVNCS", 203, 767), new SdLabel("EXTRACT", 203, 792), new SdLabel("OVBD", 203, 816) } },
        },
        // HYD (plan v2-05 Task 7). Each system's pressure arrow over its name, amber at no pressure and green at 5000 PSI
        // (v2_sd_hyd_apu / _engines: 1.2.8's "low" and "normal"); each engine's two pumps on their upright lines, engine 1's left
        // (green at 105, 616, yellow at 201, 447), engine 2's right (612, 616 and 707, 447): an amber ring with LO and no bar with the
        // engines off, a green ring and a full upright bar running (_apu / _engines; engine 1's green pump off in _switched, an amber ring
        // and a short flat bar; _eng1_only and _eng2_only each side running and LO). Which pump is which: the green system's line runs
        // from GREEN down x 105 to the pumps at y 616, the yellow's from YELLOW to the pumps at y 447, and A350_HYD_PUMP_ENG_1_GREEN
        // changed the one at 105, 616.
        ["HYD"] = new[]
        {
            new A350SymbolPlace(A350SymbolKind.Marker, "Green system pressure", 175, 303.9f) { Words = Say(("amber", "low"), ("green", "normal")) },
            new A350SymbolPlace(A350SymbolKind.Marker, "Yellow system pressure", 635, 303.9f) { Words = Say(("amber", "low"), ("green", "normal")) },
            new A350SymbolPlace(A350SymbolKind.Pump, "Engine 1 green pump", 105, 616) { Line = A350Lie.Vertical },
            new A350SymbolPlace(A350SymbolKind.Pump, "Engine 1 yellow pump", 201, 447) { Line = A350Lie.Vertical },
            new A350SymbolPlace(A350SymbolKind.Pump, "Engine 2 green pump", 612, 616) { Line = A350Lie.Vertical },
            new A350SymbolPlace(A350SymbolKind.Pump, "Engine 2 yellow pump", 707, 447) { Line = A350Lie.Vertical },
            // Each pump's fire shut-off valve, along its line open, across it and amber once the engine's fire button is out
            // (v2_sd_hyd_fire12 beside _engines).
            new A350SymbolPlace(A350SymbolKind.Valve, "Engine 1 green fire valve", 105, 678) { Line = A350Lie.Vertical }, new A350SymbolPlace(A350SymbolKind.Valve, "Engine 1 yellow fire valve", 201, 510) { Line = A350Lie.Vertical },
            new A350SymbolPlace(A350SymbolKind.Valve, "Engine 2 green fire valve", 612, 678) { Line = A350Lie.Vertical }, new A350SymbolPlace(A350SymbolKind.Valve, "Engine 2 yellow fire valve", 707, 510) { Line = A350Lie.Vertical },
            // Each reservoir's level, a bar with no figure (_engines beside _hyd_gy: 68 and 60 percent of its glass).
            new A350SymbolPlace(A350SymbolKind.Reservoir, "Green reservoir", 106, 799) { Labels = new[] { new SdLabel("GREEN RSVR", 71, 913) } },
            new A350SymbolPlace(A350SymbolKind.Reservoir, "Yellow reservoir", 708, 799) { Labels = new[] { new SdLabel("YELLOW RSVR", 580, 913) } },
        },
        // ELEC DC (Task 7). TR 2's feed under its values, white, amber with AC 2 unpowered (_apu / _switched; 1.2.8's TR feed words).
        // The ring over each battery is green while its current is above 0 A, so it charges, and an amber one stands lower while the
        // battery feeds (OTHH, 2026-12-25, on batteries alone: -17, -27 and -1 A). BAT 1 never fed: its amber ring's place is not known.
        ["ELEC DC"] = new[]
        {
            new A350SymbolPlace(A350SymbolKind.Contactor, "BAT 1", 89, 472) { Words = Charge }, new A350SymbolPlace(A350SymbolKind.Contactor, "BAT EMER 1", 264, 472) { Words = Charge },
            new A350SymbolPlace(A350SymbolKind.Contactor, "BAT EMER 2", 558, 472) { Words = Charge }, new A350SymbolPlace(A350SymbolKind.Contactor, "BAT 2", 733, 472) { Words = Charge },
            new A350SymbolPlace(A350SymbolKind.Contactor, "BAT EMER 1", 264, 538) { Words = Charge }, new A350SymbolPlace(A350SymbolKind.Contactor, "BAT EMER 2", 558, 538) { Words = Charge },
            new A350SymbolPlace(A350SymbolKind.Contactor, "BAT 2", 733, 628) { Words = Charge },
            new A350SymbolPlace(A350SymbolKind.Contactor, "TR 1 feed", 110, 861) { Words = Feed }, new A350SymbolPlace(A350SymbolKind.Contactor, "TR EMER 1 feed", 294, 861) { Words = Feed },
            new A350SymbolPlace(A350SymbolKind.Contactor, "TR EMER 2 feed", 525, 861) { Words = Feed }, new A350SymbolPlace(A350SymbolKind.Contactor, "TR 2 feed", 708, 861) { Words = Feed },
        },
        // ELEC AC (Task 7). Each bus's transformer between its 115 and its 230 bar (ATU, and the emergency buses' own): a green fill
        // powered, an amber one failed, a white outline not powered (v2_sd_elac_apu / _switched, _atus_failed; until 2026-12-25 said as
        // "AC 2 A bus indicator: green"); each TR's feed (_apu / _switched, _batteries); the APU generator's and each
        // engine generator's line contactor, a small ring green while it supplies and white while not (APU GEN _apu / _engines, GEN 1A to
        // 2A _apu / _engines; GEN 1A white again in _eng2_only, not drawn in _gen1a_fault: 1.2.8's sources "supplying" and "not
        // supplying"). EXT 2's line contactor under its name, white with ground power off or only available and green with EXT 2 on
        // (v2_sd_elac_apu, _ext_avail / _ext_on, the live aircraft 2026-12-19); EXT 1's green with EXT 1 alone on (v2_sd_elac_ext_1_only).
        ["ELEC AC"] = new[]
        {
            new A350SymbolPlace(A350SymbolKind.Contactor, "EXT 1", 104, 506) { Words = Supplying }, new A350SymbolPlace(A350SymbolKind.Contactor, "EXT 2", 711, 506) { Words = Supplying },
            new A350SymbolPlace(A350SymbolKind.Marker, "AC EMER 1 transformer", 231, 371) { Words = Transformer }, new A350SymbolPlace(A350SymbolKind.Marker, "AC EMER 2 transformer", 589, 371) { Words = Transformer },
            new A350SymbolPlace(A350SymbolKind.Marker, "ATU 1A", 55, 605) { Words = Transformer }, new A350SymbolPlace(A350SymbolKind.Marker, "ATU 1B", 207, 605) { Words = Transformer },
            new A350SymbolPlace(A350SymbolKind.Marker, "ATU 2B", 611, 605) { Words = Transformer }, new A350SymbolPlace(A350SymbolKind.Marker, "ATU 2A", 763, 605) { Words = Transformer },
            new A350SymbolPlace(A350SymbolKind.Contactor, "TR EMER 1 feed", 261, 426) { Words = Feed }, new A350SymbolPlace(A350SymbolKind.Contactor, "TR EMER 2 feed", 553, 426) { Words = Feed },
            new A350SymbolPlace(A350SymbolKind.Contactor, "TR 1 feed", 65, 660) { Words = Feed }, new A350SymbolPlace(A350SymbolKind.Contactor, "TR 2 feed", 749, 660) { Words = Feed },
            new A350SymbolPlace(A350SymbolKind.Contactor, "APU GEN", 408, 726) { Words = Supplying },
            new A350SymbolPlace(A350SymbolKind.Contactor, "GEN 1A", 105, 739) { Words = Supplying },
            new A350SymbolPlace(A350SymbolKind.Contactor, "GEN 1B", 258, 739) { Words = Supplying },
            new A350SymbolPlace(A350SymbolKind.Contactor, "GEN 2B", 559, 739) { Words = Supplying },
            new A350SymbolPlace(A350SymbolKind.Contactor, "GEN 2A", 712, 739) { Words = Supplying },
        },
        // FUEL (Task 7). Each engine's LP valve on its upright line under the engine's number, amber and across with the engines off,
        // green and along running (v2_sd_fuel_apu / _engines; engine 2's again _eng1_only); crossfeed A on the horizontal crossfeed line
        // (_apu closed / _switched open, Task 5); the left main pump (_apu running / _switched off, its switch) and the centre left pump
        // (_apu standby / _switched off, the bus tie off), on their upright lines.
        ["FUEL"] = new[]
        {
            new A350SymbolPlace(A350SymbolKind.Valve, "Engine 1 LP valve", 157, 466) { Line = A350Lie.Vertical },
            new A350SymbolPlace(A350SymbolKind.Valve, "Engine 2 LP valve", 664, 466) { Line = A350Lie.Vertical },
            new A350SymbolPlace(A350SymbolKind.Valve, "Crossfeed A valve", 377, 512) { Line = A350Lie.Horizontal },
            new A350SymbolPlace(A350SymbolKind.Valve, "Crossfeed B valve", 445, 484) { Line = A350Lie.Horizontal },   // v2_sd_fuel_right_main_crossfeed_b
            new A350SymbolPlace(A350SymbolKind.Pump, "Left main pump", 132, 609) { Line = A350Lie.Vertical },
            new A350SymbolPlace(A350SymbolKind.Pump, "Left standby pump", 182, 609) { Line = A350Lie.Vertical },   // this one, the center right and the right wing's: v2_sd_fuel_*_pumps_failed
            new A350SymbolPlace(A350SymbolKind.Pump, "Center left pump", 309, 609) { Line = A350Lie.Vertical },
            new A350SymbolPlace(A350SymbolKind.Pump, "Center right pump", 513, 609) { Line = A350Lie.Vertical }, new A350SymbolPlace(A350SymbolKind.Pump, "Right main pump", 639, 609) { Line = A350Lie.Vertical },
            new A350SymbolPlace(A350SymbolKind.Pump, "Right standby pump", 689, 609) { Line = A350Lie.Vertical },
        },
        // DOOR (Task 8), in the cabin's order: the eight passenger doors, then the forward, aft and bulk cargo doors, each closed in
        // v2_sd_door_apu and open in v2_sd_door_all_open (door 1L again in _1l_open_armed, the forward cargo door in _1l_fwd_cargo_open),
        // every one measured on its own capture. The avionics door and the escape hatch are drawn green in every capture: unproven, not here.
        ["DOOR"] = new[]
        {
            Door("Door 1L", 271, 422), Door("Door 1R", 344, 422), Door("Door 2L", 271, 525), Door("Door 2R", 344, 525),
            Door("Door 3L", 271, 666), Door("Door 3R", 344, 666), Door("Door 4L", 271, 837), Door("Door 4R", 344, 837),
            Door("Forward cargo door", 341, 474), Door("Aft cargo door", 341, 763), Door("Bulk cargo door", 271, 800.5f),
        },
        // F/CTL (Task 8): each elevator's and aileron's pointer on its scale, named by where the page draws it (the elevators either side
        // of the tail, the ailerons two on each wing, outer then inner), each scale's middle mark its anchor: neutral in
        // v2_sd_fctl_eng1_only, deflected in _apu, every one measured on its own capture; the rudder and the spoilers from
        // v2_sd_fctl_spoilers (2026-12-25). The flaps and slats (one drawn state) are not here.
        // Of 2026-12-19 (rule A350-38), from the captures with MORE: the flight control computers and
        // the slat and flap systems, top left and top right (each group drawn while one of its own is not healthy, or with MORE), and
        // each surface's actuators (all drawn while the green or yellow pressure is low, both FCDCs have failed, or with MORE), every
        // box's corner measured on v2_sd_fctl_more and again on _apu, _switched, _engines_more and _airborne_more. The page reads from
        // its top: the computers, the rudder's actuators, each elevator and its actuators, the pitch trim's, the slats', each aileron
        // and its actuators, the flaps'.
        ["F/CTL"] = new[]
        {
            Computers("PRIM", ("PRIM", 44, 396), (36, 370), (60, 382), (84, 394)),
            Computers("SEC", ("SEC", 53, 471), (37, 445), (61, 457), (86, 469)),
            Computers("Slats systems", ("SLATS", 638, 401), (643, 374), (666, 386)),
            Computers("Flaps systems", ("FLAPS", 639, 469), (643, 443), (666, 455)),
            new A350SymbolPlace(A350SymbolKind.Rudder, "Rudder", 411, 418), Supply("Rudder actuators", (300, 373), (300, 407), (300, 441)),
            Surface("Left elevator", 241.5f, 536), Supply("Left elevator actuators", (230, 607), (230, 637)),
            Surface("Right elevator", 579.5f, 536), Supply("Right elevator actuators", (568, 607), (568, 637)),
            Supply("Pitch trim actuators", (350, 608), (350, 638)),
            Supply("Slats actuators", (382, 718), (415, 718)) with { Labels = new[] { new SdLabel("SLATS", 372, 710) } },
            Surface("Left outer aileron", 63.5f, 781), Supply("Left outer aileron actuators", (48, 858), (48, 888)),
            Surface("Left inner aileron", 84.5f, 781), Supply("Left inner aileron actuators", (78, 858), (78, 888)),
            SpoilerPlace("Left spoilers", 15, (345, 752), (316, 752), (258, 742), (228, 742), (200, 742), (170, 742), (142, 742)),
            SpoilerPlace("Right spoilers", 15, (462, 752), (491, 752), (548, 742), (577, 742), (607, 742), (635, 742), (665, 742)),
            Surface("Right inner aileron", 734.5f, 781), Supply("Right inner aileron actuators", (720, 858), (720, 888)),
            Surface("Right outer aileron", 756.5f, 781), Supply("Right outer aileron actuators", (750, 858), (750, 888)),
            // INNER is drawn amber by the check that frames the inner flaps' two boxes; FLAPS amber only with inner and outer failed.
            Supply("Inner flaps actuators", (306, 882), (360, 882)) with { Labels = new[] { new SdLabel("INNER", 306, 872) } },
            Supply("Outer flaps actuators", (430, 882), (464, 882), (498, 882)) with
            {
                Labels = new[] { new SdLabel("FLAPS", 371, 852), new SdLabel("OUTER", 437, 872) },
            },
        },
        // WHEEL (2026-12-19, rule A350-38): the hydraulic supply of the nose gear (between its doors), the nose wheel steering (over its
        // symbol), each main gear, and each pair of brakes (between the pair's temperatures), drawn while the green or yellow pressure
        // is low or with MORE (v2_sd_wheel_apu amber, _engines_more green, _engines none). A pair of brakes whose system has no pressure
        // draws its accumulator's name left of the box's place instead ("Y ACCU", green or amber by the accumulator's pressure). The
        // wheels have one drawn state each: not here. Before them the spoilers, the gears and the gauges (WheelGauges) and the arc
        // over the hottest brake (HottestArcs). This is the A350-900's page, read for a draw holding its eight brake numbers (PlacesOf).
        ["WHEEL"] = WheelGauges.Concat(HottestArcs(642.1f, 785.1f)).Concat(WheelGears).Concat(new[]
        {
            Supply("Brakes 1 and 2 hydraulic supply", (120, 655)) with { TextInstead = (90, 673) },
            Supply("Brakes 3 and 4 hydraulic supply", (395, 655)) with { TextInstead = (365, 673) },
            Supply("Brakes 5 and 6 hydraulic supply", (120, 797)) with { TextInstead = (90, 815) },
            Supply("Brakes 7 and 8 hydraulic supply", (395, 797)) with { TextInstead = (365, 815) },
        }).ToArray(),
        // WHEEL as the A350-1000 draws it (2026-12-20: v2_sd_wheel_1000_hot and _hot_more, no pressure; _engines_more at pressure with
        // MORE, _engines without; _green_only, the green system alone at pressure): three rows of brakes, and on each bogie two
        // supplies of its brakes, the yellow system's box between the first and second rows and the green system's between the second
        // and third, each a box while its own system has pressure and that system's accumulator's name, 48 px left of the box's place,
        // while it has none (_green_only draws a box beside a name). The page does not draw which of the bogie's six brakes a box
        // feeds, so the line names the bogie. Read for a draw holding its twelve brake numbers.
        [Wheel1000] = WheelGauges.Concat(HottestArcs(612.1f, 723.1f, 833.1f)).Concat(WheelGears).Concat(new[]
        {
            Supply("Left brakes hydraulic supply", (136, 700), (106, 806)) with { TextsInstead = new[] { (88f, 718f), (58f, 824f) } },
            Supply("Right brakes hydraulic supply", (411, 700), (381, 806)) with { TextsInstead = new[] { (363f, 718f), (333f, 824f) } },
        }).ToArray(),
    };

    /// <summary>The key of the A350-1000's WHEEL table in <see cref="Tables"/>: no page's title, so only <see cref="PlacesOf(string?, A350DrawCapture?)"/>
    /// reaches it.</summary>
    internal const string Wheel1000 = "WHEEL, twelve brakes";

    /// <summary>WHEEL's supplies both variants draw at the same places: the nose gear's, the nose wheel steering's and each main gear's.
    /// Read alone for a WHEEL draw that holds neither variant's brake numbers. (A property: <see cref="Tables"/>, declared above, is
    /// initialized before any later static field.)</summary>
    private static A350SymbolPlace[] WheelGears => new[]
    {
        Supply("Nose gear hydraulic supply", (259, 404)), Supply("Nose wheel steering hydraulic supply", (259, 491)),
        Supply("Left main gear hydraulic supply", (112, 502)), Supply("Right main gear hydraulic supply", (404, 502)),
    };

    /// <summary>The places of the arc over the hottest brake (<see cref="Hottest"/>), one a brake: on the top of each wheel's outline,
    /// four wheels a row left to right at each of <paramref name="rows"/>, numbered as the page numbers its brakes.</summary>
    private static IEnumerable<A350SymbolPlace> HottestArcs(params float[] rows) =>
        rows.SelectMany((y, row) => new[] { 68.5f, 200.2f, 343.5f, 475.2f }
            .Select((x, i) => new A350SymbolPlace(A350SymbolKind.Brake, $"Brake {row * 4 + i + 1}", x, y)));

    /// <summary>A group of hydraulic indication boxes (<see cref="Supplies"/>), named by what they supply.</summary>
    private static A350SymbolPlace Supply(string name, params (float X, float Y)[] boxes) =>
        new(A350SymbolKind.Supply, name, boxes[0].X, boxes[0].Y) { Boxes = boxes };

    /// <summary>A group of computers' boxes (<see cref="ComputerBoxes"/>) under the label the page draws for it.</summary>
    private static A350SymbolPlace Computers(string name, (string Text, float X, float Y) label, params (float X, float Y)[] boxes) =>
        new(A350SymbolKind.Computers, name, boxes[0].X, boxes[0].Y) { Boxes = boxes, Labels = new[] { new SdLabel(label.Text, label.X, label.Y) } };

    private static A350SymbolPlace Door(string name, float x, float y) => new(A350SymbolKind.Door, name, x, y);

    /// <summary>A surface's place: its scale's outline, 16 by 123 px, about its middle mark (the scale's grey bar, 15 by 120 px about the
    /// same mark, where the outline is not drawn).</summary>
    private static A350SymbolPlace Surface(string name, float x, float y) => new(A350SymbolKind.Surface, name, x, y) { Width = 16, Height = 123 };

    /// <summary>A source's words by its contactor's colour (1.2.8's EXT, APU GEN: green "supplying", white "not supplying").</summary>
    private static IReadOnlyDictionary<string, string> Supplying => Say(("green", "supplying"), ("white", "not supplying"));

    private static IReadOnlyDictionary<string, string> Transformer => Say(("green", "powered"), ("white", "not powered"), ("amber", "fault"));

    private static IReadOnlyDictionary<string, string> Feed => Say(("white", "normal"), ("amber", "fault"));

    private static IReadOnlyDictionary<string, string> Charge => Say(("green", "charging"), ("amber", "discharging"));

    /// <summary>A place's own words, by the rule's state or the colour of a symbol read by its colour alone.</summary>
    private static IReadOnlyDictionary<string, string> Say(params (string Key, string Word)[] words) =>
        words.ToDictionary(w => w.Key, w => w.Word, StringComparer.Ordinal);

    /// <summary>A page's symbols from its strokes and fills: each symbol of the page's table found at its place and read by its kind's rule.
    /// <paramref name="own"/> is the left display's own capture (class EWD), which draws the system page.</summary>
    public static IReadOnlyList<A350Symbol> Read(string page, A350DrawCapture own) => Read(page, own, null);

    /// <summary><see cref="Read(string, A350DrawCapture)"/> holding a symbol whose bar is caught turning (<see cref="Turning"/>) at what
    /// <paramref name="last"/> said, once: a held symbol is never held again. <paramref name="last"/> must be the same reader's read just
    /// before, of the same page (<see cref="A350SymbolHold"/> keeps it so); any other reason a symbol is not read holds nothing.</summary>
    public static IReadOnlyList<A350Symbol> Read(string page, A350DrawCapture? own, IReadOnlyList<A350Symbol>? last) =>
        Read(page, PlacesOf(page, own), own, last);

    /// <summary>A page's table, empty for a page with none.</summary>
    internal static IReadOnlyList<A350SymbolPlace> PlacesOf(string? page) =>
        page != null && Tables.TryGetValue(page, out var places) ? places : Array.Empty<A350SymbolPlace>();

    /// <summary>A page's table for a draw: WHEEL's is its variant's, told by the brake numbers the draw holds
    /// (<see cref="A350SdPage.WheelBrakes"/>, rule A350-39): eight, the A350-900's; twelve, the A350-1000's; neither set whole, the
    /// gears, their supplies and the gauges alone, so no brake's supply or arc is read at another variant's place.</summary>
    internal static IReadOnlyList<A350SymbolPlace> PlacesOf(string? page, A350DrawCapture? own)
    {
        if (page != "WHEEL") return PlacesOf(page);
        var texts = (own?.Texts ?? Array.Empty<DrawnText>()).Where(t => !t.Clipped).Select(t => (t.Text, t.ColourName, t.X, t.Y));
        return A350SdPage.WheelBrakes(texts) switch { 8 => PlacesOf(page), 12 => PlacesOf(Wheel1000), _ => WheelGauges.Concat(WheelGears).ToArray() };
    }

    /// <summary>The symbols <paramref name="places"/> name, read from <paramref name="own"/> (a page's table, or a test's).</summary>
    internal static IReadOnlyList<A350Symbol> Read(string page, IReadOnlyList<A350SymbolPlace> places, A350DrawCapture? own,
        IReadOnlyList<A350Symbol>? last = null)
    {
        var o = new List<A350Symbol>();
        if (own?.Shapes is not { } all) return o;
        var shapes = all.Where(Readable).ToList();
        var texts = own.Texts ?? Array.Empty<DrawnText>();
        foreach (var place in places)
        {
            if (Group(place, shapes, texts) is { } group)
            {
                // A group reads from its boxes' own places, not from shapes centred on one point: its one line, or nothing while the
                // page draws none of it; a box it cannot name leaves the whole group unread, its texts on the page as drawn.
                var (said, covers, unread) = group;
                if (unread != null) NotRead(page, place, unread);
                else if (said.Length > 0) o.Add(new A350Symbol(place.Kind, place.Name, said, place.X, place.Y) { Covers = covers });
                continue;
            }
            var near = shapes.Where(s => Near(s, place)).ToList();
            // A brake's place holds only its arc: no arc there, nothing to say (the wheel under it is drawn one way).
            if (place.Kind == A350SymbolKind.Brake) near = near.Where(IsHottestArc).ToList();
            if (near.Count == 0)
            {
                // Absent only with its box empty: a line drawn as one stroke moves its centre when a branch of it drops out (ELEC AC's
                // network line with the bus tie off), and is still drawn, flowing, in the place's box.
                if (place.WhenAbsent is not { } absent) continue;
                if (shapes.Any(s => s.Kind == "stroke" && InBox(s, place))) NotRead(page, place, "a stroke in its box, none at its place");
                else o.Add(new A350Symbol(place.Kind, place.Name, absent, place.X, place.Y));
                continue;
            }
            var (state, colour, why) = Rule(place, near, shapes, texts);
            if (why == null)
            {
                string key = state.Length > 0 ? state : colour;
                if (place.Words != null && place.Words.TryGetValue(key, out var word)) state = word;
                string name = place.NamedIn is { } other && other.Colour == colour ? other.Name : place.Name;
                o.Add(new A350Symbol(place.Kind, name, state, place.X, place.Y) { Colour = colour });
                continue;
            }
            NotRead(page, place, why);
            if (why == Turning && last?.FirstOrDefault(s => !s.Held && s.Kind == place.Kind && s.Name == place.Name) is { } before)
                o.Add(before with { Held = true });
        }
        return o;
    }

    /// <summary>A kind read into one line from more than one place or with texts of its own; null for a kind read by <see cref="Rule"/>.</summary>
    private static (string Said, IReadOnlyList<A350Rect> Covers, string? Unread)? Group(A350SymbolPlace place, IReadOnlyList<DrawnShape> shapes,
        IReadOnlyList<DrawnText> texts) =>
        place.Kind switch
        {
            A350SymbolKind.Supply => Supplies(place, shapes, texts),
            A350SymbolKind.Computers => ComputerBoxes(place, shapes, texts),
            A350SymbolKind.Gear => Gear(place, shapes),
            A350SymbolKind.Outflow => Outflow(place, shapes),
            A350SymbolKind.SpeedTarget => SpeedTarget(place, shapes),
            A350SymbolKind.Reservoir => Reservoir(place, shapes, texts),
            A350SymbolKind.Outlet when place.Labels != null => LabelledOutlet(place, shapes, texts),
            A350SymbolKind.Spoilers => Spoilers(place, shapes),
            A350SymbolKind.BrakePressure => BrakePressure(place, shapes, texts),
            A350SymbolKind.Accumulator => Accumulator(place, shapes, texts),
            _ => null,
        };

    /// <summary>Whether a shape's box overlaps the place's own box: its Width by Height about its anchor, at least its tolerance each way.</summary>
    private static bool InBox(DrawnShape s, A350SymbolPlace p)
    {
        float hw = Math.Max(p.Width / 2, p.Tolerance), hh = Math.Max(p.Height / 2, p.Tolerance);
        return s.X0 <= p.X + hw && s.X1 >= p.X - hw && s.Y0 <= p.Y + hh && s.Y1 >= p.Y - hh;
    }

    /// <summary>A symbol as said: "Crossfeed A valve: closed, green"; one read by its colour alone "AC 1A bus indicator: green"; one with no
    /// colour (a line not drawn) "Crossfeed line: no flow".</summary>
    public static string Speak(A350Symbol s) =>
        s.State.Length == 0 ? $"{s.Name}: {s.Colour}"
        : s.Colour.Length == 0 ? $"{s.Name}: {s.State}"
        : $"{s.Name}: {s.State}, {s.Colour}";

    /// <summary>A shape a rule may read: a plain stroke or fill (an image's are texts and pictures) with a box of numbers, not a shadow.</summary>
    private static bool Readable(DrawnShape s) =>
        s.Image == 0 && s.Kind is "stroke" or "fill" && A350ShapeReader.Lie(s) != null && A350Rgba.NameOf(s.Colour) != "black";

    private static bool Near(DrawnShape s, A350SymbolPlace p)
    {
        var (x, y) = A350ShapeReader.Centre(s);
        return Math.Abs(x - p.X) <= p.Tolerance && Math.Abs(y - p.Y) <= p.Tolerance;
    }

    private static string ColourOf(DrawnShape s) => A350Rgba.NameOf(s.Colour);

    private static float Long(DrawnShape s) => Math.Max(A350ShapeReader.Width(s), A350ShapeReader.Height(s));

    private static bool IsRing(DrawnShape s, float min, float max)
    {
        float w = A350ShapeReader.Width(s), h = A350ShapeReader.Height(s);
        return s.Kind == "stroke" && w >= min && w <= max && h >= min && h <= max && Math.Abs(w - h) <= 4;
    }

    /// <summary>A straight bar lying flat or upright, as long as a ring's side at most.</summary>
    private static bool IsBar(DrawnShape s) =>
        s.Kind == "stroke" && A350ShapeReader.Lie(s) is A350Lie.Horizontal or A350Lie.Vertical && Long(s) >= BarMin && Long(s) <= RingMax;

    /// <summary>A straight bar turned part way in a ring of <paramref name="side"/> px, its box a slanted stroke's, never a ring's.</summary>
    private static bool IsSlantedBar(DrawnShape s, float side)
    {
        float w = A350ShapeReader.Width(s), h = A350ShapeReader.Height(s);
        return s.Kind == "stroke" && A350ShapeReader.Lie(s) == A350Lie.Slanted
            && w + h >= side - SlantedSumBelowSide && w + h <= side * SlantedSumTimesSide
            && Math.Max(w, h) <= side + 2 && Math.Min(w, h) < side * SlantedShortTimesSide;
    }

    /// <summary>The kind's rule on the shapes at the place: its state and colour, or why it cannot say.</summary>
    private static (string State, string Colour, string? Why) Rule(A350SymbolPlace place, IReadOnlyList<DrawnShape> near,
        IReadOnlyList<DrawnShape> shapes, IReadOnlyList<DrawnText> texts) =>
        place.Kind switch
        {
            A350SymbolKind.Valve => Valve(place, near),
            A350SymbolKind.Pump => Pump(place, near, texts),
            A350SymbolKind.FlowLine => FlowLine(place, near, shapes),
            A350SymbolKind.Marker => ColourOnly(near.Where(s => s.Kind == "fill").Concat(near.Where(s => s.Kind == "stroke"))),
            A350SymbolKind.Contactor => ColourOnly(near.Where(s => IsRing(s, SmallRingMin, SmallRingMax))),
            A350SymbolKind.Door => Door(near),
            A350SymbolKind.Surface => Surface(place, near, shapes),
            A350SymbolKind.Brake => Hottest(near),
            A350SymbolKind.Outlet => Outlet(place, shapes),
            A350SymbolKind.Rudder => Rudder(place, shapes),
            _ => ("", "", "no 2.0.0 rule for this kind"),
        };

    /// <summary>The arc over the hottest brake: a stroke 39.9 by 9.0 px in every capture that draws one.</summary>
    private const float ArcWidth = 40, ArcHeight = 9, ArcSlack = 3;

    private static bool IsHottestArc(DrawnShape s) =>
        s.Kind == "stroke" && Math.Abs(A350ShapeReader.Width(s) - ArcWidth) <= ArcSlack && Math.Abs(A350ShapeReader.Height(s) - ArcHeight) <= ArcSlack;

    // Brake, proven on v2_sd_wheel_1000_hot / v2_sd_wheel_engines_more beside v2_sd_wheel_parked and _engines (2026-12-20). The WHEEL
    // page draws one arc, on the top of the outline of the wheel whose brake is the hottest: amber over the owner's A350-1000's brake
    // 12 (325 degrees, the others 310 to 320, and still over it with brakes 4 and 12 both at 320); green over brake 6 of the A350-900
    // after landing (185, brake 5 the same, the others 170 to 180); none with every brake at 135 or under. A wheel is drawn alike hot
    // or cold, so this is all a brake's symbol says; its temperature and that figure's colour are the page's text lines.
    private static (string, string, string?) Hottest(IReadOnlyList<DrawnShape> arcs)
    {
        if (arcs.Count != 1) return Unknown("two arcs at its place");
        string colour = ColourOf(arcs[0]);
        return Indicates(colour) ? ("hottest", colour, null) : Unknown($"its arc drawn {colour}");
    }

    /// <summary>"a green", "an amber": a colour's name with its article, for a reason in the debug log.</summary>
    private static string A(string colour) => (colour.Length > 0 && "aeiou".Contains(colour[0]) ? "an " : "a ") + colour;

    // Door, proven on v2_sd_door_apu / v2_sd_door_all_open (plan v2-05 Task 8; every door closed, then all eleven open) and again on
    // v2_sd_door_1l_open_armed and _1l_fwd_cargo_open (door 1L, then the forward cargo door, open beside closed ones): closed, a green
    // outline, a passenger door's one 22 by 31 px, a cargo door's two nested; open, an amber fill, a cargo door's inside its amber outline
    // (the door's number drawn black on the fill is a text, never read as a state). 1.2.8's words: "closed" and "open".
    private static (string, string, string?) Door(IReadOnlyList<DrawnShape> near)
    {
        var colours = near.Select(ColourOf).Distinct(StringComparer.Ordinal).ToList();
        if (colours.Count != 1) return Unknown($"drawn in {colours.Count} colours");
        bool filled = near.Any(s => s.Kind == "fill");
        return (filled, colours[0]) switch
        {
            (false, "green") => ("closed", "green", null),
            (true, "amber") => ("open", "amber", null),
            (true, var c) => Unknown($"{A(c)} fill"),
            (false, var c) => Unknown($"{A(c)} outline"),
        };
    }

    /// <summary>How tall a surface's bar is on its scale's middle mark (4 px measured, 4.2 at most); how far its ends may be from that mark.</summary>
    private const float NeutralBarMax = 6, MarkSlack = 3;

    // Surface (a flight control surface's pointer on its scale), proven on v2_sd_fctl_eng1_only / v2_sd_fctl_apu (plan v2-05 Task 8): the
    // scale an outline the place's size (16 by 123 px) about its middle mark; the pointer a bar filled across it in the outline's colour,
    // from the mark: 4 px tall on it with the surface neutral (_eng1_only, _eng2_only: every elevator and aileron, green), running from it
    // toward an end deflected (_apu: no hydraulic pressure, every surface hanging, amber; _engines: the ailerons drooped with the flaps,
    // green, the elevators neutral), said the way it runs and how far of the half scale; a bar off the mark reads nothing.
    // The outline is the scale's two end lines, which the page does not always draw: drawn in every ground capture, not drawn airborne
    // (v2_sd_fctl_airborne, about 9000 ft, 2026-12-19). Without them the scale is its grey bar alone, 15 by 120 px about the same
    // middle mark and drawn under the pointer in every capture, and the pointer's own colour is said.
    private static (string, string, string?) Surface(A350SymbolPlace place, IReadOnlyList<DrawnShape> near, IReadOnlyList<DrawnShape> shapes)
    {
        if (place.Width <= 0 || place.Height <= 0) return Unknown("no size in its table");
        bool OfItsSize(DrawnShape s) => Math.Abs(A350ShapeReader.Width(s) - place.Width) <= place.Tolerance
            && Math.Abs(A350ShapeReader.Height(s) - place.Height) <= place.Tolerance;
        var ends = near.FirstOrDefault(s => s.Kind == "stroke" && OfItsSize(s));
        var scale = ends ?? near.FirstOrDefault(s => s.Kind == "fill" && ColourOf(s) == "grey" && OfItsSize(s));
        if (scale == null) return Unknown("no scale of its size");
        if (ends != null && !StateColours.Contains(ColourOf(ends))) return Unknown($"its scale drawn {ColourOf(ends)}");
        var bars = shapes.Where(s => s.Kind == "fill" && (ends != null ? ColourOf(s) == ColourOf(ends) : StateColours.Contains(ColourOf(s)))
            && s.X0 >= scale.X0 - 1 && s.X1 <= scale.X1 + 1 && s.Y0 >= scale.Y0 - 1 && s.Y1 <= scale.Y1 + 1
            && A350ShapeReader.Width(s) >= place.Width - MarkSlack).ToList();
        if (bars.Count != 1) return Unknown(bars.Count == 0 ? "no bar" : "two bars");
        var bar = bars[0];
        string colour = ColourOf(bar);
        float mark = place.Y, height = A350ShapeReader.Height(bar);
        if (height <= NeutralBarMax)
            return Math.Abs((bar.Y0 + bar.Y1) / 2 - mark) <= MarkSlack ? ("neutral", colour, null) : Unknown("a short bar off the middle mark");
        return Off(mark - bar.Y0, bar.Y1 - mark, 60, 2, "up", "down") is { } said ? (said, colour, null) : Unknown("a bar not from the middle mark");
    }

    private static (string, string, string?) Unknown(string why) => ("", "", why);

    // ---- Groups of boxes (rule A350-38) ----

    /// <summary>A hydraulic indication's box: a grey square 23 px a side; its amber frame a stroke 25 px a side one px out; each matched
    /// within <see cref="BoxSlack"/> (measured alike on every capture that draws one, F/CTL and WHEEL).</summary>
    private const float BoxSide = 23, FrameSide = 25, BoxSlack = 2;

    /// <summary>A computer's box: an open outline 99 by 37 px half a px out of its corner, its number or X anchored 91 px right of the
    /// corner and 28 px under it (measured on v2_sd_fctl_more, all ten, and _switched's two).</summary>
    private const float ComputerWidth = 99, ComputerHeight = 37, ComputerTextDx = 91, ComputerTextDy = 28, TextSlack = 4;

    private static bool BoxAt(DrawnShape s, float x, float y, float width, float height) =>
        Math.Abs(s.X0 - x) <= BoxSlack && Math.Abs(s.Y0 - y) <= BoxSlack
        && Math.Abs(A350ShapeReader.Width(s) - width) <= BoxSlack && Math.Abs(A350ShapeReader.Height(s) - height) <= BoxSlack;

    private static bool Drawn(DrawnText t) => t.ColourName != "black" && !t.Clipped && A350SdText.Clean(t.Text).Length > 0;

    private static A350Rect Around(DrawnText t) => new(t.X - 2, t.Y - 2, t.X + 2, t.Y + 2);

    /// <summary>The colours an indication is drawn in: green, or amber for one lost or failed (there is no other).</summary>
    private static bool Indicates(string colour) => colour is "green" or "amber";

    /// <summary>A group's labels as covered by its line: each one drawn white, or drawn amber while <paramref name="amberSaid"/> (the
    /// line says what the amber stands for). A label in any other colour stays on the page as drawn.</summary>
    private static IEnumerable<A350Rect> LabelsSaid(A350SymbolPlace place, IReadOnlyList<DrawnText> texts, bool amberSaid) =>
        (place.Labels ?? Array.Empty<SdLabel>())
            .Select(l => texts.FirstOrDefault(t => Drawn(t) && A350SdText.Clean(t.Text) == l.Text && Math.Abs(t.X - l.X) <= 10 && Math.Abs(t.Y - l.Y) <= 8))
            .Where(t => t != null && (t.ColourName == "white" || (t.ColourName == "amber" && amberSaid)))
            .Select(t => Around(t!));

    // Supply, measured on
    // v2_sd_fctl_apu / _engines_more and v2_sd_wheel_apu / _engines_more: a grey square; in it the system's letter, amber while the
    // supply is lost (the system's pressure under 2900 PSI) or both FCDCs have failed, else green, or for an electric actuator a
    // lightning symbol (a small fill) amber while its bus is unpowered, else green; round it an amber frame while the aircraft's own
    // check calls the actuator failed. The boxes of a group are drawn together: all of them, each said in the table's order; none, and
    // the group says nothing (or, WHEEL's pairs of brakes, the accumulator's name drawn in the box's place). The one group whose boxes
    // are not drawn together is a bogie's brakes on the A350-1000 (A350SymbolPlace.TextsInstead): its yellow and its green supply
    // take each its own form (v2_sd_wheel_1000_green_only: the green box beside the yellow accumulator's name), so each is said on
    // its own, its box, else the accumulator's name in its place, else nothing.
    private static (string Said, IReadOnlyList<A350Rect> Covers, string? Unread) Supplies(A350SymbolPlace place, IReadOnlyList<DrawnShape> shapes,
        IReadOnlyList<DrawnText> texts)
    {
        var boxes = place.Boxes ?? Array.Empty<(float X, float Y)>();
        var said = new List<string>();
        var covers = new List<A350Rect>();
        int drawn = 0, failed = 0;
        for (int i = 0; i < boxes.Count; i++)
        {
            var (x, y) = boxes[i];
            if (!shapes.Any(s => s.Kind == "fill" && ColourOf(s) == "grey" && BoxAt(s, x, y, BoxSide, BoxSide)))
            {
                if (place.TextsInstead is not { } each || i >= each.Count) continue;
                var (name, at, why) = TextInPlace(each[i], texts);
                if (why != null) return ("", covers, why);
                if (name.Length == 0) continue;
                said.Add(name);
                covers.Add(at);
                continue;
            }
            drawn++;
            var inside = new A350Rect(x, y, x + BoxSide, y + BoxSide);
            var letters = texts.Where(t => Drawn(t) && inside.Contains(t.X, t.Y)).ToList();
            var symbols = shapes.Where(s => s.Kind == "fill" && ColourOf(s) != "grey" && s.X0 >= x && s.Y0 >= y && s.X1 <= x + BoxSide
                && s.Y1 <= y + BoxSide).ToList();
            if (letters.Count + symbols.Count == 0) return ("", covers, $"box {i + 1} is empty");
            if (letters.Count + symbols.Count > 1) return ("", covers, $"box {i + 1} holds more than one mark");
            string what = letters.Count == 1 ? A350SdText.Clean(letters[0].Text) : "electric";
            string colour = letters.Count == 1 ? letters[0].ColourName : ColourOf(symbols[0]);
            if (!Indicates(colour)) return ("", covers, $"box {i + 1} drawn {colour}");
            var frames = shapes.Where(s => s.Kind == "stroke" && BoxAt(s, x - 1, y - 1, FrameSide, FrameSide)).ToList();
            if (frames.Any(f => ColourOf(f) != "amber")) return ("", covers, $"box {i + 1} in {A(ColourOf(frames.First(f => ColourOf(f) != "amber")))} frame");
            if (frames.Count > 0) failed++;
            said.Add(frames.Count > 0 ? $"{what} {colour} failed" : $"{what} {colour}");
            covers.Add(inside);
        }
        // Each box on its own: what is drawn of the group, in the table's order; nothing drawn, nothing said.
        if (place.TextsInstead != null) return (string.Join(", ", said), covers, null);
        if (drawn == 0)
        {
            if (place.TextInstead is not { } at) return ("", covers, null);
            var (name, around, why) = TextInPlace(at, texts);
            return why != null || name.Length == 0 ? ("", covers, why) : (name, new[] { around }, null);
        }
        if (drawn < boxes.Count) return ("", Array.Empty<A350Rect>(), $"{drawn} of its {boxes.Count} boxes drawn");
        covers.AddRange(LabelsSaid(place, texts, amberSaid: failed == boxes.Count));
        return (string.Join(", ", said), covers, null);
    }

    /// <summary>The text the page draws in place of a supply's box (an accumulator's name), as said, "Y ACCU green", with its place;
    /// empty when none is drawn there; or why it cannot be said (two texts there, or one in a colour that indicates nothing).</summary>
    private static (string Said, A350Rect Around, string? Unread) TextInPlace((float X, float Y) at, IReadOnlyList<DrawnText> texts)
    {
        var instead = texts.Where(t => Drawn(t) && Math.Abs(t.X - at.X) <= TextSlack && Math.Abs(t.Y - at.Y) <= TextSlack).ToList();
        if (instead.Count == 0) return ("", default, null);
        if (instead.Count > 1) return ("", default, "two texts in its box's place");
        if (!Indicates(instead[0].ColourName)) return ("", default, $"its text drawn {instead[0].ColourName}");
        return ($"{A350SdText.Clean(instead[0].Text)} {instead[0].ColourName}", Around(instead[0]), null);
    }

    // Computers, measured on v2_sd_fctl_more (all ten healthy) and _switched (slat system 2 with its bus off): each computer an
    // open outline with its number in it, green in a grey outline while healthy, amber in an amber outline failed, or an amber X while
    // its bus is unpowered. A group's boxes are drawn together, under a white label the group's name says.
    private static (string Said, IReadOnlyList<A350Rect> Covers, string? Unread) ComputerBoxes(A350SymbolPlace place, IReadOnlyList<DrawnShape> shapes,
        IReadOnlyList<DrawnText> texts)
    {
        var boxes = place.Boxes ?? Array.Empty<(float X, float Y)>();
        var said = new List<string>();
        var covers = new List<A350Rect>();
        int drawn = 0;
        for (int i = 0; i < boxes.Count; i++)
        {
            var (x, y) = boxes[i];
            if (!shapes.Any(s => s.Kind == "stroke" && BoxAt(s, x - 0.5f, y - 0.5f, ComputerWidth, ComputerHeight))) continue;
            drawn++;
            var marks = texts.Where(t => Drawn(t) && Math.Abs(t.X - (x + ComputerTextDx)) <= TextSlack
                && Math.Abs(t.Y - (y + ComputerTextDy)) <= TextSlack).ToList();
            if (marks.Count != 1) return ("", covers, marks.Count == 0 ? $"box {i + 1} is empty" : $"box {i + 1} holds more than one mark");
            if (!Indicates(marks[0].ColourName)) return ("", covers, $"box {i + 1} drawn {marks[0].ColourName}");
            said.Add($"{A350SdText.Clean(marks[0].Text)} {marks[0].ColourName}");
            covers.Add(Around(marks[0]));
        }
        if (drawn == 0) return ("", covers, null);
        if (drawn < boxes.Count) return ("", Array.Empty<A350Rect>(), $"{drawn} of its {boxes.Count} boxes drawn");
        covers.AddRange(LabelsSaid(place, texts, amberSaid: false));
        return (string.Join(", ", said), covers, null);
    }

    /// <summary>More than one bar, straight or turning, at a valve or a pump: no pair shows such a draw, so which one says the state is not
    /// known, and the symbol reads nothing (never held: it is a draw, not a bar in transit).</summary>
    private static bool TwoBars(IReadOnlyList<DrawnShape> near, float side) => near.Count(s => IsBar(s) || IsSlantedBar(s, side)) > 1;

    // Valve, proven on v2_sd_fuel_apu / v2_sd_fuel_switched (crossfeed A opened: its bar at 377, 512 turned from upright, across the
    // horizontal crossfeed line, to flat, along it, and the green line through it drawn) and v2_sd_bleed_apu / v2_sd_bleed_switched
    // (APU bleed off: its bar at 410, 665 turned from upright, along the vertical duct, to flat; the duct's green lines gone), again on
    // v2_sd_apu_apu / v2_sd_apu_switched (the APU page's bleed valve at 643, 364).
    private static (string, string, string?) Valve(A350SymbolPlace place, IReadOnlyList<DrawnShape> near)
    {
        if (RingAt(near) is not { } ring) return Unknown("no valve ring");
        if (place.Line is not (A350Lie.Horizontal or A350Lie.Vertical)) return Unknown("its flow line is not flat or upright");
        float side = SideOf(ring);
        if (TwoBars(near, side)) return Unknown("two bars");
        if (near.FirstOrDefault(IsBar) is { } bar)
            return (A350ShapeReader.Lie(bar) == place.Line ? "open" : "closed", ColourOf(bar), null);
        // 1.2.8 drew a valve moving as its own sprite, "in transit"; 2.0.0 turns the bar. A valve 1.2.8 never said in transit is held.
        if (near.FirstOrDefault(s => IsSlantedBar(s, side)) is { } turning)
            return place.SaysInTransit ? ("in transit", ColourOf(turning), null) : Unknown(Turning);
        return Unknown("no valve bar");
    }

    // Pump, proven on v2_sd_fuel_apu / v2_sd_fuel_switched (the left main pump at 132, 609 switched off: green ring and a full upright
    // bar along the line became an amber ring and a short flat bar; the centre left pump's green ring and short flat bar, the bus tie
    // off, an amber one) and on HYD (engine 1 green pump at 105, 616: v2_sd_hyd_apu an amber ring with "LO" and no bar,
    // v2_sd_hyd_switched switched off an amber ring and a short flat bar, v2_sd_hyd_engines a green ring and a full upright bar).
    private static (string, string, string?) Pump(A350SymbolPlace place, IReadOnlyList<DrawnShape> near, IReadOnlyList<DrawnText> texts)
    {
        if (RingAt(near) is not { } ring) return Unknown("no pump ring");
        if (place.Line is not (A350Lie.Horizontal or A350Lie.Vertical)) return Unknown("its flow line is not flat or upright");
        float side = SideOf(ring);
        if (TwoBars(near, side)) return Unknown("two bars");
        if (near.FirstOrDefault(IsBar) is { } bar)
        {
            bool along = A350ShapeReader.Lie(bar) == place.Line, full = Long(bar) >= side - ShortOfFull;
            // Running is proven only green ring, green bar (v2_sd_fuel_apu's left main pump, v2_sd_hyd_engines' green pump).
            if (along && full)
                return ColourOf(ring) == "green" && ColourOf(bar) == "green" ? ("running", "green", null)
                    : Unknown($"a full bar along the line, a {ColourOf(ring)} ring, a {ColourOf(bar)} bar");
            if (!along && !full)
                return ColourOf(ring) switch
                {
                    "green" => ("standby", "green", null),
                    "amber" => ("off", "amber", null),
                    var c => Unknown($"a short bar in a {c} ring"),
                };
            return Unknown(along ? "a short bar along the line" : "a full bar across the line");
        }
        if (near.Any(s => IsSlantedBar(s, side))) return Unknown(Turning);
        var lo = texts.FirstOrDefault(t => A350SdText.Clean(t.Text) == "LO" && A350Rgba.NameOf(t.Colour) != "black"
            && t.X >= ring.X0 - 2 && t.X <= ring.X1 + 2 && t.Y >= ring.Y0 - 2 && t.Y <= ring.Y1 + 4);
        return lo != null ? ("LO", A350Rgba.NameOf(lo.Colour), null) : Unknown("a ring with no bar");
    }

    // Flow line, proven on v2_sd_hyd_apu / v2_sd_hyd_engines (the green system's line at 105, 464, 3 by 203 px: amber with the engines
    // off, green with them running) and v2_sd_fuel_apu / v2_sd_fuel_switched (the crossfeed line, 508 by 17 px about 410, 505: not drawn
    // with the crossfeed closed, green open). 1.2.8's words for its flow arrows: green "flow", else "no flow".
    private static (string, string, string?) FlowLine(A350SymbolPlace place, IReadOnlyList<DrawnShape> near, IReadOnlyList<DrawnShape> shapes)
    {
        // A line is named by its size: without one, a valve's ring or bar at the place would pass for it.
        if (place.Width <= 0 && place.Height <= 0) return Unknown("no size in its table");
        var line = near.Where(s => s.Kind == "stroke" && !IsRing(s, RingMin, RingMax) && !IsRing(s, SmallRingMin, SmallRingMax)
                && !(shapes.Any(r => (IsRing(r, RingMin, RingMax) || IsRing(r, SmallRingMin, SmallRingMax))
                    && (IsBar(s) || IsSlantedBar(s, SideOf(r)))
                    && Math.Abs(A350ShapeReader.Centre(r).X - A350ShapeReader.Centre(s).X) <= Tolerance
                    && Math.Abs(A350ShapeReader.Centre(r).Y - A350ShapeReader.Centre(s).Y) <= Tolerance))
                && (place.Width <= 0 || Math.Abs(A350ShapeReader.Width(s) - place.Width) <= place.Tolerance)
                && (place.Height <= 0 || Math.Abs(A350ShapeReader.Height(s) - place.Height) <= place.Tolerance))
            .OrderBy(s => Math.Abs(A350ShapeReader.Centre(s).X - place.X) + Math.Abs(A350ShapeReader.Centre(s).Y - place.Y))
            .FirstOrDefault();
        if (line == null) return Unknown("no line of its size");
        return ColourOf(line) switch
        {
            "green" => ("flow", "green", null),
            "amber" or "white" => ("no flow", ColourOf(line), null),
            var c => Unknown($"a {c} line"),
        };
    }

    // Marker, proven on v2_sd_elac_apu / v2_sd_elac_switched (AC 2A's bus indicator at 763, 605: a green fill, 16 by 32 px, with the bus
    // powered; a white outline with the bus tie off). Contactor, on v2_sd_elac_apu / v2_sd_elac_switched (TR 2's small ring at 749, 660,
    // white then amber) and v2_sd_eldc_apu / v2_sd_eldc_switched (battery 1's at 89, 472: green, then not drawn with the battery off).
    // 1.2.8 said such a symbol by its colour alone ("AC 1A bus indicator: green").
    private static (string, string, string?) ColourOnly(IEnumerable<DrawnShape> shapes)
    {
        if (shapes.FirstOrDefault() is not { } s) return Unknown("no shape of its kind");
        string c = ColourOf(s);
        return StateColours.Contains(c) ? ("", c, null) : Unknown($"drawn {c}");
    }

    /// <summary>The page and symbol of each symbol not read so far, with why (one debug line each: the SD window reads every second).</summary>
    private static readonly ConcurrentDictionary<(string Page, string Name, string Why), byte> Unread = new();

    private static readonly AsyncLocal<A350NotReadWatch?> Watching = new();

    /// <summary>Starts counting the symbols not read by the reads of this flow only, each once by page, name and reason, as "PAGE Name:
    /// reason" (tests: the debug log's set is the process's, shared by every test running at once).</summary>
    internal static A350NotReadWatch WatchUnread() => new(Watching);

    private static void NotRead(string page, A350SymbolPlace place, string why)
    {
        Watching.Value?.Note($"{page} {place.Name}: {why}");
        if (Unread.TryAdd((page, place.Name, why), 0))
            MSFSBlindAssist.Utils.Logging.Log.Debug("A350Display", $"SD {page}: {place.Name} ({place.Kind}) not read: {why} ({Unread.Count} so far)");
    }
}

/// <summary>What the reads of one flow (a test's) left unread, each noted once: the readers' own debug-log sets are the process's, so a
/// test running beside another would see that one's reads in them. Opened by <see cref="A350SdSymbols.WatchUnread"/> or
/// <see cref="A350SdPage.WatchUnnamed"/>; closed by Dispose, which gives the flow back the watch open before it.</summary>
internal sealed class A350NotReadWatch : IDisposable
{
    private readonly AsyncLocal<A350NotReadWatch?> _slot;
    private readonly A350NotReadWatch? _outer;
    private readonly List<string> _seen = new();

    internal A350NotReadWatch(AsyncLocal<A350NotReadWatch?> slot)
    {
        _slot = slot;
        _outer = slot.Value;
        slot.Value = this;
    }

    /// <summary>What was noted, in the order first noted.</summary>
    public IReadOnlyList<string> Seen
    {
        get { lock (_seen) return _seen.ToList(); }
    }

    public int Count => Seen.Count;

    internal void Note(string what)
    {
        lock (_seen)
            if (!_seen.Contains(what)) _seen.Add(what);
        _outer?.Note(what);
    }

    public void Dispose() => _slot.Value = _outer;
}

/// <summary>One reader's memory of its own read just before (the SD window and the status display each keep one, so neither says what
/// the other read): a symbol whose bar is caught turning is said as that read said it, once, only when that read was of the same page
/// and at most <see cref="MaxAgeMs"/> before. Safe for the monitor's thread and the UI's: each read takes the instance's lock.</summary>
public sealed class A350SymbolHold
{
    /// <summary>The longest gap a read is held across: the SD window reads every second, a bar turns in about one.</summary>
    public const long MaxAgeMs = 3000;

    private readonly Func<long> _clock;
    private readonly object _gate = new();
    private string? _page;
    private long _at;
    private IReadOnlyList<A350Symbol> _last = Array.Empty<A350Symbol>();

    /// <param name="clock">Milliseconds, rising (a test's own); <see cref="Environment.TickCount64"/> when none.</param>
    public A350SymbolHold(Func<long>? clock = null) => _clock = clock ?? (() => Environment.TickCount64);

    /// <summary>The page this reader's last read was of, null after a read of no page (tests).</summary>
    internal string? Page
    {
        get { lock (_gate) return _page; }
    }

    /// <summary>Ends what was remembered, as a read of no page does: the reader read nothing this time (its display off, no page named).</summary>
    public void Forget() => Read(null, null);

    /// <summary>The page's symbols (<see cref="A350SdSymbols.Read(string, A350DrawCapture?, IReadOnlyList{A350Symbol}?)"/>), remembered for
    /// this reader's next read. A page with no title (<paramref name="page"/> null) reads none and ends what was remembered.</summary>
    public IReadOnlyList<A350Symbol> Read(string? page, A350DrawCapture? own) => Read(page, A350SdSymbols.PlacesOf(page, own), own);

    /// <summary><see cref="Read(string?, A350DrawCapture?)"/> on a given table (tests).</summary>
    internal IReadOnlyList<A350Symbol> Read(string? page, IReadOnlyList<A350SymbolPlace> places, A350DrawCapture? own)
    {
        lock (_gate)
        {
            long now = _clock();
            var last = page != null && page == _page && now - _at <= MaxAgeMs ? _last : null;
            var symbols = page == null ? Array.Empty<A350Symbol>() : A350SdSymbols.Read(page, places, own, last);
            _page = page;
            _at = now;
            _last = symbols;
            return symbols;
        }
    }
}
