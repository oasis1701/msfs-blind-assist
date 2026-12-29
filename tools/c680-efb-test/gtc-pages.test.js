'use strict';
// The GTC agent against touchscreen pages captured from the live aircraft (gtc-fixture.js, fixtures/gtc): what the
// touchscreen window lists for each page, compared with what the page holds (the 2026-12-14 audit,
// C680-FINDINGS/touchscreen-audit-2026-12-14.md).
const { test } = require('node:test');
const assert = require('node:assert');
const fs = require('fs');
const path = require('path');
const { load, loadHtml, rows, liveRows, DIR } = require('./gtc-fixture.js');

const has = (name, row) => assert.ok(rows(load(name).A).includes(row), name + ' lists ' + JSON.stringify(row) + '\n' + rows(load(name).A).join('\n'));
const lacks = (name, row) => assert.ok(!rows(load(name).A).includes(row), name + ' does not list ' + JSON.stringify(row));

// ---- Picture buttons ----------------------------------------------------------------------------------------------

test('a picture-only button is listed, named by its picture', () => {
  has('active-flight-plan', '[Direct To]');                       // icon_small_direct_to.png
  has('audio-radios', '[Recorder: Playback Backward] (disabled)'); // icon_playback_backward.png, named by its row too
});

test('a picture-only button presses like any other', () => {
  const { A, pressed } = load('active-flight-plan');
  assert.strictEqual(A.press('Direct To'), 'ok');
  assert.strictEqual(pressed.length, 1);
});

// ---- Readouts -----------------------------------------------------------------------------------------------------

test('a caption reads with its value, however the page names the two', () => {
  has('airport-info', 'BRG: 182 °');                   // -field-title over the bearing box (its arrow picture has no text)
  has('airport-info', 'Elev: 13 FT');                  // -field-title over a bare div
  has('airport-info', 'Fuel: blank');
  has('direct-to', 'BRG: 182 °');                      // waypoint-bearing-header
  has('system-tests', 'Status: Ready To Execute');     // system-test-status-label beside system-test-status
  has('propulsion', 'Hours: 41');                      // subheading over value
  has('airport-weather', 'Timestamp: 14–Dec 22:00 UTC');
  has('airport-weather', 'MYNN Observation: BRG 182 °, DIS 0.6 NM');
  lacks('airport-info', 'BRG | DIS');
});

test('a zone that is itself a touch button keeps its name and readouts', () => {
  const r = rows(load('temperature').A);
  for (const t of ['Cockpit', 'Cabin', 'Selected: 21 ° C', 'Current: 28 ° C', 'Supply: 20 ° C']) assert.ok(r.includes(t), t);
  assert.ok(r.indexOf('Cockpit') < r.indexOf('Selected: 21 ° C') && r.indexOf('Selected: 21 ° C') < r.indexOf('Cabin'), 'each zone, then its readouts');
});

// Live check 2026-12-14: "Cockpit: Plus" moved the cockpit's Selected temperature from 21 to 22 °C and the window said
// only "Cockpit: Plus". The read-back (C680GtcRows.ValuesMovedByPress, C680GtcReadBackTests) compares the rows by
// position inside the pressed button's zone: the page must keep its rows in place and change only that zone's row.
test('a temperature step changes its own zone\'s Selected row in place', () => {
  const { A, window } = load('temperature');
  const before = rows(A);
  window.document.querySelector('.sov-temp-display-cyan .numberunit-num').textContent = '22';   // the cockpit zone's Selected, first on the page
  const after = rows(A);
  assert.strictEqual(after.length, before.length);
  const changed = after.map((r, i) => r !== before[i] ? i : -1).filter(i => i >= 0);
  assert.deepStrictEqual(changed.map(i => after[i]), ['Selected: 22 ° C']);
  const at = changed[0];
  assert.ok(after.indexOf('Cockpit') < at && at < after.indexOf('Cabin'), 'the cockpit zone\'s row');
  assert.ok(after.includes('[Cockpit: Plus]'), 'the button names its zone');
});

test('a clock drawn as touching spans reads as one time', () => {
  assert.ok(rows(load('avionics-settings-units').A).some(r => /\b\d\d:\d\d:\d\d\b/.test(r)), 'hh:mm:ss in one piece');
});

test('a line break inside a row caption is a space, and a row whose only button is hidden is read', () => {
  has('avionics-settings-units', '[Altitude/Vertical Speed, Feet ( FT , FPM )]');
  has('pfd-settings-general', 'Time Offset | blank');   // "––:––", its offset button display:none
});

test('a list row with a dash in it is not read a second time as arithmetic', () => {
  const r = rows(load('simbrief').A);
  assert.ok(!r.some(x => / minus /.test(x)), r.join('\n'));
  assert.ok(r.includes('[BVI9596, KJFK-KMIA, Ready for Import, Import]'));
});

// ---- Sliders ------------------------------------------------------------------------------------------------------

test('a slider reads its name, its position and the mark it sits on', () => {
  has('cabin-pressure', 'Cabin Rate slider: 17%, at Normal');   // vertical, to-top; named by its own class
  has('temperature', 'Cockpit slider: 20%');                     // horizontal; named by the zone over it
  has('temperature', 'Cabin slider: 20%');
  assert.ok(!rows(load('audio-radios').A).some(r => /slider/.test(r)), 'a radio row\'s volume is said on its button');
});

// ---- Other --------------------------------------------------------------------------------------------------------

// The Airport Text NOTAM Weather page could not be reached parked (no airport, no data); its message is built here in
// the shape read over the dev server in flight on 2026-12-14 (C680-BUGS.md): one .acars-list-content-text whose
// keywords are <b> and whose NOTAMs end in <br>, inside a live GTC view.
test('a NOTAM message is read whole, one row per line, bold words in place', () => {
  const R = (l, t, w, h) => ' data-r="' + [l, t, w, h].join(',') + '"';
  const html = '<body' + R(0, 0, 480, 640) + '><div class="gtc-view"' + R(0, 125, 480, 413) + '>' +
    '<div class="acars-content-msg notams"' + R(109, 300, 257, 200) + '><div class="acars-list-content-text"' + R(116, 300, 245, 200) + '>' +
    'A3779/26 - <b' + R(160, 300, 60, 19) + '>RWY 08L</b> PAPI <b' + R(260, 300, 30, 19) + '>U/S</b><br' + R(0, 0, 0, 0) + '><br' + R(0, 0, 0, 0) + '>' +
    'A3782/26 - <b' + R(160, 340, 90, 19) + '>RWY 08L/26R</b> <b' + R(260, 340, 40, 19) + '>CLSD</b><br' + R(0, 0, 0, 0) + '>' +
    '</div></div></div></body>';
  const r = rows(loadHtml(html).A);
  assert.deepStrictEqual(r.filter(x => /^A37/.test(x)), ['A3779/26 - RWY 08L PAPI U/S', 'A3782/26 - RWY 08L/26R CLSD']);
  assert.ok(!r.includes('RWY 08L') && !r.includes('CLSD'), r.join('\n'));
});

test('INIT stays listed with the page\'s buttons when it shows in the bar', () => {
  const fs = require('fs'), path = require('path');
  // pfd-home as captured, with the bar's INIT shown in Home's slot as Initialization shows it.
  const html = fs.readFileSync(path.join(__dirname, 'fixtures', 'gtc', 'pfd-home.html'), 'utf8')
    .replace(/class="touch-button touch-button-img slot-2 init-button touch-button-hidden" data-r="0,0,0,0" data-none="1"><div class="touch-button-label" data-r="0,0,0,0">/,
      'class="touch-button touch-button-img slot-2 init-button" data-r="87,538,67,67"><div class="touch-button-label" data-r="89,583,63,19">');
  const r = rows(loadHtml(html).A);
  assert.ok(r.indexOf('[INIT]') >= 0 && r.indexOf('[INIT]') < r.indexOf('Bottom bar:'), r.join('\n'));
});

// ---- Focus --------------------------------------------------------------------------------------------------------

test('Ctrl+G from the Audio & Radios slide-out closes it first, then presses the message slot', () => {
  let g = load('audio-radios');
  assert.strictEqual(g.A.pressMessageSlot(), 'ok');
  assert.deepStrictEqual(g.pressed, ['Back', 'MSG']);
  g = load('pfd-home');                                  // no slide-out: the slot alone
  assert.strictEqual(g.A.pressMessageSlot(), 'ok');
  assert.deepStrictEqual(g.pressed, ['MSG']);
});

// ---- Selection state ----------------------------------------------------------------------------------------------

test('the current choice in a list of choices says so', () => {
  const r = rows(load('pfd-wind-choices').A);
  assert.deepStrictEqual(r.filter(x => /^\[(Option|Off)/.test(x)), ['[Option 1, selected]', '[Option 2]', '[Option 3]', '[Off]']);
});

test('the pane selector the half shows says so', () => {
  has('mfd-home-traffic-pane', '[Traffic Settings, selected]');
  has('mfd-home-traffic-pane', '[Map]');
});

test('a state word on a toggle alone is a switch: on or off', () => {
  has('pfd-settings-pfd', '[Meters Overlay, Enable, on]');
  has('exterior-lights', '[Navigation: On, selected]');      // twins stay a choice
  has('cabin-pressure', '[Mode: Normal, selected]');
});

// ---- Grids and rows -----------------------------------------------------------------------------------------------

test('a table page names each button by its row heading and its column', () => {
  const r = rows(load('propulsion').A);
  for (const b of ['[FADEC In Control, L: A]', '[FADEC In Control, R: A]', '[Ignition, L: Normal, selected]', '[Ignition, L: Off]', '[Ignition, R: On]'])
    assert.ok(r.includes(b), b + '\n' + r.join('\n'));
  has('propulsion', '[Display Engine Digits, off]');   // under no heading of its own: as it was
});

test('a section heading names the buttons under it, and only its own', () => {
  has('temperature', '[Cockpit: Minus]');
  has('temperature', '[Cabin: Plus]');
  has('cabin-management', '[Lights: Overhead, off]');
  has('cabin-management', '[Shades: Open]');
  has('cabin-pressure', '[Mode: Normal, selected]');
  has('cabin-pressure', '[Landing Elevation: 13 FT MYNN Lynden Pindling Intl]');
  has('pfd-home', '[Minimums]');                       // "Scroll CAS" spans it but heads only its Up / Down
  has('pfd-home', '[Scroll CAS: Up] (disabled)');
  has('mfd-home-traffic-pane', '[Aircraft Systems]');
});

test('a list under a header row reads each cell with its column', () => {
  has('nearest-airport', '[BRG 182°, DIS 0.6 NM, APPR/RWY ILS 11129 FT, MYNN Lynden Pindling Intl]');
  has('avionics-settings-units', 'Magnetic Variance | 0°E');   // a row above a list is no header
});

test('a list row\'s later buttons take the first one\'s name', () => {
  has('map-settings-other', '[Track Vector: 60 seconds]');
  has('map-settings-other', '[Fuel Rng (Rsv): 0+45] (disabled)');
  has('map-settings-inset', '[Flight Plan Text: Leg-Leg]');
  has('avionics-settings-alerts', '[BARO Transition LVL Descent: FL180] (disabled)');
  has('audio-radios', '[COM1: MIC, on]');
  has('audio-radios', '[COM1: 121.700, standby 119.500]');
  has('audio-radios', '[COM1, on, volume 100%]');
  has('map-settings-other', '[North Up Above: 1000 NM]');      // as before
  has('audio-radios', '[Services]');                           // a directory button names only itself
});

test('a directory button is never named by its neighbour', () => {
  has('utilities', '[Setup]');
  lacks('utilities', '[Screen Cleaning: Setup]');
});

test('a labelled button whose picture is a level says the level', () => {
  has('map-settings-other', '[Map Detail, declutter 3]');         // map_declutter_03.png, the only place the level shows
  has('mfd-home-traffic-pane', '[Direct To]');                    // a directory icon repeats its label: nothing added
});

// ---- Knob labels --------------------------------------------------------------------------------------------------
// Said plainly (the user's ask 2026-12-16): no dash, no minus or plus, "push:" and "hold:" before what each does.

const knobRows = A => rows(A).filter(r => r.startsWith('Knob: '));

test('the captured label bar reads each knob plainly', () => {
  const k = knobRows(load('active-flight-plan').A);
  assert.ok(k.includes('Knob: dual-knob|COM1 Freq, push: COM 1 or 2, hold: swap'), k.join('\n'));
  assert.ok(k.includes('Knob: map-knob|Pane, Range, push: Pan'), k.join('\n'));
  assert.ok(k.includes('Knob: center-knob|Pilot COM1 Volume'), k.join('\n'));
  assert.ok(!k.some(r => /[–−+↕]/.test(r)), k.join('\n'));
});

// Every label the WT G3000 GTC.js and SovereignGtcPlugins.js draw (vertical and horizontal), and two ranges they do
// not use today, to pin the rule: two values "or", more "to", the knob's own unit when the range holds its number.
const knobBar = (kind, text) => '<body><div class="label-bar"><div class="label-bar-label knob ' + kind + '" data-r="0,605,152,35">' +
  text.replace(/\n/g, '<br>') + '</div></div></body>';
for (const [kind, drawn, said] of [
  ['dual-knob', 'COM2 Freq\nPush:1–2 Hold:↕', 'COM2 Freq, push: COM 1 or 2, hold: swap'],
  ['dual-knob', 'COM1 Freq\nPush: 1–2 Hold:↕', 'COM1 Freq, push: COM 1 or 2, hold: swap'],          // the Sovereign plugin's
  ['dual-knob', 'COM1\nFreq\nPush:\n1–2\n\'Hold:↕', 'COM1 Freq, push: COM 1 or 2, hold: swap'],      // its horizontal, stray quote
  ['dual-knob', 'NAV1 Freq\nHold:↕', 'NAV1 Freq, hold: swap'],
  ['dual-knob', 'Data Entry\nPush:Enter Hold:↕', 'Data Entry, push: Enter, hold: swap'],
  ['dual-knob', 'Data Entry\nPush:Enter', 'Data Entry, push: Enter'],
  ['dual-knob', 'Pan/Point\nPush:Pan Off', 'Pan/Point, push: Pan Off'],
  ['dual-knob', 'Select Item\nPush: Check', 'Select Item, push: Check'],
  ['dual-knob', 'Push:\nRadar\nControl', 'push: Radar Control'],
  ['dual-knob', 'CRS', 'CRS'],
  ['center-knob', 'Pilot NAV1 Volume\nPush: ID', 'Pilot NAV1 Volume, push: ID'],
  ['map-knob', '− Range +\nPush:Pan', 'Range, push: Pan'],
  ['map-knob', '−Range+\nPush:\nPan Off', 'Range, push: Pan Off'],
  ['map-knob', '− Range +', 'Range'],
  ['dual-knob', 'ADF Freq\nPush:1–4', 'ADF Freq, push: 1 to 4'],
  ['dual-knob', 'Mode\nPush:Map–Plan', 'Mode, push: Map or Plan'],
]) {
  test('knob label ' + JSON.stringify(drawn) + ' reads ' + JSON.stringify(said), () => {
    assert.deepStrictEqual(loadHtml(knobBar(kind, drawn)).A.knobs(), [kind + '|' + said]);
  });
}

// ---- The chart, Load Frequency and Home pages (2026-12-26) --------------------------------------------------------

const VIEW = inner => '<body><div class="gtc-main-content" data-r="0,0,480,600"><div class="gtc-view" data-r="0,0,480,600">' + inner + '</div></div></body>';
const imgButton = (label, src, rect) => '<div class="touch-button" data-r="' + rect + '"><img src="' + src + '" data-r="' + rect + '"/>' +
  '<div class="touch-button-label" data-r="' + rect + '">' + label + '</div></div>';

test('two buttons that differ only in their picture are told apart by it', () => {
  // NavigraphG3000GtcPlugin.js, package 1.0.7: the Pan/Zoom Control page's header.
  const { A, pressed } = loadHtml(VIEW('<div class="navigraph-pointer-control-header" data-r="0,0,480,80">' +
    imgButton('Rotate', 'coui://html_ui/NavigraphMods/Assets/ICON_ROTATE_LEFT.png', '0,0,100,80') +
    '<div class="touch-button" data-r="150,0,150,80">Charts Options</div>' +
    imgButton('Rotate', 'coui://html_ui/NavigraphMods/Assets/ICON_ROTATE_RIGHT.png', '380,0,100,80') + '</div>'));
  const r = rows(A);
  assert.ok(r.includes('[Rotate Left]') && r.includes('[Rotate Right]') && !r.includes('[Rotate]'), r.join('\n'));
  assert.strictEqual(A.press('Rotate Right'), 'ok');
  assert.strictEqual(pressed.length, 1);
});

test('a picture\'s abbreviations are said in full (the avionics\' own chart page, MSFS 2024)', () => {
  const r = rows(loadHtml(VIEW(imgButton('Rotate', 'x/icon_cht_ccw_rotate.png', '0,0,100,80') + imgButton('Rotate', 'x/icon_cht_cw_rotate.png', '200,0,100,80'))).A);
  assert.ok(r.includes('[Rotate Chart Clockwise]') && r.includes('[Rotate Chart Counterclockwise]'), r.join('\n'));
});

test('twins with the same picture, and a lone button with one, keep their label', () => {
  const same = 'x/icon_rotate_left.png';
  let r = rows(loadHtml(VIEW(imgButton('Rotate', same, '0,0,100,80') + imgButton('Rotate', same, '200,0,100,80'))).A);
  assert.strictEqual(r.filter(x => x === '[Rotate]').length, 2, r.join('\n'));
  r = rows(loadHtml(VIEW(imgButton('Rotate', same, '0,0,100,80'))).A);
  assert.ok(r.includes('[Rotate]'), r.join('\n'));
});

test('Load Frequency names each radio on its Active and Standby', () => {
  // WT GtcLoadFrequencyDialog.renderLoadPanel: one .gtc-panel per radio inside the dialog's own.
  const panel = (n, x) => '<div class="gtc-panel" data-r="' + x + ',80,200,300"><div class="gtc-panel-title" data-r="' + x + ',80,200,30">COM' + n + '</div>' +
    '<div class="column" data-r="' + x + ',120,200,250"><div class="touch-button" data-r="' + x + ',120,200,100">Active</div>' +
    '<div class="touch-button" data-r="' + x + ',240,200,100">Standby</div></div></div>';
  const r = rows(loadHtml(VIEW('<div class="load-frequency-dialog gtc-panel" data-r="0,0,480,600"><div class="gtc-panel-title-large" data-r="0,0,480,60">MMMX TOWER</div>' +
    '<div class="load-panels" data-r="0,80,480,300">' + panel(1, 0) + panel(2, 240) + '</div></div>')).A);
  assert.deepStrictEqual(r.filter(x => x.startsWith('[')), ['[COM1: Active]', '[COM1: Standby]', '[COM2: Active]', '[COM2: Standby]']);
});

test('Home on a home page answers "home"; elsewhere a missing Home is still "none"', () => {
  const withService = notHome => {
    const { A, window } = loadHtml('<body><wtg3000-gtc></wtg3000-gtc><div class="gtc-view" data-r="0,0,480,600"></div></body>');
    window.document.querySelector('wtg3000-gtc').fsInstrument = { gtcService: { activeViewIsNotAHomePage: { get: () => notHome } } };
    return A;
  };
  assert.strictEqual(withService(false).pressHome(), 'home');
  assert.strictEqual(withService(true).pressHome(), 'none');   // INIT or Next holds Home's slot
  const { A, pressed } = load('active-flight-plan');
  assert.strictEqual(A.pressHome(), 'ok');
  assert.strictEqual(pressed.length, 1);
});

test('Charts Options: a choice list opened over it is read, not the page under it (captured 2026-12-29)', () => {
  const { A, pressed } = load('charts-options-source');
  const r = rows(A).filter(x => x.startsWith('['));
  const own = r.slice(0, r.findIndex(x => /^\[(XPDR|COM|Audio)/.test(x)));
  assert.deepStrictEqual(own.map(x => x.replace(', selected', '')), ['[LIDO]', '[FAA]', '[Navigraph]'], r.join('\n'));
  assert.strictEqual(A.press('FAA'), 'ok');
  assert.deepStrictEqual(pressed, ['FAA']);
});

test('Nearest VOR: a frequency button says its station (captured 2026-12-29)', () => {
  const r = rows(load('nearest-vor').A);
  assert.ok(r.includes('[BRG 163°, DIS 4.9 NM, SAF SANTA FE]'), r.join('\n'));
  assert.ok(r.includes('[BRG 163°, DIS 4.9 NM, SAF SANTA FE: 110.60]'), r.join('\n'));
});

test('a status picture is said after the name it stands beside (captured 2026-12-29)', () => {
  let r = rows(load('charts-options').A);
  for (const x of ['LIDO: ok', 'FAA: ok', 'Navigraph: ok']) assert.ok(r.includes(x), x + ' not in\n' + r.join('\n'));
  r = rows(load('acars-2024').A);
  for (const x of ['VHF - Digital: green', 'SATCOM: green']) assert.ok(r.includes(x), x + ' not in\n' + r.join('\n'));
});

test('Direct To Hold names its two uncaptioned choices, and Cabin Briefing whose Priority it is (captured 2026-12-29)', () => {
  let r = rows(load('direct-to-hold').A);
  for (const x of ['[Direction: Inbound]', '[Leg Length: Time]', '[Course 022 °]', '[Leg Time 1:30]', '[Turn Right]']) assert.ok(r.includes(x), x + ' not in\n' + r.join('\n'));
  r = rows(load('cabin-briefing').A);
  for (const x of ['[Language: English, on]', '[Language: English Priority, on]', '[Language: French Priority, off]']) assert.ok(r.includes(x), x + ' not in\n' + r.join('\n'));
});

test('User Waypoint has one colon after DIS and BRG, and the ADF frequency its name', () => {
  let r = rows(load('user-waypoint').A);
  assert.ok(r.includes('DIS: blank NM') && r.includes('BRG: blank °') && !r.some(x => x.includes('::')), r.join('\n'));
  // MSFS 2024 has one ADF, named plain "ADF"; the capture is of MSFS 2020, with ADF1 and ADF2.
  r = rows(loadHtml(fs.readFileSync(path.join(DIR, 'audio-radios.html'), 'utf8').replace('>ADF1<', '>ADF<')).A);
  assert.ok(r.some(x => /^\[ADF: \d+\.\d, standby \d+\.\d, Mode ADF\]$/.test(x)), r.join('\n'));
});
