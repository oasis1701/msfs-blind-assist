using System;
using System.Collections.Generic;
using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Aircraft.DA40;

/// <summary>
/// How healthy the engine is.
///
/// This aeroplane accumulates engine damage and it survives a reload (DA40E-14). The COWS
/// damage model tracks the block, the oil system, the turbocharger and the fuel system
/// separately - `DAMAGE_BLOCK`, `DAMAGE_OIL`, `DAMAGE_TURBO` with its own friction and heat
/// terms, `DAMAGE_FUEL` with cut and oscillation terms, plus dust ingestion and overstress -
/// and publishes the result as `HEALTH_*` fractions from 1.0, a factory engine, down. They are
/// spoken and shown as percentages.
///
/// A drop is announced because damage happens during something - a cold-power application, an
/// overspeed, running the oil hot - while the pilot can still act on it. Only a material fall
/// speaks, and only downwards: health climbing back means the pilot pressed Reset, and the
/// Reset button confirms itself.
/// </summary>
public partial class CowsDA40Definition
{
    /// <summary>How far health must fall, in percent, before it is said again.</summary>
    private const double HealthStep = 5;

    /// <summary>
    /// ⚠️ The block is not on the same scale as the rest. The model's own formulas, read out of
    /// `COWS_DA40NG_Logic.xml`:
    ///
    ///     1 (L:DAMAGE_BLOCK:1) 800 / -   (&gt;L:HEALTH_BLOCK:1)      block:  1 - damage/800
    ///     100 (L:DAMAGE_OIL:1) - 100 /   (&gt;L:HEALTH_OIL:1)        oil:    1 - damage/100
    ///     100 (L:DAMAGE_FUEL:1) - 100 /  (&gt;L:HEALTH_FUEL:1)       fuel:   1 - damage/100
    ///
    /// Damage is capped at 100 on all of them, so oil and fuel health run 100 percent down to
    /// nothing — but the block divides by 800, so a completely destroyed block reads 87.5
    /// percent. So the block is rescaled onto the same 0-100: read raw, a destroyed block would
    /// sound barely marked, and the 5-point step would say nothing until 40 of its 100 damage
    /// points were already on the clock.
    /// </summary>
    private const double BlockHealthSpan = 8.0;

    private static readonly Dictionary<string, string> HealthKeys = new(StringComparer.Ordinal)
    {
        ["DA40_HEALTH_BLOCK"] = "Engine block",
        ["DA40_HEALTH_OIL"] = "Oil system",
        ["DA40_HEALTH_FUEL"] = "Fuel system",

        // :11 and :12 are the two fuel pumps, by the model's own fuel-pressure calculation —
        //
        //   (A:CIRCUIT ON:42) (L:HEALTH_FUEL:11) * (A:CIRCUIT ON:43) (L:HEALTH_FUEL:12) * + ...
        //     (&gt;L:FUEL_PRESS:1)
        //
        // circuits 42 and 43 being the two pumps whose switches are on the Fuel panel. A
        // degraded pump makes less pressure. They damage independently of each other and of the
        // fuel system.
        ["DA40_HEALTH_PUMP1"] = "Fuel pump 1",
        ["DA40_HEALTH_PUMP2"] = "Fuel pump 2"
    };

    /// <summary>Exposed for the tests, which check each one exists and is polled.</summary>
    public static IReadOnlyCollection<string> HealthKeyNames => HealthKeys.Keys;

    internal static void AddEngineHealth(Dictionary<string, SimVarDefinition> v)
    {
        Add("DA40_HEALTH_BLOCK", "HEALTH_BLOCK:1", "Engine Block Health");
        Add("DA40_HEALTH_OIL", "HEALTH_OIL:1", "Oil System Health");

        Add("DA40_HEALTH_FUEL", "HEALTH_FUEL:1", "Fuel System Health");
        Add("DA40_HEALTH_PUMP1", "HEALTH_FUEL:11", "Fuel Pump 1 Health");
        Add("DA40_HEALTH_PUMP2", "HEALTH_FUEL:12", "Fuel Pump 2 Health");

        void Add(string key, string lvar, string label)
        {
            v[key] = new SimVarDefinition
            {
                Name = lvar,
                DisplayName = label,
                Type = SimVarType.LVar,
                Units = "percent",
                // The model publishes 0 to 1; a pilot thinks in percent.
                Scale = 100,
                Format = "F0",
                UpdateFrequency = UpdateFrequency.Continuous,
                // Announced only to reach the batch - the falling-health announcer below
                // speaks instead, because health sitting at 100 percent is not news and a
                // percentage that drifts would otherwise chatter.
                IsAnnounced = true,
                ExcludeFromMonitorManager = false
            };
        }
    }

    /// <summary>
    /// One number, one meaning. Oil, fuel and the two pumps are already a plain fraction of a
    /// factory part; the block covers its whole damage range in the top eighth (see
    /// <see cref="BlockHealthSpan"/>), so its shortfall is multiplied back out.
    /// </summary>
    internal static double HealthPercent(string varKey, double raw)
    {
        double fraction = raw <= 1.5 ? raw : raw / 100.0;
        if (varKey == "DA40_HEALTH_BLOCK") fraction = 1.0 - (1.0 - fraction) * BlockHealthSpan;
        return Math.Clamp(fraction, 0, 1) * 100.0;
    }

    /// <summary>
    /// The panel row must read the same number the announcement said. Without this the block
    /// row would show the model's raw 87.5 percent for a destroyed engine while the call-out
    /// said 0.
    /// </summary>
    private static bool TryGetEngineHealthDisplayOverride(string varKey, double value, out string displayText)
    {
        displayText = string.Empty;
        if (!HealthKeys.ContainsKey(varKey)) return false;
        displayText = FormattableString.Invariant($"{HealthPercent(varKey, value):F0} percent");
        return true;
    }

    private readonly Dictionary<string, double> _healthSpoken = new(StringComparer.Ordinal);

    /// <summary>
    /// Returns true for a health reading, keeping it off the generic path: the generic
    /// announcer would read a percentage that moves, several times a second.
    /// </summary>
    private bool NoteEngineHealth(string varKey, double value, ScreenReaderAnnouncer announcer)
    {
        if (!HealthKeys.TryGetValue(varKey, out string? what)) return false;

        // The value arriving here is the RAW fraction; Scale is applied for display, not
        // for ProcessSimVarUpdate, so it is turned into a percentage here too.
        double percent = HealthPercent(varKey, value);

        if (!_healthSpoken.ContainsKey(varKey))
        {
            _healthSpoken[varKey] = percent;
            return true;
        }

        double last = _healthSpoken[varKey];

        // Upwards is a Reset, and the Reset button already says so.
        if (percent >= last - 0.01)
        {
            if (percent > last) _healthSpoken[varKey] = percent;
            return true;
        }

        if (percent > last - HealthStep) return true;
        _healthSpoken[varKey] = percent;

        if (Settings.SettingsManager.Current.DA40DisabledMonitorVariablesSet.Contains(varKey))
        {
            return true;
        }

        announcer.AnnounceImmediate($"{what} health {percent:0} percent");
        return true;
    }
}
