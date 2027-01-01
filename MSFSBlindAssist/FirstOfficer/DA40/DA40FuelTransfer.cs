namespace MSFSBlindAssist.FirstOfficer.DA40;

/// <summary>
/// When the NG's fuel transfer switch goes on and off by itself ([FOD-9]). Pure: fed one sample at a time.
///
/// The engine burns from the MAIN tank, so the AUXILIARY ends up with more, and the flight manual and COWS's checklist
/// allow 9 gallons between them. The pump moves about a gallon a minute and stops by itself only near 14 gallons in the
/// main, far past even: that is why the checklist has the pilot set a timer. Here it stops when the two are even.
///
/// Only what it switched on does it switch off, and the pilot's hand wins: a transfer the pilot started is left alone, and
/// one the pilot stopped is not started again until the tanks have been brought back under the start difference.
/// </summary>
public sealed class DA40FuelTransfer
{
    /// <summary>Started here, 3 gallons short of the 9 allowed.</summary>
    public const double StartDifferenceGal = 6;
    /// <summary>Above this in the main its own sensor may hold the pump off, so nothing is started.</summary>
    public const double MainFullGal = 13;
    /// <summary>The approach checklist has the transfer off: not started, and stopped, below this height.</summary>
    public const double AboveAglFt = 1500;

    public readonly record struct Sample(bool OnGround, double Agl, bool EngineRunning, double Main, double Aux, double Switch);

    /// <summary><see cref="Failed"/>: the switch it moved never read on, so what was said of it is taken back.</summary>
    public enum Act { None, On, Off, Failed }

    internal static string OnWords(double main, double aux) =>
        FormattableString.Invariant($"Auxiliary tank {aux - main:0} gallons over the main. Fuel transfer on.");

    internal static string OffWords(double main, double aux) =>
        aux - main < 0.5 ? "Tanks even. Fuel transfer off." : "Fuel transfer off.";

    internal const string FailedWords = "Fuel transfer did not come on.";

    private bool _ours;    // the transfer running now was started here
    private bool _seenOn;    // the switch has read On since: the cache is up to a second behind the write
    private int _waited;
    private bool _refused;   // the pilot switched it off: wait for the tanks to come back
    private const int SwitchReadSamples = 5;

    public void Reset() => _ours = _seenOn = _refused = false;

    /// <summary>What to do with the switch now. With <paramref name="act"/> false nothing new is started, but a transfer
    /// started here is still stopped: switching the setting off must not leave the pump running unwatched.</summary>
    public Act Feed(Sample s, bool act)
    {
        if (double.IsNaN(s.Main) || double.IsNaN(s.Aux) || double.IsNaN(s.Switch)) return Act.None;
        double difference = s.Aux - s.Main;
        bool on = s.Switch > 0.5;

        if (_ours && on) _seenOn = true;
        // Read off again: by the pilot or a flow, not by this.
        else if (_ours && _seenOn) { _ours = false; _refused = true; }
        // Never read on: the write did not take, and is not repeated.
        else if (_ours && ++_waited >= SwitchReadSamples) { _ours = false; _refused = true; return Act.Failed; }
        if (difference < StartDifferenceGal) _refused = false;

        if (_ours)
        {
            if (difference > 0 && act && !s.OnGround && s.EngineRunning && !(s.Agl < AboveAglFt)) return Act.None;
            _ours = false;
            return Act.Off;
        }

        if (!act || on || _refused || s.OnGround || !s.EngineRunning || !(s.Agl >= AboveAglFt)) return Act.None;
        if (difference < StartDifferenceGal || s.Main >= MainFullGal) return Act.None;
        _ours = true;
        _seenOn = false;
        _waited = 0;
        return Act.On;
    }
}
