using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using MSFSBlindAssist.Aircraft.Citation680;
using MSFSBlindAssist.FirstOfficer.C680;
using MSFSBlindAssist.FirstOfficer.Models;
using Xunit;

namespace MSFSBlindAssist.Tests.FirstOfficer.C680;

/// <summary>
/// The Citation Sovereign+'s read-back checklists (FOC-8): action-free, unique ids, short (the owner, 2026-12-16: about
/// 45 lines), each read after real flows and never latched by one; the new reads (CAS, altimeters, the traffic mode);
/// and the values spoken with a line, under a comma-decimal culture.
/// </summary>
public class C680FoReadbacksTests
{
    private static readonly SkywardC680Definition Def = new();

    private static List<ChecklistGroup<C680FoActionExecutor, C680FoStateEvaluator>> Readbacks()
        => C680FoTestData.Groups().Where(g => g.Id.EndsWith("_CL", StringComparison.Ordinal)).ToList();

    [Fact]
    public void There_are_eleven_short_readbacks_and_none_has_an_action()
    {
        var cls = Readbacks();
        Assert.Equal(11, cls.Count);
        foreach (var g in cls)
        {
            Assert.InRange(g.Items.Count, 3, 6);   // six: Before Taxi, since the cabin door line moved there (2026-12-17)
            Assert.All(g.Items, i => Assert.Null(i.CheckAction));   // FO-3
        }
        Assert.InRange(cls.Sum(g => g.Items.Count), 40, 50);
    }

    [Fact]
    public void Every_id_is_unique_across_the_profile()
    {
        var groups = C680FoTestData.Groups();
        Assert.Equal(groups.Count, groups.Select(g => g.Id).Distinct().Count());
        var items = groups.SelectMany(g => g.Items).Select(i => i.Id).ToList();
        Assert.Equal(items.Count, items.Distinct().Count());
    }

    [Fact]
    public void Every_flow_but_climb_has_a_readback_after_it_and_each_readback_names_real_flows()
    {
        var flows = C680FoTestData.Flows();
        var ids = flows.Select(f => f.Id).ToHashSet();
        Assert.All(C680FoReadbacks.All, cl => Assert.All(cl.AfterFlows, f => Assert.Contains(f, ids)));
        foreach (var flow in flows.Where(f => f.Id != C680FoProcedures.Climb))
            Assert.Contains(C680FoReadbacks.All, cl => cl.AfterFlows.Contains(flow.Id));
        Assert.DoesNotContain(C680FoReadbacks.All, cl => cl.AfterFlows.Contains(C680FoProcedures.Climb));
    }

    [Fact]
    public void A_readback_follows_the_action_group_of_the_last_flow_it_is_read_after()
    {
        var order = C680FoTestData.Groups().Select(g => g.Id).ToList();
        foreach (var cl in C680FoReadbacks.All)
        {
            int i = order.IndexOf(cl.Id) - 1;
            while (order[i].EndsWith("_CL", StringComparison.Ordinal)) i--;
            Assert.Equal(cl.AfterFlows[^1], order[i]);
        }
    }

    [Fact]
    public void A_flow_names_its_readback_and_never_latches_one()
    {
        var groupIds = C680FoTestData.Groups().Select(g => g.Id).ToHashSet();
        foreach (var flow in C680FoTestData.Flows())
        {
            var completes = flow.CompletionGroupIds(groupIds.Contains).ToList();
            Assert.DoesNotContain(completes, id => id.EndsWith("_CL", StringComparison.Ordinal));
            Assert.Contains(flow.Id, completes);
            Assert.Equal(C680FoReadbacks.All.Where(cl => cl.AfterFlows.Contains(flow.Id)).Select(cl => cl.Id), flow.RelatedChecklistGroupIds);
        }
    }

    [Fact]
    public void Every_other_aircraft_still_latches_its_readback()
    {
        var flow = new FlowDefinition<C680FoStateEvaluator> { Id = "TAXI", RelatedChecklistGroupIds = new[] { "TAXI_CL" } };
        Assert.Equal(new[] { "TAXI_CL", "TAXI" }, flow.CompletionGroupIds(_ => true));
    }

    [Fact]
    public void An_auto_line_reads_a_known_field_and_a_pilot_line_is_never_auto_ticked()
    {
        var vars = Def.GetVariables();
        var synthetic = typeof(C680FoStateEvaluator).GetFields()
            .Where(f => f.IsLiteral && f.FieldType == typeof(string)).Select(f => (string)f.GetRawConstantValue()!).ToHashSet();
        foreach (var item in Readbacks().SelectMany(g => g.Items))
        {
            if (item.Type == ChecklistItemType.CaptainReminder) { Assert.False(item.IsAutoDetectable, item.Id); continue; }
            Assert.Equal(ChecklistItemType.AutoDetectable, item.Type);
            Assert.Equal(RevertBehavior.RevertToState, item.RevertBehavior);
            foreach (string field in item.AdditionalStateFields.Prepend(item.StateFieldName!))
                Assert.True(vars.ContainsKey(field) || synthetic.Contains(field), $"{item.Id}: {field} is not answered");
        }
    }

    [Fact]
    public void An_unread_aircraft_ticks_no_line_and_its_live_values_say_nothing()
    {
        var state = new C680FoStateEvaluator();
        state.Attach(Def);
        state.CasOverride = () => null;
        state.BusOverride = _ => null;
        foreach (var item in Readbacks().SelectMany(g => g.Items))
        {
            if (item.IsAutoDetectable) Assert.True(double.IsNaN(state.GetValue(item.StateFieldName!)), item.Id);
            Assert.Null(item.ReadLiveValue(state));
        }
    }

    // ---- the new reads ----

    [Theory]
    [InlineData(null, double.NaN)]
    [InlineData(new string[0], 1.0)]
    [InlineData(new[] { "PARK BRAKE ON", "CABIN DOOR OPEN" }, 0.0)]
    public void The_cabin_door_reads_from_the_cas(string[]? shown, double closed)
        => Assert.Equal(closed, C680FoStateEvaluator.CasAbsent(shown, C680FoStateEvaluator.CasMessage.CabinDoorOpen));

    [Fact]
    public void Pitot_cold_matches_whichever_probes_the_message_lists()
        => Assert.Equal(0, C680FoStateEvaluator.CasAbsent(new[] { "P/S COLD L-R-STBY" }, C680FoStateEvaluator.CasMessage.PitotCold));

    [Theory]
    [InlineData(1013, 1013.4, 1012.6, 1.0)]
    [InlineData(1013, 1009, 1013, 0.0)]
    [InlineData(1013, double.NaN, 1013, double.NaN)]
    public void The_altimeters_agree_within_one_hectopascal(double pilot, double copilot, double standby, double agree)
        => Assert.Equal(agree, C680FoStateEvaluator.AltimetersAgree(pilot, copilot, standby));

    [Theory]
    [InlineData(4, "Auto", 1.0)]
    [InlineData(4, "TAOnly", 0.0)]
    [InlineData(1, "Auto", 0.0)]
    [InlineData(4, null, double.NaN)]
    public void The_transponder_line_needs_altitude_and_the_traffic_mode_at_ta_ra(double xpdr, string? traffic, double holds)
    {
        var state = new C680FoStateEvaluator
        {
            ReadOverride = k => k == "C680_XPDR_STATE" ? xpdr : double.NaN,
            BusOverride = t => t == C680FoStateEvaluator.BusTopic.TrafficMode ? traffic : null,
        };
        Assert.Equal(holds, state.GetValue(C680FoStateEvaluator.TransponderTaRaField));
    }

    [Fact]
    public void The_traffic_mode_read_is_the_setting_the_first_officer_writes()
        => Assert.Equal(C680FoStateEvaluator.BusTopic.TrafficMode, C680AvionicsSettings.For(C680AvionicsSettings.TrafficModeKey, 0)[0].Name);

    [Fact]
    public void The_bus_answer_parses_to_topic_and_text()
    {
        var values = SkywardC680Definition.ParseBusValues("{\"ok\":true,\"values\":{\"trafficOperatingMode\":\"Auto\",\"cabinLandingAltitude\":\"-9999\"}}");
        Assert.Contains(("trafficOperatingMode", "Auto"), values);
        Assert.Contains(("cabinLandingAltitude", "-9999"), values);
        Assert.Empty(SkywardC680Definition.ParseBusValues(""));
        Assert.Empty(SkywardC680Definition.ParseBusValues("{\"ok\":false,\"error\":\"no wtg3000-mfd\"}"));
    }

    // ---- the values spoken, under comma-decimal cultures (CORE-21) ----

    [Theory]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public void Spoken_values_keep_the_invariant_decimal_point(string culture)
    {
        var saved = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo(culture);
        try
        {
            Assert.Equal("left 25.1 volts, right 25.0 volts", C680FoWords.BatteryVolts(25.08, 25));
            Assert.Equal("total 3,876 pounds", C680FoWords.FuelTotal(3876.4));
            Assert.Equal("1013, 29.91", C680FoWords.Altimeters(1013, 1013.2, 1012.8, 1));
            Assert.Equal("pilot 1013, copilot 1009, standby 1013 hectopascals", C680FoWords.Altimeters(1013, 1009, 1013, 1));
            Assert.Equal("cabin altitude 1,200 feet, descending 300 feet per minute", C680FoWords.Cabin(1200, -300));
            Assert.Equal("Alt, code 0420, traffic Auto", C680FoWords.Transponder("Alt", 0x0420, "Auto"));   // the row reads BCD
            Assert.Equal("Standby, code 1200", C680FoWords.Transponder("Standby", 0x1200, null));
            Assert.Equal("1,250 feet", C680FoWords.LandingElevation("Manual", "1250", "FMS", -9999));
            Assert.Equal("left 953, right 956 psi; full is 1850 at 81 degrees Fahrenheit", C680FoWords.Oxygen(953.2, 956, true, 1849.6, 81));
            Assert.Equal("Hydraulic quantity: passed, 302 cubic inches.", C680FoTests.HydraulicsResult(302.4, (120, 700)));
        }
        finally { CultureInfo.CurrentCulture = saved; }
    }

    [Fact]
    public void The_landing_elevation_says_its_mode_or_value()
    {
        Assert.Equal("from the FMS destination", C680FoWords.LandingElevation("FMS", "-9999", "FMS", -9999));
        Assert.Equal("not set", C680FoWords.LandingElevation("Manual", "-9999", "FMS", -9999));
        Assert.Null(C680FoWords.LandingElevation(null, null, "FMS", -9999));
    }

    [Fact]
    public void The_power_sources_are_named_and_unread_says_nothing()
    {
        Assert.Equal("APU generator", C680FoWords.PowerSources(new[] { ("external power", 0.0), ("APU generator", 1.0) }));
        Assert.Equal("none", C680FoWords.PowerSources(new[] { ("external power", 0.0) }));
        Assert.Null(C680FoWords.PowerSources(new[] { ("external power", double.NaN) }));
    }

    [Fact]
    public void Anti_ice_says_each_pair()
        => Assert.Equal("engines on, wings left on, right off", C680FoWords.AntiIce(1, 1, 1, 0));
}
