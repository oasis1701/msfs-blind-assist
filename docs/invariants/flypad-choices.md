# Shared EFB shell, choice groups: full text of the rules

The one-line rules are in `.claude/rules/flypad-choices.md`; background in [flypad.md](../flypad.md).

## FPD-14

- The shell renders an element with `controlType: 'radiogroup'` and `options` as one `<fieldset>` (its `text` the legend) holding one radio per option, the one equal to `value` checked. Only an agent that stamps the type gets one (the C680 EFB reader, for a setting's choices, 2026-12-03); every other agent's elements render as before, and the list-mode fallback shows it as a choice field ("type a value"), as it does a select.
- In NVDA's focus mode the arrow keys move the checked radio, and Chromium fires `change` on each step. Each set acts on the device (a C680 setting is a press of the EFB's own choice button), so arrowing from Metric past Imperial would have switched the units on the way. `rgChanged` therefore posts one set `RG_SETTLE_MS` (400 ms) after the last change, with the choice then checked, and posts nothing when that choice is the device's own value (`fs._val`, kept current by each render). While a choice is settling, a render never puts the old value back; once nothing is settling, the group follows the device. The same arrow behaviour applies to a `<select>` (`sel`), which posts on every `change` today; that is logged for the other tablets separately. Pinned by `tools/flypad-shell-test/efb-shell.test.js`. → [flypad.md](../flypad.md)
