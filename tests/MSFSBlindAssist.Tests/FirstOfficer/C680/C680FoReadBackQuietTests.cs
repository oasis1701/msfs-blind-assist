using MSFSBlindAssist.Aircraft.Citation680;
using Xunit;

namespace MSFSBlindAssist.Tests.FirstOfficer.C680;

/// <summary>
/// A First Officer write is said once, by the step: the row that reads it back, as the definition declares it, stays
/// quiet for the write (C680-BUGS 2026-12-13: After Landing's trims and Parking's transponder were each said twice).
/// </summary>
public class C680FoReadBackQuietTests
{
    [Theory]
    [InlineData("C680_TRIM_AIL_SET", "C680_TRIM_AIL")]
    [InlineData("C680_TRIM_RUD_SET", "C680_TRIM_RUD")]
    [InlineData("C680_XPDR_SET", "C680_XPDR_CODE")]
    [InlineData("C680_FO_XPDR_MODE", "C680_XPDR_STATE")]
    public void EachWriteNamesTheRowThatReadsItBack(string write, string row)
        => Assert.Equal(row, new SkywardC680Definition().ReadBackRowOf(write));

    [Fact]
    public void TheTransponderModeIsMarkedInTheEchoWindowWithTheValueWritten()
    {
        var def = new SkywardC680Definition();
        var marks = new List<(string key, double value)>();
        def.UiEchoMark = (k, v) => marks.Add((k, v));
        Assert.Equal("C680_XPDR_STATE", def.NoteFirstOfficerWrite("C680_FO_XPDR_MODE", 1));
        Assert.Equal(new[] { ("C680_XPDR_STATE", 1.0) }, marks);
    }

    [Fact]
    public void AWriteWithNoReadBackRowMarksNothing()
    {
        var def = new SkywardC680Definition();
        bool marked = false;
        def.UiEchoMark = (_, _) => marked = true;
        Assert.Null(def.NoteFirstOfficerWrite("C680_FO_NAV_LIGHTS", 1));
        Assert.False(marked);
    }
}
