using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Aircraft.Citation680;

/// <summary>
/// What the First Officer and the universal automation need from the definition: the running simulator (a
/// per-simulator control's own key), the echo mark of a write the First Officer made, and the autopilot hooks.
/// </summary>
public partial class SkywardC680Definition
{
    /// <summary>The simulator the aircraft runs in (Unknown as 2024), for a reader choosing a per-simulator key.</summary>
    public C680Sim RunningSim => Sim;

    /// <summary>
    /// The running simulator's key of a control or status row: the row's own pair in
    /// <see cref="C680ElectricalSources"/> ([C680-18]), the key itself for a row both simulators share.
    /// </summary>
    public string SimKey(string fs2024Key)
    {
        if (Sim != C680Sim.Fs2020) return fs2024Key;
        foreach (var row in C680ElectricalSources.Switches.Concat(C680ElectricalSources.Electrical).Concat(C680ElectricalSources.Apu))
            if (row.Fs2024 == fs2024Key && row.Fs2020 != null) return row.Fs2020;
        return fs2024Key;
    }

    /// <summary>
    /// MainForm's echo mark (<c>SuppressUiEcho</c>), set when the C680 becomes the current aircraft: the First
    /// Officer marks a write with it so the row's change is not spoken beside the step that made it (CORE-7).
    /// </summary>
    public Action<string, double>? UiEchoMark { get; set; }

    /// <summary>"Autopilot (above 400 feet AGL)", the aircraft's own After Takeoff/Climb line (FO-17).</summary>
    public const int AutopilotMinimumEngageHeightFt = 400;

    public override int MinimumAutopilotEngageAltitudeAgl => AutopilotMinimumEngageHeightFt;

    /// <summary>The avionics' own gear speed (Configuration "Vgr"), else the published limit until it has been read. The
    /// shared 250 kt lowered the gear at 222 on the glideslope and drew MAX SPD (KSAF, 2026-12-29).</summary>
    public override double? GearDownMaxIasKts => FlapNumbersNow()?.GearKts ?? C680Speeds.Vlo;

    /// <summary>The AP button's own write ([C680-1]): on only, never a toggle.</summary>
    public override void EngageAutopilot(SimConnectManager simConnect) => RunCommands("C680_AP_MASTER", 1, simConnect);

    /// <summary>AUTOPILOT MASTER from the cache; null until it has been delivered (FO-18).</summary>
    public override bool? IsAutopilotEngaged(SimConnectManager simConnect)
        => simConnect.GetCachedVariableValue("C680_AP_MASTER") is { } v ? v >= 0.5 : null;

    /// <summary>
    /// The touchscreen items the First Officer sets without the touchscreen: write-only rows on no panel, so the pilot's
    /// own page is never pressed or moved. NAV lights and the transponder mode are sim writes (<see cref="C680Commands"/>);
    /// the traffic mode and the radar are avionics settings sent over the MFD view (<see cref="C680AvionicsSettings"/>).
    /// </summary>
    public static readonly IReadOnlyList<string> FirstOfficerWriteKeys = new[]
    {
        "C680_FO_NAV_LIGHTS", "C680_FO_XPDR_MODE", C680AvionicsSettings.TrafficModeKey, C680AvionicsSettings.RadarKey,
    };

    private static Dictionary<string, SimVarDefinition> BuildFirstOfficerVariables()
    {
        var v = new Dictionary<string, SimVarDefinition>();
        // readBack: the row that reads the write back (CurrentValueSourceKey), kept quiet for the First Officer's write.
        void WriteOnly(string key, string display, string readBack = "") => v[key] = new SimVarDefinition
        {
            Name = key, DisplayName = display, Type = SimVarType.LVar, Units = "number",
            UpdateFrequency = UpdateFrequency.Never, IsAnnounced = false, CurrentValueSourceKey = readBack,
        };
        WriteOnly("C680_FO_NAV_LIGHTS", "Navigation Lights (First Officer)");
        WriteOnly("C680_FO_XPDR_MODE", "Transponder Mode (First Officer)", readBack: "C680_XPDR_STATE");
        WriteOnly(C680AvionicsSettings.TrafficModeKey, "Traffic Mode (First Officer)");
        WriteOnly(C680AvionicsSettings.RadarKey, "Weather Radar (First Officer)");
        return v;
    }

    /// <summary>
    /// The row that reads a write back, as the definition declares it (<see cref="SimVarDefinition.CurrentValueSourceKey"/>:
    /// a typed field's current value, a First Officer write's own row), for the running simulator; null for none.
    /// </summary>
    internal string? ReadBackRowOf(string writeKey)
        => GetVariables().TryGetValue(writeKey, out var def) && def.CurrentValueSourceKey is { Length: > 0 } row
           && GetVariables().ContainsKey(row) ? SimKey(row) : null;

    /// <summary>
    /// A First Officer write is said once, by the step (CORE-7): the row that reads it back stays quiet for it, as the
    /// typed pitch trim's call-out does (<see cref="NoteTypedPitchTrim"/>). A settled reading (a trim, the squawk) is
    /// marked said now and again once the grace has run, since its travel can outlast one grace; any other announced row
    /// (the transponder mode) is marked in MainForm's echo window with the value written. Returns the row, null for none.
    /// </summary>
    public string? NoteFirstOfficerWrite(string writeKey, double value)
    {
        if (ReadBackRowOf(writeKey) is not { } row) return null;
        if (SettledReadouts.ContainsKey(row))
        {
            MarkSpokenByUs(row);
            After(OwnWriteGraceMs, () => MarkSpokenByUs(row));
        }
        else UiEchoMark?.Invoke(row, value);
        return row;
    }

    // A First Officer write: sent and nothing said, the step's narration is the one voice (FOC-1). An avionics setting
    // goes out over the MFD view, which answers later: the send is kept for AvionicsSendResultAsync, so the First
    // Officer's step reports what the view did, never a quiet success.
    private bool HandleFirstOfficerWrite(string varKey, double value, SimConnectManager simConnect)
    {
        if (C680AvionicsSettings.Handles(varKey))
        {
            var settings = C680AvionicsSettings.For(varKey, value);
            if (settings.Count == 0) return false;
            string script = C680AvionicsSettings.Script(settings, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            Interlocked.Exchange(ref _avionicsSend, SendAvionicsSettingsAsync(varKey, script));
            return true;
        }
        return RunCommands(varKey, value, simConnect).Count > 0;
    }

    private Task<bool>? _avionicsSend;

    /// <summary>
    /// Whether the last avionics setting the First Officer wrote (<see cref="C680AvionicsSettings"/>) went out on the
    /// bus, awaited; false when none is pending. Taken once: a second call finds none.
    /// </summary>
    internal Task<bool> AvionicsSendResultAsync() => Interlocked.Exchange(ref _avionicsSend, null) ?? Task.FromResult(false);

    private async Task<bool> SendAvionicsSettingsAsync(string varKey, string script)
    {
        bool sent = await C680AvionicsSettings.SendAndConfirmAsync(MfdClient.InvokeAsync, script, ms => Task.Delay(ms));
        if (!sent)
            Utils.Logging.Log.Warn("C680", $"{varKey}: the MFD view did not take the avionics setting (not connected, or its bus listener not ready)");
        return sent;
    }

    // ==================================================================================
    // What the First Officer's read-backs and tests read beside the SimConnect rows
    // ==================================================================================

    /// <summary>
    /// The CAS messages the pilot's PFD shows now, as the CAS monitor reads them; null while it does not read (no power,
    /// not connected, not yet baselined): an unread CAS is never taken for an empty one.
    /// </summary>
    public IReadOnlyList<string>? CasTextsNow
        => _casMonitor is { IsReading: true } m ? m.Current.Select(c => c.text).ToList() : null;

    /// <summary>How old a cached avionics bus value may be before a read asks for a fresh one.</summary>
    internal const int BusRefreshMs = 1000;

    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> _busValues = new(StringComparer.Ordinal);
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, byte> _busTopics = new(StringComparer.Ordinal);
    private long _busReadAt = long.MinValue / 2;
    private int _busReading;

    /// <summary>
    /// A value cached on the MFD's avionics event bus (a Working Title user setting such as the traffic mode, or a
    /// vendor test result), as text; null until read. The read is asynchronous over the one MFD socket ([C680-4]):
    /// asking names the topic, and the value arrives with the next read, about a second later. Measured 2026-12-16:
    /// these live on the bus only, in no L:var.
    /// </summary>
    public string? AvionicsBusValue(string topic)
    {
        _busTopics.TryAdd(topic, 0);
        long now = Environment.TickCount64;
        // Only while the aircraft is current (Start ran): a definition built for a read opens no MFD socket.
        if (_mirrorTarget != null && now - Interlocked.Read(ref _busReadAt) >= BusRefreshMs && Interlocked.Exchange(ref _busReading, 1) == 0)
        {
            Interlocked.Exchange(ref _busReadAt, now);
            _ = RefreshBusAsync();
        }
        return _busValues.TryGetValue(topic, out var v) ? v : null;
    }

    private async Task RefreshBusAsync()
    {
        try
        {
            string topics = string.Join(",", _busTopics.Keys);
            string raw = await MfdClient.InvokeAsync(
                "__MSFSBA_C680_EIS && __MSFSBA_C680_EIS.bus ? __MSFSBA_C680_EIS.bus(" + System.Text.Json.JsonSerializer.Serialize(topics) + ") : ''");
            foreach (var (topic, value) in ParseBusValues(raw)) _busValues[topic] = value;
        }
        catch (Exception ex) { Utils.Logging.Log.Debug("C680", $"avionics bus read: {ex.Message}"); }
        finally { Interlocked.Exchange(ref _busReading, 0); }
    }

    /// <summary>How often the flap schedule's numbers are read again, and how old they may be before they count as unread.</summary>
    internal const int FlapNumbersRefreshMs = 5000, FlapNumbersStaleMs = 30000;

    private sealed record ReadFlapNumbers(C680FlapNumbers Numbers, long At);
    private volatile ReadFlapNumbers? _flapNumbers;
    private long _flapNumbersAskedAt = long.MinValue / 2;
    private int _flapNumbersReading;

    /// <summary>
    /// The aircraft's own flap speeds, limits and V2 ([FOC-11]), read over the one MFD socket ([C680-4]) and refreshed as they
    /// are asked for, so a change on the touchscreen counts at once; null until read, or when the MFD stopped answering.
    /// </summary>
    internal C680FlapNumbers? FlapNumbersNow()
    {
        long now = Environment.TickCount64;
        if (_mirrorTarget != null && now - Interlocked.Read(ref _flapNumbersAskedAt) >= FlapNumbersRefreshMs && Interlocked.Exchange(ref _flapNumbersReading, 1) == 0)
        {
            Interlocked.Exchange(ref _flapNumbersAskedAt, now);
            _ = RefreshFlapNumbersAsync();
        }
        return _flapNumbers is { } read && now - read.At <= FlapNumbersStaleMs ? read.Numbers : null;
    }

    private async Task RefreshFlapNumbersAsync()
    {
        try
        {
            string raw = await MfdClient.InvokeAsync(SpeedsCall);
            if (C680FlapNumbers.From(C680SpeedsReading.Parse(raw), GetVariables()[FlapsKey].ValueDescriptions) is { } numbers)
                _flapNumbers = new ReadFlapNumbers(numbers, Environment.TickCount64);
        }
        catch (Exception ex) { Utils.Logging.Log.Debug("C680", $"flap speeds read: {ex.Message}"); }
        finally { Interlocked.Exchange(ref _flapNumbersReading, 0); }
    }

    /// <summary>The agent's <c>bus()</c> answer as topic and text pairs; none for an error or an empty answer. Pure.</summary>
    internal static IReadOnlyList<(string Topic, string Value)> ParseBusValues(string raw)
    {
        var list = new List<(string, string)>();
        if (string.IsNullOrWhiteSpace(raw)) return list;
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(raw);
            if (!doc.RootElement.TryGetProperty("values", out var values) || values.ValueKind != System.Text.Json.JsonValueKind.Object) return list;
            foreach (var p in values.EnumerateObject())
                if (p.Value.ValueKind == System.Text.Json.JsonValueKind.String) list.Add((p.Name, p.Value.GetString()!));
        }
        catch (System.Text.Json.JsonException) { }
        return list;
    }

    /// <summary>
    /// Runs an agent call on touchscreen <paramref name="gtcIndex"/>: over the touchscreen window's own socket when one
    /// holds that touchscreen, else over a client of its own for <paramref name="work"/>'s length, closed after, so the
    /// view never has two sockets ([C680-4], DBG-9).
    /// </summary>
    public async Task<T> WithTouchscreenAsync<T>(int gtcIndex, Func<Func<string, Task<string>>, Task<T>> work)
    {
        var window = _windows.Values.OfType<Forms.Citation680.C680GtcForm>().FirstOrDefault(f => !f.IsDisposed && f.GtcIndex == gtcIndex);
        if (window != null) return await work(window.InvokeOnViewAsync);
        using var client = new CoherentDisplayClient($"WTG3000_GTC_{gtcIndex}", 1000, "coherent-gtc-agent.js");
        client.Start();
        client.SetActive(false);
        return await work(client.InvokeAsync);
    }
}
