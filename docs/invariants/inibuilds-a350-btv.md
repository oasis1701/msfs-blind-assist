# iniBuilds A350 rules, arming BTV — rules in full

Each section is the complete text of one rule. Its one-line form, under the same ID, is in `.claude/rules/inibuilds-a350-btv.md`, which Claude Code loads when it reads the ND window's BTV arming code. Background: [inibuilds-a350.md](../inibuilds-a350.md) ("ND, the airport map and BTV"). Where the exits come from is in [inibuilds-a350.md](inibuilds-a350.md) ([A350-23]).

## A350-51

The owner, 2026-12-21, after his approach to KMIA 09: "after selecting an exit and pressing Arm exit, the process often fails."
One of three causes ([A350-52] has the other two): each time he chose another exit with BTV already armed, the window said "Exit
… not armed: the FMA shows BRK MED, not BTV. Press Arm exit again.", and the next press worked (his speech logs of 27 November,
8 December and 19 December 2026: three of three).

**What the aircraft does** (2.0.0). With the autobrake armed, a press of A/BRK disarms it: armed on BTV it first empties the
exit (its name, its figure and its offset), and leaves the landing runway alone. On a level the press only disarms. With the
autobrake off, a press arms the basic autobrake where the aircraft allows it, else BTV where it can be armed (BTV not in the
inoperative list, the GPS not jammed, the yellow hydraulic system at pressure). Armed on BTV when it can no longer be, the
aircraft empties the exit and goes to a level.

**So** (`A350BtvArming.ArmSteps`), by the FMA's autobrake word before the arming:

- off: the exit is typed, then A/BRK once;
- a level (BRK MED): the exit is typed, then A/BRK off and on. An exit set after BRK MED leaves it BRK MED (measured on 1.2.8;
  the owner's third press at KMIA went this way and armed BTV);
- BTV: A/BRK off first, as late as it can be (the LANDING tab already open on the runway), then the exit, then A/BRK on. Typed
  first, as the window did until this rule, the off press wiped the exit just typed and the on press armed BRK MED.

Never fold the three into one order. The autobrake is off for the seconds the entry takes; an entry that then fails says so
([A350-52]).

**Not run with BTV armed.** In the owner's cockpit at TJSJ (2026-12-22, parked, engines off) BTV cannot be armed: with runway
10 and an exit set, one A/BRK press arms BRK RTO (the FMA's "BRK RTO, cyan", the autobrake's level 4), never BTV. A second
press takes RTO off and leaves the runway and the exit set, as on a level. `AutobrakeOf` takes "BRK RTO" for a level, so on
the ground Arm exit presses A/BRK off and on and ends "not armed: the FMA shows BRK RTO, not BTV". Tests: `A350BtvArmingTests`
(`With_btv_armed_a_brk_goes_off_before_the_new_exit_is_typed`).

**Run with BTV armed** on the owner's flight to OMDB 30L of 2026-12-22, at cruise: with BTV armed on K11 he pressed Arm exit
on K9. His logs: 13:10:10 the A/BRK light off and the aircraft's own "AUTO BRK OFF, amber"; 13:10:14 "typed 1839", once;
13:10:18 the A/BRK light on; 13:10:20 the FMA's "BTV, cyan"; 13:10:26 "BTV armed, exit K9, 1839 meters. ND back to Arc, 40 NM.
The MFD shows its F-PLN." The aircraft after it: BTV active, exit offset 1970.98 (1839 and its own 131.98). His word: "New
exit armed". So the aircraft arms BTV at cruise, and the off-first order holds.

**What the window says there.** Until 2026-12-22 that sentence ended "Press Arm exit again.", as for any other word on the
FMA: on the ground an advice that cannot work, each run half a minute. The owner that day ("Yes, change it"): with BRK RTO on
the FMA (`A350BtvArming.RejectedTakeoff`) `NotArmedSentence` ends "BTV arms only in flight." instead; BRK MED and no autobrake
keep "Press Arm exit again." (`With_brk_rto_on_the_fma_the_window_says_btv_arms_only_in_flight`).

## A350-52

The same request, its other two causes: the window judged a read taken before the ND had drawn, and it pressed A/BRK without
looking whether the ND held the exit.

**The LANDING tab read too soon** (KMIA, 2026-12-21 21:19:47, his debug log). The function panel stood open on MAP DATA. The
window clicked the LANDING tab and judged the one read it took about a quarter second later, which still showed the old tab: it
closed the panel, looked for the runway's name on the map and said "Runway 09 is not on the airport map." The next press took the
same single read and happened to see the tab. `A350BtvArming.LandingTabHoldsWithinAsync` reads until the tab holds the runway with
BTV EXIT AT open, `LandingTabDrawMs` (2 s) at most; only then does `A350NdWindow.LandingTabHoldsAsync` close the panel for the
map's click.

**A/BRK pressed after an entry the ND never took** (21:20:21). The window typed 1629; the MFD answered "ENTRY OUT OF RANGE"
(the aircraft's BTV box has no range check, so the keys had gone to the MFD); the window pressed A/BRK all the same, which
with no exit arms BRK MED, and said "Exit U not armed: the FMA shows BRK MED, not BTV." The MFD's note pad was open (a KCCU
NOTEPAD press at 21:18:00, Alt+N in the MFD window), and the note pad closes on ESC, the key every typed ND entry ends with
([A350-18]). Reproduced at TJSJ on 2026-12-22: with the captain's note pad open, 1823 typed into BTV EXIT AT left the field at
"1759 M FROM THRESHOLD", the entry's ESC closed the note pad, and the same entry typed again went in. (Where the "ENTRY OUT OF
RANGE" came from that evening is not proven: the TJSJ entry left no such message.)

So the field is read before A/BRK (`A350BtvArming.EntryOf`, from its line before the entry and after it; `EntryWithinAsync`
reads until it shows the distance, `EntryShownMs`, 2 s, at most):

- it shows the typed distance: taken;
- it shows what it showed before (a colour is no entry): not taken. The window types once more, as the first entry's ESC has
  let go of what held the keys; not taken again, it says `ExitNotTakenSentence` ("Exit U not set: the ND did not take 1629
  meters. A/BRK not pressed.") and presses nothing. With BTV armed before, A/BRK went off for the entry ([A350-51]), and the
  sentence ends "The autobrake is off now." instead, as does any other refusal of that entry (`EntryRefusal`);
- anything else (the field not read, or changed to something that is not the distance): unknown, and the window goes on as it
  did before this rule; the FMA read at the end still says what was armed. The field's texts: "BTV EXIT AT: none M FROM
  THRESHOLD" (grey with no landing runway, cyan with one) on both versions; after an entry "BTV EXIT AT: 2430 M" on 1.2.8 and
  "BTV EXIT AT: 1759 M FROM THRESHOLD" on 2.0.0 (TJSJ, 2026-12-22). A form not seen yet must never refuse an arming.

**Run in the owner's cockpit** at TJSJ on 2026-12-22 (parked; the window's own code, driven without the window): Arm exit four
times on runway 10. With the function panel left on MAP DATA the window clicked the LANDING tab and went on to the entry (the
wait); with the note pad open the first entry was not taken and the second went in (the aircraft's own exit offset read 1821
after one such run; the log of the next: "ND 1: BTV EXIT AT did not take 1757, try 1", then the second click and entry). Each
run took 26 to 33 seconds and ended "not armed: the FMA shows BRK RTO, not BTV" ([A350-51]: no BTV on the ground). Tests:
`A350BtvArmingTests` (the tab's and the field's reads, over lines as the reader gives them and over the TJSJ captures; the
sentences under a comma-decimal culture) and `A350NdWindowEfisTests` (the window's entry step over the TJSJ captures
`v2_nd_cpt_plan_zoom_landing_tab_*`: typed once when taken, once more when not, given up after the second, a grey field never
typed into).

## A350-53

The owner, 2026-12-21: "when opening the ND dialog and tabbing to the Landing runway combo box, this is actually empty. When
tabbing past it and pressing the Read exits button, then going back to the Landing runway combo box, it only shows the runway
that is actually selected as the landing runway, so switching to another runway isn't actually possible". The box took its
runways from the map's names during Read exits alone, and since [A350-23] Read exits takes the aircraft's own exits without
looking at the map: the box then held the exits' runway and nothing else. His word of 2026-12-22: fill it from the aircraft's
own airport data, at the window's opening.

**Where the list comes from** (`IA350DisplayEngine.ArrivalRunways`): the aircraft's own airport map, each end as the map draws it
("08", "08R"), the names Arm runway looks for on the map. The airport is the flight plan's arrival: BTV's runway is the arrival's
alone. The runway selected is BTV's own landing runway, none where none is set. The list is there once the aircraft has loaded
that airport's map; until then the box is empty, and Read exits, which loads the map where it has to, fills it. Only where the
aircraft gives no list is it the map's names, as before.

**Which airport the ND shows.** The ND picks the departure's map or the arrival's by the distances between them and to the
aircraft and by the flight phase: on the ground at the departure, the ND in Plan shows the DEPARTURE's map. A runway of the
arrival clicked by its name there would set the departure's runway of that name. So a runway chosen from the aircraft's list
carries its airport (`SetLandingRunway.Airport`), and before the map is clicked the window reads the map's "Airport: …" line: when
it names another airport (`A350BtvArming.MapShows`), nothing is clicked and `A350BtvArming.OtherAirportSentence` is said ("The
airport map does not show KMIA, so runway 09 cannot be set there: choose runway 09 in the MFD's arrival."). The LANDING tab's check
stays first: a runway it already holds needs no click and no map. With no "Airport:" line read, the step goes on as before. A list
read off the map carries no airport (its names are the map's own), nor does Arm exit's runway step, which sets the runway the exits
were read for.

**The order** (the owner, 2026-12-22: "arm runway should come after the controls to read and arm runway exits, given that the
runway chosen in the MFD is already selected by default and arming a runway is only needed when switching to another one"):
Read exits, BTV exit, Arm exit, Landing runway, Arm runway, Clear BTV, BTV, in the tab order and on screen. From 2026-11-25
until then the runway's two controls came first.

**Measured** in the owner's cockpit at TJSJ on 2026-12-22 (parked, FROM/TO TJSJ/TJSJ, BTV's runway 10), nothing in it touched:
the window held 08, 10, 26 and 28 with 10 selected before any press, and Read exits (the aircraft's own exits, the ND left at
Arc, 40 NM) left the four in the box. **Not run in the sim:** the refusal on another airport's map (it needs an arrival that
is not the departure, on the ground), and Arm runway setting another runway (SET LDG RWY pressed).

**Arm runway on a flight** (the owner's, to OMDB 30L, 2026-12-22, at cruise; the box held 12L, 12R, 30L, 30R with 30L
selected): Arm runway on 30R was refused with `HiddenRunwaySentence`, and nothing changed in the aircraft. The sentence was
true. Seen on the first officer's ND at his word (the window's own calls, nothing pressed in a menu, the ND put back): at
Plan, Zoom 2 NM, 30R's name (479,378) has the names of taxiways M15A and N12 3 pixels from it, and the click opens a taxiway's
menu (SET BTV EXIT, grey, first). The aircraft draws a runway's name a fixed 31 pixels outward from the runway's end and each
exit's name at its junction, so which names lie under the runway's changes with the zoom: at the Zoom 1 NM step the name lies
exactly on M15 and N11 (a taxiway's menu again), at the Zoom 0.5 NM step the nearest names (N10, N11) lie 31 pixels from it
and the click opens the runway's own menu, SET LDG RWY first. The map enlarges about its center, so a name far from it leaves
the screen at a closer step (12R, 30L and 12L there). A retry one zoom step closer was offered to the owner and declined that
day ("Leave it"): Arm runway keeps its refusal, which names the way that works. Tests: `A350BtvArmingTests` (the step's
airport, the map's line, the sentence) and `A350NdWindowEfisTests` (the box at the window's opening and after Read exits, the
order, the click refused on TJSJ's map for a runway of KMIA).

## A350-57

OTHH from about 95 NM, 2026-12-24. Arm exit put the ND on the zoomed Plan, which said ARPT MAP LOADING (seen at 13:48:46). The
window gave the map's names 8 s, went on, found neither the LANDING tab nor the runway's name, and at 13:49:06 said "Runway 34L
is not on the airport map. ND back to Arc, 40 NM.": untrue, the map had not loaded. The next press found it loaded and BTV was
armed at 13:49:45. While it loads the ND draws the compass, the BTV block and the loading words: no name, no exit, no Functions
button, so no step of a BTV run can be taken.

`A350BtvArming.MapStillLoadingAsync` reads the zoomed ND every half second until the airport's line is drawn: 8 s (`MapNameMs`)
as before while nothing says loading, up to a minute (`MapLoadMs`) while the ND says it. "The airport map is loading." is said
once, after 3 s of it. Still loading at the end, the run stops, the ND goes back, and the window says "The airport map is still
loading: try again in a moment."; Read exits says the same where it needed the map (`ExitsRead.MapLoading`). A draw that failed
changes nothing: what the last good one showed stands. With the ND on the zoomed Plan already, no step turns the knobs, so the
wait comes before the first step (`A350NdWindow.StepsAsync`) and gives the names no extra time. Tests: `A350NdWindowStepsTests`
(`Arm_exit_waits_while_the_airport_map_loads`, `A_map_that_never_loads_is_said_and_the_nd_goes_back`).

## A350-59

The wait of [A350-57] made a run last up to a minute, and nothing ended it (review of 2026-12-24): with the ND window closed, or
another aircraft loaded, it went on to type the exit and press A/BRK, holding the KCCU turn all the while. Two cases end it:

- **The window closed** (Escape, the pilot's own way out). `A350NdWindow.Stopped` is asked at every half second of a wait and before
  every step, click and look. No key is typed any more, the ND goes back to the mode and range it had, the turn is let go, and the
  window says "Stopped: the ND window was closed. ND back to Arc, 10 NM.", with "The autobrake is off now." when A/BRK had gone off
  for the new exit ([A350-51]). From the run's last A/BRK press on it goes to its end, a few seconds: BTV is then armed or off, and
  the pilot needs to hear which; only the run's own end takes that away (`End`), never a button refused as busy meanwhile. A press
  the window closed on, in its second and a half of waiting, was still made: "The autobrake is off now." is said after it. The
  sentence is the run's own result, as each run has one; closing the window with no run says nothing ([A350-17]), and neither does
  Read exits, which changed nothing: closed at any moment of it, no list is said.
- **The aircraft gone** (`Gone`, the definition disposed). Nothing is turned, pressed or said: the knobs would be the next aircraft's.
  That holds inside an entry too: `A350NdInput` asks it before every key and click, so the rest of a distance being typed goes
  nowhere; only a key held down is let go (its 0).

Tests: `A350NdWindowStepsTests` (`Closing_the_window_ends_a_run_that_waits_for_the_map`,
`Another_aircraft_ends_a_run_with_nothing_more_turned_or_said`,
`Closing_the_window_while_the_exits_are_read_puts_the_nd_back_and_says_nothing_more`,
`Closing_the_window_just_after_a_brk_went_off_says_the_autobrake_is_off`,
`A_refused_button_after_the_last_a_brk_press_leaves_the_run_to_its_end`,
`Another_aircraft_loaded_while_an_entry_is_typed_gets_none_of_its_keys`).

## A350-64

Found at OMDB B1 on 2.0.0, 2026-12-25, on the airport map at 0.2 NM. The ND has two kinds of menu, which the aircraft keeps apart:

- **A point's menu** (a waypoint of the flight plan, a navaid, an airport, P.POS): a button of the point (`NDButton`), its name over its
  items. A press on the ND that hits no control, no point and no aircraft symbol drops it (`ND::DrawNDInstance`).
- **The map's own menu** (SET LDG RWY, ADD CROSS and the rest), which has no name. With it open, a click outside it hides it and does nothing
  else; with none open, a click on the airport map opens one there (`OANSDisplayRenderer::handleContextMenuClick`).

One mouse click is both a press and a click to the ND, so on the airport map the click that drops a point's menu opens the map's own
at the same place: read in the module, and seen live when Enter on Taxiway Y, with OMDB30R's menu open, brought the map's menu. The
KCCU's ESC closes neither (1.2.8, 2026-10-30). A click on the open function panel leaves a menu open (2026-11-21).

So `A350NdWindow.CloseMenuAsync` clicks beside the menu, reads the ND afresh and clicks again, at another point, while one is shown,
four times at most; then "The menu is still open". `A350NdPage.PointsBesideMenu` gives the points: outside the menu and its point's button,
farthest from every name drawn and from the aircraft symbol, whose clicks open menus of their own, and above the panel. With the panel closed
300,860 comes first, below the airport map, where no menu opens. BTV's steps close a menu the same way before they click a runway.

The window's "Close menu" row, last of a menu on the map, runs it. The list stands still meanwhile (`_closingMenu`), so the pilot never lands on
the menu that comes and goes. A list of the function panel gets no such row: its list button toggles it (`DropdownTextBox::CheckClicked`).

Tests: `A350NdWindowStepsTests` (`Close_menu_clicks_beside_it_until_none_is_left`, `A_menu_that_stays_open_is_said`,
`Only_a_menu_on_the_map_has_a_close_row`). **Not yet run in the sim:** the row itself.
