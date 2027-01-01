using System.Globalization;
using MSFSBlindAssist.Aircraft.DA40;
using MSFSBlindAssist.SimConnect;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// The XLS ignition key bounces START → BOTH → START every second while <c>STARTER_SPAD:1</c>
/// cranks (measured live). The definition claims that movement, so the generic
/// announcer never reads it ("Ignition Key: Start. Both. Start."); every other position is still
/// the generic announcer's to speak.
/// </summary>
public class CowsDA40MagnetoCrankBounceTests
{
    private const int Off = 0, Right = 1, Left = 2, Both = 3, Start = 4;

    private static bool Claimed(CowsDA40Definition def, int position)
        => def.ProcessSimVarUpdate("DA40_MAG_KEY", position, null!);

    [Fact]
    public void The_crank_bounce_is_claimed_and_silent()
    {
        var def = new CowsDA40Definition(DA40Variant.XLS);
        Claimed(def, Both);                       // the first reading is not a change

        Assert.True(Claimed(def, Start));
        Assert.True(Claimed(def, Both));
        Assert.True(Claimed(def, Start));
        Assert.True(Claimed(def, Both));          // released: back to BOTH, still the crank's
    }

    [Fact]
    public void Every_other_position_is_still_the_generic_announcers()
    {
        var def = new CowsDA40Definition(DA40Variant.XLS);
        Claimed(def, Off);

        Assert.False(Claimed(def, Right));
        Assert.False(Claimed(def, Left));
        Assert.False(Claimed(def, Both));         // from LEFT, not from START: spoken
        Assert.False(Claimed(def, Off));
    }

    // ---------- Turning the key back from START lets go of the starter ----------

    private static readonly SimConnectManager Sim = new(IntPtr.Zero);

    private static void Press(CowsDA40Definition def, SpeechCapture said, int position, string key = "DA40_MAG_KEY")
        => def.HandleUIVariableSet(key, position, def.GetVariables()[key], Sim, said);

    /// <summary>The key alone leaves the starter cranking (seen live: "WARNING: STARTER"), so every position lets it go first.</summary>
    [Theory]
    [InlineData(Off)]
    [InlineData(Right)]
    [InlineData(Left)]
    [InlineData(Both)]
    public void Every_position_but_start_releases_the_starter_before_it_turns_the_key(int position)
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            Assert.Equal($"0 (>L:STARTER_SPAD:1) 0 (>K:SET_STARTER1_HELD) {position} (>L:STARTER_SWITCH)",
                CowsDA40Definition.MagnetoKeyWrite(position));
        }
        finally { CultureInfo.CurrentCulture = before; }
    }

    [Theory]
    [InlineData(Both, 900, "Starter released, engine running")]
    [InlineData(Both, 180, "Starter released")]
    [InlineData(Left, 900, "Starter released, engine running")]
    [InlineData(Off, 900, "Starter released")]        // the engine is about to stop
    public void Turning_the_key_back_from_start_says_once_that_the_starter_is_released(int position, int rpm, string released)
    {
        var said = new SpeechCapture();
        var def = new CowsDA40Definition(DA40Variant.XLS);
        def.ProcessSimVarUpdate("DA40_MAG_KEY", Both, said);
        Press(def, said, Start);
        foreach (int bounce in new[] { Start, Both, Start }) def.ProcessSimVarUpdate("DA40_MAG_KEY", bounce, said);
        def.ProcessSimVarUpdate("DA40_XLS_RPM", rpm, said);

        Press(def, said, position);
        def.ProcessSimVarUpdate("DA40_MAG_KEY", position, said);
        Press(def, said, Both);
        def.ProcessSimVarUpdate("DA40_MAG_KEY", Both, said);

        Assert.Equal(new[] { "Cranking", released }, said.All);
    }

    [Fact]
    public void Release_starter_then_a_position_says_it_once()
    {
        var said = new SpeechCapture();
        var def = new CowsDA40Definition(DA40Variant.XLS);
        Press(def, said, Start);
        Press(def, said, 1, "DA40_MAG_RELEASE");
        Press(def, said, Both);
        Assert.Equal(new[] { "Cranking", "Starter released" }, said.All);
    }

    /// <summary>A magneto check never cranked, so its key moves say nothing about the starter.</summary>
    [Fact]
    public void A_key_move_without_a_crank_says_nothing_of_the_starter()
    {
        var said = new SpeechCapture();
        var def = new CowsDA40Definition(DA40Variant.XLS);
        def.ProcessSimVarUpdate("DA40_XLS_RPM", 2000, said);
        foreach (int position in new[] { Both, Left, Both, Right, Both })
        {
            Press(def, said, position);
            def.ProcessSimVarUpdate("DA40_MAG_KEY", position, said);
        }
        def.StopBackgroundWork();
        Assert.Empty(said.All);
    }

    /// <summary>The key turned in the cockpit ends the crank too, so a later pick has nothing to say of it.</summary>
    [Fact]
    public void A_key_turned_in_the_cockpit_ends_the_crank()
    {
        var said = new SpeechCapture();
        var def = new CowsDA40Definition(DA40Variant.XLS);
        def.ProcessSimVarUpdate("DA40_MAG_KEY", Both, said);
        Press(def, said, Start);
        def.ProcessSimVarUpdate("DA40_MAG_KEY", Off, said);
        Press(def, said, Both);
        Assert.Equal(new[] { "Cranking" }, said.All);
    }

    /// <summary>START here, then BOTH with the cockpit's own key: at the magneto check minutes later the starter is long off.</summary>
    [Theory]
    [InlineData(0d, Both, 60000, true)]
    [InlineData(0d, Both, 1000, false)]           // the starter's row is up to a second behind the press
    [InlineData(1d, Both, 60000, false)]          // still cranking, on the bounce
    [InlineData(0d, Start, 60000, false)]         // held with a dead starter: letting go is still news
    [InlineData(null, Both, 60000, false)]
    public void A_starter_let_go_in_the_cockpit_is_not_released_again(double? starter, int key, long msSinceStart, bool gone)
        => Assert.Equal(gone, CowsDA40Definition.StarterLetGoElsewhere(starter, key, msSinceStart));
}
