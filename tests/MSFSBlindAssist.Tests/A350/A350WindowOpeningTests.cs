using System.Reflection;
using System.Windows.Forms;
using MSFSBlindAssist.Aircraft.A350.Display;
using MSFSBlindAssist.Forms.A350;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>
/// Plan 28 Task 1 (D1): the MFD, RMP and mailbox windows open on their display. The owner's Shift+M landed on the Side box, not on
/// the MFD's list: the windows focused the list in their Load handler, before they were visible, where it does nothing. Each now
/// names the list as its first-shown focus (<see cref="Form.ActiveControl"/>); the tab order is unchanged.
/// </summary>
public class A350WindowOpeningTests
{
    private static readonly MethodInfo ProcessCmdKey =
        typeof(Form).GetMethod("ProcessCmdKey", BindingFlags.Instance | BindingFlags.NonPublic)!;

    private static bool Press(Form w, Keys key) => (bool)ProcessCmdKey.Invoke(w, new object[] { new Message(), key })!;

    private static A350MfdWindow NewMfd() => new(_ => null, _ => Task.FromResult<A350DrawCapture?>(null), _ => false,
        new A350MfdInput(_ => { }, _ => Task.FromResult<A350ScreenReading?>(null), (_, _) => Task.FromResult<bool?>(null)), new SpeechCapture());

    private static A350RmpWindow NewRmp() => new(_ => null, _ => Task.FromResult<A350DrawCapture?>(null), _ => false, _ => { }, new SpeechCapture());

    private static A350MailboxWindow NewMailbox() => new(() => null, () => Task.FromResult<A350ScreenReading?>(null),
        new A350MailboxInput(_ => { }, _ => Task.FromResult<A350ScreenReading?>(null)), new SpeechCapture());

    [Fact]
    public void The_mfd_window_starts_on_its_display()
    {
        using var w = NewMfd();
        Assert.Same(w.DisplayList, w.ActiveControl);
        Assert.Equal("MFD display", w.DisplayList.AccessibleName);
    }

    [Fact]
    public void The_bracketed_page_buttons_have_plain_names()
    {
        using var w = NewMfd();
        var buttons = w.Controls.OfType<FlowLayoutPanel>().Single().Controls.OfType<Button>().ToList();
        Assert.Equal(A350MfdWindow.PageButtons.Count, buttons.Count);
        string NameOf(string prefix) => buttons.Single(b => b.Text.StartsWith(prefix, StringComparison.Ordinal)).AccessibleName ?? "";
        Assert.Equal("C/L MENU", NameOf("C/L MENU"));
        // SEC went to Alt+Shift+F and the leftover DATA key left (2026-11-27): SEC's text is its name, with no letter to underline.
        foreach (var b in buttons.Where(b => b.Text != "SEC")) Assert.Contains('&', b.Text);
        // Only the bracketed one carries a name: a name shadows the text for the screen reader.
        Assert.Equal(1, buttons.Count(b => !string.IsNullOrEmpty(b.AccessibleName)));
    }

    [Fact]
    public void The_rmp_window_starts_on_its_display()
    {
        using var w = NewRmp();
        Assert.Same(w.DisplayList, w.ActiveControl);
    }

    [Fact]
    public void The_mailbox_window_starts_on_its_display()
    {
        using var w = NewMailbox();
        Assert.Same(w.DisplayList, w.ActiveControl);
    }

    [Fact]
    public void Escape_closes_a_window_with_no_list_open()
    {
        var mfd = NewMfd();
        Assert.True(Press(mfd, Keys.Escape));
        Assert.True(mfd.IsDisposed);
        var rmp = NewRmp();
        Assert.True(Press(rmp, Keys.Escape));
        Assert.True(rmp.IsDisposed);
    }

    // Deferred 1: the four list windows open through one helper, which keeps the window to give the foreground back to by
    // A350FcuWindowBase.ReturnTo's rule: the one in front as a window opens, kept while its key brings an open window forward.
    [Fact]
    public void The_list_windows_open_through_one_helper()
    {
        Assert.Equal((IntPtr)7, A350FcuWindowBase.ReturnTo(visible: false, previous: (IntPtr)3, foreground: (IntPtr)7));
        Assert.Equal((IntPtr)3, A350FcuWindowBase.ReturnTo(visible: true, previous: (IntPtr)3, foreground: (IntPtr)7));
        foreach (var file in new[] { "A350NdWindow.cs", "A350MfdWindow.cs", "A350RmpWindow.cs", "A350MailboxWindow.cs" })
        {
            string text = File.ReadAllText(Path.Combine(ClaudeContextBudgetTests.RepoRoot(), "MSFSBlindAssist", "Forms", "A350", file));
            Assert.Contains("public void ShowForm() => _previousWindow = A350WindowOpening.Show(this, _previousWindow, _list);", text);
            Assert.DoesNotContain("GetForegroundWindow", text);
        }
    }

    [Fact]
    public void Escape_in_a_filled_scratchpad_still_only_empties_it()
    {
        using var w = NewMfd();
        var scratchpad = w.Controls.OfType<TextBox>().Single();
        scratchpad.Text = "123";
        w.ActiveControl = scratchpad;
        Assert.True(Press(w, Keys.Escape));
        Assert.Equal("", scratchpad.Text);
        Assert.False(w.IsDisposed);
    }
}
