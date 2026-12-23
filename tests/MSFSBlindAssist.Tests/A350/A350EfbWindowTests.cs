using System.Reflection;
using System.Text.RegularExpressions;
using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.Forms.FBWA380;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>
/// Plan v2-08 Task 9: the A350's EFB tablet (2.0.0) opens on input Shift+T (captain) and Ctrl+Shift+T (first officer) and from the
/// window list, in the shared EFB window over its own client; the window withholds a tablet hidden in the cockpit or switched off.
/// The keys and the window are source scans, as the neighbors (A350OisKeysTests) do: a dispatch cannot run without a window handle.
/// The client and the gate are run.
/// </summary>
public class A350EfbWindowTests
{
    private static string Source(params string[] path) =>
        File.ReadAllText(Path.Combine(new[] { ClaudeContextBudgetTests.RepoRoot(), "MSFSBlindAssist" }.Concat(path).ToArray()));

    private static string Between(string source, string from, string to)
    {
        int a = source.IndexOf(from, StringComparison.Ordinal);
        Assert.True(a >= 0, "not found: " + from);
        int b = source.IndexOf(to, a + from.Length, StringComparison.Ordinal);
        Assert.True(b > a, "not found after it: " + to);
        return source[a..b];
    }

    private static string ShiftT(string hotkeys) => Between(hotkeys, "case HotkeyAction.ShowPMDGEFB:", "case HotkeyAction.ShowPMDGEFBFirstOfficer:");
    private static string CtrlShiftT(string hotkeys) => Between(hotkeys, "case HotkeyAction.ShowPMDGEFBFirstOfficer:", "case HotkeyAction.ShowA350Ois:");

    /// <summary>The branch of a key's case that <paramref name="test"/> opens: from it to the next "else if" or the case's end.</summary>
    private static string Branch(string body, string test)
    {
        int a = body.IndexOf(test, StringComparison.Ordinal);
        Assert.True(a >= 0, "no branch: " + test);
        int b = body.IndexOf("else if", a + test.Length, StringComparison.Ordinal);
        return b < 0 ? body[a..] : body[a..b];
    }

    [Fact]
    public void Shift_T_and_Ctrl_Shift_T_open_the_tablet_on_the_A350()
    {
        string hotkeys = Source("MainForm.Hotkeys.cs");
        string captain = Branch(ShiftT(hotkeys), "else if (currentAircraft is IniBuildsA350Definition)");
        Assert.Contains("ShowA350EfbDialog(firstOfficer: false);", captain);
        Assert.DoesNotContain("ShowA350OisDialog", captain);
        string firstOfficer = Branch(CtrlShiftT(hotkeys), "if (currentAircraft is IniBuildsA350Definition)");
        Assert.Contains("ShowA350EfbDialog(firstOfficer: true);", firstOfficer);
        Assert.DoesNotContain("ShowA350OisDialog", firstOfficer);
        // Both keys still open before the sim connects, as they did.
        string offline = Between(hotkeys, "var offlineActions = new HashSet<HotkeyAction>", "};");
        Assert.Contains("HotkeyAction.ShowPMDGEFB,", offline);
        Assert.Contains("HotkeyAction.ShowPMDGEFBFirstOfficer,", offline);
        // The OIS keeps its own keys (Alt+T, Alt+Shift+T): nothing else opens it from a key.
        Assert.Equal(2, Regex.Matches(hotkeys, @"ShowA350OisDialog\(").Count);
    }

    // Established hotkeys are immovable: every other aircraft's Shift+T and Ctrl+Shift+T open exactly what they opened before.
    [Fact]
    public void They_still_open_the_other_aircrafts_tablets()
    {
        string hotkeys = Source("MainForm.Hotkeys.cs");
        string shiftT = ShiftT(hotkeys);
        var expected = new (string Test, string Opens)[]
        {
            ("if (currentAircraft?.AircraftCode == \"BBS_757\")", "ShowBBS757EfbDialog();"),
            ("else if (currentAircraft is IPMDGAircraft pmdgEFB && pmdgEFB.HasEFBSupport)", "ShowPmdgCoherentEfbDialog(firstOfficer: false);"),
            ("else if (currentAircraft?.AircraftCode == \"FBW_A380\")", "ShowFbwEfbDialog();"),
            ("else if (currentAircraft?.AircraftCode == \"HS_787\")", "announcer.AnnounceImmediate(\"787 E F B not available.\");"),
            ("else if (currentAircraft?.AircraftCode == \"TFDI_MD11\")", "ShowMd11EfbDialog();"),
            ("else if (currentAircraft?.AircraftCode == \"IFLY_737MAX8\")", "ShowIFlyEfbDialog();"),
            ("else if (currentAircraft?.AircraftCode == \"A320\" || currentAircraft?.AircraftCode == \"HW_A330\")", "ShowFbwEfbDialog();"),
            ("else if (currentAircraft?.AircraftCode == \"FENIX_A320CEO\")", "ShowFenixEFBDialog();"),
        };
        foreach (var (test, opens) in expected)
        {
            string branch = Branch(shiftT, test);
            Assert.Contains(opens, branch);
            Assert.DoesNotContain("A350", branch);
        }
        // The 757's comes first, so no broader test can take its key; the A350's comes before the PMDG's interface test.
        Assert.True(shiftT.IndexOf("BBS_757", StringComparison.Ordinal) < shiftT.IndexOf("IniBuildsA350Definition", StringComparison.Ordinal));
        Assert.True(shiftT.IndexOf("IniBuildsA350Definition", StringComparison.Ordinal) < shiftT.IndexOf("IPMDGAircraft", StringComparison.Ordinal));
        // Ctrl+Shift+T: the PMDG's first officer's tablet, as before.
        Assert.Contains("ShowPmdgCoherentEfbDialog(firstOfficer: true);",
            Branch(CtrlShiftT(hotkeys), "else if (currentAircraft is IPMDGAircraft pmdgEfbFo && pmdgEfbFo.HasEFBSupport)"));
        Assert.Equal(2, Regex.Matches(CtrlShiftT(hotkeys), @"Show\w+Dialog\(firstOfficer: true\)").Count);   // the A350's and the PMDG's
    }

    [Fact]
    public void The_window_is_the_shared_tablet_window_with_its_own_client_a_side()
    {
        string dialogs = Source("MainForm.Dialogs.cs");
        string method = Between(dialogs, "public void ShowA350EfbDialog(bool firstOfficer)", "private void ShowSimTabletDialog()");
        Assert.Contains("hotkeyManager.ExitInputHotkeyMode();", method);
        Assert.Contains("\"A350 EFB\" + (firstOfficer ? \" (First Officer)\" : \"\")", method);
        Assert.Contains("FbwEfbForm.DeviceNotConnectedHint(\"tablet\")", method);
        Assert.Contains("new Forms.FBWA380.FbwEfbForm(client, announcer, title, \"tablet\", \"EFB\", notConnectedHint: hint)", method);
        Assert.Contains("{ FocusFollowsPress = true, RefusesStalePress = true }", method);
        Assert.Contains("CoherentPmdgEfbClient.ForA350Efb(firstOfficer)", method);
        Assert.Contains("a350.EfbTabletGate(firstOfficer, () => tablet.PageOff, tablet.PressPowerCover, simConnectManager, announcer)", method);
        // Its own fields, never the OIS's (the PMDG pair): the four windows can be open at once.
        Assert.DoesNotContain("coherentPmdgEfb", method);
        Assert.DoesNotContain("pmdgCoherentEfb", method);

        // Disposed on an aircraft swap, beside the OIS's, and the clients on exit.
        string swap = Source("MainForm.AircraftSwitch.cs");
        foreach (var field in new[] { "a350EfbCaptainForm", "a350EfbFirstOfficerForm", "coherentA350EfbCaptain", "coherentA350EfbFirstOfficer" })
            Assert.Contains(field + "?.Dispose(); " + field + " = null;", swap);
        string main = Source("MainForm.cs");
        Assert.Contains("coherentA350EfbCaptain?.Dispose();", main);
        Assert.Contains("coherentA350EfbFirstOfficer?.Dispose();", main);
    }

    [Fact]
    public void The_window_names_the_tablet_while_not_connected()
    {
        Assert.Equal("tablet not connected. Make sure MSFS is running, the aircraft is loaded, and the tablet is powered up.",
            FbwEfbForm.NotConnectedText("tablet", FbwEfbForm.DeviceNotConnectedHint("tablet"), refused: false));
    }

    private static T Field<T>(CoherentPmdgEfbClient client, string name) =>
        (T)typeof(CoherentPmdgEfbClient).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(client)!;

    [Fact]
    public async Task The_tablet_is_found_by_its_Index()
    {
        foreach (bool firstOfficer in new[] { false, true })
        {
            using var client = CoherentPmdgEfbClient.ForA350Efb(firstOfficer);
            Assert.Equal("iniEfbA350V2", Field<string>(client, "_titleNeedle"));
            Assert.Equal("coherent-a350-efb-agent.js", Field<string>(client, "_agentFile"));
            Assert.Equal("__MSFSBA_A350_EFB", Field<string>(client, "_agentGlobal"));
            Assert.Equal(CoherentPmdgEfbClient.A350EfbSideProbe, Field<string>(client, "_sideProbe"));
            string side = Field<string>(client, "_side");
            Assert.Equal(firstOfficer ? "2" : "1", side);

            // Views in load order: an OIS (its probe answers nothing here), the first officer's tablet, the captain's. The side
            // the client asks for is the page that loaded its Index, whatever the view's number.
            var answers = new Dictionary<int, string> { [3] = "", [57] = "2", [58] = "1" };
            var picked = await CoherentPmdgEfbClient.ClaimSidePageAsync(new[] { 3, 57, 58 }, side, id => Task.FromResult(answers[id]));
            Assert.NotNull(picked);
            Assert.Equal(firstOfficer ? 57 : 58, picked!.Value.Page);
            picked.Value.Claim.Dispose();
        }
        // The OIS's views never match the tablet's needle; the tablet's views match the OIS's, whose probe then answers nothing.
        Assert.DoesNotContain("iniEfbA350V2", "VCockpit03 - iniEfbA350", StringComparison.OrdinalIgnoreCase);
        using var ois = CoherentPmdgEfbClient.ForA350Ois(firstOfficer: false);
        Assert.NotEqual(Field<string>(ois, "_sideProbe"), CoherentPmdgEfbClient.A350EfbSideProbe);
    }

    // ---- the gate ---------------------------------------------------------------------------------------------------------------

    private const string OnPage = "{\"ok\":true,\"page\":\"Dashboard\",\"elements\":[{\"idx\":3,\"kind\":\"button\",\"text\":\"Flight Ops\",\"clickable\":true}]}";
    private const string OffPage = "{\"ok\":true,\"off\":true}";

    private sealed class Rig
    {
        public readonly IniBuildsA350Definition Def;
        public readonly CoherentPmdgEfbClient Client;
        public readonly List<string> Sent = new();
        public readonly Dictionary<string, double> Cache = new(StringComparer.Ordinal);
        public int SwitchedOn;

        public Rig(bool firstOfficer = false)
        {
            Def = new IniBuildsA350Definition
            {
                CanLand = _ => true,
                Send = (_, rpn) => Sent.Add(rpn),
                Cached = (_, key) => Cache.TryGetValue(key, out var v) ? v : null,
                ReRead = (_, _) => { },
            };
            var sim = new SimConnectManager(IntPtr.Zero);
            Def.Attach(sim);
            Client = CoherentPmdgEfbClient.ForA350Efb(firstOfficer);
            var client = Client;
            Client.Gate = Def.EfbTabletGate(firstOfficer, () => client.PageOff, () => SwitchedOn++, sim, new SpeechCapture());
        }

        public EfbGate? Gate => Client.Gate!();
    }

    [Fact]
    public void A_tablet_that_is_off_closes_the_gate()
    {
        var rig = new Rig();
        rig.Cache["A350_EFB_HIDE_L"] = 0;   // shown
        rig.Client.HandleScrape(OnPage);
        Assert.False(rig.Client.PageOff);
        Assert.Null(rig.Gate);

        rig.Client.HandleScrape(OffPage);   // the agent on a tablet switched off (efb_power_off)
        Assert.True(rig.Client.PageOff);
        var gate = rig.Gate;
        Assert.NotNull(gate);
        Assert.Equal("Tablet off", gate!.Said);
        Assert.Equal("Switch the tablet on", gate.ButtonText);
        Assert.True(FbwEfbForm.RunGateButton(gate));
        Assert.Equal(1, rig.SwitchedOn);   // the cover's press, the client's PressPowerCover in the app
        Assert.Empty(rig.Sent);            // nothing written to the aircraft: the tablet's own state

        // "Unchanged" keeps it off; the page read again opens the gate by itself.
        rig.Client.HandleScrape("{\"ok\":true,\"unchanged\":true}");
        Assert.True(rig.Client.PageOff);
        rig.Client.HandleScrape(OnPage);
        Assert.Null(rig.Gate);
    }

    [Theory]
    [InlineData(false, "A350_EFB_HIDE_L", "Captain EFB visibility", "AIRLINER_EFB_HIDE_L")]
    [InlineData(true, "A350_EFB_HIDE_R", "First officer EFB visibility", "AIRLINER_EFB_HIDE_R")]
    public void A_hidden_tablet_closes_the_gate_and_its_button_shows_it(bool firstOfficer, string row, string name, string evt)
    {
        var rig = new Rig(firstOfficer);
        rig.Client.HandleScrape(OnPage);
        rig.Cache[row] = 1;   // hidden
        var gate = rig.Gate;
        Assert.NotNull(gate);
        Assert.Equal("Tablet hidden in the cockpit", gate!.Said);
        Assert.Equal(name, gate.ButtonText);

        // Its button is the side's visibility row, pressed to Shown through the definition's own write path, armed as the window's echo.
        Assert.True(FbwEfbForm.RunGateButton(gate));
        Assert.Contains(rig.Sent, rpn => rpn.Contains(evt, StringComparison.Ordinal));
        Assert.True(rig.Def.WindowEchoActive(row));
        Assert.Equal(0, rig.SwitchedOn);

        // Hidden and off: hidden first (a hidden tablet cannot be seen to be off).
        rig.Client.HandleScrape(OffPage);
        Assert.Equal("Tablet hidden in the cockpit", rig.Gate!.Said);
        rig.Cache[row] = 0;
        Assert.Equal("Tablet off", rig.Gate!.Said);
    }

    [Fact]
    public void Unread_variables_leave_the_gate_open()
    {
        var rig = new Rig();
        rig.Client.HandleScrape(OnPage);
        Assert.Null(rig.Gate);                        // the hide variable unread: open
        rig.Client.HandleScrape(OffPage);
        Assert.Equal("Tablet off", rig.Gate!.Said);   // an unread hide variable never hides the tablet's own off
        Assert.Null(IniBuildsA350Definition.TabletGate(null, false, "x", () => { }, () => { }));
        Assert.Null(IniBuildsA350Definition.TabletGate(0, false, "x", () => { }, () => { }));
    }

    [Fact]
    public async Task A_tablet_that_goes_off_closes_the_gate_and_drops_the_press()
    {
        var rig = new Rig();
        rig.Cache["A350_EFB_HIDE_L"] = 0;
        rig.Client.HandleScrape(OnPage);
        var press = new Dictionary<string, string> { ["index"] = "3" };
        Assert.NotNull(rig.Client.BuildCommandExpression("click_display_element", press));

        // A press queued behind the socket's turn while the tablet is on...
        var turn = new SemaphoreSlim(1, 1);
        await turn.WaitAsync();   // a scrape holds the socket
        int sent = 0;
        var queued = CoherentPmdgEfbClient.SendUnlessWithheldAsync(turn, rig.Client.PageCommandMayGo, () => { sent++; return Task.CompletedTask; },
            CancellationToken.None);
        // ...and the tablet goes off before its turn comes: dropped, never sent later.
        rig.Client.HandleScrape(OffPage);
        turn.Release();
        Assert.False(await queued.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Equal(0, sent);
        Assert.Equal("Tablet off", rig.Gate!.Said);
        // A press or a set asked for now is not even queued.
        Assert.Null(rig.Client.BuildCommandExpression("click_display_element", press));
        Assert.Null(rig.Client.BuildCommandExpression("set_element_value", new() { ["index"] = "3", ["value"] = "x" }));

        // The same when the tablet is hidden in the cockpit meanwhile.
        rig.Client.HandleScrape(OnPage);
        Assert.True(rig.Client.PageCommandMayGo());
        await turn.WaitAsync();
        queued = CoherentPmdgEfbClient.SendUnlessWithheldAsync(turn, rig.Client.PageCommandMayGo, () => { sent++; return Task.CompletedTask; },
            CancellationToken.None);
        rig.Cache["A350_EFB_HIDE_L"] = 1;
        turn.Release();
        Assert.False(await queued.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Equal(0, sent);

        // With the page open the turn sends it.
        rig.Cache["A350_EFB_HIDE_L"] = 0;
        Assert.True(await CoherentPmdgEfbClient.SendUnlessWithheldAsync(turn, rig.Client.PageCommandMayGo,
            () => { sent++; return Task.CompletedTask; }, CancellationToken.None));
        Assert.Equal(1, sent);
    }

    [Fact]
    public void The_hide_rows_are_read_by_name()
    {
        var vars = new IniBuildsA350Definition().GetVariables();
        Assert.Equal("INI_EFB_HIDE_CLICKSPOT_LEFT", vars["A350_EFB_HIDE_L"].Name);
        Assert.Equal("INI_EFB_HIDE_CLICKSPOT_RIGHT", vars["A350_EFB_HIDE_R"].Name);
        Assert.Equal(UpdateFrequency.Continuous, vars["A350_EFB_HIDE_L"].UpdateFrequency);
        Assert.Equal(UpdateFrequency.Continuous, vars["A350_EFB_HIDE_R"].UpdateFrequency);
        // The tablet's on and off is no variable: the aircraft's supply to it is not read for the gate (measured 2026-12-19).
        Assert.DoesNotContain("INI_EFB1_POWERED", Source("Aircraft", "IniBuildsA350Definition.DisplayWindows.cs"));
        Assert.DoesNotContain("INI_EFB2_POWERED", Source("Aircraft", "IniBuildsA350Definition.DisplayWindows.cs"));
    }

    // The tablet's "off" belongs to the page it was read from: when the client lets the page go (stopped, the sim gone, a reconnect),
    // it forgets it, so a tablet that comes back with the sim is not withheld on an old answer.
    [Fact]
    public void The_client_forgets_off_when_it_lets_the_page_go()
    {
        var rig = new Rig();
        rig.Client.HandleScrape(OffPage);
        Assert.True(rig.Client.PageOff);
        rig.Client.Stop();
        Assert.False(rig.Client.PageOff);
        // And a page that says off again is off again.
        rig.Client.HandleScrape(OffPage);
        Assert.True(rig.Client.PageOff);
        // ReleasePage is the one place the page goes (Stop, a failed loop, a reconnect): the clearing lives there.
        string release = Between(Source("SimConnect", "CoherentPmdgEfbClient.cs"), "private void ReleasePage()", "/// <summary>");
        Assert.Contains("_pageOff = false", release);
    }

    // A 3rd Party field holds an account identifier: nothing the pilot types reaches a log, on any path the tablet's client takes.
    [Fact]
    public async Task A_set_commands_value_reaches_no_log()
    {
        const string typed = "ACCOUNT-7f3c9e-SECRET";
        var logged = new System.Collections.Concurrent.ConcurrentQueue<string>();
        var previous = MSFSBlindAssist.Utils.Logging.Log.Redirect;
        MSFSBlindAssist.Utils.Logging.Log.Redirect = (_, message) => logged.Enqueue(message);
        try
        {
            var rig = new Rig();
            rig.Client.HandleScrape(OnPage);
            var set = new Dictionary<string, string> { ["index"] = "3", ["value"] = typed };
            rig.Client.EnqueueCommand("set_element_value", set);          // open: queued for a socket that is not there
            rig.Client.HandleScrape(OffPage);
            rig.Client.EnqueueCommand("set_element_value", set);          // closed: dropped
            // A failed read is logged, but never with the page's own error text: an exception thrown in the tablet's page can quote
            // what a box holds, so this tablet's client logs a fixed line.
            rig.Client.HandleScrape("{\"ok\":false,\"error\":\"setValue failed for " + typed + "\"}");
            rig.Client.HandleScrape("{\"ok\":false,\"error\":\"Cannot read '" + typed + "'\"}");
            rig.Client.Gate = () => throw new InvalidOperationException("boom");   // a gate that throws is logged
            rig.Client.EnqueueCommand("set_element_value", set);
            await Task.Delay(300);   // the queued sends run on the pool
            Assert.Contains(logged, m => m.Contains("scrape failed", StringComparison.Ordinal));   // the capture works
            Assert.Single(logged, m => m.Contains("scrape failed", StringComparison.Ordinal));   // a repeat is logged once
            Assert.DoesNotContain(logged, m => m.Contains(typed, StringComparison.Ordinal));
        }
        finally { MSFSBlindAssist.Utils.Logging.Log.Redirect = previous; }

        // No log call in the client or the window carries a command's payload or the value being set.
        foreach (var file in new[] { Source("SimConnect", "CoherentPmdgEfbClient.cs"), Source("Forms", "FBWA380", "FbwEfbForm.cs") })
            foreach (Match call in Regex.Matches(file, @"Log\.(Debug|Info|Warn|Error)\([^;]*;", RegexOptions.Singleline))
            {
                Assert.DoesNotMatch(@"\b(payload|expr|expression|Val\(\)|value|text)\b", call.Value.Replace("ex.Message", ""));
            }
    }

    // [A350-12], the owner's decision of 2026-12-20: with the tablet's Streamer Mode off its reader gives an account box in plain,
    // its value in the scrape. Through the client's own poll path that value reaches the push (for the box on screen), under the
    // box's own value key and no other, and no log: on a first read, on a read that changes nothing, on the box turning protected
    // and on a failed read. In this class because the log's capture is one for the process (its tests run one after another). The
    // value is made up.
    [Fact]
    public void An_account_value_in_a_scrape_reaches_the_push_and_no_log()
    {
        const string value = "TESTVALUE12345";
        static string Page(string box) =>
            "{\"ok\":true,\"page\":\"Settings\",\"elements\":[{\"idx\":14,\"kind\":\"button\",\"text\":\"Streamer Mode, off\",\"clickable\":true}," + box + "]}";
        string plain = Page("{\"idx\":15,\"kind\":\"\",\"controlType\":\"text\",\"text\":\"Hoppie Callsign\",\"key\":\"field:Hoppie Callsign\",\"commit\":\"enter\",\"value\":\"" + value + "\",\"sensitive\":true}");
        string guarded = Page("{\"idx\":15,\"kind\":\"\",\"controlType\":\"text\",\"text\":\"Hoppie Callsign, 14 characters\",\"key\":\"field:Hoppie Callsign\",\"commit\":\"enter\",\"secret\":true}");

        var logged = new System.Collections.Concurrent.ConcurrentQueue<string>();
        var previous = MSFSBlindAssist.Utils.Logging.Log.Redirect;
        MSFSBlindAssist.Utils.Logging.Log.Redirect = (_, message) => logged.Enqueue(message);
        // The client raises a push on the context it was made on; with none, at once, so each read's push is seen before the next line.
        var context = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(null);
        try
        {
            var rig = new Rig();
            rig.Cache["A350_EFB_HIDE_L"] = 0;   // shown
            var pushes = new List<Dictionary<string, string>>();
            rig.Client.StateUpdated += (_, e) => { if (e.Type == "fbw_efb_elements") pushes.Add(e.Data); };

            rig.Client.HandleScrape(plain);
            Assert.Single(pushes);
            Assert.Equal(new[] { "items.1.value" }, pushes[0].Where(kv => kv.Value.Contains(value)).Select(kv => kv.Key).ToArray());
            Assert.Equal("true", pushes[0]["items.1.sensitive"]);
            Assert.False(pushes[0].ContainsKey("items.1.secret"));

            rig.Client.HandleScrape(plain);                               // nothing changed: no second push
            rig.Client.HandleScrape("{\"ok\":true,\"unchanged\":true}");
            Assert.Single(pushes);

            rig.Client.HandleScrape(guarded);                             // the tablet's Streamer Mode turned on
            Assert.Equal(2, pushes.Count);
            Assert.DoesNotContain(pushes[1], kv => kv.Value.Contains(value));
            Assert.Equal("true", pushes[1]["items.1.secret"]);
            Assert.False(pushes[1].ContainsKey("items.1.sensitive"));

            rig.Client.HandleScrape(plain);
            rig.Client.HandleScrape("{\"ok\":false,\"error\":\"Cannot read '" + value + "'\"}");
            rig.Client.HandleScrape("{\"ok\":true,\"page\":\"Settings\",\"elements\":[{\"idx\":15,\"value\":\"" + value);   // a read cut short

            Assert.Contains(logged, m => m.Contains("scrape failed", StringComparison.Ordinal));   // the capture works
            Assert.DoesNotContain(logged, m => m.Contains(value, StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            MSFSBlindAssist.Utils.Logging.Log.Redirect = previous;
            SynchronizationContext.SetSynchronizationContext(context);
        }
    }
}
