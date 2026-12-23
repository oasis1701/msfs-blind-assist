---
paths:
  - "MSFSBlindAssist/Forms/**/FbwEfbForm*.cs"
  - "tools/flypad-shell-test/**"
---
# Shared EFB shell: choice groups

Loaded when Claude reads matching code. Background: docs/flypad.md. Full text of each rule: docs/invariants/flypad-choices.md. Split from flypad.md, which is at its size budget.

- [FPD-14] A `radiogroup` element (opt-in; only the C680 EFB reader stamps one) posts its set only after the pilot stops on a choice for `RG_SETTLE_MS`, never on each `change`: focus-mode arrows move the checked radio and fire one per step, and each would act on the device. Coming back to the device's own value posts nothing. Full: docs/invariants/flypad-choices.md#fpd-14
