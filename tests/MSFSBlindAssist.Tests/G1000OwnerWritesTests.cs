using System.Globalization;
using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.Aircraft.DA40;
using MSFSBlindAssist.Aircraft.G1000;
using MSFSBlindAssist.Aircraft.G1000.Window;
using MSFSBlindAssist.SimConnect;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>What the G1000 window asks the aircraft to set: the radios, the altimeter and the squawk.</summary>
public class G1000OwnerWritesTests
{
    private sealed class Said : ScreenReaderAnnouncer
    {
        public readonly List<string> Lines = new();
        public Said() : base(IntPtr.Zero) { }
        public override void AnnounceImmediate(string m) => Lines.Add(m);
        public override void Announce(string m) => Lines.Add(m);
    }

    private readonly Said _said = new();
    private readonly SimConnectManager _sim = new(IntPtr.Zero);
    private readonly CowsDA40Definition _da40 = new(DA40Variant.NG);
    private IG1000DisplayOwner Owner => _da40;

    [Theory]
    [InlineData(true, 2, false, "DA40_RADIO_COM2_SET")]
    [InlineData(false, 1, true, "DA40_RADIO_NAV1_SWAP")]
    public void ARadioIsThePanelsOwnRow(bool com, int radio, bool swap, string key)
    {
        Assert.Equal(key, CowsDA40Definition.RadioKey(com, radio, swap));
        Assert.True(_da40.GetVariables().ContainsKey(key));
    }

    [Theory]
    [InlineData("7000", 0x7000)]
    [InlineData("0123", 0x0123)]
    public void ASquawkGoesOutInBcd(string code, int bcd) => Assert.Equal(bcd, G1000Entry.SquawkBcd(code));

    [Fact]
    public void TheRadioSetsAreConfirmedOnceInThePanelsWords()
    {
        Owner.SetStandby(true, 2, 118.705, _sim, _said);
        Owner.SetStandby(false, 1, 110.3, _sim, _said);
        Owner.SwapRadio(true, 1, _sim, _said);
        Assert.Equal(new[] { "COM 2 standby 118.705", "NAV 1 standby 110.30", "COM 1 swapped" }, _said.Lines);
    }

    [Fact]
    public void TheAltimeterSetSaysBothUnitsAndNamesTheMainOneAlone()
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            Owner.SetMainAltimeter(29.92, _sim, _said);
        }
        finally { CultureInfo.CurrentCulture = before; }
        Assert.Equal("Main altimeter set, 1013 hectopascals, 29.92 inches", Assert.Single(_said.Lines));
    }

    /// <summary>The window reads the code back off the display, so the squawk row must not say it again;
    /// any other code is still somebody else's news.</summary>
    [Fact]
    public void OnlyTheSquawkTheWindowSetIsKeptFromTheBackgroundCallOut()
    {
        Assert.False(_da40.ProcessSimVarUpdate("DA40_XPDR_CODE", 7000, _said));
        Owner.SetTransponder("7000", _sim, _said);
        Assert.Empty(_said.Lines);
        Assert.False(_da40.ProcessSimVarUpdate("DA40_XPDR_CODE", 1200, _said));
        Assert.True(_da40.ProcessSimVarUpdate("DA40_XPDR_CODE", 7000, _said));
    }
}
