using System.Globalization;
using System.Text.RegularExpressions;
using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

// The E/WD as read from the center upper unit's two displays on 2.0.0 (plan v2-05 Task 3), each in its own coordinates: the engine
// display from the top of the left display (class EWD), the warning display from the right one (class SD). Fixtures: whole captures
// of the unit at EDHI, 2026-12-19.
public class A350EwdTests
{
    private static A350DrawCapture Fixture(string name) =>
        A350Fixtures.Capture(name + ".json");

    private static A350EwdView Read(string name) => A350Ewd.Read(Fixture(name));

    private static IReadOnlyList<string> Warning(string name) => Read(name).Warning.Select(l => l.Spoken).ToList();

    private static string[] Window(string name) => A350EwdText.Build(Fixture(name)).Split('\n');

    /// <summary>The window's warning display: the lines after its heading.</summary>
    private static string[] WarningWindow(string name)
    {
        var lines = Window(name);
        return lines.Skip(Array.IndexOf(lines, "Warning display:") + 1).ToArray();
    }

    private const int SdPtr = 2;

    /// <summary>A system display (class SD) drawing these texts and frames, in its own coordinates.</summary>
    private static A350DrawCapture Sd(IEnumerable<DrawnText> texts, IEnumerable<DrawnFrame>? frames = null) =>
        new("DU_A350", texts.Select(t => t with { Display = SdPtr }).ToList(),
            (frames ?? Array.Empty<DrawnFrame>()).Select(f => f with { Display = SdPtr }).ToList(), Array.Empty<DrawnElement>(), null, 1)
        {
            Displays = new[] { new DrawnDisplay(SdPtr, "SD", 0, 0, 1) },
        };

    // Engines running at idle (v2_ewd_to_memo) and off on APU power (v2_ewd_apu_memos). 2.0.0 draws the labels THR, N1, EGT and the
    // unit "dC" as text, and the THR gauges' scale numerals: each value reads with its label and engine, a label or numeral never alone.
    // The figure drawn as two texts reads as one ("98." and "7", "3." and "4", "21." and "1"). The amber XX of an engine off reads as
    // 1.2.8 read it. No N2, N3, fuel flow or REV is drawn on this display in the captures (the SD's ENG page has them).
    [Fact]
    public void The_engine_display_reads_each_value_with_its_label()
    {
        Assert.Equal(new[]
        {
            "Thrust limit mode: TOGA, cyan", "Thrust limit: 98.7 %, green", "PACKS, green",
            "Engine 1 THR: 3.4 %, green", "Engine 2 THR: 3.4 %, green",
            "Engine 1 N1: 21.1 %, green", "Engine 2 N1: 21.1 %, green",
            "Engine 1 EGT: 475 °C, green", "Engine 2 EGT: 476 °C, green",
        }, A350SdPage.ReadEngineBlock(Read("v2_ewd_to_memo").Engine));
        Assert.Equal(new[]
        {
            "Thrust limit mode: XX, amber",
            "Engine 1 THR: XX, amber", "Engine 2 THR: XX, amber",
            "Engine 1 N1: XX %, amber", "Engine 2 N1: XX %, amber",
            "Engine 1 EGT: XX °C, amber", "Engine 2 EGT: XX °C, amber",
        }, A350SdPage.ReadEngineBlock(Read("v2_ewd_apu_memos").Engine));
        var window = Window("v2_ewd_to_memo");
        Assert.Equal("Thrust limit mode: TOGA, cyan", window[Array.IndexOf(window, "Engine display:") + 1]);
    }

    // The permanent data (TAT, SAT, the flight time, UTC, GW, GWCG, FOB) is drawn at the bottom of the left display, its labels as text
    // now: each value reads once, with its name, in the 1.2.8 sentences; none of it is in the engine display, the system page or the
    // warning display, nor in the E/WD window (it is the SD window's, as in 1.2.8).
    [Fact]
    public void The_permanent_data_reads_once()
    {
        var view = Read("v2_ewd_to_memo");
        Assert.Equal(new[]
        {
            "TAT: +2 °C, green", "Flight time: 00:00, green", "Gross weight: 151900 KG, green",
            "SAT: +2 °C, green", "Gross weight CG: 26.4 %, green",
            "UTC: 03:53:56, green",
            "Fuel on board: 11900 KG, green",
        }, A350SdPage.ReadPermanentData(view.PermanentData));
        Assert.Equal(new[]
        {
            "TAT: XX °C, amber", "Flight time: 00:00, green", "Gross weight: -- KG, cyan",
            "SAT: XX °C, amber", "Gross weight CG: -- %, cyan",
            "UTC: 03:50:21, green",
            "Fuel on board: 11900 KG, green",
        }, A350SdPage.ReadPermanentData(Read("v2_ewd_apu_memos").PermanentData));
        string[] labels = { "TAT", "SAT", "FLT", "GW", "GWCG", "FOB" };
        foreach (var part in new[] { view.Engine, view.SystemDisplay })
            Assert.DoesNotContain(part.SelectMany(r => r), c => labels.Contains(c.Text));
        Assert.DoesNotContain(view.Warning, l => l.Cells.Any(c => labels.Contains(c.Text)));
        Assert.DoesNotContain(Window("v2_ewd_to_memo"), l => l.StartsWith("TAT", StringComparison.Ordinal)
            || l.StartsWith("Gross weight", StringComparison.Ordinal) || l.StartsWith("Fuel on board", StringComparison.Ordinal)
            || l.StartsWith("UTC", StringComparison.Ordinal) || l == "Permanent data:");
    }

    // The memos in the right column (x 417), green; the T.O memo in the main column before the memos beside it, each line's dot leader
    // and a done line's " : " read as ": " (1.2.8's sentences), its color as drawn (2.0.0 draws a done line green).
    [Fact]
    public void Memos_read()
    {
        Assert.Equal(new[] { "APU BLEED, green", "NO SMOKING, green", "NO MOBILE, green", "VIDEO IN USE, green" }, Warning("v2_ewd_apu_memos"));
        Assert.Equal(new[]
        {
            "T.O, white", "SIGNS: ON, green", "CABIN: READY, green", "GND SPLRs: ARM, cyan", "FLAPS: TO, green",
            "AUTO BRK: RTO, cyan", "TO CONFIG: TEST, cyan",
            "ADS-B TRAFFIC OFF, green", "VIDEO IN USE, green", "SPEED BRK, green", "TCAS STBY, green",
        }, Warning("v2_ewd_to_memo"));
        // The STS reminder at the bottom of the main column: one line, after the T.O memo.
        var sts = Warning("v2_ewd_sts_reminder");
        Assert.Equal("STS, white", Assert.Single(sts, l => l.StartsWith("STS", StringComparison.Ordinal)));
        Assert.Equal(sts.ToList().IndexOf("TO CONFIG: TEST, cyan") + 1, sts.ToList().IndexOf("STS, white"));
    }

    // The alerts: each title with its color, the first one's procedure under it and CLEAR. An action still to do (cyan, a dot leader)
    // and one done (white: the leader drawn as " : ", or gone) read in 1.2.8's forms; the condition line as drawn; the question with its
    // "?" on one line and its YES and NO as one line, the "..." after NO dropped. A waiting alert's white "..." says on the alert's own
    // line that it has more below, never as a line of dots.
    [Fact]
    public void A_warning_reads_its_title_and_steps()
    {
        Assert.Equal(new[]
        {
            "CONFIG SPEED BRAKES NOT RETRACTED, red", "CLEAR, cyan", "F/CTL PITCH TRIM/FMS/CG DISAGREE, amber", "T.O SPEEDS NOT INSERTED, amber",
        }, Warning("v2_ewd_alerts_3"));
        Assert.Equal(new[] { "T.O SPEEDS NOT INSERTED, amber", "CLEAR, cyan" }, Warning("v2_ewd_rcl_last"));
        Assert.Equal(new[]
        {
            "ELEC GEN 1A FAULT, amber", "GEN 1A: OFF THEN ON, cyan", "IF RESET NOT SUCCESSFUL, white", "GEN 1A: OFF, cyan", "CLEAR, cyan",
        }, Warning("v2_ewd_gen1a_procedure"));
        Assert.Equal("GEN 1A OFF, white", Warning("v2_ewd_gen1a_second_step_done")[3]);
        Assert.Equal(new[] { "GEN 1A: OFF THEN ON, white", "IF RESET NOT SUCCESSFUL, white", "GEN 1A: OFF, cyan" },
            Warning("v2_ewd_gen1a_first_step_done").Skip(1).Take(3));
        Assert.Equal("AS RESET NOT SUCCESSFUL, white", Warning("v2_ewd_gen1a_condition_confirmed")[2]);
        Assert.Equal(new[] { "GEN 1A: OFF THEN ON, white", "AS RESET NOT SUCCESSFUL, white", "GEN 1A OFF, white" },
            Warning("v2_ewd_gen1a_all_done").Skip(1).Take(3));
        Assert.Equal(new[]
        {
            "CDS FO OUTER DU FAULT, amber", "F/O OUTER DU: OFF 5 S THEN ON, cyan", "? DU RESET SUCCESSFUL ?, white", "YES or NO, white",
            "CLEAR, cyan",
        }, Warning("v2_ewd_du_fault_question"));
        Assert.Equal(EcamBox.None, Assert.Single(Read("v2_ewd_du_fault_question").Warning, l => l.Text == "YES or NO").Box);

        var queued = WarningWindow("v2_ewd_gen1a_queued");
        Assert.Equal("ELEC GEN 1A FAULT, amber, more below", queued[^1]);
        Assert.DoesNotContain(queued, l => l.Contains("...", StringComparison.Ordinal));
        var switched = WarningWindow("v2_sd_fuel_switched");
        Assert.Equal(new[]
        {
            "A-ICE R WING VLV CLOSED, amber, more below", "A-ICE R WING VLV PRESS LO, amber, more below", "A-ICE ENG 1 VLV CLOSED, amber, more below",
            "F/CTL SLAT SYS 2 FAULT, amber, more below", "A-ICE ENG 2 VLV OPEN, amber, more below",
        }, switched.Where(l => l.EndsWith(", more below", StringComparison.Ordinal)));
        Assert.StartsWith("A-ICE L WING VLV PRESS LO, amber", switched[0], StringComparison.Ordinal);
        Assert.DoesNotContain(switched[0], "more below", StringComparison.Ordinal);
    }

    // The ECAM cursor is the cyan wide frame and an action box the small one, as on 1.2.8: the line each is on reads "(selected)" and
    // "(to do)". With no procedure the cursor is on CLEAR; with one, on the next item to do (an action, then the condition to confirm).
    [Fact]
    public void A_selected_step_and_CLEAR_read_as_before()
    {
        var alerts = WarningWindow("v2_ewd_alerts_3");
        Assert.Equal("CONFIG SPEED BRAKES NOT RETRACTED, red", alerts[0]);
        Assert.Equal("CLEAR, cyan (selected, to do)", alerts[1]);
        var view = Read("v2_ewd_alerts_3");
        Assert.Equal("CLEAR", Assert.Single(view.Warning, l => l.Selected).Text);
        Assert.All(view.Warning.Where(l => l.Text != "CLEAR"), l => Assert.Equal(EcamBox.None, l.Box));

        Assert.Equal(new[]
        {
            "ELEC GEN 1A FAULT, amber", "GEN 1A: OFF THEN ON, cyan (selected)", "IF RESET NOT SUCCESSFUL, white", "GEN 1A: OFF, cyan",
            "CLEAR, cyan (to do)",
        }, WarningWindow("v2_ewd_gen1a_procedure"));
        Assert.Equal("IF RESET NOT SUCCESSFUL, white (selected)", WarningWindow("v2_ewd_gen1a_first_step_done")[2]);
        Assert.Equal("GEN 1A: OFF, cyan (selected)", WarningWindow("v2_ewd_gen1a_condition_confirmed")[3]);
        Assert.Equal("CLEAR, cyan (selected, to do)", WarningWindow("v2_ewd_gen1a_all_done")[^1]);
        // Its action box (cyan, 69 323) stands beside the action under the cursor, CLEAR's (69 449.7) beside CLEAR.
        Assert.Equal("F/O OUTER DU: OFF 5 S THEN ON, cyan (selected, to do)", WarningWindow("v2_ewd_du_fault_question")[1]);
        Assert.Equal("CLEAR, cyan (to do)", WarningWindow("v2_ewd_du_fault_question")[^1]);
        Assert.Equal("YES or NO, white", WarningWindow("v2_ewd_du_fault_question")[3]);
    }

    // No 2.0.0 capture shows the cursor on an answer: the cursor's frame of the question capture (its measured height) moved onto the
    // YES and NO line, boxing one answer, says which, as 1.2.8 did.
    [Fact]
    public void A_choice_says_which_answer_the_ecam_cursor_is_on()
    {
        var unit = Fixture("v2_ewd_du_fault_question");
        var sd = unit.Displays!.Single(d => d.Class == "SD");
        var cursor = unit.Frames.Single(f => f.Wide && A350Rgba.NameOf(f.Colour) == "cyan");
        A350DrawCapture OnAnswer(float ownX) => unit with
        {
            Frames = unit.Frames.Select(f => ReferenceEquals(f, cursor) ? f with { X = sd.OriginX + ownX, Y = 388.06f, W = 150 } : f).ToList(),
        };
        var yes = OnAnswer(110);
        Assert.Equal("YES", Assert.Single(A350Ewd.Read(yes).Warning, l => l.Text == "YES or NO").Choice);
        Assert.Contains("YES or NO, white (YES selected)", A350EwdText.Build(yes).Split('\n'));
        Assert.Equal("NO", Assert.Single(A350Ewd.Read(OnAnswer(410)).Warning, l => l.Text == "YES or NO").Choice);
    }

    [Fact(Skip = "needs a 2.0.0 capture: a procedure longer than the display")]
    public void A_scrolled_procedure_says_there_is_more()
    {
    }

    [Fact(Skip = "needs a 2.0.0 capture: the LIMITATIONS block on the warning display")]
    public void The_limitations_read_each_under_its_phase_then_the_memos()
    {
    }

    [Fact(Skip = "needs a 2.0.0 capture: the LIMITATIONS block on the warning display")]
    public void The_limitations_block_takes_only_its_own()
    {
    }

    [Fact(Skip = "needs a 2.0.0 capture: the FWS boot list at power-up")]
    public void The_fws_boot_list_reads_whole()
    {
    }

    // A record belongs to the display it names: the left display's system page and permanent data are never the warning
    // display's, the right display's lines never the engine display's.
    [Fact]
    public void The_sd_and_the_permanent_data_are_apart_from_the_warning_display()
    {
        var view = Read("v2_sd_wheel_apu");
        Assert.True(view.Powered);
        Assert.False(view.EngineDark);
        Assert.False(view.WarningDark);
        Assert.Contains(view.SystemDisplay, r => r.Any(c => c.Text == "WHEEL"));
        Assert.Contains(view.PermanentData, r => r.Any(c => c.Text == "FLT"));
        Assert.DoesNotContain(view.Warning, l => l.Text.Contains("FLT", StringComparison.Ordinal) || l.Text.Contains("WHEEL", StringComparison.Ordinal));
        Assert.Contains(view.Engine, r => A350DrawLayout.Speak(r) == "THR XX THR XX, amber");
        Assert.DoesNotContain(view.Engine.SelectMany(r => r), c => c.Text == "APU BLEED");
    }

    [Fact]
    public void An_unpowered_unit_is_not_powered()
    {
        var ewd = A350Ewd.Read(new A350DrawCapture("DU_A350", Array.Empty<DrawnText>(), Array.Empty<DrawnFrame>(), Array.Empty<DrawnElement>(), null, 1)
        {
            Displays = Array.Empty<DrawnDisplay>(),
        });
        Assert.False(ewd.Powered);
        Assert.Empty(ewd.Warning);
    }

    // Live 1.2.8: "WXR ..............................SYS 2" and "APU MASTER SW ......................OFF" came out with their dot
    // leaders, which a screen reader reads as "dot" thirty times. A leader reads as a colon (2.0.0 draws them the same way).
    [Theory]
    [InlineData("WXR ..............................SYS 2", "WXR: SYS 2, cyan")]
    [InlineData("GEN 1A .....................OFF THEN ON", "GEN 1A: OFF THEN ON, cyan")]
    [InlineData("ECAM SD & OVHD PNL...............MONITOR", "ECAM SD & OVHD PNL: MONITOR, cyan")]
    [InlineData("FUNCTIONS NOT AVAIL :", "FUNCTIONS NOT AVAIL :, cyan")]
    [InlineData("STS ...", "STS, cyan")]
    public void A_dot_leader_reads_as_a_colon(string drawn, string spoken)
    {
        var cap = Sd(new[] { new DrawnText(drawn, 99, 343, 99, 343, 1, new A350Rgba(0, 1, 1, 1)) });
        Assert.Equal(spoken, Assert.Single(A350Ewd.Read(cap).Warning).Spoken);
    }

    private static readonly Regex ColourWord = new(@", (green|amber|cyan|white|red|magenta|yellow|grey|black)\b", RegexOptions.Compiled);
    private static readonly Regex Unit = new(@"°C|\b(KG|LBS|PSI|FT|QT|HZ)\b", RegexOptions.Compiled);

    /// <summary>A line that says a number and nothing that names it: no word left once its colors, marks and units are taken out.</summary>
    private static bool IsBareNumber(string line)
    {
        var words = Unit.Replace(ColourWord.Replace(Regex.Replace(line, @"\s*\(.*\)$", ""), ""), "").Replace("more below", "");
        return words.Any(char.IsDigit) && !words.Any(char.IsLetter);
    }

    // No value of the window reads as a bare number: every v2_ewd capture, and the E/WD part of every v2_sd capture.
    [Fact]
    public void The_ewd_has_no_bare_number()
    {
        Assert.True(IsBareNumber("5, white"));
        Assert.True(IsBareNumber("21.1 %, green"));
        Assert.False(IsBareNumber("Engine 1 N1: 21.1 %, green"));
        var files = Directory.GetFiles(A350Fixtures.Dir, "v2_ewd_*.json").Concat(Directory.GetFiles(A350Fixtures.Dir, "v2_sd_*.json"))
            .Select(Path.GetFileName).ToList();
        Assert.True(files.Count > 50, $"{files.Count} fixtures");
        var bare = files.SelectMany(f => A350EwdText.Build(A350Fixtures.Capture(f!)).Split('\n').Where(IsBareNumber).Select(l => f + ": " + l)).ToList();
        Assert.True(bare.Count == 0, string.Join("\n", bare));
    }

    // A decimal reads with a point under a comma-decimal culture.
    [Fact]
    public void The_ewd_reads_invariant_under_de_DE()
    {
        var culture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            string invariant = A350EwdText.Build(Fixture("v2_ewd_to_memo"));
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            var lines = A350EwdText.Build(Fixture("v2_ewd_to_memo"));
            Assert.Contains("Thrust limit: 98.7 %, green", lines.Split('\n'));
            Assert.Contains("Engine 1 N1: 21.1 %, green", lines.Split('\n'));
            Assert.Equal(invariant, lines);
            Assert.Equal("Gross weight CG: 26.4 %, green", A350SdPage.ReadPermanentData(Read("v2_ewd_to_memo").PermanentData)[4]);
        }
        finally { CultureInfo.CurrentCulture = culture; }
    }
}
