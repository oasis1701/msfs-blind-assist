using System.Text.Json;
using MSFSBlindAssist.Aircraft.A220;
using static MSFSBlindAssist.Aircraft.A220.A220Afdx;
using static MSFSBlindAssist.Aircraft.A220.A220DisplayParsing;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// Pins the FMA composed from the aircraft's autoflight store (A220Fma) against the
/// aircraft's own renderer (PFD/FMA/index.tsx): which fields make which annunciation,
/// what is armed and what is active, and the approach-status downgrade rule.
/// Mode numbers are the aircraft's tables: vertical 0 VS, 2 FLC, 6 PATH, 7 ALT, 8 ALTS,
/// 14 GS; lateral 0 HDG, 4 FMS1, 9 LOC1; autothrottle 2 SPD, 6 LIM.
/// </summary>
public class A220FmaTests
{
    private static string[] Texts(AutoflightBlock af) => A220Fma.Tokens(af).Select(t => $"{t.Text}|{t.Color}").ToArray();

    [Fact]
    public void EarlyDescent_VsActiveWithVpathArmed_IsOneArmedPathToken()
    {
        // The case from the pilot guide: V/S below the path with VNAV on, VPATH armed to recapture.
        var af = new AutoflightBlock
        {
            at_mode = 2, lateral = 4, vertical = 0, vertical_vnav = true,
            vertical_arm_vert = 6, vertical_arm_vert_vnav = true, vertical_arm_hold = 8, vertical_arm_hold_vnav = true
        };
        Assert.Equal(new[] { "SPD|green", "FMS1|green", "VVS|green", "VALTS|white", "VPATH|white" }, Texts(af));
    }

    [Fact]
    public void PathCapture_ArmedTokenTurnsActive_AndIsSpokenAsVPath()
    {
        var armed = new AutoflightBlock { vertical = 0, vertical_vnav = true, vertical_arm_vert = 6, vertical_arm_vert_vnav = true };
        var active = new AutoflightBlock { vertical = 6, vertical_vnav = true };
        var ann = DiffFma(A220Fma.Tokens(armed), A220Fma.Tokens(active));
        Assert.Equal(new[] { "V PATH" }, ann.Queued);

        var arming = DiffFma(A220Fma.Tokens(new AutoflightBlock { vertical = 0 }), A220Fma.Tokens(armed));
        Assert.Equal(new[] { "V VS", "V PATH armed" }, arming.Queued);
    }

    [Fact]
    public void InvalidPath_IsAmber_AndVnavInvalidIsItsOwnToken()
    {
        var af = new AutoflightBlock { vertical = 7, vertical_arm_vert = 6, vertical_arm_vert_vnav = true, vpath_invalid = true, vnav_invalid = true };
        Assert.Equal(new[] { "ALT|green", "VPATH|amber", "VNAV|amber" }, Texts(af));
    }

    [Fact]
    public void Approach_ApprFlagJoinsTheLateralMode_CaptureJoinsTheVertical()
    {
        var af = new AutoflightBlock
        {
            lateral = 9, lateral_appr = true, vertical = 8, vertical_capture = true,
            vertical_arm_appr = 14, approach_status = 3, at_mode = 6, at_mode_armed = 2
        };
        Assert.Equal(new[] { "LIM|amber", "SPD|white", "APPR LOC1|green", "ALTS CAP|green", "GS|white", "LAND 3|green" }, Texts(af));
        Assert.Equal("LAND 3", LatestAsa(A220Fma.Tokens(af)));
    }

    [Fact]
    public void ArmedAutothrottleModeEqualToTheActiveOne_IsNotRepeated()
    {
        Assert.Equal(new[] { "SPD|green" }, Texts(new AutoflightBlock { at_mode = 2, at_mode_armed = 2 }));
        Assert.Empty(A220Fma.Tokens(new AutoflightBlock()));
    }

    [Theory]
    [InlineData(3, 2, 400.0, "NO LAND 3")]
    [InlineData(3, null, 400.0, "NO LAND 3")]
    [InlineData(2, 1, 400.0, "NO AUTOLAND")]
    [InlineData(1, 0, 400.0, "NO APPR 2")]
    [InlineData(0, null, 400.0, "NO APPR 1")]
    [InlineData(2, 3, 400.0, null)]          // an upgrade is not a downgrade
    [InlineData(3, null, 30.0, null)]        // below 50 ft the status falls away on every landing
    [InlineData(null, 2, 400.0, null)]
    public void Degradation_FollowsThePfdRule(int? previous, int? current, double ra, string? expected)
        => Assert.Equal(expected, A220Fma.Degradation(previous, current, ra));

    [Fact]
    public void Degradation_WithNoRadioHeight_SaysNothing()
        => Assert.Null(A220Fma.Degradation(3, 2, null));

    [Theory]
    [InlineData("VPATH", "V PATH")]
    [InlineData("VALTS CAP", "V ALTS CAP")]
    [InlineData("VGP", "V GP")]
    [InlineData("VVS", "V VS")]
    [InlineData("VS", "VS")]          // the mode itself, not a prefix
    [InlineData("VOR1", "VOR1")]
    [InlineData("VNAV", "VNAV")]
    public void Spoken_SeparatesOnlyTheVnavPrefix(string token, string spoken)
        => Assert.Equal(spoken, Spoken(token));

    [Fact]
    public void Rows_SayActiveThenArmed_AndTheVnavTarget()
    {
        var af = new AutoflightBlock
        {
            at_mode = 2, at_master = true, ap_master = true, l_fd = true, lateral = 4, vertical = 0, vertical_vnav = true,
            vertical_arm_vert = 6, vertical_arm_vert_vnav = true, vnav_target_alt_ft = 24000
        };
        var rows = A220Fma.Rows(af);
        Assert.Contains("Autothrottle: SPD", rows);
        Assert.Contains("Lateral: FMS1", rows);
        Assert.Contains("Vertical: VVS, VPATH armed", rows);
        Assert.Contains("Autopilot: engaged, flight director on", rows);
        Assert.Contains("Approach status: none", rows);
        Assert.Contains("VNAV target: altitude 24000 feet", rows);
    }

    // ---- Display windows, against stores captured live on the ground at EGLL (2026-12-06) ----

    private const string Captured = """
    {"af":{"lateral":null,"vertical":null,"at_mode":null,"ap_master":false,"at_master":false,"l_fd":false,"r_fd":false,"approach_status":null},
     "pfdd":{"ra_alt":0,"minimums_mode":null,"minimums":null,"minimums_alert":false,"v1":null,"vr":null,"v2":null,"vref":null,"stall_warn":false},
     "ads":{"altitude":-580,"altitude_m":-177,"altitude_rate":0,"qnh_hpa":1013,"qnh_inhg":29.92,"qnh_std":false,"sat":9,"isa_dev":-7,"airspeed_indicated":1.46,"airspeed_true":1,"airspeed_mach":0.002},
     "irs":{"roll":-0.36,"pitch":0.35,"heading":88.55,"track":null,"latitude":51.46478,"longitude":-0.48588845,"ground_speed":0,"wind_speed":null,"wind_dir":null},
     "fcp":{"spd_sel_ias":80,"spd_in_mach":false,"spd_fms":false,"hdg_sel":179,"alt_sel_ft":null,"alt_in_m":false},
     "lnav":{"source":0,"to":null,"course":null,"ttg":null,"dtg":null},
     "eng":{"eng1_n1":21,"eng1_n1_ref":94.9,"eng1_n2":67.2,"eng1_egt":582,"eng1_fuel_flow":395,"eng1_oil_temp":99,"eng1_oil_temp_color":2,"eng1_oil_press":121,"eng1_oil_press_color":1,"eng1_rev":0,"eng1_start":false,
            "eng2_n1":21,"eng2_n1_ref":94.9,"eng2_n2":67.4,"eng2_egt":580,"eng2_fuel_flow":400,"eng2_oil_temp":98,"eng2_oil_temp_color":2,"eng2_oil_press":107,"eng2_oil_press_color":2,"eng2_rev":0,"thrust_flex":null},
     "fuel":{"metric":true,"total_qty":2740,"total_qty_color":2,"total_used":90,"l_qty":1370,"l_qty_color":2,"l_temp":11,"c_qty":0,"r_qty":1370,"r_temp":10},
     "fc":{"slat_flap":0,"slat_flap_color":3,"pitch_trim":5,"pitch_trim_up":7.4,"pitch_trim_dn":1.1,"rudder_trim":0,"spoiler":0,"pfcc1_off":false},
     "gear":{"nose_icon":2,"left_icon":2,"right_icon":2,"left_outb_tire_press":224,"left_inbd_tire_press":224,"left_outb_brake_temp":0,"left_inbd_brake_temp":0,"nose_l_tire_press":143,"nose_r_tire_press":143},
     "air":{"l_press":42,"r_press":42,"cabin_alt":-600,"cabin_alt_color":2,"cabin_rate":0,"cabin_diff":0,"crew_oxy":1500,"ckpt_temp_act":21,"ckpt_temp_sel":24,"landing_elev":null},
     "hyd":{"hyd1_temp":22,"hyd1_qty":51,"hyd1_press":2950,"hyd1_press_color":2,"hyd3_press":3000,"rat_show":false},
     "doors":{"fwd_pax_armed":true,"fwd_pax":3,"aft_pax":2,"aft_pax_armed":false,"fwd_cargo":1,"l_owee":3},
     "status":{"tat":9,"sat":9,"l_eng_oil_qty":17.9,"apu_rpm":0,"apu_egt":9,"apu_oil_qty":2},
     "ice":{"eng1_cai":0,"eng1_wai":0,"eng2_cai":2,"eng2_wai":0},
     "atc":{"code":2000,"ident":false},
     "radio":{"vhf":{"nav_1":{"active":108000000,"autotune":true,"ident":null},"nav_2":{"active":110300000,"autotune":false,"ident":"ILL"}}}}
    """;

    private static JsonElement Stores(string json = Captured) => JsonDocument.Parse(json).RootElement;

    [Fact]
    public void Pfd_ReadsTheFmaFirst_ThenTheTapes_AndLeavesOutWhatIsNotPosted()
    {
        var rows = A220DisplayRows.Pfd(Stores());
        Assert.Equal("Autothrottle: off", rows[0]);
        Assert.Contains("Speed: 1 knots, selected 80", rows);
        Assert.Contains("Altitude: -580 feet", rows);            // no selected altitude: the selector shows dashes
        Assert.Contains("Vertical speed: level", rows);
        Assert.Contains("Radio height: 0 feet", rows);
        Assert.Contains("Altimeter: 29.92 inches (1013 hPa)", rows);
        Assert.Contains("Heading: 089, selected 179", rows);
        Assert.Contains("Attitude: pitch 0.4 up, wings level", rows);
        Assert.Contains("Navigation source: FMS1", rows);
        Assert.DoesNotContain(rows, r => r.StartsWith("V speeds") || r.StartsWith("Minimums") || r.StartsWith("Warning"));
    }

    [Fact]
    public void Pfd_InMetresMode_LeadsWithMetres_AndStandardAltimeterIsAWord()
    {
        var s = Stores("""{"ads":{"altitude":10000,"altitude_m":3048,"qnh_std":true,"qnh_hpa":1013,"qnh_inhg":29.92},"fcp":{"alt_in_m":true,"alt_sel_m":3000},"pfdd":{"ra_alt":9000,"minimums":200,"minimums_mode":1,"vr":138,"v1":132,"stall_warn":true}}""");
        var rows = A220DisplayRows.Pfd(s);
        Assert.Contains("Altitude: 3048 metres (10000 feet), selected 3000 metres", rows);
        Assert.Contains("Altimeter: standard", rows);
        Assert.Contains("Minimums: radio 200 feet", rows);
        Assert.Contains("V speeds: V1 132, VR 138", rows);
        Assert.Contains("Warning: STALL", rows);
        Assert.DoesNotContain(rows, r => r.StartsWith("Radio height"));   // above 2500 ft it is not shown
    }

    [Fact]
    public void Navigation_SaysNoActiveWaypoint_AndReadsTheRadios()
    {
        var rows = A220DisplayRows.Navigation(Stores());
        Assert.Contains("Source: FMS1", rows);
        Assert.Contains("To: no active waypoint", rows);
        Assert.Contains("Wind: not shown", rows);
        Assert.Contains("NAV 1: 108.00, auto tune", rows);
        Assert.Contains("NAV 2: 110.30 ILL", rows);
        Assert.Contains("Transponder: 2000", rows);
        Assert.Contains("Position: 51.4648 north, 0.4859 west", rows);
    }

    [Fact]
    public void Navigation_ActiveLeg_IsOneRow()
    {
        var rows = A220DisplayRows.Navigation(Stores("""{"lnav":{"source":0,"to":"SANDY","course":101.4,"dtg":23.44,"ttg":3.2},"irs":{"heading":100,"track":102,"ground_speed":440,"wind_speed":35,"wind_dir":270,"wind_head":-30,"wind_cross":12}}"""));
        Assert.Contains("To: SANDY, track 101, 23.4 nautical miles, 3.2 minutes", rows);
        Assert.Contains("Wind: 270 at 35 knots, 30 tailwind, 12 crosswind", rows);
    }

    [Fact]
    public void Engine_LeadsWithTheAlerts_AndMarksAnAmberValue()
    {
        var rows = A220DisplayRows.Engine(Stores(), new[] { "Caution: L GEN OFF" });
        Assert.Equal(new[] { "Alerts: 1", "Caution: L GEN OFF" }, rows.Take(2));
        Assert.Contains("Engine 1: N1 21.0 of 94.9 limit, EGT 582, N2 67.2, fuel flow 395", rows);
        Assert.Contains("Engine 1 oil: pressure 121, amber, temperature 99", rows);
        Assert.Contains("Engine 2 cowl anti-ice: on", rows);
        Assert.Contains("Fuel: 2740 kilograms, left 1370, centre 0, right 1370", rows);
        Assert.Contains("Gear: nose down, left down, right down", rows);
        Assert.Contains("Stabilizer trim: 5.0, takeoff band 1.1 to 7.4", rows);
        Assert.Equal("Alerts: none", A220DisplayRows.Engine(Stores(), Array.Empty<string>())[0]);
    }

    [Fact]
    public void Systems_GroupsUnderHeadings_AndDoorsSayOpenOrClosed()
    {
        var rows = A220DisplayRows.Systems(Stores());
        Assert.Contains("Hydraulics", rows);
        Assert.Contains("System 1: 2950 psi, quantity 51 percent, temperature 22", rows);
        Assert.Contains("Forward passenger: closed, slide armed", rows);
        Assert.Contains("Aft passenger: open, slide disarmed", rows);
        Assert.Contains("Forward cargo: open, amber", rows);
        Assert.Contains("Left overwing exit: closed", rows);
        Assert.Contains("Left main tyres: outboard 224, inboard 224 psi", rows);
        Assert.Contains("Rudder trim: centred", rows);
        Assert.True(rows.IndexOf("Status") < rows.IndexOf("Hydraulics"));
    }

    [Fact]
    public void EveryWindow_WithNoStores_SaysSoOnce()
    {
        var empty = Stores("{}");
        Assert.Equal(new[] { A220DisplayRows.NoData }, A220DisplayRows.Pfd(empty));
        Assert.Equal(new[] { A220DisplayRows.NoData }, A220DisplayRows.Navigation(empty));
        Assert.Equal(new[] { A220DisplayRows.NoData }, A220DisplayRows.Systems(empty));
        Assert.Equal(new[] { "Alerts: none", A220DisplayRows.NoData }, A220DisplayRows.Engine(empty, Array.Empty<string>()));
    }
}
