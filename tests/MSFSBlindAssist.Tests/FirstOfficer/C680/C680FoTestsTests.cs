using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MSFSBlindAssist.Aircraft.Citation680;
using MSFSBlindAssist.FirstOfficer.C680;
using MSFSBlindAssist.FirstOfficer.Models;
using Xunit;

namespace MSFSBlindAssist.Tests.FirstOfficer.C680;

/// <summary>
/// The First Officer's tests (FOC-9): each one row that says passed or failed, worded from what the aircraft shows; the
/// touchscreen's System Tests read off the page; the vendor's limits read from its own checklist file.
/// </summary>
public class C680FoTestsTests
{
    private sealed class FakeHost : IC680TestHost
    {
        public readonly Dictionary<string, double> Values = new();
        public readonly List<(string Key, int Value)> Writes = new();
        public readonly List<string> Said = new();
        public Action<string, int>? OnWrite;
        public IReadOnlyList<string>? Cas { get; set; } = Array.Empty<string>();
        public IReadOnlyList<C680ChecklistPage>? NormalChecklists { get; set; }
        public Task<bool> WriteAsync(string key, int value) { Writes.Add((key, value)); OnWrite?.Invoke(key, value); return Task.FromResult(true); }
        public const string Trim = "trim";
        public readonly List<double> TrimWrites = new();
        public string? PitchTrimKey => Trim;
        public Task<bool> SetPitchTrimAsync(double degrees) { TrimWrites.Add(degrees); Values[Trim] = degrees; return Task.FromResult(true); }
        public double Read(string field) => Values.TryGetValue(field, out var v) ? v : double.NaN;
        public void Refresh(IEnumerable<string> keys) { }
        public void Say(string text) => Said.Add(text);
        public Task<bool> RunTouchscreenTestsAsync(CancellationToken stop) => Task.FromResult(false);
    }

    [Fact]
    public void Every_test_is_one_flow_row_with_its_own_action_line()
    {
        var phases = C680FoTestData.Phases();
        var testSteps = phases.SelectMany(p => p.Steps).Where(s => s.EventName != null && C680FoTests.Handles(s.EventName)).ToList();
        Assert.Equal(C680FoTests.Keys.OrderBy(k => k), testSteps.Select(s => s.EventName!).OrderBy(k => k));
        foreach (var step in testSteps)
        {
            Assert.Equal(FlowStepActionType.SetSwitch, step.ActionType);
            Assert.Equal(FlowStepFailurePolicy.Skip, step.FailurePolicy);   // a failure speaks and the flow goes on
            Assert.Equal(step.Id, step.CompletesChecklistItemId);
        }
    }

    [Fact]
    public void The_autopilot_test_is_the_first_officers_and_the_warning_systems_line_is_gone()
    {
        var steps = C680FoTestData.Phases().SelectMany(p => p.Steps).ToList();
        Assert.Equal(C680FoTests.Autopilot, steps.Single(s => s.Id == "AS_AP_TEST").EventName);
        Assert.DoesNotContain(steps, s => s.Id == "PR_WARNING");
    }

    [Fact]
    public async Task The_standby_power_test_passes_on_the_green_light()
    {
        var host = new FakeHost();
        host.OnWrite = (k, v) => { if (k == "C680_STBY_PWR" && v == C680FoProcedures.StandbyTest) host.Values["C680_STBY_LED_G"] = 1; };
        Assert.True(await C680FoTests.RunAsync(C680FoTests.StandbyPower, host, CancellationToken.None));
        Assert.Equal(new[] { ("C680_STBY_PWR", C680FoProcedures.StandbyTest) }, host.Writes);
        Assert.Equal(new[] { "Standby power test: passed." }, host.Said);
    }

    [Theory]
    [InlineData(true, true, "APU fire test: passed.")]
    [InlineData(false, false, "APU fire test: failed: the fire light did not light.")]
    [InlineData(true, false, "APU fire test: failed: the fire light stayed lit.")]
    public void The_apu_fire_test_wants_the_light_on_then_out(bool lit, bool outAfter, string said)
        => Assert.Equal(said, C680FoTests.ApuFireResult(lit, outAfter));

    [Theory]
    [InlineData(true, true, 1.0, "Autopilot test: passed.")]
    [InlineData(true, true, 0.0, "Autopilot test: failed: AP FAIL shown.")]
    [InlineData(false, false, 1.0, "Autopilot test: failed: the autopilot did not engage.")]
    [InlineData(true, false, 1.0, "Autopilot test: failed: the yoke disconnect did not disengage it.")]
    public void The_autopilot_test_reads_its_own_self_test_on_the_cas(bool engaged, bool off, double clear, string said)
        => Assert.Equal(said, C680FoTests.AutopilotResult(engaged, off, clear));

    [Fact]
    public async Task The_autopilot_test_engages_disconnects_and_puts_the_flight_directors_back()
    {
        var host = new FakeHost();
        host.Values["C680_AP_FD_L"] = 0; host.Values["C680_AP_FD_R"] = 1;
        host.OnWrite = (k, v) =>
        {
            if (k == "C680_AP_MASTER") { host.Values["C680_AP_MASTER"] = 1; host.Values["C680_AP_FD_L"] = 1; }
            if (k == "C680_AP_DISC") host.Values["C680_AP_MASTER"] = 0;
        };
        Assert.True(await C680FoTests.RunAsync(C680FoTests.Autopilot, host, CancellationToken.None));
        Assert.Equal(new[] { ("C680_AP_MASTER", 1), ("C680_AP_DISC", 1), ("C680_AP_FD_L", 0) }, host.Writes);
        Assert.Equal(new[] { "Autopilot test: passed." }, host.Said);
    }

    // ESGG, 2026-12-26: the engaged autopilot trimmed 2.2 to just under the takeoff band's 2.0.
    [Theory]
    [InlineData(1.97, "Autopilot test: passed. Trim back to 2.2 nose up, takeoff band.")]
    [InlineData(2.2, "Autopilot test: passed.")]
    public async Task The_autopilot_test_puts_a_trim_the_autopilot_moved_back(double moved, string said)
    {
        var host = new FakeHost();
        host.Values["C680_AP_FD_L"] = 1; host.Values["C680_AP_FD_R"] = 1; host.Values[FakeHost.Trim] = 2.2;
        host.OnWrite = (k, v) =>
        {
            if (k == "C680_AP_MASTER") { host.Values["C680_AP_MASTER"] = 1; host.Values[FakeHost.Trim] = moved; }
            if (k == "C680_AP_DISC") host.Values["C680_AP_MASTER"] = 0;
        };
        Assert.True(await C680FoTests.RunAsync(C680FoTests.Autopilot, host, CancellationToken.None));
        Assert.Equal(moved == 2.2 ? Array.Empty<double>() : new[] { 2.2 }, host.TrimWrites);
        Assert.Equal(new[] { said }, host.Said);
    }

    [Fact]
    public void A_trim_that_did_not_go_back_is_said_where_it_is()
        => Assert.Equal(" Trim not put back, now 1.9 nose up.", C680FoTests.TrimBackWords(2.2, 1.9));

    [Fact]
    public async Task The_pitot_check_is_skipped_while_the_cas_is_unread()
    {
        var host = new FakeHost { Cas = null };
        Assert.False(await C680FoTests.RunAsync(C680FoTests.PitotHeat, host, CancellationToken.None));
        Assert.Empty(host.Said);
    }

    // ---- the circuit breakers ----

    [Fact]
    public async Task The_breaker_check_names_the_pulled_ones_and_writes_nothing()
    {
        var host = new FakeHost();
        foreach (var r in C680BreakerTable.Rows) host.Values[r.Key] = 0;
        Assert.True(await C680FoTests.RunAsync(C680FoTests.Breakers, host, CancellationToken.None));
        host.Values["C680_CB_L_PITOT_HEAT"] = 1;
        Assert.True(await C680FoTests.RunAsync(C680FoTests.Breakers, host, CancellationToken.None));
        Assert.Equal(new[] { "Circuit breakers: all in.", "Circuit breakers: failed: Left Pitot Heat Breaker pulled." }, host.Said);
        Assert.Empty(host.Writes);
    }

    [Fact]
    public async Task The_breaker_check_is_skipped_while_one_is_unread()
    {
        var host = new FakeHost();
        foreach (var r in C680BreakerTable.Rows.Skip(1)) host.Values[r.Key] = 0;
        Assert.False(await C680FoTests.RunAsync(C680FoTests.Breakers, host, CancellationToken.None));
        Assert.Empty(host.Said);
    }

    [Fact]
    public void Many_pulled_breakers_are_counted_after_the_first_five()
        => Assert.Equal("Circuit breakers: failed: A, B, C, D, E and 2 more pulled.",
            C680FoTests.BreakersResult(new[] { "A", "B", "C", "D", "E", "F", "G" }));

    [Fact]
    public void The_breaker_check_comes_just_before_the_standby_power_test_and_the_cabin_line_is_gone()
    {
        var steps = C680FoTestData.Phases().Single(p => p.Id == C680FoProcedures.Preparation).Steps;
        Assert.DoesNotContain(steps, s => s.Id == "PR_CABIN");
        int at = steps.FindIndex(s => s.Id == "PR_BREAKERS");
        Assert.Equal("PR_STBY_TEST", steps[at + 1].Id);
        Assert.NotNull(steps[at].LeaveAloneWhen);   // no breakers on MSFS 2020
    }

    // ---- the vendor's own limits, from its checklist file's shape ----

    private const string Normal = """
        { "normal": [ { "title": "Cockpit/Cabin Inspection", "items": [
            { "action": "Hydraulic Quantity", "state": "Check 120 to 700 cu in" },
            { "action": "Oxygen Pressure", "state": "Check Per Table" },
            { "type": "table", "columns": ["TEMP (°F)", "-40", "0", "70", "100", "120"], "rows": [["PRESS (PSI)", "1290", "1475", "1800", "1940", "2075"]] },
            { "action": "Next", "state": "Item" } ] } ] }
        """;

    [Fact]
    public void The_limits_are_read_from_the_vendors_checklist()
    {
        var pages = C680ChecklistFile.Read(Normal, C680ChecklistFile.NormalList);
        Assert.Equal((120.0, 700.0), C680VendorLimits.HydraulicQuantity(pages));
        Assert.Equal(1800, C680VendorLimits.OxygenFullPsi(pages, 70));
        Assert.Equal(1870, C680VendorLimits.OxygenFullPsi(pages, 85));
        Assert.Equal(2075, C680VendorLimits.OxygenFullPsi(pages, 140));   // held at the table's end
        Assert.Null(C680VendorLimits.HydraulicQuantity(null));
    }

    [Theory]
    [InlineData(100, "Hydraulic quantity: failed: 100 cubic inches, below 120.")]
    [InlineData(302, "Hydraulic quantity: passed, 302 cubic inches.")]
    public void Hydraulic_quantity_is_checked_against_the_vendors_range(double qty, string said)
        => Assert.Equal(said, C680FoTests.HydraulicsResult(qty, (120, 700)));

    // ---- the touchscreen System Tests page ----

    [Fact]
    public void The_page_lists_its_test_buttons_by_their_state_words()
    {
        var tests = C680SystemTests.TestsOf(new[]
        {
            "Page: System Tests", "Status Ready To Execute", "[Auto Test, off]",
            "[Stall Warn blank]", "[Engine Fire Done]", "[Traffic In Progress] (disabled)", "[HF1 Fail]",
        });
        Assert.Equal(new[] { "Stall Warn", "Engine Fire", "Traffic", "HF1" }, tests.Select(t => t.Name));
        Assert.Equal(new[] { C680SystemTests.State.NotRun, C680SystemTests.State.Passed, C680SystemTests.State.Running, C680SystemTests.State.Failed },
            tests.Select(t => t.State));
        Assert.False(tests[2].Enabled);
    }

    /// <summary>
    /// A System Tests page that answers like the vendor's: Home and the way there, its test buttons, its Status and the
    /// test L:var. A pressed test runs for its polls, then ends by itself with its result; a second press is counted
    /// (and would stop it, as in the sim). Its clock moves one poll per wait, so a time limit is reached at once.
    /// </summary>
    private sealed class FakePage
    {
        public string Title = "Home";
        public readonly Dictionary<string, string> Buttons = new();
        /// <summary>Per test: polls it runs, the result it ends with, how its running shows.</summary>
        public readonly Dictionary<string, (int Polls, string Result, string Shows)> Runs = new();
        public readonly Dictionary<string, int> Presses = new();
        public DateTime Now = new(2026, 12, 16, 12, 0, 0, DateTimeKind.Utc);
        private string? _running;
        private int _left;
        private bool _lvar, _status;

        public Task Delay(int ms, CancellationToken _) { Now = Now.AddMilliseconds(ms); return Task.CompletedTask; }

        public Task<string> Invoke(string expr)
        {
            if (expr == C680SystemTests.TestLVarsExpression) return Task.FromResult(_lvar ? "1" : "0");
            if (expr.Contains("scrape"))
            {
                var rows = new List<string> { "Page: " + Title };
                if (Title == C680SystemTests.PageTitle)
                {
                    if (_running != null && --_left < 0)
                    {
                        Buttons[_running] = Runs[_running].Result;
                        _running = null; _lvar = _status = false;
                    }
                    rows.Add(_status ? "Status Testing" : "Status Ready To Execute");
                    rows.AddRange(Buttons.Select(t => $"[{t.Key} {t.Value}]"));
                }
                return Task.FromResult(System.Text.Json.JsonSerializer.Serialize(new { ok = true, rows }));
            }
            string label = System.Text.Json.JsonSerializer.Deserialize<string>(expr[(expr.IndexOf('(') + 1)..expr.LastIndexOf(')')])!;
            if (C680SystemTests.PathToPage.Contains(label)) { Title = label; return Task.FromResult("ok"); }
            var test = Buttons.Keys.FirstOrDefault(k => label.StartsWith(k + " ", StringComparison.Ordinal));
            if (test == null) return Task.FromResult("none");
            Presses[test] = Presses.GetValueOrDefault(test) + 1;
            if (_running == test) { _running = null; _lvar = _status = false; Buttons[test] = "Done"; return Task.FromResult("ok"); }
            var run = Runs[test];
            if (run.Shows == "ignored") return Task.FromResult("ok");   // the press lands, the test never starts
            Begin(test);
            return Task.FromResult("ok");
        }

        /// <summary>Starts a test as its press would, without a press (one the pilot started on the page).</summary>
        public void Begin(string test)
        {
            var run = Runs[test];
            _running = test; _left = run.Polls;
            // How the sim shows it running: the button, the page Status or only the test L:var.
            if (run.Shows == "button") Buttons[test] = "In Progress";
            _status = run.Shows == "status";
            _lvar = run.Shows == "lvar";
        }

        public Task<bool> Run(List<string> said)
            => C680SystemTests.RunAsync(Invoke, said.Add, CancellationToken.None, Delay, () => Now);
    }

    [Fact]
    public async Task The_runner_presses_each_test_once_and_says_its_result()
    {
        var page = new FakePage();
        page.Buttons["Stall Warn"] = "blank"; page.Runs["Stall Warn"] = (4, "Done", "button");
        page.Buttons["Engine Fire"] = "blank"; page.Runs["Engine Fire"] = (70, "Done", "lvar");   // 35 s: past the old second press
        page.Buttons["Traffic"] = "blank"; page.Runs["Traffic"] = (6, "Fail", "status");
        var said = new List<string>();
        Assert.True(await page.Run(said));
        Assert.Equal(new[] { "Stall Warn test: passed.", "Engine Fire test: passed.", "Traffic test: failed." }, said);
        Assert.All(page.Presses.Values, n => Assert.Equal(1, n));   // never a second press
        Assert.Equal(3, page.Presses.Count);
        Assert.Equal("Home", page.Title);   // left on Home
    }

    [Theory]
    [InlineData("button")]
    [InlineData("status")]
    [InlineData("lvar")]
    public async Task The_end_is_waited_for_by_the_button_the_status_or_the_lvar(string shows)
    {
        // The button keeps its earlier result while the test runs (only the status or the L:var says it runs).
        var page = new FakePage();
        page.Buttons["Smoke Detect"] = "Fail"; page.Runs["Smoke Detect"] = (20, "Done", shows);
        var said = new List<string>();
        Assert.True(await page.Run(said));
        Assert.Equal(new[] { "Smoke Detect test: passed." }, said);
        Assert.Equal(1, page.Presses["Smoke Detect"]);
    }

    [Fact]
    public async Task A_test_still_running_at_the_limit_did_not_finish_and_the_next_goes_on()
    {
        var page = new FakePage();
        page.Buttons["Engine Fire"] = "blank"; page.Runs["Engine Fire"] = (int.MaxValue, "Done", "lvar");
        page.Buttons["Overspeed"] = "blank"; page.Runs["Overspeed"] = (2, "Done", "button");
        var said = new List<string>();
        Assert.True(await page.Run(said));
        Assert.Equal(new[] { "Engine Fire test: did not finish.", "Overspeed test: passed." }, said);
        Assert.Equal(1, page.Presses["Engine Fire"]);   // never pressed again to end it
    }

    [Fact]
    public async Task A_test_already_running_is_watched_to_its_end_never_pressed()
    {
        var page = new FakePage();
        page.Buttons["Stall Warn"] = "blank"; page.Runs["Stall Warn"] = (6, "Done", "button");
        page.Title = C680SystemTests.PageTitle;
        page.Begin("Stall Warn");
        var said = new List<string>();
        Assert.True(await page.Run(said));
        Assert.Equal(new[] { "Stall Warn test: passed." }, said);
        Assert.False(page.Presses.ContainsKey("Stall Warn"));   // a press would have stopped it
    }

    [Fact]
    public async Task A_test_that_never_starts_is_not_given_its_old_result()
    {
        var page = new FakePage();
        page.Buttons["Engine Fire"] = "Pass"; page.Runs["Engine Fire"] = (4, "Pass", "ignored");
        var said = new List<string>();
        Assert.True(await page.Run(said));
        Assert.Equal(new[] { "Engine Fire test: did not run." }, said);
        Assert.Equal(1, page.Presses["Engine Fire"]);
    }

    [Fact]
    public void A_result_counts_only_when_this_run_made_it()
    {
        const C680SystemTests.State Pass = C680SystemTests.State.Passed, Fail = C680SystemTests.State.Failed, NotRun = C680SystemTests.State.NotRun;
        Assert.Null(C680SystemTests.ResultOfThisRun(Pass, Pass, seenRunning: false));   // an earlier run's result
        Assert.Equal(Pass, C680SystemTests.ResultOfThisRun(Pass, Pass, seenRunning: true));
        Assert.Equal(Fail, C680SystemTests.ResultOfThisRun(NotRun, Fail, seenRunning: false));   // quicker than a poll
    }

    [Fact]
    public async Task A_stop_inside_the_autopilot_test_disconnects_it_and_puts_the_flight_directors_back()
    {
        var host = new FakeHost();
        host.Values["C680_AP_FD_L"] = 0; host.Values["C680_AP_FD_R"] = 1; host.Values[FakeHost.Trim] = 2.2;
        using var stop = new CancellationTokenSource();
        host.OnWrite = (k, v) =>
        {
            if (k == "C680_AP_MASTER") { host.Values["C680_AP_FD_L"] = 1; stop.Cancel(); }   // stopped before it was seen engaged
        };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => C680FoTests.RunAsync(C680FoTests.Autopilot, host, stop.Token));
        Assert.Equal(new[] { ("C680_AP_MASTER", 1), ("C680_AP_DISC", 1), ("C680_AP_FD_L", 0) }, host.Writes);
        Assert.Equal(new[] { 2.2 }, host.TrimWrites);
        Assert.Empty(host.Said);
    }

    [Fact]
    public async Task A_stop_after_the_disconnect_press_does_not_press_it_again()
    {
        var host = new FakeHost();
        host.Values["C680_AP_FD_L"] = 1; host.Values["C680_AP_FD_R"] = 1;
        using var stop = new CancellationTokenSource();
        host.OnWrite = (k, v) =>
        {
            if (k == "C680_AP_MASTER") host.Values["C680_AP_MASTER"] = 1;
            if (k == "C680_AP_DISC") stop.Cancel();
        };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => C680FoTests.RunAsync(C680FoTests.Autopilot, host, stop.Token));
        Assert.Equal(new[] { ("C680_AP_MASTER", 1), ("C680_AP_DISC", 1) }, host.Writes);
    }

    [Fact]
    public void The_lvar_answer_says_running_only_on_one()
    {
        Assert.True(C680SystemTests.LVarRunning("1"));
        Assert.False(C680SystemTests.LVarRunning("0"));
        Assert.False(C680SystemTests.LVarRunning(""));
        Assert.All(C680SystemTests.TestLVars, v => Assert.Contains(v, C680SystemTests.TestLVarsExpression));
    }

    [Fact]
    public async Task An_unpowered_touchscreen_runs_nothing()
    {
        var said = new List<string>();
        var now = DateTime.UtcNow;
        var start = now;
        Assert.False(await C680SystemTests.RunAsync(_ => Task.FromResult("{\"ok\":true,\"rows\":[\"Screen: off\"]}"), said.Add, CancellationToken.None,
            (ms, _) => { now = now.AddMilliseconds(ms); return Task.CompletedTask; }, () => now));
        Assert.Empty(said);
        Assert.True((now - start).TotalSeconds >= C680SystemTests.ScreenUpSeconds);   // it waited for the screen first
    }

    [Fact]
    public async Task A_touchscreen_that_comes_up_late_is_waited_for()
    {
        // APU Start asks 2 s after it pressed the AVN buttons. Measured: dark for about 2.5 s, then the page title with
        // no button on it for about 2.5 s more, then the buttons.
        var page = new FakePage();
        page.Buttons["Stall Warn"] = "blank"; page.Runs["Stall Warn"] = (4, "Done", "button");
        var start = page.Now;
        var said = new List<string>();
        Assert.True(await C680SystemTests.RunAsync(
            expr =>
            {
                double s = (page.Now - start).TotalSeconds;
                if (s >= 5) return page.Invoke(expr);
                if (!expr.Contains("scrape")) return Task.FromResult("none");   // no button to press yet
                return Task.FromResult(s < 2.5 ? "{\"ok\":true,\"rows\":[\"Screen: off\"]}" : "{\"ok\":true,\"rows\":[\"Page: Initialization\"]}");
            },
            said.Add, CancellationToken.None, page.Delay, () => page.Now));
        Assert.Equal(new[] { "Stall Warn test: passed." }, said);
        Assert.Equal(1, page.Presses["Stall Warn"]);
    }
}
