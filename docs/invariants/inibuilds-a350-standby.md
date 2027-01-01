# iniBuilds A350: the standby units' menus, full text

The rules in `.claude/rules/inibuilds-a350-standby.md`, with what was measured. Background: [inibuilds-a350.md](../inibuilds-a350.md).

## A350-62

The two standby units (the ISIS, unit 1, and the SND, unit 2) each draw one of two pictures, the flight display or the
navigation display. Measured live on 2026-12-24 and 2026-12-26 at a gate; the recordings are the fixtures `v2_isis_*` and `v2_snd_*`.
The gauges "SFD" and "SND" are the two pictures themselves, whichever unit shows them. The two "ISIS" gauges are the two units ([A350-69]).

- **MODE** is one cycle of three states, stepped by either unit's key (11 presses): unit 1 the flight display and unit 2 dark; each its own
  picture; the two pictures swapped. From the first to the second state unit 1 itself changes nothing, so after MODE the other unit's
  change is said too ("SND shows the standby navigation display", "SND is dark").
- **Minus and plus** turn their own unit's light, 5 percent a press however long it is held (`StandbyLights`): the level is said. The draw
  does not change with it, not even at 0 percent.

- **The menu** is drawn at y 265, at x 23 on the flight display and x 63 on the navigation display. While it is up on the flight
  display, the heading scale, the position and their sources are not drawn. A line's name and value are two texts on one place, the value padded
  with blanks. Before these rules the reader said "LS: SET SPD BUG 1:, white" and "Baro: 100, cyan".
- **A choice** draws two options, at y 265 and 288. The one in the cyan frame is what a push takes. On the flight display the
  option in cyan letters is the last one confirmed: DISPLAY METERS turned to ON drew ON white in the frame and OFF still cyan, and
  the push then set ON. It need not be in force: DISPLAY METERS, NAV and FIX exclude each other, and after FIX was chosen the METERS
  choice still drew ON cyan while its menu line read OFF and no meters were shown. So both options' colours are said, and nothing is
  claimed. On the navigation display the framed option is also the cyan one. CONFIRM / MODIFY has no frame: cyan is chosen.
- **An entry** is two rows (y 264 the latitude, 284 the longitude) of side, degrees, minutes and tenths; the cyan field is the one the
  knob turns, a push goes to the next.
- **INSERT** with waypoints in the plan points at an empty cyan frame under the plan's last one (TO, or NEXT when there is one).
  Three turns of the knob did not move it, so the line says only "INSERT below NEXT ...".
- **The plan on the navigation display** is no menu, though it stands where one does: FROM, TO and NEXT at y 248, 265 and 282 (label at
  x 20, waypoint at x 60; the waypoint of an INSERT has its label at x 16), and at x 217 the next leg, "074 T" over "224 NM". T is
  true: from N2515/E05121 to N2615/E05521 is 73.6 degrees true and 224 NM. Top right, "TO WPT" with the bearing over the
  distance to it; whether that bearing is true or magnetic is not drawn, so it is not said. The numbers are green, their units cyan.
- **The fix on the flight display** (DISPLAY FIX) is "FIX" and one text, ": 359d / 59NM".
- **Being set.** SET SPD BUG 1: 100 drew the same before and after the push that starts setting it, so the reader never claims it. This
  is also why there is no box to type a bug's value into: the knob's click would turn to another menu line when no value is being set.
- **Keys.** The unit shows a key's result one step late, 1 to 2 s after it. `StandbyKeyAsync` follows the unit for `StandbyWaitMs` and
  says each change; unchanged, the menu line that stays, else "pressed".
- **The altitude bug** is a short cyan stroke on the tape at x 238 to 254, read against the tape's labels (70 px each 500 ft).
- **A speed bug** is a short cyan stroke over the speed tape's marks at x 39.5 to 49.5 (recorded in flight on 2026-12-28: bug 1 at 251 knots),
  read against that tape's labels (44 px each 20 knots). It bears no number, so the row names its speed only, and off the drawn part of the
  tape (at a standstill, say) it is not drawn and not read.

Tests: `A350StandbyMenuTests`.

## A350-69

Which of the two "ISIS" gauges is which unit changes from one load to the next: index 1 was unit 1 on 2026-12-24, index 0 on 2026-12-26,
proven by the units' own MENU keys. While the reader took index 1 for unit 1, the ISIS window read the second unit, and "dark" while MODE had
that switched off. No variable says it, so `StandbyUnit` tells them apart by what they draw:

- MODE switches only unit 2 off, so one dark gauge beside a lit one, with `INI_BRIGHTNESS_ISIS_SND` at 0 and `INI_BRIGHTNESS_ISIS_SFD` on,
  is unit 2, whatever was believed. A unit without power draws dark too, but its light is not 0.
- The ISIS failure (the tablet's Failures, ATA 34) takes both lights to 0 and both screens dark at once (live 2026-12-26). The two pictures
  are read one after the other, so one can be seen dark before the other: with unit 1's light at 0 too a dark gauge changes no belief.
- Turned down to 0 by its own minus key unit 2 goes dark as well: it draws its texts and a black cover over them (live 2026-12-26). The
  light's 0 can come before the dark picture, so while the light came down that way (`NoteSecondLight`: to 0 from below `DimmedFrom`,
  where MODE takes it off at once) a dark gauge changes no belief: it may be unit 1, dark for another reason. Known and accepted: with unit 2 already dimmed below `DimmedFrom`, MODE switching it off looks the same, so that press settles nothing. It
  matters only where BA started while MODE had them swapped; the next press with unit 2 brighter settles it.
- Until that is seen the unit on the flight display, the other on the navigation display, is taken for unit 1, once, as they start. BA
  started while MODE has them swapped is wrong until MODE next switches unit 2 off.
- Built without unit 2 (`NotFittedSentence`), the gauge that lights is unit 1.
- A flight load forgets it (`OnSimContextReset`).

Tests: `A350StandbyMenuTests` (`The_unit_mode_switches_off_is_the_second` and the four after it).

## A350-63

`A350TypedEntry.PlanIsis` writes the QNH one step short and clicks the knob the last step ([A350-14]). With the menu open that click
chooses another line or steps a bug, and after MODE it turns the navigation display's menu. `IsisKnobTaken` reads both from the draws:
the ISIS QNH row says why it was refused, and the Altimeter window's entry sets the sides and says it of the ISIS once. With LINKED
INSTR at CPT/FO & ISIS the captain's side carries the ISIS, no click of its own is sent, and nothing is said.

Tests: `A350StandbyMenuTests` (`The_typed_qnh_is_refused_while_the_knob_works_something_else`,
`The_altimeter_entry_leaves_the_isis_out_while_its_menu_is_open`).
