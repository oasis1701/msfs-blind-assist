using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Aircraft.DA40;

/// <summary>
/// Cockpit keys that latch: the GMA 1347's keys, each with a light, and Display Backup. A push in
/// the model is a button here and a switch is a combo box. The button's name shows the state, and
/// one press moves it to the other one, as one push does.
/// </summary>
public partial class CowsDA40Definition
{
    /// <summary>How long after a press its new state may still be on its way (the 1 s batch, DA40S-2).</summary>
    internal const int KeyPressSettleMs = 2500;

    private readonly Dictionary<string, (double Target, DateTime At)> _keyPresses = new(StringComparer.Ordinal);
    private readonly Dictionary<string, System.Windows.Forms.Timer> _keyPressTimers = new(StringComparer.Ordinal);

    /// <summary>
    /// The state a press asks for: the other one than the last press asked for while its answer may still
    /// be on its way, or a quick second press would ask for the first one's state again; else than the row's.
    /// </summary>
    internal static double KeyPressTarget(double? row, (double Target, DateTime At)? last, DateTime now)
    {
        double from = last is { } l && (now - l.At).TotalMilliseconds < KeyPressSettleMs ? l.Target : row ?? 0;
        return from >= 0.5 ? 0 : 1;
    }

    private double KeyPressTarget(string rowKey, SimConnectManager simConnect)
        => KeyPressTarget(simConnect.GetCachedVariableValue(rowKey),
            _keyPresses.TryGetValue(rowKey, out var last) ? last : null, DateTime.UtcNow);

    /// <summary>
    /// A press went out that should leave <paramref name="rowKey"/> at <paramref name="target"/>. The screen
    /// reader reads the button's new name, so the row's own change is marked as BA's (CORE-7), and only a
    /// press nothing came of is spoken.
    /// </summary>
    private void NoteKeyPress(string buttonKey, string rowKey, double target, SimConnectManager simConnect,
        ScreenReaderAnnouncer announcer)
    {
        _keyPresses[rowKey] = (target, DateTime.UtcNow);
        UiEchoMark?.Invoke(rowKey, target);

        if (_keyPressTimers.Remove(rowKey, out var old)) { old.Stop(); old.Dispose(); }
        var timer = new System.Windows.Forms.Timer { Interval = KeyPressSettleMs };
        _keyPressTimers[rowKey] = timer;
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            timer.Dispose();
            if (!_keyPressTimers.TryGetValue(rowKey, out var mine) || mine != timer) return;
            _keyPressTimers.Remove(rowKey);
            _keyPresses.Remove(rowKey);
            if (simConnect.GetCachedVariableValue(rowKey) is double now && (now >= 0.5) != (target >= 0.5)
                && GetVariables().TryGetValue(buttonKey, out var def))
                announcer.AnnounceImmediate(ApPressNoChangeText(def.DisplayName));
        };
        timer.Start();
    }

    /// <summary>The state a press still on its way should leave the row at; null with none.</summary>
    internal double? AwaitedKeyPress(string rowKey)
        => _keyPresses.TryGetValue(rowKey, out var last) ? last.Target : null;

    /// <summary>Another press has overtaken this row's, so what became of it is no longer judged.</summary>
    private void ForgetKeyPress(string rowKey)
    {
        _keyPresses.Remove(rowKey);
        if (_keyPressTimers.Remove(rowKey, out var timer)) { timer.Stop(); timer.Dispose(); }
    }

    private void StopKeyPressWatch()
    {
        foreach (var t in _keyPressTimers.Values)
            try { t.Stop(); t.Dispose(); } catch { }
        _keyPressTimers.Clear();
        _keyPresses.Clear();
    }
}
