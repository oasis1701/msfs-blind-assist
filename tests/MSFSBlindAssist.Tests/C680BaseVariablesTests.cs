using System.Globalization;
using MSFSBlindAssist.Aircraft.Citation680;
using MSFSBlindAssist.SimConnect;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// The Sovereign+ builds on the shared base variables ([C680-22]). It used to be the one aircraft that skipped
/// <c>GetBaseVariables()</c>, so trimming was silent and every shared feature reading the ground state, ground
/// speed, altitude, g, touchdown rate, glideslope or attitude was dead on it. Run under de-DE: a comma-decimal
/// PC must still hear "0.3" (CORE-21).
/// </summary>
public sealed class C680BaseVariablesTests : IDisposable
{
    private readonly CultureInfo _previousCulture = CultureInfo.CurrentCulture;

    public C680BaseVariablesTests() => CultureInfo.CurrentCulture = new CultureInfo("de-DE");

    public void Dispose() => CultureInfo.CurrentCulture = _previousCulture;

    /// <summary>Reaches the base class's protected members: its base variables and the trim toggle.</summary>
    private sealed class Probe : SkywardC680Definition
    {
        public Dictionary<string, SimVarDefinition> BaseVariables() => GetBaseVariables();
        public bool TrimAnnouncements { set => _trimAnnouncementsEnabled = value; }
    }

    private const string TrimKey = "MON_ElevatorTrim";

    private static List<string> Feed(SkywardC680Definition def, params double[] degrees)
    {
        var speech = new SpeechCapture();
        foreach (double d in degrees) def.ProcessSimVarUpdate(TrimKey, d, speech);
        return speech.All;
    }

    [Fact]
    public void Every_base_variable_is_registered_as_the_base_defines_it()
    {
        var probe = new Probe();
        var vars = probe.GetVariables();
        foreach (var (key, def) in probe.BaseVariables())
        {
            Assert.True(vars.ContainsKey(key), $"base variable {key} missing on the C680");
            Assert.Equal(def.Name, vars[key].Name);
            Assert.Equal(def.UpdateFrequency, vars[key].UpdateFrequency);
            Assert.Equal(def.IsAnnounced, vars[key].IsAnnounced);
        }
    }

    [Fact]
    public void No_base_simvar_is_batched_twice()
    {
        var probe = new Probe();
        var batchedBaseNames = probe.BaseVariables().Values
            .Where(d => d.UpdateFrequency == UpdateFrequency.Continuous && !d.ExcludeFromBatch)
            .Select(d => d.Name).ToHashSet(StringComparer.Ordinal);
        var twice = probe.GetVariables()
            .Where(kv => kv.Value.UpdateFrequency == UpdateFrequency.Continuous && !kv.Value.ExcludeFromBatch
                         && batchedBaseNames.Contains(kv.Value.Name))
            .GroupBy(kv => kv.Value.Name)
            .Where(g => g.Count() > 1)
            .Select(g => $"{g.Key}: {string.Join(", ", g.Select(kv => kv.Key))}")
            .ToList();
        Assert.True(twice.Count == 0, "Batched twice (VAR-7): " + string.Join("; ", twice));
    }

    [Fact]
    public void The_gear_panel_ground_row_is_the_base_ground_state()
    {
        var def = new SkywardC680Definition();
        Assert.Contains("SIM_ON_GROUND", def.GetPanelDisplayVariables()["Landing Gear"]);
        Assert.False(def.GetVariables().ContainsKey("C680_ON_GROUND"));
    }

    [Fact]
    public void Trimming_is_spoken_in_tenths_of_a_degree_after_a_silent_baseline()
    {
        // 0.345 degrees read "-0.3" on the EIS STAB readout, which shows nose up as minus: said with its NU side ([C680-49]).
        Assert.Equal(new[] { "Trim 0.3 nose up" }, Feed(new SkywardC680Definition(), 0.0, 0.345));
        Assert.Equal(new[] { "Trim 1.2 nose down" }, Feed(new SkywardC680Definition(), 0.0, -1.2));
        Assert.Equal(new[] { "Trim 0.0" }, Feed(new SkywardC680Definition(), 1.0, 0.04));
    }

    [Fact]
    public void Jitter_inside_a_step_is_silent()
        => Assert.Empty(Feed(new SkywardC680Definition(), 2.45, 2.46, 2.44, 2.47, 2.43));

    [Fact]
    public void The_trim_toggle_silences_the_call_out()
    {
        var probe = new Probe { TrimAnnouncements = false };
        Assert.Empty(Feed(probe, 0.0, 1.0, 2.0));
    }

    [Fact]
    public void A_typed_trim_is_confirmed_once_and_its_arrival_is_not_spoken_again()
    {
        var def = new SkywardC680Definition();
        Assert.Empty(Feed(def, 0.0));   // baseline
        Assert.Equal("Pitch trim set to 0.3 nose up", def.NoteTypedPitchTrim(0.3));
        // The old trim, the way there and the arrival: all the pilot's own, already confirmed.
        Assert.Empty(Feed(def, 0.0, 0.2, 0.3));
        // A later move is news again.
        Assert.Equal(new[] { "Trim 1.0 nose up" }, Feed(def, 1.0));
    }

    [Fact]
    public void A_typed_trim_is_confirmed_with_trim_announcements_off()
    {
        var probe = new Probe { TrimAnnouncements = false };
        Assert.Equal("Pitch trim set to 2.1 nose up", probe.NoteTypedPitchTrim(2.1));
    }

    [Theory]
    [InlineData(-30, "Pitch trim set to 1.2 nose down")]
    [InlineData(150, "Pitch trim set to 6.9 nose up")]
    [InlineData(0.86, "Pitch trim set to 0.9 nose up")]
    [InlineData(0, "Pitch trim set to 0.0")]
    public void A_typed_trim_says_what_was_sent_clamped_to_the_stops(double typed, string expected)
        => Assert.Equal(expected, new SkywardC680Definition().NoteTypedPitchTrim(typed));

    // ---- The takeoff band, said on the ground as the EIS gauge paints it green ([C680-49])

    [Theory]
    [InlineData(3.4, true, "Pitch trim set to 3.4 nose up, takeoff band")]
    [InlineData(2.0, true, "Pitch trim set to 2.0 nose up, takeoff band")]
    [InlineData(5.1, true, "Pitch trim set to 5.1 nose up, takeoff band")]
    [InlineData(1.9, true, "Pitch trim set to 1.9 nose up")]
    [InlineData(5.2, true, "Pitch trim set to 5.2 nose up")]
    [InlineData(3.4, false, "Pitch trim set to 3.4 nose up")]   // airborne: no band
    public void A_typed_trim_on_the_ground_says_the_takeoff_band(double typed, bool onGround, string expected)
    {
        var def = new SkywardC680Definition();
        def.SetLiveForTest("SIM_ON_GROUND", onGround ? 1 : 0);
        Assert.Equal(expected, def.NoteTypedPitchTrim(typed));
    }

    [Fact]
    public void The_trim_call_out_says_the_takeoff_band_on_the_ground()
    {
        var def = new SkywardC680Definition();
        def.SetLiveForTest("SIM_ON_GROUND", 1);
        Assert.Equal(new[] { "Trim 1.0 nose up", "Trim 3.5 nose up, takeoff band" }, Feed(def, 0.0, 1.0, 3.5));
    }

    [Theory]
    [InlineData("MON_ElevatorTrim", 3.46, true, "3.5 nose up, takeoff band")]
    [InlineData("MON_ElevatorTrim", -0.04, true, "0.0")]
    [InlineData("C680_TRIM_AIL", -0.1000000047, true, "-0.1, takeoff band")]
    [InlineData("C680_TRIM_AIL", 29.8, true, "29.8, takeoff band")]
    [InlineData("C680_TRIM_AIL", -30, true, "-30.0")]
    [InlineData("C680_TRIM_RUD", 32.9, true, "32.9, takeoff band")]
    [InlineData("C680_TRIM_RUD", -33, true, "-33.0")]
    [InlineData("C680_TRIM_RUD", 2.04, false, "2.0")]
    public void The_trim_rows_and_their_settles_read_as_the_gauge(string key, double value, bool onGround, string expected)
    {
        var def = new SkywardC680Definition();
        def.SetLiveForTest("SIM_ON_GROUND", onGround ? 1 : 0);
        Assert.True(def.TryGetDisplayOverride(key, value, out var shown));
        Assert.Equal(expected, shown);
        Assert.Equal(expected, def.SettledText(key, value));
    }

    [Fact]
    public void The_visual_guidance_heights_are_the_bizjets_own()
    {
        // The datum is 3 ft above the ground parked and ~4.5 ft above the wheels in the flare; the ILS crosses at 50 ft.
        var profile = new SkywardC680Definition().GetVisualGuidanceProfile();
        Assert.Equal(4.5, profile.FlareAltitudeBiasFt);
        Assert.Equal(50.0, profile.GlideslopeAltitudeBiasFt);
        Assert.Equal(110.0, profile.ReferenceVrefKnots);
    }

    [Fact]
    public void The_pitch_trim_row_is_the_base_trim_read_out_in_degrees()
    {
        var def = new SkywardC680Definition();
        Assert.Contains("MON_ElevatorTrim", def.GetPanelDisplayVariables()["Pitch Trim and Rudder Bias"]);
        Assert.Equal("Pitch Trim", def.GetVariables()["MON_ElevatorTrim"].DisplayName);
        Assert.False(def.GetVariables().ContainsKey("C680_TRIM_PITCH"));
        Assert.Equal("MON_ElevatorTrim", def.GetVariables()["C680_TRIM_PITCH_SET"].CurrentValueSourceKey);
        Assert.Equal("degrees", def.GetVariables()["C680_TRIM_PITCH_SET"].Units);
    }

    [Fact]
    public void The_ground_state_speaks_on_the_generic_path_and_altitude_never_does()
    {
        var def = new SkywardC680Definition();
        var speech = new SpeechCapture();
        Assert.False(def.ProcessSimVarUpdate("SIM_ON_GROUND", 0, speech));   // MainForm speaks "Airborne"
        Assert.True(def.ProcessSimVarUpdate("INDICATED_ALTITUDE", 5234, speech));
        Assert.Empty(speech.All);
    }
}
