using System;
using MSFSBlindAssist.Aircraft.G1000.Window;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// What each key does to a line, one row for every cell of the design's Enter table and key table
/// (approved by the owner on 2026-12-29).
/// </summary>
public class G1000KeysTests
{
    private static G1000Line Line(G1000Kind kind, string state = "", bool dim = false) => new(7, kind, "Line", dim, false, state);

    private static G1000Action Enter(G1000Kind kind, string typed, string state = "") => G1000Keys.Enter(Line(kind, state), typed, "PFD");

    private const string TypeFirst = "Type the entry first";

    [Theory]
    // Setting with choices
    [InlineData(G1000Kind.Combo, "", "", G1000Do.Act, "open", "", false)]
    [InlineData(G1000Kind.Combo, "", "Fahrenheit", G1000Do.Pick, "", "Fahrenheit", false)]
    // Waypoint or text box
    [InlineData(G1000Kind.Edit, "", "", G1000Do.Say, "", TypeFirst, false)]
    [InlineData(G1000Kind.Edit, "", "mtl ", G1000Do.TypeWaypoint, "", "MTL", false)]
    // Number, and the timer and ADF digits
    [InlineData(G1000Kind.Number, "", "", G1000Do.Say, "", TypeFirst, false)]
    [InlineData(G1000Kind.Number, "", " 4500", G1000Do.Act, "number", "4500", false)]
    [InlineData(G1000Kind.Digits, "", "", G1000Do.Say, "", TypeFirst, false)]
    [InlineData(G1000Kind.Digits, "", "5:00", G1000Do.Act, "digits", "5:00", false)]
    [InlineData(G1000Kind.Digits, "", "412,5", G1000Do.Act, "digits", "412.5", false)]
    // Value that can only be stepped
    [InlineData(G1000Kind.Spin, "", "", G1000Do.Say, "", "Use plus and minus", true)]
    [InlineData(G1000Kind.Spin, "", "5", G1000Do.Say, "", "Use plus and minus", true)]
    // List entry: chosen in a list of choices, selected on a page
    [InlineData(G1000Kind.Item, "pick", "", G1000Do.Act, "ent", "", true)]
    [InlineData(G1000Kind.Item, "", "", G1000Do.Act, "focus", "", true)]
    [InlineData(G1000Kind.Item, "", "MTL", G1000Do.Act, "focus", "", true)]
    // Button, menu entry, dialog answer
    [InlineData(G1000Kind.Button, "", "", G1000Do.Act, "ent", "", true)]
    [InlineData(G1000Kind.Button, "", "MTL", G1000Do.Act, "ent", "", true)]
    [InlineData(G1000Kind.Menu, "", "", G1000Do.Act, "ent", "", true)]
    [InlineData(G1000Kind.Accept, "", "", G1000Do.Accept, "", "", true)]
    // Flight plan leg
    [InlineData(G1000Kind.Leg, "", "", G1000Do.Act, "ent", "", false)]
    [InlineData(G1000Kind.Leg, "", "MTL", G1000Do.OpenThenType, "", "MTL", false)]
    [InlineData(G1000Kind.Leg, "", "/5000", G1000Do.Act, "altitude", "5000", false)]
    [InlineData(G1000Kind.Leg, "", "/", G1000Do.Act, "altclr", "", false)]
    // The line that sets a runway
    [InlineData(G1000Kind.Leg, "runway", "", G1000Do.Act, "open", "", false)]
    [InlineData(G1000Kind.Leg, "runway", "21l", G1000Do.OpenThenType, "", "21L", false)]
    // Blank row
    [InlineData(G1000Kind.Blank, "", "", G1000Do.Say, "", TypeFirst, false)]
    [InlineData(G1000Kind.Blank, "", "KPDK", G1000Do.OpenThenType, "", "KPDK", false)]
    // Headings, and text with nothing to act on
    [InlineData(G1000Kind.Text, "", "", G1000Do.Say, "", "Nothing to press on this line", true)]
    [InlineData(G1000Kind.Text, "", "MTL", G1000Do.Say, "", "Nothing to press on this line", true)]
    [InlineData(G1000Kind.Text, "radio", "", G1000Do.Say, "", "The radios are tuned on the PFD", true)]
    [InlineData(G1000Kind.Text, "radio", "118.7", G1000Do.Say, "", "The radios are tuned on the PFD", true)]
    // The PFD's radios, altimeter and transponder
    [InlineData(G1000Kind.RadioStandby, "", "", G1000Do.MoveTuningBox, "", "", true)]
    [InlineData(G1000Kind.RadioStandby, "tuning", "118.7", G1000Do.SetRadio, "", "118.7", false)]
    [InlineData(G1000Kind.RadioActive, "", "", G1000Do.SwapRadio, "", "", true)]
    [InlineData(G1000Kind.RadioActive, "", "118.7", G1000Do.SwapRadio, "", "", true)]
    [InlineData(G1000Kind.Baro, "", "", G1000Do.Say, "", TypeFirst, false)]
    [InlineData(G1000Kind.Baro, "", "1013", G1000Do.SetBaro, "", "1013", false)]
    [InlineData(G1000Kind.Xpdr, "", "", G1000Do.Say, "", TypeFirst, false)]
    [InlineData(G1000Kind.Xpdr, "", "7000", G1000Do.SetXpdr, "", "7000", false)]
    // Checklist item
    [InlineData(G1000Kind.Check, "not checked", "", G1000Do.Act, "ent", "", true)]
    [InlineData(G1000Kind.Check, "checked", "x", G1000Do.Act, "ent", "", true)]
    public void Enter_does_what_the_table_says(G1000Kind kind, string state, string typed, G1000Do did, string verb, string text, bool keeps) =>
        Assert.Equal(new G1000Action(did, verb, text, keeps), Enter(kind, typed, state));

    [Fact]
    public void Nothing_reaches_a_dimmed_line_whatever_it_is()
    {
        foreach (var kind in Enum.GetValues<G1000Kind>())
        {
            var dimmed = Line(kind, dim: true);
            Assert.Equal(new G1000Action(G1000Do.Say, "", "Unavailable", true), G1000Keys.Enter(dimmed, "MTL", "MFD"));
            Assert.Equal("Unavailable", G1000Keys.Delete(dimmed).Text);
            Assert.Equal("Unavailable", G1000Keys.Step(dimmed, up: true).Text);
        }
    }

    [Theory]
    [InlineData(G1000Kind.Edit, "TOOLONG1")]     // never cut short in silence
    [InlineData(G1000Kind.Blank, "TOOLONG1")]
    [InlineData(G1000Kind.Edit, "--")]
    [InlineData(G1000Kind.Blank, "/5000")]       // an altitude is no waypoint
    [InlineData(G1000Kind.Leg, "/FL90")]
    [InlineData(G1000Kind.Leg, "/123456")]
    public void An_entry_the_line_cannot_take_is_refused_aloud_and_kept(G1000Kind kind, string typed)
    {
        var a = Enter(kind, typed);
        Assert.Equal((G1000Do.Say, true), (a.Do, a.KeepsText));
        Assert.NotEmpty(a.Text);
    }

    [Theory]
    [InlineData(G1000Kind.Leg, G1000Do.Act, "clr", "")]
    [InlineData(G1000Kind.Edit, G1000Do.Act, "empty", "")]
    [InlineData(G1000Kind.Combo, G1000Do.Say, "", "Cannot be cleared")]
    [InlineData(G1000Kind.Number, G1000Do.Say, "", "Cannot be cleared")]
    [InlineData(G1000Kind.Button, G1000Do.Say, "", "Cannot be cleared")]
    [InlineData(G1000Kind.Text, G1000Do.Say, "", "Cannot be cleared")]
    public void Delete_clears_a_leg_and_a_text_box_alone(G1000Kind kind, G1000Do did, string verb, string text)
    {
        var a = G1000Keys.Delete(Line(kind));
        Assert.Equal((did, verb, text), (a.Do, a.Verb, a.Text));
    }

    [Fact]
    public void Plus_and_minus_step_only_a_stepped_value()
    {
        var up = G1000Keys.Step(Line(G1000Kind.Spin), up: true);
        var down = G1000Keys.Step(Line(G1000Kind.Spin), up: false);
        Assert.Equal((G1000Do.Act, "inc", G1000Do.Act, "dec"), (up.Do, up.Verb, down.Do, down.Verb));
        Assert.Equal(G1000Do.Say, G1000Keys.Step(Line(G1000Kind.Number), up: true).Do);
    }

    [Fact]
    public void Backspace_clears_the_scratchpad_then_the_window_and_never_a_page()
    {
        static G1000Screen Screen(bool over) => new("MFD", over ? "MessageDialog" : "FPLPage", "FPLPage", "", over, false, false, "",
            Array.Empty<G1000Line>(), Array.Empty<G1000Softkey>(), Array.Empty<G1000Line>());
        Assert.Equal(G1000Do.ClearScratchpad, G1000Keys.Backspace(Screen(true), "MTL").Do);
        Assert.Equal(G1000Do.Back, G1000Keys.Backspace(Screen(true), "").Do);
        Assert.Equal(new G1000Action(G1000Do.Say, "", "Nothing to go back from", true), G1000Keys.Backspace(Screen(false), ""));
    }
}
