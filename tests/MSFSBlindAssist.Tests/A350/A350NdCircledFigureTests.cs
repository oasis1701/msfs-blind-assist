using System.Text.RegularExpressions;
using MSFSBlindAssist.Aircraft.A350;
using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>Plan v2-04, Task F5: on the approach the ND draws small figures in a circle beside the flight path, on the map and in the
/// vertical display (<c>v2_pfd_cpt_flight2_approach_flaps1</c>: "1" and "2" in each part; <c>final_full_158kt</c>: "2" in each). Each
/// circle is an untextured stroke 33.02 px square in the figure's colour, its middle 1.0 px right of and 8.0 px above the figure's
/// anchor, to within 0.01 px on all eight figures the fixtures draw (<see cref="A350NdMap.IsCircledFigure"/>). They read "2, white" and,
/// the vertical display's two in one row, "1 2, white": values nothing named. The ND now says what is
/// the flaps' points they are, as the F-PLN page names them ((FLAP1), (FLAP2)), "Flaps 2 point, white", each figure on its own line.</summary>
public class A350NdCircledFigureTests
{
    private const string ApproachFlaps1 = "v2_pfd_cpt_flight2_approach_flaps1.json", FinalFull = "v2_pfd_cpt_flight2_final_full_158kt.json";

    private static A350DrawCapture Nd(string file) => A350Fixtures.OwnOf(file, "ND")!;

    /// <summary>A line that is only figures and a colour ("2, white", "1 2, white").</summary>
    private static readonly Regex OnlyFigures = new(@"^[\d ]+, [a-z]+$");

    [Theory]
    [InlineData(ApproachFlaps1, "Flaps 1 point, white", 1)]
    [InlineData(ApproachFlaps1, "Flaps 2 point, white", 0)]   // on the map it lies behind the vertical display
    [InlineData(ApproachFlaps1, "Decelerate point, white", 1)]
    [InlineData(ApproachFlaps1, "Vertical display: Flaps 1 point, white: 21 NM, 4000 feet", 1)]
    [InlineData(ApproachFlaps1, "Vertical display: Flaps 2 point, white: 25 NM, 3400 feet", 1)]
    [InlineData(ApproachFlaps1, "Vertical display: Decelerate point, magenta: 17 NM, 4400 feet", 1)]
    [InlineData(FinalFull, "Flaps 2 point, white", 1)]
    [InlineData(FinalFull, "Vertical display: Flaps 2 point, white: 8.7 NM, 3400 feet", 1)]
    public void A_circled_figure_is_named(string file, string line, int times)
    {
        var nd = Nd(file);
        var lines = A350GroundDisplays.ReadNd(nd);
        Assert.Equal(times, lines.Count(l => l == line));
        // The ND window says the same lines.
        Assert.Equal(times, A350NdPage.Read(nd).Count(l => l.Spoken == line || l.Spoken.StartsWith(line + ":", StringComparison.Ordinal)));
        foreach (var read in new[] { lines, A350NdPage.Read(nd).Select(l => l.Spoken).ToList() })
        {
            Assert.DoesNotContain(read, l => OnlyFigures.IsMatch(l));
            var bare = read.Where(A350UnlabelledLine.Is).ToList();
            Assert.True(bare.Count == 0, "unlabelled: " + string.Join(" | ", bare));
        }
    }

    // The message the map's "1" shared a row with is its own line again.
    [Fact]
    public void A_circled_figure_reads_apart_from_its_rows_other_texts()
    {
        var lines = A350GroundDisplays.ReadNd(Nd(ApproachFlaps1));
        Assert.Contains("NAV ACCUR DOWNGRADED, amber", lines);
        Assert.DoesNotContain(lines, l => l.Contains("Flaps 1 point Flaps 2 point", StringComparison.Ordinal));
    }

    // The proof is the circle: with the circles gone, or one moved a pixel aside, the figures read as drawn.
    [Fact]
    public void A_number_with_no_circle_keeps_its_reading()
    {
        var nd = Nd(ApproachFlaps1);
        static bool Circle(DrawnShape s) => s.Kind == "stroke" && Math.Abs(s.X1 - s.X0 - 33.02f) < 0.1f && Math.Abs(s.Y1 - s.Y0 - 33.02f) < 0.1f;
        Assert.Equal(6, nd.Shapes!.Count(Circle));   // D, 1 and 2 on the map and in the vertical display
        var none = A350GroundDisplays.ReadNd(nd with { Shapes = nd.Shapes!.Where(s => !Circle(s)).ToList() });
        Assert.Contains("1 2, white", none);
        Assert.Contains("1, white", none);
        Assert.Contains("NAV ACCUR DOWNGRADED, amber", none);   // the message box's line stands alone
        Assert.DoesNotContain(none, l => l.StartsWith("Flaps ", StringComparison.Ordinal));
        var moved = A350GroundDisplays.ReadNd(nd with { Shapes = nd.Shapes!.Select(s => Circle(s) ? s with { X0 = s.X0 + 1, X1 = s.X1 + 1 } : s).ToList() });
        Assert.DoesNotContain(moved, l => l.StartsWith("Flaps ", StringComparison.Ordinal));
    }

    // The owner's descent (2026-12-21, 21:42, a read-only capture of his captain's side; owner check 11, his words: "not sure which
    // figures you're referring to, please capture the ND"). The ND is in a rose mode with the landing system, so no flight path is on
    // the map; the vertical display under it draws two 33.02 px circles: a magenta "D" and a white "1", between its waypoints BILZZ
    // and GRITT (its name clipped under the display's foot). The window lists them there, each on the display's two scales.
    [Fact]
    public void The_owners_descent_reads_its_circled_figure_in_the_vertical_display()
    {
        var nd = Nd("v2_pfd_cpt_descent_circled_1.json");
        static bool Circle(DrawnShape s) => s.Kind == "stroke" && Math.Abs(s.X1 - s.X0 - 33.02f) < 0.1f && Math.Abs(s.Y1 - s.Y0 - 33.02f) < 0.1f;
        Assert.Equal(2, nd.Shapes!.Count(Circle));
        var window = A350NdPage.Read(nd).Select(l => l.Spoken).ToList();
        Assert.Equal(new[]
        {
            "Vertical display: Decelerate point, magenta: 4.3 NM, 5300 feet", "Vertical display: BILZZ, white: 7 NM, 5000 feet; at 5000 feet, magenta",
            "Vertical display: Flaps 1 point, white: 9.8 NM, 4000 feet", "LS course: 092, magenta", "Aircraft symbol button",
        }, window.TakeLast(5));
        Assert.Equal(window.SkipLast(1), A350GroundDisplays.ReadNd(nd));   // the readout says the same lines, less the window's own key
    }

    // Every 2.0.0 fixture holding a PFD or an ND (153 each: 146 before the seven of the flight to OTHH added on 2026-12-25, 140 before the four of the ND's menus at OMDB B1 on 2026-12-25, 138 before the two of the speed brake there, 124 before the fourteen of the flight to OTHH of 2026-12-24 kept with A350Capture, 115 before the nine of the flight to OTHH on 2026-12-24, 109 since Task F5's fix rounds added the six far-end units and the seven on the runway, the owner's descent of 2026-12-21, and the five of TJSJ on 2026-12-22, the airport map's LANDING tab and click menu) reads no line with a value nothing names: the PFD, the ND and the ND window.
    [Fact]
    public void No_pfd_or_nd_fixture_reads_an_unlabelled_line()
    {
        var bare = new List<string>();
        int pfds = 0, nds = 0;
        foreach (var file in Directory.GetFiles(A350Fixtures.Dir, "v2_*.json").Select(Path.GetFileName).Order(StringComparer.Ordinal))
        {
            if (file!.StartsWith("v2_units_", StringComparison.Ordinal)) continue;   // arrays of captures, not one
            if (A350Fixtures.OwnOf(file, "PFD") is { } pfd)
            {
                pfds++;
                bare.AddRange(A350Pfd.Read(pfd).Where(A350UnlabelledLine.Is).Select(l => $"{file} PFD: {l}"));
            }
            if (A350Fixtures.OwnOf(file, "ND") is { } nd)
            {
                nds++;
                bare.AddRange(A350GroundDisplays.ReadNd(nd).Where(A350UnlabelledLine.Is).Select(l => $"{file} ND: {l}"));
                bare.AddRange(A350NdPage.Read(nd).Select(l => l.Spoken).Where(A350UnlabelledLine.Is).Select(l => $"{file} ND window: {l}"));
            }
        }
        Assert.Equal(230, pfds);
        Assert.Equal(230, nds);
        Assert.True(bare.Count == 0, string.Join(" | ", bare));
    }
}
