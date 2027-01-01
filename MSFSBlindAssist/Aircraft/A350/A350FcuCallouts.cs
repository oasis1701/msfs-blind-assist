using System.Globalization;

namespace MSFSBlindAssist.Aircraft.A350;

/// <summary>
/// What the FCU and EFIS windows say when they change (review 2026-10-29, parity task 9): the altitude window and both baro
/// windows speak on their own, as the iniBuilds A300 does for its altitude window and the A380 for its baros, in the A380's words;
/// since plan 02 (2026-11-02) the speed, heading and V/S windows too, as the A380 and the A320 say a knob turned outside MSFSBA. A
/// window says nothing while it shows dashes, so what the autopilot manages is never read as a turn (the A300's reason, [A320-22]). When each is said (staged to a batch end, a load's settle, the echo of MSFSBA's
/// own typed value) is the shared FCU call-out's (<see cref="FcuValueAnnouncer"/>). Pure; numbers invariant ([VAR-5]).
/// </summary>
public static class A350FcuCallouts
{
    public const string AltitudeWindow = "Altitude window", CaptainBaro = "Captain baro", FirstOfficerBaro = "First officer baro",
        SpeedWindow = "Speed window", HeadingWindow = "Heading window", VsWindow = "V/S window";

    /// <summary>The windows that speak on their own, by <see cref="A350FcuWindow.Name"/>: the four the A380 and the A320 say when
    /// a knob is turned outside MSFSBA (plan 02, in flight 2026-11-02: speed, heading and V/S said nothing), and both baros.</summary>
    public static readonly IReadOnlyList<string> Speaking = new[] { SpeedWindow, HeadingWindow, AltitudeWindow, VsWindow, CaptainBaro, FirstOfficerBaro };

    /// <summary>How long after the last step of an encoder its value is read back, at the next batch end: the step's click
    /// is in the cockpit and sampled by then, and a run of steps is read back once (panels minor 3).</summary>
    public const int StepSettleMs = 400;

    /// <summary>How long after the last step its value is read back as it stands when it never arrived moved: a step at the knob's
    /// limit moves nothing (review 2026-11-04).</summary>
    public const int StepFallbackMs = 1500;

    /// <summary>EMER DES flying, as <c>INI_PITCH_MODE</c> reads it (live 2026-11-03, 1.2.8, two descents beside the FMA): 33 from
    /// the engagement, 9 from ALT* (about 3,000 ft early at 7,000 ft/min), 6 at ALT; the roll mode stays HDG's 2, and
    /// <c>INI_EMER_DESCENT</c> stays 0 throughout.</summary>
    public const double EmerDescentPitchMode = 33;

    /// <summary>How long the heading window must stand still, while the aircraft turns it, before its value is said once. The
    /// automatic descent of UAE841 (2026-12-26) moved it a degree or two every 3 to 7 s: at 3 s of standing, ten headings in 90 s.</summary>
    public const int AircraftTurnSettleMs = 8000;

    /// <summary>Whether a window's change is the aircraft turning it: the heading window while EMER DES flies (engaged from NAV it
    /// turned the selected heading a degree a second until ALT*: 160 to 130, 122 to 98). Said once settled, never per degree.</summary>
    public static bool IsAircraftTurning(string window, Func<string, double?> read) =>
        window == HeadingWindow && read("INI_PITCH_MODE") is double pitch && Math.Abs(pitch - EmerDescentPitchMode) < 0.5;

    /// <summary>How long a speed or heading preset must stand before it is said. The dashes and the managed mode stream in different
    /// deliveries, so at a push the mode comes before the dashes, and at a pull the dashes go before the mode: the window reads as a
    /// preset for up to a second, with the value the knob last showed (OTHH 2026-12-24: pushed at 165, "Speed 210 knots, preset", dialled
    /// seven minutes before; at pulls "Speed 0 knots, preset"). A little over one delivery of every batch.</summary>
    public const int PresetSettleMs = 1500;

    /// <summary>Whether a window's phrase is a speed or heading preset, which is said only once it has stood
    /// <see cref="PresetSettleMs"/>.</summary>
    public static bool IsPreset(string? phrase) => phrase != null && phrase.EndsWith(PresetWords, StringComparison.Ordinal);

    private const string PresetWords = ", preset";

    /// <summary>Whether a window's phrase is said only once it has stood <see cref="PresetSettleMs"/>: a preset, and a V/S or FPA of zero.
    /// At a push of the altitude knob from V/S the figure goes to zero a delivery before the dashes come, and "Vertical speed 0 feet per
    /// minute" was said for a climb that went on (OTHH 2026-12-26). A level-off selected by the pilot stands, and is said.</summary>
    public static bool MustStand(string? phrase) => IsPreset(phrase) || phrase is ZeroVs or ZeroFpa;

    private const string ZeroVs = "Vertical speed 0 feet per minute";
    private const string ZeroFpa = "FPA 0.0 degrees";

    /// <summary>What a speaking window says, null while an input is unread (never a baseline of nothing).</summary>
    public static string? Phrase(string window, Func<string, double?> read) => window switch
    {
        AltitudeWindow => read("INI_ALTITUDE_DIAL") is double feet ? "Altitude " + Whole(feet) + " feet" : null,
        CaptainBaro => Baro(1, read),
        FirstOfficerBaro => Baro(2, read),
        SpeedWindow => Speed(read),
        HeadingWindow => Heading(read),
        VsWindow => Vertical(read),
        _ => null,
    };

    /// <summary>The speed window as the A380 says it ("Speed 250 knots", "Mach 0.78"); a turn while managed shows the preset (as the
    /// window's line reads it); dashes say nothing.</summary>
    private static string? Speed(Func<string, double?> read)
    {
        if (read("INI_FCU_SPD_DASHED") is not double dashed || read("INI_MANAGED_SPEED") is not double managed)
            return null;
        if (dashed >= 0.5)
            return null;
        if (managed >= 0.5)
            return read("INI_PRESET_DIAL") is double preset && read("INI_PRESET_DIAL_IS_MACH") is double isMach
                ? SpeedWords(preset, isMach >= 0.5) + PresetWords : null;
        return read("INI_AIRSPEED_DIAL") is double dial ? SpeedWords(dial, dial < 5) : null;
    }

    private static string SpeedWords(double value, bool mach) =>
        mach ? "Mach " + value.ToString("0.00", CultureInfo.InvariantCulture) : "Speed " + Whole(value) + " knots";

    /// <summary>The heading or track window as the A380 says it ("Heading 270 degrees"), truncated as the FCU shows it; a turn in NAV
    /// shows the preset; dashes say nothing.</summary>
    private static string? Heading(Func<string, double?> read)
    {
        if (read("INI_FCU_HDG_DASHED") is not double dashed || read("INI_TRACK_FPA_STATE") is not double trkFpa || dashed >= 0.5)
            return null;
        bool track = trkFpa >= 0.5;
        if (read(track ? "INI_TRK_DIAL" : "INI_HEADING_DIAL") is not double dial)
            return null;
        bool preset = read("INI_ROLL_MODE") is double roll && Math.Abs(roll - A350TypedEntry.NavRollMode) < 0.5;
        int degrees = ((int)Math.Floor(dial) % 360 + 360) % 360;
        return (track ? "Track " : "Heading ") + degrees.ToString("000", CultureInfo.InvariantCulture) + " degrees" + (preset ? PresetWords : "");
    }

    /// <summary>The V/S or FPA window as the A380 says it ("Vertical speed -500 feet per minute", "FPA -3.0 degrees"); a turn while
    /// dashed shows a preview, which is said; dashes say nothing.</summary>
    private static string? Vertical(Func<string, double?> read)
    {
        if (read("INI_FCU_VS_DASHED") is not double dashed || read("INI_TRACK_FPA_STATE") is not double trkFpa || dashed >= 0.5)
            return null;
        if (trkFpa >= 0.5)
            return read("INI_FPA_DIAL") is double fpa
                ? "FPA " + (Math.Round(fpa, 1) is var d && d == 0 ? 0 : d).ToString("0.0", CultureInfo.InvariantCulture) + " degrees" : null;
        return read("INI_VVI_DIAL") is double vs
            ? "Vertical speed " + (Math.Round(vs / 100) * 100 is var f && f == 0 ? 0 : f).ToString("0", CultureInfo.InvariantCulture) + " feet per minute"
            : null;
    }

    /// <summary>A side's baro as the A380 says it (its BaroPhrase): the setting in the side's unit, STD as "standard", and
    /// the preset the knob shows while on STD.</summary>
    private static string? Baro(int side, Func<string, double?> read)
    {
        string who = side == 1 ? "Captain" : "First officer";
        if (read($"XMLVAR_Baro{side}_Mode") is not double mode || read($"XMLVAR_Baro_Selector_HPA_{side}") is not double unit)
            return null;
        bool hectopascals = unit >= 0.5;
        if (Math.Abs(mode - 3) < 0.5)
        {
            string preset = A350TypedEntry.PresetVar(side);
            if (read(preset + "_SHOW") is not double shown || read(preset) is not double value)
                return null;
            return shown < 0.5 ? $"{who} altimeter standard"
                : $"{who} altimeter preset " + (hectopascals ? Whole(value) + " hectopascals" : A350FcuWindows.Inches(value / 100));
        }
        if (read($"KOHLSMAN SETTING MB:{side}") is not double mb)
            return null;
        return $"{who} altimeter " + (hectopascals ? A350FcuWindows.Hectopascals(mb) + " hectopascals" : A350FcuWindows.Inches(mb / AltimeterPhrase.HpaPerInHg));
    }

    /// <summary>The baro a unit button switches, by map control id: MSFSBA's own press of it is not said back by the baro
    /// (its label says the new unit, as the A380's unit combo does), a press made elsewhere is.</summary>
    public static string? UnitButtonWindow(string controlId) => controlId switch
    {
        "AIRLINER_EFIS_QNH_UNIT_SELECTOR_LEFT" => CaptainBaro,
        "AIRLINER_EFIS_QNH_UNIT_SELECTOR_RIGHT" => FirstOfficerBaro,
        _ => null,
    };

    /// <summary>A preset going out of view while the baro stays on STD (the knob's preset display times out): nobody
    /// changed anything, so it is recorded, never said.</summary>
    public static bool IsQuiet(string? previous, string next) =>
        previous != null && previous.Contains(" altimeter preset ", StringComparison.Ordinal)
        && next.EndsWith(" altimeter standard", StringComparison.Ordinal);

    /// <summary>How long a side's setting must stand still after it leaves STD before it is said (plan 28's first flight, 2026-11-25):
    /// the baro's mode streams in one batch and the sim's own setting (1013.25 while on STD) in another, 3 ms later, so the first
    /// batch's end said the STD value on its way ("Captain altimeter 1013 hectopascals", then 1020).</summary>
    public const int LeavingStdSettleMs = 500;

    /// <summary>A baro leaving STD: its last phrase was standard or a preset, the new one a setting.</summary>
    public static bool IsLeavingStd(string? previous, string next) =>
        previous != null && IsStd(previous) && !IsStd(next) && next.Contains(" altimeter ", StringComparison.Ordinal);

    /// <summary>Whether a baro's phrase names its unit: a setting or a preset in view, never "standard" nor an unread baro. A unit
    /// change made in the cockpit is said by the two altimeter sentences alone where they name it (owner check 53, 2026-12-20:
    /// "Two sentences"); where they cannot, the unit row still says it.</summary>
    public static bool NamesUnit(string? phrase) =>
        phrase != null && phrase.Contains(" altimeter ", StringComparison.Ordinal) && !phrase.EndsWith(" altimeter standard", StringComparison.Ordinal);

    /// <summary>Whether two baro phrases, of either side, show the same setting: their words after the side's name ("altimeter 1015
    /// hectopascals", "altimeter preset 29.92 inches", "altimeter standard").</summary>
    public static bool SameSetting(string? one, string? other) =>
        Setting(one) is { } a && a == Setting(other);

    private static string? Setting(string? phrase)
    {
        int at = phrase?.IndexOf(" altimeter", StringComparison.Ordinal) ?? -1;
        return at < 0 ? null : phrase![at..];
    }

    private static bool IsStd(string phrase) =>
        phrase.EndsWith(" altimeter standard", StringComparison.Ordinal) || phrase.Contains(" altimeter preset ", StringComparison.Ordinal);

    private static string Whole(double v) => A350FcuWindows.Whole(v);
}
