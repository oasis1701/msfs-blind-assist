namespace MSFSBlindAssist.SimConnect
{
    /// <summary>
    /// One of the sim's toolbar panels as the toolbar page lists it: its panel ID, its shown name
    /// (the sim's own text, in the sim's language) and its state string.
    /// </summary>
    internal sealed record SimPanelInfo(string Id, string Name, string State)
    {
        /// <summary>Closed is <c>Invisible</c>, <c>Unset</c> or empty; any other state (<c>Detached</c>, <c>Extern</c>, <c>Collapsed</c>) is open.</summary>
        public bool IsOpen => !string.IsNullOrEmpty(State) && State != "Invisible" && State != "Unset";
    }

    /// <summary>A <c>Global/Panel.html</c> page in the debugger's page list.</summary>
    internal readonly record struct SimPanelPage(int Id, string Title);

    /// <summary>The panel lifecycle's waits and counts.</summary>
    internal sealed record SimToolbarTimings(int ListIntervalMs = 1000, int PollMs = 250, int OpenAttempts = 20,
        int FirstPushMs = 10_000, int CloseCheckMs = 3000, int ExitCloseMs = 1500, int ListFailuresBeforeGone = 3);

    /// <summary>
    /// The sim's toolbar page, called one-shot, one call at a time. <c>heldPageId</c> is the panel
    /// page a <see cref="ISimPanelLink"/> holds: no call ever evaluates on it (one inspector socket per page).
    /// </summary>
    internal interface ISimToolbar
    {
        /// <summary>The four panels; null when the toolbar page was not reached.</summary>
        Task<IReadOnlyList<SimPanelInfo>?> ListAsync(int? heldPageId, CancellationToken ct);

        /// <summary>One press of the panel's toolbar button; false when not sent or refused.</summary>
        Task<bool> ToggleAsync(string panelId, int? heldPageId, CancellationToken ct);

        /// <summary>
        /// A <c>Panel.html</c> page, not the toolbar's, whose title equals the name; null when none is
        /// listed. <paramref name="ignorePageId"/>: a page known not to be the panel's any more (the one
        /// it had before it was toggled open again, or one whose link died), which the sim may still list.
        /// </summary>
        Task<int?> FindPanelPageAsync(string shownName, int? ignorePageId, CancellationToken ct);
    }

    /// <summary>The persistent reader on one open panel's page.</summary>
    internal interface ISimPanelLink : IMcduBridge, IConnectionRefusalSource, IDisposable
    {
        void Start();
        void SetActive(bool active);
    }
}
