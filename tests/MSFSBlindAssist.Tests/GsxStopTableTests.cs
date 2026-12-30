using System.Globalization;
using MSFSBlindAssist.Database.Models;
using MSFSBlindAssist.Services.Gsx;
using MSFSBlindAssist.Services.Gsx.Remote;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// [DCK-49] GSX 4.1.3 keeps a stand's stop marks in the .ini itself: <c>stoptable = 2</c> in the stand's section and one
/// <c>[stop_table_2]</c> for all the stands that share it. The texts below have the shape Vienna's profile writes.
/// </summary>
public sealed class GsxStopTableTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("gsx-table-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private const string Stand =
        "[gate f 33]\nthis_parking_pos = 48.0 16.0 26.0\nstoptable = 2\nparkingsystem_stopposition = 48.0001 16.0 26.0\n";

    private const string Table =
        "[stop_table_2]\nname = shared (f33)\n" +
        "marks = [(-6.5, 0.0, 'A318_20', ('318', '319', '320')), (-2.5, 0.0, 'B753 (long)', ('757/300', '767')), " +
        "(2.25, -0.5, \"B737's\", ('737',)), (7.25, 0.0, 'B773', ('777/300',)), (9.0, 0.0, 'MAX', ('B38M', '11')), (1.0, 0, 'Jumbo', ('747/8',))]\n" +
        "unrecognised = 3.25\nothers = 3.5\n";

    private static GsxAircraftId Ac(string icao, double wingspan = 35)
    {
        GsxAircraftIdMap.TryResolve(icao, wingspan, out var ac);
        return ac;
    }

    private static GsxGate Parse(string text) => Assert.Single(GsxProfileParser.ParseLines(text.Split('\n')));

    private static GsxOffset? Offset(string text, string icao)
    {
        var table = Parse(text).StopTable;
        Assert.NotNull(table);
        return table.For(Ac(icao));
    }

    [Theory]
    [InlineData("A320", -6.5)]
    [InlineData("A20N", -6.5)]   // the family, whatever the model
    [InlineData("B753", -2.5)]
    [InlineData("B752", 3.5)]    // only the 757-300 has a mark
    [InlineData("B763", -2.5)]
    [InlineData("B738", 2.25)]
    [InlineData("B38M", 9.0)]    // its own type goes before the 737 family
    [InlineData("B39M", 2.25)]
    [InlineData("B77W", 7.25)]
    [InlineData("B772", 3.5)]
    [InlineData("MD11", 9.0)]
    [InlineData("B748", 1.0)]
    [InlineData("A359", 3.5)]    // others: GSX knows it, the table has no mark for it
    [InlineData("C172", 3.25)]   // unrecognised: no GSX number for it
    public void The_most_specific_mark_counts_then_others_then_unrecognised(string icao, double along)
        => Assert.Equal(along, Offset(Stand + Table, icao)!.Value.LongitudinalMetres);

    [Fact]
    public void A_model_goes_before_its_family_wherever_it_stands_in_the_table()
    {
        const string table = "[stop_table_2]\nmarks = [(1.0, 0.0, 'all', ('777',)), (4.0, 0.0, 'long', ('777/300',)), (6.0, 0.0, 'own', ('B77L',))]\nothers = 0.0\n";
        Assert.Equal(4.0, Offset(Stand + table, "B77W")!.Value.LongitudinalMetres);
        Assert.Equal(1.0, Offset(Stand + table, "B772")!.Value.LongitudinalMetres);
        Assert.Equal(6.0, Offset(Stand + table, "B77L")!.Value.LongitudinalMetres);
    }

    [Fact]
    public void A_mark_beside_the_line_keeps_its_side()
        => Assert.Equal(new GsxOffset(2.25, -0.5), Offset(Stand + Table, "B738"));

    [Fact]
    public void The_table_may_stand_before_the_stand_and_serve_several()
    {
        var gates = GsxProfileParser.ParseLines((Table + Stand + Stand.Replace("f 33", "f 35")).Split('\n'));
        Assert.Equal(2, gates.Count);
        Assert.All(gates, g => Assert.Equal(7.25, g.StopTable!.For(Ac("B77W"))!.Value.LongitudinalMetres));
    }

    [Fact]
    public void Default_and_nothing_are_GSX_s_own_stop()
    {
        const string table = "[stop_table_2]\nname = Table 1\nmarks = []\nothers = default\n";   // VOBL's
        Assert.Equal(GsxOffset.ByDoor, Offset(Stand + table, "A320"));
        Assert.Equal(GsxOffset.ByDoor, Offset(Stand + table, "C172"));                            // no unrecognised: as others
        Assert.Equal(GsxOffset.ByDoor, Offset(Stand + "[stop_table_2]\nmarks = []\n", "A320"));
        Assert.Equal(GsxOffset.Zero, Offset(Stand + "[stop_table_2]\nmarks = []\nothers = 0\n", "A320"));   // a number: the nosewheel
    }

    [Theory]
    [InlineData("")]                                                                  // no such table
    [InlineData("[stop_table_2]\nmarks = [(1.0, 0.0, 'x', ('320',)\nothers = 1.0\n")]     // cut off
    [InlineData("[stop_table_2]\nmarks = [(1.0, 0.0, 'x', ('320',)), door(2)]\nothers = 1.0\n")]
    [InlineData("[stop_table_2]\nmarks = []\nothers = door\n")]
    [InlineData("[stop_table_2]\nmarks = []\nothers = nan\n")]
    [InlineData("[stop_table_2]\nmarks = [(1.0, 0.0, 'x', ('ARC-C',))]\nothers = 1.0\n")]  // a kind of type nobody documents
    public void What_cannot_be_read_is_unknown_and_never_zero(string table)
        => Assert.Null(Offset(Stand + table, "A320"));

    [Fact]
    public void A_stand_that_names_its_table_by_a_word_is_unknown()
        => Assert.Null(Offset(Stand.Replace("stoptable = 2", "stoptable = shared") + Table, "A320"));

    [Fact]
    public void An_aircraft_without_a_type_is_unknown_unless_every_answer_is_the_same()
    {
        Assert.Null(Parse(Stand + Table).StopTable!.For(null));
        Assert.Equal(1.0, Parse(Stand + "[stop_table_2]\nmarks = []\nothers = 1.0\nunrecognised = 1.0\n").StopTable!.For(null)!.Value.LongitudinalMetres);
    }

    [Theory]
    [InlineData("stoptable = 2\n", "")]
    [InlineData("stoptable = 2\n", "stoptable = 0\n")]
    [InlineData("stoptable = 2\n", "stoptable =\n")]
    [InlineData("stoptable = 2\n", "stoptable = None\n")]
    public void A_stand_without_a_table_has_none(string line, string instead)
        => Assert.Null(Parse(Stand.Replace(line, instead) + Table).StopTable);

    [Fact]
    public void Numbers_are_read_the_same_on_a_German_Windows()
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            Assert.Equal(-6.5, Offset(Stand + Table, "A320")!.Value.LongitudinalMetres);
            Assert.Equal(3.5, Offset(Stand + Table, "A359")!.Value.LongitudinalMetres);
        }
        finally { CultureInfo.CurrentCulture = before; }
    }

    [Fact]
    public void The_table_reaches_the_stand_on_the_file_path_and_on_the_remote_api_path()
    {
        GsxGate gate = Parse(Stand + Table);
        Assert.Same(gate.StopTable, GsxGateMapper.ToParkingSpot(gate, "LOWW").GsxStopTable);

        var api = new ParkingSpot { Name = "F", Number = 33, Latitude = gate.Latitude, Longitude = gate.Longitude, Heading = 26 };
        Assert.Same(gate.StopTable, Assert.Single(GsxStopPositionJoiner.Join([api], [gate])).GsxStopTable);
    }

    private GsxOffset? Resolve(GsxStopTable? table, string icao = "A320")
        => new GsxStopOffsetResolver(new GsxProfileLocator(_dir)).Resolve("LOWW", "GATE_F", "F", 33, "", Ac(icao), table);

    [Fact]
    public void A_table_goes_before_the_stop_function_and_a_handler_s_offset_before_both()
    {
        GsxStopTable table = Parse(Stand + Table).StopTable!;
        Assert.Equal(-6.5, Resolve(table)!.Value.LongitudinalMetres);        // no .py at all

        File.WriteAllText(Path.Combine(_dir, "loww-x.py"),
            "parkings = {\n\tGATE_F : {\n\t\t33 : (Names, own, ),\n\t},\n}\ndef own(aircraftData):\n    return Distance.fromMeters(4)\n");
        Assert.Equal(4.0, Resolve(null)!.Value.LongitudinalMetres);          // an older profile, as before
        Assert.Equal(-6.5, Resolve(table)!.Value.LongitudinalMetres);

        File.WriteAllText(Path.Combine(_dir, "loww-x_handler.py"), "def onEnterAirport(self):\n    getGate().setStopPositionOffset(8)\n");
        Assert.Equal(8.0, Resolve(table)!.Value.LongitudinalMetres);
    }
}
