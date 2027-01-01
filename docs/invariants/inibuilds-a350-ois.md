# iniBuilds A350 rules, the OIS's dialogs and panels — rules in full

Each section is the complete text of one rule. Its one-line form, under the same ID, is in `.claude/rules/inibuilds-a350-ois.md`, which Claude Code loads when it reads the OIS agent, the window's shell or their tests. Background: [inibuilds-a350.md](../inibuilds-a350.md) ("The OIS").

## A350-65

- A dialog or panel the OIS opens over a page is titled by an item whose key starts `ois-panel:`, one of its own even where two share a title: the window (`FbwEfbForm`) takes the focus into it, and back, by that key alone. One that covers its page is in `A.isModal` and read alone; `.paused-overlay` (RESUME FLIGHT) is always read, first.

- **The title.** The window (`FbwEfbForm`, `panel`) finds a newly opened dialog or panel by the `ois-panel:` key alone: it says the item's words, puts the focus on the first control after it, and goes back to the key pressed once it closes. Without one nothing is said and the focus stays behind (Terml Chart's AIRPORT MANAGEMENT, live 2026-12-24). A panel that follows another keeps the first one's way back.
- **Still loading.** CHARTS of an airport just chosen holds the airport's code alone for a second (live 2026-12-25), so the first control after its title was "Previous page, dimmed". Until a category is there its title ends in ", loading" (`A.chartsLoading`, ten seconds at the most); the window keeps the focus on such a title and says it whole and goes in once it no longer ends so, unless the pilot has moved on.
- **No way back known.** A panel that was open before the window first read the page closes onto the page's title.
- **A key of its own.** Terml Chart's airport list and the panel its title opens are both titled "AIRPORT MANAGEMENT". With one key the window would take the second for the first still open; they are `ois-panel:AIRPORT MANAGEMENT` and `ois-panel:airports`. CHARTS is `ois-panel:charts`, as its words are the airport's.
- **Read alone or not.** The runway dialog, a question and a charts panel (`.charts-panel`, drawn over the whole Terml Chart page) are read alone; the charts pop-ups (`.charts-popup`) and a choice list are read first, the page after them. The pause overlay (`.paused-overlay`) lies over all of them and is always read, first: it holds RESUME FLIGHT.
- **What the OIS answers.** AIRPORT MANAGEMENT's box takes its code as it is left (a blur, sent when the view sends none). The airport's name comes after the code, so a code beside the old name is no answer yet (`A.settleAirport`); then the slot is said, queued, as an `ois-toast:` line, or its refusal as a `set-not-taken:` line, as on the tablet. Neither takes the focus.

Pinned in `charts-panels.test.js` and `efb-shell.test.js`.
