using MSFSBlindAssist.Aircraft.Citation680;
using MSFSBlindAssist.FirstOfficer;
using MSFSBlindAssist.FirstOfficer.C680;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// The C680 First Officer at the transition level, with "auto altimeters" on: it takes all three altimeters out of
/// standard only when its own climb set them (as the PMDG 777's), and the write is exact on each altimeter, so the
/// pilot having left standard already changes nothing.
/// </summary>
public class C680TransitionStdTests
{
    [Fact]
    public void After_its_own_climb_the_descent_takes_the_altimeters_out_of_standard()
    {
        var std = new C680TransitionStd();
        std.OnClimbSetStandard();
        var (takeOut, speech) = std.OnDescent();
        Assert.True(takeOut);
        Assert.Equal("Transition level. Altimeters set to local QNH. Set local pressure now.", speech);
    }

    [Fact]
    public void Without_its_own_climb_the_descent_only_reminds()
    {
        var (takeOut, speech) = new C680TransitionStd().OnDescent();
        Assert.False(takeOut);
        Assert.Equal(TransitionAltimeters.LevelReminder, speech);
    }

    [Fact]
    public void The_climb_is_forgotten_after_one_descent_and_on_reset()
    {
        var std = new C680TransitionStd();
        std.OnClimbSetStandard();
        std.OnDescent();
        Assert.False(std.OnDescent().TakeOutOfStandard);

        std.OnClimbSetStandard();
        std.Reset();
        Assert.False(std.OnDescent().TakeOutOfStandard);
    }

    [Fact]
    public void Off_standard_is_exact_on_all_three_and_types_no_pressure()
    {
        string code = Assert.Single(C680Commands.For(C680Commands.AltimetersOffStdKey, 0, C680Sim.Fs2024)).Code;
        Assert.Equal(
            "(L:XMLVAR_Baro1_ForcedToSTD, Bool) 1 == if{ 1 (>K:BAROMETRIC_STD_PRESSURE) } " +
            "(L:XMLVAR_Baro2_ForcedToSTD, Bool) 1 == if{ 2 (>K:BAROMETRIC_STD_PRESSURE) } " +
            "0 (>A:KOHLSMAN SETTING STD:3, Bool)",
            code);
        Assert.Equal(code, Assert.Single(C680Commands.For(C680Commands.AltimetersOffStdKey, 0, C680Sim.Fs2020)).Code);
    }
}
