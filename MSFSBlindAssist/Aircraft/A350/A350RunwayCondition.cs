namespace MSFSBlindAssist.Aircraft.A350;

/// <summary>
/// The RWY COND / BRAKING ACTION knob of the autobrake panel, worked as the cockpit's own: a pull opens its menu, each click
/// moves the highlight by one item, a push closes the menu and takes the highlighted item (the owner's design, 2026-12-20;
/// <see cref="A350RunwayConditionKnob"/> does the work). The aircraft keeps the selection to itself: no variable gives it, so
/// the one source is the menu, which 2.0.0 draws on the E/WD with the selected row in cyan (<see cref="Display.A350RunwayConditionMenu"/>).
/// <para>Measured on 2.0.0: the pull opens the menu (it stayed open 35 s with no click); a click moves the highlight one item
/// while the menu is open, toward DRY or toward ICE, and stops at each end; a click with the menu closed does nothing; the
/// push closes the menu. Each of the three is a command flag the aircraft consumes once a frame, so two sent in one frame are
/// one: at 150 ms apart one click of five was lost (2026-10-26), 300 ms held; a PULL sent 19 ms after a PUSH left the menu
/// closed (2026-12-20).</para>
/// <para>Until 2026-12-20 the row was one pick: pull, five clicks up, n clicks down and a push as one timed sequence, with
/// nothing read. Picks made within its run cut each other short and the aircraft kept DRY unsaid; it is gone, and nothing
/// else used it (the First Officer's landing checklist only reminds of the runway condition).</para>
/// </summary>
public static class A350RunwayCondition
{
    public const string KnobId = "AIRLINER_LDG_RWY_COND_BRK_ACTION_SELECTOR";

    /// <summary>The "Runway condition" row's MSFSBA variable key: its combo's items come from the knob at run time, nothing is read
    /// through it.</summary>
    public const string Key = "A350_LDG_RWY_COND";

    /// <summary>The pull and push rows' keys, the control map's.</summary>
    public const string PullKey = "A350_LDG_RWY_COND_BRK_ACTION_SELECTOR_PULL", PushKey = "A350_LDG_RWY_COND_BRK_ACTION_SELECTOR_PUSH";

    public const string Name = "Runway condition";

    /// <summary>The Ctrl+M row of what is called out when the knob is pulled, turned or pushed in the cockpit and not from the
    /// app's rows (<see cref="A350CalloutRows.Ecam"/>). The answer to the rows' own pull, step and push is never muted by it.</summary>
    public const string MuteKey = "A350_RWY_COND_CALLOUTS", MuteLabel = "Runway condition call-outs";

    /// <summary>The least time between two sends of the knob, whichever they are: live 2026-10-26, at 150 ms one click of five was
    /// lost to a long frame.</summary>
    public const int ClickGapMs = 300;

    /// <summary>What the knob is sent, as measured on 2.0.0: the pull, the push, and one click toward DRY or toward ICE.</summary>
    public const string PullEvent = "1 (>B:" + KnobId + "_PULL_Set)", PushEvent = "1 (>B:" + KnobId + "_PUSH_Set)",
        TowardDryEvent = "1 (>B:" + KnobId + "_Set)", TowardIceEvent = "-1 (>B:" + KnobId + "_Set)";

    /// <summary>The six codes in the app's words: the code, the menu's typical description, its braking action.</summary>
    public static readonly IReadOnlyDictionary<double, string> Codes = new Dictionary<double, string>
    {
        [1] = "1, ice, poor",
        [2] = "2, standing water or slush, medium to poor",
        [3] = "3, snow or slippery when wet, medium",
        [4] = "4, compacted snow, good to medium",
        [5] = "5, wet, good",
        [6] = "6, dry",
    };

    /// <summary>The combo's items while the menu is open, in the menu's own order: DRY at the top, ICE at the bottom.</summary>
    public static readonly IReadOnlyList<KeyValuePair<double, string>> MenuItems = Codes.OrderByDescending(c => c.Key).ToList();

    /// <summary>The combo with the menu closed, dark or unreadable: no item.</summary>
    public static readonly IReadOnlyList<KeyValuePair<double, string>> NoItems = Array.Empty<KeyValuePair<double, string>>();

    public static string Words(int code) => Codes[code];

    /// <summary>After a pull (the app's or the cockpit's): the menu is open, on this code.</summary>
    public static string OpenOn(int code) => $"{Name} menu open: {Words(code)}";

    /// <summary>The menu stands on another item than the combo: a step that did not land, or the knob turned in the cockpit.</summary>
    public static string Shows(int code) => $"{Name} menu shows {Words(code)}";

    /// <summary>After a push (the app's or the cockpit's): the menu is closed, the aircraft holds this code.</summary>
    public static string Taken(int code) => $"{Name} {Words(code)}";

    public const string DidNotOpen = Name + " menu did not open.", DidNotClose = Name + " menu did not close.",
        ClosedUnread = Name + " menu closed.",
        EwdDark = Name + " menu not readable: the E/WD is dark.",
        EwdNotRead = Name + " menu not readable: the E/WD could not be read.",
        NoSelectedRow = Name + " menu not readable: no selected row was found.";
}
