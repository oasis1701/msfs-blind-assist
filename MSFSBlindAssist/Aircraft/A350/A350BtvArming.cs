using System.Globalization;
using System.Text.RegularExpressions;
using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Aircraft.A350;

/// <summary>
/// BTV armed from the ND window in one step (plan 08 Task 2), by the aircraft's own path, measured on 1.2.8 at VCBI (2026-11-03): the
/// ND in PLAN at the 2 NM zoom draws the airport map (ANF); SET LDG RWY on the runway's ident gives the map's function panel its
/// landing runway, which turns its LANDING tab's BTV EXIT AT field on; the exit's distance from the threshold typed there sets the exit;
/// the A/BRK pushbutton pressed after it arms BTV (pressed before, it arms BRK MED, and an exit set after leaves it there; off and on
/// again arms BTV; pressed off with BTV armed it wipes the exit); then the pilot's EFIS mode and range go back. A/BRK is pressed only
/// once the field shows the distance [A350-52]. Pure: the steps, the exits as the ND window reads the map, the field's checks, the words.
/// </summary>
public static class A350BtvArming
{
    /// <summary>The EFIS knobs' positions: PLAN, and the 2 NM zoom step (labelled 1 NM on PLAN).</summary>
    public const int PlanMode = 4, ZoomRange = 3;

    /// <summary>The EFIS mode and range knobs' positions by name, as the ND window lists them.</summary>
    public static readonly IReadOnlyList<string> ModeNames = new[] { "Rose LS", "Rose VOR", "Rose NAV", "Arc", "Plan" };
    public static readonly IReadOnlyList<string> RangeNames = new[]
    {
        "Zoom 0.2 NM", "Zoom 0.5 NM", "Zoom 1 NM", "Zoom 2 NM", "Zoom 5 NM", "10 NM", "20 NM", "40 NM", "80 NM", "160 NM", "320 NM", "640 NM",
    };

    public sealed record Exit(string Name, int Metres);
    /// <summary><paramref name="MapLoading"/>: none were read because the airport map was still loading.</summary>
    public sealed record ExitsRead(string? Runway, IReadOnlyList<Exit> Exits, bool MapLoading = false);

    /// <summary>One thing the ND window does to arm or clear, in the aircraft's own controls.</summary>
    public abstract record Step;
    public sealed record SetEfis(int Mode, int Range) : Step;
    /// <summary>Makes <paramref name="Runway"/> the landing runway. <paramref name="Airport"/>: the airport the runway was listed
    /// for (the aircraft's own list, <see cref="A350ArrivalRunways"/>), whose map alone is clicked for it; null where the runway
    /// was read off the map the ND shows.</summary>
    public sealed record SetLandingRunway(string Runway, string? Airport = null) : Step;
    public sealed record OpenLandingTab : Step;
    /// <summary>Types the exit's distance into BTV EXIT AT and reads the field for it [A350-52]. <paramref name="Name"/>: the exit,
    /// for what is said when the ND does not take it. <paramref name="AutobrakeOff"/>: A/BRK went off before this entry (BTV was
    /// armed, [A350-51]).</summary>
    public sealed record TypeExit(int Metres, string? Name = null, bool AutobrakeOff = false) : Step;
    public sealed record ClearExit : Step;
    public sealed record CloseFunctions : Step;
    public sealed record PressAutobrake(int Times) : Step;
    /// <summary>Reads the ND's BTV exit row for what it shows beside the exit's distance (<see cref="ExitRowRemark"/>), for the
    /// read-back. The row is on the zoomed map alone: the step stands after the last A/BRK press and before the ND goes back.</summary>
    public sealed record ReadExitRow : Step;

    private static readonly Regex Landing = new(@"^Landing runway: (\S+),", RegexOptions.Compiled);
    private static readonly Regex OnRunway = new(@"^(?:Taxiway (\S+)|Runway end), [a-z]+: .*on runway (\S+), about (\d+) m from its threshold$", RegexOptions.Compiled);
    private static readonly Regex BtvExit = new(@"^BTV exit: (?:(\S+), )?(\d+) M\b", RegexOptions.Compiled);

    /// <summary>The landing runway's exits as the ND window reads an ND's zoomed map (its own capture): each taxiway on it with its
    /// distance from the threshold, nearest first; none while no map or no landing runway is drawn.</summary>
    public static ExitsRead ExitsOf(A350DrawCapture capture)
    {
        var lines = A350NdPage.Read(capture).Select(l => l.Spoken).ToList();
        string? runway = lines.Select(l => Landing.Match(l)).FirstOrDefault(m => m.Success)?.Groups[1].Value;
        var exits = lines.Select(l => OnRunway.Match(l)).Where(m => m.Success && m.Groups[2].Value == runway)
            .Select(m => new Exit(m.Groups[1].Success ? m.Groups[1].Value : A350LandingExits.RunwayEnd, int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture)))
            .DistinctBy(e => e.Name).OrderBy(e => e.Metres).ToList();
        return new ExitsRead(runway, exits);
    }

    /// <summary>The landing runway's exits as the ND window lists and arms them [A350-23]: the aircraft's own exit lines
    /// (<see cref="A350LandingExits"/>), those it lets be selected, ahead of the landing threshold, nearest first, each at the
    /// distance its own selection gives BTV, in whole metres (the BTV EXIT AT field takes no more). Null with none: then the ND
    /// window falls back on the map's names (<see cref="ExitsOf"/>). Never MSFSBA's navdata (the owner, 2026-11-22: as the
    /// aircraft itself has them).</summary>
    public static ExitsRead? FromAircraft(A350LandingExits? own) =>
        own is { Offered.Count: > 0 }
            ? new ExitsRead(own.Runway, own.Offered.Select(l => new Exit(l.Name, (int)Math.Round(l.Metres, MidpointRounding.AwayFromZero))).ToList())
            : null;

    /// <summary>Said after the exits where they could only be read off the map's taxiway names: each name stands where it is
    /// drawn, not where its taxiway leaves the runway (KBOS 22L, 2026-11-22: up to 240 m off the aircraft's own).</summary>
    public const string ByTheMapsNames = " Read off the map's names: approximate.";

    /// <summary>The exit set, as the ND's BTV block shows it ("BTV exit: 2430 M", or by its name, "BTV exit: M10, 2636 M"; its own
    /// capture), or null.</summary>
    public static int? ExitSetOf(A350DrawCapture capture) =>
        ExitMatch(capture) is { } m ? int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) : null;

    /// <summary>The same in the window's words: "2430 m", "M10, 2636 m".</summary>
    public static string? ExitShownOf(A350DrawCapture capture) =>
        ExitMatch(capture) is { } m ? (m.Groups[1].Success ? m.Groups[1].Value + ", " : "") + m.Groups[2].Value + " m" : null;

    private static Match? ExitMatch(A350DrawCapture capture) =>
        A350NdPage.Read(capture).Select(l => BtvExit.Match(l.Spoken)).FirstOrDefault(m => m.Success);

    private const string ExitRowLabel = "BTV exit: ";
    private static readonly Regex ExitRow = new(@"^BTV exit: (?:\S+, )?\d+ M(?:, (.+))?, [a-z]+$", RegexOptions.Compiled);

    /// <summary>The BTV block's exit row among the ND's lines ("BTV exit: 1970 M, TOO SHORT, amber").</summary>
    public static bool IsExitRow(string spoken) => spoken.StartsWith(ExitRowLabel, StringComparison.Ordinal);

    /// <summary>What the exit row shows beside the exit and its distance, in the aircraft's own words and without the colour:
    /// "TOO SHORT" (OMDB 30L at cruise, 2026-12-22: its stop line lay past the exit, the distance and the words amber). Null
    /// with the distance alone, or for a line that is not the row.</summary>
    public static string? ExitRowRemark(string exitRow) =>
        ExitRow.Match(exitRow) is { Success: true } m && m.Groups[1].Success ? m.Groups[1].Value : null;

    /// <summary>The autobrake's word in the PFD's FMA autothrust column ("BTV", "BRK MED"), or null with none armed.</summary>
    public static string? AutobrakeOf(IEnumerable<string> pfdLines) =>
        pfdLines.Select(l => l.Trim()).FirstOrDefault(l => l.StartsWith("FMA autothrust:", StringComparison.Ordinal))?["FMA autothrust:".Length..]
            .Split(';').Select(p => p.Split(',')[0].Trim()).FirstOrDefault(w => w == "BTV" || w.StartsWith("BRK ", StringComparison.Ordinal));

    private static List<Step> Zoomed(int mode, int range, IEnumerable<Step> inner)
    {
        bool move = (mode, range) != (PlanMode, ZoomRange);
        var steps = new List<Step>();
        if (move) steps.Add(new SetEfis(PlanMode, ZoomRange));
        steps.AddRange(inner);
        if (move) steps.Add(new SetEfis(mode, range));
        return steps;
    }

    /// <summary>The FMA's word with BTV armed (<see cref="AutobrakeOf"/>).</summary>
    public const string Btv = "BTV";

    /// <summary>Arms <paramref name="exit"/> on <paramref name="runway"/>. Off: the exit, then A/BRK once. On a level (BRK MED),
    /// which an exit set after it leaves: the exit, then A/BRK off and on. On BTV [A350-51]: A/BRK off first, then the exit, then
    /// A/BRK on, as the aircraft wipes the exit when A/BRK goes off with BTV armed (2.0.0), so an exit typed before that press
    /// is gone and the on press arms BRK MED. Last, with the map still up, the exit row is read for the read-back
    /// (<see cref="ReadExitRow"/>).</summary>
    public static IReadOnlyList<Step> ArmSteps(string runway, Exit exit, int mode, int range, string? autobrake)
    {
        bool onBtv = autobrake == Btv;
        var inner = new List<Step> { new SetLandingRunway(runway), new OpenLandingTab() };
        if (onBtv) inner.Add(new PressAutobrake(1));
        inner.Add(new TypeExit(exit.Metres, exit.Name, AutobrakeOff: onBtv));
        inner.Add(new CloseFunctions());
        inner.Add(new PressAutobrake(autobrake == null || onBtv ? 1 : 2));
        inner.Add(new ReadExitRow());
        return Zoomed(mode, range, inner);
    }

    /// <summary>Clears the exit (BTV EXIT AT, CLR then ENTER: it cleared in flight, not on the stand, and the manual names no way)
    /// and, with BTV armed, takes it off with one A/BRK press, the one sure clear (2026-11-03); an autobrake level stays the pilot's.</summary>
    public static IReadOnlyList<Step> ClearSteps(int mode, int range, string? autobrake)
    {
        var inner = new List<Step> { new OpenLandingTab(), new ClearExit(), new CloseFunctions() };
        if (autobrake == "BTV") inner.Add(new PressAutobrake(1));
        return Zoomed(mode, range, inner);
    }

    /// <summary>Makes <paramref name="runway"/> the map's landing runway alone; the function panel its check may open is closed again.
    /// <paramref name="airport"/>: the airport the runway was listed for (<see cref="SetLandingRunway.Airport"/>).</summary>
    public static IReadOnlyList<Step> RunwaySteps(string runway, int mode, int range, string? airport = null) =>
        Zoomed(mode, range, new Step[] { new SetLandingRunway(runway, airport), new CloseFunctions() });

    private const string AirportLine = "Airport: ", LoadingLine = "ARPT MAP LOADING";

    /// <summary>How long the zoomed ND is read for the airport's name; how long while it says ARPT MAP LOADING, when it draws no name,
    /// no exit and no function panel (OTHH from about 95 NM, 2026-12-24: still loading 20 s after the knobs moved, loaded within a
    /// minute); and how long a load goes on before it is said.</summary>
    public const int MapNameMs = 8000, MapLoadMs = 60000, SayLoadingMs = 3000;

    /// <summary>Said once while the window waits for the map, and the refusal when it is still loading after <see cref="MapLoadMs"/>.</summary>
    public const string LoadingSentence = "The airport map is loading.", StillLoadingSentence = "The airport map is still loading: try again in a moment.";

    /// <summary>Whether the ND says that its airport map is loading.</summary>
    public static bool IsMapLoading(IEnumerable<MfdLine> lines) => lines.Any(l => l.Spoken.StartsWith(LoadingLine, StringComparison.Ordinal));

    /// <summary>Waits for the airport map on the zoomed ND, true when it is still loading at the end. A draw that fails
    /// (<paramref name="read"/> gives null) says nothing of the map: what the last one showed stands. <paramref name="nameMs"/>: how
    /// long the airport's name is waited for while the ND does not say loading. <paramref name="stopped"/> ends the wait (the window
    /// closed, the aircraft gone), with false.</summary>
    public static async Task<bool> MapStillLoadingAsync(Func<Task<IReadOnlyList<MfdLine>?>> read, Func<int, Task> wait, Action sayLoading,
        int nameMs = MapNameMs, Func<bool>? stopped = null)
    {
        bool loading = false, said = false;
        for (int waited = 0; ; waited += ReadEveryMs)
        {
            if (stopped?.Invoke() == true) return false;
            var shown = await read();
            if (stopped?.Invoke() == true) return false;
            if (shown is { } lines)
            {
                if (lines.Any(l => IsAirportLine(l.Spoken))) return false;
                loading = IsMapLoading(lines);
            }
            if (waited >= (loading ? MapLoadMs : nameMs)) return loading;
            if (loading && !said && waited >= SayLoadingMs)
            {
                said = true;
                sayLoading();
            }
            await wait(ReadEveryMs);
        }
    }

    /// <summary>The airport map's own line among the ND's ("Airport: FINKENWERDER EDHI XFW": its name, ident and code).</summary>
    public static bool IsAirportLine(string spoken) => spoken.StartsWith(AirportLine, StringComparison.Ordinal);

    /// <summary>Whether the map's airport line names <paramref name="airport"/>, an ident.</summary>
    public static bool MapShows(string spoken, string airport) =>
        IsAirportLine(spoken) && spoken[AirportLine.Length..].Split(' ', StringSplitOptions.RemoveEmptyEntries).Contains(airport);

    /// <summary>The refusal when the ND's map is another airport's than the one the runway was listed for: on the ground the ND in
    /// Plan shows the departure's map, and a runway of the same name there would become the landing runway. It names the way that
    /// works on any map, as <see cref="HiddenRunwaySentence"/> does.</summary>
    public static string OtherAirportSentence(string runway, string airport) =>
        $"The airport map does not show {airport}, so runway {runway} cannot be set there: choose runway {runway} in the MFD's arrival.";

    private static readonly Regex TabRunway = new(@"^RWY: ([^\s,]+)", RegexOptions.Compiled);

    /// <summary>The runway the function panel's LANDING tab holds ("RWY: 13L 3010 M, green; ..."), or null with none ("RWY: none, green"
    /// until a landing runway is set).</summary>
    public static string? LandingTabRunway(IEnumerable<MfdLine> lines) =>
        lines.Where(l => l.Kind == "text").Select(l => TabRunway.Match(l.Spoken)).FirstOrDefault(m => m.Success)?.Groups[1].Value
            is { } rwy && rwy != "none" ? rwy : null;

    /// <summary>True when the LANDING tab already holds <paramref name="runway"/> and its BTV EXIT AT takes a distance (not grey): the
    /// FMS arrival's runway, as at KJFK 13L (2026-11-21), where SET LDG RWY on the map is then not needed.</summary>
    public static bool LandingTabHolds(IReadOnlyList<MfdLine> lines, string runway) =>
        LandingTabRunway(lines) == runway
        && lines.Any(l => IsExitField(l) && !l.Spoken.EndsWith(", grey", StringComparison.Ordinal));

    /// <summary>How long the LANDING tab is read for the runway after its click, and the BTV EXIT AT field for an entry after its
    /// ENTER, a read every <see cref="ReadEveryMs"/>.</summary>
    public const int LandingTabDrawMs = 2000, EntryShownMs = 2000, ReadEveryMs = 500;

    /// <summary>How long the ND is read for its exit row at the end of an arming (<see cref="ReadExitRow"/>).</summary>
    public const int ExitRowDrawMs = 2000;

    /// <summary><see cref="LandingTabHolds"/>, read until it does or <see cref="LandingTabDrawMs"/> are over [A350-52]: a tab just
    /// clicked is not drawn in the next read (KMIA 09, 2026-12-21: judged a quarter second after the click, the tab that held the
    /// runway was taken for one that did not, and the window went looking for the runway's name on the map).</summary>
    public static async Task<bool> LandingTabHoldsWithinAsync(Func<Task<IReadOnlyList<MfdLine>>> read, string runway, Func<int, Task> wait)
    {
        for (int waited = 0; ; waited += ReadEveryMs)
        {
            if (LandingTabHolds(await read(), runway)) return true;
            if (waited >= LandingTabDrawMs) return false;
            await wait(ReadEveryMs);
        }
    }

    private const string ExitFieldLabel = "BTV EXIT AT:";
    private static readonly Regex Colour = new(@", [a-z]+$", RegexOptions.Compiled);
    private static readonly Regex Whole = new(@"^(\d+)\b", RegexOptions.Compiled);

    /// <summary>The LANDING tab's BTV EXIT AT field among the function panel's lines.</summary>
    public static bool IsExitField(MfdLine line) => line.Kind == "field" && line.Spoken.StartsWith(ExitFieldLabel, StringComparison.Ordinal);

    /// <summary>Whether the BTV EXIT AT field still holds an exit, from its line; not known without one.</summary>
    public static bool HoldsExit(string? field) => FieldValue(field) is { } value && Whole.IsMatch(value);

    /// <summary>What Clear BTV says at its end: the autobrake, and the exit when the ND keeps it (<paramref name="field"/>: the BTV EXIT AT
    /// field after CLR and ENTER). On the ground it does: CLR, BACKSPACE, a 0 and A/BRK all left it there (OTHH from the stand at OMDB,
    /// 2026-12-25), and only the map's own SET and UNSET BTV EXIT take it off. With BTV armed A/BRK, pressed after, wipes it.</summary>
    public static string ClearedSentence(string? autobrake, string? field, bool wasArmed, int mode, int range) =>
        (autobrake == Btv ? "BTV still armed." : "BTV off.")
        + (!HoldsExit(field) || wasArmed && autobrake != Btv ? "" : $" The ND keeps the exit, {FieldValue(field)}.") + Back(mode, range);

    /// <summary>What the BTV EXIT AT field shows of a typed distance.</summary>
    public enum ExitEntry
    {
        /// <summary>The field shows the distance.</summary>
        Taken,
        /// <summary>The field shows what it showed before the entry: the keys did not reach it.</summary>
        NotTaken,
        /// <summary>The field was not read, or changed to something that is not the distance: nothing is claimed.</summary>
        Unknown,
    }

    /// <summary>What the field holds: its line less the label and the colour ("none M FROM THRESHOLD", "2430 M").</summary>
    private static string? FieldValue(string? spoken) =>
        spoken != null && spoken.StartsWith(ExitFieldLabel, StringComparison.Ordinal)
            ? Colour.Replace(spoken[ExitFieldLabel.Length..], "").Trim() : null;

    /// <summary>Whether the BTV EXIT AT field took <paramref name="metres"/>, from its line <paramref name="before"/> the entry and
    /// <paramref name="after"/> it [A350-52]: taken when it shows the distance; not taken only when it shows what it showed before
    /// (a colour is no entry); else unknown, never a refusal on a form of the field not seen yet.</summary>
    public static ExitEntry EntryOf(string? before, string? after, int metres)
    {
        if (FieldValue(after) is not { } now) return ExitEntry.Unknown;
        if (Whole.Match(now) is { Success: true } m && m.Groups[1].Value == metres.ToString(CultureInfo.InvariantCulture)) return ExitEntry.Taken;
        return FieldValue(before) == now ? ExitEntry.NotTaken : ExitEntry.Unknown;
    }

    /// <summary><see cref="EntryOf"/> of the field read again (<paramref name="field"/>: its line now, null when it is not read)
    /// until it shows the distance or <see cref="EntryShownMs"/> are over: then what the last read says.</summary>
    public static async Task<ExitEntry> EntryWithinAsync(string? before, Func<Task<string?>> field, int metres, Func<int, Task> wait)
    {
        for (int waited = 0; ; waited += ReadEveryMs)
        {
            var entry = EntryOf(before, await field(), metres);
            if (entry == ExitEntry.Taken || waited >= EntryShownMs) return entry;
            await wait(ReadEveryMs);
        }
    }

    /// <summary>Said when the ND did not take the exit's distance, typed twice [A350-52]: A/BRK is then not pressed (with no exit
    /// it arms BRK MED), unless it went off before the entry (<see cref="TypeExit.AutobrakeOff"/>: BTV was armed), which is said.</summary>
    public static string ExitNotTakenSentence(TypeExit entry) =>
        FormattableString.Invariant($"Exit {entry.Name} not set: the ND did not take {entry.Metres} meters. ")
        + (entry.AutobrakeOff ? AutobrakeOffNow : "A/BRK not pressed.") + MfdOnFlightPlan;

    private const string AutobrakeOffNow = "The autobrake is off now.";

    /// <summary>Said when the ND window was closed before its run was done: what the run leaves behind, <paramref name="autobrakeOff"/>
    /// when A/BRK went off for an exit that was then not armed ([A350-51]).</summary>
    public static string StoppedSentence(int mode, int range, bool autobrakeOff) =>
        "Stopped: the ND window was closed." + (autobrakeOff ? " " + AutobrakeOffNow : "") + Back(mode, range);

    /// <summary>Why the entry could not be made at all (<paramref name="why"/>), with the autobrake's state when A/BRK went off
    /// for it (<see cref="TypeExit.AutobrakeOff"/>).</summary>
    public static string EntryRefusal(TypeExit entry, string why) => entry.AutobrakeOff ? why + " " + AutobrakeOffNow : why;

    /// <summary>The refusal when a click on the runway's name opens another name's menu (its first item SET BTV EXIT, not SET LDG
    /// RWY): at KJFK 13L's name shares its point with taxiways C1 and U1 (2026-11-21).</summary>
    public static string HiddenRunwaySentence(string runway) =>
        $"Runway {runway}'s name on the airport map lies under a taxiway's, so SET LDG RWY cannot be reached there: choose runway {runway} in the MFD's arrival.";

    public static string ExitsSentence(ExitsRead read) =>
        read.MapLoading ? StillLoadingSentence
            : read.Runway == null || read.Exits.Count == 0
            ? "The airport map shows no exits for the landing runway."
            : $"Runway {read.Runway} exits: " + string.Join(", ", read.Exits.Select((e, i) => i == 0 ? $"{e.Name} {e.Metres} meters" : $"{e.Name} {e.Metres}")) + ".";

    /// <summary>The exit chosen from an earlier read, as a fresh read of the map has it now: armed at its distance now, or refused when the
    /// landing runway changed or the exit is gone (review 2026-11-04: a list read at the gate armed the departure's runway on approach).</summary>
    public static (Exit? Exit, string? Refusal) Recheck(Exit chosen, string runway, ExitsRead fresh)
    {
        if (fresh.Runway == null || fresh.Exits.Count == 0) return (null, ExitsSentence(fresh));
        if (fresh.Runway != runway) return (null, $"The landing runway is now {fresh.Runway}, not {runway}: choose an exit again, then Arm exit.");
        // Of two junctions of one name (the navdata lists both), the one chosen: the nearest to where it stood.
        return fresh.Exits.Where(e => e.Name == chosen.Name).OrderBy(e => Math.Abs(e.Metres - chosen.Metres)).FirstOrDefault() is { } now
            ? (now, null)
            : (null, $"Exit {chosen.Name} is no longer on runway {runway}: choose an exit again, then Arm exit.");
    }

    /// <summary>Said before a read of the exits turns the side's EFIS knobs to the zoomed Plan, and where they come back to.</summary>
    public static string ReadingSentence(int mode, int range) =>
        (mode, range) == (PlanMode, ZoomRange) || mode < 0 || mode >= ModeNames.Count || range < 0 || range >= RangeNames.Count
            ? "Reading the exits."
            : $"Reading the exits: the ND goes to Plan, zoomed, then back to {ModeNames[mode]}, {RangeNames[range]}.";

    /// <summary>The exit was typed on the KCCU, so the side's MFD was put on its F-PLN page first (<see cref="A350NdInput"/>): said.
    /// <paramref name="rowShows"/>: what the ND's exit row shows beside the distance (<see cref="ExitRowRemark"/>), said after the
    /// exit (the owner, 2026-12-22, "Yes, say it": the row read TOO SHORT at OMDB and the read-back had nothing of it).</summary>
    public static string ArmedSentence(Exit exit, int mode, int range, string? rowShows = null) =>
        $"BTV armed, exit {exit.Name}, {exit.Metres} meters." + RowShows(rowShows) + Back(mode, range) + MfdOnFlightPlan;

    /// <summary>" The ND shows TOO SHORT." for what the exit row shows beside the distance, else nothing.</summary>
    private static string RowShows(string? remark) => remark == null ? "" : $" The ND shows {remark}.";

    /// <summary>The exit was typed but the FMA does not show BTV after it (R23, plan 28's first flight, 2026-11-24 23:37: the aircraft
    /// refused the entry, and "Exit L11 set" was untrue): it claims nothing about the distance and names the step that worked a minute
    /// later. With <see cref="RejectedTakeoff"/> on the FMA it names no such step: on the ground A/BRK arms that and never BTV, so
    /// another press ends the same way (TJSJ, 2026-12-22, parked, four runs; the owner the same day: "Yes, change it").
    /// <paramref name="rowShows"/>: as in <see cref="ArmedSentence"/>, said ahead of the advice.</summary>
    public static string NotArmedSentence(Exit exit, string? autobrake, int mode, int range, string? rowShows = null) =>
        $"Exit {exit.Name} not armed: the FMA shows {autobrake ?? "no autobrake"}, not BTV." + RowShows(rowShows) + " "
        + (autobrake == RejectedTakeoff ? "BTV arms only in flight." : "Press Arm exit again.") + Back(mode, range) + MfdOnFlightPlan;

    /// <summary>The FMA's word with the rejected take-off autobrake armed (<see cref="AutobrakeOf"/>): what A/BRK arms on the ground.</summary>
    public const string RejectedTakeoff = "BRK RTO";

    /// <summary>What the pilot's MFD now shows after a value was typed into the ND.</summary>
    public const string MfdOnFlightPlan = " The MFD shows its F-PLN.";

    /// <summary>" ND back to Arc, 20 NM." when the ND was moved for the arming, else nothing.</summary>
    public static string Back(int mode, int range) =>
        (mode, range) == (PlanMode, ZoomRange) || mode < 0 || mode >= ModeNames.Count || range < 0 || range >= RangeNames.Count
            ? "" : $" ND back to {ModeNames[mode]}, {RangeNames[range]}.";
}
