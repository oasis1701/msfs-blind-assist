using Microsoft.FlightSimulator.SimConnect;
using static Microsoft.FlightSimulator.SimConnect.SimConnect;
using MSFSBlindAssist.Utils.Logging;

namespace MSFSBlindAssist.SimConnect;

/// <summary>
/// Pause, active pause, slew and sim rate: the "Pause_EX1" and "Sim" system events and the
/// IS SLEW ACTIVE and SIMULATION RATE simvars, read into <see cref="SimStateTracker"/> (which holds
/// what was measured about them). All of them deliver only on a change, so they stay subscribed for
/// the whole connection.
/// </summary>
public partial class SimConnectManager
{
    private readonly SimStateTracker _simState = new();
    private bool _cameraDefined;

    /// <summary>Whether a flight runs, from the "Sim" system event and the camera: false while no flight runs (the
    /// menus, a flight's load), true until they say otherwise; safe to read from any thread.</summary>
    public bool FlightRunning => _simState.FlightRunning;

    /// <summary>A pause or slew change worth speaking, raised on the UI thread. Never raised for the
    /// state found at connect.</summary>
    public event EventHandler<SimStateChange>? SimStateChanged;

    /// <summary>The pilot left the flight for the main menu or the world map, raised on the UI thread. Not raised by the
    /// pause menu or its Restart, nor by a menu found at connect, unless the last connection ended in a flight.</summary>
    public event EventHandler? FlightLeft;

    /// <summary>The sim rate changed to the value given, raised on the UI thread. Never raised for the
    /// rate found at connect.</summary>
    public event EventHandler<double>? SimRateChanged;

    /// <summary>
    /// Registers the IS SLEW ACTIVE and SIMULATION RATE definitions. Called from SetupDataDefinitions
    /// with the other fixed defs, ahead of the bulk per-aircraft registration, so a heavy aircraft
    /// near the definition ceiling can never crowd these two out (SIM-2). Never throws.
    /// </summary>
    private void RegisterSimStateDefinitions()
    {
        var sc = simConnect!;
        _cameraDefined = false;
        try
        {
            Register(DATA_DEFINITIONS.DEF_SLEW_STATE, "IS SLEW ACTIVE", "bool");
            Register(DATA_DEFINITIONS.DEF_SIM_RATE, "SIMULATION RATE", "number");
            Register(DATA_DEFINITIONS.DEF_CAMERA_STATE, "CAMERA STATE", "number");
            _cameraDefined = true;
        }
        catch (Exception ex)
        {
            Log.Debug("SimConnect", $"Sim state definitions failed to register (no slew or sim rate announcements this session): {ex.Message}");
        }

        void Register(DATA_DEFINITIONS def, string simVar, string unit)
        {
            sc.AddToDataDefinition(def, simVar, unit, SIMCONNECT_DATATYPE.FLOAT64, 0.0f, SIMCONNECT_UNUSED);
            sc.RegisterDataDefineStruct<SingleValue>(def);
        }
    }

    /// <summary>
    /// Called from SetupEvents on every new connection, after OnRecvSimobjectData is attached: the
    /// slew and rate requests' first deliveries are their current values, and one drained before the
    /// handler existed would leave its state unseeded, so the first real change would only seed it.
    /// Their definitions were registered earlier, in RegisterSimStateDefinitions.
    /// </summary>
    private void SetupSimStateMonitoring()
    {
        _simState.Reset(cameraFollows: _cameraDefined);
        var sc = simConnect!;
        try
        {
            sc.OnRecvEvent += SimConnect_OnRecvEvent;
            // "Sim" first, so the flight-running gate is known before the first pause flags arrive.
            sc.SubscribeToSystemEvent(SYSTEM_EVENT_ID.Sim, "Sim");
            sc.SubscribeToSystemEvent(SYSTEM_EVENT_ID.PauseEx1, "Pause_EX1");

            RequestOnChange(DATA_DEFINITIONS.DEF_SLEW_STATE, DATA_REQUESTS.REQUEST_SLEW_STATE);
            RequestOnChange(DATA_DEFINITIONS.DEF_SIM_RATE, DATA_REQUESTS.REQUEST_SIM_RATE);
            RequestOnChange(DATA_DEFINITIONS.DEF_CAMERA_STATE, DATA_REQUESTS.REQUEST_CAMERA_STATE);
        }
        catch (Exception ex)
        {
            _simState.Reset(cameraFollows: false);
            Log.Debug("SimConnect", $"Sim state monitoring setup failed (no pause, slew or sim rate announcements this session): {ex.Message}");
        }

        void RequestOnChange(DATA_DEFINITIONS def, DATA_REQUESTS request)
            => sc.RequestDataOnSimObject(request, def, SIMCONNECT_OBJECT_ID_USER,
                SIMCONNECT_PERIOD.SIM_FRAME, SIMCONNECT_DATA_REQUEST_FLAG.CHANGED, 0, 0, 0);
    }

    private void SimConnect_OnRecvEvent(Microsoft.FlightSimulator.SimConnect.SimConnect sender, SIMCONNECT_RECV_EVENT data)
    {
        switch ((SYSTEM_EVENT_ID)data.uEventID)
        {
            case SYSTEM_EVENT_ID.Sim:
                Log.Debug("SimConnect", $"Sim system event: {(data.dwData != 0 ? "running" : "stopped")}");
                bool ran = _simState.FlightRunning;
                _simState.OnSimRunning(data.dwData != 0);
                AskAsFlightBegins(ran);
                break;
            case SYSTEM_EVENT_ID.PauseEx1:
                // Raw flags logged: the FS2020 values are unmeasured (SimStateTracker).
                Log.Debug("SimConnect", $"Pause_EX1 flags: {data.dwData}");
                RaiseSimStateChanged(_simState.OnPauseFlags(data.dwData));
                break;
        }
    }

    private void ProcessSlewState(double value) => RaiseSimStateChanged(_simState.OnSlew(value != 0));

    private void ProcessCameraState(double state)
    {
        // The first answer of a connection made in a flight begins none: the aircraft is asked for as it connects.
        bool was = _simState.FlightRunning || _simState.CameraPending;
        bool left = _simState.OnCameraState(state);
        bool runs = _simState.FlightRunning;
        Log.Debug("SimConnect", $"Camera state {state}{(runs == was ? "" : runs ? ": a flight runs" : ": a flight no longer runs")}{(left ? ", left" : "")}");
        if (left) FlightLeft?.Invoke(this, EventArgs.Empty);
        AskAsFlightBegins(was);
    }

    /// <summary>Raises <see cref="FlightLeft"/> for a main menu that had to stand first, as closing the pause menu shows it for
    /// a moment ([SIM-26]). Call on every tick, on the UI thread.</summary>
    public void CheckFlightLeft()
    {
        if (!_simState.LeftMeanwhile()) return;
        Log.Debug("SimConnect", "The main menu stays: a flight no longer runs, left");
        FlightLeft?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>AircraftLoaded can come before the new aircraft's title does: asks once more as its flight begins, after the later
    /// of the camera and "Sim", whose order at a load is not fixed.</summary>
    private void AskAsFlightBegins(bool ranBefore)
    {
        if (!ranBefore && _simState.FlightRunning)
            RequestAircraftInfo();
    }

    private void ProcessSimRate(double rate)
    {
        if (_simState.OnSimRate(rate) is double changed)
            SimRateChanged?.Invoke(this, changed);
    }

    private void RaiseSimStateChanged(SimStateChange change)
    {
        if (change != SimStateChange.None)
            SimStateChanged?.Invoke(this, change);
    }
}
