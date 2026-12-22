---
paths:
  - "MSFSBlindAssist/Resources/coherent-c680-*.js"
  - "MSFSBlindAssist/Resources/coherent-gtc-agent.js"
  - "MSFSBlindAssist/Forms/Citation680/**"
  - "MSFSBlindAssist/Aircraft/Citation680/C680GtcRows.cs"
  - "tools/c680-efb-test/*.js"
  - "tests/MSFSBlindAssist.Tests/**/*C680Gtc*.cs"
---
# Skyward Citation Sovereign+ (C680) page-reading rules

How the C680's Coherent agents read the touchscreens (GTC), the vendor EFB and the MFD synoptics. The aircraft's other rules: citation680.md. Full text of each rule: docs/invariants/citation680-agents.md.

- [C680-6] The GTC agent reads only the layer the pilot can touch: liveness is per `.gtc-view` (skip `hidden`, `occlude-hidden`, close animations, and every view but the topmost live popup); rect checks are useless. Full: docs/invariants/citation680-agents.md#c680-6
- [C680-7] GTC labels and rows are built from TEXT NODES, never leaf elements; adjacent text nodes join with no separator while a `<br>` keeps its space. Full: docs/invariants/citation680-agents.md#c680-7
- [C680-8] A flight-plan leg is ONE row, " (menu)" when it has boxes; its altitude and FPA/speed boxes sit unlisted after every listed button in `A._buttons`, reached by the leg's LABEL (`A.legBoxes`, `A.legBox`, the context menu), never a held index. Full: docs/invariants/citation680-agents.md#c680-8
- [C680-29] A leg's altitude display means what the WT G3000 v2 source says (`FlightPlanLegData.isAltitudeCyan`, `altDescDisplay`: cyan designated, `-unused` no constraint), never colours guessed from other Garmins. Full: docs/invariants/citation680-agents.md#c680-29
- [C680-9] A choice button or a state-word toggle reads ", selected" when `toggle-status-bar-on`; only a real toggle reads ", on"/", off" (never "On, on"). Full: docs/invariants/citation680-agents.md#c680-9
- [C680-30] A GTC group title is only a `<label>` or a class ending in `title` placed before the group's first button; "-label" classes are value captions, never titles. Full: docs/invariants/citation680-agents.md#c680-30
- [C680-10] Marks the GTC and EFB agents leave on page elements (`__msfsbaGroupTitle`, `__msfsbaPair`, `__msfsbaLayer`, `scrapeId`) start from a RANDOM value per install: they outlive a re-installed agent, and counting from 0 or 1 hid content. Full: docs/invariants/citation680-agents.md#c680-10
- [C680-11] The EFB agent reads Checklists through its own reader over ONE `.cl-checklist-group`, never the whole-page walk (every category is pre-rendered, about 9,800 elements). Full: docs/invariants/citation680-agents.md#c680-11
- [C680-31] The EFB agent's reading order is by column, keyed on the column's LEFT EDGE, never its DOM index. Full: docs/invariants/citation680-agents.md#c680-31
- [C680-32] An icon-only EFB button is named from `data-tip`, `title` or `aria-label`. Full: docs/invariants/citation680-agents.md#c680-32
- [C680-33] An EFB press finds its control by the idx stamped on its element, never by list position; a control gone from the latest read answers "none". Full: docs/invariants/citation680-agents.md#c680-33
- [C680-34] A greyed-out EFB control (`isDisabled`: the vendor's `disabled` and its card classes) reads dimmed and is refused, never pressed. Full: docs/invariants/citation680-agents.md#c680-34
- [C680-13] The synoptic diagrams are unclassed SVG tspans read by GROUP ID and colour (green `#00BF4A` = powered/running/open); the strip's HYDRAULICS and ELECTRICAL values are read by class, never position. Full: docs/invariants/citation680-agents.md#c680-13
- [C680-52] A Display scroll presses the touchscreen's controls found in its live tree: the page with `isControlling<Part>` (`openController`, opened by the home button whose handler names it) and the button bar's arrows (`scrollArrow`); never a fixed page or button list. It leaves the page open: closing it hands the inset back to the active leg. Full: docs/invariants/citation680-agents.md#c680-52
- [C680-17] Walking the touchscreens in flight never presses a choice button, a pane selector, a system test, Nav Source or Bearing, or anything inside a popup; revert a relabelled button by its POSITION, not its label. Full: docs/invariants/citation680-agents.md#c680-17
- [C680-55] A held knob key turns ONE step at a time (`C680GtcRows.KnobTurns`): a key that repeats while a turn runs is the one next turn, the key's release drops it, and a turn that changed nothing ends the run; never a turn started beside another. Full: docs/invariants/citation680-agents.md#c680-55
