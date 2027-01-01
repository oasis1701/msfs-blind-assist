# Capturing the Fenix EFB fixtures

`fixtures/*.html` are trimmed copies of the Fenix EFB page's markup. The Node tests in this folder
load them into jsdom with the accessibility layer (`MSFSBlindAssist/Resources/fenix-efb-accessibility.js`)
and check that every control ends up named. A fixture is the page's markup only: the snippet below
strips scripts, styles, the map tiles and every `value` attribute, and keeps each picture as a bare
element with no picture data. Never commit a Fenix bundle or a whole document set.

**Re-run this after every Fenix update.** A renamed class or a new control shows up in the sweep
(`npm test`) only if the captures are fresh: take all 22 and sweep them, in a copy of this folder if
you like. Then do the live check at the end of this file: the captures cannot show what the page's
styles hide.

**Which fresh captures to commit.** The other tests pin what the committed captures hold (units, limits,
badges, which options are on, how many controls a screen has), so a fresh capture fails many of them
for no fault of the layer. Commit a fresh capture, and change the tests that pin the old one, when its
screen has a tag, class, id or control the committed capture lacks and the layer or a test reads. For
one new control on an otherwise unchanged screen, a fixture cut from the fresh capture with its own
test will do (`charts-map.html`). A capture that differs only by session state stays out. Either way,
record the round under "Captured:" below: the Fenix build, what was swept, what differed and why each
capture was or was not committed.

## Procedure

Fenix loaded, any variant. In any Chromium browser open

    http://127.0.0.1:8083/?target=external#/efb

For each screen in the table below, go there by mouse, open the browser's developer console, run
the snippet, then paste the clipboard into `fixtures/<name>.html`. Take each screen with the browser
window on screen: some screens (home, Mass and Balance) keep their content at `visibility: hidden` until
their pictures are laid out.

```js
copy((() => { const c = document.body.cloneNode(true);
  c.querySelectorAll('script,style,link,canvas,svg,.leaflet-pane').forEach(n => n.remove());
  // Every picture stays as a bare element: its id, class, src, alt and hidden state, nothing else, and no picture data.
  c.querySelectorAll('img').forEach(img => {
    const bare = document.createElement('img');
    ['id', 'class', 'src', 'alt', 'hidden'].forEach(a => { if (img.hasAttribute(a)) bare.setAttribute(a, img.getAttribute(a)); });
    img.replaceWith(bare);
  });
  // Inline data: URIs (picture data) are cut to an empty "data:,".
  c.querySelectorAll('[src^="data:"],[href^="data:"]').forEach(n =>
    ['src', 'href'].forEach(a => { if ((n.getAttribute(a) || '').startsWith('data:')) n.setAttribute(a, 'data:,'); }));
  c.querySelectorAll('[value]').forEach(n => n.removeAttribute('value'));
  return '<!doctype html><html><body>' + c.innerHTML + '</body></html>'; })())
```

The seat map (`#seatContainer`) is kept: the layer hides it from a screen reader, and the tests check that.

## The 22 screens

| Fixture name                | Screen |
|---|---|
| `home`                      | The EFB home screen (the app tiles). |
| `switcher`                  | Any app open, then the top-bar arrow pressed (the app switcher). |
| `my-flight`                 | My Flight. |
| `ground-services`           | Ground Services. |
| `mass-balance`              | Mass and balance, with its chart and seat map. |
| `panel-states`              | Panel States, with its pop-up open. Close it with Escape afterwards, pressing nothing. |
| `depperf`                   | Departure performance. |
| `arrperf`                   | Arrival performance. |
| `arrperf-electrical`        | Arrival performance, "Electrical System" pressed (the procedure sub-page). Go back with its arrow afterwards, ticking nothing. |
| `settings`                  | Settings, the Aircraft category. |
| `settings-audio`            | Settings, the Audio category. |
| `settings-cabin`            | Settings, the Cabin category. |
| `settings-connections`      | Settings, the Connections category. |
| `settings-ground-services`  | Settings, the Ground Services category. |
| `settings-misc`             | Settings, the Misc category. |
| `settings-printer`          | Settings, the Printer category. |
| `settings-realism`          | Settings, the Realism category. |
| `settings-overflow-open`    | Settings, the Aircraft category, with the first "More options" (three dots) menu open. Close it with a click outside, pressing no item. |
| `failures`                  | Failures, with ATA 21 open. |
| `documents`                 | Documents. |
| `charts`                    | Charts. |
| `quick-settings`            | Quick settings. |

These 22 names are the explicit list in `sweep.test.js`. A missing capture fails its test with
"fixture missing"; the sweep never lists the fixtures folder, so a hand-made fixture another task
adds there is not part of it.

## Pictures in the older captures

The captures before 2026-10-22's fuller ones were taken with a snippet that removed every `<img>`, and
had back, as bare elements, only the pictures the layer keyed on then:

- In `switcher`: each `<img class="app-img">` with its `src` path and nothing else, e.g.
  `<img class="app-img" src="/assets/img/fenixapp3.png">`. The paths show that the switcher's pictures
  are the home tiles' own, in home order, which is what lets the layer name them from the tile titles
  (`navigation.test.js` pins it).
- In `quick-settings`: the airplane button's picture, as
  `<img class="quick-settings-btn-icon flight-mode-btn-icon" src="/assets/img/airplane.png">`
  (it is the button's only content; without it the button is empty).

The snippet above keeps every picture, so a fresh capture needs nothing put back.

## Check the Settings captures for credentials

Before committing a Settings capture, search it (case-insensitive) for `hoppie`, `simbrief`,
`navigraph` and `pushover`. The snippet drops `value` attributes, but a credential can still sit in
text, a `placeholder`, a `title` or a `data-` attribute. A setting's own name ("Hoppie Logon Code")
is fine; delete any value you find, keeping the element. Connections holds the credential boxes.

## Captured:

- Date: 2026-10-22
- Fenix version: 3.0.0.7438 (`query { settings { softwareVersion } }`)
- Aircraft: A320-232 IAE (Fenix default units: kilograms, hPa)
- How: the snippet's clone-and-strip run in the page through a debugger and posted to a local
  file writer instead of `copy()`; the pictures above put back by the same script; no other change.
  Opening the screens pressed nothing that changes the aircraft (Panel States closed with Escape).
- Credential search of `settings.html`: nothing found (its only text box is "Search settings").
- `home` and `switcher` re-captured with the `src` paths: 2026-10-22, Fenix 3.0.0.7438, the same way.
  The `home` capture caught the tiles before the page showed them (`#appContainer` at
  `visibility: hidden`: the page shows the tiles once their pictures have loaded); `load.js` shows them
  as the page does a moment later. A future capture of `home` is best taken once the tiles are on screen.
- The fuller captures (2026-10-22, Fenix 3.0.0.7438, A320-232 IAE, the same way, with the snippet's
  picture rule above: every `<img>` bare with its id, class, src and alt, `data:` URIs cut to `data:,`,
  `#seatContainer` kept):
  - `home`, again: every picture bare, including the background `img#appBg` and the top-bar status
    icons. `#appContainer` is still at `visibility: hidden`; `load.js` shows it.
  - `mass-balance`, again: with the seat map `#seatContainer` and the W&B chart picture `img#mainWandB`.
    Its `div.tab-content` was caught at `visibility: hidden` (the capture before it had it visible);
    `load.js` shows it the same way as the home tiles.
  - `arrperf-electrical`: Landing's "Electrical System" sub-page.
  - `settings-audio`, `settings-cabin`, `settings-connections`, `settings-ground-services`,
    `settings-misc`, `settings-printer`, `settings-realism`: one per Settings category.
  - Credential search: clean. Connections holds only the settings' names and empty password boxes.
- `settings-overflow-open` (2026-10-22, Fenix 3.0.0.7438, the same way): Settings, Aircraft, with the first "More
  options" menu open. The menu is a CDK overlay at the end of `<body>`: the backdrop
  `div.cdk-overlay-backdrop`, then `div.cdk-overlay-connected-position-bounding-box > div#cdk-overlay-0.cdk-overlay-pane
  > div.overflow-menu` with its two `button.overflow-menu__item`; the first `button.overflow-button` has
  `aria-expanded="true"`. Credential search: clean (Aircraft has no credential settings).
- Fenix 3.0.0.7852 (2026-11-13, A320-232 IAE, the snippet run in a headless Chromium over the DevTools protocol): all 22
  screens were captured and swept with the layer (every control named, also on the fully scrolled Settings pages), and
  no class, tag or id the layer keys on had changed. Only the two captures whose page changed were committed:
  - `quick-settings`: the new SIM RATE header and `button.sim-rate-btn`, the new "Toggle ANC" button, and the
    airplane button with the page's own `aria-label` and `aria-pressed`.
  - `settings-connections`: "Navdata Mode" with its "Manual Import" choice, and the Pushover settings' new names.
    Credential search: clean (setting names and descriptions only; the masked boxes hold no value attribute).
  - The other twenty stay as captured on 3.0.0.7438: their 7852 captures differ only by session state (which failures
    are set, PACKS, the Navigraph sidebar, Material's running id numbers) and by how many Settings articles the page had
    rendered, which the tests pin. Audio's new "ANC in Flight Deck Only" and Misc's "Window Dirt" use the markup the
    captures already hold.
- Fenix 3.0.0.8283 (2026-12-06, A320-214 CFM, pounds and inHg, the snippet run in a Chromium browser pane and posted
  to a local file writer): all 22 screens were captured and swept with the layer (every control named), and every
  class, id and tag the layer keys on is still on the page. No capture was committed: the two 7852 captures
  (`quick-settings`, `settings-connections`) and their 8283 captures hold the same tags, classes and ids, and the other
  twenty differ from their 7438 captures only by what the older snippet removed (the pictures), by session state (units,
  the airframe's limits, badges, which failures are set, no SimBrief plan on Charts, Material's running id numbers, the
  startup veil of a fresh page, the overlay container a first pop-up leaves) and by how many Settings articles the page
  had rendered. Credential search: no whole capture of this round is committed.
  - The rest of the suite on the 22 fresh captures, in a copy of this folder: 217 of 271 tests passed. The 54 that
    failed (10 in `fenix-app.test.js`, 37 in `other-apps.test.js`, 7 in `performance.test.js`) each pin what the
    committed captures hold, not what the layer does: kilograms, tonnes and hPa where this airframe shows pounds and
    inHg (the limits in those units too), the W&B chart's label count, every badge reading "Default", which options
    were on, the first pop-up's id `cdk-overlay-0` and Material's first `mat-select` numbers, two Charts sidebar items
    where this session, with no SimBrief plan, had five, the Esri map credit, and the counts of handled controls, which the pictures the older
    snippet removed (the closed switcher's nine icons among them) raise on every screen. No failure was a control the
    layer missed or named wrongly. Expect about that many red tests when fresh captures are swapped in whole.
  - The live check below, with the built layer loaded in the page: no unnamed control, no unlabeled picture and no
    hidden checkbox on any screen; the app switcher says "expanded" and "collapsed" and names its nine apps; a "More
    options" menu takes the focus to its first item. Panel States' pop-up was captured and swept, not read live.
  - Found in that check and fixed in the same round: the Charts map's `div.chart-viewer-controls` holds three pictures
    the page gives a click handler ("Centre map on aircraft position", "Track aircraft" and "Stop tracking aircraft",
    one of the last two hidden with the `hidden` attribute at a time). They had the page's own alt text and no role or
    Tab stop; the layer now makes each a button named by its alt, with "Centre" said "Center" (US spelling, as the
    app's own text is; the alt itself is not changed). The 7438 capture cannot show whether they are new
    (its snippet removed every picture), so the map was cut from the 8283 `charts` capture into `charts-map.html`,
    with the `hidden` attribute put back on "Stop tracking aircraft" as read live (the snippet did not keep it then;
    it does now). Read live with the layer loaded: Enter on "Track aircraft" and Space on "Stop tracking aircraft"
    each ran the page's click and the two pictures traded places; the page hides the pressed picture, so the focus
    drops to the page, and the next Shift+Tab (after "Track aircraft") or Tab (after "Stop tracking aircraft") lands
    on the one shown in its place. The first picture's button was read in the tree, not pressed.

## Check live after every Fenix update

jsdom has no CSS, so the tests here cannot see `display: none`, `visibility: hidden` or the glyph an
icon font draws (its name is a private-use character from a style sheet). A screen reader can: the
Settings checkboxes the page hides with `display: none` and the icon glyphs that became button names
were found in the sim, not here. So after every Fenix update, and after every change to the layer:

1. Open the EFB in any Chromium browser at the address above, Fenix loaded.
2. Load the layer from the built Resources folder (`Resources\fenix-efb-accessibility.js` next to
   `MSFSBlindAssist.exe`, the file the window injects): paste its text into the developer console, or
   serve the folder from a local file server and add it with a `<script>` element from the console.
3. Read each screen of the table above with the browser's accessibility tree (developer tools,
   Accessibility pane, full-page tree) or with a screen reader. Look for:
   - controls with no name, or a name that is a stray glyph;
   - "clickable" generics (a plain element the page gave a click handler);
   - unnamed graphics (a picture with no alt that is not hidden);
   - checkboxes and other controls the page hides with `display: none`, so that only a styled
     element is left on screen.
4. Record what you find before changing the layer, and capture any screen that shows something new.
