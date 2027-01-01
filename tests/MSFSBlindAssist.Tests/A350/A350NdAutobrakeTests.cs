using MSFSBlindAssist.Aircraft.A350.Display;
using MSFSBlindAssist.Forms.A350;

namespace MSFSBlindAssist.Tests.A350;

// The ND window's autobrake read (BTV status, arm and clear), plan v2-04 Task 5: from the side's PFD's own capture, "BTV" on the
// FMA's autothrust column; the ND's own capture gives the exit set.
public class A350NdAutobrakeTests
{
    private const int Ptr = 7;

    private static DrawnText Text(string text, float x, float y) => new(text, x, y, x, y, 0, A350Rgba.Of("white")) { Display = Ptr };

    /// <summary>A display's own capture of these texts (origin 0, 0).</summary>
    private static A350DrawCapture Own(params DrawnText[] texts) =>
        new("DU_A350", texts, Array.Empty<DrawnFrame>(), Array.Empty<DrawnElement>(), null, 1)
        {
            Shapes = Array.Empty<DrawnShape>(),
            Displays = new[] { new DrawnDisplay(Ptr, "?", 0, 0, 1) },
        };

    [Fact]
    public void The_nd_window_reads_the_autobrake_from_the_sides_pfd()
    {
        var nd = A350Fixtures.OwnOf("v2_nd_cpt_arc_20.json", "ND")!;
        var ground = A350Fixtures.OwnOf("v2_pfd_cpt_ground.json", "PFD")!;
        var word = ground.Texts.First() with { Text = "BTV", X = 80, Y = 30, LocalX = 80, LocalY = 30, Clipped = false };
        var pfd = ground with { Texts = ground.Texts.Append(word).ToList() };
        Assert.Equal("BTV", A350NdWindow.Autobrake(pfd));
        Assert.True(A350NdWindow.AutobrakeReadable(pfd));
        Assert.Equal("BTV exit not shown; autobrake BTV", A350NdWindow.BtvStatus(nd, pfd));
        // The PFD read, no autobrake word on its FMA: off.
        Assert.Null(A350NdWindow.Autobrake(ground));
        Assert.EndsWith("autobrake off", A350NdWindow.BtvStatus(nd, ground));
    }

    // TJSJ, 2.0.0 (2026-12-22, parked), exit 1759 m set: the box said "exit not shown", as the exit's row read together with the
    // prompt the aircraft draws it over.
    [Fact]
    public void The_btv_box_says_the_exit_the_nd_shows()
    {
        var nd = A350Fixtures.OwnOf("v2_nd_cpt_plan_zoom_landing_tab_10_exit_1759.json", "ND")!;
        var ground = A350Fixtures.OwnOf("v2_pfd_cpt_ground.json", "PFD")!;
        Assert.Equal("BTV exit 1759 m; autobrake off", A350NdWindow.BtvStatus(nd, ground));
        // One set by its name on the map (OTHH, 2026-12-25).
        Assert.Equal("BTV exit M10, 2636 m; autobrake off", A350NdWindow.BtvStatus(A350Fixtures.OwnOf("v2_nd_btv_set.json", "ND")!, ground));
    }

    [Fact]
    public void The_nd_window_says_the_autobrake_could_not_be_read_without_a_pfd()
    {
        // No PFD read, a PFD that drew nothing (dark), a PFD draw that failed: the autobrake is unread, never "off".
        var nd = A350Fixtures.OwnOf("v2_nd_cpt_arc_20.json", "ND")!;
        var failed = Own(Text("SPD", 117, 396)) with { Error = "failed" };
        foreach (var pfd in new[] { null, Own(), failed })
        {
            Assert.Null(A350NdWindow.Autobrake(pfd));
            Assert.False(A350NdWindow.AutobrakeReadable(pfd));
            Assert.EndsWith("autobrake could not be read", A350NdWindow.BtvStatus(nd, pfd));
        }
    }
}
