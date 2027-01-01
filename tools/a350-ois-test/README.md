# A350 OIS and FAP agent tests

Offline tests of `MSFSBlindAssist/Resources/coherent-a350-ois-agent.js` and `coherent-a350-fap-agent.js` against pages captured
live (iniBuilds A350 2.0.0). CI runs them in the efb-readers job of `.github/workflows/tests.yml`; run them by hand
after changing the agent:

```
cd tools/a350-ois-test
npm ci
npm test
```

Each scrape in a test reads the page in full: the agent's dirty gate answers `{unchanged:true}` when its observer saw
no change, and jsdom delivers mutations as microtasks, so `run.js` marks the page changed before each scrape unless a
test passes `{ gate: true }` (`gate.test.js`).

The fixtures are the aircraft's own pages, saved live. The scripts that save them are not part of this repository.

## The FAP fixtures

The FAP keeps every page in the DOM and its state in its paint, so a fixture keeps every style and drops the hidden pages. It holds
no credential. A slider's figure (the Lighting Presets page's Brightness) is a property the markup does not carry: each range input's
live value is in the fixture's `value` attribute, so it holds the figure the panel showed.

Captured on 2.0.0 (2026-12-19, plan v2-08 Task 10, the aircraft on its stand, engines running). `fap.test.js` reads every one and
fails if a `fap_` capture is read by no test or is missing from this table.

| Fixture | State |
| --- | --- |
| fap_cabin | Cabin Status, nothing set |
| fap_lights | Lights, its Zones not pressed (Cabin Low Dim) |
| fap_lights_zones | Zones pressed, no zone picked |
| fap_lights_cabin | the Cabin picked: the Local keys showing, Cabin at Low Dim |
| fap_lights_cabin_medium | the same after Medium Dim: the Cabin's key reads Medium Dim |
| fap_lights_avionics | the Avionics Bay picked |
| fap_lights_night | after Night Mode: the Cabin's level is Dim (Zones closed: the level is in the hidden list) |
| fap_lights_main | after Main On: the Cabin's level is Bright (Zones closed) |
| fap_lights_presets | Lighting Presets: Deep Blue, 20 %, no level key active, slider 20 |
| fap_lights_presets_teal_dim | Aurora Teal, DIM active, 25 %, slider 25 |
| fap_lights_presets_teal_off | Aurora Teal, OFF active, 0 %, slider 0 |
| fap_lights_presets_60 | Deep Blue, slider 60, 60 %, no level key active |
| fap_temp | Temp: the three zones, the requested temperature and its two keys (the "Temperature controlled by flightdeck" line is in the page, hidden) |
| fap_doors | Doors/Slides, all locked with slides armed (blue) |
| fap_water | Water/Waste: waste 1 % and 1 %, water 99 % |

## The OIS fixtures

Both OIS views are titled `VCockpitNN - iniEfbA350` and their numbers follow load order, so a view's number is no side ([A350-8]):
a side's view is found by the page it loads (`ini-efb-a350-cpt` or `-fo`).

A fixture keeps what is drawn, marks an element drawn with no size `data-vis="0"`, keeps small hidden lists whole (the runway
choices), and drops styles except a fixed overlay's (dialogs), a color (door indicators, lit buttons), an opacity (the chock
pictures) and a percentage width (fluid bars). It carries none of the agent's own attributes: it is the OIS as first seen.

A fixture never keeps an account's credentials. Every password field and every text field in a row labelled as an ID, key, logon,
password, token or PIN (OPTIONS > 3RD PARTY prints the SimBrief user ID, the SayIntentions API key and the Hoppie logon) is saved
blank, and a Navigraph login code ("Code: ...") is saved as `0AAA000A`; `secrets.test.js` fails if a fixture still holds one. Read a
new fixture before committing it all the same.

Every OIS fixture is a capture of the 2.0.0 OIS, named `ois2_<page>_<state>` (the captain's side unless the name says `fo`); the 1.2.7 and
1.2.8 captures are gone, and `fixtures.test.js` fails if a test reads one or one is left. The `fap_` fixtures above are the FAP's.

The five Terml Chart fixtures `airports_empty`, `airports_set`, `airport_list`, `charts_noclips` and `charts_clip` hold the first
officer's page of 2026-12-24 (`.charts-page`) in the frame (menu bar, hidden pages) of `ois2_termlchart_airport_open`; the page's
event attributes are taken out, and the filled boxes' codes, which markup does not carry, are in their `value`.

Captured on 2.0.0 with a chart and a message (2026-12-19, the captain's side, plan v2-07 fix round 2; an icon's
`svg` is kept as an empty svg with its class and a `data-transform`, which is what names an icon key):

| Fixture | Page |
| --- | --- |
| ois2_termlchart_chart_open | TERML CHART with a chart open: the sidebar's rotate, center to fit, zoom and day / night keys (the page keys hidden: one page) |
| ois2_termlchart_airport_open | TERML CHART, AIRPORT MANAGEMENT open: the FROM and TO rows, FROM active |
| ois2_termlchart_clips_open | TERML CHART, CLIPS MANAGER open: two clips, the first active, the pager |
| ois2_termlchart_charts_open | TERML CHART, the CHARTS panel: categories, available charts, clips, a pager under each column |
| ois2_termlchart_airports_empty | TERML CHART, AIRPORT MANAGEMENT as a whole page: seven slots, none filled, the plan's airports for FROM, TO and ALTN |
| ois2_termlchart_airports_set | the same with FROM OMDB and TO OTHH filled |
| ois2_termlchart_airport_list | the list AIRPORT opens once airports are chosen, its title leading back into AIRPORT MANAGEMENT |
| ois2_termlchart_charts_noclips | the CHARTS panel for OMDB, REF picked, no clip |
| ois2_termlchart_charts_clip | the same after ADD CLIP |
| ois2_enroute_icons | ENROUTE with its aircraft and day / night keys on |
| ois2_aoc_inbox_message | AOC, INBOX with one message (LOADSHEET PRELIM 0153 DLH, new) |
| ois2_aoc_message_open | AOC with that message open |

## The EFB tablet (iniBuilds A350 2.0.0)

The tablet is the Coherent view titled `VCockpitNN - iniEfbA350V2_1` (the captain's) or `..._2` (the first officer's); its page URL
ends `ini-efb-a350-v2.html?Index=1` / `?Index=2`. The OIS is a separate view (`iniEfbA350`).

A fixture is named `efb_<page>_<state>` (the captain's tablet) or `efb_fo_<page>_<state>` (the first officer's). It keeps what is
drawn and marks an element with no size `data-vis="0"`. Every page of the tablet stays in the document and the hidden ones carry
`page--hide`: a hidden page is saved as an empty element with its classes, except in the `_full` fixtures, which keep every page
whole. A drawn picture (`<svg>`) is saved empty with its class, unless it holds words (a `<text>`) or the doors (an id beginning `Door_`): then
every element is kept with its id, class, `opacity` and `data-*` attributes, each path's data as `M0 0`, with no style, geometry or
`<defs>` (Ground Services' doors picture; the fixtures captured before 2026-12-19 have every picture empty).

It holds no credential: every password box, every text box of the Settings page that is not one of three plain numbers
(Pause at ToD Distance, Default THR/RED/ACC Alt, Autosave Interval) and every text box whose label names SimBrief, Hoppie,
Say Intentions, Navigraph, an ID, key, logon, login, password, token, user, account, name, callsign or e-mail is saved blank;
a login code is saved as `0AAA000A`; an embedded picture is saved without its data. `secrets.test.js` fails if a tablet fixture
keeps a value in such a box (labels compared in any case), or in any text box of the 3rd Party tab, or a `data-tooltip` (a hover
tooltip, which the agent reads) that names an account and holds a value (a word of four or more characters with a digit). Read a
new fixture, its `data-tooltip` attributes included, before committing it all the same.

A hover tooltip is read with its control only while the tablet shows it: a non-empty `data-tooltip` on a shown element that has the
class `tooltip` itself. The tablet's style sheet shows one only through `.tooltip` rules, and it takes the class off (keeping the
attribute) when the condition ends. In every capture "SimBrief ID missing" (Simbrief, Import Simbrief: `tooltip--left` only),
"Log in to Navigraph to create flight plans" (Plan flight?: no class) and NavData Source's "cannot be changed…" (`tooltip--left`
only) are kept but not shown, so not read; the tests add the class to a copy to read them. The settings' help texts and "Option
managed by livery" carry the class and are read. `efb_gsx`'s `.gsx-status__row.gsx-tooltip` (Info) carries no `data-tooltip` and
no title: its words are shown in the row and read as its status line.

A test reads a tablet fixture with the tablet agent (`MSFSBlindAssist/Resources/coherent-a350-efb-agent.js`, global
`__MSFSBA_A350_EFB`) through `load('efb_<page>', { agent: 'efb' })` in `run.js`; its tests are named `efb-*.test.js`.

A fixture named `..._plan` was captured after a SimBrief plan was imported, as were some others taken later in the session
(each fixture's notification list says which: "Simbrief imported" after it, "No Notifications" or the warning "Please import
from Simbrief first." before it).

| Fixture | Page (`div.page` class) | State |
| --- | --- | --- |
| efb_dashboard | `page-dashboard` | Dashboard, no plan, notification list closed (Simbrief's "SimBrief ID missing" kept without the class `tooltip`: not shown) |
| efb_dashboard_plan | `page-dashboard` | Dashboard after the SimBrief import and a load (four notifications) |
| efb_dashboard_notifications | `page-dashboard` | Notification list open (one warning, "Please import from Simbrief first.") |
| efb_dashboard_quickmenu | `page-dashboard` | Quick menu open (`.efb-settings-menu.active`) |
| efb_dashboard_wx_origin | `page-dashboard` | Dashboard with the flight imported (EDHI, EDDB, EDDP), the Weather card on the origin |
| efb_dashboard_wx_destination | `page-dashboard` | The same, the Weather card on the destination (EDDB) |
| efb_dashboard_full | `page-dashboard` | Every page whole: all 14 `div.page` elements kept, the captain's tablet |
| efb_fo_dashboard_full | `page-dashboard` | Every page whole, the first officer's tablet (`Index=2`); Simbrief's and Plan flight?'s tooltips kept without the class `tooltip`: not shown |
| efb_flightplanner | `page-flight-planner` | Flight planner, empty |
| efb_flightplanner_plan | `page-flight-planner` | Flight planner with the SimBrief plan loaded |
| efb_flightops | `page-flight-plan` | Flight Ops, no plan |
| efb_flightops_plan | `page-flight-plan` | Flight Ops after the SimBrief import |
| efb_ofp | `page-flight-plan` | Flight Ops after View Route Documents with no plan (stays on the page; warning notification) |
| efb_ofp_plan | `page-ofp` | OFP with the SimBrief plan: the section buttons (OFP, Summary and Fuel, ... Vertical Profile) and the text |
| efb_groundops | `page-ground-services` | Weight & Balance tab, no plan |
| efb_groundops_plan | `page-ground-services` | Weight & Balance tab after the import |
| efb_groundops_enter_zfw | `page-ground-services` | Weight & Balance, Enter ZFW pressed (a SET button beside the ZFW box) |
| efb_groundops_load_pressed | `page-ground-services` | Weight & Balance, Load Aircraft pressed (the Both / Fuel / Payload: Real Time, Fast, Instant choices with their times) |
| efb_groundops_loaded | `page-ground-services` | Weight & Balance after the load was applied |
| efb_groundops_services | `page-ground-services` | Ground Services tab (GPU, Chocks, A/C Cart, ... Pushback, STOP), no plan |
| efb_groundops_services_plan | `page-ground-services` | Ground Services tab after the import |
| efb_groundops_maintenance | `page-ground-services` | Maintenance tab (Payload, Hydraulics, Engine Oil, Batteries, APU, Landing Gear, Covers & Panels), no plan |
| efb_groundops_maintenance_alert | `page-ground-services` | Maintenance tab, captured later (four notifications); the "Resend Loadsheet" question is in the page, hidden |
| efb_failures | `page-failure` | Failures & Situations, the Situations tab (GPS Jamming ... Depressurization, all Disabled) |
| efb_failures_start | `page-failure` | The same page captured again later in the session |
| efb_failures_ata24 | `page-failure` | ATA 24 - Electrical Power chapter open, every failure Disabled |
| efb_failures_ata24_list_open | `page-failure` | ATA 24, the DC 1 BUS FAULT dropdown open (Disabled, Instant, Dynamic) |
| efb_failures_ata70 | `page-failure` | ATA 70 - Engines chapter open |
| efb_autosave | `page-autosave` | Autosaves (four) and no custom save |
| efb_autosave_plan | `page-autosave` | Autosaves (five), no custom save, captured later |
| efb_autosave_create_question | `page-autosave` | CREATE SAVE NOW pressed: the "Create New Save" question (name box, Cancel, Create Save) |
| efb_autosave_saved | `page-autosave` | One custom save made (its name, EDIT, DELETE) |
| efb_quickmenu_onapu_question | `page-autosave` | On APU pressed in the quick menu: "Confirm Panel State 'On APU'" (Cancel, Confirm) |
| efb_charts | `page-charts` | Enroute Charts tab (map tiles, layer and zoom buttons) |
| efb_charts_terminal | `page-charts` | Terminal Charts tab: "Please connect to Navigraph from the EFB Settings." |
| efb_throttle | `page-throttle-calibration` | Throttle Actions, Throttle Options |
| efb_gsx | `page-gsx` | GSX Options, Service Automation, GSX Status, GSX Menu |
| efb_panelstate_custom | `page-custom-panel-state` | Custom Panel State (Panel States, Cabin Lighting Presets) |
| efb_panelstate_notifications_open | `page-custom-panel-state` | The same with the notification list open |
| efb_notepad | `page-notepad` | Notepad, empty |
| efb_settings_simulation | `page` > `page-settings` | Settings, Simulation tab |
| efb_settings_simulation_dropdown_open | `page` > `page-settings` | Simulation, IRS Align Time dropdown open (Real, Fast, Instant) |
| efb_settings_aircraft | `page` > `page-settings` | Settings, Aircraft tab, HUD off |
| efb_settings_aircraft_hud_on | `page` > `page-settings` | Aircraft tab, HUD switch on |
| efb_settings_equipment | `page` > `page-settings` | Settings, Equipment tab |
| efb_settings_external | `page` > `page-settings` | Settings, External tab |
| efb_settings_printer | `page` > `page-settings` | Settings, Printer tab |
| efb_settings_efb | `page` > `page-settings` | Settings, EFB tab (Autosave Interval 60) |
| efb_settings_efb_typed | `page` > `page-settings` | EFB tab, Autosave Interval typed as 20 |
| efb_settings_audio | `page` > `page-settings` | Settings, Audio tab |
| efb_settings_callout | `page` > `page-settings` | Settings, Callout tab |
| efb_settings_3rdparty | `page` > `page-settings` | Settings, 3rd Party tab (SimBrief User ID, Hoppie Callsign and Say Intentions boxes saved blank; NavData Source's tooltip kept with `tooltip--left` only: not shown) |
| efb_mount_adjust_open | `page` > `page-settings` | Quick menu's Adjust EFB Mount pressed: the position pop-up (Reset, Done) over Settings, EFB tab |
| efb_power_off | `page` > `page-settings` | Quick menu's EFB Power pressed: `.power-off-overlay` shown over Settings, EFB tab |
| efb_quickmenu_panelstate_question | `page` > `page-settings` | Cold and Dark pressed in the quick menu: "Confirm Panel State 'Cold and Dark'" (Cancel, Confirm) |
| efb_quickmenu_turnaround_question | `page` > `page-settings` | Turnaround pressed in the quick menu: "Turnaround Start" (CANCEL, START) |

Settings is an unnamed `div.page` that wraps `div.page.page-settings`; both lose `page--hide` together.
