using MSFSBlindAssist.Aircraft.Citation680;
using MSFSBlindAssist.SimConnect;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// Panel rows the 2026-09-27 audit found reading the wrong variable, or reading a variable
/// that is not a control at all, pinned against the definition.
/// </summary>
public class C680AuditFixTests
{
    private static readonly Dictionary<string, SimVarDefinition> Vars = new SkywardC680Definition().GetVariables();

    [Fact]
    public void TailFloodIsTheVariableThePluginCallsTailFlood()
        => Assert.Equal("SW_SOV_LIGHTS_LOGO", Vars["C680_TAIL_FLOOD"].Name);

    [Theory]
    [InlineData("SW_SOV_LIGHTS_FLOOD_ON")]       // write does not stick; nothing reads it
    [InlineData("SW_SOV_GARMIN_AMBIENT_LIGHT")]  // a computed ambient level, not a switch
    public void DeadOrComputedVariablesAreNotControls(string name)
        => Assert.DoesNotContain(Vars.Values, d => d.Name == name && !d.RenderAsReadOnlyStatus);

    [Fact]
    public void NoSecondRowForTheTailFloodSwitch()
        => Assert.False(Vars.ContainsKey("C680_LOGO"));

    [Theory]
    [InlineData("C680_NAV_LT", "LIGHT NAV")]
    [InlineData("C680_BEACON", "LIGHT BEACON")]
    public void NavAndBeaconAreReadOnlyTheyAreSetOnTheTouchscreen(string key, string simvar)
    {
        Assert.Equal(simvar, Vars[key].Name);
        Assert.True(Vars[key].RenderAsReadOnlyStatus);
    }

    [Fact]
    public void MfdTouchscreenBacklightDrivesBothMfdTouchscreens()
        => Assert.Equal("40 (>L:WTG3000_Gtc_Backlight:2) 40 (>L:WTG3000_Gtc_Backlight:3)",
                        C680Commands.For("C680_KNOB_GTC_MFD", 40, C680Sim.Fs2024).Single().Code);

    [Theory]
    [InlineData("C680_AI_BOOST_L")]
    [InlineData("C680_AI_BOOST_R")]
    public void N1BoostIsAnOnOffFlag(string key)
    {
        Assert.NotNull(Vars[key].ValueDescriptions);
        Assert.Equal("On", Vars[key].ValueDescriptions![1]);
    }

    // ---- Right tilt (Task 5)

    [Fact]
    public void PressureSourceUsesTheModelsEncoding()
        => Assert.Equal(new[] { "EMER", "L", "NORM", "R", "OFF" }, Vars["C680_PRESS_SRC"].ValueDescriptions!.OrderBy(p => p.Key).Select(p => p.Value));

    [Theory]
    [InlineData("C680_BLEED_L")]
    [InlineData("C680_BLEED_R")]
    public void BleedKnobsUseThePluginsWords(string key)
        => Assert.Equal(new[] { "OFF", "LP", "NORM", "HP" }, Vars[key].ValueDescriptions!.OrderBy(p => p.Key).Select(p => p.Value));

    [Fact]
    public void PassengerOxygenUsesTheModelsEncoding()
        => Assert.Equal(new[] { "OFF", "AUTO (NORM)", "ON" }, Vars["C680_PASS_OXY"].ValueDescriptions!.OrderBy(p => p.Key).Select(p => p.Value));

    [Theory]
    [InlineData(0, "0 (>L:Mask_Selector_Position) 0 (>L:Oxy_Flow) 0 (>L:Oxy_Flow_Force)")]
    [InlineData(1, "1 (>L:Mask_Selector_Position) 1 (>L:Oxy_Flow) 0 (>L:Oxy_Flow_Force)")]
    [InlineData(2, "2 (>L:Mask_Selector_Position) 0 (>L:Oxy_Flow) 1 (>L:Oxy_Flow_Force)")]
    public void PassengerOxygenSetsTheFlowAsTheKnobDoes(double position, string code)
        => Assert.Equal(code, C680Commands.For("C680_PASS_OXY", position, C680Sim.Fs2024).Single().Code);

    [Fact]
    public void DumpNeedsItsCoverOpenAsInTheCockpit()
    {
        Assert.Equal("(B:PRESSURIZATION_Dump_Cover) if{ 1 (>B:PRESSURIZATION_Dump_Set) }", C680Commands.For("C680_PRESS_DUMP", 1, C680Sim.Fs2024).Single().Code);
        Assert.Equal("1 (>B:PRESSURIZATION_Dump_Cover_Set)", C680Commands.For("C680_PRESS_DUMP_COVER", 1, C680Sim.Fs2024).Single().Code);
        Assert.Equal("PRESSURIZATION DUMP SWITCH", Vars["C680_PRESS_DUMP"].Name);
        Assert.Equal(C680SwitchMirror.DumpCover, Vars["C680_PRESS_DUMP_COVER"].Name);
    }

    // MSFS 2020: a B: input event does nothing from MobiFlight ([C680-21]), and the DUMP cover is out of reach and
    // hidden, so DUMP sends its template's own conditional K: toggle with no cover check (sweep2020-dump-elt.md, 1).
    [Theory]
    [InlineData(1, "(A:PRESSURIZATION DUMP SWITCH, Bool) 1 != if{ (>K:PRESSURIZATION_PRESSURE_DUMP_SWITCH) }")]
    [InlineData(0, "(A:PRESSURIZATION DUMP SWITCH, Bool) 0 != if{ (>K:PRESSURIZATION_PRESSURE_DUMP_SWITCH) }")]
    public void DumpOnMsfs2020SendsTheTemplatesToggle(double value, string code)
    {
        Assert.Equal(code, C680Commands.For("C680_PRESS_DUMP", value, C680Sim.Fs2020).Single().Code);
        Assert.Equal(code, TestCulture.Run("sv-SE", () => C680Commands.For("C680_PRESS_DUMP", value, C680Sim.Fs2020).Single().Code));
    }

    // MSFS 2020's ELT template (ASOBO_SAFETY_ELT_SubTemplate, ARM_ON): the position's SET_STATE code, then its
    // ON_STATE_CHANGED_EXTERNAL_CODE, which sends K:ELT_ON / K:ELT_OFF (sweep2020-dump-elt.md, 3).
    private const string EltSend = "(L:XMLVAR_ELT_STATE) 2 == (A:ELT ACTIVATED, Bool) s0 != if{ l0 if{ (>K:ELT_OFF) } els{ (>K:ELT_ON) } }";

    [Theory]
    [InlineData(1, "2 (>L:XMLVAR_ELT_STATE) (E:SIMULATION TIME, second) (>L:XMLVAR_ELT_ACTIVATION_TIME) " + EltSend)]
    [InlineData(0, "(E:SIMULATION TIME, second) (L:XMLVAR_ELT_TEST_TIME) - 1 > (A:ELT ACTIVATED, Bool) and " +
                   "if{ 3 (>L:XMLVAR_ELT_STATE) (E:SIMULATION TIME, second) (>L:XMLVAR_ELT_TEST_TIME) } els{ 1 (>L:XMLVAR_ELT_STATE) } " + EltSend)]
    public void EltOnMsfs2020SendsTheTemplatesCode(double value, string code)
    {
        Assert.Equal(code, C680Commands.For("C680_ELT", value, C680Sim.Fs2020).Single().Code);
        Assert.Equal(code, TestCulture.Run("de-DE", () => C680Commands.For("C680_ELT", value, C680Sim.Fs2020).Single().Code));
        Assert.Equal("ELT ACTIVATED", Vars["C680_ELT"].Name);   // the template's GET_STATE, on both simulators
    }

    [Fact]
    public void Msfs2024KeepsTheDumpAndEltInputEvents()
    {
        Assert.Equal("1 (>B:SAFETY_ELT_1_Set)", C680Commands.For("C680_ELT", 1, C680Sim.Fs2024).Single().Code);
        Assert.Contains("(B:PRESSURIZATION_Dump_Cover) if{", C680Commands.For("C680_PRESS_DUMP", 1, C680Sim.Fs2024).Single().Code);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void HydraulicSwitchesNeedTheirCoverOpen(int n)
    {
        Assert.Equal($"(L:HYDRAULICS_Switch_{n}_Cover) 1 == if{{ 1 (>L:SW_SOV_HYDRAULICS_Switch_{n}) }}",
                     C680Commands.For($"C680_HYD_SW_{n}", 1, C680Sim.Fs2024).Single().Code);
        Assert.Equal($"HYDRAULICS_Switch_{n}_Cover", Vars[$"C680_HYD_SW_{n}_COVER"].Name);
    }

    [Theory]
    [InlineData("C680_CKPT_TMP_UP")]
    [InlineData("C680_CKPT_TMP_DN")]
    [InlineData("C680_CABIN_TMP_UP")]
    [InlineData("C680_CABIN_TMP_DN")]
    [InlineData("C680_CABIN_CONTROL")]
    public void DeadTemperatureControlsAreGoneTheTouchscreenOwnsThem(string key)
        => Assert.False(Vars.ContainsKey(key));

    // ---- Glareshield (Task 6)

    [Fact]
    public void XfrIsTheModelsLatch()
        => Assert.Equal("XMLVAR_PushXFR", Vars["C680_XFR"].Name);

    [Theory]
    [InlineData("C680_CRS1_INC", "(>H:AS3000_PFD_1_CRS_INC)")]
    [InlineData("C680_CRS1_DEC", "(>H:AS3000_PFD_1_CRS_DEC)")]
    [InlineData("C680_CRS1_SYNC", "(>H:AS3000_PFD_1_CRS_PUSH)")]
    [InlineData("C680_CRS2_INC", "(>H:AS3000_PFD_2_CRS_INC)")]
    [InlineData("C680_CRS2_SYNC", "(>H:AS3000_PFD_2_CRS_PUSH)")]
    public void CourseKnobsAreTheG3000CourseEvents(string key, string code)
        => Assert.Equal(code, C680Commands.For(key, 1, C680Sim.Fs2024).Single().Code);

    [Theory]
    [InlineData("C680_FIRE_L", "(L:SAFETY_Push_Extinguisher_1_Cover) 1 == if{ 1 (>L:SAFETY_Push_Extinguisher_1) }")]
    [InlineData("C680_FIRE_R", "(L:SAFETY_Push_Extinguisher_2_Cover) 1 == if{ 1 (>L:SAFETY_Push_Extinguisher_2) }")]
    [InlineData("C680_FIRE_APU", "(L:SAFETY_Push_Extinguisher_APU_Cover) 1 == if{ 1 (>L:SAFETY_Push_Extinguisher_APU) }")]
    [InlineData("C680_BAG_FIRE", "(L:SAFETY_Push_Baggage_Fire_Cover) 1 == if{ 1 (>L:SAFETY_Push_Baggage_Fire) }")]
    [InlineData("C680_BAG_BOTTLE", "(L:SAFETY_Push_Sec_Bag_Bottle_Cover) 1 == if{ 1 (>L:SAFETY_Push_Sec_Bag_Bottle) }")]
    [InlineData("C680_BOTTLE_L", "1 (>L:SAFETY_Push_Extinguisher_Arm_1)")]
    public void FireButtonsActOnlyAsTheModelLetsThem(string key, string code)
        => Assert.Equal(code, C680Commands.For(key, 1, C680Sim.Fs2024)[0].Code);

    [Theory]
    [InlineData("C680_FIRE_APU", "0 (>L:SAFETY_Push_Extinguisher_APU)")]
    [InlineData("C680_BAG_FIRE", "0 (>L:SAFETY_Push_Baggage_Fire)")]
    [InlineData("C680_BOTTLE_R", "0 (>L:SAFETY_Push_Extinguisher_Arm_2)")]
    [InlineData("C680_FIRE_L", null)]   // the engine fire buttons latch
    public void HeldFirePushesAreReleased(string key, string? release)
    {
        var commands = C680Commands.For(key, 1, C680Sim.Fs2024);
        if (release == null) { Assert.Single(commands); return; }
        Assert.Equal(new C680Command(release, C680Commands.HeldPushReleaseMs), commands.Last());
    }

    [Theory]
    [InlineData("C680_MASTER_WARN", "MSFSBA_C680_MASTER_WARN")]
    [InlineData("C680_MASTER_CAUT", "MSFSBA_C680_MASTER_CAUT")]
    public void MasterLampsAreActiveAndNotAcknowledged(string key, string lvar)
    {
        Assert.Equal(lvar, Vars[key].Name);
        Assert.Contains($"(A:MASTER {(key.EndsWith("WARN") ? "WARNING" : "CAUTION")} ACTIVE, Bool) (A:MASTER {(key.EndsWith("WARN") ? "WARNING" : "CAUTION")} ACKNOWLEDGED, Bool) ! and (>L:{lvar})", C680SwitchMirror.Code);
    }

    [Fact]
    public void StandbyBaroSetIsTheIndexedKohlsmanSet()
        => Assert.Equal("0 (>A:KOHLSMAN SETTING STD:3, Bool) 3 16208 (>K:2:KOHLSMAN_SET)", C680Commands.For("C680_SAI_BARO_SET", 1013, C680Sim.Fs2024).Single().Code);

    // 2026-12-11: after the transition altitude's STD, a typed standby baro set the value under STD and the standby
    // still read standard. Off STD first, before the set, on both simulators, as Ctrl+B.
    [Fact]
    public void StandbyBaroSetLeavesStandardBeforeItSets()
    {
        foreach (var sim in new[] { C680Sim.Fs2020, C680Sim.Fs2024 })
        {
            string code = C680Commands.For("C680_SAI_BARO_SET", 1011, sim).Single().Code;
            int off = code.IndexOf("0 (>A:KOHLSMAN SETTING STD:3, Bool)", System.StringComparison.Ordinal);
            int set = code.IndexOf("(>K:2:KOHLSMAN_SET)", System.StringComparison.Ordinal);
            Assert.True(off >= 0 && off < set, code);
        }
    }

    [Fact]
    public void StandbyKnobIsTheModelsKnob()
    {
        Assert.Equal("(L:LW_SAI_MOD_MENU_OPEN, Bool) 0 == if{ 3 (>K:KOHLSMAN_INC) } els{ 1 (>L:LW_SAI_MOD_SELECTION) }",
                     C680Commands.For("C680_SAI_KNOB_INC", 1, C680Sim.Fs2024).Single().Code);
        Assert.Equal("(L:LW_SAI_MOD_MENU_OPEN, Bool) 0 == if{ (A:KOHLSMAN SETTING STD:3, Bool) ! (>A:KOHLSMAN SETTING STD:3, Bool) } els{ (L:LW_SAI_MOD_MENU_INDEX, number) 0 == if{ 1 (>L:LW_SAI_MOD_SELECTION_CONFIRM, Bool) } }",
                     C680Commands.For("C680_SAI_KNOB_PUSH", 1, C680Sim.Fs2024).Single().Code);
    }

    [Theory]
    [InlineData("C680_SAI_BL_MODE")]
    [InlineData("C680_SAI_QNH_UNIT")]
    [InlineData("C680_SAI_METER")]
    [InlineData("C680_SAI_TURN")]
    [InlineData("C680_SAI_GS")]
    [InlineData("C680_SAI_LIMITS")]
    public void StandbyEfbSettingsAreNotCockpitControls(string key)
        => Assert.False(Vars.ContainsKey(key));

    // ---- Pedestal (Task 7)

    [Fact]
    public void GearGoesUpOnlyWithTheAntiRetractionSolenoidEnergised()
    {
        Assert.Equal("(L:SW_SOV_SOLENOID_ENERGIZED, Bool) 1 == if{ 0 (>L:SW_SOV_LANDING_GEAR_LEVER, Bool) }", C680Commands.For("C680_GEAR", 0, C680Sim.Fs2024).Single().Code);
        Assert.Equal("1 (>L:SW_SOV_LANDING_GEAR_LEVER, Bool)", C680Commands.For("C680_GEAR", 1, C680Sim.Fs2024).Single().Code);
    }

    [Theory]
    [InlineData(0.0, 0.0, true)]    // up, solenoid dead: the aircraft keeps the handle down
    [InlineData(0.0, 1.0, false)]
    [InlineData(1.0, 0.0, false)]   // down is never refused
    public void GearRefusalIsReportedFromTheSolenoid(double requested, double solenoid, bool refused)
        => Assert.Equal(refused, C680Commands.GearRefusal(requested, solenoid) != null);

    [Fact]
    public void GearRefusalIsSilentUntilTheSolenoidIsKnown()
        => Assert.Null(C680Commands.GearRefusal(0, null));

    [Theory]
    [InlineData("C680_MIC_L", "INSTRUMENT_Push_Microphone_1")]
    [InlineData("C680_MIC_R", "INSTRUMENT_Push_Microphone_2")]
    public void MicButtonsLatchAsInTheModel(string key, string lvar)
    {
        Assert.Equal(lvar, Vars[key].Name);
        Assert.False(Vars[key].IsMomentary);
    }

    [Fact]
    public void Com121TuneIsTheModelsCodeVerbatim()
        => Assert.Equal("(A:COM ACTIVE FREQUENCY:1, Hz) 121500000 != if{ (A:COM ACTIVE FREQUENCY:1, Hz) (>L:SW_SOV_COM_1_Prev, HZ) 121500000 (>K:COM_RADIO_SET_HZ) } els{ (L:SW_SOV_COM_1_Prev, HZ) 0 == if{ 124850000 (>K:COM_RADIO_SET_HZ) } els{ (L:SW_SOV_COM_1_Prev, HZ) (>K:COM_RADIO_SET_HZ) } }",
                        C680Commands.For("C680_COM1_121", 1, C680Sim.Fs2024).Single().Code);

    [Fact]
    public void RudderBiasNeedsItsCoverOpen()
        => Assert.Equal("(L:HANDLING_Push_RudderBias_Cover) 1 == if{ 1 (>L:HANDLING_Push_RudderBias) }", C680Commands.For("C680_RUDDER_BIAS", 1, C680Sim.Fs2024).Single().Code);

    /// <summary>
    /// The vendor's button is inverted: 0 is the bias working (SOV_Logic.xml's "(L:HANDLING_Push_RudderBias) !",
    /// the MFD plugin's rudderBiasNorm), 1 is the bias pushed off. The row reads it so, and a pick writes its own value.
    /// </summary>
    [Theory]
    [InlineData(0, "On")]
    [InlineData(1, "Off")]
    public void RudderBiasReadsZeroAsOn(double value, string word)
    {
        Assert.Equal(word, Vars["C680_RUDDER_BIAS"].ValueDescriptions![value]);
        Assert.Equal($"(L:HANDLING_Push_RudderBias_Cover) 1 == if{{ {value} (>L:HANDLING_Push_RudderBias) }}",
                     C680Commands.For("C680_RUDDER_BIAS", value, C680Sim.Fs2024).Single().Code);
    }

    [Fact]
    public void SecondaryPitchTrimReadsOneAsOn()   // the plugin's secTrimOn is the switch itself, not inverted
        => Assert.Equal("On", Vars["C680_SEC_TRIM"].ValueDescriptions![1]);

    [Fact]
    public void SecondaryPitchTrimNeedsItsCoverOpen()   // SOV_Logic.xml's LEFT_SINGLE_CODE ([C680-28])
    {
        foreach (var sim in new[] { C680Sim.Fs2020, C680Sim.Fs2024 })
            Assert.Equal("(L:HANDLING_Push_ElevatorTrim_Secondary_Cover) 1 == if{ 1 (>L:SW_SOV_HANDLING_Push_ElevatorTrim_Secondary) }",
                         C680Commands.For("C680_SEC_TRIM", 1, sim).Single().Code);
    }

    [Theory]
    // A raw unit away first, then the target: the plugin's trim subject passes on only a change (C680-FINDINGS batch-typed-hotkeys 4).
    [InlineData(2.07, "4914 (>K:ELEVATOR_TRIM_SET) 4915 (>K:ELEVATOR_TRIM_SET)")]   // degrees nose up ([C680-49])
    [InlineData(0, "2 (>K:ELEVATOR_TRIM_SET) 1 (>K:ELEVATOR_TRIM_SET)")]          // the plugin drops a zero ELEVATOR_TRIM_SET
    [InlineData(-50, "-2848 (>K:ELEVATOR_TRIM_SET) -2849 (>K:ELEVATOR_TRIM_SET)")]    // held at the nose-down stop, 1.2 of 6.9 degrees
    public void TypedPitchTrimIsTheSetThePluginPassesThrough(double percent, string code)
        => Assert.Equal(code, C680Commands.For("C680_TRIM_PITCH_SET", percent, C680Sim.Fs2024).Single().Code);

    [Fact]
    public void TypedRudderAndAileronTrimArePercentSets()
    {
        Assert.Equal("-10 (>K:RUDDER_TRIM_SET)", C680Commands.For("C680_TRIM_RUD_SET", -10, C680Sim.Fs2024).Single().Code);
        Assert.Equal("5 (>K:AILERON_TRIM_SET)", C680Commands.For("C680_TRIM_AIL_SET", 5, C680Sim.Fs2024).Single().Code);
    }

    [Fact]
    public void DisplayReversionLampsAreNotButtons()
    {
        Assert.False(Vars.ContainsKey("C680_DISPLAY_REV_L"));
        Assert.False(Vars.ContainsKey("C680_DISPLAY_REV_R"));
    }

    [Fact]
    public void TheBrakeRowIsTheSimsOwnHoldingState()
    {
        Assert.Equal("Parking Brake Holding", Vars["C680_PARK_BRAKE_STATE"].DisplayName);
        Assert.Equal("BRAKE PARKING POSITION", Vars["C680_PARK_BRAKE_STATE"].Name);
    }

    // [C680-23]: the handle only, as the cockpit click, on both simulators; no brake input is ever built for it.
    [Theory]
    [InlineData(C680Sim.Fs2020)]
    [InlineData(C680Sim.Fs2024)]
    public void ParkBrakeWritesTheHandleOnly(C680Sim sim)
    {
        Assert.Equal("SW_SOV_PARKING_BRAKE", Vars["C680_PARK_BRAKE"].Name);
        Assert.Equal(SimVarType.LVar, Vars["C680_PARK_BRAKE"].Type);
        string? LVarOf(string k) => Vars[k].Name;
        Assert.Equal(new[] { new C680Command("1 (>L:SW_SOV_PARKING_BRAKE)") }, C680Commands.For("C680_PARK_BRAKE", 1, sim, LVarOf));
        Assert.Equal(new[] { new C680Command("0 (>L:SW_SOV_PARKING_BRAKE)") }, C680Commands.For("C680_PARK_BRAKE", 0, sim, LVarOf));
    }

    // ---- Readouts (Task 8)

    [Theory]
    [InlineData("C680_FADEC_TGT_L", 0.25, "25.0 percent")]
    [InlineData("C680_FADEC_MAX_R", 0.984, "98.4 percent")]
    public void FadecN1IsAFractionSpokenAsPercent(string key, double raw, string text)
    {
        Assert.True(new SkywardC680Definition().TryGetDisplayOverride(key, raw, out var shown));
        Assert.Equal(text, shown);
    }

    [Theory]
    [InlineData("C680_OXY_L_PSI")]
    [InlineData("C680_OXY_R_PSI")]
    public void OxygenGaugesReadInPsi(string key)
    {
        Assert.Equal("psi", Vars[key].Units);
        Assert.DoesNotContain("raw", Vars[key].DisplayName);
        // Only the batch reads an L:var in its units; an on-request L:var is read as "number" (pascals here).
        Assert.True(ContinuousBatchLayout.RidesBatch(Vars[key]), $"{key} must ride the batch to read psi");
    }

    /// <summary>
    /// The contract the psi row relies on: an individual L:var data definition registers "number" whatever its Units
    /// (SimConnectManager.Setup), so every C680 L:var row read in other units must ride the batch.
    /// </summary>
    [Fact]
    public void EveryLVarReadInItsOwnUnitsRidesTheBatch()
    {
        var offenders = Vars.Where(kv => kv.Value.Type == SimVarType.LVar && kv.Value.UpdateFrequency != UpdateFrequency.Never
                                         && !string.Equals(kv.Value.Units, "number", StringComparison.OrdinalIgnoreCase)
                                         && !ContinuousBatchLayout.RidesBatch(kv.Value))
                            .Select(kv => kv.Key).ToList();
        Assert.Empty(offenders);
    }

    [Theory]
    [InlineData("C680_FUEL_TEMP")]
    [InlineData("C680_BATT_L_A")]
    [InlineData("C680_BATT_R_A")]
    [InlineData("C680_APU_EGT")]
    [InlineData("C680_APU_COMB")]
    [InlineData("C680_BAG_TMP")]
    public void RowsTheAircraftNeverWritesAreGone(string key)
        => Assert.False(Vars.ContainsKey(key));

    // ---- Panel structure (Task 9)

    [Fact]
    public void SectionsAreTheCockpitAreasTheBreakersAndTheSeat()
        => Assert.Equal(new[] { "Overhead", "Glareshield", "Instrument Panel", "Tilt Panels", "Pedestal", "Circuit Breakers", "Cabin and Options" },
                        new SkywardC680Definition().GetPanelStructure().Keys);

    [Theory]
    [InlineData("Ground Equipment")]
    [InlineData("EFB Options")]
    [InlineData("Payload and Fuel Load")]
    [InlineData("Doors and Service Panels")]
    [InlineData("Water and Waste")]
    [InlineData("Pilot Touchscreen")]
    [InlineData("MFD Touchscreen")]
    [InlineData("Displays")]
    public void PanelsTheEfbOrATouchscreenOwnsAreGone(string panel)
        => Assert.DoesNotContain(panel, new SkywardC680Definition().GetPanelStructure().Values.SelectMany(p => p));

    [Fact]
    public void TheBreakersSectionIsOnePanelPerBus()
        => Assert.Equal(C680BreakerBuses.Panels().Select(p => p.Title), new SkywardC680Definition().GetPanelStructure()["Circuit Breakers"]);

    [Theory]
    [InlineData("C680_COM1_ACT")]
    [InlineData("C680_XPDR_CODE")]
    [InlineData("C680_BARO_1")]
    [InlineData("C680_GROSS_WEIGHT")]
    public void VariablesTheHotkeysReadStayRegistered(string key)
        => Assert.True(Vars.ContainsKey(key));

    [Fact]
    public void ThePlanFlagIsTheFmsOwnNeverTheStockGpsFlag()
        => Assert.False(Vars.ContainsKey("C680_FMS_ACTIVE"));
}
