namespace MSFSBlindAssist.Services;

/// <summary>Whether the position stream that taxi guidance and docking share may be stopped.</summary>
public sealed class DockingPositionFeed
{
    private volatile bool _keptForDocking;

    /// <summary>Taxi guidance has stopped: true to stop the stream, false when docking keeps it.</summary>
    public bool OnTaxiEnded(TaxiGuidanceState taxiState, bool dockingNeedsFeed)
    {
        _keptForDocking = dockingNeedsFeed;
        return MayStop(taxiState, dockingNeedsFeed);
    }

    /// <summary>
    /// A position frame: true to stop the stream docking had kept and no longer needs. Never any other
    /// stream: taxi guidance keeps its own running in Arrived (<c>PositionStreamRequired</c>).
    /// </summary>
    public bool OnFrame(TaxiGuidanceState taxiState, bool dockingNeedsFeed)
    {
        if (!_keptForDocking || dockingNeedsFeed) return false;
        _keptForDocking = false;
        return MayStop(taxiState, dockingNeedsFeed);
    }

    /// <summary>
    /// Only when taxi guidance has nothing to follow AND docking is not waiting for a second approach:
    /// a bad ending stops taxi guidance, and docking once lost its frames with it, so the "try again"
    /// it had just asked for was never guided ([DCK-46]).
    /// </summary>
    public static bool MayStop(TaxiGuidanceState taxiState, bool dockingNeedsFeed)
        => !dockingNeedsFeed
           && taxiState is (TaxiGuidanceState.Inactive or TaxiGuidanceState.Arrived or TaxiGuidanceState.ProgressiveHold);
}
