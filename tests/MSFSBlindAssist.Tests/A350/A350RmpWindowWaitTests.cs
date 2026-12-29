using System.Windows.Forms;
using MSFSBlindAssist.Aircraft.A350;
using MSFSBlindAssist.Aircraft.A350.Display;
using MSFSBlindAssist.Forms.A350;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>
/// Plan 28's sim checks of 2026-11-26 (S2): after a page key, an arrow, LOAD or MSG CLR the RMP window polls the RMP's screen and reads
/// back as soon as it differs from the screen before the key; "screen unchanged" only after it has not changed for 1500 ms. One read-back
/// per press: a newer key supersedes an older wait, and a closed window says nothing. The window's clock is the test's: each of its
/// waits moves the clock on by what it asked for.
/// </summary>
public class A350RmpWindowWaitTests
{
    private static readonly System.Reflection.MethodInfo ProcessKey =
        typeof(A350RmpWindow).GetMethod("ProcessCmdKey", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;

    private static bool Press(A350RmpWindow window, Keys keys) => (bool)ProcessKey.Invoke(window, new object[] { new Message(), keys })!;

    private static readonly A350DrawCapture VhfPage = A350Fixtures.Capture("v2_rmp1_vhf.json");
    private static readonly A350DrawCapture SquawkPage = A350Fixtures.Capture("v2_rmp1_sqwk.json");

    /// <summary>A window on a fake RMP: <paramref name="screen"/> is what the RMP draws at a time on the window's clock.</summary>
    private sealed class Rig : IDisposable
    {
        private long _now;
        public long Now { get { lock (this) return _now; } }
        public long? KeyAt;   // the clock when the key reached the RMP
        public readonly List<int> Drawn = new();   // the RMPs drawn, in order
        public readonly SpeechCapture Speech = new();
        public readonly A350RmpWindow Window;

        public Rig(Func<Rig, A350DrawCapture> screen, int realMs = 1)
        {
            Window = new A350RmpWindow(_ => null, rmp => { lock (Drawn) Drawn.Add(rmp); return Task.FromResult<A350DrawCapture?>(screen(this)); }, _ => false,
                _ => { lock (this) KeyAt ??= _now; }, Speech)
            {
                Clock = () => Now,
                Delay = async ms => { await Task.Delay(realMs); lock (this) _now += ms; },
            };
        }

        public long SinceKey => Now - (KeyAt ?? 0);

        public List<string> Said { get { lock (Speech.All) return Speech.All.ToList(); } }

        public void Dispose() => Window.Dispose();
    }

    private static async Task Shown(Rig rig)
    {
        Press(rig.Window, Keys.F5);
        await Until(() => rig.Window.ShownLines.Count > 0);
        rig.KeyAt = null;
    }

    [Fact]
    public async Task A_screen_that_changes_600_ms_after_the_key_is_read_back()
    {
        using var rig = new Rig(r => r.KeyAt is long at && r.Now - at >= 600 ? SquawkPage : VhfPage);
        await Shown(rig);
        var before = rig.Window.ShownLines.ToList();
        Press(rig.Window, Keys.Alt | Keys.Q);
        await Until(() => rig.Said.Count > 0);
        var after = A350RmpWindow.Lines(SquawkPage, false);
        Assert.Equal(new[] { A350Rmp.PageReadBack("SQWK", before, after) }, rig.Said);
        Assert.DoesNotContain("unchanged", rig.Said[0]);
        Assert.InRange(rig.SinceKey, 600, 1499);   // as soon as it changed, not after the whole wait
        await Task.Delay(100);
        Assert.Single(rig.Said);
    }

    [Fact]
    public async Task A_screen_that_never_changes_says_unchanged_after_the_whole_wait()
    {
        using var rig = new Rig(_ => VhfPage);
        await Shown(rig);
        Press(rig.Window, Keys.Alt | Keys.O);
        await Until(() => rig.Said.Count > 0);
        Assert.Equal(new[] { "LOAD: screen unchanged" }, rig.Said);
        Assert.True(rig.SinceKey >= 1500, $"said after {rig.SinceKey} ms");
    }

    [Fact]
    public async Task A_newer_key_supersedes_an_older_wait()
    {
        using var rig = new Rig(_ => VhfPage);
        await Shown(rig);
        Press(rig.Window, Keys.Alt | Keys.Q);
        Press(rig.Window, Keys.Alt | Keys.V);
        await Until(() => rig.Said.Count > 0);
        await Task.Delay(300);
        Assert.Equal(new[] { "VHF page: screen unchanged" }, rig.Said);
    }

    // Whole-branch review 2026-11-13's guard, alone (review fix round 1): with another RMP picked while the wait runs, the wait draws
    // no RMP and says nothing, neither RMP 1's screen nor RMP 2's as what RMP 1's key changed.
    [Fact]
    public async Task Another_rmp_picked_during_the_wait_draws_and_says_nothing()
    {
        using var rig = new Rig(_ => VhfPage);
        await Shown(rig);
        lock (rig.Drawn) rig.Drawn.Clear();
        Press(rig.Window, Keys.Alt | Keys.Q);
        await Until(() => rig.KeyAt != null);   // sent; the wait starts a key gap later
        rig.Window.SideBox.SelectedIndex = 1;
        await Task.Delay(800);                  // the whole wait, on the rig's clock, many times over
        lock (rig.Drawn) Assert.Empty(rig.Drawn);
        Assert.Empty(rig.Said);
    }

    [Fact]
    public async Task A_closed_window_reads_nothing_back()
    {
        using var rig = new Rig(_ => VhfPage, realMs: 40);   // the whole wait takes about 400 ms here
        await Shown(rig);
        Press(rig.Window, Keys.Control | Keys.Down);
        await Until(() => rig.KeyAt != null);
        rig.Window.Dispose();
        await Task.Delay(800);
        Assert.Empty(rig.Said);
    }

    private static async Task Until(Func<bool> met)
    {
        var limit = DateTime.UtcNow.AddSeconds(20);
        while (!met())
        {
            Assert.True(DateTime.UtcNow < limit, "the window never got that far");
            await Task.Delay(10);
        }
    }
}
