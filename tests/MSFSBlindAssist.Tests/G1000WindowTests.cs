using System.Windows.Forms;
using MSFSBlindAssist.Aircraft.G1000.Window;
using MSFSBlindAssist.Forms.G1000;
using Xunit;
using static MSFSBlindAssist.Tests.G1000WindowRig;

namespace MSFSBlindAssist.Tests;

/// <summary>The G1000 window: its layout, its speech as the display changes, and its keys.</summary>
public class G1000WindowTests
{
    private static readonly G1000Screen Setup = Page("SystemSetupPage", "Aux - System Setup 1",
        L(1, G1000Kind.Combo, "Display Units, Temperature: Celsius"), L(2, G1000Kind.Number, "Nearest Airport, Minimum Length: 3000FT"),
        L(3, G1000Kind.Number, "Time Offset: +00:00", dim: true), L(0, G1000Kind.Text, "Date: 10-SEP-26"));

    private static readonly G1000Screen Plan = Page("FPLPage", "FPL - Active Flight Plan",
        L(10, G1000Kind.Leg, "MTL, 127°, 91.7 NM"), L(11, G1000Kind.Leg, "AHN, 064°, 52.3 NM"), L(12, G1000Kind.Blank, "Enroute, blank row"));

    private static G1000WindowRig Rig(G1000Screen? screen, string side = "MFD")
    {
        var rig = new G1000WindowRig(screen, side);
        rig.Drew("a", "b");
        rig.Speech.All.Clear();
        return rig;
    }

    [Fact]
    public void TheTabOrderIsPageBoxPageListScratchpadSoftkeysRadiosButtons()
    {
        using var rig = Rig(Setup);
        var order = rig.Window.Controls.Cast<Control>().OrderBy(c => c.TabIndex).ToList();
        Assert.Equal(new Control[] { rig.Window.GoTo, rig.List, rig.Window.Scratchpad, rig.Window.SoftkeyList, rig.Window.ExtraList }, order.Take(5));
        Assert.Equal(new[] { "&Flight plan", "&Direct-To", "&Procedures", "&Menu", "Clear", "Range in", "Range out" },
            Assert.IsType<FlowLayoutPanel>(Assert.Single(order.Skip(5))).Controls.Cast<Button>().OrderBy(b => b.TabIndex).Select(b => b.Text));
    }

    [Fact]
    public void FocusStartsOnThePageList()
    {
        using var rig = new G1000WindowRig(null);
        Assert.Same(rig.List, rig.Window.ActiveControl);
        Assert.Equal("Connecting to the display...", rig.List.Items[0]);
    }

    [Theory]
    [InlineData("MFD", "Page")]
    [InlineData("PFD", "Display")]
    public void TheControlsAreNamed(string side, string list)
    {
        using var rig = new G1000WindowRig(null, side);
        Assert.Equal(new[] { "Go to page", list, "Scratchpad: type, then Enter on a line", "Softkeys", "Radios and gauges" },
            new Control[] { rig.Window.GoTo, rig.List, rig.Window.Scratchpad, rig.Window.SoftkeyList, rig.Window.ExtraList }.Select(c => c.AccessibleName));
    }

    [Fact]
    public void TheListsShowTheDisplay()
    {
        using var rig = Rig(Setup);
        Assert.Equal(new[] { "Display Units, Temperature: Celsius, combo box, collapsed", "Nearest Airport, Minimum Length: 3000FT, edit",
            "Time Offset: +00:00, edit, dimmed", "Date: 10-SEP-26" }, rig.List.Items.Cast<string>());
        Assert.Equal(new[] { "Engine, softkey 1", "blank, softkey 2", "Activate, softkey 3, dimmed" }, rig.Window.SoftkeyList.Items.Cast<string>());
        Assert.Equal(new[] { "Data bar: GS 0 KT" }, rig.Window.ExtraList.Items.Cast<string>());
        Assert.Equal((0, 0, 0), (rig.List.SelectedIndex, rig.Window.SoftkeyList.SelectedIndex, rig.Window.ExtraList.SelectedIndex));
    }

    [Fact]
    public void ANewPageSpeaksItsTitleOnceAndPutsItInTheCaption()
    {
        using var rig = Rig(Setup);
        Assert.Equal("G1000 MFD: Aux - System Setup 1", rig.Window.Text);
        rig.Screen = Plan;
        rig.Drew("c");
        rig.Drew("d");
        Assert.Equal(new[] { "FPL - Active Flight Plan" }, rig.Speech.All);
        Assert.Equal("G1000 MFD: FPL - Active Flight Plan", rig.Window.Text);
        Assert.Equal(0, rig.List.SelectedIndex);
    }

    [Fact]
    public void ThePageItOpensOnIsNamed()
    {
        using var rig = new G1000WindowRig(Setup);
        rig.Drew("a");
        Assert.Equal(new[] { "Aux - System Setup 1" }, rig.Speech.All);
    }

    [Fact]
    public void AnOpenedQuestionIsSpokenOnceAndItsCloseGoesBackToTheLine()
    {
        using var rig = Rig(Plan);
        rig.Select("AHN");
        rig.Screen = Over(Plan, "MessageDialog", "", L(20, G1000Kind.Button, "OK"), L(21, G1000Kind.Button, "CANCEL")) with { Question = "Remove AHN?" };
        rig.Drew("c");
        rig.Drew("d");
        Assert.Equal(new[] { "Remove AHN?" }, rig.Speech.All);
        // The question stays in the list above its answers, to be read again.
        Assert.Equal("OK, button", rig.Row);
        Assert.Equal(new[] { "Remove AHN?", "OK, button", "CANCEL, button" }, rig.List.Items.Cast<string>());
        rig.Screen = Plan;
        rig.Drew("e");
        Assert.Single(rig.Speech.All);
        Assert.Equal("AHN, 064°, 52.3 NM, button", rig.Row);
    }

    [Fact]
    public void AChoiceListIsNamedAfterTheLineItWasOpenedFrom()
    {
        using var rig = Rig(Setup);
        rig.Screen = Over(Setup, "ContextMenuDialog", "", L(30, G1000Kind.Item, "Celsius", "pick"), L(31, G1000Kind.Item, "Fahrenheit", "pick", cur: true));
        rig.Drew("c");
        Assert.Equal(new[] { "Display Units, Temperature" }, rig.Speech.All);
        Assert.Equal("Fahrenheit, list item, selected", rig.Row);
    }

    /// <summary>"Select Approach" opens its page with the list of approaches already over it (measured live).</summary>
    [Fact]
    public void AListThatOpensWithItsPageIsNamedAndSoIsThePageOnceTheListCloses()
    {
        using var rig = Rig(Over(Setup, "PROC", "Procedures", L(20, G1000Kind.Menu, "Select Approach")));
        var approach = Page("SelectProcedurePage", "PROC - Approach Loading", L(30, G1000Kind.Edit, "Waypoint: KCHA"));
        rig.Screen = Over(approach, "ContextMenuDialog", "", L(40, G1000Kind.Item, "ILS 02", "pick", cur: true));
        rig.Drew("c");
        rig.Screen = approach;
        rig.Drew("d");
        Assert.Equal(new[] { "Select Approach", "PROC - Approach Loading" }, rig.Speech.All);
    }

    [Fact]
    public void ARefreshThatChangesNothingSpeaksNothing()
    {
        using var rig = Rig(Setup);
        rig.Drew("c");
        Assert.True(rig.Press(Keys.F5));
        Assert.Empty(rig.Speech.All);
    }

    [Fact]
    public void ADarkScreenSaysSoOnceAndHasNothingToPress()
    {
        using var rig = Rig(Setup);
        rig.Screen = Setup with { Dark = true, View = "", Page = "", Title = "", Lines = Array.Empty<G1000Line>(), Softkeys = Soft(), Extra = Array.Empty<G1000Line>() };
        rig.Drew("c");
        rig.Drew("d");
        Assert.Equal(new[] { "The MFD is off." }, rig.Speech.All);
        Assert.Equal("The MFD is off.", rig.Row);
        rig.Enter();
        Assert.Empty(rig.Acts);
        Assert.Equal("The MFD is off.", rig.Speech.Interrupts.Last());
    }

    [Theory]
    [InlineData("PFD", "cas 2")]
    [InlineData("MFD", "units 2")]
    public void TheOldRowsStillReachTheAircraft(string side, string fed)
    {
        using var rig = new G1000WindowRig(Setup, side);
        rig.Drew("a", "b");
        Assert.Contains(fed, rig.Owner);
    }

    [Fact]
    public void AValueWaitsWhileThePilotReadsAndANewWindowDoesNot()
    {
        using var rig = Rig(Setup);
        rig.Press(Keys.Down);
        rig.Screen = Setup with { Lines = Setup.Lines.Select(l => l.Id == 2 ? l with { Text = "Nearest Airport, Minimum Length: 4000FT" } : l).ToArray() };
        rig.Drew("c");
        Assert.Equal("Nearest Airport, Minimum Length: 3000FT, edit", rig.List.Items[1]);
        rig.Window.HoldTick();
        Assert.Equal("Nearest Airport, Minimum Length: 3000FT, edit", rig.List.Items[1]);
        rig.Clock = rig.Clock.AddSeconds(3);
        rig.Window.HoldTick();
        Assert.Equal("Nearest Airport, Minimum Length: 4000FT, edit", rig.List.Items[1]);

        rig.Press(Keys.Down);
        rig.Screen = Plan;
        rig.Drew("d");
        Assert.StartsWith("MTL", (string)rig.List.Items[0]!);
    }

    [Fact]
    public void AValueNeverWaitsPastFiveSeconds()
    {
        using var rig = Rig(Setup);
        rig.Screen = Setup with { Lines = Setup.Lines.Select(l => l.Id == 2 ? l with { Text = "New" } : l).ToArray() };
        for (int i = 0; i < 6; i++)
        {
            rig.Press(Keys.Down);
            rig.Drew("c" + i);
            rig.Window.HoldTick();
            rig.Clock = rig.Clock.AddSeconds(1);
        }
        Assert.Equal("New, edit", rig.List.Items[1]);
    }

    [Fact]
    public void ASecondEnterWhileOneRunsIsRefusedAndSendsNothing()
    {
        using var rig = Rig(Setup);
        rig.Gate = new TaskCompletionSource();
        rig.Enter();
        rig.Enter();
        Assert.Equal(new[] { "1 open" }, rig.Acts);
        Assert.Equal(new[] { "The G1000 is still busy; press it again" }, rig.Speech.All);
        rig.Gate.SetResult();
        Assert.True(rig.Window.Running.Wait(5000));
        rig.Gate = null;
        rig.Enter();
        Assert.Equal(new[] { "1 open", "1 open" }, rig.Acts);
    }

    [Theory]
    [InlineData(Keys.F, "0 key FPL_Push")]
    [InlineData(Keys.D, "0 key DIRECTTO")]
    [InlineData(Keys.P, "0 key PROC_Push")]
    [InlineData(Keys.M, "0 key MENU_Push")]
    public void AnAltKeyPressesItsBezelKey(Keys key, string sent)
    {
        using var rig = Rig(Plan);
        rig.Window.ActiveControl = rig.Window.Scratchpad;
        Assert.True(rig.Press(Keys.Alt | key));
        Assert.Equal(new[] { sent }, rig.Acts);
    }

    [Fact]
    public void DirectToAndMenuGoToTheSelectedLineFirst()
    {
        using var rig = Rig(Plan);
        rig.Select("AHN");
        rig.Press(Keys.Alt | Keys.D);
        rig.Press(Keys.Alt | Keys.M);
        Assert.Equal(new[] { "11 directto", "11 menu" }, rig.Acts);
    }

    [Fact]
    public void ALineTheCursorCannotTakeSendsThePlainKey()
    {
        using var rig = Rig(Setup);
        rig.Select("Time Offset");
        rig.Press(Keys.Alt | Keys.M);
        rig.Select("Date");
        rig.Press(Keys.Alt | Keys.D);
        Assert.Equal(new[] { "0 key MENU_Push", "0 key DIRECTTO" }, rig.Acts);
    }

    [Fact]
    public void AltSIsTheScratchpadAndAltKTheSoftkeys()
    {
        using var rig = Rig(Setup);
        Assert.True(rig.Press(Keys.Alt | Keys.S));
        Assert.Same(rig.Window.Scratchpad, rig.Window.ActiveControl);
        Assert.True(rig.Press(Keys.Alt | Keys.K));
        Assert.Same(rig.Window.SoftkeyList, rig.Window.ActiveControl);
    }

    [Fact]
    public void ControlPageUpAndDownAreTheMapRangeAndSayIt()
    {
        using var rig = Rig(Plan);
        rig.OnAct = (_, _, text) =>
        {
            rig.Screen = Plan with { Extra = new[] { L(0, G1000Kind.Text, "Data bar: GS 1 KT"), L(0, G1000Kind.Text, "Map range: " + (text == "RANGE_INC" ? "50 NM" : "25 NM")) } };
            return "";
        };
        rig.Press(Keys.Control | Keys.PageUp);
        rig.Press(Keys.Control | Keys.PageDown);
        Assert.Equal(new[] { "0 key RANGE_INC", "0 key RANGE_DEC" }, rig.Acts);
        Assert.Equal("Map range: 25 NM", rig.Speech.All.Last());
    }

    [Fact]
    public void PageDownIsTheNextPageOfTheG1000sOwnOrder()
    {
        using var rig = new G1000WindowRig(Setup) { Pages = "MAP|Navigation Map|NavMapPage\nAUX|System Setup|SystemSetupPage\nFPL|Active Flight Plan|FPLPage" };
        rig.Drew("a");
        Assert.Equal(new[] { "Navigation Map, MAP", "System Setup, AUX", "Active Flight Plan, FPL" }, rig.Window.GoTo.Items.Cast<string>());
        Assert.Equal(1, rig.Window.GoTo.SelectedIndex);
        rig.OnAct = (_, _, key) => { rig.Screen = key == "FPLPage" ? Plan : Setup; return ""; };
        Assert.True(rig.Press(Keys.PageDown));
        Assert.Equal("FPL - Active Flight Plan", rig.Speech.All.Last());
        Assert.True(rig.Press(Keys.PageDown));
        Assert.Equal("Last page", rig.Speech.All.Last());
        Assert.True(rig.Press(Keys.PageUp));
        Assert.Equal(new[] { "goPage FPLPage", "goPage SystemSetupPage" }, rig.Acts);
    }

    // ---- a key that opens the window on a page (the DA40's Alt+S: Engine)

    private const string WithEngine = "AUX|System Setup|SystemSetupPage\nFPL|Active Flight Plan|FPLPage\nEIS|Engine|Da40EnginePage";
    private static readonly G1000Screen Engine = Page("Da40EnginePage", "EIS - Engine", L(0, G1000Kind.Text, "Load: 42 percent"));

    private static G1000WindowRig EngineRig(G1000Screen? up)
    {
        var rig = new G1000WindowRig(up) { Pages = WithEngine };
        rig.OnAct = (_, verb, key) => { if (verb == "goPage") rig.Screen = key == "Da40EnginePage" ? Engine : Setup; return ""; };
        return rig;
    }

    /// <summary>The page that was up is never said: the display is on the Engine page before anything is shown.</summary>
    [Fact]
    public void AWindowOpenedOnAPageSaysThatPageAlone()
    {
        using var rig = EngineRig(Setup);
        rig.Window.OpenOn("Engine");
        Assert.Empty(rig.Acts);          // nothing read yet
        rig.Drew("a");
        Assert.Equal(new[] { "goPage Da40EnginePage" }, rig.Acts);
        Assert.Equal(new[] { "EIS - Engine" }, rig.Speech.All);
        Assert.StartsWith("Load: 42 percent", rig.Row);
        rig.Drew("b");                   // once: the pilot may go to another page
        Assert.Single(rig.Acts);
    }

    [Fact]
    public void AnOpenWindowGoesToThePageAndOneAlreadyThereStays()
    {
        using var rig = EngineRig(Setup);
        rig.Drew("a");
        rig.Speech.All.Clear();
        rig.Window.OpenOn("Engine");
        Assert.Equal(new[] { "goPage Da40EnginePage" }, rig.Acts);
        Assert.Equal(new[] { "EIS - Engine" }, rig.Speech.All);
        rig.Window.OpenOn("Engine");
        Assert.Single(rig.Acts);
        Assert.Single(rig.Speech.All);
    }

    /// <summary>With the avionics off the key does what the MFD key does, and the page is not opened later by surprise.</summary>
    [Fact]
    public void ADarkDisplayIsNotTakenAnywhere()
    {
        using var rig = EngineRig(Setup with { Dark = true, View = "", Page = "", Title = "", Lines = Array.Empty<G1000Line>() });
        rig.Window.OpenOn("Engine");
        rig.Drew("a");
        Assert.Equal(new[] { "The MFD is off." }, rig.Speech.All);
        rig.Window.OpenOn("Engine");
        rig.Screen = Setup;
        rig.Drew("b");
        Assert.Empty(rig.Acts);
        Assert.Equal("Aux - System Setup 1", rig.Speech.All.Last());
    }

    [Fact]
    public void APageTheDisplayDoesNotHaveSaysSo()
    {
        using var rig = new G1000WindowRig(Setup) { Pages = TwoPages };
        rig.Window.OpenOn("Engine");
        rig.Drew("a");
        Assert.Empty(rig.Acts);
        Assert.Equal(new[] { "The page did not open", "Aux - System Setup 1" }, rig.Speech.All);
    }

    private const string TwoPages ="MAP|Navigation Map|NavMapPage\nAUX|System Setup|SystemSetupPage\nFPL|Active Flight Plan|FPLPage";

    /// <summary>On the PFD the box names the window that is open, and none is once it has closed, so the same one can be chosen again.</summary>
    [Fact]
    public void ThePageBoxIsEmptyOnceThePfdsWindowHasClosed()
    {
        var rest = Setup with { Side = "PFD", View = "", Page = "", Title = "" };
        using var rig = new G1000WindowRig(rest, "PFD") { Pages = "PFD|Nearest Airports|Nearest\nPFD|Alerts|Alerts" };
        rig.Drew("a");
        Assert.Equal(-1, rig.Window.GoTo.SelectedIndex);
        rig.Screen = Over(rest, "Alerts", "Alerts", L(40, G1000Kind.Button, "x"));
        rig.Drew("b");
        Assert.Equal(1, rig.Window.GoTo.SelectedIndex);
        rig.Screen = rest;
        rig.Drew("c");
        Assert.Equal(-1, rig.Window.GoTo.SelectedIndex);
    }

    /// <summary>The box closes the window that is open before it opens the next, so going back to an earlier one is an opening
    /// too, never "Timer and References page closed" (DA40G-40).</summary>
    [Fact]
    public void ThePfdsPageBoxAlwaysNamesTheWindowItOpens()
    {
        var rest = Setup with { Side = "PFD", View = "", Page = "", Title = "" };
        using var rig = new G1000WindowRig(rest, "PFD") { Pages = "PFD|Nearest Airports|Nearest\nPFD|Timer and References|TimerRef" };
        rig.OnAct = (_, verb, key) =>
        {
            rig.Screen = verb == "back" ? rest : key switch
            {
                "Nearest" => Over(rest, "Nearest", "Nearest Airports", L(40, G1000Kind.Item, "KPDK")),
                "TimerRef" => Over(rest, "TimerRef", "Timer and References", L(50, G1000Kind.Digits, "Timer: 0:00:00")),
                _ => rest
            };
            return "";
        };
        rig.Drew("a");
        rig.Window.ActiveControl = rig.Window.GoTo;
        foreach (int page in new[] { 0, 1, 0, 1 })
        {
            rig.Choose(page);
            rig.Clock = rig.Clock.AddSeconds(1);
            rig.Window.GoToTick();
        }
        Assert.Equal(new[] { "Nearest Airports page open", "Timer and References page open", "Nearest Airports page open", "Timer and References page open" }, rig.Speech.All);

        // One Backspace is then the way out, whichever windows were passed through.
        rig.Window.ActiveControl = rig.List;
        rig.Press(Keys.Back);
        Assert.Equal("0 back TimerRef", rig.Acts.Last());
        Assert.False(rig.Screen!.Over);
    }

    [Fact]
    public void APageChosenWhileAPressRunsIsOpenedOnceItIsDone()
    {
        using var rig = new G1000WindowRig(Setup) { Pages = TwoPages };
        rig.Drew("a");
        rig.Gate = new TaskCompletionSource();
        rig.Enter();
        rig.Choose(2);
        rig.Clock = rig.Clock.AddSeconds(1);
        rig.Window.GoToTick();
        Assert.Equal(new[] { "1 open" }, rig.Acts);
        rig.Gate.SetResult();
        rig.Window.GoToTick();
        Assert.Equal(new[] { "1 open", "goPage FPLPage" }, rig.Acts);
        Assert.DoesNotContain("The G1000 is still busy; press it again", rig.Speech.All);
    }

    [Fact]
    public void PageDownMovesThroughTheLinesWithAWindowOpen()
    {
        using var rig = Rig(Over(Plan, "WptInfo", "Waypoint Information", L(40, G1000Kind.Edit, "Waypoint: blank")));
        Assert.False(rig.Press(Keys.PageDown));
        Assert.Empty(rig.Acts);
    }

    [Fact]
    public void EscapeEmptiesTheScratchpadBeforeItClosesTheWindow()
    {
        using var rig = Rig(Setup);
        rig.Window.ActiveControl = rig.Window.Scratchpad;
        rig.Window.Scratchpad.Text = "MTL";
        Assert.True(rig.Press(Keys.Escape));
        Assert.Equal("", rig.Window.Scratchpad.Text);
        Assert.Equal(new[] { "Scratchpad cleared" }, rig.Speech.All);
    }

    [Theory]
    [InlineData("a", "b", true)]
    [InlineData("a", "a", false)]
    public void NewSoftkeysRedrawAtOnce(string before, string after, bool now) =>
        Assert.Equal(now, G1000Window.MustRedrawNow(Setup with { Softkeys = Soft(before) }, Setup with { Softkeys = Soft(after) }));
}
