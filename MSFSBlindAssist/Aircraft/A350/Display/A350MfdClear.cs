using System.Text.RegularExpressions;

namespace MSFSBlindAssist.Aircraft.A350.Display;

/// <summary>What Backspace or Delete does in the MFD window (<see cref="A350MfdClear.Decide"/>).</summary>
public enum MfdClearAction { ClearScratchpadBox, ClearMessage, ClearField, ClearNote, CannotBeCleared, KccuClr, Nothing }

/// <summary>
/// Backspace and Delete in the MFD window as the A380's MFD window has them (plan 25; `FBWA380MCDUForm.PerformClear` and its
/// Delete), on the A350's own keys. Backspace empties the window's scratchpad box when it holds text, else removes the FMS
/// message (the KCCU's CLR, `docs/inibuilds-a350.md`), else clears the selected field (a click, a BACKSPACE, ESC:
/// <see cref="A350MfdInput.ClearAsync"/>), else, with no line, presses the KCCU's CLR. Delete clears the selected field alone. A
/// line that is no field "cannot be cleared". A grey field is cleared all the same: on the A350 grey is a colour the reader infers,
/// not the A380's disabled flag, so the FMS says if it refuses (final review; never block).
/// </summary>
public static class A350MfdClear
{
    /// <summary>Whether an outcome presses the MFD, and so waits on an action already running (the window says so aloud); emptying
    /// the window's box and saying what cannot be cleared never wait.</summary>
    public static bool NeedsMfd(MfdClearAction action) =>
        action is MfdClearAction.ClearMessage or MfdClearAction.ClearField or MfdClearAction.ClearNote or MfdClearAction.KccuClr;

    /// <summary>The text of the notepad's box, "" when it is empty; null for any other line. The box takes the word CLR for a note
    /// (live 2026-12-25), so it is emptied by <see cref="A350MfdInput.ClearNoteAsync"/>.</summary>
    public static string? NoteOf(MfdLine line)
    {
        if (line.Kind != "field" || !line.Spoken.StartsWith(A350MfdPage.NotepadLabel, StringComparison.Ordinal)) return null;
        string note = line.Spoken[A350MfdPage.NotepadLabel.Length..].Split(',')[0];   // its colour, and an open list's words
        return note == "empty" ? "" : note;
    }

    /// <summary>The most characters the notepad's box holds; the aircraft drops the rest (live 2026-12-25: of 33 typed, 30 stood in it and 30
    /// BACKSPACEs emptied it).</summary>
    public const int NoteLength = 30;

    /// <summary>What an entry says as it is sent: what was typed, and of a longer note only what the notepad keeps.</summary>
    public static string EntrySaid(MfdLine line, string typed) => NoteOf(line) == null || typed.Length <= NoteLength ? typed
        : FormattableString.Invariant($"{typed[..NoteLength]}, cut at {NoteLength} characters");

    /// <summary>What a clear says once the page shows it, for the field as it read <paramref name="before"/> and as it reads
    /// <paramref name="now"/> (null when it is gone with its page): "Cleared", with the FMS's own value where one came back ("Cleared, VOR 2
    /// FREQ: 115.20"); null while the field reads as before. One that was empty is cleared.</summary>
    public static string? Said(MfdLine before, MfdLine? now)
    {
        if (now == null || IsEmpty(now)) return "Cleared";
        return Words(now) == Words(before) ? null : $"Cleared, {Words(now)}";
    }

    /// <summary>What a clear says when the field kept its value (PERF's V1 takes another and is never empty again, live 2026-12-25).</summary>
    public static string NotCleared(MfdLine field) => $"Not cleared, {Words(field)}";

    /// <summary>What an entry says when its field reads as it did <paramref name="before"/> and holds nothing of what was typed, else null: the
    /// echo of the typing alone sounded the same for a value the FMS had dropped (ZFWCG 30.1, still "required", live 2026-12-25). "No
    /// change" is true too of the same value typed in another form. A field gone with its page is no longer this entry's to judge.</summary>
    public static string? NotTaken(MfdLine before, MfdLine? now, string typed) =>
        before.Kind == "field" && now != null && Words(now) == Words(before)
        && Value(before) is var held && !held.Equals(typed, StringComparison.OrdinalIgnoreCase)
        && !held.Split(' ').Contains(typed, StringComparer.OrdinalIgnoreCase)
            ? $"No change, {Words(before)}" : null;

    /// <summary>What a field holds, without its label ("VOR 2 CRS" is no 2 typed into it).</summary>
    private static string Value(MfdLine field) => Words(field) is var words && words.IndexOf(": ", StringComparison.Ordinal) is var at and >= 0
        ? words[(at + 2)..] : words;

    private static string Words(MfdLine field) => field.Spoken.Split(',')[0];

    private static bool IsEmpty(MfdLine field) => Regex.IsMatch(Words(field), @": (?:[A-Z]+ )?(?:none|empty|required)\b");

    /// <param name="scratchpadBox">The window's scratchpad box (only spaces is empty).</param>
    /// <param name="messageShown">Whether the MFD shows an FMS message in its scratchpad.</param>
    /// <param name="selected">The list's selected line, or null.</param>
    /// <param name="delete">Delete rather than Backspace.</param>
    public static (MfdClearAction Action, string? Say) Decide(string scratchpadBox, bool messageShown, MfdLine? selected, bool delete)
    {
        if (!delete)
        {
            if (!string.IsNullOrWhiteSpace(scratchpadBox)) return (MfdClearAction.ClearScratchpadBox, "Scratchpad cleared");
            if (messageShown) return (MfdClearAction.ClearMessage, "Info cleared");
        }
        if (selected == null) return delete ? (MfdClearAction.Nothing, null) : (MfdClearAction.KccuClr, null);
        if (selected.Kind != "field") return (MfdClearAction.CannotBeCleared, "Cannot be cleared");
        return (NoteOf(selected) != null ? MfdClearAction.ClearNote : MfdClearAction.ClearField, "Cleared");
    }
}
