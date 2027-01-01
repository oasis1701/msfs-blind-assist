using MSFSBlindAssist.Aircraft.Citation680;
using MSFSBlindAssist.SimConnect;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// [C680-25], CORE-7: the C680 handles every press itself, so MainForm's "&lt;name&gt; pressed" fallback never runs. A
/// momentary button with no readable state says it once; one whose state is read back, or whose result another
/// row speaks, stays as it was.
/// </summary>
public class C680PressConfirmationTests
{
    private static readonly SkywardC680Definition Def = new();
    private static readonly Dictionary<string, SimVarDefinition> Vars = Def.GetVariables();
    private static readonly Func<string, bool> Speaks = _ => true, Muted = _ => false;

    private static IEnumerable<string> MomentaryButtons()
        => Vars.Where(kv => kv.Value.IsMomentary && kv.Value.RenderAsButton).Select(kv => kv.Key);

    // The maintainability review's silent presses (2026-12-06), each by its key.
    // The radios, courses, trims and standby baro now speak their value, so those presses moved to the next test.
    [Theory]
    [InlineData("C680_IDENT")]
    [InlineData("C680_FLAPS_RESET")]
    [InlineData("C680_EMER_BRAKE")]
    [InlineData("C680_OXY_TEST_L")]
    [InlineData("C680_FADEC_RESET_R")]
    [InlineData("C680_BARO_STD")]
    public void ASilentPressNowSaysItsNamePressed(string key)
        => Assert.Equal($"{Vars[key].DisplayName} pressed", Def.PressConfirmation(key, 1, Speaks));

    [Theory]
    [InlineData("C680_AP_VNAV")]
    [InlineData("C680_AT_ARM")]
    [InlineData("C680_AT_DISC")]
    [InlineData("C680_TOGA")]
    [InlineData("C680_AP_DISC")]
    [InlineData("C680_STARTER_L")]
    [InlineData("C680_EXT_PWR")]
    [InlineData("C680_MASTER_CAUT_ACK")]
    // Read back by the value they move, once it settles ([C680-45]).
    [InlineData("C680_COM1_SWAP")]
    [InlineData("C680_COM2_SWAP")]
    [InlineData("C680_COM1_121")]
    [InlineData("C680_COM2_121")]
    [InlineData("C680_CRS1_INC")]
    [InlineData("C680_CRS2_DEC")]
    [InlineData("C680_CRS1_SYNC")]
    [InlineData("C680_TRIM_AIL_L")]
    [InlineData("C680_TRIM_RUD_R")]
    [InlineData("C680_SAI_KNOB_INC")]
    [InlineData("C680_SAI_KNOB_PUSH")]
    public void APressAnotherRowConfirmsSaysNothingMoreWhileThatRowSpeaks(string key)
    {
        Assert.Null(Def.PressConfirmation(key, 1, Speaks));
        // That row muted in Ctrl+M (or the FMA unread): the press is not left silent.
        Assert.Equal($"{Vars[key].DisplayName} pressed", Def.PressConfirmation(key, 1, Muted));
    }

    /// <summary>
    /// The standby knob with its menu open: C680_SAI.js keeps its menu cursor in a script variable no L:var publishes
    /// (L:LW_SAI_MOD_MENU_INDEX is written by nothing), so the turn and the push say "pressed" (live check 2026-12-06, 10c).
    /// </summary>
    [Fact]
    public void TheStandbyKnobIsConfirmedByWhatItMovesInEachMode()
    {
        var def = new SkywardC680Definition();
        string? row(string key) => SkywardC680Definition.PressReadBackModeOf(key)?.row;
        Assert.Equal("C680_SAI_MENU", SkywardC680Definition.PressReadBackModeOf("C680_SAI_KNOB_INC")?.modeKey);
        Assert.Null(row("C680_SAI_KNOB_INC"));
        Assert.Null(row("C680_SAI_KNOB_DEC"));
        Assert.False(Vars.ContainsKey("C680_SAI_MENU_INDEX"), "no row may claim a menu item nothing publishes");
        Assert.Null(def.PressConfirmation("C680_SAI_KNOB_INC", 1, Speaks));
        Assert.Null(def.PressConfirmation("C680_SAI_KNOB_PUSH", 1, Speaks));         // menu closed: STD speaks
        def.SetLiveForTest("C680_SAI_MENU", 1);
        foreach (var key in new[] { "C680_SAI_KNOB_DEC", "C680_SAI_KNOB_INC", "C680_SAI_KNOB_PUSH" })
            Assert.Equal($"{Vars[key].DisplayName} pressed", def.PressConfirmation(key, 1, Speaks));
    }

    /// <summary>
    /// STARTER DISENG is confirmed by the starter it stops: with only the right one cranking, "Right Starter: Off" is
    /// the read-back, never a "pressed" 3 s later because the left row did not move.
    /// </summary>
    [Fact]
    public void StarterDisengageIsConfirmedByTheCrankingStarter()
    {
        var def = new SkywardC680Definition();
        bool onlyRight(string row) => row == "C680_STARTER_R_ON";
        bool onlyLeft(string row) => row == "C680_STARTER_L_ON";
        def.SetLiveForTest("C680_STARTER_R_ON", 1);
        Assert.Null(def.PressConfirmation("C680_STARTER_DISENG", 1, onlyRight));
        def.SetLiveForTest("C680_STARTER_R_ON", 0);
        Assert.Null(def.PressConfirmation("C680_STARTER_DISENG", 1, onlyLeft));
        Assert.Equal("STARTER DISENG pressed", def.PressConfirmation("C680_STARTER_DISENG", 1, onlyRight));
    }

    [Theory]
    [InlineData("C680_CVR_TEST")]    // its hold says "CVR Test done"
    [InlineData("C680_CVR_ERASE")]
    [InlineData("C680_BUS_TIE")]     // reads its own light
    public void APressWithItsOwnReadBackNeverSaysPressed(string key)
    {
        Assert.Null(Def.PressConfirmation(key, 1, Speaks));
        Assert.Null(Def.PressConfirmation(key, 1, Muted));
    }

    [Fact]
    public void OnlyAPressOfAMomentaryButtonIsConfirmed()
    {
        Assert.Null(Def.PressConfirmation("C680_COM1_SWAP", 0, Speaks));        // a release
        Assert.Null(Def.PressConfirmation("C680_PARK_BRAKE", 1, Speaks));       // a switch: the reader says the pick
        Assert.Null(Def.PressConfirmation("C680_AP_ALT_SET", 1, Speaks));       // a typed entry
        Assert.Null(Def.PressConfirmation("C680_NOT_A_KEY", 1, Speaks));
    }

    /// <summary>Generated from the definition: every mark names a row that exists and speaks its change.</summary>
    [Fact]
    public void EveryReadBackRowExistsAndSpeaks()
    {
        var silent = SkywardC680Definition.SilentCachedReadoutKeys.ToHashSet();
        int marked = 0;
        foreach (string key in MomentaryButtons())
        {
            if (SkywardC680Definition.PressReadBackOf(key) is not { } row || row == key) continue;
            marked++;
            Assert.True(Vars.TryGetValue(row, out var r), $"{key}: read-back row {row} does not exist");
            Assert.True(r!.IsAnnounced && r.UpdateFrequency == UpdateFrequency.Continuous && !silent.Contains(row),
                $"{key}: read-back row {row} does not speak its change");
        }
        Assert.True(marked > 0);
    }

    /// <summary>Generated from the definition: each momentary button is confirmed exactly one way.</summary>
    [Fact]
    public void EveryMomentaryButtonIsConfirmedOneWay()
    {
        foreach (string key in MomentaryButtons())
        {
            bool ownState = !string.IsNullOrEmpty(Vars[key].StateVariable);
            bool marked = SkywardC680Definition.PressReadBackOf(key) != null;
            bool saysPressed = Def.PressConfirmation(key, 1, Speaks) != null;
            Assert.True(new[] { ownState, marked, saysPressed }.Count(b => b) == 1, $"{key} is confirmed {(ownState || marked || saysPressed ? "twice" : "never")}");
        }
    }
}
