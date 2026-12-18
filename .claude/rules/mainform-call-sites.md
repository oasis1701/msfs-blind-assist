---
paths:
  - "MSFSBlindAssist/MainForm*.cs"
---
# Rules for every MainForm partial

MIRRORS: copied word for word from their areas' rule files. They name no code, so they load on every partial; a rule whose code some partials hold is in the call-site file for those. Change both together (ClaudeContextBudgetTests checks).

- [STAB-11] The sim tablet opens from the Extras menu (In-Sim Tablet (FS2024 Native)) for EVERY aircraft, beside an aircraft's own tablet and never in place of it: never gate it per aircraft nor route it through Input Shift+T, which stays the aircraft's own (the owner's decision, 2026-10-19). On MSFS 2020 it says the tablet is MSFS 2024 only. Full: docs/invariants/sim-tablet.md#stab-11
- [TBAR-7] The in-sim toolbar opens from the Extras menu (In-Sim Toolbar (FS2024 Native)) for EVERY aircraft, with no hotkey; opening the window presses nothing in the sim, only choosing a panel does. On MSFS 2020 it says the toolbar is MSFS 2024 only and opens nothing. Full: docs/invariants/sim-toolbar.md#tbar-7
- [SIC-17] Tie each hold-short to the taxiway it FOLLOWS, never the clearance's last; cut on the parser's OWN mask, keep a taxiway repeated across a hold-short as its own step, and map a name the sequence lacks to -1 so it is reported (one exception, a taxiway the route named and left out as crossed: [SITR-10]). Full: docs/invariants/sayintentions-clearance.md#sic-17
- [UPD-7] The automatic startup update check must stay SILENT on failure and when up to date — only the menu item reports those. Full: docs/invariants/updates.md#upd-7
- [CTL-4] The live controller reading is stopped while the Settings dialog is open and restarted from the saved bindings on every close path, and it runs only while at least one button is bound. Full: docs/invariants/controller-buttons.md#ctl-4
