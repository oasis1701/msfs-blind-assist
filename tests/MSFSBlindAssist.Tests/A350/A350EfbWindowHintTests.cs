using MSFSBlindAssist.Forms.FBWA380;

namespace MSFSBlindAssist.Tests.A350;

// The A350's OIS and FAP use the shared tablet window, whose general hint while not connected says "the tablet is powered
// on" (main, 2026-11-22). Neither is a tablet, so their windows pass a hint that names the device, the sentence they had
// before main's general one came in with the merge of 2026-11-27.
public class A350EfbWindowHintTests
{
    [Theory]
    [InlineData("OIS")]
    [InlineData("FAP")]
    public void The_window_names_its_own_device_while_not_connected(string noun)
    {
        Assert.Equal($"{noun} not connected. Make sure MSFS is running, the aircraft is loaded, and the {noun} is powered up.",
            FbwEfbForm.NotConnectedText(noun, FbwEfbForm.DeviceNotConnectedHint(noun), refused: false));
    }

    [Fact]
    public void A_refusal_is_still_said_in_place_of_the_hint()
    {
        Assert.Equal("OIS not connected. " + FbwEfbForm.RefusedReason,
            FbwEfbForm.NotConnectedText("OIS", FbwEfbForm.DeviceNotConnectedHint("OIS"), refused: true));
    }
}
