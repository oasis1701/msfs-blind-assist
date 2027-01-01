// The taxi window's refresh when an airport's taxiways change after it was loaded (the online names came late, or the
// first scan of the add-on packages found taxiways only the scenery's paint shows). Before it, the window kept the
// first network for the whole session: at WSSS every route to 20L "does not reach Runway 20L" (2026-12-30).

using MSFSBlindAssist.Forms;
using MSFSBlindAssist.Navigation;

namespace MSFSBlindAssist.Tests;

public class TaxiAssistFormTaxiwayRefreshTests
{
    [Fact]
    public void The_pilots_destination_stays_and_never_becomes_another_one()
    {
        var runways = new[] { "Runway 02C", "Runway 20L (backtrack required)", "Runway 20C" };
        Assert.Equal(1, TaxiAssistForm.IndexAfterRefresh(runways, "Runway 20L"));               // the new taxiways changed only its note
        Assert.Equal(2, TaxiAssistForm.IndexAfterRefresh(runways, "Runway 20C (backtrack required)"));
        Assert.Equal(-1, TaxiAssistForm.IndexAfterRefresh(runways, "Runway 33"));
        Assert.Equal(-1, TaxiAssistForm.IndexAfterRefresh(runways, null));                       // nothing chosen stays nothing chosen
    }

    [Fact]
    public void It_speaks_of_new_taxiways_only_into_an_open_window_and_always_of_a_lost_destination()
    {
        Assert.Equal("Taxiways updated for WSSS.", TaxiAssistForm.DescribeTaxiwayRefresh(visible: true, taxiwaysChanged: true, pickLost: false, "WSSS"));
        Assert.Null(TaxiAssistForm.DescribeTaxiwayRefresh(visible: true, taxiwaysChanged: false, pickLost: false, "WSSS"));
        Assert.Null(TaxiAssistForm.DescribeTaxiwayRefresh(visible: false, taxiwaysChanged: true, pickLost: false, "WSSS"));
        Assert.Equal("Taxiways updated for WSSS. Please choose the destination again.",
            TaxiAssistForm.DescribeTaxiwayRefresh(visible: false, taxiwaysChanged: true, pickLost: true, "WSSS"));
    }

    [Fact]
    public void Steps_that_hold_a_node_number_keep_their_network()
    {
        var via = new ClearanceStep(ClearanceStepKind.Via, ClearanceTargetKind.Taxiway, "A");
        Assert.False(TaxiAssistForm.StepsHoldNodes(new[] { via }));
        Assert.True(TaxiAssistForm.StepsHoldNodes(new[] { via, via with { NodeId = 12 } }));
        Assert.True(TaxiAssistForm.StepsHoldNodes(new[] { via with { At = "N2E", AtNodeId = 12 } }));

        // A calculated list keeps it as long as its route is taxied: guidance counts what is left in that graph's numbers.
        Assert.True(TaxiAssistForm.StepsLetGraphGo(new[] { via }, calculated: null, routeLive: true));
        Assert.False(TaxiAssistForm.StepsLetGraphGo(new[] { via }, new[] { via }, routeLive: true));
        Assert.True(TaxiAssistForm.StepsLetGraphGo(Array.Empty<ClearanceStep>(), Array.Empty<ClearanceStep>(), routeLive: true));   // no steps, nothing to count: "does not reach Runway 20L" must not last
        Assert.True(TaxiAssistForm.StepsLetGraphGo(new[] { via }, new[] { via }, routeLive: false));
        Assert.False(TaxiAssistForm.StepsLetGraphGo(new[] { via }, new[] { via with { NodeId = 12 } }, routeLive: false));
        Assert.False(TaxiAssistForm.StepsLetGraphGo(new[] { via with { NodeId = 12 } }, calculated: null, routeLive: false));
    }
}
