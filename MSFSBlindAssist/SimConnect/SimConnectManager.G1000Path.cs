using Microsoft.FlightSimulator.SimConnect;
using static Microsoft.FlightSimulator.SimConnect.SimConnect;
using MSFSBlindAssist.Utils.Logging;

namespace MSFSBlindAssist.SimConnect;

/// <summary>The one-shot read of <see cref="G1000PathData"/>, for the stock G1000's path readout (output Ctrl+N,
/// <c>G1000PathReadout</c>).</summary>
public partial class SimConnectManager
{
    private event EventHandler<G1000PathData>? G1000PathReceived;

    /// <summary>One fixed definition, asked for only when the key is pressed. In its own try/catch, so that a failure here
    /// costs this readout and not the registrations after it.</summary>
    private void RegisterG1000PathDefinition()
    {
        try
        {
            foreach (var (name, units) in G1000PathData.Fields)
                simConnect!.AddToDataDefinition(DATA_DEFINITIONS.DEF_G1000_PATH, name, units,
                    SIMCONNECT_DATATYPE.FLOAT64, 0.0f, SIMCONNECT_UNUSED);
            simConnect!.RegisterDataDefineStruct<G1000PathData>(DATA_DEFINITIONS.DEF_G1000_PATH);
        }
        catch (Exception ex)
        {
            Log.Debug("SimConnect", $"G1000 path registration failed (Ctrl+N unavailable): {ex.Message}");
        }
    }

    /// <summary>The frame as the sim has it now, or null when no answer arrives within <paramref name="timeout"/>. Call on the
    /// UI thread; the handler is removed on every exit.</summary>
    public async Task<G1000PathData?> ReadG1000PathAsync(TimeSpan timeout)
    {
        if (!IsConnected || simConnect == null) return null;
        var answer = new TaskCompletionSource<G1000PathData>(TaskCreationOptions.RunContinuationsAsynchronously);
        EventHandler<G1000PathData> handler = (_, data) => answer.TrySetResult(data);
        G1000PathReceived += handler;
        try
        {
            simConnect.RequestDataOnSimObject(DATA_REQUESTS.REQUEST_G1000_PATH,
                DATA_DEFINITIONS.DEF_G1000_PATH, SIMCONNECT_OBJECT_ID_USER,
                SIMCONNECT_PERIOD.ONCE, SIMCONNECT_DATA_REQUEST_FLAG.DEFAULT, 0, 0, 0);
            return await answer.Task.WaitAsync(timeout);
        }
        catch (TimeoutException) { return null; }
        catch (Exception ex)
        {
            Log.Debug("SimConnect", $"Error reading the G1000's paths: {ex.Message}");
            return null;
        }
        finally { G1000PathReceived -= handler; }
    }
}
