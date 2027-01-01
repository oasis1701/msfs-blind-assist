using System.Globalization;
using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

// The plain screen model of one side's MFD and its JSON: both lists keep their order, every member is written,
// the writing is deterministic and culture-independent, and a reader refuses what the model cannot hold.
public class A350MfdScreenTests
{
    private static MfdScreen Sample() => new(
        Side: 1, PageClass: "FlightPlanPage", BodyDescribed: true,
        Texts: new[]
        {
            new MfdScreenText("", 10.5f, 20, null, MfdScreenText.PageOwn, null),
            new MfdScreenText("F-PLN", 30, 40.25f, new A350Rgba(1, 1, 1, 1), 0, null),
            new MfdScreenText("27", 50, 60, new A350Rgba(0, 0, 0, 1), 1, new A350Rgba(0.15294118f, 0.84705883f, 0.101960786f, 1)),
            new MfdScreenText("\"dot\"\n", 70, 80, new A350Rgba(0, 1, 0, 1), MfdScreenText.FromShape, null),
        },
        Elements: new[]
        {
            new MfdScreenElement("popup", "NewDestPopup", 0, 0, 0, 0, MfdElementState.None, 0, 0),
            new MfdScreenElement("menuitem", "DropdownButtonUI", 100.5f, 200, 80, 24.5f,
                MfdElementState.Shown | MfdElementState.Enabled | MfdElementState.Highlighted, 3, 12),
        });

    private static void SameMembers(MfdScreen want, MfdScreen got)
    {
        Assert.Equal(want.Side, got.Side);
        Assert.Equal(want.PageClass, got.PageClass);
        Assert.Equal(want.BodyDescribed, got.BodyDescribed);
        Assert.Equal(want.Texts.Count, got.Texts.Count);
        for (int i = 0; i < want.Texts.Count; i++) Assert.Equal(want.Texts[i], got.Texts[i]);
        Assert.Equal(want.Elements.Count, got.Elements.Count);
        for (int i = 0; i < want.Elements.Count; i++) Assert.Equal(want.Elements[i], got.Elements[i]);
    }

    [Fact]
    public void Json_round_trips_a_screen()
    {
        var s = Sample();
        string json = MfdScreenJson.Write(s);
        SameMembers(s, MfdScreenJson.Read(json));
        Assert.Equal(json, MfdScreenJson.Write(MfdScreenJson.Read(json)));
        Assert.Equal(json, MfdScreenJson.Write(s));
        Assert.DoesNotContain("\r", json);
    }

    [Fact]
    public void Json_writes_the_decided_shape()
    {
        string json = MfdScreenJson.Write(Sample());
        Assert.Contains("\n  \"side\": 1,", json);
        int shown = json.IndexOf("\"shown\"", StringComparison.Ordinal);
        int enabled = json.IndexOf("\"enabled\"", StringComparison.Ordinal);
        int highlighted = json.IndexOf("\"highlighted\"", StringComparison.Ordinal);
        Assert.True(shown > 0 && shown < enabled && enabled < highlighted, "flags are written in flag order");
        Assert.Contains("\"state\": []", json);   // None is an empty list
        Assert.Contains("\"class\": \"DropdownButtonUI\"", json);
        Assert.Contains("\"R\": 1", json);
    }

    [Fact]
    public void Json_leaves_out_a_missing_colour_and_reads_it_back_as_null()
    {
        var s = Sample();
        string json = MfdScreenJson.Write(s);
        var first = MfdScreenJson.Read(json).Texts[0];
        Assert.Null(first.Colour);
        Assert.Null(first.Background);
        // The first text has neither member: count the "colour" members written for the four texts (three colors, one background).
        Assert.Equal(3, CountOf(json, "\"colour\""));
        Assert.Equal(1, CountOf(json, "\"background\""));
        // An explicit null reads the same as a missing member.
        string withNull = json.Replace("\"text\": \"\",", "\"text\": \"\",\n      \"colour\": null,");
        Assert.NotEqual(json, withNull);
        Assert.Null(MfdScreenJson.Read(withNull).Texts[0].Colour);
    }

    private static int CountOf(string s, string part)
    {
        int n = 0, at = 0;
        while ((at = s.IndexOf(part, at, StringComparison.Ordinal)) >= 0) { n++; at += part.Length; }
        return n;
    }

    [Fact]
    public void Json_refuses_an_unknown_kind()
    {
        string json = MfdScreenJson.Write(Sample()).Replace("\"kind\": \"popup\"", "\"kind\": \"slider\"");
        var ex = Assert.Throws<FormatException>(() => MfdScreenJson.Read(json));
        Assert.Contains("slider", ex.Message);
    }

    [Fact]
    public void Json_refuses_an_unknown_state()
    {
        string json = MfdScreenJson.Write(Sample()).Replace("\"highlighted\"", "\"glowing\"");
        var ex = Assert.Throws<FormatException>(() => MfdScreenJson.Read(json));
        Assert.Contains("glowing", ex.Message);
    }

    [Theory]
    [InlineData(2)]    // two elements: index 2 is one past the end
    [InlineData(-3)]   // below FromShape
    public void Json_refuses_an_owner_outside_the_elements(int owner)
    {
        string json = MfdScreenJson.Write(Sample()).Replace("\"owner\": 1,", $"\"owner\": {owner},");
        var ex = Assert.Throws<FormatException>(() => MfdScreenJson.Read(json));
        Assert.Contains("owner", ex.Message);
    }

    [Fact]
    public void Json_refuses_a_missing_required_member()
    {
        string json = MfdScreenJson.Write(Sample()).Replace("\"pageClass\"", "\"pageKlass\"");
        var ex = Assert.Throws<FormatException>(() => MfdScreenJson.Read(json));
        Assert.Contains("pageClass", ex.Message);
    }

    [Fact]
    public void Json_reads_and_writes_the_same_under_a_comma_decimal_culture()
    {
        var s = Sample();
        string inv = MfdScreenJson.Write(s);
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("sv-SE");
            string sv = MfdScreenJson.Write(s);
            Assert.Equal(inv, sv);
            Assert.Contains("10.5", sv);
            Assert.DoesNotContain("10,5", sv);
            SameMembers(s, MfdScreenJson.Read(sv));
        }
        finally { CultureInfo.CurrentCulture = before; }
    }
}
