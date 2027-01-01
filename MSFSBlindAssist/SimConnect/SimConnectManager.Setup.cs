using System.Collections.Concurrent;
using Microsoft.FlightSimulator.SimConnect;
using static Microsoft.FlightSimulator.SimConnect.SimConnect;
using MSFSBlindAssist.Database.Models;
using MSFSBlindAssist.Navigation;
using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.Utils.Logging;

namespace MSFSBlindAssist.SimConnect;

public partial class SimConnectManager
{
    /// <summary>
    /// Fixed-content hotkey readout data definitions (SC-12, 2026-07). Each of these used to be
    /// cleared and re-registered (SafelyClearDataDefinition → AddToDataDefinition →
    /// RegisterDataDefineStruct) on EVERY hotkey press even though the underlying simvar/unit
    /// never changes — SafelyClearDataDefinition's own wait loop pumps
    /// Application.DoEvents()+Thread.Sleep(10) on the UI thread for `delayMs` (50ms here) per
    /// press. Registered ONCE here instead; the request methods in
    /// SimConnectManager.DataRequests.cs now just fire RequestDataOnSimObject(..., ONCE) against
    /// the already-registered def. See SafelyClearDataDefinition's doc comment: the crash risk it
    /// guards against is ClearDataDefinition() racing an in-flight request against a def whose
    /// CONTENT is about to be REPLACED with something different. A def that is added once, with
    /// fixed content, and never cleared/re-added again has no such race window — this is strictly
    /// SAFER than the old per-press clear/re-add cycle, not riskier.
    /// (defId, simVar, unit, datatype) — defId doubles as the DATA_REQUESTS id for every entry
    /// here (REQUEST_x and DEF_x share the same underlying int, e.g. 303 for both
    /// REQUEST_ALTITUDE_AGL and DEF_ALTITUDE_AGL — see the DATA_REQUESTS/DATA_DEFINITIONS enums).
    /// </summary>
    private static readonly (int Id, string SimVar, string Unit, SIMCONNECT_DATATYPE Type)[] HotkeyReadoutDefinitions =
    {
        ((int)DATA_DEFINITIONS.DEF_ALTITUDE_AGL,   "PLANE ALT ABOVE GROUND",         "feet",            SIMCONNECT_DATATYPE.FLOAT64),
        ((int)DATA_DEFINITIONS.DEF_ALTITUDE_MSL,   "INDICATED ALTITUDE",             "feet",            SIMCONNECT_DATATYPE.FLOAT64),
        ((int)DATA_DEFINITIONS.DEF_AIRSPEED_IAS,   "AIRSPEED INDICATED",             "knots",           SIMCONNECT_DATATYPE.FLOAT64),
        ((int)DATA_DEFINITIONS.DEF_AIRSPEED_TAS,   "AIRSPEED TRUE",                  "knots",           SIMCONNECT_DATATYPE.FLOAT64),
        ((int)DATA_DEFINITIONS.DEF_GROUND_SPEED,   "GROUND VELOCITY",                "knots",           SIMCONNECT_DATATYPE.FLOAT64),
        ((int)DATA_DEFINITIONS.DEF_VERTICAL_SPEED, "VERTICAL SPEED",                 "feet per minute", SIMCONNECT_DATATYPE.FLOAT64),
        ((int)DATA_DEFINITIONS.DEF_MACH,           "AIRSPEED MACH",                  "number",          SIMCONNECT_DATATYPE.FLOAT64),
        ((int)DATA_DEFINITIONS.DEF_BANK,           "PLANE BANK DEGREES",             "radians",         SIMCONNECT_DATATYPE.FLOAT64),
        ((int)DATA_DEFINITIONS.DEF_PITCH,          "PLANE PITCH DEGREES",            "radians",         SIMCONNECT_DATATYPE.FLOAT64),
        ((int)DATA_DEFINITIONS.DEF_OUTSIDE_TEMP,   "AMBIENT TEMPERATURE",            "celsius",         SIMCONNECT_DATATYPE.FLOAT64),
        ((int)DATA_DEFINITIONS.DEF_SQUAWK_CODE,    "TRANSPONDER CODE:1",             "BCO16",           SIMCONNECT_DATATYPE.FLOAT64),
        ((int)DATA_DEFINITIONS.DEF_HEADING_MAG,    "PLANE HEADING DEGREES MAGNETIC", "radians",         SIMCONNECT_DATATYPE.FLOAT64),
        ((int)DATA_DEFINITIONS.DEF_HEADING_TRUE,   "PLANE HEADING DEGREES TRUE",     "radians",         SIMCONNECT_DATATYPE.FLOAT64),
    };

    /// <summary>
    /// The First Officer window's and the universal automation's 1 Hz background reads, registered
    /// ONCE per connection like <see cref="HotkeyReadoutDefinitions"/> (SC-12). Their request
    /// methods once cleared, re-added and re-registered the definition on every call: two timers
    /// did that each second (one clearing AGL while the other's request was in flight, the race
    /// SafelyClearDataDefinition warns about), each clear pumped DoEvents on the UI thread, and each
    /// logged a line. (defId, simVar, unit) — one FLOAT64 each; defId doubles as the request id.
    /// The centre-fuel pair and the gear-leg triple register beside them in
    /// <see cref="RegisterFoBackgroundDefinitions"/>.
    /// </summary>
    private static readonly (int Id, string SimVar, string Unit)[] FoBackgroundDefinitions =
    {
        ((int)DATA_DEFINITIONS.DEF_FO_ALTITUDE_AGL, "PLANE ALT ABOVE GROUND", "feet"),
        ((int)DATA_DEFINITIONS.DEF_FO_AIRSPEED_IAS, "AIRSPEED INDICATED",     "knots"),
        ((int)DATA_DEFINITIONS.DEF_FO_ENG1_N2,      "TURB ENG N2:1",          "percent"),
        ((int)DATA_DEFINITIONS.DEF_FO_ENG2_N2,      "TURB ENG N2:2",          "percent"),
        ((int)DATA_DEFINITIONS.DEF_FO_ENG3_N2,      "TURB ENG N2:3",          "percent"),
        ((int)DATA_DEFINITIONS.DEF_FO_GEAR_HANDLE,  "GEAR HANDLE POSITION",   "bool"),
    };

    /// <summary>Registers <see cref="FoBackgroundDefinitions"/>, the FO centre-fuel pair and the
    /// FO gear-leg triple once per connection, with the other fixed definitions.</summary>
    private void RegisterFoBackgroundDefinitions()
    {
        var sc = simConnect!;
        foreach (var def in FoBackgroundDefinitions)
        {
            sc.AddToDataDefinition((DATA_DEFINITIONS)def.Id, def.SimVar, def.Unit,
                SIMCONNECT_DATATYPE.FLOAT64, 0.0f, SIMCONNECT_UNUSED);
            sc.RegisterDataDefineStruct<SingleValue>((DATA_DEFINITIONS)def.Id);
        }

        // iFly MAX8 centre fuel: gallons x pounds per gallon, multiplied at dispatch.
        sc.AddToDataDefinition(DATA_DEFINITIONS.DEF_FO_CENTER_FUEL_LBS, "FUEL TANK CENTER QUANTITY", "gallons",
            SIMCONNECT_DATATYPE.FLOAT64, 0.0f, SIMCONNECT_UNUSED);
        sc.AddToDataDefinition(DATA_DEFINITIONS.DEF_FO_CENTER_FUEL_LBS, "FUEL WEIGHT PER GALLON", "pounds",
            SIMCONNECT_DATATYPE.FLOAT64, 0.0f, SIMCONNECT_UNUSED);
        sc.RegisterDataDefineStruct<DoubleValuePair>(DATA_DEFINITIONS.DEF_FO_CENTER_FUEL_LBS);

        // PMDG 777 gear confirmation: the three stock gear-leg positions, percent extended.
        sc.AddToDataDefinition(DATA_DEFINITIONS.DEF_FO_GEAR_POSITIONS, "GEAR LEFT POSITION", "percent",
            SIMCONNECT_DATATYPE.FLOAT64, 0.0f, SIMCONNECT_UNUSED);
        sc.AddToDataDefinition(DATA_DEFINITIONS.DEF_FO_GEAR_POSITIONS, "GEAR CENTER POSITION", "percent",
            SIMCONNECT_DATATYPE.FLOAT64, 0.0f, SIMCONNECT_UNUSED);
        sc.AddToDataDefinition(DATA_DEFINITIONS.DEF_FO_GEAR_POSITIONS, "GEAR RIGHT POSITION", "percent",
            SIMCONNECT_DATATYPE.FLOAT64, 0.0f, SIMCONNECT_UNUSED);
        sc.RegisterDataDefineStruct<DoubleValueTriple>(DATA_DEFINITIONS.DEF_FO_GEAR_POSITIONS);

        Log.Debug("SimConnect", $"Registered {FoBackgroundDefinitions.Length + 2} fixed First Officer background data definitions");
    }

    /// <summary>
    /// Registers every entry in <see cref="HotkeyReadoutDefinitions"/> once per connection.
    /// Called from SetupDataDefinitions, positioned with the other fixed/critical defs and
    /// BEFORE the bulk per-aircraft RegisterAllVariables() call — these are universal (not
    /// aircraft-specific) simvars, same category as AIRCRAFT_INFO/ATC/position above.
    /// </summary>
    private void RegisterHotkeyReadoutDefinitions()
    {
        var sc = simConnect!;
        foreach (var def in HotkeyReadoutDefinitions)
        {
            sc.AddToDataDefinition((DATA_DEFINITIONS)def.Id, def.SimVar, def.Unit,
                def.Type, 0.0f, SIMCONNECT_UNUSED);
            sc.RegisterDataDefineStruct<SingleValue>((DATA_DEFINITIONS)def.Id);
        }
        Log.Debug("SimConnect", $"Registered {HotkeyReadoutDefinitions.Length} fixed hotkey readout data definitions");
    }

    /// <summary>
    /// Registers <c>L:FSDT_GSX_COUATL_STARTED</c> as a permanent single-value definition
    /// and asks for it once per second (every second, DEFAULT flag — see the request
    /// site for why not CHANGED). Same L:var
    /// registration shape as every other L:var here (<c>"L:{name}"</c>, "number",
    /// FLOAT64). Never throws — see the call site.
    /// </summary>
    private void RegisterGsxCouatlStartedDefinition()
    {
        try
        {
            var sc = simConnect!;
            sc.AddToDataDefinition(DATA_DEFINITIONS.DEF_GSX_COUATL_STARTED,
                "L:FSDT_GSX_COUATL_STARTED", "number",
                SIMCONNECT_DATATYPE.FLOAT64, 0.0f, SIMCONNECT_UNUSED);
            sc.RegisterDataDefineStruct<SingleValue>(DATA_DEFINITIONS.DEF_GSX_COUATL_STARTED);
            // DEFAULT (every second), NOT CHANGED: this request is issued inside
            // SetupDataDefinitions, which runs BEFORE SetupEvents attaches
            // OnRecvSimobjectData and then pumps Application.DoEvents for hundreds
            // of ms while clearing continuous batches — a pump that drains the
            // receive queue with no handler attached. With CHANGED, the one packet
            // an already-running Couatl produces lands in exactly that window and
            // is discarded, and nothing re-sends it: the flag stays false all
            // session for the very pilots (Couatl up before MSFSBA connects) this
            // read exists for. Eight bytes a second is the price of self-healing.
            sc.RequestDataOnSimObject(DATA_REQUESTS.REQUEST_GSX_COUATL_STARTED,
                DATA_DEFINITIONS.DEF_GSX_COUATL_STARTED, SIMCONNECT_OBJECT_ID_USER,
                SIMCONNECT_PERIOD.SECOND, SIMCONNECT_DATA_REQUEST_FLAG.DEFAULT, 0, 0, 0);
            Log.Debug("SimConnect", "Registered GSX COUATL_STARTED definition (periodic)");
        }
        catch (Exception ex)
        {
            Log.Debug("SimConnect", $"GSX COUATL_STARTED registration failed (GSX-dependent features fall back to the Remote API flag alone): {ex.Message}");
        }
    }

    /// <summary>
    /// Attitude at 1 Hz for the unusual-attitude alert. An unusual attitude develops over tens
    /// of seconds, so a second's resolution is ample and the cost is 24 bytes a second.
    /// </summary>
    private void RegisterFlightAttitudeDefinition()
    {
        try
        {
            var sc = simConnect!;
            // ⚠️ Degrees, explicitly. The SimVar's native unit is RADIANS despite its name.
            sc.AddToDataDefinition(DATA_DEFINITIONS.DEF_FLIGHT_ATTITUDE, "PLANE BANK DEGREES", "Degrees", SIMCONNECT_DATATYPE.FLOAT64, 0.0f, SIMCONNECT_UNUSED);
            sc.AddToDataDefinition(DATA_DEFINITIONS.DEF_FLIGHT_ATTITUDE, "PLANE PITCH DEGREES", "Degrees", SIMCONNECT_DATATYPE.FLOAT64, 0.0f, SIMCONNECT_UNUSED);
            sc.AddToDataDefinition(DATA_DEFINITIONS.DEF_FLIGHT_ATTITUDE, "SIM ON GROUND", "Bool", SIMCONNECT_DATATYPE.FLOAT64, 0.0f, SIMCONNECT_UNUSED);
            sc.RegisterDataDefineStruct<FlightAttitudeData>(DATA_DEFINITIONS.DEF_FLIGHT_ATTITUDE);
            sc.RequestDataOnSimObject(DATA_REQUESTS.REQUEST_FLIGHT_ATTITUDE,
                DATA_DEFINITIONS.DEF_FLIGHT_ATTITUDE, SIMCONNECT_OBJECT_ID_USER,
                SIMCONNECT_PERIOD.SECOND, SIMCONNECT_DATA_REQUEST_FLAG.DEFAULT, 0, 0, 0);
            Log.Debug("SimConnect", "Registered flight attitude definition (periodic)");
        }
        catch (Exception ex)
        {
            Log.Debug("SimConnect", $"Flight attitude registration failed (unusual-attitude alert unavailable): {ex.Message}");
        }
    }

    /// <summary>
    /// The active flight plan's TO-waypoint (GPS WP NEXT/PREV ID, distance, bearing, ETE),
    /// one fixed def requested once a second. Universal rather than aircraft-specific — every
    /// GPS navigator that drives the stock GPS SimVars fills it, which on the DA40 is the
    /// Working Title G1000's own GpsSynchronizer — so it registers here with the fixed defs,
    /// ahead of the bulk per-aircraft registration and its ceiling.
    ///
    /// ⚠️ DEFAULT, not CHANGED, for the SAME reason the GSX def above uses DEFAULT: this runs
    /// inside SetupDataDefinitions, before OnRecvSimobjectData is attached and while
    /// Application.DoEvents drains the receive queue with no handler on it. Under CHANGED the
    /// one packet a plan already loaded produces lands in that window and nothing re-sends it,
    /// so a pilot who loaded their route before MSFSBA connected would get no waypoint calls
    /// at all. A hundred and forty-four bytes a second is the price of self-healing.
    /// </summary>
    private void RegisterGpsWaypointDefinition()
    {
        try
        {
            var sc = simConnect!;
            sc.AddToDataDefinition(DATA_DEFINITIONS.DEF_GPS_WAYPOINT, "GPS WP NEXT ID", null, SIMCONNECT_DATATYPE.STRING64, 0.0f, SIMCONNECT_UNUSED);
            sc.AddToDataDefinition(DATA_DEFINITIONS.DEF_GPS_WAYPOINT, "GPS WP PREV ID", null, SIMCONNECT_DATATYPE.STRING64, 0.0f, SIMCONNECT_UNUSED);
            sc.AddToDataDefinition(DATA_DEFINITIONS.DEF_GPS_WAYPOINT, "GPS WP DISTANCE", "Meters", SIMCONNECT_DATATYPE.FLOAT64, 0.0f, SIMCONNECT_UNUSED);
            // Written in RADIANS by the navigator; SimConnect converts because we ask in degrees.
            sc.AddToDataDefinition(DATA_DEFINITIONS.DEF_GPS_WAYPOINT, "GPS WP BEARING", "Degrees", SIMCONNECT_DATATYPE.FLOAT64, 0.0f, SIMCONNECT_UNUSED);
            sc.AddToDataDefinition(DATA_DEFINITIONS.DEF_GPS_WAYPOINT, "GPS WP ETE", "Seconds", SIMCONNECT_DATATYPE.FLOAT64, 0.0f, SIMCONNECT_UNUSED);
            sc.AddToDataDefinition(DATA_DEFINITIONS.DEF_GPS_WAYPOINT, "GPS IS ACTIVE FLIGHT PLAN", "Bool", SIMCONNECT_DATATYPE.FLOAT64, 0.0f, SIMCONNECT_UNUSED);
            sc.AddToDataDefinition(DATA_DEFINITIONS.DEF_GPS_WAYPOINT, "GPS IS DIRECTTO FLIGHTPLAN", "Bool", SIMCONNECT_DATATYPE.FLOAT64, 0.0f, SIMCONNECT_UNUSED);
            sc.AddToDataDefinition(DATA_DEFINITIONS.DEF_GPS_WAYPOINT, "GPS WP PREV VALID", "Bool", SIMCONNECT_DATATYPE.FLOAT64, 0.0f, SIMCONNECT_UNUSED);
            sc.AddToDataDefinition(DATA_DEFINITIONS.DEF_GPS_WAYPOINT, "GPS ETE", "Seconds", SIMCONNECT_DATATYPE.FLOAT64, 0.0f, SIMCONNECT_UNUSED);
            sc.AddToDataDefinition(DATA_DEFINITIONS.DEF_GPS_WAYPOINT, "GPS GROUND SPEED", "Knots", SIMCONNECT_DATATYPE.FLOAT64, 0.0f, SIMCONNECT_UNUSED);
            sc.RegisterDataDefineStruct<GpsWaypointData>(DATA_DEFINITIONS.DEF_GPS_WAYPOINT);
            sc.RequestDataOnSimObject(DATA_REQUESTS.REQUEST_GPS_WAYPOINT,
                DATA_DEFINITIONS.DEF_GPS_WAYPOINT, SIMCONNECT_OBJECT_ID_USER,
                SIMCONNECT_PERIOD.SECOND, SIMCONNECT_DATA_REQUEST_FLAG.DEFAULT, 0, 0, 0);
            Log.Debug("SimConnect", "Registered GPS waypoint definition (periodic)");
        }
        catch (Exception ex)
        {
            Log.Debug("SimConnect", $"GPS waypoint registration failed (waypoint readout and passing calls unavailable): {ex.Message}");
        }
    }

    private void SetupDataDefinitions()
    {
        var sc = simConnect!; // Local reference for cleaner null-safety

        // ⚠️ RESILIENCE (2026-06): the bulk per-aircraft variable registration — which can be
        // ~1000+ SimConnect data definitions and may approach SimConnect's documented hard
        // ceiling of 1000 data definitions / 1000 requests per client (the A380 nearly hits it)
        // — is now done LAST, AFTER all the fixed/critical data definitions below
        // (AIRCRAFT_INFO, ATC, position, AI traffic, visual guidance, weather, nav radio…).
        // This GUARANTEES the detection-critical AIRCRAFT_INFO/ATC defs register within
        // SimConnect's budget even if the bulk registration later overflows — so aircraft
        // detection (and position/AI-traffic/visual-guidance) can never again be stranded by a
        // heavy aircraft's variable count. See RegisterAllVariables (the cap guard) and
        // DetectRetryTimer_Tick (the force-complete fallback). FCU vars are handled per-aircraft.

        // Register aircraft info
        sc.AddToDataDefinition(DATA_DEFINITIONS.AIRCRAFT_INFO, "TITLE", null,
            SIMCONNECT_DATATYPE.STRING256, 0.0f, SIMCONNECT_UNUSED);
        sc.AddToDataDefinition(DATA_DEFINITIONS.AIRCRAFT_INFO, "WING SPAN", "feet",
            SIMCONNECT_DATATYPE.FLOAT64, 0.0f, SIMCONNECT_UNUSED);
        sc.RegisterDataDefineStruct<AircraftInfo>(DATA_DEFINITIONS.AIRCRAFT_INFO);

        // Register ATC data separately (ID, Type, Airline, Flight Number)
        // Using STRING256 for all to ensure proper marshaling
        sc.AddToDataDefinition(DATA_DEFINITIONS.ATC_ID_INFO, "ATC ID", null,
            SIMCONNECT_DATATYPE.STRING256, 0.0f, (uint)0);
        sc.AddToDataDefinition(DATA_DEFINITIONS.ATC_ID_INFO, "ATC TYPE", null,
            SIMCONNECT_DATATYPE.STRING256, 0.0f, (uint)1);
        sc.AddToDataDefinition(DATA_DEFINITIONS.ATC_ID_INFO, "ATC AIRLINE", null,
            SIMCONNECT_DATATYPE.STRING256, 0.0f, (uint)2);
        sc.AddToDataDefinition(DATA_DEFINITIONS.ATC_ID_INFO, "ATC FLIGHT NUMBER", null,
            SIMCONNECT_DATATYPE.STRING256, 0.0f, (uint)3);
        sc.AddToDataDefinition(DATA_DEFINITIONS.ATC_ID_INFO, "ATC MODEL", null,
            SIMCONNECT_DATATYPE.STRING256, 0.0f, (uint)4);
        sc.RegisterDataDefineStruct<AircraftAtcData>(DATA_DEFINITIONS.ATC_ID_INFO);

        // Register INIT_POSITION for teleportation
        sc.AddToDataDefinition(DATA_DEFINITIONS.INIT_POSITION, "Initial Position", null,
            SIMCONNECT_DATATYPE.INITPOSITION, 0.0f, SIMCONNECT_UNUSED);
        sc.RegisterDataDefineStruct<InitPosition>(DATA_DEFINITIONS.INIT_POSITION);

        // Register aircraft position for distance calculations
        sc.AddToDataDefinition(DATA_DEFINITIONS.AIRCRAFT_POSITION, "PLANE LATITUDE", "degrees",
            SIMCONNECT_DATATYPE.FLOAT64, 0.0f, (uint)0);
        sc.AddToDataDefinition(DATA_DEFINITIONS.AIRCRAFT_POSITION, "PLANE LONGITUDE", "degrees",
            SIMCONNECT_DATATYPE.FLOAT64, 0.0f, (uint)1);
        sc.AddToDataDefinition(DATA_DEFINITIONS.AIRCRAFT_POSITION, "PLANE ALTITUDE", "feet",
            SIMCONNECT_DATATYPE.FLOAT64, 0.0f, (uint)2);
        sc.AddToDataDefinition(DATA_DEFINITIONS.AIRCRAFT_POSITION, "PLANE HEADING DEGREES MAGNETIC", "degrees",
            SIMCONNECT_DATATYPE.FLOAT64, 0.0f, (uint)3);
        sc.AddToDataDefinition(DATA_DEFINITIONS.AIRCRAFT_POSITION, "MAGVAR", "degrees",
            SIMCONNECT_DATATYPE.FLOAT64, 0.0f, (uint)4);
        sc.AddToDataDefinition(DATA_DEFINITIONS.AIRCRAFT_POSITION, "GROUND VELOCITY", "knots",
            SIMCONNECT_DATATYPE.FLOAT64, 0.0f, (uint)5);
        sc.AddToDataDefinition(DATA_DEFINITIONS.AIRCRAFT_POSITION, "VERTICAL SPEED", "feet per minute",
            SIMCONNECT_DATATYPE.FLOAT64, 0.0f, (uint)6);
        sc.AddToDataDefinition(DATA_DEFINITIONS.AIRCRAFT_POSITION, "SIM ON GROUND", "bool",
            SIMCONNECT_DATATYPE.FLOAT64, 0.0f, (uint)7);
        // The surface under the wheels rides the position stream rather than taking a definition
        // and a request of its own: every consumer of it (the "off the pavement" callout) already
        // needs the position and the ground flag in the same sample, and pairing a surface read
        // with a position from a different tick is how a callout ends up naming the wrong place.
        // ORDER IS THE CONTRACT — these two must stay last here and last in AircraftPosition, in
        // the same order, or every field after the divergence is read from the wrong offset.
        sc.AddToDataDefinition(DATA_DEFINITIONS.AIRCRAFT_POSITION, "SURFACE TYPE", "enum",
            SIMCONNECT_DATATYPE.FLOAT64, 0.0f, (uint)8);
        sc.AddToDataDefinition(DATA_DEFINITIONS.AIRCRAFT_POSITION, "SURFACE INFO VALID", "bool",
            SIMCONNECT_DATATYPE.FLOAT64, 0.0f, (uint)9);
        sc.RegisterDataDefineStruct<AircraftPosition>(DATA_DEFINITIONS.AIRCRAFT_POSITION);

        // Register AI traffic data (used by RequestDataOnSimObjectType → OnRecvSimobjectDataBytype)
        sc.AddToDataDefinition(DATA_DEFINITIONS.DEF_AI_TRAFFIC, "PLANE LATITUDE",  "degrees",   SIMCONNECT_DATATYPE.FLOAT64, 0.0f, SIMCONNECT_UNUSED);
        sc.AddToDataDefinition(DATA_DEFINITIONS.DEF_AI_TRAFFIC, "PLANE LONGITUDE", "degrees",   SIMCONNECT_DATATYPE.FLOAT64, 0.0f, SIMCONNECT_UNUSED);
        sc.AddToDataDefinition(DATA_DEFINITIONS.DEF_AI_TRAFFIC, "PLANE ALTITUDE",  "feet",      SIMCONNECT_DATATYPE.FLOAT64, 0.0f, SIMCONNECT_UNUSED);
        sc.AddToDataDefinition(DATA_DEFINITIONS.DEF_AI_TRAFFIC, "PLANE HEADING DEGREES MAGNETIC", "degrees", SIMCONNECT_DATATYPE.FLOAT64, 0.0f, SIMCONNECT_UNUSED);
        sc.AddToDataDefinition(DATA_DEFINITIONS.DEF_AI_TRAFFIC, "GROUND VELOCITY", "knots",     SIMCONNECT_DATATYPE.FLOAT64, 0.0f, SIMCONNECT_UNUSED);
        sc.AddToDataDefinition(DATA_DEFINITIONS.DEF_AI_TRAFFIC, "SIM ON GROUND",   "bool",      SIMCONNECT_DATATYPE.FLOAT64, 0.0f, SIMCONNECT_UNUSED);
        sc.AddToDataDefinition(DATA_DEFINITIONS.DEF_AI_TRAFFIC, "ATC ID",          null,        SIMCONNECT_DATATYPE.STRING64, 0.0f, SIMCONNECT_UNUSED);
        sc.AddToDataDefinition(DATA_DEFINITIONS.DEF_AI_TRAFFIC, "ATC TYPE",        null,        SIMCONNECT_DATATYPE.STRING32, 0.0f, SIMCONNECT_UNUSED);
        sc.AddToDataDefinition(DATA_DEFINITIONS.DEF_AI_TRAFFIC, "ATC MODEL",       null,        SIMCONNECT_DATATYPE.STRING32, 0.0f, SIMCONNECT_UNUSED);
        sc.AddToDataDefinition(DATA_DEFINITIONS.DEF_AI_TRAFFIC, "AI TRAFFIC FROMAIRPORT", null, SIMCONNECT_DATATYPE.STRING8, 0.0f, SIMCONNECT_UNUSED);
        sc.AddToDataDefinition(DATA_DEFINITIONS.DEF_AI_TRAFFIC, "AI TRAFFIC TOAIRPORT",   null, SIMCONNECT_DATATYPE.STRING8, 0.0f, SIMCONNECT_UNUSED);
        sc.AddToDataDefinition(DATA_DEFINITIONS.DEF_AI_TRAFFIC, "ATC AIRLINE",         null,     SIMCONNECT_DATATYPE.STRING64, 0.0f, SIMCONNECT_UNUSED);
        sc.AddToDataDefinition(DATA_DEFINITIONS.DEF_AI_TRAFFIC, "AI TRAFFIC STATE",    null,     SIMCONNECT_DATATYPE.STRING32, 0.0f, SIMCONNECT_UNUSED);
        // The model's own title and wing span: what the ground-traffic monitor sizes an aircraft by
        // (GroundTrafficModelCatalog measures the model the title names). The simulator has no length variable.
        sc.AddToDataDefinition(DATA_DEFINITIONS.DEF_AI_TRAFFIC, "TITLE",               null,     SIMCONNECT_DATATYPE.STRING256, 0.0f, SIMCONNECT_UNUSED);
        sc.AddToDataDefinition(DATA_DEFINITIONS.DEF_AI_TRAFFIC, "WING SPAN",           "feet",   SIMCONNECT_DATATYPE.FLOAT64, 0.0f, SIMCONNECT_UNUSED);
        sc.RegisterDataDefineStruct<AiTrafficData>(DATA_DEFINITIONS.DEF_AI_TRAFFIC);

        // Register visual guidance data (consolidated position + AGL + ground track)
        sc.AddToDataDefinition(DATA_DEFINITIONS.VISUAL_GUIDANCE_DATA, "PLANE LATITUDE", "degrees",
            SIMCONNECT_DATATYPE.FLOAT64, 0.0f, (uint)0);
        sc.AddToDataDefinition(DATA_DEFINITIONS.VISUAL_GUIDANCE_DATA, "PLANE LONGITUDE", "degrees",
            SIMCONNECT_DATATYPE.FLOAT64, 0.0f, (uint)1);
        sc.AddToDataDefinition(DATA_DEFINITIONS.VISUAL_GUIDANCE_DATA, "PLANE ALTITUDE", "feet",
            SIMCONNECT_DATATYPE.FLOAT64, 0.0f, (uint)2);
        sc.AddToDataDefinition(DATA_DEFINITIONS.VISUAL_GUIDANCE_DATA, "PLANE HEADING DEGREES MAGNETIC", "degrees",
            SIMCONNECT_DATATYPE.FLOAT64, 0.0f, (uint)3);
        sc.AddToDataDefinition(DATA_DEFINITIONS.VISUAL_GUIDANCE_DATA, "MAGVAR", "degrees",
            SIMCONNECT_DATATYPE.FLOAT64, 0.0f, (uint)4);
        sc.AddToDataDefinition(DATA_DEFINITIONS.VISUAL_GUIDANCE_DATA, "GROUND VELOCITY", "knots",
            SIMCONNECT_DATATYPE.FLOAT64, 0.0f, (uint)5);
        // The TRUE vertical velocity, never VERTICAL SPEED, the indicated figure: that one is seconds
        // behind on some aircraft, and the flare corrects for the sink it is given (VG-27).
        sc.AddToDataDefinition(DATA_DEFINITIONS.VISUAL_GUIDANCE_DATA, "VELOCITY WORLD Y", "feet per minute",
            SIMCONNECT_DATATYPE.FLOAT64, 0.0f, (uint)6);
        sc.AddToDataDefinition(DATA_DEFINITIONS.VISUAL_GUIDANCE_DATA, "PLANE ALT ABOVE GROUND", "feet",
            SIMCONNECT_DATATYPE.FLOAT64, 0.0f, (uint)7);
        sc.AddToDataDefinition(DATA_DEFINITIONS.VISUAL_GUIDANCE_DATA, "GPS GROUND MAGNETIC TRACK", "degrees",
            SIMCONNECT_DATATYPE.FLOAT64, 0.0f, (uint)8);
        // Attitude — pitch/bank in radians (SimConnect default). MainForm converts to degrees +
        // standard convention before feeding VisualGuidanceManager. Added so VG runs without
        // requiring HandFly mode to be active.
        sc.AddToDataDefinition(DATA_DEFINITIONS.VISUAL_GUIDANCE_DATA, "PLANE PITCH DEGREES", "radians",
            SIMCONNECT_DATATYPE.FLOAT64, 0.0f, (uint)9);
        sc.AddToDataDefinition(DATA_DEFINITIONS.VISUAL_GUIDANCE_DATA, "PLANE BANK DEGREES", "radians",
            SIMCONNECT_DATATYPE.FLOAT64, 0.0f, (uint)10);
        // Angle of attack: for visual guidance's flight recording only. The vertical cue has not
        // used it since the redesign (VG-25); it works from the level attitude it measures.
        sc.AddToDataDefinition(DATA_DEFINITIONS.VISUAL_GUIDANCE_DATA, "INCIDENCE ALPHA", "radians",
            SIMCONNECT_DATATYPE.FLOAT64, 0.0f, (uint)11);
        sc.RegisterDataDefineStruct<VisualGuidanceData>(DATA_DEFINITIONS.VISUAL_GUIDANCE_DATA);

        // The sim's own glideslope needle, for visual guidance's flight recording only: one small
        // definition per NAV radio. Kept apart from VISUAL_GUIDANCE_DATA on purpose: a radio number or
        // a name the sim refuses then costs that radio's needle, never the guidance's own frame.
        for (int nav = 1; nav <= GlideslopeNeedleRadioCount; nav++)
        {
            var needleDef = (DATA_DEFINITIONS)((int)DATA_DEFINITIONS.DEF_GLIDESLOPE_NEEDLE_1 + nav - 1);
            sc.AddToDataDefinition(needleDef, $"NAV HAS GLIDE SLOPE:{nav}", "Bool", SIMCONNECT_DATATYPE.FLOAT64, 0.0f, SIMCONNECT_UNUSED);
            sc.AddToDataDefinition(needleDef, $"NAV GLIDE SLOPE ERROR:{nav}", "Degrees", SIMCONNECT_DATATYPE.FLOAT64, 0.0f, SIMCONNECT_UNUSED);
            sc.AddToDataDefinition(needleDef, $"NAV RAW GLIDE SLOPE:{nav}", "Degrees", SIMCONNECT_DATATYPE.FLOAT64, 0.0f, SIMCONNECT_UNUSED);
            sc.RegisterDataDefineStruct<GlideslopeNeedleData>(needleDef);
        }

        // Airspeed, flaps, gear and wind, for visual guidance's flight recording only, apart from
        // VISUAL_GUIDANCE_DATA for the same reason. The order is VisualGuidanceStateData's.
        const DATA_DEFINITIONS stateDef = DATA_DEFINITIONS.DEF_VISUAL_GUIDANCE_STATE;
        sc.AddToDataDefinition(stateDef, "AIRSPEED INDICATED", "knots", SIMCONNECT_DATATYPE.FLOAT64, 0.0f, SIMCONNECT_UNUSED);
        sc.AddToDataDefinition(stateDef, "FLAPS HANDLE INDEX", "number", SIMCONNECT_DATATYPE.FLOAT64, 0.0f, SIMCONNECT_UNUSED);
        sc.AddToDataDefinition(stateDef, "TRAILING EDGE FLAPS LEFT ANGLE", "degrees", SIMCONNECT_DATATYPE.FLOAT64, 0.0f, SIMCONNECT_UNUSED);
        sc.AddToDataDefinition(stateDef, "GEAR LEFT POSITION", "percent", SIMCONNECT_DATATYPE.FLOAT64, 0.0f, SIMCONNECT_UNUSED);
        sc.AddToDataDefinition(stateDef, "AMBIENT WIND VELOCITY", "knots", SIMCONNECT_DATATYPE.FLOAT64, 0.0f, SIMCONNECT_UNUSED);
        sc.AddToDataDefinition(stateDef, "AMBIENT WIND DIRECTION", "degrees", SIMCONNECT_DATATYPE.FLOAT64, 0.0f, SIMCONNECT_UNUSED);
        sc.RegisterDataDefineStruct<VisualGuidanceStateData>(stateDef);

        // Register takeoff assist data (consolidated position + pitch + heading + airspeed)
        sc.AddToDataDefinition(DATA_DEFINITIONS.TAKEOFF_ASSIST_DATA, "PLANE LATITUDE", "degrees",
            SIMCONNECT_DATATYPE.FLOAT64, 0.0f, (uint)0);
        sc.AddToDataDefinition(DATA_DEFINITIONS.TAKEOFF_ASSIST_DATA, "PLANE LONGITUDE", "degrees",
            SIMCONNECT_DATATYPE.FLOAT64, 0.0f, (uint)1);
        sc.AddToDataDefinition(DATA_DEFINITIONS.TAKEOFF_ASSIST_DATA, "PLANE PITCH DEGREES", "radians",
            SIMCONNECT_DATATYPE.FLOAT64, 0.0f, (uint)2);
        sc.AddToDataDefinition(DATA_DEFINITIONS.TAKEOFF_ASSIST_DATA, "PLANE HEADING DEGREES MAGNETIC", "radians",
            SIMCONNECT_DATATYPE.FLOAT64, 0.0f, (uint)3);
        sc.AddToDataDefinition(DATA_DEFINITIONS.TAKEOFF_ASSIST_DATA, "AIRSPEED INDICATED", "knots",
            SIMCONNECT_DATATYPE.FLOAT64, 0.0f, (uint)4);
        sc.AddToDataDefinition(DATA_DEFINITIONS.TAKEOFF_ASSIST_DATA, "MAGVAR", "degrees",
            SIMCONNECT_DATATYPE.FLOAT64, 0.0f, (uint)5);
        sc.AddToDataDefinition(DATA_DEFINITIONS.TAKEOFF_ASSIST_DATA, "GROUND VELOCITY", "knots",
            SIMCONNECT_DATATYPE.FLOAT64, 0.0f, (uint)6);
        sc.RegisterDataDefineStruct<TakeoffAssistData>(DATA_DEFINITIONS.TAKEOFF_ASSIST_DATA);


        // Register manual-landing flare/rollout assist data. Own definition (not a reuse of
        // VISUAL_GUIDANCE_DATA) so the flare assist can run concurrently with — and fully
        // independent of — visual guidance, and so it gets SIM ON GROUND at frame rate for a
        // crisp touchdown edge (the continuous-batch SIM_ON_GROUND samples at 1 Hz).
        sc.AddToDataDefinition(DATA_DEFINITIONS.FLARE_ASSIST_DATA, "PLANE LATITUDE", "degrees",
            SIMCONNECT_DATATYPE.FLOAT64, 0.0f, (uint)0);
        sc.AddToDataDefinition(DATA_DEFINITIONS.FLARE_ASSIST_DATA, "PLANE LONGITUDE", "degrees",
            SIMCONNECT_DATATYPE.FLOAT64, 0.0f, (uint)1);
        sc.AddToDataDefinition(DATA_DEFINITIONS.FLARE_ASSIST_DATA, "PLANE HEADING DEGREES MAGNETIC", "degrees",
            SIMCONNECT_DATATYPE.FLOAT64, 0.0f, (uint)2);
        sc.AddToDataDefinition(DATA_DEFINITIONS.FLARE_ASSIST_DATA, "MAGVAR", "degrees",
            SIMCONNECT_DATATYPE.FLOAT64, 0.0f, (uint)3);
        sc.AddToDataDefinition(DATA_DEFINITIONS.FLARE_ASSIST_DATA, "GROUND VELOCITY", "knots",
            SIMCONNECT_DATATYPE.FLOAT64, 0.0f, (uint)4);
        // TRUE vertical velocity, never VERTICAL SPEED: that is the INDICATED figure, filtered
        // like a VSI. Measured on the COWS DA40 (2026-10-12) it read -300 fpm through two seconds
        // of level flight in a flare (a balloon) and barely moved through the whole round-out, so
        // a sink-rate cue keyed on it told the pilot to keep pulling after the descent had stopped.
        sc.AddToDataDefinition(DATA_DEFINITIONS.FLARE_ASSIST_DATA, "VELOCITY WORLD Y", "feet per minute",
            SIMCONNECT_DATATYPE.FLOAT64, 0.0f, (uint)5);
        sc.AddToDataDefinition(DATA_DEFINITIONS.FLARE_ASSIST_DATA, "PLANE ALT ABOVE GROUND", "feet",
            SIMCONNECT_DATATYPE.FLOAT64, 0.0f, (uint)6);
        sc.AddToDataDefinition(DATA_DEFINITIONS.FLARE_ASSIST_DATA, "PLANE PITCH DEGREES", "radians",
            SIMCONNECT_DATATYPE.FLOAT64, 0.0f, (uint)7);
        sc.AddToDataDefinition(DATA_DEFINITIONS.FLARE_ASSIST_DATA, "SIM ON GROUND", "Bool",
            SIMCONNECT_DATATYPE.FLOAT64, 0.0f, (uint)8);
        // True MSL altitude — the approach phase measures the glidepath against the runway's
        // navdata threshold elevation, which AGL (terrain-relative) cannot express.
        sc.AddToDataDefinition(DATA_DEFINITIONS.FLARE_ASSIST_DATA, "PLANE ALTITUDE", "feet",
            SIMCONNECT_DATATYPE.FLOAT64, 0.0f, (uint)9);
        // Bank, for the SPOKEN approach-phase bank callouts (the tones carry no bank
        // information). Left-positive, as SimConnect returns it — see FlareAssistData.BankDegrees.
        sc.AddToDataDefinition(DATA_DEFINITIONS.FLARE_ASSIST_DATA, "PLANE BANK DEGREES", "degrees",
            SIMCONNECT_DATATYPE.FLOAT64, 0.0f, (uint)10);
        // Ground track — the approach phase computes its intercept as a TRACK (the geometry is a
        // path over the ground) and then adds the live drift angle back to speak a heading that is
        // flyable in HDG SEL. Without this the commanded heading is the drift angle wrong in any
        // crosswind. Field and struct member must be added/removed TOGETHER.
        sc.AddToDataDefinition(DATA_DEFINITIONS.FLARE_ASSIST_DATA, "GPS GROUND TRUE TRACK", "degrees",
            SIMCONNECT_DATATYPE.FLOAT64, 0.0f, (uint)11);
        sc.RegisterDataDefineStruct<FlareAssistData>(DATA_DEFINITIONS.FLARE_ASSIST_DATA);

        // Register wind data for wind information
        sc.AddToDataDefinition(DATA_DEFINITIONS.WIND_DATA, "AMBIENT WIND DIRECTION", "degrees",
            SIMCONNECT_DATATYPE.FLOAT64, 0.0f, (uint)0);
        sc.AddToDataDefinition(DATA_DEFINITIONS.WIND_DATA, "AMBIENT WIND VELOCITY", "knots",
            SIMCONNECT_DATATYPE.FLOAT64, 0.0f, (uint)1);
        sc.RegisterDataDefineStruct<WindData>(DATA_DEFINITIONS.WIND_DATA);

        // Register ambient weather data (on-request)
        sc.AddToDataDefinition(DATA_DEFINITIONS.WEATHER_DATA, "AMBIENT PRECIP RATE", "percent",
            SIMCONNECT_DATATYPE.FLOAT64, 0.0f, (uint)0);
        sc.AddToDataDefinition(DATA_DEFINITIONS.WEATHER_DATA, "AMBIENT PRECIP STATE", "mask",
            SIMCONNECT_DATATYPE.FLOAT64, 0.0f, (uint)1);
        sc.AddToDataDefinition(DATA_DEFINITIONS.WEATHER_DATA, "AMBIENT IN CLOUD", "bool",
            SIMCONNECT_DATATYPE.FLOAT64, 0.0f, (uint)2);
        sc.AddToDataDefinition(DATA_DEFINITIONS.WEATHER_DATA, "AMBIENT VISIBILITY", "meters",
            SIMCONNECT_DATATYPE.FLOAT64, 0.0f, (uint)3);
        sc.AddToDataDefinition(DATA_DEFINITIONS.WEATHER_DATA, "AMBIENT TEMPERATURE", "celsius",
            SIMCONNECT_DATATYPE.FLOAT64, 0.0f, (uint)4);
        sc.AddToDataDefinition(DATA_DEFINITIONS.WEATHER_DATA, "AMBIENT WIND DIRECTION", "degrees",
            SIMCONNECT_DATATYPE.FLOAT64, 0.0f, (uint)5);
        sc.AddToDataDefinition(DATA_DEFINITIONS.WEATHER_DATA, "AMBIENT WIND VELOCITY", "knots",
            SIMCONNECT_DATATYPE.FLOAT64, 0.0f, (uint)6);
        sc.AddToDataDefinition(DATA_DEFINITIONS.WEATHER_DATA, "STRUCTURAL ICE PCT", "percent over 100",
            SIMCONNECT_DATATYPE.FLOAT64, 0.0f, (uint)7);
        sc.RegisterDataDefineStruct<AmbientWeatherData>(DATA_DEFINITIONS.WEATHER_DATA);

        // NAV Radio data
        sc.AddToDataDefinition(DATA_DEFINITIONS.DEF_NAV_RADIO, "NAV ACTIVE FREQUENCY:1", "MHz", SIMCONNECT_DATATYPE.FLOAT64, 0.0f, SIMCONNECT_UNUSED);
        sc.AddToDataDefinition(DATA_DEFINITIONS.DEF_NAV_RADIO, "NAV HAS NAV:1", "Bool", SIMCONNECT_DATATYPE.FLOAT64, 0.0f, SIMCONNECT_UNUSED);
        sc.AddToDataDefinition(DATA_DEFINITIONS.DEF_NAV_RADIO, "NAV HAS LOCALIZER:1", "Bool", SIMCONNECT_DATATYPE.FLOAT64, 0.0f, SIMCONNECT_UNUSED);
        sc.AddToDataDefinition(DATA_DEFINITIONS.DEF_NAV_RADIO, "NAV HAS GLIDE SLOPE:1", "Bool", SIMCONNECT_DATATYPE.FLOAT64, 0.0f, SIMCONNECT_UNUSED);
        sc.AddToDataDefinition(DATA_DEFINITIONS.DEF_NAV_RADIO, "NAV HAS DME:1", "Bool", SIMCONNECT_DATATYPE.FLOAT64, 0.0f, SIMCONNECT_UNUSED);
        sc.AddToDataDefinition(DATA_DEFINITIONS.DEF_NAV_RADIO, "NAV DME:1", "Nautical miles", SIMCONNECT_DATATYPE.FLOAT64, 0.0f, SIMCONNECT_UNUSED);
        sc.AddToDataDefinition(DATA_DEFINITIONS.DEF_NAV_RADIO, "NAV LOCALIZER:1", "Degrees", SIMCONNECT_DATATYPE.FLOAT64, 0.0f, SIMCONNECT_UNUSED);
        sc.AddToDataDefinition(DATA_DEFINITIONS.DEF_NAV_RADIO, "NAV RAW GLIDE SLOPE:1", "Degrees", SIMCONNECT_DATATYPE.FLOAT64, 0.0f, SIMCONNECT_UNUSED);
        sc.AddToDataDefinition(DATA_DEFINITIONS.DEF_NAV_RADIO, "NAV IDENT:1", null, SIMCONNECT_DATATYPE.STRING256, 0.0f, SIMCONNECT_UNUSED);
        sc.AddToDataDefinition(DATA_DEFINITIONS.DEF_NAV_RADIO, "NAV NAME:1", null, SIMCONNECT_DATATYPE.STRING256, 0.0f, SIMCONNECT_UNUSED);
        sc.AddToDataDefinition(DATA_DEFINITIONS.DEF_NAV_RADIO, "NAV OBS:1", "Degrees", SIMCONNECT_DATATYPE.FLOAT64, 0.0f, SIMCONNECT_UNUSED);
        sc.AddToDataDefinition(DATA_DEFINITIONS.DEF_NAV_RADIO, "NAV ACTIVE FREQUENCY:2", "MHz", SIMCONNECT_DATATYPE.FLOAT64, 0.0f, SIMCONNECT_UNUSED);
        sc.AddToDataDefinition(DATA_DEFINITIONS.DEF_NAV_RADIO, "NAV HAS NAV:2", "Bool", SIMCONNECT_DATATYPE.FLOAT64, 0.0f, SIMCONNECT_UNUSED);
        sc.AddToDataDefinition(DATA_DEFINITIONS.DEF_NAV_RADIO, "NAV HAS LOCALIZER:2", "Bool", SIMCONNECT_DATATYPE.FLOAT64, 0.0f, SIMCONNECT_UNUSED);
        sc.AddToDataDefinition(DATA_DEFINITIONS.DEF_NAV_RADIO, "NAV HAS GLIDE SLOPE:2", "Bool", SIMCONNECT_DATATYPE.FLOAT64, 0.0f, SIMCONNECT_UNUSED);
        sc.AddToDataDefinition(DATA_DEFINITIONS.DEF_NAV_RADIO, "NAV HAS DME:2", "Bool", SIMCONNECT_DATATYPE.FLOAT64, 0.0f, SIMCONNECT_UNUSED);
        sc.AddToDataDefinition(DATA_DEFINITIONS.DEF_NAV_RADIO, "NAV DME:2", "Nautical miles", SIMCONNECT_DATATYPE.FLOAT64, 0.0f, SIMCONNECT_UNUSED);
        sc.AddToDataDefinition(DATA_DEFINITIONS.DEF_NAV_RADIO, "NAV LOCALIZER:2", "Degrees", SIMCONNECT_DATATYPE.FLOAT64, 0.0f, SIMCONNECT_UNUSED);
        sc.AddToDataDefinition(DATA_DEFINITIONS.DEF_NAV_RADIO, "NAV RAW GLIDE SLOPE:2", "Degrees", SIMCONNECT_DATATYPE.FLOAT64, 0.0f, SIMCONNECT_UNUSED);
        sc.AddToDataDefinition(DATA_DEFINITIONS.DEF_NAV_RADIO, "NAV IDENT:2", null, SIMCONNECT_DATATYPE.STRING256, 0.0f, SIMCONNECT_UNUSED);
        sc.AddToDataDefinition(DATA_DEFINITIONS.DEF_NAV_RADIO, "NAV NAME:2", null, SIMCONNECT_DATATYPE.STRING256, 0.0f, SIMCONNECT_UNUSED);
        sc.AddToDataDefinition(DATA_DEFINITIONS.DEF_NAV_RADIO, "NAV OBS:2", "Degrees", SIMCONNECT_DATATYPE.FLOAT64, 0.0f, SIMCONNECT_UNUSED);
        // The ADF idents, which the A350's ND shows (A350CalcStrings).
        sc.AddToDataDefinition(DATA_DEFINITIONS.DEF_NAV_RADIO, "ADF IDENT:1", null, SIMCONNECT_DATATYPE.STRING256, 0.0f, SIMCONNECT_UNUSED);
        sc.AddToDataDefinition(DATA_DEFINITIONS.DEF_NAV_RADIO, "ADF IDENT:2", null, SIMCONNECT_DATATYPE.STRING256, 0.0f, SIMCONNECT_UNUSED);
        sc.RegisterDataDefineStruct<NavRadioData>(DATA_DEFINITIONS.DEF_NAV_RADIO);

        // COM 1 active + standby, read back after the surroundings window tunes a frequency
        // (RequestCom1Radio). Hz, so a read compares exactly with the Hz the tune event sent.
        sc.AddToDataDefinition(DATA_DEFINITIONS.DEF_COM1_RADIO, "COM ACTIVE FREQUENCY:1", "Hz", SIMCONNECT_DATATYPE.FLOAT64, 0.0f, SIMCONNECT_UNUSED);
        sc.AddToDataDefinition(DATA_DEFINITIONS.DEF_COM1_RADIO, "COM STANDBY FREQUENCY:1", "Hz", SIMCONNECT_DATATYPE.FLOAT64, 0.0f, SIMCONNECT_UNUSED);
        sc.RegisterDataDefineStruct<Com1RadioData>(DATA_DEFINITIONS.DEF_COM1_RADIO);

        // Fixed hotkey readout defs (altitude/airspeed/VS/mach/bank/pitch/OAT/squawk/heading —
        // SC-12, 2026-07): universal, non-aircraft-specific, so they register here with the rest
        // of the fixed/critical defs, still safely ahead of the per-aircraft bulk registration.
        RegisterHotkeyReadoutDefinitions();
        // The First Officer's and the universal automation's background reads, the same kind.
        RegisterFoBackgroundDefinitions();

        // GSX's L:FSDT_GSX_COUATL_STARTED — one fixed def, requested once per second
        // (never per frame). Universal, not aircraft-specific, so it registers here
        // with the fixed defs. It is the pre-Remote-API "is GSX running" signal that every
        // GSX build publishes; see GsxCouatlStartedLVar for what depends on it. Its own
        // try/catch: GSX absent means the L:var never delivers (harmless), and a
        // registration failure must not take the bulk registration below down with it.
        RegisterGsxCouatlStartedDefinition();

        // The simulator camera — one fixed def, read one-shot by AI display reads that move the
        // camera to an instrument view (SimConnectManager.Camera.cs). Universal, so it registers
        // here with the fixed defs, in its own try/catch like the GSX one above.
        RegisterCameraViewDefinition();

        RegisterGpsWaypointDefinition();

        RegisterFlightAttitudeDefinition();

        RegisterG1000PathDefinition();

        // IS SLEW ACTIVE and SIMULATION RATE for the sim-state announcements: two fixed defs, here
        // ahead of the bulk registration. Their requests go out in SetupEvents, once the handler
        // is attached (SimConnectManager.SimState.cs).
        RegisterSimStateDefinitions();

        // Bulk per-aircraft variable registration runs LAST — see the resilience note at the
        // top of this method. Everything above (detection, position, AI, VG, weather, nav) is
        // now guaranteed registered before the heavy var set can approach the SimConnect ceiling.
        RegisterAllVariables();
        StartContinuousMonitoring();
    }

    /// <summary>
    /// Register all variables as individual data definitions
    /// </summary>
    private void RegisterAllVariables()
    {
        var sc = simConnect!; // Local reference for cleaner null-safety
        int registeredCount = 0;
        int batchCoveredCount = 0;
        int cappedCount = 0;
        var variables = CurrentAircraft?.GetVariables() ?? new Dictionary<string, SimVarDefinition>();

        // ⚠️ HEADROOM (root-caused 2026-06): SimConnect caps a client at ~1000 data definitions
        // ("objects"). Every Continuous+IsAnnounced var was being registered TWICE — once here as
        // its own individual data def, and again as a datum inside a CONTINUOUS_BATCH_n def in
        // StartContinuousMonitoring — which nearly doubled the A380's footprint and pushed it over
        // the ceiling (the 2nd batch's AddToDataDefinition then failed wholesale → detection broke).
        // FIX: skip the individual def for these "batch-covered" vars. Their on-demand value is read
        // from `lastVariableValues`, the SAME cache the batch update writes (verified: panels fall
        // back to GetCachedVariableValue, forms use GetCachedVariableSnapshot, the batch keeps both
        // fresh at 1 Hz). This roughly HALVES the data-definition footprint of continuous-heavy
        // aircraft. ExcludeFromBatch vars KEEP their individual def (they run a per-var SECOND
        // subscription on it); OnRequest vars KEEP theirs (read on demand); Never/HVar/PMDG skipped.
        const int IndividualDefCap = 900;   // future-proof: stay well clear of the 1000 ceiling

        foreach (var kvp in variables)
        {
            var varDef = kvp.Value;

            // Skip write-only variables (Never frequency), H-variables, AND PMDG variables (handled by IPMDGDataManager)
            if (varDef.UpdateFrequency == UpdateFrequency.Never || varDef.Type == SimVarType.HVar || varDef.Type == SimVarType.PMDGVar)
                continue;

            // Batch-covered: Continuous + IsAnnounced + not ExcludeFromBatch. These are monitored
            // (and cached) via the continuous batches — no individual data def needed.
            if (varDef.UpdateFrequency == UpdateFrequency.Continuous && varDef.IsAnnounced && !varDef.ExcludeFromBatch)
            {
                batchCoveredCount++;
                continue;
            }

            // FUTURE-PROOF cap: once the individual-def count approaches the SimConnect ceiling,
            // stop creating more so a future mega-aircraft DEGRADES (a few on-demand vars unreadable)
            // instead of overflowing and breaking detection. (Detection is already protected by
            // registering the fixed defs first — see SetupDataDefinitions.)
            if (registeredCount >= IndividualDefCap)
            {
                cappedCount++;
                continue;
            }

            // Get a unique data definition ID for this variable
            int dataDefId = nextDataDefinitionId++;

            try
            {
                // Register the variable based on its type
                if (varDef.Type == SimVarType.LVar)
                {
                    sc.AddToDataDefinition((DATA_DEFINITIONS)dataDefId,
                        $"L:{varDef.Name}", "number", SIMCONNECT_DATATYPE.FLOAT64, 0.0f, SIMCONNECT_UNUSED);
                }
                else if (varDef.Type == SimVarType.SimVar)
                {
                    sc.AddToDataDefinition((DATA_DEFINITIONS)dataDefId,
                        varDef.Name, varDef.Units ?? "number", SIMCONNECT_DATATYPE.FLOAT64, 0.0f, SIMCONNECT_UNUSED);
                }

                // Register the SingleValue struct for this definition
                sc.RegisterDataDefineStruct<SingleValue>((DATA_DEFINITIONS)dataDefId);

                // Only add to dictionary if registration was successful
                variableDataDefinitions.TryAdd(kvp.Key, dataDefId);
                requestIdToVarKey.TryAdd(dataDefId, kvp.Key);
                registeredCount++;

                // If the var asked to be excluded from the batched continuous monitoring
                // (because batch reads were observed delivering wrong/oscillating values),
                // set up a per-var continuous subscription right here. Same data def, but
                // SIMCONNECT_PERIOD.SECOND instead of one-shot ONCE — gives us auto-announce
                // without any batch-struct position drift.
                if (varDef.UpdateFrequency == UpdateFrequency.Continuous &&
                    varDef.IsAnnounced &&
                    varDef.ExcludeFromBatch)
                {
                    sc.RequestDataOnSimObject(
                        (DATA_REQUESTS)dataDefId,
                        (DATA_DEFINITIONS)dataDefId,
                        SIMCONNECT_OBJECT_ID_USER,
                        varDef.HighFrequency ? SIMCONNECT_PERIOD.SIM_FRAME : SIMCONNECT_PERIOD.SECOND,
                        varDef.HighFrequency ? SIMCONNECT_DATA_REQUEST_FLAG.CHANGED : SIMCONNECT_DATA_REQUEST_FLAG.DEFAULT,
                        0, 0, 0);
                    Log.Debug("SimConnect", $"Individual continuous subscription set up for {kvp.Key} -> ID {dataDefId}{(varDef.HighFrequency ? " (SIM_FRAME)" : "")}");
                    // A SIM_FRAME one is seeded later, once the handler is attached — see
                    // SeedSimFrameSubscriptions.
                }

                // Log visual guidance variables specifically
                if (kvp.Key.StartsWith("VISUAL_GUIDANCE"))
                {
                    Log.Debug("SimConnect", $"Registered {kvp.Key} -> ID {dataDefId}");
                }
            }
            catch (Exception ex)
            {
                Log.Debug("SimConnect", $"Failed to register variable {kvp.Key}: {ex.Message}");
                // Don't add failed registrations to the dictionary
            }
        }

        // Observability: persist a one-line registration summary so a future ceiling problem is
        // immediately diagnosable without re-instrumenting. registeredCount = individual on-demand
        // defs; batchCoveredCount = continuous vars served by batches (no individual def);
        // cappedCount = vars skipped at the future-proof cap (should be 0 in normal operation).
        // "fixed defs" bumped 20->33 (2026-07, SC-12): the 13 hotkey readout defs (altitude/
        // airspeed/VS/mach/bank/pitch/OAT/squawk/heading) are now registered ONCE and permanently,
        // instead of being ephemeral request-time-only defs that this rough total never counted.
        // 33->35 (2026-10): the sim-state slew and sim rate defs (RegisterSimStateDefinitions).
        int totalDefs = registeredCount + 5 /*continuous batches*/ + 35 /*fixed defs, approx*/;
        string regSummary = $"[Registration] aircraft={CurrentAircraft?.GetType().Name} individualDefs={registeredCount} batchCovered={batchCoveredCount} capped={cappedCount} approxTotalDefs~{totalDefs} (SimConnect ceiling ~1000)";
        Log.Debug("SimConnect", regSummary);
        if (cappedCount > 0)
            Log.Debug("SimConnect", $"⚠️ {cappedCount} vars exceeded the individual-def cap and are not on-demand-readable (degraded gracefully).");
        try { _registrationLog.Info(regSummary); }
        catch { }
    }

    /// <summary>
    /// Seeds every SIM_FRAME + CHANGED own subscription's cache with one PERIOD.ONCE on its seed id
    /// (<see cref="FreshReadPolicy.SeedRequestId"/>): such a subscription delivers nothing while its
    /// value stands still, so its cache is only ever as good as its INITIAL delivery. Must run with
    /// OnRecvSimobjectData attached — on a connect, the DoEvents pump inside SetupDataDefinitions
    /// drains every answer that lands before SetupEvents (the drain the GSX note above describes),
    /// the subscriptions' own first deliveries included, which left the MD-11 speedbrake lever
    /// uncached for whole sessions. So Connect() calls this after SetupEvents(), and
    /// ReregisterAllVariables after re-registering (the handler is attached by then). Goes through
    /// RequestVariable, so it takes the UI-thread gate and skips a var already cached.
    /// </summary>
    private void SeedSimFrameSubscriptions()
    {
        var defs = CurrentAircraft?.GetVariables();
        if (defs == null) return;
        foreach (var key in variableDataDefinitions.Keys)
        {
            if (defs.TryGetValue(key, out var def) && FreshReadPolicy.CacheIsFresh(def))
                RequestVariable(key);
        }
    }

    private void StartContinuousMonitoring()
    {
        batchSetupCounter++;
        string timestamp = DateTime.Now.ToString("HH:mm:ss.fff");
        Log.Debug("SimConnect", $"===== CALL #{batchSetupCounter} at {timestamp} =====");

        if (!IsConnected || simConnect == null)
        {
            Log.Debug("SimConnect", "Cannot start continuous monitoring - not connected");
            return;
        }

        var sc = simConnect; // Local reference for null-safety

        // Clear previous batch setup (important when switching aircraft or adding/removing variables)
        int previousMapSize = continuousVariableIndexMap.Count;
        continuousVariableIndexMap.Clear();
        for (int i = 0; i < batchVarArrays.Length; i++)
            batchVarArrays[i] = Array.Empty<(string key, int index, SimVarDefinition def)>();
        Log.Debug("SimConnect", $"Cleared previous map (had {previousMapSize} entries)");

        // Get all continuous variables from current aircraft
        var variables = CurrentAircraft?.GetVariables() ?? new Dictionary<string, SimVarDefinition>();

        // Continuous + IsAnnounced, minus PMDGVar (monitored by IPMDGDataManager, not SimConnect
        // batches) and ExcludeFromBatch (per-var continuous subscriptions set up in
        // RegisterAllVariables), sorted by FULL NAME to match SimConnect's internal ordering.
        // ContinuousBatchLayout is pure so which batch a var lands in can be pinned by tests.
        var continuousVariables = ContinuousBatchLayout.Order(variables);

        Log.Debug("SimConnect", $"Aircraft: {CurrentAircraft?.AircraftName ?? "null"}");
        Log.Debug("SimConnect", $"Found {continuousVariables.Count} continuous+announced variables (out of {variables.Count} total)");

        if (continuousVariables.Count == 0)
        {
            Log.Debug("SimConnect", "No continuous variables to monitor");
            return;
        }

        if (continuousVariables.Count > 1500)
        {
            Log.Debug("SimConnect", $"WARNING: {continuousVariables.Count} continuous variables exceeds multi-batch capacity of 1500 (5 batches × 300)! Variables past the cap (alphabetically last) will NOT auto-announce.");
            // Continue anyway - we'll use as many batches as needed
        }

        // Split variables into 5 batches (up to 300 variables per batch = 1500 total).
        // The GenericBatch1-5 structs each hold 300 doubles to match BATCH_SIZE.
        // (Headroom: the A380 currently uses ~700 continuous+announced vars.)
        const int BATCH_SIZE = ContinuousBatchLayout.BatchSize;
        const int NUM_BATCHES = 5;

        // Batch configuration: (batchNum, dataDefinition, dataRequest, structType)
        var batchConfigs = new[]
        {
            (1, DATA_DEFINITIONS.CONTINUOUS_BATCH_1, DATA_REQUESTS.REQUEST_CONTINUOUS_BATCH_1, typeof(GenericBatch1)),
            (2, DATA_DEFINITIONS.CONTINUOUS_BATCH_2, DATA_REQUESTS.REQUEST_CONTINUOUS_BATCH_2, typeof(GenericBatch2)),
            (3, DATA_DEFINITIONS.CONTINUOUS_BATCH_3, DATA_REQUESTS.REQUEST_CONTINUOUS_BATCH_3, typeof(GenericBatch3)),
            (4, DATA_DEFINITIONS.CONTINUOUS_BATCH_4, DATA_REQUESTS.REQUEST_CONTINUOUS_BATCH_4, typeof(GenericBatch4)),
            (5, DATA_DEFINITIONS.CONTINUOUS_BATCH_5, DATA_REQUESTS.REQUEST_CONTINUOUS_BATCH_5, typeof(GenericBatch5))
        };

        int totalVariablesAdded = 0;
        int batchesStarted = 0;

        // Per-batch try/catch: a failure in one batch (e.g. AddToDataDefinition throwing
        // mid-way through batch 2) must NOT silently skip batches 3+. The previous outer
        // try/catch would leave entries in continuousVariableIndexMap that pointed at
        // batches whose RequestDataOnSimObject never fired, so their values stayed at 0
        // forever — silently breaking auto-announce for everything after the failure point.
        for (int batchNum = 1; batchNum <= NUM_BATCHES; batchNum++)
        {
            // Calculate variable range for this batch
            int startIdx = (batchNum - 1) * BATCH_SIZE;
            int endIdx = Math.Min(startIdx + BATCH_SIZE, continuousVariables.Count);
            int batchVarCount = endIdx - startIdx;

            if (batchVarCount <= 0) break; // No more variables

            var config = batchConfigs[batchNum - 1];
            Log.Debug("SimConnect", $"Setting up Batch {batchNum}: variables {startIdx}-{endIdx - 1} ({batchVarCount} vars)");

            // Clear previous batch definition. Done outside the try because a failure here
            // (typically a no-op on first call) shouldn't abort the batch setup.
            SafelyClearDataDefinition(
                config.Item2, // DATA_DEFINITIONS
                config.Item3, // DATA_REQUESTS
                delayMs: 300  // 300ms for batch cleanup
            );

            // Track entries added to the map for THIS batch so we can roll them back on failure.
            var batchMapKeys = new List<string>(batchVarCount);
            // Mirrors batchMapKeys, but pre-resolving the varDef too — becomes batchVarArrays[batchNum]
            // on success (see Step 2's prebuilt-array consumer in SimConnectManager.VarCache.cs).
            var batchArrayEntries = new List<(string key, int index, SimVarDefinition def)>(batchVarCount);

            try
            {
                int indexWithinBatch = 0;
                for (int i = startIdx; i < endIdx; i++)
                {
                    var kvp = continuousVariables[i];
                    var varDef = kvp.Value;

                    string simVarName = ContinuousBatchLayout.FullName(varDef);
                    string units = varDef.Units ?? "number";

                    sc.AddToDataDefinition(
                        config.Item2,
                        simVarName,
                        units,
                        SIMCONNECT_DATATYPE.FLOAT64,
                        0.0f,
                        SIMCONNECT_UNUSED
                    );

                    continuousVariableIndexMap[kvp.Key] = (batchNum, indexWithinBatch);
                    batchMapKeys.Add(kvp.Key);
                    batchArrayEntries.Add((kvp.Key, indexWithinBatch, varDef));
                    indexWithinBatch++;
                    totalVariablesAdded++;

                    // Throttle every 50 vars so SimConnect can drain its incoming queue
                    if (totalVariablesAdded % 50 == 0)
                    {
                        Log.Debug("SimConnect", $"Throttling after {totalVariablesAdded} total variables");
                        Thread.Sleep(5);
                    }
                }

                // CRITICAL: pad the data definition to EXACTLY BATCH_SIZE datums.
                // The GenericBatchN struct is a FIXED BATCH_SIZE (300) doubles, but a partial
                // batch only adds `batchVarCount` real vars. SimConnect then delivers just
                // batchVarCount*8 bytes, while the managed SimConnect library marshals the
                // received message with Marshal.PtrToStructure(typeof(GenericBatchN)) which copies
                // the FULL 300*8 bytes — reading past the end of the message buffer. When that
                // over-read crosses an unmapped page it's a 0xC0000005 access violation inside
                // coreclr.dll (0x80131506 ExecutionEngineException) — the intermittent crash that
                // hit the A32NX hardest (275 continuous vars => batch 1 partial => ~200-byte
                // over-read every second). Filler datums (a benign always-valid FLOAT64 simvar)
                // fill the unused tail of the struct; they are NEVER read back (only indices in
                // continuousVariableIndexMap are consumed), so they are pure size padding.
                for (int pad = batchVarCount; pad < BATCH_SIZE; pad++)
                {
                    sc.AddToDataDefinition(
                        config.Item2,
                        "SIMULATION TIME",
                        "seconds",
                        SIMCONNECT_DATATYPE.FLOAT64,
                        0.0f,
                        SIMCONNECT_UNUSED
                    );
                    if (pad % 50 == 0) Thread.Sleep(5); // let SimConnect drain its queue
                }

                var registerMethod = typeof(Microsoft.FlightSimulator.SimConnect.SimConnect)
                    .GetMethod("RegisterDataDefineStruct")
                    ?.MakeGenericMethod(config.Item4);
                registerMethod?.Invoke(sc, new object[] { config.Item2 });

                sc.RequestDataOnSimObject(
                    config.Item3,
                    config.Item2,
                    SIMCONNECT_OBJECT_ID_USER,
                    SIMCONNECT_PERIOD.SECOND,
                    SIMCONNECT_DATA_REQUEST_FLAG.DEFAULT,
                    0, 0, 0
                );

                batchesStarted++;
                // Publish this batch's prebuilt array only once the batch is fully committed
                // (mirrors continuousVariableIndexMap, which is only trusted for this batch's
                // keys past this point too).
                batchVarArrays[batchNum] = batchArrayEntries.ToArray();
                Log.Debug("SimConnect", $"Batch {batchNum} monitoring started for {batchVarCount} variables");
            }
            catch (Exception ex)
            {
                Log.Debug("SimConnect", $"Batch {batchNum} setup FAILED: {ex.GetType().Name}: {ex.Message}");

                // Roll back the index map entries for THIS batch so callers don't try to
                // read from a batch that won't fire — better to have the var be silently
                // un-monitored than to dereference a stale (batchNum, index) pair forever.
                foreach (var key in batchMapKeys)
                    continuousVariableIndexMap.TryRemove(key, out _);
                // batchVarArrays[batchNum] was never assigned from batchArrayEntries on this path
                // (the assignment above only runs after a successful try), so it's still whatever
                // the top-of-method reset left it at (empty) — no separate rollback needed here.

                // Continue with the next batch.
            }
        }

        Log.Debug("SimConnect", $"Multi-batch monitoring started for {totalVariablesAdded} variables across {batchesStarted} batches (of {Math.Min(NUM_BATCHES, (continuousVariables.Count + BATCH_SIZE - 1) / BATCH_SIZE)} attempted)");
    }

    /// <summary>
    /// Restart continuous monitoring with the current aircraft's variables.
    /// Call this when switching aircraft to update continuous monitoring to the new aircraft.
    /// </summary>
    public void RestartContinuousMonitoring()
    {
        Log.Debug("SimConnect", "Restarting continuous monitoring for new aircraft");
        StartContinuousMonitoring();
    }

    /// <summary>
    /// Safely clears a data definition by first ensuring no active requests exist.
    /// CRITICAL: Calling ClearDataDefinition() while a request is active causes intermittent crashes.
    /// Per FSDeveloper forums: "SimConnect may crash when removing/changing data requests while still active."
    /// This method implements the recommended pattern: Cancel request → Wait → Clear definition.
    /// </summary>
    /// <param name="defId">The data definition ID to clear</param>
    /// <param name="requestId">Optional: The request ID to cancel before clearing (if actively monitoring)</param>
    /// <param name="delayMs">Delay in milliseconds after cancelling request (default 200ms, use 500ms for large datasets)</param>
    private void SafelyClearDataDefinition(DATA_DEFINITIONS defId, DATA_REQUESTS? requestId = null, int delayMs = 200)
    {
        if (simConnect == null) return;

        try
        {
            // If this is an active recurring request, cancel it first
            if (requestId != null)
            {
                try
                {
                    simConnect.RequestDataOnSimObject(
                        requestId.Value,
                        defId,
                        SIMCONNECT_OBJECT_ID_USER,
                        SIMCONNECT_PERIOD.NEVER,  // Cancel the recurring request
                        SIMCONNECT_DATA_REQUEST_FLAG.DEFAULT,
                        0, 0, 0
                    );
                    Log.Debug("SimConnect", $"Cancelled recurring request {requestId.Value} for definition {defId}");
                }
                catch (Exception ex)
                {
                    // Ignore errors - request might not exist yet (first setup)
                    Log.Debug("SimConnect", $"Error cancelling request (expected on first setup): {ex.Message}");
                }

                // CRITICAL: Wait for SimConnect to process the cancellation using message pumping
                // With Fenix A320's 477 continuous variables, we need time for in-flight data to clear
                // Thread.Sleep() BLOCKS the UI thread, preventing SimConnect from processing messages!
                // We MUST use Application.DoEvents() to pump messages while waiting.
                var stopwatch = System.Diagnostics.Stopwatch.StartNew();
                while (stopwatch.ElapsedMilliseconds < delayMs)
                {
                    System.Windows.Forms.Application.DoEvents(); // CRITICAL: Pump SimConnect messages!
                    Thread.Sleep(10); // Small sleep to prevent CPU spinning
                }
                Log.Debug("SimConnect", $"Waited {delayMs}ms with message pumping for cancellation to process");
            }

            // Now it's safe to clear the data definition
            simConnect.ClearDataDefinition(defId);
            Log.Debug("SimConnect", $"Successfully cleared data definition {defId}");
        }
        catch (Exception ex)
        {
            Log.Debug("SimConnect", $"Error clearing data definition {defId}: {ex.Message}");
        }
    }

    /// <summary>
    /// Re-register all variables for the current aircraft.
    /// Call this when switching aircraft to update variable registrations.
    /// </summary>
    public void ReregisterAllVariables()
    {
        Log.Debug("SimConnect", "Re-registering all variables for new aircraft");

        // Clear old data definitions from SimConnect before losing track of their IDs
        if (simConnect != null)
        {
            foreach (var kvp in variableDataDefinitions)
            {
                try
                {
                    simConnect.ClearDataDefinition((DATA_DEFINITIONS)kvp.Value);
                }
                catch (Exception ex)
                {
                    Log.Debug("SimConnect", $"Error clearing data definition {kvp.Value} for {kvp.Key}: {ex.Message}");
                }
            }
            Log.Debug("SimConnect", $"Cleared {variableDataDefinitions.Count} old data definitions from SimConnect");
        }

        // Clear existing registrations
        variableDataDefinitions.Clear();
        _pausedSimFrameSubscriptions.Clear();
        requestIdToVarKey.Clear();
        _freshRequestIdToVarKey.Clear();
        lastVariableValues.Clear();
        unchangedDeliveryLogged.Clear();
        lock (forceUpdateVariables) { forceUpdateVariables.Clear(); }
        // A cache-only poll never answered must not suppress the next aircraft's delivery of a key
        // the two share (A32NX_* keys sit on several aircraft).
        _cacheOnlyPolls.Clear();
        _freshReads.FailAll();
        FailCameraViewRead();

        // Reset ID counter to avoid accumulating stale ID ranges over multiple switches
        nextDataDefinitionId = 1000;
        Log.Debug("SimConnect", "Reset nextDataDefinitionId to 1000");

        // Re-register all variables for new aircraft
        RegisterAllVariables();
        SeedSimFrameSubscriptions();   // the handler is attached on this path, so the seeds answer at once
    }

    private void SetupEvents()
    {
        var sc = simConnect!; // Local reference for cleaner null-safety
        sc.OnRecvOpen += SimConnect_OnRecvOpen;
        sc.OnRecvQuit += SimConnect_OnRecvQuit;
        sc.OnRecvSimobjectData += SimConnect_OnRecvSimobjectData;
        sc.OnRecvSimobjectDataBytype += SimConnect_OnRecvSimobjectDataBytype;
        sc.OnRecvClientData += SimConnect_OnRecvClientData;
        sc.OnRecvException += SimConnect_OnRecvException;
        sc.OnRecvEnumerateInputEvents += SimConnect_OnRecvEnumerateInputEvents;
        // AircraftLoaded fires when the user changes aircraft in-sim (or reloads).
        // The handler re-reads ATC MODEL / ICAO so AircraftIcaoTypeDetected re-fires
        // and the door-offset map is re-queried for the new aircraft.
        sc.OnRecvEventFilename += SimConnect_OnRecvEventFilename;
        sc.SubscribeToSystemEvent(SYSTEM_EVENT_ID.AircraftLoaded, "AircraftLoaded");
        // "Frame" is subscribed on demand (SimConnectManager.FrameRate.cs): the handler is attached
        // here, the subscription only while the Sim Performance window holds a request.
        sc.OnRecvEventFrame += SimConnect_OnRecvEventFrame;
        RearmFrameEventForNewConnection();
        SetupSimStateMonitoring();
    }

    /// <summary>
    /// Requests the full list of InputEvents (B: events) the currently loaded aircraft
    /// exposes. The names→hashes arrive asynchronously in SimConnect_OnRecvEnumerateInputEvents.
    /// Called once per aircraft load so per-aircraft InputEvents are picked up (e.g. WT
    /// Boeing 787 AT_Arm, Bleed_Air toggles, engine-start rotaries).
    /// </summary>
    public void RequestEnumerateInputEvents()
    {
        if (!IsConnected || simConnect == null) return;
        try
        {
            inputEventHashes.Clear();
            simConnect.EnumerateInputEvents(DATA_REQUESTS.REQUEST_ENUMERATE_INPUT_EVENTS);
            Log.Debug("SimConnect", "Requested InputEvent enumeration");
        }
        catch (Exception ex)
        {
            Log.Debug("SimConnect", $"EnumerateInputEvents failed: {ex.Message}");
        }
    }

    private void SimConnect_OnRecvEnumerateInputEvents(
        Microsoft.FlightSimulator.SimConnect.SimConnect sender,
        SIMCONNECT_RECV_ENUMERATE_INPUT_EVENTS data)
    {
        try
        {
            if (data.rgData != null)
            {
                foreach (var item in data.rgData)
                {
                    if (item is SIMCONNECT_INPUT_EVENT_DESCRIPTOR desc &&
                        !string.IsNullOrEmpty(desc.Name))
                    {
                        inputEventHashes[desc.Name] = desc.Hash;
                    }
                }
            }

            // EnumerateInputEvents pages results. The "complete" signal is dwEntryNumber+1 == dwOutOf.
            if (data.dwEntryNumber + 1 >= data.dwOutOf)
            {
                Log.Debug("SimConnect", 
                    $"InputEvent enumeration complete: {inputEventHashes.Count} events");
                DumpInputEventCatalog();
            }
        }
        catch (Exception ex)
        {
            Log.Debug("SimConnect", $"InputEvent enumerate handler error: {ex.Message}");
        }
    }

    // NOTE: this used to be a full StreamWriter(append:false) rewrite of input_events.txt on
    // every call (a fresh per-aircraft snapshot). Routed through the shared LogChannel it is
    // now append-only like every other diagnostic log (channels don't support "overwrite whole
    // file" — only append + size-capped rotation), so a session with multiple aircraft switches
    // accumulates one catalog dump per switch instead of only ever showing the latest. Each dump
    // is still clearly delimited by its own header lines.
    private void DumpInputEventCatalog()
    {
        try
        {
            _inputEventsLog.Info($"# InputEvent catalog — generated {DateTime.Now:s}");
            _inputEventsLog.Info($"# Aircraft: {CurrentAircraft?.AircraftName ?? "(unknown)"}");
            _inputEventsLog.Info($"# Total events: {inputEventHashes.Count}");
            foreach (var kvp in inputEventHashes.OrderBy(k => k.Key, StringComparer.OrdinalIgnoreCase))
            {
                _inputEventsLog.Info($"{kvp.Key}\t0x{kvp.Value:X16}");
            }
        }
        catch (Exception ex)
        {
            Log.Debug("SimConnect", $"Failed to dump InputEvent catalog: {ex.Message}");
        }
    }

    /// <summary>
    /// Returns true if the named B: InputEvent is known for the current aircraft.
    /// Use this from aircraft definitions to gate fallback paths (K-event fallback when
    /// the InputEvent isn't present in the loaded model).
    /// </summary>
    public bool HasInputEvent(string name) =>
        !string.IsNullOrEmpty(name) && inputEventHashes.ContainsKey(name);

    /// <summary>
    /// Fires a SimConnect InputEvent (B: event) by name with a numeric value.
    /// Returns false if the InputEvent name isn't known for the current aircraft (caller
    /// can fall back to a K event). Most WT/Asobo switch InputEvents take 1 for press / 0 for
    /// release; rotaries take the target detent index.
    /// </summary>
    public bool TrySetInputEvent(string name, double value)
    {
        if (!IsConnected || simConnect == null || string.IsNullOrEmpty(name)) return false;
        if (!inputEventHashes.TryGetValue(name, out ulong hash))
        {
            Log.Debug("SimConnect", $"InputEvent not found: {name}");
            return false;
        }
        try
        {
            simConnect.SetInputEvent(hash, value);
            Log.Debug("SimConnect", $"SetInputEvent {name} = {value}");
            return true;
        }
        catch (Exception ex)
        {
            Log.Debug("SimConnect", $"SetInputEvent {name} failed: {ex.Message}");
            return false;
        }
    }

    private void RegisterClientEvents()
    {
        var sc = simConnect!; // Local reference for cleaner null-safety
        int registeredCount = 0;
        var variables = CurrentAircraft?.GetVariables() ?? new Dictionary<string, SimVarDefinition>();

        // Register FlyByWire custom events
        foreach (var kvp in variables)
        {
            if (kvp.Value.Type == SimVarType.Event)
            {
                uint eventId = nextEventId++;

                try
                {
                    // Map the event
                    sc.MapClientEventToSimEvent((EVENTS)eventId, kvp.Value.Name);
                    eventIds[kvp.Key] = eventId;
                    registeredCount++;
                }
                catch (Exception ex)
                {
                    // Silently ignore unrecognized events (FBW-specific events not yet loaded)
                    Log.Debug("SimConnect", $"Failed to register event {kvp.Key} ({kvp.Value.Name}): {ex.Message}");
                }
            }
        }

        Log.Debug("SimConnect", $"Successfully registered {registeredCount} events");
    }
}
