using System.Text.RegularExpressions;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>
/// Plan v2-07 Task 8 (decision D2): the A350's OIS opens on input Alt+T (captain) and input Alt+Shift+T (first officer), the
/// keys the OIS moves to when Shift+T and Ctrl+Shift+T are given to the 2.0.0 EFB tablet (plan v2-08 Task 9 gave them; see
/// A350EfbWindowTests). Source scans, as the neighbors do: a registration and a dispatch cannot be run without a window handle.
/// </summary>
public class A350OisKeysTests
{
    private const uint Alt = 0x0001, Control = 0x0002, Shift = 0x0004;
    private const uint KeyT = 0x54;

    private static string Source(params string[] path) =>
        File.ReadAllText(Path.Combine(new[] { ClaudeContextBudgetTests.RepoRoot(), "MSFSBlindAssist" }.Concat(path).ToArray()));

    /// <summary>The text from <paramref name="from"/> up to (not including) <paramref name="to"/>.</summary>
    private static string Between(string source, string from, string to)
    {
        int a = source.IndexOf(from, StringComparison.Ordinal);
        Assert.True(a >= 0, "not found: " + from);
        int b = source.IndexOf(to, a + from.Length, StringComparison.Ordinal);
        Assert.True(b > a, "not found after it: " + to);
        return source[a..b];
    }

    private static string InputActivation(string manager) =>
        Between(manager, "private void ActivateInputHotkeyMode()", "private void DeactivateInputHotkeyMode(");

    private static string InputDeactivation(string manager) =>
        Between(manager, "private void DeactivateInputHotkeyMode(", "private void TriggerHotkey(");

    private static string InputDispatch(string manager) =>
        Between(manager, "else if (inputHotkeyModeActive)", "private void ActivateOutputHotkeyMode()");

    /// <summary>A modifier expression ("MOD_ALT | MOD_SHIFT", or a named constant that holds one) as its flags.</summary>
    private static uint Flags(string expression, string manager)
    {
        uint total = 0;
        foreach (var part in expression.Split('|', StringSplitOptions.TrimEntries))
        {
            total |= part switch
            {
                "MOD_NONE" => 0u,
                "MOD_ALT" => Alt,
                "MOD_CONTROL" => Control,
                "MOD_SHIFT" => Shift,
                _ => Flags(Regex.Match(manager, @"const uint " + Regex.Escape(part) + @"\s*=\s*([^;]+);").Groups[1].Value, manager),
            };
        }
        return total;
    }

    private static uint Key(string expression, string manager)
    {
        expression = expression.Trim();
        if (expression.StartsWith("0x", StringComparison.Ordinal)) return Convert.ToUInt32(expression[2..], 16);
        var named = Regex.Match(manager, @"const uint " + Regex.Escape(expression) + @"\s*=\s*(0x[0-9A-Fa-f]+|[A-Z_0-9]+);");
        return named.Success ? Key(named.Groups[1].Value, manager) : 0xFFFF;   // VK_OEM_4 and kin: no letter key
    }

    private sealed record Registration(string Id, uint Modifiers, uint VirtualKey);

    private static List<Registration> Registrations(string manager) =>
        Regex.Matches(manager, @"^\s*RegisterHotKey\(windowHandle,\s*(\w+),\s*([^,]+),\s*([^)]+)\);", RegexOptions.Multiline)
            .Select(m => new Registration(m.Groups[1].Value, Flags(m.Groups[2].Value, manager), Key(m.Groups[3].Value, manager)))
            .ToList();

    [Fact]
    public void Alt_T_and_Alt_Shift_T_are_registered_in_input_mode_and_nowhere_else()
    {
        string manager = Source("Hotkeys", "HotkeyManager.cs");
        var all = Registrations(manager);
        var captain = Assert.Single(all, r => r.Modifiers == Alt && r.VirtualKey == KeyT);
        var firstOfficer = Assert.Single(all, r => r.Modifiers == (Alt | Shift) && r.VirtualKey == KeyT);
        Assert.Equal("HOTKEY_SHOW_A350_OIS", captain.Id);
        Assert.Equal("HOTKEY_SHOW_A350_OIS_FO", firstOfficer.Id);

        // Only input mode registers them, and input mode unregisters them: the keys exist only while input mode is active.
        string activation = InputActivation(manager);
        Assert.Contains("RegisterHotKey(windowHandle, HOTKEY_SHOW_A350_OIS, MOD_ALT, 0x54)", activation);
        Assert.Contains("RegisterHotKey(windowHandle, HOTKEY_SHOW_A350_OIS_FO, MOD_ALT | MOD_SHIFT, 0x54)", activation);
        string deactivation = InputDeactivation(manager);
        Assert.Contains("UnregisterHotKey(windowHandle, HOTKEY_SHOW_A350_OIS);", deactivation);
        Assert.Contains("UnregisterHotKey(windowHandle, HOTKEY_SHOW_A350_OIS_FO);", deactivation);
        Assert.Equal(2, Regex.Matches(manager, @"(?:Un)?[rR]egisterHotKey\(windowHandle, HOTKEY_SHOW_A350_OIS\b").Count);
        Assert.Equal(2, Regex.Matches(manager, @"(?:Un)?[rR]egisterHotKey\(windowHandle, HOTKEY_SHOW_A350_OIS_FO\b").Count);

        // The input-mode dispatch turns each id into its own action, once.
        string dispatch = InputDispatch(manager);
        Assert.Contains("case HOTKEY_SHOW_A350_OIS:", dispatch);
        Assert.Contains("case HOTKEY_SHOW_A350_OIS_FO:", dispatch);
        Assert.Equal(1, Regex.Matches(manager, @"TriggerHotkey\(HotkeyAction\.ShowA350Ois\)").Count);
        Assert.Equal(1, Regex.Matches(manager, @"TriggerHotkey\(HotkeyAction\.ShowA350OisFirstOfficer\)").Count);
        Assert.Contains("ShowA350Ois,", manager);
        Assert.Contains("ShowA350OisFirstOfficer,", manager);

        // Their ids are their own.
        var ids = Regex.Matches(manager, @"private const int (HOTKEY_\w+) = (\d+);").Select(m => (m.Groups[1].Value, m.Groups[2].Value)).ToList();
        Assert.Equal(ids.Count, ids.Select(i => i.Item2).Distinct().Count());
        Assert.Equal(ids.Count, ids.Select(i => i.Item1).Distinct().Count());
    }

    [Fact]
    public void No_other_action_uses_those_keys()
    {
        string manager = Source("Hotkeys", "HotkeyManager.cs");
        var onT = Registrations(manager).Where(r => r.VirtualKey == KeyT).ToList();
        // Alt+T and Alt+Shift+T are the OIS's alone, in either mode; the T keys that were there are all still there, unchanged.
        Assert.Equal(1, onT.Count(r => r.Modifiers == Alt));
        Assert.Equal(1, onT.Count(r => r.Modifiers == (Alt | Shift)));
        Assert.Contains(onT, r => r.Id == "HOTKEY_PMDG_EFB" && r.Modifiers == Shift);
        Assert.Contains(onT, r => r.Id == "HOTKEY_PMDG_EFB_FO" && r.Modifiers == (Control | Shift));
        Assert.Equal(new[] { "HOTKEY_AIRSPEED_TRUE", "HOTKEY_COLD_TEMP_CORRECTION", "HOTKEY_PMDG_EFB", "HOTKEY_PMDG_EFB_FO",
                "HOTKEY_SHOW_A350_OIS", "HOTKEY_SHOW_A350_OIS_FO", "HOTKEY_TAKEOFF_ASSIST", "HOTKEY_TOGGLE_TRIM" },
            onT.Select(r => r.Id).OrderBy(i => i, StringComparer.Ordinal));

        // Nothing outside the manager registers a hotkey in code (MainForm.Dialogs.cs only names the call in a comment).
        foreach (var file in Directory.GetFiles(Path.Combine(ClaudeContextBudgetTests.RepoRoot(), "MSFSBlindAssist"), "*.cs", SearchOption.AllDirectories))
        {
            if (file.EndsWith("HotkeyManager.cs") || file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")) continue;
            foreach (var line in File.ReadAllLines(file))
                Assert.False(line.Contains("RegisterHotKey(") && !line.TrimStart().StartsWith("//"), file + ": " + line.Trim());
        }

        // The two new actions are the A350 OIS's own: no aircraft definition binds them (the A350's window list opens the window
        // itself, through MainForm's ShowA350OisDialog, never through the action).
        foreach (var file in Directory.GetFiles(Path.Combine(ClaudeContextBudgetTests.RepoRoot(), "MSFSBlindAssist", "Aircraft"), "*.cs", SearchOption.AllDirectories))
            Assert.DoesNotContain("HotkeyAction.ShowA350Ois", File.ReadAllText(file));
    }

    [Fact]
    public void On_the_A350_they_open_the_captains_and_the_first_officers_OIS()
    {
        string hotkeys = Source("MainForm.Hotkeys.cs");
        string captain = Between(hotkeys, "case HotkeyAction.ShowA350Ois:", "case HotkeyAction.ShowA350OisFirstOfficer:");
        string firstOfficer = Between(hotkeys, "case HotkeyAction.ShowA350OisFirstOfficer:", "case HotkeyAction.ShowRMP:");
        Assert.Contains("currentAircraft is IniBuildsA350Definition", captain);
        Assert.Contains("ShowA350OisDialog(firstOfficer: false)", captain);
        Assert.Contains("currentAircraft is IniBuildsA350Definition", firstOfficer);
        Assert.Contains("ShowA350OisDialog(firstOfficer: true)", firstOfficer);

        // They open before the sim connects, as the A350's Shift+T does.
        string offline = Between(hotkeys, "var offlineActions = new HashSet<HotkeyAction>", "};");
        Assert.Contains("HotkeyAction.ShowA350Ois,", offline);
        Assert.Contains("HotkeyAction.ShowA350OisFirstOfficer,", offline);

        // Shift+T and Ctrl+Shift+T open the EFB tablet on the A350 now (plan v2-08 Task 9): the OIS is on Alt+T and Alt+Shift+T only.
        string shiftT = Between(hotkeys, "case HotkeyAction.ShowPMDGEFB:", "case HotkeyAction.ShowPMDGEFBFirstOfficer:");
        Assert.Contains("currentAircraft is IniBuildsA350Definition", shiftT);
        Assert.Contains("ShowA350EfbDialog(firstOfficer: false)", shiftT);
        Assert.DoesNotContain("ShowA350OisDialog", shiftT);
        string ctrlShiftT = Between(hotkeys, "case HotkeyAction.ShowPMDGEFBFirstOfficer:", "case HotkeyAction.ShowA350Ois:");
        Assert.Contains("ShowA350EfbDialog(firstOfficer: true)", ctrlShiftT);
        Assert.DoesNotContain("ShowA350OisDialog", ctrlShiftT);

        // The window: its own method (public: the A350's window list opens it), titles unchanged, one client and one window per
        // side, the stale-press check on, both sides.
        string dialogs = Source("MainForm.Dialogs.cs");
        string method = Between(dialogs, "public void ShowA350OisDialog(bool firstOfficer)", "/// <summary>The A350's FAP");
        Assert.Contains("hotkeyManager.ExitInputHotkeyMode();", method);
        Assert.Contains("\"A350 OIS\"", method);
        Assert.Contains("\" (First Officer)\"", method);
        // One builder makes the side's client (plan v2-07 Task 10: with the side's gate), each side's field holds its own.
        Assert.Contains("CoherentPmdgEfbClient.ForA350Ois(firstOfficer)", method);
        Assert.Contains("coherentPmdgEfbFirstOfficer ??= NewOisClient();", method);
        Assert.Contains("coherentPmdgEfbCaptain ??= NewOisClient();", method);
        Assert.Equal(2, Regex.Matches(method, @"RefusesStalePress = true").Count);
        Assert.Equal(2, Regex.Matches(method, @"FocusFollowsPress = true").Count);

        // The PMDG window no longer carries the A350 branch.
        string pmdg = Between(dialogs, "private void ShowPmdgCoherentEfbDialog(bool firstOfficer)", "// The iniBuilds A350's OIS (input Alt+T");
        Assert.DoesNotContain("A350", pmdg);
        Assert.DoesNotContain("ForA350Ois", pmdg);
    }

    [Fact]
    public void On_another_aircraft_they_open_nothing()
    {
        string hotkeys = Source("MainForm.Hotkeys.cs");
        // The neighbor, input Ctrl+Shift+F, says "This aircraft has no extra windows." where the aircraft has no list; the OIS keys
        // say, as Alt+Shift+N does for the SND, that the window is only on the A350. Nothing else happens on another aircraft.
        string captain = Between(hotkeys, "case HotkeyAction.ShowA350Ois:", "case HotkeyAction.ShowA350OisFirstOfficer:");
        string firstOfficer = Between(hotkeys, "case HotkeyAction.ShowA350OisFirstOfficer:", "case HotkeyAction.ShowRMP:");
        foreach (string body in new[] { captain, firstOfficer })
        {
            Assert.Contains("announcer.AnnounceImmediate(\"The OIS window is only on the A350.\");", body);
            Assert.Equal(1, Regex.Matches(body, @"Show\w*Dialog\(").Count);   // the A350's alone
            Assert.Contains("else", body);
        }
        Assert.Contains("This aircraft has no extra windows.", hotkeys);
    }
}
