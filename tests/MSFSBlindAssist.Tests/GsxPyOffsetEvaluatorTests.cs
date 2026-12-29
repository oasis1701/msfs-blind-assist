// Characterization tests for MSFSBlindAssist.Services.Gsx.GsxPyOffsetEvaluator.
//
// Cases derived by reading Evaluate (the four shapes profiles write most: ByIdMajor,
// HandleAircraftOffsets, IcaoAircraftOffsets, ByGroup) and the GsxOffset.Zero
// strict-no-op degradation on any resolver miss, then confirmed by running the tests
// against synthetic .py fixture text built with the real GsxPyProfileReader parser
// (syntax patterns mirrored from tools/GsxOffsetProbe/Program.cs's live-profile
// golden cases). This is characterization, not spec verification: if a literal ever
// disagrees with actual output, the test must be corrected to match real output, not
// the other way around.

using MSFSBlindAssist.Services.Gsx;

namespace MSFSBlindAssist.Tests;

public class GsxPyOffsetEvaluatorTests
{
    private static GsxAircraftId Ac(string icao, int idMajor, int idMinor, string group = "", string arc = "")
        => new(icao, idMajor, idMinor, group, arc);

    // --- No stop function: GsxOffset.ByDoor ([DCK-50]) ------------------------------

    [Fact]
    public void Null_profile_goes_by_the_door()
    {
        var off = GsxPyOffsetEvaluator.Evaluate(null!, 66, "", Ac("B77W", 777, 300))!.Value;
        Assert.Equal(GsxOffset.ByDoor, off);
    }

    private const string GateOnlyPy =
        "parkings = {\n" +
        "66 : (Cat, offset66, ),\n" +
        "}\n" +
        "def offset66(ad):\n" +
        "    return Distance()\n";

    [Fact]
    public void Null_aircraft_id_is_unknown_at_a_stand_with_a_function_and_the_door_without()
    {
        var profile = GsxPyProfileReader.FromText(GateOnlyPy);
        Assert.Null(GsxPyOffsetEvaluator.Evaluate(profile, 66, "", null!));
        Assert.Equal(GsxOffset.ByDoor, GsxPyOffsetEvaluator.Evaluate(profile, 67, "", null!));
    }

    [Fact]
    public void Unmapped_gate_number_goes_by_the_door()
    {
        var profile = GsxPyProfileReader.FromText(GateOnlyPy);
        var off = GsxPyOffsetEvaluator.Evaluate(profile, 999, "", Ac("B77W", 777, 300))!.Value;
        Assert.Equal(GsxOffset.ByDoor, off);
    }

    // --- ByIdMajor idiom ---------------------------------------------------------

    private const string ByIdMajorPy =
        "parkings = {\n" +
        "10 : (Cat, offsetIdMajor, ),\n" +
        "}\n" +
        "def offsetIdMajor(ad):\n" +
        "    table = {737: 1.5, 777: (2.5, -1.0)}\n" +
        "    return Distance.fromMeters(table.get(aircraftData.idMajor, 0))\n";

    [Fact]
    public void ByIdMajor_scalar_table_value_maps_to_longitudinal_only()
    {
        var profile = GsxPyProfileReader.FromText(ByIdMajorPy);
        var off = GsxPyOffsetEvaluator.Evaluate(profile, 10, "", Ac("B738", 737, 800))!.Value;

        Assert.Equal(1.5, off.LongitudinalMetres);
        Assert.Equal(0.0, off.LateralMetres);
    }

    [Fact]
    public void ByIdMajor_tuple_table_value_maps_longitudinal_and_lateral()
    {
        var profile = GsxPyProfileReader.FromText(ByIdMajorPy);
        var off = GsxPyOffsetEvaluator.Evaluate(profile, 10, "", Ac("B77W", 777, 300))!.Value;

        Assert.Equal(2.5, off.LongitudinalMetres);
        Assert.Equal(-1.0, off.LateralMetres);
    }

    [Fact]
    public void ByIdMajor_no_table_entry_falls_to_Zero()
    {
        var profile = GsxPyProfileReader.FromText(ByIdMajorPy);
        var off = GsxPyOffsetEvaluator.Evaluate(profile, 10, "", Ac("A320", 320, 0))!.Value;

        Assert.Equal(GsxOffset.Zero, off);
    }

    // --- HandleAircraftOffsets idiom ---------------------------------------------

    // The profiles that use it bring it themselves, in these words.
    private const string HandleDef =
        "def HandleAircraftOffsets(aircraftData, specificTables, genericTable):\n" +
        "    major_id = aircraftData.idMajor\n    minor_id = aircraftData.idMinor\n" +
        "    if major_id in specificTables:\n        specific_table, fallback_key = specificTables[major_id]\n" +
        "        result = specific_table.get(minor_id)\n        if result is None:\n            result = specific_table.get(fallback_key)\n" +
        "    else:\n        result = genericTable.get(major_id, 0)\n    return result\n";

    private const string HandlePy = HandleDef +
        "parkings = {\n" +
        "20 : (Cat, offsetHandle, ),\n" +
        "}\n" +
        "def offsetHandle(ad):\n" +
        "    table737 = {800: 1.5, 900: (2.0, -0.5)}\n" +
        "    table = {320: 3.0}\n" +
        "    return Distance.fromMeters(HandleAircraftOffsets(ad, {737: (table737, 0)}, table))\n";

    [Fact]
    public void HandleAircraftOffsets_hits_the_specific_idMinor_subtable_entry()
    {
        var profile = GsxPyProfileReader.FromText(HandlePy);
        var off = GsxPyOffsetEvaluator.Evaluate(profile, 20, "", Ac("B738", 737, 800))!.Value;

        Assert.Equal(1.5, off.LongitudinalMetres);
    }

    [Fact]
    public void HandleAircraftOffsets_tuple_subtable_entry_carries_lateral()
    {
        var profile = GsxPyProfileReader.FromText(HandlePy);
        var off = GsxPyOffsetEvaluator.Evaluate(profile, 20, "", Ac("B739", 737, 900))!.Value;

        Assert.Equal(2.0, off.LongitudinalMetres);
        Assert.Equal(-0.5, off.LateralMetres);
    }

    [Fact]
    public void HandleAircraftOffsets_idMajor_present_but_idMinor_and_fallback_both_miss_degrades_to_Zero()
    {
        // idMajor 737 IS in specificTables, but idMinor 999 misses AND the fallback key (0)
        // isn't in table737 either -> Python's None -> Distance.fromMeters(None) -> 0 (base).
        var profile = GsxPyProfileReader.FromText(HandlePy);
        var off = GsxPyOffsetEvaluator.Evaluate(profile, 20, "", Ac("B737", 737, 999))!.Value;

        Assert.Equal(GsxOffset.Zero, off);
    }

    [Fact]
    public void HandleAircraftOffsets_idMajor_not_in_specificTables_falls_to_the_generic_table()
    {
        var profile = GsxPyProfileReader.FromText(HandlePy);
        var off = GsxPyOffsetEvaluator.Evaluate(profile, 20, "", Ac("A320", 320, 0))!.Value;

        Assert.Equal(3.0, off.LongitudinalMetres);
    }

    // --- IcaoAircraftOffsets idiom ------------------------------------------------

    private const string IcaoPy =
        "parkings = {\n" +
        "29 : (Cat, offsetIcao, ),\n" +
        "}\n" +
        "def offsetIcao(ad):\n" +
        "    TableIcao = {\"B77W\": 5.0}\n" +
        "    aircraftValues = {777: 2.0}\n" +
        "    TableGroup = {\"ARC-E\": 1.0}\n" +
        "    return Distance.fromMeters(TableIcao.get(aircraftData.icaoTypeDesignator, aircraftValues.get(aircraftData.idMajor, TableGroup.get(aircraftData.aircraftGroup, 0))))\n";

    [Fact]
    public void IcaoAircraftOffsets_ICAO_table_hit_takes_priority()
    {
        var profile = GsxPyProfileReader.FromText(IcaoPy);
        var off = GsxPyOffsetEvaluator.Evaluate(profile, 29, "", Ac("B77W", 999, 999, "Heavy", "ARC-E"))!.Value;

        Assert.Equal(5.0, off.LongitudinalMetres);
    }

    [Fact]
    public void IcaoAircraftOffsets_falls_to_idMajor_table_when_ICAO_misses()
    {
        var profile = GsxPyProfileReader.FromText(IcaoPy);
        var off = GsxPyOffsetEvaluator.Evaluate(profile, 29, "", Ac("ZZZZ", 777, 300))!.Value;

        Assert.Equal(2.0, off.LongitudinalMetres);
    }

    [Fact]
    public void IcaoAircraftOffsets_falls_to_group_table_when_ICAO_and_idMajor_both_miss()
    {
        var profile = GsxPyProfileReader.FromText(IcaoPy);
        var off = GsxPyOffsetEvaluator.Evaluate(profile, 29, "", Ac("ZZZZ", 999, 0, "Heavy", "ARC-E"))!.Value;

        Assert.Equal(1.0, off.LongitudinalMetres);
    }

    [Fact]
    public void IcaoAircraftOffsets_all_three_miss_degrades_to_Zero()
    {
        var profile = GsxPyProfileReader.FromText(IcaoPy);
        var off = GsxPyOffsetEvaluator.Evaluate(profile, 29, "", Ac("ZZZZ", 999, 0, "Medium", "ARC-C"))!.Value;

        Assert.Equal(GsxOffset.Zero, off);
    }

    // --- ByGroup idiom -------------------------------------------------------------

    private const string GroupPy =
        "parkings = {\n" +
        "40 : (Cat, offsetGroup, ),\n" +
        "}\n" +
        "def offsetGroup(ad):\n" +
        "    TableGroup = {\"ARC-E\": 6.1, \"Heavy\": 2.0}\n" +
        "    return Distance.fromMeters(TableGroup.get(aircraftData.aircraftGroup, 0))\n";

    [Fact]
    public void ByGroup_matches_the_ARC_code_as_written()
    {
        var profile = GsxPyProfileReader.FromText(GroupPy);
        var off = GsxPyOffsetEvaluator.Evaluate(profile, 40, "", Ac("B77W", 777, 300, "Heavy", "ARC-E"))!.Value;

        Assert.Equal(6.1, off.LongitudinalMetres);
    }

    [Fact]
    public void ByGroup_falls_back_to_the_broad_category_bucket_when_ARC_misses()
    {
        var profile = GsxPyProfileReader.FromText(GroupPy);
        var off = GsxPyOffsetEvaluator.Evaluate(profile, 40, "", Ac("XXXX", 0, 0, "Heavy", "ARC-X"))!.Value;

        Assert.Equal(2.0, off.LongitudinalMetres);
    }

    [Fact]
    public void ByGroup_both_ARC_and_category_miss_degrades_to_Zero()
    {
        var profile = GsxPyProfileReader.FromText(GroupPy);
        var off = GsxPyOffsetEvaluator.Evaluate(profile, 40, "", Ac("XXXX", 0, 0, "Medium", "ARC-C"))!.Value;

        Assert.Equal(GsxOffset.Zero, off);
    }

    // --- No offset --------------------------------------------------

    [Fact]
    public void Distance_with_no_args_classifies_Zero_regardless_of_aircraft()
    {
        var profile = GsxPyProfileReader.FromText(
            "parkings = {\n50 : (Cat, offsetZero, ),\n}\ndef offsetZero(ad):\n    return Distance()\n");
        var off = GsxPyOffsetEvaluator.Evaluate(profile, 50, "", Ac("B77W", 777, 300))!.Value;

        Assert.Equal(GsxOffset.Zero, off);
    }

    // --- Stands that share a number across concourses -----------------------------

    // KATL's profile numbers every concourse from 1: read by number alone, A1 took T1's function.
    private const string ConcoursePy =
        "parkings = {\n" +
        "\tGATE_T : {\n\t\tNone : (),\n\t\t1 : (Names, offsetT, ),\n\t},\n" +
        "\tGATE_A : {\n\t\tNone : (Names, offsetA, ),\n\t\t1 : (Names, ),\n\t\t2 : (Names, offsetT, ),\n\t},\n" +
        "\tPARKING : {\n\t\t9 : (Names, offsetA, ),\n\t},\n" +
        "}\n" +
        "def offsetT(ad):\n    table = {0:0, 320:6}\n    return Distance.fromMeters(table.get(aircraftData.idMajor, 0))\n" +
        "def offsetA(ad):\n    table = {0:0, 320:3}\n    return Distance.fromMeters(table.get(aircraftData.idMajor, 0))\n";

    [Theory]
    [InlineData("T", 1, 6.0)]
    [InlineData("A", 1, 3.0)]     // named without a function: GSX uses the group's None entry
    [InlineData("A", 2, 6.0)]
    [InlineData("A", 7, 3.0)]     // not listed: the None entry too
    [InlineData("T", 7, 0.0)]
    [InlineData("a", 2, 6.0)]
    [InlineData("", 1, 6.0)]      // a stand whose letter is not known: by number, as before
    [InlineData("Z", 1, 6.0)]     // a letter the profile does not have
    [InlineData("", 9, 3.0)]
    public void A_stand_takes_the_function_of_its_own_concourse(string concourse, int number, double expected)
    {
        var profile = GsxPyProfileReader.FromText(ConcoursePy);
        Assert.Equal(expected, GsxPyOffsetEvaluator.Evaluate(profile, null, concourse, number, "", Ac("A320", 320, 0))!.Value.LongitudinalMetres);
    }

    // --- What Python does not run, or runs last ----------------------------------

    // eddm-Sw2026.py keeps an older function commented out right below the live one, whose tables
    // were read as the live one's: 18 m for a 777 at every Munich stand, where the live one returns 0 (the
    // handler script then sets the offset: GsxStopOffsetResolverTests).
    [Fact]
    public void A_commented_out_function_gives_no_offset()
    {
        var profile = GsxPyProfileReader.FromText(
            "parkings = {\n\tGATE_G : {\n\t\t11 : (Names, neutral, ),\n\t},\n}\n" +
            "def neutral(ad):\n    table = {0: 0}\n    return Distance.fromMeters(table.get(aircraftData.idMajor, 0))\n\n" +
            "# def neutral_old(ad):\n#     table = {\n#         0: 0,\n#         777: 18,\n#     }\n" +
            "#     return Distance.fromMeters(table.get(aircraftData.idMajor, 0))\n");

        Assert.Equal(GsxOffset.Zero, GsxPyOffsetEvaluator.Evaluate(profile, "GATE_G", "G", 11, "", Ac("B77W", 777, 300)));
    }

    [Fact]
    public void The_last_of_two_definitions_counts_as_in_python()
    {
        const string body = "    return Distance.fromMeters(table.get(aircraftData.idMajor, 0))\n";
        var profile = GsxPyProfileReader.FromText(
            "parkings = {\n\tGATE_F : {\n\t\t53 : (Names, f53, ),\n\t},\n}\n" +
            "def f53(ad):\n    table = {0: 1, 330: 10.3}\n" + body +
            "def f53(ad):\n    table = {0: 1, 330: 5.3}\n" + body);

        Assert.Equal(5.3, GsxPyOffsetEvaluator.Evaluate(profile, "GATE_F", "F", 53, "", Ac("A333", 330, 300))!.Value.LongitudinalMetres);
    }

    // A letter borrowed from navdata: GSX's own group for that stand has none.
    [Fact]
    public void A_letter_the_profile_lacks_reads_the_groups_without_a_letter_first()
    {
        var profile = GsxPyProfileReader.FromText(ConcoursePy.Replace("\t\t9 : (", "\t\t1 : ("));
        Assert.Equal(3.0, GsxPyOffsetEvaluator.Evaluate(profile, null, "Z", 1, "", Ac("A320", 320, 0))!.Value.LongitudinalMetres);
    }

    // --- Groups that share a letter ------------------------------------------------

    // WSSS numbers stands in GATE_E and in E_PARKING, and a plain "[parking 12]" is called "P" like GATE_P's.
    private const string SharedLetterPy =
        "parkings = {\n" +
        "\tGATE_E : {\n\t\tNone : (Names, six, ),\n\t\t4 : (Names, six, ),\n\t},\n" +
        "\tE_PARKING : {\n\t\t4 : (Names, three, ),\n\t\t200 : (Names, three, ),\n\t},\n" +
        "\tGATE_P : {\n\t\t12 : (Names, six, ),\n\t},\n" +
        "\tPARKING : {\n\t\tNone : (Names, three, ),\n\t\t12 : (Names, three, ),\n\t},\n" +
        "}\n" +
        "def six(ad):\n    table = {0:0, 320:6}\n    return Distance.fromMeters(table.get(aircraftData.idMajor, 0))\n" +
        "def three(ad):\n    table = {0:0, 320:3}\n    return Distance.fromMeters(table.get(aircraftData.idMajor, 0))\n";

    [Theory]
    [InlineData("GATE_E", "E", 4, 6.0)]
    [InlineData("E_PARKING", "E", 4, 3.0)]
    [InlineData("E_PARKING", "E", 200, 3.0)]
    [InlineData("E_PARKING", "E", 9, 0.0)]     // not listed, and E_PARKING has no None entry
    [InlineData("GATE_P", "P", 12, 6.0)]
    [InlineData("PARKING", "P", 12, 3.0)]
    [InlineData("PARKING", "P", 40, 3.0)]      // PARKING's own None entry
    [InlineData(null, "E", 200, 3.0)]          // kind not known: the group that lists the number
    [InlineData(null, "P", 40, 0.0)]           // neither lists it, two groups: no guess
    public void A_stand_is_looked_up_in_the_group_of_its_own_profile_section(string? group, string letter, int number, double expected)
    {
        var profile = GsxPyProfileReader.FromText(SharedLetterPy);
        Assert.Equal(expected, GsxPyOffsetEvaluator.Evaluate(profile, group, letter, number, "", Ac("A320", 320, 0))!.Value.LongitudinalMetres);
    }

    // LIMC's profile writes the simulator's numbers for the group names, VRMM's quotes its stands with
    // apostrophes, OMDB's lists a stand twice: Python keeps the last.
    [Theory]
    [InlineData("13 : {\n\t\t4 : (Names, three, ),\n\t},\n\t14 : {\n\t\t4 : (Names, six, ),\n\t}", "GATE_C", "C", 4, "", 6.0)]
    [InlineData("12 : {\n\t\t4 : (Names, three, ),\n\t},\n\t1 : {\n\t\t4 : (Names, six, ),\n\t}", "PARKING", "P", 4, "", 6.0)]
    [InlineData("GATE : {\n\t\tNone : (Names, three, ),\n\t\t'3A' : (Names, six, ),\n\t}", "GATE", "", 3, "A", 6.0)]
    [InlineData("GATE_E : {\n\t\t45 : (Names, three, ),\n\t\t45 : (Names, six, ),\n\t}", "GATE_E", "E", 45, "", 6.0)]
    public void Other_ways_profiles_write_their_groups(string groups, string group, string letter, int number, string suffix, double expected)
    {
        var profile = GsxPyProfileReader.FromText(
            "parkings = {\n\t" + groups + ",\n}\n" + SharedLetterPy[SharedLetterPy.IndexOf("def six", StringComparison.Ordinal)..]);
        Assert.Equal(expected, GsxPyOffsetEvaluator.Evaluate(profile, group, letter, number, suffix, Ac("A320", 320, 0))!.Value.LongitudinalMetres);
    }

    // The 747-8's own number in GSX was never read: profiles key it on 8, a few on 800.
    [Theory]
    [InlineData("{400: 2, 8: 7}", 7.0)]
    [InlineData("{400: 2, 800: 9}", 9.0)]
    [InlineData("{400: 2}", 2.0)]
    public void The_747_8_is_found_under_8_and_then_under_800(string table, double expected)
    {
        Assert.True(GsxAircraftIdMap.TryResolve("B748", 68.4, out var ac));
        var profile = GsxPyProfileReader.FromText(
            HandleDef + "parkings = {\n\tGATE_A : {\n\t\t1 : (Names, f, ),\n\t},\n}\n" +
            $"def f(ad):\n    table = {{0: 0}}\n    table747 = {table}\n" +
            "    return Distance.fromMeters(HandleAircraftOffsets(aircraftData, {747: (table747, 400)}, table))\n");
        Assert.Equal(expected, GsxPyOffsetEvaluator.Evaluate(profile, "GATE_A", "A", 1, "", ac)!.Value.LongitudinalMetres);
    }
}
