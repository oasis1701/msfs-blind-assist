using MSFSBlindAssist.Aircraft.G1000.Window;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// The G1000 window's lines in words. Every line that can be acted on ends with its kind, in the
/// A350 and A380 windows' words, and a line without one is for reading only (DA40G-38).
/// </summary>
public class G1000ScreenTests
{
    private static G1000Line Line(G1000Kind kind, string text, bool dim = false, string state = "", bool current = false) =>
        new(1, kind, text, dim, current, state);

    [Theory]
    [InlineData(G1000Kind.Button, "Load", false, "", "Load, button")]
    [InlineData(G1000Kind.Menu, "Engine Damage: ON", false, "", "Engine Damage: ON, button")]
    [InlineData(G1000Kind.Accept, "Accept", false, "", "Accept, button")]
    [InlineData(G1000Kind.Combo, "Temperature: Celsius", false, "", "Temperature: Celsius, combo box, collapsed")]
    [InlineData(G1000Kind.Edit, "Waypoint: MTL", false, "", "Waypoint: MTL, edit")]
    [InlineData(G1000Kind.Number, "Minimum Length: 3000 FT", false, "", "Minimum Length: 3000 FT, edit")]
    [InlineData(G1000Kind.Digits, "Timer: 0:05:00", false, "", "Timer: 0:05:00, edit")]
    [InlineData(G1000Kind.Spin, "Trim Speed: 1.0", false, "", "Trim Speed: 1.0, spin button")]
    [InlineData(G1000Kind.Leg, "MTL, 127°, 91.7 NM", false, "", "MTL, 127°, 91.7 NM, button")]
    [InlineData(G1000Kind.Leg, "RW21L, blank", false, "runway", "RW21L, blank, button")]
    [InlineData(G1000Kind.Blank, "Enroute, blank row", false, "", "Enroute, blank row, edit")]
    [InlineData(G1000Kind.Item, "1, EGNX to EGHI", false, "pick", "1, EGNX to EGHI, list item")]
    [InlineData(G1000Kind.Check, "Fuel pumps, ON", false, "not checked", "Fuel pumps, ON, check box, not checked")]
    [InlineData(G1000Kind.RadioActive, "COM 1 active 127.850", false, "", "COM 1 active 127.850, swap, button")]
    [InlineData(G1000Kind.RadioStandby, "COM 1 standby 124.850", false, "", "COM 1 standby 124.850, edit")]
    [InlineData(G1000Kind.RadioStandby, "COM 1 standby 124.850", false, "tuning", "COM 1 standby 124.850, tuning, edit")]
    [InlineData(G1000Kind.Baro, "Altimeter setting: 29.92 IN", false, "", "Altimeter setting: 29.92 IN, edit")]
    [InlineData(G1000Kind.Xpdr, "Transponder: code 1 2 0 0", false, "", "Transponder: code 1 2 0 0, edit")]
    [InlineData(G1000Kind.Number, "Time Offset: +00:00", true, "", "Time Offset: +00:00, edit, dimmed")]
    [InlineData(G1000Kind.Text, "Oil Temp: green", false, "", "Oil Temp: green")]
    [InlineData(G1000Kind.Text, "COM 1 active 127.850, standby 124.850", false, "radio", "COM 1 active 127.850, standby 124.850")]
    public void EveryLineSaysWhatItIs(G1000Kind kind, string text, bool dim, string state, string shown) =>
        Assert.Equal(shown, G1000Screen.Shown(Line(kind, text, dim, state)));

    [Fact]
    public void OnlyAListItemSaysItIsTheSelectedOne()
    {
        Assert.Equal("1, EGNX to EGHI, list item, selected", G1000Screen.Shown(Line(G1000Kind.Item, "1, EGNX to EGHI", current: true)));
        Assert.Equal("Load, button", G1000Screen.Shown(Line(G1000Kind.Button, "Load", current: true)));
    }

    [Theory]
    [InlineData(5, "Activate", true, "Activate, softkey 5, dimmed")]
    [InlineData(6, "", false, "blank, softkey 6")]
    [InlineData(4, "CDI GPS", false, "CDI GPS, softkey 4")]
    public void ASoftkeySaysItsNumber(int number, string label, bool dim, string shown) =>
        Assert.Equal(shown, G1000Screen.Shown(new G1000Softkey(number, label, dim)));

    [Fact]
    public void ASoftkeyWithALightSaysItBeforeItsNumber()
    {
        Assert.Equal("Traffic, on, softkey 3", G1000Screen.Shown(new G1000Softkey(3, "Traffic", false, true)));
        Assert.Equal("Topo, off, softkey 4, dimmed", G1000Screen.Shown(new G1000Softkey(4, "Topo", true, false)));
    }

    /// <summary>What A.winRead answers for the setup page of tools/g1000-window-test (read.test.js), shortened.</summary>
    private const string Mfd = """
        {"ok":true,"dark":false,"startup":false,"cursor":true,"side":"MFD","view":"ContextMenuDialog","page":"SystemSetupPage",
         "title":"Aux - System Setup 1","over":true,"question":"Remove MTL?",
         "lines":[{"id":12,"kind":"number","text":"Minimum Length: 3000FT","dim":true,"cur":false,"state":""},
                  {"id":13,"kind":"item","text":"Fahrenheit","dim":false,"cur":true,"state":"pick"},
                  {"id":14,"kind":"hologram","text":"New thing","dim":false,"cur":false,"state":""}],
         "softkeys":[{"n":1,"label":"Engine","dim":false},{"n":2,"label":"","dim":false}],
         "extra":[{"id":0,"kind":"text","text":"NAV 1 active 110.30","dim":false,"cur":false,"state":"radio"}]}
        """;

    [Fact]
    public void ACapturedAnswerKeepsEveryField()
    {
        var s = G1000Screen.Parse(Mfd)!;
        Assert.Equal(("MFD", "ContextMenuDialog", "SystemSetupPage", "Aux - System Setup 1", "Remove MTL?"), (s.Side, s.View, s.Page, s.Title, s.Question));
        Assert.Equal((true, false, false, true), (s.Over, s.Dark, s.Startup, s.Cursor));
        Assert.Equal(new G1000Line(12, G1000Kind.Number, "Minimum Length: 3000FT", true, false, ""), s.Lines[1]);
        Assert.Equal(new G1000Line(0, G1000Kind.Text, "Remove MTL?", false, false, ""), s.Lines[0]);   // the question is a line too
        Assert.Equal(new G1000Line(13, G1000Kind.Item, "Fahrenheit", false, true, "pick"), s.Lines[2]);
        Assert.Equal(new[] { new G1000Softkey(1, "Engine", false), new G1000Softkey(2, "", false) }, s.Softkeys);
        Assert.Equal(new G1000Line(0, G1000Kind.Text, "NAV 1 active 110.30", false, false, "radio"), Assert.Single(s.Extra));
    }

    [Fact]
    public void AKindNobodyKnowsReadsAsAButtonNeverAsPlainText() =>
        Assert.Equal("New thing, button", G1000Screen.Shown(G1000Screen.Parse(Mfd)!.Lines[^1]));

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("""{"ok":false,"error":"TypeError"}""")]
    [InlineData("""{"ok":true}""")]
    public void AnAnswerThatIsNoScreenIsNull(string json) => Assert.Null(G1000Screen.Parse(json));
}
