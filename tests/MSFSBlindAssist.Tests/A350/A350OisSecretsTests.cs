using MSFSBlindAssist.Aircraft.A350;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>Tools review 2026-10-30 (critical): a developer tool that prints each OIS field's value would print, on OPTIONS > 3RD
/// PARTY, the pilot's SimBrief ID, SayIntentions key and Hoppie logon. A developer tool
/// prints a field whose label says ID, KEY, LOGON, PASSWORD or TOKEN, or one the agent marks secret, as its length only,
/// whatever STREAMER MODE is set to ([A350-12]).</summary>
public class A350OisSecretsTests
{
    [Theory]
    [InlineData("SIMBRIEF ID")]
    [InlineData("SIMBRIEF ID, 7 characters")]
    [InlineData("SayIntentions API key")]
    [InlineData("HOPPIE LOGON CODE")]
    [InlineData("NAVIGRAPH PASSWORD")]
    [InlineData("TOKEN")]
    public void A_credential_label_prints_its_length_only(string label)
    {
        Assert.True(A350OisSecrets.IsSecretLabel(label));
        Assert.Equal("<hidden, 7 chars>", A350OisSecrets.Printable(label, "ABCDEFG", secret: false));
    }

    [Theory]
    [InlineData("WIND")]
    [InlineData("IDLE")]
    [InlineData("KEYBOARD")]
    [InlineData("VALID UNTIL")]
    public void Any_other_field_prints_its_value(string label)
    {
        Assert.False(A350OisSecrets.IsSecretLabel(label));
        Assert.Equal("230/5", A350OisSecrets.Printable(label, "230/5", secret: false));
    }

    [Fact]
    public void A_field_the_agent_marks_secret_prints_its_length_whatever_its_label()
    {
        Assert.Equal("<hidden, 0 chars>", A350OisSecrets.Printable("FIELD", null, secret: true));
        Assert.Equal("<hidden, 4 chars>", A350OisSecrets.Printable(null, "abcd", secret: true));
    }

    // [A350-12], the owner's decision of 2026-12-20: with the tablet's Streamer Mode off its account boxes are pushed in plain, their
    // value in the push, flagged sensitive. Two of them carry a label none of the words above names ("Hoppie Callsign", "Say
    // Intentions"): a tool asks the push, by the box's own flags, and prints the length. The value is made up.
    [Fact]
    public void A_box_the_push_flags_sensitive_or_secret_is_withheld_from_a_tools_print()
    {
        var plain = new MSFSBlindAssist.SimConnect.CoherentPmdgEfbClient.ScrapeElement
            { idx = 4, controlType = "text", text = "Hoppie Callsign", value = "TESTVALUE12345", sensitive = true };
        var guarded = new MSFSBlindAssist.SimConnect.CoherentPmdgEfbClient.ScrapeElement
            { idx = 5, controlType = "text", text = "Say Intentions, 14 characters", secret = true };
        var other = new MSFSBlindAssist.SimConnect.CoherentPmdgEfbClient.ScrapeElement
            { idx = 6, controlType = "text", text = "Autosave Interval [m]", value = "20" };
        var push = MSFSBlindAssist.SimConnect.CoherentPmdgEfbClient.FlattenElements("Settings", new[] { plain, guarded, other });

        Assert.False(A350OisSecrets.IsSecretLabel("Hoppie Callsign"));   // the label alone would print it
        Assert.True(A350OisSecrets.IsWithheld(push, 0));
        Assert.True(A350OisSecrets.IsWithheld(push, 1));
        Assert.False(A350OisSecrets.IsWithheld(push, 2));
        Assert.False(A350OisSecrets.IsWithheld(push, 7));                // no such item
        Assert.Equal("<hidden, 14 chars>",
            A350OisSecrets.Printable(push["items.0.text"], push["items.0.value"], A350OisSecrets.IsWithheld(push, 0)));
        Assert.Equal("20", A350OisSecrets.Printable(push["items.2.text"], push["items.2.value"], A350OisSecrets.IsWithheld(push, 2)));
    }

    // The tools' pattern is the agent's own: one list of credential words, never two that drift apart.
    [Fact]
    public void The_pattern_is_the_ois_agents_secret_label()
    {
        string agent = File.ReadAllText(Path.Combine(ClaudeContextBudgetTests.RepoRoot(), "MSFSBlindAssist", "Resources",
            "coherent-a350-ois-agent.js"));
        Assert.Contains("A.SECRET_LABEL = /" + A350OisSecrets.LabelPattern + "/i;", agent);
    }
}
