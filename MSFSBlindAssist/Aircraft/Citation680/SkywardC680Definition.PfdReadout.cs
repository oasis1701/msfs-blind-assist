using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Aircraft.Citation680;

/// <summary>
/// The PFD readout, the first rows of the PFD touchscreen window's Display stop (output Alt+P opens it there, as the
/// Fenix, PMDG 737, 757 and DA40 open their PFD windows on that key). Its rows are the FMA (<see cref="FmaStateRows"/>),
/// the AP / YD / FD line from their button rows, then that seat's PFD needles for its active nav source
/// (<see cref="C680PfdReadout"/>). The needles' variables are on-request reads, never batched: the
/// window asks for the ones its source needs each time it reads (VAR-7).
/// </summary>
public partial class SkywardC680Definition
{
    // The nav source each PFD shows its needles for, copied by C680SwitchMirror (an indexed L:var, [C680-3]).
    private const string NavSourceKeyPrefix = "C680_NAV_SOURCE_";

    /// <summary>One PFD's nav source row (1 left, 2 right; 0 Nav1, 1 Nav2, 2 Gps1, 3 Gps2), also the First Officer's NAV check ([FOC-10]).</summary>
    internal static string NavSourceKey(int pfd) => NavSourceKeyPrefix + pfd;

    /// <summary>
    /// The distance to the active leg's end, metres (<see cref="C680SwitchMirror.LegDistance"/>: the avionics' own
    /// <c>L:WT_LNavData_Waypoint_Distance</c> on MSFS 2020, the stock GPS frame on MSFS 2024, whose G3000 v2 does not
    /// write the L:var): above 0 while the FMS has an active leg, on the ground too (parked at TJSJ 2026-12-17 with a
    /// plan just imported: 0.72 NM). The First Officer's "is there a plan to follow" ([FOC-10]).
    /// </summary>
    internal const string FmsLegDistanceKey = "C680_FMS_LEG_DIST";

    // One NAV receiver's values, by receiver number (1, 2).
    private static string HasNavKey(int n) => $"C680_NAV_HAS_NAV_{n}";
    private static string HasLocKey(int n) => $"C680_NAV_HAS_LOC_{n}";
    private static string HasGsKey(int n) => $"C680_NAV_HAS_GS_{n}";
    private static string CdiKey(int n) => $"C680_NAV_CDI_{n}";
    private static string GsErrorKey(int n) => $"C680_NAV_GS_ERROR_{n}";

    private const string GpsXtkKey = "C680_GPS_XTK", GpsCdiScaleKey = "C680_GPS_CDI_SCALE", GpsHasGpKey = "C680_GPS_HAS_GP",
        GpsVertErrorKey = "C680_GPS_VERT_ERROR", GpsGsiScaleKey = "C680_GPS_GSI_SCALE";

    /// <summary>The minimums mode (<c>L:WT_MINIMUMS_MODE</c>: 0 off, 1 baro, 2 radio), also the First Officer's Approach check.</summary>
    internal const string MinimumsModeKey = "C680_PFD_MINS_MODE";
    /// <summary>The minimums' baro and radio values, also read by the First Officer's Approach line.</summary>
    internal const string DecisionAltitudeKey = "C680_PFD_MINS_BARO", DecisionHeightKey = "C680_PFD_MINS_RADIO";
    private const string IasKey = "C680_PFD_IAS", MachKey = "C680_PFD_MACH", VsKey = "C680_PFD_VS", HeadingKey = "C680_PFD_HDG",
        GroundSpeedReadKey = "C680_PFD_GS", VnavPathKey = "C680_VNAV_PATH", VnavTargetAltKey = "C680_VNAV_TARGET_ALT",
        VnavRequiredVsKey = "C680_VNAV_REQ_VS", TodKey = "C680_VNAV_TOD";
    private static string AltitudeKey(int pfd) => $"C680_PFD_ALT_{pfd}";
    private static string BaroStdKey(int pfd) => $"C680_PFD_STD_{pfd}";

    private static Dictionary<string, SimVarDefinition> BuildPfdReadoutVariables()
    {
        var v = new Dictionary<string, SimVarDefinition>();
        AddReadout(v, NavSourceKeyPrefix + "1", C680SwitchMirror.NavSource1, "Left PFD Nav Source", "number", "0");
        AddReadout(v, NavSourceKeyPrefix + "2", C680SwitchMirror.NavSource2, "Right PFD Nav Source", "number", "0");
        AddReadout(v, FmsLegDistanceKey, C680SwitchMirror.LegDistance, "FMS Active Leg Distance (metres)", "number", "0");
        foreach (int n in new[] { 1, 2 })
        {
            AddFlag(v, HasNavKey(n), $"NAV HAS NAV:{n}", $"NAV {n} Signal", "No", "Yes", simvar: true);
            AddFlag(v, HasLocKey(n), $"NAV HAS LOCALIZER:{n}", $"NAV {n} Localizer", "No", "Yes", simvar: true);
            AddFlag(v, HasGsKey(n), $"NAV HAS GLIDE SLOPE:{n}", $"NAV {n} Glideslope", "No", "Yes", simvar: true);
            AddSimReadout(v, CdiKey(n), $"NAV CDI:{n}", $"NAV {n} Course Deviation", "number", "0");
            AddSimReadout(v, GsErrorKey(n), $"NAV GLIDE SLOPE ERROR:{n}", $"NAV {n} Glideslope Error", "degrees", "0.00");
        }
        AddSimReadout(v, GpsXtkKey, "GPS WP CROSS TRK", "FMS Cross Track", "meters", "0");
        AddSimReadout(v, GpsCdiScaleKey, "GPS CDI SCALING", "FMS CDI Scale", "meters", "0");
        AddFlag(v, GpsHasGpKey, "GPS HAS GLIDEPATH", "FMS Glidepath", "No", "Yes", simvar: true);
        AddSimReadout(v, GpsVertErrorKey, "GPS VERTICAL ERROR", "FMS Glidepath Error", "meters", "0");
        AddSimReadout(v, GpsGsiScaleKey, "GPS GSI SCALING", "FMS Glidepath Scale", "meters", "0");

        // The rest of the PFD: on-request reads, never batched (VAR-7), several sharing a base quantity's name.
        AddSimReadout(v, IasKey, "AIRSPEED INDICATED", "PFD Airspeed", "knots", "0");
        AddSimReadout(v, MachKey, "AIRSPEED MACH", "PFD Mach", "mach", "0.00");
        AddSimReadout(v, VsKey, "VERTICAL SPEED", "PFD Vertical Speed", "feet per minute", "0");
        AddSimReadout(v, HeadingKey, "PLANE HEADING DEGREES MAGNETIC", "PFD Heading", "degrees", "000");
        AddSimReadout(v, GroundSpeedReadKey, "GROUND VELOCITY", "PFD Ground Speed", "knots", "0");
        foreach (int n in C680Commands.PfdAltimeters)
        {
            AddSimReadout(v, AltitudeKey(n), $"INDICATED ALTITUDE:{n}", $"PFD {n} Altitude", "feet", "0");
            AddFlag(v, BaroStdKey(n), C680Commands.PfdStdLVar(n), $"PFD {n} Baro Standard", "Off", "STD");
        }
        AddReadout(v, MinimumsModeKey, "WT_MINIMUMS_MODE", "Minimums Mode", "number", "0");
        AddSimReadout(v, DecisionAltitudeKey, "DECISION ALTITUDE MSL", "Minimums Baro", "feet", "0");
        AddSimReadout(v, DecisionHeightKey, "DECISION HEIGHT", "Minimums Radio", "feet", "0");
        AddFlag(v, VnavPathKey, "WTAP_VNav_Path_Available", "VNAV Path Available", "No", "Yes");
        AddReadout(v, VnavTargetAltKey, "WTAP_VNav_Target_Altitude", "VNAV Target Altitude", "number", "0");
        AddReadout(v, VnavRequiredVsKey, "WTAP_VNAV_Required_VS", "VNAV Required Vertical Speed", "number", "0");
        AddReadout(v, TodKey, "WTAP_VNav_Distance_To_TOD", "VNAV Distance to Top of Descent", "number", "0");
        return v;
    }

    /// <summary>How long one on-request read may take before its row says "not available".</summary>
    private const int PfdReadTimeoutMs = 1500;

    /// <summary>The readout's rows now: the needles' variables read fresh for that seat's PFD and its source.</summary>
    internal async Task<IReadOnlyList<string>> PfdReadoutRowsAsync(SimConnectManager sc, C680Seat.Side seat)
    {
        Task<double?> Read(string key) => sc.ReadFreshAsync(key, PfdReadTimeoutMs);
        static bool? Flag(double? v) => v == null ? null : v.Value > 0.5;

        int pfd = C680Seat.PfdIndex(seat);
        double? source = await Read(NavSourceKeyPrefix + pfd);
        C680NavNeedles needles;
        if (source is { } s && Math.Round(s) is 0 or 1)
        {
            int n = (int)Math.Round(s) + 1;
            var reads = new[] { HasNavKey(n), HasLocKey(n), HasGsKey(n), CdiKey(n), GsErrorKey(n) }.Select(Read).ToArray();
            await Task.WhenAll(reads);
            needles = new C680NavNeedles(source, HasNav: Flag(reads[0].Result), HasLocalizer: Flag(reads[1].Result),
                HasGlideslope: Flag(reads[2].Result), Cdi: reads[3].Result, GlideslopeErrorDeg: reads[4].Result);
        }
        else if (source is { } g && Math.Round(g) is 2 or 3)
        {
            // Whether there is a plan is the FMS's own answer on the MFD view (C680Destination.HasPlan), never the stock flag.
            var plan = ReadFmsReplyAsync();
            var reads = new[] { GpsXtkKey, GpsCdiScaleKey, GpsHasGpKey, GpsVertErrorKey, GpsGsiScaleKey }.Select(Read).ToArray();
            await Task.WhenAll(reads);
            needles = new C680NavNeedles(source, FmsActive: C680Destination.HasPlan(await plan), CrossTrackM: reads[0].Result,
                CdiScaleM: reads[1].Result, HasGlidepath: Flag(reads[2].Result), VerticalErrorM: reads[3].Result,
                GsiScaleM: reads[4].Result);
        }
        else needles = new C680NavNeedles(source);

        // AP, YD and the directors are announced rows, kept current by the batch.
        string autopilot = C680PfdReadout.AutopilotRow(ReadNow(sc, "C680_AP_MASTER"), ReadNow(sc, "C680_AP_YD"),
            ReadNow(sc, "C680_AP_FD_L"), ReadNow(sc, "C680_AP_FD_R"));
        return C680PfdReadout.Rows(FmaStateRows, autopilot, await PfdFlightAsync(sc, pfd), C680PanelFile.MachThreshold(),
            C680PfdReadout.NeedleRows(needles));
    }

    /// <summary>
    /// The speed and altitude tapes, heading, baro, minimums and VNAV figures for one PFD, read now: a row the batch keeps
    /// current from the cache, an on-request row fresh, all in parallel.
    /// </summary>
    private async Task<C680PfdFlight> PfdFlightAsync(SimConnectManager sc, int pfd)
    {
        var vars = GetVariables();
        Task<double?> Read(string key) => vars.TryGetValue(key, out var d) && d.UpdateFrequency == UpdateFrequency.Continuous
            ? Task.FromResult(ReadNow(sc, key)) : sc.ReadFreshAsync(key, PfdReadTimeoutMs);
        static bool? Flag(double? v) => v == null ? null : v.Value > 0.5;

        string[] keys =
        {
            IasKey, MachKey, "C680_AP_SPD_TGT", "C680_AP_MACH_TGT", "C680_AP_SPD_IS_MACH", SpeedSourceKey,
            AltitudeKey(pfd), "C680_AP_ALT_SEL", VsKey, "C680_AP_VS_TGT", "C680_AP_VS", HeadingKey, "C680_AP_HDG_BUG",
            pfd == 1 ? "C680_BARO_1" : "C680_BARO_2", BaroStdKey(pfd), MinimumsModeKey, DecisionAltitudeKey, DecisionHeightKey,
            VnavPathKey, VnavTargetAltKey, VnavRequiredVsKey, TodKey, GroundSpeedReadKey,
        };
        var reads = keys.Select(Read).ToArray();
        await Task.WhenAll(reads);
        double? R(int i) => reads[i].Result;
        return new C680PfdFlight(Ias: R(0), Mach: R(1), SpeedTarget: R(2), MachTarget: R(3), TargetIsMach: Flag(R(4)),
            SpeedManual: Flag(R(5)), Altitude: R(6), Preselect: R(7), VerticalSpeed: R(8), VsTarget: R(9), VsMode: Flag(R(10)),
            Heading: R(11), HeadingBug: R(12), BaroHpa: R(13), BaroStd: Flag(R(14)), MinimumsMode: R(15),
            DecisionAltitude: R(16), DecisionHeight: R(17), VnavPath: Flag(R(18)), VnavTargetAltM: R(19), RequiredVs: R(20),
            TodM: R(21), GroundSpeed: R(22));
    }

    /// <summary>Output Shift+D: the top of descent, the PFD readout's own row, read now.</summary>
    private async Task SpeakTopOfDescentAsync(SimConnectManager sc, ScreenReaderAnnouncer ann)
    {
        var reads = new[] { VnavPathKey, TodKey, GroundSpeedReadKey }.Select(k => sc.ReadFreshAsync(k, PfdReadTimeoutMs)).ToArray();
        await Task.WhenAll(reads);
        ann.AnnounceImmediate(C680PfdReadout.TopOfDescent(reads[0].Result is { } p ? p > 0.5 : null, reads[1].Result, reads[2].Result));
    }

}
