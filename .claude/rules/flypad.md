---
paths:
  - "MSFSBlindAssist/Resources/coherent-flypad-agent.js"
  - "MSFSBlindAssist/Forms/**/FbwEfbForm*.cs"
  - "tools/flypad-shell-test/**"
  - "MSFSBlindAssist/Resources/flypad-shell.html"
  - "MSFSBlindAssist/SimConnect/CoherentEFBClient.cs"
---
# FlyByWire flyPad EFB (A320 and A380) rules

Loaded when Claude reads matching code. Background: docs/flypad.md. Full text of each rule: docs/invariants/flypad.md.

- [FPD-1] A control drivable only by an L:var write must not be wired through the injected agent (`SimVar.SetSimVarValue` silently no-ops there); expose it as an app-side panel control instead. Full: docs/invariants/flypad.md#fpd-1
- [FPD-2] Never render the flyPad scrape as native WinForms controls, except the silent list mode `FbwEfbForm.CreateControlFor` falls back to when WebView2 fails ([MD11-13]); only a WebView2 HTML document gives NVDA full browse mode, with headings and static text reachable. Full: docs/invariants/flypad.md#fpd-2
- [FPD-3] Never wipe and rebuild the flyPad WebView2 DOM every poll (`innerHTML` replace), which steals screen-reader focus; use the keyed in-place reconcile only. Full: docs/invariants/flypad.md#fpd-3
- [FPD-4] The flyPad reconcile key must be element CONTENT, never the scrape idx, which is re-stamped every scrape and collides nodes across pages and sub-tabs. Full: docs/invariants/flypad.md#fpd-4
- [FPD-5] The reconcile key must strip dynamic state suffixes (`(active)`/`(called)`/`(selected)`), or a state change rebuilds the node and throws NVDA's focus off the control just activated. Full: docs/invariants/flypad.md#fpd-5
- [FPD-6] Wheel Chocks/Safety Cones are read-only status with no setter or click handler in FBW; never make them clickable. Full: docs/invariants/flypad.md#fpd-6
- [FPD-7] The Ground Payload/Fuel builders must own (suppress) every non-actionable section child, the CG-chart card and all tooltip nodes, or the scrape flattens into unreadable fragments. Full: docs/invariants/flypad.md#fpd-7
- [FPD-8] `setValue` on a flyPad SimpleInput must end with `blur()`: FBW commits (clamp and sim write) only in its `onBlur` handler, never on onChange, and its Enter path is a `keypress` listener that just blurs, so the agent's synthetic Enter keydown/keyup commit nothing. Never drop the blur for them. Full: docs/invariants/flypad.md#fpd-8
- [FPD-9] On the Ground Payload/Fuel pages, suppress the "Fill ... from SimBrief" caption tooltip and icon button, never the value input; the user imports via the Dashboard instead. Full: docs/invariants/flypad.md#fpd-9
- [FPD-11] Read FBW's react-toastify pop-ups only through the agent's MutationObserver notice list (`A.watchToasts`, `A.noticeItems`), never from the poll, and skip the `.Toastify` subtree in `enumerate`: FBW closes some in 250 ms. An error notice stays until dismissed or retried; others are listed for `NOTICE_FLASH_MS`. Full: docs/invariants/flypad.md#fpd-11
- [FPD-12] Detect a flyPad inline error by structure (`A.inlineErrors`: a `text-utility-red` heading, or the throttle page's h2 right after FBW's `bg-utility-red` icon strip), never by colour alone or English wording: the overlap h2 is styled like the harmless "Remember to configure MSFS" note, and red/amber/green also decorate buttons and states. Full: docs/invariants/flypad.md#fpd-12
- [FPD-13] The flyPad Performance tabs Top of Descent and Temperature Correction are read card by card (`A.orderPerformance`, on `_card`/`_dom` tags) and their SYNC / DESYNC / X buttons get a `key` from `A.performanceLabel`, never one made from the label: FBW flips the altitude button's text SYNC to DESYNC. Match structure and hrefs, never translated text. Full: docs/invariants/flypad.md#fpd-13
- [FPD-14] A `radiogroup` element (opt-in; only the C680 EFB reader stamps one) posts its set only after the pilot stops on a choice for `RG_SETTLE_MS`, never on each `change`: focus-mode arrows move the checked radio and fire one per step, and each would act on the device. Coming back to the device's own value posts nothing. Full: docs/invariants/flypad.md#fpd-14
- [A380-3] Never implement the FBW flyPad pushback controls; pushback is done with GSX, a permanent decision. Full: docs/invariants/flypad.md#a380-3
- [FPD-10] `FbwEfbForm`'s list mode (`CreateControlFor`, `ApplyDisabledInPlace`) keeps a disabled control focusable: label + `DimmedSuffix`, activation says "Unavailable" and posts nothing, never `Enabled = false`. It dims EVERY control while the browser shell dims buttons and links only, on purpose; never harmonize. Full: docs/invariants/flypad.md#fpd-10
- [A380C-12] Never widen the flyPad Dashboard's column-first read order to other EFB pages without evidence a specific page is jumbled; a blind global split breaks single-column pages. Full: docs/invariants/flypad.md#a380c-12
- [A380C-14] `buildSettingsLines` must return null (defer to the generic pass) when it finds no recognizable control in a region, never render an owned-but-blank page. Full: docs/invariants/flypad.md#a380c-14
- [A380C-15] Door-tile names must never trust the FBW enum digit alone (index 9 "Main4Right" is Main Door 5 Right): parse the handler comment's enum NAME, falling back to column Left/Right only when it cannot be parsed. Full: docs/invariants/flypad.md#a380c-15
- [A380C-16] Keep `A.DOOR_NAMES` (flyPad agent) in sync with each aircraft def's `_doorDefs` table, so the flyPad label and the spoken door name agree. Full: docs/invariants/flypad.md#a380c-16

Mirrored from pmdg-efb.md (it governs the shared EFB shell, FbwEfbForm.cs; change it there and here together):
- [PEFB-6] Capture an alert/confirmation card as ONE assertive item and skip its heading/message subtree in the main collect loop; the app must `AnnounceImmediate` a dynamically-injected alert, since WebView2 aria-live isn't reliable for it. Full: docs/invariants/pmdg-efb.md#pefb-6

Mirrored from md11.md (they govern the MD-11 key and `announceChange` handling in the shared EFB shell, FbwEfbForm.cs; change them there and here together):
- [MD11-13] Stepper options come from the FIRST React fiber with `options`, never hand-listed and never past an empty array; a press is the pointer sequence plus `el.click()` and NOTHING ELSE; refuse targets under `pointer-events-none` (`A.isInert`); stamp a stable `key` in the reader, never a shared-shell text heuristic. (more: see full) Full: docs/invariants/md11.md#md11-13
- [MD11-26] The EFB shell speaks a pressed control's changed label ONLY where the reader flags it `announceChange: true` (the two stepper arrows, the tile button, the state tile's ACTION button), never unconditionally and never by suffix or by who was pressed; the per-item `live` hint cannot do this job. Full: docs/invariants/md11.md#md11-26

Mirrored from inibuilds-a350.md (it governs the shared EFB shell's hidden fields, FbwEfbForm.cs; change it there and here together):
- [A350-12] A password box named by label and length: a password input; an OIS field labelled ID, KEY, LOGON, PASSWORD or TOKEN with STREAMER MODE on; a tablet account box, except a 3rd Party one while its Streamer Mode reads off (`A.streamerOff`, fail closed). Its value is never announced, logged or captured, in plain too (`FbwEfbForm.ValueFree`). Full: docs/invariants/inibuilds-a350.md#a350-12

Mirrored from inibuilds-a350-presentation.md (they govern FbwEfbForm.cs's queued OIS toast, lack of questions and key check; change them there and here together):
- [A350-27] Only these interrupt on the A350: a tick's first red E/WD line, PFD flag or ND message (`A350TickSpeech`; `A350InterruptGate`: one per 4 s, an advisory counted), a TCAS RA, V1, Rotate and V2, the pause alerts, a question the OIS or tablet itself shows, an OIS result line; all else, an `ois-toast:` too, is queued (`Announce`). Full: docs/invariants/inibuilds-a350-presentation.md#a350-27
- [A350-34] Neither the OIS nor the tablet window asks a question of its own (D4), whatever a press changes: a press goes as pressed; only a question the aircraft's screen shows is read, first and alone, in its own words. No element (`noquestions.test.js`) nor the shell (`FbwEfbForm`, `CoherentPmdgEfbClient`) carries `confirm`. Full: docs/invariants/inibuilds-a350-presentation.md#a350-34
- [A350-55] A press or a set in the OIS, tablet and FAP windows (`FbwEfbForm.RefusesStalePress`) carries its item's `key`: the agent acts on the item of that key wherever it stands now, else answers `stale` and the window says so. Never act there by number alone (each full read counts from 1 again) nor give two items one key. Full: docs/invariants/inibuilds-a350-presentation.md#a350-55
