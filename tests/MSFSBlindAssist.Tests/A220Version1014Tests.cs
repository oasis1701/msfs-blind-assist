using MSFSBlindAssist.Aircraft.A220;
using static MSFSBlindAssist.Aircraft.A220.A220FmsScreenParsing;

namespace MSFSBlindAssist.Tests;

/// <summary>What A220 v1.0.14 changed: sectioned checklists, { items, followOn } branches and the
/// active VNAV block on PERF ▸ CLB / CRZ / DES (coordinates from the aircraft's own Active.tsx).</summary>
public class A220Version1014Tests
{
    [Fact]
    public void Pack_ReadsSectionsAndObjectBranches()
    {
        var pack = A220ChecklistPack.Parse("""
        { "normal": [ { "name": "Ground", "checklists": [ { "name": "Preflight", "items": [
              { "type": "conditional", "challenge": "First flight?", "paths": {
                  "YES": { "items": [ { "type": "action", "challenge": "BATT 1", "sensed": "BATT_1_AUTO" } ], "followOn": "X" },
                  "NO": [ { "type": "action", "challenge": "BATT 2", "sensed": "BATT_2_AUTO" } ] } },
              { "type": "multi-select", "challenge": "Engine", "paths": {
                  "LEFT": [ { "type": "action", "challenge": "L PUMP", "sensed": "PARK_BRAKE_ON" } ] } } ] } ] } ],
          "non_normal": [ { "name": "DOORS", "checklists": [ { "name": "DOOR", "items": [] }, { "name": "DOOR 2", "items": [] } ] } ] }
        """)!;
        Assert.Equal("Preflight", Assert.Single(pack.Normal).Name);
        Assert.Equal(2, pack.NonNormal.Count);
        Assert.Equal("BATT_1_AUTO", pack.FindItem("Preflight", "BATT 1")!.Sensed);
        Assert.Equal("BATT_2_AUTO", pack.FindItem("Preflight", "BATT 2")!.Sensed);
        Assert.Equal("PARK_BRAKE_ON", pack.FindItem("Preflight", "L PUMP")!.Sensed);
        Assert.NotNull(pack.FindItem("Preflight", "FIRST FLIGHT?"));
    }

    private static List<WinToken> Vnav(bool clearable) => new()
    {
        new("SPD/ALT LIMIT", 8, 464, "gray"), new("250/10000", 20, 503, "white"),
        new("ACTIVE MAX SPD", 8, 569, "gray"), new("250", 8, 605, "white"),
        new("ACTIVE TGT SPD", 8, 642, "gray"), new("230", 8, 678, "magenta"),
        new("DEL", 275, 675, clearable ? "white" : "dim", Clickable: clearable),
        new("NEXT TGT SPD", 8, 715, "gray"), new("290", 8, 753, "green"),
        new("TTG/DTG", 69, 753, "gray"), new("0:12/34.5", 167, 753, "green"), new("NM", 312, 753, "gray"),
        new("ACTIVE TGT ALT", 353, 642, "gray"), new("FL350", 353, 678, "magenta"),
        new("TOD", 353, 716, "green"), new("3.00°", 596, 716, "green"),
        new("TTG/DTG", 353, 753, "gray"), new("1:05/412.0", 451, 753, "green"), new("NM", 596, 753, "gray"),
        new("NEXT ALT CSTR", 353, 791, "gray"), new("9000A", 353, 827, "green"), new("KEA", 353, 865, "green"),
        new("TTG/DTG", 353, 905, "gray"), new("-:--/480.1", 451, 905, "green"), new("NM", 596, 905, "gray"),
    };

    [Fact]
    public void ActiveVnav_ReadsOneFactPerRow()
    {
        var m = ParseFms(Vnav(true));
        Assert.Contains("Active maximum speed: 250", m.OrphanLines);
        Assert.Contains("Active target speed: 230", m.OrphanLines);
        Assert.Contains("Next target speed: 290, in 0:12, 34.5 miles", m.OrphanLines);
        Assert.Contains("Active target altitude: FL350", m.OrphanLines);
        Assert.Contains("TOD, angle 3.00°, in 1:05, 412.0 miles", m.OrphanLines);
        Assert.Contains("Next altitude constraint: 9000A at KEA, 480.1 miles", m.OrphanLines);
        Assert.Equal(6, m.OrphanLines.Count);
        Assert.Equal("DEL", Assert.Single(m.Buttons));
        Assert.True(m.HasActiveVnav);
        Assert.Equal("250/10000", Assert.Single(m.Fields).Value);
    }

    [Fact]
    public void ActiveVnav_DisabledClearKeyIsNotOffered()
    {
        var m = ParseFms(Vnav(false));
        Assert.Empty(m.Buttons);
        Assert.DoesNotContain("DEL", m.OrphanLines);
    }

    [Fact]
    public void ChecklistTitle_JoinsItsLines_AndAListingHasNone()
    {
        var m = ParseEcl(new List<WinToken>
        {
            new("High altitude climb check", 170, 80, "white"), new("(when climbing above FL350)", 160, 108, "white"),
            new("PARK BRAKE․․․ON", 56, 180, "white"),
        }, new List<WinBox>());
        Assert.Equal("High altitude climb check (when climbing above FL350)", m.Title);
        Assert.Single(m.Items);

        var list = ParseEcl(new List<WinToken>
        {
            new("AIR-CONDITIONING, BLEED", 56, 86, "gray"), new("AND PRESSURIZATION", 56, 114, "gray"),
        }, new List<WinBox>());
        Assert.Null(list.Title);
        Assert.Equal(2, list.Items.Count);
    }

    [Fact]
    public void ButtonOccurrence_CountsAFieldValueWithTheSameText()
    {
        // PERF ▸ DEP: the CLB THRUST value is drawn before the CLB tab.
        var m = ParseFms(new List<WinToken>
        {
            new("CLB THRUST", 555, 228, "gray"), new("CLB", 571, 265, "white", Dropdown: true, Options: 3, Clickable: true),
            new("CLB", 200, 90, "white", Clickable: true),
        });
        Assert.Equal(1, Assert.Single(m.ButtonRows).Occurrence);
    }

    [Fact]
    public void PositionReport_KeepsEachValueWithItsOwnLabel()
    {
        // Live v1.0.14, EGLL 27R UMLA1F.
        var m = ParseFms(new List<WinToken>
        {
            new("POS REPORT", 385, 101, "white", Clickable: true),
            new("(590)", 8, 308, "magenta"),
            new("ETA", 8, 347, "gray"), new("CRS", 350, 347, "gray"), new("269", 392, 347, "magenta"), new("°", 435, 347, "gray"),
            new("ETE", 8, 383, "gray"), new("FUEL", 230, 383, "gray"), new("KG", 415, 383, "gray"),
            new("DTG", 523, 383, "gray"), new("0.5", 594, 383, "magenta"), new("NM", 631, 383, "gray"),
            new("(INTC)", 8, 425, "white"), new("MID PT", 8, 848, "gray"),
            new("TIME ALOFT", 8, 1010, "gray"), new("USED", 256, 1010, "gray"), new("0", 401, 1009, "gray"),
            new("KG", 430, 1010, "gray"), new("DIST FLOWN", 512, 1010, "gray"), new("NM", 690, 1010, "gray"),
        });
        Assert.Equal(new[]
        {
            "(590)", "ETA none, CRS 269 °", "ETE none, FUEL none, DTG 0.5 NM", "(INTC)", "MID PT",
            "TIME ALOFT none, USED 0 KG, DIST FLOWN none",
        }, m.OrphanLines);
        Assert.Empty(m.Fields);
    }

    [Fact]
    public void DepartureTransition_IsNamedUnderTheDepHeading()
        => Assert.Equal("SID transition", QualifyListHeading(
            new List<WinToken> { new("DEP(6)", 428, 616, "gray"), new("TRANS", 581, 616, "gray") },
            new("TRANS", 581, 616, "gray")));

    [Fact]
    public void ThrustDialog_NamesEachLimitByItsMode()
    {
        var m = ParseFms(new List<WinToken>
        {
            new("THRUST", 58, 598, "gray"), new("MODE TRANS", 128, 651, "gray"),
            new("TO", 158, 760, "magenta"), new("96", 391, 765, "magenta"), new("%N1", 422, 765, "gray"),
            new("NEXT", 58, 874, "white"), new("CLB", 158, 871, "white"), new("93", 391, 876, "white"), new("%N1", 422, 876, "gray"),
            new("CLB-1", 158, 908, "white"), new("92", 391, 913, "white"), new("%N1", 422, 913, "gray"),
        });
        Assert.Contains("TO: 96 percent N1, active", m.OrphanLines);
        Assert.Contains("CLB: 93 percent N1, next", m.OrphanLines);
        Assert.Contains("CLB-1: 92 percent N1", m.OrphanLines);
        Assert.DoesNotContain(m.Fields, f => f.Label == "%N1");
    }

    [Fact]
    public void MessagesDialog_ReadsEveryMessageAsItsOwnLine()
    {
        var m = ParseFms(new List<WinToken>
        {
            new("MESSAGES - FMS", 335, 511, "gray"), new("NEW MESSAGES", 380, 552, "gray"),
            new("VNAV SENSOR FAIL", 380, 587, "white"), new("CHK DATA BASE DATES", 380, 623, "white"),
            new("OLD MESSAGES", 380, 735, "gray"), new("NONE", 380, 770, "white"),
            new("FMS1", 336, 995, "magenta"), new("DONE", 646, 988, "white", Clickable: true),
        });
        Assert.Equal(new[] { "New message: VNAV SENSOR FAIL", "New message: CHK DATA BASE DATES", "Old messages: none" }, m.OrphanLines);
        Assert.Empty(m.Fields);
        Assert.Contains(m.ButtonRows, b => b.Text == "DONE");
    }

    [Fact]
    public void WindPage_SaysWhichWindsAreLoadedAndThatTheyCannotBeTyped()
    {
        var m = ParseFms(new List<WinToken>
        {
            new("FPLN WIND REQ", 31, 188, "white", Clickable: true),
            new("ALT", 287, 270, "gray"), new("OAT(°C)", 364, 270, "gray"), new("WIND", 507, 270, "gray"),
            new("CLIMB", 15, 314, "gray"), new("-----", 265, 314, "gray"), new("---", 384, 314, "gray"), new("---T/---", 467, 314, "gray"),
            new("WAYPOINTS", 15, 550, "gray"), new("D268D", 25, 583, "white", Clickable: true),
            new("FL100", 265, 581, "white"), new("-5", 384, 581, "white"), new("270T/ 40", 467, 581, "white"),
            new("DESCENT", 15, 851, "gray"), new("-----", 265, 847, "gray"), new("---", 384, 847, "gray"), new("---T/---", 467, 847, "gray"),
        });
        Assert.Contains("Climb wind: none loaded", m.OrphanLines);
        Assert.Contains("Wind at D268D 1: FL100, -5 °C, 270T/ 40", m.OrphanLines);
        Assert.Contains("Descent wind: none loaded", m.OrphanLines);
    }

    [Fact]
    public void PositionPage_NamesTheFmsEachPositionBelongsTo()
    {
        var m = ParseFms(new List<WinToken>
        {
            new("FMS1", 10, 230, "gray"), new("TRK/GS", 421, 196, "gray"), new("EPU", 615, 196, "gray"),
            new("N51°28.66 W000°26.05", 64, 228, "white"), new("270°/ 0", 419, 228, "white"), new("KTS", 546, 230, "gray"),
            new("0.00", 613, 228, "white"), new("NM", 673, 230, "gray"),
            new("SENSORS", 10, 446, "gray"), new("GNSS1", 14, 478, "white"), new("000°/ 0.00", 242, 478, "white"), new("NM", 394, 480, "gray"),
            new("270°/ 0", 449, 478, "white"), new("KTS", 578, 480, "gray"), new("P-RAIM AVAILABILITY", 9, 599, "gray"),
        });
        Assert.Contains("FMS1 position N51°28.66 W000°26.05, track and ground speed 270°/ 0 KTS, EPU 0.00 NM", m.OrphanLines);
        Assert.Contains("Sensor GNSS1, difference from FMS position 000°/ 0.00 NM, track and ground speed 270°/ 0 KTS", m.OrphanLines);
    }
}
