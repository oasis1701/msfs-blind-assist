using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>Plan 25 Task 4: Backspace and Delete in the MFD window as the A380's MFD window has them (`FBWA380MCDUForm.PerformClear`
/// and its Delete), on the A350's own keys: the window's scratchpad box first, then the FMS message (the KCCU's CLR), then the
/// selected field (clicked, a BACKSPACE, ESC: live 2026-12-25).</summary>
public class A350MfdClearTests
{
    private static readonly MfdLine Field = new("field", "CI: 25, cyan", 300, 200);
    private static readonly MfdLine GreyField = new("field", "LEVEL: FL required, grey", 300, 240);
    private static readonly MfdLine Key = new("button", "INSERT * TMPY button, amber", 400, 500);

    // Live at Dubai, 2026-12-25: the whole text was said, and the notepad held 30 characters of it.
    [Theory]
    [InlineData("Notepad: empty", "CALL 118750 AT ENTRY POINT WHISKEY", "CALL 118750 AT ENTRY POINT WHI, cut at 30 characters")]
    [InlineData("Notepad: GATE A6, cyan", "CALL 118750 AT ENTRY POINT WHI", "CALL 118750 AT ENTRY POINT WHI")]
    [InlineData("REF IDENT: none, cyan", "CALL 118750 AT ENTRY POINT WHISKEY", "CALL 118750 AT ENTRY POINT WHISKEY")]
    public void A_note_longer_than_the_notepad_is_said_as_it_is_kept(string field, string typed, string said) =>
        Assert.Equal(said, A350MfdClear.EntrySaid(new MfdLine("field", field, 100, 100), typed));

    // ZFWCG 30.1 went out and was said, and the box stayed "required" (live 2026-12-25).
    [Theory]
    [InlineData("ZFWCG: required %", "ZFWCG: required %", "30.1", "No change, ZFWCG: required %")]
    [InlineData("ZFWCG: required %", "ZFWCG: 30.1 %", "30.1", null)]
    [InlineData("TAXI: 0.6 T", "TAXI: 0.6 T", "0.6", null)]             // the same value again: it holds it
    [InlineData("TAXI: 10 T", "TAXI: 10 T", "1", "No change, TAXI: 10 T")]
    [InlineData("VOR 1 IDENT: min", "VOR 1 IDENT: min", "MIN", null)]
    [InlineData("VOR 2 CRS: none", "VOR 2 CRS: none", "2", "No change, VOR 2 CRS: none")]   // the label's 2 is no entry
    [InlineData("TAXI: 0.6 T", null, "0.7", null)]                      // gone with its page
    public void An_entry_its_field_did_not_take_is_said(string before, string? now, string typed, string? said) =>
        Assert.Equal(said, A350MfdClear.NotTaken(new MfdLine("field", before, 100, 100),
            now == null ? null : new MfdLine("field", now, 100, 100), typed));

    public static TheoryData<string, bool, MfdLine?, bool, MfdClearAction, string?> Table => new()
    {
        // Backspace: the box's text first, whatever else.
        { "VCBI", true, Field, false, MfdClearAction.ClearScratchpadBox, "Scratchpad cleared" },
        { "VCBI", false, null, false, MfdClearAction.ClearScratchpadBox, "Scratchpad cleared" },
        // then the FMS message.
        { "", true, Field, false, MfdClearAction.ClearMessage, "Info cleared" },
        { "", true, null, false, MfdClearAction.ClearMessage, "Info cleared" },
        // then the selected line.
        { "", false, Field, false, MfdClearAction.ClearField, "Cleared" },
        // A grey field is still cleared: the FMS says if it refuses (final review: grey is inferred, never block).
        { "", false, GreyField, false, MfdClearAction.ClearField, "Cleared" },
        { "", false, Key, false, MfdClearAction.CannotBeCleared, "Cannot be cleared" },
        { "", false, null, false, MfdClearAction.KccuClr, null },
        // A box of spaces is empty (Review Focus 5).
        { "   ", false, Field, false, MfdClearAction.ClearField, "Cleared" },
        { "   ", true, Field, false, MfdClearAction.ClearMessage, "Info cleared" },
        // Delete: the selected line alone, whatever the box and the message hold.
        { "VCBI", true, Field, true, MfdClearAction.ClearField, "Cleared" },
        { "", false, GreyField, true, MfdClearAction.ClearField, "Cleared" },
        { "", true, Key, true, MfdClearAction.CannotBeCleared, "Cannot be cleared" },
        { "VCBI", true, null, true, MfdClearAction.Nothing, null },
    };

    [Theory]
    [MemberData(nameof(Table))]
    public void A_clear_does_what_the_a380_window_does(string box, bool message, MfdLine? selected, bool delete, MfdClearAction action, string? say) =>
        Assert.Equal((action, say), A350MfdClear.Decide(box, message, selected, delete));

    // Backspace removes a message only when the MFD shows one: never for an empty scratchpad, a torn read or one caught without its box.
    [Theory]
    [InlineData("Scratchpad: CHECK DATABASE CYCLE, amber", true)]
    [InlineData("Scratchpad: empty", false)]
    [InlineData("Scratchpad: CHECK IRS/AIRPORT POS, black", false)]
    [InlineData("Scratchpad: unreadable, white", false)]
    public void A_message_is_shown_only_when_the_scratchpad_holds_one(string pad, bool shown) =>
        Assert.Equal(shown, MSFSBlindAssist.Forms.A350.A350MfdWindow.MessageShown(new[] { new MfdLine("title", "INIT", 0, 0), new MfdLine("scratchpad", pad, 0, 0) }));

    [Fact]
    public void No_page_read_shows_no_message() => Assert.False(MSFSBlindAssist.Forms.A350.A350MfdWindow.MessageShown(Array.Empty<MfdLine>()));

    // While an MFD action runs, Backspace still empties the box and says what cannot be cleared; only a press waits, said aloud (final review).
    [Theory]
    [InlineData(MfdClearAction.ClearMessage, true)]
    [InlineData(MfdClearAction.ClearField, true)]
    [InlineData(MfdClearAction.KccuClr, true)]
    [InlineData(MfdClearAction.ClearScratchpadBox, false)]
    [InlineData(MfdClearAction.CannotBeCleared, false)]
    [InlineData(MfdClearAction.Nothing, false)]
    public void Only_a_press_needs_the_mfd(MfdClearAction action, bool needs) => Assert.Equal(needs, A350MfdClear.NeedsMfd(action));

    // What is said is what the page shows: V1 kept its 138 (live 2026-12-25), a VOR tuned by hand went back to the FMS's.
    [Theory]
    [InlineData("REF IDENT: NABIX, cyan", "REF IDENT: none, cyan", "Cleared")]
    [InlineData("RADIAL: 180°, cyan", "RADIAL: none°, grey", "Cleared")]
    [InlineData("AT OR BELOW: FL 200, yellow", "AT OR BELOW: FL none, yellow", "Cleared")]
    [InlineData("VOR 1 CRS: 123°, cyan", "VOR 1 CRS: empty", "Cleared")]
    [InlineData("VOR 2 FREQ: 115.70, cyan", "VOR 2 FREQ: 115.20, cyan", "Cleared, VOR 2 FREQ: 115.20")]
    [InlineData("REF IDENT: NABIX, cyan", null, "Cleared")]
    [InlineData("REF IDENT: none, cyan", "REF IDENT: none, cyan", "Cleared")]
    [InlineData("V1: 138 KT, cyan", "V1: 138 KT, cyan", null)]
    public void A_clear_says_what_the_page_shows(string before, string? now, string? said)
    {
        Assert.Equal(said, A350MfdClear.Said(new("field", before, 0, 0), now == null ? null : new("field", now, 0, 0)));
        Assert.Equal("Not cleared, V1: 138 KT", A350MfdClear.NotCleared(new("field", "V1: 138 KT, cyan", 0, 0)));
    }

    // A dimmed key is no field: the A380 window asks "a field?" before "dimmed?".
    [Fact]
    public void A_dimmed_key_cannot_be_cleared() =>
        Assert.Equal((MfdClearAction.CannotBeCleared, "Cannot be cleared"),
            A350MfdClear.Decide("", false, new MfdLine("button", "DELETE ALL * button, grey", 0, 0), delete: false));

    [Theory]
    [InlineData("Notepad: GATE A6, cyan", "GATE A6")]
    [InlineData("Notepad: GATE A6, cyan, menu open", "GATE A6")]
    [InlineData("Notepad: empty", "")]
    [InlineData("CRZ FL: FL 220, cyan", null)]
    public void The_notepads_box_is_cleared_in_its_own_way(string spoken, string? note)
    {
        var line = new MfdLine("field", spoken, 0, 0);
        Assert.Equal(note, A350MfdClear.NoteOf(line));
        Assert.Equal((note != null ? MfdClearAction.ClearNote : MfdClearAction.ClearField, "Cleared"), A350MfdClear.Decide("", false, line, true));
    }
}
