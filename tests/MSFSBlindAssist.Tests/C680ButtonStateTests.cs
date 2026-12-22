using System.Globalization;
using MSFSBlindAssist.Aircraft.Citation680;
using MSFSBlindAssist.SimConnect;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// The C680's momentary buttons (2026-12-14): a WinForms button, whose role the screen reader says, so no name ends in
/// "Button"; and a button whose cockpit logic gives it a state shows it in its label ("COM 2 121.5: On"), from the rows
/// MainForm relabels it on (StateVariables). The press confirmation stays as it was ([C680-25]).
/// </summary>
public class C680ButtonStateTests
{
    private static readonly Dictionary<string, SimVarDefinition> Vars = new SkywardC680Definition().GetVariables();

    private static IEnumerable<KeyValuePair<string, SimVarDefinition>> MomentaryButtons()
        => Vars.Where(kv => kv.Value.IsMomentary && kv.Value.RenderAsButton);

    [Fact]
    public void NoMomentaryButtonNameSaysButton()
    {
        var named = MomentaryButtons().Where(kv => kv.Value.DisplayName.Split(' ', '(', ')').Contains("Button"))
            .Select(kv => kv.Key + " = " + kv.Value.DisplayName).ToList();
        Assert.True(named.Count == 0, "The screen reader already says \"button\": " + string.Join(", ", named));
    }

    [Theory]
    [InlineData("C680_COM1_121", "COM 1 121.5")]
    [InlineData("C680_COM2_121", "COM 2 121.5")]
    [InlineData("C680_AP_VNAV", "VNAV")]
    [InlineData("C680_AT_ARM", "AT")]
    [InlineData("C680_TOGA", "TO/GA")]
    [InlineData("C680_EXT_PWR", "EXT PWR")]
    [InlineData("C680_BUS_TIE", "BUS TIE")]
    [InlineData("C680_STARTER_L", "Left ENGINE STARTER")]
    [InlineData("C680_STARTER_DISENG", "STARTER DISENG")]
    [InlineData("C680_FADEC_RESET_L", "Left FADEC RESET")]
    [InlineData("C680_IDENT", "IDENT")]
    [InlineData("C680_FLAPS_RESET", "Flaps Reset (hold)")]
    [InlineData("C680_OXY_TEST_R", "Right Oxygen Test")]
    [InlineData("C680_CVR_TEST", "CVR Test (hold)")]
    [InlineData("C680_BOTTLE_L", "Left BOTTLE ARMED (discharge)")]
    [InlineData("C680_FIRE_APU", "APU FIRE")]
    [InlineData("C680_BAG_BOTTLE", "Second Bag Bottle")]
    public void RenamedButtons(string key, string name) => Assert.Equal(name, Vars[key].DisplayName);

    [Fact]
    public void AHeldButtonStillSaysDoneAfterTheRename()
    {
        var def = new SkywardC680Definition();
        Assert.Equal("CVR Test done", typeof(SkywardC680Definition)
            .GetMethod("HeldDoneLine", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
            .Invoke(def, new object[] { "C680_CVR_TEST" }));
    }

    // The model lights the push's on legend while COM n's active frequency is 121.500 MHz (SOV_Logic.xml NAVCOM_Push_COM_n_Tune).
    [Theory]
    [InlineData("C680_COM2_121", "C680_COM2_ACT", 121.5, "On")]
    [InlineData("C680_COM2_121", "C680_COM2_ACT", 121.4999999, "On")]   // a float read of 121.500
    [InlineData("C680_COM2_121", "C680_COM2_ACT", 118.3, "Off")]
    [InlineData("C680_COM2_121", "C680_COM2_ACT", 121.505, "Off")]       // 8.33 kHz neighbour
    [InlineData("C680_COM1_121", "C680_COM1_ACT", 121.5, "On")]
    [InlineData("C680_COM1_121", "C680_COM1_ACT", 124.85, "Off")]
    public void The121Point5PushShowsWhetherItsComIsOn121Point5(string button, string row, double mhz, string state)
    {
        var def = new SkywardC680Definition();
        def.SetLiveForTest(row, mhz);
        Assert.True(def.TryDescribeControlState(button, out var text));
        Assert.Equal(state, text);
        Assert.Equal(new[] { row }, SkywardC680Definition.ButtonStateRowsOf(button));
    }

    [Fact]
    public void The121Point5StateReadsUnderACommaDecimalCulture()
    {
        var prior = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            Assert.True(C680Commands.IsOnCom121(121.5));
            Assert.Contains("121500000 != if{", C680Commands.For("C680_COM1_121", 1, C680Sim.Fs2024).Single().Code);
        }
        finally { CultureInfo.CurrentCulture = prior; }
    }

    [Fact]
    public void AStateIsShownOnlyOnceItsRowIsRead()
    {
        var def = new SkywardC680Definition();
        Assert.False(def.TryDescribeControlState("C680_COM1_121", out _));
        Assert.False(def.TryDescribeControlState("C680_IDENT", out _));   // a button with no state stays plain
    }

    [Theory]
    [InlineData("C680_AT_ARM", "C680_AT_STATUS", 2, "Armed")]
    [InlineData("C680_AT_DISC", "C680_AT_STATUS", 3, "On")]
    [InlineData("C680_AP_VNAV", "C680_AP_VNAV_STATE", 2, "On")]
    [InlineData(SkywardC680Definition.SpeedUnitsKey, SkywardC680Definition.SpeedUnitsRowKey, 1, "Mach")]
    [InlineData("C680_EXT_PWR", "C680_EXT_PWR_LIGHT", 1, "Connected")]
    [InlineData("C680_STARTER_L", "C680_STARTER_L_ON", 1, "Cranking")]
    [InlineData("C680_FADEC_RESET_R", "C680_FADEC_RESET_R_LIGHT", 0, "Out")]
    [InlineData("C680_FIRE_APU", "C680_FIRE_APU_LIT", 1, "Lit")]
    [InlineData("C680_BOTTLE_R", "C680_BOTTLE_R_LIT", 0, "Out")]
    [InlineData("C680_MASTER_WARN_ACK", "C680_MASTER_WARN", 1, "Lit")]
    [InlineData("C680_MASTER_CAUT_ACK", "C680_MASTER_CAUT", 0, "Out")]
    public void AButtonShowsItsLightOrState(string button, string row, double value, string state)
    {
        var def = new SkywardC680Definition();
        def.SetLiveForTest(row, value);
        Assert.True(def.TryDescribeControlState(button, out var text));
        Assert.Equal(state, text);
    }

    [Theory]
    [InlineData(0, 0, "Out")]
    [InlineData(1, 0, "Lit")]
    [InlineData(0, 1, "Lit")]
    public void StarterDisengageIsLitWhileEitherStarterRuns(double left, double right, string state)
    {
        var def = new SkywardC680Definition();
        def.SetLiveForTest("C680_STARTER_L_ON", left);
        def.SetLiveForTest("C680_STARTER_R_ON", right);
        Assert.True(def.TryDescribeControlState("C680_STARTER_DISENG", out var text));
        Assert.Equal(state, text);
    }

    [Fact]
    public void EveryStateRowExistsAndIsDeliveredLive()
    {
        foreach (var (key, def) in MomentaryButtons())
        {
            if (SkywardC680Definition.ButtonStateRowsOf(key) is not { } rows) { Assert.Null(def.StateVariables); continue; }
            Assert.Equal(rows, def.StateVariables);
            foreach (var row in rows)
            {
                Assert.True(Vars.TryGetValue(row, out var r), $"{key}: no row {row}");
                // MainForm relabels on a delivery; only a batched row is delivered without a panel being opened.
                Assert.True(r!.UpdateFrequency == UpdateFrequency.Continuous && r.IsAnnounced, $"{key}: {row} is not delivered live");
            }
        }
    }

    // A label state never changes how the press is confirmed ([C680-25]): those with no other read-back still say "pressed".
    [Theory]
    [InlineData("C680_FADEC_RESET_L")]
    [InlineData("C680_FIRE_APU")]
    [InlineData("C680_BOTTLE_L")]
    public void AShownStateLeavesThePressConfirmationAlone(string key)
        => Assert.Equal($"{Vars[key].DisplayName} pressed", new SkywardC680Definition().PressConfirmation(key, 1, _ => true));
}
