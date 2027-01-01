using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.Aircraft.A350;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>
/// The OIS's cover banners heard with its window closed (X6): the OIS shows "Engine covers are still in place." while
/// L:INI_COVERS_ENABLED is set (MSFS 2024) and "Pitot covers are still in place." while A:COVER ON:2 is set on the ground
/// (its decoded bundle, 2026-10-30; 1.2.8's OIS GROUND > COVERS set both live, on 2.0.0 the EFB tablet's ground page sets them). Since
/// the fix wave of 2026-12-20 (owner check 22, "One sentence") they are said only for a flight that LOADS with the covers on: the first
/// look after a load, an aircraft switch or an app start. A cover fitted later says only its state call-out ("Engine and pitot covers:
/// Fitted"); the two banners repeated it. Nothing as they go. One Ctrl+M row.
/// </summary>
public class A350CoverAlertsTests
{
    [Fact]
    public void A_cover_fitted_after_the_first_look_says_nothing_here()
    {
        var alerts = new A350CoverAlerts();
        Assert.Empty(alerts.Observe(engines: false, pitot: false, onGround: true));
        Assert.Empty(alerts.Observe(true, true, true));   // the tablet's Covers key: its state call-out says it, once
        Assert.Empty(alerts.Observe(true, true, true));
        Assert.Empty(alerts.Observe(false, false, true));
        Assert.Empty(alerts.Observe(false, true, true));
    }

    [Fact]
    public void A_banner_showing_at_the_first_look_is_said()
    {
        var alerts = new A350CoverAlerts();
        Assert.Equal(new[] { A350CoverAlerts.Engine, A350CoverAlerts.Pitot }, alerts.Observe(true, true, true));
        Assert.Empty(alerts.Observe(true, true, true));
        Assert.Empty(alerts.Observe(false, false, true));
        Assert.Empty(alerts.Observe(true, true, true));   // taken off and fitted again in the same flight
    }

    [Fact]
    public void A_flight_loaded_with_the_covers_on_says_them_again_after_a_reset()
    {
        var alerts = new A350CoverAlerts();
        Assert.Empty(alerts.Observe(false, false, true));
        alerts.Reset();   // a flight load
        Assert.Equal(new[] { A350CoverAlerts.Engine }, alerts.Observe(true, false, true));
        alerts.Reset();
        Assert.Empty(alerts.Observe(false, false, true));   // loaded without them: nothing, and nothing later
        Assert.Empty(alerts.Observe(true, true, true));
    }

    [Fact]
    public void The_pitot_banner_shows_on_the_ground_only()
    {
        var alerts = new A350CoverAlerts();
        Assert.Equal(new[] { A350CoverAlerts.Engine }, alerts.Observe(true, true, onGround: false));
        Assert.Empty(alerts.Observe(true, true, onGround: true));   // landed later: no first look any more
    }

    private long _now = 100_000;
    private readonly SpeechCapture _speech = new();
    private readonly HashSet<string> _muted = new(StringComparer.Ordinal);
    private readonly Dictionary<string, double> _cache = new(StringComparer.Ordinal);

    private IniBuildsA350Definition Def()
    {
        var def = new IniBuildsA350Definition
        {
            Clock = () => _now,
            CanLand = _ => true,
            Send = (_, _) => { },
            ReRead = (_, _) => { },
            Delay = _ => new TaskCompletionSource().Task,
            ReadFresh = (_, _, _) => Task.FromResult<double?>(null),
            Cached = (_, key) => _cache.TryGetValue(key, out var v) ? v : null,
            IsMuted = key => _muted.Contains(key),
            ActiveBatches = _ => new[] { 0 },
        };
        def.Attach(new SimConnectManager(IntPtr.Zero));
        _ = def.GetVariables();
        return def;
    }

    private void Batch(IniBuildsA350Definition def, long ms = 1000)
    {
        _now += ms;
        def.ProcessSimVarUpdate(A350CoverAlerts.EnginesKey, _cache.GetValueOrDefault(A350CoverAlerts.EnginesKey), _speech);
        def.OnContinuousBatchDelivered(0);
    }

    [Fact]
    public void The_definition_says_them_after_the_seed_settles_behind_their_row()
    {
        var def = Def();
        var vars = def.GetVariables();
        Assert.Equal("INI_COVERS_ENABLED", vars[A350CoverAlerts.EnginesKey].Name);
        Assert.Equal(("COVER ON:2", "bool"), (vars[A350CoverAlerts.PitotKey].Name, vars[A350CoverAlerts.PitotKey].Units));
        Assert.Equal(A350CoverAlerts.MuteLabel, Assert.Single(MSFSBlindAssist.Services.MonitorRowBuilder.Build(vars),
            r => r.Key == A350CoverAlerts.EnginesKey).Label);
        Assert.True(vars[A350CoverAlerts.PitotKey].ExcludeFromMonitorManager);

        _cache[A350CoverAlerts.EnginesKey] = 1;
        _cache[A350CoverAlerts.PitotKey] = 1;
        _cache["SIM_ON_GROUND"] = 1;
        Batch(def);   // the seed still settling: nothing yet
        Assert.Empty(_speech.All);
        Batch(def, MSFSBlindAssist.Aircraft.MD11.Md11SeedGate.CeilingMs);
        Assert.Equal(new[] { A350CoverAlerts.Engine, A350CoverAlerts.Pitot }, _speech.All);
    }

    // Owner check 22 (2026-12-20): one press of the tablet's Covers key said "Engine and pitot covers: Fitted", then both banners.
    [Fact]
    public void The_definition_says_nothing_of_its_own_for_covers_fitted_after_the_load()
    {
        var def = Def();
        _cache[A350CoverAlerts.EnginesKey] = 0;
        _cache[A350CoverAlerts.PitotKey] = 0;
        _cache["SIM_ON_GROUND"] = 1;
        Batch(def);
        Batch(def, MSFSBlindAssist.Aircraft.MD11.Md11SeedGate.CeilingMs);
        _cache[A350CoverAlerts.EnginesKey] = 1;
        _cache[A350CoverAlerts.PitotKey] = 1;
        Batch(def);
        Batch(def);
        Assert.Empty(_speech.All);
    }

    [Fact]
    public void A_flight_loaded_with_the_covers_on_says_them_once_its_seed_settles()
    {
        var def = Def();
        _cache[A350CoverAlerts.EnginesKey] = 0;
        _cache["SIM_ON_GROUND"] = 1;
        Batch(def);
        Batch(def, MSFSBlindAssist.Aircraft.MD11.Md11SeedGate.CeilingMs);
        def.OnSimContextReset();   // a flight load: the new flight has the covers on
        _cache[A350CoverAlerts.EnginesKey] = 1;
        _cache[A350CoverAlerts.PitotKey] = 1;
        Batch(def);
        Assert.Empty(_speech.All);   // its seed still settling
        Batch(def, MSFSBlindAssist.Aircraft.MD11.Md11SeedGate.CeilingMs);
        Batch(def);
        Assert.Equal(new[] { A350CoverAlerts.Engine, A350CoverAlerts.Pitot }, _speech.All);
    }

    [Fact]
    public void A_muted_row_says_nothing()
    {
        _muted.Add(A350CoverAlerts.EnginesKey);
        var def = Def();
        _cache[A350CoverAlerts.EnginesKey] = 1;
        _cache["SIM_ON_GROUND"] = 1;
        Batch(def);
        Batch(def, MSFSBlindAssist.Aircraft.MD11.Md11SeedGate.CeilingMs);
        Assert.Empty(_speech.All);
    }
}
