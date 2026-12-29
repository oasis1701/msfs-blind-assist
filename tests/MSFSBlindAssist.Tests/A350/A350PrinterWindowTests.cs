using System.Reflection;
using System.Windows.Forms;
using MSFSBlindAssist.Aircraft.A350;
using MSFSBlindAssist.Forms.A350;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>
/// The printer window says when the printer cannot be read (review of PR 392): its box stayed empty and F5 answered nothing, which
/// sounded like a printer with no paper.
/// </summary>
public class A350PrinterWindowTests
{
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

    private readonly SpeechCapture _speech = new();
    private string? _paper;

    private A350PrinterWindow Window() => new(() => Task.FromResult(_paper), _speech);

    private static Task Refresh(A350PrinterWindow window, bool asked) =>
        (Task)typeof(A350PrinterWindow).GetMethod("RefreshAsync", Hidden)!.Invoke(window, new object[] { asked })!;

    private static string Shown(A350PrinterWindow window) => window.Controls.OfType<TextBox>().Single().Text;

    [Fact]
    public async Task A_printer_that_cannot_be_read_says_so_in_the_box()
    {
        using var window = Window();
        await Refresh(window, asked: false);
        Assert.Equal(A350PrinterWindow.Unreadable, Shown(window));
        Assert.Empty(_speech.All);   // the box is what the screen reader reads; the timer's own reads never speak
    }

    [Fact]
    public async Task F5_says_that_the_printer_cannot_be_read()
    {
        using var window = Window();
        await Refresh(window, asked: false);
        await Refresh(window, asked: true);
        Assert.Equal(new[] { A350PrinterWindow.Unreadable }, _speech.All);
    }

    [Fact]
    public async Task The_paper_replaces_the_line_once_it_can_be_read()
    {
        using var window = Window();
        await Refresh(window, asked: false);
        _paper = "";
        await Refresh(window, asked: false);
        Assert.Equal(A350Printout.Empty, Shown(window));
        _paper = "WIND UPLINK";
        await Refresh(window, asked: true);
        Assert.Equal("WIND UPLINK", Shown(window));
        Assert.Empty(_speech.All);
    }

    // A printout already shown stays: it is what the printer last printed, and only F5 says that a newer one could not be looked for.
    [Fact]
    public async Task A_printout_stays_when_a_later_read_fails()
    {
        using var window = Window();
        _paper = "WIND UPLINK";
        await Refresh(window, asked: false);
        _paper = null;
        await Refresh(window, asked: false);
        Assert.Equal("WIND UPLINK", Shown(window));
        Assert.Empty(_speech.All);
        await Refresh(window, asked: true);
        Assert.Equal("WIND UPLINK", Shown(window));
        Assert.Equal(new[] { A350PrinterWindow.Unreadable }, _speech.All);
    }
}
