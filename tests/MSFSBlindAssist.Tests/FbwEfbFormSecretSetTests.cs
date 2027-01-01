using MSFSBlindAssist.Forms.FBWA380;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// The A350's final review 3, I2 with M1 and M3: one rule for a secret box (a credential, which only the A350's OIS and tablet agents
/// flag). In the list view, as in the browser view (tools/flypad-shell-test), a secret box sends only text typed since it took the
/// focus, never an empty one: Enter on it untouched keeps the stored credential. Whether a typed value is secret is decided by the box it
/// was typed into and travels with the set to the agent (setValue's third argument), so the agent never quotes it. A set from any other
/// box goes out exactly as before. Values are made up.
/// </summary>
public class FbwEfbFormSecretSetTests
{
    [Theory]
    [InlineData(false, "MADEUP7", true)]    // typed since it took the focus: sent
    [InlineData(true, "", false)]           // nothing typed: the stored credential stays
    [InlineData(true, "MADEUP7", false)]    // the box's own text, untouched (the OIS keeps its masked value there)
    [InlineData(false, "", false)]          // typed and erased: a credential is never emptied by accident
    public void A_secret_box_sends_only_text_typed_since_it_took_the_focus(bool untouched, string text, bool goes) =>
        Assert.Equal(goes, FbwEfbForm.SetGoes(secret: true, typedSinceFocus: !untouched, text));

    [Theory]
    [InlineData(false, "")]
    [InlineData(true, "")]
    [InlineData(false, "20")]
    public void A_plain_box_sends_as_before(bool typed, string text) =>
        Assert.True(FbwEfbForm.SetGoes(secret: false, typedSinceFocus: typed, text));

    [Fact]
    public void A_secret_set_carries_its_flag_and_a_plain_one_is_unchanged()
    {
        var secret = FbwEfbForm.SetPayload("5", "MADEUP7", "text", secret: true);
        Assert.Equal(new Dictionary<string, string> { ["index"] = "5", ["value"] = "MADEUP7", ["controlType"] = "text", ["secret"] = "true" }, secret);
        var plain = FbwEfbForm.SetPayload("5", "20", "text", secret: false);
        Assert.Equal(new Dictionary<string, string> { ["index"] = "5", ["value"] = "20", ["controlType"] = "text" }, plain);
    }

    // Completion of M1: a secret set goes only while the newest push still holds a secret box at its index (the check a press gets);
    // else nothing is sent and the pilot hears "<label> was not taken", the box's label alone, never the typed text or a length.
    private static List<FbwEfbForm.EFBElement> Newest(params (int Idx, bool Secret)[] items) =>
        items.Select((it, i) => new FbwEfbForm.EFBElement { Index = i, AgentIdx = it.Idx, ControlType = "text", Secret = it.Secret, Text = "Box" }).ToList();

    // [A350-12], 2026-12-20: an account box read in plain (the tablet's Streamer Mode off; flagged Sensitive, never Secret) takes a
    // secret set as a protected box does, and Streamer Mode may change between the typing and the set: either kind of box at the
    // index lets it go. It sends as any other box does, an empty text too: the pilot sees its value and clears it on purpose.
    [Fact]
    public void A_secret_set_goes_to_an_account_box_read_in_plain_and_such_a_box_sends_as_any_other()
    {
        var plainAccount = new List<FbwEfbForm.EFBElement>
        {
            new() { Index = 0, AgentIdx = 5, ControlType = "text", Text = "SimBrief User ID", Value = "TESTVALUE12345", Sensitive = true },
        };
        Assert.Null(FbwEfbForm.SetRefusal(secret: true, plainAccount, 5, "SimBrief User ID"));
        Assert.Null(FbwEfbForm.SetRefusal(secret: true, plainAccount, 5, "SimBrief User ID, 14 characters"));   // typed while it was protected
        Assert.Equal("SimBrief User ID was not taken", FbwEfbForm.SetRefusal(secret: true, plainAccount, 6, "SimBrief User ID"));
        // The hold (nothing sent untouched or empty) is the protected box's alone.
        Assert.True(FbwEfbForm.SetGoes(secret: plainAccount[0].Secret, typedSinceFocus: false, "TESTVALUE12345"));
        Assert.True(FbwEfbForm.SetGoes(secret: plainAccount[0].Secret, typedSinceFocus: true, ""));
        // Its set carries the flag, so the agent's notices never quote it.
        Assert.Equal("true", FbwEfbForm.SetPayload("5", "TESTVALUE99999", "text", FbwEfbForm.ValueFree(plainAccount[0]))["secret"]);
    }

    // The C680's SimBrief ID and ACARS keys, which its tablet shows only as stars (Masked, never Secret or Sensitive): the list
    // view confirms by length, and the set must still go. Called value-free only at the box, SetRefusal refused every one.
    [Fact]
    public void A_masked_box_is_confirmed_by_length_and_its_set_goes()
    {
        const string value = "MADEUP7";
        var masked = new FbwEfbForm.EFBElement { Index = 0, AgentIdx = 5, ControlType = "text", Text = "SimBrief ID", Value = "******", Masked = true };
        bool quiet = FbwEfbForm.ValueFree(masked);
        Assert.True(quiet);
        Assert.Equal("Set, hidden, 7 characters", FbwEfbForm.FieldSetSpoken(masked.Text, value, quiet));
        Assert.Null(FbwEfbForm.SetRefusal(quiet, new List<FbwEfbForm.EFBElement> { masked }, 5, masked.Text));
    }

    [Fact]
    public void A_secret_set_whose_box_the_newest_push_no_longer_holds_sends_nothing_and_says_the_label()
    {
        const string boxName = "SimBrief User ID, 7 characters";
        // The index now names a plain box, or nothing at all: refused, the label alone said.
        Assert.Equal("SimBrief User ID was not taken", FbwEfbForm.SetRefusal(secret: true, Newest((5, false)), 5, boxName));
        Assert.Equal("SimBrief User ID was not taken", FbwEfbForm.SetRefusal(secret: true, Newest((4, true)), 5, boxName));
        foreach (char c in "0123456789") Assert.DoesNotContain(c, FbwEfbForm.SetRefusal(secret: true, Newest(), 5, boxName)!);
        // Still a secret box there: it goes.
        Assert.Null(FbwEfbForm.SetRefusal(secret: true, Newest((5, true)), 5, boxName));
    }

    [Fact]
    public void A_plain_set_in_the_same_situation_is_sent_exactly_as_before()
    {
        Assert.Null(FbwEfbForm.SetRefusal(secret: false, Newest(), 5, "Autosave Interval [m]"));
        Assert.Null(FbwEfbForm.SetRefusal(secret: false, Newest((5, true)), 5, "Autosave Interval [m]"));
        Assert.Equal(new Dictionary<string, string> { ["index"] = "5", ["value"] = "20", ["controlType"] = "text" },
            FbwEfbForm.SetPayload("5", "20", "text", secret: false));
    }

    [Theory]
    [InlineData("SimBrief User ID, 7 characters", "SimBrief User ID not changed")]
    [InlineData("HOPPIE LOGON, 1 character", "HOPPIE LOGON not changed")]
    [InlineData("Say Intentions, empty", "Say Intentions not changed")]
    [InlineData("SimBrief User ID", "SimBrief User ID not changed")]   // typed while the box was read in plain
    [InlineData("", "Field not changed")]
    public void Enter_in_an_untouched_secret_box_says_its_label_not_changed(string boxName, string said) =>
        Assert.Equal(said, FbwEfbForm.SecretNotChanged(boxName));

    [Fact]
    public void The_client_passes_the_flag_to_the_agent_only_for_a_secret_set()
    {
        var client = CoherentPmdgEfbClient.ForA350Efb(false);
        string? secret = client.BuildCommandExpression("set_element_value", FbwEfbForm.SetPayload("5", "MADEUP7", "text", secret: true));
        Assert.Equal("window.__MSFSBA_A350_EFB && __MSFSBA_A350_EFB.setValue(5,\"MADEUP7\",true)", secret);
        string? plain = client.BuildCommandExpression("set_element_value", FbwEfbForm.SetPayload("5", "20", "text", secret: false));
        Assert.Equal("window.__MSFSBA_A350_EFB && __MSFSBA_A350_EFB.setValue(5,\"20\")", plain);
    }
}
