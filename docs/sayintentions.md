# SayIntentions Integration

MSFS Blind Assist reads the active [SayIntentions.ai](https://sayintentions.ai) flight
so a blind pilot can hear the last radio call, check their assigned gate and runway,
and turn a spoken taxi clearance into a Taxi Guidance route without transcribing it
by hand.

## Hotkeys

| Mode | Key | Action |
| --- | --- | --- |
| Output | `Ctrl+S` | Read the last SayIntentions transmission |
| Output | `Ctrl+Shift+S` | Open the flight information window (gate, runway configuration, altimeter) |
| Input | `Ctrl+Shift+Y` | Build a taxi route from the current clearance |

The two readouts work without a simulator connection — they only read the local
flight file and the SayIntentions API. Building a taxi route needs an aircraft
position, so it requires a connected sim, and the clearance is not in the local
file, so it also requires a reachable SayIntentions API.

### Last transmission

Speaks the most recent **ATC** transmission. Two things are filtered out, for different
reasons. SayIntentions mixes cabin PA and crew intercom lines into the same message
stream, so pressing this during taxi gives you the ground controller, not the purser.

A message SHAPED like a ground instruction survives one cabin word in its text:
*"Hold position, passenger aircraft crossing left to right"* used to die on
"passenger" before the ATC speaker or COM1 channel were consulted — and a filtered
record is invisible to the clearance selector too. The override is three-keyed
(channel not a cabin channel, no cabin marker in the speaker/station/channel FIELDS,
imperative instruction shape in the message — `AtcInstructionVocabulary`), so purser
speech, which says "taxi", "runway" and "cleared to land" as prose, stays filtered.
`CLEARED TO LAND` is deliberately not an instruction shape; a real landing clearance
qualifies through its runway designator.

That instruction shape rests on two discriminators, both in
`SayIntentionsTransmissionClassifier.cs` beside `AtcInstructionVocabulary`. A shared
`NarrationGuard` lookbehind sits in front of every verb-initial leg — `hold short`,
`hold position`, `give way`, `cross`, `taxi to`, `taxi…via` (which additionally
carries its own gap blocklist, below), `continue taxi`, `line up and wait` — eight
legs in all — and refuses to match when a first-person or narrative word (WE,
WILL, PLEASE, OUR, CONTINUE…) sits immediately in front of the verb, since the
verb alone cannot tell a controller's "cross runway 27" from a captain's "we
will cross runway 27". Where the
guard would also catch a genuine ATC form, the fix is an explicit rescue leg beside
it, never a hole in the guard — `CLEARED TO CROSS` rescues what it blocks on `CROSS`,
`CONTINUE TAXI` rescues what it blocks on `CONTINUE`. Inside the `TAXI…VIA` gap a
second discriminator, a per-token noun-phrase blocklist, does the equivalent job: a
real clearance's gap is a bare destination ("the passenger terminal", "gate A-9"),
where a cabin bridge sentence puts a pronoun, modal or PLEASE instead.

Neither discriminator claims to be complete, and the file inventories six honest
residuals rather than hiding them. The two worth knowing before touching this code:
a nominal, non-imperative "taxi to the gate" inside cabin PA still passes and is
selector-reachable, because nothing at that position is a register word for the
guard to read; and PLEASE, needed to keep boarding PA filtered, also silences a real
"Please continue taxi via Alpha" if a controller ever phrases it that way. Both are
accepted trade-offs — see the lettered residuals (a)-(f) in the source for the rest
and why each was left open rather than traded for a worse failure.

And **your own transmissions are never returned**. A readback is normally the newest
thing on the frequency at exactly the moment you press the key, so ordering by timestamp
announced the pilot their own words back, prefixed "Pilot:". Preferring the ATC call only
*within* one record — as far as the first fix went — did not help, because the readback
arrives in a later record than the clearance it repeats. A `Pilot`-speaker transmission
is now dropped outright.

A transmission with **no direction at all** still counts. It comes from the bare
`message` fallback, which carries nothing identifying it as the pilot, so excluding it
would be a guess. The failure modes are not symmetric: dropping it leaves a payload shape
we cannot classify silent, and for a readout whose whole job is to say what was heard,
silence is the worse failure — while including it risks at worst an unlabelled line,
which with no speaker is prefixed with nothing and so can never be mistaken for you.

When the history holds nothing but your own calls you hear *"No ATC transmission yet.
Only your own calls so far."* That is a different answer from nothing found: you did hear
traffic, none of it from the controller, and saying so stops you pressing again for a call
that has not come.

The taxi import inherits the filter for free. A clearance can now only ever come from the
controller, never from your readback of one — which is exactly the transmission the
hold-short masking exists to survive.

What the import does **not** inherit is "the last one". This readout answers *what was
just said*; the import asks *where was I told to taxi*, and those stop being the same
question the moment the controller says anything after clearing you. See
[The clearance is not always the last thing said](#the-clearance-is-not-always-the-last-thing-said).

### Flight information

Opens a **read-only window** rather than speaking. Each section of the report is its own
list: Tab moves between sections, the arrow keys move within one, typing a letter jumps to
the next item starting with it, and Escape closes and hands the foreground back to the
simulator. Focus lands on the first section with its first item selected, so tabbing in
announces the section, its leading value and how many items it holds in one utterance.

Lists rather than a box of text, for two reasons. The window is a **lookup surface** — you
open it to find one value, so the structure has to be something you can jump around rather
than a run you arrow through from the top. And a list item is a discrete object, so it
**brailles as one unit** and the reader announces its position ("3 of 7"); a multi-line
text box can only braille the caret line, and its line boundaries are a rendering
artefact. It is the same reasoning that put the A32NX DCDU in a ListBox, and the same
`DisplayListBox` the Weather Radar window uses, so the reading behaviour carries over.

A section with no data is **omitted entirely** — no heading with nothing under it, and no
empty list to tab into and find nothing in.

What it shows, sections omitted entirely when the data is absent:

| Section | Contents |
| --- | --- |
| Flight | current airport, origin, destination, aircraft type, callsign, filed route |
| Gate and runway | assigned arrival gate, whether you are parked at it, departure runway, cleared-to-land or arrival runway |
| *Airport* airport | landing runways, departing runways, preferred runway, runway flow, altimeter |

**It is deliberately short, and the rule for keeping it short is: nothing a pilot can
get by listening to the ATIS or opening the METAR window.** `departure_wx` also carries
the decoded ATIS, the METAR, the TAF, wind, visibility and density altitude, and this
window briefly showed all of it. That was wrong. Every one of those is already
available — the ATIS from SayIntentions itself, the METAR from `Shift+M` — so repeating
them here made the pilot arrow through twenty lines they had already heard to reach the
handful they had not, which is exactly the wall the window exists to remove.

What earns its place is the **runway picture**: which runways are landing, which are
departing, the preferred one, and the field's flow. That is the part worth having
cached so you do not have to sit through the ATIS a second time to recover it, and
structured it is one line instead of a sentence to pick out of prose. The altimeter
stays with it as the one number worth a keypress.

**The airport you are AT is reported first.** The two blocks used to go out
departure-then-arrival unconditionally, so an arrival opened this window on the field
the aircraft had left: the live LMML → EDDF capture, on the ground at EDDF, led with
LMML's runway picture and LMML's altimeter — 1300 nm behind the aircraft, and 0.12 inHg
from the setting about to be used, which is roughly 120 ft. The departure block now
leads only when it names `current_airport` **and** the arrival block does not.
Everything else — airborne, `current_airport` empty, parked at neither field — leads
with the **arrival**: a destination is what you plan for, and the field you left is not.
A block carrying no airport name matches nothing (not even a blank `current_airport`)
and keeps its role, `Departure`/`Arrival`, as its heading. When both blocks name the
same field — a circuit, a return-to-field — it is printed **once**, from the arrival
block, and a block with nothing under it never claims the heading away from the one
that has the data.

The **ATIS letter** (`current`) is parsed but not shown. It is the one field in the
block you genuinely cannot restate without having listened — but it is not runway
information, and this section is the runway information. It is a one-line change if it
should come back.

Two formatting rules exist for the screen reader rather than the eye. Runway lists are
respaced from `22L,22R` to `22L, 22R`, because without the space the reader runs the two
designators into one word. Aviation numbers are formatted invariant, so the altimeter
reads `29.73` on a machine whose locale would otherwise write `29,73` — a comma there
makes a screen reader say a different number, not an obvious typo.

**The altimeter is given in both units**, `Altimeter: 30.12 inches (1020 hPa)`.
SayIntentions publishes it numerically in inHg only and half the world flies the hPa
number, so both are printed and neither pilot converts in their head off a spoken line.
The conversion is checked against the airports themselves rather than taken on trust:
the live capture read 30 at LMML and 30.12 at EDDF, and 30 × 33.86389 = 1016,
30.12 × 33.86389 = 1020 — exactly the Q1016 and QNH 1020 those two fields were passing
at the time. inHg is fixed at two decimals: whole values used to drop theirs, so one
window read `Altimeter: 30 inches` a few lines above `Altimeter: 30.12 inches`. It says
"inches", not "inHg", because the line is read aloud.

SI also publishes a `phonetic` variant of the ATIS ("two-two-left", "one-six-zero at
eight") for its own speech synthesis. It is deliberately **not** used: the screen
reader does its own pronunciation, and pre-spelt text reads worse through it, not
better.

`SayIntentionsAirportWeather` still parses the fields the report does not show — they
are plain scalar reads off a documented block, and they are what any future weather
work would start from.

When SayIntentions is not running there is nothing to show, and that is **spoken**
rather than shown — a window the pilot has to focus, read and dismiss to learn what one
sentence says is a worse answer than the sentence.

The departure runway is **ground information** and is dropped once airborne. It
answers "which runway am I taxiing to", and the moment the wheels leave it answers
nothing — left in, it was the last thing the readout said for the entire cruise, a
stale ground fact sitting in front of the arrival gate and arrival runway. It is also
dropped at the destination, where both fields it comes from have gone stale (see
[flight_plan_departing_runway goes stale](#observed-wire-format)).

The assigned gate is always an **arrival** gate at your filed destination — see
[The assigned gate is an arrival gate](#the-assigned-gate-is-an-arrival-gate) — so it
is announced that way from the moment you push back, not just once you get there.

Only once you are actually at the destination does the readout also compare the gate
against where you are parked: within 100 m of a stand it reports whether that stand
*is* the assigned gate, which catches a mis-set arrival position. That comparison
honors this scenery's own online aliases for the stand as well as its name — a KDTW
arrival parked at scenery stand A24A, which SayIntentions and OSM both call A24,
reports a match rather than "not assigned gate A24" at the very stand it was assigned.
At any other airport that comparison is meaningless and is not made.

### Build taxi route

Reads the taxi route SayIntentions publishes for your clearance, matches it against the
airport's real taxi network, and fills in the Taxi Guidance dialog. When SayIntentions
publishes no route as text, it falls back to the clearance's words and SayIntentions' own
ground track, as before.

**This one needs the SayIntentions API to be reachable.** The local flight file does
not carry the clearance text, so every press fetches the recent transmissions over the
network and takes **the newest one that is a taxi clearance** — not simply the newest
one, which is routinely an advisory the controller added afterwards. With SayIntentions
itself not running there is nothing to read and you hear why. If the file is there but the request fails — the key rejected, or a five-second
timeout — you are **told the reason out loud** and the import carries on with whatever
else it has. When the route came from SayIntentions' published route, you lose only the
hold-shorts, and the summary says so. The two readouts above are unaffected.

By default the dialog opens with everything pre-filled so you can review it, then you
press **Calculate Route** to start guidance. Enable **SayIntentions import starts taxi
guidance immediately** on Settings → Taxi Guidance to skip the review step.

The Taxi Guidance dialog also carries a **Fill from SayIntentions** button (Alt+Y), one
tab stop above Calculate Route, which does exactly what the hotkey does — so the feature
is reachable with the dialog already open and without recalling the chord. It fills the
fields; it does not start guidance, unless the setting above says otherwise. Pressing it
while an import is already running is answered the same way as a second hotkey press.

An import replaces the **whole** route, including anything you had set up by hand
first — intersection departure, CAT III hold, hold-shorts. The imported route is the route.

#### Where the taxiway sequence comes from

There are three sources. The first one wins whenever SayIntentions publishes it.

**1. SayIntentions' own route, `taxi_route`.** As of December 2026, `flight.json` carries the
taxi route as text, for example `"T, G1"` or `"Y, Y1, W, D, D3, RWY17L"`. When it names at
least one taxiway, the import takes the taxiways from it, in order:

- Each name is matched to the scenery's own spelling: first exactly (ignoring case,
  spaces and punctuation), then through the airport's online alias list.
- A name the scenery does not have at all is filled from SayIntentions' ground track for
  that stretch only: the taxiways the track passes between the names on either side. A
  fill that would be too long for the names it replaces is refused, and that name is
  spoken as "Could not apply".
- A name that did match is never replaced by the track.
- When you press partway along the route, the taxiways already behind you are left out.
  SayIntentions does not shorten the route as you taxi (measured unchanged for 20
  minutes), so the import finds your place on its ground track and starts the route at the
  first taxiway ahead that the route names. When in doubt it drops a taxiway rather than
  keep one: the router reaches the next taxiway along the one you are on anyway (measured
  at LEIB, EDDF and KJFK: same route, same length), while a taxiway kept from behind would
  send you backwards. One exception: when starting there would leave out taxiways the
  track ahead still names, nothing is cut. A track can touch a later taxiway first, on a
  short spur, and then go back over the earlier ones: route "A, B, C" against a track
  ahead of "C, A, B, C" keeps all three, where a cut at C would lose A and B. More than
  25 m from the track, nothing can say what is behind, so nothing is cut.
- A taxiway the route only CROSSES is left out. SayIntentions sometimes names a taxiway
  its path merely crosses: at KMCO `"… G, H1, G, H10, H, … H10"`, where G crosses H1 and
  H10 crosses H. The planner drives every name it is given, so each of those became a
  turn off the straight taxiway and a reversal back onto it. The import therefore looks
  at one shape only, a taxiway named directly between two mentions of another one, and
  leaves it out (with the second mention) when two things hold: the list matches the
  ground track's taxiways as well without that name and the return, and it matches them
  less well without that stretch of the taxiway around it. The first says the track
  never turns onto the name in between; the second says the track does drive the taxiway
  around it there. You hear "SayIntentions named taxiway H1, which its ground track only
  crosses. Left out." Everything else stays as named: a taxiway the track does drive, a
  bypass the track drives ("A, C, A" against a track of A, C, A), a pair the track cannot
  judge, and any name not between two mentions of one taxiway. With no ground track
  nothing is left out, and the check runs wherever the aircraft stands, also off the
  track ([SITR-9]). A hold-short the controller gave after a left-out taxiway is put on
  the taxiway around it ([SITR-10]). Three limits, all in [SITR-9]: a real jog over the
  middle taxiway of about 110 m or less leaves no leg in the snapped track, so it is
  left out as a crossing; a late press on the taxiway around a crossing takes the
  crossing as already behind, says nothing about it, and reports a hold-short tied to
  it as "Could not set"; and a name the scenery lacks right after a left-out pair is
  not filled from the track.
- A runway at the end (`RWY17L`) is the destination. A runway at the start is the runway
  you are on (after landing, `"RWY24, E7, T, G1"`), never a destination. A runway in the
  middle is dropped.
- A taxiway named again directly after itself is one taxiway, driven once. SayIntentions
  names a taxiway again after each runway it crosses: at KBOS
  `"E, E2, K, B, N, RWY15R, N, RWY15L, N, RWY22R, N, RWY22L"`. With the runways in the
  middle dropped, N stands four times in a row. The route gets N once, and you hear it
  once: "Via E, E2, K, B, N." Nothing else is said about it. A hold-short the controller
  gave after any of those mentions is set on that one step ([SITR-11], and the
  [Sixth capture](#sixth-capture-kbos-departure-2026-12-05)). A taxiway the route really
  returns to after driving another one ("A, B, A") stays as named.
- On the first departure read (KMCO, 2026-12-03,
  `"J3, J, G, H1, G, H10, H, RWY35L, H10"`) the departure runway was NOT at the end: one
  taxiway followed it. That makes it a runway in the middle, so it is dropped, and the
  destination comes from the clearance's words or the flight file, exactly as it did
  before `taxi_route` was read (see
  [Fifth capture](#fifth-capture-kmco-departure-2026-12-03)). On the next two (KMEM
  `"N, M9, RWY18R"` and KBOS, both 2026-12-05) it was at the end, as in SayIntentions'
  own example, and the destination came from the route.

The route is **not** checked against the clearance's words, and no "differs" line is
spoken: a press means you have your clearance (the owner's decision, 2026-12-02).
SayIntentions does write the route before the clearance (its own plan, for about 90
seconds at LEIB). A press before the clearance gets that plan.

When `taxi_route` is empty, missing or names only a runway, the import falls back to the
two older sources below, unchanged. It also falls back when none of the names in
`taxi_route` can be used: no name matched the scenery and the ground track could fill none
of them. The import then works exactly as if the field named no taxiway, using the ground
track it already snapped (still one snap per import), and you hear the fallback path's own
summary. A name the scenery lacks never leaves you worse off than the ground track or the
clearance would ([SITR-8] in
[invariants/sayintentions-taxi-route.md](invariants/sayintentions-taxi-route.md)).

**2. The ground track, `taxi_path`.** SayIntentions publishes its own **ground track** for the taxi — the pavement it expects
you to roll over, as plain coordinates. Matched against the airport's own taxiway graph,
that track names the legs of the route without anyone having to parse the controller's
phrasing, which is exactly where the text path keeps losing legs: Palma Ground said
"North" for a taxiway the navdata calls `N`, and that leg silently vanished from the
route. So when the track **agrees with** what was spoken — every cleared taxiway
present, in the order it was given — the sequence is taken from the track, and the
summary says *"Route from SayIntentions ground track."*

**3. The clearance's words.** When the track and the words disagree, the **clearance wins** and you are told so:
*"SayIntentions ground track differs from the clearance. Using the clearance."* The
track is a live plan that exists before any clearance does, so before you have been
cleared it is SayIntentions' own intended routing rather than a correction to what you
were actually told. What you heard on the frequency is what gets built, and a route that
is not the one ATC gave must never be discovered out on the taxiway.

When there is **no clearance at all** — you pressed before requesting taxi, or the
transmission fetch timed out — the track is still used, because it is the only thing
there is. But nothing has checked it, so the summary says exactly that: *"No cleared
taxiways to check it against, so this is SayIntentions' own plan, not ATC's."* Followed
by the reason the clearance is missing, when there is one. Treat that route as a
suggestion, not a clearance.

The **hold-shorts always come from the clearance**, whichever source gave the taxiways:
neither `taxi_route` nor the ground track carries them. That is why the clearance is still
fetched on every press. The **destination** comes from the clearance too, except that a
runway at the end of `taxi_route` is tried first when you are not arriving at an assigned
gate.

#### What the summary tells you

It names the destination, then **everything that did not survive**, and only then the
route it actually built. A route from the ground track or the clearance also says where it
came from; a route from `taxi_route` does not, since that is the normal case. Warnings lead deliberately: with
"start guidance immediately" on, the summary is spoken standing still and the first
turn-by-turn callout cuts off whatever is left of it once you start rolling, so the parts
you can act on go first.

- **"SayIntentions assigned South Terminal Gate A24, which this scenery lists under
  another name."** — the stand is here, under a different label: this scenery calls it
  A24A, the online data knows it as A24, and it was found through that alias. Spoken
  first, right after the lead.
- **"SayIntentions assigned Gate B06, which this airport does not have. This is the
  nearest stand to the assigned position."** — the stand name SayIntentions gave matches
  nothing in this scenery, by name or by any alias, and the destination came from the
  coordinate it published beside the name instead. Same slot as the line above, and you
  never hear both. The lead names only the stand that won, so these two are the only
  thing saying you are being taxied to a stand the controller did not name — and they say
  different things: an alias means the label is spelled otherwise, a position means
  nothing here answers to that name at all.
- **"SayIntentions named taxiway B, which this scenery lists as HAWKER."** — a
  `taxi_route` name found through the airport's alias list. One line per alias.
- **"This scenery does not have taxiway X. Using B2, B from the ground track
  instead."** — a `taxi_route` name this scenery lacks, filled from the ground track
  ("taxiways X, Y" when the fill stands in for several names). One line per fill.
- **"SayIntentions comms history timed out. No hold-shorts were read."** — on a
  `taxi_route` route, the clearance could not be read. The route is still SayIntentions'
  own, but no hold-short step came from the clearance.
- **"Route from SayIntentions ground track."** — the sequence came from the published
  track, which agreed with the clearance. Fallback only: never heard on a `taxi_route`
  route, and neither are the next two lines nor the off-the-taxiways count below.
- **"SayIntentions ground track differs from the clearance. Using the clearance."** —
  the two contradicted each other and the words won. You never hear both lines: a
  disagreement always resolves to the clearance.
- **"No cleared taxiways to check it against, so this is SayIntentions' own plan, not
  ATC's."** — a ground-track route with no clearance behind it. Only ever heard after
  the "Route from SayIntentions ground track." line.
- **"SayIntentions comms history timed out."** — or whatever else went wrong reading the
  frequency, including *"No taxi clearance on the SayIntentions frequency yet."* Only
  spoken when the clearance came up empty; a clearance that was read normally adds
  nothing.
- **"Could not apply K."** — a leg the route does not use, either because this airport
  does not have the taxiway or because the dialog could not seat it. The route is still
  built from whatever did match. On a clearance route both kinds are named, however many
  there are — every one of them is a word you heard. On a `taxi_route` route the line
  names every route name that matched nothing and could not be filled, then every name the
  dialog could not seat, also uncapped; the clearance's own unknown words are not spoken
  there.
- **"Could not apply F, G, R and 1 more."** — the same line on a ground-track route,
  where the names come from the airport's graph rather than from the controller. Only the
  legs the dialog could not seat appear (a name the airport lacks cannot occur — the
  sequence came out of the airport's own graph), and past three of them the rest become a
  count: ten unfamiliar syllables in a row is a recital, not information.
- **"12 of 40 ground track points were off the taxiways, so the route may be
  incomplete."** — most of the published track failed to match this airport's pavement.
  The last few points of a normal arrival are the turn into the stand, which is apron,
  so this only appears when a quarter or more of the track went unread.
- **"Could not set hold short of runway 22."** — a hold-short that became no step: it
  followed no taxiway the airport has, or named a runway it lacks. Treat it as still in
  force: guidance will not stop you there. The destination runway's own hold-short is
  never listed, since guidance always stops short of that runway.
- **"Via A, B, C."** — the route that was built. On a ground-track route this is capped
  the same way the line above is (*"Via R7, E7, E6 and 9 more."*): those names come from
  the airport's graph rather than from the controller, and the real Zurich track runs
  twelve legs. On a `taxi_route` route every leg is named, so you can check it against
  your readback. The whole sequence is always in the dialog's route-summary box and in
  `sayintentions.log`.
- **"No taxiways from the SayIntentions route matched this airport. Using shortest
  path."** — the `taxi_route` route's version of the line: its names matched, but the
  dialog could seat none of them. When no name of `taxi_route` could be used at all, this
  line is never heard: the import takes the fallback path instead, and you hear that
  path's summary.
- **"Hold short of runway 15R after N."** — a hold-short from the clearance that was
  set, on the taxiway it follows. One line per hold-short, in clearance order, after the
  route they belong to.
- **"SayIntentions route. Destination Gate A9 not set. Check the destination field."** —
  the dialog is open but you have to pick the destination yourself. When this happens the
  summary does *not* also claim to be routing you there.

Nothing that came out of the clearance is dropped in silence — with one deliberate
exception, above: on a **ground-track** or **`taxi_route`** route a taxiway the clearance
named that this airport does not have is not spoken at all (it is in `sayintentions.log`
as `notAtAirport`). On a `taxi_route` route the clearance's words do not build the route,
so they have nothing to report. Announcing it would mean saying "could not apply North" over a route that
does use taxiway N. A route shorter than the one you were cleared for is otherwise not
something you can see, so it is always said out loud.

If you press **Ctrl+Shift+Y** again while an import is still running, you hear
*"SayIntentions taxi route already being built."* The import can take several seconds —
reading the frequency, your position, and the airport's taxiway names — and two of them at
once would fight over the same dialog.

## Settings

There is no SayIntentions settings tab. The one option lives on **Settings → Taxi
Guidance**, under a SayIntentions heading at the foot of that tab:

- **SayIntentions import starts taxi guidance immediately** — off by default (see above).

It sits there because it decides what happens to a *taxi route*, which is that tab's
subject, and because it was the only option left once the API key was retired. The label
names SayIntentions first because the heading above it is a `Label` — not a tab stop — so
a screen-reader user arrowing between controls hears the checkbox entirely on its own,
with nothing to say the setting is scoped to the import rather than to taxi guidance at
large.

There is no API key field. SayIntentions publishes the key in `flight.json`
(`flight_details.api_key`) whenever a flight is active, confirmed in both live captures,
so a hand-entered copy could only duplicate it — or go stale and quietly override it with
something wrong. Removing the setting also retired the last error string that sent a pilot
looking for it: when there is no key and nothing in the file, the honest reason is that
SayIntentions is not running, and that is what is now spoken.

## Troubleshooting

Diagnostics are written to `%APPDATA%\MSFSBlindAssist\logs\sayintentions.log`. It
records which fields were found in `flight.json`, and for every route import one line
holding the destination, which **source** the sequence came from and whether the two
**disagreed**, both candidate sequences (`geoTaxiways` and `clearanceTaxiways`), the
ground track's point / **trimmed** / unsnapped / dropped-run / **excursion** counts, the
**names** any excursion removed (`geoExcursionsDropped`), the leg count the stale-track
guard actually measured (`geoLegsAsPublished` — not derivable from the others, because
removing an excursion also merges its two anchors) and its stamp, the
stamp of the transmission the clearance came from (`clearanceStamp` — which says whether
the scan found the right one), the taxiways **applied**, the taxiways **skipped** (the
airport has them, the dialog could not seat them), the taxiways **not at this airport**,
the **hold-shorts** that were set and the ones that were **missed**.

The same line records the `taxi_route` path. `source=`, which comes just before
`disagreed=`, gains the value `taxiRoute`: the route came from `taxi_route`. Its other
values are `geometry` and `clearance`. These fields follow `disagreed=`, in this order:

- `taxiRouteRaw='…'`: the field as SayIntentions wrote it. It holds taxiway and runway
  names only, never personal data. Over 300 characters it is cut to 299 and ends in "…".
- `routeRunways=[lead:…;dest:…;mid:…]`: its runway tokens by role. Middle runways are
  joined with ","; an empty role reads `-`.
- `trackPosition=`: where the aircraft stood on the ground track. `NoTrack`, `AtStart`,
  `Along` (the only case that cuts) or `OffTrack`.
- `aliasResolved=[B>HAWKER]`: each name found through an alias, as SayIntentions' name
  `>` the scenery's name.
- `trackFilled=[X>B2+B]`: each ground-track fill. The names it stands in for, joined
  with "+", then `>`, then the taxiways it filled in, joined with "+" (`X+Y>B2+B` for a
  fill standing in for two names).
- `cutBehind=[…]`: the legs left out as already behind the aircraft.
- `crossed=[…]`: the names left out because the ground track only crosses them, as
  SayIntentions wrote them ([SITR-9]).
- `unresolved=[…]`: names that matched nothing and could not be filled.
- `clearanceAgrees=true|false|-`: whether the clearance's taxiways run through the
  whole `taxi_route` sequence in order: the legs cut behind the aircraft and the legs
  ahead, the ones left out as crossed included, without the unresolved names. So a late
  press still reads `true` when the two agree. Logged, never spoken. `-` on the fallback
  path, or when the clearance named no taxiway.

Every value SayIntentions wrote (`taxiRouteRaw` and each name in `aliasResolved`,
`trackFilled`, `cutBehind`, `crossed` and `unresolved`) is cleaned so the entry stays on
one line and inside its quotes: a line break, tab or other control character becomes a
space, and a single quote becomes a double quote.

On the fallback path the five list fields (`aliasResolved`, `trackFilled`, `cutBehind`,
`crossed`, `unresolved`) read `[]`, so every import writes the same format. The exception is a
`taxi_route` none of whose names could be used ([SITR-8]): the source then reads
`geometry` or `clearance`, `taxiRouteRaw` still shows the field, and `unresolved=[…]`
lists the names that could not be used. When no snap ran,
`geoPoints`, `geoUnsnapped`, `geoDroppedRuns`, `geoExcursions` and `geoLegsAsPublished`
read `-`. That is normal on a `taxi_route` route with every name matched while the
aircraft is at the start of the track, off the track, or there is no track: the track is
then never snapped.

If the spoken summary and the dialog ever disagree, that line
is the record of what the import actually did — and it holds both sequences side by
side, so a disputed route can be read back without re-flying it. API keys are never
written to the log.

"SayIntentions flight.json not found" means no flight is active — SayIntentions writes
`%LOCALAPPDATA%\SayIntentionsAI\flight.json` only while connected to a flight.

Every aborted import now writes `Import aborted: <reason>` to `sayintentions.log`, at
Info. For five of the guards that stop the import — database unavailable, a
`flight.json` error, no current airport found, no taxi path data for the resolved
airport, no usable destination — `<reason>` is the same text the pilot heard. The
sixth, the database/simulator mismatch guard, announces through its own dialog rather
than a spoken line, so its log entry is a fixed note that the dialog was shown
(`Import aborted: database/simulator mismatch dialog shown.`), not the dialog's text.
Before this, an abort left no trace at all: the import and Ctrl+S both call into the
same SayIntentions comms endpoint, so a comms fetch with **nothing logged after it**
used to be indistinguishable between the two — a silently failed import and an
ordinary Ctrl+S last-transmission readout (which is a different feature and was never
expected to log anything) looked identical in `sayintentions.log`. Now every import
that runs writes something, always, so a comms fetch with nothing following it in the
log is a Ctrl+S, not a failed import. A second Ctrl+Shift+Y press while one import is
already running logs separately, at Debug (`Import refused: one is already
running.`), since a refusal is not a failed import.

---

## Developer internals

### Layout

Pure logic lives in `MSFSBlindAssist/Services/SayIntentions/` and is unit-tested:

| File | Responsibility |
| --- | --- |
| `SayIntentionsClearanceParser.cs` | All regex. Runway/gate/taxiway extraction from ATC speech. |
| `SayIntentionsClearanceSelector.cs` | Which transmission in a radio history is the taxi clearance. |
| `SayIntentionsTaxiPathSnapper.cs` | `taxi_path` geometry → an ordered taxiway sequence, against the airport's own named edges; and the trim to what is still ahead of the aircraft. |
| `SayIntentionsTaxiRouteParser.cs` | The `taxi_route` text → taxiway tokens, plus its leading, destination and middle runways. |
| `SayIntentionsTaxiRouteResolver.cs` | `taxi_route` names → the scenery's own names (exact, alias, ground-track fill), and the cut of the legs behind the aircraft. |
| `SayIntentionsTransmissionClassifier.cs` | Radio vs cabin/PA classification. |
| `SayIntentionsInfoReport.cs` | The flight-information window's sections and line formatting. |
| `SayIntentionsEndpoint.cs` | SAPI URL construction, host allowlist, log redaction. |
| `SayIntentionsService.cs` | I/O only — `flight.json` reads and SAPI requests. |
| `SayIntentionsModels.cs` | Context/transmission/parking/result types. |

UI wiring is `MainForm.SayIntentions.cs`, which orchestrates and parses nothing itself —
`ChooseTaxiwaySource`, `ParseClearanceTaxiPlan` and `MapHoldShortsToTaxiways` live there
as pure statics so the wiring is testable at all. Deleting the geometry branch used to
leave the whole suite green. There is no SayIntentions settings panel: the one option is
a checkbox at the foot of `TaxiGuidancePanel`.

### Observed wire format

**Provenance: measured from ONE live session on 2026-07-28 — an LMML → EDDF arrival,
aircraft on the ground at EDDF taxiing to Terminal 3 Gate J1 — not from SayIntentions
documentation.** One session, one airport, one aircraft, one flight phase. Treat it as
what the wire really carried that day, not as a specification: a later capture that
contradicts anything here should win. It is still worth more than the schema the first
version of this integration was written against, every wrong assumption in which was
caught by this one capture.

**Direction is from SayIntentions' point of view, not the pilot's.** `incoming_message`
is what SI *received* — the PILOT speaking. `outgoing_message` is what SI *sent* — ATC.
The intuitive reading is exactly backwards. Every turn pair in the capture reads
incoming "Request taxi" / outgoing "Taxi to Terminal 3 Gate J1 via …", and across 89
records `outgoing_message` carried 20 ATC-phrase hits and zero pilot-phrase hits. Read
the intuitive way, Ctrl+S announces the pilot's own readback as the controller — and
"prefer the ATC call within a record" systematically prefers the pilot.

**`assigned_gate` is the full label, not a stand id.** EDDF gave
`"Terminal 3 Gate J1"`. Navdata names that spot `J1`, so the two only meet through
`NormalizeParkingName` — see [Gate names](#gate-names) for why the stand id is
whatever follows the *last* gate/stand keyword.

**`current_flight.taxi_path` is GEOMETRY, not taxiway names.** ~200 objects shaped
`{"heading": 93.92, "point": {"lon": 8.52, "lat": 50.04}}` — no `taxiway`, `name`,
`label` or `id` member anywhere in it. `point.lat`/`point.lon` ARE read, into
`TaxiPathPoints`. On the fallback path they are the source of the imported route whenever
it agrees with the clearance; on the `taxi_route` path they only fill a name the scenery
lacks and say which legs are behind the aircraft. No name-ish member of `taxi_path` is
ever read. The route's names come from the separate text field `taxi_route` (see
[Fourth capture](#fourth-capture-leib-arrival-2026-12-02)), and even those reach the route
only after they are matched to the airport's own names — see
[Reading `taxi_path`: coordinates only, never names](#reading-taxi_path-coordinates-only-never-names)
and [The route comes from the ground track, when it agrees with the clearance](#the-route-comes-from-the-ground-track-when-it-agrees-with-the-clearance).
The sibling `flight_details.timestamp` is a raw Unix epoch in **seconds**, fractional
(e.g. `1785357161.40969`), not a date string. It is read and logged, and it is **not**
when the path was computed — it is when SayIntentions last wrote the file, which is why
nothing trusts the geometry on the strength of it.

**flight.json carries no clearance text and no comms.** None of `cleared_for_takeoff`,
`cleared_for_landing`, `clearance`, `last_clearance` or `taxi_clearance` were present
in `flight_details`, there was no comms array, and the string `incoming_message` did
not appear in the file at all. So `ClearanceText` from flight.json is always null in
practice and the taxi import always depends on a live `getCommsHistory` round-trip, on
the five-second `ApiTimeoutSeconds` critical path. The API key itself IS in the file
(`flight_details.api_key`) — that part of the design holds; it is the clearance that
is missing.

**`flight_plan_departing_runway` goes stale, and it is load-bearing.** At EDDF, after
landing, it still read `"5"` — left over from the LMML departure. It sits in the
destination-resolution chain, so a gate that fails to resolve falls through to it: at
an airport that happens to have a runway with the previous leg's designator, the pilot
is sent to a runway instead of their stand. EDDF has no 05, so this capture would have
fallen one further, to the arrival runway — 07L, the one just landed on. Either way an
arriving aircraft gets routed at a runway. The cascade is blocked at the gate step now
(the full-label fix above), but the stale field is still there, and any future change
to the candidate order has to assume it is wrong.

### The assigned gate is an arrival gate

**Provenance: an SayIntentions developer, relayed 2026-07-28 — not measured.**
SayIntentions does not assign a departure gate at all. `assigned_gate` therefore always
names a stand at `flight_destination`, whatever airport the aircraft happens to be
sitting at when you read it.

The live capture could not have told us this. It was taken at EDDF, the destination,
where `current_airport` and `flight_destination` are the same string — every reading of
the field agrees there. Two things had been built on the other reading:

- **The status readout inferred the gate's role from position.** Standing at the
  origin, it announced the arrival stand as "Departure gate J1 at LMML" — the wrong
  role, and a stand attached to an airport it does not belong to, spoken as if it were
  under the aircraft's wheels. It is now always "Arrival gate ... at `<destination>`".
- **The gate appeared twice in the destination-resolution chain**, the second time as
  an unconditional fallback behind the departure runway. That is only safe if the gate
  belongs to wherever the aircraft is standing. At the departure airport it would have
  matched whatever local stand happened to share the name — and short stand names like
  `A9` recur across airports often enough that it would usually find one, select it,
  and report nothing unusual. The gate now appears once, behind a check that the
  airport being routed at *is* the destination.

The proximity comparison in the readout is gated the same way. Comparing an arrival
stand against the stands of the airport you are departing from compares two unrelated
things: it announced "not assigned gate J1" about a gate that was never meant to be
there, and could equally have announced a meaningless match.

The airport check uses the ICAO the route is actually being built for, not
`current_airport` — flight.json can omit that field, in which case the airport is
resolved from position, and keying off the empty field would refuse the gate at the
very airport it names.

The field values as captured:

| Field | Value | Note |
| --- | --- | --- |
| `flight_details.hostname` | `https://apipri.sayintentions.ai` | matches the documented default |
| `flight_details.api_key` | *(present)* | never logged, never committed |
| `flight_details.current_airport` | `EDDF` | |
| `flight_details.runway` | `7L` | |
| `current_flight.assigned_gate` | `Terminal 3 Gate J1` | full label |
| `current_flight.flight_plan_departing_runway` | `5` | **stale** — the LMML leg |
| `current_flight.flight_plan_arriving_runway` | `7L` | |
| `current_flight.taxi_path` | ~200 × `{heading, point}` | geometry |

`SayIntentionsLiveClearanceTests` pins the captured clearance verbatim;
`SayIntentionsLiveFlightJsonTests` pins the file shape and these field values.

### Sixth capture: KBOS departure, 2026-12-05

(A departure from KBOS, runway 22L. This is the import's own log line of the press at
21:48:44 local time, 65 seconds after Ground's taxi clearance, stamp 20:47:39Z, together
with the `flight.json` of that minute.) It is the first import on the `taxi_route` path with a
hold-short. Its runway token came last, as on the KMEM departure earlier the same day
(00:46 local time, `"N, M9, RWY18R"`, destination 18R from the route).

| Field | Value |
| --- | --- |
| `taxi_route` | `"E, E2, K, B, N, RWY15R, N, RWY15L, N, RWY22R, N, RWY22L"` |
| `taxi_path` | 135 points |
| The log's `routeRunways=` | `[lead:-;dest:22L;mid:15R,15L,22R]` |
| The log's `trackPosition=` | `OffTrack` |
| The log's `clearanceTaxiways=` | `[E,E2,K,B,N]`, `clearanceAgrees=true` |
| The log's `holdShorts=` | `[15R after N]` |
| The log's `applied=` | `[E,E2,K,B,N,N,N,N]` |

What follows from it:

1. **The runway token can be last on a departure.** `RWY22L` ends the string, as in
   SayIntentions' own example, and the import took runway 22L from it ([SITR-2]). The
   KMEM departure of the same day ended the same way. At KMCO two days earlier one
   taxiway followed the runway. Three departures, two forms.
2. **SayIntentions lists the runways a taxiway crosses, and names the taxiway again after
   each.** N is named four times, with `RWY15R`, `RWY15L` and `RWY22R` between the
   mentions. The clearance's words named N once.
3. **The import seated every mention as its own step.** The window got "Via E, Via E2,
   Via K, Via B, Via N, Hold short of runway 15R, Via N, Via N, Via N", and both summaries
   read "via E, E2, K, B, N, N, N, N". The owner reported it as a bug the same day; a
   taxiway named again directly after itself is now one leg ([SITR-11]).
4. **The hold-short came from the clearance's words** ([SITR-6]) and was set after the
   first N.
5. **The route itself was right.** Guidance loaded 62 segments and 3,702 m, with
   `crosses=15R,22R` and no runway without a stop. The router read "N, N, N, N" as a
   repeat, built its plain and its honoured route ([RTE-33]) and took the plain one.
6. **`RWY15L` is in the string, and on that day the app did not count 15L.** In the
   FS2024 navdata no edge of N crosses 15L's centerline between the runway's ends: N meets
   that line 27 m beyond the pavement end, between two hold lines named "runway 15L at N".
   The app counted 15R and 22R only and never stopped for 15L. The owner ruled the same
   day that this is a crossing to hold short of, and the hold pass now counts a runway
   passed round its end between its own hold lines ([HLD-27],
   [invariants/runway-end-crossings.md](invariants/runway-end-crossings.md)): the same
   route says "crossing runways 15R at N, 15L at N and 22R at N" and stops at the near
   line.

**The same route with N named once.** Run outside the simulator the same day with
`tools/VirtualPilot` on the FS2024 navdata, from the logged position of the press
(42.3601804, -71.0204418, heading 301) to runway 22L, with a hold short of runway 15R
after N:

| Taxiways given | Route to runway 22L |
| --- | --- |
| E, E2, K, B, N, N, N, N (the import before the fix) | 61 segments, 3,702 m |
| E, E2, K, B, N (the import now) | the same 61 segments, 3,702 m |

Both runs stop before runways 15R, 22R and 22L at the same places and end lined up on
22L. Only the first sentence differs: "Route to Runway 22L via E, E2, K, B, N.
3.7 kilometres, crossing runways 15R at N and 22R at N." (VirtualPilot's graph has no
online taxiway names, which is why it has one segment fewer than the app's 62.)

Both runs also end with the same finding, which is therefore not from the repeat: after
the stop before runway 15R and "Continuing. Taxiway N.", the aircraft enters 15R with no
"Crossing" call naming it. Not looked into here.

Not checked: the window and the spoken summary in the simulator after the fix.

### Fifth capture: KMCO departure, 2026-12-03

(A KMCO → KPIT flight, still parked. `flight.json` was read ONCE, at 00:37:29 local time,
one second after SayIntentions wrote it and 99 seconds after Ground's taxi clearance,
stamp 00:35:50.) This is the first departure on which `current_flight.taxi_route` was
read.

| Field | Value |
| --- | --- |
| `taxi_route` | `"J3, J, G, H1, G, H10, H, RWY35L, H10"` |
| `taxi_path` | 154 points |
| `taxi_object` | `"si_orb_s_cyan"` |
| `flight_plan_departing_runway` | `35L` |
| `flight_plan_origin_runway_entry_lat`/`_lon` | the last point of `taxi_path`, to the last digit |
| `flight_plan_origin_hold_point_lat`/`_lon` | about 97 m before that point |
| `assigned_gate` | `Gate A13`, its coordinates at KPIT (the arrival gate, as always) |
| `atc.phase` | `pre_departure` (stale, as at LEIB) |

The pilot had pressed the import 80 seconds earlier (00:36:09) in the released build,
which does not read `taxi_route`. Its log line gives the other two sources for the same
clearance:

- the clearance's words parsed to J3, J, G, H1, G, H10, H, with runway 35L as the
  destination;
- the ground track snapped to 2, J3, J, G, H10 (154 points, nine short runs and one
  excursion onto H dropped);
- the two disagreed (`source=clearance disagreed=True`), the clearance won, and all
  seven taxiways were applied.

What follows from it:

1. **On a departure the runway token is not always last.** Here it was second to last,
   and one taxiway followed it. The changelog's runway-last form was measured two days
   later, at KMEM and at KBOS (the sixth capture).
2. **The name after the runway is the taxiway the track ends on.** The snapped track's
   last leg is H10 too, and the track's last point is SayIntentions' own runway entry
   point. The hold point SayIntentions publishes lies about 97 m before it. So the
   trailing name is most likely the connector from the hold line onto the runway. That
   reading is a guess from one string.
3. **What the import makes of this string.** `RWY35L` is neither the first nor the last
   token, so it is a middle runway and is dropped ([SITR-1]). The taxiways are J3, J, G,
   H1, G, H10, H, H10 (`SayIntentionsTaxiRouteParserTests` pins this string). The route
   gives no destination runway, so the destination candidates are the list as it was
   before `taxi_route` was read ([SITR-2]); from that list the released build seated
   Runway 35L on this press.
4. **The transcript carried the same names.** Its seven taxiways are the first seven
   names of the string, in the same order. The string adds only `RWY35L, H10`.
5. **The old logic disagreed over a correct clearance again**, as at EDDF the day
   before: H1 and H are not legs of the snapped track.

**The route the planner builds from it.** Run outside the simulator the same day, with
`tools/VirtualPilot` built from the `taxi_route` branch, on the FS2024 navdata, from the
aircraft's logged position at the press (28.4364189, -81.3037828, heading 52):

| Taxiways given | Route to the runway 35L hold |
| --- | --- |
| J3, J, G, H1, G, H10, H, H10 (`taxi_route`) | 75 segments, 4,232 m |
| J3, J, G, H1, G, H10, H (the transcript) | the same 75 segments, 4,232 m |
| J3, J, G, H10 (the snapped track, without its apron leg 2) | 64 segments, 4,149 m |

`VP_NOOSM=1 VirtualPilot.exe taxi --sim fs2024 --trace "KMCO:pick:28.4364189,-81.3037828,52.2:35L:<taxiways>"`.
The eight names are what the import would hand the planner: each is a name this scenery
has, and from that position no leg is behind the aircraft (derived from the rules, not run
through the resolver).

1. **The trailing H10 changes nothing but the first spoken line.** The eight names route
   exactly as the transcript's seven do, and as they did in the released build on the real
   press (its log: 75 segments, 4,232 m). The simulated taxi ended lined up on 35L with no
   finding.
2. **SayIntentions names taxiways its path only CROSSES, and the planner drives them.**
   H1 is named where G crosses it, and H where H10 crosses it. The planner treats each
   name as a taxiway to drive along, so at both junctions the route leaves the straight
   taxiway on one curve of the crossed one, reverses, and returns on the other:
   - at G and H1, segment bearings 186, 204, 223, 249, then 109, 128, 151, 167: 115 m
     where G runs straight in 81 m, spoken "sharp left, 120 degrees";
   - at H10 and H, bearings 71, 47, 24, 13, then 168, 150, 128, 109: 125 m where H10
     runs straight in 78 m, spoken "sharp right, 140 degrees", 100 m before the runway
     hold.
3. **The real taxi shows both.** At G and H1, at 21 knots, the aircraft's heading went
   180, 211, 161 within ten seconds, following the tone. At H10 and H, at 6 knots, it stayed
   between 71 and 121 degrees: the pilot went nearly straight across while the route's
   segments turned north and back.
4. **The snapped track's taxiways give the straight route.** It is 83 m shorter, has no
   sharp turn, and says "Crossing taxiway H". The snapper had dropped H as an excursion
   and H1 among the short runs.
5. **The router did build the straight way at H10 and H** for the eight-name list, as its
   honoured reading of "H10, H, H10" (4,279 m against 4,326 m, [RTE-33]), and did not take
   it: the plain route already drives the names in order. Neither reading is straight at
   G and H1.
6. **None of this is new with `taxi_route`.** The released build got the same names from
   the transcript. They are also why the old logic "disagreed" (item 5 above): a name the
   track only crosses is never one of its legs.

What it does not show:

- **How often SayIntentions names a taxiway it only crosses.** Two junctions on this one
  route; none at LEIB.
- **What the field holds before the clearance on a departure.** There was one read, after
  the clearance.
- **Whether the runway token is always second to last on a departure.** This is one
  string at one airport. (It is not: at KMEM and at KBOS, two days later, it was last.)

The parser is unchanged. From the string alone, a runway that is second to last can be a
destination followed by its entry taxiway (this departure) or a runway crossed just
before the last taxiway to a gate; one string does not justify telling them apart.

**What was done about the crossed taxiways.** The owner decided on 2026-12-03 to leave
them out in the import, in a narrow form ([SITR-9], and
[Where the taxiway sequence comes from](#where-the-taxiway-sequence-comes-from)): a
taxiway named between two mentions of another one, which the ground track does not drive.
A review the same day found that the first version left out only one of two crossings
when the track began with a leg the route does not name, as this track does (its apron
leg "2"); how a crossing is told apart was rewritten before the merge ([SITR-9]).
Checked outside the simulator, on the final version:

- The capture itself (its 154 points and its `taxi_route`, the FS2024 navdata, the logged
  position of the press) run through the import's own steps gives J3, J, G, H10, with
  `crossed=[H1,H]` and `clearanceAgrees=true`. The press was 27 m from the track's first
  point, so `trackPosition=OffTrack`.
- The same capture pressed from every sixth point of its own track, as a late press,
  gives the same route less what is behind: J, G, H10 once J3 is behind, G, H10 from G
  onwards, H10 at the end. Once the press is on G, the cut takes "G, H1" as behind, so
  only H is in the left-out list from there (a limit of [SITR-9]).
- `tools/VirtualPilot` flies J3, J, G, H10 from the press position in 64 segments and
  4,149 m, with no sharp turn and no finding, and says "Crossing taxiway H1" and
  "Crossing taxiway H". That is the third row of the table above; the route is 83 m
  shorter than the one the eight names gave.

Not checked: the spoken line and the route in the simulator.

### Fourth capture: LEIB arrival, 2026-12-02

(An EDDF → LEIB flight in the Fenix A320. `flight.json` was polled once a second, from
19 minutes before touchdown until after arrival at the gate.) This is where `current_flight.taxi_route` was
first measured. The assigned gate was "Terminal North Apron Gate 24".

| Local time | State | `taxi_route` | `taxi_path` | `taxi_object` |
| --- | --- | --- | --- | --- |
| 20:39 to 20:57 | airborne | `""` | `null` | `null` |
| 20:58:31 | touchdown, on Tower | `"RWY24, E7, T, G1"` | 81 points | `"si_orb_s_cyan"` |
| 21:00:06 | 3 s after Ground's taxi clearance (stamp 21:00:03) | `"T, G1"` | 24 points | same |
| 21:00:06 to 21:20:45 | taxi to the gate and after | unchanged | unchanged | same |

What follows from it:

1. **The field is a plain string.** Names are separated by a comma and a space. A runway
   is written `RWY` plus its designator. On this arrival the runway came FIRST: the runway
   landed on, then the exit. The changelog's example, `"Y, Y1, W, D, D3, RWY17L"`, has it
   LAST on a departure; that form is not yet measured. The one departure read since had
   it second to last (see [Fifth capture](#fifth-capture-kmco-departure-2026-12-03)).
2. **`taxi_route` and `taxi_path` are written together.** Both appeared in the write that
   set `on_ground` to 1, and both were replaced in the same write after the clearance.
3. **Before the clearance the field holds SayIntentions' own plan.** It was there for 92
   seconds before Ground spoke.
4. **Neither field is shortened as the aircraft taxis.** Both were unchanged 20 minutes
   later. (At KDTW in July the track still held 76 of 124 points behind the aircraft after
   "continue taxi via K, Q", so a continuation clearance may not rebuild them either.)
5. **The gate is not in the string.**
6. **Nothing else in the file says whether the route is cleared or only planned.** The new
   `flight_details.atc` block is partly stale (`atc.phase` read `departure_readback`
   through the whole arrival), and the import does not use it.
7. **All three sources agreed.** The import pressed at 21:01:24 read T, G1 from the
   clearance, T, G1 from the snapped track, and `"T, G1"` from the field.
8. **SayIntentions writes an object's keys in a different order on every write.** Nothing
   may depend on key order.

One arrival at one airport. A later capture that contradicts this wins.

**The same day at EDDF**, before the flight, the old logic spoke a disagreement over a
correct clearance: the clearance's words parsed to N7, N8, N, while the ground track
snapped to N8, N. The walk failed on N7, the clearance won, and the pilot heard
*"SayIntentions ground track differs from the clearance."* Taking the route from
`taxi_route` removes both of those indirect sources. The rules are in
[invariants/sayintentions-taxi-route.md](invariants/sayintentions-taxi-route.md).

### Third capture: KMEM at the origin — the arrival gate only through getParking

(2026-09-26, parked at KMEM before a KMEM→KATL flight.) `current_flight.assigned_gate`, `assigned_gate_lat` and
`assigned_gate_lon` were all empty strings while SayIntentions itself showed an arrival gate on concourse B, and
`getParking` answered with a named parking — as it has on every one of the 67 calls in the log, including every call
made at an origin before any gate reached the file. `flight_plan_departing_runway` was 36L (SimBrief's plan said 18R)
and `flight_plan_arriving_runway` 8L; `departure_wx.active_runways_departing` read "36L,36R,27". So at the origin the
file does carry both assigned runways and does not carry the arrival gate: anything that wants the gate before the
arrival must fall back to `getParking`, as `GetAssignedStatusAsync` does. The route briefing does since 2026-09-26
(docs/gemini.md, "Taxi routes in the route briefing"). What `getParking` returned is now logged at Debug
(`getParking: name='…' lat=… lon=… heading=…`); before, only the request was, and nothing could say which stand it had
named. SAPI's documentation does not say whether `getParking` is the arrival gate or the current parking, so the
briefing refuses a parking-service gate whose position is not at the arrival airport. The first logged answer settled
the no-position case (2026-09-26 14:03, KMEM→KATL): `getParking: name='B3' lat=- lon=-`, and nine seconds later the
flight file itself read `gate=Gate B3`, with the aircraft parked at KMEM Gate 17 — the service named the ARRIVAL gate.
So a parking-service gate with no position is looked up by NAME in the arrival airport's scenery, as a flight-file gate
is, and the leg says it was matched by name; only when no stand there carries the name does a representative stand
stand in (owner, 2026-09-26, reversing that morning's refusal of every position-less parking-service gate).

### Second capture: KBOS, on the ground, no flight plan

**Measured 2026-07-28 — aircraft parked at KBOS, SayIntentions running, no flight plan
filed.** Deliberately the case the EDDF capture could not cover, and it settles four
things.

**`assigned_gate` is EMPTY at the departure airport** — along with `assigned_gate_lat`
and `assigned_gate_lon`, which we do not read. This is the stronger form of "SI does
not assign a departure gate": the field is not populated outbound at all, rather than
holding the arrival stand early. The arrival-gate handling is correct either way, but
the line only appears once an arrival is under way.

**`flight_plan_departing_runway` was empty while `flight_details.runway` held `22L`.**
The top-level field is the live one here, so the third fallback in the departure-runway
chain is not a rarity — on this session it was the only source.

**`departure_wx` exists and is the richest block in the file**: `atis` (decoded prose),
`current` (the ATIS letter), `active_runways_arriving`, `active_runways_departing`,
`preferred_runway`, `currently_operating`, `wind_direction`, `wind_speed`,
`wind_gusting`, `visibility`, `altimeter`, `density_altitude`, `runway_heading`,
`metar`, `taf`, `phonetic`. Nothing read any of it before. There is also an
`atis_airports` list (`KBOS,KOWD,KBED,KBVY,KLWM,KGHG,K1B9`). No `arrival_wx` appeared —
plausibly because no flight plan was filed — so it is read defensively.

**`callsign_icao` is not an ICAO callsign.** It was `Skyhawk-One-Two-Three-Alpha-Zulu`,
identical to `callsign` and already spelt out with hyphens for SI's own speech
synthesis. Anything that speaks it must strip the hyphens, which a screen reader
otherwise reads aloud.

Also present and unread: `on_ground` (as `1`/`0`, not a JSON boolean),
`aircraft_icao`, `flight_id`, the traffic-injection settings (`traffic_enabled`,
`traffic_density`, `ga_traffic`, `traffic_radius`, `max_aircraft`), and
`flight_plan_origin_hold_point_{lat,lon,heading}` /
`flight_plan_origin_runway_entry_{lat,lon,heading}` — SI's own hold-short and
runway-entry geometry. `taxi_path` was 83 × `{point, heading}`, corroborating the EDDF
geometry finding at a second airport.

**The file contains personal data.** `Email`, `displayname` and `userid` are in
`flight_details` in plain text. Nothing reads them, the debug log writes only
airport/gate/clearance-present, and no raw dump of this file may go into a log or a
committed fixture.

### What flight.json holds AIRBORNE is unknown

Every field above was read from an aircraft **stopped on the ground at the
destination**. Two fields are now measured in flight too — the first two bullets
below — but the rest of this table is still untested airborne. Do not design a
further airborne readout against it.

The specific open questions, any of which a single mid-cruise copy of the file would
settle:

- **`current_airport` in flight is now measured.** In the cruise it holds the
  **controlling ARTCC's ident, not an airport**: `KZLC` (Salt Lake Center), then
  `KZOA` (Oakland Center) at the handoff — visible as two successive reads of the
  same field — restoring the real airport once back on the ground. Neither center
  ident exists in the airport table, which is exactly what the taxi import's
  candidate validation (see "Which airport the import resolves against" below) and
  the flight-information window's facility label both key on, alongside the
  `^KZ[A-Z]{2}$` shape — `KZPH` (Zephyrhills) and `KZZV` (Zanesville) are real
  airports, so the shape alone is forbidden as a filter. Measured from the owner's
  live log, 2026-08-04/05, a KDEN→KSFO leg plus a KATL session — the first airborne
  observations this integration has.
- **`assigned_gate` before arrival is now measured: yes.** "Terminal 2 Gate C6"
  appeared at least 31 minutes before landing on the same KDEN→KSFO leg, so the
  arrival-gate line in the flight-information window is available well before
  descent begins. Same provenance as above.
- **`runway` in flight** — departure, expected arrival, or last-used?
- **`flight_plan_route` and `callsign_icao`** — both are already parsed into
  `SayIntentionsFlightContext` and **never spoken**. Neither appears in the captured
  table, so whether SI populates them at all is unverified. They are the obvious
  candidates for an en-route readout *if* a capture shows them present.
- **The five clearance fields the reader accepts** — `cleared_for_takeoff`,
  `cleared_for_landing`, `clearance`, `last_clearance`, `taxi_clearance` — were all
  **absent** from the capture. They came from the first version of this integration and
  have never been observed to exist. Two of them (`cleared_for_takeoff`,
  `cleared_for_landing`) sit in the destination-resolution chain and the status
  readout; treat any behaviour that depends on them as untested against real SI.

`getCommsHistory` is unaffected by all of this and works the same airborne as on the
ground — en route it returns centre and approach rather than ground, and the last-
transmission hotkey needs no changes to be useful in the air.

To take a capture: SayIntentions rewrites `%LOCALAPPDATA%\SayIntentionsAI\flight.json`
continuously, so copying it mid-cruise is enough. No tooling is needed.

### Clearance delivery is not a taxi clearance

`LooksLikeTaxiClearance` gates the "fall back to the last radio transmission" path. It
accepts **taxi** or a bare **via**, because an abbreviated clearance can omit the verb
("Runway 15L via Bravo, Charlie") — so the exclusion list is what carries the weight.

A live KBOS capture, 2026-07-29, is why there is one beyond the original landing
clearance:

```
Cleared to Miami via the SSOXS7 departure. Then as filed. Climb and maintain 5,000.
Expect FL360 one-zero minutes after departure. Departure on 133.0. Squawk 6422.
```

That passed on the strength of its "via". Imported, it matched no taxiways, fell back to
shortest path to the departure runway, and announced itself as a SayIntentions route —
with nothing to tell the pilot it had not come from a taxi clearance at all. The pilot's
**readback** is published as a transmission too, and is the newest thing on the frequency
at exactly the moment someone might press the import key.

Excluded on `cleared to land`, `climb and maintain` and `as filed`. Each belongs to
clearance delivery and to nothing a ground controller says while taxiing you, so excluding
on them costs no real taxi clearance. A squawk is deliberately not among them, though
clearance delivery issues one: a squawk legitimately ends a taxi clearance too (the
terminator list below), and excluding on it rejected a real clearance outright.

**There are TWO fallbacks and the gate has to cover both.** `MainForm` reads the live
`getCommsHistory` transmission, and `SayIntentionsService.ReadFlightContext` sets
`ClearanceText` from `flight.json`'s own transmissions when the file carries no
clearance field. Only the first was gated, and the second **takes precedence** — the
MainForm site runs only when `ClearanceText` is *already* empty, so the shape test never
saw the file's transmission at all. On rollout that transmission is the landing
clearance: it became the clearance text, `ParseDestinationRunway` found `runway 23L` with
no hold-short span to mask, and the just-landed aircraft was routed **at the runway it had
landed on**. Both sites go through the one `SayIntentionsClearanceSelector`, which calls
the one `LooksLikeTaxiClearance`, so they cannot drift.

### The clearance is not always the last thing said

The shape test above was applied to **the** last transmission, as a pass/fail gate: if the
newest thing on the frequency was not a taxi clearance, there was no clearance. KDTW,
live, 2026-07-31 is why that is not enough. The pilot was holding short of runway 4R, was
cleared to cross and continue, and pressed Ctrl+Shift+Y seven seconds later:

```
23:41:34  ATC   cross-runway 4R, then continue taxi via K, Q      <- the clearance
23:41:38  ATC   hold short of runway 4R, 737 on the runway        <- 4 s later
23:41:41  press
```

The advisory was the newest transmission and was correctly rejected — and nothing looked
one message further back. The import logged
`clearanceProblem='The last SayIntentions transmission was not a taxi clearance.'`, took
SayIntentions' unchecked ground track as the whole route, and delivered A5, A, R:
taxiways behind the aircraft. A controller interleaving advisories with clearances is
ordinary, so this is not a one-off.

The lookup now **scans newest-first for the newest transmission that IS a taxi clearance**.
Four things bound what it may return, and each has a failure behind it:

- **Never the pilot.** That rule already existed at the reader, and a scan-back is exactly
  where it stops being obvious: this same capture carries the pilot's readback of the
  ORIGINAL clearance — *"Taxi to Alpha 24 via Alpha 5, Alpha, Romeo, hold short of runway
  4R"* — sitting in the history looking every bit like a clearance.
- **This airport only.** Each `getCommsHistory` record carries an `ident`, and the feed
  spans the whole flight: the KDTW capture still held Memphis Ground's *"Runway 36L taxi
  via P2, T, M, M1"*, 2.5 hours and 500 miles behind. A record with no ident cannot
  contradict the bound and stays eligible — that is every transmission read out of
  `flight.json`, which publishes no ident anywhere, so treating absence as a mismatch
  would retire that path rather than bound it.
- **Within half an hour** of the newest transmission — the history's own clock, not the
  wall clock. Judgement rather than measurement, and sized against this one capture from
  both directions: the clearance the pilot needed sat 4 s back, and the original clearance
  the aircraft was **still rolling on** sat 13 min 57 s back, so a tighter window starts
  refusing clearances that are still in force. Half an hour is well past that and well
  short of a turnaround dwell, which is the resurrection worth stopping — a clearance from
  the leg before this one is a route already flown.
- **Route content, between two otherwise-eligible transmissions.** The newest one that
  carries something a route can be built FROM — a via-list, a destination runway or a
  destination gate (`HasRouteContent`) — outranks a newer one that is merely taxi-shaped
  but empty of any of those.

The airport bound does most of that work; the window is the belt beside it, and the only
one that bites at the `flight.json` site, where no ident exists. That site has never been
observed to carry comms at all, so its widening from one transmission to half an hour of
them is theoretical — but it is the bound to revisit first if SayIntentions ever starts
filling it.

**No callsign bound, deliberately.** The comms history only ever carries
transmissions to and from the user's own aircraft — SayIntentions does not put
ambient AI traffic or other network pilots into `getCommsHistory` (owner-
relayed, 2026-08-03). A callsign gate would therefore only ever exclude
records mis-parsed from our own feed, and `callsign_icao` is unreliable for
matching anyway (it is the hyphenated speech form). If a capture ever shows a
foreign clearance in the feed, this is the assumption it breaks.

**A bare advisory does not outrank the clearance behind it.** "Continue taxi,
give way to the company 737." is taxi-shaped, and as the newest transmission it
used to win the scan outright — degrading the import to shortest path while the
clearance actually in force sat 40 s further back. The scan now runs twice:
first for the newest transmission with ROUTE CONTENT (a via-list, a destination
runway or a gate — `HasRouteContent`), then, only when that finds nothing,
exactly as before, so a lone contentless advisory is still better than nothing.

**Ctrl+S is deliberately untouched.** It still speaks the newest ATC transmission, clearance
or not. The two are different questions of the same history — *what was just said* versus
*where was I told to taxi* — and at KDTW they have different answers four seconds apart.
What changed underneath is that the whole history is now cached rather than only its newest
entry, because one cached answer cannot serve both.

### Hold-short masking (safety-critical)

A taxi clearance to a **gate** routinely ends "hold short of runway NN", and a
clearance to a **runway** routinely contains a crossing. Extracting the destination
with a leftmost `Regex.Match` for "runway NN" therefore made the *hold-short* runway
the destination — routing a blind pilot at an active runway they had just been told
to stop before.

`ParseDestinationRunway` runs against a copy of the clearance with every hold-short
and crossing span replaced by spaces (`MaskHoldShortAndCrossings`, length-preserving).
The two extractions can no longer collide. `ParseHoldShortRunway` reads the original
text.

**Every phrasing of the hold is masked**, not just the exact "hold short of": *holding
short*, *hold-short*, *hold short of the*, *remain short of*, and the ICAO *holding
point*. The mask and the capture share ONE `HoldPrefix` constant deliberately — the
first version spelled the two separately, handled `CROSS(ING)` but only bare "hold
short", so a pilot readback ("holding short of runway 15", which is exactly what
SayIntentions publishes as the newest transmission) still made 15 the taxi destination.
Two regexes for one concept will drift; keep them as one const.

**And the separator before the runway is a hyphen as readily as a space.** KDTW Ground,
live, 2026-07-31: *"cross-runway 4R, then continue taxi via K, Q"*. Spelled `\s+`, the
mask matched CROSS followed by whitespace and never saw that crossing at all, so
`ParseDestinationRunway`'s leftmost "runway 4R" became the **destination**: a taxiing
aircraft routed at the active runway it had just been cleared to *cross*. It went
unnoticed only because the clearance was being thrown away for a different reason (above),
so the parser never ran on it — fixing the lookup exposed it. `PrefixToRunway` is now a
const of its own, shared between the mask and the capture for the same reason `HoldPrefix`
is, and `HoldPrefix` already had `[\s-]+` inside its own "hold-short" — the same lesson,
one clause further along.

**And a crossing or hold-short can name SEVERAL runways.** KDTW-style parallel
pairs arrive as *"cross runway 28L and runway 28R"* or *"cross runways 4L and
4R"*; with only the first token bound, the second runway stayed unmasked and —
on a gate-bound clearance — became the leftmost "runway NN" the destination
capture found: an aircraft routed AT a runway it was cleared to cross. The list
tail (`RunwayList`) is one spelling shared by the mask and the hold-short
capture, plural "runways" included, and a plural hold-short yields one
hold-short per runway, each its own Hold short of runway step after the same Via
step (`ClearanceHoldShort.SameMentionAsPrevious` keeps the second after that same
mention; until the step list of 2026-11 the dialog carried one per row, and the second
was announced as "could not set"). The tail admits
WRITTEN runways only (`WrittenRunwayTailToken`, at most two digits, never the
full spoken-word branch) — a spoken multi-runway list ("runways four left and
four right") therefore still masks only its first runway, the same coverage as
before lists existed, and a missed mask extension can only under-mask, never
fabricate a hold-short.

The same masking is why the taxiway scan does **not** truncate at `cross`/`then`: a
clearance legitimately continues, and reuses taxiways, across a runway crossing (the
KBOS pattern in [taxi-guidance.md](taxi-guidance.md)). It stops only at a genuine
terminator — `contact`, `monitor`, `squawk`, `remain`, `report`, `give way`, `follow`,
`information`, `caution`, `traffic`, `expect`. `information` is there because the ATIS
letter is spoken phonetically ("advise you have information Sierra"): read as route
text it silently appends a real taxiway S to the clearance, or claims the airport is
missing one. `caution`/`traffic`/`expect` are there for the same reason from the other
direction: SI appends advisory tails to a clearance, and a phonetic word inside one
("caution golf cart crossing") became a route leg the controller never cleared.

**Known residual:** a SENTENCE-INITIAL bare designator in an un-terminated tail can
still match — "…via Kilo, Quebec. A 737 is on short final." reads the capital A as
taxiway A, because no terminator word precedes it and the case asymmetry only
protects lowercase prose. Same family as the "proceed north then LE" residual below:
closing it needs a guard on what may FOLLOW a single-letter designator, whose failure
mode is the silent dropped leg.

**Hold-shorts are RUNWAY hold-shorts, by SayIntentions' own behaviour.**
SayIntentions never instructs a hold short of a TAXIWAY (owner-confirmed,
2026-08-03), so the mask and captures deliberately bind the hold/cross prefixes
to runway tokens only, and a taxiway name after "hold short of" would today be
read as a route leg. That is acceptable while the phrase cannot occur on the
wire; if SI ever adds taxiway hold-shorts this is the first thing to revisit —
the fix belongs in the shared `HoldPrefix`/`RunwayList` consts (mask the span,
report "could not set hold short of taxiway …"), never in a second copy of the
phrasing. The fill writes only Hold short of RUNWAY steps (`BuildImportedSteps`
matches the airport's runway list alone), so parsing alone would not be enough: a
taxiway hold short would need its own branch there too. The step list itself takes a
Hold short of taxiway step anywhere, so nothing else in the window stands in the way.
The fill never writes a Cross step, even when the clearance says "cross": a crossing
is cleared only by a Cross step the pilot entered or by Continue ([CLR-1]). Nor does it
write a Left onto or Right onto step: every taxiway it adds is a Via step, as PR
#355's import set every Turn list back to Automatic.

### Taxiway matching case asymmetry

`BuildTaxiwayPattern` emits `(?:A|(?i:ALPHA))` per character: the literal designator
matches **case-sensitively** (uppercase only) while the NATO word does not. That
asymmetry is the only thing stopping the English article "a" being read as taxiway A,
and the preposition "at" as taxiway AT. Callers must never pass
`RegexOptions.IgnoreCase` to this pattern.

Overlapping candidates resolve longest-first, so "Alpha-Tango" reads as `AT` rather
than `A` followed by `T`.

Each taxiway's pattern is compiled once and cached (`TaxiwayPatterns`, keyed on the
normalized name) rather than rebuilt on every scan — `ScanTaxiways` runs one pattern
per known taxiway per keypress, upwards of a hundred at a large airport, past what the
static `Regex.Matches` cache holds.

**Digits carry spoken forms too**, exactly like letters. Without them "Bravo Four"
decayed to taxiway B — a real taxiway at most airports, so the wrong route was delivered
with full confidence and never reported as missing. Affects every airport with
alphanumeric taxiways (KJFK, EGLL…).

**A single letter can arrive as its compass word.** Palma Ground, live: *"Taxi to holding
point runway 24R via LE, E, North, H2."* LEPA's navdata calls that taxiway `N` — and
SayIntentions rendered the bare letter as the plain English word, not the NATO
"November". It cost the route a leg twice over: the pattern stopped at the trailing
"orth", and the phonetic-only unresolved scan had no branch for it either, so the pilot
heard a three-taxiway route with nothing to say a leg had gone missing. The taxi router
caught it downstream — *"No intersection between 'E' and 'H2'"* — which is not the
import's job.

`NORTH`/`SOUTH`/`EAST`/`WEST`/`CENTER`/`CENTRE` are therefore spoken forms of N/S/E/W/C,
merged into the same table `ALPHA` comes from by `SpokenForms`, so the match and the
report pick them up from one place and cannot diverge. They compose with everything else
unchanged: longest-match-first still prefers a hypothetical `NE` over `N`, and the digit
words still bind — "North One" → `N1`, and at an airport with `N` but no `N2`, "North Two"
is reported as `N2` rather than quietly resolved to `N`.

#### The one thing a compass word costs

Nobody writes "alpha" in prose. People write "north" constantly, and it can sit after
`via`: *"taxi north on Bravo"*, *"to the north side"*, *"to runway 24 Center"*. Both
failure modes are real and they are mirror images — where the airport HAS the letter,
prose silently adds a leg ATC never cleared; where it does not, prose is announced as
"could not apply North", and a false report teaches the pilot to distrust the whole
announcement. `IsDirectionProse` is the price, and it is applied to BOTH scans from one
helper, or the announcement contradicts itself from one airport to the next.

A compass word is a direction rather than a taxiway when:

- **a direction phrase leads into it** — `the` ("to the north end"; a taxiway is never
  given an article, ATC says "via Alpha" and never "via the Alpha"), or a runway number
  ("to runway 24 Center" — hold-short and crossing runways are already blanked by the
  mask, a destination runway named after `via` is not); or
- **the very next word is English** rather than the next designator in the list. A comma,
  a full stop, the end of the route, `and`/`then`, or another taxiway all leave it a
  taxiway. "Immediately" means within three separators, so a blanked-out hold-short span
  reads as "nothing follows" — which is what it is — instead of reaching across it for the
  first word on the far side and dropping the last taxiway of the clearance.

That the lowercase prose after a direction can be tested against the designator list at
all is the case asymmetry paying off again: "north apron" cannot see taxiway `A` in
"apron", because the literal branch is uppercase-only.

**Capitalization is deliberately not the signal.** SayIntentions' text is generated, and
"North" being capitalized in one live clearance is not a contract.

**Known residual:** *"proceed north then LE"* still reads `north` as taxiway `N`, because
`then` is exactly what joins two taxiways in a list ("LE, North and H2") and the guard
cannot tell the two apart. It is ambiguous to a human reader too, no live capture contains
prose after `via` at all, and the router's own sanity check catches the resulting route.
Closing it needs a whitelist of what may PRECEDE a compass word, whose failure mode is the
silent dropped leg this change exists to remove.

Case folding is CULTURE-INVARIANT everywhere: every IgnoreCase regex in the
integration carries `RegexOptions.CultureInvariant`, because under tr-TR the
pattern letter I folds to dotless ı and `\b(?:TAXI|VIA)\b` stops matching
"taxi" — which killed the entire import for Turkish-locale users.
`SayIntentionsCultureTests` runs the load-bearing paths under tr-TR.

### Reporting what did not survive

Three things can go missing between the clearance and the route. All three are spoken.

| Lost | Detected by | Reported as |
| --- | --- | --- |
| A taxiway this airport does not have | `ScanTaxiways` → `Unresolved` | `Could not apply …` *(clearance-sourced routes only — see below)* |
| A taxiway the dialog could not seat | `ApplyExternalRoute` → `SkippedTaxiways` | `Could not apply …` |
| A hold-short that became no step (no taxiway the airport has before it, or a runway it lacks) | `ApplyExternalRoute` → `BuildImportedSteps` → `SkippedHoldShortRunways` | `Could not set hold short of runway …` |

The first row could not exist before: `ParseTaxiways` returns only names the graph
knows, so a taxiway the airport lacked evaporated between the clearance and the
announcement. `ScanTaxiways` returns `(Resolved, Unresolved)` and `ParseTaxiways` is now
a thin wrapper over its `Resolved` half — the old signature has callers and tests, and
keeps working. The two "could not apply" sources share one spoken line: the pilot needs
the same thing from both, the name of the leg the route is not taking.

**Unknown-taxiway detection is PHONETIC-ONLY, deliberately.** A token counts as missing
when it is a whole NATO word, optionally with a digit ("Kilo", "Bravo Four"), that
overlaps none of the names that did resolve. Bare designators are **not** scanned:
matching uppercase letters in prose false-positives on ordinary abbreviations, and a
wrong "could not apply K" teaches the pilot to distrust the whole announcement. A miss is
the better failure here, so a clearance written with bare designators can still lose one
quietly at this layer.

There IS now a structured second source that can catch such a loss, but it catches it by
**restoring the leg rather than reporting it**: the published ground track carries the
pavement the parse could not name, and when the parse's surviving legs still run through
that track in order the route is taken from the track instead — see
[The route comes from the ground track, when it agrees with the clearance](#the-route-comes-from-the-ground-track-when-it-agrees-with-the-clearance).
That is the live LEPA "North" case, recovered. It is a recovery and not a safety net:
where the track is absent, disagrees, or is rejected as too long to be a description of
the cleared route, this scan is once again all there is, and a bare-designator loss is
still quiet.

The report itself is **dropped entirely on a ground-track route**, because there it
describes nothing: every name in that sequence came from the airport's own graph, so
announcing "Could not apply North" over a route that does include `N` teaches exactly the
distrust the phonetic-only rule exists to prevent. The other half of the line — a taxiway
the dialog could not seat — is spoken on both paths.

**That exception has a cost, and it is accepted rather than overlooked.** On a ground-track
route a taxiway the clearance genuinely named that this airport genuinely does not have is
now never spoken — the only record is `notAtAirport=[…]` in `sayintentions.log`. It is the
better of the two failures (a false "could not apply" over a leg the route IS taking
poisons every later announcement, while this one loses a line about a taxiway that could
never have been applied anyway), but it means the general rule "nothing from the clearance
is dropped in silence" has exactly one hole in it. Do not close it by restoring the line,
and do not remove that log field — it is what makes the hole diagnosable.

The word list has since gained the five compass words, which ARE ordinary English — the
one widening this rule ever took, and bounded the same way: a closed list of whole words,
no bare designators. What English costs is paid by `IsDirectionProse`, not by loosening
the pattern.

Two guards keep the report quiet when it should be, and both are load-bearing:

- **A phonetic word overlapping a resolved name is skipped.** Both words of
  "Alpha-Tango" sit inside the `AT` that already matched, and an airport can have AT
  without having A or T — without this, a perfectly resolved route reports two missing
  taxiways.
- **A token whose designator IS a known taxiway is skipped.** `BuildTaxiwayPattern` has
  no phonetic branch for a name containing a space, so "Bravo Four" cannot match a graph
  that spells it `B 4`. That is a matching gap, not a missing taxiway.

### Hold-shorts belong to their own taxiway

A clearance carries several ("via Alpha, hold short of 15, Bravo, hold short of 04,
Charlie") and each belongs to the taxiway it **follows**. Pinning them all to the last
taxiway of the clearance put the stop at the wrong crossing, and only the first survived
at all.

`ParseClearanceTaxiPlan` cuts the clearance at the spans the parser masks — hold-shorts
AND crossings — and resolves each piece on its own, so where each hold-short falls in
the sequence survives. Cutting on the parser's own mask is what keeps a second copy of
the hold-short phrasing out of `MainForm.SayIntentions.cs`; two copies would drift.

A taxiway repeated across a hold-short is **kept** (the KBOS "N, hold short 15R, N"
pattern): each mention becomes its own Via step, and a hold-short given after the second
belongs after that one, so collapsing the repeat would put it at the wrong crossing. A
repeat across a plain crossing still collapses.

`MapHoldShortsToTaxiways` then turns each hold-short's taxiway NAME into a position in
the sequence being applied. Repeats are consumed in order; a hold-short the clearance gave
after the SAME mention as the one before it ("hold short of runways 4L and 4R", or two
spans with no taxiway between) carries `ClearanceHoldShort.SameMentionAsPrevious` and takes
that one's position. A name the sequence does not carry maps to `-1` and gets reported,
never hung on whatever Via step happens to be last — the case a clearance produces by
naming a hold-short before it names any taxiway.

The form writes the steps (`TaxiAssistForm.BuildImportedSteps`, silently, `AppendStep(speak:
false)`): a Via step per taxiway the airport's graph knows, and after it a Hold short of
runway step for each hold-short mapped to it, in the order given, as many as the clearance
gave (until the step list of 2026-11 the form carried one hold-short per row, and a second
on the same row was reported as unset). It never writes a Cross step or a turn word.

### Reading `taxi_path`: coordinates only, never names

`SayIntentionsService.ReadTaxiPathPoints` reads `current_flight.taxi_path` into
`SayIntentionsFlightContext.TaxiPathPoints` — but ONLY `point.lat`/`point.lon` from
each entry. No `taxiway`, `name`, `label` or `id` member is ever read. An entry missing
either coordinate is skipped outright rather than defaulted to `(0, 0)`, which would
snap to nothing useful at best and to some other airport's pavement at worst
(`MalformedTaxiPathEntriesAreSkippedNotZeroed` pins the skip;
`TheTaxiPathIsReadAsCoordinatesOnly` pins the coordinates themselves).

That boundary is narrower than it looks, and it is deliberate. An earlier version of
this integration had a reader that turned `taxi_path` into a taxiway sequence by
reading an object's `taxiway`, `name`, `label` **or `id`** member, plus a
`MatchKnownTaxiways` branch that preferred that sequence over the spoken clearance.
Both were deleted in 2026-07 rather than left dormant: they had been written against a
guessed schema, the live capture showed the field is geometry with no name anywhere in
it, and `id` — one of the four members the old reader accepted — is precisely what a
geometry array is most likely to grow next. Had SayIntentions added one, ~200 point ids
would have become "taxiway names" on their own, the dormant branch would have armed
itself, the route would have silently stopped coming from the clearance, and the pilot
would have heard a shortest-path route plus "Could not apply" followed by two hundred
numbers — with nothing in the announcement to reveal that the switch had even happened.
So the boundary is enforced at the reader itself, coordinates in and nothing else, no
matter what a future capture appears to add: see the doc comment on
`ReadTaxiPathPoints` and the invariant [SI-9] in [invariants/sayintentions-import.md](invariants/sayintentions-import.md) for
the same rule stated at the code site.

Turning those coordinates into a route is a separate concern:
`SayIntentionsTaxiPathSnapper.Snap` snaps each point to the nearest edge of the
airport's own named taxiway graph — never to anything SI publishes as a name. When
`taxi_route` names no taxiway, or none of its names can be used, the import uses that
sequence whenever it agrees with the clearance. How it is snapped, and what "agrees" means, is
[the next section](#the-route-comes-from-the-ground-track-when-it-agrees-with-the-clearance).
SI does publish names, but in a different field: `taxi_route`, a plain text list read by
`SayIntentionsTaxiRouteParser`. Those names are matched against the graph before any of
them becomes a step ([SITR-4] in
[invariants/sayintentions-taxi-route.md](invariants/sayintentions-taxi-route.md)). The
rule above is about `taxi_path` only.

`flight_details.timestamp` is read alongside it, into `TaxiPathStampUtc`, purely as
diagnostic data — it goes in the log line and nothing branches on it. See
[Why a timestamp cannot be the trust signal](#why-a-timestamp-cannot-be-the-trust-signal)
for why. The parse is still worth describing because it is a shape trap: the value is a
raw Unix epoch in **seconds**, fractional — e.g. `1785357161.40969` →
`2026-07-29T20:32:41.409Z` — NOT the ISO-ish `stamp_zulu` date-string shape used for
transmissions elsewhere in this same file (see `ParseZuluStamp`); confirmed against ten
real wire captures (LSZH and EGLL, 2026-07-29/30). A value that is not a plausible
epoch-seconds instant — zero, negative, or large enough to overflow `DateTime` outright,
which is exactly what a future migration to millisecond or microsecond epochs would
publish — is treated the same as an absent field: `TaxiPathStampUtc` falls back to the
flight.json file's own last-write time, a later answer than SI's own but still an honest
one, rather than an unhandled exception on the pilot's Ctrl+S/Ctrl+Shift+S/Ctrl+Shift+Y
hotkeys (an unguarded conversion of a live millisecond-shape value took down all three
at once before this range check existed).

### The route comes from the ground track, when it agrees with the clearance

This section is the **fallback path**: it runs only when `taxi_route` names no taxiway,
or none of its names can be used (see [Where the taxiway sequence comes from](#where-the-taxiway-sequence-comes-from)).

On that path the imported taxiway sequence is derived from SayIntentions' published
`taxi_path` geometry, snapped to the airport's own taxiway graph, **whenever that track
agrees with the spoken clearance**. Otherwise the clearance wins and the disagreement is
announced. The clearance owns the hold-shorts, and the destination unless `taxi_route` ends
in a runway; geometry carries neither.

This exists because deriving the route from the **phrasing** keeps failing on naming
variance, and failing silently. Palma Ground, live: *"Taxi to holding point runway 24R
via LE, E, North, H2."* LEPA's navdata calls that taxiway `N`; SayIntentions rendered the
bare letter as the plain English word; the leg was dropped and the pilot was handed a
three-taxiway route with nothing to say a fourth had gone missing (see
[Taxiway matching case asymmetry](#taxiway-matching-case-asymmetry) for the pattern-side
half of that fix). Geometry has none of that problem: every name it can produce is a name
the router already knows, because it comes out of the router's own graph.

#### The measurement

Four live captures, and the whole design falls out of them.

**LSZH, 2026-07-29.** Zurich Ground, 20:33:42Z: *"Taxi to Gate E52 via E4, E, C."* The
`taxi_path` published 9 s later snaps to exactly `E4, E, C`:

```
run-lengths:  E4x5  Ex7  "Link 6"x1  Ex1  "Link 5"x1  Ex10  Cx11  (unsnapped)x4
keep runs >= 2 points  ->  E4 , E , C        (identical at >= 3)
```

The four unsnapped points are the turn into stand E52, which is apron rather than taxiway
pavement. `Link 5`, `Link 6` and `Inner` are OSM names for connector stubs no controller
ever says; they appear as single points because SI's path clips their corners.

**Junction excursions.** The same corner-clipping produces a worse artifact when the clipped
pavement is a real, named taxiway. Approaching a junction, the crossing taxiway is often at or
inside the 25 m snap tolerance of the one being travelled, so it legitimately wins the
nearest-edge scan for two to four consecutive points and the sequence reads `X, Y, X` — a leg
the aircraft never taxied. Three live imports applied one: KDEN `P8, P, P7, P, EC`, KORD
`A, A17, A, A14`, CYVR `D, D5, D, D9`. Measured against the real navdata behind them, KDEN's
`P7` is the worst case: its centreline stops 21.13 m short of `P`, so it wins on 148 of 154
sampled positions. A run of at most `MaxExcursionRunPoints` (4) sitting between two runs of the
**same** taxiway is therefore dropped. Removing a sandwiched run can never disconnect a
route — `X → Y → X` becomes `X`, and the aircraft still taxis along `X`.

Two caveats on the 97.8 % figure, both worth knowing before reading a log. The buckets run
1 pt 45.1 %, 2 pt 21.4 %, 3 pt 23.2 %, 4 pt 8.2 %, 5 pt 1.4 %, 6+ 0.7 % — but the
**1-point bucket never reaches this filter at all**: `MinRunPoints` removed it a stage
earlier and counted it in `geoDroppedRuns`. This filter covers the 2–4 point buckets,
52.8 %; the two together make 97.8 %. So `geoExcursions=0` does not mean "no junction
clips" — read `geoDroppedRuns` beside it. And the bound is in **samples**, not metres:
4 points span 3 gaps, so ~84 m at the median 28 m spacing and ~52 m at the minimum
17.3 m. If SayIntentions ever changes its resampling step the bound silently stops
firing and the calibration stops applying with it; expressing it in metres is a recorded
follow-up, and needs the 600-junction sweep re-run in the new unit.

**The sandwich has to be contiguous.** The anchor, the filling and the returning anchor
must be neighbours in the run sequence, with nothing removed between them. Stage 3 drops
unsnapped runs and stubs *before* this pass, and without the contiguity requirement those
removals weld two runs together the published track never showed as adjacent: `X`,
[apron], `Y`, [apron], `X` read as a sandwich and `Y` — a taxiway the aircraft genuinely
taxied — was deleted. Worse, it was deleted **silently**: at 2 lost points in 10 the
unsnapped share is 20 %, under the 25 % that earns a spoken warning, so the only trace was
the excursion count in the log. It is the same rule the run-length stage states one level
down (a lost point has to *break* a run rather than be skipped over), which had never been
re-established at the run level. It also keeps the pass consistent with itself: `X, Y, Z,
X` is deliberately not an excursion, so it must not become one merely because `Z` was
short enough for the stub filter to remove.

**Shapes the filter still does not catch.** All of them leave the artifact in the route
rather than deleting a real leg — the safe direction — and all are left alone on purpose,
because every fix for them makes the pass delete *more*, which is the direction that cost
CYVR its cleared `JB` below:

- **A split filling** — `X, Y, [stub], Y, X`. The one-run lookahead sees `Y`, not the
  returning `X`. Plausible at exactly the place it matters, since SayIntentions clips
  connector corners into single points.
- **A nested pair** — `Z, X, Y, X, Z`. One left-to-right pass with no re-examination:
  removing `Y` merges the two `X` runs, but `X` has already been passed.
- **Two spurs at one junction** — `X, Y, Z, X`. Neither run's successor is the anchor.
- **A trimmed anchor** — `TrimToPointsAhead` runs first and cuts at the point nearest the
  aircraft, so a pilot pressing Ctrl+Shift+Y *at* the junction loses the leading `X` and
  the spur becomes the route's **first** leg. Not caused by this filter (the same list
  came out before it existed), but not covered by it either. Pinned by
  `AnExcursionWhoseLeadingAnchorTheTrimRemovedIsNotRecognised`, which also shows the pass
  working correctly one sample earlier.

**The direction of travel is checked first, upstream of all of this.** SayIntentions
publishes a `heading` for every point of `taxi_path`, and the snapper now uses it: among
edges inside the 25 m tolerance it prefers the nearest one whose bearing agrees with that
heading to within 25°, and falls back to the plain nearest when none agrees. At a junction
the crossing pavement is perpendicular to the direction of travel, so the taxiway being
travelled wins even though the crossing one is closer — which is the artifact removed at
source, before any of the shapes above can form.

The fallback is the safety property, not a convenience. Two stricter rules were measured
against the committed captures and rejected. A hard bearing gate — reject any edge that
disagrees — throws away 10 of KDTW's 124 points (8.8 %), and those points sit on `K`, `Q`,
`U9` and `A5`, legs that belong to the route; a rejected point becomes a null, a null
breaks its run, and a broken run can drop a real leg below `MinRunPoints`. Using the
heading only to settle a near tie is safe but useless here: at a real junction the
crossing pavement is not nearly as close, it is *closer* (KDEN's `P7` wins on 148 of 154
sampled offsets), so no ambiguity margin contains it. Bearing-preferred nearest changes 0
of LSZH's 40 per-point picks and 0–1 of KDTW's 124, and moves neither sequence — those two
captures are the regression guard, and they read the published heading exactly as a live
import does.

The sandwich filter stays in place behind it. Retiring it is a separate decision and needs
sim evidence: neither committed capture contains a junction artifact (`geoExcursions=0` on
both), so CI can show the heading rule is harmless on real data and correct on synthetic
junction geometry, but not that it removes the CYVR / KDEN / KORD artifact.

**Why only the sandwich shape.** It is tempting to reject any track that leaves a taxiway and
comes back to it, since that is what a junction clip looks like. Measured against 56 real
imports, that is too blunt: of 17 revisit occurrences, 14 are sandwiches — exactly one run
between the two visits — and all three of the non-sandwiched ones are real. KBOS revisits `E`
because the controller's own clearance does (`P, E, M, K, E`); KBOS `K` and KATL `H` are each
the stand lead-in arriving as the final leg. A blanket rule throws away 7 of the 31
geometry-sourced imports to catch 3 artifacts, and among the 4 it wrongly discards, KMDW loses
`Q` and `Y6` — the pavement to the runway after a clearance that stopped at a hold short.

**Known limitation: the filter can drop a cleared leg.** It is geometric and cannot tell a
junction clip from a cleared taxiway that happens to be brief. At CYVR the track read
`6, JB, 6, J, H, D, D5, D, D9` against a clearance of `JB, J, H, D, D9`. `JB` is cleared, is
sandwiched between two `6` runs, and appears nowhere else, so it is dropped — the agreement
walk then fails, the clearance wins, and you are told the ground track differs from a track
that actually agreed. One import in fifty-six measured.

There is a second cost with the same cause, and it is worth stating separately because it
is not about the route: dropping the filling also merges the two anchor runs into **one
Via step**, and a hold-short follows the Via step of the mention it was given after. A
clearance with two hold-shorts on the same taxiway — the KBOS `N, hold short 15R, N` shape —
has the second one consumed against the second `N` by `MapHoldShortsToTaxiways`'
forward-only scan. Remove that second `N` and the hold-short maps to -1 and is announced as *"Could not set hold short of runway ..."*.
Announced, never silent, and the clearance still owns the destination — but it is a runway
hold-short, so weigh it before widening anything in this filter.

That is left alone deliberately. The failure is in the safe direction: you get the controller's
own route, correctly, plus one caution too many. Protecting a cleared name was implemented and
reverted, because it removes the caution by handing you the geometry route instead — and at
CYVR that route is `6, JB, 6, J, H, D, D9`, which walks you off `6` onto `JB` and back at a
single junction. A spurious turn instruction is worse than a spurious warning. The deeper
reading is that the sandwich `6, JB, 6` may have its artifact on the *anchor* — the second `6`
— rather than on the filling, which no rule here currently models; settling that needs a live
capture at a stand where it reproduces, not another guess.

**EGLL, 2026-07-30.** *"Taxi to Gate 325 via N5E, A, F, G"*, captured 10 s later, snaps to
exactly `N5E, A, F, G` — this time against **navdata**-named edges (EGLL has 5214 of 5706
segments named), so unlike LSZH the result does not rest on the OSM augmentation:

```
run-lengths:  N5Ex6  LINK34x1  Ax15  Fx3  Bx1  Fx21  Gx17   4 of 68 unsnapped
nearest-edge distance:  median 1.53 m,  p90 2.31 m
```

Those two distances close an open question the snapper recorded: the 25 m tolerance had
only ever been measured against OSM centrelines, and a systematic navdata-vs-OSM offset
would have been invisible to that measurement. It is not there. SI's published points sit
essentially **on** the navdata centreline too, so the tolerance is not calibrating a fit —
it is drawing a line between "on pavement" and "on the apron", with two orders of
magnitude of daylight either side.

**LEPA** is the failure the feature exists for, and geometry recovers it: the text parse
gave `LE, E, H2`, the track gives `LE, E, N, H2`, and the parse's three legs run straight
through the track's four. The route delivered is the clearance with its missing leg
restored.

**The stale case.** An LSZH capture taken 1 min BEFORE the clearance, during the landing
rollout, gives `R7, E7, E6, E7, N, E, Inner, E, B, E5, F, C` — twelve legs across the
airfield. That is SayIntentions' *own* plan, a genuinely different route, and it was
sitting in `taxi_path` the whole time. Delivering it would have been confidently wrong,
and with **Start taxi guidance immediately** enabled the aircraft would have started
following it.

So the track has to earn the route.

#### Why a timestamp cannot be the trust signal

The first version of this gated on freshness: use the geometry only when its stamp is at
or after the clearance transmission's. It was built, and it could not do the job.

`flight_details.timestamp` is when SayIntentions **wrote the file**, not when it computed
the path. Three captured pairs carry a **byte-identical** `taxi_path` under stamps
**68 s, 116 s and 252 s apart** — the same geometry, aging, restamped on every write. And
a file write is always later than a transmission already on the frequency. So whenever
both stamps existed the gate passed. It admitted every stale path there is while reading,
in code and in the log, like a safety gate — which is worse than having no test at all.

`taxi_path` also carries no stamp of its own, and nothing else in the file does either.
There is no field on the wire that says when the path was computed. **Do not rebuild
this gate**, on `flight_details.timestamp` or on the file's mtime, and do not reason from
"the stamp is newer, so the path must be" — the counter-example is three byte-identical
arrays.

#### What earns it instead: agreement

`MainForm.ChooseTaxiwaySource(clearance, geometry)` is a pure static — extracted as one
precisely so the decision is testable, since deleting the geometry branch outright used
to leave the entire suite green. In order:

1. **Geometry empty** (no path published, or one that snapped to nothing) → clearance.
   No better than no path at all; the log keeps the counts that say why.
2. **Clearance empty** (no text, or a parse that found nothing) → geometry. The track is
   all there is, and there is nothing for it to contradict — but nothing has *checked* it
   either, so this is the one accepted-geometry case the caller announces:
   *"No cleared taxiways to check it against, so this is SayIntentions' own plan, not
   ATC's."* See [A track nothing checked](#a-track-nothing-checked).
3. **The clearance runs through the geometry in order, gaps allowed** — a subsequence
   walk — **and** the track is at most `2n + 1` legs long for `n` cleared legs →
   **geometry**.
4. Anything else → **clearance**, and *"SayIntentions ground track differs from the
   clearance. Using the clearance."* is spoken.

**The walk, and why gaps are the point.** A real track legitimately names legs the
controller did not: the stand it starts on, the lead-in it ends on, and — the case this
is for — the leg the text parse could not name. What makes it evidence rather than
coincidence is **order**. A set-overlap or "mostly agrees" rule would accept the stale
EGLL track, which shares `F` and `G` with the clearance but reaches them across the far
side of the airfield. The same ordered walk is what rejects that track outright: it
carries `N5W` where the clearance says `N5E`, so it fails on the very first cleared leg.
One character apart is a different taxiway, on the other side of the stand group. Names
are compared through `NormalizeTaxiwayName`, the same way everything else in this import
compares them — spacing and punctuation stripped, case-insensitive, so `"n 5 e"` is
`N5E`.

**The comparison collapses consecutive duplicates; the delivered sequence does not.**
`ParseClearanceTaxiPlan` deliberately keeps a taxiway repeated across a hold-short — the
KBOS pattern, *"via November, hold short of 15R, then November, Kilo"* — because each
mention becomes its own Via step, and collapsing the repeat would move a later stop to the
wrong crossing. The
snapper structurally cannot produce that repeat: it drops unsnapped and too-short runs
**before** collapsing consecutive duplicates, so `[N … N]` arrives as a single `N`.
Walked raw, `[N, N, K]` could never agree with its own track `[N, K]`, and the pilot heard
"the ground track differs from the clearance" about two descriptions of the same pavement
— which also switched the geometry path, and the dropped-leg recovery it exists for, off
for **every clearance of that shape**. So the walk runs against `CollapseConsecutive` and
only the walk does; the raw list still reaches the form, and each November keeps its Via step.
Only *adjacent* repeats collapse, so a genuine later revisit stays a leg the track has to
carry twice.

**The `2n + 1` ratio guard.** The walk's discriminating power scales with how many legs
the clearance has, and a short one runs straight through almost any track touching the
same corner of the airfield. Against the real LSZH pre-clearance publication — twelve
legs — *"via E, C"*, *"via N, E, B"* and even a bare *"via E"* all walk clean through,
and a track that agrees is taken **silently**. So the track additionally has to be short
enough to be a description *of* the cleared route rather than a route of its own: at most
two track legs per cleared leg, plus one. Every real agreement measured runs 1.0–1.33
track legs per cleared leg (LSZH 3:3, EGLL 4:4, the LEPA dropped leg 3:4); every stale
reading runs 2.5–12. The guard
counts the **collapsed** clearance, because a taxiway named twice is one leg of evidence
and constrains the walk exactly as much as one does — it must not buy the track extra
length.

#### A track nothing checked

Rule 2 is not a corner case. `flight.json` carries **no clearance text**, so every import
depends on a live `getCommsHistory` round-trip on a five-second timeout — and before the
pilot has requested taxi there is nothing on the frequency to read at all. What sits in
`taxi_path` then is SayIntentions' **own** pre-clearance plan: the live LSZH capture is
twelve legs across the airfield, published a minute before Zurich Ground said anything.

Taken silently, that announced *"SayIntentions route to Runway 16. Route from
SayIntentions ground track. Via R7, E7, E6, E7, N, E, E, B, E5, F, C…"* — a complete,
confident route no controller had given, with nothing to say the clearance had never been
read. (That quotation is the behaviour as it was. Such a route now also reads *"Via R7,
E7, E6 and 9 more."* — twelve graph names in a row was a recital in its own right; see the
cap above.) Worse, `GetLastTransmissionAsync`'s `Error` was **discarded** at the call site
(`last.Transmission` only), so the timeout, the HTTP failure and the "that was not a taxi
clearance" case all produced the same silence.

The route is still built, because a published track is often the only thing that survives
a slow SAPI and refusing it would substitute a shortest path that is no more ATC's route
and reads *"No taxiways from the clearance matched this airport"* — a line that claims a
clearance was consulted. What changed is that it **says what it is**:
`BuildExternalRouteAnnouncement` takes `clearanceNamedTaxiways` and
`clearanceLookupProblem`, and when the clearance came up empty it speaks the "own plan"
clause (ground-track path only — a shortest path is this app's, not SayIntentions') and
then the reason. A clearance that WAS read adds no words at all.

#### `taxi_path` is transient, and it is trimmed to what is ahead

It is populated during the taxi and empty in the cruise. Nothing here treats it as a
record of what was cleared.

**What it does with the legs already flown is not settled.** Two live captures, and they
disagree:

- **LSZH** went **77 → 40 points** as the aircraft moved — the *remaining* route,
  shrinking behind it.
- **KDTW, 2026-07-31** published **124 points of which 76 — 61 % — were behind the
  aircraft**, the first of them 1,510 m back down the taxiway. That is the route as
  **issued**, with more than half of it already flown.

One capture of each. This section used to state the first as the rule, and a whole safety
argument rested on it: a late press has a shorter track, so it no longer runs through the
clearance, so the walk fails and the clearance wins — "the intended outcome, not a
defect". That reasoning does not survive the second capture. At KDTW the track was long,
it *did* run through the (short) clearance, and it won — delivering A and R, taxiways the
aircraft had left.

So what actually makes a late press safe is a **trim**, not an assumption:
`SayIntentionsTaxiPathSnapper.TrimToPointsAhead` finds the published point nearest the
aircraft and snaps from there on. At KDTW that turns `A, R, K, Q, U9` into `R, K, Q, U9` —
A dropped, and R kept, because the aircraft is standing on R with about 220 m of it still
to run past the crossing. What is behind is decided by where the aircraft is, not by which
leg it started on.

It is **guarded by the same 25 m** the snap uses. If the nearest published point is
farther than that, the aircraft is not on the published track — towed, repositioned, or
the track belongs to somewhere else — and nothing can say which part of it is behind, so
the path passes through untouched. A wrong trim silently deletes legs the pilot was
cleared for; no trim at worst restores the old behaviour. An exact tie breaks toward the
**earlier** point, so a route that doubles back past the aircraft keeps the whole of its
second pass.

Nothing about a trim is announced. A route that starts where the aircraft is standing is
the expected answer, not a warning. `sayintentions.log` records it as `geoTrimmed`, which
with `geoPoints` adds back up to what SayIntentions published.

The trim also feeds the agreement walk, and helpfully: a track cut to the remaining route
is shorter, so it is a *description* of the remaining clearance rather than a route of its
own, which is what the `2n + 1` guard is measuring.

#### The naming source is a real limit

The snapper searches **named** edges only, and named-edge coverage varies hard between
airports (fs2024 navdata): EGLL 91 %, EDDF 87 %, KJFK 77 %, LEPA 63 % — and **LSZH 0 of
1840**. At LSZH every name came from the OSM taxi-data augmentation; without it there is
nothing to snap to and the import degrades to the clearance text.

At a low-coverage field the failure is subtler than a miss. Unnamed pavement is invisible
to the search, so a point genuinely on an unnamed taxiway can be attributed to a *named*
one up to 25 m away. Geometry removes the dependency on SayIntentions' **phrasing**; it
does not remove the dependency on names existing at all.

The snapper never fetches names itself. It takes edges off the already-built `TaxiGraph`
(`TaxiGraph.GetNamedEdges()`, via `TaxiAssistForm.GetLoadedTaxiwayEdges`), which the
augmenting provider has already filled from OSM where navdata left segments unnamed.
Re-fetching would duplicate the augmentation layer and put a network call on a hotkey.
`GetNamedEdges` sorts by a key intrinsic to the edge (`TaxiwayName`, then endpoint
coordinates) rather than by node id, because node ids come from `Build()` processing
order: the snapper breaks a nearest-edge tie with a strict `<`, so an ordering that
depends on how navdata happened to be imported could silently flip which taxiway a blind
pilot is told.

#### Cost

The snap is linear over every named edge for every published point — 20–90 ms on the UI
thread, e.g. a 111-point capture against EGLL's 5,189 named edges is ~576 k distance
evaluations at about 40 ms. That is acceptable because it happens **once**, behind a
hotkey that is already awaiting an HTTP round-trip and an airport load. A spatial index
would be more code for no perceptible gain.

#### Accepted limits

These are decisions with their evidence attached, not open bugs.

- **The `2n + 1` guard is calibrated on ONE stale capture.** Real matches sit at
  1.0–1.33 and stale ones at 2.5–12, so the gap is wide — but a second stale capture
  could move the boundary, and the constant should be revisited against one rather than
  defended on principle.
- **A badly-degraded parse now loses a correct track.** Where the text recovers one leg
  of five, the track legitimately *is* much longer and the guard rejects geometry that
  was right. This is the deliberate direction: falling back to a clearance we know is
  incomplete still names the legs it could not apply, so the pilot is warned, whereas
  accepting a stale track is silent and wrong. Bias toward the clearance. A track
  rejected on length is reported as a disagreement, never dropped quietly.
- **Hold-short anchors cross sources on the geometry path.** They are parsed from the
  clearance and then mapped onto whichever sequence is being applied, so a clearance
  anchor naming a taxiway the track lacks maps to `-1` and is announced as unsettable
  rather than hung after the wrong Via step (see
  [Hold-shorts belong to their own taxiway](#hold-shorts-belong-to-their-own-taxiway)).
  A mid-taxi import whose shortened track begins after an already-crossed hold-short will
  report it that way — which is correct, and audible.
- **Both leg lists are capped at three names plus a count, on the geometry path only.**
  That is the unapplied legs *and* the "Via …" line naming the route being taken: those
  names come from the graph rather than from the controller, ten unfamiliar syllables in a
  row is a recital rather than information, and the real LSZH pre-clearance track is twelve
  legs long — so the "Via" line had exactly the same problem the skipped list did. A
  clearance route's lists are never capped: every name there is a word the pilot heard.
  Nothing is lost outright either way — the dialog's route-summary box and
  `sayintentions.log` carry the full sequence.

### Gate names

`ParseDestinationGate`'s capture admits a **hyphen** as well as a space, so "gate A-9"
reaches stand A9. Normalizing `A-9` → `A9` afterwards was not enough while the capture
itself stopped at the bare letter: that routed the pilot to stand "A" — or, with no such
stand, fell through to the departure RUNWAY as the destination.

`NormalizeParkingName` strips a descriptor tail only when the dash is **spaced**
("A9 - Terminal 1"). A bare hyphen is part of the stand name.

**A leading zero is padding, not identity.** EDDB taxi-in, live, 2026-07-30:
SayIntentions assigned `"Gate B06"`, while the navdata this app routes on stores that
stand as `parking` `name='GB'`, `number=6` — `LittleNavMapProvider` maps the MSFS gate
code `GB` to `B`, and `TaxiGraph.FormatParkingDisplayName` renders the pair as "B 6".
Normalized, the two sides read `B06` and `B6`; `MatchDestinationLabel` compares them for
exact equality, so the assigned gate could never match. Destination resolution then ran
its whole chain — clearance runway, clearance gate, assigned gate, departure runway —
and took the last candidate it has, the ARRIVAL RUNWAY: a just-landed aircraft was
routed at 24L, along exactly the M3, B and V2 the controller had given for the gate. The
taxiway half of that import was perfect, geometry and clearance agreeing exactly. Only
the destination was wrong, which is the dangerous shape — everything else sounded right.

The near-miss is why this is a rule and not just a fix. The RUNWAY half of the same
comparison already tolerated exactly this: `CleanRunway` pads to two digits, so a
clearance's "05L" meets navdata's "5L" without anyone having to think about it. Only the
gate half did not.

`NormalizeParkingName` therefore ends by stripping leading zeros within a digit run,
`(?<![0-9])0+(?=[0-9])`, applied last — after the non-alphanumeric strip, so it sees the
digits the comparison will actually use. **Both guards are load-bearing.** The lookbehind
confines the run to the START of a digit group; without it "100" loses its middle zero and
reads as stand 10. The lookahead requires a digit to survive, so a lone "0" and any
trailing zero stay. And `B10` must never collapse to `B1` — that is this same wrong-stand
failure pointed the other way, and the more insidious one, because the route it produces
leads to a real stand the pilot has no reason to doubt.

`ParkingNamesNormalize` and `OnlyLeadingZerosAreStrippedFromAStandNumber` pin the
normalization; `Gate_destination_matches_across_a_zero_padded_stand_number` pins the match
against EDDB's own B-pier labels, including that asking for `B1` finds nothing rather than
`B 10`.

#### When the scenery does not name the stand the way SayIntentions does

Zero padding was one spelling difference. Sceneries have others — a MARS suffix the
navdata carries and nobody says, a stand the online data letters differently, a name this
scenery simply does not have — and every one of them lands in the same place: the name
matches nothing, and (before the known-arrival fork below) destination resolution ran its
whole chain to the last candidate it had, the **arrival runway**. The taxiway half of the
import is meanwhile perfect, which is what makes it dangerous — everything else sounds
right.

#### On a known arrival, no runway is ever a destination candidate

`BuildSayIntentionsDestinationCandidates` (MainForm.SayIntentions.cs) forks the candidate
list. On a **known arrival** — the airport being routed at IS `flight_destination` AND an
assigned gate exists (from `assigned_gate` or the getParking fallback) — the list carries
GATE candidates only: the clearance's own gate first (the controller's word outranks the
record), then the assigned gate with its published coordinate. No clearance-runway
candidate, no departure-runway or arrival-runway fallback. ATC does not taxi an arriving
aircraft to a runway, and both runway routes out of the old list produced exactly that
failure live (KSTL "Gate A2" → Runway 12R 2026-08-15, KLAX "American Eagle Terminal Gate
52A" → Runway 24R 2026-08-19, two presses each): the clearance-runway candidate ran FIRST,
so an arrival clearance naming the landing runway outside a masked hold-short/cross span
("runway 24R, exit right at C4, taxi to the gate via …") won before any gate was
consulted; and when the gate could not seat at all — KSTL labels its A-concourse "GA 2",
the iniBuilds KLAX has no 52A anywhere (navdata GZ 52B–H, GSX Z 52B–H) — the chain fell
through to the flight-plan arrival runway.

When neither gate candidate seats on a known arrival, the import **fails loudly** —
`ComposeUnresolvedArrivalGateMessage` names the gate ATC said as well as the assigned one
when the two differ (compared normalized, so one stand spelled two ways is not read as
two gates) and sends the pilot to the form's own gate search, which matches aliases and
partial text this resolver cannot. Never restore a runway fallback to "help" this case:
an honest abort is actionable, a plausible runway is the hazard this fork exists to
remove.

Everywhere else — departures (at the departure airport `flight_destination` differs), and
an arrival where SayIntentions has not yet published the gate — the pre-existing order
stands: clearance runway, clearance gate, departure runway, arrival runway.

**A departure on which the last landing's record still stands** (a turnaround before the
next SI flight is filed, or a round-robin plan whose `flight_destination` equals the
departure airport) is the one exception. Until 2026-12-27 it was an accepted residual, to
be revisited only against a live capture. The capture: OTHH, an aircraft pushed back from
C8, `flight_destination` OTHH and `assigned_gate` "Gate B9" left from the landing before.
Ground said "Taxi to holding point runway 34L via W1, J, L." and `taxi_route` read
"W1, J, L, RWY34L"; the import seated gate B9 and led 5.6 km round the airport to it. The
failure was not loud as this section used to claim, because the old gate exists at the
airport and so seats.

`BuildSayIntentionsDestinationCandidates` now offers that runway, and nothing else, when
two signs agree: the controller SENDS the aircraft to it ("taxi to runway X", "taxi to
holding point L, runway X", either of them after the taxiways as well, or the usual wording in
the United States, "runway X, taxi via": `SayIntentionsClearanceParser.ParseTaxiToRunway`;
never "taxi to hold short of runway X", nor a runway it is told to cross or leave) and names no
gate, and `taxi_route` ends at the same runway. Neither sign is enough alone. A landing
runway named in passing ("runway 24R, exit right at C4, taxi to the gate via …") is not
"taxi to", and a hold short or a crossing on the way in leaves `taxi_route` ending at a
taxiway. If that runway cannot be seated either, the import stops as any other does.
Without `taxi_route` the gate still wins: the transcript alone was the source of the two
failures above. It also wins where `taxi_route` names a taxiway after the departure runway
(KMCO, "…, H, RWY35L, H10"): such a route reads the same as one that crosses the runway. The
old gate is then named in the route's announcement, and the pilot picks the runway in the
window. Not measured: a clearance after landing whose limit is a runway on the way ("taxi to
holding point runway X"); its `taxi_route` should go on to the gate, and then the gate wins.
Nor a landing back at the same airport within 30 minutes, before Ground has spoken: the
departure clearance can still be the newest one, but at LEIB `taxi_route` was replaced at
touchdown, and then it no longer ends at that runway.

A gate candidate is resolved in **three steps** — its name, then this scenery's own other
names for it, then the coordinate SayIntentions published beside the name. Each is weaker
evidence than the one above, so each runs only where the one above found nothing, on that
same candidate.

**The name can match more than one stand, and then the published position chooses.**
`NormalizeParkingName` keeps only what follows the kind word, so a terminal "Gate 7" and a
general aviation ramp's "Spot 7" are one name, and a scenery can carry both.
`MatchDestinationLabels` collects every match and `ChooseNameMatch` seats the one nearest
the position published for that name (`SayIntentionsGatePositionMatcher.NearestNamesake`,
with no radius test: the name has already said which stands are meant). `PublishedPositionFor`
gives the controller's gate ("7") the coordinate published beside the assigned gate
("Terminal 1 Gate 7") when the two are one stand spelled two ways, and never when the
controller named another gate. A single match is seated wherever the point is, since the
name outranks the position. With no published position the first listed stand still
stands. `destProbe` records which happened, for example
`gate'7'=name(nearest of 2 to the published position)`. KMEM arrival, live, 2026-12-04: the
list, sorted by taxi distance from the aircraft, held the ramp's "Spot 7" ahead of the
terminal's Gate 7, and the first match sent a 737 4 km along the cleared C, J, T, N to the
general aviation ramp, 1,288 m from the assigned gate, while the published point lay 30 m
from the right stand ([SI-32]).

**Step two is the scenery's own alias.** Online data (OSM / apt.dat) routinely labels a
stand differently from the navdata, `GateAliasResolver` already collects those as
`ParkingSpot.Aliases` — number-matched, letter-agreeing — and the dialog's gate search box
already finds a stand by typing the name ATC used. KDTW taxi-in, live, 2026-07-31: *"Taxi
to South Terminal Gate A24 via Alpha-5, Alpha, Romeo, hold short of runway 4R"*, with
`assigned_gate` `"South Terminal Gate A24"`. The scenery calls that stand **A24A**
(`parking` `name='GA'`, `number=24`, `suffix='A'`). OSM calls it A24, the alias was
present, the search box found it — and the import could not, because the combo carries
`ParkingSpot.ToString()`, `A 24A - Gate Medium, also A24 (online)`, and
`NormalizeParkingName` deletes everything from the first **spaced dash** onward, which
every `Describe()` branch puts ahead of the alias (`" - {type}"`). The alias was invisible
to the one matcher that needed it, the assigned gate never resolved, and destination
resolution ran to the arrival runway: 04L, along exactly the A5, A and R the controller
had given for the gate, with the taxiway half of the import perfect.

`MatchDestinationAlias` compares the identifier against `NormalizeParkingName` of each
alias — exact and normalized, so a full label meets a bare alias and zero-padding is still
a spelling, and **never a substring**: a one- or two-character stand id `Contains`-matches
almost any entry the combo offers, "A2" included, and the "(None - calculate shortest
path)" sentinel with it.

**Step three is the published coordinate.** `current_flight` publishes `assigned_gate_lat`
/ `assigned_gate_lon` beside the name, as JSON **strings**, so there is a way to ask the
same question with no language in it. It sits last because it is a guess at which pavement
an unrecognized name must have meant, where an alias is still the same stand under another
label. It is attached to the **assigned gate** alone, behind the same `flight_destination`
check the name sits behind: an arrival stand's coordinate is as wrong at the departure
airport as its name is, and unlike the name it would always find *something* there.

Both fallbacks read `_destinationSpotMap`, which holds gate entries only while gate mode
is the selected destination type — a runway candidate probed in between repopulates it
with runway entries — so `SelectDestinationType(false)` is made once for the pair, ahead
of either.

**All three steps see only what the gate list LISTED, so every browsing filter on that
list has to come off before the probe.** `PopulateDestinations` drops a filtered-out spot
before its label reaches the combo, `_destinationSpotMap` and `_destinationThresholdMap`
alike, so a hidden stand does not merely fail the name step — the alias and the coordinate
have nothing to match against either, and the three "weaker evidence" steps all go blind
together. There are three such filters and `TryResolveExternalDestination` neutralises all
three: the **gate search box** (blanked — a search left over from a manual lookup reads
exactly like "this airport has no such gate"), the **occupied-stands filter**
(`_suppressOccupiedFilter` — an assigned stand with AI parked on it is still the assigned
stand; the occupancy warning still reaches the pilot at Calculate via `OccupiedGateWarning`),
and the **wingspan "show fitting only" filter** (`_suppressFitFilter`).

The wingspan one is the strongest case of the three, because its data is the least
trustworthy thing in the comparison. `ParkingSpot.FitsAircraft` reads a navdata parking
**radius** or a GSX **max wing span**, both authored by the scenery, and both are
frequently wrong — a stand that really does take the airframe is routinely marked too
small. The box is ticked by **default** whenever wingspan data exists, so this was the
normal configuration, not an edge case: a SayIntentions clearance to a gate simply could
not seat it, and on a known arrival that is the loud `ComposeUnresolvedArrivalGateMessage`
abort — *"this scenery has no stand under that label"* — for a stand the scenery has and
the aircraft fits. A controller naming the stand outranks a scenery number saying it will
not fit: the pilot was **told** to go there. `TaxiAssistForm.ShouldApplyFitFilter` carries
the rule so it is pinned by test rather than by a condition inline in a 200-line method.

Both suppressions are **latched on a successful seat**, not restored — `PopulateDestinations`
runs again on the Calculate-path and show-path gate-source refreshes, and a rebuild that
dropped the seated stand would clear the selection and abort the very import that seated
it ("Gate list updated from GSX. Please choose the destination again."). They are cleared
when the pilot toggles that checkbox themselves (their own assertion outranks the latch)
and on every airport load. On a **failed** probe both are restored and the list rebuilt
under them, like everything else in `TryResolveExternalDestination`: probing leaves no mark.

**The coordinate test is the stand's own radius, doubled.** Not a number of metres, and no
longer plain containment. A radius multiple is what keeps it self-scaling with nothing to
tune: a Gate Extra states ~50 m of scale, a medium gate ~21 m, a packed GA spot a few
metres, and any single constant is either too tight for the first or too loose for the
last. The factor exists because the published point is the **nose-stop**, whose offset
scales with the parked aircraft rather than with whatever radius the navdata recorded, so
how much of the radius it eats is not a property of the stand at all.

| capture | stand | point sits | its radius | runner-up | contained? |
| --- | --- | --- | --- | --- | --- |
| EDDB 2026-07-30 | GB 6 | 18.9 m out | 21.6 m (71 ft) | 47.5 m | yes |
| KDTW 2026-07-31 | GA 24A | 30.1 m out | 22.9 m (75 ft) | 75.0 m | **no** |

Containment was calibrated on the first of those, the only capture there was, and the
second disproved it — on a gate whose name had also failed, so it fell through to the
arrival runway exactly as before. What both captures agree on is the **margin**: the right
stand is nearest by roughly 2.5×. So the radius decides who is admissible and centre
distance picks the winner among them, and `NoseStopRadiusFactor = 2.0` admits both correct
stands and neither runner-up (21.6 × 2 = 43.2 < 47.5; 22.9 × 2 = 45.8 < 75.0).

**"Exactly one of 139 spots" is no longer the property being relied on** —
nearest-among-admissible is. Doubled, EDDB's wide GB 7A (65.1 m out, 50 m radius) is
admissible too and loses on centre distance instead; overlapping tolerances are ordinary
on a pier of wide stands. **Two** real arrivals is all the factor is calibrated on, and it
is the number to re-check the first time a third disagrees — a stand that should seat and
does not, or a neighbour that wins. The 150 m ceiling beside it is still a sanity backstop
against a whole apron recorded as one stand, the same role `GateAliasResolver`'s 150 m
plays, and not the discriminator.

**The published point is the nose-stop, not the stand datum.** At EDDB it sat 18.9 m from
the navdata spot centre on bearing 68.6° against a stand heading of 68.8° — straight out
along the stand's own axis, the same distinction [gsx.md](gsx.md) records for GSX stop
positions. It is *expected* to sit off-centre, at KDTW by more than the whole radius, so a
"near the centre" test would reject the stand the aircraft is parked on.

**Radius units are per source and must be converted before the comparison.** A navdata
spot's radius is FEET, a GSX-sourced one's is METRES — the mix-up `ParkingSpot.FitsAircraft`
already records, where it "filtered almost everything out". Read raw, EDDB's 71 becomes
71 m and the 47.5 m runner-up the doubled radius is there to exclude is admitted along
with everything else; on a pier where the inflated neighbour is the nearer of the two, it
wins outright.

`SayIntentionsGatePositionMatcher` is the pure half and takes metres only, so the unit can
never be in doubt where the comparison happens; `TaxiAssistForm.MatchGateByPosition`
converts by source and is the only caller. A tie resolves to the earlier candidate — two
spots at one centre are nearly always one piece of pavement listed twice under variant
names (`C16` beside `C16S`), so either label taxis you to the same place, and what would
actually hurt is the answer changing between keypresses. `(0, 0)` is rejected at the
reader: it is a real coordinate to a distance test and exactly what an unset pair looks
like once two absent numbers are read as zero.

### An import owns the whole route

`ApplyExternalRoute` calls `ResetRouteShapingControls` first. `OnDestTypeChanged` only
clears the runway-only controls when the destination TYPE changes, so a runway route
imported over a hand-built runway route otherwise keeps the old runway entry (an
intersection or a holding point) and CAT III hold — a different lineup point, with nothing
in the announcement to reveal it. The reset puts the Runway entry list back on Full length
(`SelectFullLengthRunwayEntry`) and unticks the CAT III box, silently. `chkFitFilter` is
deliberately exempt: it describes the aircraft's wingspan rather than the route, and forcing
it either way could hide the very gate the clearance names.

The step list goes with them ([SI-26]): `ResetRouteShapingControls` empties it, silently,
before the fill writes its own steps, so a hand-entered "Cross runway 22R" can never clear
a runway the controller did not clear on this clearance, a "Left onto C" can never turn the
imported route, and a leftover "Hold short of" adds no stop. Emptying it also leaves the
list holding no calculated leg, so a leg end queued before the fill never empties the
steps the fill wrote.

**A FAILED import owns nothing, and that needs its own restore.**
`TryResolveExternalDestination` documents "probing leaves no mark", but probing a *gate*
candidate sets `cmbDestType`, and `OnDestTypeChanged` puts the Runway entry list back on Full
length and unticks `chkCatIiiHold` on the way out of runway mode. Putting the *type* back
re-shows both, reset. So the mirror image of the bug above: a pilot hand-builds "Runway 27L,
intersection departure at T4, CAT III hold", presses Ctrl+Shift+Y, the clearance names a
gate this airport does not have, everything fails, and they hear *"SayIntentions route
unavailable. No usable assigned runway or gate found."* — "nothing happened" — while their
intersection departure and LVP hold are gone, and the next Calculate lines them up at the
full-length threshold holding at the CAT I line. `RestoreDestinationState` therefore
restores the runway entry and the CAT III box as well as the type, search and destination,
in that order (the Runway entry list is rebuilt against whichever runway is selected, so the
destination has to be back first).

The runway entry restore (`RestoreRunwayEntryState`) sets the choice DIRECTLY on the rebuilt
list, never through the refill that keeps a choice (`PopulateRunwayEntries(keepSelection:
true)`), which says *"B3 is no longer offered. Full length departure."* when the choice is
gone: nothing belongs in a silent restore — the pilot performed no action. It rebuilds the
list at Full length, then `RestoredRunwayEntryIndex` picks the entry that was chosen
(`RunwayEntryList.IndexToKeep`: same kind, name and hold kind, its runway remaining within
300 m), Full length when it is no longer offered, or `-1` for an empty list. Since stage 4 of
the Taxi UI Redesign (2026-11) this keeps a picked holding point too, which the old restore,
built for the "Intersection departure" box alone, lost; and a gone intersection now falls to
Full length, where the old restore picked the first intersection still offered.

**Apply atomically.** Everything that can throw — reading the graph's named edges,
snapping the ground track, showing the form — now runs *before* the destination probe, so
`TryResolveExternalDestination` and `ApplyExternalRoute` are adjacent statements. The probe
mutates the form on success and only restores on failure, so a throw between the two left
the form holding SayIntentions' destination on top of the pilot's leftover steps,
announced as nothing more than *"SayIntentions taxi route failed."*

### One import at a time, one airport load at a time

The import awaits repeatedly on the UI thread — up to 5 s of comms history, 1.5 s for a
fresh position, up to 8 s of taxiway-name prefetch, then a graph build — which is long
enough for a pilot who has heard nothing to press Ctrl+Shift+Y again. Two runs interleave at
every await. `BuildTaxiRouteFromSayIntentionsAsync` takes an `Interlocked` latch and
refuses the second press **out loud** (*"SayIntentions taxi route already being built."*);
silence is what made the pilot press twice in the first place.

The dialog's **Fill from SayIntentions** button calls that same method, through a
`Func<Task>` the form is constructed with — never a `MainForm` reference — so the button
and the hotkey share the one latch and cannot interleave. The call **re-enters the form it
was pressed on**: the import fetches `GetOrCreateTaxiAssistForm()`, which returns that same
already-constructed instance (the form is hide-on-close and never disposed), then loads the
airport and applies the route to the very controls the pilot is standing in. That is safe
in both directions — the latch is taken by the caller rather than anywhere on the button's
path, so a click never contends with itself, and the airport load *chains* rather than
rejects, so a nested call waits for pending work instead of deadlocking on it.

`LoadAirportDataAsync` needs its own guard for a different reason: it *clears*
`cmbDestination`, the airport's runway list and the step block's name box (until the step
list of 2026-11, `cmbFirstTaxiway` and the dynamic taxiway rows) before its awaits and
repopulates them after. A second load interleaving in that window leaves one caller
resolving its clearance against emptied combos — every `combo.Items.IndexOf` returns `-1`,
and the pilot hears *"No taxiways from the clearance matched this airport. Using shortest
path."* for a clearance that was perfectly good, with guidance starting on it. Loads are
**chained** rather than dropped, because a second load is usually a *different* airport (a
typed ICAO, the aircraft having moved) and dropping it would strand the form on the wrong
one. All three entry points — `SetAircraftPosition`, the `txtAirport.Leave` handler and
`LoadAirportForExternalRouteAsync` — go through the same chain.

### The summary has to survive guidance starting

With auto-start on, the order is `ApplyExternalRoute` → `OnCalculateClicked` → `LoadRoute`
(queues the router's own summary) → `StartGuidance` (first-taxiway `AnnounceImmediate`,
which **discards** anything queued) → the form's standstill `AnnounceImmediate`. The
import's summary used to be plain queued speech announced *after* all of that, so it was
the first thing a tactical callout killed — taking *"could not apply D, E"*, *"could not
set hold short of runway 22L"* and *"SayIntentions ground track differs from the
clearance"* with it. This codebase has paid for that lesson twice already, in
`TaxiGuidanceManager.Routing.cs` (the constrained-length advisory) and in
`OnCalculateClicked` (the runway-reach warning).

So `ApplyExternalRoute` no longer starts guidance. `TaxiAssistForm.StartImportedRoute`
does, taking a `Func<bool, string>` the form invokes at the moment it speaks — the `bool`
being whether guidance **actually** started, so a route that failed to calculate is never
announced as "Guidance started." and gets the "review the fields" tail instead, which is
also the right advice after a failed Calculate. Every Calculate abort an import can reach
goes through `AnnounceCalculateAbort`, which joins the reason and the summary into one
utterance rather than letting one stomp the other.

Within the summary, **warnings lead**: the utterance is spoken at a standstill but the
first callout after the aircraft rolls still cuts the tail. And the lead sentence names the
destination only when the destination actually seated — it used to open *"SayIntentions
route to Gate A9."* and then say *"Destination not set."* two sentences later, the first
thing the pilot hears contradicting the second.

### Which airport the import resolves against

`ResolveSayIntentionsAirport` tries `context.CurrentAirport`, then `context.Origin`,
then `context.Destination`, in that order, through `SelectImportAirport` — the first
candidate the navigation **database** actually knows wins, checked via `AirportExists`
(the lightest single-row lookup on `IAirportDataProvider`; never `GetTaxiPaths`, which
returns thousands of rows, and never a graph build just to validate an ident). A
candidate skipped for not being in the database is logged at **Debug**
(`Import airport candidate 'KZOA' is not in the navigation database; trying the
next.`) rather than Info — it is normal traffic on a cruise-phase read, not a problem.
Only once every candidate has been tried and rejected does `ResolveImportAirport`
fall back to position, and then to the airport the aircraft is AT —
`CurrentAirport.Resolve`, the resolver Where Am I and Look Around use.
`MainForm.ResolveImportAirport` owns that order and is xUnit-pinned
(`SayIntentionsImportAirportTests`); `ResolveSayIntentionsAirport` only hands it
flight.json's three candidates and the position. The fallback used to be the
first four-character code nearest the reference point, which at 111 of KSNA's
201 stands is heliport 10CL — no taxi paths, so the import would abort with
*"No taxi path data available for 10CL."* — and which could never name a field
with a three-character ident.

This is the fix behind the ARTCC-facility finding above: preferring `current_airport`
unvalidated dead-ended the import on a controlling-center ident with *"No taxi path
data available for KZOA"* — correctly, since there is no taxi path data for an ARTCC,
but not what the pilot asked for. `KnownAirport`, the small wrapper `MainForm` passes
as the lookup, treats a missing `airportDataProvider` as "every candidate known" rather
than blocking — a missing provider must never dead-end a caller that would otherwise
work.

### One graph build per keypress

`MainForm` never builds a `TaxiGraph`. `TaxiAssistForm.LoadAirportForExternalRouteAsync`
loads the airport once and returns the taxiway names its graph knows; the clearance is
resolved against that list, and destinations resolve through
`TaxiAssistForm.TryResolveExternalDestination`, which searches the already-populated
destination combo. The form owns its own label formats — callers pass a normalized
identifier (`"15L"`, `"A9"`), never a constructed `"Runway 15L"` string.

**Which makes `_graph` the import's success signal, so a failed load must null it.**
`LoadAirportDataAsync` used to claim `_currentIcao` up front and assign `_graph` only
after its awaits, with no failure exit touching `_graph` — airport not in the database,
no taxi paths, an exception. A failed load therefore left the form holding the *previous*
airport's graph under the *new* airport's name, and the method's own early return
(`icao == _currentIcao && _graph != null`) then matched forever, so it could never
rebuild. Manually that was cosmetic. For the import it was a wrong route: taxi at LMML,
fly to an EDDF with no taxi paths, press Ctrl+Shift+Y, and `knownTaxiways` came back as
**LMML's** names, so the `Count == 0` guard never fired — the EDDF clearance resolved
against LMML taxiways, `GetLoadedTaxiwayEdges()` handed the snapper LMML pavement to snap
EDDF coordinates onto, and with auto-start on, guidance began. `_graph` is now dropped
before the first await and `_currentIcao` claimed only once a graph exists.

### The import handler must not fail silently

`BuildTaxiRouteFromSayIntentionsAsync` is dispatched as a discarded Task (`_ = …`), which
is safe **only** while nothing can throw outside its top-level try. Two guards used to sit
ahead of it, one of them `ValidateDatabaseSimulatorMatch()`, which reads SimConnect and
provider state and can open a modal dialog. Anything they threw was captured into the
discarded Task: the pilot heard nothing and `sayintentions.log` recorded nothing. The
whole body is inside the try.

### API key handling

The key comes from `flight.json` and from nowhere else. The SAPI hostname comes from the
same file, which this app does not own.
`SayIntentionsEndpoint.Build` requires **https on `sayintentions.ai`** before attaching
the key and silently falls back to the documented default host otherwise, so a
tampered or corrupt `flight.json` cannot redirect the credential. Request URLs go
through `SayIntentionsEndpoint.Redact` before reaching the log.

The key remains a query parameter because that is how SAPI documents its auth. Moving
it to a header is a possible follow-up but cannot be verified without live
credentials.

### Request coalescing

Comms history and parking are cached (5 s / 10 s). A request that arrives while one is
already in flight **joins** it rather than starting a second — and the cache commits
in a `finally`, after completion. Stamping the cache time before awaiting made a second
hotkey press during a slow request hit a populated-but-empty cache and speak "no
transmission available", which is exactly when a pilot presses again because they
heard nothing.
