using MSFSBlindAssist.Aircraft.Citation680;
using MSFSBlindAssist.SimConnect;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// The owner's decision of 2026-12-15: "if a button, a button. if a switch, a switch", and the autopilot buttons "should
/// read their state: armed, on or off. Look at approach for an example." Every latching cockpit push is a panel button
/// (<see cref="C680Pushes"/>) whose press is one push and whose name shows its state; a real switch stays a combo box.
/// </summary>
public class C680PushesTests
{
    private static readonly SkywardC680Definition Def = new();
    private static readonly Dictionary<string, SimVarDefinition> Vars = Def.GetVariables();
    private static bool Speaks(string row) => true;
    private static bool Muted(string row) => false;

    /// <summary>Each converted control, its model node and the push template that node uses (SOV_Logic.xml, package 1.0.7).</summary>
    [Theory]
    [InlineData("C680_AP_MASTER_PUSH", "AUTOPILOT_Push_Autopilot", "ASOBO_AUTOPILOT_Composite_Template")]
    [InlineData("C680_AP_YD_PUSH", "AUTOPILOT_Push_YawDamper1", "ASOBO_AUTOPILOT_Push_YawDamper_Template")]
    [InlineData("C680_AP_FD_L_PUSH", "AUTOPILOT_Push_FlightDirector_1", "ASOBO_AUTOPILOT_Composite_Template")]
    [InlineData("C680_AP_FD_R_PUSH", "AUTOPILOT_Push_FlightDirector_2", "ASOBO_AUTOPILOT_Composite_Template")]
    [InlineData("C680_AP_HDG_PUSH", "AUTOPILOT_Push_Heading", "ASOBO_AUTOPILOT_Composite_Template")]
    [InlineData("C680_AP_NAV_PUSH", "AUTOPILOT_Push_Navigation", "ASOBO_AUTOPILOT_Composite_Template")]
    [InlineData("C680_AP_APR_PUSH", "AUTOPILOT_Push_Approach", "ASOBO_AUTOPILOT_Push_Approach_Template")]
    [InlineData("C680_AP_BC_PUSH", "AUTOPILOT_Push_BackCourse", "ASOBO_AUTOPILOT_Push_BackCourse_Template")]
    [InlineData("C680_AP_ALT_PUSH", "AUTOPILOT_Push_Altitude", "ASOBO_AUTOPILOT_Push_Altitude_Template")]
    [InlineData("C680_AP_VS_PUSH", "AUTOPILOT_Push_VerticalSpeed", "ASOBO_AUTOPILOT_Push_VerticalSpeed_Template")]
    [InlineData("C680_AP_FLC_PUSH", "AUTOPILOT_Push_FlightLevelChange", "ASOBO_AUTOPILOT_Composite_Template")]
    [InlineData("C680_XFR_PUSH", "AUTOPILOT_Push_Transfer1", "SW_SOV_AUTOPILOT_Push_Transfer_Template")]
    [InlineData("C680_CWS_PUSH", "AUTOPILOT_Push_CWS_1", "ASOBO_GT_Push_Button_Held")]
    [InlineData("C680_FIRE_L_PUSH", "SAFETY_Push_Extinguisher_1", "ASOBO_GT_Push_Button_Held")]
    [InlineData("C680_FIRE_R_PUSH", "SAFETY_Push_Extinguisher_2", "ASOBO_GT_Push_Button_Held")]
    [InlineData("C680_SAI_MENU_PUSH", "SAI_Btn_Main_Panel_B_26", "ASOBO_GT_Push_Button_Held")]
    [InlineData("C680_CABIN_INTERNET_PUSH", "ELECTRICAL_Switch_Cabin_Internet", "SW_SOV_ELECTRICAL_Push_Circuit_Template")]
    [InlineData("C680_BATT_L_PUSH", "ELECTRICAL_Switch_Battery_Master_1", "SW_SOV_ELECTRICAL_Push_LVAR_Template")]
    [InlineData("C680_BATT_R_PUSH", "ELECTRICAL_Switch_Battery_Master_2", "SW_SOV_ELECTRICAL_Push_LVAR_Template")]
    [InlineData("C680_AVN_L_PUSH", "ELECTRICAL_Switch_Connection_MAIN_1", "SW_SOV_ELECTRICAL_Push_LVAR_Template")]
    [InlineData("C680_AVN_R_PUSH", "ELECTRICAL_Switch_Connection_MAIN_2", "SW_SOV_ELECTRICAL_Push_LVAR_Template")]
    [InlineData("C680_ELEC_L_PUSH", "ELECTRICAL_Switch_Connection_ELEC_1", "SW_SOV_ELECTRICAL_Push_LVAR_Template")]
    [InlineData("C680_ELEC_R_PUSH", "ELECTRICAL_Switch_Connection_ELEC_2", "SW_SOV_ELECTRICAL_Push_LVAR_Template")]
    [InlineData("C680_TRU_L_PUSH", "ELECTRICAL_Switch_Alternator_4", "SW_SOV_ELECTRICAL_Push_LVAR_Template")]
    [InlineData("C680_TRU_R_PUSH", "ELECTRICAL_Switch_Alternator_5", "SW_SOV_ELECTRICAL_Push_LVAR_Template")]
    [InlineData("C680_INTERIOR_PUSH", "ELECTRICAL_Push_Cabin", "ASOBO_GT_Push_Button_Airliner")]
    [InlineData("C680_APU_BLEED_PUSH", "PRESSURIZATION_Push_Bleed_APU", "SW_SOV_ELECTRICAL_Push_LVAR_Template")]
    [InlineData("C680_MAX_COOL_PUSH", "Bleed_Push_Max_Cool", "ASOBO_GT_Push_Button_Airliner")]
    [InlineData("C680_RUN_L_PUSH", "FUEL_Push_RunStop_1", "SW_SOV_FUEL_Push_RunStop_Template")]
    [InlineData("C680_RUN_R_PUSH", "FUEL_Push_RunStop_2", "SW_SOV_FUEL_Push_RunStop_Template")]
    [InlineData("C680_TR_STOW_L_PUSH", "L_TR_EMER_STOW", "SW_SOV_ELECTRICAL_Push_LVAR_Template")]
    [InlineData("C680_TR_STOW_R_PUSH", "R_TR_EMER_STOW", "SW_SOV_ELECTRICAL_Push_LVAR_Template")]
    [InlineData("C680_PITOT_L_PUSH", "DEICE_Push_Pitot_L", "ASOBO_GT_Push_Button_Airliner")]
    [InlineData("C680_PITOT_R_PUSH", "DEICE_Push_Pitot_R", "ASOBO_GT_Push_Button_Airliner")]
    [InlineData("C680_AI_ENG_L_PUSH", "DEICE_Push_Engine_1", "SW_SOV_ELECTRICAL_Push_LVAR_Template")]
    [InlineData("C680_AI_ENG_R_PUSH", "DEICE_Push_Engine_2", "SW_SOV_ELECTRICAL_Push_LVAR_Template")]
    [InlineData("C680_AI_WING_L_PUSH", "DEICE_Push_Wing_L", "SW_SOV_ELECTRICAL_Push_LVAR_Template")]
    [InlineData("C680_AI_WING_R_PUSH", "DEICE_Push_Wing_R", "SW_SOV_ELECTRICAL_Push_LVAR_Template")]
    [InlineData("C680_WING_XFLOW_PUSH", "DEICE_Push_WING_XFLOW", "ASOBO_GT_Push_Button_Airliner")]
    [InlineData("C680_WS_FAN_PUSH", "DEICE_Push_WS_FAN", "SW_SOV_ELECTRICAL_Push_LVAR_Template")]
    [InlineData("C680_MIC_L_PUSH", "INSTRUMENT_Push_Microphone_1", "ASOBO_GT_Push_Button_Held")]
    [InlineData("C680_MIC_R_PUSH", "INSTRUMENT_Push_Microphone_2", "ASOBO_GT_Push_Button_Held")]
    [InlineData("C680_SEAT_BELTS_PUSH", "LIGHTING_Push_Light_SeatBelt", "SW_SOV_ELECTRICAL_Push_LVAR_Template")]
    [InlineData("C680_PAX_SAFETY_PUSH", "LIGHTING_Push_Light_Safety", "SW_SOV_ELECTRICAL_Push_LVAR_Template")]
    [InlineData("C680_PRESS_MODE_PUSH", "PRESSURIZATION_Push_Pressure_Mode", "SOVEREIGN_Engine_Bleed_Button")]
    [InlineData("C680_PRESS_DUMP_PUSH", "PRESSURIZATION_Push_Dump", "ASOBO_PRESSURIZATION_Push_Dump_Template")]
    [InlineData("C680_BAG_HEAT_PUSH", "Bleed_Push_Bag_Heat", "ASOBO_GT_Push_Button_Airliner")]
    [InlineData("C680_HYD_AUX_PUSH", "HYDRAULICS_Switch_AUX", "SW_SOV_ELECTRICAL_Push_Circuit_Template")]
    [InlineData("C680_BOOST_L_PUSH", "FUEL_Switch_Pump_1", "ASOBO_GT_Push_Button_Airliner")]
    [InlineData("C680_BOOST_R_PUSH", "FUEL_Switch_Pump_2", "ASOBO_GT_Push_Button_Airliner")]
    public void EachConvertedControlIsTheModelsPush(string key, string node, string template)
    {
        var push = C680Pushes.ByKey(key);
        Assert.NotNull(push);
        Assert.Equal((node, template), (push!.VendorNode, push.VendorTemplate));
        Assert.True(Vars[key].RenderAsButton && Vars[key].IsMomentary, $"{key} is not a button");
    }

    [Fact]
    public void EveryPushIsPinnedAbove()
        => Assert.Equal(50, C680Pushes.All.Count);

    /// <summary>Where the package is installed: every node is in the interior model, and its template is a push.</summary>
    [Fact]
    public void TheModelDeclaresEachNodeWithAPushTemplate()
    {
        foreach (string model in ModelFolders())
        {
            string logic = File.ReadAllText(Path.Combine(model, "SOV_Logic.xml"));
            string templates = File.ReadAllText(Path.Combine(model, "SOV_Subtemplates.xml"));
            string gltf = File.ReadAllText(Path.Combine(model, "C680_Int_LOD00.gltf"));
            foreach (var push in C680Pushes.All)
            {
                Assert.Contains($"\"name\":\"{push.VendorNode}\"", gltf);
                Assert.Contains($"<UseTemplate Name=\"{push.VendorTemplate}\"", logic);
                // A push template by name, a push node (the autopilot composite's AUTOPILOT_Push_* nodes), or a template
                // whose interaction is a push (SOVEREIGN_Engine_Bleed_Button).
                bool isPush = push.VendorTemplate.Contains("Push", StringComparison.Ordinal)
                    || push.VendorNode.Contains("_Push_", StringComparison.Ordinal)
                    || TemplateBody(templates, push.VendorTemplate).Contains("<INTERACTION_TYPE>Push</INTERACTION_TYPE>", StringComparison.Ordinal);
                Assert.True(isPush, $"{push.Key}: {push.VendorTemplate} is not a push template");
            }
            // The CVR headset clickspot is a switch template: it stays a combo box.
            Assert.Contains("<UseTemplate Name=\"ASOBO_GT_Switch_Code\">\n\t\t\t<NODE_ID>SW_SOV_CVR_headset_button</NODE_ID>", logic.Replace("\r\n", "\n"));
        }
        Assert.Null(C680Pushes.ByState("C680_CVR_HEADSET"));
    }

    private static string TemplateBody(string xml, string name)
    {
        int at = xml.IndexOf($"<Template Name=\"{name}\">", StringComparison.Ordinal);
        if (at < 0) return "";
        int end = xml.IndexOf("</Template>", at, StringComparison.Ordinal);
        return end < 0 ? xml[at..] : xml[at..end];
    }

    private static IEnumerable<string> ModelFolders()
    {
        string? overridden = Environment.GetEnvironmentVariable("C680_PKG");
        var packages = overridden != null ? new[] { overridden }
            : new[] { "FS2020", "FS2024" }
                .SelectMany(sim => MSFSBlindAssist.Database.MsfsPackagesLocator.TryGetCommunityPaths(sim, out _))
                .Select(community => Path.Combine(community, "skyward-cessna-citation-c680"));
        return packages.Select(p => Path.Combine(p, "SimObjects", "Airplanes", "cessna-citation-c680", "model"))
            .Where(m => File.Exists(Path.Combine(m, "SOV_Logic.xml")) && File.Exists(Path.Combine(m, "C680_Int_LOD00.gltf")))
            .Distinct(StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public void EachPushIsOnAPanelInPlaceOfItsRow()
    {
        var listed = Def.GetPanelControls().Values.SelectMany(k => k).ToHashSet(StringComparer.Ordinal);
        foreach (var push in C680Pushes.All)
        {
            Assert.Contains(push.Key, listed);
            Assert.All(C680Pushes.StateRows(push), row => Assert.DoesNotContain(row, listed));
            Assert.Equal(Vars[push.StateKey].DisplayName, Vars[push.Key].DisplayName);
        }
    }

    [Fact]
    public void NoPanelControlNameSaysButton()
    {
        var named = Def.GetPanelControls().Values.SelectMany(k => k).Distinct().Where(Vars.ContainsKey)
            .Where(k => Vars[k].DisplayName.Split(' ', '(', ')').Contains("Button"))
            .Select(k => $"{k} = {Vars[k].DisplayName}").ToList();
        Assert.True(named.Count == 0, "A control named Button: " + string.Join(", ", named));
    }

    [Fact]
    public void EveryPushSendsOnePushInBothSimulators()
    {
        foreach (var push in C680Pushes.All)
            foreach (var sim in new[] { C680Sim.Fs2020, C680Sim.Fs2024 })
            {
                if (sim == C680Sim.Fs2020 && C680ElectricalSources.LacksFs2020Control(push.Key)) continue;
                Assert.NotEmpty(C680Commands.For(push.Key, 1, sim, k => Vars.TryGetValue(k, out var d) && d.Type == SimVarType.LVar ? d.Name : null));
                Assert.Empty(C680Commands.For(push.Key, 0, sim));   // a release sends nothing
            }
    }

    [Theory]
    [InlineData("C680_BATT_L_PUSH", 1, "On")]
    [InlineData("C680_BATT_L_PUSH", 0, "Off")]
    [InlineData("C680_ELEC_L_PUSH", 0, "Emer")]
    [InlineData("C680_BOOST_R_PUSH", 1, "ON")]
    [InlineData("C680_RUN_L_PUSH", 100, "Run")]      // the mixture lever, in percent
    [InlineData("C680_RUN_L_PUSH", 0, "Stop")]
    [InlineData("C680_AP_MASTER_PUSH", 1, "On")]     // "AP: on"
    [InlineData("C680_AP_YD_PUSH", 0, "Off")]
    [InlineData("C680_AP_HDG_PUSH", 1, "On")]        // the FMA unread: on is on
    [InlineData("C680_FIRE_L_PUSH", 1, "Pushed")]
    public void APushsNameShowsItsRowsState(string key, double value, string state)
    {
        var def = new SkywardC680Definition();
        def.SetLiveForTest(C680Pushes.ByKey(key)!.StateKey, value);
        Assert.True(def.TryDescribeControlState(key, out var text));
        Assert.Equal(state, text);
    }

    [Fact]
    public void RunStopReadsTheRunningSimulatorsRow()
    {
        var def = new SkywardC680Definition();
        def.AttachSimVersion(() => "FS2020");
        def.SetLiveForTest("C680_RUN_L", 100);              // 2020's mixture stays 100 at Stop
        def.SetLiveForTest("C680_RUN_L_FS2020", 0);
        Assert.True(def.TryDescribeControlState("C680_RUN_L_PUSH", out var text));
        Assert.Equal("Stop", text);
        Assert.Equal(("C680_RUN_L_FS2020", 1.0), def.PanelPressEcho("C680_RUN_L_PUSH"));
    }

    [Theory]
    [InlineData("C680_BATT_L_PUSH", "C680_BATT_L", 1, 0)]
    [InlineData("C680_BATT_L_PUSH", "C680_BATT_L", 0, 1)]
    [InlineData("C680_AP_HDG_PUSH", "C680_AP_HDG", 0, 1)]
    [InlineData("C680_RUN_R_PUSH", "C680_RUN_R", 100, 0)]
    [InlineData("C680_RUN_R_PUSH", "C680_RUN_R", 0, 100)]
    public void APressMarksItsRowSoTheReaderIsTheOneVoice(string key, string row, double now, double after)
    {
        var def = new SkywardC680Definition();
        def.SetLiveForTest(row, now);
        Assert.Equal((row, after), def.PanelPressEcho(key));
    }

    [Fact]
    public void APressThatMovesNothingSaysPressed()
    {
        foreach (var push in C680Pushes.All)
        {
            Assert.Equal(push.StateKey, SkywardC680Definition.PressReadBackOf(push.Key));
            Assert.True(Def.AwaitsStateRow(push.Key, push.StateKey), $"{push.Key} does not wait on its row");
            Assert.Null(Def.PressConfirmation(push.Key, 1, Speaks));                 // the row's wait says it if nothing moves
            Assert.Equal($"{Vars[push.Key].DisplayName} pressed", Def.PressConfirmation(push.Key, 1, Muted));
        }
        // The wait: nothing moved by the deadline, "pressed"; a move is the label's.
        var await_ = new C680PressAwait();
        long press = await_.Await("C680_AP_VS", "VS pressed", before: 0);
        await_.Delivered("C680_AP_VS", 0.0);
        Assert.Equal("VS pressed", await_.Expire("C680_AP_VS", press));
    }

    private static C680FmaReading Fma(string latActive = "", string latArmed = "", string vActive = "", string vArmed = "", string apprArmed = "")
        => new("", "", latActive, latArmed, vActive, vArmed, apprArmed, false);

    [Fact]
    public void TheModeButtonsSayArmedOnOrOff()
    {
        string apr = "C680_AP_APR", hdg = "C680_AP_HDG", flc = "C680_AP_FLC", vnav = C680ModeButtons.VnavStateKey;
        Assert.Equal("LOC, GS armed", C680ModeButtons.Words(apr, 1, Fma("LOC", "", "ALT", "", "GS"), true, "GS"));
        Assert.Equal("Off", C680ModeButtons.Words(apr, 0, Fma("LOC", "", "ALT", "", "GS"), false, ""));
        Assert.Equal("On", C680ModeButtons.Words(apr, 1, null, true, ""));
        Assert.Equal("On", C680ModeButtons.Words(hdg, 1, Fma("HDG", "", "ALT"), false, ""));
        Assert.Equal("Off", C680ModeButtons.Words(hdg, 0, Fma("ROL", "", "ALT"), false, ""));
        Assert.Equal("Armed", C680ModeButtons.Words(flc, 1, Fma("HDG", "", "ALTS", "FLC"), false, ""));
        Assert.Equal("On", C680ModeButtons.Words(flc, 1, Fma("HDG", "", "FLC"), false, ""));
        Assert.Equal("Armed", C680ModeButtons.Words(vnav, 2, Fma("FMS", "", "ALT", "V"), false, ""));
        Assert.Equal("On", C680ModeButtons.Words(vnav, 2, Fma("FMS", "", "VPATH"), false, ""));
        Assert.Equal("Armed", C680ModeButtons.Words(vnav, 2, Fma("FMS", "", "VS"), false, ""));
        Assert.Equal("Off", C680ModeButtons.Words(vnav, 1, Fma("FMS", "", "ALT"), false, ""));
        Assert.Equal("Disabled", C680ModeButtons.Words(vnav, 0, null, false, ""));
        Assert.Equal("ALTS", C680ModeButtons.Words("C680_AP_ALT", 1, Fma("FMS", "", "ALTS"), false, ""));
    }

    /// <summary>The Ctrl+P window's buttons say what the panel's push buttons say.</summary>
    [Fact]
    public void TheAutopilotWindowSaysWhatThePanelSays()
    {
        foreach (var button in C680ModeButtons.AutopilotWindow.Where(b => b.StateRow != null))
        {
            string panelKey = C680Pushes.PanelKey(button.Key);
            foreach (double v in new[] { 0.0, 1.0, 2.0 })
            {
                var def = new SkywardC680Definition();
                def.SetLiveForTest(button.StateRow!, v);
                if (!def.TryDescribeControlState(panelKey, out var panel)) continue;   // no word for the value
                Assert.Equal(panel, def.AutopilotButtonState(button, v));
            }
        }
    }
}
