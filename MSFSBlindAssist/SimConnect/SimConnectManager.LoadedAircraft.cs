using Microsoft.FlightSimulator.SimConnect;
using MSFSBlindAssist.Utils.Logging;

namespace MSFSBlindAssist.SimConnect;

// Which aircraft.cfg the simulator has loaded. Docking reads the nosewheel distance from the files beside it
// (LoadedAircraftFiles, [DCK-16]): the ATC model names only a type, and not always the right one.
public partial class SimConnectManager
{
    /// <summary>The aircraft.cfg the simulator last named, as it writes it; null until it answers.</summary>
    public string? LoadedAircraftFile { get; private set; }

    /// <summary>Raised on the SimConnect dispatch each time the simulator names the loaded aircraft.</summary>
    public event EventHandler? LoadedAircraftFileChanged;

    /// <summary>
    /// The AircraftLoaded system event comes only when an aircraft loads, so one already loaded as the
    /// connection opens is asked for.
    /// </summary>
    private void RequestLoadedAircraftFile()
    {
        simConnect!.OnRecvSystemState += (_, data) =>
        {
            if (data.dwRequestID == (uint)DATA_REQUESTS.REQUEST_LOADED_AIRCRAFT_FILE) SetLoadedAircraftFile(data.szString);
        };
        simConnect.RequestSystemState(DATA_REQUESTS.REQUEST_LOADED_AIRCRAFT_FILE, "AircraftLoaded");
    }

    private void SetLoadedAircraftFile(string? file)
    {
        if (string.IsNullOrWhiteSpace(file)) return;
        LoadedAircraftFile = file;
        Log.Debug("SimConnect", $"Loaded aircraft file: {file}");
        LoadedAircraftFileChanged?.Invoke(this, EventArgs.Empty);
    }
}
