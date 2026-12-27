namespace MSFSBlindAssist.Aircraft.A350.Display;

/// <summary>The Alt+E window's text (pure): the upper display (E/WD) as the pilot sees it, the engine block, the ATC mailbox
/// drawn above the warning display, and the warning display, one line per display line, each with its colours (the mailbox's
/// lines without: <see cref="A350Mailbox.Said"/>, [A350-37]); the ECAM cursor and an action box said where they are. The unit's
/// capture holds the lower display too: its SD page and permanent data are the SD window's (<see cref="A350SdText"/>), never read
/// here. On 2.0.0 (plan v2-05) it reads the center upper unit's two displays, each in its own
/// coordinates (<see cref="A350Ewd.Read"/>).</summary>
public static class A350EwdText
{
    public static string Build(A350DrawCapture? capture) =>
        capture == null ? A350DisplayStatus.NotAvailableYet : FromView(capture, A350Ewd.Read(capture));

    /// <summary>The text from a draw already read (<paramref name="view"/> is <paramref name="capture"/>'s <see cref="A350Ewd.Read"/>),
    /// so a window that also asked whether it is powered reads it once. A dark display (<see cref="A350EwdView.EngineDark"/>,
    /// <see cref="A350EwdView.WarningDark"/>: the unit's two displays are dark apart, plan v2-01 fix round 1) says the dark line in its
    /// section, and the other reads on. A display the draw leaves out because it is starting or shown on no screen, not dark
    /// (<see cref="A350Ewd.Pair"/> leaves out both alike), says its reading's own words in its section instead
    /// (<paramref name="engineWords"/>, <paramref name="warningWords"/>: IniBuildsA350Definition.NoDisplayWords), never "no power"
    /// (review 2, Important 2).</summary>
    public static string FromView(A350DrawCapture capture, A350EwdView view, string? engineWords = null, string? warningWords = null)
    {
        // The one dark sentence of every A350 window, panel and hotkey (fix wave item 10), never a sentence of its own.
        if (!view.Powered && engineWords is null && warningWords is null) return IniBuildsA350Definition.DarkScreen;
        bool engineDark = view.EngineDark || !view.Powered, warningDark = view.WarningDark || !view.Powered;

        var mailbox = warningDark || A350Ewd.MailboxCapture(capture) is not { } box ? new List<string>()
            : A350Mailbox.Read(box).Where(l => l.Kind == "text").Select(A350Mailbox.Said).ToList();
        var o = new List<string> { "Engine display:" };
        if (engineDark) o.Add(engineWords ?? IniBuildsA350Definition.DarkScreen);
        else o.AddRange(A350SdPage.ReadEngineBlock(view.Engine).Concat(view.EngineFrames ?? Array.Empty<string>()));
        if (mailbox.Count > 0)
        {
            o.Add("Mailbox:");
            o.AddRange(mailbox);
        }
        o.Add("Warning display:");
        if (warningDark)
            return string.Join("\n", o.Append(warningWords ?? IniBuildsA350Definition.DarkScreen));
        if (view.Warning.Count == 0) o.Add("No messages");
        int top = o.Count;
        foreach (var l in view.Warning)
        {
            var marks = new List<string>();
            if (l.Selected) marks.Add(l.Choice is { } choice ? choice + " selected" : "selected");
            if (l.Box == EcamBox.ToDo) marks.Add("to do");
            if (l.Box == EcamBox.Done) marks.Add("done");
            // A waiting alert with more under it (2.0.0's white "..."): said on its line.
            o.Add(l.Spoken + (l.MoreBelow ? ", more below" : "") + (marks.Count > 0 ? " (" + string.Join(", ", marks) + ")" : ""));
        }
        // The arrows of a procedure longer than the display: up beside its title, down under everything.
        if (view.MoreAbove && o.Count > top) o.Insert(top + 1, MoreAbove);
        if (view.MoreBelow) o.Add(MoreBelow);
        return string.Join("\n", o);
    }

    internal const string MoreAbove = "More above, green", MoreBelow = "More below, green";

    /// <summary>The row the ECAM cursor is on, of the rows <see cref="Build"/> makes; null with none.</summary>
    public static string? SelectedRow(IEnumerable<string> rows) =>
        rows.FirstOrDefault(r => r.EndsWith(')') && r.LastIndexOf(" (", StringComparison.Ordinal) is var at and >= 0 && r[at..].Contains("selected", StringComparison.Ordinal));
}
