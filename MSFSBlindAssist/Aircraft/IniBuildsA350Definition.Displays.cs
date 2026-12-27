using MSFSBlindAssist.Aircraft.A350.Display;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Aircraft;

/// <summary>One display on demand: its panel in the Displays section, the key of its status line, what it shows (a display unit's
/// <see cref="Screens"/>, or a <see cref="Gauge"/> and index that is no display unit, which the monitor draws), and how its draw reads.
/// Whether it is dark comes from its draw (<see cref="IniBuildsA350Definition.IsDark"/>), never from a variable.</summary>
/// <param name="Screens">The screen it shows; empty for a gauge.</param>
/// <param name="Gauge">The gauge it is ("FCU", "RMP", "SFD", …), null for a screen.</param>
/// <param name="Read">Reads its draw: a gauge's own, or a screen's own capture (<see cref="OwnCapture"/>).</param>
/// <param name="OwnCapture">The screen is read from its own capture (<see cref="A350ShownDisplay.Capture"/>: the display's records in
/// its own coordinates, wherever it is shown).</param>
public sealed record A350DisplayPanel(string Panel, string Key, A350Screen[] Screens, string? Gauge, int Index,
    Func<A350DrawCapture, IReadOnlyList<string>> Read, bool OwnCapture = false)
{
    /// <summary>A display unit's screen read from its own capture.</summary>
    public static A350DisplayPanel OfOwnScreen(string panel, string key, A350Screen screen, Func<A350DrawCapture, IReadOnlyList<string>> read) =>
        new(panel, key, new[] { screen }, null, 0, read, OwnCapture: true);

    /// <summary>A gauge that is no display unit.</summary>
    public static A350DisplayPanel OfGauge(string panel, string key, string gauge, int index, Func<A350DrawCapture, IReadOnlyList<string>> read) =>
        new(panel, key, Array.Empty<A350Screen>(), gauge, index, read);

    /// <summary>The gauge its <see cref="Read"/> reads; a screen read from its own capture has none.</summary>
    public (string Gauge, int Index) ReadsGauge => Gauge is { } gauge && !OwnCapture
        ? (gauge, Index)
        : throw new InvalidOperationException($"{Panel} reads its screen's own capture: it is no gauge");
}

/// <summary>The A350's displays, read through the display component
/// (docs/inibuilds-a350.md "The display component"). MainForm owns the service and hands it over while the A350 is
/// the active aircraft.</summary>
public partial class IniBuildsA350Definition
{
    /// <summary>The SD page row (System display page): its status line reads the page shown.</summary>
    internal const string SdPageKey = "A350_SD_PAGE";

    /// <summary>The displays on demand, as the A380's: a Displays section in the Panels list, one panel per
    /// display, whose status display reads it.</summary>
    internal const string DisplaysSection = "Displays";
    internal const string PfdCaptainKey = "A350_DISP_PFD_CPT", PfdFirstOfficerKey = "A350_DISP_PFD_FO";
    internal const string NdCaptainKey = "A350_DISP_ND_CPT", NdFirstOfficerKey = "A350_DISP_ND_FO";

    internal const string BatDisplayKey = "A350_DISP_BAT";

    internal const string FcuDisplayKey = "A350_DISP_FCU";

    internal const string CaptainMfdPanel = "Captain MFD", FirstOfficerMfdPanel = "First Officer MFD";

    /// <summary>A side's MFD panel (0 the captain's, 1 the first officer's).</summary>
    internal static A350DisplayPanel MfdPanel(int side) =>
        DisplayPanels.Single(d => d.Panel == (side == 0 ? CaptainMfdPanel : FirstOfficerMfdPanel));

    // Each display is dark as its draw says (plan v2-01: a unit that is off, starting or failed starts no display, and a display
    // that is shown and dark draws nothing), never by a power variable: the screens by their reading, the gauges by their draw.
    public static readonly IReadOnlyList<A350DisplayPanel> DisplayPanels = new A350DisplayPanel[]
    {
        // The PFDs and the NDs ask their screen: its own capture, the same coordinates on either side, on any unit and half (plan v2-04).
        A350DisplayPanel.OfOwnScreen("Captain PFD", PfdCaptainKey, A350Screen.CaptainPfd, A350Pfd.Read),
        A350DisplayPanel.OfOwnScreen("First Officer PFD", PfdFirstOfficerKey, A350Screen.FirstOfficerPfd, A350Pfd.Read),
        A350DisplayPanel.OfOwnScreen("Captain ND", NdCaptainKey, A350Screen.CaptainNd, c => A350NdPage.Panel(c)),
        A350DisplayPanel.OfOwnScreen("First Officer ND", NdFirstOfficerKey, A350Screen.FirstOfficerNd, c => A350NdPage.Panel(c)),
        // The MFD as lines (A350MfdPage), in the words its window says them, with no colour (plan 25); its window operates them.
        // Each side reads its own MFD's capture, both alike (plan v2-03).
        A350DisplayPanel.OfOwnScreen(CaptainMfdPanel, "A350_DISP_MFD_CPT", A350Screen.CaptainMfd, c => A350MfdShapes.ReadCapture(c).Select(A350MfdWording.Speak).ToList()),
        A350DisplayPanel.OfOwnScreen(FirstOfficerMfdPanel, "A350_DISP_MFD_FO", A350Screen.FirstOfficerMfd, c => A350MfdShapes.ReadCapture(c).Select(A350MfdWording.Speak).ToList()),
        // Its EFIS legends' states are their panel rows' (ReadDisplay); this pure read says the legends alone.
        A350DisplayPanel.OfGauge("FCU display", FcuDisplayKey, "FCU", 0, A350GroundDisplays.ReadFcu),
        A350DisplayPanel.OfGauge("RMP 1 display", "A350_DISP_RMP_1", "RMP", 0, A350GroundDisplays.ReadRmp),
        A350DisplayPanel.OfGauge("RMP 2 display", "A350_DISP_RMP_2", "RMP", 1, A350GroundDisplays.ReadRmp),
        A350DisplayPanel.OfGauge("RMP 3 display", "A350_DISP_RMP_3", "RMP", 2, A350GroundDisplays.ReadRmp),
        A350DisplayPanel.OfGauge("Standby flight display", "A350_DISP_SFD", "SFD", 0, A350GroundDisplays.ReadSfd),
        A350DisplayPanel.OfGauge("Standby navigation display", SndDisplayKey, "SND", 0, A350GroundDisplays.ReadSnd),
        // Its blank screen keeps its own words ("Battery voltage display: blank"), never "Dark".
        A350DisplayPanel.OfGauge("BAT display", BatDisplayKey, "BAT", 0, A350GroundDisplays.ReadBat),
        // Under the fuselage: blank until a refueling has been started, in its own words too.
        A350DisplayPanel.OfGauge("Refuel panel display", RefuelDisplayKey, "REFUEL_PANEL", 0, A350RefuelDisplay.Read),
        // Dark while stowed (INI_HUD_LEFT_STATE 0, 2.0.0: it draws one black fill over the whole gauge, nothing else; the HUD fitted,
        // INI_IS_HUD 1, the tablet's Settings page, Aircraft tab, live 2026-12-19). Named "display", as the FCU's: panels are
        // found by name, and "Captain HUD" was the glareshield's HUD key panel (one "HUD" panel since 2026-12-21), whose rows a
        // display panel of that name replaced (plan 23, 2026-11-03).
        A350DisplayPanel.OfGauge("Captain HUD display", "A350_DISP_HUD_CPT", "HUD", 0, A350GroundDisplays.ReadHud),
        A350DisplayPanel.OfGauge("First Officer HUD display", "A350_DISP_HUD_FO", "HUD", 1, A350GroundDisplays.ReadHud),
    };

    /// <summary>What a dark screen reads, as a sighted pilot sees it.</summary>
    internal const string DarkScreen = "Dark: its screen is off or has no power.";

    /// <summary>What a readout says while the display reader has no capture to read.</summary>
    internal const string NotAvailableYet = A350.Display.A350DisplayStatus.NotAvailableYet;

    /// <summary>The display reader's refusal while it is not ready for a reason (<see cref="A350DisplayService.Reason"/>: version 1.2.8, a
    /// start that failed; kept through a retry), as the reader says it once ("A350 displays not available: This A350 is version 1.2.8.
    /// ..."); null while it is ready, prepares for the first time or does not run. Every place that says "not available yet" or "not read
    /// yet" says this instead (final review I1): "yet" would tell the pilot to wait for a reader that does not come.</summary>
    internal string? DisplaysRefused() =>
        Displays is { State: not A350DisplayState.Ready, Reason: { } why } ? A350.Display.A350DisplayStatus.NotAvailable(why) : null;

    /// <summary>What a display with no draw to read says: the reader's refusal (<see cref="DisplaysRefused"/>), else
    /// <see cref="NotAvailableYet"/>.</summary>
    internal string NotAvailableNow() => DisplaysRefused() ?? NotAvailableYet;

    /// <summary>Whether a display is dark, from its latest read: a screen whose reading is <see cref="A350ScreenReading.Dark"/>, a gauge
    /// whose draw drew nothing (<see cref="DrewDark"/>). With nothing read yet it is not dark: the read that follows decides.</summary>
    internal bool IsDark(A350DisplayPanel d) => d.Gauge is { } gauge
        ? Pfd?.Latest(gauge, d.Index) is { } capture && DrewDark(d, capture)
        : Pfd?.Latest(d.Screens[0]) is { Dark: true };

    /// <summary>Whether a gauge's draw shows a dark screen: it drew nothing (A350UnitSplit.DrewNothing: the standby navigation display
    /// not fitted), on 2.0.0 its background alone (<see cref="A350GroundDisplays.DrewBackgroundOnly"/>: the HUD stowed, the ISIS after
    /// its MODE key), or a draw closed by an opaque black overlay (<see cref="A350GroundDisplays.DrewDarkOverlay"/>: an RMP switched off
    /// with its knob; a dimmed one reads normally). The BAT display's and the refuel panel's blank screens keep their own words.</summary>
    internal static bool DrewDark(A350DisplayPanel d, A350DrawCapture capture) =>
        d.Key is not (BatDisplayKey or RefuelDisplayKey) && (A350UnitSplit.DrewNothing(capture) || A350GroundDisplays.DrewBackgroundOnly(capture)
            || A350GroundDisplays.DrewDarkOverlay(capture));

    /// <summary>The standby navigation display's not-fitted sentence (<see cref="A350.A350Options.StandbyNavigationDisplayNotFitted"/>)
    /// while the aircraft is built without it (<c>INI_OPTION_FO_ISIS</c> 0, the livery's choice on 2.0.0), else null. Every path that
    /// says the display asks this before any dark test: not fitted, its gauge draws nothing, and that is no screen off or without power.</summary>
    internal string? NotFittedSentence(A350DisplayPanel d) =>
        d.Key == SndDisplayKey && A350.A350Options.For("AIRLINER_ISIS_MENU_2") is { } option && _sim is { } sim
            && Cached(sim, option.Key) is double fitted && fitted < 0.5 ? option.NotFitted : null;

    internal const string SndDisplayKey = "A350_DISP_SND";

    /// <summary>Whether a display panel's screen is dark (<see cref="IsDark"/>), for a window that shows it.</summary>
    internal bool IsScreenDark(string panel) => DisplayPanels.FirstOrDefault(d => d.Panel == panel) is { } d && IsDark(d);

    /// <summary>A display's latest draw as its <see cref="A350DisplayPanel.Read"/> reads it; for a screen, with
    /// <paramref name="sincePress"/>, null while its own reading may predate a key's press (<see cref="A350PfdMonitor.LatestSincePress(A350Screen)"/>).</summary>
    internal A350DrawCapture? PanelCapture(A350DisplayPanel d, bool sincePress = false)
    {
        if (Pfd is not { } pfd) return null;
        if (d.Gauge is { } gauge) return sincePress ? pfd.LatestSincePress(gauge, d.Index) : pfd.Latest(gauge, d.Index);
        return ReadingCapture(sincePress ? pfd.LatestSincePress(d.Screens[0]) : pfd.Latest(d.Screens[0]));
    }

    /// <summary>A fresh draw of a display as its <see cref="A350DisplayPanel.Read"/> reads it.</summary>
    internal Task<A350DrawCapture?> FreshPanelCaptureAsync(A350DisplayPanel d) => FreshCaptureAsync(Displays, d);

    /// <summary>A fresh draw of a display as its <see cref="A350DisplayPanel.Read"/> reads it, in one new reading: a screen's own
    /// capture (null while it shows nowhere, is dark or could not be read), or a gauge's draw. Null with no reader running.</summary>
    /// <remarks>Unlike the monitor's latest (<see cref="ReadingCapture"/>), a fresh read of a screen with no display drawn gives no
    /// capture, not an empty one: a window shows a fresh draw over the monitor's latest only when it is a drawn display, and otherwise
    /// keeps to the latest reading, whose words (dark, starting, shown nowhere, unreadable) are the window's. An empty fresh capture
    /// would stand over those words in the PFD window as "nothing shown" (integration of plans v2-03 and v2-04).</remarks>
    internal static async Task<A350DrawCapture?> FreshCaptureAsync(A350DisplayService? service, A350DisplayPanel d)
    {
        if (service is null) return null;
        if (d.OwnCapture)
            return await service.ReadAsync(d.Screens) is { } readings && readings.FirstOrDefault() is { Failed: false, Shown.Capture: { Ok: true } own } ? own : null;
        return (await service.DrawAsync(d.ReadsGauge))?.FirstOrDefault();
    }

    /// <summary>A screen read from its own capture (<see cref="A350DisplayPanel.OwnCapture"/>: the MFDs, plan v2-03; the PFDs, plan
    /// v2-04) reads the monitor's latest reading's capture as this gives it: the display's own capture where a unit shows it; an empty
    /// capture where its reading holds none (dark, shown nowhere, its unit starting), so its
    /// reader reads nothing there; null with no reading, or one that could not be made (the caller does as for a draw that failed).
    /// Every caller asks the reading's darkness and words first (<see cref="IsDark"/>, <see cref="NoDisplayWords"/>, NowhereSaid), so
    /// the empty capture only keeps the MFD window from saying "not available yet" for a screen whose reading says why it is empty.</summary>
    internal static A350DrawCapture? ReadingCapture(A350ScreenReading? reading) =>
        reading is null || reading.Failed ? null : reading.Shown?.Capture ?? NoCaptures.GetValue(reading, _ => NoCapture());

    /// <summary>The empty capture of each reading with no display drawn: the same object for as long as the reading is the screen's
    /// latest, a new one with the next reading. A window tells draws apart by identity (<see cref="A350ShownCapture"/>): a new object
    /// per call made the monitor's latest look newer than a fresh draw just shown, and one shared object for every reading would hide
    /// a screen that goes dark after a fresh draw, as the same draw.</summary>
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<A350ScreenReading, A350DrawCapture> NoCaptures = new();

    private static A350DrawCapture NoCapture() => new("DU_A350", Array.Empty<DrawnText>(), Array.Empty<DrawnFrame>(),
        Array.Empty<DrawnElement>(), null, 0) { Shapes = Array.Empty<DrawnShape>(), Displays = Array.Empty<DrawnDisplay>() };

    /// <summary>What a screen's reading says in place of its lines when it is not dark and shows no display: "Not shown on any
    /// screen.", its unit's own starting texts, the reading's failure, or <see cref="A350.Display.A350DisplayStatus.Blank"/> with
    /// nothing said; null for no reading, a dark one or one that shows a display. The status display and the MFD window say these
    /// words, both from here.</summary>
    internal static string? NoDisplayWords(A350ScreenReading? reading) =>
        reading is { Dark: false, Shown: null } ? reading.Said ?? A350.Display.A350DisplayStatus.Blank : null;

    /// <summary>An own-capture screen's <see cref="NoDisplayWords"/> from the monitor's latest reading, for its window.</summary>
    internal string? PanelNoDisplayWords(A350DisplayPanel d) => d.OwnCapture ? NoDisplayWords(Pfd?.Latest(d.Screens[0])) : null;

    /// <summary>The display reader, or null while it is not running.</summary>
    public A350DisplayService? Displays
    {
        get => _displays;
        set
        {
            if (_displays is { } before && _unitsHeard is { } heard) before.UnitsRead -= heard;
            _displays = value;
            if (value == null) return;
            // When the units were last read, for the readers of UnitStates (UnitStateNow): MainForm notes the reading itself.
            _unitsHeard ??= (_, _) => NoteUnitsRead();
            value.UnitsRead += _unitsHeard;
            // What the display component reads is held against these [A350-15]. Continuous only: a value read on request
            // can be as old as the request, and would read as a disagreement.
            var keys = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (key, def) in GetVariables())
                if (def.Type == SimVarType.LVar && def.UpdateFrequency == UpdateFrequency.Continuous)
                    keys.TryAdd(def.Name, key);
            value.StreamedLVars = keys.Keys.ToList();
            value.LVarCached = name => keys.TryGetValue(name, out var key) ? _sim?.GetCachedVariableValue(key) : null;
            // An OIS on the center lower screen covers it whole: the service places no display there [A350-36]. From the two place
            // variables the OIS window's gate streams; a value never delivered is not covered.
            string captainPos = KeyForInput(OisPlaceVars(false).Pos), firstOfficerPos = KeyForInput(OisPlaceVars(true).Pos);
            value.CenterLowerShowsOis = () => _sim is { } sim && CenterLowerShowsOis(Cached(sim, captainPos), Cached(sim, firstOfficerPos));
        }
    }

    private A350DisplayService? _displays;

    /// <summary>The aircraft's own crash window, asked every few seconds (MainForm wires it with the display service), or null.</summary>
    public A350CrashPoll? CrashPoll { get; set; }

    /// <summary>The crash window's sentence while it shows, else null: the first line of every A350 display window ([A350-35]).</summary>
    internal string? CrashSentence() => CrashPoll?.Sentence;

    /// <summary>The background E/WD call-outs (and the Alt+E window's source), or null.</summary>
    public A350EcamMonitor? Ecam { get; set; }

    /// <summary>The background display reads (FMA call-outs, each display's latest draw), or null.</summary>
    public A350PfdMonitor? Pfd { get; set; }

    /// <summary>The six display units' latest states, fed by the display service's <c>UnitsRead</c> (MainForm wires it): the display
    /// power keys' labels read it, and it is empty (no state) until the first reading. A flight load empties it (<c>OnSimContextReset</c>);
    /// its readers ask it through <see cref="UnitStateNow"/>, which has no state once the readings have stopped.</summary>
    public A350UnitStates UnitStates { get; } = new();

    private Action<IReadOnlyList<A350UnitFacts>, DateTime>? _unitsHeard;   // the display service's UnitsRead handler, to unsubscribe
    private long _unitsReadAt = long.MinValue;   // Clock() at the latest reading of the units (any thread: Interlocked), MinValue for none

    /// <summary>The units were read just now: the display service's <c>UnitsRead</c> calls it on every reading (tests call it beside their
    /// <see cref="A350UnitStates.Note"/>).</summary>
    internal void NoteUnitsRead() => Interlocked.Exchange(ref _unitsReadAt, Clock());

    /// <summary>Whether the units were read within <see cref="A350PfdMonitor.MaxAge"/>, the age after which every display says it is
    /// not read: the background monitor reads them every tick while the reader reads (<see cref="A350PfdMonitor.PeriodMs"/>), and
    /// nothing reads them while the reader does not (an A350 refused or prepared again, no A350 found, a unit that cannot be read).</summary>
    private bool UnitsReadRecently()
    {
        long at = Interlocked.Read(ref _unitsReadAt);
        return at != long.MinValue && Clock() - at <= (long)A350PfdMonitor.MaxAge.TotalMilliseconds;
    }

    /// <summary>A unit's state as the units were last read, null while they were not read recently (<see cref="UnitsReadRecently"/>):
    /// a state the readings no longer feed is no state (review 4, Minor 9), so a stale "Off" keeps no OIS page withheld and sits beside
    /// no "pressed" on a power key. Any thread.</summary>
    internal A350UnitState? UnitStateNow(A350Unit unit) => UnitsReadRecently() ? UnitStates.StateOf(unit) : null;

    /// <summary>A display power key's state (<see cref="A350.A350ButtonStates.PowerKeyState"/>) while the units were read recently, else null.</summary>
    internal string? PowerKeyStateNow(string rowKey) => UnitsReadRecently() ? A350.A350ButtonStates.PowerKeyState(rowKey, UnitStates) : null;

    /// <summary>A flight load: the units' states are forgotten, as their neighbors' call-out state is (a reading with no unit, which raises
    /// <see cref="A350UnitStates.Changed"/> for every power key that had a state), until the new flight's first reading. The readers then
    /// see no state; a label already painted is not repainted, since MainForm's RefreshDescribedState skips a row with no state.</summary>
    private void ForgetUnitStates()
    {
        Interlocked.Exchange(ref _unitsReadAt, long.MinValue);
        UnitStates.Note(Array.Empty<A350UnitFacts>(), DateTime.UtcNow);
    }

    /// <summary>The time of the latest display key (<see cref="A350DisplayKeys"/>) pressed through MSFSBA, noted where every press passes
    /// (<c>WriteRow</c>): the reconfiguration call-out stays silent for the move that press made.</summary>
    internal A350DisplayKeyPress DisplayKeyPress { get; } = new();

    /// <summary>The display reconfiguration call-out (MainForm wires it to the service's <c>UnitsRead</c>), or null: a flight load resets it.</summary>
    public A350UnitChangeCallout? UnitChange { get; set; }

    /// <summary>The display service's interrupt gate (<see cref="A350InterruptGate"/>), or null: a TCAS resolution advisory notes
    /// its time there, so a red display line just after it is queued behind it.</summary>
    public A350InterruptGate? InterruptGate { get; set; }

    /// <summary>Set on the UI thread as the MFD window opens and closes; read by the display monitor's tick.</summary>
    private volatile bool _mfdWindowOpen;

    /// <summary>An MFD window is open: it says the FMS messages itself, so the background follows them silently.</summary>
    internal bool MfdWindowOpen => _mfdWindowOpen;

    private readonly A350FlashingLines _captainFlashes = new(), _firstOfficerFlashes = new();

    /// <summary>A draw of a display as its status display and its read-out say it: a PFD with what it flashes (A350FlashingLines), which
    /// takes the reads one after another, so it lives here and not in the panel's own pure read.</summary>
    internal IReadOnlyList<string> ReadDisplay(A350DisplayPanel d, A350DrawCapture capture) => d.Key switch
    {
        PfdCaptainKey => _captainFlashes.Apply(A350Pfd.ReadParts(capture), DateTime.UtcNow),
        PfdFirstOfficerKey => _firstOfficerFlashes.Apply(A350Pfd.ReadParts(capture), DateTime.UtcNow),
        // The EFIS legends with each key's state as its panel row reads it from its variables: the FCU draws them alike lit or not.
        FcuDisplayKey => A350GroundDisplays.ReadFcu(capture, key => TryDescribeControlState("A350_" + key, out var state) ? state : null),
        // The selected mark as the ND window reads it: "Selected track" while the FCU is in TRK/FPA (TrackSelected, the one source).
        NdCaptainKey or NdFirstOfficerKey => A350NdPage.Panel(capture, TrackSelected(_sim), NdBeams(_sim)),
        _ => d.Read(capture),
    };

    private const string TrackFpaState = "INI_TRACK_FPA_STATE";

    /// <summary>Whether the FCU is in TRK/FPA (L:INI_TRACK_FPA_STATE 1, the FCU's own selection, which the ND's draw cannot show), as
    /// the definition caches it: the one source for every reading of the ND's selected mark (its window, its Displays panels, its
    /// hotkey), so the same mark never reads two ways. Unread, or with no sim, it is HDG/VS: "Selected heading".</summary>
    internal bool TrackSelected(SimConnectManager? sim) => sim is not null && CachedInput(sim, TrackFpaState) is >= 0.5;

    /// <summary>Where the ND's bars and bearing pointers stand now, for every reading of the ND; null with no sim.</summary>
    internal A350NdBeams? NdBeams(SimConnectManager? sim) => sim is null ? null : new A350NdBeams(key => Cached(sim, key), AdfStations);

    /// <summary>The stations the ADFs are tuned to, from MainForm's radio read every 2 s; null until the first.</summary>
    internal A350AdfStations? AdfStations { get; set; }

    /// <summary>A display as its status display reads it: its name, then the aircraft's crash window's sentence while it shows
    /// (<see cref="CrashSentence"/>), then for a screen where it is when that is not its home ("On the
    /// center lower screen.", the reading's own words), then its lines: "Dark" for a fresh read that is dark, "not available yet" before
    /// a good read (the reader's refusal while it refuses, <see cref="NotAvailableNow"/>), a starting screen's own texts, else what its
    /// reader reads.</summary>
    internal string DisplayText(A350DisplayPanel d)
    {
        var lines = new List<string> { d.Panel };
        // The aircraft's own crash window, while it shows, after the name and before everything else: what follows is a frozen picture.
        if (CrashSentence() is { } crash) lines.Add(crash);
        if (NotFittedSentence(d) is { } notFitted)   // before any dark test: a unit not fitted draws nothing, which is no dark screen
            return string.Join("\r\n", lines.Append(notFitted));
        if (d.Gauge is { } gauge)
        {
            var drawn = Pfd?.Latest(gauge, d.Index);
            lines.AddRange(drawn is null ? new[] { NotAvailableNow() } : DrewDark(d, drawn) ? new[] { DarkScreen } : Lines(drawn));
            return string.Join("\r\n", lines);
        }
        if (Pfd?.Latest(d.Screens[0]) is not { } reading)
            return string.Join("\r\n", lines.Append(NotAvailableNow()));
        if (NoDisplayWords(reading) is { } words)
            lines.Add(words);   // shown nowhere, starting, unreadable, or blank: its words are all
        else
        {
            if (reading.Said is { } said) lines.Add(said);   // where it is shown when that is not its home
            if (reading.Dark) lines.Add(DarkScreen);
            else lines.AddRange(PanelCapture(d) is { } capture ? Lines(capture) : new[] { NotAvailableNow() });   // a neighbour not read yet
        }
        return string.Join("\r\n", lines);

        IReadOnlyList<string> Lines(A350DrawCapture capture) =>
            ReadDisplay(d, capture) is { Count: > 0 } read ? read : new[] { A350.Display.A350DisplayStatus.Blank };
    }
}
