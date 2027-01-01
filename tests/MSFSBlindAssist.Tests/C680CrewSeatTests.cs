using MSFSBlindAssist.Aircraft.Citation680;
using MSFSBlindAssist.Settings;
using MSFSBlindAssist.SimConnect;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// The C680's Crew Seat row is an MSFSBA setting shown as a panel combo. It once read L:C680_SEAT,
/// which nothing writes, so every read answered 0 and the combo snapped back to Pilot after a
/// Copilot pick. The row is never read now; the definition answers its value from the setting.
/// </summary>
[Collection("SettingsManagerGlobalState")]
public class C680CrewSeatTests : IDisposable
{
    private readonly int _saved = SettingsManager.Current.C680CrewSeat;
    public void Dispose() => SettingsManager.Current.C680CrewSeat = _saved;

    private static SimVarDefinition SeatRow() => new SkywardC680Definition().GetVariables()["C680_SEAT"];

    [Fact]
    public void TheRowIsNeverReadFromTheSimulator()
        => Assert.Equal(UpdateFrequency.Never, SeatRow().UpdateFrequency);

    [Fact]
    public void ComboPositionsFollowTheSeats()
    {
        var words = SeatRow().ValueDescriptions;
        foreach (var seat in Enum.GetValues<C680Seat.Side>())
        {
            double v = C680Seat.ComboValue(seat);
            Assert.Equal(seat.ToString(), words[v]);
            Assert.Equal(seat, C680Seat.FromComboValue(v));
            Assert.Equal(seat, C680Seat.FromSetting(C680Seat.ToSetting(seat)));
        }
    }

    [Theory]
    [InlineData(-3, C680Seat.Side.Pilot)]
    [InlineData(7, C680Seat.Side.Copilot)]
    public void AnOutOfRangeComboValueIsTheNearestSeat(double value, C680Seat.Side expected)
        => Assert.Equal(expected, C680Seat.FromComboValue(value));

    [Theory]
    [InlineData(C680Seat.Side.Pilot)]
    [InlineData(C680Seat.Side.Copilot)]
    public void TheComboShowsTheSavedSeat(C680Seat.Side seat)
    {
        SettingsManager.Current.C680CrewSeat = C680Seat.ToSetting(seat);
        var def = new SkywardC680Definition();

        Assert.True(def.TryGetLocalControlValue("C680_SEAT", out double value));
        Assert.Equal(C680Seat.ComboValue(seat), value);
        Assert.Equal(seat, def.CurrentSeat);
        Assert.True(def.TryGetDisplayOverride("C680_SEAT", 0, out string text));   // a stray 0 never says Pilot
        Assert.Equal(seat.ToString(), text);
    }

    [Fact]
    public void OtherRowsShowWhatTheSimulatorRead()
        => Assert.False(new SkywardC680Definition().TryGetLocalControlValue("C680_SEAT_BELTS", out _));
}
