using MSFSBlindAssist.Tools.A350Capture;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>What the recordings made on the stand at Doha (2026-12-25, tools/A350Capture) prove of the readers while systems are failed on
/// the tablet's Failures page: each was compared with a picture of the cockpit when it was made. The lines are those the app's windows
/// and status displays read; the fault is named in the test.</summary>
public class A350GateRecordingTests
{
    private static List<string> Said(string fixture)
    {
        var read = CaptureText.Read(A350Fixtures.Capture(fixture + ".json"));
        Assert.All(read, p => Assert.Null(p.Note));
        return read.SelectMany(p => p.Lines).ToList();
    }

    private static void Reads(string fixture, string[] lines)
    {
        var said = Said(fixture);
        foreach (string line in lines) Assert.Contains(line, said);
    }

    [Theory]
    // The four auto-transformers failed: the 230 volt buses stay green, the 115 volt ones go amber.
    [InlineData("v2_ewd_atus_elac", "ATU 1A: fault, amber", "ATU 1B: fault, amber", "ATU 2A: fault, amber", "ATU 2B: fault, amber",
        "AC 1 A 115, amber", "AC 1 A 230, green", "AC 2 B 115, amber", "AC 2 B 230, green", "TR 1 feed: normal, white")]
    // The bus AC 1A failed: its generator supplies nothing, its transformer and TR 1 stand without power.
    [InlineData("v2_ewd_bus_elac", "AC 1 A 115, amber", "AC 1 A 230, amber", "AC 1 B 230, green", "ATU 1A: not powered, white",
        "ATU 1B: powered, green", "TR 1, amber", "TR 1 feed: fault, amber", "TR 2 feed: normal, white", "GEN 1A: not supplying, white")]
    // The emergency buses, one side at a time.
    [InlineData("v2_ewd_emer1_elac", "AC EMER 1 230, amber", "AC EMER 2 230, green", "EMER 1, amber", "EMER 2, white",
        "AC EMER 1 transformer: not powered, white", "AC EMER 2 transformer: powered, green", "TR EMER 1 feed: fault, amber")]
    [InlineData("v2_ewd_emer2_elac", "AC EMER 1 230, green", "AC EMER 2 230, amber", "EMER 1, white", "EMER 2, amber",
        "AC EMER 1 transformer: powered, green", "AC EMER 2 transformer: not powered, white", "TR EMER 2 feed: fault, amber",
        "ELEC AC EMER 2 BUS 230V+115V FAULT, amber, more below")]
    // On the batteries alone every bus is out, and only here is the static inverter named.
    [InlineData("v2_ewd_batt_only_elac", "STAT INV, white", "AC EMER 1 115, amber", "AC EMER 2 230, amber", "AC 1 A 230, amber", "TR 2, amber",
        "ATU 2B: not powered, white", "TR EMER 1 feed: fault, amber", "EXT 1: not supplying, white")]
    // External power 1 plugged in and measured while the APU's generator carries the aircraft.
    [InlineData("v2_ewd_ext_1on", "EXT 1 voltage: 115 V, green", "EXT 1 frequency: 398 HZ, green", "EXT 1: not supplying, white",
        "APU GEN: supplying, green", "APU generator load: 86 %, green", "GEN, white; 1A, amber", "GEN 1A: not supplying, white")]
    public void The_electrics_read_what_is_powered_and_what_failed(string fixture, params string[] lines) => Reads(fixture, lines);

    [Fact]
    public void The_static_inverter_is_named_on_the_batteries_alone()
    {
        foreach (string other in new[] { "v2_ewd_atus_elac", "v2_ewd_bus_elac", "v2_ewd_emer1_elac", "v2_ewd_ext_1on" })
            Assert.DoesNotContain(Said(other), l => l.StartsWith("STAT INV", StringComparison.Ordinal));
    }

    [Theory]
    // Engine 1's fire button is out: its hydraulic fire valves shut and its pumps stand, engine 2's go on.
    [InlineData("v2_ewd_fire1_hyd1", "ENG 1 FIRE, red", "ENG 1 MASTER OFF, white", "ENG 1 FIRE P/B PUSH, white", "ENG 1 AGENT 1+2: DISCH, cyan",
        "Engine 1, amber", "Engine 1 green pump: off, amber", "Engine 1 yellow pump: off, amber", "Engine 1 green fire valve: closed, amber",
        "Engine 1 yellow fire valve: closed, amber", "Engine 2 green pump: running, green", "Engine 2 green fire valve: open, green",
        "Engine 1 N1: XX %, amber")]
    [InlineData("v2_ewd_fire1_fuel", "ENG 1 AGENT 1+2 DISCH, white", "ALL ENG MASTERS: OFF, cyan", "? EVAC RQRD ?, white",
        "Left main pump: running, green", "Center left pump: standby, green", "Crossfeed A valve: closed, green")]
    [InlineData("v2_ewd_apu_fire2", "APU FIRE, red", "APU FIRE P/B PUSH, white", "APU BLEED OFF, white", "AS STILL FIRE, white",
        "APU AGENT DISCH, white", "APU MASTER SW OFF, white", "CLEAR, cyan (selected, to do)", "APU bleed valve: closed, green")]
    [InlineData("v2_ewd_mlgbay", "MLG BAY FIRE, red", "PARK BRK ON, white", "ATC: NOTIFY, cyan (to do)", "SMOKE L AVNCS SMOKE, red, more below",
        "Left main gear: down, green; door closed, green", "Brake 1 temperature: 265 °C, green", "Yellow accumulator: 3250 PSI, green")]
    public void A_fire_reads_its_procedure_and_what_the_fire_button_shut(string fixture, params string[] lines) => Reads(fixture, lines);

    [Theory]
    // Smoke in both holds and the left avionics bay after the agent went to the forward hold: the holds' valves shut, their fans off.
    [InlineData("v2_ewd_agent_fwd", "Avionics bay left, red", "Avionics bay right, green", "Avionics bay: SMOKE, red",
        "Forward cargo: SMOKE, red", "Aft and bulk cargo: SMOKE, red", "Forward cargo outlet valve: closed, amber",
        "Aft cargo outlet valve: closed, amber", "Bulk cargo outlet valve: closed, amber", "Forward cargo extract fan: amber",
        "Hot air 2 outlet: flow, green")]
    // Hot air 2 stuck shut and pack 1 failed, on the COND page's second view: "H" stands for each zone that gets no hot air.
    [InlineData("v2_ewd_hotair12c", "Cockpit: H, amber", "Cabin zone 7: H, amber", "Forward cargo: H, amber",
        "Cabin zone 7 temperature: 17 °C, green", "Hot air 1 valve: closed, green", "Hot air 2 valve: closed, amber", "Pack 1, amber",
        "Forward cargo outlet valve: open, green", "PACK 1: OFF, cyan (selected, to do)", "COND HOT AIR 2 FAULT, amber, more below")]
    public void The_cargo_and_air_pages_read_smoke_and_shut_valves(string fixture, params string[] lines) => Reads(fixture, lines);

    [Theory]
    [InlineData("v2_rmpt1", "VHF1: active 118.575, white; standby 118.025, cyan; selected to transmit, green", "VHF2: active 121.500, white; standby 124.850, white")]
    [InlineData("v2_rmpt2", "VHF1: active 118.575, white; standby 118.025, cyan", "VHF2: active 121.500, white; standby 124.850, white; selected to transmit, green")]
    [InlineData("v2_rmpt3", "VHF1: active 118.575, white; standby 118.025, cyan", "VHF2: active 121.500, white; standby 124.850, white")]
    public void A_radio_panel_says_which_radio_it_transmits_on(string fixture, params string[] lines) => Reads(fixture, lines);

    [Theory]
    // Every surveillance function failed: the word TCAS stands amber on both displays.
    [InlineData("v2_pfd_surv6", "TCAS, amber", "Radio altitude: 0, amber", "Track: 039, green", "Airport: HAMAD INTL OTHH DOH")]
    // The three inertial references failed: the attitude is the ISIS's, the track the GPS's and true.
    [InlineData("v2_pfd_ir123", "ISIS ATT, white", "GPS track: 039, true", "Pitch: 0.2 degrees down", "HDG, red", "MAP NOT AVAIL, red")]
    // Air data and inertial references all failed: the backup speed and altitude, no attitude, no heading.
    [InlineData("v2_pfd_navall", "BKUP SPD, white", "BKUP ALT, white", "ATT, red", "HDG, red", "V/S, red", "Altitude: -230 feet, green",
        "MAP NOT AVAIL, red")]
    public void The_flight_displays_say_what_they_fall_back_on(string fixture, params string[] lines) => Reads(fixture, lines);

    [Fact]
    public void Without_an_attitude_or_heading_none_is_read()
    {
        var said = Said("v2_pfd_navall");
        Assert.DoesNotContain(said, l => l.StartsWith("Pitch:", StringComparison.Ordinal) || l.StartsWith("Bank:", StringComparison.Ordinal)
            || l.StartsWith("Heading:", StringComparison.Ordinal) || l.StartsWith("Track:", StringComparison.Ordinal));
    }
}
