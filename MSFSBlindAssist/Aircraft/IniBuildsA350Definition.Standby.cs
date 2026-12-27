using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.Aircraft.A350;
using MSFSBlindAssist.Aircraft.A350.Display;
using MSFSBlindAssist.Utils.Logging;

namespace MSFSBlindAssist.Aircraft;

/// <summary>The A350's two standby units, the ISIS (unit 1) and the SND (unit 2), by unit: what each draws, whichever picture its MODE
/// key gives it, for their windows and for the read-back of their keys ([A350-62]).</summary>
public partial class IniBuildsA350Definition
{
    /// <summary>The two units' own gauges. Their index says nothing of the unit: the aircraft lists them in either order (2026-12-26).</summary>
    private static readonly A350DisplayPanel[] StandbyUnits =
        Enumerable.Range(0, 2).Select(i => A350DisplayPanel.OfGauge("ISIS", "A350_DISP_ISIS", "ISIS", i, A350StandbyDisplays.Read)).ToArray();

    /// <summary>The units' light, unit 1's and unit 2's: their minus and plus keys turn it, and MODE switches unit 2 off with its own at 0.</summary>
    internal static readonly string[] StandbyLights = { "INI_BRIGHTNESS_ISIS_SFD", "INI_BRIGHTNESS_ISIS_SND" };

    private volatile int _isisIndex = -1;   // which of StandbyUnits is unit 1; -1 while not told apart

    /// <summary>The flight display's gauge or the navigation display's: each keeps its picture, whichever unit shows it.</summary>
    private A350DisplayPanel PictureGauge(A350StandbyPicture picture) =>
        DisplayPanels.First(d => d.Key == (picture == A350StandbyPicture.Flight ? SfdDisplay : SndDisplayKey));

    private A350StandbyPicture? PictureOf(A350DisplayPanel unit) =>
        Pfd?.Latest(unit.Gauge!, unit.Index) is { } drawn && !DrewDark(unit, drawn) ? A350StandbyDisplays.Picture(drawn) : null;

    /// <summary>A unit's own gauge, or null while the two are not told apart. MODE switches only unit 2 off, so one dark gauge beside a lit
    /// one, with unit 2's light at 0 and unit 1's on, is unit 2, whatever was believed. Until that is seen, the unit first seen on the
    /// flight display while the other is on the navigation display is taken for unit 1, as they start. Built without unit 2, the gauge
    /// that lights is unit 1.
    /// <para>A light can come to 0 before the unit's dark picture. Two cases then tell nothing: the ISIS failure, which takes both lights to
    /// 0, and unit 2 turned down by its minus key (<see cref="NoteSecondLight"/>).</para></summary>
    private A350DisplayPanel? StandbyUnit(int unit)
    {
        A350DrawCapture? first = Pfd?.Latest("ISIS", 0), second = Pfd?.Latest("ISIS", 1);
        bool alone = NotFittedSentence(PictureGauge(A350StandbyPicture.Navigation)) != null;
        if (alone || first != null && second != null)
        {
            bool firstDark = first == null || DrewDark(StandbyUnits[0], first), secondDark = second == null || DrewDark(StandbyUnits[1], second);
            if (firstDark != secondDark)
            {
                if (alone || LightOf(2) is < 0.001 && LightOf(1) is not < 0.001 && !(_secondDimmed && _isisIndex >= 0)) _isisIndex = firstDark ? 1 : 0;
            }
            else if (!firstDark && _isisIndex < 0 && PictureOf(StandbyUnits[0]) is { } one && PictureOf(StandbyUnits[1]) is { } two && one != two)
                _isisIndex = one == A350StandbyPicture.Flight ? 0 : 1;
        }
        return _isisIndex is var isis && isis < 0 ? null : StandbyUnits[unit == 1 ? isis : 1 - isis];
    }

    /// <summary>A light that comes to 0 from below this came down by the minus key (0.05 a press; a held key's steps can fall between two
    /// deliveries), from above it by MODE, which takes it off at once.</summary>
    private const double DimmedFrom = 0.3;

    private static readonly string SecondLightKey = A350PanelLamps.InputKey(StandbyLights[1]);
    private double? _secondLight;           // unit 2's light as last delivered
    private volatile bool _secondDimmed;    // it is at 0 by its minus key, not by MODE

    /// <summary>Unit 2's light as the stream delivers it: how it came to 0 tells whether MODE switched the unit off.</summary>
    private void NoteSecondLight(double value)
    {
        if (value >= 0.001) _secondDimmed = false;
        else if (_secondLight is >= 0.001 and < DimmedFrom) _secondDimmed = true;
        _secondLight = value;
    }

    private double? LightOf(int unit) => _sim is { } sim ? Cached(sim, KeyForInput(StandbyLights[unit - 1])) : null;

    /// <summary>The gauge that shows what a unit draws now: its own, or before that has a draw the gauge of the picture it should show, the
    /// one the other unit does not.</summary>
    private A350DisplayPanel StandbyGauge(int unit)
    {
        if (StandbyUnit(unit) is { } own && Pfd?.Latest(own.Gauge!, own.Index) != null) return own;
        bool swapped = StandbyUnit(3 - unit) is { } other && PictureOf(other) == HomePicture(unit);
        return PictureGauge(swapped ? HomePicture(3 - unit) : HomePicture(unit));
    }

    /// <summary>A unit's window feed: what the unit draws, and a first line while MODE has given it the other unit's picture.</summary>
    internal Forms.A350.A350DisplayFeed StandbyFeed(int unit) => new(
        _ => PanelCapture(StandbyGauge(unit)),
        async _ =>
        {
            var gauge = StandbyGauge(unit);
            var fresh = await FreshPanelCaptureAsync(gauge);
            // The unit's own gauge failing leaves the picture's, which draws the same.
            return fresh is { Ok: false } && StandbyUnits.Contains(gauge)
                ? await FreshPanelCaptureAsync(PictureGauge(PictureOf(gauge) ?? HomePicture(unit))) : fresh;
        },
        _ => IsDark(StandbyGauge(unit)),
        (capture, _) => A350StandbyDisplays.Read(capture))
    {
        Said = _ => StandbyGauge(unit) is var gauge && PanelCapture(gauge) is { } drawn && !DrewDark(gauge, drawn)
            && A350StandbyDisplays.Picture(drawn) is var picture && picture != HomePicture(unit) ? Shows(picture) : null,
        Crash = CrashSentence,
        Refused = DisplaysRefused,
    };

    private static A350StandbyPicture HomePicture(int unit) => unit == 1 ? A350StandbyPicture.Flight : A350StandbyPicture.Navigation;

    private static string Shows(A350StandbyPicture picture) =>
        picture == A350StandbyPicture.Flight ? "Shows the standby flight display." : "Shows the standby navigation display.";

    /// <summary>The unit a panel row works: 1 the ISIS, 2 the SND, 0 for any other row and for the typed QNH.</summary>
    internal static int StandbyUnitOf(string rowKey)
    {
        if (!rowKey.StartsWith("A350_ISIS_", StringComparison.Ordinal)) return 0;
        string key = rowKey.Split('#')[0];
        return key.EndsWith("_1", StringComparison.Ordinal) ? 1 : key.EndsWith("_2", StringComparison.Ordinal) ? 2 : 0;
    }

    /// <summary>Why the ISIS's knob does not turn its QNH now: its menu is open, or the unit shows the navigation display; else null.</summary>
    private string? IsisKnobTaken()
    {
        if (Pfd is not { } pfd) return null;
        if (StandbyUnit(1) is { } own && PictureOf(own) == A350StandbyPicture.Navigation) return A350BaroEntry.IsisShowsNavigation;
        // The flight picture's gauge, drawn every other tick, tells the menu sooner than the unit's own, drawn now and then.
        return PanelCapture(PictureGauge(A350StandbyPicture.Flight)) is { } sfd && A350StandbyDisplays.Menu(sfd) != null
            ? A350BaroEntry.IsisMenuOpen : null;
    }

    /// <summary>How long a standby key's result is waited for, and how often it is looked for. The unit draws a key's result one step late,
    /// 1 to 2 s after it (measured 2026-12-24), and a tick of the monitor can take 1.2 s.</summary>
    internal const int StandbyWaitMs = 3600, StandbyPollMs = 200;

    /// <summary>What a unit shows that its keys change: its menu line, its STD or baro line, its picture, or dark.</summary>
    private sealed record StandbyShown(A350StandbyPicture? Picture, string? Menu, string? Baro);

    private StandbyShown? StandbyNow(int unit)
    {
        var gauge = StandbyGauge(unit);
        if (PanelCapture(gauge) is not { } drawn) return null;
        if (DrewDark(gauge, drawn)) return new StandbyShown(null, null, null);
        var baro = A350StandbyDisplays.Read(drawn).FirstOrDefault(l => l.StartsWith("STD,", StringComparison.Ordinal) || l.StartsWith("Baro:", StringComparison.Ordinal));
        return new StandbyShown(A350StandbyDisplays.Picture(drawn), A350StandbyDisplays.Menu(drawn), baro);
    }

    private readonly Dictionary<int, (int Press, bool Owed)> _standbyPress = new();   // the UI thread's own: each unit's latest key
    private int _standbySeq;

    /// <summary>A key of a standby unit sent: its result is said once the unit's screen shows it, the menu line first. True when that
    /// is the press's confirmation; false when "&lt;name&gt; pressed" is still owed now: nothing is drawn to read back, or no menu
    /// is up and the key (LS/DIR TO) opens none.</summary>
    private bool ReadStandbyKeyBack(int unit, A350PlacedRow row, ScreenReaderAnnouncer announcer)
    {
        bool Is(string key) => row.Key.StartsWith("A350_ISIS_" + key, StringComparison.Ordinal);
        if (StandbyNow(unit) is not { } before) return false;
        double? light = Is("MINUS") || Is("PLUS") ? LightOf(unit) : null;
        bool shows = Is("MENU") || Is("MODE") || Is("KNOB") && before.Baro != null || light != null;
        bool owed = before.Menu != null || shows || _standbyPress.TryGetValue(unit, out var last) && last.Owed;
        int press = ++_standbySeq;
        _standbyPress[unit] = (press, owed);
        _ = StandbyKeyAsync(unit, SaidName(row.Key, row.Name), before, Is("MODE") ? StandbyNow(3 - unit) : null, light, press, owed, announcer);
        return owed;
    }

    /// <summary>Follows a unit's screen after a key and says each change of what its keys work; unchanged to the end, the menu line that
    /// stays, else "&lt;name&gt; pressed". Not only the first change: with keys pressed close together an earlier one's result
    /// shows first. A newer key of the unit takes over. MODE (<paramref name="other"/>) changes the other unit's picture too, or only
    /// that; minus and plus (<paramref name="light"/>) their unit's light.</summary>
    private async Task StandbyKeyAsync(int unit, string name, StandbyShown before, StandbyShown? other, double? light, int press, bool owed,
        ScreenReaderAnnouncer announcer)
    {
        bool Stale() => _disposed || _standbyPress.GetValueOrDefault(unit).Press != press;
        void Say(string said)
        {
            announcer.Announce(said);
            owed = false;
            _standbyPress[unit] = (press, false);
        }
        try
        {
            for (int waited = 0; waited < StandbyWaitMs; waited += StandbyPollMs)
            {
                // Pressed again at each look: the monitor then draws the unit on every tick of the wait.
                var gauge = StandbyGauge(unit);
                Pfd?.Pressed(gauge.Gauge!, gauge.Index);
                if (other != null && StandbyGauge(3 - unit) is var second) Pfd?.Pressed(second.Gauge!, second.Index);
                await Delay(StandbyPollMs);
                if (Stale()) return;
                if (StandbyNow(unit) is { } now && now != before)
                {
                    string? said = Change(name, before, now);
                    before = now;
                    if (said != null) Say(said);
                }
                if (other != null && StandbyNow(3 - unit) is { } its && its != other)
                {
                    if (its.Picture != other.Picture)
                        Say((unit == 1 ? "SND " : "ISIS ") + (its.Picture is { } picture ? Shows(picture).TrimEnd('.').Replace("Shows", "shows") : "is dark"));
                    other = its;
                }
                if (light != null && LightOf(unit) is { } level && level != light)
                {
                    light = level;
                    Say(Brightness(level));
                }
            }
            if (owed) announcer.Announce(light is { } stays ? Brightness(stays) : before.Menu ?? $"{name} pressed");
        }
        catch (Exception ex)
        {
            Log.Warn("A350", $"Read-back of {name} failed: {ex.Message}");
        }
        finally
        {
            if (_standbyPress.GetValueOrDefault(unit).Press == press) _standbyPress.Remove(unit);
        }
    }

    private static string Brightness(double light) => FormattableString.Invariant($"Brightness {Math.Round(light * 100):F0} percent");

    /// <summary>What a key changed on a unit's screen, in one sentence; null for nothing a key does.</summary>
    private static string? Change(string name, StandbyShown before, StandbyShown now)
    {
        if (now.Picture is not { } picture) return $"{name} pressed, its screen is dark";
        var said = new List<string>();
        if (before.Picture != picture) said.Add(Shows(picture).TrimEnd('.'));
        if (now.Menu != null && now.Menu != before.Menu) said.Add(now.Menu);
        else if (now.Menu == null && before.Menu != null) said.Add("Menu closed");
        if (now.Baro != before.Baro && now.Baro != null && now.Menu == null) said.Add(now.Baro);
        return said.Count == 0 ? null : string.Join(". ", said);
    }
}
