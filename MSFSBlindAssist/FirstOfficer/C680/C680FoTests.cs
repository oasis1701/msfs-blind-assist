using MSFSBlindAssist.Aircraft.Citation680;

namespace MSFSBlindAssist.FirstOfficer.C680;

/// <summary>What a First Officer test needs from the executor: the panel's own writes, fresh reads, and a voice.</summary>
internal interface IC680TestHost
{
    /// <summary>One control through the definition's own write (FOC-1), paced like every other write.</summary>
    Task<bool> WriteAsync(string key, int value);
    /// <summary>A field as the evaluator reads it (NaN unread).</summary>
    double Read(string field);
    /// <summary>Asks the simulator for these rows now, so a short lamp is not missed between the window's 1 Hz polls.</summary>
    void Refresh(IEnumerable<string> keys);
    void Say(string text);
    /// <summary>The CAS texts shown now; null while the CAS is not read.</summary>
    IReadOnlyList<string>? Cas { get; }
    /// <summary>The MFD touchscreen System Tests on the First Officer's own side (the other seat's touchscreen, so the
    /// pilot's page never moves); false when the page cannot be reached.</summary>
    Task<bool> RunTouchscreenTestsAsync(CancellationToken stop);
    /// <summary>The aircraft's own normal checklist, read from the installed package; null when not found.</summary>
    IReadOnlyList<C680ChecklistPage>? NormalChecklists { get; }
}

/// <summary>
/// The tests the Citation Sovereign+ First Officer runs and reads (the owner, 2026-12-16). Each is ONE flow row and one
/// action line (its tick runs it): it says "passed" or "failed: &lt;what&gt;", and a failure speaks and the flow goes on
/// ([FOC-9]). A test's own writes go through the panel writes like every step's; its waits are the measured times
/// (2026-12-16, MSFS 2020). False only when the test could not run at all (nothing to read), which the flow says as a
/// skip.
/// </summary>
internal static class C680FoTests
{
    public const string StandbyPower = "FO_TEST_STBY_PWR", VoiceRecorder = "FO_TEST_CVR", ApuFire = "FO_TEST_APU_FIRE",
        PitotHeat = "FO_TEST_PITOT_HEAT", Hydraulics = "FO_TEST_HYD_QTY", Oxygen = "FO_TEST_OXYGEN",
        Autopilot = "FO_TEST_AUTOPILOT", Touchscreen = "FO_TEST_TOUCHSCREEN";

    public static readonly IReadOnlySet<string> Keys = new HashSet<string>(StringComparer.Ordinal)
    {
        StandbyPower, VoiceRecorder, ApuFire, PitotHeat, Hydraulics, Oxygen, Autopilot, Touchscreen,
    };

    public static bool Handles(string key) => Keys.Contains(key);

    // ---- measured 2026-12-16 (MSFS 2020) ----
    /// <summary>The green LED lights 0.5 to 0.7 s into Test and stays lit while the switch is there (about 3 s).</summary>
    public const int StandbyLedWatchMs = 3000;
    /// <summary>The CVR test light lights about 4 s into the 5.5 s hold and goes out about 0.5 s after it.</summary>
    public const int CvrLightWatchMs = 7000;
    /// <summary>The APU fire light lights about 2.7 s after the knob goes to On, stays about 3 s, is out by 5.7 s.</summary>
    public const int ApuFireWatchMs = 7500;
    /// <summary>P/S COLD clears about 0.25 s after both pitot buttons go on.</summary>
    public const int PitotColdWatchMs = 3000;
    /// <summary>How long the autopilot may take to engage, and to drop after the yoke disconnect.</summary>
    public const int AutopilotWatchMs = 5000;
    public const int WatchStepMs = 250;

    public static async Task<bool> RunAsync(string key, IC680TestHost host, CancellationToken stop)
    {
        switch (key)
        {
            case StandbyPower: return await StandbyPowerAsync(host, stop);
            case VoiceRecorder: return await LampTestAsync(host, stop, "C680_CVR_TEST", 1, "C680_CVR_IND", CvrLightWatchMs,
                "Voice recorder test", "the test light did not light");
            case ApuFire: return await ApuFireAsync(host, stop);
            case PitotHeat: return await PitotHeatAsync(host, stop);
            case Hydraulics: return await HydraulicsAsync(host, stop);
            case Oxygen: return await OxygenAsync(host, stop);
            case Autopilot: return await AutopilotAsync(host, stop);
            case Touchscreen: return await host.RunTouchscreenTestsAsync(stop);
            default: return false;
        }
    }

    // Reads the keys every WatchStepMs for up to ms, asking for fresh reads each time; stops early when done says so.
    private static async Task Watch(IC680TestHost host, string[] keys, int ms, Func<bool> done, CancellationToken stop)
    {
        for (int t = 0; t < ms; t += WatchStepMs)
        {
            host.Refresh(keys);
            await Task.Delay(WatchStepMs, stop);
            if (done()) return;
        }
    }

    private static async Task<bool> StandbyPowerAsync(IC680TestHost host, CancellationToken stop)
    {
        if (!await host.WriteAsync("C680_STBY_PWR", C680FoProcedures.StandbyTest)) return false;
        bool green = false, amber = false;
        await Watch(host, new[] { "C680_STBY_LED_G", "C680_STBY_LED_A" }, StandbyLedWatchMs, () =>
        {
            green |= host.Read("C680_STBY_LED_G") > 0.5;
            amber |= host.Read("C680_STBY_LED_A") > 0.5;
            return green;
        }, stop);
        host.Say(StandbyResult(green, amber));
        return true;
    }

    /// <summary>The standby power test's line: passed on the green light, failed otherwise. Pure.</summary>
    internal static string StandbyResult(bool green, bool amber)
        => green ? "Standby power test: passed." : amber ? "Standby power test: failed: amber light." : "Standby power test: failed: no green light.";

    // A press whose lamp must light: passed when it does within the watch.
    private static async Task<bool> LampTestAsync(IC680TestHost host, CancellationToken stop, string key, int value, string lamp,
        int watchMs, string name, string failure)
    {
        if (!await host.WriteAsync(key, value)) return false;
        bool lit = false;
        await Watch(host, new[] { lamp }, watchMs, () => lit |= host.Read(lamp) > 0.5, stop);
        host.Say(lit ? $"{name}: passed." : $"{name}: failed: {failure}.");
        return true;
    }

    private static async Task<bool> ApuFireAsync(IC680TestHost host, CancellationToken stop)
    {
        if (!await host.WriteAsync("C680_APU_KNOB", C680FoProcedures.KnobOn)) return false;
        bool lit = false, outAfter = false;
        await Watch(host, new[] { "C680_APU_FIRE" }, ApuFireWatchMs, () =>
        {
            bool now = host.Read("C680_APU_FIRE") > 0.5;
            if (now) lit = true;
            else if (lit) outAfter = true;
            return outAfter;
        }, stop);
        host.Say(ApuFireResult(lit, outAfter));
        return true;
    }

    /// <summary>The APU fire-detect self-test: the light flashes on, then out. Pure.</summary>
    internal static string ApuFireResult(bool lit, bool outAfter)
        => !lit ? "APU fire test: failed: the fire light did not light."
            : !outAfter ? "APU fire test: failed: the fire light stayed lit." : "APU fire test: passed.";

    private static async Task<bool> PitotHeatAsync(IC680TestHost host, CancellationToken stop)
    {
        double clear = double.NaN;
        await Watch(host, Array.Empty<string>(), PitotColdWatchMs, () =>
            (clear = C680FoStateEvaluator.CasAbsent(host.Cas, C680FoStateEvaluator.CasMessage.PitotCold)) > 0.5, stop);
        if (double.IsNaN(clear)) return false;   // the CAS is not read: nothing to say either way
        host.Say(clear > 0.5 ? "Pitot heat check: passed." : $"Pitot heat check: failed: {C680FoStateEvaluator.CasMessage.PitotCold} still shown.");
        return true;
    }

    private static async Task<bool> HydraulicsAsync(IC680TestHost host, CancellationToken stop)
    {
        double qty = double.NaN;
        await Watch(host, new[] { "C680_HYD_QTY" }, 2000, () => !double.IsNaN(qty = host.Read("C680_HYD_QTY")), stop);
        if (double.IsNaN(qty)) return false;
        host.Say(HydraulicsResult(qty, C680VendorLimits.HydraulicQuantity(host.NormalChecklists)));
        return true;
    }

    /// <summary>"Hydraulic quantity: 302 cubic inches, passed." against the vendor's own range; the reading alone when the
    /// range is not known. Pure.</summary>
    internal static string HydraulicsResult(double cubicInches, (double Min, double Max)? range)
    {
        string words = C680FoWords.HydraulicQuantity(cubicInches)!;
        if (range is not { } r) return $"Hydraulic quantity: {words}.";
        if (cubicInches < r.Min) return FormattableString.Invariant($"Hydraulic quantity: failed: {words}, below {r.Min:0}.");
        if (cubicInches > r.Max) return FormattableString.Invariant($"Hydraulic quantity: failed: {words}, above {r.Max:0}.");
        return $"Hydraulic quantity: passed, {words}.";
    }

    private static async Task<bool> OxygenAsync(IC680TestHost host, CancellationToken stop)
    {
        string[] keys = { "C680_OXY_L_PSI", "C680_OXY_R_PSI", "C680_OXY_TWO", "C680_OAT" };
        await Watch(host, keys, 2000, () => !double.IsNaN(host.Read("C680_OXY_L_PSI")), stop);
        double left = host.Read("C680_OXY_L_PSI"), right = host.Read("C680_OXY_R_PSI"), oatC = host.Read("C680_OAT");
        bool two = host.Read("C680_OXY_TWO") > 0.5;
        double tempF = double.IsNaN(oatC) ? double.NaN : oatC * 9 / 5 + 32;
        double? full = double.IsNaN(tempF) ? null : C680VendorLimits.OxygenFullPsi(host.NormalChecklists, tempF);
        string? words = C680FoWords.Oxygen(left, right, two, full, tempF);
        if (words == null) return false;
        // A read, not a pass or fail: the vendor's table is a full-bottle servicing table, and the aircraft as loaded reads
        // about half of it (measured 2026-12-16: 953 psi at 81 °F against 1850).
        host.Say($"Oxygen pressure: {words}.");
        return true;
    }

    private static async Task<bool> AutopilotAsync(IC680TestHost host, CancellationToken stop)
    {
        // The flight directors as found: engaging the autopilot turns them on, and they are put back after.
        double fdL = host.Read("C680_AP_FD_L"), fdR = host.Read("C680_AP_FD_R");
        if (!await host.WriteAsync("C680_AP_MASTER", 1)) return false;
        bool engaged = false, off = false, disconnected = false;
        try
        {
            await Watch(host, new[] { "C680_AP_MASTER" }, AutopilotWatchMs, () => engaged = host.Read("C680_AP_MASTER") > 0.5, stop);
            if (engaged)
            {
                disconnected = true;
                await host.WriteAsync("C680_AP_DISC", 1);
                await Watch(host, new[] { "C680_AP_MASTER" }, AutopilotWatchMs, () => off = host.Read("C680_AP_MASTER") < 0.5, stop);
            }
        }
        finally
        {
            // A Stop inside the test puts back what it changed: the autopilot it engaged is disconnected with the
            // yoke button (unless that press was made or the autopilot was seen off), and the flight directors as found.
            if (stop.IsCancellationRequested && !disconnected && !off) await host.WriteAsync("C680_AP_DISC", 1);
            if (fdL < 0.5) await host.WriteAsync("C680_AP_FD_L", 0);
            if (fdR < 0.5) await host.WriteAsync("C680_AP_FD_R", 0);
        }
        host.Say(AutopilotResult(engaged, off, C680FoStateEvaluator.CasAbsent(host.Cas, C680FoStateEvaluator.CasMessage.AutopilotFail)));
        return true;
    }

    /// <summary>
    /// The autopilot test: its own self-test result is the CAS AP FAIL advisory (measured 2026-12-16: the autopilot
    /// engages even with AP FAIL posted, so engaging proves nothing on its own); the engage and the yoke disconnect are
    /// checked too. Pure.
    /// </summary>
    internal static string AutopilotResult(bool engaged, bool disengaged, double apFailClear)
    {
        if (apFailClear < 0.5) return $"Autopilot test: failed: {C680FoStateEvaluator.CasMessage.AutopilotFail} shown.";
        if (!engaged) return "Autopilot test: failed: the autopilot did not engage.";
        if (!disengaged) return "Autopilot test: failed: the yoke disconnect did not disengage it.";
        return double.IsNaN(apFailClear) ? "Autopilot test: engaged and disengaged; the CAS was not read." : "Autopilot test: passed.";
    }
}
