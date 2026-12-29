using MSFSBlindAssist.Forms.FBWA380;

namespace MSFSBlindAssist.Tests;

// The EFB window's list mode (its fallback when WebView2 fails) confirms Enter on a field by saying what was set; a secret
// field (the A350 OIS's IDs under STREAMER MODE, a password) says its length alone (review 2026-10-29, OIS I6). The box's own name
// lost the word "hidden" on 2026-12-20 (owner check 54: a password box is already called protected); the confirmation keeps it,
// as nothing else says there that the value is withheld.
public class FbwEfbFormFieldSetSpokenTests
{
    [Fact]
    public void A_field_says_its_new_value() => Assert.Equal("Set DZ % to 5", FbwEfbForm.FieldSetSpoken("DZ %", "5", secret: false));

    [Fact]
    public void A_field_with_no_name_is_a_field() => Assert.Equal("Set field to 5", FbwEfbForm.FieldSetSpoken("", "5", secret: false));

    [Theory]
    [InlineData("ABCD", "Set, hidden, 4 characters")]
    [InlineData("A", "Set, hidden, 1 character")]
    [InlineData("", "Set, hidden, empty")]
    public void A_secret_field_never_says_its_value(string value, string spoken) =>
        Assert.Equal(spoken, FbwEfbForm.FieldSetSpoken("HOPPIE LOGON, 2 characters", value, secret: true));

    // [A350-12], the owner's decision of 2026-12-20: with the tablet's Streamer Mode off an account box is read in plain, yet what the
    // window SAYS after typing into it stays by length, because every announcement is written to a350_speech.log. The list view
    // decides that with ValueFree; the value here is made up.
    [Fact]
    public void An_account_box_read_in_plain_is_confirmed_by_length_and_never_by_value()
    {
        const string value = "TESTVALUE12345";
        var plainAccount = new FbwEfbForm.EFBElement { ControlType = "text", Text = "SimBrief User ID", Value = value, Sensitive = true };
        var protectedBox = new FbwEfbForm.EFBElement { ControlType = "text", Text = "SimBrief User ID, 14 characters", Secret = true };
        var anyOther = new FbwEfbForm.EFBElement { ControlType = "text", Text = "Autosave Interval [m]", Value = "20" };
        Assert.True(FbwEfbForm.ValueFree(plainAccount));
        Assert.True(FbwEfbForm.ValueFree(protectedBox));
        Assert.False(FbwEfbForm.ValueFree(anyOther));

        string said = FbwEfbForm.FieldSetSpoken(plainAccount.Text, value, FbwEfbForm.ValueFree(plainAccount));
        Assert.Equal("Set, hidden, 14 characters", said);
        Assert.DoesNotContain(value, said);
        Assert.Equal(said, MSFSBlindAssist.Aircraft.A350.Display.A350SpeechLog.ForTheLog(said));
    }
}
