using MSFSBlindAssist.Forms.FBWA380;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// The sim tablet's reader answers each set ([STAB-18]): taken, taken with the value a slider landed on, or refused. The client passes it
/// to the window, which says a refusal and holds its confirmation until the answer. Every other tablet's window sends and says what it
/// always did.
/// </summary>
public class SimTabletSetAnswerTests
{
    private static List<EFBStateUpdateEventArgs> Pushes(CoherentPmdgEfbClient client, Action body)
    {
        var got = new List<EFBStateUpdateEventArgs>();
        client.StateUpdated += (_, e) => got.Add(e);
        body();
        return got;
    }

    private static CoherentPmdgEfbClient Client(Func<CoherentPmdgEfbClient> make)
    {
        var saved = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(null);   // raises its pushes at once, with no window's thread to post to
        try { return make(); }
        finally { SynchronizationContext.SetSynchronizationContext(saved); }
    }

    private static Dictionary<string, string> Set(string? ticket) =>
        FbwEfbForm.SetPayload("5", "130", "text", secret: false, itemKey: null, ticket);

    [Theory]
    [InlineData("set", "taken", null)]
    [InlineData("set:130 %", "taken", "130 %")]
    [InlineData("refused", "refused", null)]
    [InlineData("unsure", "unknown", null)]    // the page had not followed yet
    [InlineData("", "unknown", null)]          // a timeout, a lost socket
    [InlineData("False", "unknown", null)]     // the reader is not in the page
    public void ASetsAnswer_ComesBackToTheWindow_ByItsTicket(string answer, string outcome, string? landed)
    {
        using var client = Client(CoherentPmdgEfbClient.ForSimTablet);
        var push = Assert.Single(Pushes(client, () => client.TakeSetAnswer(Set("p1"), answer)));
        Assert.Equal(CoherentPmdgEfbClient.SetAnswerType, push.Type);
        Assert.Equal("p1", push.Data["ticket"]);
        Assert.Equal(outcome, push.Data["outcome"]);
        Assert.Equal(landed, push.Data.GetValueOrDefault("landed"));
    }

    // Checked against each agent: the PMDG's, the MD-11's, the A350's three and the toolbar panels' answer a set otherwise.
    [Fact]
    public void OnlyTheSimTablet_IsAskedForAnAnswer()
    {
        using var tablet = Client(CoherentPmdgEfbClient.ForSimTablet);
        Assert.True(tablet.AnswersSets);
        Assert.Contains(".answerSet(5,\"130\",", tablet.BuildCommandExpression("set_element_value", Set("p1")));
        foreach (var make in new Func<CoherentPmdgEfbClient>[]
                 {
                     () => CoherentPmdgEfbClient.ForPmdg("CPT"), CoherentPmdgEfbClient.ForMd11, () => CoherentPmdgEfbClient.ForA350Ois(false),
                     () => CoherentPmdgEfbClient.ForA350Efb(false), CoherentPmdgEfbClient.ForA350Fap, () => CoherentPmdgEfbClient.ForSimPanel(3),
                 })
        {
            using var other = Client(make);
            Assert.False(other.AnswersSets);
            Assert.Contains(".setValue(5,\"130\")", other.BuildCommandExpression("set_element_value", Set(null)));
            Assert.Empty(Pushes(other, () => { other.TakeSetAnswer(Set("p1"), "refused"); other.TakeCommandAnswer("set_element_value", "False"); }));
        }
        Assert.False(Set(null).ContainsKey("ticket"));
    }

    [Theory]
    // list mode: "Set ... to ..." with the value reached, only once taken
    [InlineData("taken", "130", "130 %", "Set Haze (slider) to 130 %")]
    [InlineData("taken", "+5", "105 %", "Set Haze (slider) to 105 %")]
    [InlineData("taken", "130", null, "Set Haze (slider) to 130")]
    [InlineData("refused", "130", null, "Haze (slider) was not changed.")]
    [InlineData("unknown", "130", null, "The in-sim tablet did not answer. Haze (slider) may not have changed.")]
    // the browser view: the value reached alone; nothing for a set with none, as the screen reader says the rest
    [InlineData("taken", null, "105 %", "Haze (slider): 105 %")]
    [InlineData("taken", null, null, null)]
    [InlineData("refused", null, null, "Haze (slider) was not changed.")]
    public void WhatIsSaidOfAnAnswer(string outcome, string? typed, string? landed, string? said) =>
        Assert.Equal(said, FbwEfbForm.SetAnswerSaid("In-sim tablet", "Haze (slider)", "text", outcome, typed, landed, quiet: false));

    [Fact]
    public void AnArrowKeySlider_IsNotRepeated_AndAPasswordIsNeverQuoted()
    {
        Assert.Null(FbwEfbForm.SetAnswerSaid("In-sim tablet", "Exposure", "range", "taken", null, "40", quiet: false));
        Assert.Null(FbwEfbForm.SetAnswerSaid("In-sim tablet", "Beacon", "checkbox", "taken", null, null, quiet: false));
        Assert.Equal("Password was not changed.", FbwEfbForm.SetAnswerSaid("In-sim tablet", "Password, 7 characters", "text", "refused", "MADEUP7", null, quiet: true));
        Assert.Equal("Set, hidden, 7 characters", FbwEfbForm.SetAnswerSaid("In-sim tablet", "Password", "text", "taken", "MADEUP7", null, quiet: true));
    }

    [Fact]
    public void ThePageIsAskedForTickets_OnlyWhereSetsAreAnswered()
    {
        var none = new List<FbwEfbForm.EFBElement>();
        Assert.Contains("\"answers\":true", FbwEfbForm.RenderJson("P", none, false, answers: true));
        Assert.DoesNotContain("answers", FbwEfbForm.RenderJson("P", none, false));
    }
}
