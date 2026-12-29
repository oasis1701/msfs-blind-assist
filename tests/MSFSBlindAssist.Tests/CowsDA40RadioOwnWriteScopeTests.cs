using MSFSBlindAssist.Aircraft.DA40;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// ⚠️ The "we wrote it ourselves, do not echo it" grace covers the key MSFSBA WROTE and nothing
/// else, never a category such as "ends with _SET": the standby frequencies and every autopilot
/// selected value share that suffix, so a COM standby typed would silence a heading bug turned on
/// real hardware, or an altitude the G1000 changed on its own, inside the same 2.5 seconds.
///
/// The suppression is only ever justified for a value MSFSBA echoed back as it was typed.
/// </summary>
public class CowsDA40RadioOwnWriteScopeTests
{
    [Theory]
    [InlineData("DA40_RADIO_COM1_SET")]
    [InlineData("DA40_RADIO_COM2_SET")]
    [InlineData("DA40_RADIO_NAV1_SET")]
    [InlineData("DA40_RADIO_NAV2_SET")]
    public void AStandbyWeWroteSilencesItselfAndNoOtherKey(string written)
    {
        var def = new CowsDA40Definition(DA40Variant.NG);
        var now = System.DateTime.UtcNow;
        def.MarkRadioSetByUs(written);

        foreach (string key in CowsDA40Definition.RadioAnnouncedKeys)
            Assert.Equal(key == written, def.WrittenByUs(key, now));
    }

    // ⚠️ A mode that syncs its target makes the target somebody else's news (DA40A-24). Type a
    // vertical speed of 500, then press VS: the GFC 700 syncs the reference to the CURRENT
    // vertical speed, 0. That 0 settles inside the 500's own-write grace, and dropping it as
    // MSFSBA's own echo would leave the aeroplane level while the pilot has heard 500.
    [Theory]
    [InlineData("DA40_AP_VS", true, "DA40_AP_VS_SET")]
    [InlineData("DA40_AP_FLC", true, "DA40_AP_IAS_SET")]
    [InlineData("DA40_AP_VS", false, null)]
    [InlineData("DA40_AP_FLC", false, null)]
    [InlineData("DA40_AP_ALT", true, null)]
    [InlineData("DA40_AP_HDG", true, null)]
    public void OnlyVsAndFlcSyncTheirTargetAsTheyEngage(string modeKey, bool on, string? synced)
        => Assert.Equal(synced, CowsDA40Definition.ApTargetSyncedBy(modeKey, on));

    [Fact]
    public void PressingVsMakesTheVerticalSpeedTargetNoLongerOurs()
    {
        var def = new CowsDA40Definition(DA40Variant.XLS);
        var now = System.DateTime.UtcNow;
        def.MarkRadioSetByUs("DA40_AP_VS_SET", "DA40_AP_ALT_SET");
        Assert.True(def.WrittenByUs("DA40_AP_VS_SET", now));

        def.NoteOwnApModePress("DA40_AP_VS", on: true);

        Assert.False(def.WrittenByUs("DA40_AP_VS_SET", now));
        // Only the synced target: the altitude typed beside it is still ours.
        Assert.True(def.WrittenByUs("DA40_AP_ALT_SET", now));
    }

    [Fact]
    public void VsEngagedOnHardwareDoesTheSameButOnlyOnItsEdge()
    {
        // The mode rows are per-frame, so the row turning on arrives before the target's
        // 300 ms settle flushes - the same sync, from a VS key pressed on the bezel.
        var def = new CowsDA40Definition(DA40Variant.XLS);
        def.NoteApModeRow("DA40_AP_VS", 0);
        def.MarkRadioSetByUs("DA40_AP_VS_SET");
        def.NoteApModeRow("DA40_AP_VS", 1);
        Assert.False(def.WrittenByUs("DA40_AP_VS_SET", System.DateTime.UtcNow));

        // Already in VS, the row arriving again is no sync: a rate typed now is our echo,
        // and saying it twice is the double announcement the grace exists to stop.
        def.MarkRadioSetByUs("DA40_AP_VS_SET");
        def.NoteApModeRow("DA40_AP_VS", 1);
        Assert.True(def.WrittenByUs("DA40_AP_VS_SET", System.DateTime.UtcNow));
    }

    // ⚠️ What the pilot last heard is what a setter said (DA40A-25). Press FLC and type 76, and
    // the GFC 700 syncs the reference back to the current 70. Compared with the last SETTLED
    // value the 70 looks like noise, and the queued echo would be spoken instead: "Selected
    // airspeed 76" over a target of 70.
    [Fact]
    public void AFlcSyncBackToTheOldSpeedIsSpokenAsTheSpeedItReallyIs()
    {
        var def = new CowsDA40Definition(DA40Variant.XLS);
        def.StageRadioValue("DA40_AP_IAS_SET", 70);            // first reading: the baseline
        def.NoteApModeRow("DA40_AP_FLC", 0);

        def.NoteOwnApModePress("DA40_AP_FLC", on: true);
        def.MarkApTargetSpoken("DA40_AP_IAS_SET", 76);         // the setter said 76
        def.StageRadioValue("DA40_AP_IAS_SET", 76);            // its echo: nothing new
        Assert.False(def.PendingRadioValue("DA40_AP_IAS_SET").HasValue);

        def.NoteApModeRow("DA40_AP_FLC", 1);                   // FLC engages, syncing to 70
        def.StageRadioValue("DA40_AP_IAS_SET", 70);
        Assert.Equal(70, def.PendingRadioValue("DA40_AP_IAS_SET"));
        Assert.False(def.WrittenByUs("DA40_AP_IAS_SET", System.DateTime.UtcNow));
    }

    [Fact]
    public void AValueBackWhereThePilotLastHeardItHasNothingQueued()
    {
        var def = new CowsDA40Definition(DA40Variant.XLS);
        def.StageRadioValue("DA40_AP_HDG_SET", 110);
        def.StageRadioValue("DA40_AP_HDG_SET", 115);
        Assert.Equal(115, def.PendingRadioValue("DA40_AP_HDG_SET"));
        def.StageRadioValue("DA40_AP_HDG_SET", 110);
        Assert.False(def.PendingRadioValue("DA40_AP_HDG_SET").HasValue);
    }
}
