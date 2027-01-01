# iniBuilds A350 — rules in full

Each section is the complete text of one rule. Its one-line form, under the same ID, is in `.claude/rules/inibuilds-a350.md`, which Claude Code loads when it reads matching code. Background: [inibuilds-a350.md](../inibuilds-a350.md).

## A350-1

What the A350's displays show reaches MSFSBA through its display component (`IA350DisplayEngine`, a closed component beside the app: [inibuilds-a350.md](../inibuilds-a350.md), "The display component"). It only reads and never writes into the simulator. The aircraft is operated only through the sim's own inputs: L:var writes, input events, and `Coherent.call("WASM_MOUSE_MOVE" | "WASM_MOUSE_DOWN" | "WASM_MOUSE_UP" | "WASM_CLICK", guid, x, y, button)` evaluated in the gauge's Coherent view. The Coherent mouse route moves the MFD's pointer exactly (measured 26 October 2026), so nothing ever needs to be written into the simulator's memory, and a wrong write there could crash the sim.

## A350-2

One reading can catch the aircraft in the middle of a change: a draw then fails (`A350DrawCapture.Torn`), a question throws `A350TornReadingException`, or a value belongs to one frame and its neighbour to another. That is no fault of the aircraft or of the app. `A350DisplayService` asks once more from a fresh reading (`IA350DisplayEngine.Take`), and only what fails twice is reported. A value that is spoken is believed only once the next reading agrees (the take-off speeds, the minimums, the display reconfiguration, the runway condition's closed menu: [A350-41]). Never report a torn reading as an error, and never speak a value on one reading alone. Tests: `A350TornRetryTests`.

## A350-58

A draw can also come back good, with `Torn` false, and still hold a text that is a piece of the aircraft's memory: four of the 1,688 recordings and test captures of 24 December 2026 did. ",Ñ$" stood where the MFD's checklist has a line, and read as a check box's name; "¸Ý{…Ñ$" and a lone 0x04 were green lines beside SEAT BELTS and WXR/PWS ON on the engine and warning display; a fourth lay on the ND's MAP DATA box. A line like that could be spoken, with an interrupt had it been red. No genuine text in those recordings has a character below 0x20 or above 0x7E, so one such character is the proof (`A350TornText.Is`). The one exception is the typographic apostrophe of a D-ATIS (Taif's "TA’IF RGNL ARPT"), which `A350MfdPage.AsDrawn` turns into a plain one: without it that D-ATIS would be torn on every reading.

A text can also be words of the program and none of the display's: "dme_elevation" stood in green where the PFD writes SPD BRK AUTO EXT, in one draw of the automatic emergency descent of 25 December 2026. No recording draws small letters joined by underlines, so `Is` takes such a text for torn too. (One draw of the same descent had the ND's NAV ACCUR DOWNGRADED in that place: a true text in the wrong one, which nothing tells apart.)

`A350DisplayService.Draw` is the one place the component's draws come in, units and gauges alike, and marks such a draw torn, so it is asked once more from a fresh reading like any other ([A350-2]). When the second holds one too:

- **The call-outs** (the tick's read) get no reading of that screen or gauge, as when its draw failed, and keep what they last read. The other half of the same unit is still read. A torn text is gone in the next reading; one still there after `MaxTornTicks` ticks running would be a character the A350 really draws and MSFSBA does not know, and must not silence the display's other call-outs, so from then on only that text is left out.
- **A window** gets the draw with that text blank (blank, not removed: an element knows its texts by their number). On the MFD the reader says "unreadable" in its place, as it did for control characters, or keeps the words the line held before.

The read health does not count such a draw as failed: the display was read. Tests: `A350TornTextTests`.

A good draw can also have every shape off its place while its texts and elements are on theirs: 74 of the 1,541 recordings of 24 and 25 December 2026, by 9 px, by half a unit (841 px), further down, or turned as the horizon or a needle was. The shapes then carry the canvas's own place left over from the drawing before. A state read from a shape was gone for that reading: the open notepad read as closed with the note and the FMS message in one line ("Scratchpad: NAV ACCURACY UPGRADED GATE A6"), and the FUEL and ELEC AC pages said no valve and no generator. Every display paints its background first, from (0, 0), so where that background lies says how far off the draw is. `A350ShapesPlace.Corrected`, in the same `Draw`, takes that off every shape; a background of another size was turned as well, which cannot be undone, and that draw is torn: read once more. The background sizes are those of the recordings, by gauge; a gauge with none known is left as it is. A tool or a test that reads a recording corrects it the same way (`A350Fixtures.Capture`). Tests: `A350ShapesPlaceTests`.

## A350-3

The ECP keys (`INI_ECAM_CHECKLIST_LEFT`, `PUSH_ECAM_STS`, `INI_ECAM_ABN`, the `INI_ECAM_WHEEL_*_COMMAND` pair, `INI_MASTER_CAUTION_COMMAND`, …) are consumed and reset to 0 by the aircraft. One write of 1 is a press: a lone calculator write `1 (>L:X)`, as `A350MfdInput` types the KCCU keys, or the key's own input event Set, as the ECP rows press theirs. Two MobiFlight calculator writes (`1 (>L:X)` then `0 (>L:X)`) executed before the aircraft's next update, so the aircraft saw 0 and nothing happened (measured with STS and ABN). KCCU keys that the aircraft does not reset (`INI_MCDU1_ND`, `INI_MCDU1_MFD`, the mailbox key, and `INI_MCDU1_CLR`) take 1, a hold of about 180 ms, then 0 (`A350Kccu.HeldKeys`, which `A350MfdInput.Press` holds and lets go). CLR, measured 16 November 2026 at OMDB with a queue of FMS messages: after it cleared one, `INI_MCDU1_CLR` stayed 1 while every other KCCU key was back at 0; a further 1 written over it cleared nothing, twice, while a 0 then a 1 cleared one message each time. The MFD window's Backspace had said "Info cleared" while the message stayed.

## A350-4

The ND ignores the mouse unless `INI_CPT_CURSOR_SCREEN` (first officer: `INI_FO_CURSOR_SCREEN`) is 1; the MFD follows it while it is 2. With the cursor on another screen the Coherent mouse calls look as if they did not reach the A350 at all. Measured 26 October 2026: with the cursor on the ND, `WASM_MOUSE_MOVE` set the captain EFIS gauge's mouse position, and a click on the aircraft symbol opened the ND pop-up.

2.0.0 (measured 2026-12-19): the cursor-screen gate holds, and the KCCU's ND and MFD keys (`L:INI_MCDU1_MFD` / `L:INI_MCDU2_MFD`, held 180 ms) still move the cursor. What changed is where the mouse events go: the ND and the MFD are no longer gauges of their own but halves of the six DU_A350 display units, and a display can move to another unit (the captain's OIS ON CENTER put the captain's MFD on his outer unit). So `A350UnitClick.SendAsync` sends `WASM_MOUSE_MOVE` and `WASM_MOUSE_DOWN`, then 120 ms later `WASM_MOUSE_UP` and `WASM_CLICK`, to the view of the unit showing that display at the moment (found by [A350-8], its point by [A350-30]); the measured clicks on the MFD headers landed at home and moved. A fixed view, as on 1.2.8, would click a unit that may show another display.

## A350-5

In `en-US.locPak`, a control's position names are `INI.TOOLTIPS.<CONTROL>.<key>` and the key a value selects is written in that control's tooltip expression (`tt_value` in the behaviour file), not by a fixed rule. Measured 26 October 2026: `SIGNS_SEAT_BELTS` and `LIGHTS_INT_ANN_LT` count from `.1` (value 0 is `.1` ON / `.1` TEST), `MAINT_ELEC_BAT_VOLTAGE_SELECTOR` from `.0` (value 0 is `.0` EMER 1, 2 is `.2` OFF, 3 is `.3` BAT 1). Two-position push buttons use `.OFF` / `.ON`; the placard name is `.TITLE`. Read the expression per control; an assumed offset names every position of half the controls wrong.

## A350-6

The OIS (EFB) is MSFS SDK components with its own keyboard handling (`_onKeyDown` in `ini-efb-a350.js`). Measured 26 October 2026 on T.O PERF: setting WIND, OAT, QNH and TOW with the native value setter plus `input` and `change` events showed the values in the fields and kept them across a page change, but COMPUTE produced nothing. Typing the same values as `keydown`, `keypress`, value append with `input`, and `keyup` per character, then Enter and `change`, made COMPUTE return V1 142, VR 143, V2 148, FLEX 67, flaps 2, THS 26.4 %. The airport field reacted to the plain value set, so a field that seems to work that way is no proof the others do.

Measured again on 2.0.0 (2026-12-19): T.O PERF's fields typed as key events gave a COMPUTE of CONF 1+F, V1 144, VR 144, V2 151, FLEX 67. The rule stands unchanged.

## A350-7

Measured 27 October 2026 (1.2.7, HUD fitted and deployed): `INSTRUMENT_FCU_HUD_DECLUTTER_LEFT_IE_ID_Set` writes only the key's `INI_FCU_HUD_DECLUTTER_LEFT_ANIM`, whatever its parameter; the model's update puts the ANIM back to 1 once `INI_FCU_HUD_DECLUTTER_LEFT_TIMER` runs out. Four writes of 1 and four of 0 left `INI_FCU_HUD_DECLUTTER_LEFT` at 0. The mouse rect's LeftSingle code is what declutters: ANIM 0, TIMER 2, and `INI_FCU_HUD_DECLUTTER_LEFT` flipped between 0 and 1. The generator maps such a key as a two-position selector on that variable (`CLICK_SWITCHES`). `A350WritePlan.ClickWrites` writes the same three L:vars, which switched both sides' declutter on and off through MSFSBA's own path. The map first called it a button pressed with 1, which did nothing. A key's `_Set` that moves only an animation is no proof of a working press: read the mouse code.

## A350-8

Measured 27 October 2026 (1.2.7): the two OIS views are `VCockpit10 - iniEfbA350` and `VCockpit11 - iniEfbA350`, and each loads its side's page, `ini-efb-a350-cpt.html` or `ini-efb-a350-fo.html` (the `url` of its `ini-efb-a350` element). `CoherentPmdgEfbClient.ForA350Ois` picks the view by evaluating that page name over each candidate socket (its side probe), as the PMDG tablets do with `getTabletSide()`. A view's number is the order the sim created the instruments in, not a side: picking by number would put the first officer's tablet behind the captain's key on any load that creates them the other way round.

2.0.0 (measured 2026-12-18 and 19). The view numbers moved, as the rule expected: the OIS views were `VCockpit48` and `VCockpit49 - iniEfbA350`, still loading `ini-efb-a350-cpt.html` and `-fo.html`, so `CoherentPmdgEfbClient.ForA350Ois` and its side probe `A350OisSideProbe` are unchanged. Two kinds of view are new:

- The tablet (`VCockpit57 - iniEfbA350V2_1`, `VCockpit58 - iniEfbA350V2_2`), whose page `ini-efb-a350-v2.html` carries its side as `?Index=1` or `?Index=2`. `CoherentPmdgEfbClient.ForA350Efb` picks it by the needle `iniEfbA350V2` and `A350EfbSideProbe` reads the Index from the `ini-efb-a350-v2` element's url, never the view's number. `PageClaims` keeps the OIS client off the tablet's page (the needle `iniEfbA350` matches both titles) and the other way round.
- The six display units: each a view whose `wasm-instrument` url holds `wasm_gauge=DU_A350` (`VCockpit40` to `45` in that session, guids 145 to 151). Their titles say nothing of the unit, but their guids, sorted, follow panel.cfg's order: captain's inner, first officer's inner, center upper, center lower, captain's outer, first officer's outer. The third also holds the `ini-crash-report` element (its title ends `crashReportA380`), which is the cross-check. `A350UnitViews.Resolve` returns the six only when there are exactly six DU_A350 views, no guid repeats and the cross-check holds; otherwise nothing is clicked and `A350DisplayClicker.UnreachableSaid` is said ("The A350's screens could not be reached for a click."). The JavaScript of each click checks the guid again, so a view reloaded between the lookup and the click reports "moved" instead of clicking another unit.

## A350-9

.NET gives an x64 exe Windows' hardware-enforced shadow stack by default, and `<CETCompat>false</CETCompat>` takes it away. The app keeps it. An early version of the display component needed it off; since 2026-11-20 it needs no protection switched off. So no exe that hosts the component sets `CETCompat` to false, for the A350 or for anything else. Pinned by `A350AppProtectionTests`.

## A350-10 (retired: it guards the display component's own code and is kept with it)

## A350-11 (retired: it guards the display component's own code and is kept with it)

## A350-12

The OIS OPTIONS > 3RD PARTY page holds the pilot's SimBrief ID, SayIntentions API key, Hoppie logon code and Navigraph login, and the OIS hides them on screen while OPTIONS > STREAMER MODE is on. MSFSBA must hide them the same way, or a screen reader says them aloud and a log or a captured fixture keeps them. While STREAMER MODE's ON radio is checked, `A.isSecret` marks a field in that options page (`A.streamerScope`) whose label matches `A.SECRET_LABEL` (ID, KEY, LOGON, PASSWORD or TOKEN as a word), and, whatever STREAMER MODE says, any `input[type=password]` anywhere; such a field ships `secret: true` and its name as `A.hiddenName` composes it ("SIMBRIEF USER ID, 7 characters", "…, 1 character", "…, empty"; until the fix wave of 2026-12-20 the name also said "hidden", which the owner's check 54 found doubled: the window shows the field as a password box and the screen reader already says "protected"). Its value still travels with it, masked: list mode's TextBox holds the field's value, and an empty one would make Enter wipe the credential. So nothing on that path (the agent's push, `CoherentPmdgEfbClient`, the shell, `FbwEfbForm`) may speak, log or capture a pushed field's value. `CoherentPmdgEfbClient` carries `secret` through to the shell (and into its change signature), and `FbwEfbForm` renders it as `type=password` with autocomplete off, a list-mode TextBox with `UseSystemPasswordChar`, and confirms a set with `FieldSetSpoken` ("Set, hidden, N characters"). Typing into a hidden field still works key by key ([A350-6]). With STREAMER MODE off the fields read as the OIS shows them: the pilot's own data on the pilot's own screen. Fixtures: `tools/a350-ois-test/secrets.test.js` fails when a fixture keeps a credential or a login code; the redacted 3RD PARTY fixture keeps only the structure. Tests: `streamer.test.js` (OIS harness), `FbwEfbFormFieldSetSpokenTests`, and the shell's secret tests in `tools/flypad-shell-test/efb-shell.test.js`.

The OIS's LOGIN WITH NAVIGRAPH pop-up shows a sign-in code the pilot types on Navigraph's site: the OIS window speaks it so the pilot can, and `A350SpeechLog.ForTheLog` replaces it in a350_speech.log ("User Code: (not logged)", the rest of its sentence kept), as it keeps a set field's name and drops its value ("Set HOPPIE LOGON to (value not logged)"); no fixture keeps it .

2.0.0 (2026-12-18 and 19). The OIS's OPTIONS page on 2.0.0 holds no credential field; the OIS agent's rule above is kept as it was, for a password box anywhere and for a version that brings the fields back. The credentials moved to the new tablet's Settings > 3rd Party tab (SimBrief User ID, Hoppie Callsign, Say Intentions), and the tablet's agent (`coherent-a350-efb-agent.js`) keeps two notions apart, protected and sensitive (below).

The three cases the line names, each as the code has it (checked 2026-12-19; the third rewritten on 2026-12-20):

1. A password input, on either window, whatever Streamer Mode says: the OIS's `A.isSecret` (`coherent-a350-ois-agent.js`, its first test, `input.type` "password") and the tablet's (`coherent-a350-efb-agent.js`, its first test).
2. On the OIS, a field labelled ID, KEY, LOGON, PASSWORD or TOKEN as a word (`A.SECRET_LABEL`), only inside the options block while STREAMER MODE's ON radio is checked (`A.streamerScope` returns that block, else null, and `A.isSecret` then matches no label). The value still travels with the item, masked (`secret: true`, a password box in the shell).
3. On the tablet, an account box: any box of the 3rd Party tab, and any box elsewhere whose label or placeholder names an account. It is protected, its value never leaving the agent, except a 3rd Party box while the tablet's own Streamer Mode switch reads off; then it is read as any other box, and its value reaches the box on screen and nothing else.

The tablet follows its own Streamer Mode (the owner's decision of 2026-12-20 on his check 54, "Follow Streamer Mode"; until then every account box was hidden whatever the switch said). Two notions, kept apart in the agent:

- **Sensitive** (`A.isSensitive`): a password box always, any box inside `.settings-section__third-party` (a box the tablet adds there later too, whatever its label), and any box whose label or placeholder names an account (`A.SECRET_WORDS`: SimBrief, Hoppie, Say Intentions, Navigraph, ID, key, logon, login, password, token, user, account, callsign), except the flight planner's own Callsign. A sensitive box's value is never announced by the app, logged, captured or kept in a fixture, whatever the switch says: an announcement is written to a350_speech.log, and a log or a capture is read by people the pilot never chose.
- **Protected** (`A.isSecret`): a sensitive box that is a password input, or lies outside the 3rd Party tab (no Streamer Mode switch governs it: the flight planner's and any other page's stay protected always), or lies in the tab while `A.streamerOff` does not read the switch as off. `A.streamerOff(tab)` is true only when the tab holds exactly one `.switch-button` whose label is "Streamer Mode", with an `input.switch-button__input` of type checkbox that is unchecked, and without the class `active` (the tablet sets the class and the checkbox together: 1207 switches in the saved pages, none disagrees). No switch, two, one without its checkbox, the class and the checkbox disagreeing: all read as on (fail closed). The tablet itself turns the three boxes into password inputs while its switch is on (`applyStreamerModeToInputs` in its own script), which the first test catches whatever the switch then says. The reader's change gate includes each input's type (`A._propSig`), so the switch turning on is never missed.
- A protected box is named by `A.hiddenName` ("SimBrief User ID, 13 characters", "Hoppie Callsign, 1 character", "Say Intentions, empty"; without the word "hidden" since 2026-12-20, as on the OIS) and its value is never sent: not in the item's value, text or key, not in a log. Unlike the OIS's masked TextBox, the tablet window never holds it; a set that the box does not take says only that, never a value. A protected box the tablet shows read-only (none today) is a plain line with no password role, so it keeps the word: "SimBrief User ID, hidden, 14 characters" (`A.hiddenLine`). A tooltip that would show a sensitive box's value is never read, Streamer Mode on or off (`A.secretValues`, compared as the tooltip is read).
- A sensitive box read in plain ships its label as its name, its value, and `sensitive: true`. The name is the label alone: a description line or a unit the tablet prints beside such a box is left out (2026-12-20; the saved page prints none), since a name is spoken and logged and nothing keeps the tablet's text there from repeating what the box holds ("an account box's name is its label only…" in `efb-settings.test.js`). `CoherentPmdgEfbClient` carries the flag to the shell (and into its change signature); `FbwEfbForm` shows an ordinary box with autocomplete off. From there the value has one way out, the box on screen (`FbwEfbForm.ValueFree`: secret or sensitive): text typed into it travels as a secret set (flag and label), so its confirmation is by length ("Set, hidden, 14 characters", `FieldSetSpoken`), a refusal names the box alone ("SimBrief User ID was not taken", "SimBrief User ID not changed"), and the agent's set watcher never quotes it; the client and the form log no pushed value (their log calls hold an exception's message, the view's title needle or a process failure kind only); `A350OisSecrets.IsWithheld` says of any box whether a developer tool may print what it holds, whatever its label; and a page saved as a fixture has every text box of the Settings page blanked but three plain numbers, whatever the switch says.
- Pinned by `efb-settings.test.js` ("the account boxes follow the tablet's own Streamer Mode…", "an account box is protected whenever Streamer Mode cannot be read as off (fail closed)", "turning Streamer Mode on is never missed by the reader's own change gate", "a value typed into an account box reaches the box and nothing else, Streamer Mode off or on", the tooltip tests, "no element of efb_settings_3rdparty carries a value…"), `efb-controls.test.js` ("a protected box is named by its label and its length only", "the words that make a box sensitive…"), `efb-secret-set.test.js`, `secrets.test.js` (the tablet's `efb_` fixtures as well as the OIS's), the shell's `An_account_box_…` tests, and in xUnit `A350EfbAccountBoxTests`, `A350EfbWindowTests.An_account_value_in_a_scrape_reaches_the_push_and_no_log`, `A350OisSecretsTests` and `FbwEfbFormFieldSetSpokenTests`.

One rule for a secret box, on both windows (2026-12-19). The tablet's box holds no value in the window, so the list view's Enter on it with nothing typed once sent an empty set that erased the stored SimBrief ID, Hoppie logon or SayIntentions key. Now a secret box sends only text typed since it took the focus, and never an empty one, in the list view (`FbwEfbForm.SetGoes`) and the browser view (PageHtml's commit) alike: Enter on it untouched sends nothing and says nothing, and the stored credential stays (on the OIS too, whose box keeps its masked value). A credential is never emptied by accident: the tablet agent's `setValue` also refuses an empty set into a secret box ("secret not emptied"); the window adds no control to clear one, and a pilot who must clear one does it the way the tablet itself offers: since 2026-12-20, with the tablet's Streamer Mode off, a 3rd Party box is read in plain, shows what it holds, and takes an empty set as any other box does (a sighted pilot clears the tablet's box the same way); with it on, or unreadable, the refusal stands. Whether a typed value is secret is decided when it is typed, from the box it was typed into, and travels with the set (`FbwEfbForm.SetPayload`'s "secret", the page's `secret: true`, the client's third `setValue` argument), so a value the tablet did not take is said as "<control> was not taken", never quoted, whatever control the index names when the set arrives. A secret set also goes only into a secret box, or into a tablet account box read in plain (the same box before and after its Streamer Mode switch turns): the window refuses it when the newest push no longer holds such a box at its index (`FbwEfbForm.SetRefusal` through `ValueFree`, the check a press gets) and says "<label> was not taken", the label of the box typed into; an agent refuses one whose index names anything else at arrival (the tablet's `A.isSecretBox`, which takes any sensitive box; the OIS's `A._secretEls`): nothing typed, no switch turned, and the tablet says "The page changed, nothing was typed." Enter in a secret box that sends nothing says "<label> not changed" once (`FbwEfbForm.SecretNotChanged`), never a value or a length. A set from any other box goes out exactly as before. Tests: `FbwEfbFormSecretSetTests`, the shell's `A_tablet_secret_box_…`, `An_ois_secret_box_…` and `A_value_typed_into_a_secret_box_…` in `tools/flypad-shell-test/efb-shell.test.js`, and `efb-secret-set.test.js`.

The tablet's Navigraph sign-in code. Settings > 3rd Party's "Login with Navigraph" opens a pop-up whose `.navigraph-auth__code` shows the code. The tablet agent reads that element as its own part, by its class, and says it once, last, after its own words "Sign-in code: " (`A.SIGN_IN_CODE_WORDS`); the alert's key never holds it. `A350SpeechLog.ForTheLog` drops everything after those words in a350_speech.log; a fixture holds the element's text as 0AAA000A and its QR picture box empty, and `secrets.test.js` checks the element in every fixture. What the tablet prints in that element is unmeasured (no capture of a sign-in yet): confirm the wording at the next sign-in. Tests: `efb-signin.test.js`, `A350SpeechLogTests`.

## A350-13

The Altimeter window's typed QNH reaches up to three baros (the captain's, the first officer's, the ISIS), and the OIS's
OPTIONS > AIRCRAFT > LINKED INSTR decides which writes move which (1.2.8, every write measured at each setting): at NONE (0)
each baro moves alone; at CPT & FO (1) a side's click or pull copies to the other side; at CPT/FO & ISIS (2) the ISIS goes
with them, and on STD the ISIS's own click takes both sides off STD (the flight of 2026-10-31 hit exactly this). So
`A350BaroEntry.Plan` reads every input once and plans one entry from that read: at 1 and 2 the captain's side alone (its click
or pull carries the rest), the ISIS a target of its own only at 0 and 1, where its write and click leave the sides alone, and
at 2 no ISIS click while the sides are on STD. Planning each baro from its own read, or clicking the ISIS on STD at 2, moves
the sides behind the pilot's back. Tests: `A350BaroEntryTests`, `A350BaroEntryRunTests`.

**The window keeps its Unit box and value field on STD (the owner, 2026-12-21).** The Fenix's, the A32NX's and the A380's
Altimeter windows disable both while the mode is STD (`FenixBaroWindow.UpdateControlState`), and the owner first asked for the
same here: "when Altimeter mode is set to Std, the Unit combo box and value text field should be hidden, similar to the Fenix
A320." It was built, and then he learned that on this aircraft both do something on STD ("I did not know about the altimeter
preset functionality of the A350"). The knob sets a preset QNH there, which the window's value field types
(`A350TypedEntry.PlanStdPreset`, said as "Captain altimeter preset 29.92 inches") and a pull then sets; the unit selector is
its own two-position switch and works on STD too (measured from both sides on STD, in flight on 1.2.8 on 2026-11-02; not
measured again on 2.0.0). His decision the same day: "Keep them on STD". So the window (`A350BaroWindow`, input Ctrl+B)
disables nothing, whatever the Mode box reads and however it came to read it, and a field with the focus keeps it as the
cockpit goes to STD. Never harmonize it with the other three windows. What it serves: in the descent the pilot picks inches
where they are used and types the destination's QNH while still on STD, then sets Mode to QNH at the transition level, and the
pull makes the preset the QNH. No rule line (the First Officer's partial has no rule budget left): `A350BaroWindowLayoutTests`
pins it and says why.

## A350-14

The ISIS has an STD of its own, toggled by its STD/CHANGE key (and at LINKED INSTR 2 by a side's push, which puts it on STD,
or pull, which takes it off) and shown only on its display (the SFD's `STD` line against its `Baro:` line): no variable says
it. While it is on, `KOHLSMAN SETTING MB:3` holds 1013.25 and nothing written moves it, not a direct write, not a click, not
MSFSBA's row, at every timing tried from 100 ms to 3 s; the setting underneath survives (the key brought back 1020). At LINKED
INSTR 2 a side's push puts the ISIS on STD with them and it stays there when the option goes back to 0 or 1, where only its
own key gets it back. So `A350BaroEntry` plans no ISIS target while the SFD shows it on STD, never a write that would read
back unchanged and be reported as a failure. The ISIS QNH row (the ISIS window's typed field, `HandleTyped`) refuses the same
way, sending nothing and saying "ISIS not set: it is on STD." (`IsisOnStdRefusal`): on the A350-1000's controls pass
(2026-11-17) it still wrote and said "ISIS QNH did not take 1019" (`A350BaroEntryRunTests`).

What the Altimeter entry says of an ISIS left out (the owner's ruling of 2026-11-21, after his flight the day before: with the
sides on STD and LINKED INSTR at 2 he typed 30.20, heard "Captain altimeter preset 30.20 inches" and then "ISIS not set: it is
on STD.", which read as the entry failing, though nothing was owed: the pull at the transition level brought the ISIS off STD
with the sides). Said only when the ISIS stays behind, and then as what its display shows: "ISIS still on STD."
(`IsisStillOnStdNotice`), at LINKED INSTR 0 and 1, and at 2 with the captain's side on QNH (no pull is coming). Never at 2
with the captain's side on STD: that entry is a preset, and the ISIS comes with the sides. The STD is judged on a draw read at
least `A350PfdMonitor.PressSettle` (600 ms) after MSFSBA's last press of a row that moves it (`MovesIsisStd`: the STD/CHANGE
key, and at LINKED INSTR 2 or unread a side's push or pull; `LatestSincePress`, counted to the reading, its tick's start, as a
tick draws four or five displays after it): the SFD is drawn every other tick and its latest draw is kept up to half a minute,
so just after the key a draw from before it said the ISIS was still on STD (reviews, 2026-11-17). While a press waits, the
monitor draws the SFD every tick (`PressForceFor`, 10 s at most), and an entry typed then waits up to `IsisStdWaitMs` (6 s)
for a draw since (`IsisOnStdSettledAsync`) and goes by it, planned again, as leaving STD brings back the setting underneath;
with none (the reader stalled), the STD is unknown and the entry writes, its read-back saying what the ISIS then shows. A
newer entry supersedes a waiting one, which then says nothing, as does one waiting when the aircraft goes.

## A350-15

An update of the aircraft can change what the display component reads without its noticing: a reading that looks right then holds wrong values, and they are spoken with confidence. So at every start the component holds what it read against the A350's own L:vars as MSFSBA streams them (`IA350DisplayEngine.Check`, asked by `A350DisplayService.CheckFacts`), in two parts (`A350Mismatch`): the pause, and the values the displays draw with. A part that disagrees withholds what it disproves for the session (the pause's own reading), and the pilot hears it once (`A350DisplayStatus.FactsMismatch`); the values' part keeps the displays reading. A part is decided once a session. The check runs on a tick's first reading and only when nothing in that tick was retried, so a torn reading that a retry covered ([A350-2]) is never held against the A350. Nothing of it is kept between sessions, so a new version is checked the first time it flies. Tests: `A350DisplayServiceTests` and `A350FactsMismatchWordsTests`.

## A350-16

The owner (2026-11-12): the MFD, "the FMS and everything else, but just the MFD", at full parity with the A380's MFD window in how
things are announced, "the colours would have to be removed completely from the MFD". The A380's window says a line as
"<text>, <role>[, state][, dimmed]" (`FBWA380MCDUForm.RoleWord`) and never a colour; its footer message alone. So the A350's MFD
window, its FMS message call-outs and the status display's MFD entries go through `A350MfdWording`: `Speak` turns the reader's
colours into the owner's words where the colour asks something of the pilot (amber on a field: "required", the owner's word for an
entry the FMS needs, said once, as an empty amber box already reads "required"; yellow, the temporary flight plan: "temporary",
never beside the word TMPY; magenta, a constraint: "constraint", also in an F-PLN row's note, "ALT constraint") and drops every
other colour; `A350MfdPage.Shown` adds the A380 window's role words on top; `Message` says an FMS message as the A380 says its
footer ("CHECK DATABASE CYCLE").

The reader writes its colours in three forms, all in lowercase where the page's own texts are capitals (a "Green dot" label is
the reader's, a GREEN waypoint the page's): a segment after a comma ("CI: required, amber"), a value's colour in brackets
("LOCAL ETA AT DEST (white)"), and an F-PLN row's note naming a cell ("FPA white", "ident white", "ALT magenta"). An inventory
of 222 captured pages found amber on fields, keys, texts and messages, yellow on the TMPY title, keys, fields, check boxes,
texts and rows, magenta on notes and one text; `A350MfdWordingTests` sweeps every captured MFD page, both sides, for a colour
word.

`A350MfdPage.Read` keeps its colours: they are the reader's own facts (a grey key is `A350MfdWording.IsDimmed` and not offered,
`A350MfdPages.Offered`; a message read ", black" is caught without its box, `A350MfdPage.NoMessageRead`; the FMS message
observers compare raw reads). Strip them there and those checks go blind. The other displays (PFD, ND, E/WD, SD, RMP)
keep their colours: the owner scoped this to the MFD, and on 2026-12-19 took them out of the mailbox's lines too ([A350-37]).

## A350-17

The owner (2026-11-13) asked for the Fenix's and the PMDG 737's display windows on the A350: each display key opens a live window of
its display, and under the list the cockpit controls that change it ("the ND in the Fenix is an actual window with all the buttons").
Those controls are the panels' rows already flown live, so a window press must be exactly the panel's press: `A350WindowRows` (the
display windows' `IA350WindowRows`) presses a row through `IniBuildsA350Definition.PressRow` (its write plan, its refusals, its
read-back), a two-position row through `PressToggleFromWindow` (from the commanded state, so two presses flip twice), a typed row
through the row's plan as MainForm's typed field does (NaN for an entry that does not parse), and labels each button from
`TryDescribeControlState`, the bare label while a state is unread, never a guess. A window that wrote a variable of its own would act
unlike its panel and escape the write plans ([A350-1], [A350-5]).

Silence ([CORE-7]): the screen reader says a button's new text, so the press must not be said again. The row is armed as the window's
own echo (`ArmWindowEcho`), and the row's lights follow as the pilot's own press through the write path (`NoteOwnLamps`), which
`A350LampAnnouncementTests.A_window_press_lights_its_lamp_unheard` pins. The window speaks nothing on open, on its one-second
refresh, on F5 or on close; a refresh never moves the pilot off the row they are on (`A350DisplayRows.RowToFollow`).

## A350-18

The owner's flight of 20 November 2026 (A350-900 to KBOS): at 22:37 the PERF page's DES tab would not press, three times, until he
went to the F-PLN page and back. MSFSBA had sent the same correct click each time (464,251, the tab's center, the MFD cursor key
before it), and the aircraft dropped them.

Why (worked out on 1.2.8). A text box that takes the focus switches its side's MFD mouse off, and one that loses it switches the
mouse on again; while it is off the MFD drops the mouse's down and up. On the MFD a valid ENTER lets the field go. An ND text box
keeps the focus after ENTER. At 22:16:29 the BTV arming had clicked the ND's distance box, typed 1900 and pressed ENTER; at
22:37:21 that box still held the focus and the captain's MFD mouse was off, where at 22:09 it had been on and no such box was open.
Every MFD click of those 21 minutes would have been dropped. By 22:45 the mouse was on again with the ND box still in focus:
leaving PERF, a page of text boxes, each let go as the page goes, had switched it on. Of 336 readings kept from the flights, the
captain's mouse is off in 16: 14 with a field clicked and not entered, one where an entry's ENTER left its field in edit mode, and
this flight's.

The aircraft's own way out is the KCCU's ESC (`INI_MCDU{n}_ESC`, which it resets itself [A350-3]): it lets go of the MFD page's
elements, and of the ND's while that side's cursor is on the ND [A350-4]. So `A350NdInput.ActAsync` presses ESC after a typed
entry's ENTER, before anything moves the cursor. Not sooner than the aircraft's check of the entry: the entry is taken 0.15 s after
ENTER, and a field let go before that is emptied; 600 ms is four times that. The box shows its value from the aircraft's own state,
so letting it go keeps the distance entered. The MFD, put on its F-PLN page before the ND is typed into, has no field there for the
ESC to act on.

Clear BTV does the same (found 2026-11-21 reading the window): it clicks the exit box and presses CLR and ENTER, so it ends with the
same ESC (`A350NdInput.ReleaseEntryAsync`, which a typed entry uses too).

## A350-19

The second half of [A350-18], decided by the owner on 2026-11-21 ("Yes, add the guard"). Two ways into the state were known besides
the ND's box: a field clicked with nothing typed ([A350-20]), and an entry the aircraft does not take, which can leave its field in
edit mode (seen once: DATA/STATUS, the aircraft status tab in MODIFY, a factor typed, ENTER; why that field held on is not known).
Whatever the way in, the result is silent: the next click is dropped, and a text typed after it goes to the box that kept the
focus, a value in the wrong field which MSFSBA would say back as sent.

So before every MFD click `A350MfdInput` asks the side's switch (`A350DisplayService.MfdMouseOnAsync`, on a fresh reading), after
its cursor key. On: the click as before. Off: the KCCU's ESC, 300 ms, the switch read again; on now, the click; still off, nothing
is clicked or typed, the action answers `MfdAction.MouseOff`, and the MFD window says `MouseOffSaid` ("The MFD did not take the
press: a field is still in edit mode. Press Alt+X, then try again."; Alt+X is the windows' KCCU ESC). With the cursor on the MFD one
ESC switches the side's mouse on. A blanket ESC around every entry was ruled out: it also closes an open drop-down list and resets
the entry of the NEW DEST and next waypoint pop-ups, where a pilot's next press is an item of that list (a dialog itself stays
open). The guard's own ESC cannot meet an open list: every click that opens one is guarded, and a click the aircraft takes means the
switch was on.

Unknown holds the click (2026-12-19; before it, unknown left the click as it was). With no answer for the switch (the displays not
ready, no A350 in the sim, a reading that does not hold it: `IA350DisplayEngine.MfdMouseOn` null, never "off"), before ESC or after
it, nothing is clicked or typed, no further ESC is sent (it would close an open list), the action answers `MfdAction.MouseOff`, the
window says `A350MfdInput.MouseUnreadSaid` ("The MFD's mouse could not be read: nothing was pressed. Try again."), and a warning is
logged on each refusal. A text typed after a click the aircraft dropped would land in the box that kept the focus, and an unread
switch cannot rule that out. Read off, the guard has already sent its one ESC when the second read comes back unread; it then sends
no further one and holds the click (`A350MfdInput.MouseTakenAsync`).

The ND and the mailbox are not guarded: the ND asks only the cursor screen. 2.0.0 also showed that the KCCU's ESC does not close an
MFD header menu (a header menu closes when its header or another is clicked); the drop-down lists and pop-up entries above are why
the rule still sends no blanket ESC. Tests: `A350MfdMouseTests` (among them `A_switch_that_cannot_be_read_holds_the_click`), and
`A350MfdInputTests.An_unread_mouse_switch_holds_the_click`.

## A350-20

The owner, 2026-11-21 ("Yes, refuse"). In the MFD and ND windows Enter on a plain text box with the entry box empty used to
click the field and type nothing, as the A380's MFD window does, where it is harmless. On the A350 it is the plainest way into
[A350-18]'s state: the click puts the field in edit mode, the side's mouse goes off, the next press is dropped and the next
typed entry lands in that first field. All 14 readings taken on purpose with a field clicked and nothing entered show the
captain's switch off. A click with nothing to type has no use in MSFSBA, which always clicks, types and presses ENTER as one
action. So `A350MfdWindow.EmptyEntryRefusal` (both windows) answers "Type the entry first" for the kinds "field" and
"scratchpad" (the plain text boxes; the notepad's is one) with nothing typed, and nothing is sent. A list opener ("dropdown"),
a key, a tab, a check box, an option, a menu item and an F-PLN row are pressed as before, and Delete and Backspace still clear
a field (a click, which selects all of its entry, a BACKSPACE and ESC, which lets go of the box: `ClearAsync`, live 2026-12-25; the notepad's box gets a BACKSPACE for each character and ENTER, `ClearNoteAsync`). The word CLR and ENTER, which they typed until then, made a new waypoint named CLR of FIX INFO's REF IDENT. The window says "Cleared" once the page shows it, or "Not cleared" with the value kept: V1 takes another speed and is never empty again. An MFD list box is no plain text box: with nothing typed Enter opens its list ([A350-21]).
Tests: `A350MfdWindowActTests`, `A350NdWindowEfisTests`.

## A350-21

The owner's flight of 2026-11-21, in cruise over the Atlantic: the OFFSET page's END WPT, showing AJJAY, would not take RIKAL
typed (seven tries; "immediately changes back"). No aircraft fault and no dropped press. END WPT is a list box, the aircraft's
`DropdownTextBox`: a box with a text box in it and an arrow at its right end. The OFFSET page takes a choice of the list alone
and writes the box's text back from its own state, and typing only filters the list (ENTER selects only with the list open and
the inner box out of focus). MSFSBA read the box as a plain field and clicked its center, which is the inner text box: a click
in the box toggles the list, is handed on to the text box, and the list closes again once that has the focus. So a click on
the text box never opens the list; a click on the arrow, outside the text box, does. Live that evening, at the owner's word: a
click at the box's right end (416, 241; the box x 253 to 430, its text box to 401) opened the list, which the reader read as
it stood (the box "menu open", then 55N040W, 53N050W, RIKAL, ALLEX and AJJAY as buttons); a click on RIKAL (329, 341) selected
it, and the page went to TMPY with END WPT: RIKAL.

The reader marks a list box: a "field" line whose element is a `DropdownTextBox` carries `MfdLine.ListX`, the middle of its arrow
(between the right edge of the text box inside it and its own; with no text box to measure by, 14 px in from its right edge). The
line's click point stays the box's center, which lies in the text box and which the reader's other logic holds against the element
(an open list's owner, a pop-up's fields). `A350MfdPage.Shown` says "combo box, editable, collapsed" or "expanded" for it, a screen
reader's own words for a box that takes a text and a choice.

Enter on it is `A350MfdWindow.ActOnListBoxAsync`. With nothing typed: a click on the arrow, which opens the list (or closes it,
open), so `EmptyEntryRefusal` ([A350-20]) lets a list box through; the entries then read as buttons under the box and are pressed as
any list's. With a name typed: typed into the text box as before, which a box that takes any name takes (the way the owner's
flights have used, so a list-first order would change what works). Then the box is read again, 600 ms after ENTER, and
`A350MfdListBox.NotTaken` judges it: the box is still there, shows the value it had, and that value holds nothing of what was
typed. Then the arrow is clicked, the list read, and the entry whose whole name is the typed one (case ignored; a part of a name
could be two entries') is clicked where it is drawn (`EntryFor`). No such entry: the arrow is clicked again, which closes the
list, and "<name> is not in the list" is said. No list drawn: "<name> not entered: the list did not open". A box whose value changed
took the entry in its own form, and a page that went on took it: both are left alone.

Each of those reads is a draw of its own (`ReadAfterAsync`), never the window's last lines: `RefreshAsync` returns at once while
another refresh runs and keeps the last good page when a draw fails, so those lines can be a page behind, and a click placed by
them lands on the page that followed (a test with a failing draw clicked the arrow and an entry by stale lines before this). With
no good draw nothing more is clicked. Every click goes through `A350MfdInput`, so through [A350-19]'s guard.

Verified in the sim by the owner on 2026-11-21 (in cruise, OFFSET's waypoint boxes): Enter with nothing typed brought up the
list and an entry chosen from it was taken; a waypoint of the list typed was entered; a name not in it ("rifle") was said as
not in the list, 2.5 s after it was said back (the speech log). Not seen: that the second click on the arrow closed the list
after that; his next press, nine seconds later, was taken. The ND's list boxes keep their own form (a field and a "list
button" line, `A350NdPage`). Tests: `A350MfdListBoxTests`, on the owner's MFD of that evening (`mfd_offset_list_closed`,
`mfd_offset_list_open`).


## A350-22 (retired: never deployed; the ND window's exits are the aircraft's own exit lines, A350-23)

## A350-23

The owner, 2026-11-22, after his approach to KBOS 22L: "any way we could gain access into the aircraft's own nav data, so that we
could pick exactly the exits that the aircraft's ND shows?", then "Yes, build it, but don't compare with BA's nav data to keep the
experience similar to what the aircraft itself provides." So the ND window's exit list is the aircraft's own, and neither the map's
name labels (the first list: each taxiway name within 60 m of the runway's line, at the name's place) nor MSFSBA's navdata.

**What the aircraft does with an exit line** (`A350ExitLine` carries its verdict and its figures). The nearer of the line's two ends
to the line from the threshold to the far end is where it leaves the runway; over 60 m, the line is not this runway's. It can be
selected unless the angle between the landing direction and the line's first step from that end is over 120 degrees (the other
direction's exits, which is why SET BTV EXIT was grey on some exits at VCBI), or it lies under 305 m from the threshold; END always
can. The distance is the one from the threshold to that end, for END to the line's last point, and BTV holds it plus the runway's
"threshold length". The BTV EXIT AT field does the same with the whole metres typed, so what MSFSBA types gives BTV the aircraft's
own figure within half a metre. One departure from the aircraft: MSFSBA does not offer a line behind the landing threshold
(`A350ExitLine.Ahead`), which the aircraft would.

**Measured, the owner's approach, 2026-11-22**: KBOS had 49 exit lines, 15 of them on 22L. Offered: F 1052 m, T 1081, C 1338, P
1513, K 2069, M1 2276, B 2492, END 2687. Not offered: N3 and N (behind the threshold), R, Y, F, H and M1's second line (all at 180
degrees: 04R's exits). The map's names had said F 1290, C 1460, P 1600 and M1 2310 and listed N3, R, Y and H. The lines were there
with the ND on ARC 40, so the read needs no zoom once the map has been loaded. The "threshold length" was 108.99 m where the
threshold lies 358.6 m from the runway's start: 357.6 taken for feet. That is the aircraft's own, and why the ND showed 1733 for
1690 typed at KJFK.

**The window** (`A350NdWindow.ReadExitsAsync`, `A350DisplayService.LandingExitsAsync`, `A350BtvArming.FromAircraft`): the lines are
asked for first, and with them the ND is not moved and no "Reading the exits" is said; without them the map is put on the ND as
before, which makes the aircraft load the airport, and they are asked for again at each look. Only when they still cannot be read
(no map for the airport, or no display component's answer) is the list the map's names, and the sentence ends "Read off the map's
names: approximate." Arm exit reads again and types the chosen line's metres as before.

Not known: when the aircraft loads and drops an airport's map. Tests: `A350BtvArmingTests`.
