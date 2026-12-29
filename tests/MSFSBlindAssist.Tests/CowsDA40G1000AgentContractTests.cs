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
/// The two talk to each other by NAME across a WebSocket, so nothing in the compiler notices
/// when one side is renamed. Both faults guarded here have happened: the agent defined one
/// function TWICE, so the first was silently unreachable, and the window called a function
/// the agent no longer had, so the key went dead with no error anywhere.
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

    [Fact]
    public void NoFunctionIsDefinedTwiceOnTheAgent()
    {
        // One was, once for softkeys and once for the bezel, and the second silently
        // replaced the first, so a whole branch of the agent had never run.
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

        // The cursor had been read off CSS classes and was wrong on every page whose class
        // this reader had not met. It is the instrument's own scroll controller now.
        Assert.Contains("getIsScrollEnabled", agent, StringComparison.Ordinal);
        Assert.Contains("A.M.cursor = function", agent, StringComparison.Ordinal);
    }

    [Fact]
    public void ASubPagedViewsCursorIsItsCurrentPagesFocus()
    {
        // ⚠️ AIRPORT INFORMATION NEVER ENABLES ITS SCROLL CONTROLLER. On the 2024 G1000 the
        // page holds sub-pages (Info, DP, STAR, APR, WX) and its own processHEvent answers the
        // cursor push by focusing or blurring `currentPage`, so getIsScrollEnabled stays false
        // with the cursor on (DA40, 2026-10-26).
        var body = Regex.Match(Agent(), @"A\.M\.cursor = function \(\) \{(.*?)\n    \};",
            RegexOptions.Singleline);
        Assert.True(body.Success, "A.M.cursor not found");
        Assert.Contains("currentPage", body.Groups[1].Value, StringComparison.Ordinal);
        Assert.Contains("getIsScrollEnabled", body.Groups[1].Value, StringComparison.Ordinal);
    }

    [Fact]
    public void AWindowOverAPageIsNamedAsTheWindow()
    {
        // ⚠️ DIRECT-TO OVER THE ENGINE PAGE READ "Page: EIS – Engine". The bar at the top of
        // the screen keeps the page's title under a window and Direct-To draws no title of its
        // own, so the first row named the page behind it (DA40, 2026-10-26). The Garmin names
        // come from the window table.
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
        // element search it read as "nothing under the cursor" (DA40, 2026-10-26).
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
        // in the scroll controller, and reading only the latter reported both as empty.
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
        // and the display window now reads and drives that menu. Those eight are therefore
        // duplicates and were removed; these two are not on the menu and have nowhere else
        // to live.
        var controls = new CowsDA40Definition(variant).GetPanelControls()["Aircraft Options"];

        // The two force-feedback switches (COWS 1.2.0's binding notes) are not on the menu
        // either.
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
        // Removing the CONTROLS must not remove the ability to HEAR a setting change on the
        // MFD. Every one of the eight is still a defined, announced variable.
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
    /// ONE WORD FOR ONE IDEA: an unselectable thing is ", dimmed".
    ///
    /// The pilot's own ruling, given after this display had shipped ", not available",
    /// " (not available)" and a "Shown, not selectable:" heading for the same fact:
    /// "That's how the A380 MFD does things that are not selectable. It says dimmed.
    /// So, standardize that, please." A pilot who flies both aeroplanes must never meet
    /// a second spelling of it.
    ///
    /// The one survivor of the old phrase is A.M.goPage's RETURN CODE, which means a page
    /// key the display does not know — a different thing entirely, and read by the window
    /// rather than spoken.
    /// </summary>
    /// <summary>
    /// ⚠️ A ROW IS NEVER NAMED AFTER SOMETHING THAT IS NOT ON SCREEN, OR AFTER A NUMBER.
    ///
    /// The PFD's Hold At dialog draws EITHER a leg distance or a leg time and keeps both in
    /// the DOM. The hidden "4.0 NM" pair registers as the row's FIRST control, so the row
    /// was named after the branch the page is not drawing and the readout said "4.0: 1" -
    /// announcing a four-mile leg to a pilot holding for one minute. The same row then
    /// offered its minute digit as a name for the seconds digits, which names nothing.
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
    /// ⚠️ EACH BAR CHART HAS ITS OWN DELTA-FROM-PEAK AND THE FIRST IN THE DOM IS HIDDEN.
    ///
    /// On the XLS Engine page the EGT chart's block is display:none outside lean assist
    /// while the CHT chart's is on screen, so one querySelector read the dead copy and the
    /// visible number was never spoken - the same trap that had the CAS block reading off a
    /// hidden duplicate. Found by tools/coherent-coverage.js, not by a pilot.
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
        // ⚠️ SCAN THE CODE, NOT THE COMMENTS. The comments deliberately QUOTE the retired
        // spellings so the next reader knows what was replaced and why, and a raw substring
        // scan therefore fails on the very documentation that records the rule.
        string agent = string.Join(" ", Agent()
            .Split('\u000A')
            .Where(l => !l.TrimStart().StartsWith("//", StringComparison.Ordinal)));

        foreach (var banned in new[] { "\", not available\"", "\" (not available)\"",
                                       "Shown, not selectable" })
        {
            Assert.False(agent.Contains(banned, StringComparison.Ordinal),
                "The display speaks " + banned + " where the app-wide word is \", dimmed\".");
        }

        // The ONE survivor is A.M.goPage's RETURN CODE — a page key the display does not
        // know, which is a different fact and is read by the window rather than spoken.
        Assert.Contains("if (!A.M.has(key)) return \"not available\"", agent,
            StringComparison.Ordinal);

        Assert.Contains("\", dimmed\"", agent, StringComparison.Ordinal);
    }

    /// <summary>
    /// A GREYED-OUT SOFTKEY MUST SAY SO.
    ///
    /// The G1000 disables a softkey it cannot honour on the current page and marks it
    /// `text-disabled`. Measured live across the 17 real MFD pages: 22 labelled keys are
    /// dimmed at rest, and the Flight Plan Catalog — the page the documented SimBrief
    /// import workflow runs on — has NINE of its twelve dimmed until a flight is focused.
    /// Without this the pilot hears "Softkey 5: Activate", presses it, and gets silence
    /// with nothing to say why.
    ///
    /// A blank slot is deliberately NOT dimmed: no label means the key does nothing here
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
    /// WHETHER A GROUP BOX IS SELECTABLE IS A STRUCTURAL QUESTION, ASKED OF THE INSTRUMENT.
    ///
    /// ⚠️ NEVER "did anyone say the words". An earlier version compared a box's TEXT against
    /// the rows already built and marked TEN boxes on Aux System Setup dimmed — Date / Time
    /// and Display Units among them — every one of which the pilot can select perfectly
    /// well, because the field walk renders "Date: 10 - SEP - 26" while the box concatenates
    /// differently and the match simply failed. It scored BETTER on the coverage sweep than
    /// the version it replaced, which is exactly what made it look right. Telling a pilot
    /// they cannot reach something they can is worse than the gap it was closing.
    ///
    /// A.M.fields() reports each field's own groupbox title, straight from the view's scroll
    /// controller — so the answer comes from the instrument, not from string similarity.
    /// And a view that cannot be asked returns null, which marks NOTHING dimmed: a missing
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
    /// THE PAGE IS READ ONCE, NOT THREE TIMES.
    ///
    /// A.rows() once ended with a pushUnreadBoxes() backstop, and Aux System Setup then came
    /// to 111 rows for about forty distinct facts: the field walk, "Page content" (which
    /// already covered every box), and the backstop re-emitting five of them a third time.
    /// Nearest Airports was worse — 114 rows with 36 duplicates, down to 73 with none.
    /// Removing it cost NOTHING in coverage (the sweep stayed at its 22 known overdraw
    /// false positives), because the dimmed marking moved into A.groupboxLines where the
    /// pilot reads the value.
    /// </summary>
    [Fact]
    public void TheBackstopThatReadEveryPageAThirdTimeIsGone()
    {
        string agent = Agent();

        Assert.DoesNotContain("A.pushUnreadBoxes = function", agent, StringComparison.Ordinal);
        Assert.DoesNotContain("A.pushUnreadBoxes(rows)", agent, StringComparison.Ordinal);
    }
    /// <summary>
    /// NOTHING MAY TOUCH A.M BEFORE A.M EXISTS.
    ///
    /// ⚠️ THIS FAILURE IS SILENT AND LOOKS LIKE "MY CHANGE DID NOTHING". The agent is one
    /// script evaluated top to bottom, so an `A.M.foo = ...` written above `A.M = {}` throws
    /// "undefined is not an object (evaluating 'A.M')" at LOAD — and a load that throws
    /// leaves the PREVIOUS agent resident in the page. Every function still answers, every
    /// readout still works, and the edit simply never arrives. Paid for while moving the page
    /// title onto the instrument: three live sweeps in a row reported the identical old
    /// numbers before the injection result was read.
    ///
    /// A helper that NEEDS A.M belongs beside the rest of A.M, however far that is from its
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
