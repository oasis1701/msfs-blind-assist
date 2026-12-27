using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.Aircraft.A350;
using MSFSBlindAssist.Aircraft.A350.Display;
using MSFSBlindAssist.Utils.Logging;

namespace MSFSBlindAssist.Aircraft;

/// <summary>The refuel panel's own display (docs/inibuilds-a350.md, "The refuel panel"): the preselected quantity stands nowhere else.</summary>
public partial class IniBuildsA350Definition
{
    internal const string RefuelDisplayKey = "A350_DISP_REFUEL", RefuelPreselectedKey = "A350_STAT_REFUEL_PRESELECTED";

    /// <summary>How long after the switch is let go the display is read: the last step lands within a frame or two of it.</summary>
    internal const int PreselectReadBackMs = 700;

    /// <summary>A fresh draw of the display for a test; null in the app, which asks the reader.</summary>
    internal Func<Task<A350DrawCapture?>>? DrawRefuelDisplay { get; set; }

    /// <summary>Counts the preselect switch's presses and let-goes, both ways.</summary>
    private int _preselectMoves;

    private static A350DisplayPanel RefuelDisplay => DisplayPanels.Single(d => d.Key == RefuelDisplayKey);

    /// <summary>The "Preselected quantity" line: which way the switch is held (<paramref name="heldTo"/>: 2 up, 1 at rest, 0 down) and the
    /// quantity from the display's latest draw, in the aircraft's unit as the tanks beside it.</summary>
    private string PreselectedLine(double heldTo)
    {
        string? held = heldTo >= 1.5 ? "Increasing" : heldTo < 0.5 ? "Decreasing" : null;
        var capture = PanelCapture(RefuelDisplay);
        string quantity = PreselectedWords(capture)
            ?? (capture is null ? NotAvailableNow() : A350RefuelDisplay.NoQuantity(capture) ?? "Not available yet");
        return held is null ? quantity : $"{held}, {GoingOn(quantity)}";
    }

    /// <summary>Words that go on after a comma: in lower case, but a name such as "A350" keeps its capital.</summary>
    internal static string GoingOn(string words) =>
        words.Length > 1 && char.IsLower(words[1]) ? char.ToLowerInvariant(words[0]) + words[1..] : words;

    private string? PreselectedWords(A350DrawCapture? capture) =>
        capture is not null && A350RefuelDisplay.PreselectedKilograms(capture) is int kilograms
            && _sim is { } sim && Cached(sim, KeyForInput(A350StatusLines.MetricVar)) is double metric
            ? A350StatusLines.Weight(kilograms, Math.Abs(metric - 1) < 0.5) : null;

    /// <summary>The preselect switch was let go: the quantity it stopped at, which a sighted pilot sees run while holding it. Silent when it
    /// cannot be read (the status line says why) and when the switch was worked again meanwhile, either way: the later let-go says it.</summary>
    private async Task SayPreselectedAsync(ScreenReaderAnnouncer announcer)
    {
        int moves = _preselectMoves;
        try
        {
            await Delay(PreselectReadBackMs);
            var capture = await (DrawRefuelDisplay?.Invoke() ?? FreshPanelCaptureAsync(RefuelDisplay));
            if (moves == _preselectMoves && PreselectedWords(capture) is { } words) announcer.Announce("Preselected quantity: " + words);
        }
        catch (Exception ex)
        {
            Log.Error("A350", "the preselected quantity could not be read back", ex);
        }
    }
}
