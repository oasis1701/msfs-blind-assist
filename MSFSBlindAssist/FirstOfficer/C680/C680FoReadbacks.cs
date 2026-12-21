using MSFSBlindAssist.Aircraft.Citation680;
using MSFSBlindAssist.FirstOfficer.Models;

namespace MSFSBlindAssist.FirstOfficer.C680;

using Item = ChecklistItem<C680FoActionExecutor, C680FoStateEvaluator>;
using Group = ChecklistGroup<C680FoActionExecutor, C680FoStateEvaluator>;
using E = C680FoStateEvaluator;
using P = C680FoProcedures;

/// <summary>One line of a read-back: a challenge, its response, and how it is answered.</summary>
/// <param name="Field">The state that answers it (auto-ticked, live): null for a line the pilot answers.</param>
/// <param name="AlsoFields">More fields that must hold too, each through <paramref name="AlsoHolds"/>.</param>
/// <param name="Live">The value spoken when the line is ticked (ChecklistItem.LiveValue).</param>
internal sealed record C680ReadbackLine(string Challenge, string Response, string? Field = null, Func<double, bool>? Holds = null,
    string[]? AlsoFields = null, Func<double, bool>? AlsoHolds = null, Func<E, string?>? Live = null)
{
    public bool PilotAnswered => Field == null;
}

/// <summary>One read-back checklist: read after the flows it names, in flying order.</summary>
internal sealed record C680Readback(string Id, string Name, string[] AfterFlows, IReadOnlyList<C680ReadbackLine> Lines);

/// <summary>
/// The Citation Sovereign+'s read-back checklists ([FOC-8]): eleven short challenge and response lists in the shared
/// two-layer model, each read at a pause in the flying, after the flows it names. A line confirms a STATE that matters
/// for the next phase (brakes and door, engines, flaps and trims, lights, transponder, altimeters, gear, anti-ice,
/// pressurization), worded from the aircraft's own normal checklists; housekeeping is left out (the owner,
/// 2026-12-16: about 45 lines, the other aircraft's size).
///
/// A line BA can read auto-ticks from that read and mirrors it live (<see cref="RevertBehavior.RevertToState"/>); a
/// line it cannot read is the pilot's (<see cref="ChecklistItemType.CaptainReminder"/>), never auto-ticked. A line
/// whose answer is a value speaks it when ticked (<see cref="ChecklistItem{TExec,TState}.LiveValue"/>). No line carries
/// an action (FO-3), and no flow ticks or latches a read-back: the flows set, the read-back checks
/// (<see cref="FlowDefinition{TState}.LatchesReadbacks"/>).
/// </summary>
internal static class C680FoReadbacks
{
    private static bool On(double v) => v > 0.5;
    private static bool Off(double v) => v < 0.5;
    private static Func<double, bool> Is(int n) => v => Math.Abs(v - n) < 0.5;

    /// <summary>The vendor's unset landing elevation in its manual mode, and its FMS mode's name (measured 2026-12-16).</summary>
    public const double LandingElevationUnset = -9999;
    public const string CabinModeFms = "FMS";

    /// <summary>The read-backs in flying order.</summary>
    public static IReadOnlyList<C680Readback> All { get; } = new[]
    {
        new C680Readback("BEFORE_START_CL", "Before Start Checklist", new[] { P.Preparation, P.ApuStart }, new[]
        {
            Auto("Batteries", "ON, 24 VOLTS MINIMUM", E.BattsOnField, On, new[] { E.BatteryVoltsField }, On,
                s => C680FoWords.BatteryVolts(s.GetValue("C680_BATT_L_V"), s.GetValue("C680_BATT_R_V"))),
            Auto("Electrical power", "ON LINE", E.PowerSourceField, On, live: PowerSources),
            Pilot("Fuel", "CHECKED", s => C680FoWords.FuelTotal(s.GetValue("C680_FUEL_TOTAL_LB"))),
            Auto("Throttles", "IDLE, RUN/STOP AT STOP", E.ThrottlesIdleField, On, new[] { E.RunBothStopField }, On),
        }),
        new C680Readback("BEFORE_TAXI_CL", "Before Taxi Checklist", new[] { P.BeforeEngineStart, P.AfterStart }, new[]
        {
            // Here, not in Before Start: the Engine Start flow is where the Captain is asked to close it, so the list
            // read before that flow always found it open (the owner, 2026-12-16 and 2026-12-17). It matters for taxi.
            Auto("Cabin door", "CLOSED", E.CabinDoorClosedField, On),
            Auto("Engines", "RUNNING", E.EnginesRunningField, On),
            Auto("Generators", "ON LINE", E.GensOnLineField, On),
            Auto("Gust lock", "RELEASED", "C680_CONTROL_LOCK", Off),
            Auto("Flaps", "SET FOR TAKEOFF", E.TakeoffFlapsField, On, live: FlapsWords),
            Auto("Altimeters", "SET, CROSS-CHECKED", E.AltimetersAgreeField, On, live: AltimeterWords),
        }),
        new C680Readback("BEFORE_TAKEOFF_CL", "Before Takeoff Checklist", new[] { P.Taxi }, new[]
        {
            Auto("Flaps and speedbrakes", "SET FOR TAKEOFF", E.TakeoffConfigField, On, live: FlapsWords),
            Auto("Trims", "SET FOR TAKEOFF", E.StabInBandField, On, new[] { E.TrimsZeroField }, On, StabWords),
            Auto("Antiskid", "ON", "C680_ANTISKID", On),
            Auto("Thrust reversers", "STOWED", E.ReversersStowedField, On),
        }),
        new C680Readback("LINE_UP_CL", "Line Up Checklist", new[] { P.LineUp, P.BeforeTakeoff }, new[]
        {
            Auto("Anti-collision lights", "ON", "C680_ANTI_COLL", On),
            Auto("Landing lights", "ON", E.LandingLightsOnField, On),
            Auto("Pitot static heat", "ON", E.PitotOnField, On, new[] { E.PitotColdClearField }, On),
            Auto("Transponder", "ALT, TA/RA", E.TransponderTaRaField, On, live: TransponderWords),
        }),
        new C680Readback("AFTER_TAKEOFF_CL", "After Takeoff Checklist", new[] { P.AfterTakeoff }, new[]
        {
            Auto("Landing gear", "UP", E.GearUpField, On),
            Auto("Flaps", "UP", "C680_FLAPS", Is(P.FlapsUp)),
            Auto("Landing lights", "OFF", E.LandingLightsOffField, On),
            Pilot("Pressurization", "CHECKED", s => C680FoWords.Cabin(s.GetValue("C680_CABIN_ALT"), s.GetValue("C680_CABIN_RATE"))),
        }),
        new C680Readback("DESCENT_CL", "Descent Checklist", new[] { P.Descent }, new[]
        {
            Pilot("Landing elevation", "SET", s => C680FoWords.LandingElevation(s.Bus(E.BusTopic.CabinAltitudeMode),
                s.Bus(E.BusTopic.CabinLandingAltitude), CabinModeFms, LandingElevationUnset)),
            Pilot("Anti-ice", "AS REQUIRED", s => C680FoWords.AntiIce(s.GetValue("C680_AI_ENG_L"), s.GetValue("C680_AI_ENG_R"),
                s.GetValue("C680_AI_WING_L"), s.GetValue("C680_AI_WING_R"))),
            Auto("Cabin signs", "ON", E.SignsOnField, On),
            Auto("Recognition and taxi lights", "ON", E.RecogTaxiOnField, On),
        }),
        new C680Readback("APPROACH_CL", "Approach Checklist", new[] { P.Approach }, new[]
        {
            Auto("Altimeters", "SET, CROSS-CHECKED", E.AltimetersAgreeField, On, live: AltimeterWords),
            Auto("Minimums", "SET", E.MinimumsSetField, On, live: MinimumsWords),
            Auto("Fuel crossfeed", "OFF", "C680_CROSSFEED", Is(P.CrossfeedOff)),
        }),
        new C680Readback("LANDING_CL", "Landing Checklist", new[] { P.BeforeLanding }, new[]
        {
            Auto("Landing gear", "DOWN, THREE GREEN", E.GearDownLockedField, On),
            Auto("Flaps", "FULL", "C680_FLAPS", Is(P.FlapsFull)),
            Auto("Speedbrakes", "RETRACTED", E.SpeedbrakeRetractedField, On),
            Auto("Landing lights", "ON", E.LandingLightsOnField, On),
        }),
        new C680Readback("AFTER_LANDING_CL", "After Landing Checklist", new[] { P.AfterLanding }, new[]
        {
            Auto("Speedbrakes", "RETRACTED", E.SpeedbrakeRetractedField, On),
            Auto("Flaps", "UP", "C680_FLAPS", Is(P.FlapsUp)),
            Auto("Trims", "SET FOR TAKEOFF", E.StabInBandField, On, new[] { E.TrimsZeroField }, On, StabWords),
            Auto("Pitot static and wing anti-ice", "OFF", E.PitotOffField, On, new[] { E.WingAntiIceOffField }, On),
            Auto("Landing and recognition lights", "OFF", E.LandingRecogOffField, On),
        }),
        new C680Readback("PARKING_CL", "Parking Checklist", new[] { P.Parking }, new[]
        {
            Auto("Engines", "STOPPED", E.EnginesStoppedField, On, new[] { E.RunBothStopField }, On),
            Auto("Anti-ice", "ALL OFF", E.AntiIceOffField, On),
            Auto("Taxi and recognition lights", "OFF", E.RecogTaxiOffField, On),
            Auto("Transponder", "STANDBY, 0000", E.TransponderParkedField, On, live: TransponderWords),
        }),
        new C680Readback("SHUTDOWN_CL", "Shutdown Checklist", new[] { P.Shutdown }, new[]
        {
            Auto("Avionics", "OFF", E.AvionicsOffField, On),
            Auto("APU", "OFF", E.ApuStoppedField, On, new[] { "C680_APU_KNOB" }, Is(P.KnobOff)),
            Auto("Emergency lights", "OFF", "C680_EMER_LTS", Is(P.EmerLtsOff)),
            Auto("Exterior and NAV lights", "OFF", E.ExteriorLightsOffField, On, new[] { "C680_NAV_LT" }, Off),
            Auto("Batteries", "OFF", E.BattsOffField, On),
        }),
    };

    private static C680ReadbackLine Auto(string challenge, string response, string field, Func<double, bool> holds,
        string[]? also = null, Func<double, bool>? alsoHolds = null, Func<E, string?>? live = null)
        => new(challenge, response, field, holds, also, alsoHolds, live);

    private static C680ReadbackLine Pilot(string challenge, string response, Func<E, string?>? live = null)
        => new(challenge, response, Live: live);

    // ---- the values spoken with a line ----

    private static string? PowerSources(E s) => C680FoWords.PowerSources(new[]
    {
        ("external power", s.GetValue("C680_EXT_PWR_ON")), ("APU generator", s.GetValue("C680_APU_GEN_ON")),
        ("left generator", s.GetValue("C680_GEN_L_ON")), ("right generator", s.GetValue("C680_GEN_R_ON")),
    });

    private static string? FlapsWords(E s) => C680FoWords.Flaps(s.Describe("C680_FLAPS", s.GetValue("C680_FLAPS")));

    private static string? StabWords(E s)
    {
        string? trim = s.PitchTrimReadingKey;
        double deg = trim == null ? double.NaN : s.GetValue(trim);
        return double.IsNaN(deg) ? null : C680Trim.StabilizerWords(deg, s.GetValue(E.OnGroundField) > 0.5);
    }

    private static string? AltimeterWords(E s)
        => C680FoWords.Altimeters(s.GetValue("C680_BARO_1"), s.GetValue("C680_BARO_2"), s.GetValue("C680_SAI_BARO"), E.AltimeterAgreeHpa);

    private static string? TransponderWords(E s)
        => C680FoWords.Transponder(s.Describe("C680_XPDR_STATE", s.GetValue("C680_XPDR_STATE")), s.GetValue("C680_XPDR_CODE"),
            s.Bus(E.BusTopic.TrafficMode));

    private static string? MinimumsWords(E s)
    {
        double mode = s.GetValue(SkywardC680Definition.MinimumsModeKey);
        if (double.IsNaN(mode)) return null;
        double da = s.GetValue(SkywardC680Definition.DecisionAltitudeKey), dh = s.GetValue(SkywardC680Definition.DecisionHeightKey);
        return C680PfdReadout.MinimumsRow(mode, double.IsNaN(da) ? null : da, double.IsNaN(dh) ? null : dh).Replace("Minimums: ", "");
    }

    // ---- the groups ----

    /// <summary>A line's id: its checklist and its challenge ("LINE_UP_CL:TRANSPONDER").</summary>
    public static string LineId(string groupId, string challenge)
    {
        var sb = new System.Text.StringBuilder();
        foreach (char c in challenge.ToUpperInvariant())
        {
            if (char.IsLetterOrDigit(c)) sb.Append(c);
            else if (sb.Length > 0 && sb[^1] != '_') sb.Append('_');
        }
        return groupId + ":" + sb.ToString().TrimEnd('_');
    }

    /// <summary>The read-back groups, built fresh (each item holds its own tick state).</summary>
    public static List<Group> BuildGroups() => All.Select(ToGroup).ToList();

    private static Group ToGroup(C680Readback cl) => new()
    {
        Id = cl.Id, Name = cl.Name,
        Items = cl.Lines.Select(line => ToItem(cl.Id, line)).ToList(),
    };

    private static Item ToItem(string groupId, C680ReadbackLine line)
    {
        string label = $"{line.Challenge}: {line.Response}";
        string id = LineId(groupId, line.Challenge);
        return line.PilotAnswered
            ? new Item
            {
                Id = id, GroupId = groupId, Label = label,
                Type = ChecklistItemType.CaptainReminder, ManualCompletionAllowed = true,
                ReminderText = label, LiveValue = line.Live,
            }
            : new Item
            {
                Id = id, GroupId = groupId, Label = label,
                Type = ChecklistItemType.AutoDetectable,
                AutoCompleteAllowed = true, ManualCompletionAllowed = true,
                StateFieldName = line.Field, StateCondition = line.Holds,
                AdditionalStateFields = line.AlsoFields ?? Array.Empty<string>(),
                AdditionalStateCondition = line.AlsoHolds,
                RevertBehavior = RevertBehavior.RevertToState,
                LiveValue = line.Live,
            };
    }
}
