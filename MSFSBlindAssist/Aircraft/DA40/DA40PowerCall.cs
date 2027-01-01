namespace MSFSBlindAssist.Aircraft.DA40;

/// <summary>One engine's power gauge, as <see cref="DA40PowerCall"/> speaks it.</summary>
/// <param name="Name">What it is called, in full, since nobody asked for it: E, which was asked, says "Load".</param>
/// <param name="Unit">The unit after the figure: "percent", "inches".</param>
/// <param name="Decimals">How finely the figure is given.</param>
/// <param name="LeastNews">The least change that is one: under it a moved lever changed nothing, and the gauge is at rest.</param>
/// <param name="Drift">How far the gauge goes from the figure last heard, by itself, before that is said.</param>
/// <param name="Colour">The arc a figure is in as the G1000 draws it: "green", "yellow", "red", or empty for none.</param>
internal sealed record DA40PowerGauge(string Name, string Unit, int Decimals, double LeastNews, double Drift,
    Func<double, string> Colour)
{
    /// <summary>The NG: green to 92, the maximum continuous load, and yellow above. There is no red.</summary>
    public static readonly DA40PowerGauge Load = new("Engine load", "percent", 0, 1, 5,
        v => DA40InstrumentBands.For("DA40_POWER_LOAD")!.Classify(v) == GaugeBand.Normal ? "green" : "yellow");

    /// <summary>The XLS, from its panel.xml: green 15 to 30, a red line at 31, no colour elsewhere.</summary>
    public static readonly DA40PowerGauge ManifoldPressure = new("Manifold pressure", "inches", 1, 0.2, 2,
        v => v >= 31 ? "red" : v is >= 15 and <= 30 ? "green" : "");
}

/// <summary>
/// The power, spoken once when the pilot has set it, and once more each time it drifts away by itself
/// (DA40-25). Never on the way: the owner flew a call at every mark as well and found both too much.
///
/// Both wait for the gauge to rest, because the engine follows the lever by seconds and one figure is
/// wanted, not several. Pure and clocked by the caller, so the suite drives it.
/// </summary>
internal sealed class DA40PowerCall(DA40PowerGauge gauge)
{
    /// <summary>
    /// How still lever and gauge must be. The NG works its load out only 2.71 times a second, and the
    /// engine takes a moment to answer the lever at all; this outlasts both.
    /// </summary>
    public const int RestSettleMs = 1200;

    /// <summary>How long a gauge that never rests is waited for, from the last lever movement or the drift.</summary>
    public const int LongestWaitMs = 8000;

    /// <summary>The least lever travel, in percent, that is a movement and not a trembling axis.</summary>
    public const double LeastLeverMove = 1;

    private double? _lever;
    private bool _leverMoved;
    private DateTime _leverMovedAt;
    private double _before;

    private double? _value;
    private double _restedAt;
    private DateTime _valueMovedAt;

    private double? _heard;
    private string _colourHeard = "";
    private DateTime? _driftSince;

    /// <summary>Whether something may still have to be said (the caller's timer runs while so).</summary>
    public bool Pending => _leverMoved || Drifted;

    private bool Drifted => _value is double value && _heard is double heard && Math.Abs(value - heard) >= gauge.Drift;

    public void ObserveLever(double percent, DateTime now)
    {
        if (_lever is not double lever) { _lever = percent; return; }
        if (Math.Abs(percent - lever) < LeastLeverMove) return;

        _lever = percent;
        _leverMovedAt = now;
        if (_leverMoved || _value is not double value) return;
        _leverMoved = true;
        _before = value;
    }

    public void ObserveGauge(double value, DateTime now)
    {
        bool first = _value is null;
        _value = value;
        if (first) Adopt();
        if (!first && Math.Abs(value - _restedAt) < gauge.LeastNews) return;
        _restedAt = value;
        _valueMovedAt = now;
    }

    /// <summary>What to say now, once; null while there is nothing new.</summary>
    /// <param name="holdDrift">The aircraft is working the engine itself, so a drift is not news yet.</param>
    public string? Due(DateTime now, bool holdDrift = false)
    {
        if (_value is not double value || _heard is not double heard) return null;
        bool rested = (now - _valueMovedAt).TotalMilliseconds >= RestSettleMs;
        double figure = Math.Round(value, gauge.Decimals, MidpointRounding.AwayFromZero);

        if (_leverMoved)
        {
            _driftSince = null;
            double sinceLever = (now - _leverMovedAt).TotalMilliseconds;
            if (sinceLever < RestSettleMs || (!rested && sinceLever < LongestWaitMs)) return null;
            _leverMoved = false;
            return IsNews(figure, _before) || IsNews(figure, heard) ? Say(figure) : null;
        }

        if (!Drifted || holdDrift) { _driftSince = null; return null; }
        _driftSince ??= now;
        return rested || (now - _driftSince.Value).TotalMilliseconds >= LongestWaitMs ? Say(figure) : null;
    }

    /// <summary>
    /// Takes the gauge as heard, unspoken: a flight load, an engine that is not running or has just
    /// started, or something else speaking for the lever.
    /// </summary>
    public void Adopt()
    {
        _leverMoved = false;
        _driftSince = null;
        _heard = _value;
        _colourHeard = _value is double value ? gauge.Colour(value) : "";
    }

    /// <summary>Forgets everything: the next values are silent baselines again (an aircraft switch).</summary>
    public void Reset()
    {
        _lever = null;
        _value = null;
        Adopt();
    }

    // The hair is for 23.2 - 23, which is not quite 0.2.
    private bool IsNews(double figure, double than) => Math.Abs(figure - than) >= gauge.LeastNews - 1e-6;

    /// <summary>Yellow and red are always named, green only on the way back from one of them.</summary>
    private string Say(double figure)
    {
        static bool IsWarning(string colour) => colour is "yellow" or "red";
        string colour = gauge.Colour(figure);
        string named = IsWarning(colour) || (colour == "green" && IsWarning(_colourHeard)) ? $" {colour}," : "";
        // Between the XLS's green and red there is no colour: the green is still to be named after it.
        if (colour.Length > 0) _colourHeard = colour;
        _heard = figure;
        _driftSince = null;
        return FormattableString.Invariant($"{gauge.Name}{named} {figure:0.#} {gauge.Unit}");
    }
}
