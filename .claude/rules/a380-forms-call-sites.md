---
paths:
  - "MSFSBlindAssist/Forms/FBWA380/**"
---
# Coherent socket rule for the A380 forms

MIRRORS: copied word for word from troubleshooting.md, whose globs leave the A380 forms that build Coherent clients out; change both together (ClaudeContextBudgetTests checks).

- [DBG-9] Coherent GT allows only ONE inspector socket per page for ANY aircraft using it — never open a second client against a view another client already holds; share the connection. Full: docs/invariants/troubleshooting.md#dbg-9

Mirrored from sim-tablet.md (it governs how the shared tablet window, FbwEfbForm.cs, takes a set's answer; change it there and here together):
- [STAB-18] The sim tablet's reader answers each set (`A.answerSet`: "set", "set:" and the value landed on, "refused", "unsure"), and `FbwEfbForm` says "Set ... to ..." only on that answer (`TakeSetAnswer`): a set not taken is always said, by name, never with a value, and the tablet's own value put back. Only `ForSimTablet` has `AnswersSets`. Full: docs/invariants/sim-tablet.md#stab-18
