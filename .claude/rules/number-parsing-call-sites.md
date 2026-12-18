---
paths:
  - "MSFSBlindAssist/Utils/NumberParsing.cs"
---
# Rules whose code mirrors NumberParsing

MIRRORS: copied word for word from sim-toolbar.md, whose globs leave NumberParsing.cs out: the panel reader copies `TryParseTyped`'s rule in JavaScript. Change both together (ClaudeContextBudgetTests checks).

- [TBAR-10] A number box takes typed text only through `A.typedNumber`, which mirrors `NumberParsing.TryParseTyped` (CORE-17): a comma or a point is the decimal separator, and text that could be a thousands group is REFUSED, never guessed. Change the two together. Full: docs/invariants/sim-toolbar.md#tbar-10
