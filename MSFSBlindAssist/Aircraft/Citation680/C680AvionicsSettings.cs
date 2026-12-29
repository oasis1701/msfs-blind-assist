using System.Text.Json;

namespace MSFSBlindAssist.Aircraft.Citation680;

/// <summary>
/// The G3000 settings that live only in its touchscreen pages, set without touching a page: the traffic (TCAS) mode
/// and the weather radar. They are Working Title user settings, shared between the displays over the avionics event
/// bus; any display that hears a newer value takes it. So a value sent on that bus from the MFD view BA already holds
/// ([C680-4]) reaches every display, and the pilot's own touchscreen page is never pressed or moved.
///
/// The wire form is the SDK's own sync (msfssdk.js <c>EventBusListenerSync</c>, <c>DefaultUserSettingManager</c>):
/// a GenericDataListener message <c>wt.eb.evt</c> carrying <c>usersetting_sync_&lt;name&gt;</c> with
/// <c>{value, syncTime}</c>. Measured live 2026-12-09 on MSFS 2020 (WT G3000): the touchscreen's Transponder and
/// Weather Radar Settings pages showed each value sent. MSFS 2024's avionics ignore that message (the First Officer said
/// "Radar: WX" with the radar in standby, 2026-12-29), so the script sets the avionics' own setting objects in the MFD
/// view (<c>WeatherRadarUserSettings</c>, <c>TrafficUserSettings</c>), which every display follows, and reads them back;
/// the message is what is left where the view has no such objects. Pure: builds the script, sends nothing.
/// </summary>
internal static class C680AvionicsSettings
{
    /// <summary>The traffic mode row: 0 Auto (TA/RA, the transponder at Altitude), 1 TA Only, 2 Standby.</summary>
    public const string TrafficModeKey = "C680_FO_TRAFFIC_MODE";
    /// <summary>The weather radar row: 0 Off, 1 Standby, 2 Weather.</summary>
    public const string RadarKey = "C680_FO_WXR";

    /// <summary>The traffic mode's user setting, as the touchscreen's Transponder page sets it.</summary>
    public const string TrafficModeSetting = "trafficOperatingMode";

    public static readonly IReadOnlyList<string> TrafficModes = new[] { "Auto", "TAOnly", "Standby" };
    public static readonly IReadOnlyList<string> RadarModes = new[] { "Off", "Standby", "Weather" };

    /// <summary>The traffic mode row's value for the touchscreen's "Auto", which is TA/RA: the one place it is found.</summary>
    public static readonly int TrafficAutoIndex = IndexOf(TrafficModes, "Auto");

    /// <summary>The radar row's value for <paramref name="mode"/>, one of <see cref="RadarModes"/>.</summary>
    public static int RadarIndex(string mode) => IndexOf(RadarModes, mode);

    private static int IndexOf(IReadOnlyList<string> list, string item)
    {
        for (int i = 0; i < list.Count; i++) if (list[i] == item) return i;
        throw new ArgumentException($"{item} is not one of {string.Join(", ", list)}");
    }

    /// <summary>The MFD panes the radar mode is kept for, one setting each (<c>wxrOperatingMode_1</c> to <c>_4</c>).</summary>
    public const int RadarPanes = 4;

    // Our messages' sender id: any id that is not a display's own, so every display takes them.
    private const int BusId = 1_680_000_001;

    public static bool Handles(string key) => key is TrafficModeKey or RadarKey;

    /// <summary>The settings a row's value stands for; empty for a value out of range or another key.</summary>
    public static IReadOnlyList<(string Name, object Value)> For(string key, double value)
    {
        int i = (int)Math.Round(value);
        switch (key)
        {
            case TrafficModeKey when i >= 0 && i < TrafficModes.Count:
                return new (string, object)[] { (TrafficModeSetting, TrafficModes[i]) };
            // Off is the radar inactive; any other mode is the radar active with every pane in that mode.
            case RadarKey when i >= 0 && i < RadarModes.Count && RadarModes[i] == "Off":
                return new (string, object)[] { ("wxrActive", false) };
            case RadarKey when i >= 0 && i < RadarModes.Count:
                return new (string, object)[] { ("wxrActive", true) }
                    .Concat(Enumerable.Range(1, RadarPanes).Select(p => ($"wxrOperatingMode_{p}", (object)RadarModes[i])))
                    .ToArray();
            default:
                return Array.Empty<(string, object)>();
        }
    }

    /// <summary>How long a send queued behind the view's listener may take to go out before it counts as not sent.</summary>
    public const int QueuedWaitMs = 3000, QueuedPollMs = 250;

    /// <summary>Asks the view whether its queued sends have gone out: "sent" once its listener is ready and the queue is empty.</summary>
    public const string DrainedScript =
        "(function(){var w=window;return w.__MSFSBA_C680_BUS_READY&&!(w.__MSFSBA_C680_BUS_Q&&w.__MSFSBA_C680_BUS_Q.length)?'sent':'queued';})()";

    private static string Word(string? answer) => (answer ?? "").Trim().Trim('"');

    /// <summary>
    /// Sends <paramref name="script"/> (<see cref="Script"/>) through <paramref name="invoke"/> and says whether it went out:
    /// true for "sent", or for "queued" once <see cref="DrainedScript"/> says the queue went out within
    /// <see cref="QueuedWaitMs"/>; false for no answer (the view not connected) or a queue that never went out. Pure but for
    /// its arguments.
    /// </summary>
    public static async Task<bool> SendAndConfirmAsync(Func<string, Task<string>> invoke, string script, Func<int, Task> delay)
    {
        string answer = Word(await invoke(script));
        if (answer == "sent") return true;
        if (answer != "queued") return false;
        for (int waited = 0; waited < QueuedWaitMs; waited += QueuedPollMs)
        {
            await delay(QueuedPollMs);
            if (Word(await invoke(DrainedScript)) == "sent") return true;
        }
        return false;
    }

    /// <summary>
    /// The script that sets <paramref name="settings"/> on the avionics' own setting objects and answers "sent" when they
    /// read back so, else "refused". Where the view lacks them it sends them on the bus, stamped with
    /// <paramref name="syncTimeMs"/>: the listener it opens in the view is kept for the next send, a send made before it
    /// is ready waits for it, and it answers "sent" or "queued".
    /// </summary>
    public static string Script(IReadOnlyList<(string Name, object Value)> settings, long syncTimeMs)
    {
        string data = JsonSerializer.Serialize(settings.Select(s => new Dictionary<string, object>
        {
            ["topic"] = "usersetting_sync_" + s.Name,
            ["data"] = new Dictionary<string, object> { ["value"] = s.Value, ["syncTime"] = syncTimeMs },
            ["isCached"] = true,
        }));
        string values = JsonSerializer.Serialize(settings.ToDictionary(s => s.Name, s => s.Value));
        return "(function(){var w=window;var d=" + data + ";"
            // The avionics' own setting objects first, read back; the bus message only where the view has none of them.
            + "var v=" + values + ",e=document.querySelector('wtg3000-mfd'),i=e&&(e.fsInstrument||e.instrument),own={};"
            + "[function(){return w.wtg3000common.WeatherRadarUserSettings.getMasterManager(i.bus);},function(){return w.garminsdk.TrafficUserSettings.getManager(i.bus);}]"
            + ".forEach(function(m){try{m().getAllSettings().forEach(function(s){own[s.definition.name]=s;});}catch(x){}});"
            + "var n=Object.keys(v);if(n.every(function(k){return own[k];})){n.forEach(function(k){own[k].value=v[k];});"
            + "return n.every(function(k){return own[k].value===v[k];})?'sent':'refused';}"
            + "function send(){w.__MSFSBA_C680_BUS.send('wt.eb.evt',{busId:" + BusId + ",packagedId:Math.floor(Math.random()*1e9),data:d});}"
            + "if(w.__MSFSBA_C680_BUS_READY){send();return 'sent';}"
            + "if(!w.__MSFSBA_C680_BUS){w.__MSFSBA_C680_BUS_Q=[];w.__MSFSBA_C680_BUS=RegisterGenericDataListener(function(){"
            + "w.__MSFSBA_C680_BUS_READY=true;var q=w.__MSFSBA_C680_BUS_Q;w.__MSFSBA_C680_BUS_Q=[];q.forEach(function(f){f();});});}"
            + "w.__MSFSBA_C680_BUS_Q.push(send);return 'queued';})()";
    }
}
