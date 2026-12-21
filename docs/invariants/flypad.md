# FlyByWire flyPad EFB (A320 and A380) — rules in full

Each section is the complete text of one rule. Its one-line form, under the same ID, is in `.claude/rules/flypad.md`, which Claude Code loads when it reads matching code. Background: [flypad.md](../flypad.md).
The text is verbatim from CLAUDE.md as of `1f37801a`; a trailing "→ doc" pointer is the original's. Cross-references such as "the bullet below", "above" or "under Core" point at CLAUDE.md's old single list, whose rules now live in several files: search `docs/invariants/` for the rule's key name to find it.

## FPD-1

- A control with no native `<input>`/click handler that can only be driven by an L:var write must NOT be wired through the injected agent — `SimVar.SetSimVarValue` silently no-ops from inside an injected agent function (Coherent restriction); expose it as an app-side panel control instead. → [flypad.md](../flypad.md)

## FPD-2

- Never render the flyPad scrape as native WinForms controls — only a WebView2 HTML document gives NVDA full browse mode; headings and static text are otherwise unreachable. The one exception is the silent list mode `FbwEfbForm.CreateControlFor` builds when WebView2 fails to initialise (no user toggle); MD11-13 governs how it shows a disabled control. → [flypad.md](../flypad.md)

Corrected 2026-10-08: names the WebView2-failed list mode, which the rule's "never" did not allow for. Evidence: `FbwEfbForm` (its "LIST MODE (silent fallback)" design note and `CreateControlFor`), and MD11-13's full text on that fallback.

## FPD-3

- Never wipe and rebuild the flyPad WebView2 DOM every poll (`innerHTML` replace) — that steals screen-reader focus; use the keyed in-place reconcile only. → [flypad.md](../flypad.md)

## FPD-4

- The flyPad reconcile key must be element CONTENT, not the scrape idx — idx is unstable across pages/sub-tabs and re-stamped from 1 every scrape, causing cross-tab node collisions. → [flypad.md](../flypad.md)

## FPD-5

- The reconcile key must strip dynamic state suffixes (`(active)`/`(called)`/`(selected)`) — keying on the full label destroys+rebuilds the node the instant its state changes, throwing NVDA's focus off the control the user just activated. → [flypad.md](../flypad.md)

## FPD-6

- Wheel Chocks/Safety Cones are READ-ONLY status (no click handler in FBW source) — never make them clickable; there is no setter, they only turn green when ground equipment is actually placed. → [flypad.md](../flypad.md)

## FPD-7

- The Ground Payload/Fuel builders must own (suppress) every non-actionable section child, the CG-chart card, and all tooltip nodes — a flat positional scrape otherwise flattens the W&B table/fuel schematic into unreadable fragments. → [flypad.md](../flypad.md)

## FPD-8

- `setValue` on a flyPad SimpleInput must end with `blur()` — FBW commits (clamp + write to the sim) only in its `onBlur` handler, not on React onChange; a plain value-set silently fails to reach the sim. A real Enter commits only because FBW's `keypress` listener (keyCode 13) blurs the field; the agent's synthetic Enter keydown/keyup match no listener and commit nothing, so never drop the blur in their favour. → [flypad.md](../flypad.md)

Corrected 2026-10-11: the rule said FBW "commits on Enter/blur", which reads as if either were enough. Evidence: FBW's `SimpleInput` in the installed A320 and A380 flyPad bundles (`EFB/efb.js`) wires `onBlur: onFocusOut`, which calls `props.onBlur` with the constrained value, and its only Enter handling is a root `keypress` listener that calls `blurInputField()`. The agent's own comment in `A.setValue` (`coherent-flypad-agent.js`) has said since 2026-06-11 that the blur is the load-bearing commit step and the Enter dispatches have no observable effect on SimpleInput.

## FPD-9

- Suppress the "Fill … from SimBrief" controls' caption tooltip and icon button (never the value input) on the Ground Payload/Fuel pages — the user imports via the Dashboard instead. → [flypad.md](../flypad.md)

## A380-3

- Never implement the FBW flyPad pushback controls — Robin's team uses GSX for pushback; this is a permanent decision. → [a380x.md](../a380x.md)

Moved 2026-10-08 from docs/invariants/a380-systems.md: the code is the flyPad agent's, which the A320 and A380 share. The ID keeps its prefix.

## FPD-10

- `FbwEfbForm`'s list mode, the silent WinForms fallback when WebView2 fails (`CreateControlFor`, `ApplyDisabledInPlace`), honours a disabled control without disabling it: the control stays focusable, its label carries `DimmedSuffix` (", dimmed"), and activating it says "Unavailable" and posts nothing; never `Enabled = false`, which would take it out of the tab order. List mode dims EVERY control while the browser shell dims buttons and links only, on purpose; never harmonize the two. No test covers list mode, and FPD-2 only names it. → [flypad.md](../flypad.md)

Split from MD11-13 on 2026-10-09: one mechanism per ID. It is a flyPad rule because `FbwEfbForm` is the shell the flyPad, the PMDG EFB and the MD-11 EFB share.

## FPD-11

- FBW reports most flyPad failures through react-toastify pop-ups, each closed by its own `autoClose`: 250 ms, 750 ms, 1 s or 5 s (both bundles, 2026-10-23). A poll every ~400–600 ms misses the short ones and, before this rule, read the ones it caught as a plain text line plus an icon-only "close" button that nothing spoke, so a 5-second takeoff-calculation error came and went unheard. Read them ONLY through the agent's MutationObserver (`A.watchToasts`, installed with the agent, disconnecting a previous install's observer; it watches FBW's `.Toastify` container, never the whole body, and follows a re-mounted one at each scrape) and the notice list `A.noticeItems` prepends to every scrape, and skip the `.Toastify` subtree in both `enumerate` passes so nothing reads twice. An `error` notice stays (with a "Dismiss: <message>" button; the shell moves focus off it when it goes) until dismissed or until `A.notePress` sees the control that raised it pressed or typed into again (matched by node, never label: the Takeoff and Landing pages both have a "Calculate"; a control FBW has unmounted is let go at the next scrape, and a toast react-toastify lets in from its `limit={2}` queue, added in the batch that removed another, has no origin, so only Dismiss clears it, and so does an error arriving more than `NOTICE_ORIGIN_MS` (1 s) after the last press, such as a failed download, which may follow an unrelated press made meanwhile); every other type is listed for `NOTICE_FLASH_MS`, long enough for a poll to carry it once. Notices are keyed (`notice:<id>`) so a repeat of the same text is a new notice the form speaks again; `CoherentEFBClient` forwards that `key`. A re-install takes over the previous agent's notices and counter: the client re-installs over a LIVE agent after one slow scrape, and a restarted counter would reuse a key the form has already spoken, silencing the next error. It also counts on from the previous agent's `A._gen`, whose stamps the nodes still carry, and never re-reads a toast an install already caught (`captureToast` marks the node), even one the pilot has dismissed or retried while FBW still shows it. Over `NOTICE_MAX` the oldest non-error goes first, the one just added included. Dismiss buttons use idx `A.NOTICE_IDX_BASE` + id, positive on purpose: `CoherentEFBClient.JsInt` formats with the current culture, whose minus sign may not be ASCII. Pinned by `tools/flypad-settings-test/notices.test.js`. → [flypad.md](../flypad.md)

Added 2026-10-23 after a live session on the A320 and A380 flyPads (takeoff-weight error toast captured; bundles catalogued).

## FPD-12

- `A.inlineErrors` finds the page text FBW shows only while a problem exists by STRUCTURE: a visible heading carrying the `text-utility-red` token (the throttle page's deadzone warning, otherwise `visibility: hidden`), or, on the throttle-calibration page (known by the deadzone `h2.text-utility-red` it always renders, never its translated `h1`), an `h2` right after the `bg-utility-red` strip holding FBW's exclamation-circle icon (`ThrottleConfig.tsx`'s overlap box). Never by any `svg` near an `h2`: in four-axis mode (the A380's default) each axis title is an `h2` whose panel holds the expert-mode pencil icon, and it read as an error until the PR 328 review. Never by colour alone: the overlap `h2` is plain white `py-4 text-center`, identical to the harmless "Remember to configure MSFS to use Axis 1…" note, and red, amber and green also mark destructive buttons, ground-service states and the active ATC frequency. Never by English wording: FBW translates the message ("overlaps with" is `ErrorOverlapMsg`). FBW lists only the first overlap, so fixing it shows the next as a new notice; a dismissed one stays hidden only until FBW hides it. → [flypad.md](../flypad.md)

Added 2026-10-23 with FPD-11; the exclamation icon is used nowhere else in the flyPad bundle.

## FPD-13

- The flyPad Performance tabs Top of Descent and Temperature Correction (shared by the A32NX and the A380) are read card by card. Both lay FBW `Card`s side by side, and the row-wise read zippered them. `A.enumerate` tags every item on those two tabs with its card (`_card`, from `A.performanceCards`: an `<h1>` followed by the bordered body) and its document position (`_dom`), and `A.orderPerformance` reads everything outside a card first, then each card in document order, then the nav rail. The generic passes still do the work, so dropdowns and their open option lists keep working; `A.performanceResults` alone owns its nodes (the result card's blocks and the results table) and emits one line per result.
- `A.performanceLabel` names an input from its own label (the nearest ancestor whose first child is a `<p>`), from its column title where a row of bare cells sits under a row of titles (the manual ground speed table, whose first title alone carries the row number), or from the card's title and a number (the published altitudes, which have no label), and names a SYNC, DESYNC or X button for its field ("Current Altitude: SYNC", "Angle: Clear") with a stable `key` (`perf:sync:<field>`, `perf:clear:<field>`). The key is the point: FBW flips the altitude button's text SYNC to DESYNC (#10981), up to three buttons on the page read SYNC, and the shell keys an item on its label unless the agent stamps a key ([FPD-5], [MD11-13]), so a press rebuilt the button under the pilot's focus and could land the focus on another SYNC. A calculation row's SYNC shows that it is on by its fill alone (`bg-theme-highlight` with no hover swap) and reads "(active)".
- Match structure and the router href (`/performance/top-of-descent`, `/performance/temperature-correction`), never FBW's wording, which is translated; only SYNC, DESYNC and X are matched as text, because FBW hard-codes them in English. The Takeoff and Landing calculators (A32NX only) are left to the generic passes: `A.performanceCards` is not run for them.
- Captured live on the A380X, FBW `8a1532f93`, 2026-11-20 (six fixtures, `tools/flypad-settings-test`, `performance.test.js`); the calculation row's SYNC, a second ground speed row and a two-result card show only in states the ground capture could not reach, and are built from FBW's source in the tests. → [flypad.md](../flypad.md)

## FPD-14

- The shell renders an element with `controlType: 'radiogroup'` and `options` as one `<fieldset>` (its `text` the legend) holding one radio per option, the one equal to `value` checked. Only an agent that stamps the type gets one (the C680 EFB reader, for a setting's choices, 2026-12-03); every other agent's elements render as before, and the list-mode fallback shows it as a choice field ("type a value"), as it does a select.
- In NVDA's focus mode the arrow keys move the checked radio, and Chromium fires `change` on each step. Each set acts on the device (a C680 setting is a press of the EFB's own choice button), so arrowing from Metric past Imperial would have switched the units on the way. `rgChanged` therefore posts one set `RG_SETTLE_MS` (400 ms) after the last change, with the choice then checked, and posts nothing when that choice is the device's own value (`fs._val`, kept current by each render). While a choice is settling, a render never puts the old value back; once nothing is settling, the group follows the device. The same arrow behaviour applies to a `<select>` (`sel`), which posts on every `change` today; that is logged for the other tablets separately. Pinned by `tools/flypad-shell-test/efb-shell.test.js`. → [flypad.md](../flypad.md)

## A380C-12

- Never widen the flyPad Dashboard's column-first read order to other EFB pages without evidence a specific page is jumbled — a blind global split would break single-column pages. → [a380x.md](../a380x.md)

Moved 2026-10-09 from docs/invariants/a380-coherent.md: the code is the flyPad agent's (`coherent-flypad-agent.js`), which the A32NX and the A380 share. The ID keeps its prefix.

## A380C-14

- `buildSettingsLines` must return null (defer to the generic pass) when it finds no recognizable control in a region, rather than rendering an owned-but-blank page — this is the safety net for layouts the builder doesn't recognize. → [a380x.md](../a380x.md)

Moved 2026-10-09 from docs/invariants/a380-coherent.md: the code is the flyPad agent's (`coherent-flypad-agent.js`), which the A32NX and the A380 share. The ID keeps its prefix.

## A380C-15

- Door-tile precise names must never trust the FBW enum DIGIT alone — it can be wrong (index 9 "Main4Right" is actually Main Door 5 Right); always parse the handler comment's enum NAME, falling back to column-based Left/Right only when the enum can't be parsed. → [a380x.md](../a380x.md)

Moved 2026-10-09 from docs/invariants/a380-coherent.md: the code is the flyPad agent's (`coherent-flypad-agent.js`), which the A32NX and the A380 share. The ID keeps its prefix.

## A380C-16

- `A.DOOR_NAMES` (flyPad agent) must be kept in sync with each aircraft def's `_doorDefs` table — the flyPad label and the spoken door name must agree. → [a380x.md](../a380x.md)

Moved 2026-10-09 from docs/invariants/a380-coherent.md: the code is the flyPad agent's (`coherent-flypad-agent.js`, its A320 and A380 entries) and each definition's `_doorDefs`; its mirrors in `a32nx-fenix.md` and `a380-systems.md` point here now (since 2026-10-10 one mirror, in `flypad-call-sites.md`, over both definitions). The ID keeps its prefix.
