using MSFSBlindAssist.Aircraft.A350;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>Each glareshield panel's rows as live-tested on the A350-900 (package 1.2.7).</summary>
public class A350GlareshieldPanelTests
{
    private static readonly A350ControlMap Map = A350ControlMap.Load();
    private static readonly A350Placement Placement = A350PanelLayout.Place(Map);

    private static IEnumerable<(string Name, A350RowAction Action, string Positions)> Rows(string panel) =>
        Placement.RowsByPanel[panel].Select(r => (r.Name, r.Action,
            string.Join(", ", r.Positions.OrderBy(p => p.Key).Select(p => $"{p.Key}={p.Value}"))));

    /// <summary>These rows, in this order, among the panel's rows (a panel the A380 merges holds several groups' rows).</summary>
    private static void AssertRows(string panel, (string Name, A350RowAction Action, string Positions)[] expected)
    {
        var names = expected.Select(e => e.Name).ToHashSet();
        Assert.Equal(expected, Rows(panel).Where(r => names.Contains(r.Name)));
    }

    /// <summary>These lights, in this order, among the panel's lights.</summary>
    private static void AssertLights(string panel, string[] expected)
    {
        var names = expected.ToHashSet();
        Assert.Equal(expected, Lights(panel).Where(names.Contains));
    }


    private static IEnumerable<string> Lights(string panel) =>
        A350PanelLamps.Resolve(Map, Placement, new[] { "Glareshield" }).Where(l => l.Panel == panel).Select(l => l.Name);

    private const string OffOn = "0=Off, 1=On";
    private const A350RowAction Press = A350RowAction.Press;
    private const A350RowAction Set = A350RowAction.Set;

    /// <summary>Live 2026-10-26 through MSFSBA's path: every button presses (SPD/MACH and HDG-V/S / TRK-FPA swap their
    /// windows' units and flip back on a second press); each knob pushes and pulls, and its value is typed (knots and
    /// Mach, heading and track, 100 and 1000 ft increments, V/S and FPA, and every refusal); AUTOLAND is a light test
    /// the cockpit returns.</summary>
    [Fact]
    public void Fcu()
    {
        AssertRows("FCU", new[]
        {
            ("AP 1", Press, ""), ("AP 2", Press, ""), ("A/THR", Press, ""), ("FD", Set, OffOn), ("LOC", Press, ""),
            ("APPR", Press, ""), ("ALT", Press, ""), ("SPD/MACH", Press, ""), ("HDG-V/S / TRK-FPA", Press, ""),
            ("Metric altitude", Set, "0=Off, 1=On"), ("TRUE/MAG", Set, "0=Magnetic, 1=True"),
            ("Speed knob push", Press, ""), ("Speed knob pull", Press, ""),
            ("Speed", A350RowAction.Typed, ""),
            ("Heading knob push", Press, ""), ("Heading knob pull", Press, ""),
            ("Heading", A350RowAction.Typed, ""),
            ("Altitude knob push", Press, ""), ("Altitude knob pull", Press, ""),
            ("Altitude", A350RowAction.Typed, ""),
            ("V/S knob push", Press, ""), ("V/S knob pull", Press, ""),
            ("VS/FPA", A350RowAction.Typed, ""),
            ("Altitude 100/1000 selector", Press, ""),
            ("FCU display brightness", Set, ""), ("FCU integral lighting", Set, ""),
        });
        AssertLights("FCU", new[] { "AP 1 light", "AP 2 light", "A/THR light", "LOC light", "APPR light", "ALT light" });
    }

    /// <summary>[A350-44] (the owner, 2026-12-21): the FCU and each pilot's own EFIS panel, then the three panels both pilots'
    /// controls sit on, one panel each: the warning lights and chronos, the HUD, the loudspeakers and table lights. From
    /// 2026-10-27 until then each side's had a panel of its own ("never one panel for both pilots"), in the A380's order.</summary>
    [Fact]
    public void The_glareshield_panels_follow_the_first_officers_flows()
    {
        Assert.Equal(new[] { "FCU", "EFIS Captain", "EFIS First Officer", "Warnings", "HUD", "Loudspeakers and Table Lights" },
            Placement.Structure["Glareshield"]);
    }

    /// <summary>The captain's rows, then the first officer's, each named by <paramref name="rows"/> for its side.</summary>
    private static T[] BothPilots<T>(Func<string, T[]> rows) => rows("Captain").Concat(rows("First officer")).ToArray();

    /// <summary>[A350-44]: both pilots' warning keys, HUD controls, loudspeakers and table lights on one panel each, the captain's
    /// rows first, every row named for its pilot. Each HUD's cover, combiner and visor (the Cockpit section's "HUD Unit" panels
    /// until 2026-12-21) follow its side's keys.</summary>
    [Fact]
    public void Warnings_hud_and_loudspeakers_hold_both_pilots_rows_the_captains_first()
    {
        Assert.Equal(BothPilots(side => new[]
        {
            ($"{side} chrono", Press, ""), ($"{side} master caution", Press, ""), ($"{side} master warning", Press, ""),
            ($"{side} autoland", Press, ""), ($"{side} ATC message", Press, ""),
        }), Rows("Warnings"));
        // Each key's lights, the captain's keys' first; then the sidestick priority lights, which no key owns, a pilot at a time.
        Assert.Equal(BothPilots(side => new[]
        {
            $"{side} master caution light", $"{side} master caution lower light",
            // Each MASTER WARN reads its steady warning state, both legends one light (A350PanelLamps.SteadyRules).
            $"{side} master warning light", $"{side} autoland light", $"{side} ATC message light",
        }).Concat(BothPilots(side => new[] { $"{side} priority light", $"{side} priority arrow light" })), Lights("Warnings"));
        Assert.Equal(BothPilots(side => new[]
        {
            ($"{side} HUD brightness", Set, ""), ($"{side} HUD crosswind mode", Set, "0=Norm, 1=X-wind"),
            ($"{side} HUD declutter", Set, OffOn),
            ($"{side} HUD cover", Set, OffOn), ($"{side} HUD combiner", Set, "0=Stowed, 1=Deployed"),
            ($"{side} HUD visor", Set, "0=Shown, 1=Hidden"),
        }), Rows("HUD"));
        Assert.Equal(BothPilots(side => new[] { ($"{side} loudspeaker", Set, ""), ($"{side} sliding table light", Set, "") }),
            Rows("Loudspeakers and Table Lights"));
    }

    /// <summary>The HUD is an option (the EFB tablet's Settings page, <c>INI_IS_HUD</c>): without it the cockpit hides its controls. A
    /// declutter key's input event only animates it; its click code flips the declutter, so the app writes what the
    /// click code writes.</summary>
    [Fact]
    public void Hud_is_an_option_and_its_declutter_is_switched_as_its_click_code_does()
    {
        foreach (var id in new[]
        {
            "AIRLINER_FCU_HUD_BRIGHTNESS_LEFT", "AIRLINER_FCU_HUD_BRIGHTNESS_RIGHT", "AIRLINER_FCU_HUD_XWIND_LEFT",
            "AIRLINER_FCU_HUD_XWIND_RIGHT", "INSTRUMENT_FCU_HUD_DECLUTTER_LEFT_IE_ID", "INSTRUMENT_FCU_HUD_DECLUTTER_RIGHT_IE_ID",
            "AIRLINER_HUD_LEFT", "AIRLINER_HUD_RIGHT", "AIRLINER_HUD_HANDLE_LEFT", "AIRLINER_HUD_HANDLE_RIGHT",
        })
            Assert.Equal(("INI_IS_HUD", "HUD"), (A350Options.For(id)!.Var, A350Options.For(id)!.Name));
        var declutter = Map.Controls.Single(c => c.Id == "INSTRUMENT_FCU_HUD_DECLUTTER_LEFT_IE_ID");
        Assert.Equal(new A350Step[]
        {
            new A350CalcStep("0 (>L:INI_FCU_HUD_DECLUTTER_LEFT_ANIM) 2 (>L:INI_FCU_HUD_DECLUTTER_LEFT_TIMER) 1 (>L:INI_FCU_HUD_DECLUTTER_LEFT)"),
        }, A350WritePlan.ForSet(declutter, 1, 0).Steps);
        Assert.Equal(new A350Step[]
        {
            new A350CalcStep("0 (>L:INI_FCU_HUD_DECLUTTER_LEFT_ANIM) 2 (>L:INI_FCU_HUD_DECLUTTER_LEFT_TIMER) 0 (>L:INI_FCU_HUD_DECLUTTER_LEFT)"),
        }, A350WritePlan.ForSet(declutter, 0, 1).Steps);
        Assert.True(A350WritePlan.ForSet(declutter, 1, 1).IsEmpty);
    }

    /// <summary>Live 2026-10-26 through MSFSBA's path: every position of the ND mode and range selectors; baro PUSH
    /// selects STD (XMLVAR_Baro1_Mode 3) and PULL QNH (0); the unit button swaps hPa and inHg; each filter button toggles
    /// its light (WPT, VORD and NDB exclude each other); LS, TAXI and VV on and off. The ZOOM range positions step from
    /// 0.2 to 5 NM (the manual: "from a maximum of 5nm down to a minimum of 0.2nm"; the middle three are inferred).</summary>
    [Fact]
    public void Efis_captain()
    {
        AssertRows("EFIS Captain", new[]
        {
            ("Captain ND mode", Set, "0=Rose LS, 1=Rose VOR, 2=Rose NAV, 3=Arc, 4=Plan"),
            ("Captain ND range", Set, "0=Zoom 0.2 NM, 1=Zoom 0.5 NM, 2=Zoom 1 NM, 3=Zoom 2 NM, 4=Zoom 5 NM, 5=10 NM, 6=20 NM, "
                + "7=40 NM, 8=80 NM, 9=160 NM, 10=320 NM, 11=640 NM"),
            // Each baro knob row says what it does, from iniBuilds' tooltips (PUSH "STD VALUE", PULL "SET QNH"): the A320
            // habit (pull for STD) set nothing in flight, live 2026-10-28.
            ("Captain baro STD (push)", Press, ""), ("Captain baro QNH (pull)", Press, ""),
            ("QNH (in Capt unit)", A350RowAction.Typed, ""),
            ("Captain baro unit", Set, "0=in Hg, 1=hPa"),   // 2.0.0: a two-position selector, 1 hectopascals (measured)
            ("Captain CSTR", Press, ""), ("Captain WPT", Press, ""), ("Captain VORD", Press, ""), ("Captain NDB", Press, ""),
            ("Captain ARPT", Press, ""),
            ("Captain VOR 1", Press, ""), ("Captain WX", Press, ""), ("Captain TERR", Press, ""), ("Captain TRAF", Press, ""),
            ("Captain VOR 2", Press, ""),
            ("Captain LS", Set, OffOn), ("Captain taxi", Set, OffOn), ("Captain VV", Set, OffOn),
        });
        AssertLights("EFIS Captain", new[] { "Captain CSTR light", "Captain WPT light", "Captain VORD light", "Captain NDB light",
            "Captain ARPT light", "Captain VOR 1 light", "Captain WX light", "Captain TERR light", "Captain TRAF light",
            "Captain VOR 2 light" });
    }

    /// <summary>Live 2026-10-26: the first officer's panel, as the captain's (its baro is XMLVAR_Baro2_Mode, unit flag
    /// XMLVAR_Baro_Selector_HPA_2, setting KOHLSMAN SETTING MB:2).</summary>
    [Fact]
    public void Efis_first_officer()
    {
        AssertRows("EFIS First Officer", new[]
        {
            ("First officer ND mode", Set, "0=Rose LS, 1=Rose VOR, 2=Rose NAV, 3=Arc, 4=Plan"),
            ("First officer ND range", Set, "0=Zoom 0.2 NM, 1=Zoom 0.5 NM, 2=Zoom 1 NM, 3=Zoom 2 NM, 4=Zoom 5 NM, 5=10 NM, 6=20 NM, "
                + "7=40 NM, 8=80 NM, 9=160 NM, 10=320 NM, 11=640 NM"),
            ("First officer baro STD (push)", Press, ""), ("First officer baro QNH (pull)", Press, ""),
            ("QNH (in F/O unit)", A350RowAction.Typed, ""),
            ("First officer baro unit", Set, "0=in Hg, 1=hPa"),
            ("First officer CSTR", Press, ""), ("First officer WPT", Press, ""), ("First officer VORD", Press, ""),
            ("First officer NDB", Press, ""), ("First officer ARPT", Press, ""),
            ("First officer VOR 1", Press, ""), ("First officer WX", Press, ""), ("First officer TERR", Press, ""),
            ("First officer TRAF", Press, ""), ("First officer VOR 2", Press, ""),
            ("First officer LS", Set, OffOn), ("First officer taxi", Set, OffOn), ("First officer VV", Set, OffOn),
        });
        AssertLights("EFIS First Officer", new[] { "First officer CSTR light", "First officer WPT light", "First officer VORD light",
            "First officer NDB light", "First officer ARPT light", "First officer VOR 1 light", "First officer WX light",
            "First officer TERR light", "First officer TRAF light", "First officer VOR 2 light" });
    }
}
