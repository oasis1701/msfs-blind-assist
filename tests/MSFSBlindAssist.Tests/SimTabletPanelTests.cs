using System.Text.RegularExpressions;
using MSFSBlindAssist.Services;
using MSFSBlindAssist.SimConnect;
using Outcome = MSFSBlindAssist.Services.SimTabletPanel.Outcome;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// The sim's own tablet panel, shown and hidden from its toolbar (STAB-16). Its button only toggles,
/// so every outcome is read from the tablet view's frames; these pin how a press is checked, undone
/// when nothing shows, and never repeated on a panel the pilot already closed.
/// </summary>
public class SimTabletPanelTests
{
    // The tablet's view and the sim's panel, as the reader and the toolbar answer them.
    private sealed class FakeView
    {
        public bool Shown;                  // the sim draws the panel, so frames come
        public bool Draws = true;           // a press changes what the sim draws (false: paused, in a menu)
        public bool ToggleWorks = true;     // the toolbar's button was reached and pressed
        public bool ToggleAnswerLost;       // pressed, but the toolbar's answer never came (TBAR-13)
        public bool ReaderAnswers = true;
        public bool ProbeAnswers = true;
        public bool ProbeDiesOnPress;       // the reader stops answering once the button is pressed
        public int ProbeSilentTimes;        // frame checks after a press that get no answer before the reader answers again
        public int TogglesThatWork = int.MaxValue;
        public string Mark = "false";       // the page's "MSFSBA showed it"
        public readonly List<string> Evals = new();
        public int Toggles;
        public int Waited;                  // the time the panel waited, as it counts it: no test sleeps

        public Task Delay(int ms) { Waited += ms; return Task.CompletedTask; }

        public Task<string> Eval(string js)
        {
            Evals.Add(js);
            string r = js switch
            {
                _ when js == SimTabletPanel.FrameProbeStart => ProbeStart(),
                _ when js == SimTabletPanel.FrameProbeRead => Shown ? "frames" : "none",
                _ when js == SimTabletPanel.ReadShown => ReaderAnswers ? Mark : "",
                _ when js == SimTabletPanel.MarkShown => Set("true"),
                _ when js == SimTabletPanel.MarkHidden => Set("false"),
                _ => ReaderAnswers ? "ok" : "",
            };
            return Task.FromResult(r);
        }

        private string Set(string mark) { Mark = mark; return "ok"; }

        private string ProbeStart()
        {
            if (!ProbeAnswers || !ReaderAnswers) return "";
            if (Toggles > 0 && ProbeSilentTimes > 0) { ProbeSilentTimes--; return ""; }
            return "ok";
        }

        public Task<bool> Toggle()
        {
            Toggles++;
            Evals.Add("toggle");
            bool works = ToggleWorks && TogglesThatWork-- > 0;
            if (works && Draws) Shown = !Shown;
            if (works && ProbeDiesOnPress) ProbeAnswers = false;
            return Task.FromResult(works && !ToggleAnswerLost);
        }

        // Stamped right before every press and right after every one that was made.
        public bool StampedBeforeEveryPress()
        {
            for (int i = 0; i < Evals.Count; i++)
                if (Evals[i] == "toggle" && (i == 0 || Evals[i - 1] != SimTabletPanel.StampPress)) return false;
            return true;
        }

        public bool StampedAfterEveryPress(int pressesMade)
        {
            int after = 0;
            for (int i = 0; i + 1 < Evals.Count; i++)
                if (Evals[i] == "toggle" && Evals[i + 1] == SimTabletPanel.StampPress) after++;
            return after == pressesMade;
        }
    }

    [Fact]
    public async Task Show_WhenFramesCome_IsShown_MarkedInThePage_AndTheKeyboardReleased()
    {
        var v = new FakeView();
        Assert.Equal(Outcome.Shown, await SimTabletPanel.ShowAsync(v.Eval, v.Toggle, v.Delay));
        Assert.Equal(1, v.Toggles);
        Assert.True(v.Shown);
        Assert.Equal("true", v.Mark);
        Assert.Contains(SimTabletPanel.ReleaseKeyboard, v.Evals);
        Assert.True(v.StampedBeforeEveryPress(), "the reader keeps the button listed while frames start");
        Assert.True(v.StampedAfterEveryPress(1), "and again once the press is done, which can take a second");
        int clear = v.Evals.IndexOf(SimTabletPanel.ClearFocusRecord), press = v.Evals.IndexOf("toggle");
        Assert.True(clear >= 0 && clear < press, "only a box the panel's opening focuses is released after it (STAB-1)");
    }

    [Fact]
    public async Task Show_WhoseCheckGetsNoAnswer_AsksOnceMore_AndMarksAPanelThatShows()
    {
        var v = new FakeView { ProbeSilentTimes = 1 };
        Assert.Equal(Outcome.Shown, await SimTabletPanel.ShowAsync(v.Eval, v.Toggle, v.Delay));
        Assert.Equal(1, v.Toggles);
        Assert.Equal("true", v.Mark);
    }

    [Fact]
    public async Task Show_WhoseCheckGetsNoAnswer_AsksOnceMore_AndUndoesAPressThatShowedNothing()
    {
        var v = new FakeView { ProbeSilentTimes = 1, Draws = false };
        Assert.Equal(Outcome.NotShown, await SimTabletPanel.ShowAsync(v.Eval, v.Toggle, v.Delay));
        Assert.Equal(2, v.Toggles);
    }

    [Fact]
    public async Task Show_WhoseUndoCannotBePressed_IsUnverified()
    {
        var v = new FakeView { Draws = false, TogglesThatWork = 1 };
        Assert.Equal(Outcome.Unverified, await SimTabletPanel.ShowAsync(v.Eval, v.Toggle, v.Delay));
        Assert.Equal(2, v.Toggles);
    }

    [Fact]
    public async Task Show_WhenTheSimDrawsNothing_UndoesThePress_SoThePanelIsLeftAsItWas()
    {
        var v = new FakeView { Draws = false };
        Assert.Equal(Outcome.NotShown, await SimTabletPanel.ShowAsync(v.Eval, v.Toggle, v.Delay));
        Assert.Equal(2, v.Toggles);
        Assert.Equal("false", v.Mark);
        Assert.True(v.StampedBeforeEveryPress());
    }

    [Fact]
    public async Task Show_WithoutTheButton_Fails_AndIsNotUndone()
    {
        var v = new FakeView { ToggleWorks = false };
        Assert.Equal(Outcome.Failed, await SimTabletPanel.ShowAsync(v.Eval, v.Toggle, v.Delay));
        Assert.Equal(1, v.Toggles);
        Assert.Equal("false", v.Mark);
    }

    [Fact]
    public async Task Show_WhosePressLostItsAnswer_IsShownOnceFramesCome_SoItCanBeHidden()
    {
        var v = new FakeView { ToggleAnswerLost = true };
        Assert.Equal(Outcome.Shown, await SimTabletPanel.ShowAsync(v.Eval, v.Toggle, v.Delay));
        Assert.Equal(1, v.Toggles);
        Assert.Equal("true", v.Mark);
        Assert.Contains(SimTabletPanel.ReleaseKeyboard, v.Evals);
    }

    [Fact]
    public async Task Hide_WhosePressLostItsAnswer_IsHiddenOnceFramesStop()
    {
        var v = new FakeView { Shown = true, Mark = "true", ToggleAnswerLost = true };
        Assert.Equal(Outcome.Hidden, await SimTabletPanel.HideAsync(v.Eval, v.Toggle, delay: v.Delay));
        Assert.Equal(1, v.Toggles);
        Assert.Equal("false", v.Mark);

        var unreached = new FakeView { Shown = true, Mark = "true", ToggleWorks = false };
        Assert.Equal(Outcome.Failed, await SimTabletPanel.HideAsync(unreached.Eval, unreached.Toggle, delay: unreached.Delay));
        Assert.Equal("true", unreached.Mark);
    }

    [Fact]
    public async Task Show_WhileTheReaderDoesNotAnswer_PressesNothing()
    {
        var v = new FakeView { ReaderAnswers = false };
        Assert.Equal(Outcome.Unknown, await SimTabletPanel.ShowAsync(v.Eval, v.Toggle, v.Delay));
        Assert.Equal(0, v.Toggles);
    }

    [Fact]
    public async Task Show_WhenTheFrameCheckGetsNoAnswer_IsUnverified_AndNeverPressedTwice()
    {
        var v = new FakeView { ProbeDiesOnPress = true };
        Assert.Equal(Outcome.Unverified, await SimTabletPanel.ShowAsync(v.Eval, v.Toggle, v.Delay));
        Assert.Equal(1, v.Toggles);
    }

    [Fact]
    public async Task Show_WhenTheTabletAlreadyShows_PressesNothing_AndNeverTakesThePilotsPanelForOurs()
    {
        // The pilot opened it from the toolbar a moment ago: a press would close it.
        var v = new FakeView { Shown = true };
        Assert.Equal(Outcome.AlreadyShown, await SimTabletPanel.ShowAsync(v.Eval, v.Toggle, v.Delay));
        Assert.Equal(0, v.Toggles);
        Assert.True(v.Shown);
        Assert.Equal("false", v.Mark);
        // So nothing hides it later.
        Assert.Equal(Outcome.AlreadyHidden, await SimTabletPanel.HideAsync(v.Eval, v.Toggle, delay: v.Delay));
        Assert.Equal(0, v.Toggles);
    }

    [Fact]
    public async Task Show_WhenTheFrameCheckBeforeThePressGetsNoAnswer_PressesNothing()
    {
        var v = new FakeView { ProbeAnswers = false };
        Assert.Equal(Outcome.Unknown, await SimTabletPanel.ShowAsync(v.Eval, v.Toggle, v.Delay));
        Assert.Equal(0, v.Toggles);
    }

    [Fact]
    public async Task Hide_APanelMsfsbaShowedThatStillShows_PressesOnce_AndCountsOnlyOnceFramesStop()
    {
        var v = new FakeView { Shown = true, Mark = "true" };
        Assert.Equal(Outcome.Hidden, await SimTabletPanel.HideAsync(v.Eval, v.Toggle, delay: v.Delay));
        Assert.Equal(1, v.Toggles);
        Assert.False(v.Shown);
        Assert.Equal("false", v.Mark);
        Assert.True(v.StampedBeforeEveryPress());
    }

    [Fact]
    public async Task Hide_WhenThePressHidesNothing_IsStillShown_AndKeepsTheMark()
    {
        var v = new FakeView { Shown = true, Mark = "true", Draws = false };
        Assert.Equal(Outcome.StillShown, await SimTabletPanel.HideAsync(v.Eval, v.Toggle, delay: v.Delay));
        Assert.Equal(1, v.Toggles);
        Assert.Equal("true", v.Mark);
    }

    [Fact]
    public async Task Hide_WhenTheCheckAfterThePressGetsNoAnswer_IsUnverified_NeverNothingPressed()
    {
        var v = new FakeView { Shown = true, Mark = "true", ProbeDiesOnPress = true };
        Assert.Equal(Outcome.Unverified, await SimTabletPanel.HideAsync(v.Eval, v.Toggle, delay: v.Delay));
        Assert.Equal(1, v.Toggles);
        Assert.Equal("true", v.Mark);
    }

    [Fact]
    public async Task Hide_OnExit_DoesNotWaitForTheFramesToStop()
    {
        var v = new FakeView { Shown = true, Mark = "true", Draws = false };
        Assert.Equal(Outcome.Hidden, await SimTabletPanel.HideAsync(v.Eval, v.Toggle, verify: false, delay: v.Delay));
        Assert.Equal(1, v.Toggles);
    }

    [Fact]
    public async Task Hide_WhenNoFramesCome_IsNeverPressed_AndKeepsTheMark_SoTheNextHideStillWorks()
    {
        // The pilot closed the panel, or the sim shows it without drawing it (paused, in a menu): the
        // two look the same from the frames, so nothing is pressed and nothing is forgotten.
        var v = new FakeView { Shown = false, Mark = "true" };
        Assert.Equal(Outcome.NotDrawn, await SimTabletPanel.HideAsync(v.Eval, v.Toggle, delay: v.Delay));
        Assert.Equal(0, v.Toggles);
        Assert.Equal("true", v.Mark);

        // The frames come again (the sim runs again, the panel was open all along): now it is hidden.
        v.Shown = true;
        Assert.Equal(Outcome.Hidden, await SimTabletPanel.HideAsync(v.Eval, v.Toggle, delay: v.Delay));
        Assert.Equal(1, v.Toggles);
        Assert.Equal("false", v.Mark);
    }

    [Fact]
    public async Task TheFrameChecks_TimeOutByTheWaitsTheyAskFor_NeverTheWallClock()
    {
        // Show with no frames: the 1 s check that none come already, the six 250 ms steps of its 1.5 s
        // check after the press, then the undo.
        var show = new FakeView { Draws = false };
        Assert.Equal(Outcome.NotShown, await SimTabletPanel.ShowAsync(show.Eval, show.Toggle, show.Delay));
        Assert.Equal(1000 + 1500, show.Waited);

        // Hide whose press hides nothing: one step to see the frames, then 2.5 s in all (0.5 s for
        // the panel's close, and checks until the time is up).
        var hide = new FakeView { Shown = true, Mark = "true", Draws = false };
        Assert.Equal(Outcome.StillShown, await SimTabletPanel.HideAsync(hide.Eval, hide.Toggle, delay: hide.Delay));
        Assert.Equal(250 + 2500, hide.Waited);
    }

    [Fact]
    public async Task Hide_APanelMsfsbaNeverShowed_IsNeverPressed()
    {
        var v = new FakeView { Shown = true, Mark = "false" };
        Assert.Equal(Outcome.AlreadyHidden, await SimTabletPanel.HideAsync(v.Eval, v.Toggle, delay: v.Delay));
        Assert.Equal(0, v.Toggles);
    }

    [Fact]
    public async Task Hide_WithNoAnswer_OrCancelled_KeepsTheMark_ToTryAgain()
    {
        var silent = new FakeView { Shown = true, Mark = "true", ReaderAnswers = false };
        Assert.Equal(Outcome.Unknown, await SimTabletPanel.HideAsync(silent.Eval, silent.Toggle, delay: silent.Delay));
        Assert.Equal(0, silent.Toggles);

        var reopened = new FakeView { Shown = true, Mark = "true" };
        Assert.Equal(Outcome.Unknown, await SimTabletPanel.HideAsync(reopened.Eval, reopened.Toggle, () => true, delay: reopened.Delay));
        Assert.Equal(0, reopened.Toggles);
        Assert.Equal("true", reopened.Mark);
    }

    private sealed class FakeToolbar : ISimToolbar
    {
        public bool Answer = true;
        public TaskCompletionSource? Hold;      // a press that has not answered yet
        public readonly List<(string Id, int? Held)> Presses = new();

        public Task<IReadOnlyList<SimPanelInfo>?> ListAsync(int? heldPageId, CancellationToken ct) => throw new NotSupportedException();
        public Task<int?> FindPanelPageAsync(string shownName, int? ignorePageId, CancellationToken ct) => throw new NotSupportedException();
        public async Task<bool> ToggleAsync(string panelId, int? heldPageId, CancellationToken ct)
        {
            Presses.Add((panelId, heldPageId));
            if (Hold != null) await Hold.Task;
            return Answer;
        }
    }

    [Fact]
    public async Task ThePress_GoesByTheTabletsPanelId_AndNamesThePageTheToolbarWindowHolds()
    {
        var toolbar = new FakeToolbar();
        Assert.True(await SimTabletPanel.ToggleAsync(toolbar, 42));
        Assert.Equal(("PANEL_EFB", (int?)42), Assert.Single(toolbar.Presses));

        toolbar.Answer = false;
        Assert.False(await SimTabletPanel.ToggleAsync(toolbar, null));
    }

    [Fact]
    public async Task ASecondPressWhileOneRuns_IsNotSent_AsItWouldUndoTheFirst()
    {
        var toolbar = new FakeToolbar { Hold = new TaskCompletionSource() };
        var first = SimTabletPanel.ToggleAsync(toolbar, null);
        Assert.False(await SimTabletPanel.ToggleAsync(toolbar, null));
        toolbar.Hold.SetResult();
        Assert.True(await first);
        Assert.Single(toolbar.Presses);
    }

    // A UI thread that has stopped pumping, as on exit while it waits for the toolbar window's own close.
    private sealed class FrozenUi : SynchronizationContext
    {
        public override void Post(SendOrPostCallback d, object? state) { }
    }

    [Fact]
    public async Task APressAskedForOnAFrozenUiThread_StillLetsTheToolbarGo()
    {
        var pages = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        int asked = 0;
        var toolbar = new CoherentSimToolbar(_ => { asked++; return pages.Task; }, (_, _, _) => Task.FromResult(""), () => "script");
        var before = SynchronizationContext.Current;
        Task<bool> press;
        try
        {
            SynchronizationContext.SetSynchronizationContext(new FrozenUi());
            press = SimTabletPanel.ToggleAsync(toolbar, null);
        }
        finally { SynchronizationContext.SetSynchronizationContext(before); }
        Assert.True(SpinWait.SpinUntil(() => Volatile.Read(ref asked) == 1, 5000));
        pages.SetResult("[]");

        // The exit's own calls on the same page: they wait for the press's lock.
        var next = Task.Run(() => toolbar.ListAsync(null, CancellationToken.None));
        Assert.Same(next, await Task.WhenAny(next, Task.Delay(5000)));
        Assert.Same(press, await Task.WhenAny(press, Task.Delay(5000)));
        Assert.False(await press);
    }

    [Fact]
    public void TheClientsActionIdxs_AreTheReadersOwn()
    {
        string agent = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Resources", "coherent-sim-tablet-agent.js"));
        int Idx(string name) => int.Parse(Regex.Match(agent, @"A\." + name + @"\s*=\s*(\d+);").Groups[1].Value);
        Assert.Equal(SimTabletPanel.ActionIdx, Idx("SHOW_TABLET_IDX"));
        Assert.Equal(SimTabletSimBriefImport.ActionIdx, Idx("SIMBRIEF_IDX"));
    }
}
