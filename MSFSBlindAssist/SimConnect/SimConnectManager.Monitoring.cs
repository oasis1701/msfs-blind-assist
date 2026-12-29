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
    /// Enables ECAM message announcements.
    /// Call this after initial connection to begin monitoring ECAM changes.
    /// </summary>
    public void EnableECAMAnnouncements()
    {
        SuppressECAMAnnouncements = false;
        Log.Debug("SimConnect", "ECAM announcements enabled");
    }

    /// <summary>
    /// Toggles ECAM monitoring on/off (user-controlled via hotkey).
    /// Returns the new state (true = enabled, false = disabled).
    /// </summary>
    public bool ToggleECAMMonitoring()
    {
        ECAMMonitoringEnabled = !ECAMMonitoringEnabled;
        Log.Debug("SimConnect", $"ECAM monitoring {(ECAMMonitoringEnabled ? "enabled" : "disabled")}");
        return ECAMMonitoringEnabled;
    }

    public void TeleportAircraft(double latitude, double longitude, double altitude, double heading, bool onGround = true)
    {
        if (!IsConnected || simConnect == null)
        {
            Log.Debug("SimConnect", "Cannot teleport: Not connected to simulator");
            return;
        }

        try
        {
            var initPos = new InitPosition
            {
                Latitude = latitude,
                Longitude = longitude,
                Altitude = altitude,
                Pitch = 0.0,
                Bank = 0.0,
                Heading = heading,
                OnGround = onGround ? 1u : 0u,
                Airspeed = 0
            };

            simConnect.SetDataOnSimObject(DATA_DEFINITIONS.INIT_POSITION,
                SIMCONNECT_OBJECT_ID_USER, SIMCONNECT_DATA_SET_FLAG.DEFAULT, initPos);

            Log.Debug("SimConnect", $"Aircraft teleported to: {latitude:F6}, {longitude:F6}, {altitude:F0}ft, heading {heading:F0}°");
        }
        catch (Exception ex)
        {
            Log.Debug("SimConnect", $"Error teleporting aircraft: {ex.Message}");
        }
    }

    public void TeleportToRunway(Database.Models.Runway runway, Database.Models.Airport airport)
    {
        if (runway == null || airport == null)
        {
            Log.Debug("SimConnect", "Cannot teleport: Invalid runway or airport data");
            return;
        }

        // Calculate position 20 meters back from runway threshold for safety
        double distanceBackMeters = 20.0;
        double headingRadians = runway.Heading * Math.PI / 180.0;

        // Convert distance to degrees (approximately)
        double latOffset = (distanceBackMeters / 111111.0) * Math.Cos(headingRadians + Math.PI);
        double lonOffset = (distanceBackMeters / (111111.0 * Math.Cos(runway.StartLat * Math.PI / 180.0))) * Math.Sin(headingRadians + Math.PI);

        double teleportLat = runway.StartLat + latOffset;
        double teleportLon = runway.StartLon + lonOffset;
        double teleportAlt = airport.Altitude + 5.0; // 5 feet above runway

        TeleportAircraft(teleportLat, teleportLon, teleportAlt, runway.Heading, onGround: true);

        // Notify takeoff assist manager of the runway reference
        TakeoffRunwayReferenceSet?.Invoke(this, new TakeoffRunwayReferenceEventArgs
        {
            ThresholdLat = runway.StartLat,
            ThresholdLon = runway.StartLon,
            RunwayHeadingTrue = runway.Heading,
            RunwayHeadingMagnetic = runway.HeadingMag,
            RunwayID = runway.RunwayID,
            AirportICAO = airport.ICAO
        });

        Log.Debug("SimConnect", $"Teleported to runway {runway.RunwayID} at {airport.ICAO}");
    }

    public void TeleportToParkingSpot(Database.Models.ParkingSpot parkingSpot, Database.Models.Airport airport)
    {
        if (parkingSpot == null || airport == null)
        {
            Log.Debug("SimConnect", "Cannot teleport: Invalid parking spot or airport data");
            return;
        }

        // Teleport to parking spot position
        double teleportAlt = airport.Altitude + 3.0; // 3 feet above ground

        TeleportAircraft(parkingSpot.Latitude, parkingSpot.Longitude, teleportAlt, parkingSpot.Heading, onGround: true);

        Log.Debug("SimConnect", $"Teleported to parking spot {parkingSpot} at {airport.ICAO}");
    }


    // Takeoff assist monitoring
    public void StartTakeoffAssistMonitoring()
    {
        if (!IsConnected || simConnect == null) return;

        try
        {
            // Request consolidated takeoff assist data at SIM_FRAME rate
            // Includes: lat, lon, pitch, heading for centerline tracking
            simConnect.RequestDataOnSimObject((DATA_REQUESTS)506,
                DATA_DEFINITIONS.TAKEOFF_ASSIST_DATA,
                SIMCONNECT_OBJECT_ID_USER,
                SIMCONNECT_PERIOD.SIM_FRAME,
                SIMCONNECT_DATA_REQUEST_FLAG.DEFAULT, 0, 0, 0);

            Log.Debug("SimConnect", "Takeoff assist monitoring started (consolidated data)");
        }
        catch (Exception ex)
        {
            Log.Debug("SimConnect", $"Error starting takeoff assist monitoring: {ex.Message}");
        }
    }

    public void StopTakeoffAssistMonitoring()
    {
        if (!IsConnected || simConnect == null) return;

        try
        {
            // Stop consolidated takeoff assist data request
            simConnect.RequestDataOnSimObject((DATA_REQUESTS)506,
                DATA_DEFINITIONS.TAKEOFF_ASSIST_DATA,
                SIMCONNECT_OBJECT_ID_USER,
                SIMCONNECT_PERIOD.NEVER,
                SIMCONNECT_DATA_REQUEST_FLAG.DEFAULT, 0, 0, 0);

            Log.Debug("SimConnect", "Takeoff assist monitoring stopped");
        }
        catch (Exception ex)
        {
            Log.Debug("SimConnect", $"Error stopping takeoff assist monitoring: {ex.Message}");
        }
    }

    // Taxi guidance monitoring (reuses TakeoffAssistData struct for lat, lon, heading)
    public void StartTaxiGuidanceMonitoring()
    {
        if (!IsConnected || simConnect == null) return;

        try
        {
            simConnect.RequestDataOnSimObject((DATA_REQUESTS)507,
                DATA_DEFINITIONS.TAKEOFF_ASSIST_DATA,
                SIMCONNECT_OBJECT_ID_USER,
                SIMCONNECT_PERIOD.SIM_FRAME,
                SIMCONNECT_DATA_REQUEST_FLAG.DEFAULT, 0, 0, 0);

            Log.Debug("SimConnect", "Taxi guidance monitoring started");
        }
        catch (Exception ex)
        {
            Log.Debug("SimConnect", $"Error starting taxi guidance monitoring: {ex.Message}");
        }
    }

    public void StopTaxiGuidanceMonitoring()
    {
        if (!IsConnected || simConnect == null) return;

        try
        {
            simConnect.RequestDataOnSimObject((DATA_REQUESTS)507,
                DATA_DEFINITIONS.TAKEOFF_ASSIST_DATA,
                SIMCONNECT_OBJECT_ID_USER,
                SIMCONNECT_PERIOD.NEVER,
                SIMCONNECT_DATA_REQUEST_FLAG.DEFAULT, 0, 0, 0);

            Log.Debug("SimConnect", "Taxi guidance monitoring stopped");
        }
        catch (Exception ex)
        {
            Log.Debug("SimConnect", $"Error stopping taxi guidance monitoring: {ex.Message}");
        }
    }

    // Hand fly mode monitoring. drainCancelledStreams: pass true ONLY when this
    // is a RESTART over just-cancelled live streams (settings-apply while Hand
    // Fly is active) — SafelyClearDataDefinition then cancels + message-pumps
    // before clearing defs 371/372, the documented guard against the
    // intermittent ClearDataDefinition-while-request-active crash. Activation
    // paths must leave it false: no 371/372 request has been live for seconds,
    // and the DoEvents pump would (a) open a re-entrancy window inside Hand Fly
    // activation (WM_HOTKEY handlers can interleave mid-toggle) and (b) be
    // ineffective anyway when activation runs inside SimConnect dispatch, where
    // SimConnectDispatchInProgress blocks WM_USER processing during the wait.
    public void StartHandFlyMonitoring(bool monitorHeading, bool monitorVerticalSpeed,
        bool drainCancelledStreams = false)
    {
        if (!IsConnected || simConnect == null) return;

        try
        {
            // Rebuild the ad-hoc heading/VS definitions FIRST, streams LAST —
            // on the drain path this keeps the pump from delivering hand-fly
            // data mid-call, and the def-before-request order is required
            // regardless. With drainCancelledStreams false the requestId is
            // null and SafelyClearDataDefinition clears without cancel/wait
            // (safe: no recent 371/372 request can still be in flight).
            if (monitorHeading)
            {
                var headingDefId = (DATA_DEFINITIONS)371;
                SafelyClearDataDefinition(headingDefId,
                    requestId: drainCancelledStreams ? (DATA_REQUESTS?)371 : null,
                    delayMs: 50);
                simConnect.AddToDataDefinition(headingDefId,
                    "PLANE HEADING DEGREES MAGNETIC", "radians",
                    SIMCONNECT_DATATYPE.FLOAT64, 0.0f, SIMCONNECT_UNUSED);
                simConnect.RegisterDataDefineStruct<SingleValue>(headingDefId);
            }

            if (monitorVerticalSpeed)
            {
                var vsDefId = (DATA_DEFINITIONS)372;
                SafelyClearDataDefinition(vsDefId,
                    requestId: drainCancelledStreams ? (DATA_REQUESTS?)372 : null,
                    delayMs: 50);
                simConnect.AddToDataDefinition(vsDefId,
                    "VERTICAL SPEED", "feet per minute",
                    SIMCONNECT_DATATYPE.FLOAT64, 0.0f, SIMCONNECT_UNUSED);
                simConnect.RegisterDataDefineStruct<SingleValue>(vsDefId);
            }

            // Request continuous updates for pitch and bank at SIM_FRAME rate
            simConnect.RequestDataOnSimObject((DATA_REQUESTS)327,
                (DATA_DEFINITIONS)GetVariableDataDefinition("PLANE_PITCH_DEGREES"),
                SIMCONNECT_OBJECT_ID_USER,
                SIMCONNECT_PERIOD.SIM_FRAME,
                SIMCONNECT_DATA_REQUEST_FLAG.DEFAULT, 0, 0, 0);

            simConnect.RequestDataOnSimObject((DATA_REQUESTS)328,
                (DATA_DEFINITIONS)GetVariableDataDefinition("PLANE_BANK_DEGREES"),
                SIMCONNECT_OBJECT_ID_USER,
                SIMCONNECT_PERIOD.SIM_FRAME,
                SIMCONNECT_DATA_REQUEST_FLAG.DEFAULT, 0, 0, 0);

            // Request heading monitoring if enabled
            if (monitorHeading)
            {
                simConnect.RequestDataOnSimObject((DATA_REQUESTS)371,
                    (DATA_DEFINITIONS)371,
                    SIMCONNECT_OBJECT_ID_USER,
                    SIMCONNECT_PERIOD.SIM_FRAME,
                    SIMCONNECT_DATA_REQUEST_FLAG.DEFAULT, 0, 0, 0);
            }

            // Request vertical speed monitoring if enabled
            if (monitorVerticalSpeed)
            {
                simConnect.RequestDataOnSimObject((DATA_REQUESTS)372,
                    (DATA_DEFINITIONS)372,
                    SIMCONNECT_OBJECT_ID_USER,
                    SIMCONNECT_PERIOD.SIM_FRAME,
                    SIMCONNECT_DATA_REQUEST_FLAG.DEFAULT, 0, 0, 0);
            }

            Log.Debug("SimConnect", $"Hand fly mode monitoring started (Heading: {monitorHeading}, VS: {monitorVerticalSpeed})");
        }
        catch (Exception ex)
        {
            Log.Debug("SimConnect", $"Error starting hand fly mode monitoring: {ex.Message}");
        }
    }

    public void StopHandFlyMonitoring()
    {
        if (!IsConnected || simConnect == null) return;

        try
        {
            // Stop continuous updates for pitch and bank
            simConnect.RequestDataOnSimObject((DATA_REQUESTS)327,
                (DATA_DEFINITIONS)GetVariableDataDefinition("PLANE_PITCH_DEGREES"),
                SIMCONNECT_OBJECT_ID_USER,
                SIMCONNECT_PERIOD.NEVER,
                SIMCONNECT_DATA_REQUEST_FLAG.DEFAULT, 0, 0, 0);

            simConnect.RequestDataOnSimObject((DATA_REQUESTS)328,
                (DATA_DEFINITIONS)GetVariableDataDefinition("PLANE_BANK_DEGREES"),
                SIMCONNECT_OBJECT_ID_USER,
                SIMCONNECT_PERIOD.NEVER,
                SIMCONNECT_DATA_REQUEST_FLAG.DEFAULT, 0, 0, 0);

            // Stop heading monitoring (371)
            simConnect.RequestDataOnSimObject((DATA_REQUESTS)371,
                (DATA_DEFINITIONS)371,
                SIMCONNECT_OBJECT_ID_USER,
                SIMCONNECT_PERIOD.NEVER,
                SIMCONNECT_DATA_REQUEST_FLAG.DEFAULT, 0, 0, 0);

            // Stop vertical speed monitoring (372)
            simConnect.RequestDataOnSimObject((DATA_REQUESTS)372,
                (DATA_DEFINITIONS)372,
                SIMCONNECT_OBJECT_ID_USER,
                SIMCONNECT_PERIOD.NEVER,
                SIMCONNECT_DATA_REQUEST_FLAG.DEFAULT, 0, 0, 0);

            Log.Debug("SimConnect", "Hand fly mode monitoring stopped");
        }
        catch (Exception ex)
        {
            Log.Debug("SimConnect", $"Error stopping hand fly mode monitoring: {ex.Message}");
        }
    }

    // ---- Deferred (on-demand) per-var subscriptions ------------------------------------------
    // A SimVarDefinition marked DeferredSubscription is registered at setup but NOT streamed until
    // the feature that consumes it asks. Keeps an off-by-default feature's var (the Ctrl+K slip
    // cue's TURN COORDINATOR BALL) off the SIM_FRAME path for everyone who never turns it on.
    // The wanted set survives reconnects/aircraft switches — SetupDataDefinitions re-asserts it.
    private readonly HashSet<string> _deferredSubscriptionsWanted = new();
    private readonly object _deferredSubscriptionLock = new object();

    /// <summary>Begin streaming a <c>DeferredSubscription</c> variable. Idempotent. Safe to call
    /// while disconnected — the request is remembered and issued once definitions exist.</summary>
    public void StartDeferredVariableMonitoring(string varKey)
    {
        lock (_deferredSubscriptionLock)
        {
            _deferredSubscriptionsWanted.Add(varKey);
            RequestDeferredVariable(varKey, subscribe: true);
        }
    }

    /// <summary>Stop streaming a <c>DeferredSubscription</c> variable. Idempotent and safe while
    /// disconnected.</summary>
    public void StopDeferredVariableMonitoring(string varKey)
    {
        lock (_deferredSubscriptionLock)
        {
            _deferredSubscriptionsWanted.Remove(varKey);
            RequestDeferredVariable(varKey, subscribe: false);
        }
    }

    /// <summary>Re-issues every wanted deferred subscription. Called at the end of
    /// SetupDataDefinitions, when definition ids have just been rebuilt.</summary>
    private void ReassertDeferredSubscriptions()
    {
        lock (_deferredSubscriptionLock)
        {
            foreach (string varKey in _deferredSubscriptionsWanted)
                RequestDeferredVariable(varKey, subscribe: true);
        }
    }

    /// <summary>Issues (or cancels, via PERIOD.NEVER) the per-var subscription. No-op when
    /// disconnected or when the var isn't registered for this aircraft. Never throws.</summary>
    private void RequestDeferredVariable(string varKey, bool subscribe)
    {
        if (!IsConnected || simConnect == null) return;
        if (!variableDataDefinitions.TryGetValue(varKey, out int dataDefId)) return;

        bool highFrequency = CurrentAircraft?.GetVariables().TryGetValue(varKey, out var varDef) == true
                             && varDef.HighFrequency;

        try
        {
            simConnect.RequestDataOnSimObject(
                (DATA_REQUESTS)dataDefId,
                (DATA_DEFINITIONS)dataDefId,
                SIMCONNECT_OBJECT_ID_USER,
                subscribe
                    ? (highFrequency ? SIMCONNECT_PERIOD.SIM_FRAME : SIMCONNECT_PERIOD.SECOND)
                    : SIMCONNECT_PERIOD.NEVER,
                subscribe && highFrequency
                    ? SIMCONNECT_DATA_REQUEST_FLAG.CHANGED
                    : SIMCONNECT_DATA_REQUEST_FLAG.DEFAULT,
                0, 0, 0);
            Log.Debug("SimConnect",
                $"Deferred subscription {(subscribe ? "started" : "stopped")} for {varKey} -> ID {dataDefId}");
        }
        catch (Exception ex)
        {
            Log.Debug("SimConnect", $"Error toggling deferred subscription for {varKey}: {ex.Message}");
        }
    }

    // Reference-counted access to the shared VISUAL_GUIDANCE_DATA (req 505) stream. Both Visual
    // Guidance and the Waypoint Flight Director ride it; they are mutually exclusive today, but
    // ref-counting guarantees one feature never stops the stream out from under the other (mirrors
    // the AcquireQuickAccessHotkeys pattern). Prefer Acquire/Release over the raw Start/Stop below.
    private int _visualGuidanceRefCount = 0;
    private readonly object _visualGuidanceMonitorLock = new object();

    public void AcquireVisualGuidanceMonitoring()
    {
        lock (_visualGuidanceMonitorLock)
        {
            if (_visualGuidanceRefCount == 0)
                StartVisualGuidanceMonitoring();
            _visualGuidanceRefCount++;
        }
    }

    public void ReleaseVisualGuidanceMonitoring()
    {
        lock (_visualGuidanceMonitorLock)
        {
            if (_visualGuidanceRefCount == 0) return;   // defensive: never go negative
            _visualGuidanceRefCount--;
            if (_visualGuidanceRefCount == 0)
                StopVisualGuidanceMonitoring();
        }
    }

    // Visual guidance monitoring
    public void StartVisualGuidanceMonitoring()
    {
        if (!IsConnected || simConnect == null) return;

        try
        {
            // Request consolidated visual guidance data at high frequency
            // Includes: lat, lon, altitude MSL, heading, mag var, ground speed, vertical speed, AGL, ground track
            // Using SIM_FRAME for responsive PID controller (~20-30 Hz)
            // Consolidated into single request to reduce message queue flooding (60-90 msg/sec → 20-30 msg/sec)
            simConnect.RequestDataOnSimObject((DATA_REQUESTS)505,
                DATA_DEFINITIONS.VISUAL_GUIDANCE_DATA,
                SIMCONNECT_OBJECT_ID_USER,
                SIMCONNECT_PERIOD.SIM_FRAME,
                SIMCONNECT_DATA_REQUEST_FLAG.DEFAULT, 0, 0, 0);

            Log.Debug("SimConnect", "Visual guidance monitoring started (consolidated data)");
        }
        catch (Exception ex)
        {
            Log.Debug("SimConnect", $"Error starting visual guidance monitoring: {ex.Message}");
        }

        RequestGlideslopeNeedles(SIMCONNECT_PERIOD.SECOND);
        RequestVisualGuidanceAircraftState(SIMCONNECT_PERIOD.SECOND);
    }

    /// <summary>
    /// The sim's own glideslope needle on each NAV radio, once a second while visual guidance runs, for
    /// its flight recording only (the "VISUAL_GUIDANCE_GLIDESLOPE" updates). Each radio is its own
    /// request in its own try, after the guidance's own: a failure here costs a needle, nothing else.
    /// </summary>
    private void RequestGlideslopeNeedles(SIMCONNECT_PERIOD period)
    {
        if (!IsConnected || simConnect == null) return;

        for (int nav = 1; nav <= GlideslopeNeedleRadioCount; nav++)
        {
            try
            {
                simConnect.RequestDataOnSimObject(
                    (DATA_REQUESTS)((int)DATA_REQUESTS.REQUEST_GLIDESLOPE_NEEDLE_1 + nav - 1),
                    (DATA_DEFINITIONS)((int)DATA_DEFINITIONS.DEF_GLIDESLOPE_NEEDLE_1 + nav - 1),
                    SIMCONNECT_OBJECT_ID_USER,
                    period,
                    SIMCONNECT_DATA_REQUEST_FLAG.DEFAULT, 0, 0, 0);
            }
            catch (Exception ex)
            {
                Log.Debug("SimConnect", $"Glideslope needle request for NAV {nav} ({period}) failed: {ex.Message}");
            }
        }
    }

    /// <summary>
    /// Airspeed, flaps, gear and wind, once a second while visual guidance runs, for its flight recording
    /// only (the "VISUAL_GUIDANCE_STATE" updates). Its own request in its own try, like the needles': a
    /// failure here costs those lines, nothing else.
    /// </summary>
    private void RequestVisualGuidanceAircraftState(SIMCONNECT_PERIOD period)
    {
        if (!IsConnected || simConnect == null) return;

        try
        {
            simConnect.RequestDataOnSimObject(DATA_REQUESTS.REQUEST_VISUAL_GUIDANCE_STATE,
                DATA_DEFINITIONS.DEF_VISUAL_GUIDANCE_STATE,
                SIMCONNECT_OBJECT_ID_USER,
                period,
                SIMCONNECT_DATA_REQUEST_FLAG.DEFAULT, 0, 0, 0);
        }
        catch (Exception ex)
        {
            Log.Debug("SimConnect", $"Visual guidance aircraft state request ({period}) failed: {ex.Message}");
        }
    }

    public void StopVisualGuidanceMonitoring()
    {
        if (!IsConnected || simConnect == null) return;

        try
        {
            // Stop consolidated visual guidance data request
            simConnect.RequestDataOnSimObject((DATA_REQUESTS)505,
                DATA_DEFINITIONS.VISUAL_GUIDANCE_DATA,
                SIMCONNECT_OBJECT_ID_USER,
                SIMCONNECT_PERIOD.NEVER,
                SIMCONNECT_DATA_REQUEST_FLAG.DEFAULT, 0, 0, 0);

            Log.Debug("SimConnect", "Visual guidance monitoring stopped");
        }
        catch (Exception ex)
        {
            Log.Debug("SimConnect", $"Error stopping visual guidance monitoring: {ex.Message}");
        }

        RequestGlideslopeNeedles(SIMCONNECT_PERIOD.NEVER);
        RequestVisualGuidanceAircraftState(SIMCONNECT_PERIOD.NEVER);
    }

    // Manual-landing flare/rollout assist monitoring. SIM_FRAME rate — the flare
    // window (50 ft to touchdown) lasts only a few seconds, so 1 Hz is useless here.
    // Started/stopped by LandingFlareAssistManager via MainForm (armed + below the
    // approach altitude gate, or engaged), never left running for a whole flight.
    public void StartFlareAssistMonitoring()
    {
        if (!IsConnected || simConnect == null) return;

        try
        {
            simConnect.RequestDataOnSimObject((DATA_REQUESTS)508,
                DATA_DEFINITIONS.FLARE_ASSIST_DATA,
                SIMCONNECT_OBJECT_ID_USER,
                SIMCONNECT_PERIOD.SIM_FRAME,
                SIMCONNECT_DATA_REQUEST_FLAG.DEFAULT, 0, 0, 0);

            Log.Debug("SimConnect", "Flare assist monitoring started");
        }
        catch (Exception ex)
        {
            Log.Debug("SimConnect", $"Error starting flare assist monitoring: {ex.Message}");
        }
    }

    public void StopFlareAssistMonitoring()
    {
        if (!IsConnected || simConnect == null) return;

        try
        {
            simConnect.RequestDataOnSimObject((DATA_REQUESTS)508,
                DATA_DEFINITIONS.FLARE_ASSIST_DATA,
                SIMCONNECT_OBJECT_ID_USER,
                SIMCONNECT_PERIOD.NEVER,
                SIMCONNECT_DATA_REQUEST_FLAG.DEFAULT, 0, 0, 0);

            Log.Debug("SimConnect", "Flare assist monitoring stopped");
        }
        catch (Exception ex)
        {
            Log.Debug("SimConnect", $"Error stopping flare assist monitoring: {ex.Message}");
        }
    }

    private int GetVariableDataDefinition(string varKey)
    {
        if (variableDataDefinitions.TryGetValue(varKey, out int defId))
        {
            return defId;
        }
        return -1;
    }

    // Destination runway management
    public void SetDestinationRunway(Runway runway, Airport airport)
    {
        destinationRunway = runway;
        destinationAirport = airport;
        Log.Debug("SimConnect", $"Destination runway set: {airport.ICAO} Runway {runway.RunwayID}");
    }

    public Runway? GetDestinationRunway()
    {
        return destinationRunway;
    }

    public Airport? GetDestinationAirport()
    {
        return destinationAirport;
    }

    public bool HasDestinationRunway()
    {
        return destinationRunway != null && destinationAirport != null;
    }

}
