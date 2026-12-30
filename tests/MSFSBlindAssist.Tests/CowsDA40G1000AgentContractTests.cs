using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using MSFSBlindAssist.Aircraft.DA40;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// The contract between the G1000 window and the agent it injects.
///
/// The two talk to each other by name across a WebSocket (DA40G-19), so nothing in the compiler
/// notices when one side is renamed. A function the agent defines twice leaves the first silently
/// unreachable, and a function the window calls that the agent does not have leaves the key dead
/// with no error anywhere.
///
/// How the agent reads and acts on a line is tested in tools/g1000-window-test.
/// </summary>
public class CowsDA40G1000AgentContractTests
{
    private static string Agent()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Resources",
            "coherent-da40-g1000-agent.js");
        Assert.True(File.Exists(path), "Agent not copied to the output: " + path);
        return File.ReadAllText(path);
    }

    /// <summary>Every function the window calls, and every verb it sends, is the agent's.</summary>
    [Fact]
    public void EveryAgentFunctionAndVerbTheG1000WindowUsesExists()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "MSFSBlindAssist.sln"))) dir = dir.Parent;
        string app = Path.Combine(dir!.FullName, "MSFSBlindAssist");
        string agent = Agent();
        string window = string.Concat(Directory.GetFiles(Path.Combine(app, "Forms", "G1000"), "*.cs").Select(File.ReadAllText));
        string keys = File.ReadAllText(Path.Combine(app, "Aircraft", "G1000", "Window", "G1000Keys.cs"));

        var called = Regex.Matches(window, @"__MSFSBA_DA40G1000\.(\w+)\(").Select(m => m.Groups[1].Value).Distinct().ToList();
        Assert.Contains("winRead", called);
        Assert.Contains("winAct", called);
        Assert.All(called, name => Assert.Contains("A." + name + " = function", agent, StringComparison.Ordinal));

        var verbs = Regex.Matches(window, @"ActAsync\([^,()]+(?:\.Id)?, ""(\w+)""").Concat(Regex.Matches(keys, @"Act\((?:\w+(?:\.\w+)? == ""\w+"" \? |up \? )?""(\w+)""(?: : ""(\w+)"")?"))
            .SelectMany(m => new[] { m.Groups[1].Value, m.Groups[2].Value }).Where(v => v.Length > 0).Concat(new[] { "menu", "directto" }).Distinct().ToList();
        Assert.Contains("ent", verbs);
        Assert.Contains("focus", verbs);
        Assert.Contains("dec", verbs);
        Assert.Contains("altclr", verbs);
        Assert.All(verbs, v => Assert.Matches(@"(case|verb ===) """ + v + @"""", agent));
    }

    [Fact]
    public void TheWindowsScrapeEntryPointExists()
    {
        Assert.Contains("window.__MSFSBA_DISP", Agent(), StringComparison.Ordinal);
        Assert.Contains("MSFSBA_DISP_INSTALLED", Agent(), StringComparison.Ordinal);
    }

    /// <summary>The CAS watcher speaks the mode changes from one "Autopilot: " row of the polled rows. The window's mode lines
    /// are split and must stay the window's: fed "Autopilot: AP" alone, the watcher would say no mode at all (DA40G-41).</summary>
    [Fact]
    public void TheModeLinesAreSplitForTheWindowAlone()
    {
        string agent = Agent();
        static string Body(string agent, string name)
        {
            var m = Regex.Match(agent, Regex.Escape(name) + @" = function \([^)]*\) \{(.*?)\r?\n    \};", RegexOptions.Singleline);
            Assert.True(m.Success, name + " not found");
            return m.Groups[1].Value;
        }
        Assert.Contains("A.pushMessagesAndModes(rows);", Body(agent, "A.pfdRows"), StringComparison.Ordinal);
        Assert.Contains("A.pushMessagesAndModes(rows, true);", Body(agent, "A.W.instrumentRows"), StringComparison.Ordinal);
        Assert.Contains(@"rows.push(""Autopilot: "" + (modes.length ? modes.join("", "") : ""off""))", Body(agent, "A.pushMessagesAndModes"), StringComparison.Ordinal);

        // That row, through the watcher: what is spoken for it is what it always was.
        var said = new GatedSpeechCapture();
        var watcher = new MSFSBlindAssist.Aircraft.G1000.G1000CasWatcher("test", () => false);
        watcher.Arm(said);
        void Row(string modes) => watcher.ProcessRows(new() { "CAS messages: none", "Autopilot: " + modes });
        Row("AP, HDG, FLC, ALTS armed, target 85 KT");
        Row("AP, HDG, GPS armed, FLC, ALTS armed, target 85 KT");
        Row("AP, HDG, GPS armed, FLC, ALTS armed, target 90 KT");
        Row("AP, GPS, VS, ALTS armed, target 500 FPM down");
        Row("GPS, ALT, target 3000 FT");
        Row("off");
        Assert.Equal(new[] { "Autopilot GPS armed.", "Autopilot GPS, VS.", "Flight director GPS, ALT." }, said.All);
    }

    [Fact]
    public void NoFunctionIsDefinedTwiceOnTheAgent()
    {
        // A second definition silently replaces the first, so the first never runs.
        var names = Regex.Matches(Agent(), @"^\s*A\.(\w+) = function", RegexOptions.Multiline)
            .Select(m => m.Groups[1].Value)
            .ToList();

        var duplicates = names.GroupBy(n => n)
            .Where(g => g.Count() > 1)
            .Select(g => g.Key)
            .ToList();

        Assert.True(duplicates.Count == 0,
            "Defined more than once on the agent, so only the last one exists: " +
            string.Join(", ", duplicates));
    }

    [Fact]
    public void TheAgentAsksTheInstrumentForTheCursorRatherThanTheStylesheet()
    {
        string agent = Agent();

        // The cursor comes from the instrument's own scroll controller (DA40G-4). Read off CSS
        // classes it is wrong on every page whose class this reader has not met.
        Assert.Contains("getIsScrollEnabled", agent, StringComparison.Ordinal);
        Assert.Contains("A.M.cursor = function", agent, StringComparison.Ordinal);
    }

    [Fact]
    public void ASubPagedViewsCursorIsItsCurrentPagesFocus()
    {
        // ⚠️ Airport Information never enables its scroll controller. On the 2024 G1000 the
        // page holds sub-pages (Info, DP, STAR, APR, WX) and its own processHEvent answers the
        // cursor push by focusing or blurring `currentPage`, so getIsScrollEnabled stays false
        // with the cursor on.
        var body = Regex.Match(Agent(), @"A\.M\.cursor = function \(\) \{(.*?)\n    \};",
            RegexOptions.Singleline);
        Assert.True(body.Success, "A.M.cursor not found");
        Assert.Contains("currentPage", body.Groups[1].Value, StringComparison.Ordinal);
        Assert.Contains("getIsScrollEnabled", body.Groups[1].Value, StringComparison.Ordinal);
    }

    [Fact]
    public void AWindowOverAPageIsNamedAsTheWindow()
    {
        // ⚠️ The bar at the top of the screen keeps the page's title under a window and Direct-To
        // draws no title of its own, so read from the bar, Direct-To over the Engine page would be
        // "Page: EIS – Engine". The Garmin names come from the window table.
        string agent = Agent();
        Assert.Contains("A.M.windowName = function", agent, StringComparison.Ordinal);

        var rows = Regex.Match(agent, @"A\.mfdRows = function \(\) \{(.*?)\n    \};",
            RegexOptions.Singleline);
        Assert.True(rows.Success, "A.mfdRows not found");
        Assert.Contains("A.M.windowName(", rows.Groups[1].Value, StringComparison.Ordinal);
    }

    [Fact]
    public void TheRunwaySelectorIsReadFromItsNameElement()
    {
        // The runway box on Airport Information and on Nearest Airports' RNWY is a
        // RunwaySelector that keeps its one node in `nameEl`. With no such name in the
        // element search it would read as "nothing under the cursor".
        var names = Regex.Match(Agent(), @"A\.M\.f2Element = function[\s\S]*?var names = \[([^\]]*)\]");
        Assert.True(names.Success, "f2Element's element names not found");
        Assert.Contains("\"nameEl\"", names.Groups[1].Value, StringComparison.Ordinal);
        Assert.Contains("A.M.runwayLine = function", Agent(), StringComparison.Ordinal);
    }

    [Fact]
    public void BothControlFrameworksAreRead()
    {
        string agent = Agent();

        // The flight plan page and the checklist keep their controls in G1000UiControl, not
        // in the scroll controller, and reading only the latter reports both as empty (DA40G-5).
        Assert.Contains("_UICONTROL_", agent, StringComparison.Ordinal);
        Assert.Contains("getFocusedIndex", agent, StringComparison.Ordinal);
        Assert.Contains("A.M.f2Roots = function", agent, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(DA40Variant.NG)]
    [InlineData(DA40Variant.XLS)]
    public void AircraftOptionsPanelHoldsOnlyWhatTheG1000MenuDoesNot(DA40Variant variant)
    {
        // The MFD Engine page menu carries Failures Mode, State Saving, Engine Damage,
        // Realistic Parking Brake, Panel Shake, Steering Mode, Trim Speed and Prop Speed,
        // and the display window reads and drives that menu, so those eight get no panel control
        // (DA40-22). The panel holds only what the menu does not.
        var controls = new CowsDA40Definition(variant).GetPanelControls()["Aircraft Options"];

        // The two force-feedback switches (COWS 1.2.0's binding notes) are not on the menu.
        Assert.Equal(new[]
        {
            "DA40_OPT_FFB_YOKE", "DA40_OPT_FFB_SERVO_DISABLE"
        }, controls.ToArray());
    }

    [Theory]
    [InlineData(DA40Variant.NG)]
    [InlineData(DA40Variant.XLS)]
    public void TheOptionsRemovedFromThePanelAreStillWatched(DA40Variant variant)
    {
        // Having no panel control must not cost the pilot hearing a setting change on the MFD, so
        // every one of the eight stays a defined, announced variable.
        var vars = new CowsDA40Definition(variant).GetVariables();

        foreach (string key in new[]
        {
            "DA40_OPT_STATE_SAVING", "DA40_OPT_DAMAGE", "DA40_OPT_FAILURES_MODE",
            "DA40_OPT_REALISTIC_PARK_BRAKE", "DA40_OPT_WHEEL_ASSIST",
            "DA40_OPT_TRIM_SPEED", "DA40_OPT_SLOW_PROPS", "DA40_OPT_PANEL_SHAKE"
        })
        {
            Assert.True(vars.ContainsKey(key), key + " is no longer defined at all.");
            Assert.True(vars[key].IsAnnounced, key + " would change in silence.");
        }
    }
    /// <summary>
    /// ⚠️ A row is never named after something that is not on screen, or after a number.
    ///
    /// The PFD's Hold At dialog draws either a leg distance or a leg time and keeps both in
    /// the DOM. The hidden "4.0 NM" pair registers as the row's first control, so without the
    /// first guard the row reads "4.0: 1", a four-mile leg to a pilot holding for one minute.
    /// Without the second, the row's minute digit would name its seconds digits.
    ///
    /// Both guards live in A.M.nameByRow and are checked here because the failure is
    /// invisible except on one dialog of one display.
    /// </summary>
    [Fact]
    public void ARowIsNamedOnlyByAVisibleWord()
    {
        string agent = string.Join(" ", Agent()
            .Split('\u000A')
            .Where(l => !l.TrimStart().StartsWith("//", StringComparison.Ordinal)));

        // Not selectable: the knob cannot reach it, and here it is the hidden branch.
        Assert.Contains("if (!f || f.able === false) return false;", agent,
            StringComparison.Ordinal);
        // A value with no letter in it describes the thing it sits in, it does not name it.
        Assert.Contains("return /[A-Za-z]/.test(String(f.value || \"\"));", agent,
            StringComparison.Ordinal);
        // And the naming value goes through that test rather than round it.
        Assert.Contains("canName(fields[m]) ? fields[m].value : \"\"", agent,
            StringComparison.Ordinal);
    }

    /// <summary>
    /// ⚠️ Each bar chart has its own delta-from-peak, and the first in the DOM is hidden (DA40G-14).
    ///
    /// On the XLS Engine page the EGT chart's block is display:none outside lean assist
    /// while the CHT chart's is on screen, so one querySelector would read the dead copy and
    /// the visible number would never be spoken.
    /// </summary>
    [Fact]
    public void BothTemperatureChartsReportTheirOwnDeltaFromPeak()
    {
        string agent = string.Join(" ", Agent()
            .Split('\u000A')
            .Where(l => !l.TrimStart().StartsWith("//", StringComparison.Ordinal)));

        Assert.Contains("[\".egt-bar-chart\", egtLabel], [\".cht-bar-chart\", chtLabel]", agent,
            StringComparison.Ordinal);
        Assert.DoesNotContain("temps.querySelector(\".bar-chart-delta-peak\")", agent,
            StringComparison.Ordinal);
    }

    [Fact]
    public void UnselectableIsAlwaysSpokenAsDimmed()
    {
        // An unselectable thing is ", dimmed", the word the A380 MFD uses: a pilot who flies both
        // aeroplanes must never meet a second spelling of it.
        // ⚠️ Scan the code, not the comments, which may quote the banned spellings.
        string agent = string.Join(" ", Agent()
            .Split('\u000A')
            .Where(l => !l.TrimStart().StartsWith("//", StringComparison.Ordinal)));

        foreach (var banned in new[] { "\", not available\"", "\" (not available)\"",
                                       "Shown, not selectable" })
        {
            Assert.False(agent.Contains(banned, StringComparison.Ordinal),
                "The display speaks " + banned + " where the app-wide word is \", dimmed\".");
        }

        // The one exception is A.M.goPage's return code — a page key the display does not
        // know, which is a different fact and is read by the window rather than spoken.
        Assert.Contains("if (!A.M.has(key)) return \"not available\"", agent,
            StringComparison.Ordinal);

        Assert.Contains("\", dimmed\"", agent, StringComparison.Ordinal);
    }

    /// <summary>
    /// A greyed-out softkey must say so.
    ///
    /// The G1000 disables a softkey it cannot honour on the current page and marks it
    /// `text-disabled`. Measured live across the 17 real MFD pages: 22 labelled keys are
    /// dimmed at rest, and the Flight Plan Catalog — the page the documented SimBrief
    /// import workflow runs on — has nine of its twelve dimmed until a flight is focused.
    /// Without this the pilot would hear "Softkey 5: Activate", press it, and get silence
    /// with nothing to say why.
    ///
    /// A blank slot is deliberately not dimmed: no label means the key does nothing here
    /// at all, which is a different fact and already has its own word.
    /// </summary>
    [Fact]
    public void ADisabledSoftkeyIsReportedDimmed()
    {
        string agent = Agent();

        Assert.Contains("disabled: cls.indexOf(\"text-disabled\") >= 0", agent,
            StringComparison.Ordinal);
        Assert.Contains("key.disabled && key.label ? \", dimmed\" : \"\"", agent,
            StringComparison.Ordinal);
    }

    /// <summary>
    /// Whether a group box is selectable is a structural question, asked of the instrument.
    ///
    /// ⚠️ Never decide it by comparing a box's text against the rows already built. The field walk
    /// renders "Date: 10 - SEP - 26" while the box concatenates differently, so the match fails and
    /// ten boxes on Aux System Setup, Date / Time and Display Units among them, would be marked
    /// dimmed though the pilot can select every one. The coverage sweep does not show it: that
    /// version scores better there. Telling a pilot they cannot reach something they can is worse
    /// than leaving a box unmarked.
    ///
    /// A.M.fields() reports each field's own groupbox title, straight from the view's scroll
    /// controller — so the answer comes from the instrument, not from string similarity.
    /// And a view that cannot be asked returns null, which marks nothing dimmed: a missing
    /// answer must never invent unselectable boxes.
    /// </summary>
    [Fact]
    public void GroupBoxSelectabilityComesFromTheViewNotFromTextMatching()
    {
        string agent = Agent();

        Assert.Contains("A.ownedGroupTitles = function ()", agent, StringComparison.Ordinal);
        Assert.Contains("A.M.fields()", agent, StringComparison.Ordinal);

        // Null means "could not ask", and must be the safe direction.
        int start = agent.IndexOf("A.ownedGroupTitles = function ()", StringComparison.Ordinal);
        int end = agent.IndexOf("A.groupboxLines = function", start, StringComparison.Ordinal);
        Assert.True(end > start, "ownedGroupTitles must sit above groupboxLines.");
        string body = agent.Substring(start, end - start);
        Assert.Contains("return null", body, StringComparison.Ordinal);

        // Dialogs must NOT pass an ownership set - see groupboxLines' own comment.
        Assert.Contains("A.groupboxLines(p, A.ownedGroupTitles())", agent,
            StringComparison.Ordinal);
        Assert.Contains("A.groupboxLines(d)", agent, StringComparison.Ordinal);
    }

    /// <summary>
    /// Never end A.rows() with a backstop that emits every box not yet read. "Page content" already
    /// covers every box and A.groupboxLines marks the dimmed ones, so a backstop adds no coverage
    /// and only repeats: with one, Nearest Airports came to 114 rows, 36 of them duplicates, against
    /// 73 without.
    /// </summary>
    [Fact]
    public void TheBackstopThatReadEveryPageAThirdTimeIsGone()
    {
        string agent = Agent();

        Assert.DoesNotContain("A.pushUnreadBoxes = function", agent, StringComparison.Ordinal);
        Assert.DoesNotContain("A.pushUnreadBoxes(rows)", agent, StringComparison.Ordinal);
    }
    /// <summary>
    /// Nothing may touch A.M before A.M exists.
    ///
    /// ⚠️ This failure is silent and looks like "my change did nothing". The agent is one
    /// script evaluated top to bottom, so an `A.M.foo = ...` written above `A.M = {}` throws
    /// "undefined is not an object (evaluating 'A.M')" at load — and a load that throws
    /// leaves the previous agent resident in the page. Every function still answers, every
    /// readout still works, and the edit simply never arrives; only the injection result shows it.
    ///
    /// A helper that needs A.M belongs beside the rest of A.M, however far that is from its
    /// caller — calls resolve at run time, definitions do not.
    /// </summary>
    [Fact]
    public void NothingAssignsIntoTheModelBeforeItExists()
    {
        string[] lines = Agent().Split('\u000A');

        int created = -1;
        for (int i = 0; i < lines.Length && created < 0; i++)
        {
            if (lines[i].Contains("A.M = {}", StringComparison.Ordinal)) created = i;
        }

        Assert.True(created >= 0, "The agent no longer creates A.M; this guard needs updating.");

        for (int i = 0; i < created; i++)
        {
            string line = lines[i];
            if (line.TrimStart().StartsWith("//", StringComparison.Ordinal)) continue;
            Assert.False(Regex.IsMatch(line, @"^\s*A\.M\.\w+\s*="),
                $"Line {i + 1} assigns into A.M before A.M is created on line {created + 1}: " +
                line.Trim());
        }
    }
}
