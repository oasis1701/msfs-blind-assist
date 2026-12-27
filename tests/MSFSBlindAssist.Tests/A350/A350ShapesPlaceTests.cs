using System.Text.Json;
using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

// A good draw whose shapes all lie off their place ([A350-58]): v2_mfd_notepad_boxes_moved is the captain's MFD at Dubai on 2026-12-25,
// its shapes 9 px left of its texts, one of eighteen draws of the open notepad.
public class A350ShapesPlaceTests
{
    /// <summary>The capture as the component gave it: <see cref="A350Fixtures.Capture"/> puts the shapes right, as the service does.</summary>
    private static A350DrawCapture Raw(string file) =>
        JsonSerializer.Deserialize<A350DrawCapture>(File.ReadAllText(Path.Combine(A350Fixtures.Dir, file)), A350DrawCapture.Json)!;

    private static List<string> Page(A350DrawCapture unit) =>
        A350MfdShapes.ReadCapture(A350UnitSplit.Split(unit)[0].Own).Select(l => l.Spoken).ToList();

    [Fact]
    public void The_open_notepad_is_read_from_a_draw_whose_shapes_moved()
    {
        var raw = Raw("v2_mfd_notepad_boxes_moved.json");
        Assert.Equal(-9, raw.Shapes![0].X0);
        Assert.DoesNotContain("Notepad: FL 220, cyan", Page(raw));

        Assert.Equal(new[] { "Notepad: FL 220, cyan", "Saved notes button", "Close notepad button" }, Page(A350ShapesPlace.Corrected(raw)).TakeLast(3));
    }

    [Fact]
    public void A_draw_in_its_place_is_left_as_it_is()
    {
        var raw = Raw("v2_mfd_notepad_open.json");
        Assert.Same(raw, A350ShapesPlace.Corrected(raw));
        var once = A350ShapesPlace.Corrected(Raw("v2_mfd_notepad_boxes_moved.json"));
        Assert.Same(once, A350ShapesPlace.Corrected(once));
    }

    private static A350DrawCapture Moved(string gauge, float x0, float y0, float x1, float y1) =>
        new(gauge, new List<DrawnText>(), new List<DrawnFrame>(), new List<DrawnElement>(), null, 1)
        {
            Shapes = new[] { Raw("v2_mfd_notepad_open.json").Shapes![0] with { X0 = x0, Y0 = y0, X1 = x1, Y1 = y1 } },
        };

    // Sizes from recordings: a unit a quarter turned, the horizon's bank, the ISIS's compass.
    [Theory]
    [InlineData("DU_A350", 497, 735, 1521, 2379)]
    [InlineData("DU_A350", -308, -1064, 1520, 859)]
    [InlineData("HUD", -278, -284, 1700, 1528)]
    [InlineData("ISIS", -146, 125, 222, 492)]
    public void A_draw_whose_shapes_are_turned_is_torn(string gauge, float x0, float y0, float x1, float y1) =>
        Assert.True(A350ShapesPlace.Corrected(Moved(gauge, x0, y0, x1, y1)).Torn);

    [Theory]
    [InlineData("SFD", 49, 125, 349, 425)]
    [InlineData("DU_A350", 841, 0, 2485, 1024)]
    [InlineData("DU_A350", -9, 272, 1635, 1296)]
    public void A_draw_only_moved_is_whole(string gauge, float x0, float y0, float x1, float y1)
    {
        var cap = A350ShapesPlace.Corrected(Moved(gauge, x0, y0, x1, y1));
        Assert.False(cap.Torn);
        Assert.Equal((0, 0), (cap.Shapes![0].X0, cap.Shapes[0].Y0));
    }

    [Theory]
    [InlineData("REFUEL_PANEL", 20, 20, 470, 200)]
    [InlineData("BAT", 20, 20, 470, 200)]
    public void A_gauge_with_no_known_background_is_left_as_it_is(string gauge, float x0, float y0, float x1, float y1)
    {
        var cap = Moved(gauge, x0, y0, x1, y1);
        Assert.Same(cap, A350ShapesPlace.Corrected(cap));
    }

    [Fact]
    public async Task The_service_reads_a_turned_draw_again()
    {
        var engine = new A350FakeEngine
        {
            DrawWith = (taken, _, _) => taken == 1 ? Moved("ISIS", -146, 125, 222, 492) : Moved("ISIS", 0, 0, 300, 300),
        };
        using var service = new A350DisplayService(engine);
        var cap = Assert.Single((await service.DrawAsync(("ISIS", 0)))!);
        Assert.Equal(2, engine.Taken);
        Assert.False(cap.Torn);
    }
}
