using System.Text.Json;
using MSFSBlindAssist.Aircraft.A350.Display;
using Xunit;

namespace MSFSBlindAssist.Tests.A350;

public class A350UnitsTests
{
    [Theory]
    [InlineData(1, A350Unit.OuterLeft)]
    [InlineData(2, A350Unit.InnerLeft)]
    [InlineData(3, A350Unit.CenterUpper)]
    [InlineData(4, A350Unit.CenterLower)]
    [InlineData(5, A350Unit.InnerRight)]
    [InlineData(6, A350Unit.OuterRight)]
    public void Every_measured_number_maps(int type, A350Unit unit) =>
        Assert.Equal(unit, A350UnitTables.UnitOf(type));

    [Theory]
    [InlineData(0, A350UnitState.Off)]
    [InlineData(1, A350UnitState.Starting)]
    [InlineData(2, A350UnitState.On)]
    [InlineData(3, A350UnitState.Failed)]
    public void Every_measured_state_maps(int state, A350UnitState expected) =>
        Assert.Equal(expected, A350UnitTables.StateOf(state));

    [Theory]
    [InlineData(1, "PFD", A350Screen.CaptainPfd)]
    [InlineData(2, "PFD", A350Screen.FirstOfficerPfd)]
    [InlineData(3, "ND", A350Screen.CaptainNd)]
    [InlineData(4, "ND", A350Screen.FirstOfficerNd)]
    [InlineData(5, "EWD", A350Screen.EngineWarning)]
    [InlineData(6, "SD", A350Screen.SystemDisplay)]
    [InlineData(7, "FMGS", A350Screen.CaptainMfd)]
    [InlineData(8, "FMGS", A350Screen.FirstOfficerMfd)]
    [InlineData(10, "FMGS", A350Screen.CaptainOuterMfd)]
    [InlineData(11, "FMGS", A350Screen.FirstOfficerOuterMfd)]
    public void Every_measured_screen_maps(int type, string cls, A350Screen screen) =>
        Assert.Equal(screen, A350UnitTables.ScreenOf(type, cls));

    [Fact]
    public void An_unknown_number_maps_to_nothing()
    {
        Assert.Null(A350UnitTables.UnitOf(0));
        Assert.Null(A350UnitTables.UnitOf(7));
        Assert.Null(A350UnitTables.UnitOf(-1));
        Assert.Equal(A350UnitState.Unknown, A350UnitTables.StateOf(4));
        Assert.Equal(A350UnitState.Unknown, A350UnitTables.StateOf(-1));
        Assert.Null(A350UnitTables.ScreenOf(9, "BLANK"));
        Assert.Null(A350UnitTables.ScreenOf(12, "FMGS"));
        Assert.Null(A350UnitTables.ScreenOf(0, "PFD"));
        Assert.Null(A350UnitTables.ScreenOf(1, "ND"));      // the class must be the type's
        Assert.Null(A350UnitTables.ScreenOf(1, "?"));
        Assert.Null(A350UnitTables.ScreenOf(1, ""));
    }

    [Fact]
    public void Every_screen_has_a_home_and_a_name()
    {
        foreach (var screen in Enum.GetValues<A350Screen>())
        {
            var home = A350UnitTables.HomeOf(screen);
            Assert.False(string.IsNullOrWhiteSpace(A350UnitTables.Name(home)));
        }
        foreach (var unit in Enum.GetValues<A350Unit>())
            Assert.False(string.IsNullOrWhiteSpace(A350UnitTables.Name(unit)));
        Assert.Equal(A350Unit.InnerLeft, A350UnitTables.HomeOf(A350Screen.CaptainPfd));
        Assert.Equal(A350Unit.InnerLeft, A350UnitTables.HomeOf(A350Screen.CaptainNd));
        Assert.Equal(A350Unit.InnerRight, A350UnitTables.HomeOf(A350Screen.FirstOfficerPfd));
        Assert.Equal(A350Unit.InnerRight, A350UnitTables.HomeOf(A350Screen.FirstOfficerNd));
        Assert.Equal(A350Unit.CenterUpper, A350UnitTables.HomeOf(A350Screen.EngineWarning));
        Assert.Equal(A350Unit.CenterUpper, A350UnitTables.HomeOf(A350Screen.SystemDisplay));
        Assert.Equal(A350Unit.CenterLower, A350UnitTables.HomeOf(A350Screen.CaptainMfd));
        Assert.Equal(A350Unit.CenterLower, A350UnitTables.HomeOf(A350Screen.FirstOfficerMfd));
        Assert.Equal(A350Unit.OuterLeft, A350UnitTables.HomeOf(A350Screen.CaptainOis));
        Assert.Equal(A350Unit.OuterLeft, A350UnitTables.HomeOf(A350Screen.CaptainOuterMfd));
        Assert.Equal(A350Unit.OuterRight, A350UnitTables.HomeOf(A350Screen.FirstOfficerOis));
        Assert.Equal(A350Unit.OuterRight, A350UnitTables.HomeOf(A350Screen.FirstOfficerOuterMfd));
        Assert.Equal("captain's outer", A350UnitTables.Name(A350Unit.OuterLeft));
        Assert.Equal("captain's inner", A350UnitTables.Name(A350Unit.InnerLeft));
        Assert.Equal("center upper", A350UnitTables.Name(A350Unit.CenterUpper));
        Assert.Equal("center lower", A350UnitTables.Name(A350Unit.CenterLower));
        Assert.Equal("first officer's inner", A350UnitTables.Name(A350Unit.InnerRight));
        Assert.Equal("first officer's outer", A350UnitTables.Name(A350Unit.OuterRight));
    }

    [Fact]
    public void Elsewhere_is_silent_at_home_and_names_the_unit_away()
    {
        Assert.Null(A350UnitTables.Elsewhere(A350Screen.CaptainPfd, A350Unit.InnerLeft));
        Assert.Equal("On the center lower screen.", A350UnitTables.Elsewhere(A350Screen.EngineWarning, A350Unit.CenterLower));
        Assert.Equal("On the captain's outer screen.", A350UnitTables.Elsewhere(A350Screen.CaptainPfd, A350Unit.OuterLeft));
    }

    [Fact]
    public void Elsewhere_does_not_depend_on_the_culture()
    {
        var old = Thread.CurrentThread.CurrentCulture;
        try
        {
            Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("de-DE");
            Assert.Equal("On the center lower screen.", A350UnitTables.Elsewhere(A350Screen.SystemDisplay, A350Unit.CenterLower));
        }
        finally { Thread.CurrentThread.CurrentCulture = old; }
    }

    private sealed record Row(int Ptr, int Type, int State, int LeftType, int RightType, string LeftClass, string RightClass);

    [Fact]
    public void Every_measured_number_in_the_fixtures_maps()
    {
        var files = Directory.GetFiles(A350Fixtures.Dir, "v2_units_*.json");
        Assert.NotEmpty(files);
        foreach (var file in files)
        {
            var rows = JsonSerializer.Deserialize<List<Row>>(File.ReadAllText(file))!;
            Assert.Equal(6, rows.Count);
            foreach (var r in rows)
            {
                Assert.NotNull(A350UnitTables.UnitOf(r.Type));
                Assert.NotEqual(A350UnitState.Unknown, A350UnitTables.StateOf(r.State));
                foreach (var (t, c) in new[] { (r.LeftType, r.LeftClass), (r.RightType, r.RightClass) })
                    Assert.True(t == 9 || A350UnitTables.ScreenOf(t, c) != null,
                        $"{Path.GetFileName(file)}: type {t} class {c}");
            }
        }
    }
}
