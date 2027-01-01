using MSFSBlindAssist.Aircraft.Citation680;
using MSFSBlindAssist.Forms.Citation680;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>A touchscreen window switched to the other seat's unit is found under that unit's key, and never shares it.</summary>
public class C680GtcWindowKeysTests
{
    private static readonly Func<object, bool> Open = _ => true;

    [Fact]
    public void Keys_name_the_unit()
    {
        Assert.Equal("MFD1", C680GtcWindowKeys.For(true, C680Seat.Side.Pilot));
        Assert.Equal("PFD2", C680GtcWindowKeys.For(false, C680Seat.Side.Copilot));
    }

    [Fact]
    public void A_switched_window_moves_to_the_other_units_key()
    {
        var w = new object();
        var windows = new Dictionary<string, object> { ["MFD1"] = w };
        Assert.True(C680GtcWindowKeys.TryMove(windows, w, "MFD2", Open));
        Assert.False(windows.ContainsKey("MFD1"));
        Assert.Same(w, windows["MFD2"]);
    }

    [Fact]
    public void A_unit_with_an_open_window_refuses_a_second()
    {
        var mine = new object(); var theirs = new object();
        var windows = new Dictionary<string, object> { ["MFD1"] = mine, ["MFD2"] = theirs };
        Assert.False(C680GtcWindowKeys.TryMove(windows, mine, "MFD2", Open));
        Assert.Same(mine, windows["MFD1"]);
        Assert.Same(theirs, windows["MFD2"]);
    }

    [Fact]
    public void A_closed_holder_does_not_block_the_move()
    {
        var mine = new object(); var closed = new object();
        var windows = new Dictionary<string, object> { ["PFD1"] = mine, ["PFD2"] = closed };
        Assert.True(C680GtcWindowKeys.TryMove(windows, mine, "PFD2", w => !ReferenceEquals(w, closed)));
        Assert.Same(mine, windows["PFD2"]);
        Assert.Single(windows);
    }

    [Fact]
    public void Forgetting_a_window_leaves_the_others()
    {
        var a = new object(); var b = new object();
        var windows = new Dictionary<string, object> { ["MFD2"] = a, ["MFD1"] = b, ["cas"] = new object() };
        C680GtcWindowKeys.Forget(windows, a);
        Assert.False(windows.ContainsKey("MFD2"));
        Assert.Same(b, windows["MFD1"]);
        Assert.Equal(2, windows.Count);
    }
}
