using System.Windows.Forms;
using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.Aircraft.A350.Display;
using MSFSBlindAssist.Forms;
using MSFSBlindAssist.Forms.A350;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>
/// Final review I1 ("The same line shows in the display windows."): while the display reader refuses the
/// installed A350 (version 1.2.8, or a start that failed), every place that said "not available yet" or "not read yet" says the
/// refusal instead, the reason with it: the five window kinds, the status displays and the readout keys. A sentence said once
/// while the screen reader was busy is gone; "yet" told the pilot to wait for something that never comes.
/// </summary>
public sealed class A350DisplayRefusalTests : IDisposable
{
    // What the display component says of a version below 2, whichever it is.
    private const string TooOld = "This A350 is version 1.0.0. Blind Assist needs version 2 or later.";
    private static readonly string Refusal = A350DisplayStatus.NotAvailable(TooOld);

    private readonly A350DisplayService _service;

    public A350DisplayRefusalTests()
    {
        _service = new A350DisplayService { CreateEngine = () => new A350FakeEngine { PrepareWith = _ => throw new A350EngineException(TooOld) } };
        _service.Start();
        var until = DateTime.UtcNow.AddSeconds(30);
        while ((_service.State != A350DisplayState.Unavailable || _service.Reason is null) && DateTime.UtcNow < until)
            Thread.Sleep(20);
        Assert.Equal(TooOld, _service.Reason);
    }

    public void Dispose() => _service.Dispose();

    private IniBuildsA350Definition Refused() => new() { Displays = _service };

    private sealed class NoRows : IA350WindowRows
    {
        public string? State(string row) => null;
        public void Press(string row, double value = 1) { }
        public void Toggle(string row) { }
        public void Type(string row, string text) { }
    }

    private static string[] Rows(A350DisplayWindow window)
    {
        window.StartLive();
        return window.Controls.OfType<DisplayListBox>().Single().Items.Cast<string>().ToArray();
    }

    [Fact]
    public void The_definition_names_the_refusal_only_while_the_reader_refuses()
    {
        Assert.Equal(Refusal, Refused().DisplaysRefused());
        Assert.Null(new IniBuildsA350Definition().DisplaysRefused());   // no reader running: not a refusal
    }

    // The display window kind (PFD, E/WD, SD, ISIS, SND: one class): the refusal alone, never "PFD: not available, not read yet".
    [Fact]
    public void The_display_windows_say_the_refusal()
    {
        var def = Refused();
        using var pfd = new A350PfdWindow(def.DisplayFeed("Captain PFD", "First Officer PFD"), new NoRows());
        Assert.Equal(new[] { Refusal }, Rows(pfd));
        using var ewd = new A350EwdWindow(def.EwdFeed(), new NoRows());
        Assert.Equal(new[] { Refusal }, Rows(ewd));
        using var sd = new A350SdWindow(def.SdFeed(), new NoRows());
        Assert.Equal(new[] { Refusal }, Rows(sd));
        using var snd = new A350DisplayWindow("SND", def.SndFeed(), new NoRows());
        Assert.Equal(new[] { Refusal }, Rows(snd));

        // With no refusal the window still says why nothing is read.
        using var plain = new A350PfdWindow(new IniBuildsA350Definition().DisplayFeed("Captain PFD", "First Officer PFD"), new NoRows());
        Assert.Equal(new[] { "PFD: not available, not read yet" }, Rows(plain));
    }

    [Fact]
    public void The_mfd_window_says_the_refusal()
    {
        Assert.Equal(new[] { Refusal }, A350MfdWindow.PageLines(null, dark: false, refused: Refusal).Shown);
        Assert.Empty(A350MfdWindow.PageLines(null, dark: false, refused: Refusal).Lines);
        Assert.Equal(new[] { IniBuildsA350Definition.NotAvailableYet }, A350MfdWindow.PageLines(null, dark: false).Shown);
    }

    [Fact]
    public void The_nd_window_says_the_refusal()
    {
        Assert.Equal(new[] { Refusal }, A350NdWindow.PageLines(null, dark: false, refused: Refusal).Shown);
        Assert.Empty(A350NdWindow.PageLines(null, dark: false, refused: Refusal).Lines);
        Assert.Equal(new[] { IniBuildsA350Definition.NotAvailableYet }, A350NdWindow.PageLines(null, dark: false).Shown);
    }

    [Fact]
    public void The_mailbox_window_says_the_refusal()
    {
        Assert.Equal(new[] { Refusal }, A350MailboxWindow.PageLines(null, refused: Refusal).Shown);
        Assert.Empty(A350MailboxWindow.PageLines(null, refused: Refusal).Lines);
        Assert.Equal(new[] { IniBuildsA350Definition.NotAvailableYet }, A350MailboxWindow.PageLines(null).Shown);
    }

    [Fact]
    public async Task The_rmp_window_says_the_refusal()
    {
        using var window = new A350RmpWindow(_ => null, _ => Task.FromResult<A350DrawCapture?>(null), _ => false, _ => { }, new SpeechCapture(),
            refused: () => Refusal);
        var processKey = typeof(A350RmpWindow).GetMethod("ProcessCmdKey", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        processKey.Invoke(window, new object[] { new Message(), Keys.F5 });
        var limit = DateTime.UtcNow.AddSeconds(20);
        while (window.DisplayList.Items.Count != 1 || window.DisplayList.Items[0] as string == "Loading the RMP...")
        {
            Assert.True(DateTime.UtcNow < limit, "the window never read");
            await Task.Delay(20);
        }
        Assert.Equal(new[] { Refusal }, window.DisplayList.Items.Cast<string>());
    }

    // The status displays: a screen's, a gauge's and the ECAM panel's SD page row.
    [Fact]
    public void The_status_displays_say_the_refusal()
    {
        var def = Refused();
        Assert.True(def.TryGetDisplayOverride(IniBuildsA350Definition.PfdCaptainKey, 1, out var pfd));
        Assert.Equal("Captain PFD\r\n" + Refusal, pfd);
        Assert.True(def.TryGetDisplayOverride("A350_DISP_RMP_2", 1, out var rmp));
        Assert.Equal("RMP 2 display\r\n" + Refusal, rmp);
        Assert.True(def.TryGetDisplayOverride(IniBuildsA350Definition.SdPageKey, 8, out var sd));
        Assert.Equal("Fuel page\r\n" + Refusal, sd);
    }

    [Theory]
    [InlineData(MSFSBlindAssist.Hotkeys.HotkeyAction.ReadApproachCapability)]
    [InlineData(MSFSBlindAssist.Hotkeys.HotkeyAction.ReadNDWaypoint)]
    public void A_readout_key_says_the_refusal(MSFSBlindAssist.Hotkeys.HotkeyAction action)
    {
        var def = new IniBuildsA350Definition { Cached = (_, _) => null, Displays = _service };
        var sim = new MSFSBlindAssist.SimConnect.SimConnectManager(IntPtr.Zero);
        def.Attach(sim);
        var speech = new SpeechCapture();
        Assert.True(def.HandleHotkeyAction(action, sim, speech, null!, null!));
        Assert.Equal(new[] { Refusal }, speech.All);
    }

    // The read-out keys whose value is taken from a display the reader reads: the refusal while it refuses, their own sentence otherwise.
    // W and Shift+W (the gross weight off the E/WD), Shift+5 (alpha speeds off the PFD's scale), Shift+1 to 3 (a PFD tape speed, or
    // the A350's own variable where the tape draws none: with both empty, the display is why).
    [Theory]
    [InlineData(MSFSBlindAssist.Hotkeys.HotkeyAction.ReadWaypointInfo, "Gross weight not available")]
    [InlineData(MSFSBlindAssist.Hotkeys.HotkeyAction.ReadGrossWeightKg, "Gross weight not available")]
    [InlineData(MSFSBlindAssist.Hotkeys.HotkeyAction.ReadSpeedVS, "Alpha protection not available")]
    [InlineData(MSFSBlindAssist.Hotkeys.HotkeyAction.ReadSpeedGD, "Green dot speed not available")]
    [InlineData(MSFSBlindAssist.Hotkeys.HotkeyAction.ReadSpeedS, "S speed not available")]
    [InlineData(MSFSBlindAssist.Hotkeys.HotkeyAction.ReadSpeedF, "F speed not available")]
    public void A_display_read_out_key_says_the_refusal_only_while_the_reader_refuses(MSFSBlindAssist.Hotkeys.HotkeyAction action, string own)
    {
        var sim = new MSFSBlindAssist.SimConnect.SimConnectManager(IntPtr.Zero);
        foreach (var (service, said) in new[] { (_service, Refusal), ((A350DisplayService?)null, own) })
        {
            var def = new IniBuildsA350Definition { Cached = (_, _) => null, Displays = service };
            def.Attach(sim);
            var speech = new SpeechCapture();
            Assert.True(def.HandleHotkeyAction(action, sim, speech, null!, null!));
            Assert.Equal(new[] { said }, speech.All);
        }
    }

    // The windows the definition builds pass the refusal on. Their factories (ShowMfdWindow, ShowMailboxWindow, ShowRmpWindow, the ND
    // in ShowDisplayWindow) open a real window through ShowTrackedWindow and need a simulator, hotkey manager and parent form, so the
    // existing tests mirror their wiring instead (A350MfdOwnScreenTests.WindowOf); a mirror cannot catch a factory that leaves the
    // argument out. This scan reads every construction of a window that takes `refused` in the definition's sources, so a new or
    // rebuilt factory without it fails here; what the windows do with it is pinned by the tests above.
    [Theory]
    [InlineData("A350MfdWindow")] [InlineData("A350MailboxWindow")] [InlineData("A350RmpWindow")] [InlineData("A350NdWindow")]
    public void Every_window_the_definition_builds_is_given_the_refusal(string window)
    {
        string dir = Path.Combine(ClaudeContextBudgetTests.RepoRoot(), "MSFSBlindAssist", "Aircraft");
        var built = new List<(string File, string Args)>();
        foreach (var file in Directory.GetFiles(dir, "IniBuildsA350Definition*.cs"))
        {
            string text = File.ReadAllText(file);
            string start = "new Forms.A350." + window + "(";
            for (int at = text.IndexOf(start, StringComparison.Ordinal); at >= 0; at = text.IndexOf(start, at + 1, StringComparison.Ordinal))
            {
                int open = at + start.Length - 1, depth = 0, close = open;
                for (; close < text.Length; close++)
                {
                    if (text[close] == '(') depth++;
                    else if (text[close] == ')' && --depth == 0) break;
                }
                built.Add((Path.GetFileName(file), text[open..close]));
            }
        }
        Assert.NotEmpty(built);
        Assert.All(built, b => Assert.True(b.Args.Contains("DisplaysRefused", StringComparison.Ordinal),
            $"{b.File} builds {window} without DisplaysRefused"));
    }
}
