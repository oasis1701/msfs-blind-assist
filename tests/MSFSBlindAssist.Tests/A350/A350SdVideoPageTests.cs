using System.Globalization;
using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

// The VIDEO system page on 2.0.0 (plan v2-05 Task 8, new: 1.2.8 had no reader for it): its tabs (CKPT, CABIN) and the camera's name as
// drawn, then its picture, an image the page draws under them, as the one line "picture, not readable". Fixtures: v2_sd_video_apu,
// _switched, _engines (the cockpit door camera each time). Checked against each capture's drawn texts and shapes (task 8 report).
[Collection("A350SdSymbolsState")]
public class A350SdVideoPageTests
{
    private static IReadOnlyList<string> Video(string fixture) => A350SdEngPageTests.Body(fixture, 16);

    [Theory]
    [InlineData("video_apu")]
    [InlineData("video_switched")]
    [InlineData("video_engines")]
    public void Every_value_is_named(string fixture) => A350SdEngPageTests.ReadsEveryValueNamed(fixture, 16, "Video page");

    private static readonly string[] Expected = { "CKPT, green", "CABIN, white", "COCKPIT DOOR, green", "picture, not readable" };

    [Fact]
    public void The_texts_then_the_picture_read_whole()
    {
        Assert.Equal("picture, not readable", A350SdPage.Picture);
        Assert.Equal(Expected, Video("video_apu"));
        Assert.Equal(Expected, Video("video_switched"));
        Assert.Equal(Expected, Video("video_engines"));
    }

    // The line is said for the picture drawn, never for the page: a VIDEO draw with no image says no picture.
    [Fact]
    public void No_picture_drawn_says_none()
    {
        var ctr = A350SdPageTests.Unit("video_apu", own => own with
        {
            Shapes = own.Shapes!.Where(s => !(s.Kind == "fill" && s.Image != 0)).ToList(),
        });
        var lines = A350SdText.Build(ctr, 16).Split("\r\n");
        Assert.Equal(new[] { "Video page", "CKPT, green", "CABIN, white", "COCKPIT DOOR, green", "Permanent data:" }, lines.Take(5));
        // Another page's image (F/CTL's aircraft outline) is no picture.
        Assert.DoesNotContain(A350SdPage.Picture, A350SdText.Build(A350SdPageTests.Unit("fctl_apu"), 10).Split("\r\n"));
    }

    // VIDEO draws no number at all: the lines are the same whatever the culture.
    [Theory]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public void The_page_reads_the_same_in_a_comma_culture(string culture)
    {
        var saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            Assert.Equal(Expected, Video("video_engines"));
        }
        finally { CultureInfo.CurrentCulture = saved; }
    }
}
