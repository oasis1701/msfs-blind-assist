namespace MSFSBlindAssist.Aircraft.A350;

/// <summary>An equipment option the cockpit shows its controls for only when fitted (on 2.0.0 shown on the EFB tablet's Settings page).</summary>
/// <param name="Var">The option's L:var, 1 when fitted.</param>
/// <param name="Name">What it is, as a sentence starts it ("Fuel jettison").</param>
/// <param name="ControlIds">The map controls the cockpit hides without it.</param>
/// <param name="Plural">Whether <paramref name="Name"/> takes "are" ("Brake fans").</param>
/// <param name="Tab">The Settings page's tab a tablet capture shows it on, or null where none proves one.</param>
/// <param name="Livery">Whether the livery decides it: greyed on its tab, the tooltip "Option managed by livery"; the pilot cannot
/// switch it there.</param>
public sealed record A350Option(string Var, string Name, IReadOnlyList<string> ControlIds, bool Plural = false, string? Tab = null,
    bool Livery = false)
{
    /// <summary>Its MSFSBA variable key, the status line on its controls' panel.</summary>
    public string Key => "A350_OPT_" + Var;

    /// <summary>Said instead of writing to one of its controls while it is not fitted: an option the livery decides says so and where the
    /// tablet shows it (<see cref="A350Options.LiveryDecides"/>), never that the pilot sets it; a free one where the pilot sets it, only
    /// where a capture proves the place.</summary>
    public string NotFitted => Livery && Tab is { } shown ? A350Options.LiveryDecides(Name, Plural, shown)
        : (Plural ? $"{Name} are not fitted." : $"{Name} is not fitted.")
            + (Tab is { } tab ? $" {(Plural ? "They are" : "It is")} set on the tablet's Settings page, {tab} tab." : "");
}

/// <summary>
/// The options whose controls the cockpit model hides when they are not fitted (their visibility conditions in
/// <c>A350_Interior.behavior.xml</c>). Without the option the aircraft also clears the controls' variables every frame
/// (fuel jettison: <c>UpdateFuelJettison</c>), so a press would only ever "not move". Live 2026-10-26: with
/// <c>INI_OPTION_FUEL_JETTISON</c> 1, ARM and ACTIVE work and the jettison valve opens.
/// </summary>
public static class A350Options
{
    /// <summary>The not-fitted sentence of an option the livery decides, one form for all of them: "&lt;Name&gt; is not fitted: the livery
    /// decides, and the tablet's Settings page shows it on its &lt;Tab&gt; tab."</summary>
    public static string LiveryDecides(string name, bool plural, string tab) =>
        $"{name} {(plural ? "are" : "is")} not fitted: the livery decides, and the tablet's Settings page shows {(plural ? "them" : "it")} on its {tab} tab.";

    /// <summary>The one sentence for a standby navigation display that is not fitted, on every path that says it.</summary>
    public static readonly string StandbyNavigationDisplayNotFitted = LiveryDecides("Standby navigation display", false, "Equipment");

    // On 2.0.0 the options are on the EFB tablet's Settings page (tabs Simulation, Aircraft, Equipment, External, Printer, EFB, Audio,
    // Callout, 3rd Party; live 2026-12-19), no longer on the OIS. Each tab below is the one its label is visible on in the tablet
    // captures of 2026-12-18/19 on the default livery (tools/a350-ois-test/fixtures/efb_settings_<tab>.html, on the a350-v2-compat-c
    // branch; a label on another tab's page is there with data-vis="0"). On its tab each control is either greyed (class "disabled",
    // data-tooltip "Option managed by livery": the livery decides) or free (no tooltip): Fuel Jettison (External) and Brake Fans
    // (Aircraft) switch-button--lg disabled, Standby Nav Display (Equipment) a disabled dropdown, all three "Option managed by livery";
    // HUD (Aircraft) a free switch-button--lg (efb_settings_aircraft_hud_on.html shows it switched on). Another livery may leave an
    // option free: its sentence then says more than is true.
    public static readonly IReadOnlyList<A350Option> All = new[]
    {
        new A350Option("INI_OPTION_FUEL_JETTISON", "Fuel jettison", new[] { "AIRLINER_JETTISON_ARM", "AIRLINER_JETTISON_ACTIVE" },
            Tab: "External", Livery: true),
        new A350Option("INI_OPTION_BRAKE_FANS", "Brake fans", new[] { "AIRLINER_LDG_BRK_HOT" }, Plural: true, Tab: "Aircraft", Livery: true),
        // The standby navigation display (iniBuilds' variable calls it the first officer's ISIS): without it the cockpit hides the
        // second ISIS unit (SKEL_INT_OPTION_FO_ISIS_VISIBILITY_ON/OFF) and its gauge draws nothing. On 2.0.0 the choice is the livery's:
        // the tablet's Settings page shows it on the Equipment tab, greyed ("Standby Nav Display: Covered", the tooltip "Option managed
        // by livery"; INI_OPTION_FO_ISIS 0, live 2026-12-19): the pilot cannot change it.
        new A350Option("INI_OPTION_FO_ISIS", "Standby navigation display", new[]
        {
            "AIRLINER_ISIS_KNOB_BUTTON_2", "AIRLINER_ISIS_LS_2", "AIRLINER_ISIS_MENU_2", "AIRLINER_ISIS_MINUS_2",
            "AIRLINER_ISIS_MODE_2", "AIRLINER_ISIS_PLUS_2", "AIRLINER_ISIS_KNOB_2",
        }, Tab: "Equipment", Livery: true),
        // The HUD (INI_IS_HUD, 1 fitted; the tablet's Settings page, Aircraft tab, "HUD", free for the pilot): it picks the cockpit's
        // HUD skeleton (SKEL_INT_COCKPIT_VISIBILITY_ULR_VIS on (L:INI_IS_HUD) 1 ==, NONULR on 0), the one holding both HUD units, their
        // covers and handles, and the glareshield's HUD keys.
        new A350Option("INI_IS_HUD", "HUD", new[]
        {
            "AIRLINER_FCU_HUD_BRIGHTNESS_LEFT", "AIRLINER_FCU_HUD_BRIGHTNESS_RIGHT", "AIRLINER_FCU_HUD_XWIND_LEFT",
            "AIRLINER_FCU_HUD_XWIND_RIGHT", "INSTRUMENT_FCU_HUD_DECLUTTER_LEFT_IE_ID", "INSTRUMENT_FCU_HUD_DECLUTTER_RIGHT_IE_ID",
            "AIRLINER_HUD_LEFT", "AIRLINER_HUD_RIGHT", "AIRLINER_HUD_HANDLE_LEFT", "AIRLINER_HUD_HANDLE_RIGHT",
        }, Tab: "Aircraft"),
    };

    private static readonly Dictionary<string, A350Option> ByControl =
        All.SelectMany(o => o.ControlIds.Select(id => (id, o))).ToDictionary(p => p.id, p => p.o, StringComparer.Ordinal);

    /// <summary>The option a control needs, or null.</summary>
    public static A350Option? For(string controlId) => ByControl.GetValueOrDefault(controlId);
}
