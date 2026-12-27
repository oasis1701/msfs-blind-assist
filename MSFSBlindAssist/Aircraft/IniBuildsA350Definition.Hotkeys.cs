using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.Hotkeys;
using MSFSBlindAssist.SimConnect;
using MSFSBlindAssist.Utils.Logging;

namespace MSFSBlindAssist.Aircraft;

/// <summary>The A350's own hotkeys; every other action falls through to the base class (the shared ones).</summary>
public partial class IniBuildsA350Definition
{
    public override bool HandleHotkeyAction(HotkeyAction action, SimConnectManager simConnect,
        ScreenReaderAnnouncer announcer, System.Windows.Forms.Form parentForm, HotkeyManager hotkeyManager)
    {
        Attach(simConnect);
        Log.Debug("A350", $"hotkey: {action}");
        switch (action)
        {
            // Alt+P and the other display keys: the display's live window with its controls (plan 26).
            case var display when A350.A350Hotkeys.DisplayWindows.TryGetValue(display, out var window):
                hotkeyManager.ExitOutputHotkeyMode();
                ShowDisplayWindow(window, simConnect, announcer);
                return true;
            case HotkeyAction.MonitorManager:
                hotkeyManager.ExitOutputHotkeyMode();
                (parentForm as MainForm)?.ShowA350MonitorManagerDialog();
                return true;
            // Shift+M: the MFD window (A380 parity): the page's lines, Enter acts, a field takes the scratchpad,
            // Alt+letter page keys; clicks through the Coherent mouse route, typing on the KCCU. While it is open it says
            // the FMS messages itself, and the background follows them silently (MfdWindowOpen).
            case HotkeyAction.ShowFenixMCDU:
                ShowMfdWindow(simConnect, announcer, hotkeyManager, page: null);
                return true;
            // Ctrl+N, Ctrl+Shift+C: another aircraft's window, the A350's page for it on the MFD.
            case var windowKey when A350.A350Hotkeys.MfdPages.TryGetValue(windowKey, out var page):
                ShowMfdWindow(simConnect, announcer, hotkeyManager, page);
                return true;
            // Input Ctrl+Shift+D: the ATC mailbox, the A32NX's DCDU key: where the A350 shows its CPDLC messages.
            case HotkeyAction.ShowDCDU:
                hotkeyManager.ExitInputHotkeyMode();
                ShowMailboxWindow(simConnect, announcer);
                return true;
            // Ctrl+Shift+F: every A350 window, as the Fenix's list holds its display windows with its other windows (plan 26).
            case HotkeyAction.ShowAircraftWindows:
                hotkeyManager.ExitInputHotkeyMode();
                ShowTrackedWindow(
                    () => new Forms.A350.A350WindowsForm(WindowEntries(simConnect, announcer, parentForm, hotkeyManager), announcer),
                    w => w.ShowForm());
                return true;
            // Ctrl+Shift+R: the RMP window (A380 parity): the chosen RMP's screen, a frequency typed on its keypad, Enter
            // loads it as standby, Alt+1/2/3 swaps it in; Alt+T a squawk.
            case HotkeyAction.ShowRMP:
                hotkeyManager.ExitOutputHotkeyMode();
                ShowRmpWindow(simConnect, announcer);
                return true;
            // Ctrl+E: the E/WD call-outs on or off, the three rows Ctrl+M shows together (the A380's toggle).
            case HotkeyAction.ToggleECAMMonitoring:
            {
                bool enabled = A350.Display.A350EcamMonitor.Toggle(Settings.SettingsManager.Current.A350DisabledMonitorVariables);
                Settings.SettingsManager.Save();
                announcer.AnnounceImmediate(A350.Display.A350EcamMonitor.ToggleSpoken(enabled));
                return true;
            }

            // The A380's FCU and autopilot hotkeys (FBW_A380_Hotkeys.txt). A press drives the FCU panel's own row
            // (AP, A/THR, LOC, APPR, a knob pushed or pulled), so it acts exactly as that row; what changed is said by the
            // FMA call-out the mode, as on the A380. The five buttons (AP 1, AP 2, A/THR, LOC, APPR) also say their own state
            // after the press (HotkeyReadBackAsync); the knobs' word is the mode call-out alone [CORE-7].
            case var press when A350.A350Hotkeys.PressRows.TryGetValue(press, out var pressRow):
            {
                bool reads = A350.A350Hotkeys.ReadBackActions.Contains(press);
                bool known = TryDescribeControlState(pressRow, out var before);   // the state this press is about to change
                // That state is no measure of the press where it was never read, or where an earlier press of this row still waits.
                bool wholeWindow = !known || _hotkeyReadBacks.ContainsKey(pressRow);
                if (PressRow(pressRow, simConnect, announcer, origin: A350.A350PressOrigin.Hotkey) && reads)
                    _ = HotkeyReadBackAsync(pressRow, before, wholeWindow, announcer, ++_hotkeyReadBackSeq);
                return true;
            }
            case HotkeyAction.ReadSpeed: AnnounceFcuWindow("Speed window", simConnect, announcer); return true;
            case HotkeyAction.ReadHeading: AnnounceFcuWindow("Heading window", simConnect, announcer); return true;
            case HotkeyAction.ReadAltitude: AnnounceFcuWindow("Altitude window", simConnect, announcer); return true;
            case HotkeyAction.ReadFCUVerticalSpeedFPA: AnnounceFcuWindow("V/S window", simConnect, announcer); return true;
            case HotkeyAction.FCUSetSpeed:
            case HotkeyAction.FCUSetHeading:
            case HotkeyAction.FCUSetAltitude:
            case HotkeyAction.FCUSetVS:
            {
                hotkeyManager.ExitInputHotkeyMode();
                var spec = Forms.A350.A350FcuValueWindow.For(action);
                ShowTrackedWindow(spec.Title, () => new Forms.A350.A350FcuValueWindow(this, spec, simConnect, announcer), w => w.ShowForm());
                return true;
            }
            case HotkeyAction.FCUSetAutopilot:
                hotkeyManager.ExitInputHotkeyMode();
                ShowTrackedWindow(() => new Forms.A350.A350AutopilotWindow(this, simConnect, announcer), w => w.ShowForm());
                return true;
            case HotkeyAction.FCUSetBaro:
                hotkeyManager.ExitInputHotkeyMode();
                ShowTrackedWindow(() => new Forms.A350.A350BaroWindow(this, simConnect, announcer), w => w.ShowForm());
                return true;

            // The A380's read-outs, from what the A350 itself shows.
            case HotkeyAction.ReadAltimeter:
                if (CachedInput(simConnect, "XMLVAR_Baro1_Mode") is double mode && CachedInput(simConnect, "KOHLSMAN SETTING MB:1") is double mb)
                    announcer.AnnounceImmediate(A350.A350Hotkeys.Altimeter(mode, mb));
                else announcer.AnnounceImmediate("Altimeter not available");
                return true;
            case HotkeyAction.ReadFlaps:
                announcer.AnnounceImmediate(Cached(simConnect, "A350_FLAPS") is double flaps ? A350.A350Hotkeys.Flaps(flaps) : "Flaps not available");
                return true;
            case HotkeyAction.ReadGear:
                announcer.AnnounceImmediate(Cached(simConnect, "A350_LDG_LEVER") is double gear ? A350.A350Hotkeys.Gear(gear) : "Gear not available");
                return true;
            case HotkeyAction.ReadSpeedVLS: AnnounceSpeed("V L S", A350.A350Hotkeys.Vls, simConnect, announcer); return true;
            case HotkeyAction.ReadSpeedVFE: AnnounceSpeed("V F E next", A350.A350Hotkeys.VfeNext, simConnect, announcer); return true;
            // The A350's PFD shows no stall speed: its low-speed bands start at alpha protection, then alpha max. 2.0.0 keeps no variable
            // for either: they are read off the speed scale of the PFD the call-outs follow (plan v2-06 Task 5).
            case HotkeyAction.ReadSpeedVS:
                AnnounceAlphaSpeeds(announcer);
                return true;
            // Green dot, S and F: off the captain's tape (A350Pfd.TapeSymbol) while it shows them, as Shift+1 to 3 read the
            // A380's; else the A350's own variables, which hold the PERF page's values on the ground (plan 07, question 15).
            case HotkeyAction.ReadSpeedGD:
                AnnounceTapeSpeed(A350.Display.A350Pfd.GreenDot, MSFSBlindAssist.FirstOfficer.A350.A350StateEvaluator.GreenDot, "Green dot speed", simConnect, announcer);
                return true;
            case HotkeyAction.ReadSpeedS:
                AnnounceTapeSpeed(A350.Display.A350Pfd.SSpeed, MSFSBlindAssist.FirstOfficer.A350.A350StateEvaluator.SSpeed, "S speed", simConnect, announcer);
                return true;
            case HotkeyAction.ReadSpeedF:
                AnnounceTapeSpeed(A350.Display.A350Pfd.FSpeed, MSFSBlindAssist.FirstOfficer.A350.A350StateEvaluator.FSpeed, "F speed", simConnect, announcer);
                return true;
            // Fuel: F pounds, Shift+F kilograms, the fleet's shared requests (the A380's phrasing).
            case HotkeyAction.ReadFuelQuantity:
                RequestFuelQuantity(simConnect, "A350");
                return true;
            case HotkeyAction.ReadFuelInfo:
                simConnect.RequestSingleValue((int)SimConnectManager.DATA_DEFINITIONS.DEF_FUEL_QUANTITY_KG, "FUEL TOTAL QUANTITY WEIGHT", "pounds", "FUEL_QUANTITY_KG");
                return true;
            // W pounds, Shift+W kilograms: the SD's own gross weight and CG (the A380 repurposes W the same way), from the permanent data
            // line the engine and warning display draws (2.0.0: its own capture, plan v2-05 Task 3).
            case HotkeyAction.ReadWaypointInfo:
            case HotkeyAction.ReadGrossWeightKg:
                announcer.AnnounceImmediate(Pfd?.Latest(A350.Display.A350Screen.EngineWarning) is { Shown.Capture: { } ewd }
                    ? A350.A350Hotkeys.GrossWeight(A350.Display.A350SdPage.ReadPermanentData(A350.Display.A350Ewd.OwnPermanentData(ewd)),
                        pounds: action == HotkeyAction.ReadWaypointInfo)
                    : DisplaysRefused() ?? "Gross weight not available");   // the reader's refusal while it refuses (final review I1)
                return true;

            // N: the VORs from the stock radios the FMS tunes, and the LS as the PFD shows it, on the stock NAV 3 the generic read-out leaves out.
            case HotkeyAction.ReadNavRadioInfo:
                _ = ReadNavRadiosAsync(simConnect, announcer);
                return true;
            // X: the stock transponder code, as the squawk call-out reads it (the owner, 2026-12-20), with the mode the captain's
            // RMP shows beside its squawk while that line is up. It needs no screen: the RMP's squawk line gives way to a message.
            case HotkeyAction.ReadSquawkCode:
                announcer.AnnounceImmediate(Cached(simConnect, A350.A350RadioCallouts.SquawkKey) is double squawk
                    ? A350.A350Hotkeys.Squawk((int)Math.Round(squawk), DisplayLines("A350_DISP_RMP_1"))
                    : "Squawk not available");
                return true;
            // Ctrl+W: the ND's TO waypoint; Ctrl+0: the FMA's approach capability column. With no capture yet, the displays
            // are not available, never "none shown" (review 2026-10-29).
            case HotkeyAction.ReadNDWaypoint:
                announcer.AnnounceImmediate(Readout("A350_DISP_ND_CPT",
                    nd => nd.FirstOrDefault(l => l.StartsWith("To waypoint", StringComparison.Ordinal)) is { } wp
                        ? A350.A350Hotkeys.ToWaypoint(wp) : "No TO waypoint shown"));
                return true;
            // D and Shift+D: the aircraft's own VNAV distances (A350RouteDistances), the time at the ground speed; an unread
            // distance is no route, never 0 miles.
            case HotkeyAction.ReadDistanceToDest:
                announcer.AnnounceImmediate(A350.A350RouteDistances.Destination(
                    CachedInput(simConnect, A350.A350RouteDistances.DestinationVar) ?? 0, Cached(simConnect, "GROUND_VELOCITY") ?? 0,
                    FormatEtaFromDistance));
                return true;
            case HotkeyAction.ReadDistanceToTOD:
                announcer.AnnounceImmediate(A350.A350RouteDistances.TopOfDescent(
                    CachedInput(simConnect, A350.A350RouteDistances.DestinationVar) ?? 0,
                    CachedInput(simConnect, A350.A350RouteDistances.TopOfDescentVar) ?? double.NaN,
                    Cached(simConnect, "GROUND_VELOCITY") ?? 0, FormatEtaFromDistance));
                return true;
            case HotkeyAction.ReadApproachCapability:
                announcer.AnnounceImmediate(Readout(PfdCaptainKey,
                    pfd => pfd.FirstOrDefault(l => l.StartsWith("FMA approach:", StringComparison.Ordinal)) is { } cap
                        ? A350.A350Hotkeys.ApproachCapability(cap)
                        : "Approach capability none shown"));
                return true;
            default:
                return base.HandleHotkeyAction(action, simConnect, announcer, parentForm, hotkeyManager);
        }
    }

    private int _hotkeyReadBackSeq;

    /// <summary>The read-back each row is waiting on (its sequence number): a newer press of the same row takes over from it, a press
    /// of another row leaves it alone.</summary>
    private readonly Dictionary<string, int> _hotkeyReadBacks = new(StringComparer.Ordinal);

    /// <summary>How long after an autopilot hotkey press its read-back first looks, how often it looks again, and when it gives up: the
    /// row's inputs stream about once a second, so the first look often still shows the state from before the press.</summary>
    internal const int HotkeyReadBackFirstMs = 300, HotkeyReadBackPollMs = 150, HotkeyReadBackMaxMs = 1500;

    /// <summary>An autopilot hotkey's read-back: the button's state as its panel label shows it, said once, as the A380 and the FBW
    /// A320 read a button back. Looks 300 ms after the press, then every 150 ms until the state differs from <paramref name="before"/>
    /// or 1500 ms have passed, and says "&lt;name&gt;: &lt;state&gt;" ("&lt;name&gt; pressed" when the state was never read). Never blocks;
    /// the announcer is spoken to on the thread the handler ran on (the await returns there). Silent once a newer press or the
    /// aircraft's going away has taken over. With <paramref name="wholeWindow"/> it waits the 1500 ms out and says the state as it then
    /// stands, as <paramref name="before"/> cannot be trusted: a press that took over from a read-back still waiting may have read it
    /// stale, the stream still catching up with the first press; a state never read at the press (just loaded or reconnected) differs
    /// from the first reading to arrive, which can be from before the press (review of PR 392).</summary>
    private async Task HotkeyReadBackAsync(string rowKey, string? before, bool wholeWindow, ScreenReaderAnnouncer announcer, int seq)
    {
        _hotkeyReadBacks[rowKey] = seq;
        bool Current() => !_disposed && _hotkeyReadBacks.GetValueOrDefault(rowKey) == seq;
        try
        {
            string name = _rows.TryGetValue(rowKey, out var row) ? row.Name : rowKey;
            string? state = null;
            int waited = HotkeyReadBackFirstMs;
            await Delay(waited);
            while (true)
            {
                if (!Current())
                    return;
                bool read = TryDescribeControlState(rowKey, out var now);
                state = read ? now : state;
                if (read && !wholeWindow && now != before)
                    break;
                if (waited >= HotkeyReadBackMaxMs)
                    break;
                await Delay(HotkeyReadBackPollMs);
                waited += HotkeyReadBackPollMs;
            }
            if (!Current())
                return;
            announcer.Announce(state != null ? $"{name}: {state}" : $"{name} pressed");
        }
        catch (Exception ex)
        {
            Log.Warn("A350", $"Hotkey read-back of {rowKey} failed: {ex.Message}");
        }
        finally
        {
            if (_hotkeyReadBacks.GetValueOrDefault(rowKey) == seq)
                _hotkeyReadBacks.Remove(rowKey);
        }
    }

    /// <summary>Presses a panel row from code, exactly as the panel does (its write plan, its read-back), from
    /// <paramref name="origin"/>, which the write path holds as <see cref="CurrentOrigin"/> while it handles the press; true when
    /// the press was sent (false when refused, already there, unavailable or no row).</summary>
    /// <param name="movedReadBack">False for a caller that confirms the press itself: the row's own "did not move" read-back
    /// (<see cref="CheckMovedAsync"/>) is not run, so a refused pick is said once, by that caller ([CORE-7]). Only the altimeter
    /// window's unit pick passes false ("Baro unit not changed", re-review I-D1 of the final review's fix wave); every other caller
    /// keeps the read-back.</param>
    internal bool PressRow(string key, SimConnectManager simConnect, ScreenReaderAnnouncer announcer, double value = 1,
        A350.A350PressOrigin origin = A350.A350PressOrigin.Window, bool movedReadBack = true)
    {
        if (!GetVariables().TryGetValue(key, out _))
        {
            announcer.AnnounceImmediate("Not available on this aircraft");
            return false;
        }
        CurrentOrigin = origin;
        _movedReadBack = movedReadBack;
        try
        {
            return PanelWrite(key, value, simConnect, announcer) == A350.A350WriteOutcome.Sent;
        }
        finally
        {
            CurrentOrigin = A350.A350PressOrigin.Panel;
            _movedReadBack = true;
        }
    }

    /// <summary>Whether the press being handled runs the row's "did not move" read-back: true but inside a
    /// <see cref="PressRow"/> whose caller confirms the press itself.</summary>
    private bool _movedReadBack = true;

    /// <summary>How long a row a window just set is the window's own echo: a batch period plus the aircraft applying it, as
    /// <see cref="ToggleReadBackMs"/>.</summary>
    internal const long WindowEchoMs = 2500;

    private readonly Dictionary<string, long> _windowEcho = new(StringComparer.Ordinal);

    /// <summary>A window is setting this row from its own box, which the screen reader has said: MainForm's generic path says nothing for
    /// it (<see cref="WindowEchoActive"/>, [CORE-7]).</summary>
    internal void ArmWindowEcho(string rowKey) => _windowEcho[rowKey] = Clock();

    internal bool WindowEchoActive(string varName) => _windowEcho.TryGetValue(varName, out long at) && Clock() - at <= WindowEchoMs;

    /// <summary>A two-position row's state as a window's toggle flips it: what MSFSBA last commanded while that holds, else
    /// the cache, else null (review 2026-10-29: flipped from the raw cache, a second FD press within a second asked for On
    /// again and sent nothing, and an unread FD was taken for Off).</summary>
    /// <remarks>A baro unit row reads the unit the aircraft shows, L:XMLVAR_Baro_Selector_HPA_n, as its own state
    /// (<see cref="A350.A350PanelLayout.StateVarOverrides"/>): the toggle flips it, and its set is planned from it.</remarks>
    internal double? ToggleState(string rowKey, SimConnectManager simConnect) => CurrentValue(rowKey, simConnect);

    /// <summary>A window's two-position toggle (the FCU windows' FD and Metric altitude) pressed to its other position, from
    /// <see cref="ToggleState"/> (unread goes in as unknown, refused aloud by the row's plan). The focused button's new label is what the
    /// screen reader says, so the row's change is the window's own echo (review 2026-11-04: said twice, [CORE-7]).</summary>
    internal void PressToggleFromWindow(string rowKey, SimConnectManager simConnect, ScreenReaderAnnouncer announcer)
    {
        double? now = ToggleState(rowKey, simConnect);
        ArmWindowEcho(rowKey);
        PressRow(rowKey, simConnect, announcer, now is >= 0.5 ? 0 : 1);
    }

    /// <summary>The MFD window's KCCU and mouse: its key presses go out through <see cref="Send"/>, so a repeated key
    /// is a second press, never a duplicate the MobiFlight channel drops [VAR-4]. <paramref name="delay"/> replaces the
    /// waits between keys (tests). Each click goes to the unit that shows the side's MFD, read fresh by the display reader as the click
    /// is made (plan v2-03 Task 5), and is guarded by the side's MFD mouse switch, read the same way [A350-18]: with no reader running
    /// nothing is clicked, and the window says why.</summary>
    internal A350.Display.A350MfdInput NewMfdInput(SimConnectManager simConnect, Func<int, CancellationToken, Task>? delay = null) =>
        new(rpn => Send(simConnect, rpn), delay ?? Task.Delay, FreshReadingAsync,
            (view, x, y) => A350.Display.A350UnitClick.SendAsync(view, x, y), A350.Display.A350UnitViews.FindLiveAsync,
            (side, _) => Displays?.MfdMouseOnAsync(side) ?? Task.FromResult<bool?>(null), _kccuTurn,
            (side, key, _) => KccuKeyTakenAsync(simConnect, side, key));

    /// <summary>The L:var a KCCU or RMP key's state is copied into to be read (its own def: sixty keys a side would need as many).</summary>
    internal const string KccuKeyVar = "MSFSBA_A350_KCCU_KEY";

    private int _keyAsk;

    /// <summary>One ask at a time: the KCCU's and the RMPs' share <see cref="KccuKeyVar"/>.</summary>
    private readonly SemaphoreSlim _keyAsking = new(1, 1);

    /// <summary>Whether the aircraft has taken a side's KCCU key [A350-67].</summary>
    internal Task<bool?> KccuKeyTakenAsync(SimConnectManager simConnect, int side, string key) =>
        KeyTakenAsync(simConnect, A350.Display.A350Kccu.LVar(side, key));

    /// <summary>Whether the aircraft has taken an RMP's key [A350-68]; tests replace it.</summary>
    internal Func<SimConnectManager, int, string, Task<bool?>> RmpKeyTaken
    {
        get => _rmpKeyTaken ?? ((sim, rmp, key) =>
            sim.IsConnected ? KeyTakenAsync(sim, A350.A350Rmp.KeyVar(rmp, key)) : Task.FromResult<bool?>(null));
        set => _rmpKeyTaken = value;
    }

    private Func<SimConnectManager, int, string, Task<bool?>>? _rmpKeyTaken;

    /// <summary>How often a key's copy is read before its ask counts as unanswered, and the wait between two reads: about a second. The copy
    /// goes through the calculator bridge, which can lag by many frames, and a new ask has a new number: given up after four reads in a row
    /// (15 ms), a steady lag left every ask unanswered, and a frequency could not be typed at all (live 2026-12-26).</summary>
    private const int KeyCopyReads = 25, KeyCopyWaitMs = 40;

    /// <summary>Whether the aircraft has taken a key: its L:var, back at 0 once it is, copied with the ask's number before it, so a read that
    /// left before the copy is told from its answer. Null when it cannot be read.</summary>
    private async Task<bool?> KeyTakenAsync(SimConnectManager simConnect, string lvar)
    {
        await _keyAsking.WaitAsync();
        try
        {
            int ask = _keyAsk = _keyAsk % 1000 + 1;
            Send(simConnect, FormattableString.Invariant($"(L:{lvar}, number) 0 != {ask * 10} + (>L:{KccuKeyVar})"));
            for (int n = 0; n < KeyCopyReads; n++)
            {
                if (n > 0) await Delay(KeyCopyWaitMs);
                if (await ReadFresh(simConnect, KccuKeyVar, 1000) is not { } read) return null;
                int answer = (int)Math.Round(read);
                if (answer / 10 == ask) return answer % 10 == 0;
            }
            return null;
        }
        finally { _keyAsking.Release(); }
    }

    /// <summary>The one turn at the KCCU the ND's, the MFD's and the mailbox's inputs share [A350-54].</summary>
    private readonly A350.Display.A350KccuTurn _kccuTurn = new();

    /// <summary>The ND window's KCCU and mouse; once another aircraft is loaded an action under way presses nothing more [A350-59].</summary>
    internal A350.Display.A350NdInput NewNdInput(SimConnectManager simConnect) =>
        new(simConnect.ExecuteCalculatorCodeUnique, () => Displays, _kccuTurn, () => _disposed,
            (side, key, _) => KccuKeyTakenAsync(simConnect, side, key));

    /// <summary>The mailbox window's.</summary>
    internal A350.Display.A350MailboxInput NewMailboxInput(SimConnectManager simConnect) =>
        new(simConnect.ExecuteCalculatorCodeUnique, FreshReadingAsync, _kccuTurn);

    /// <summary>A fresh reading of a screen from the display reader, null with none running or none made.</summary>
    internal async Task<A350.Display.A350ScreenReading?> FreshReadingAsync(A350.Display.A350Screen screen) =>
        Displays is { } service && await service.ReadAsync(screen) is { Count: > 0 } readings ? readings[0] : null;

    /// <summary>The mailbox window, opened or brought forward (from the MFD window's MAILBOX button): it reads the system display,
    /// which draws the mailbox (plan v2-03 Task 5), and clicks in the view of the unit that shows it.</summary>
    private void ShowMailboxWindow(SimConnectManager simConnect, ScreenReaderAnnouncer announcer) => ShowTrackedWindow(
        () => new Forms.A350.A350MailboxWindow(() => Pfd?.Latest(A350.Display.A350Screen.SystemDisplay),
            () => FreshReadingAsync(A350.Display.A350Screen.SystemDisplay),
            NewMailboxInput(simConnect), announcer, CrashSentence,
            refused: DisplaysRefused),
        w => w.ShowForm());

    /// <summary>The MFD window (input Shift+M, the A380's), opened or brought forward, on <paramref name="page"/> when given (a
    /// KCCU page key, <see cref="A350.A350Hotkeys.MfdPages"/>). While it is open it says the FMS messages itself, and the
    /// background follows them silently (<see cref="MfdWindowOpen"/>); the message line is handed over each way as it opens
    /// and closes (<see cref="A350.Display.A350PfdMonitor.MfdWindowOpening"/>).</summary>
    private void ShowMfdWindow(SimConnectManager simConnect, ScreenReaderAnnouncer announcer, HotkeyManager hotkeyManager, string? page)
    {
        hotkeyManager.ExitOutputHotkeyMode();
        var input = NewMfdInput(simConnect);
        ShowTrackedWindow(
            () =>
            {
                string? agreed = null;
                if (Pfd is { } opening) agreed = opening.MfdWindowOpening(() => _mfdWindowOpen = true);
                else _mfdWindowOpen = true;
                // Each side's MFD read from its own capture (plan v2-03).
                return new Forms.A350.A350MfdWindow(side => PanelCapture(MfdPanel(side)),
                    side => FreshPanelCaptureAsync(MfdPanel(side)),
                    side => IsDark(MfdPanel(side)), input, announcer, agreed,
                    captainRead =>
                    {
                        if (Pfd is { } closing) closing.MfdWindowClosed(captainRead, () => _mfdWindowOpen = false);
                        else _mfdWindowOpen = false;
                    },
                    () => ShowMailboxWindow(simConnect, announcer),
                    side => PanelNoDisplayWords(MfdPanel(side)),
                    side => Pfd?.Latest(MfdPanel(side).Screens[0]) is { Shown: not null, Said: { } where } ? where : null,
                    CrashSentence, refused: DisplaysRefused);
            },
            w =>
            {
                w.ShowForm();
                if (page != null) w.PressPage(page);
            });
    }

    /// <summary>An FCU window as the cockpit shows it now (<see cref="A350.A350FcuWindows"/>), or null while unread.</summary>
    internal string? FcuWindowText(string windowName, SimConnectManager simConnect)
    {
        var window = A350.A350FcuWindows.All.FirstOrDefault(w => w.Name == windowName);
        return window?.Compose(input => Cached(simConnect, input == window.Inputs[0] ? window.Key : KeyForInput(input)));
    }

    private void AnnounceFcuWindow(string windowName, SimConnectManager simConnect, ScreenReaderAnnouncer announcer) =>
        announcer.AnnounceImmediate(FcuWindowText(windowName, simConnect) is { } shown
            ? A350.A350Hotkeys.FcuReadout(windowName, shown)
            : "FCU not available");

    /// <summary>A streamed A350 variable by its name, wherever it streams (a row, a window, a light's input).</summary>
    internal double? CachedInput(SimConnectManager simConnect, string name) => Cached(simConnect, KeyForInput(name));

    private string SpeedText(string name, string var, SimConnectManager simConnect) =>
        CachedInput(simConnect, var) is double knots ? A350.A350Hotkeys.Speed(name, knots) : name + " not available";

    private void AnnounceSpeed(string name, string var, SimConnectManager simConnect, ScreenReaderAnnouncer announcer) =>
        announcer.AnnounceImmediate(SpeedText(name, var, simConnect));

    /// <summary>A speed the captain's PFD shows only as a symbol on its tape, as the pilot sees it there: its value on the
    /// visible tape, above or below the speed scale while it is drawn outside it; where the tape draws none (on the ground) the
    /// A350's own variable, as the MFD's PERF page shows it (plan 07, question 15); "not shown" when neither has one, "not
    /// available" while the displays do not run and the variable has nothing either (the reader's refusal while it refuses the A350, final
    /// review I1: the tape is the first source, and the variable's being empty too says nothing more); dark while the screen is.</summary>
    private void AnnounceTapeSpeed(string symbol, string variable, string name, SimConnectManager simConnect, ScreenReaderAnnouncer announcer)
    {
        string key = SourceKey(PfdCaptainKey);
        var capture = PanelCapture(DisplayPanels.First(d => d.Key == key));
        var shown = capture is null ? null : A350.Display.A350Pfd.TapeSymbol(capture, symbol);
        double? knots = CachedInput(simConnect, variable);
        announcer.AnnounceImmediate(DarkReadout(key)
            ?? (capture is null && !(knots > 1) ? DisplaysRefused() ?? name + " not available" : A350.A350Hotkeys.TapeSpeed(name, shown, knots)));
    }

    /// <summary>Shift+5: the alpha protection and alpha max speeds off the speed scale of the captain's PFD (the first officer's while the
    /// call-outs follow it, <see cref="SourceKey"/>); dark while its screen is; "Alpha protection not available" where the scale shows
    /// neither, or the displays do not run (the reader's refusal while it refuses the A350, final review I1).</summary>
    private void AnnounceAlphaSpeeds(ScreenReaderAnnouncer announcer)
    {
        string key = SourceKey(PfdCaptainKey);
        var capture = PanelCapture(DisplayPanels.First(d => d.Key == key));
        var (protection, max) = capture is null ? (null, null) : A350.Display.A350Pfd.AlphaSpeeds(capture);
        announcer.AnnounceImmediate(DarkReadout(key)
            ?? (capture is null ? DisplaysRefused() : null)
            ?? A350.A350Hotkeys.AlphaSpeeds(protection, max));
    }

    /// <summary>A display's latest lines, as its status display reads them (none while its screen is dark), or null while
    /// the displays are not running; <paramref name="sincePress"/>: or while its latest draw may predate a key's press
    /// (<see cref="A350PfdMonitor.LatestSincePress(string, int)"/>).</summary>
    private IReadOnlyList<string>? DisplayLines(string displayKey, bool sincePress = false) =>
        DisplayPanels.FirstOrDefault(d => d.Key == displayKey) is not { } d ? null
            : NotFittedSentence(d) is { } notFitted ? new[] { notFitted }   // not fitted: before any dark test
            : NowhereSaid(d) is { } said ? new[] { said }   // starting or shown nowhere: the service's sentence
            : IsDark(d) ? Array.Empty<string>()
            : PanelCapture(d, sincePress) is { } capture ? ReadDisplay(d, capture) : null;

    /// <summary>"Captain PFD dark: ..." while that display's screen is dark; "Captain PFD: Not shown on any screen." (the service's own
    /// sentence) while its unit starts or no unit shows it; before both, a display not fitted says so (<see cref="NotFittedSentence"/>);
    /// else null.</summary>
    internal string? DarkReadout(string displayKey) =>
        DisplayPanels.FirstOrDefault(d => d.Key == displayKey) is not { } display ? null
            : NotFittedSentence(display) is { } notFitted ? notFitted
            : NowhereSaid(display) is { } said ? display.Panel + ": " + said
            : IsDark(display) ? display.Panel + " " + char.ToLowerInvariant(DarkScreen[0]) + DarkScreen[1..]
            : null;

    /// <summary>The RMP window (Ctrl+Shift+R, the windows list), opened or brought forward.</summary>
    private void ShowRmpWindow(SimConnectManager simConnect, ScreenReaderAnnouncer announcer) => ShowTrackedWindow(
        () =>
        {
            var window = new Forms.A350.A350RmpWindow(rmp => Pfd?.Latest(A350.A350Rmp.Gauge(rmp).Gauge, A350.A350Rmp.Gauge(rmp).Index),
                async rmp => Displays == null ? null : (await Displays.DrawAsync(A350.A350Rmp.Gauge(rmp)))?.FirstOrDefault(),
                rmp => IsScreenDark($"RMP {rmp} display"), rpn => simConnect.ExecuteCalculatorCodeUnique(rpn), announcer, CrashSentence,
                refused: DisplaysRefused, canWrite: () => CanLand(simConnect),
                squawkNow: () => Cached(simConnect, A350.A350RadioCallouts.SquawkKey) is double code ? (int)Math.Round(code) : null,
                radioMode: rmp => Cached(simConnect, KeyForInput(A350.A350Rmp.RadioModeVar(rmp))),
                keyTaken: (rmp, key) => RmpKeyTaken(simConnect, rmp, key));
            window.SquawkSet += NoteWindowSquawk;   // the window says its own squawk
            window.VhfTuned += NoteOwnTune;   // and reads back the line it tuned
            window.VhfReadBack += (line, said) => NoteTuneReadBack(line, said, announcer);
            // A tune from a panel or the Surroundings window empties that RMP's entry: the window forgets what it typed there.
            Action<int> cleared = window.EntryClearedOn;
            RmpTuned += cleared;
            window.FormClosed += (_, _) => RmpTuned -= cleared;
            return window;
        },
        w => w.ShowForm());

    /// <summary>The nav radios read aloud: the landing system, then the tuned frequencies.</summary>
    private async Task ReadNavRadiosAsync(SimConnectManager simConnect, ScreenReaderAnnouncer announcer)
    {
        string landingSystem = Readout(PfdCaptainKey, A350.A350Hotkeys.LandingSystem);
        var radios = new TaskCompletionSource<SimConnectManager.NavRadioData>(TaskCreationOptions.RunContinuationsAsynchronously);
        simConnect.RequestNavRadioInfo(d => radios.TrySetResult(d));
        SimConnectManager.NavRadioData? read = null;
        try { read = await radios.Task.WaitAsync(TimeSpan.FromSeconds(2)); }
        catch (TimeoutException) { }
        if (!_disposed)
            announcer.AnnounceImmediate(A350.A350Hotkeys.NavRadios(read, landingSystem));
    }

    /// <summary>A display read aloud: dark while its screen is dark, not available before its first good draw (the reader's refusal while
    /// it refuses the A350, final review I1), else what <paramref name="read"/> makes of its lines (a dark PFD's "none shown" read as no
    /// capability, review 2026-10-28).</summary>
    private string Readout(string displayKey, Func<IReadOnlyList<string>, string> read)
    {
        displayKey = SourceKey(displayKey);
        return DarkReadout(displayKey) ?? (DisplayLines(displayKey) is { } lines ? read(lines) : NotAvailableNow());
    }

    /// <summary>The display an Output read-out of the captain's PFD or ND reads: the same side the background call-outs follow
    /// (<see cref="A350PfdMonitor.Source"/>: the first officer's while the captain's PFD is shown nowhere and theirs is), else the
    /// key itself.</summary>
    private string SourceKey(string captainKey) => Pfd?.Source == A350.Display.A350Screen.FirstOfficerPfd
        ? captainKey switch { PfdCaptainKey => PfdFirstOfficerKey, "A350_DISP_ND_CPT" => "A350_DISP_ND_FO", _ => captainKey }
        : captainKey;
}
