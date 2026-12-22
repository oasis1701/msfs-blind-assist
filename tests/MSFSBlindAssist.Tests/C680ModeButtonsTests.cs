using System.Globalization;
using System.Reflection;
using System.Windows.Forms;
using MSFSBlindAssist.Aircraft.Citation680;
using MSFSBlindAssist.Forms;
using MSFSBlindAssist.Hotkeys;
using MSFSBlindAssist.SimConnect;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// The GMC mode buttons in the Ctrl+A / H / S / V target windows and the Ctrl+P window's Alt letters, as agreed
/// (C680-BUGS "Autopilot mode keys for every mode"), mirroring the Boeings' Alt+H hold, Alt+L level change, Alt+V VS.
/// </summary>
public sealed class C680ModeButtonsTests
{
    private static readonly Dictionary<string, SimVarDefinition> Vars = new SkywardC680Definition().GetVariables();

    private static string Letters(IEnumerable<C680ModeButton> buttons) => string.Join(", ", buttons.Select(b => $"{b.Name} Alt+{b.Letter}"));

    [Theory]
    [InlineData(HotkeyAction.FCUSetAltitude, "ALT Alt+H, FLC Alt+L, VS Alt+V, VNAV Alt+N")]
    [InlineData(HotkeyAction.FCUSetHeading, "HDG Alt+H, NAV Alt+N, APR Alt+P, BC Alt+B")]
    [InlineData(HotkeyAction.FCUSetSpeed, "FLC Alt+L, Speed Source Alt+M, Speed Units Alt+U")]
    [InlineData(HotkeyAction.FCUSetVS, "VS Alt+V, ALT Alt+H")]
    public void EachTargetWindowCarriesTheAgreedButtons(HotkeyAction action, string letters)
        => Assert.Equal(letters, Letters(C680ModeButtons.ForTargetWindow(action)));

    [Fact]
    public void EveryAutopilotWindowButtonHasAnAltLetter()
        => Assert.Equal(
            "AP Alt+A, YD Alt+Y, FD Left Alt+F, FD Right Alt+R, HDG Alt+H, NAV Alt+N, APR Alt+P, BC Alt+B, ALT Alt+E, VS Alt+V, " +
            "FLC Alt+L, VNAV Alt+G, TO/GA Alt+T, AT Alt+U, AT Disconnect Alt+I, AP Disconnect Alt+D, Speed Source Alt+M",
            Letters(C680ModeButtons.AutopilotWindow));

    [Fact]
    public void NoWindowUsesALetterTwice()
    {
        var windows = C680ModeButtons.TargetWindows.Select(C680ModeButtons.ForTargetWindow)
            .Append(C680ModeButtons.AutopilotWindow.Append(new C680ModeButton("Close", "", false, null, C680ModeButtons.AutopilotWindowCloseLetter)).ToList());
        foreach (var w in windows)
        {
            var letters = w.Select(b => char.ToUpperInvariant(b.Letter)).ToList();
            Assert.Equal(letters.Count, letters.Distinct().Count());
        }
    }

    [Theory]
    [InlineData("FLC", 'L', "F&LC", "FLC")]
    [InlineData("VNAV", 'N', "V&NAV", "VNAV")]
    // A bracketed letter is dropped from the name: the screen reader says "Alt+H" itself (user, 2026-12-09).
    [InlineData("ALT", 'H', "ALT (&H)", "ALT")]
    [InlineData("Speed Source", 'M', "Speed Source (&M)", "Speed Source")]
    [InlineData("FD Right", 'R', "FD &Right", "FD Right")]
    [InlineData("AT Disconnect", 'I', "AT D&isconnect", "AT Disconnect")]
    public void TheMnemonicSitsOnTheLetterOrAfterTheName(string name, char letter, string text, string label)
    {
        var b = new C680ModeButton(name, "C680_AP_FLC", true, null, letter);
        Assert.Equal(text, b.Text);
        Assert.Equal(label, b.Label);
    }

    // [C680-1]: every button writes through C680Commands, on both simulators.
    [Fact]
    public void EveryButtonIsAPanelRowC680CommandsWrites()
    {
        string? LVarOf(string k) => Vars.TryGetValue(k, out var d) && d.Type == SimVarType.LVar ? d.Name : null;
        var all = C680ModeButtons.AutopilotWindow.Concat(C680ModeButtons.TargetWindows.SelectMany(C680ModeButtons.ForTargetWindow));
        foreach (var b in all)
        {
            Assert.True(Vars.ContainsKey(b.Key), b.Key);
            if (b.StateRow is { } row) Assert.True(Vars.ContainsKey(row), row);
            foreach (var sim in new[] { C680Sim.Fs2020, C680Sim.Fs2024 })
                Assert.NotEmpty(C680Commands.For(b.Key, 1, sim, LVarOf));
        }
    }

    [Fact]
    public void TheHotkeyGuideListsEveryButtonAndLetter()
    {
        string guide = File.ReadAllText(Path.Combine(Bbs757SeamsTests.RepoRoot(), "MSFSBlindAssist", "HotkeyGuides", "Skyward_C680_Hotkeys.txt"));
        foreach (var action in C680ModeButtons.TargetWindows)
            Assert.Contains("Mode buttons: " + Letters(C680ModeButtons.ForTargetWindow(action)), guide);
        foreach (var b in C680ModeButtons.AutopilotWindow)
            Assert.Contains($"{b.Name} Alt+{b.Letter}", guide);
        Assert.Contains($"Close Alt+{C680ModeButtons.AutopilotWindowCloseLetter}", guide);
    }

    // ---- one confirmation per press (CORE-7, [C680-26])

    private sealed class Silent : MSFSBlindAssist.Accessibility.ScreenReaderAnnouncer
    {
        public readonly List<string> Said = new();
        public Silent() : base(IntPtr.Zero) { }
        public override void AnnounceImmediate(string m) => Said.Add(m);
        public override void Announce(string m) => Said.Add(m);
    }

    [Fact]
    public void AFocusedPressIsReadByTheReaderSoTheFmaAndTheEchoLeaveItOut()
    {
        var def = new SkywardC680Definition();
        var noted = new List<string>(); var marked = new List<(string, double)>();
        def.FmaPressNoted += noted.Add;
        var flc = C680ModeButtons.ForTargetWindow(HotkeyAction.FCUSetAltitude).Single(b => b.Name == "FLC");
        def.PressAutopilotButton(flc, readerSaysIt: true, new SimConnectManager(IntPtr.Zero), new Silent(), (k, v) => marked.Add((k, v)));
        Assert.Equal(new[] { "FLC" }, noted);
        Assert.Equal(new[] { ("C680_AP_FLC", 1.0) }, marked);
    }

    [Fact]
    public void AnAltLetterPressIsReadByNothingSoTheFmaSaysItInFull()
    {
        var def = new SkywardC680Definition();
        var noted = new List<string>(); var marked = new List<(string, double)>();
        def.FmaPressNoted += noted.Add;
        var flc = C680ModeButtons.ForTargetWindow(HotkeyAction.FCUSetAltitude).Single(b => b.Name == "FLC");
        def.PressAutopilotButton(flc, readerSaysIt: false, new SimConnectManager(IntPtr.Zero), new Silent(), (k, v) => marked.Add((k, v)));
        Assert.Empty(noted);
        Assert.Empty(marked);
        // The next focused press tells the FMA again: the flag does not stick.
        def.PressAutopilotButton(flc, readerSaysIt: true, new SimConnectManager(IntPtr.Zero), new Silent(), (k, v) => marked.Add((k, v)));
        Assert.Equal(new[] { "FLC" }, noted);
    }

    // ---- the typed value set before a button (ValueInputForm.ApplyTypedValueBeforeButtons)

    private static void Click(Button b) => typeof(Button).GetMethod("OnClick", BindingFlags.NonPublic | BindingFlags.Instance)!
        .Invoke(b, new object[] { EventArgs.Empty });

    private static (ValueInputForm form, List<string> log, Silent ann) TargetWindow()
    {
        var log = new List<string>();
        var ann = new Silent();
        var form = new ValueInputForm("Set Altitude Preselect", "Altitude", "100 to 47000 feet", ann,
            s => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && v >= 100 ? (true, "") : (false, "Enter 100 to 47000"),
            new List<ToggleButtonDef> { new("F&LC", () => "Off", () => log.Add("FLC pressed")) { SuppressStateAnnounce = () => true } },
            input => log.Add("set " + input)) { ShowCancelButton = false, ApplyTypedValueBeforeButtons = true };
        return (form, log, ann);
    }

    private static TextBox Box(Form f) => f.Controls.OfType<TextBox>().Single();
    private static Button FlcButton(Form f) => f.Controls.OfType<Button>().Single(b => b.Text.StartsWith("F&LC", StringComparison.Ordinal));

    [Fact]
    public void TypeThenAltLSetsTheValueThenPressesTheButtonOnce()
    {
        var (form, log, _) = TargetWindow();
        using (form)
        {
            Box(form).Text = "15000";
            Click(FlcButton(form));
            Click(FlcButton(form));   // the value is set already: only the press
            Assert.Equal(new[] { "set 15000", "FLC pressed", "FLC pressed" }, log);
        }
    }

    [Fact]
    public void ABadTypedValueIsSaidAndTheButtonIsNotPressed()
    {
        var (form, log, ann) = TargetWindow();
        using (form)
        {
            Box(form).Text = "12";
            Click(FlcButton(form));
            Assert.Empty(log);
            Assert.Equal(new[] { "Enter 100 to 47000" }, ann.Said);
        }
    }

    [Fact]
    public void AnEmptyBoxJustPressesTheButton()
    {
        var (form, log, _) = TargetWindow();
        using (form)
        {
            Click(FlcButton(form));
            Assert.Equal(new[] { "FLC pressed" }, log);
        }
    }

    [Fact]
    public void AButtonThatChangesWhatTheBoxTakesIsPressedPastARefusedValue()
    {
        // Ctrl+S, 2026-12-10: 250 refused under Mach ("... or change Speed Units first"), then Alt+U repeated the refusal.
        var log = new List<string>();
        var ann = new Silent();
        using var form = new ValueInputForm("Set Speed Target", "Speed", "range", ann, _ => (false, "Speed units are Mach"),
            new List<ToggleButtonDef> { new("Speed &Units", () => "Mach", () => log.Add("units pressed")) { SuppressStateAnnounce = () => true, AppliesTypedValueFirst = false } },
            input => log.Add("set " + input)) { ShowCancelButton = false, ApplyTypedValueBeforeButtons = true };
        Box(form).Text = "250";
        Click(form.Controls.OfType<Button>().Single(b => b.Text.StartsWith("Speed &Units", StringComparison.Ordinal)));
        Assert.Equal(new[] { "units pressed" }, log);
        Assert.Empty(ann.Said);
        Assert.Equal("250", Box(form).Text);   // kept for Enter in the new units
    }

    [Fact]
    public void WithoutTheOptInAButtonNeverSetsTheBox()
    {
        var log = new List<string>();
        using var form = new ValueInputForm("Heading", "heading", "0 to 360", new Silent(), _ => (true, ""),
            new List<ToggleButtonDef> { new("&Heading mode", () => "On", () => log.Add("pressed")) }, input => log.Add("set " + input));
        Box(form).Text = "90";
        Click(form.Controls.OfType<Button>().Single(b => b.Text.StartsWith("&Heading", StringComparison.Ordinal)));
        Assert.Equal(new[] { "pressed" }, log);
    }

    // ---- the typed targets' words, under comma-decimal cultures too (CORE-21)

    [Theory]
    [InlineData("de-DE", 15040, "Altitude set to 15000 feet")]
    [InlineData("sv-SE", 4950, "Altitude set to 5000 feet")]
    [InlineData("de-DE", 100, "Altitude set to 100 feet")]
    public void TheAltitudeIsSaidAsTheSetRoundsIt(string culture, double typed, string line)
    {
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo(culture);
        try { Assert.Equal(line, SkywardC680Definition.TargetSetLine(SkywardC680Definition.AltitudeWhat, SkywardC680Definition.AltitudeTargetWords(typed))); }
        finally { CultureInfo.CurrentCulture = previous; }
    }

    [Theory]
    [InlineData(90.4, "Heading set to 90 degrees")]
    [InlineData(360, "Heading set to 360 degrees")]
    [InlineData(0, "Heading set to 360 degrees")]
    [InlineData(359.6, "Heading set to 360 degrees")]
    public void TheHeadingIsSaidAsTheSetTakesIt(double typed, string line)
        => Assert.Equal(line, SkywardC680Definition.TargetSetLine(SkywardC680Definition.HeadingWhat, SkywardC680Definition.HeadingTargetWords(typed)));

    [Theory]
    [InlineData(15040, "15000 (>K:AP_ALT_VAR_SET_ENGLISH)")]
    [InlineData(90, "90 (>K:HEADING_BUG_SET)")]
    public void TheTypedTargetsWriteThroughC680Commands(double value, string code)
        => Assert.Equal(code, C680Commands.For(value > 1000 ? "C680_AP_ALT_SET" : "C680_AP_HDG_SET", value, C680Sim.Fs2020).Single().Code);

    // AP pressed in Ctrl+P and the window closed at once (2026-12-11): the AP changed 1.5 s later, unread. BA says it
    // when the row lands, inside MainForm's echo window, in the row's own words; after the window the row speaks itself.
    [Theory]
    [InlineData(1000, 1.0, "Wait")]       // not landed yet
    [InlineData(1500, 0.0, "Speak")]      // landed on the press's value
    [InlineData(3050, 0.0, "Speak")]      // the last look inside the window
    [InlineData(3100, 0.0, "Drop")]       // past the echo window: the row spoke itself
    [InlineData(3100, 1.0, "Drop")]
    public void AnUnreadPressSpeaksWhenItsRowLands(long sincePressMs, double row, string step)
    {
        var press = new C680FocusedPress("C680_AP_MASTER", 0, null, 0);
        Assert.Equal(step, C680FocusedPress.Step(press, row, sincePressMs).ToString());
    }

    [Fact]
    public void AnUnreadRowNotReadYetWaits()
        => Assert.Equal(C680UnreadPressStep.Wait, C680FocusedPress.Step(new C680FocusedPress("C680_AP_YD", 1, null, 0), null, 500));

    [Theory]
    [InlineData("C680_AP_MASTER", 0, "AP: Off")]
    [InlineData("C680_AP_MASTER", 1, "AP: On")]
    [InlineData("C680_AP_YD", 1, "YD: On")]
    public void AnUnreadPressIsSaidInItsRowsWords(string row, double value, string line)
    {
        var saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            Assert.Equal(line, C680FocusedPress.Line(Vars[row], value));
        }
        finally { CultureInfo.CurrentCulture = saved; }
    }

    [Fact]
    public void TheAutothrottlesUnreadPressIsSaidInItsStatusWords()
    {
        // The AT button arms from Off or Disconnected (status 1, its row's own word).
        var row = Vars["C680_AT_STATUS"];
        Assert.Equal($"{row.DisplayName}: {row.ValueDescriptions[1]}", C680FocusedPress.Line(row, 1));
    }
}
