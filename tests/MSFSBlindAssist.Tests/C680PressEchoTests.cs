using MSFSBlindAssist.Aircraft.Citation680;
using MSFSBlindAssist.SimConnect;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// Live check 2026-12-14 (C680-FINDINGS/live-checks-3, check 5). Speed Units pressed from the panel: the screen reader read
/// the button's new name ("Speed Units (knots or Mach): Mach") and BA's row said "Speed Units: Mach" too (CORE-7). A
/// panel press of a button whose label reads the row its press moves now marks that row in MainForm's echo window, as
/// the Ctrl+P window's focused press does. AT pressed with the engines off changed nothing and said nothing: a press
/// whose state row does not move now says "&lt;name&gt; pressed" at the deadline ([C680-25]).
/// </summary>
public class C680PressEchoTests
{
    private static readonly Dictionary<string, SimVarDefinition> Vars = new SkywardC680Definition().GetVariables();

    [Theory]
    [InlineData(SkywardC680Definition.SpeedUnitsKey, 0, 1)]   // knots → Mach
    [InlineData(SkywardC680Definition.SpeedUnitsKey, 1, 0)]   // Mach → knots
    [InlineData("C680_AT_ARM", 0, 2)]                          // Off → Armed
    [InlineData("C680_AT_ARM", 1, 2)]                          // Disconnected → Armed
    [InlineData("C680_AT_ARM", 2, 1)]                          // Armed → Disconnected
    [InlineData("C680_AT_ARM", 3, 1)]                          // On → Disconnected
    [InlineData("C680_AT_DISC", 3, 1)]
    [InlineData("C680_EXT_PWR", 0, 1)]
    [InlineData("C680_EXT_PWR", 1, 0)]
    [InlineData("C680_STARTER_L", 0, 1)]
    [InlineData("C680_MASTER_WARN_ACK", 1, 0)]
    [InlineData("C680_MASTER_CAUT_ACK", 1, 0)]
    [InlineData("C680_FADEC_RESET_R", 1, 0)]
    public void APanelPressMarksTheRowItsLabelReadsWithTheValueItLeaves(string button, double now, double expected)
    {
        var def = new SkywardC680Definition();
        string row = SkywardC680Definition.ButtonStateRowsOf(button)!.Single();
        def.SetLiveForTest(row, now);
        Assert.Equal((row, expected), def.PanelPressEcho(button));
    }

    [Theory]
    [InlineData("C680_AT_DISC", 0)]            // an autothrottle already off: the press's result is not known
    [InlineData("C680_STARTER_L", 1)]          // pressed while cranking
    [InlineData("C680_MASTER_WARN_ACK", 0)]    // nothing lit to acknowledge
    [InlineData("C680_FADEC_RESET_L", 0)]
    public void APressWhoseResultIsNotKnownMarksNothing(string button, double now)
    {
        var def = new SkywardC680Definition();
        def.SetLiveForTest(SkywardC680Definition.ButtonStateRowsOf(button)!.Single(), now);
        Assert.Null(def.PanelPressEcho(button));
    }

    [Fact]
    public void AnUnreadRowMarksNothing()
        => Assert.Null(new SkywardC680Definition().PanelPressEcho(SkywardC680Definition.SpeedUnitsKey));

    // VNAV's read-back is the FMA's armed mode ("VALTS armed"), another fact; COM 121.5's is the frequency; STARTER
    // DISENG's label is both starters; the fire and bottle lights follow the fire and the bottle, not the press.
    [Theory]
    [InlineData("C680_AP_VNAV")]
    [InlineData("C680_COM1_121")]
    [InlineData("C680_STARTER_DISENG")]
    [InlineData("C680_FIRE_APU")]
    [InlineData("C680_BAG_FIRE")]
    [InlineData("C680_BOTTLE_L")]
    [InlineData("C680_AP_DISC")]
    public void AButtonWhoseReadBackIsAnotherFactIsNotMarked(string button)
        => Assert.Null(SkywardC680Definition.PressLabelEchoRowOf(button));

    [Fact]
    public void EveryMarkedRowIsTheLabelsRowAndOneThatSpeaks()
    {
        var marked = Vars.Keys.Where(k => SkywardC680Definition.PressLabelEchoRowOf(k) != null).ToList();
        Assert.NotEmpty(marked);
        foreach (var button in marked)
        {
            string row = SkywardC680Definition.PressLabelEchoRowOf(button)!;
            Assert.Equal(new[] { row }, SkywardC680Definition.ButtonStateRowsOf(button));
            Assert.True(Vars[row].IsAnnounced && Vars[row].UpdateFrequency == UpdateFrequency.Continuous,
                $"{button}: its row {row} does not speak, so there is no echo to mark");
        }
    }

    [Fact]
    public void TheCtrlPWindowMarksTheSameRowsAsThePanel()
    {
        // The Ctrl+P buttons whose press moves the row their name reads (AT, Speed Units) are the panel's marked ones.
        var withState = C680ModeButtons.AutopilotWindow
            .Concat(C680ModeButtons.TargetWindows.SelectMany(C680ModeButtons.ForTargetWindow)).DistinctBy(b => b.Key).Where(b => !b.Toggle && b.StateKey != null
            && SkywardC680Definition.ButtonStateRowsOf(b.Key) is { Count: 1 } rows && rows[0] == b.StateKey
            && SkywardC680Definition.PressReadBackOf(b.Key) == b.StateKey).ToList();
        Assert.Contains(withState, b => b.Key == SkywardC680Definition.SpeedUnitsKey);
        Assert.Contains(withState, b => b.Key == "C680_AT_ARM");
        foreach (var b in withState.Where(b => b.Key != "C680_AP_VNAV"))
            Assert.Equal(b.StateKey, SkywardC680Definition.PressLabelEchoRowOf(b.Key));
    }

    // ---- AT with the engines off: the aircraft refuses the arm, so the autothrottle state does not move.

    [Fact]
    public void AStateRowThatDoesNotMoveSaysPressedAtTheDeadline()
    {
        var await_ = new C680PressAwait();
        long press = await_.Await("C680_AT_STATUS", "AT pressed", before: 0);
        await_.Delivered("C680_AT_STATUS", 0.0);                         // the batch, unchanged
        Assert.Equal("AT pressed", await_.Expire("C680_AT_STATUS", press));
        Assert.Null(await_.Expire("C680_AT_STATUS", press));            // once
    }

    [Fact]
    public void AStateRowThatMovesIsTheConfirmation()
    {
        var await_ = new C680PressAwait();
        long press = await_.Await("C680_AT_STATUS", "AT pressed", before: 0);
        await_.Delivered("C680_AT_STATUS", 2.0);                         // Armed: the row speaks it
        Assert.Null(await_.Expire("C680_AT_STATUS", press));
    }

    [Fact]
    public void ASettledRowsPressIsNotDecidedByAValue()
    {
        var await_ = new C680PressAwait();
        long press = await_.Await("C680_CRS1", "Left COURSE Knob Push (sync) pressed");
        await_.Delivered("C680_CRS1", 12.0);                             // a value: the settle decides, not this
        Assert.Equal("Left COURSE Knob Push (sync) pressed", await_.Expire("C680_CRS1", press));
    }

    [Theory]
    [InlineData("C680_AT_ARM", "C680_AT_STATUS", true)]
    [InlineData("C680_AT_DISC", "C680_AT_STATUS", true)]
    [InlineData("C680_STARTER_L", "C680_STARTER_L_ON", true)]
    [InlineData("C680_EXT_PWR", "C680_EXT_PWR_LIGHT", true)]
    [InlineData("C680_MASTER_WARN_ACK", "C680_MASTER_WARN", true)]
    [InlineData(SkywardC680Definition.SpeedUnitsKey, SkywardC680Definition.SpeedUnitsRowKey, false)]   // its own unchanged line
    [InlineData("C680_COM1_121", "C680_COM1_ACT", false)]                                              // a settled row: its own await
    public void WhichPressesWaitOnTheirStateRow(string button, string row, bool waits)
    {
        var def = new SkywardC680Definition();
        Assert.Equal(row, SkywardC680Definition.PressReadBackOf(button));
        Assert.Equal(waits, def.AwaitsStateRow(button, row));
    }
}
