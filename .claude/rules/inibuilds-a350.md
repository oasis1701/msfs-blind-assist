---
paths:
  - "tools/a350-gen/**"
  - "tools/A350Capture/**"
  - "MSFSBlindAssist.A350Display/**"
  - "MSFSBlindAssist/Aircraft/A350/**"
  - "MSFSBlindAssist/Aircraft/IniBuildsA350*.cs"
  - "MSFSBlindAssist/Forms/A350/**"
  - "tests/MSFSBlindAssist.Tests/A350/**"
  - "MSFSBlindAssist/Resources/coherent-a350-ois-agent.js"
  - "MSFSBlindAssist/Resources/coherent-a350-efb-agent.js"
  - "MSFSBlindAssist/Resources/coherent-a350-fap-agent.js"
  - "MSFSBlindAssist/Resources/coherent-a350-crash-window.js"
  - "tools/a350-ois-test/**"
---
# iniBuilds A350 rules

Loaded when Claude reads matching code. Background: docs/inibuilds-a350.md. Full text of each rule: docs/invariants/inibuilds-a350.md.

- [A350-1] Never write into the sim's memory: the display component (`IA350DisplayEngine`) only reads what the A350's displays show, and the app operates the aircraft only through the sim's inputs (L:var writes, input events, the Coherent WASM_MOUSE_* route). Full: docs/invariants/inibuilds-a350.md#a350-1
- [A350-2] A reading can catch the aircraft mid-change: a draw then comes back `A350DrawCapture.Torn`, a question throws `A350TornReadingException`. Ask once more from a fresh reading (`IA350DisplayEngine.Take`), never report the first; a value that is spoken is believed only once the next reading agrees. Full: docs/invariants/inibuilds-a350.md#a350-2
- [A350-58] A draw with a text `A350TornText.Is` finds is torn too: never shown or spoken, call-outs keep the last reading. `A350ShapesPlace` puts misplaced shapes back. Full: docs/invariants/inibuilds-a350.md#a350-58
- [A350-3] Press an ECP or KCCU key the aircraft resets itself with one write of 1 and no 0 after it (a lone calculator write or the key's own input event): a 1 then 0 sent together land in one frame and do nothing. A key it never resets (`A350Kccu.HeldKeys`: KCCU ND, MFD, MAILBOX, CLR) is held: 1, about 180 ms, then 0. Full: docs/invariants/inibuilds-a350.md#a350-3
- [A350-4] The ND takes mouse input only while the side's KCCU cursor screen is 1 and the MFD only while it is 2: press the side's KCCU ND or MFD key before the Coherent mouse events, sent to the view of the unit showing that display now (`A350UnitClick.SendAsync`). Full: docs/invariants/inibuilds-a350.md#a350-4
- [A350-5] Name a control's positions from its own tooltip expression (which value selects which INI.TOOLTIPS key), never from an assumed numbering: ANN LT counts .1 TEST from value 0, BAT SELECTOR counts .0 EMER 1 from value 0. Full: docs/invariants/inibuilds-a350.md#a350-5
- [A350-6] Type into an OIS field as key events (keydown, keypress, input, keyup per character, then Enter); a bare value set plus input/change shows in the field but COMPUTE ignores it. Full: docs/invariants/inibuilds-a350.md#a350-6
- [A350-7] A key whose input event only animates it while its click code flips the state (the HUD declutter keys) is a selector on that state, written as the click code writes it (`ClickWrites`); its `_Set` moves nothing, so never take a `_Set` that animates for a working press. Full: docs/invariants/inibuilds-a350.md#a350-7
- [A350-8] Tell views apart by what each holds, never by VCockpit number: the six display units by their DU_A350 instruments' guid order, checked by the crash reporter in the third (`A350UnitViews.Resolve`, else nothing clicked); the OIS by its page (`CoherentPmdgEfbClient.A350OisSideProbe`), the tablet by its Index (`A350EfbSideProbe`). Full: docs/invariants/inibuilds-a350.md#a350-8
- [A350-9] Windows' shadow-stack protection stays on in every exe that hosts the display component: never set `CETCompat` to false (`A350AppProtectionTests`). The component needs no protection switched off. Full: docs/invariants/inibuilds-a350.md#a350-9
- [A350-12] A password box named by label and length: a password input; an OIS field labelled ID, KEY, LOGON, PASSWORD or TOKEN with STREAMER MODE on; a tablet account box, except a 3rd Party one while its Streamer Mode reads off (`A.streamerOff`, fail closed). Its value is never announced, logged or captured, in plain too (`FbwEfbForm.ValueFree`). Full: docs/invariants/inibuilds-a350.md#a350-12
- [A350-13] Plan an Altimeter entry as one entry from one read (`A350BaroEntry.Plan`), its targets by LINKED INSTR: at 1 and 2 the captain's side alone (its click or pull copies), the ISIS its own target only at 0 and 1; at 2 never click the ISIS while the sides are on STD, as its click takes them off STD. Full: docs/invariants/inibuilds-a350.md#a350-13
- [A350-14] The ISIS has its own STD (its STD/CHANGE key; at LINKED INSTR 2 a side's push or pull too), read only from the SFD's draw: while on it nothing written moves its setting, so `A350BaroEntry` plans no ISIS target (said only where the ISIS stays behind) and the ISIS QNH row sends nothing and says so, never a write that reads back unchanged. Full: docs/invariants/inibuilds-a350.md#a350-14
- [A350-15] Hold what the display component reads against the A350's own L:vars at every start (`IA350DisplayEngine.Check`, `A350DisplayService.CheckFacts`): a part that disagrees (`A350Mismatch`) withholds what it disproves and says so once; never make one silent, keep no verdict between sessions. Full: docs/invariants/inibuilds-a350.md#a350-15
- [A350-16] An MFD text reaches the pilot only through `A350MfdWording` (the window's `A350MfdPage.Shown`, a message's `A350MfdWording.Message`): no colour word; amber on a field says "required" (once), yellow "temporary" (never beside TMPY), magenta "constraint", any other colour nothing. `A350MfdPage.Read` keeps its colours for the reader's logic. Full: docs/invariants/inibuilds-a350.md#a350-16
- [A350-17] An A350 display window's control is the panel's own row (`A350WindowRows`): pressed through `PressRow` or `PressToggleFromWindow`, typed through the row's plan, labelled from `TryDescribeControlState`, the row armed as the window's echo; a window never writes a variable itself and says nothing on open, refresh or close. Full: docs/invariants/inibuilds-a350.md#a350-17
- [A350-18] A text box in focus switches its side's MFD mouse off, and an ND box keeps the focus after ENTER: `A350NdInput.ActAsync` ends a typed ND entry with the KCCU's ESC, about 600 ms after ENTER (sooner empties the box unentered) and while the side's cursor is still on the ND; without it every later MFD click is dropped. Full: docs/invariants/inibuilds-a350.md#a350-18
- [A350-19] Before each MFD click `A350MfdInput` asks the side's mouse switch (`A350DisplayService.MfdMouseOnAsync`): off, it presses the KCCU ESC and asks again; still off, nothing is clicked or typed (`MfdAction.MouseOff`). An unread switch holds the click too and sends no further ESC (`MouseUnreadSaid`). No blanket ESC: it closes open lists. Full: docs/invariants/inibuilds-a350.md#a350-19
- [A350-20] Never click a plain text box of the MFD or the ND with nothing to type: `A350MfdWindow.EmptyEntryRefusal` says "Type the entry first" and nothing is sent. The click alone leaves the field in edit mode, which switches the side's MFD mouse off ([A350-18]). List openers, keys, tabs and check boxes are pressed as before. Full: docs/invariants/inibuilds-a350.md#a350-20
- [A350-21] An MFD list box (a DropdownTextBox, `MfdLine.ListX`) opens its list at its arrow, never at its text box, where a click closes it: `A350MfdWindow.ActOnListBoxAsync` clicks the arrow with nothing typed, and after a typed name the box did not take (`A350MfdListBox.NotTaken`, from a draw of its own) clicks its entry in the list. Full: docs/invariants/inibuilds-a350.md#a350-21
- [A350-23] The ND window's BTV exits are the aircraft's own exit lines of BTV's landing runway, judged and measured as the aircraft does (`IA350DisplayEngine.LandingExits`, `A350BtvArming.FromAircraft`): never MSFSBA's navdata, and the map's taxiway names only where the lines cannot be read, said as approximate. Full: docs/invariants/inibuilds-a350.md#a350-23
