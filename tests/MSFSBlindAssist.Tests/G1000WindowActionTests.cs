using System.Globalization;
using System.Windows.Forms;
using MSFSBlindAssist.Aircraft.G1000.Window;
using Xunit;
using static MSFSBlindAssist.Tests.G1000WindowRig;

namespace MSFSBlindAssist.Tests;

/// <summary>What Enter and the other keys come to: what is sent to the display, what is said, and what happens to the typed text.</summary>
public class G1000WindowActionTests
{
    private const string DidNotGo = "The G1000 did not go to that line", NoAnswer = "The display did not answer";

    private static readonly G1000Screen Setup = Page("SystemSetupPage", "Aux - System Setup 1",
        L(1, G1000Kind.Combo, "Temperature: Celsius"), L(2, G1000Kind.Number, "Minimum Length: 3000FT"), L(3, G1000Kind.Spin, "Trim Speed: 1.0"));

    private static readonly G1000Screen Plan = Page("FPLPage", "FPL - Active Flight Plan",
        L(9, G1000Kind.Leg, "RW21L, blank", "runway"), L(10, G1000Kind.Leg, "MTL, 127°, 91.7 NM"), L(11, G1000Kind.Leg, "AHN, 064°, 52.3 NM"),
        L(12, G1000Kind.Blank, "Enroute, blank row"));

    private static G1000Screen Info(string typed, params G1000Line[] more) =>
        Over(Plan, "WptInfo", "Waypoint Information", new[] { L(40, G1000Kind.Edit, "Waypoint: " + typed) }.Concat(more).ToArray());

    private static readonly G1000Line AcceptLine = L(0, G1000Kind.Accept, "Accept");

    private static readonly G1000Screen Pfd = new("PFD", "", "", "", false, false, false, "",
        new[] { L(0, G1000Kind.Text, "Navigation source: GPS"), L(0, G1000Kind.Baro, "Altimeter setting: 29.92 IN"), L(0, G1000Kind.Xpdr, "Transponder: code 1 2 0 0, on") },
        Soft("", "Tmr/Ref", "CDI"), new[]
        {
            L(0, G1000Kind.RadioActive, "COM 1 active 127.850"), L(0, G1000Kind.RadioStandby, "COM 1 standby 124.850", "tuning"),
            L(0, G1000Kind.RadioStandby, "COM 2 standby 121.500"), L(0, G1000Kind.RadioStandby, "NAV 1 standby 110.30")
        });

    private static G1000WindowRig Rig(G1000Screen screen, string startsWith, bool connected = true)
    {
        var rig = new G1000WindowRig(screen, screen.Side, connected);
        rig.Drew("a");
        if (startsWith.Length > 0) rig.SelectIn(screen.Lines.Any(l => l.Text.StartsWith(startsWith, StringComparison.Ordinal)) ? rig.List : rig.Window.ExtraList, startsWith);
        rig.Speech.All.Clear();
        rig.Owner.Clear();
        return rig;
    }

    private static G1000Screen With(G1000Screen s, int id, string text, string? state = null) =>
        s with { Lines = s.Lines.Select(l => l.Id == id ? l with { Text = text, State = state ?? l.State } : l).ToArray() };

    // ---- one act

    [Fact]
    public void AfterAnActTheLinesNewTextIsSpokenOnce()
    {
        using var rig = Rig(Setup, "Minimum");
        rig.OnAct = (_, _, _) => { rig.Screen = With(Setup, 2, "Minimum Length: 4500FT"); return ""; };
        rig.Enter("4500");
        Assert.Equal(new[] { "2 number 4500" }, rig.Acts);
        Assert.Equal(new[] { "Minimum Length: 4500FT" }, rig.Speech.All);
        Assert.Equal("", rig.Window.Scratchpad.Text);
        rig.Drew("b");
        Assert.Single(rig.Speech.All);
    }

    [Fact]
    public void AnActThatChangesNothingSaysNoChange()
    {
        using var rig = Rig(Setup, "Trim");
        rig.Type('+');
        Assert.Equal(new[] { "3 inc" }, rig.Acts);
        Assert.Equal(new[] { "no change" }, rig.Speech.All);
    }

    [Fact]
    public void TheEqualsKeyStepsUpAndShiftWithPlusDoesNot()
    {
        using var rig = Rig(Setup, "Trim");
        foreach (char key in "=+-") rig.Type(key);   // '+' without Shift is the number pad's
        Assert.Equal(new[] { "3 inc", "3 inc", "3 dec" }, rig.Acts);
        rig.Window.ShiftDown = () => true;
        rig.Type('+');
        Assert.Equal(3, rig.Acts.Count);
    }

    /// <summary>The press itself puts the G1000's cursor on the line; only what comes after it is the answer.</summary>
    [Fact]
    public void TheCursorArrivingOnTheLineIsNotYetTheAnswer()
    {
        using var rig = Rig(Setup, "Trim");
        G1000Screen Now(string text) => Setup with { Cursor = true, Lines = Setup.Lines.Select(l => l.Id == 3 ? l with { Text = text, Current = true } : l).ToArray() };
        rig.OnAct = (_, _, _) => { rig.Screen = Now("Trim Speed: 1.0"); return ""; };
        int waits = 0;
        rig.Window.Wait = _ => { if (++waits == 4) rig.Screen = Now("Trim Speed: 1.1"); return Task.CompletedTask; };
        rig.Type('+');
        Assert.Equal(new[] { "Trim Speed: 1.1" }, rig.Speech.All);
    }

    [Fact]
    public void TextTypedWhileAnEntryRunsIsNotErased()
    {
        using var rig = Rig(Setup, "Minimum");
        rig.OnAct = (_, _, _) => { rig.Window.Scratchpad.Text = "AHN"; rig.Screen = With(Setup, 2, "Minimum Length: 4500FT"); return ""; };
        rig.Enter("4500");
        Assert.Equal("AHN", rig.Window.Scratchpad.Text);
    }

    [Fact]
    public void AButtonThatChangesAnotherLineSaysThatLine()
    {
        var page = Page("P", "T", L(1, G1000Kind.Button, "Default"), L(2, G1000Kind.Spin, "Vx: 60"), L(0, G1000Kind.Text, "RPM: 700"));
        using var rig = Rig(page, "Default");
        rig.OnAct = (_, _, _) => { rig.Screen = With(page, 2, "Vx: 66") with { }; return ""; };
        rig.Enter();
        Assert.Equal(new[] { "Vx: 66" }, rig.Speech.All);
    }

    /// <summary>ENT on an airport's frequency loads it into the standby of the radio with the tuning box (measured live). The
    /// window says that radio, and tells the aircraft so its own call-out does not repeat it.</summary>
    [Theory]
    [InlineData("MFD", "COM 1 active 127.850, standby 124.850, tuning", "COM 1 active 127.850, standby 120.900, tuning", "COM 1 standby 120.900", "mark DA40_RADIO_COM1_SET")]
    [InlineData("PFD", "NAV 2 standby 110.50", "NAV 2 standby 109.10", "NAV 2 standby 109.10", "mark DA40_RADIO_NAV2_SET")]
    public void AFrequencyLoadedFromAPageIsSaid(string side, string before, string after, string said, string marked)
    {
        G1000Screen With(string radio) => Page("NearestAirports", "NRST", L(1, G1000Kind.Button, "TOWER, 120.900")) with
        {
            Side = side, Extra = new[] { L(0, side == "PFD" ? G1000Kind.RadioStandby : G1000Kind.Text, radio, side == "PFD" ? "" : "radio") }
        };
        using var rig = Rig(With(before), "TOWER");
        rig.OnAct = (_, _, _) => { rig.Screen = With(after); return ""; };
        rig.Enter();
        Assert.Equal(new[] { said }, rig.Speech.All);
        Assert.Equal(new[] { marked }, rig.Owner);
    }

    [Fact]
    public void AWindowThatOpensSaysItsQuestionAndNothingElse()
    {
        using var rig = Rig(Plan, "AHN");
        rig.OnAct = (_, _, _) => { rig.Screen = Over(Plan, "MessageDialog", "", L(20, G1000Kind.Button, "OK")) with { Question = "Remove AHN?" }; return ""; };
        rig.Press(Keys.Delete);
        Assert.Equal(new[] { "11 clr" }, rig.Acts);
        Assert.Equal(new[] { "Remove AHN?" }, rig.Speech.All);
    }

    /// <summary>Delete on a heading removes the whole departure, arrival, approach or airway, and the G1000 asks first.</summary>
    [Fact]
    public void DeleteOnAHeadingAsksToRemoveItAllAndAPlainHeadingCannotBeCleared()
    {
        var plan = Page("FPLPage", "FPL", L(5, G1000Kind.Text, "Airway - V222.MTL", "heading"), L(6, G1000Kind.Text, "Enroute", "heading"), L(10, G1000Kind.Leg, "MTL, 127°"));
        using var rig = Rig(plan, "Airway");
        Assert.Equal("Airway - V222.MTL, heading", rig.Row);
        rig.OnAct = (id, _, _) =>
        {
            if (id == 5) rig.Screen = Over(plan, "MessageDialog", "", L(20, G1000Kind.Button, "OK")) with { Question = "Remove V222 from flight plan?" };
            return "";
        };
        rig.Press(Keys.Delete);
        Assert.Equal(new[] { "Remove V222 from flight plan?" }, rig.Speech.All);

        rig.Screen = plan;
        rig.Drew("b");
        rig.Speech.All.Clear();
        rig.Select("Enroute");
        rig.Press(Keys.Delete);
        rig.Enter();
        Assert.Equal(new[] { "5 clr", "6 clr" }, rig.Acts);
        Assert.Equal(new[] { "Cannot be cleared", "Nothing to press on this line" }, rig.Speech.All);
    }

    [Fact]
    public void ATickSaysTheItemAndItsState()
    {
        var page = Page("Da40NgChecklistPage", "EIS - Checklist", L(1, G1000Kind.Combo, "Checklist: BEFORE START"), L(2, G1000Kind.Check, "Fuel pumps, ON", "not checked"));
        using var rig = Rig(page, "Fuel");
        rig.OnAct = (_, _, _) => { rig.Screen = With(page, 2, "Fuel pumps, ON", "checked"); return ""; };
        rig.Enter();
        Assert.Equal(new[] { "Fuel pumps, ON, checked" }, rig.Speech.All);
        Assert.StartsWith("Fuel pumps", rig.Row);
    }

    /// <summary>The emergency groups are the first, so the list of groups starts at its top and not at the current group, which is
    /// "selected" further down; a group's checklists start at the current one. Each says what to choose, and closes in the usual words.</summary>
    [Fact]
    public void TheChecklistListsSayWhatToChooseAndTheGroupsStartAtTheTop()
    {
        var page = Page("Da40NgChecklistPage", "Checklist", L(1, G1000Kind.Combo, "Checklist group: NORMAL"), L(2, G1000Kind.Combo, "Checklist: LEGEND"));
        var groups = Over(page, "Da40NgChecklistCategorySelectionPopup", "Checklist groups", L(10, G1000Kind.Item, "EMERGENCY Procedures ENGINE", "pick"),
            L(11, G1000Kind.Item, "NORMAL", "pick", cur: true)) with { Opening = "Choose a checklist group" };
        var lists = Over(page, "Da40NgChecklistSelectionPopup", "Checklists", L(20, G1000Kind.Item, "ENGINE FAILURE", "pick"),
            L(21, G1000Kind.Item, "RESTART", "pick", cur: true)) with { Opening = "Choose a checklist, EMERGENCY Procedures ENGINE" };
        using var rig = Rig(page, "Checklist group");
        rig.OnAct = (id, verb, _) => { rig.Screen = verb == "back" ? page : id == 1 ? groups : lists; return ""; };
        rig.Enter();
        Assert.Equal("EMERGENCY Procedures ENGINE, list item", rig.Row);
        rig.Enter();
        Assert.Equal("RESTART, list item, selected", rig.Row);
        rig.Press(Keys.Back);
        Assert.Equal(new[] { "1 open", "10 ent", "0 back Da40NgChecklistSelectionPopup" }, rig.Acts);
        Assert.Equal(new[] { "Choose a checklist group", "Choose a checklist, EMERGENCY Procedures ENGINE", "Checklists page closed" }, rig.Speech.All);
    }

    /// <summary>A checklist's own heading reads "heading" and stands for no control, so Delete sends nothing for it.</summary>
    [Fact]
    public void AChecklistHeadingCannotBeCleared()
    {
        using var rig = Rig(Page("Da40NgChecklistPage", "Checklist", L(0, G1000Kind.Text, "RESTART", "heading")), "RESTART");
        Assert.Equal("RESTART, heading", rig.Row);
        rig.Press(Keys.Delete);
        Assert.Empty(rig.Acts);
        Assert.Equal(new[] { "Cannot be cleared" }, rig.Speech.All);
    }

    [Fact]
    public void TheNextChecklistIsNamedAndThePilotStartsAtItsTop()
    {
        G1000Screen List(string name, int first) => Page("Da40NgChecklistPage", "EIS - Checklist", L(1, G1000Kind.Combo, "Checklist: " + name),
            L(first, G1000Kind.Check, "a", "not checked"), L(first + 1, G1000Kind.Check, "b", "not checked"), L(5, G1000Kind.Button, "Go to Next Checklist?"));
        using var rig = Rig(List("BEFORE START", 100), "Go to");
        rig.OnAct = (_, _, _) => { rig.Screen = List("AFTER START", 200); return ""; };
        rig.Enter();
        Assert.Equal(new[] { "Checklist: AFTER START" }, rig.Speech.All);
        Assert.StartsWith("Checklist: AFTER START", rig.Row);
    }

    [Fact]
    public void EnterOnACatalogFlightSelectsItAndSaysSo()
    {
        var page = Page("FlightPlanCatalog", "Catalog", L(1, G1000Kind.Item, "1, EGNX to EGHI"), L(2, G1000Kind.Item, "2, KPDK to KCHA"));
        using var rig = Rig(page, "2,");
        rig.OnAct = (_, _, _) => { rig.Screen = page with { Lines = new[] { page.Lines[0], page.Lines[1] with { Current = true } } }; return ""; };
        rig.Enter("MTL");
        Assert.Equal(new[] { "2 focus" }, rig.Acts);
        Assert.Equal(new[] { "2, KPDK to KCHA, selected" }, rig.Speech.All);
        Assert.Equal("MTL", rig.Window.Scratchpad.Text);
    }

    [Theory]
    [InlineData("missed", DidNotGo)]
    [InlineData("gone", DidNotGo)]
    [InlineData("dimmed", "Unavailable")]
    [InlineData("badtext", "99999999 does not fit this line")]
    [InlineData("dead", NoAnswer)]
    public void ARefusedActSaysWhyKeepsTheTextAndRefreshes(string why, string said)
    {
        using var rig = Rig(Setup, "Minimum");
        rig.OnAct = (_, _, _) => { rig.Screen = With(Setup, 1, "Temperature: Fahrenheit"); return why; };
        rig.Enter("99999999");
        Assert.Equal(new[] { said }, rig.Speech.All);
        Assert.Equal("99999999", rig.Window.Scratchpad.Text);
        Assert.StartsWith("Temperature: Fahrenheit", (string)rig.List.Items[0]!);
    }

    // ---- waypoints

    /// <summary>The display as the G1000 answers a waypoint typed on a leg.</summary>
    private static void ScriptWaypoint(G1000WindowRig rig, string found)
    {
        rig.OnAct = (_, verb, text) =>
        {
            if (verb == "open") rig.Screen = Info("blank");
            if (verb == "type") { rig.Typed = text + found; rig.Screen = Info(text, L(0, G1000Kind.Text, "Bearing: 127°"), AcceptLine); }
            return "";
        };
    }

    [Fact]
    public void AWaypointTypedOnALegIsNamedAndWaitsOnAccept()
    {
        using var rig = Rig(Plan, "MTL");
        ScriptWaypoint(rig, ", MONTELIMAR ANCONE");
        rig.Enter("mtl");
        Assert.Equal(new[] { "10 open", "40 type MTL" }, rig.Acts);
        Assert.Equal(new[] { "MTL, MONTELIMAR ANCONE" }, rig.Speech.All);
        Assert.Equal("Accept, button", rig.Row);
        Assert.Equal("", rig.Window.Scratchpad.Text);
    }

    [Fact]
    public void AWaypointNobodyKnowsKeepsTheTextAndDoesNotGoToAccept()
    {
        using var rig = Rig(Plan, "Enroute");
        ScriptWaypoint(rig, ", no match");
        rig.Enter("QQQQ");
        Assert.Equal(new[] { "QQQQ, no match. Waypoint Information page open" }, rig.Speech.All);
        Assert.Equal("Waypoint: QQQQ, edit", rig.Row);
        Assert.Equal("QQQQ", rig.Window.Scratchpad.Text);
    }

    [Fact]
    public void AnEntryBoxAlreadyOpenIsTypedIntoDirectly()
    {
        using var rig = Rig(Info("blank"), "Waypoint");
        ScriptWaypoint(rig, ", ATHENS");
        rig.Enter("AHN");
        Assert.Equal(new[] { "40 type AHN" }, rig.Acts);
        Assert.Equal("Accept, button", rig.Row);
    }

    [Fact]
    public void AcceptOpensTheDuplicatesAtTheirFirstLineAndPickingGoesBackToTheLeg()
    {
        using var rig = Rig(Plan, "AHN");
        ScriptWaypoint(rig, ", MONTELIMAR");
        rig.Enter("MTL");
        var twins = Over(Plan, "WptDup", "Duplicate Waypoints", L(50, G1000Kind.Item, "MTL, FRANCE", "pick"), L(51, G1000Kind.Item, "MTL, INDIA", "pick"));
        rig.Speech.All.Clear();
        rig.Acts.Clear();
        rig.OnAct = (_, _, _) => { rig.Screen = twins; return ""; };
        rig.Enter();
        Assert.Equal(new[] { "0 accept WptInfo" }, rig.Acts);
        Assert.Equal(new[] { "Duplicate Waypoints page open" }, rig.Speech.All);
        Assert.Equal("MTL, FRANCE, list item", rig.Row);
        rig.OnAct = (_, _, _) => { rig.Screen = Plan; return ""; };
        rig.Enter();
        Assert.Equal("50 ent", rig.Acts.Last());
        Assert.StartsWith("AHN", rig.Row);
        Assert.Single(rig.Speech.All);
    }

    [Fact]
    public void AConnectionLostInTheMiddleOfAnEntryIsSaidAndTheTextKept()
    {
        using var rig = Rig(Plan, "MTL");
        rig.OnAct = (_, verb, _) => { if (verb == "open") rig.Screen = Info("blank"); else rig.Dead = true; return ""; };
        rig.Enter("AHN");
        Assert.Equal(new[] { "The display did not answer. Waypoint Information page open" }, rig.Speech.All);
        Assert.Equal("AHN", rig.Window.Scratchpad.Text);
        Assert.Equal(new[] { "10 open", "40 type AHN" }, rig.Acts);

        rig.Speech.All.Clear();
        rig.Enter("AHN");
        Assert.Equal(new[] { NoAnswer }, rig.Speech.All);
        Assert.Equal("AHN", rig.Window.Scratchpad.Text);
    }

    [Fact]
    public void ALegThatOpensNothingSaysSoAndKeepsTheText()
    {
        using var rig = Rig(Plan, "MTL");
        rig.Enter("AHN");
        Assert.Equal(new[] { "10 open" }, rig.Acts);
        Assert.Equal(new[] { "The entry window did not open" }, rig.Speech.All);
        Assert.Equal("AHN", rig.Window.Scratchpad.Text);
    }

    // ---- choices

    private static void ScriptList(G1000WindowRig rig, G1000Screen page, params string[] choices)
    {
        rig.OnAct = (id, verb, _) =>
        {
            if (verb == "open") rig.Screen = Over(page, "ContextMenuDialog", "", choices.Select((c, i) => L(30 + i, G1000Kind.Item, c, "pick", cur: i == 0)).ToArray());
            else if (verb == "ent") rig.Screen = With(page, page.Lines.First(l => l.Kind == G1000Kind.Combo).Id, "Temperature: " + choices[id - 30]);
            else rig.Screen = page;
            return "";
        };
    }

    [Theory]
    [InlineData("fahrenheit")]
    [InlineData(" Fahrenheit ")]
    public void AChoiceIsPickedByNameIgnoringCaseAndTheUnitInBrackets(string typed)
    {
        using var rig = Rig(Setup, "Temperature");
        ScriptList(rig, Setup, "Celsius (°C)", "Fahrenheit (°F)");
        rig.Enter(typed);
        Assert.Equal(new[] { "1 open", "31 ent" }, rig.Acts);
        Assert.Equal(new[] { "Temperature: Fahrenheit (°F)" }, rig.Speech.All);
        Assert.Equal("", rig.Window.Scratchpad.Text);
        Assert.Equal(0, rig.List.SelectedIndex);
    }

    /// <summary>Picking an approach opens the list of its transitions in the place of its own list (measured live).</summary>
    [Fact]
    public void AListThatFollowsAListStartsAtItsCurrentChoiceAndSaysIt()
    {
        var approaches = Over(Setup, "ContextMenuDialog", "", L(30, G1000Kind.Item, "ILS 02", "pick", cur: true), L(31, G1000Kind.Item, "ILS 20", "pick"), L(32, G1000Kind.Item, "RNAV 02", "pick"));
        using var rig = Rig(approaches, "RNAV");
        rig.OnAct = (_, _, _) =>
        {
            rig.Screen = approaches with { Lines = new[] { L(40, G1000Kind.Item, "VECTORS", "pick", cur: true), L(41, G1000Kind.Item, "DUBBS", "pick"), L(42, G1000Kind.Item, "MORRT iaf", "pick") } };
            return "";
        };
        rig.Enter();
        Assert.Equal("VECTORS, list item, selected", rig.Row);
        Assert.Equal(new[] { "VECTORS, list item, selected" }, rig.Speech.All);
    }

    [Fact]
    public void AnUnknownNameIsSaidTheListClosedAndTheTextKept()
    {
        using var rig = Rig(Setup, "Temperature");
        ScriptList(rig, Setup, "Celsius (°C)", "Fahrenheit (°F)");
        rig.Enter("Kelvin");
        Assert.Equal(new[] { "1 open", "0 back ContextMenuDialog" }, rig.Acts);
        Assert.Equal(new[] { "Kelvin is not in the list" }, rig.Speech.All);
        Assert.Equal("Kelvin", rig.Window.Scratchpad.Text);
        Assert.Equal("Temperature: Celsius, combo box, collapsed", rig.Row);
    }

    [Fact]
    public void ARunwayTypedOnTheOriginsRunwayLineIsPickedAndStopsAtAccept()
    {
        G1000Screen Box(string runway) => Over(Plan, "SetRunway", "Select Runway", L(60, G1000Kind.Combo, "Runway: " + runway), AcceptLine);
        using var rig = Rig(Plan, "RW21L");
        rig.OnAct = (id, verb, _) =>
        {
            rig.Screen = (id, verb) switch
            {
                (9, _) => Box("NONE"),
                (60, _) => Over(Plan, "ContextMenuDialog", "", L(30, G1000Kind.Item, "NONE", "pick"), L(31, G1000Kind.Item, "RW03R", "pick"), L(32, G1000Kind.Item, "RW21L", "pick")),
                _ => Box("RW21L")
            };
            return "";
        };
        rig.Enter("21l");
        Assert.Equal(new[] { "9 open", "60 open", "32 ent" }, rig.Acts);
        Assert.Equal(new[] { "Runway: RW21L" }, rig.Speech.All);
        Assert.Equal("Accept, button", rig.Row);
        Assert.Equal("", rig.Window.Scratchpad.Text);
    }

    // ---- going back

    [Fact]
    public void BackspaceEmptiesTheScratchpadThenClosesTheWindow()
    {
        using var rig = Rig(Plan, "MTL");
        rig.Screen = Info("blank");
        rig.Drew("b");
        rig.Speech.All.Clear();
        rig.Window.Scratchpad.Text = "X";
        rig.Press(Keys.Back);
        Assert.Equal((0, ""), (rig.Acts.Count, rig.Window.Scratchpad.Text));
        rig.OnAct = (_, _, _) => { rig.Screen = Plan; return ""; };
        rig.Press(Keys.Back);
        Assert.Equal(new[] { "0 back WptInfo" }, rig.Acts);
        Assert.StartsWith("MTL", rig.Row);
        rig.Press(Keys.Back);
        Assert.Equal(new[] { "Scratchpad cleared", "Waypoint Information page closed", "Nothing to go back from" }, rig.Speech.All);
    }

    /// <summary>Enter on a waypoint opens its Information page, a page and no window, and the G1000 has no key back from it.</summary>
    [Fact]
    public void BackspaceOnAWaypointsPageGoesBackToThatWaypointInThePlan()
    {
        var vor = Page("VorInformation", "VOR Information", L(50, G1000Kind.Edit, "VOR: MTL"));
        using var rig = Rig(Plan, "MTL");
        rig.OnAct = (_, verb, _) => { rig.Screen = verb == "goPage" ? Plan : vor; return ""; };
        rig.Enter();
        rig.Press(Keys.Back);
        Assert.Equal("goPage FPLPage", rig.Acts[^1]);
        Assert.StartsWith("MTL", rig.Row);
        Assert.Equal(new[] { "VOR Information", "FPL - Active Flight Plan" }, rig.Speech.All);

        // Used up: on the plan there is nothing to go back from, nor on that page reached another way.
        rig.Press(Keys.Back);
        rig.Screen = vor;
        rig.Drew("c");
        rig.Press(Keys.Back);
        Assert.Equal(2, rig.Speech.All.Count(s => s == "Nothing to go back from"));
        Assert.Equal(2, rig.Acts.Count);
    }

    /// <summary>From the list too: the screen reader does not read the line the pilot is back on.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AWindowThatABezelKeyClosesSaysItClosed(bool fromTheList)
    {
        using var rig = Rig(Plan, "MTL");
        rig.Screen = Info("blank");
        rig.Drew("b");
        rig.Speech.All.Clear();
        rig.OnAct = (_, _, _) => { rig.Screen = Plan; return ""; };
        rig.Window.ActiveControl = fromTheList ? rig.List : rig.Window.Scratchpad;
        rig.Press(Keys.Alt | Keys.F);
        Assert.Equal(new[] { "Waypoint Information page closed" }, rig.Speech.All);
    }

    /// <summary>A list of choices has no title of its own, so going back from one says nothing beyond the line.</summary>
    [Fact]
    public void BackspaceOutOfAListOfChoicesNamesNoPage()
    {
        using var rig = Rig(Setup, "Temperature");
        ScriptList(rig, Setup, "Celsius (°C)", "Fahrenheit (°F)");
        rig.Enter();
        rig.Speech.All.Clear();
        rig.Press(Keys.Back);
        Assert.Empty(rig.Speech.All);
        Assert.StartsWith("Temperature", rig.Row);
    }

    [Fact]
    public void AcceptOnTheStartUpScreenGoesOverSimConnect()
    {
        var start = Plan with { View = "", Page = "", Title = "Display starting up", Startup = true, Lines = new[] { L(0, G1000Kind.Text, "Press ENT to continue"), AcceptLine } };
        using var rig = Rig(start, "Accept");
        rig.Enter();
        Assert.Empty(rig.Acts);
        Assert.Equal(new[] { "1 (>H:AS1000_MFD_ENT_Push)" }, rig.Calculated);
    }

    // ---- the Navigation Map as text

    private static G1000Screen Map(int range, params (int Id, string Text)[] on) => Page("NavMapPage", "Navigation Map",
        new[] { L(0, G1000Kind.Text, FormattableString.Invariant($"Map: range {range} NM, heading up")), L(0, G1000Kind.Text, "Active leg: KLAM to SAF, 12.4 NM", "moving") }
            .Concat(on.Select(o => L(o.Id, G1000Kind.Text, o.Text, "moving"))).ToArray());

    /// <summary>The list is sorted anew all the time: the pilot stays on the aircraft or airport they are on, and nothing is said.</summary>
    [Fact]
    public void ThePilotStaysOnTheirLineOfTheMapAndNothingSpeaksByItself()
    {
        using var rig = Rig(Map(25, (-5, "1 o'clock, 3.0 NM, 500 feet above"), (-6, "1 o'clock, 4.0 NM, 500 feet above")), "1 o'clock, 4.0");
        rig.Screen = Map(25, (-6, "2 o'clock, 2.0 NM, 400 feet above"), (-7, "1 o'clock, 2.5 NM"), (-5, "1 o'clock, 3.1 NM, 500 feet above"));
        rig.Window.MapTick();
        Assert.Equal("2 o'clock, 2.0 NM, 400 feet above", rig.Row);
        rig.Screen = Map(25, (-7, "1 o'clock, 2.4 NM"));
        rig.Window.MapTick();
        Assert.Empty(rig.Speech.All);
        rig.Enter();
        Assert.Empty(rig.Acts);
        Assert.Equal(new[] { "Nothing to press on this line" }, rig.Speech.All);
    }

    /// <summary>The screen reader reads the pilot's row again whenever its words or place change, so the list stands still under them
    /// and is brought up to date by their next arrow key, on the same thing, or by F5; never in the middle of a run of arrows.</summary>
    [Fact]
    public void TheMapStandsStillUnderThePilotUntilTheirNextArrow()
    {
        using var rig = Rig(Map(25, (-8, "Airport KLAM, 6.2 NM ahead"), (-9, "Airport KSAF, 9.0 NM ahead")), "Airport KSAF");
        rig.Window.ListFocused = () => true;
        rig.Screen = Map(25, (-9, "Airport KSAF, 5.0 NM ahead"), (-8, "Airport KLAM, 7.0 NM behind"));
        rig.Window.MapTick();
        rig.Drew("b");
        rig.Window.HoldTick();
        rig.Clock = rig.Clock.AddMinutes(1);
        rig.Window.MapTick();
        Assert.Equal("Airport KSAF, 9.0 NM ahead", rig.Row);
        rig.Press(Keys.Down);
        Assert.Equal("Airport KSAF, 5.0 NM ahead", rig.Row);
        Assert.Equal(2, rig.List.SelectedIndex);

        rig.Clock = rig.Clock.AddSeconds(1);
        rig.Screen = Map(25, (-9, "Airport KSAF, 4.0 NM ahead"));
        rig.Window.MapTick();
        rig.Press(Keys.Down);
        Assert.Equal("Airport KSAF, 5.0 NM ahead", rig.Row);
        rig.Press(Keys.F5);
        Assert.Equal("Airport KSAF, 4.0 NM ahead", rig.Row);
        Assert.Empty(rig.Speech.All);

        // With another list in use, or another window in front, it keeps up by itself.
        rig.Window.ListFocused = () => false;
        rig.Clock = rig.Clock.AddMinutes(1);
        rig.Screen = Map(25, (-9, "Airport KSAF, 3.0 NM ahead"));
        rig.Window.MapTick();
        Assert.Equal("Airport KSAF, 3.0 NM ahead", rig.Row);
    }

    /// <summary>The range key answers with the range, and the waypoints the G1000 finds a moment later come with the map's own beat.</summary>
    [Fact]
    public void TheRangeKeyAnswersWithTheRangeAndTheListFollows()
    {
        using var rig = Rig(Map(25, (-8, "ABQ, 38.0 NM, 10° right")), "Map");
        rig.OnAct = (_, _, _) => { rig.Screen = Map(50); return ""; };
        rig.Press(Keys.Control | Keys.PageUp);
        Assert.Equal(new[] { "0 key RANGE_INC" }, rig.Acts);
        Assert.Equal(new[] { "Map: range 50 NM, heading up" }, rig.Speech.All);
        rig.Screen = Map(50, (-8, "ABQ, 38.0 NM, 10° right"), (-9, "FTI, 70.0 NM, 5° left"));
        rig.Window.MapTick();
        Assert.Equal(4, rig.List.Items.Count);
        Assert.Single(rig.Speech.All);
    }

    // ---- Space: the G1000's cursor on a waypoint, and its weather

    private const string Metar = "MTL 301453Z 27010KT 10SM CLR 05/M03 A3012";

    /// <summary>The METAR comes a moment after the cursor: it is waited for, read once, and queued behind the waypoint's name.</summary>
    [Fact]
    public async Task SpaceHighlightsTheWaypointAndReadsItsMetarOnce()
    {
        using var rig = Rig(Plan, "MTL");
        rig.OnWeather = () => rig.WeatherReads < 3 ? Weather("MTL") : Weather("MTL", Metar);
        Assert.True(rig.Press(Keys.Space));
        await rig.Window.WeatherRead;
        Assert.Equal(new[] { "10 focus" }, rig.Acts);
        Assert.Equal(new[] { "MTL, highlighted", Metar }, rig.Speech.All);
        Assert.Equal(new[] { "MTL, highlighted" }, rig.Speech.Interrupts);
        Assert.Equal(3, rig.WeatherReads);
        Assert.StartsWith("MTL", rig.Row);
    }

    [Theory]
    [InlineData("""{"box":true,"airport":"","metar":""}""", "No weather for MTL", 1)]
    [InlineData("""{"box":true,"airport":"KMTL","metar":""}""", "No weather report for KMTL", 10)]
    [InlineData("", NoAnswer, 10)]
    [InlineData("""{"box":false,"airport":"","metar":""}""", null, 1)]
    public async Task AWaypointWithNoWeatherSaysSoOnce(string answer, string? said, int reads)
    {
        using var rig = Rig(Plan, "MTL");
        rig.OnWeather = () => answer;
        rig.Press(Keys.Space);
        await rig.Window.WeatherRead;
        Assert.Equal(said == null ? new[] { "MTL, highlighted" } : new[] { "MTL, highlighted", said }, rig.Speech.All);
        Assert.Equal(reads, rig.WeatherReads);
    }

    [Fact]
    public async Task TheOriginHeadingIsHighlightedAndIsOtherwisePlainText()
    {
        using var rig = Rig(Plan with { Lines = Plan.Lines.Prepend(L(8, G1000Kind.Text, "Origin - KPDK")).ToArray() }, "Origin");
        rig.OnWeather = () => Weather("KPDK", "KPDK 301453Z CLR");
        rig.Press(Keys.Space);
        await rig.Window.WeatherRead;
        rig.Enter();
        rig.Press(Keys.Delete);
        rig.Press(Keys.Alt | Keys.D);
        Assert.Equal(new[] { "8 focus", "0 key DIRECTTO" }, rig.Acts);
        Assert.Equal(new[] { "Origin - KPDK, highlighted", "KPDK 301453Z CLR", "Nothing to press on this line", "Cannot be cleared", "no change" }, rig.Speech.All);
    }

    [Fact]
    public void SpaceOnALineWithNothingToHighlightSendsNothing()
    {
        using var rig = Rig(Plan, "Enroute, blank row");
        rig.Press(Keys.Space);
        Assert.Empty(rig.Acts);
        Assert.Equal(new[] { "Nothing to highlight on this line" }, rig.Speech.All);
    }

    /// <summary>Enter straight after Space waits for the cursor to get there and is then done; the METAR it overtook is not read.</summary>
    [Fact]
    public async Task EnterDuringTheMoveIsDoneAfterIt()
    {
        using var rig = Rig(Plan, "MTL");
        rig.OnWeather = () => Weather("MTL");
        rig.OnAct = (_, verb, _) => { if (verb == "ent") rig.Screen = Info("MTL"); return ""; };
        rig.Gate = new TaskCompletionSource();
        rig.Press(Keys.Space);
        rig.Enter();
        Assert.Equal(new[] { "10 focus" }, rig.Acts);
        Assert.Empty(rig.Speech.All);
        rig.Gate.SetResult();
        await rig.Window.WeatherRead;
        await rig.Window.Running;
        Assert.Equal(new[] { "10 focus", "10 ent" }, rig.Acts);
        Assert.Equal(new[] { "MTL, highlighted", "Waypoint Information page open" }, rig.Speech.All);
    }

    [Fact]
    public async Task AWaypointTheCursorDoesNotReachHasNoWeatherRead()
    {
        using var rig = Rig(Plan, "MTL");
        rig.OnAct = (_, _, _) => "missed";
        rig.Press(Keys.Space);
        await rig.Window.WeatherRead;
        Assert.Equal(0, rig.WeatherReads);
        Assert.Equal(new[] { DidNotGo }, rig.Speech.All);
    }

    [Fact]
    public void TheListSaysWhatSpaceDoesInTheWordsItSpeaks()
    {
        using var rig = Rig(Plan, "MTL");
        Assert.Contains("Space highlights a waypoint and reads its weather.", rig.List.AccessibleDescription);
    }

    // ---- softkeys

    private static void Soften(G1000WindowRig rig, int number)
    {
        rig.Window.ActiveControl = rig.Window.SoftkeyList;
        rig.Window.SoftkeyList.SelectedIndex = number - 1;
        Assert.True(rig.Press(Keys.Enter));
    }

    [Fact]
    public void ASoftkeyWithTheCursorOnFocusesTheSelectedLineFirst()
    {
        using var rig = Rig(Setup with { Cursor = true }, "Minimum");
        Soften(rig, 1);
        Assert.Equal(new[] { "2 focus" }, rig.Acts);
        Assert.Equal(new[] { "1 (>H:AS1000_MFD_SOFTKEYS_1)" }, rig.Calculated);
    }

    [Fact]
    public void ASoftkeyWithTheCursorOffFocusesNothing()
    {
        using var rig = Rig(Setup, "Minimum");
        Soften(rig, 1);
        Assert.Empty(rig.Acts);
        Assert.Single(rig.Calculated);
    }

    [Fact]
    public void ASoftkeyIsNotPressedWhenTheCursorDoesNotReachTheLine()
    {
        using var rig = Rig(Setup with { Cursor = true }, "Minimum");
        rig.OnAct = (_, _, _) => "missed";
        Soften(rig, 1);
        Assert.Empty(rig.Calculated);
        Assert.Equal(new[] { DidNotGo }, rig.Speech.All);
        rig.OnAct = (_, _, _) => "";
        Soften(rig, 1);
        Assert.Single(rig.Calculated);
    }

    [Fact]
    public void ASoftkeySaysWhatChangedAndElseItsOwnLabel()
    {
        using var rig = Rig(Pfd, "");
        rig.Window.Calculate = _ => rig.Screen = Pfd with { Lines = Pfd.Lines.Select(l => l.Text.StartsWith("Nav") ? l with { Text = "Navigation source: LOC1" } : l).ToArray() };
        Soften(rig, 3);
        Soften(rig, 3);
        Assert.Equal(new[] { "Navigation source: LOC1", "CDI" }, rig.Speech.All);
        Assert.Equal(new[] { "softkey", "softkey" }, rig.Owner);
    }

    /// <summary>The Engine page as the agent reads it: the live gauges come before the fuel calculator, whose set value alone is not "moving".</summary>
    private static G1000Screen Engine(string fuel, int tick) => Page("Da40NgEnginePage", "EIS - Engine",
        L(0, G1000Kind.Text, FormattableString.Invariant($"Oil bar: {5 + tick / 10.0}"), "moving"), L(0, G1000Kind.Text, FormattableString.Invariant($"Amps: +{20 + tick}"), "moving"),
        L(0, G1000Kind.Text, "Fuel Calculator"), L(0, G1000Kind.Text, "Gallons Remain: " + fuel), L(0, G1000Kind.Text, FormattableString.Invariant($"Gallons Used: {tick}"), "moving"))
        with { Softkeys = Soft("DEC Fuel", "INC Fuel", "RST Fuel") };

    /// <summary>The fuel keys answer with the fuel from any line of the page; one that leaves it as it was says its own name.</summary>
    [Theory]
    [InlineData("Oil bar")]
    [InlineData("Amps")]
    [InlineData("Gallons Remain")]
    public void AFuelSoftkeyAnswersWithTheFuelNeverWithAGauge(string line)
    {
        using var rig = Rig(Engine("30.8", 0), line);
        int tick = 0;
        foreach (var (key, fuel) in new[] { (1, "29.8"), (2, "30.8"), (3, "39.0"), (3, "39.0") })
        {
            rig.Window.Calculate = _ => rig.Screen = Engine(fuel, ++tick);
            Soften(rig, key);
        }
        Assert.Equal(new[] { "Gallons Remain: 29.8", "Gallons Remain: 30.8", "Gallons Remain: 39.0", "RST Fuel" }, rig.Speech.All);
    }

    [Fact]
    public void NewSoftkeysAreNamedAfterWhatChanged()
    {
        using var rig = Rig(Pfd, "");
        rig.Window.Calculate = _ => rig.Screen = Pfd with { Softkeys = Soft("Back", "", "Alerts*") };
        Soften(rig, 2);
        Assert.Equal(new[] { "Softkeys now: Back; Alerts, dimmed" }, rig.Speech.All);
        Assert.Equal("Back, softkey 1", rig.Window.SoftkeyList.Items[0]);
    }

    /// <summary>Activate on the Flight Plan Catalog: the G1000 asks, and blanks its softkeys while it does.</summary>
    [Fact]
    public void AQuestionASoftkeyOpensIsSaidAloneWithoutTheBlankedRow()
    {
        using var rig = Rig(Pfd, "");
        rig.Window.Calculate = _ => rig.Screen = Over(Pfd, "MessageDialog", "", L(20, G1000Kind.Button, "OK"))
            with { Question = "Activate SimBrief flight plan?", Softkeys = Soft("", "", "") };
        Soften(rig, 2);
        Assert.Equal(new[] { "Activate SimBrief flight plan?" }, rig.Speech.All);
        Assert.Equal("Activate SimBrief flight plan?", rig.List.Items[0]);
    }

    [Fact]
    public void ALightThatChangedIsSaidAloneNotTheWholeRow()
    {
        G1000Softkey[] Row(bool traffic, bool topo) => new G1000Softkey[] { new(1, "Traffic", false, traffic), new(2, "Topo", false, topo), new(3, "Back", false) };
        using var rig = Rig(Pfd with { Softkeys = Row(false, true) }, "");
        Assert.Equal(new[] { "Traffic, off, softkey 1", "Topo, on, softkey 2", "Back, softkey 3" }, rig.Window.SoftkeyList.Items.Cast<string>());
        rig.Window.Calculate = _ => rig.Screen = Pfd with { Softkeys = Row(true, true) };
        Soften(rig, 1);
        Assert.Equal(new[] { "Traffic, on" }, rig.Speech.All);
        Assert.Equal("Traffic, on, softkey 1", rig.Window.SoftkeyList.Items[0]);
        rig.Window.Calculate = _ => rig.Screen = Pfd with { Softkeys = Row(false, false) };
        Soften(rig, 1);
        Assert.Equal("Traffic, off; Topo, off", rig.Speech.All[^1]);
    }

    [Fact]
    public void ADimmedSoftkeyIsUnavailableAndNothingIsSentWithoutTheSim()
    {
        using var rig = Rig(Setup, "Minimum");
        Soften(rig, 3);
        Assert.Equal(new[] { "Unavailable" }, rig.Speech.All);
        using var off = Rig(Setup, "Minimum", connected: false);
        Soften(off, 1);
        Assert.Equal(new[] { "Not connected to simulator." }, off.Speech.All);
        Assert.Empty(rig.Calculated.Concat(off.Calculated));
    }

    // ---- the PFD's radios, altimeter and transponder

    [Theory]
    [InlineData("COM 1 standby", "118,7", "standby COM 1 118.7")]
    [InlineData("NAV 1 standby", "110.3", "standby NAV 1 110.3")]
    [InlineData("COM 1 active", "", "swap COM 1")]
    [InlineData("Altimeter", "1013", "baro 29.91")]
    [InlineData("Transponder", "7000", "squawk 7000")]
    public void ThePfdsOwnLinesAreSetThroughTheAircraft(string line, string typed, string sent)
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            using var rig = Rig(Pfd, line);
            rig.Enter(typed);
            Assert.Equal(new[] { sent }, rig.Owner);
            Assert.Equal("", rig.Window.Scratchpad.Text);
            Assert.Empty(rig.Acts);
        }
        finally { CultureInfo.CurrentCulture = before; }
    }

    [Theory]
    [InlineData("COM 1 standby", "200", "COM frequencies are 118.000 to 136.990")]
    [InlineData("Altimeter", "900", "Hectopascals must be between 948 and 1066")]
    [InlineData("Transponder", "7800", "A squawk is four digits from 0 to 7")]
    public void AnEntryOutOfRangeIsRefusedAndKept(string line, string typed, string said)
    {
        using var rig = Rig(Pfd, line);
        rig.Enter(typed);
        Assert.Empty(rig.Owner);
        Assert.Equal(new[] { said }, rig.Speech.All);
        Assert.Equal(typed, rig.Window.Scratchpad.Text);
    }

    /// <summary>The station a NAV radio receives is on its line, does not get in the way of a swap, and says nothing as it comes in.</summary>
    [Fact]
    public void AReceivedStationIsReadAndSwapsLikeAnyOther()
    {
        G1000Screen Nav(string active) => Pfd with { Extra = new[] { L(0, G1000Kind.RadioActive, "NAV 1 active " + active) } };
        using var rig = Rig(Nav("111.90"), "NAV 1 active");
        rig.Screen = Nav("111.90 ISPT");
        rig.Drew("b");
        Assert.Equal("NAV 1 active 111.90 ISPT, swap, button", rig.Window.ExtraList.SelectedItem);
        Assert.Empty(rig.Speech.All);
        rig.Owner.Clear();
        rig.Enter();
        Assert.Equal(new[] { "swap NAV 1" }, rig.Owner);
    }

    [Fact]
    public void ASquawkIsReadBackFromTheDisplay()
    {
        using var rig = Rig(Pfd, "Transponder");
        rig.Window.Wait = _ =>
        {
            rig.Screen = Pfd with { Lines = Pfd.Lines.Select(l => l.Kind == G1000Kind.Xpdr ? l with { Text = "Transponder: code 7 0 0 0, on" } : l).ToArray() };
            return Task.CompletedTask;
        };
        rig.Enter("7000");
        Assert.Equal(new[] { "Transponder: code 7 0 0 0, on" }, rig.Speech.All);
    }

    [Fact]
    public void TheTuningBoxIsMovedOnceAndReadBack()
    {
        using var rig = Rig(Pfd, "COM 2 standby");
        rig.OnAct = (_, _, _) =>
        {
            rig.Screen = Pfd with { Extra = Pfd.Extra.Select(l => l.Kind == G1000Kind.RadioStandby && l.Text.StartsWith("COM") ? l with { State = l.Text.StartsWith("COM 2") ? "tuning" : "" } : l).ToArray() };
            return "";
        };
        rig.Enter();
        rig.Enter();
        Assert.Equal(new[] { "0 key COM_Push" }, rig.Acts);
        Assert.Equal(new[] { "COM 2 tuning", "COM 2 tuning" }, rig.Speech.All);
    }

    /// <summary>A failed radio takes no tuning, and the pilot has just chosen it.</summary>
    [Fact]
    public void AFailedRadioIsNamedWhenTheTuningBoxGoesToIt()
    {
        var failed = Pfd with { Extra = Pfd.Extra.Prepend(L(0, G1000Kind.RadioActive, "COM 2 active 127.000, failed")).ToArray() };
        using var rig = Rig(failed, "COM 2 standby");
        rig.OnAct = (_, _, _) =>
        {
            rig.Screen = failed with { Extra = failed.Extra.Select(l => l.Text.StartsWith("COM 2 standby") ? l with { State = "tuning" } : l with { State = "" }).ToArray() };
            return "";
        };
        rig.Enter();
        Assert.Equal(new[] { "COM 2 tuning, failed" }, rig.Speech.All);
    }

    [Fact]
    public void EnterInTheScratchpadActsOnTheListThePilotWasLastIn()
    {
        using var rig = Rig(Pfd, "COM 2 standby");
        rig.Enter();
        rig.Owner.Clear();
        rig.Window.ActiveControl = rig.Window.Scratchpad;
        rig.Enter("121.9");
        Assert.Equal(new[] { "standby COM 2 121.9" }, rig.Owner);
        Assert.Same(rig.Window.ExtraList, rig.Window.ActiveControl);
    }

    [Fact]
    public void NothingIsSetWithoutTheSim()
    {
        using var rig = Rig(Pfd, "COM 1 standby", connected: false);
        rig.Enter("118.7");
        Assert.Empty(rig.Owner);
        Assert.Equal(new[] { "Not connected to simulator." }, rig.Speech.All);
        Assert.Equal("118.7", rig.Window.Scratchpad.Text);
    }
}
