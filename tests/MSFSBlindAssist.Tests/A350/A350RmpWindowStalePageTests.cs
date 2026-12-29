using System.Windows.Forms;
using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.Aircraft.A350;
using MSFSBlindAssist.Aircraft.A350.Display;
using MSFSBlindAssist.Forms.A350;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>
/// Final review I3 (review 2, Important 1): the RMP window acted from a page it no longer showed. With no draw young enough (after a
/// flight load, or while the RMP's draw keeps failing) the list showed one "not available" row but kept the last page's lines, so Enter
/// on that row pressed the old page's first line key on the real RMP, or typed the entry into its field, with no word said; a key's
/// read-back on a dark RMP kept a page of lines too. A row that shows no RMP screen presses nothing and types nothing.
/// </summary>
public class A350RmpWindowStalePageTests
{
    private static readonly System.Reflection.MethodInfo ProcessKey =
        typeof(A350RmpWindow).GetMethod("ProcessCmdKey", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;

    private static bool Press(A350RmpWindow window, Keys keys) => (bool)ProcessKey.Invoke(window, new object[] { new Message(), keys })!;

    // A page of lines that act (its second line presses LSK1); Enter on its first line, a title with no key, loads the VHF entry with
    // a line select key. Either is a press on the real RMP.
    private static readonly A350DrawCapture Menu = A350Fixtures.Capture("v2_rmp1_menu.json");

    [Fact]
    public async Task Enter_on_the_not_available_row_presses_nothing()
    {
        A350DrawCapture? latest = Menu;
        var sent = new List<string>();
        var speech = new SpeechCapture();
        using var window = new A350RmpWindow(_ => latest, _ => Task.FromResult<A350DrawCapture?>(null), _ => false,
            rpn => { lock (sent) sent.Add(rpn); }, speech);
        Press(window, Keys.F5);
        await Until(() => window.ShownLines.Count > 0);   // the menu page shown, its lines acted on

        latest = null;   // no draw young enough: a flight load, or the RMP's draw failing for 30 s
        Press(window, Keys.F5);
        await Until(() => window.DisplayList.Items.Count == 1 && window.DisplayList.Items[0] as string == IniBuildsA350Definition.NotAvailableYet);
        window.DisplayList.SelectedIndex = 0;
        lock (sent) Assert.Empty(sent);
        Assert.True(Press(window, Keys.Enter));
        await Task.Delay(500);   // longer than a key and its gap
        lock (sent) Assert.Empty(sent);
        Assert.Empty(window.ShownLines);   // nothing left of the page shown before
    }

    [Fact]
    public async Task Enter_on_a_dark_rmp_after_a_keys_read_back_presses_nothing()
    {
        bool dark = false;
        var sent = new List<string>();
        var speech = new SpeechCapture();
        using var window = new A350RmpWindow(_ => null, _ => Task.FromResult<A350DrawCapture?>(Menu), _ => dark,
            rpn => { lock (sent) sent.Add(rpn); }, speech)
        {
            Delay = _ => Task.CompletedTask,
        };
        Press(window, Keys.F5);
        await Until(() => window.ShownLines.Count > 1);   // the menu page shown, its lines acted on

        dark = true;   // its BRT/OFF knob turned off
        Press(window, Keys.Alt | Keys.V);   // a page key: its read-back draws the RMP again, and finds it dark
        await Until(() => { lock (speech.All) return speech.All.Count > 0; });
        Assert.Equal(new[] { IniBuildsA350Definition.DarkScreen }, window.ShownLines);
        lock (sent) sent.Clear();
        window.DisplayList.SelectedIndex = 0;
        Assert.True(Press(window, Keys.Enter));
        await Task.Delay(500);
        lock (sent) Assert.Empty(sent);
    }

    private static async Task Until(Func<bool> met)
    {
        var limit = DateTime.UtcNow.AddSeconds(20);
        while (!met())
        {
            Assert.True(DateTime.UtcNow < limit, "the window never got that far");
            await Task.Delay(20);
        }
    }
}
