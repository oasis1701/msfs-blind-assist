using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.Aircraft.A350.Display;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Tests.A350;

// The A350's displays show a few of the sim's own A: vars (engine N2 on the E/WD, the three baro settings on the
// PFDs and the ISIS). MSFSBA streams each as a stock variable and answers the display component from its cache;
// until 2026-10-27 they all answered 0.
public class A350AVarsTests
{
    [Theory]
    [InlineData("TURB ENG N2:1|Percent", "TURB ENG N2:1", "Percent")]
    [InlineData("TURB ENG N2:2|Percent", "TURB ENG N2:2", "Percent")]
    [InlineData("KOHLSMAN SETTING HG:1|inches of mercury", "KOHLSMAN SETTING HG:1", "inches of mercury")]
    [InlineData("KOHLSMAN SETTING HG:3|inches of mercury", "KOHLSMAN SETTING HG:3", "inches of mercury")]
    [InlineData("PLANE LATITUDE:0|Degrees", "PLANE LATITUDE", "Degrees")]     // asked in flight; index 0 is none
    [InlineData("PLANE LONGITUDE:0|Degrees", "PLANE LONGITUDE", "Degrees")]
    // The SD's F/CTL rudder index (live 2026-10-28): unanswered, the rudder read "centred" at full deflection.
    [InlineData("RUDDER POSITION:0|POSITION", "RUDDER POSITION", "POSITION")]
    // The ND's (live 2026-10-30, every display drawn on the stand): unanswered, they read 0.
    [InlineData("TOTAL WEIGHT:0|kg", "TOTAL WEIGHT", "kg")]
    [InlineData("AMBIENT PRESSURE:0|hectopascal", "AMBIENT PRESSURE", "hectopascal")]
    // What the logs of 2026-12-25 listed as unanswered: ROSE VOR read "0.00" for a tuned 115.20.
    [InlineData("ACCELERATION BODY X:0|G Force", "ACCELERATION BODY X", "G Force")]
    [InlineData("NAV FREQUENCY:1|Megahertz", "NAV ACTIVE FREQUENCY:1", "Megahertz")]
    [InlineData("NAV FREQUENCY:3|Megahertz", "NAV ACTIVE FREQUENCY:3", "Megahertz")]
    [InlineData("NAV FREQUENCY:1|Hz", "NAV ACTIVE FREQUENCY:1", "Hz")]
    [InlineData("NAV HAS NAV:2|BOOL", "NAV HAS NAV:2", "BOOL")]
    [InlineData("NAV HAS LOCALIZER:1|BOOL", "NAV HAS LOCALIZER:1", "BOOL")]
    [InlineData("NAV HAS GLIDE SLOPE:2|BOOL", "NAV HAS GLIDE SLOPE:2", "BOOL")]
    [InlineData("NAV HAS DME:1|BOOL", "NAV HAS DME:1", "BOOL")]
    public void A_draw_code_ask_maps_to_a_stock_variable(string ask, string name, string units)
    {
        var v = Assert.Single(A350AVars.All, a => a.Ask == ask);
        Assert.Equal(name, v.Name);
        Assert.Equal(units, v.Units);
        Assert.True(A350AVars.TryKey(ask, out var key));
        Assert.Equal(v.Key, key);
    }

    [Fact]
    public void An_unknown_ask_has_no_key()
    {
        Assert.False(A350AVars.TryKey("AIRSPEED INDICATED:1|knots", out _));
    }

    [Fact]
    public void An_ask_is_answered_from_the_cache_and_an_unknown_one_reported_once()
    {
        var cache = new Dictionary<string, double> { ["A350_AVAR_TURB_ENG_N2_2"] = 64.4 };
        var unknown = new List<string>();
        var answers = new A350AVarAnswers(k => cache.TryGetValue(k, out var v) ? v : null, unknown.Add);
        Assert.Equal(64.4, answers.Answer("TURB ENG N2:2|Percent"));
        Assert.Null(answers.Answer("TURB ENG N2:1|Percent"));          // streamed but not yet read
        Assert.Null(answers.Answer("AIRSPEED INDICATED:1|knots"));
        Assert.Null(answers.Answer("AIRSPEED INDICATED:1|knots"));
        Assert.Equal(new[] { "AIRSPEED INDICATED:1|knots" }, unknown);
    }

    // The EFIS asks the first officer's baro in millibars too (live, in flight): answered from the inches.
    [Fact]
    public void A_baro_asked_in_millibars_is_converted_from_the_inches()
    {
        var cache = new Dictionary<string, double> { ["A350_AVAR_KOHLSMAN_SETTING_HG_2"] = 29.92 };
        var unknown = new List<string>();
        var answers = new A350AVarAnswers(k => cache.TryGetValue(k, out var v) ? v : null, unknown.Add);
        Assert.Equal(1013.2, answers.Answer("KOHLSMAN SETTING HG:2|millibar")!.Value, 1);
        Assert.Null(answers.Answer("KOHLSMAN SETTING HG:1|millibar"));   // inches not yet read
        Assert.Empty(unknown);
    }

    // The EFIS also runs calculator code for three idents (live, in flight): answered as strings from the NAV
    // radio read; an ident not yet read, or a code not listed, answers nothing.
    [Fact]
    public void A_calculator_ident_ask_is_answered_as_a_string()
    {
        var idents = new A350CalcStrings();
        Assert.Null(idents.Answer("(A:NAV IDENT:2, String)"));
        idents.Update(nav1: "KAT", nav2: "IKW", adf1: "CB", adf2: "", nav3: "HJJ");
        Assert.Equal("IKW", idents.Answer("(A:NAV IDENT:2, String)"));
        Assert.Equal("KAT", idents.Answer("(A:NAV IDENT:1, String)"));
        Assert.Equal("HJJ", idents.Answer("(A:NAV IDENT:3, String)"));   // the landing system (OTHH, 2026-12-25)
        Assert.Equal("CB", idents.Answer("(A:ADF IDENT:1, String)"));
        Assert.Equal("", idents.Answer("(A:ADF IDENT:2, String)"));
        Assert.Null(idents.Answer("(A:ATC ID, String)"));
    }

    // A code it cannot answer is reported once, as a number is: silent, a display that misses a text shows nothing of why.
    [Fact]
    public void An_unknown_calculator_ask_is_reported_once()
    {
        var unknown = new List<string>();
        var idents = new A350CalcStrings(unknown.Add);
        Assert.Null(idents.Answer("(A:NAV IDENT:1, String)"));   // not read yet: no gap
        idents.Update("KAT", "IKW", "", "", "");
        Assert.Equal("KAT", idents.Answer("(A:NAV IDENT:1, String)"));
        Assert.Null(idents.Answer("(A:ATC ID, String)"));
        Assert.Null(idents.Answer("(A:ATC ID, String)"));
        Assert.Equal(new[] { "(A:ATC ID, String)" }, unknown);
    }

    [Fact]
    public void The_definition_streams_each_one_silently()
    {
        var vars = new IniBuildsA350Definition().GetVariables();
        foreach (var a in A350AVars.All)
        {
            var def = vars[a.Key];
            Assert.Equal(a.Name, def.Name);
            Assert.Equal(SimVarType.SimVar, def.Type);
            Assert.Equal(a.Units, def.Units);
            Assert.Equal(UpdateFrequency.Continuous, def.UpdateFrequency);
            Assert.True(def.ExcludeFromMonitorManager);   // consumed silently: no Ctrl+M row ([VAR-9])
        }
    }
}
