using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.Hotkeys;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Aircraft;

/// <summary>
/// The A350's display windows (plan 26), the Fenix's and the PMDG 737's: each display key opens a live window of its display with the
/// controls that change it (Forms/A350/A350DisplayWindow.cs). This part gives each window its feed, the background monitor's draws and
/// the reader its status display uses, and opens it on its key (<see cref="A350.A350Hotkeys.DisplayWindows"/>).
/// </summary>
public partial class IniBuildsA350Definition
{
    /// <summary>A display's feed from its status display entries (<see cref="DisplayPanels"/>), one per side in order: the monitor's
    /// latest draw as the entry's reader reads it (which keeps it read while the window reads it), a fresh one, whether it is dark (from
    /// its draw), and its status display's reader.</summary>
    internal Forms.A350.A350DisplayFeed DisplayFeed(params string[] panels)
    {
        var sides = panels.Select(p => DisplayPanels.Single(d => d.Panel == p)).ToArray();
        A350DisplayPanel Of(int side) => sides[Math.Clamp(side, 0, sides.Length - 1)];
        return new Forms.A350.A350DisplayFeed(
            side => NowhereSaid(Of(side)) is null ? PanelCapture(Of(side)) : null,   // nothing drawn: the window says why
            side => FreshPanelCaptureAsync(Of(side)),
            side => IsDark(Of(side)),
            (capture, side) => ReadDisplay(Of(side), capture))
        {
            Said = side => ScreenSaid(Of(side)),
            Crash = CrashSentence,
            Refused = DisplaysRefused,
        };
    }

    /// <summary>The service's sentence about where a screen's display is (<see cref="A350ScreenReading.Said"/>), null at home and for a gauge.</summary>
    private string? ScreenSaid(A350DisplayPanel d) =>
        d.Gauge is null && Pfd?.Latest(d.Screens[0]) is { Said: { } said } ? said : null;

    /// <summary>The sentence of a display with nothing drawn that is not dark: its unit starting, no unit showing it, or the units
    /// unread; null otherwise.</summary>
    private string? NowhereSaid(A350DisplayPanel d) =>
        d.Gauge is null && Pfd?.Latest(d.Screens[0]) is { Shown: null, Dark: false, Said: { } said } ? said : null;

    /// <summary>The sentences of where the center upper unit's <paramref name="screens"/> are shown (<see cref="A350ScreenReading.Said"/>:
    /// "On the center lower screen." for a display moved, the reason for one shown nowhere), each once, in order; null at home.</summary>
    private string? EwdSaid(params A350.Display.A350Screen[] screens)
    {
        if (Pfd is not { } pfd) return null;
        var said = screens.Select(s => pfd.Latest(s)?.Said).OfType<string>().Distinct(StringComparer.Ordinal).ToList();
        return said.Count == 0 ? null : string.Join(" ", said);
    }

    /// <summary>Whether every one of <paramref name="screens"/> is drawn nowhere without being dark (its unit starting, no unit showing
    /// it): the window shows no draw then, only its first line saying why (as <see cref="DisplayFeed"/>'s windows do).</summary>
    private bool EwdNowhere(params A350.Display.A350Screen[] screens) =>
        Pfd is { } pfd && screens.All(s => pfd.Latest(s) is { Shown: null, Dark: false, Said: not null });

    /// <summary>The page the SD shows (INI_ECAM_ACTIVE_PAGE), or null while unread.</summary>
    private double? SdPageShown() => _sim is { } sim ? Cached(sim, SdPageKey) : null;

    /// <summary>"display off" (the window then says <see cref="DarkScreen"/>) for a draw of the center upper unit showing no power, else null.</summary>
    private string? EwdUnread(A350.Display.A350DrawCapture capture) =>
        EwdView(capture).Powered ? null : A350.Display.A350DisplayRows.DisplayOff;

    /// <summary>How long an ECAM key's press holds the page variable's STATUS at most.</summary>
    internal const long SdKeyHoldMs = 1500;

    private (long At, double? Page, int? Drawn)? _sdKeyPressed;   // the UI thread's own
    private int? _sdDrawnLast;   // the page the SD draw last read showed (the UI thread's own)

    /// <summary>Whether <paramref name="varKey"/> is a row of the ECAM control panel (its page keys, CLEAR, RCL, the SD knob, the
    /// wheels) or the SD page selector: a press of one may change the SD's page.</summary>
    private static bool IsEcamKey(string varKey) => varKey.StartsWith("A350_ECAM_", StringComparison.Ordinal) || varKey == SdPageKey;

    /// <summary>An ECAM key pressed, through the panel's write path (the panel's, a window's or a hotkey's press: <c>HandleUIVariableSet</c>,
    /// on the UI thread), with the page the variable said and the page the SD's draw showed then.</summary>
    private void SdKeyPressed() => _sdKeyPressed = (Clock(), SdPageShown(), _sdDrawnLast);

    /// <summary>Whether the page variable's STATUS stands for a draw showing <paramref name="drawn"/> (re-review M1): leaving STATUS the
    /// draw shows the new page a moment before the variable leaves 14, and one draw cannot tell "STATUS showing the Engine page" from
    /// "ENG just pressed". After an ECAM key's press, a draw showing another page than the draw showed then is read as itself, until the
    /// variable has changed or <see cref="SdKeyHoldMs"/> on; a key that changed nothing (T.O CONFIG, a wheel step) leaves STATUS
    /// standing (review m1).</summary>
    private bool StatusStands(double? variable, int? drawn)
    {
        if (_sdKeyPressed is not { } key) return true;
        if (Clock() - key.At >= SdKeyHoldMs || variable != key.Page)
        {
            _sdKeyPressed = null;
            return true;
        }
        return drawn == key.Drawn;
    }

    /// <summary>The page to read a draw's SD by: the page the draw shows, else the variable (<c>A350SdText.PageToRead</c>). A draw whose
    /// title names no page MSFSBA reads (<c>A350SdPage.UnknownTitle</c>) is read as the unreadable page even while the variable
    /// is unread, so the window refuses it in words with its title as drawn, never "not read yet" (plan v2-05 Task 4's review).</summary>
    private double? SdPageToRead(A350.Display.A350DrawCapture capture)
    {
        var rows = EwdView(capture).SystemDisplay;
        var drawn = A350.Display.A350SdPage.PageOf(rows);
        var variable = SdPageShown();
        bool stands = StatusStands(variable, drawn);
        _sdDrawnLast = drawn;
        if (variable is null && drawn is null && A350.Display.A350SdPage.UnknownTitle(rows) is not null)
            return A350.Display.A350SdText.UnreadablePage;
        return A350.Display.A350SdText.PageToRead(drawn, variable, stands);
    }

    /// <summary>The E/WD window's feed: the upper display as <c>A350EwdText</c> reads it (the engine block, the mailbox and the warning display;
    /// the SD page and permanent data are the SD window's), from the unit's two screens' own readings (plan v2-05 Task 3: the engine and
    /// warning display, the system display), dark (<see cref="DarkScreen"/>) while the draw shown has no power. Its first line says where a moved display
    /// is, once for both (plan v2-05 Task 9, as plan 04's PFD and ND windows do). A display starting or shown on no screen while the
    /// other is drawn is said in its own section in the reading's words (<see cref="NoDisplayWords"/>), never as dark and never in the
    /// first line as well: one cause for one display (review 2, Important 2).</summary>
    internal Forms.A350.A350DisplayFeed EwdFeed() => new(
        _ => EwdNowhere(EwdScreens) ? null : EwdDraw(),   // nothing drawn: the window says why
        _ => FreshEwdDrawAsync(),
        _ => false,   // each display's darkness is its own section's (A350EwdView.EngineDark, WarningDark); no power at all: Unread
        (capture, _) => TextLines(A350.Display.A350EwdText.FromView(capture, EwdView(capture),
            EwdNoDisplayWords(A350.Display.A350Screen.EngineWarning), EwdNoDisplayWords(A350.Display.A350Screen.SystemDisplay))))
    {
        // No power at all is "display off" only while neither display is starting or shown nowhere: that one's section says so.
        Unread = (capture, _) => EwdNoDisplayWords(EwdScreens[0]) is null && EwdNoDisplayWords(EwdScreens[1]) is null ? EwdUnread(capture) : null,
        // Both drawn nowhere: no draw, the first line alone says why; else only where a display drawn is shown away from home.
        Said = _ => EwdNowhere(EwdScreens) ? EwdSaid(EwdScreens) : EwdSaid(EwdScreens.Where(s => Pfd?.Latest(s) is { Shown: not null }).ToArray()),
        Crash = CrashSentence,
        Refused = DisplaysRefused,
    };

    /// <summary>The words a center upper display's latest reading says in place of its lines while it is starting, shown on no screen or
    /// unreadable (<see cref="NoDisplayWords"/>); null while it is drawn, dark or unread.</summary>
    private string? EwdNoDisplayWords(A350.Display.A350Screen screen) => NoDisplayWords(Pfd?.Latest(screen));

    private static readonly A350.Display.A350Screen[] EwdScreens = { A350.Display.A350Screen.EngineWarning, A350.Display.A350Screen.SystemDisplay };

    private readonly object _ewdGate = new();
    private (A350.Display.A350ScreenReading? Ewd, A350.Display.A350ScreenReading? Sd, A350.Display.A350DrawCapture? Pair) _ewdPair;

    /// <summary>The unit's latest draw for the E/WD (<see cref="A350.Display.A350Ewd.Pair"/> of its two screens' latest readings): the same
    /// capture while they are the same readings, as a window tells the latest from a fresh draw by identity; null while one is unread.</summary>
    internal A350.Display.A350DrawCapture? EwdDraw()
    {
        if (Pfd is not { } pfd) return null;
        var ewd = pfd.Latest(EwdScreens[0]);
        var sd = pfd.Latest(EwdScreens[1]);
        lock (_ewdGate)
        {
            if (_ewdPair.Pair is { } kept && ReferenceEquals(_ewdPair.Ewd, ewd) && ReferenceEquals(_ewdPair.Sd, sd)) return kept;
            var pair = A350.Display.A350Ewd.Pair(new[] { ewd, sd });
            _ewdPair = (ewd, sd, pair);
            return pair;
        }
    }

    /// <summary>What the exit planner says when the FMS did not answer in time or the question failed.</summary>
    internal const string LandingRunwayNotRead = "The FMS landing runway could not be read.";

    /// <summary>What it says when the aircraft lists no arrival: it answers alike with none entered and with its airport map not loaded.</summary>
    internal const string NoArrivalInFms = "No landing runway from the FMS: no arrival entered, or its airport map is not loaded yet.";

    /// <summary>The airport and runway the FMS flight plan lands on, for the Landing Exit Planner. What the aircraft does not say within
    /// <paramref name="wait"/> is null, with the reason to tell the pilot.</summary>
    public async Task<Services.AircraftLanding> LandingRunwayAsync(TimeSpan wait)
    {
        if (Displays is not { } displays) return new(null, null, NotAvailableNow());
        try
        {
            var asked = displays.ArrivalRunwaysAsync();
            if (await Task.WhenAny(asked, Task.Delay(wait)) != asked) return new(null, null, LandingRunwayNotRead);
            return await asked switch
            {
                { Airport: { Length: > 0 } airport, Landing: { Length: > 0 } runway } => new(airport, runway, null),
                { Airport: { Length: > 0 } airport } => new(airport, null, $"The FMS has no landing runway at {airport} yet: check the runway box."),
                _ => new(null, null, displays.State == A350.Display.A350DisplayState.Ready ? NoArrivalInFms : NotAvailableNow()),
            };
        }
        catch (Exception ex)
        {
            MSFSBlindAssist.Utils.Logging.Log.Debug("A350", $"Landing runway for the exit planner not read: {ex.Message}");
            return new(null, null, LandingRunwayNotRead);
        }
    }

    /// <summary>A fresh draw of the unit's two screens for the E/WD, in one new reading; null with no reader running or a screen unread.</summary>
    private async Task<A350.Display.A350DrawCapture?> FreshEwdDrawAsync() =>
        Displays is { } service && await service.ReadAsync(EwdScreens) is { } readings ? A350.Display.A350Ewd.Pair(readings) : null;

    private (A350.Display.A350DrawCapture? Capture, A350.Display.A350EwdView? View) _ewdView;   // the UI thread's own

    /// <summary>The E/WD's draw read once, whoever reads it (whether it is powered, its text): kept by the draw's identity.</summary>
    internal A350.Display.A350EwdView EwdView(A350.Display.A350DrawCapture capture)
    {
        if (ReferenceEquals(_ewdView.Capture, capture) && _ewdView.View is { } kept) return kept;
        var view = A350.Display.A350Ewd.Read(capture);
        _ewdView = (capture, view);
        return view;
    }

    /// <summary>The SD window's own symbol hold (the status display keeps its own, <c>_statusDisplaySymbols</c>): a symbol caught turning is
    /// said as this window's read before said it, never as the status display's.</summary>
    private readonly A350.Display.A350SymbolHold _sdWindowSymbols = new();

    /// <summary>The SD window's symbol hold (tests).</summary>
    internal A350.Display.A350SymbolHold SdWindowSymbols => _sdWindowSymbols;

    /// <summary>The SD window's feed: the page its draw shows as <c>A350SdText</c> reads it; "not read yet" while neither the draw shown
    /// nor the variable names a page (never a guessed page, re-review M3/M4: judged on the draw shown, so a press's fresh draw that names
    /// its page is read). Whenever it reads no page (display off, no page named) its symbol hold ends, so a symbol caught turning when a
    /// page comes back is never said as the page read before. Its page and permanent data are drawn by the engine and warning display
    /// (measured, plan v2-01): its first line says where that display is when moved (plan v2-05 Task 9).</summary>
    internal Forms.A350.A350DisplayFeed SdFeed() => new(
        _ => EwdNowhere(A350.Display.A350Screen.EngineWarning) ? null : EwdDraw(),   // nothing drawn: the window says why
        _ => FreshEwdDrawAsync(),
        _ => false,   // the display's power is its draw's own: Unread
        (c, _) =>
        {
            if (SdPageToRead(c) is double page) return TextLines(A350.Display.A350SdText.Build(c, EwdView(c), page, _sdWindowSymbols, PackColour, Streamed));
            _sdWindowSymbols.Forget();
            return Array.Empty<string>();
        })
    {
        // Off with the engine and warning display alone.
        Unread = (c, _) =>
        {
            var unread = EwdUnread(c)
                ?? (EwdView(c).EngineDark ? A350.Display.A350DisplayRows.DisplayOff : null)
                ?? (SdPageToRead(c) is null ? A350.Display.A350DisplayRows.NotReadYet : null);
            if (unread != null) _sdWindowSymbols.Forget();
            return unread;
        },
        Said = _ => EwdSaid(A350.Display.A350Screen.EngineWarning),
        Crash = CrashSentence,
        Refused = DisplaysRefused,
    };

    /// <summary>The SND window's feed: the standby navigation display, and "not fitted" while the aircraft is built without it
    /// (<c>INI_OPTION_FO_ISIS</c> 0; on 2.0.0 the livery's choice, shown greyed on the tablet's Settings page under Equipment as
    /// "Standby Nav Display: Covered"), as its panel's rows refuse then. Not fitted, its gauge draws nothing at all.</summary>
    internal Forms.A350.A350DisplayFeed SndFeed()
    {
        var snd = DisplayPanels.First(d => d.Key == SndDisplayKey);
        // The one sentence (A350Options.StandbyNavigationDisplayNotFitted); the window's rows ask it before their dark test.
        return DisplayFeed("Standby navigation display") with { Unavailable = _ => NotFittedSentence(snd) };
    }

    /// <summary>A reader's text as the window's rows: one a line, blank lines left out.</summary>
    private static IReadOnlyList<string> TextLines(string text) =>
        text.Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Length > 0).ToList();


    /// <summary>The windows list's entries (input Ctrl+Shift+F), as the Fenix's list holds its display windows with its other windows:
    /// every A350 window, the displays first, each naming the key that opens it too.</summary>
    internal IReadOnlyList<Forms.A350.A350WindowEntry> WindowEntries(SimConnectManager simConnect, ScreenReaderAnnouncer announcer,
        System.Windows.Forms.Form parentForm, HotkeyManager hotkeyManager)
    {
        Forms.A350.A350WindowEntry Display(string name, string description) =>
            new(name, description, () => ShowDisplayWindow(name, simConnect, announcer));
        return new[]
        {
            Display("PFD", "The captain's or the first officer's PFD, live, with the FD, LS, VV, baro and QNH. Also output Alt+P."),
            Display("ND", "The ND with every function of it: the airport map, BTV, mode and range, every EFIS button. Also output Alt+N."),
            Display("E/WD", "The engine and warning display, live, with the ECAM keys that act on it. Also output Alt+E."),
            Display("SD", "The system display, live, with the ECAM page keys and the SD knob. Also output Alt+S."),
            Display("ISIS", "The standby flight display, live, with its keys and QNH. Also output Alt+I."),
            Display("SND", "The standby navigation display, live, with its keys and knob. Also output Alt+Shift+N."),
            new Forms.A350.A350WindowEntry("MFD", "The MFD: the flight management pages, the checklists and the datalink. Also input Shift+M.",
                () => ShowMfdWindow(simConnect, announcer, hotkeyManager, page: null)),
            new Forms.A350.A350WindowEntry("RMP", "The radio management panels: the radios, the transponder. Also input Ctrl+Shift+R.",
                () => ShowRmpWindow(simConnect, announcer)),
            new Forms.A350.A350WindowEntry("Mailbox", "The ATC mailbox: the message it shows and its buttons. Also input Ctrl+Shift+D.",
                () => ShowMailboxWindow(simConnect, announcer)),
            new Forms.A350.A350WindowEntry("FAP", "The flight attendant panel: cabin lights, temperature, doors and slides, water and waste, Cabin Ready.",
                () => (parentForm as MainForm)?.ShowA350FapDialog()),
            new Forms.A350.A350WindowEntry("Printer", "What the printer last printed.",
                () => ShowTrackedWindow(() => new Forms.A350.A350PrinterWindow(A350.A350Printout.ReadAsync, announcer), w => w.ShowForm())),
            new Forms.A350.A350WindowEntry("EFB", "The captain's EFB tablet: flight planning, ground operations, failures, settings and its other pages. Also input Shift+T.",
                () => (parentForm as MainForm)?.ShowA350EfbDialog(firstOfficer: false)),
            new Forms.A350.A350WindowEntry("EFB (First Officer)", "The first officer's EFB tablet. Also input Ctrl+Shift+T.",
                () => (parentForm as MainForm)?.ShowA350EfbDialog(firstOfficer: true)),
            new Forms.A350.A350WindowEntry("OIS", "The captain's OIS: the flight operations menu, T.O Perf, LDG Perf, Loadsheet, Terml Chart, Enroute, Flt Folder and Flt Ops Sts. Also input Alt+T.",
                () => (parentForm as MainForm)?.ShowA350OisDialog(firstOfficer: false)),
            new Forms.A350.A350WindowEntry("OIS (First Officer)", "The first officer's OIS. Also input Alt+Shift+T.",
                () => (parentForm as MainForm)?.ShowA350OisDialog(firstOfficer: true)),
        };
    }

    /// <summary>The panel rows that show or hide each EFB tablet in the cockpit: their variables
    /// <c>L:INI_EFB_HIDE_CLICKSPOT_LEFT</c> and <c>_RIGHT</c> read 0 shown, 1 hidden.</summary>
    internal static string EfbHideRow(bool firstOfficer) => firstOfficer ? "A350_EFB_HIDE_R" : "A350_EFB_HIDE_L";

    /// <summary>The tablet window's gate lines and button.</summary>
    internal const string TabletOff = "Tablet off", TabletHidden = "Tablet hidden in the cockpit", SwitchTabletOn = "Switch the tablet on";

    /// <summary>The EFB tablet window's gate (plan v2-08): what it shows instead of a page nobody can see, null while the page is
    /// read. Hidden first, as a hidden tablet cannot be seen to be off: its button is the side's visibility row and shows the tablet;
    /// then off (the tablet's own cover, which <paramref name="off"/> reports from the page), its button switches the tablet on as a
    /// pilot does, by a press on the cover. An unread hide variable leaves the gate open for it.</summary>
    internal static EfbGate? TabletGate(double? hidden, bool off, string hiddenRowName, Action showTablet, Action switchOn)
    {
        if (hidden is >= 0.5) return new EfbGate(TabletHidden, hiddenRowName, showTablet);
        if (off) return new EfbGate(TabletOff, SwitchTabletOn, switchOn);
        return null;
    }

    /// <summary>The side's tablet gate as the window's client asks it (any thread, so it reads only the variable cache and
    /// <paramref name="tabletOff"/>): the hide row's variable through the definition's own reads, the row pressed to Shown through
    /// its own write path, the call a panel press makes, and armed as the window's echo ([A350-17]: the window's page coming back is
    /// what the pilot hears). The button is named by the row's name, its side kept ([A350-25]: a window keeps the name).</summary>
    internal Func<EfbGate?> EfbTabletGate(bool firstOfficer, Func<bool> tabletOff, Action switchOn, SimConnectManager simConnect,
        ScreenReaderAnnouncer announcer)
    {
        string row = EfbHideRow(firstOfficer);
        string name = GetVariables().TryGetValue(row, out var def) ? def.DisplayName : row;
        void ShowTablet()
        {
            ArmWindowEcho(row);
            PressRow(row, simConnect, announcer, 0);
        }
        return () => TabletGate(Cached(simConnect, row), tabletOff(), name, ShowTablet, switchOn);
    }

    // ---- the OIS follows its display unit (plan v2-07 Task 10) ----

    /// <summary>The OIS window's gate lines (exact copy; the controller's table of plan v2-07 Task 10).</summary>
    internal const string OisScreenOff = "Screen off",
        OisScreenStarting = "Screen starting: its safety test takes up to 30 seconds",
        OisScreenFailed = "Screen failed",
        OisShowsFirstOfficers = "Not shown: this screen shows the first officer's OIS",
        OisShowsCaptains = "Not shown: this screen shows the captain's OIS",
        OisShowsFlightDisplays = "Not shown: its screen shows the flight displays";

    /// <summary>The variables a side's OIS is placed by, all <c>L:INI_DU_…</c>: its place (<c>OIS_x_POS</c>: 0 the side's own outer
    /// screen, 3 the center lower screen), whether its outer screen shows the unit's own drawing instead (<c>OUTER_x_VIS</c>), the
    /// side's VIEW OFFSIDE key lit (<c>VIEW_OFFSIDE_ON_x</c>: its outer screen shows the other side's OIS), and its DISPLAY CYCLE key
    /// available (<c>DISPLAY_CYCLE_AVAIL_x</c>).</summary>
    internal static (string Pos, string OuterVis, string ViewOffsideOn, string DisplayCycleAvail) OisPlaceVars(bool firstOfficer) =>
        firstOfficer
            ? ("INI_DU_OIS_R_POS", "INI_DU_OUTER_R_VIS", "INI_DU_VIEW_OFFSIDE_ON_RIGHT", "INI_DU_DISPLAY_CYCLE_AVAIL_R")
            : ("INI_DU_OIS_L_POS", "INI_DU_OUTER_L_VIS", "INI_DU_VIEW_OFFSIDE_ON_LEFT", "INI_DU_DISPLAY_CYCLE_AVAIL_L");

    /// <summary>The eight variables of both sides, registered by <see cref="BuildVariables"/>.</summary>
    internal static IEnumerable<string> AllOisPlaceVars() =>
        new[] { false, true }.SelectMany(fo => { var v = OisPlaceVars(fo); return new[] { v.Pos, v.OuterVis, v.ViewOffsideOn, v.DisplayCycleAvail }; });

    /// <summary>The panel rows the OIS window's gate offers: the side's VIEW OFFSIDE key and its DISPLAY CYCLE key.</summary>
    internal static string OisViewOffsideRow(bool firstOfficer) => firstOfficer ? "A350_OIS_VIEW_OFFSIDE_RIGHT" : "A350_OIS_VIEW_OFFSIDE_LEFT";
    internal static string OisDisplayCycleRow(bool firstOfficer) =>
        firstOfficer ? "A350_OIS_DISPLAY_TRANSFER_DISPLAY_CYCLE_RIGHT" : "A350_OIS_DISPLAY_TRANSFER_DISPLAY_CYCLE_LEFT";

    /// <summary>One side's place variables as read, each null while never delivered.</summary>
    internal readonly record struct OisReading(double? Pos, double? OuterVis, double? ViewOffsideOn, double? DisplayCycleAvail);

    /// <summary>Where a side's OIS is: <paramref name="Said"/> the gate's sentence (null: the gate is open), <paramref name="Row"/> the
    /// panel row its one button presses (null: no button), <paramref name="Where"/> the line put first on an open page (null: none).</summary>
    internal sealed record OisPlace(string? Said, string? Row, string? Where);

    private static readonly OisPlace OisOpen = new(null, null, null);

    /// <summary>The OIS window's gate, as the table of plan v2-07 Task 10 rules it, first match wins: anything the row needs unread,
    /// open; a place other than 0 (the side's own outer unit) or 3 (the center lower unit), open with no place line; the unit at the
    /// place off (its power key), starting or failed (no button: the power key is a toggle, a press while starting switches it off
    /// again, and nothing says a press repairs a failed unit); at the own outer unit, VIEW OFFSIDE lit (the side's key: its outer
    /// screen shows the other side's OIS), then the outer screen showing the unit's own drawing (DISPLAY CYCLE while it is
    /// available); otherwise open, with "On the center lower screen." at the center lower unit. Pure.</summary>
    internal static OisPlace OisPlaceOf(bool firstOfficer, OisReading side, Func<A350.Display.A350Unit, A350.Display.A350UnitState?> stateOf)
    {
        static bool Is(double value, double target) => Math.Abs(value - target) < 0.5;
        static bool Lit(double value) => value >= 0.5;

        if (side.Pos is not double pos) return OisOpen;
        var own = firstOfficer ? A350.Display.A350Unit.OuterRight : A350.Display.A350Unit.OuterLeft;
        A350.Display.A350Unit unit;
        if (Is(pos, 0)) unit = own;
        else if (Is(pos, 3)) unit = A350.Display.A350Unit.CenterLower;
        else return OisOpen;   // 1 and 2 were never seen: where they put the OIS is not known

        switch (stateOf(unit))
        {
            case null: return OisOpen;
            case A350.Display.A350UnitState.Off:
                return new(OisScreenOff, A350.Display.A350UnitStates.PowerKeys.First(k => k.Value == unit).Key, null);
            case A350.Display.A350UnitState.Starting: return new(OisScreenStarting, null, null);
            case A350.Display.A350UnitState.Failed: return new(OisScreenFailed, null, null);
            case A350.Display.A350UnitState.On: break;
            default: return OisOpen;
        }

        if (unit != own)
            return new(null, null, A350.Display.A350UnitTables.Elsewhere(
                firstOfficer ? A350.Display.A350Screen.FirstOfficerOis : A350.Display.A350Screen.CaptainOis, unit));

        if (side.ViewOffsideOn is not double viewOffside) return OisOpen;
        if (Lit(viewOffside))
            return new(firstOfficer ? OisShowsCaptains : OisShowsFirstOfficers, OisViewOffsideRow(firstOfficer), null);
        if (side.OuterVis is not double outerVis || side.DisplayCycleAvail is not double cycleAvail) return OisOpen;
        if (Lit(outerVis))
            return new(OisShowsFlightDisplays, Lit(cycleAvail) ? OisDisplayCycleRow(firstOfficer) : null, null);
        return OisOpen;
    }

    /// <summary>Whether the center lower screen shows an OIS: either side's place (<c>OIS_x_POS</c>) within 0.5 of 3, the test
    /// <see cref="OisPlaceOf"/> makes. A place never delivered (null) or any other value: not covered. The display service places no
    /// display on the center lower unit while it is covered [A350-36]. Pure.</summary>
    internal static bool CenterLowerShowsOis(double? captainPos, double? firstOfficerPos) =>
        captainPos is double c && Math.Abs(c - 3) < 0.5 || firstOfficerPos is double f && Math.Abs(f - 3) < 0.5;

    /// <summary>The gate a place closes (null while it is open): its sentence, and its one button named by
    /// <paramref name="nameOf"/> (the row's own name) that runs <paramref name="press"/> on its row.</summary>
    internal static EfbGate? OisGateOf(OisPlace place, Func<string, string> nameOf, Action<string> press)
    {
        if (place.Said is not { } said) return null;
        if (place.Row is not { } row) return new EfbGate(said);
        return new EfbGate(said, nameOf(row), () => press(row));
    }

    /// <summary>The side's OIS place as the window's client asks it (any thread: it reads only the variable cache and the units'
    /// thread-safe states). The variables' keys are looked up once, here.</summary>
    private Func<OisPlace> OisPlaceReader(bool firstOfficer, SimConnectManager simConnect)
    {
        var (pos, outerVis, viewOffside, cycleAvail) = OisPlaceVars(firstOfficer);
        var keys = (Pos: KeyForInput(pos), OuterVis: KeyForInput(outerVis), ViewOffside: KeyForInput(viewOffside), CycleAvail: KeyForInput(cycleAvail));
        // The units' states while their readings go on (UnitStateNow): a stale "Off" withholds no page (review 4, Minor 9).
        return () => OisPlaceOf(firstOfficer,
            new OisReading(Cached(simConnect, keys.Pos), Cached(simConnect, keys.OuterVis), Cached(simConnect, keys.ViewOffside),
                Cached(simConnect, keys.CycleAvail)),
            UnitStateNow);
    }

    /// <summary>The side's OIS gate as the window's client asks it (any thread). Its button presses the row through its own write
    /// path, the call a panel press makes, armed as the window's echo ([A350-17]), named by the row's name with its side kept
    /// ([A350-25]: a window keeps the name), never a second spelling ([A350-28]).</summary>
    internal Func<EfbGate?> EfbOisGate(bool firstOfficer, SimConnectManager simConnect, ScreenReaderAnnouncer announcer)
    {
        var place = OisPlaceReader(firstOfficer, simConnect);
        var vars = GetVariables();
        string NameOf(string row) => vars.TryGetValue(row, out var def) ? def.DisplayName : row;
        void Press(string row)
        {
            ArmWindowEcho(row);
            PressRow(row, simConnect, announcer, 1);
        }
        return () => OisGateOf(place(), NameOf, Press);
    }

    /// <summary>The line the side's OIS window puts first on an open page (any thread): "On the center lower screen." while it is
    /// shown there, else null.</summary>
    internal Func<string?> EfbOisWhere(bool firstOfficer, SimConnectManager simConnect)
    {
        var place = OisPlaceReader(firstOfficer, simConnect);
        return () => place() is { Said: null, Where: { } where } ? where : null;
    }

    /// <summary>Opens, or brings forward, the window of <paramref name="display"/> ("PFD" and the rest).</summary>
    private void ShowDisplayWindow(string display, SimConnectManager simConnect, ScreenReaderAnnouncer announcer)
    {
        var rows = new Forms.A350.A350WindowRows(this, simConnect, announcer);
        switch (display)
        {
            case "PFD":
                ShowTrackedWindow(() => new Forms.A350.A350PfdWindow(DisplayFeed("Captain PFD", "First Officer PFD"), rows), w => w.ShowForm());
                break;
            case "E/WD":
                ShowTrackedWindow(() => new Forms.A350.A350EwdWindow(EwdFeed(), rows, line => announcer.Announce(line)), w => w.ShowForm());
                break;
            case "SD":
                ShowTrackedWindow(() => new Forms.A350.A350SdWindow(SdFeed(), rows), w => w.ShowForm());
                break;
            case "ISIS":
                ShowTrackedWindow(() => new Forms.A350.A350IsisWindow(DisplayFeed("Standby flight display"), rows), w => w.ShowForm());
                break;
            case "SND":
                ShowTrackedWindow(() => new Forms.A350.A350SndWindow(SndFeed(), rows), w => w.ShowForm());
                break;
            // The ND with every function of it (the owner: "the nd plus all its functions in one place"): its airport map, BTV, mode
            // and range, every EFIS button. Ctrl+Shift+B, the A380's airport map key, no longer opens it.
            // Each ND and PFD its screen's own capture (plan v2-04 Task 5): the PFD's for BTV's autobrake word.
            case "ND":
                var nd = DisplayFeed("Captain ND", "First Officer ND");
                var pfd = DisplayFeed("Captain PFD", "First Officer PFD");
                ShowTrackedWindow(
                    () => new Forms.A350.A350NdWindow(nd.Latest, nd.DrawNow, nd.Dark,
                        NewNdInput(simConnect), announcer,
                        (side, mode, position) =>
                        {
                            ArmWindowEcho(Forms.A350.A350NdWindow.KnobRow(side, mode));
                            PressRow(Forms.A350.A350NdWindow.KnobRow(side, mode), simConnect, announcer, position);
                        },
                        (side, mode) => ToggleState(Forms.A350.A350NdWindow.KnobRow(side, mode), simConnect),
                        // BTV's arming (plan 08): the A/BRK pushbutton, the Autobrake panel's own row.
                        () => PressRow("A350_LDG_AUTO_BRK", simConnect, announcer, 1),
                        rows,
                        // The exit list's source [A350-23]: the aircraft's own exit lines, read afresh.
                        () => Displays?.LandingExitsAsync() ?? Task.FromResult<A350.Display.A350LandingExits?>(null),
                        pfd.Latest, pfd.DrawNow, nd.Said, CrashSentence, DisplaysRefused,
                        // The FCU's TRK/FPA selection, which the ND's draw cannot show: its selected mark then reads "Selected track"
                        // (the owner, 2026-12-20, check 25). Already streamed for the FCU windows and call-outs: no new registration.
                        // The same test as the Displays panels' ND (TrackSelected), so the mark never reads two ways.
                        trackSelected: () => TrackSelected(simConnect),
                        // The Landing runway box's list: the arrival airport's runways as the aircraft's own airport map has them.
                        aircraftRunways: () => Displays?.ArrivalRunwaysAsync() ?? Task.FromResult<A350.Display.A350ArrivalRunways?>(null),
                        aircraftGone: () => _disposed,
                        beams: () => NdBeams(simConnect)),
                    w => w.ShowForm());
                break;
        }
    }
}
