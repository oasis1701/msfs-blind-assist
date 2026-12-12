using System.Globalization;

namespace MSFSBlindAssist.Aircraft;

/// <summary>
/// The Global's burst gate for outside panel-switch changes. Each change is spoken until more than
/// <c>threshold</c> come within <c>window</c> of the one before (an EFB panel-state preset flips
/// 30 or more at once, measured 2026-12-11). From then on changes are held, and once
/// <c>window</c> passes with no change, <see cref="TakeSummary"/> gives one line with the total
/// (spoken ones included). Pure logic with the clock passed in; the definition calls
/// <see cref="Record"/> from <c>ProcessSimVarUpdate</c> and <see cref="TakeSummary"/> from a UI timer.
/// Changes the app made itself (echoes) and muted ones are never recorded.
/// </summary>
public sealed class Global6000SwitchBurst
{
    private readonly int _threshold;
    private readonly TimeSpan _window;
    private int _count;
    private int _total;
    private bool _inBurst;
    private DateTime _last = DateTime.MinValue;

    public Global6000SwitchBurst(int threshold = 5, TimeSpan? window = null)
    {
        _threshold = threshold;
        _window = window ?? TimeSpan.FromMilliseconds(1500);
    }

    /// <summary>Records one change. True means speak it now; false means it is held in a burst.</summary>
    public bool Record(DateTime now)
    {
        if (!_inBurst && now - _last >= _window)
        {
            _count = 0;
            _total = 0;
        }
        _count++;
        _total++;
        _last = now;
        if (_inBurst) return false;
        if (_count > _threshold)
        {
            _inBurst = true;
            return false;
        }
        return true;
    }

    /// <summary>The summary line, once, when a burst has been quiet for the window; otherwise null.</summary>
    public string? TakeSummary(DateTime now)
    {
        if (!_inBurst || now - _last < _window) return null;
        string line = string.Create(CultureInfo.InvariantCulture, $"{_total} cockpit switches changed");
        Reset();
        return line;
    }

    public void Reset()
    {
        _inBurst = false;
        _count = 0;
        _total = 0;
        _last = DateTime.MinValue;
    }
}
