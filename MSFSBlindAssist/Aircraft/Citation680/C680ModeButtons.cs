using MSFSBlindAssist.Hotkeys;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Aircraft.Citation680;

/// <summary>What a Ctrl+P press the screen reader never read does next (<see cref="C680FocusedPress.Step"/>).</summary>
internal enum C680UnreadPressStep
{
    /// <summary>Its row has not landed yet: look again.</summary>
    Wait,
    /// <summary>Its row is on the value the press asked for: say it.</summary>
    Speak,
    /// <summary>The echo window is over: the row speaks for itself now, so say nothing.</summary>
    Drop,
}

/// <summary>
/// A press of the FOCUSED Ctrl+P button: the row it marked in MainForm's echo window with the value it should land on
/// (null when it marked none), the FMA mode it told (null for none), and when. The screen reader confirms it by
/// reading the button's new name; if the window closes first, <see cref="SkywardC680Definition.ConfirmUnreadPresses"/>
/// confirms it instead.
/// </summary>
internal sealed record C680FocusedPress(string? Row, double Expected, string? FmaLabel, long AtMs)
{
    /// <summary>How often an unread press looks at its row.</summary>
    public const int PollMs = 100;

    /// <summary>
    /// Speak once the row is on the press's value, until the echo window (<see cref="C680FmaAnnouncer.PressEchoMs"/>,
    /// as MainForm's) and one look after it are over; then the row was not held back and spoke itself. Pure.
    /// </summary>
    public static C680UnreadPressStep Step(C680FocusedPress press, double? rowValue, long nowMs)
        => nowMs - press.AtMs >= C680FmaAnnouncer.PressEchoMs + PollMs ? C680UnreadPressStep.Drop
            : rowValue is { } v && Math.Abs(v - press.Expected) < 0.001 ? C680UnreadPressStep.Speak
            : C680UnreadPressStep.Wait;

    /// <summary>The row's own line for the value, as its announcement says it: "AP: On". Pure.</summary>
    public static string Line(SimVarDefinition row, double value)
        => $"{row.DisplayName}: {(row.ValueDescriptions.TryGetValue(Math.Round(value), out var word) ? word : value > 0.5 ? "On" : "Off")}";
}

/// <summary>
/// One GMC 7200 button as a window shows it: its name, the panel row a press writes (<see cref="C680Commands.For"/>,
/// [C680-1]), whether the press toggles that row (the pick is the opposite of its state), the row its state is read
/// from when the press row has none of its own (VNAV, AT), and the Alt letter it carries in this window.
/// </summary>
public sealed record C680ModeButton(string Name, string Key, bool Toggle, string? StateKey, char Letter)
{
    /// <summary>
    /// The button's text with its mnemonic: the letter's first place in the name ("F&amp;LC"), or after it in brackets
    /// when the name has no such letter ("ALT (&amp;H)"), the Windows convention. The screen reader says the Alt key itself.
    /// </summary>
    public string Text
    {
        get
        {
            int at = Name.IndexOf(Letter.ToString(), StringComparison.OrdinalIgnoreCase);
            return at >= 0 ? Name.Insert(at, "&") : $"{Name} (&{char.ToUpperInvariant(Letter)})";
        }
    }

    /// <summary>The name the screen reader reads: the mnemonic's ampersand removed, and a bracketed letter dropped
    /// (the reader says "Alt+U" itself, <see cref="Forms.MnemonicLabel.Spoken"/>).</summary>
    public string Label => Forms.MnemonicLabel.Spoken(Text);

    /// <summary>The row whose words show the button's state, or null for a press with none (TO/GA, the disconnects).</summary>
    public string? StateRow => StateKey ?? (Toggle ? Key : null);
}

/// <summary>
/// The autopilot buttons each C680 window carries, with their Alt letters, as the Boeings, the 757 and the DA40 put
/// mode buttons in their Ctrl+A / H / S / V value windows and Alt letters on their Ctrl+P window
/// (C680-FINDINGS/autopilot-readouts-comparison.md): Alt+H hold, Alt+L level change, Alt+V vertical speed as the
/// Boeings choose them. Pure: the letters are pinned by tests, one per window, and the hotkey guide lists them.
/// </summary>
public static class C680ModeButtons
{
    // Each GMC button once: its name in the windows, the row it writes, whether a press toggles it, its state row.
    private static readonly (string Name, string Key, bool Toggle, string? StateKey)
        Ap = ("AP", "C680_AP_MASTER", true, null), Yd = ("YD", "C680_AP_YD", true, null),
        FdLeft = ("FD Left", "C680_AP_FD_L", true, null), FdRight = ("FD Right", "C680_AP_FD_R", true, null),
        Hdg = ("HDG", "C680_AP_HDG", true, null), Nav = ("NAV", "C680_AP_NAV", true, null),
        Apr = ("APR", "C680_AP_APR", true, null), Bc = ("BC", "C680_AP_BC", true, null),
        Alt = ("ALT", "C680_AP_ALT", true, null), Vs = ("VS", "C680_AP_VS", true, null),
        Flc = ("FLC", "C680_AP_FLC", true, null), Vnav = ("VNAV", "C680_AP_VNAV", false, "C680_AP_VNAV_STATE"),
        Toga = ("TO/GA", "C680_TOGA", false, null), At = ("AT", "C680_AT_ARM", false, "C680_AT_STATUS"),
        AtDisc = ("AT Disconnect", "C680_AT_DISC", false, null), ApDisc = ("AP Disconnect", "C680_AP_DISC", false, null),
        SpeedSource = ("Speed Source", "C680_AP_SPD_MANUAL", true, null),
        SpeedUnits = ("Speed Units", SkywardC680Definition.SpeedUnitsKey, false, SkywardC680Definition.SpeedUnitsRowKey);

    private static C680ModeButton With((string Name, string Key, bool Toggle, string? StateKey) b, char letter)
        => new(b.Name, b.Key, b.Toggle, b.StateKey, letter);

    /// <summary>
    /// The Ctrl+P window's buttons, each with its Alt letter: the GMC's order, with the autothrottle after AP and YD
    /// and before the flight directors (the owner, 2026-12-23: the three engage buttons together).
    /// </summary>
    public static IReadOnlyList<C680ModeButton> AutopilotWindow { get; } = new[]
    {
        With(Ap, 'A'), With(Yd, 'Y'), With(At, 'U'), With(FdLeft, 'F'), With(FdRight, 'R'),
        With(Hdg, 'H'), With(Nav, 'N'), With(Apr, 'P'), With(Bc, 'B'),
        With(Alt, 'E'), With(Vs, 'V'), With(Flc, 'L'), With(Vnav, 'G'),
        With(Toga, 'T'), With(AtDisc, 'I'), With(ApDisc, 'D'),
        With(SpeedSource, 'M'),
    };

    /// <summary>The APR button's row: whether the approach mode is on (armed or active).</summary>
    public static string ApproachKey => Apr.Key;

    /// <summary>The Ctrl+P window's Close button letter (Escape closes it too).</summary>
    public const char AutopilotWindowCloseLetter = 'C';

    /// <summary>The mode buttons of the Ctrl+A, Ctrl+H, Ctrl+S and Ctrl+V windows; none for any other action.</summary>
    public static IReadOnlyList<C680ModeButton> ForTargetWindow(HotkeyAction action) => action switch
    {
        HotkeyAction.FCUSetAltitude => new[] { With(Alt, 'H'), With(Flc, 'L'), With(Vs, 'V'), With(Vnav, 'N') },
        HotkeyAction.FCUSetHeading => new[] { With(Hdg, 'H'), With(Nav, 'N'), With(Apr, 'P'), With(Bc, 'B') },
        HotkeyAction.FCUSetSpeed => new[] { With(Flc, 'L'), With(SpeedSource, 'M'), With(SpeedUnits, 'U') },
        HotkeyAction.FCUSetVS => new[] { With(Vs, 'V'), With(Alt, 'H') },
        _ => Array.Empty<C680ModeButton>(),
    };

    /// <summary>
    /// A mode button's state in the FMA's own words, as the DA40's buttons read theirs (the user's ask, 2026-12-11), from
    /// the PFD's slot texts only (<see cref="C680FmaReading"/>): NAV and BC the lateral mode, armed first ("FMS armed",
    /// "LOC"); APR the lateral mode and the approach's vertical one ("LOC, GS armed", then "LOC, GS"); ALT the vertical
    /// mode it holds or captures ("ALTS"). "" when the FMA says nothing for it, and for every other button: the caller
    /// then shows the row's own words. Call only with the button's row on. NAV with APR also on says nothing of its own:
    /// the approach then owns the lateral slot. <paramref name="approachVertical"/> is the approach's vertical mode last
    /// seen armed (<see cref="ApproachVertical"/>), which tells its capture ("GS") from another vertical mode. Pure.
    /// </summary>
    public static string StateFromFma(string key, C680FmaReading fma, bool approachOn, string approachVertical)
    {
        static string Part(string slot, bool armed) => C680FmaSpeech.Spoken(slot) + (armed ? " armed" : "");
        string lateral = fma.LateralArmed.Length > 0 ? Part(fma.LateralArmed, true)
            : fma.LateralActive.Length > 0 ? Part(fma.LateralActive, false) : "";
        if (key == Nav.Key) return approachOn ? "" : lateral;
        if (key == Bc.Key) return lateral;
        if (key == Alt.Key) return fma.VerticalActive.Length > 0 ? Part(fma.VerticalActive, false) : "";
        if (key != Apr.Key) return "";
        var parts = new List<string>();
        if (lateral.Length > 0) parts.Add(lateral);
        if (fma.ApproachArmed.Length > 0) parts.Add(Part(fma.ApproachArmed, true));
        else if (approachVertical.Length > 0 && C680FmaSpeech.BecameActive(approachVertical, fma.VerticalActive))
            parts.Add(Part(fma.VerticalActive, false));
        return string.Join(", ", parts);
    }

    /// <summary>
    /// What the button named <paramref name="label"/> reads once its mode is on, part by part ("LOC armed", "GS armed"
    /// for APR; "FMS armed" for NAV; "ALTS" for ALT): the FMA line leaves these out after a press of that button the
    /// screen reader read, since the button's new name says them (<see cref="C680FmaSpeech.Change(C680FmaReading, C680FmaReading, IReadOnlyCollection{string}, out IReadOnlyCollection{string}, IReadOnlyCollection{string}?)"/>).
    /// None for a button that words nothing from the FMA. Pure.
    /// </summary>
    public static IReadOnlyList<string> EchoParts(string label, C680FmaReading after)
    {
        var button = AutopilotWindow.FirstOrDefault(b => b.Name == label);
        if (button is null) return Array.Empty<string>();
        string words = StateFromFma(button.Key, after, approachOn: button.Key == Apr.Key, approachVertical: "");
        return words.Length == 0 ? Array.Empty<string>() : words.Split(", ");
    }

    // The mode buttons whose state the FMA words: the GMC's modes (VNAV by its manager's state row).
    private static readonly HashSet<string> ModeWordRows = new(StringComparer.Ordinal)
        { Hdg.Key, Nav.Key, Apr.Key, Bc.Key, Alt.Key, Vs.Key, Flc.Key, Vnav.StateKey! };

    /// <summary>Whether <paramref name="row"/> is a mode button's state, said in <see cref="Words"/>.</summary>
    public static bool UsesModeWords(string row) => ModeWordRows.Contains(row);

    /// <summary>The row a VNAV press is read from (the VNAV manager's state: 0 Disabled, 1 Off, 2 On).</summary>
    public static string VnavStateKey => Vnav.StateKey!;

    /// <summary>
    /// A mode button's state as the panel button and the Ctrl+P window both say it (the owner, 2026-12-15: "armed, on or
    /// off; look at approach for an example"): the FMA's own words where it has more to say (APR "LOC, GS armed", NAV
    /// "FMS armed", ALT "ALTS", <see cref="StateFromFma"/>), else "Armed" while the FMA shows the mode armed only, "On"
    /// while it is on, "Off" while it is off. VNAV is "On" while the FMA flies a VNAV vertical mode (VPATH, VALT …),
    /// "Armed" while it is enabled and flies none, "Off", and "Disabled" as its manager names that. With the FMA unread
    /// a mode that is on is "On". Pure.
    /// </summary>
    public static string Words(string key, double value, C680FmaReading? fma, bool approachOn, string approachVertical)
    {
        if (key == Vnav.StateKey)
        {
            int state = (int)Math.Round(value);
            if (state <= 0) return "Disabled";
            if (state == 1) return Off;
            return fma is null || IsVnavActive(fma.VerticalActive) ? On : Armed;
        }
        if (value < 0.5) return Off;
        if (fma is null) return On;
        string modes = StateFromFma(key, fma, approachOn, approachVertical);
        if (modes.Length > 0) return modes;
        string label = key == Hdg.Key ? Hdg.Name : key == Vs.Key ? Vs.Name : key == Flc.Key ? Flc.Name : "";
        bool armedOnly = label.Length > 0
            && (fma.LateralArmed == label || fma.VerticalArmed == label)
            && fma.LateralActive != label && fma.VerticalActive != label;
        return armedOnly ? Armed : On;
    }

    private const string On = "On", Off = "Off", Armed = "Armed";

    /// <summary>VNAV flies the vertical mode: the PFD draws its V before an active vertical mode ("VPATH"), never "VS" itself.</summary>
    private static bool IsVnavActive(string verticalActive)
        => verticalActive.Length > 1 && verticalActive[0] == 'V' && verticalActive != Vs.Name;

    /// <summary>
    /// The approach's vertical mode as last seen armed, kept while APR is on (the FMA's approach slot empties as the mode
    /// captures), cleared when it goes off. Pure.
    /// </summary>
    public static string ApproachVertical(string remembered, C680FmaReading fma, bool approachOn)
        => !approachOn ? "" : fma.ApproachArmed.Length > 0 ? fma.ApproachArmed : remembered;

    /// <summary>The target windows that carry mode buttons.</summary>
    public static IReadOnlyList<HotkeyAction> TargetWindows { get; } =
        new[] { HotkeyAction.FCUSetAltitude, HotkeyAction.FCUSetHeading, HotkeyAction.FCUSetSpeed, HotkeyAction.FCUSetVS };
}
