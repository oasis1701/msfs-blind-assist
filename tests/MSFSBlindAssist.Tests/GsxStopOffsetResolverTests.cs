using MSFSBlindAssist.Services.Gsx;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// [DCK-47] and [DCK-48] at the files: a profile's own Python is read as written, its handler script's offset
/// replaces the stop function's, and an offset that exists but cannot be read is null, never zero.
/// </summary>
public sealed class GsxStopOffsetResolverTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("gsx-offset-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private static GsxAircraftId Ac(string icao, double wingspan)
    {
        GsxAircraftIdMap.TryResolve(icao, wingspan, out var ac);
        return ac;
    }

    private static readonly GsxAircraftId B77W = Ac("B77W", 64.8), A320 = Ac("A320", 34.1);

    private double? Along(string icao, string? group, string letter, int number, string suffix, GsxAircraftId? ac)
    {
        GsxOffset? offset = new GsxStopOffsetResolver(new GsxProfileLocator(_dir)).Resolve(icao, group, letter, number, suffix, ac);
        return offset?.LongitudinalMetres;
    }

    private void Write(string name, string text) => File.WriteAllText(Path.Combine(_dir, name), text);

    private static string Stands(params string[] entries)
        => "parkings = {\n" + string.Join("", entries.Select(e => "\t" + e + ",\n")) + "}\n";

    // ---- the handler script -------------------------------------------------

    // eddm-Sw2026: the .py functions all return nothing, the tables are in the handler.
    private const string MunichHandler =
        "AIRLINES = {\"DLH\", \"UAL\"}\n" +
        "def _texture():\n    a = (getattr(aircraft, \"icaoAirline\", \"\") or \"\").strip().upper()\n" +
        "    if a in AIRLINES:\n        return \"ONE\"\n    return \"TWO\"\n\n" +
        "def _calc(major, minor, specific, general):\n" +
        "    if major in specific:\n        table, fallback = specific[major]\n        result = table.get(minor)\n" +
        "        if result is None:\n            result = table.get(fallback)\n" +
        "    else:\n        result = general.get(major, 0)\n    return result or 0\n\n" +
        "def offset_for(number, suffix, major, minor):\n" +
        "    raw = str(number or \"\").strip().upper()\n" +
        "    digits = \"\".join(ch for ch in raw if ch.isdigit())\n" +
        "    g = int(digits) if digits else 0\n    sfx = str(suffix or \"\").strip().upper()\n" +
        "    t777 = {200: 12, 300: 14}\n" +
        "    def main():\n        return _calc(major, minor, {777: (t777, 200)}, {0: 0, 321: 2})\n" +
        "    def heavy(extra=6):\n        return _calc(major, minor, {777: ({200: 16, 300: 18}, 200)}, {0: 0, 330: extra})\n" +
        "    if sfx == \"A\":\n        if g in (202, 204):\n            return heavy()\n        return 0\n" +
        "    if g in (110, 155):\n        return main()\n    return 0\n\n" +
        "def _apply():\n    gate = getGate()\n    if gate:\n        gate.handlingTexture = _texture()\n" +
        "        gate.setStopPositionOffset(offset_for(getattr(gate, \"number\", 0), getattr(gate, \"suffix\", \"\"),\n" +
        "            getattr(aircraft, \"idMajor\", 0), getattr(aircraft, \"idMinor\", 0)))\n\n" +
        "def onEnterAirport(self):\n    setVdgsUnits('metric')\n    _apply()\n\n" +
        "def onAirportBeforeVehicleSelect(self):\n    _apply()\n\n" +
        "def onAircraftEngaged(self):\n    runAsync(somethingElse)\n";

    [Fact]
    public void An_offset_set_by_the_handler_script_replaces_the_profiles_own()
    {
        Write("eddm-Sw2026.py", Stands("GATE : {\n\t\t155 : (Names, neutral, ),\n\t\t110 : (Names, neutral, ),\n\t}",
            "GATE_A : {\n\t\t202 : (Names, neutral, ),\n\t\t110 : (Names, neutral, ),\n\t}") + "def neutral(aircraftData):\n    return Distance.fromMeters(3)\n");
        Write("eddm-Sw2026_handler.py", MunichHandler);

        Assert.Equal(14.0, Along("EDDM", "GATE", "", 155, "", B77W));
        Assert.Equal(0.0, Along("EDDM", "GATE", "", 155, "", A320));      // a zero it sets counts too
        // GSX gives a script no suffix for a stand of a lettered group, whatever the script expects, and calls the stand
        // "Gate 202 A": A 202, A 301, A 317 and B 301 stop an aircraft where the number without a letter says (2026-12-28).
        Assert.Equal(0.0, Along("EDDM", "GATE_A", "A", 202, "", B77W));
        Assert.Equal(0.0, Along("EDDM", "GATE_A", "", 202, "A", B77W));
        Assert.Equal(14.0, Along("EDDM", "GATE_A", "", 110, "a", B77W));
        Assert.Equal(18.0, Along("EDDM", "GATE", "", 202, "A", B77W));    // a suffix of its own stays one
    }

    // ltfm: the handler speaks up only for a sub-position GSX itself chooses, which nobody publishes.
    private const string IstanbulHandler =
        "RULES = [\n    (\"a3\", \"a3l\", {777: 9}),\n    (\"a3\", \"a3r\", {777: 9}),\n]\n" +
        "def _name(value):\n    try:\n        return \"\".join(c for c in str(value or \"\").lower() if c.isalnum())\n" +
        "    except Exception as error:\n        print(\"failed: %s\" % str(error))\n        return \"\"\n" +
        "def _rule(gate_key, mars_key):\n    for parent, mars, table in RULES:\n" +
        "        if (gate_key == parent or gate_key == \"gate\" + parent) and mars_key == mars:\n            return parent, mars, table\n    return None\n" +
        "def _run(hook, self_obj, args, kwargs):\n    if getattr(getAirport(), \"icao\", None) != \"LTFM\":\n        return\n" +
        "    gate = getGate()\n    rule = _rule(_name(getattr(gate, \"uiGateName\", \"\")), _name(getattr(gate, \"activeMarsId\", None)))\n" +
        "    if rule is None:\n        return\n    parent, mars, table = rule\n" +
        "    gate.setStopPositionOffset(table.get(getattr(aircraft, \"idMajor\", None), 0))\n" +
        "def onEnterAirport(self, *args, **kwargs):\n    _run(\"onEnterAirport\", self, args, kwargs)\n";

    [Fact]
    public void A_handler_script_that_sets_nothing_at_a_stand_leaves_the_profiles_own()
    {
        Write("ltfm-x.py", Stands("GATE_A : {\n\t\t3 : (Names, five, ),\n\t\t5 : (Names, five, ),\n\t}")
            + "def five(aircraftData):\n    return Distance.fromMeters(5)\n");
        Write("ltfm-x_handler.py", IstanbulHandler);

        Assert.Equal(5.0, Along("LTFM", "GATE_A", "A", 5, "L", B77W));
        Assert.Null(Along("LTFM", "GATE_A", "A", 3, "", B77W));   // nine, or the profile's five
    }

    // Everyone else's handler: textures and display boards.
    [Fact]
    public void A_handler_script_without_an_offset_changes_nothing()
    {
        Write("othh-x.py", Stands("GATE_A : {\n\t\t7 : (Names, own, ),\n\t}") + "def own(aircraftData):\n    return Distance.fromMeters(9.62)\n");
        Write("othh-x_handler.py", "# gate.setStopPositionOffset(3) is not used here\ndef onEnterAirport(self):\n    gate.handlingTexture = 'QR'\n");
        Assert.Equal(9.62, Along("OTHH", "GATE_A", "A", 7, "", B77W));
    }

    [Theory]
    [InlineData("gate.setStopPositionOffset(measuredOffset(gate))")]
    [InlineData("gate.setStopPositionOffset(4 if aircraft.isCargo else 6)")]
    [InlineData("with something() as x:\n        gate.setStopPositionOffset(4)")]
    [InlineData("while True:\n        x = 1\n    gate.setStopPositionOffset(4)")]
    [InlineData("runAsync(_later)\ndef _later():\n    getGate().setStopPositionOffset(4)")]
    public void A_handler_offset_that_cannot_be_read_is_not_a_zero(string body)
    {
        Write("eddm-x.py", Stands("GATE : {\n\t\t1 : (Names, own, ),\n\t}") + "def own(aircraftData):\n    return Distance.fromMeters(1)\n");
        Write("eddm-x_handler.py", "def onEnterAirport(self):\n    gate = getGate()\n    " + body + "\n");
        Assert.Null(Along("EDDM", "GATE", "", 1, "", B77W));
    }

    [Theory]
    [InlineData("def onGateSelected(self, gate):\n    gate.setStopPositionOffset(4)\n")]
    [InlineData("def onGateSelected(self):\n    self.getGate().setStopPositionOffset(4)\n")]
    [InlineData("def onGateSelected(self):\n    gsx.getGate().setStopPositionOffset(4)\n")]
    [InlineData("def onGateSelected(self):\n    getattr(gsx.gate, 'setStopPositionOffset')(4)\n")]
    [InlineData("def onGateSelected(self, *, gate):\n    getGate().setStopPositionOffset(4)\n")]
    [InlineData("def onGateSelected(self):\n    [getGate().setStopPositionOffset(4) for x in gsx.things]\n")]
    [InlineData("def onGateSelected(self):\n    log(f'{getGate().setStopPositionOffset(4)}')\n")]
    [InlineData("def onGateSelected(self):\n    gsx.later(getGate())\n    note = 'setStopPositionOffset'\n")]
    [InlineData("class Handler:\n    def onGateSelected(self):\n        getGate().setStopPositionOffset(4)\n")]
    public void A_handler_offset_on_a_gate_that_is_not_known_is_unknown(string handler)
    {
        Write("eddm-x.py", Stands("GATE : {\n\t\t1 : (Names, own, ),\n\t}") + "def own(aircraftData):\n    return Distance.fromMeters(1)\n");
        Write("eddm-x_handler.py", handler);
        Assert.Null(Along("EDDM", "GATE", "", 1, "", B77W));
    }

    [Fact]
    public void A_hook_with_more_than_one_argument_is_run()
    {
        Write("eddm-x.py", Stands("GATE : {\n\t\t1 : (Names, ),\n\t}"));
        Write("eddm-x_handler.py", "def onGateSelected(self, gate, quiet=False):\n    getGate().setStopPositionOffset(4)\n");
        Assert.Equal(4.0, Along("EDDM", "GATE", "", 1, "", B77W));
    }

    // Both ways of a condition nobody can answer give the same offset: it is known all the same.
    [Fact]
    public void An_unknown_that_does_not_change_the_offset_does_not_matter()
    {
        Write("eddm-x.py", Stands("GATE : {\n\t\t1 : (Names, own, ),\n\t}")
            + "def own(aircraftData):\n    if weather.isWet and aircraftData.idMajor > 700:\n        note = 1\n    return Distance.fromMeters(1.5)\n");
        Assert.Equal(1.5, Along("EDDM", "GATE", "", 1, "", B77W));
    }

    // ---- two functions at one stand -----------------------------------------

    // EDDL C2: "(name, gatecGeneral, terminal_heavyc02)"; the first lists the narrowbodies, the second the heavies.
    [Fact]
    public void A_stand_with_two_stop_functions_takes_the_one_that_lists_the_aircraft()
    {
        Write("eddl-x.py", Stands("GATE_C : {\n\t\t2 : (Names, general, heavy, ),\n\t\t3 : (Names, general, unreadable, ),\n\t}") +
            "def general(aircraftData):\n    myTable = {0: 0, 320: 0.5}\n    if aircraftData.idMajor == 737:\n" +
            "        return Distance.fromMeters( {800: 0.03}.get(aircraftData.idMinor,0) )\n    else:\n" +
            "        return Distance.fromMeters( myTable.get(aircraftData.idMajor,0))\n" +
            "def heavy(aircraftData):\n    myTable777 = {200: 11.2, 300: 15.63}\n" +
            "    if aircraftData.idMajor == 777:\n        return Distance.fromMeters( myTable777.get(aircraftData.idMinor,0) )\n" +
            "    return Distance.fromMeters( {747: 9}.get(aircraftData.idMajor,0) )\n" +
            "def unreadable(aircraftData):\n    return somewhere.lookup(aircraftData)\n");

        Assert.Equal(15.63, Along("EDDL", "GATE_C", "C", 2, "", B77W));
        Assert.Equal(0.5, Along("EDDL", "GATE_C", "C", 2, "", A320));
        Assert.Equal(0.03, Along("EDDL", "GATE_C", "C", 2, "", Ac("B738", 35.8)));
        Assert.Null(Along("EDDL", "GATE_C", "C", 3, "", B77W));
    }

    // ---- what the shape matching misread --------------------------------------

    [Theory]
    [InlineData("    table = {320: 3.5}\n    try:\n        return Distance.fromMeters(table[aircraftData.idMajor])\n    except KeyError:\n        return Distance.fromMeters(7)\n", 7.0, 3.5)]
    [InlineData("    a, b = (2, 4.5)\n    if aircraftData.icaoTypeDesignator in ['B77W', \"B772\"] or aircraftData.idMajor in (787, 350):\n        return Distance.fromMeters(b)\n    elif aircraftData.idMajor == 320:\n        return Distance.fromMeters(a)\n    return Distance()\n", 4.5, 2.0)]
    [InlineData("\ttable = {\n\t\t777: BASE + 1,\t# the long one\n\t\t0: -2.5,\n\t}\n\treturn Distance.fromMeters(table.get(aircraftData.idMajor, table[0]))\n", 11.0, -2.5)]
    [InlineData("    return Distance.fromMeters(6.1 if aircraftData.aircraftGroup == \"ARC-E\" else 0 if aircraftData.aircraftGroup != 'ARC-C' else 1)\n", 6.1, 1.0)]
    [InlineData("    def both(r):\n        if isinstance(r, tuple):\n            return (Distance.fromMeters(r[0]), Distance.fromMeters(r[1]))\n        return Distance.fromMeters(r)\n    return both({777: (13.6, -3.5)}.get(aircraftData.idMajor, 2))\n", 13.6, 2.0)]   // SKBO 34
    [InlineData("    return helper(aircraftData, {777: 8}, other={320: 9})\n", 8.0, 9.0)]
    [InlineData("    try:\n        return Distance.fromMeters({777: 4}.get(aircraftData.idMajor) - 0.25)\n    except:\n        return Distance()\n", 3.75, 0.0)]   // EGPH: None - 0.25
    [InlineData("    return Distance.fromMeters({777: 4}[aircraftData.idMajor])\n", 4.0, 0.0)]   // it fails in GSX too, and moves nothing
    public void The_function_is_worked_out_as_written(string body, double b77w, double a320)
    {
        Write("eddm-x.py", Stands("GATE : {\n\t\t1 : (Names, own, ),\n\t}")
            + "BASE = 10\ndef helper(ad, table, other=None):\n    return Distance.fromMeters(table.get(ad.idMajor, (other or {}).get(ad.idMajor, 0)))\n"
            + "@AlternativeStopPositions\ndef own(aircraftData):\n" + body);
        Assert.Equal(b77w, Along("EDDM", "GATE", "", 1, "", B77W)!.Value, 6);
        Assert.Equal(a320, Along("EDDM", "GATE", "", 1, "", A320)!.Value, 6);
    }

    // A profile is a downloaded file: whatever is in it, the answer comes, and quickly.
    [Theory]
    [InlineData("    while True:\n        pass\n")]
    [InlineData("    return own(aircraftData)\n")]
    [InlineData("    return [[x for x in range(9999)] for y in range(9999)]\n")]
    [InlineData("    return (((((((((((((((((\n")]
    [InlineData("    return 'not closed\n")]
    [InlineData("    return lambda x: x\n")]
    [InlineData("    return Distance.fromMeters(1e999)\n")]
    [InlineData("\n")]
    public void A_function_that_cannot_be_worked_out_is_not_a_zero(string body)
    {
        Write("eddm-x.py", Stands("GATE : {\n\t\t1 : (Names, own, ),\n\t}") + "def own(aircraftData):\n" + body);
        Assert.Null(Along("EDDM", "GATE", "", 1, "", B77W));
    }

    private double? Own(string body, string before = "")
    {
        Write("eddm-x.py", Stands("GATE : {\n\t\t1 : (Names, own, ),\n\t}") + before + "def own(aircraftData):\n" + body);
        return Along("EDDM", "GATE", "", 1, "", B77W);
    }

    // Each of these once ended the app, or took seconds and gigabytes: a stack overflow cannot be caught.
    [Fact]
    public void A_hostile_file_neither_ends_the_app_nor_holds_it_up()
    {
        static string Times(string s, int n) => string.Concat(Enumerable.Repeat(s, n));
        string give = "    return Distance.fromMeters({0})\n";
        long before = GC.GetAllocatedBytesForCurrentThread(), start = Environment.TickCount64;

        foreach (string value in new[]
        {
            Times("(", 200_000) + "1" + Times(")", 200_000),
            Times("[", 100_000), Times("-", 300_000) + "1", Times("not ", 100_000) + "1",
            "x" + Times("[x", 100_000), Times("1 if 1 else ", 50_000) + "1", "{1: 2}.get(" + Times("(", 30_000) + "1," + Times(")", 30_000) + ")",
        })
            Assert.Null(Own(give.Replace("{0}", value)));
        Assert.Null(Own("    " + Times("x = ", 100_000) + "1\n    return y.z.w()\n    return x[0][1]\n" + Times(" ", 60) + "\n    x = '\n" + give.Replace("{0}", "nothing.at.all")));
        Assert.Null(Own("    a = 'xxxxxxxxxxxxxxxx'\n" + Times("    a = a + a\n", 40) + give.Replace("{0}", "len(a)")));
        Assert.Null(Own("    for a in many:\n        for b in many:\n            for c in many:\n                if -1 in many:\n                    pass\n" + give.Replace("{0}", "1"),
            "many = [" + Times("7,", 2_000) + "]\n"));
        Assert.Null(Own("    return own2(aircraftData)\n", "def own2(a):\n    return own(a)\n"));
        // A value as deep as the file is long, in a table that a later line changes.
        Assert.Null(Own(give.Replace("{0}", "{x: 1}.get(x, 0)"), "x = 1\n" + Times("x = (x,)\n", 30_000) + "x.append(1)\n"));
        Assert.Null(Own(give.Replace("{0}", "{x: 1}.get(x, 0)"), "x = 1\n" + Times("x = (x,)\n", 30_000)));

        // 6 s on a quiet PC, 20 s beside other builds: the limit only tells an end from none.
        Assert.True(Environment.TickCount64 - start < 180_000);
        Assert.True(GC.GetAllocatedBytesForCurrentThread() - before < 2_000_000_000);
    }

    // One after another, not inside one another: no depth, so they are simply counted.
    [Fact]
    public void A_long_sum_is_a_sum()
        => Assert.Equal(20_000.0, Own("    return Distance.fromMeters(1" + string.Concat(Enumerable.Repeat("+1", 19_999)) + ")\n"));

    [Fact]
    public void A_file_too_large_is_not_read()
        => Assert.Null(Own("    return Distance.fromMeters(1)\n", "#" + new string('x', GsxPython.MaxFile) + "\n"));

    // Python that is right, and that is not read here: unknown, never an error taken for a zero, and never a wrong number.
    [Theory]
    [InlineData("([7]*3)[0]")]
    [InlineData("len({1, 2} - {2})")]
    [InlineData("(4, 5).index(5)")]
    [InlineData("meters=6")]
    [InlineData("10 / 4")]
    [InlineData("2 ** 3")]
    [InlineData("max([1, 5], key=lambda x: -x)")]
    [InlineData("round(1234.5, -1)")]
    [InlineData("3 if [1] == [1] else 4")]
    [InlineData("3 if (1, 2) == (1, 2) else 4")]
    [InlineData("3 if 1 is 1.0 else 4")]
    [InlineData("[1, 2, 3][1:][0]")]
    [InlineData("[1, 2][-1]")]
    [InlineData("aircraftData.idMajor.nothing.at.all")]
    [InlineData("0x10")]
    [InlineData("3 if {[1], 2} else 4")]
    [InlineData("3 if '%s' % (1, 2) else 3")]
    [InlineData("three(1, a=2)")]
    [InlineData("three(1, 2, 3, 4)")]
    [InlineData("three()")]
    public void Python_that_is_not_read_here_is_unknown(string value)
        => Assert.Null(Own("    return Distance.fromMeters(" + value + ")\n", "def three(a, b=1, c=2):\n    return a\n"));

    [Theory]
    [InlineData("    return Distance(meters=6)\n")]
    [InlineData("    return Distance.fromMeters((1, 2)) + Distance.fromMeters((3, 4))\n")]
    [InlineData("    try:\n        x = {}[1]\n    except ArithmeticError:\n        return Distance()\n    except:\n        return Distance.fromMeters(3)\n")]
    [InlineData("    try:\n        x = {}[1]\n    except KeyError:\n        x = 1\n    finally:\n        return Distance.fromMeters(3)\n")]
    [InlineData("    try:\n        x = None + 1\n    except KeyError:\n        return Distance()\n    except:\n        return Distance.fromMeters(3)\n")]
    [InlineData("    try:\n        return Distance.fromMeters(3)\n    except:\n        return Distance()\n    finally:\n        return Distance.fromMeters(4)\n")]
    [InlineData("    try:\n        x = 1\n    except:\n        return Distance()\n    else:\n        return Distance.fromMeters(3)\n    return Distance()\n")]
    [InlineData("    x = 1\n    def inner():\n        nonlocal x\n        x = 2\n    inner()\n    return Distance.fromMeters(x)\n")]
    [InlineData("    x = 1\n    with open(aircraftData) as x:\n        x = 2\n    return Distance.fromMeters(x)\n")]
    [InlineData("    x = 1\n    x += 1\n    return Distance.fromMeters(x)\n")]
    [InlineData("    return Distance.fromMeters(three(1))\n    three += 1\n")]
    public void A_statement_that_is_not_read_here_is_unknown(string body) => Assert.Null(Own(body, "def three(a):\n    return a\n"));

    // What something not read here may have changed is not trusted any more.
    [Theory]
    [InlineData("T.update(more)\n")]
    [InlineData("T.setdefault(777, 2)\n")]
    [InlineData("T.pop(777)\n")]
    [InlineData("T[777] = 2\n")]
    [InlineData("T[777] += 2\n")]
    [InlineData("del T[777]\n")]
    [InlineData("U = T\nU.update({777: 2})\n")]
    [InlineData("U = (1, T)\nU[1].clear()\nU.clear()\n")]
    [InlineData("for x in y:\n    T = {}\n")]
    [InlineData("change(T)\n")]
    [InlineData("with open('x') as f:\n    T = f\n")]
    [InlineData("def onLoad(self):\n    T.clear()\n")]
    [InlineData("def onLoad(self):\n    global T\n    T = {}\n")]
    [InlineData("def onLoad(self):\n    global T; T = {}\n")]
    [InlineData("from other import T\n")]
    [InlineData("class T:\n    pass\n")]
    public void A_table_that_may_have_changed_is_unknown(string change)
    {
        Assert.Null(Own("    return Distance.fromMeters(T.get(aircraftData.idMajor, 0))\n", "T = {777: 1}\n" + change));
        Assert.Equal(1.0, Own("    global T\n    return Distance.fromMeters(T.get(aircraftData.idMajor, 0))\n", "T = {777: 1}\n"));
    }

    // KMIA writes a whole pier on one line.
    [Fact]
    public void Several_stands_on_one_line_are_all_read()
    {
        Write("kmia-x.py", "parkings = { GATE_D: { None: (Names,), \"60B\": (Names(1, 'a:(b'), own), \"60C\": (Names, other), 61: (Names, ), # 62: (Names, own)\n } }\n"
            + "def own(a):\n    return Distance.fromMeters(2)\ndef other(a):\n    return Distance.fromMeters(3)\n");
        Assert.Equal(2.0, Along("KMIA", "GATE_D", "D", 60, "B", B77W));
        Assert.Equal(3.0, Along("KMIA", "GATE_D", "D", 60, "C", B77W));
        Assert.Equal(0.0, Along("KMIA", "GATE_D", "D", 61, "", B77W));
        Assert.Equal(0.0, Along("KMIA", "GATE_D", "D", 62, "", B77W));
    }

    [Fact]
    public void A_stop_function_that_is_not_a_plain_name_is_unknown()
    {
        Write("kmia-x.py", Stands("GATE_D : {\n\t\t1 : (Names, make(3)),\n\t\t2 : (Names, missing),\n\t}"));
        Assert.Null(Along("KMIA", "GATE_D", "D", 1, "", B77W));
        Assert.Null(Along("KMIA", "GATE_D", "D", 2, "", B77W));
    }

    // [DCK-50]: without a stop function GSX puts the door on the stop; one that answers zero leaves the nosewheel there.
    [Fact]
    public void A_stand_without_a_function_goes_by_the_door_and_a_function_s_zero_does_not()
    {
        GsxOffset? Offset(string? icao, int number, GsxAircraftId? ac)
            => new GsxStopOffsetResolver(new GsxProfileLocator(_dir)).Resolve(icao, "GATE", "", number, "", ac);

        Assert.Equal(GsxOffset.ByDoor, Offset("EDDM", 1, B77W));   // no profile
        Assert.Equal(GsxOffset.ByDoor, Offset(null, 1, B77W));
        Write("eddm-x.py", Stands("GATE : {\n\t\t1 : (Names, ),\n\t\t2 : (Names, own, ),\n\t}") + "def own(aircraftData):\n    return Distance()\n");
        Assert.Equal(GsxOffset.ByDoor, Offset("EDDM", 1, B77W));
        Assert.Equal(GsxOffset.ByDoor, Offset("EDDM", 1, null));
        Assert.Equal(GsxOffset.Zero, Offset("EDDM", 2, B77W));
        Write("eddm-x_handler.py", "def onEnterAirport(self):\n    getGate().setStopPositionOffset(0)\n");
        Assert.Equal(GsxOffset.Zero, Offset("EDDM", 1, B77W));     // nor does one the handler sets
    }

    // The simulator names no type for the aircraft, and the stand has an offset for some types.
    [Fact]
    public void An_offset_for_an_aircraft_of_unknown_type_is_not_a_zero()
    {
        Write("eddm-x.py", Stands("GATE : {\n\t\t1 : (Names, own, ),\n\t\t2 : (Names, ),\n\t}") + "def own(aircraftData):\n    return Distance.fromMeters({777: 4}.get(aircraftData.idMajor, 0))\n");
        Assert.Null(Along("EDDM", "GATE", "", 1, "", null));
        Assert.Equal(0.0, Along("EDDM", "GATE", "", 2, "", null));
        Write("eddm-x_handler.py", MunichHandler);
        Assert.Null(Along("EDDM", "GATE", "", 2, "", null));
    }
}
