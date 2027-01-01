namespace MSFSBlindAssist.Aircraft.Citation680;

/// <summary>
/// The quiet period after a flight load or a reconnect, during which the C680's own announcers RECORD what they
/// see without speaking it ([C680-45]). The definition object outlives a flight load, so the first values of
/// flight 2 would be compared against flight 1's and every difference spoken as if it had just happened. Wiping
/// the baselines instead is worse: a value the load does not change is never re-delivered, so its next real change
/// would be taken as a first reading and swallowed.
///
/// So the baselines are KEPT and quietly brought up to date: from a flight load until the aircraft has published
/// something and what they speak has then stayed quiet for <see cref="QuietDeliveries"/> batch cycles, or
/// <see cref="MaxDeliveries"/> cycles regardless. The stall warning is never held by it. The same shape and numbers as the airliner FCU callouts' settle (<c>FcuValueAnnouncer</c>).
/// The C680's own class, so the aircraft's code names no other aircraft's.
/// </summary>
internal sealed class C680LoadSettle
{
    internal const int QuietDeliveries = 5;
    internal const int MaxDeliveries = 30;

    private bool _published;
    private bool _movedThisCycle;
    private int _quiet;
    private int _total;

    public bool Settling { get; private set; }

    /// <summary>A flight load, a reconnect or a cache clear: start (or restart) the quiet period.</summary>
    public void Begin()
    {
        Settling = true;
        _published = false;
        _movedThisCycle = false;
        _quiet = 0;
        _total = 0;
    }

    /// <summary>
    /// A value was delivered: the aircraft is publishing. Only a move of something the announcers speak
    /// (<paramref name="spokenRowMoved"/>) holds the settle open: with the engines running some value changes
    /// every second, and counting them all ran every settle to <see cref="MaxDeliveries"/>.
    /// </summary>
    public void NoteChange(bool spokenRowMoved)
    {
        if (!Settling) return;
        _published = true;
        if (spokenRowMoved) _movedThisCycle = true;
    }

    /// <summary>One continuous-batch delivery; only batch 1 counts, once per cycle.</summary>
    public void OnBatchDelivered(int batchNum)
    {
        if (!Settling || batchNum != 1) return;

        _total++;
        if (_movedThisCycle) { _quiet = 0; _movedThisCycle = false; }
        else _quiet++;

        if ((_published && _quiet >= QuietDeliveries) || _total >= MaxDeliveries)
            Settling = false;
    }
}
