# iniBuilds A350 (version 2.0.0)

MSFSBA reads and operates the iniBuilds A350-900, A350-900 ULR and A350-1000, version 2.0.0 and later; version 1.2.8 and
older are refused. What the displays show comes from the A350's display component (below), which only reads ([A350-1]); what
a display draws as one shape and no text, the ND's course bars and bearing pointers, comes from the simulator's values the aircraft
draws it from (`A350NdBeams`); the
cockpit is operated through the aircraft's own input events, clicks and KCCU keys.

This document describes 2.0.0 as the code at the time of writing does it and as it was measured. The rules are the
`.claude/rules/inibuilds-a350*.md` files, each in full in `docs/invariants/` under the same name. The pilot's description is
the guide's A350 section (`guide/airbus-aircraft.md`).

## The display component

The A350's displays are pictures; the aircraft publishes no text of them. MSFSBA gets what they show from a component of its
own, `A350DisplayEngine.dll` with the libraries it needs, in the folder `a350-display` beside the app. **The component is
closed**: its source is not public, and only the release and preview builds carry it ([updates.md](updates.md)). It writes
nothing into the simulator and needs no add-on and no Developer Mode.

- **What is public** is everything it is asked and everything done with its answers. The library `MSFSBlindAssist.A350Display`
  holds the contract: `IA350DisplayEngine`, the types a reading is made of (`A350DrawCapture` with its texts, frames, elements
  and shapes, `A350UnitFacts`, `A350TakeoffSpeeds`, `A350Minimums`, `A350BtvRollout`, `A350SimPause`, `A350LandingExits`,
  `A350ArrivalRunways`) and `A350EngineLoader`. The readers that turn a capture into lines, the windows, the call-outs and
  the clicks are the app's own code.
- **A build from the public source has no component.** The A350 then says "A350 displays not available: this build of MSFSBA
  has no A350 display component". What does not come from the displays works without it: the panels and their lights, the OIS,
  the tablet, the cabin panel, the printer and the levers.
- **Working on the A350 without it.** The readers' tests run on saved captures (`tests/MSFSBlindAssist.Tests/A350/Fixtures`)
  and the service's on a stand-in (`A350FakeEngine`), so all of the A350's code builds and is tested without the component.
  Whoever has it puts its files into the folder `a350-display` at the root of the repository (git-ignored): the build then
  copies them beside the exe (the target `CopyA350Display`).
  `tools/A350Capture` then records new captures for the fixtures, of a screen, of all of them or of what changes in a flight
  (its README; check a capture for account data before committing it).
- **The contract has a version** (`A350EngineContract.Version`). Raise it with any change to the library a component built
  before cannot answer; a component of another version is refused ("the A350 display component is for another version of
  MSFSBA"), never half used, and a release or preview build without one of its own version fails (UPD-11).
- **Preparing.** At the first start after an A350 update, and after some updates of MSFSBA, the component gets ready for the
  installed aircraft: "A350 displays getting ready", then "A350 displays ready" (about 13 s on the owner's PC); later starts
  say nothing. A package whose manifest version is below 2 is refused in one sentence, said once: "This A350 is version <x>.
  Blind Assist needs version 2 or later."
- **Checked at every start** against the A350's own L:vars ([A350-15]).

## The display units

Six `DU_A350` display units draw the flight, engine and FMS displays:

| Type | Unit | panel.cfg | At home: left / right display |
| --- | --- | --- | --- |
| 1 | captain's outer | `DU_OUTER_L` | 9 / 9 (blank; the OIS is an HTML texture over it) |
| 2 | captain's inner | `DU_INNER_L` | 1 PFD / 3 ND |
| 3 | center upper | `DU_CENTER_UPPER` (also loads the crash reporter) | 5 EWD / 6 SD |
| 4 | center lower | `DU_CENTER_LOWER` | 7 / 8, the two MFDs |
| 5 | first officer's inner | `DU_INNER_R` | 4 ND / 2 PFD |
| 6 | first officer's outer | `DU_OUTER_R` | 9 / 9 |

- **States**: 0 off (its power key), 1 starting (about 30 s; the unit's own "SAFETY TEST IN PROGRESS" and "(MAX 30
  SECONDS)"), 2 on, 3 failed. A failed unit stays failed until its power key is pressed off and on.
- **Display types**: 1 and 2 the PFDs, 3 and 4 the NDs, 5 the EWD, 6 the SD, 7 and 8 the MFDs (FMS 1 and 2), 9 blank, 10 and
  11 a third and fourth MFD display (the captain's outer unit with OIS ON CENTER, the first officer's outer after DISPLAY
  CYCLE). The display type names the screen; the unit and the half only say where it is shown. A moved display draws at the
  same own coordinates. A unit that is not on shows nothing, whatever it reports.
- **Coordinates.** The canvas is 1644 by 1024; the left display's origin is (-9, 0), the right's (841, 0), scale 1, on
  every unit in every state.
- **What moves.** The captain's inner unit off: the captain's ND and PFD go to the captain's outer unit (3 / 1, ND left).
  The center upper unit off: the EWD and SD go to the center lower unit, and the two MFDs are on no unit. The center
  lower unit off: the MFDs are on no unit. OIS ON CENTER (captain): the captain's outer unit shows 10 / 7. DISPLAY CYCLE
  (first officer, its AVAIL light lit): the first officer's outer unit shows 8 / 11. VIEW OFFSIDE changes no unit.
- **The other gauges** draw on their own: the FCU, the three RMPs, the BAT display, the two standby pictures (`SFD`, `SND`), the
  two standby units as `ISIS` 0 and 1 (in either order, one load to the next: [A350-69]), the two HUDs, and on 2.0.0 the refuel panel's `REFUEL_PANEL` (450 by 180).

## The display service, by screen

`A350DisplayService` reads a screen through the unit that shows it ([A350-29], [A350-32]): the six units' facts first,
then the On unit hosting the screen (its home first, else the first in cockpit order), drawn and split into its two
displays. What the windows and status displays then say (`A350ScreenReading`):

- at home, the display itself; on another unit, the first line "On the center lower screen." and the display;
- a unit starting reads the unit's own words (its safety test notice); a screen on no On unit, "Not shown on any screen.";
- a display the draw shows dark reads one line saying so ([A350-31]: dark is what the draw shows, `A350ScreenReading.Dark`,
  with the closing black overlay of a dimmed display counted, `DrewDark`), in every window, panel and hotkey the same
  sentence, `IniBuildsA350Definition.DarkScreen` ("Dark: its screen is off or has no power."): the PFD, E/WD, SD, ISIS and
  SND windows too since owner check 24 (2026-12-20, `A350DisplayRows.Status` for `DisplayOff`), where they said
  "<display>: not available, display off"; "not read yet", "nothing shown" and "read failed" keep that form. The ECAM
  panel's SD page status display (under its "<page> page" line), the E/WD text with both displays dark, and the MFD window
  with an empty capture say it too (`A350SdText`, `A350EwdText.FromView`, `A350MfdWindow.NoPower`), where they said "The SD
  is off: no power.", "The E/WD and SD are off: no power." and "The MFD is off: no power.";
- a unit type the tables do not know makes the reading "The A350's display units could not be read." ([A350-32]).

**Display reconfiguration call-out** (`A350UnitChangeCallout`, row "Display reconfiguration call-out"): from two agreeing
readings of the six units, "Captain's inner screen failed.", "Center lower screen off.", "Engine and warning display now on
the center lower screen.", "Captain's inner screen working again."; failures first, then units off, then moves. Silent on the first reading, for 5 s after a display
key pressed through MSFSBA (a failure still speaks; the window renews while a unit starts), and when more than three
units change at once (power up or down). **Monitor source** (`A350MonitorSource`): while the captain's PFD is on no screen,
the call-outs and readouts follow the first officer's, said "Call-outs from the first officer's PFD." and back.

## Operating the displays

- **Unit views.** Each unit has a Coherent view; MSFSBA tells them apart by the guid order of their `DU_A350` instruments,
  checked by the crash reporter, which only the center upper unit's view holds (`A350UnitViews.Resolve`, [A350-8]):
  captain's inner, first officer's inner, center upper, center lower, captain's outer, first officer's outer. Never by
  VCockpit number.
- **A click** goes to the unit view that shows the display, at the display's own point moved by its unit's origin
  (`A350UnitClick.ToView`, [A350-30]): MOVE, DOWN, 120 ms, UP, CLICK. The ND takes the mouse only with the side's KCCU
  cursor on it and the MFD only with it on the MFD; the side's KCCU key is held 180 ms first ([A350-4], [A350-3]).
- **The display power keys** are momentary and named by unit: Captain outer and inner display, Center upper and lower
  display, F/O inner and outer display.
- **Each display's brightness and contrast keys** (`A350DisplayLight`, the Display Brightness panel, 24 rows): the map calls them
  controls nothing can drive, but the key's input event works them, 1 pressed and 0 let go (measured 2026-12-26: a key held 100 ms
  is one 5 percent step, held on it runs from 100 to 5 percent in about two seconds, left at 1 it never stops). Each row's label reads
  the level it moves (`INI_BRIGHTNESS_DU_<unit>`, `INI_CONTRAST_DU_<unit>`), which only the aircraft writes. A display dimmed to 5
  percent still draws, so it reads as ever.

## The displays

### PFD

Read from the captain's or first officer's PFD wherever it is shown (`A350Pfd`). 2.0.0's scales: altitude tape 0.35 px a
foot, its index at y 393.3; the drum 1.0 px a foot, window center 390.9; speed tape 4.8 px a knot; heading 7.2 px a degree,
index at x 356.0. Flags read one line each (V/S, TCAS among them); the red RA is said as the radio altimeter's flag, as heard alone
it is the TCAS's word. With every ADR failed the speed and altitude come from the ISIS, then a backup, and say so ("ISIS SPD", drawn on
two lines, "BKUP ALT"); with every IR failed the heading scale is the GPS's track ("GPS track: 039, true") and the attitude the ISIS's
(OTHH, 2026-12-25, `A350FailedSensorTests`). Below zero feet no tape signs its labels: they and the drum grow downward, on the HUD and
the SFD too (`A350Pfd.Altitude`; until that day both said 40 ft for -260). Also read: the take-off trim reminder ("T.O THS FOR: 41.1
%, amber", "FMS CG: 26.4 %, magenta"), the LS type ("LS: ILS, …"), the white selected altitude, a linear deviation off its
scale. The wing symbol's speed brake pointer and ground spoiler arrow are shapes with no text, read by their boxes after the
flaps (`A350PfdSpeedBrake`): in words against the scale's two marks, half and full, as the pointer's angle gives no percent (at
half lever it stood at 0.556). What 2.0.0 draws as untextured strokes and fills and no text is recognised by kind, colour, size and place
(`A350PfdSymbols`): VMAX, VLS, V alpha prot and V alpha max (each strip's end, a speed at y + 11.3), the overspeed protection, the
managed target, its margins, the short-term managed speed, the trend, the flight director's bars, the slip index, the sidestick
order, the yaw bar, the tail strike limit, the track, the LS course, the gear and the pitch trim. Shift+5 reads the alpha speeds
from those strips, and says "Alpha protection not available" while the tape shows none. A green mark over 210 to 220 kt with flaps
1+F has no known name: "Speed mark: 210 to 220, green". Measured over the 203 recordings of the flight to OTHH (2026-12-24).

### ND, the airport map and BTV

The ND window (Output Alt+N) reads the ND line by line and clicks where a sighted pilot clicks (`A350NdPage`,
`A350NdInput`). Mode and range are encoders on 2.0.0, stepped: mode 0 LS, 1 VOR, 2 NAV, 3 ARC, 4 PLAN; range 0 to 4 the zoom
ranges, 5 to 11 10 to 640 NM. Never send one side's mode step and range step in one calculator string. In ROSE NAV the
aircraft draws the selected heading as a bug with no figure and no cross-track figure, so neither is read; ARC draws both
(flight 2026-12-19, F3). The draw cannot tell a selected heading from a selected track, so the ND window names the mark by
the FCU's own selection, `L:INI_TRACK_FPA_STATE` (already streamed for the FCU windows): "Selected track" in TRK/FPA,
"Selected heading" otherwise or while unread (owner check 25, 2026-12-20). The ND window (its list and the reads its BTV
steps make), the Displays panels' Captain ND and First Officer ND and their hotkey read it alike, from one test,
`IniBuildsA350Definition.TrackSelected` (through `ReadDisplay`). The path's symbols, the traffic's climb or descent arrow, the LS
course pointer and the heading bug (ROSE and ARC, `A350NdMap.Compass`) are told by their strokes and fills alike; the vertical
display's are placed on its two scales (`VerticalDisplaySymbolsOf`), and a name it clips under its foot is not read. The level-off in
a descent and the intercept point are in no recording yet. Changing ARC to ROSE moves the aircraft's own range
selector (80 to 160 and back), and MSFSBA says that range change (F4).

Picking from the function panel's list puts the selection on the field it belongs to, which shows the pick; a closed menu or
erase dialog puts it back on the line it was opened from, or the nearest one left (`A350NdPage.SelectionFor`,
`A350LinePlace`). The MFD window does the same with a question of the aircraft's (`A350MfdPage.QuestionJustClosed`).

A point's menu starts with its name ("Menu of OMDB30R, green"), and a menu that comes takes the selection, a second one too. The
menu is drawn last, so its last item is the draw's last control: its texts run to the end of the draw, those in its box. "Close menu",
the window's own last row, clicks beside the menu until it is gone ([A350-64]).

The DIR TO panel (a waypoint's or P.POS's DIR TO, live 2026-12-25) takes the vertical display's place, and at an airport map's zoom the
aircraft draws it over the function panel: it is read first, apart from the tabs. Its chosen option is yellow, its course box always stands
beside CRS IN but is the chosen option's. The range map ends under the messages' box while the vertical display or the DIR TO panel is
drawn: a name the draw holds below y 745 is not on the screen (compared with the cockpit) and is neither read nor clickable.

One click can open two menus, the map's and over it a point's (OMDB B1, `v2_nd_two_menus`): `MenusOf` tells them apart by the runs
their items stand in, the one drawn last first, and the map's, which draws no title, is headed "Menu of the map". Their boxes overlap,
so an item is clicked where it lies alone (`FreeX`): the middle of DELETE lies on ADD CROSS too. Enter on a name with a menu open
presses once more when the first click only closed that menu, and says "No menu there" when none comes. A message of the ND's own that
comes up within 6 s of a press is said (`NewMessages`): DISPLAY AIRPORT outside Plan answers only with SET PLAN MODE, then ARPT MAP LOADING.

The function panel's rows read as names with their values (`A350NdPage.PanelRow`): "RWY 34L TORA: 4250 M, green"; with
nothing entered on LANDING, "RWY: none, green; ROW LDG DIST: none, green". STATUS's headings each read
with the value drawn under it (`IsHeadings`).

A cross or a flag says the item it marks (`A350NdMap.MarkedItem`): "Cross on runway 16R/34L: 6 o'clock, 1.5 km, off the
screen" (`v2_nd_mapdata_cross`, where the function panel covers it). 2.0.0 moved
the cross within the ND's atlas (712,101); the flag's new place is in no recording yet, so it goes by its size, 18 by 26.

The Displays panels and their hotkey read an open function panel in the window's words too, after what the ND shows
(`A350NdPage.Panel`). "END" among the taxiway names is no taxiway: it is the exit line that ends with the runway
([A350-23]), and reads "Runway end" (`A350NdMap.RunwayEnd`).

A navaid's ident reads "Navaid MIN, cyan", on a line of its own, where its symbol proves it (`A350NdMap.IsNavaid`: a circle
16.08 px across, its middle 12.5 px left of and 13.5 px above the ident). In about one recording in twelve of 2026-12-24 the
ND's shapes are recorded away from its texts; the symbol proves nothing there and the ident reads bare, still alone.

The ND's own figures at the top (ground speed, true airspeed, wind, procedure) are drawn at whole pixels; a waypoint's label
passing there is not, and stays out of them. A target's flight ID is the name exactly over its speed, never the flight plan's
runway label beside it (`A350NdMap.TrafficIdentOf`). A target the vertical display covers is drawn all the same, and not visible in
the cockpit (compared at 21,000 ft, 2026-12-26): it is not read (`A350GroundDisplays.TrafficHidden`).

MSA or MORA reads with its figure (`A350GroundDisplays.ReadNd`): "MORA: 2500 feet, magenta". Above the vertical display's
range the name stands over its top edge (y 768) with the figure 51 px under it. In ROSE LS on an ILS the
aircraft drew the figure at its place under the display (y 990) and no name: "MSA or MORA: 4900 feet, magenta". Low down the scale goes below sea level:
"Vertical display altitudes: 2000 1000 0 -1000, white".

On PLAN the vertical display is centered on the waypoint the map is centered on, its scale running both ways ("80 40 0 40 80"): distances
read "before" and "after the map's center". Its plot runs from x 175 to 705 of the ND's own coordinates, its middle 440. The plan's altitude
constraints are triangles (18.85 px strokes): one pointing up has its tip on the altitude to be at or above, one pointing down on the one to
be at or below, both together a window or, tip on tip, an "at". The capture holds a triangle's box and not its direction, but only the tip
lies on a round altitude (`VerticalScales.LimitsOf`; OTHH's arrival read from OMDB's stand, 2026-12-25). The circled 1 and 2 are the F-PLN
page's (FLAP1) and (FLAP2) (`A350NdMap.CircledName`). The predicted path and its symbols are drawn at the gate too, once ZFW, ZFWCG and
BLOCK are entered on FUEL&LOAD. On PLAN the cross-track error stands at 25,690. While a temporary plan exists the DIR TO panel's course box
stays on the screen with the panel closed: "DIR TO course: 244°, cyan".

BTV's exits are the aircraft's own ([A350-23]); measured against the MFD at EDDB 06R: M4 1218.4 m … END 3718.3 m. The
rollout distances are BTV's own (`A350BtvRollout`); on the autoland of 2026-12-19 the app said "1190 meters to exit", 790,
480, 290, 140.

Arm exit (`A350BtvArming.ArmSteps`, run by `A350NdWindow`) sets the landing runway, types the exit's distance into the
LANDING tab's BTV EXIT AT and presses A/BRK. Three things it does since the owner's approach to KMIA of 2026-12-21, each
from his logs: a LANDING tab just clicked is read until it holds the runway; A/BRK is pressed only once the field shows the
typed distance, typed once more if it does not, and left alone if it still does not ([A350-52]); with BTV already armed,
A/BRK goes off before the new exit is typed, as the aircraft wipes the exit when A/BRK goes off on BTV ([A350-51]). SET LDG
RWY on the map needs the airport in the active F-PLN (else it is grey under "ARPT NOT IN ACTIVE F-PLN", and BTV EXIT AT is
grey too); the MFD's note pad, open, takes a typed ND entry's keys, and the entry's ESC closes it.

Far from the airport the zoomed ND says ARPT MAP LOADING for up to a minute, with no name, exit or function panel on it. The
window's BTV steps wait for it ([A350-57], `A350BtvArming.MapStillLoadingAsync`), saying "The airport map is loading." once.
Closing the window ends the run and puts the ND back ([A350-59]).

After the last A/BRK press and before the ND goes back, Arm exit reads the BTV block's exit row
(`A350BtvArming.ReadExitRow`, the run's last step on the zoomed map) and its read-back says what the row shows beside the
distance, in the aircraft's own words and without the color: "BTV armed, exit K9, 1839 meters. The ND shows TOO SHORT. ND
back to Arc, 40 NM. …", and the same sentence in the not-armed read-back, ahead of its advice (`ExitRowRemark`; the owner,
2026-12-22, "Yes, say it"). With the distance alone in the row nothing is added. Seen at OMDB 30L that day, at cruise with
BTV armed on K9 (1839 m): the row drew "EXIT" white, "1970" amber (the aircraft's own figure, 131 m more than the typed
one), "M" cyan and " TOO SHORT" amber. The words are drawn with the entry, seconds before the step reads the row (the
owner's logs of that flight): the first arming's entry (K11, 1583) was done at 13:07:03.756 and the ND message call-out had
the words in two reads running by 13:07:04.124 ("ND message: TOO SHORT, amber"); A/BRK was pressed at 13:07:08.5, and the
step reads 1.5 s after that press. They stayed: 17 reads of the first officer's ND between 13:20 and 13:29, at three zoom
steps, ten of them with the function panel closed as the step finds it, each gave "BTV exit: 1970 M, TOO SHORT, amber", the
line `ExitRowRemark`'s test holds. So the step waits for the row (`ExitRowDrawMs`), not for the words. The sentence with the
words is not heard in the sim yet. Two things follow from the call-out (`A350NdMessageCallout`, which takes the row's words
for an ND message). At a first arming the words are said twice, by the call-out as they appear and by the read-back.
Changing the exit with BTV armed, the call-out says nothing (the 13:10 run): the words stand when the knob reaches Plan,
inside the knob's quiet window (`ModeChangeQuietMs`), are taken silently, and do not change with the new exit; there the
read-back alone says them. Not known: whether the aircraft shows TOO SHORT at cruise for the cruise speed alone.

Seen in the owner's Clear BTV of that flight (BTV armed on K9), not looked into: after the click on BTV EXIT AT and the CLR
and ENTER, "ENTRY OUT OF RANGE" was spoken (an FMS message); the A/BRK press that followed took BTV off and wiped the exit
("BTV off.", the aircraft's exit offset 0 afterwards).

On the ground nothing typed takes the exit off (OTHH's 34L from the stand at OMDB, 2026-12-25): CLR and ENTER, BACKSPACE and
ENTER, a 0, and A/BRK (RTO on and off) all left 435 M in BTV EXIT AT. The map does it: SET BTV EXIT in the menu of an exit the
aircraft accepts, then UNSET BTV EXIT in the same menu; an exit typed as a distance has no UNSET of its own. Clear BTV therefore
reads the field after its keys and says an exit that stays.

The window's BTV row reads Read exits, BTV exit, Arm exit, Landing runway, Arm runway, Clear BTV, BTV (the owner,
2026-12-22: the runway chosen in the MFD is set already, so its two controls come after the exits'). The Landing runway box
lists the runways of the flight plan's arrival airport as the aircraft's own airport map has them (`A350ArrivalRunways`, the
ND not touched), from the window's opening, with BTV's landing runway selected; it is empty until the aircraft has loaded
that airport's map, which Read exits does where it has to. Arm runway clicks such a runway on the map only while the ND
shows that airport ([A350-53]): on the ground the ND in Plan shows the departure's map.

### FCU, RMP, standby displays, BAT, HUD

- **FCU**: its texts are drawn at about 0.8 size on 2.0.0; read under their own labels. A bearing pointer key that draws its
  pointer's glyph is named as its panel row is, "VOR 1" or "VOR 2", with no "symbol" (owner check 26, 2026-12-20).
- **RMP**: every page is read as drawn (`A350RmpPage`); keys are pressed in the RMP window. Its STBY RAD NAV key opens the NAV page's
  LS and VOR; it has no input event, so the window writes the variable behind it (`A350Rmp.RadioModeVar`: `INI_CPT_RADIO_MODE` for
  RMP 1, `INI_FO_` for RMP 2, `INI_OVHD_` for RMP 3; 1 is on). It takes a write without power too, so on a dark RMP the key is refused in
  words; closing the window with it on says so once (`A350RmpWindow.SayStbyRadNavStillOn`), as nothing else shows it. A frequency
  being typed is drawn a digit a text, 40 px apart, and reads as one standby; a tune's read-back never takes it for the standby the
  radio holds (`RmpLine.EntryUnderWay`). Each key goes once the aircraft has taken the one before ([A350-68]).
- **SFD** (the ISIS) reads its tapes and baro, its flags, black words each on a filled box, in the box's color ("HDG flag, amber"), and
  its alignment's countdown ("INIT 41 s, red"); the **SND** is not fitted unless the livery fits it (`INI_OPTION_FO_ISIS`
  0; the tablet shows it grayed), and its window, status display and keys say so.
- **The standby units' menus** ([A350-62], [A350-63]): MENU opens and leaves a unit's menu, the knob chooses a line, an option or a value,
  STD/CHANGE is the knob's push. `A350StandbyDisplays` reads the menu first, on either picture; the windows show their unit
  (`StandbyFeed`), also after MODE swapped the two; a key's result is said from the unit's next draws (`ReadStandbyKeyBack`).
- **BAT**: the voltages; only position 2 draws a background without figures.
- **HUD**: fitted with `INI_IS_HUD` (the tablet's Settings, Aircraft tab); stowed (`INI_HUD_LEFT_STATE`) it draws one
  black fill. Heading scale and pitch ladder 64 px a degree; the
  pitch is read off a ladder label's unturned height (its zero at y 423.7), the PFD's figure within 0.1. What turns
  with the bank, the ladder's labels (unturned, x 550 and 1052) and the heading labels, is read off the glass before the FMA's
  columns, as "Pitch scale" and "Heading scale"; one heading label alone is proved by the ladder. The FCU's heading, while off the glass, is a figure
  at its right edge 42 px over the heading labels' row, turning with them (all 38 recordings of 2026-12-24 that draw it): "Selected
  heading: 250", or track while the FMA shows TRACK or FPA, as on the PFD; not seen at the left edge. The minimum stands across two
  FMA columns, BARO under the lateral one and its figure under the engagement's; METRIC ALT adds the selected altitude as one text
  ("6710M") and the altitude as a figure and an "M" of its own. Its darkness is the closing black overlay at alpha 1 minus brightness.
  What it says with a drawn mark alone (`A350HudSymbols`) are pieces of one picture, `HudElements.png`, known by where in it each starts:
  the speed tape's marks, limits and trend, each with an offset measured against the PFD of the same seconds (within a knot over about a
  hundred pairs, 2026-12-24 to 27), the energy chevrons (level 5 px under the vector's middle; above it in every acceleration of
  0.5 kt a second or more, below it in every such deceleration, 616 draws), the speed error bar (5.4 px a knot, 19 at most), the slip index
  and the ILS's scales (54 px a dot). A satellite approach (FLS) puts double diamonds on the same scales, other pieces of the picture; the
  PFD and the ND on ROSE LS draw them too (`A350PfdDeviation`; RNAV 34R at OTHH, 2026-12-27). The glideslope's figures differ a little
  between the two, 1.1 dots on the HUD beside 1.3 on the PFD, which draws its scale closer together toward the ends: each is read as it
  is drawn. On the ND the localizer's bar has no line with an FLS: no radio receives it, and the bar is taken from the radio. The chevrons' dashed forms in the picture were never drawn. The linear deviation's whole dot stands
  at the profile's altitude on the altitude tape, as on the PFD, where it had no line either.

### E/WD, SD and the ECAM control panel

The center upper unit's left display (class `EWD`) draws the engine display, the SD page and the permanent data; its right
display (class `SD`) draws the warning display and the mailbox.

- **E/WD** (`A350Ewd`, `A350EcamMonitor`): every warning line with its color, procedure steps by color (to do, done), the
  aircraft's own questions (YES or NO) read as drawn, an answered one as "Answered YES"; the green arrows of a list longer than its
  place as "More above" and "More below"; a wheel pressed in the window says the line the ECAM cursor then stands on; the three call-out rows (warnings, cautions, memos) and "cleared".
- **SD pages** (`A350SdPage`, `A350_SD_PAGE`): per-page tables for ENG, APU, BLEED, COND, CAB PRESS, HYD, ELEC DC, ELEC AC,
  FUEL, WHEEL, F/CTL, DOOR (its cabin vertical speed is drawn in flight only), CRUISE and STATUS; VIDEO reads "picture, not readable".
  C/B (page 15) has no key of its own: the ECP's ALL key steps ENG, DOOR, WHEEL, FUEL, EL/AC, EL/DC, HYD, F/CTL, APU,
  BLEED, COND, PRESS, VIDEO, C/B and round again. iniBuilds draws nothing on it but the title "CB" and an amber "CB"
  (live 2026-12-24), read as "C/B page" and "CB, amber". For a few seconds after ALL the SD draws a menu of those pages
  over the permanent data, the current one in a cyan box (`A350SdPageMenu`): one line of its own, "Page menu: ENG, DOOR,
  … C/B; on F/CTL", and what the menu covers (TAT, SAT, the flight time, the clock, the gross weight) is left out of the
  permanent data while it is up. The gross weight read-out still answers: the draw holds the figure. WHEEL has
  two tables, the A350-900's eight brakes and the A350-1000's twelve, and reads the one whose white brake numbers the draw
  holds, all at their places (`A350SdPage.WheelBrakes`, rule A350-39); a draw holding neither set has its brakes refused
  in words. The STS key opens STATUS only when there is status to show. STATUS's "PRESS STS FOR NEXT STATUS PAGE" (black
  letters on a white box) is read with no color word, every other line with its own (owner check 33, 2026-12-20). A
  range a page draws as three texts, a figure, a word and a figure (COND's and CRUISE's cabin temperature: a green "19",
  a white "TO", a green "21"), is said as one range in the figures' color, "Cabin temperature: 19 TO 21 °C, green"
  (`A350SdPage.AsOneRange`; owner check 16: "Yes, one range"). Two figures of different colors stay as drawn, each with
  its own color.
- **SD symbols** (`A350SdSymbols`) are read from strokes and fills, each kind only where a pair of 2.0.0 captures proved
  both states: valve (a ring and a bar along or across its flow line), pump (running, standby, off, LO), flow line, marker,
  contactor, transformer, battery ring, outlet, door, a flight control surface with which way it is off and how far of its half scale
  ("up 55 percent", "full down"), the rudder, each wing's seven spoilers, and on WHEEL the gears with their doors ("Nose gear: down, green;
  doors closed, green", "in transit"), the brake pressure bar (the higher side), the two accumulators' needles; on HYD each
  reservoir's level ("70 percent, green, in the green range"; "no level drawn" for an empty glass, never recorded); on CAB PRESS each
  outflow valve's part of its quarter turn ("closed" only lying flat, as with DITCHING, else "nearly closed"; "fully open" on the stand, "open 10 percent" in the cruise), the avionics' extract valve and, with the selectors at MAN,
  the targets (the altitude's a figure, the vertical speed's a mark on the scale alone) (`A350SdGauges.cs`; recorded
  over a whole flight and at OTHH's gate on 2026-12-24 and 25) and the arc over the hottest brake's wheel ("Brake 12: hottest,
  amber": green, or amber over an amber temperature; a wheel itself is drawn alike hot or cold). Generators have no rule
  yet. Two kinds read groups of boxes instead ([A350-38]): F/CTL's actuators and WHEEL's hydraulic supplies (each box its
  system's letter or "electric", its color, "failed" in an amber frame) and F/CTL's flight control computers (a number or X
  and its color), one named line a group; the texts such a line says leave the page's text lines (`A350Symbol.Covers`).
  WHEEL with MORE also names each tire's pressure, only under the PSI the page draws with them (`A350SdPage.WheelLayout`).
  On the A350-1000 a bogie's brakes are one line with two supplies, the yellow system's box between the first and second
  rows and the green system's between the second and third ("Left brakes hydraulic supply: Y green, G green"); each is drawn
  by its own system's pressure, so each is said on its own (`A350SymbolPlace.TextsInstead`).
- **COND's pack numbers** are said in the color the aircraft's own variables give them (`A350CondPacks`), not the draw's. The aircraft
  holds two objects each for INI_AIR_PACK1_FAULT, INI_AIR_PACK2_FAULT, INI_AIR_BLEED_ENG1, INI_AIR_BLEED_ENG2 and INI_AIR_X_BLEED, one of
  them never written after the start, and the display component answers from that one: with both packs on and green in the cockpit its
  draw had them amber (OTHH, 2026-12-25). BLEED draws from values of its own and is right. The repair belongs in the component.
- **WHEEL's gears and gear doors** are told from the aircraft's own variables too (`A350WheelGears`: INI_GEAR0 to 2, _POSITION and
  _DOOR_RATIO), by the page's own limits: the triangle stands from a position of 50, a door is open at any ratio over 0. The component
  answers them from a copy the aircraft no longer writes: on the A350-1000's flight to Vienna (2026-12-28) both main doors read open from the climb
  to the stand, and after the landing the right gear read in transit, with three gears down behind closed doors in the cockpit. The
  triangle's red or amber ("not locked") stays as drawn.
- **ECP keys** are L:vars the aircraft resets: one write of 1 ([A350-3]). The SD knob's light reads 1 while a page the pilot
  chose is shown.

### MFD and the mailbox

The MFD window (Input Shift+M) reads the side's MFD wherever it is shown and clicks through its unit view. The header menus
keep their positions on 2.0.0; WHAT IF is new (SEC INDEX, its revision menu); DATA, STATUS has two navigation databases and
SWAP. Pages titled differently from their menu path: DATA, PRINTER titles itself ACTIVE/PRINTER; DATA, NAVAID prints no
title.

- **A typed field must be confirmed with the KCCU's ENTER key**: left unconfirmed, the entry is discarded when another field
  is clicked.
- **The checklists**: an item is a check box, cyan "not checked", green "checked" (`A350MfdPage.ChecklistItems`). On C/L MENU a completed
  checklist's title (`CheckListMenuItemUIButton`) turns from cyan to grey: "completed", never "dimmed", and Enter presses it; in the flight
  of 2026-12-24 each of the five titles drawn grey was a checklist gone through. What the aircraft does with the press is not known yet.
- **PERF's phase tabs**: the tab of the current flight phase is drawn green and reads "active" after it ("DES tab, selected,
  active" on that tab, "DES tab, active" from another); only on a page titled .../PERF (owner check 34, 2026-12-20).
- **The notepad key says what it did** (the owner, 2026-12-22: "Yes, say it"). The KCCU's NOTEPAD key (Alt+N in the window)
  opens the notepad over the scratchpad's row and closes it, and changes no page, so nothing told the two apart: a slip of
  the key left it open, and the next typed entry went into it (the owner's landing at KMIA, 2026-12-21, [A350-52]'s case).
  `A350MfdWindow.NotepadKeyAsync` reads the page before the key and then every 300 ms until it shows the other state (2.1 s
  at most; the display showed the key within 0.7 s, live 2026-12-22), and says "Notepad open" or "Notepad closed" as the
  last read has it (`A350MfdPage.NotepadOpen`), also when the aircraft took no key; a screen with no page says nothing, and
  of several presses only the last speaks. The page under the open notepad reads as an empty scratchpad
  (`A350MfdPage.Scratchpad`), so an FMS message still standing is said again once the closed notepad shows it ("Notepad
  closed", then "D-ATIS RECEIVED", live 2026-12-22): left so, as any message that shows again is said (the owner,
  2026-11-25: no change to how a message is said when it resurfaces). Pinned by `A350MfdNotepadKeyTests` and
  `A350MfdWindowMessagesTests`, on the captures `v2_mfd_fo_notepad_*` (the first officer's MFD, open on DATA/STATUS and on
  the checklists, which have no box).
- **What the flight of 2026-12-23 (OMDB-OEJN) changed in the MFD window**, unit-tested, not yet tried in the cockpit:
  - A page is drawn without its message for one read, so a message was said again as the page changed. The first empty read of
    a NEW page no longer counts (`A350MfdWindowMessages`); on the page it stood on, a message shown again is said, as above.
  - The A350 types an entry a key a frame, so at 17 fps the list read a field half typed ("OAT: 2", then "+27"). After an entry
    the page is shown once two reads agree on the field (`A350MfdWindow.AfterEntryAsync`), the timer's reads waiting.
  - An FMS page's top line (D-ATIS RECEIVED, a company flight plan or winds received) is said by the background reader
    (`A350FmsNotices`), under the FMS messages' Ctrl+M row. ATC COM's own top line decides nothing.
  - ATC COM's REQUEST page reads a request's form first, then its menu of requests (`FormBeforeItsMenu`); the two were mixed row
    by row.
  - The step and scroll keys have no text: `A350MfdPage.ArrowName` names them by their icon (one mark or two, over or beside one another, dark
    when there is nothing further) and their place, seen in the cockpit on 2026-12-25: ◀◀ ▶▶ "Previous" and "Next"; ▼▼ left of ▲▲ on one row
    "Scroll down" and "Scroll up"; in a column (SURV's TRAFFIC) the doubles are a page, the singles a row. After Enter the window says what
    came up (`SteppedTo`). SURV's STATUS & SWITCHING and CONTROLS say "inop" for a function drawn in amber, and which system each group
    has selected (`A350MfdPage.SurvStatusBox`; the ATA 34 failures of 2026-12-25). An F-PLN's own pair is left out, as Page Down and Page Up turn it.
  - Page Down and Page Up turn an F-PLN by a whole page (`PageFlightPlanAsync`): one step of the KCCU's wheel moves it one row, and
    "Next page" brought one waypoint. Eight steps 150 ms apart moved it eight rows, none lost (live 2026-12-25).
  - A page with one page key a way is turned by that key (`PagingKey`, `PageByKeyAsync`): on D-ATIS/RECEIVED the wheel does nothing,
    and "Next page" was said over New York's unmoved page 1 of 2. At an end the aircraft leaves the page as it is ("End of list").
    That page's "PGE" and "1/2" are one text over a key with no words, which does nothing: it is not listed.
  - A menu that names no opener (a waypoint's revisions, F-PLN INFO's list) puts the pilot back on the line it was opened from
    (`MenuFrom`, `MenuLeft`): CPNY F-PLN REPORT closes the list and changes nothing else, and the selection stood on a waypoint.
  - A display reading that failed is made once more before a press is refused (`A350DisplayClicker.ReadForPressAsync`).
  - A key whose words other keys of the page share (D-ATIS's three SEND REQUEST) is followed by its place, not its words
    (`A350MfdPage.OneOfSeveral`): OTHH's ATIS in, the selection stood on OEDF's SEND REQUEST (live 2026-12-25). A form a key's
    list opens (CLEARANCE, DEPARTURE) is drawn a reading after the list goes: the selection still moves to its first line
    (`LateForm`), unless the pilot has moved on.
  - D-ATIS: "TA’IF" is no torn text (`A350MfdPage.AsDrawn`). Its keys read by their own words ("UPDATE OR PRINT", ">>>"): with two
    received ATIS (OMDB and OTHH, 2026-12-24) each also took the ATIS's text left of it, already read as its own line.
  - The four FCU value windows are tracked apart (`ShowTrackedWindow`'s key). With the altitude window left open, the heading key
    brought that one forward and a heading typed there, 175, became an altitude of 200 ft.
  - The Landing Exit Planner opens with the FMS's own destination and landing runway (`LandingRunwayAsync`, the source of the ND
    window's Landing runway box); it opened empty with OEJN 34L in the FMS. The wait of up to 2.5 s is said ("Reading the FMS
    landing runway."), and a press meanwhile opens no second window. With no runway to be had the window says why as it opens
    (`AircraftLanding.Missing`); an arrival without a runway still gives its airport.
- **Letters typed at an open list** ([A350-61]) search its entries alone (`A350MfdListSearch`), past the rows on screen too. OTHH
  34L has 22 arrivals under nine rows (live 2026-12-24); the scroll bar's thumb gives the count and the place, and the edge rows
  say "more above" and "more below".
- The **mailbox** is drawn by the center upper unit's SD display, own y 0 to 270; its keys SEND (637, 9), CANCEL (637, 61),
  PRINT (29, 163). Its window is Input Ctrl+Shift+D. Its lines are said without colours (`A350Mailbox.Said`, [A350-37]);
  the reader (`A350Mailbox.Read`) keeps them.
- **A message behind the one shown** is only counted by the display ("MSG 1/2"): at OMDB (2026-12-25) the clearance came behind
  the status message and nothing was said. `A350UplinkCallout` says "Another ATC message, MSG 1/2" once, never for one the pilot
  recalled or passed there; the two message arrows say "Message 2 of 2" (`A350Mailbox.MessageShown`).
- **"Sent" after SEND** (`A350MailboxWindow.HasLeft`) is said only from a mailbox read since the press: one that cannot be read, is
  dark or is on no screen is looked at again, up to 20 times half a second apart, never taken for an emptied one.
- **The mailbox's page arrows are no lines of its window** (the owner, 2026-12-19: it "should behave similarly to the MFD
  where there are no controls for this"). The mailbox draws them at own (557, 50) and (557, 94), in a one-page message
  too; `A350Mailbox.Read` still returns them, `A350MailboxWindow.PageLines` leaves them out (`A350Mailbox.IsPageArrow`),
  and Page Up, Page Down, Alt+Up and Alt+Down (`A350MailboxWindow.PageKeys`) press them where the reading has them
  (`PageArrow`), saying "Next page" or "Previous page" once the click is made; with no arrow drawn, "No pages to scroll".
  The arrows between messages stay buttons of the list. Pinned by `A350MailboxTests`.
- **A page key turns only inside the message** ([A350-42]; the owner's flight of 2026-12-20: a clearance of two pages, "PGE 1/2";
  Page Down to "PGE 2/2", and Page Down once more showed "PGE 3/2" over an empty page). The aircraft neither greys nor
  hides an arrow at a message's first or last page, and takes a click on the lower one on the last page (that flight's
  debug.log: "Mailbox: click 591,116" twice). So an arrow drawn is no page to turn to: the display's own count is
  (`A350Mailbox.PageCount`, the line "PGE n/m"). `A350MailboxWindow.PageTurn` clicks only while the count has a page that
  way; on the last page the next-page key says "Last page", on the first the previous-page key says "First page", and
  with no count drawn (a message of one page draws none) both say "No pages to scroll"; nothing is pressed. A count
  already past its end still turns back. The key decides on a fresh reading (`NowOrListedAsync`), not on the list's,
  which is up to a second old, and a key pressed while a turn runs does nothing. The capture `v2_mailbox_uplink` is that
  clearance on page 1 of 2, the sixth of six messages (recalled in cruise, 2026-12-20): the count under the page arrows
  ("PGE" at own (590, 195) over "1/2"), the page arrows drawn exactly as a one-page message draws them, and the message
  arrows drawn with their fills at own (28, 9) and (29, 125), both on the last message too.
- **Enter presses a button only while the mailbox still shows the message the list does** ([A350-42]): a message that has
  just arrived draws its own answers at the same places ("The message changed: nothing was pressed").
- **The ND, MFD and mailbox windows take turns at the KCCU** ([A350-54], `A350KccuTurn`): while one of them presses or
  types, or runs steps with waits between them (BTV's steps, "Go to MFD page", a list's paging), the other two press
  nothing and say whose turn it is.

### The crash window and the watchdog

On 2026-12-19 at 02:36 UTC a click into an MFD revision menu while a temporary flight plan was pending stopped the
aircraft's systems. The displays froze, and the aircraft's crash window came up on the center upper unit's view
(`#CrashWindow` in `ini-crash-report`): "The WASM module has encountered a fatal error and stopped responding.", a manifest
ID, the reporting lines. It has no key; the tablet's Load Save did not bring them back: the flight has to be loaded again.
On 2026-12-26 it came again (A350-1000, on the stand, GSX refueling), seconds after INSERT * was pressed for a received company
flight plan; the cause is not known. With automatic reporting off it shows no manifest ID, but "Nothing has been sent, and no
manifest ID was recorded. Do not restart the flight yet - report this crash manually using the guide below." and the
guide's address. `A350CrashPoll` read it out and the watchdog's call-out followed two seconds later.

- `A350ModuleWatchdog` says "A350 module stopped responding: its displays and controls no longer work" once
  `INI_UPDATELOOP_HEARTBEAT` has stood still 10 s of sim time and of wall time, and "A350 module responding again".
- `A350CrashWindow` (with `Resources/coherent-a350-crash-window.js`) reads the window's lines into one sentence and
  `A350CrashWatch` says it once. They are wired ([A350-35]): `A350CrashPoll` asks the window through `A350CrashView` every
  3 s, in the center upper unit's view, on a loop of its own and only in a free turn of `A350UnitViews.Gate`, only while
  an A350 flight runs (`MainForm.AircraftSwitch.cs` starts it with the display service); the sentence is said once,
  queued, and heads every A350 display window while the window shows (`A350DisplayRows.Headed`), there followed by the
  reporting guide's address (`A350CrashWindow.Row`), which is never spoken.

## Panels and announcements

The control map is generated from three behavior files on 2.0.0 (`A350_Interior`, `A350_Interior_SST`, `Fuel_Panel`): 740
controls and 449 lamps; against 1.2.8, 53 controls added, 13 removed, 42 changed. What changed in kind:

- the display power keys are momentary, named by unit; the ADR and IR keys are momentary, their state from their lamps;
- each FIRE button only goes out: its press writes 1 to `INI_FIRE_{ENG_1,ENG_2,APU}_FIRE_PB` and nothing in the cockpit writes 0
  again. While the APU's is out, START does nothing (live 2026-12-25). Its label reads its light and ", released"
  (`A350ButtonStates.OverLamps`), as the cockpit shows the button standing out;
- the ND mode and range knobs are encoders, stepped (above);
- each baro unit selector is 1 hPa, 0 inHg (its tooltip's words are reversed and overridden); the sides are linked;
- the speed brake lever is the app's own lever, written with `INI.SPOILERS_SET` key events;
- new: the EFB visibility and charging cable rows, the HUD visor rows, the refuel panel (below);
- `INI_managed_speed` and `INI_Airspeed_is_mach` are matched case-insensitively: the variables that vanished with 2.0.0 are
  listed in the tests (`variables-gone-in-2.0.0.txt`).

**Measured live.** The lamp sweep: 299 offered lights, every one matching its rule; the battery fault light flashes about 8
s at switch-on; the fire test latches. The panel sweep: 95 panels, 323 set and slider rows and 243 presses, 14 rows not
answering, each for the aircraft's reason (the HUD not fitted, the brake fans set by the livery, gear Up on the ground, the
ELT guard, the gear bay doors' question, the runway condition knob, which needs the display service); the 18 typed rows were not
driven by the sweep, but typed one by one on 2026-12-27, each taken by the aircraft.

**The layout since 2026-12-21** (after that sweep; not swept again): 73 panels in six sections, 74 with
Refuel (2026-12-24). A section's panels stand in the order the First Officer's flows touch them, one app panel per cockpit panel, both pilots' rows on it under their full
names; only the oxygen masks are split by seat ([A350-44]). 40 controls that do nothing in the sim have no row
(`A350PanelLayout.NoFunctionControls`, [A350-45]); the cosmetic ones that move a cockpit object keep theirs. A slider's
panel label says "(percent)" and the four temperature selectors are lists of the aircraft's own tooltip words ([A350-46]).
On the seven panels named for one unit (ECAM Control Panel, Weather Radar, HUD, SND, ISIS, EFB, Evacuation) a label leaves
that unit's word out and keeps its pilot: "BLEED", "Captain clear", "Menu" (`A350PanelLayout.PanelWords`, [A350-47]).
Each RMP audio panel's status display is two lines that name the lights lit, "Microphone: VHF1" and "Reception: VHF1, VHF2,
INT", where it listed its 22 lights one by one (`A350RmpAudioLights`, [A350-48]), and the ECAM Control Panel's names its 14
page keys' lights on one, "Page key lights: BLEED, HYD", right above the SD page (`A350LightSummary`, [A350-49]).
A light both pilots' keys share, lit by one variable (ECAM CLR, ATC MSG, AUTOLAND), is one status line without a pilot,
"Clear light", "ATC message light", "Autoland light", where it was listed once for each pilot; each pilot's master
lights, a variable each, keep their lines ([A350-50]).

**The runway condition knob** ([A350-41]; Instrument, Autobrake) is three rows that work the cockpit's own knob, in this
order: "Runway condition knob pull", "Runway condition", "Runway condition knob push". No variable gives the selection, so
everything comes from the knob's menu, which 2.0.0 draws on the E/WD (not the SD) with the selected row in cyan
(`A350RunwayConditionMenu`). The combo is empty while the menu is closed; after a pull, from the row or in the cockpit, it
holds the six codes and stands on the cyan row; each arrow step is one click, checked on the E/WD; the push empties it and
the app says the code the aircraft holds ("Runway condition 5, wet, good"). `A350RunwayConditionKnob` sends everything
through one pump, 300 ms apart, and holds a pull or a push until the E/WD was read since the send before it. It makes no
read of its own: the display monitor's tick reads the E/WD anyway and MainForm hands each tick on, so a change is followed
within about 0.5 to 2 s. One reading may be torn across two frames ([A350-2]), so only the menu open with one whole cyan
row, and the menu closed right after a push, are taken from one reading; closed, dark and "no selected row" are taken when
the next reading agrees (a tick more), and a code read before the E/WD went dark or unread is never said as taken. A pull,
turn or push made in the cockpit is a call-out behind its own Ctrl+M row, "Runway condition call-outs"; the answer to the
rows' own pull, step and push is always said. The combo is a run-time combo (`SimVarDefinition.RunTimeComboItems`,
MainForm's `FillRunTimeCombo`, `RunTimeComboPicked` and `RefreshRunTimeCombo`), the first of its kind. The old one-pick
sequence (pull, five clicks up, n down, push on timers, nothing read) is gone; nothing else used it, the First Officer's
landing checklist only reminds of the runway condition.

**The refuel panel** (Exterior, Refuel; the panel under the fuselage, map area `A350_REFUEL_PANEL`). iniBuilds left its
tooltips empty, so names and positions are its placards (the texture `A350_FUSE_PLACARDS_2_ALBD`), each matched to where the
model turns the switch at that value. Live figures: 2026-12-24, on the ground at OMDB.

- **Mode selector** (`INI_REFUEL_PANEL_MODE_SELECT`): 0 XFR, 1 DEFUEL, 2 MAN REFUEL, 3 OFF, 4 AUTO REFUEL. The module takes a
  position once it has stood a second and runs it as `INI_CURRENT_REFUEL_MODE`: 0 off, 1 auto, 2 manual. XFR and DEFUEL run
  nothing: 0. It sets the selector to OFF as it starts.
- **Manual**: each open valve fills its tank (live, both wing valves open: 100 kg a second), `INI_REFUEL_IN_PROGRESS` 1.
  **Auto** fills to the preselected quantity, and stops at once with that much aboard already.
- **PRESELECT** is a spring switch: 2 INCREASE, 1 its rest, 0 DECREASE. Each tenth of a second held moves the quantity 100 kg,
  and 1000 kg once the hold has moved it 1000; it stops at 0 and 254000 and starts at 0. So it is two buttons, each held until
  pressed again (`A350WritePlan.IsLatched`), never timed. The quantity is the module's own (`RefuelManager`), in no L:var: it is
  read from the panel's display (below), and said when the switch is let go.
- **HI LVL lights** (`INI_REFUEL_PANEL_L_LT`, `_CTR_LT`, `_R_LT`): in this aircraft each is lit while its tank receives fuel.
  The model lights them only with the panel's door open and AC light power (its power expression misspells its variable, so the
  battery is never taken). **OVERFLOW** and **FAULT** light only with the shutoff test, and no model file reads them.
- **Power supply** picks the bus that feeds the panel (NORMAL or BATTERY). **ALTN GAUGING** has no behavior and no row. **APU
  EMERGENCY SHUTDOWN** and its guard work nothing in the aircraft and have no row ([A350-45]).
- **Quantities**: `INI_FUEL_WEIGHT_LEFT_INNER`, `_RIGHT_INNER`, `_CENTER` plus `_CENTER2`, all kilograms, said in the
  aircraft's own unit (`INI_IS_METRIC`: 1 kilograms, else pounds).
- **Its own display** (`REFUEL_PANEL`, 450 by 180; `A350RefuelDisplay`): the three tanks, the fuel aboard, the preselected quantity,
  the mode with a turning bar; "=" in every place during the shutoff test. Always kilograms. Its draw paints a black background, then
  returns while `INI_REFUEL_DOOR` is 0. The component answers that L:var with what the module itself last knew, not with the sim's
  value: with the door open and the panel powered our capture was one black fill until Auto or Manual had run once (each writes the
  variable 1), and afterwards it drew with the door shut as well (live 2026-12-24 and 25). So the lines say "Cannot be read until Auto
  or Manual refuel has been chosen once".
- **The door** is shut by GSX when boarding starts, and stays shut whatever is written while GSX holds it: at a GSX stand after
  deboarding too, with no service running, where each opening is undone within a second. The panel works all the same with it shut:
  Manual and Auto both fill, and Auto stopped at the preselected 11300 kg to the kilogram (live 2026-12-25, OTHH C6).

**Announcements** are the A380's where the aircraft has the same thing, each behind its own row in the A350 Monitor Manager
(Output Ctrl+M): switches moved from outside, lights as the cockpit lights them, the FCU windows and baros, IRS aligned, the
take-off speeds and V1, Rotate, V2, the approach minimums, the FMA, the flight phase, the PFD flags, the ND messages, the
next waypoint, TCAS, doors, VHF and squawk (a line tuned in the RMP window is read back there alone, `A350RmpWindow.VhfTuned`), the printer, the aircraft's own pauses, BTV, the display reconfiguration, the
runway condition knob worked in the cockpit ("Runway condition call-outs", [A350-41]) and the module watchdog. What interrupts follows [A350-27]; the tablet's own questions (`ois-dialog:`) are among the interrupts.

**The ATC message light is a reminder** ([A350-43], the owner, 2026-12-21). A light that flashes is otherwise one "on" and,
once it stops, one "off" (`A350LampSpeech`). This light flashes until the message in the mailbox is answered, and its
repeated sentence is how the owner knows a message still waits, so `A350LampReminder` speaks it: "ATC message light on" at
the first batch end after it comes on, again at the first batch end that finds it lit once 15 seconds have passed since
it was last said, and "ATC message light off" once it has stayed dark 6 seconds. Nothing is said between the flashes. Its
flash, as the once-a-second read delivers it (the owner's flight of 2026-12-20, 234 flips): lit 1 to 3 s, dark 2.0 to
3.5 s, 98 of 107 dark phases at 3 s. Its Ctrl+M row "ATC message light" mutes it, asked as each sentence falls due.

**Said once** (the owner's checks of 2026-12-20, fix wave): a baro unit changed in the cockpit is said by the two altimeter
sentences in the new unit; the unit rows' own sentences are consumed where the side's altimeter names a unit and is not muted
(`A350FcuCallouts.NamesUnit`; on STD with no preset in view the row still speaks). A QNH typed on one side holds the other side's
baro change for the echo's window (`ReleaseQnhFollows`): ending at the typed side's setting it is recorded silently, else said.
A speed or heading preset is said once it has stood 1.5 s (`A350FcuCallouts.PresetSettleMs`, `_heldPresets`): the managed mode and
the dashes stream in different deliveries, so a push or a pull passes through a preset nobody dialled ("Speed 210 knots, preset"
at a push with 165 selected, OTHH 2026-12-24; `INI_PRESET_DIAL` keeps the last preset shown, minutes old). A V/S or FPA of zero waits
the same way (`A350FcuCallouts.MustStand`): at a push out of V/S the figure goes to zero before the dashes come.
The cabin doors are named as the 2.0.0 tablet and the SD name them ("Door 1L open"); their keys (`A350_DOOR_L1`) stay. The
OIS cover banners ("Engine covers are still in place.") are said only at the first look after a load, a reconnect, an aircraft
switch or an app start (`A350CoverAlerts`); covers fitted later say only "Engine and pitot covers: Fitted".

**No low memory warning.** The app's own "Memory low: N gigabytes left. The sim may close soon" (2026-10-30, said when
Windows' free commit fell under 10 and under 5 GB) was taken out on 2026-12-19 at the owner's word, with its Ctrl+M row.
It was never the aircraft's. On his PC (64 GB of RAM, a page file Windows manages) free commit fell to 1.8 GB with 24 GB
of RAM free, and Windows grows the page file then, so it alarmed without cause. `a350_display.log` still writes the
machine's memory once a minute (`A350MachineMemory`: sim commit, free commit, free physical, MSFSBA). Pinned by
`A350NoMemoryWarningTests`.

**Measured against the MFD**: the take-off speeds said once confirmed (139, 139, 145), never the proposed (yellow) ones; the
minimums Baro 350 and Radio 200 said as entered.

## The OIS

Input Alt+T opens the captain's OIS window, Alt+Shift+T the first officer's. Two views whose page is `iniEfbA350`, told
apart by page, never by VCockpit number (`A350OisSideProbe`, [A350-8]); the OIS agent reads and presses them. Pages: FLT OPS
MENU, T.O PERF, LDG PERF, LOADSHEET, TERML CHART, ENROUTE, FLT FOLDER, FLT OPS STS, the turnaround question, OPTIONS and
AOC; eight picture-only shortcut keys named by the page they open. The OIS's own messages and its question are read in its
words. A dialog or panel it opens over a page takes the focus in and gives it back ([A350-65]). What 2.0.0 moved from the OIS to the tablet (ground services, doors, failures, saves, settings) is in the tablet.

Where it is shown: `INI_DU_OIS_x_POS` 0 at home, 3 on center; `INI_DU_OUTER_x_VIS`; VIEW OFFSIDE shows the other side's
OIS; switching the center lower unit off sends the OIS home. When no screen shows a side's OIS, its window says why with the
one cockpit key that brings it back (the screen's power key, VIEW OFFSIDE or DISPLAY CYCLE); a starting or failed screen
says so with no key.

## The tablet

New in 2.0.0. Two views, page `iniEfbA350V2_1` and `_2`, query `?Index=1` and `2`, found by Index (`A350EfbSideProbe`; the
agent's needle `iniEfbA350V2`, `CoherentPmdgEfbClient.ForA350Efb`); Input Shift+T captain, Ctrl+Shift+T first officer.

**The windows list** (Input Ctrl+Shift+F, `A350WindowsForm`, its entries in `IniBuildsA350Definition.WindowEntries`) holds
every A350 window, each naming its own key: the PFD, ND, E/WD, SD, ISIS and SND display windows, the MFD, the RMP, the
Mailbox, the FAP, the Printer, the EFB and EFB (First Officer), and the OIS and OIS (First Officer). The tablets' and the
OISes' four windows have their own keys too; the FAP and the printer are opened only from this list.

- **Pages**: Dashboard, Flight Ops, Ground Ops (Weight & Balance, Ground Services with the doors, Maintenance with the
  covers), Failures & Situations, Autosave, Settings (Simulation, Aircraft, Equipment, External, Printer, EFB, Audio,
  Callout, 3rd Party), Charts, Throttle Calibration, Notepad, the quick menu and Notifications.
- **Header keys** are pictures, named by what they do: Back, Notifications, Quick menu ([A350-33]).
- **A Ground Ops picture gets no line** (the owner, 2026-12-19, of the "picture, not readable" line above ZFW: "if it's
  not readable then it just shouldn't be there"): the Weight & Balance graph (`.weight-balance-graph`) and Maintenance's
  wheels drawing (`.maintenance-wheels`) are skipped by `A.readWeightBalance` and `A.readMaintenance`; their figures are
  the page's own, read beside them (`efb-groundops.test.js`, "a Ground Ops picture the reader cannot read gets no
  line"). Where the picture is the page's content the line stays: a chart and the map on Charts, a chart in the OFP, the
  OIS's chart and map, the SD's VIDEO page.
- **Power and visibility.** `INI_EFB1_POWERED`/`INI_EFB2_POWERED` do not say whether the tablet is on: the tablet's own
  power-off overlay does. Hidden in the cockpit is `INI_EFB_HIDE_CLICKSPOT_LEFT`/`_RIGHT`; the window then says so with
  the side's visibility key.
- **Its own questions only** (D4, [A350-34]): a press goes to the aircraft at once; where the tablet asks (a panel state's
  "Confirm Panel State", a new save's name, the turnaround) its question is read with its own keys. MSFSBA asks none. The box in
  such a question (a new save's name) is sent as soon as it is left, with Tab as with Enter: the question's own button takes
  what stands in it. On a page a box still wants Enter, as the tablet's own do.
- **Its banners** (measured 2026-12-25): the tablet answers some presses with a banner that slides over its top edge for three
  seconds and is gone ("FAILED, PLEASE ENTER A SAVE NAME", "Aircraft load Applied"). `A.readToasts` reads it while it is shown,
  over a question too, and the window speaks it after what is being said ([A350-27]); one that repeats an account box's
  value is not read ([A350-12]).
- **A press or a set lands on the item it was meant for, or nowhere** ([A350-55]; the OIS and the FAP too): it carries the
  item's `key`, since the reader numbers the items from 1 again on every full read. An item gone by then says "The page
  changed, nothing was pressed." (or "nothing was set.").
- **Account boxes** follow the tablet's own Streamer Mode switch (Settings, 3rd Party tab; the owner, 2026-12-20): with
  it off the SimBrief, Hoppie and SayIntentions boxes read as any other box, name and value; with it on, or when the
  switch cannot be read, each is a password box named by its label and length ("SimBrief User ID, 13 characters",
  without the word "hidden": the screen reader says "protected"). Either way no value is announced, logged or captured:
  what the window says of a set names the box or a length ("SimBrief User ID not changed", "SimBrief User ID was not
  taken", the list view's "Set, hidden, 14 characters") ([A350-12]).
- **After a press** the window says the control's name and its new state only ("Cabin Lights Persistence, off"). The
  hover text the tablet shows for a control stays in its line when the pilot moves onto it (the agent's `pressText`,
  the line without the hover text, which the shell says around a press; the owner's check 39).
- **A switch's press is quiet.** The shell says "Activating" and a control's line at every press; on the tablet's
  on/off switches that came right before the read-back ("Activating Cabin Lights Persistence, on", then "Cabin Lights
  Persistence, off"). The owner's word at check 69: "Drop it on switches". The tablet's reader marks each control whose
  line ends in its state, on or off, and is read back after a press (`quietPress`: the settings' switches, the
  connections and maintenance covers of Ground Ops, the quick menu's Noise Cancelling); for a marked control the shell
  says nothing at the press and the read-back alone says it. A dimmed switch still says "Unavailable". Not marked, so
  with the echo as before: a plain key (no read-back), the door keys (a door's new state can take seconds), the OIS's
  unit keys and menus, and every other aircraft's tablet window, whose readers never set the mark.
- **A failure's mark.** The tablet colors an armed failure's list yellow (class `armed`) and an active one's red
  (`failure-active`); the list says it after its mode, "Dynamic, armed" or "Instant, active", active winning
  (`A.failureMark`, the item's `valueNote`; the list view, whose list is a box, says it at the end of the name,
  "GEN 1A FAULT, armed"). Taken from the tablet's style sheet; both heard in the sim on 2026-12-25 (OTHH, every group).

## The cabin panel and the printer

The cabin panel is `ini-fap-a350` on 2.0.0; its agent and window are the 1.2.8 ones, opened from the windows list (Input
Ctrl+Shift+F, entry FAP), and its pages were walked on 2.0.0 on 2026-12-26 (OTHH, the A350-900 ULR). The printer is read from the printer's paper over the
Coherent debugger (`A350Printout`, `A350PrinterWatch`, `A350PrinterWindow`); 2.0.0 keeps two printer paintings. A printer
that cannot be read says so in the window's box while nothing was read yet, and on F5. Its two
status lights read `INI_PRINTER_STATUS_1` and `_2`, both 0 with the printer idle on AC; what each tells is not measured.

## Variants

Six presets: A350-900, A350-900 ULR and A350-1000, each with the default cabin or none; the title still holds "A350". One
set of systems, one cockpit and one control map serve all three. The HUD is an option on every variant, switched on the
tablet's Settings page (Aircraft tab); the brake fans, fuel jettison and the standby navigation display are set by the
livery, shown grayed there. The -1000's SD WHEEL page (twelve brakes in three rows) has its own table, measured on the
owner's aircraft at KDEN on 2026-12-20; the aircraft draws it while its own variable `INI_IS_1000` is 1, and the reader
tells it by the brake numbers the page draws, never by the aircraft's title ([A350-39]).

## Flying the aircraft from a script

From the test flights of 2026-12-19 (EDHI 05 to EDDB 06R, and two take-offs at EDDB), flown from a script through the app's
own rows, hotkeys and readers.

- **Set-up.** The tablet's panel state "Ready for Takeoff" (with the aircraft's own "Confirm Panel State"), then a
  SimConnect placement on the runway; the FMS kept its flight plan through the panel states. An engine start while the IRs
  were still aligning gave NAV IR 1+2+3 FAULT and F/CTL DIRECT LAW, and the IRs did not align again: the panel state cleared it.
- **Thrust and SRS.** On 2.0.0 none of the three take-offs of 2026-12-19 had SRS: the first, from idle straight to FLX, gave
  MAN FLX with no A/THR armed; the second went to "50 percent N1" on the "All thrust levers" row first, then TOGA, and still
  had no SRS and no RWY mode; the third, after a new placement, had its armed modes but no SRS. Each time the FMS phase
  stayed 1 (preflight): no top-of-descent pause, no ACTIVATE APPR. On 1.2.8 the 50 % N1 step was what armed SRS; on 2.0.0
  the cause is not proven (it seems tied to the set-up after a landing and the placements: the owner's own three take-offs of
  2026-12-19 and 2026-12-20 all had SRS and the climb phase after it). The rescue
  used in the climb was `3 (>L:INI_flight_phase)`; the phases then ran on their own.
- **Take-off trim.** After a placement the trim stood at "T.O THS FOR 41.1 %" against the FMS's 26.4 %, and T.O CONFIG
  gave F/CTL PITCH TRIM/FMS/CG DISAGREE: trim to the FMS figure before the roll.
- **Axes.** `K:AXIS_AILERONS_SET` has no effect on this aircraft (the aileron position stays 0), so a script cannot bank
  it; `K:AXIS_ELEVATOR_SET` works.
- **Gear.** The gear lever was never refused, by the aircraft or by the app. The owner's hardware throttle quadrant has its
  gear lever down, and the simulator repeats its button's `GEAR_DOWN` 15 times a second (180 in 12 s with nobody touching
  anything); every gear-up sent (the app's row, the cockpit lever's event, `K:GEAR_UP`, `K:GEAR_TOGGLE`) moved the handle
  for at most a fifteenth of a second before the next repeat put it back, so "Gear lever did not move" was the true reading.
  The aircraft's own gear-up handler asks only that the aircraft is off the ground and the handle down. With a hardware gear
  lever the gear is moved with that lever; the app's gear key and the First Officer's gear steps can only report. **Before
  calling a control refused, count the key events the simulator reports**: a listener (a SimConnect notification group that
  only counts key events, sending nothing) found this in 12 seconds.
- **The top-of-descent pause** came ("PAUSED AT TOD", the app's pause sentence) and was resumed with RESUME FLIGHT on the
  OIS, through the app's OIS client.
- **The approach** (ILS Z 06R, selected speeds, both autopilots): the FMA through LOC and G/S, LAND3 DUAL, "Entering
  Approach phase" by itself, LAND, FLARE, ROLL OUT, BTV and its distance call-outs; touchdown at 117 kt.
- **Two take-offs lost.** The first started with the autoland's ROLL OUT and speed target still on the FMA; the autopilot,
  engaged with no SRS, followed that stale guidance into the ground beyond the runway. The second had a control loop that
  paused 3 s at a time to read a display while holding a pull: 37 degrees of pitch, A.FLOOR, a departure from controlled
  flight, recovered only by a placement.
- **A discontinuity** on F-PLN is a button (`MfdLine` kind "discontinuity"): Enter opens its menu, DELETE then INSERT TMPY clear it.
- **On the MFD**, confirm a typed field with the KCCU's ENTER key, and never click into a revision menu while a temporary
  flight plan is pending (the stop above).

Lessons: read the FMA before the take-off roll and never start with landing modes on it; never engage the autopilot
without SRS or CLB; a script that flies by hand does nothing else in its loop; this aircraft cannot be banked by key events;
a SimConnect placement drops the autopilots and, in the air, leaves the take-off trim against a much higher speed. After a
flight that ends like the lost take-offs, load the flight again before measuring anything.

**Later autolands in one session swerved** (eight autolands, 2026-12-26 and 27, OMDB and OTHH): the first one after each of
four loads kept to the centerline, all four later ones left it at touchdown, by 44 m to 430 m. Two of those four have another
possible cause (one engine out with the other in full reverse; the ash cloud situation flown before), two have none. Recorded
frame by frame on the last one (wind calm, LAND3 DUAL, 2 m off the centerline, 1 degree of crab): rudder 0.02 until 0.1 s
after touchdown, 0.93 at 1.3 s, with ROLL OUT on the FMA. No axis event came from any program (a control test showed the
recorder catches them; a program writing a variable instead of sending an event would not show). That a state kept from the first landing causes it is a guess from the pattern, not proven. A test
that needs an autoland starts with a fresh load.

## Not yet proven on 2.0.0

Read or pressed by code that runs on 2.0.0, but not yet seen in the state that proves it:

- **PFD**: a managed Mach target off the speed tape (a selected one is recorded: "Selected speed: Mach 0.62, cyan"); the tests still
  skipped name the recording each needs.
- **FCU**: a push or pull of the speed or heading says no preset (F6, `A350FcuCallouts.PresetSettleMs`).
- **E/WD and SD**: WHEEL's XX by the gear doors (its gear system failed, `A350SdPage.GearDoors`), known from the page's code alone.
- **ND**: the localizer's bar beyond 90 degrees; the level-off in a descent and the intercept point; a pointer where the ND shows true north (its words always count from magnetic north); an ADF
  tuned to a real station too far away to receive ("no station" is proven for a frequency where nothing sends).
- **HUD**: read in flight in a turn, the cruise, the descent and the whole approach to ROLL OUT (2026-12-24 and 2026-12-25), and
  on the take-off run with V1 (2026-12-26); not yet over a marker beacon.
- **TCAS** resolution advisories. (The automatic emergency descent ran to its end on 2026-12-25, with the autopilot on.)
- **BTV's arming** ([A350-51], [A350-52]): the LANDING tab's wait and the field's check before A/BRK ran in the owner's
  cockpit at TJSJ on 2026-12-22 (parked). A/BRK off before a new exit with BTV armed did not there (on the ground A/BRK arms
  BRK RTO, never BTV); it ran on his flight to OMDB the same day, at cruise: Read exits said runway 30L's 25 exits with the
  ND not moved, the Landing runway box holding 30L from the window's opening (the aircraft had loaded OMDB's map by itself
  once the arrival was in the MFD); Arm exit on K11 armed BTV at the first press, the distance typed once ("BTV armed, exit
  K11, 1583 meters."; the aircraft's exit offset 1714.98, its own 131.98 m more); Arm exit on K9 with BTV armed pressed
  A/BRK off, typed 1839 once, pressed A/BRK on and armed BTV on K9 (the aircraft's own "AUTO BRK OFF, amber" spoken in
  between; exit offset 1970.98). His words: "BTV armed", "New exit armed". The exit row's read-back (TOO SHORT, above) is
  not heard yet. With BRK RTO on the FMA the not-armed sentence ends "BTV arms only in flight." since that day (the owner:
  "Yes, change it"), not "Press Arm exit again."; not heard by him yet. Seen there too: with an exit set on the ground the
  ND draws its prompt "FOR BTV:SELECT EXIT" first and then the row "EXIT 1759 M" over it at the same place, on a black
  backing shorter than the prompt, so the prompt's tail (about "LECT EXIT") stays on the screen beside the row. The two read
  as one line ("BTV exit: FOR, BTV:SELECT EXIT, 1759 M") and the window's BTV box said "exit not shown". Since that day (the
  owner: "Yes, leave it out") a text at a BTV row's own label's place is one the row was drawn over and is not read
  (`A350GroundDisplays.ReadNd`): the row reads "BTV exit: 1759 M" and the box "exit 1759 m"; with no exit the prompt reads
  as its own line, as before. ROT and TURNAROUND read 0 on the ground. Not heard by him yet. In flight the row is drawn over
  the prompt too (OMDB, 2026-12-22; no capture saved as a fixture).
- **The Landing runway box** ([A350-53]): its list was read at TJSJ on 2026-12-22 (parked, departure and arrival both TJSJ)
  and at cruise to OMDB the same day (12L, 12R, 30L, 30R, landing runway 30L). Arm runway to another runway ran on that
  flight and was refused, truly: 30R's name on the zoomed map has the names of taxiways M15A and N12 3 pixels from it, and
  the click opened a taxiway's menu (`HiddenRunwaySentence`; nothing changed in the aircraft). Its success (SET LDG RWY
  pressed) is still not run on 2.0.0, nor is the refusal of a runway of the arrival on the departure's map. [A350-53]'s full
  text has what the first officer's ND showed at closer zoom steps.
- **The notepad key's read-back**: run through the window's own code on the first officer's MFD at TJSJ on 2026-12-22
  (parked; DATA/STATUS and the checklists, a D-ATIS RECEIVED message standing): "Notepad open" and "Notepad closed" each
  time, on DATA/STATUS the message after "Notepad closed". Heard by the owner the same day ("Heard both, works as
  expected"). The notepad's saved notes list was recorded on 2.0.0 on 2026-12-25 (five notes at most are drawn; the box takes CLR for a note). Still open: the notepad on an ATC COM page was not captured on 2.0.0 (its reader test
  stays skipped).
- **A save loading** (tablet, Autosave; OMDB, 2026-12-25): the simulator stands for 34 to 39 s, whichever window is in front, then runs
  on by itself: Pause_EX1 1, `INI_IS_PAUSED` 1, `FMGS_PAUSE_TYPE` 0, `SIMULATION TIME` frozen while `ABSOLUTE TIME` runs on. All six units report On with
  their usual displays and draw "AUTOSAVE IN PROGRESS (MAX 15 SECONDS)" alone: every display window says so. The tablet's and the OIS's pause box shows
  its toolbar text without a button. Said as "Sim paused" and "Sim unpaused" (`A350PauseAlerts`).
- **The printer**: its status lights not checked against a 2.0.0 print (its titles are: `A350PrintoutTests`).
- **Pauses**: the autopilot-disconnect protection's pause.
