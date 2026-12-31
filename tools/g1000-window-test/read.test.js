'use strict';
const { test } = require('node:test');
const assert = require('node:assert');
const F = require('./fakes');

const kinds = r => r.lines.map(l => l.kind);
const texts = r => r.lines.map(l => l.text);
const find = (r, text) => { const l = r.lines.find(x => x.text.includes(text)); assert.ok(l, text + ' in ' + JSON.stringify(texts(r))); return l; };

function setup() {
  const g = F.start('MFD');
  const offset = new F.GenericNumberInput(0, 3, '+00:00');
  offset.inactive.textContent = '+00:00';
  offset.setDisabled(true);
  g.temperature = new F.SelectControl(['Celsius', 'Fahrenheit'], 'Celsius');
  g.length = new F.GenericNumberInput(3000, 5, 'FT');
  g.page = g.service.setPage(F.setupPage('SystemSetupPage', [
    ['Date / Time', [['Date', '10-SEP-26'], ['Time Format', new F.SelectControl(['UTC'], 'UTC')], ['Time Offset', new F.G1000UiControlWrapper(offset)]]],
    ['Display Units', [['Temperature', g.temperature]]],
    ['Nearest Airport', [['Minimum Length', new F.G1000UiControlWrapper(g.length)], ['Load Procedures', new F.ArrowToggle(['Off', 'On'], 1)]]]
  ]));
  g.page.scrollController.isEnabled = false;
  return g;
}

test('setup page gives combo, number and dimmed lines in order', () => {
  const r = setup().read();
  assert.equal(r.ok, true);
  assert.equal(r.side, 'MFD');
  assert.equal(r.over, false);
  assert.equal(r.cursor, false);
  const controls = r.lines.filter(l => l.id > 0);
  assert.deepStrictEqual(controls.map(l => [l.text, l.kind, l.dim]), [
    ['Date / Time, Time Format: UTC', 'combo', false],
    ['Date / Time, Time Offset: +00:00', 'number', true],
    ['Display Units, Temperature: Celsius', 'combo', false],
    ['Nearest Airport, Minimum Length: 3000FT', 'number', false],
    ['Nearest Airport, Load Procedures: On', 'spin', false]
  ]);
});

test('text no control owns follows under its heading, and nothing is said twice', () => {
  const r = setup().read();
  const t = texts(r);
  const date = t.findIndex(x => x.startsWith('Date: '));
  assert.ok(date > 4, JSON.stringify(t));
  assert.equal(t[date - 1], 'Date / Time:');
  assert.equal(r.lines[date].kind, 'text');
  assert.equal(r.lines[date].id, 0);
  assert.equal(t.filter(x => x.includes('Celsius')).length, 1);
  assert.equal(t.filter(x => x === 'Display Units:').length, 0, 'a heading with nothing left under it');
});

function plan(opts) {
  const g = F.start('MFD');
  const legs = () => [new F.FixInfo('MTL', '127', '91.7', 2500), new F.FixInfo('AHN', '064', '52.3', 0, {}, { active: true })];
  const sections = () => [
    F.section('departure', 'Origin - KPDK', [new F.FixInfo('RW21L', '___', '____', undefined)], false),
    F.section('enroute', 'Enroute', legs(), true),
    F.section('destination', 'Destination - ____', [], true)
  ];
  g.live = sections();
  g.dead = opts && opts.narrow ? sections() : null;
  g.page = g.service.setPage(F.flightPlanPage(g.live, g.dead));
  return g;
}

test('a leg is one line, a disabled empty row is none', () => {
  const r = plan().read();
  assert.deepStrictEqual(r.lines.filter(l => l.kind === 'leg').map(l => l.text),
    ['RW21L, blank, blank', 'MTL, 127°, 91.7 NM, 2500FT', 'AHN, 064°, 52.3 NM, blank, active']);
  assert.deepStrictEqual(r.lines.filter(l => l.kind === 'blank').map(l => l.text), ['Enroute, blank row', 'Destination, blank row']);
  assert.deepStrictEqual(texts(r).slice(0, 3).map(t => t.split(',')[0]), ['Origin - KPDK', 'RW21L', 'Enroute']);
});

test('no leg is listed a second time as text, one without an altitude included', () => {
  const r = plan().read();
  for (const leg of ['RW21L', 'MTL', 'AHN']) assert.equal(texts(r).filter(t => t.startsWith(leg)).length, 1, JSON.stringify(texts(r)));
  assert.ok(!r.lines.some(l => l.id === 0 && /^Enroute:|^Active Flight Plan:/.test(l.text)), JSON.stringify(texts(r)));
});

test('the line that sets a runway says so', () => {
  const r = plan().read();
  assert.equal(find(r, 'RW21L').state, 'runway');
  assert.equal(find(r, 'MTL').state, '');
});

test('flight plan follows activeFplRef, not the first copy', () => {
  const g = plan({ narrow: true });
  const r = g.read();
  assert.equal(texts(r).filter(t => t.startsWith('MTL')).length, 1);
  assert.equal(g.A.W.entry(find(r, 'MTL').id).c,g.live[1].legs[0]);
});

/** The flight plan page with its VNV profile, as the published source draws it (MFDFPLVNavProfile.tsx). */
function vnv(o) {
  const g = plan(), none = '_ _ _ _ _';
  const cell = (cls, label, v, unit) => F.el('div.mfd-fpl-vnav-' + cls, [F.el('label', label), F.el('div.mfd-fpl-vnav-value', unit ? [F.el('span', v), F.el('span', unit)] : v)]);
  const angle = F.el('span.supplied-value', o.fpa || '_ _ _ _°');
  const fpa = new F.HwItem(angle, { fpa: F.subject(3), onChanged() {} });
  g.page.hwRoot.register(new F.HardwareUiControl({}, [fpa]));
  g.page.element.appendChild(F.groupbox('Active VNV Profile', F.el('div', [
    F.el('div.mfd-fpl-vnav.row-1', [F.el('div.mfd-fpl-vnav-wpt', [F.el('label', 'WPT'), F.el('span', o.wpt || '_ _ _ _ _ _ _ _ _ _ _ _')]),
      F.el('div.mfd-fpl-vnav-tgtalt', [F.el('span', o.alt || none), F.el('span', 'FT')]), cell('tod', o.label || 'TOD', o.time || '_ _ : _ _')]),
    F.el('div.mfd-fpl-vnav.row-2', [cell('tgtvs', 'VS TGT', o.tgt || none, 'FPM'), F.el('div.mfd-fpl-vnav-fpa', [F.el('label', 'FPA'), angle])]),
    F.el('div.mfd-fpl-vnav.row-3', [cell('vsreq', 'VS REQ', o.req || none, 'FPM'), cell('vdev', 'V DEV', o.dev || none, 'FT')])])));
  const r = g.read();
  return { g, r, box: r.lines.filter(l => !['leg', 'blank'].includes(l.kind) && !/^(Origin|Enroute|Destination)/.test(l.text)).map(l => [l.text, l.kind]) };
}

test('the VNV profile is a line for each value, in words, and a blank value is no line', () => {
  assert.deepStrictEqual(vnv({ wpt: 'ABQ', alt: '9500', time: '17:26', tgt: '-666', fpa: '-3.0°' }).box, [
    ['VNV path angle: -3.0°', 'spin'], ['Active VNV Profile:', 'text'], ['Waypoint: ABQ, 9500 FT', 'text'], ['Top of descent: in 17:26', 'text'],
    ['Target vertical speed: -666 FPM', 'text']]);
  assert.deepStrictEqual(vnv({ wpt: 'MTL', alt: '2500', label: 'BOD', time: '3:05', tgt: '-666', fpa: '-3.0°', req: '-640', dev: '-120' }).box.slice(2).map(l => l[0]), [
    'Waypoint: MTL, 2500 FT', 'Bottom of descent: in 3:05', 'Target vertical speed: -666 FPM', 'Required vertical speed: -640 FPM', 'Vertical deviation: -120 FT']);
  assert.ok(vnv({ wpt: 'ABQ', alt: '9500', time: '1+05' }).box.some(l => l[0] === 'Top of descent: in 1 h 05 min'));
});

test('with no VNV profile one line says so, and there is no angle to step', () => {
  assert.deepStrictEqual(vnv({}).box, [['Active VNV Profile: none', 'text']]);
});

test('the VNV path angle is stepped with the knob', () => {
  const { g, r } = vnv({ wpt: 'ABQ', fpa: '-3.0°' });
  assert.deepStrictEqual(g.act(find(r, 'VNV path angle').id, 'inc'), { ok: true });
  assert.deepStrictEqual(g.keys, ['AS1000_MFD_FMS_Upper_INC']);
});

test('an open choice list is the only content', () => {
  const g = setup();
  g.service.open(F.choiceList(['Celsius', 'Fahrenheit'], 1));
  const r = g.read();
  assert.equal(r.over, true);
  assert.equal(r.view, 'ContextMenuDialog');
  assert.equal(r.page, 'SystemSetupPage');
  assert.deepStrictEqual(r.lines.map(l => [l.text, l.kind, l.cur, l.state]),
    [['Celsius', 'item', false, 'pick'], ['Fahrenheit', 'item', true, 'pick']]);
});

test('a message dialog gives its question and two buttons', () => {
  const g = plan();
  g.service.open(F.messageDialog('Remove MTL?', [['OK'], ['CANCEL']]));
  const r = g.read();
  assert.equal(r.question, 'Remove MTL?');
  assert.deepStrictEqual(r.lines.map(l => [l.text, l.kind]), [['OK', 'button'], ['CANCEL', 'button']]);
});

function setRunway(g) {
  const v = new F.View('SetRunway', F.el('div.popout-dialog.mfd-setrunway.open'));
  const runway = v.add(new F.SelectControl(['NONE', '21L'], 'NONE'));
  runway.element.classList.add('mfd-setrunway-right');
  v.element.appendChild(F.groupbox('Runway', F.el('div.mfd-setrunway-container', [
    F.el('div.mfd-setrunway-left', 'Airport'), F.el('div.mfd-setrunway-right', 'KPDK'), F.el('div.mfd-setrunway-left', 'Runway'), runway.element])));
  v.element.appendChild(F.el('div.mfd-setrunway-press-ent', 'Press "ENT" to accept'));
  v.scrollController.gotoIndex(0);
  return g.service.open(v);
}

test('a window that says Press ENT ends with an accept line', () => {
  const g = plan();
  setRunway(g);
  const r = g.read();
  assert.equal(r.title, 'Select Runway');
  assert.equal(r.lines[0].kind, 'combo');
  assert.deepStrictEqual(r.lines.slice(-1).map(l => [l.id, l.kind, l.text]), [[0, 'accept', 'Accept']]);
  assert.ok(!texts(r).some(t => /Press/.test(t)));
});

test('a waypoint box being typed into has an accept line of its own', () => {
  const g = plan();
  const v = new F.View('DirectTo', F.el('div.popout-dialog.open'));
  const w = v.add(new F.WaypointInput('MTL', 'Montelimar', 'Ancone'));
  v.element.appendChild(F.groupbox('Ident, Facility, City', w.element));
  const go = v.add(new F.ActionButton('Activate?')); v.element.appendChild(go.element);
  g.service.open(v);
  v.scrollController.gotoIndex(0);
  assert.deepStrictEqual(g.read().lines.map(l => [l.text, l.kind]),
    [['Waypoint: MTL, Montelimar, Ancone', 'edit'], ['Activate?', 'button']]);
  w.input.activate();
  assert.deepStrictEqual(kinds(g.read()), ['edit', 'accept', 'button']);
});

test('Trim Speed is a spin line without the knob hint', () => {
  const g = setup();
  g.service.open(F.menu([new F.PopoutMenuItem('Engine Damage: ON'), new F.PopoutMenuItem('Trim Speed: 1.0 (Scroll w/ inner FMS knob)'),
    new F.PopoutMenuItem('Declutter', { dim: true })], 'EnginePageMenuDialog'));
  assert.deepStrictEqual(g.read().lines.map(l => [l.text, l.kind, l.dim]),
    [['Engine Damage: ON', 'menu', false], ['Trim Speed: 1.0', 'spin', false], ['Declutter', 'menu', true]]);
});

test('V-speeds inside a wrapped list are spin lines named by their row', () => {
  const g = F.start('PFD');
  const v = new F.View('TimerRef', F.el('div.popout-dialog.open'));
  const timer = v.add(new F.DigitsInput([0, 0, 5, 0, 0], [':', '', ':']));
  v.element.appendChild(F.el('div', [F.el('div.timerref-timer-title', 'Timer'), timer.element]));
  const speed = new F.DigitInput(73);
  const row = new F.HardwareUiControl({}, [speed]);
  row.element = F.el('div.timerref-ref-row', [F.el('div.timerref-ref-title', 'Vr'), F.el('div.timerref-ref-value', [speed.element, F.el('span.timerref-ref-unit', 'KT')])]);
  const w = v.add(new F.G1000UiControlWrapper(new F.HwList([row])));
  v.element.appendChild(w.element);
  g.service.open(v);
  const r = g.read();
  assert.equal(r.over, true);
  assert.equal(r.title, 'Timer and References');
  assert.equal(find(r, '0:05:00').kind, 'digits');
  assert.deepStrictEqual([find(r, 'Vr').kind, find(r, 'Vr').text], ['spin', 'Vr: 73 KT']);
});

test('a nearest facility is an item, its frequency a button', () => {
  const g = F.start('MFD');
  const page = new F.View('NearestAirports', F.el('div.mfd-page.open'));
  const apt = (id, brg, dis) => { const n = F.el('div.mfd-nearest-facility-icao', id);
    const c = new F.HwItem(F.el('div.mfd-nearest-facility', [n, F.el('div', brg + '°'), F.el('div', dis + 'NM')]), {}, n); c.icaoEl = F.ref(n); delete c.el; return c; };
  const num = F.el('div.mfd-nearest-airport-frequency-number', '118.700');
  const freq = new F.HwItem(F.el('div.mfd-nearest-airport-frequency', [F.el('div.mfd-nearest-airport-frequency-name', 'TOWER'), num]), {}, num);
  const list = new F.HwList([apt('KPDK', '250', '0.1'), apt('KATL', '220', '12.0')]), freqs = new F.HwList([freq]);
  page.hwRoot = new F.HardwareUiControl({}, [list, freqs]);
  page.uiRoot = F.ref(page.hwRoot); page.facilitiesGroup = F.ref(list); page.frequenciesGroup = F.ref(freqs);   // registered twice
  page.element.appendChild(F.groupbox('Nearest Airports', list.element)); page.element.appendChild(F.groupbox('Frequencies', freqs.element));
  g.service.setPage(page);
  list.registeredControls[1].focus('First');
  const r = g.read();
  assert.deepStrictEqual(r.lines.map(l => [l.text, l.kind, l.cur, l.state]), [
    ['KPDK, 250°, 0.1NM', 'item', false, ''], ['KATL, 220°, 12.0NM', 'item', true, ''], ['TOWER, 118.700', 'button', false, '']]);
});

test('a run of empty catalog slots is one line', () => {
  const g = F.start('MFD');
  const page = new F.View('FlightPlanCatalog', F.el('div.mfd-page.open'));
  const slot = (n, t) => new F.UiControl({}, F.el('div', [F.el('span', String(n)), F.el('div', t)]));
  const list = page.add(new F.List([slot(1, 'KPDK/KCHA'), slot(2, '_ _ _ _/_ _ _ _'), slot(3, '_ _ _ _/_ _ _ _')]));
  page.element.appendChild(list.element);
  g.service.setPage(page);
  assert.deepStrictEqual(g.read().lines.map(l => [l.text, l.kind]), [['1, KPDK/KCHA', 'item'], ['Slots 2 to 3 empty', 'text']]);
});

test('checklist items are check lines, notes are text', () => {
  const g = F.start('MFD');
  const page = new F.View('Da40NgChecklistPage', F.el('div.mfd-page.open'));
  const row = (cls, t) => { const e = F.el('div.Da40-checklist-item-display', F.el(cls, t)); const c = new F.HwItem(e); c.itemRef = F.ref(e); delete c.el; return c; };
  const list = new F.HwList([row('div.Da40-checklist-checkbox.completed', 'Electric master........OFF'), row('div.Da40-checklist-checkbox', 'Fuel pumps.....ON'),
    row('div.Da40-checklist-text', 'If External Power will be used:'), row('div.Da40-checklist-subtitle', '> If ECU A caution persists:')], 'Da40-checklist-display-list');
  page.hwRoot = list; page.listRef2 = F.ref(list);
  page.element.appendChild(F.el('div.Da40-checklist-page-container', [F.el('div.checklist-category', 'NORMAL'), F.el('div.checklist-title', 'BEFORE START'), list.element]));
  g.service.setPage(page);
  const r = g.read();
  assert.deepStrictEqual(r.lines.filter(l => l.id > 0).map(l => [l.text, l.kind, l.state]),
    [['Electric master ... OFF', 'check', 'checked'], ['Fuel pumps ... ON', 'check', 'not checked']]);
  assert.deepStrictEqual(texts(r).filter(t => /^note|^condition/.test(t)), ['note: If External Power will be used:', 'condition: If ECU A caution persists:']);
  assert.ok(texts(r).includes('Checklist: BEFORE START'));
});

/** A checklist page of these rows: [class, words]. The rows as both plugins draw them. */
function checklist(rows) {
  const g = F.start('MFD');
  const page = new F.View('Da40NgChecklistPage', F.el('div.mfd-page.open'));
  const list = new F.HwList(rows.map(([cls, t]) => {
    const e = F.el('div.Da40-checklist-item-display', F.el('div.' + cls, t)), c = new F.HwItem(e);
    c.itemRef = F.ref(e); delete c.el; return c;
  }), 'Da40-checklist-display-list');
  page.hwRoot = list; page.listRef2 = F.ref(list);
  page.element.appendChild(F.el('div.Da40-checklist-page-container', [F.el('div.checklist-category', 'EMERGENCY LANDING  and Other EMERGENCIES'),
    F.el('div.checklist-title', 'LEGEND'), list.element]));
  g.service.setPage(page);
  return g;
}

test('a checklist line is a condition only with its symbol, a heading in bold without one, and no note says it is a warning', () => {
  const sub = 'Da40-checklist-subtitle';
  const cases = [
    [sub, '> If ECU A caution persists:', 'condition: If ECU A caution persists:', ''],
    [sub, '>> If in green range:', 'condition, one of 2: If in green range:', ''],
    [sub + '.indent1', '? If VOLTS LOW caution light still ON:', 'condition level 2: If VOLTS LOW caution light still ON:', ''],
    [sub + '.indent2', '?? During climb:', 'condition level 2, one of 2: During climb:', ''],
    [sub + '.indent3', '# If no success:', 'condition level 3: If no success:', ''],
    [sub, 'RESTART', 'RESTART', 'heading'],
    [sub, 'Clearing procedure:', 'Clearing procedure:', 'heading'],
    [sub, 'I accept the terms and conditions.', 'note: I accept the terms and conditions.', ''],
    ['Da40-checklist-section-title', 'APPROACH', 'APPROACH', 'heading'],
    ['Da40-checklist-warning', 'WARNING: Be prepared for engine fail', 'WARNING: Be prepared for engine fail', ''],
    ['Da40-checklist-note', 'NOTE: Expect failure of the pitot-static-system', 'NOTE: Expect failure of the pitot-static-system', ''],
    ['Da40-checklist-text', 'On final:', 'note: On final:', '']
  ];
  const r = checklist(cases.map(c => c.slice(0, 2))).read();
  // Each once: the page's own text says none of them a second time.
  assert.deepStrictEqual(r.lines.filter(l => !/^Checklist/.test(l.text)).map(l => [l.text, l.kind, l.state, l.id]), cases.map(c => [c[2], 'text', c[3], 0]));
});

test('the checklist lists say what to choose, and which group\'s checklists they are', () => {
  const g = checklist([['Da40-checklist-text', 'On final:']]);
  assert.equal(g.read().opening, '');
  for (const [view, opening, title] of [['Da40NgChecklistCategorySelectionPopup', 'Choose a checklist group', 'Checklist groups'],
    ['Da40ChecklistSelectionPopup', 'Choose a checklist, EMERGENCY LANDING and Other EMERGENCIES', 'Checklists'], ['WptInfo', '', undefined]]) {
    const v = new F.View(view, F.el('div.popout-dialog'));
    g.service.open(v);
    const r = g.read();
    assert.equal(r.opening, opening);
    if (title) assert.equal(r.title, title);
    v.close();
  }
});

test('the same control keeps its id across reads and a new control gets a new one', () => {
  const g = plan();
  const first = find(g.read(), 'MTL').id;
  assert.ok(first > 0);
  assert.equal(find(g.read(), 'MTL').id, first);
  const l = new F.FixInfo('ODF', '010', '20.0', 0);
  const list = g.live[1].registeredControls[1];
  list.register(l); list.element.firstElementChild.appendChild(l.element);
  const now = g.read();
  assert.equal(find(now, 'MTL').id, first);
  assert.ok(find(now, 'ODF').id > first);
});

const RADIOS = [['NAV', '110.30', '109.50'], ['COM', '127.850', '124.850', { tuning: true, transmit: true }]];

test('radios are radioactive or radiostandby on the PFD, and text with state "radio" on the MFD', () => {
  let g = F.start('PFD');
  F.radios(RADIOS);
  assert.deepStrictEqual(g.read().extra.filter(l => /^radio/.test(l.kind)).map(l => [l.text, l.kind, l.state, l.id]), [
    ['NAV 1 active 110.30', 'radioactive', '', 0], ['NAV 1 standby 109.50', 'radiostandby', '', 0],
    ['COM 1 active 127.850, transmitting', 'radioactive', '', 0], ['COM 1 standby 124.850', 'radiostandby', 'tuning', 0]]);
  g = setup();
  F.radios(RADIOS);
  assert.deepStrictEqual(g.read().extra.filter(l => l.state === 'radio').map(l => [l.text, l.kind]), [
    ['NAV 1 active 110.30, standby 109.50', 'text'], ['COM 1 active 127.850, standby 124.850, tuning, transmitting', 'text']]);
});

test('a NAV radio\'s active frequency carries the station it receives, and nothing without one', () => {
  const NAVS = [['NAV', '111.90', '110.50', { ident: 'ISPT', tuning: true }], ['NAV', '113.20', '117.80', { ident: 'ABQ', noSignal: true }]];
  let g = F.start('PFD');
  F.radios(NAVS.concat([['COM', '118.300', '121.900', { transmit: true }]]));
  g.doc.body.appendChild(F.el('div.com-info-box', 'KABQ TOWER'));
  let r = g.read();
  assert.deepStrictEqual(r.extra.filter(l => /^radio/.test(l.kind)).map(l => [l.text, l.state]), [['NAV 1 active 111.90 ISPT', ''], ['NAV 1 standby 110.50', 'tuning'],
    ['NAV 2 active 113.20', ''], ['NAV 2 standby 117.80', ''], ['COM 1 active 118.300, transmitting', ''], ['COM 1 standby 121.900', '']]);
  assert.ok(r.extra.some(l => l.text === 'COM station: KABQ TOWER'));
  // A station coming in is a changed row, which is what makes the window read itself again.
  assert.ok(g.rows().rows.includes('Radio: NAV 1, active 111.90 ISPT, standby 110.50, TUNING'));
  assert.ok(g.rows().rows.includes('Radio: NAV 2, active 113.20, standby 117.80'));
  g = setup();
  F.radios(NAVS);
  assert.deepStrictEqual(g.read().extra.filter(l => l.state === 'radio').map(l => l.text),
    ['NAV 1 active 111.90 ISPT, standby 110.50, tuning', 'NAV 2 active 113.20, standby 117.80']);
  g = F.start('PFD');
  F.radios([['NAV', '111.90', '110.50', { ident: 'ISPT', failed: true }]]);
  assert.equal(g.read().extra[0].text, 'NAV 1 active 111.90, failed');
});

test('the PFD at rest lists its messages, modes and instruments; a window sends them to the second list', () => {
  const g = F.start('PFD');
  g.doc.body.appendChild(F.el('div.cas-display', F.el('div.annunciation.caution', 'PITOT HT OFF')));
  g.doc.body.appendChild(F.el('div.pressure-box', '29.92IN'));
  g.doc.body.appendChild(F.el('div.xpdr-container', [F.el('div', 'XPDR'), F.el('div', '1200'), F.el('div', 'ALT')]));
  let r = g.read();
  assert.equal(r.over, false);
  assert.ok(texts(r).includes('Caution: PITOT HT OFF'));
  assert.equal(find(r, 'Altimeter setting: 29.92').kind, 'baro');
  assert.equal(find(r, 'Transponder: code 1 2 0 0').kind, 'xpdr');
  g.service.open(F.messageDialog('Reset?', [['OK']]));
  r = g.read();
  assert.deepStrictEqual(texts(r), ['OK']);
  assert.ok(r.extra.some(l => l.text === 'Caution: PITOT HT OFF'));
  assert.ok(r.extra.some(l => l.kind === 'baro'));
});

/** The mode strip as the published source draws it (Fma.tsx, FmaApSlot.tsx): a mode, its armed modes and a target, each in its own box. */
function fma(o) {
  const g = F.start('PFD');
  const labels = F.el('div#CenterBarBottomMiddle' + (o.ap ? '.fma-ap-displayed' : ''), [F.el('span.fma-ap-label', 'AP'), F.el('span.fma-yd-label', 'YD')]);
  if (!o.ap) labels.children[0].style.display = 'none';
  if (!o.yd) labels.children[1].style.display = 'none';
  const arrow = g.doc.createElementNS('http://www.w3.org/2000/svg', 'path');
  if (o.arrow) arrow.setAttribute('transform', o.arrow === 'down' ? 'rotate(180,6,10)' : 'rotate(0,6,10)'); else arrow.setAttribute('class', 'hide-element');
  g.doc.body.appendChild(F.el('div#NavComBoxCenter', [
    F.el('div#CenterBarBottomLeft', [F.el('div.lateral-armed-mode', o.latArmed || ''), F.el('div.lateral-active-mode', F.el('span', o.lat || ''))]),
    labels,
    F.el('div.fma-ap-vertical-modes', [F.el('div.activeVerticalMode', F.el('span', o.vert || ' ')), F.el('div.verticalModeArrow', arrow),
      F.el('div.verticalModeValue', o.value || ''), F.el('div.verticalModeUnits', o.units || ''), F.el('div.right', o.armed || ' '), F.el('div.right', o.appr || ' ')])]));
  return g;
}

// `fed` is the one row the CAS watcher speaks the mode changes from: exactly the words it had before the window's lines were split.
for (const [what, o, lines, fed] of [
  ['a speed target is a line of its own', { ap: true, lat: 'HDG', latArmed: 'GPS', vert: 'FLC', armed: 'ALTS', value: '85', units: 'KT' },
    ['Autopilot: AP', 'Lateral: HDG, GPS armed', 'Vertical: FLC, ALTS armed', 'Speed target: 85 KT'], 'Autopilot: AP, HDG, GPS armed, FLC, ALTS armed, target 85 KT'],
  ['a vertical speed stays with its mode', { ap: true, lat: 'GPS', vert: 'VS', armed: 'ALTS', value: '500', units: 'FPM', arrow: 'down' },
    ['Autopilot: AP', 'Lateral: GPS', 'Vertical: VS, target 500 FPM down, ALTS armed'], 'Autopilot: AP, GPS, VS, ALTS armed, target 500 FPM down'],
  ['modes without AP are the flight director\'s', { lat: 'ROL', latArmed: 'LOC', vert: 'ALT', appr: 'GS', value: '3000', units: 'FT' },
    ['Autopilot: FD', 'Lateral: ROL, LOC armed', 'Vertical: ALT, target 3000 FT, GS armed'], 'Autopilot: ROL, LOC armed, ALT, GS armed, target 3000 FT'],
  ['the yaw damper is with the autopilot', { ap: true, yd: true, lat: 'ROL', vert: 'PIT' },
    ['Autopilot: AP, YD', 'Lateral: ROL', 'Vertical: PIT'], 'Autopilot: AP, YD, ROL, PIT'],
  ['nothing on says off and none', {}, ['Autopilot: off', 'Lateral: none', 'Vertical: none'], 'Autopilot: off']
]) {
  test('the PFD\'s mode lines: ' + what, () => {
    const g = fma(o);
    const said = texts(g.read()).filter(t => /^(Autopilot|Lateral|Vertical|Speed target): /.test(t));
    assert.deepStrictEqual(said, lines);
    const rows = g.rows().rows;
    assert.deepStrictEqual(rows.filter(r => /^Autopilot: /.test(r)), [fed]);
    assert.ok(!rows.some(r => /^(Lateral|Vertical|Speed target): /.test(r)), JSON.stringify(rows));
  });
}

/** The PFD's V-speed settings (VSpeedUserSettingManager): [name, label, default, { show, user, fms }]. */
function vspeeds(g, speeds, bugs) {
  const settings = {};
  speeds.forEach(([name, , knots, o]) => Object.assign(settings, { ['vSpeedShow_' + name]: !(o && o.show === false), ['vSpeedDefaultValue_' + name]: knots,
    ['vSpeedUserValue_' + name]: o && o.user !== undefined ? o.user : -1, ['vSpeedFmsValue_' + name]: o && o.fms !== undefined ? o.fms : -1 }));
  const pfd = g.doc.querySelector('wtg1000-pfd');
  pfd.vSpeedSettingManager = {
    vSpeedGroups: new Map([['', { name: '', vSpeedDefinitions: speeds.map(([name, label, defaultValue]) => ({ name, label, defaultValue })) }]]),
    tryGetSetting: n => n in settings ? F.subject(settings[n]) : undefined
  };
  if (bugs) pfd.airframeOptions = { airspeedIndicatorConfig: { vSpeedBugConfigs: bugs.map(name => ({ name })) } };
  return texts(g.read()).filter(t => /^Speed bugs/.test(t));
}

test('the speed bugs give their values from the instrument\'s own settings, the fastest first', () => {
  const DA40 = [['VNE', 'VNE', 172], ['Vg', 'Vg', 88], ['Vy', 'Vy', 90], ['Vx', 'Vx', 72], ['Vr', 'Vr', 67]];
  // The tape is drawn as it is in flight, letters only: nothing is read off it.
  const g = F.start('PFD');
  g.doc.body.appendChild(F.el('div.airspeed-vspeed-bug-container', F.el('div.airspeed-vspeed-bug-icon-label', 'Y')));
  assert.deepStrictEqual(vspeeds(g, DA40), ['Speed bugs: Vne 172, Vy 90, Vg 88, Vx 72, Vr 67']);
  // The pilot's own value stands before the aircraft's, a bug that is off or has no value is left out, and so is a speed with no bug.
  assert.deepStrictEqual(vspeeds(F.start('PFD'), [['Vr', 'Vr', 67, { user: 70 }], ['Vy', 'Vy', 90, { show: false }], ['Vx', 'Vx', 0], ['Vfe', 'Vfe', 110]], ['Vr', 'Vy', 'Vx']),
    ['Speed bugs: Vr 70']);
  assert.deepStrictEqual(vspeeds(F.start('PFD'), [['Vr', 'Vr', 67, { show: false }]]), []);
  assert.ok(!texts(g.read()).some(t => /bugs shown/.test(t)));
  assert.ok(!texts(F.start('PFD').read()).some(t => /^Speed bugs/.test(t)), 'no settings, no row');
});

/** The PFD's airspeed tape: its data source and the DA40-NG's colour bands as read live 2026-12-30, each end a function. */
function tape(ias, trend, o) {
  const g = F.start('PFD'), pfd = g.doc.querySelector('wtg1000-pfd'), at = v => () => ({ value: v });
  const band = (color, from, to) => ({ color, minimum: at(from), maximum: at(to) });
  pfd.airspeedIndicatorDataProvider = { iasKnots: F.subject(ias), iasTrend: F.subject(trend || 0), trendLookahead: F.subject(6), isDataFailed: F.subject(!!(o && o.failed)) };
  pfd.airframeOptions = { airspeedIndicatorConfig: { vSpeedBugConfigs: [], tapeScaleOptions: { minimum: 20, maximum: 999 }, colorRangeDefinitions: [
    band('Red', 20, 59.99999999999985), band('White', 59.99999999999985, 98), band('Green', 66, 98), band('Green', 98, 129), band('Yellow', 129, 172),
    { color: 'BarberPole', minimum: 172, maximum: () => ({ value: F.subject(999) }) }] } };
  const arrow = F.el('div.airspeed-trend');
  if (!trend) arrow.setAttribute('style', 'display: none');
  g.doc.body.appendChild(arrow);
  if (o && o.dark) { const e = F.el('div#Electricity'); e.setAttribute('state', 'off'); g.doc.body.appendChild(e); }
  return g;
}

const BANDS = 'Speed bands: red below 60, white 60 to 98, green 66 to 129, yellow 129 to 172, red and white stripes above 172';
for (const [what, ias, trend, lines] of [
  ['parked, under the scale', 0, 0, ['Airspeed: below 20', BANDS]],
  ['on the roll, speeding up', 40.4, 11.2, ['Airspeed: 40, red', 'Speed trend: 52 in 6 seconds', BANDS]],
  ['the colour goes by the speed said', 59.97, 0, ['Airspeed: 60, white', BANDS]],
  ['braking, the arrow off the bottom (live 2026-12-30)', 22.2, -25, ['Airspeed: 22, red', 'Speed trend: below 20 in 6 seconds', BANDS]],
  ['slowing with flaps', 85, -6, ['Airspeed: 85, white and green', 'Speed trend: 79 in 6 seconds', BANDS]],
  ['cruise, steady', 120, 0, ['Airspeed: 120, green', BANDS]],
  ['too fast', 180, 0, ['Airspeed: 180, red and white stripes', BANDS]]
]) {
  test('the speed tape: ' + what, () =>
    assert.deepStrictEqual(texts(tape(ias, trend).read()).filter(t => /^(Airspeed|Speed trend|Speed bands): /.test(t)), lines));
}

test('no speed tape is made up: failed air data, a dark display, no tape', () => {
  const rows = g => texts(g.read()).filter(t => /^(Airspeed|Speed trend|Speed bands): /.test(t));
  const json = g => JSON.parse(g.A.speedTapeJson());
  assert.deepStrictEqual(rows(tape(85, 0, { failed: true })), ['Airspeed: FAILED']);
  assert.deepStrictEqual(json(tape(85, 0, { failed: true })), { ok: true, failed: true });
  assert.deepStrictEqual(json(tape(85, 0, { dark: true })), { ok: false });
  assert.deepStrictEqual(rows(F.start('PFD')), []);
  assert.deepStrictEqual(json(F.start('PFD')), { ok: false });
});

// The needles as the published source draws them (CourseNeedles, HSIMapCourseDeviation, VerticalDeviation): pictures moved by a
// transform. Read as text they gave "Vertical deviation: G" and nothing for the localizer (ILS 03 ESOK, 2026-10-30).
const moved = (px, down) => 'transform: translate3d(' + (down ? '0px, ' + px : px + 'px, 0') + 'px, 0px);';
function styled(e, style) { if (style) e.setAttribute('style', style); return e; }

function rose(g, source, drawn, px, o) {
  const needle = i => styled(F.el('div.hsi-rose-needle-group', [
    styled(F.el('div.hsi-rose-needle-group'), i !== drawn ? '' : o && o.off ? 'display: none' : o && o.from ? 'transform: rotate3d(0, 0, 1, 180deg);' : ''),
    styled(F.el('div.hsi-rose-needle-group'), i !== drawn ? '' : o && o.off ? 'display: none' : moved(px))]), i === drawn ? '' : 'display: none');
  g.doc.body.appendChild(F.el('div.hsi-rose-container', [F.el('div.course-needles-rotating', [0, 1, 2].map(needle)), F.el('div.hsi-nav-source', source)]));
}

function vdev(g, o) {
  const at = (cls, px) => styled(F.el('div.' + cls), px === undefined ? 'display: none' : moved(px, true));
  g.doc.body.appendChild(F.el('div.verticaldev-box', [
    F.el('div.vertdev-background', [at('vertdev-diamond-deviation', o.live), at('vertdev-diamond-deviation', o.preview), at('vertdev-vnav-deviation', o.vnav)]),
    F.el('div.vertdev-source', 'G'), F.el('div.NO', o.none ? 'NO' : ''), F.el('div.GSGP', o.none ? 'GS' : '')]));
}

const pointers = g => texts(g.read()).filter(t => /pointer|signal|no course|deviation/.test(t));

test('an ILS reads both needles in dots, by the side the pointer is on', () => {
  const g = F.start('PFD');
  rose(g, 'LOC1', 0, 12.8);
  vdev(g, { live: -50 });
  assert.deepStrictEqual(pointers(g), ['Localizer: pointer 0.4 dots right', 'Glideslope: pointer 1.3 dots above']);
});

test('a needle in the middle, one at the end of its scale and one with no signal say so', () => {
  let g = F.start('PFD');
  rose(g, 'LOC2', 1, 0.4);
  vdev(g, { live: 105 });
  assert.deepStrictEqual(pointers(g), ['Localizer: pointer centred', 'Glideslope: pointer at the bottom edge']);
  g = F.start('PFD');
  rose(g, 'LOC1', 0, 0, { off: true });
  vdev(g, { none: true });
  assert.deepStrictEqual(pointers(g), ['Localizer: no signal', 'Vertical deviation: no glideslope signal']);
});

test('a VOR says to or from, and GPS its course, its glidepath and the VNAV path', () => {
  let g = F.start('PFD');
  rose(g, 'VOR1', 0, -80, { from: true });
  assert.deepStrictEqual(pointers(g), ['Course: pointer at the left edge, from']);
  g = F.start('PFD');
  rose(g, 'GPS', 2, -32);
  vdev(g, { preview: 40, vnav: -20 });
  assert.deepStrictEqual(pointers(g), ['Course: pointer 1.0 dots left', 'Glidepath preview: pointer 1.0 dots below', 'Vertical path: pointer 0.5 dots above']);
});

test('the HSI map\'s pointer is read on its own scale, hidden past the left end', () => {
  const map = (style, none) => {
    const g = F.start('PFD');
    g.doc.body.appendChild(F.el('div.hsi-map-container', [F.el('div.hsi-map-nav-src', 'LOC1'), styled(F.el('div.hsi-map-deviation'), style),
      styled(F.el('div.hsi-map-coursedev-nosignal-text', 'NO LOC'), none ? '' : 'display: none')]));
    return pointers(g);
  };
  assert.deepStrictEqual(map(moved(35.25)), ['Localizer: pointer 1.0 dots right']);
  assert.deepStrictEqual(map('display: none'), ['Localizer: pointer at the left edge']);
  assert.deepStrictEqual(map('', true), ['Localizer: no signal']);
});

test('what moves on its own under a heading says so, and only that', () => {
  const g = F.start('PFD');
  g.doc.body.appendChild(F.el('div.cas-display', F.el('div.annunciation.caution', 'PITOT HT OFF')));
  g.doc.body.appendChild(F.el('div.pressure-box', '29.92IN'));
  const r = g.read();
  assert.equal(find(r, 'Caution: PITOT HT OFF').state, 'moving');
  assert.equal(find(r, 'CAS messages: 1').state, '');
  assert.equal(find(r, 'Autopilot: ').state, '');
  assert.equal(find(r, 'Altimeter setting: ').state, '');
});

// The group in front ("FPL - Active Flight Plan") would only delay the page's name on every Page Down.
for (const [drawn, said] of [['Aux - System Setup 1', 'System Setup 1'], ['FPL – Active Flight Plan', 'Active Flight Plan'],
  ['PROC – Approach Loading', 'Approach Loading'], ['Navigation Map', 'Navigation Map']]) {
  test('a page is named without its group: ' + drawn, () => {
    const g = setup();
    g.doc.body.appendChild(F.el('div.nav-data-bar-page-title', drawn));
    assert.equal(g.read().title, said);
  });
}

// The page the MFD starts on. It is a picture with no control, so its list would be empty without the map's own words.
function mapPage(range) {
  const g = F.start('MFD');
  g.service.setPage(new F.View('NavMapPage', F.el('div.mfd-page.open', F.el('div.mfd-navmap',
    [F.el('div.map-range-display', range), F.el('div.map-orientation', 'NORTH UP')]))));
  g.doc.body.appendChild(F.el('div.nav-data-bar', 'GS 0 KT'));
  return g;
}

test('a page that is only a map lists the map\'s own words, and the second list does not repeat them', () => {
  const r = mapPage('25 NM').read();
  assert.deepStrictEqual(texts(r), ['Map orientation: NORTH UP', 'Map range: 25 NM', 'Map detail: all']);
  assert.deepStrictEqual(kinds(r), ['text', 'text', 'text']);
  assert.deepStrictEqual(r.extra.filter(l => l.text.startsWith('Map ')), []);
});

test('an automatic map range is said once on the map page', () => {
  assert.deepStrictEqual(texts(mapPage('AUTO 25 NM').read()), ['Map orientation: NORTH UP', 'Map range: AUTO 25 NM', 'Map detail: all']);
});

test('a page with controls keeps its small map in the second list', () => {
  const g = setup();
  g.page.element.appendChild(F.el('div.map-range-display', '15 NM'));
  const r = g.read();
  assert.ok(!texts(r).some(t => t.startsWith('Map range')));
  assert.ok(r.extra.some(l => l.text === 'Map range: 15 NM'));
});

test('a window open over the map page sends the map to the second list', () => {
  const g = mapPage('25 NM');
  g.service.open(F.messageDialog('Reset?', [['OK']]));
  const r = g.read();
  assert.deepStrictEqual(texts(r), ['OK']);
  assert.ok(r.extra.some(l => l.text === 'Map range: 25 NM'));
});

/**
 * The Navigation Map's own objects as the published source has them (MapSystemContext and its modules). The aeroplane is at 0, 0 heading
 * east, so a minute of longitude is a mile ahead and one of latitude a mile to the left. `legs`: [name, lat, lon, flags].
 */
const MILE = 1 / 60.04;                             // in degrees
function navMap(o) {
  const g = mapPage('25 NM');
  const page = g.service.top(), px = 10 / MILE;     // ten pixels a mile, north up
  const rad = d => d * Math.PI / 180, xyz = (la, lo) => [Math.cos(rad(la)) * Math.cos(rad(lo)), Math.cos(rad(la)) * Math.sin(rad(lo)), Math.sin(rad(la))];
  const s = F.subject, number = n => s({ number: n });
  const at = (o.legs || []).map(l => ({ lat: l[1] * MILE, lon: l[2] * MILE }));
  const legs = (o.legs || []).map(([name, , , flags], i) => {
    const to = at[i], from = at[i - 1] || { lat: 0, lon: -MILE }, a = xyz(from.lat, from.lon), b = xyz(to.lat, to.lon);
    const n = [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]], len = Math.hypot(...n);
    return { name, flags: flags || 0, leg: { fixIcao: '' }, calculated: { initialDtk: undefined, endLat: to.lat, endLon: to.lon,
      flightPath: [{ centerX: n[0] / len, centerY: n[1] / len, centerZ: n[2] / len, startLat: from.lat, startLon: from.lon, endLat: to.lat, endLon: to.lon }] } };
  });
  g.fp = { length: legs.length, activeLateralLeg: 1, getLeg: i => legs[i] };
  g.doc.querySelector('wtg1000-mfd').planner = { hasActiveFlightPlan: () => legs.length > 0, getActiveFlightPlan: () => g.fp };
  g.vars = { 'GPS WP DISTANCE': 12.43, 'GPS WP CROSS TRK': o.off || 0 };
  g.window.SimVar = { GetSimVarValue: n => g.vars[n] };

  g.icons = [new Map(), new Map(), new Map(), new Map()];
  g.intruder = (level, lat, lon, feet, fpm, more) => {
    const intruder = { position: { lat: lat * MILE, lon: lon * MILE }, relativePositionVec: [0, 0, feet * 0.3048], velocityVec: [0, 0, (fpm || 0) / 196.85], isPredictionValid: true };
    g.icons[level].set(intruder, Object.assign({ intruder, isOffScale: false }, more));
    return intruder;
  };
  g.own = { lat: 0, lon: 0 };
  g.modules = { ownAirplaneProps: { position: { get: () => g.own }, hdgTrue: s(90), magVar: s(-10) },
    traffic: { show: s(o.traffic !== false), operatingMode: s(o.mode || 'TAOnly'), alertLevelVisibility: s(15), altitudeRestrictionAbove: number(2700), altitudeRestrictionBelow: number(2700) }, garminTraffic: { showIntruderLabel: s(true) },
    terrain: { terrainMode: s(0) }, nexrad: { showNexrad: s(false) } };
  page.compiledMap = { context: { model: { getModule: k => g.modules[k] }, deadZone: s([0, 56, 0, 0]),
    projection: { getProjectedSize: () => [876, 734], project: (p, out) => { out[0] = 438 + p.lon * px; out[1] = 395 - p.lat * px; return out; } },
    // The real layer's isVisible is one mode change behind: never to be asked.
    getLayer: k => k === 'traffic' ? { isVisible: () => { throw new Error('asked the layer'); }, intruderIcons: g.icons } : undefined,
    waypointRenderer: { registered: new Map() }, airspaceRenderManager: { getRegisteredAirspaces: () => g.airspaces } } };
  g.ctx = page.compiledMap.context;
  g.airspaces = [];
  /** A waypoint the renderer holds: its icon is null while it is not drawn, and 8 is the role of one that is only on the map. */
  g.point = (icao, lat, lon, more, facility) => g.ctx.waypointRenderer.registered.set(icao, Object.assign({ icon: {}, lastRenderedRole: 8,
    waypoint: { location: s({ lat: lat * MILE, lon: lon * MILE }), facility: s(Object.assign({ icao }, facility)) } }, more));
  /** [name, type, floor feet, top feet, top's kind (1 sea level, 2 ground, 3 none), miles ahead, half its width] */
  g.airspace = (name, type, floor, top, kind, ahead, half) => g.airspaces.push({ facility: { id: g.airspaces.length, name, type, minAlt: floor * 0.3048, maxAlt: top * 0.3048,
    minAltType: 1, maxAltType: kind, topLeft: { lat: 5 * MILE, long: (ahead - (half || 5)) * MILE }, bottomRight: { lat: -5 * MILE, long: (ahead + (half || 5)) * MILE } } });
  /** Reads as a later poll does: the clock has moved on. */
  g.later = (ms) => { g.clock = (g.clock || 1e12) + ms; g.window.Date.now = () => g.clock; return g.read(); };
  return g;
}

/** The lines after the range and the detail, without the two pictures at the end. */
const onMap = r => texts(r).slice(2).filter(t => !/^(Terrain|NEXRAD): /.test(t));

// 30 miles ahead, then a turn to the north, then a fix far off the map, then a missed approach.
const ROUTE = [['KLAM', 0, -5], ['SAF', 0, 30], ['ABQ', 25, 30], ['FAR', 300, 30], ['MISS', 5, 5, 2]];

test('the Navigation Map lists its range, the leg, the turn, the route on it and the traffic', () => {
  const g = navMap({ legs: ROUTE, off: 0.31 });
  g.intruder(0, -1.5, 2.6, 480);
  g.intruder(2, 0, 5, -1240, -900);
  assert.deepStrictEqual(texts(g.read()), ['Map: range 25 NM, north up', 'Map detail: all', 'Active leg: KLAM to SAF, 12.4 NM', 'Off route: 0.3 NM left',
    'Next turn: at SAF, left 90° to 010', 'ABQ, 39.1 NM, 40° left',
    "12 o'clock, 5.0 NM, 1200 feet below, descending, traffic advisory", "1 o'clock, 3.0 NM, 500 feet above", 'Terrain: off', 'NEXRAD: off']);
  assert.ok(texts(g.read()).every(t => t.length <= 70));
});

test('what is not so is not said: on the route, no plan, traffic off or none', () => {
  assert.deepStrictEqual(onMap(navMap({ legs: ROUTE.slice(0, 2), off: 0.04, traffic: false }).read()), ['Active leg: KLAM to SAF, 12.4 NM', 'Traffic: off']);
  assert.deepStrictEqual(onMap(navMap({}).read()), ['Active leg: none', 'Traffic: none']);
  assert.ok(texts(navMap({ legs: ROUTE, off: -1.2 }).read()).includes('Off route: 1.2 NM right'));
});

test('a traffic system that looks for nothing says so, whatever icons it still holds', () => {
  for (const mode of ['Standby', 'Off', 'Failed', 'Test']) {
    const g = navMap({ mode });
    g.intruder(0, 0, 4, 500);
    assert.deepStrictEqual(onMap(g.read()).slice(1), ['Traffic: ' + mode.toLowerCase()]);
  }
  const g = navMap({ mode: 'Standby' });
  g.intruder(0, 0, 4, 500);
  g.read();
  g.modules.traffic.operatingMode.set('TAOnly');                       // airborne
  assert.deepStrictEqual(onMap(g.later(5000)).slice(1), ["12 o'clock, 4.0 NM, 500 feet above"]);
});

test('traffic is what the map draws: its altitude band, its label setting, its edge, and nothing off scale', () => {
  const g = navMap({ traffic: true });
  g.intruder(0, 0, 4, 2800);                         // above the band
  g.intruder(3, 0, 4, 2800);                         // an advisory is drawn whatever its altitude
  g.intruder(1, 0, 60, 0);                           // off the map
  g.intruder(1, 0, 3, 0, 0, { isOffScale: true });
  g.intruder(1, 0, -4, 20);
  assert.deepStrictEqual(onMap(g.read()).slice(1), ["12 o'clock, 4.0 NM, 2800 feet above, resolution advisory", "6 o'clock, 4.0 NM, same altitude"]);
  g.modules.garminTraffic.showIntruderLabel.set(false);
  assert.deepStrictEqual(onMap(g.later(5000)).slice(1),["12 o'clock, 4.0 NM, resolution advisory", "6 o'clock, 4.0 NM"]);
});

test('a line on the map keeps its number while the list is sorted anew, and is no control', () => {
  const g = navMap({ legs: ROUTE });
  const a = g.intruder(0, 0, 3, 500), b = g.intruder(0, 0, 6, 1000);
  const idAt = (r, feet) => find(r, feet).id;
  let r = g.later(0);
  const ids = [idAt(r, '500 feet'), idAt(r, '1000 feet'), find(r, 'ABQ').id];
  assert.ok(ids.every(i => i < 0) && new Set(ids).size === 3, JSON.stringify(ids));
  [a.position.lon, b.position.lon] = [b.position.lon, a.position.lon];
  r = g.later(3000);
  assert.deepStrictEqual([idAt(r, '500 feet'), idAt(r, '1000 feet'), find(r, 'ABQ').id], ids);
  assert.ok(texts(r).indexOf("12 o'clock, 3.0 NM, 1000 feet above") < texts(r).indexOf("12 o'clock, 6.0 NM, 500 feet above"));
  assert.deepStrictEqual(g.act(ids[0], 'ent'), { ok: false, why: 'gone' });
  // What flies by itself never answers a key; the range does.
  assert.deepStrictEqual(r.lines.filter(l => l.state !== 'moving').map(l => l.text), ['Map: range 25 NM, north up', 'Map detail: all', 'Terrain: off', 'NEXRAD: off']);
});

test('airports, navaids, airspaces, then fixes, nearest first, only what is drawn and on the map', () => {
  const g = navMap({ legs: ROUTE });
  g.point('W      NELLO', 0, 8);
  g.point('A      KSAF ', -5, 10);
  g.point('A      KLAM ', 0, 6.2);
  g.point('VK2    TAS  ', 0, -12);
  g.point('N      ABC  ', 3, 0);
  g.point('U      USR1 ', 0, 4);
  g.point('A      KFAR ', 0, 90);                    // off the map
  g.point('A      KSML ', 0, 2, { icon: null });     // left out by its size at this range
  g.airspace('AEG', 5, 0, 3000, 1, 5);
  g.ctx.waypointRenderer.registered.set('runway', { icon: {}, lastRenderedRole: 8, waypoint: {} });
  assert.deepStrictEqual(texts(g.read()).slice(6), ['Airport KLAM, 6.2 NM ahead', 'Airport KSAF, 11.2 NM, 27° right', 'VOR TAS, 12.0 NM behind',
    'NDB ABC, 3.0 NM, 90° left', 'AEG, class D, to 3000 feet', 'Fix NELLO, 8.0 NM ahead', 'User waypoint USR1, 4.0 NM ahead', 'Terrain: off', 'NEXRAD: off']);
  assert.ok(find(g.read(), 'KSAF').id < 0);
});

test('an ident is cut from its key\'s columns, whichever form the facility carries', () => {
  const g = navMap({});
  g.point('WK2KABQMACOL', 0, 1);                     // both as read at KABQ
  g.point('NK2KAEGAE   ', 0, 2);
  g.point('WK2KABQAB', 0, 3);
  g.point('WK2KABQ    RIVRR   ', 0, 4);              // the longer form: eight columns each for the airport and the ident
  g.point('', 0, 5, {}, { icaoStruct: { type: 'W', region: 'K2', airport: 'KABQ', ident: 'CURLY' } });
  assert.deepStrictEqual(onMap(g.read()).slice(2), ['NDB AE, 2.0 NM ahead', 'Fix MACOL, 1.0 NM ahead', 'Fix AB, 3.0 NM ahead', 'Fix RIVRR, 4.0 NM ahead',
    'Fix CURLY, 5.0 NM ahead']);
});

test('an airport is named by the symbol the map gives it', () => {
  const g = navMap({});
  g.point('A      NM11 ', 0, 1, {}, { airportClass: 4, airportPrivateType: 3 });
  g.point('A      KQC86', 0, 2, {}, { airportClass: 4, airportPrivateType: 1 });
  g.point('A      NM77 ', 0, 3, {}, { airportClass: 2, airportPrivateType: 3 });
  g.point('A      KIKR ', 0, 4, {}, { airportClass: 1, airportPrivateType: 2 });
  g.point('A      KAEG ', 0, 5, {}, { airportClass: 1, airportPrivateType: 1 });
  g.point('A      KXXX ', 0, 6, {}, { airportClass: 1, airportPrivateType: 0 });
  assert.deepStrictEqual(onMap(g.read()).slice(2), ['Heliport NM11, 1.0 NM ahead', 'Heliport KQC86, 2.0 NM ahead', 'Private airport NM77, 3.0 NM ahead',
    'Military airport KIKR, 4.0 NM ahead', 'Airport KAEG, 5.0 NM ahead', 'Airport KXXX, 6.0 NM ahead']);
});

test('a flight plan waypoint already passed is listed like any other, and one still ahead only on the route', () => {
  // As at KABQ: the plan began at ABQ, a VOR the map draws in its flight plan role, and has gone on.
  const g = navMap({ legs: [['ABQ', 0, -7], ['SAF', 0, 30], ['ANTON', 10, 30], ['MISS', 5, 5, 2]] });
  g.point('VK2    ABQ  ', 0, -7, { lastRenderedRole: 4 });
  g.point('VK2    SAF  ', 0, 30, { lastRenderedRole: 2 });
  g.point('WK2    ANTON', 10, 30, { lastRenderedRole: 4 });
  g.point('WK2    MISS ', 5, 5, { lastRenderedRole: 4 });
  g.point('NK2    SAF  ', -20, 0);                   // another SAF, 36 miles from the leg's
  assert.deepStrictEqual(onMap(g.read()), ['Active leg: ABQ to SAF, 12.4 NM', 'Next turn: at SAF, left 90° to 010', 'ANTON, 31.6 NM, 18° left', 'Traffic: none',
    'VOR ABQ, 7.0 NM behind', 'NDB SAF, 20.0 NM, 90° right', 'Fix MISS, 7.1 NM, 45° left']);
});

test('one airspace from three sources is one line by its plainest name, and two with the same limits stay two', () => {
  const g = navMap({});
  g.airspace('ALBUQUERQUE INTL AIRPORT', 4, 6900, 9400, 1, 10);
  g.airspace('ASW NM C ALBUQUERQUE INTL (C)', 4, 6900, 9400, 1, 10.3);
  g.airspace('ALBUQUERQUE', 4, 6900, 9400, 1, 9.9, 5.2);
  g.airspace('ALBUQUERQUE INTL AIRPORT', 4, 0, 9400, 1, 10, 2.5);
  g.airspace('ALBUQUERQUE', 4, 0, 9400, 1, 10, 2.5);
  g.airspace('SANTA FE', 4, 6900, 9400, 1, 25);      // the same limits somewhere else
  g.airspace('INNER', 4, 6900, 9400, 1, 10, 1);      // and inside the first
  assert.deepStrictEqual(onMap(g.read()).slice(2), ['ALBUQUERQUE, class C, 6900 to 9400 feet', 'ALBUQUERQUE, class C, to 9400 feet',
    'INNER, class C, 6900 to 9400 feet', 'SANTA FE, class C, 6900 to 9400 feet']);
  const id = find(g.read(), 'ALBUQUERQUE, class C, 6900').id;
  g.airspaces.reverse();
  assert.equal(find(g.later(9000), 'ALBUQUERQUE, class C, 6900').id, id, 'whatever order they come in');
});

test('an airspace drawn in halves by one source and whole by another is one', () => {
  const g = navMap({});
  g.airspace('ABQ', 4, 0, 9400, 1, 7.5, 2.5);
  g.airspace('ABQ', 4, 0, 9400, 1, 12.5, 2.5);
  g.airspace('ALBUQUERQUE', 4, 0, 9400, 1, 10, 5);
  assert.deepStrictEqual(onMap(g.read()).slice(2), ['ABQ, class C, to 9400 feet']);
});

test('an airspace is its name, its class and its limits, once, and only on the map', () => {
  const g = navMap({ legs: ROUTE });
  g.airspace('ABQ', 4, 0, 9400, 1, 10);
  g.airspace('ABQ', 4, 0, 9400, 1, 12);              // another part with the same limits
  g.airspace('ABQ', 4, 6500, 9400, 1, 20);
  g.airspace('AEG', 5, 0, 3000, 2, 5);
  g.airspace('R-5111', 15, 13000, 0, 3, 5);
  g.airspace('FAR', 5, 0, 3000, 1, 200);
  assert.deepStrictEqual(onMap(g.read()).slice(4), ['ABQ, class C, 6500 to 9400 feet', 'ABQ, class C, to 9400 feet', 'AEG, class D, to 3000 feet above ground',
    'R-5111, restricted, from 13000 feet, no top']);
});

test('the pictures say only whether they are drawn', () => {
  const g = navMap({});
  g.modules.terrain.terrainMode.set(1);
  g.modules.nexrad.showNexrad.set(true);
  assert.deepStrictEqual(texts(g.read()).slice(-2), ['Terrain: on, not read', 'NEXRAD: on, not read']);
});

test('the waypoints keep a slower beat, until the G1000 has found more of them', () => {
  const g = navMap({});
  const airports = r => texts(r).filter(t => /^Airport/.test(t));
  g.point('A      KLAM ', 0, 6);
  g.later(0);
  g.own = { lat: 0, lon: 1 * MILE };
  assert.deepStrictEqual(airports(g.later(3000)), ['Airport KLAM, 6.0 NM ahead']);
  assert.deepStrictEqual(airports(g.later(2500)), ['Airport KLAM, 5.0 NM ahead']);
  g.point('A      KSAF ', 0, 21);
  assert.equal(airports(g.later(2100)).length, 2);
});

test('six hundred waypoints are read in a moment', () => {
  const g = navMap({});
  for (let i = 0; i < 600; i++) g.point('WK2KABQF' + i, (i % 25) - 12, Math.floor(i / 25) - 12);
  const from = process.hrtime.bigint();
  const found = g.A.Map.points(g.ctx, { lat: 0, lon: 0, hdg: 90 }, 'WU');
  assert.equal(found.length, 600);
  assert.ok(Number(process.hrtime.bigint() - from) / 1e6 < 200);
});

test('the map is read again only after two seconds, or at once when its range changes', () => {
  const g = navMap({ legs: ROUTE });
  g.later(0);
  g.vars['GPS WP DISTANCE'] = 11;
  assert.ok(texts(g.later(1000)).includes('Active leg: KLAM to SAF, 12.4 NM'));
  assert.ok(texts(g.later(1100)).includes('Active leg: KLAM to SAF, 11.0 NM'));
  g.vars['GPS WP DISTANCE'] = 10;
  g.doc.querySelector('.map-range-display').textContent = '50 NM';
  const t = texts(g.later(100));
  assert.ok(t.includes('Map: range 50 NM, north up') && t.includes('Active leg: KLAM to SAF, 10.0 NM'), JSON.stringify(t));
});

test('a part of the map that cannot be read says so and takes nothing else with it', () => {
  const g = navMap({ legs: ROUTE });
  g.fp.getLeg = () => { throw new Error('changed'); };
  g.ctx.waypointRenderer = undefined;
  assert.deepStrictEqual(onMap(g.read()), ['Route: not available', 'Traffic: none', 'Airports and navaids: not available', 'Fixes: not available']);
});

test('the softkeys carry their number and whether they are dimmed', () => {
  const g = setup();
  F.softkeys(['Engine', '', 'Activate*']);
  assert.deepStrictEqual(g.read().softkeys, [{ n: 1, label: 'Engine', dim: false }, { n: 2, label: '', dim: false }, { n: 3, label: 'Activate', dim: true }]);
});

test('a softkey with a light says whether it is lit, and one without says nothing', () => {
  const g = setup();
  F.softkeys(['Traffic+', 'Topo-', 'Terrain+*', 'Back']);
  assert.deepStrictEqual(g.read().softkeys, [{ n: 1, label: 'Traffic', dim: false, lit: true }, { n: 2, label: 'Topo', dim: false, lit: false },
    { n: 3, label: 'Terrain', dim: true, lit: true }, { n: 4, label: 'Back', dim: false }]);
});

test('the Alerts key glows while it has messages, and reads lit', () => {
  const g = setup();
  F.softkeys(['Nearest', 'Alerts']);
  g.doc.querySelectorAll('.softkey-tab')[1].classList.add('highlighted');
  assert.deepStrictEqual(g.read().softkeys.map(k => k.label), ['Nearest', 'Alerts, lit']);
});

test('a dark screen reads dark with no lines', () => {
  const g = setup();
  F.softkeys(['Engine']);
  const e = F.el('div#Electricity'); e.setAttribute('state', 'off'); g.doc.body.appendChild(e);
  const r = g.read();
  assert.deepStrictEqual([r.ok, r.dark, r.lines, r.softkeys, r.extra], [true, true, [], [], []]);
});

test('the start-up screen reads startup with one accept line', () => {
  const g = F.start('MFD');
  g.doc.body.appendChild(F.el('div.startup-confirm-screen', [F.el('div', 'Navigation database expires 21-JAN-27'), F.el('div', 'Press ENT or rightmost softkey to continue')]));
  const r = g.read();
  assert.equal(r.startup, true);
  assert.equal(r.lines.filter(l => l.kind === 'accept').length, 1);
  assert.equal(r.lines[r.lines.length - 1].kind, 'accept');
  assert.ok(r.lines[0].text.includes('expires 21'));
});

test('an empty reference does not break the read', () => {
  const g = setup();
  g.page.someRef = F.ref();
  g.service.open(F.choiceList(['A', 'B'], 0)).otherRef = F.ref();
  const r = g.read();
  assert.equal(r.ok, true);
  assert.equal(r.lines.length, 2);
  assert.doesNotThrow(() => g.A.M.f2Roots(g.A.M.view()));
});

test('the page selector over a page still reads the page', () => {
  const g = setup();
  g.service.open(F.menu([new F.PopoutMenuItem('Navigation Map')], 'PageSelect'));
  const r = g.read();
  assert.equal(r.over, false);
  assert.equal(r.view, 'SystemSetupPage');
  assert.ok(find(r, 'Temperature: Celsius').id > 0);
});

// The three windows below are the PFD's own markup, read off the display.
test('the timer window names its timer, its direction and the minimums', () => {
  const g = F.start('PFD');
  const v = new F.View('TimerRef', F.el('div.popout-dialog.open'));
  const timer = v.add(new F.DigitsInput([0, 0, 0, 0, 0], [':', '', ':'])), way = v.add(new F.SelectControl(['Up', 'Dn'], 'Up'));
  const on = v.add(new F.ArrowToggle(['Off', 'Baro'], 0)), feet = v.add(new F.NumberInput(500));
  timer.element.firstElementChild.classList.add('timerref-timer-container');
  way.element.classList.add('timerref-timer-updown');
  on.element.classList.add('timerref-mins-toggle');
  v.element.appendChild(F.el('div.timerref-container', [F.el('div.timerref-timer-title', 'Timer'), timer.element, way.element,
    F.el('div.timerref-mins-title', 'MINS'), on.element, F.el('div.timerref-mins-value', feet.element)]));
  g.service.open(v);
  assert.deepStrictEqual(g.read().lines.filter(l => l.id > 0).map(l => [l.text, l.kind]),
    [['Timer: 0:00:00', 'digits'], ['Timer direction: Up', 'combo'], ['Minimums: Off', 'spin'], ['Minimums altitude: 500', 'spin']]);
});

test('the ADF window names both frequencies, the modes and the volume', () => {
  const g = F.start('PFD');
  const v = new F.View('ADFDME', F.el('div.popout-dialog.open'));
  const adf = v.add(new F.DigitsInput([1, 4, 0, 0, 0], ['', '', '', '.'])); adf.props.adfInputSubject = {};
  adf.element.firstElementChild.classList.add('ADFDME-standby-adf');
  const mode = v.add(new F.ArrowToggle(['ANT', 'ADF'], 1)), dme = v.add(new F.ArrowToggle(['NAV1', 'NAV2'], 0));
  mode.element.classList.add('ADFDME-adf-select-toggle'); dme.element.classList.add('ADFDME-dme-select-toggle');
  [F.el('h1', 'ADF/DME TUNING'), F.el('div.ADFDME-adf-row1', [F.el('div', 'ADF'), F.el('div.ADFDME-active-adf', '890.0'), F.el('div', adf.element)]),
    F.el('div.ADFDME-adf-row2', [F.el('div', 'MODE'), mode.element, F.el('div', 'VOL'), F.el('div.cyan', '100%')]),
    F.el('div.ADFDME-dme-row1', [F.el('div', 'DME'), F.el('div', 'MODE'), F.el('div', dme.element)]),
    F.el('div.ADFDME-ent-transfer', 'ENT TO TRANSFER')].forEach(x => v.element.appendChild(x));
  g.service.open(v);
  assert.deepStrictEqual(texts(g.read()), ['ADF standby: 1400.0', 'ADF, swap active and standby', 'ADF mode: ADF', 'DME mode: NAV1', 'ADF active: 890.0', 'ADF volume: 100%']);
});

test('each backlight line says which light it is', () => {
  const g = F.start('PFD');
  const v = new F.View('PFDSetup', F.el('div.popout-dialog.open'));
  ['PFD', 'MFD'].forEach(name => {
    const what = v.add(new F.ArrowToggle([name + ' Display', name + ' Key'], 0)), mode = v.add(new F.SelectControl(['Auto', 'Manual'], 'Auto'));
    v.element.appendChild(F.el('div.pfd-setup-row', [F.el('div.pfd-setup-mode-toggle', what.element),
      F.el('div.pfd-setup-item-block', [F.el('div.pfd-setup-mode-switch', mode.element)])]));
  });
  g.service.open(v);
  assert.deepStrictEqual(g.read().lines.filter(l => l.id > 0).map(l => [l.text, l.kind]), [['Light: PFD Display', 'spin'], ['PFD Display mode: Auto', 'combo'],
    ['Light: MFD Display', 'spin'], ['MFD Display mode: Auto', 'combo']]);
});

test('a list entry that keeps no element is the row at its place, and none is guessed when the counts differ', () => {
  const g = F.start('MFD');
  g.service.setPage(F.setupPage('Da40NgChecklistPage', []));
  const v = new F.View('Da40NgChecklistCategorySelectionPopup', F.el('div.popout-dialog.open'));
  const items = ['EMERGENCY', 'NORMAL'].map(t => { const i = new F.HwItem(F.el('div.checklist-category-selection-item', t)); delete i.el; return i; });
  const list = new F.HwList(items, 'Da40-checklist-category-selection-list');
  v.hwRoot = list; v.uiRoot = F.ref(list); v.element.appendChild(list.element);
  g.service.open(v);
  items[1].focus('First');
  assert.deepStrictEqual(g.read().lines.map(l => [l.text, l.kind, l.state, l.cur]), [['EMERGENCY', 'item', 'pick', false], ['NORMAL', 'item', 'pick', true]]);
  list.itemsContainer.instance.appendChild(F.el('div', 'EXTRA'));
  assert.equal(g.read().lines.filter(l => l.kind === 'item').length, 0);
});

test('page text that only repeats a control is left out, and what the G1000 has not filled in', () => {
  const g = F.start('MFD');
  const page = new F.View('VorInformation', F.el('div.mfd-page.open'));
  const w = page.add(new F.WaypointInput('KPDK', 'Dekalb-Peachtree', 'Atlanta GE'));
  page.element.appendChild(F.groupbox('VOR', w.element));
  page.element.appendChild(F.groupbox('Location', F.el('div', "undefined, _, blankblank', _, blankblank'")));
  page.element.appendChild(F.groupbox('Information', F.el('div', 'High Altitude')));
  g.service.setPage(page);
  const t = texts(g.read());
  assert.equal(t.filter(x => /KPDK/.test(x)).length, 1, JSON.stringify(t));
  assert.ok(!t.some(x => /blankblank|undefined|^VOR:|^Location:/.test(x)), JSON.stringify(t));
  assert.ok(t.includes('High Altitude'), JSON.stringify(t));
});

test('an empty list, a control that draws nothing and a whole box are no lines', () => {
  const g = F.start('MFD');
  const page = new F.View('NearestVors', F.el('div.mfd-page.open'));
  const info = new F.HardwareUiControl();
  info.content = F.ref(F.el('div', F.groupbox('Information', F.el('div', 'ATLANTA GA'))));
  page.hwRoot = new F.HardwareUiControl({}, [new F.HwList([]), new F.HardwareUiControl(), info]);
  page.uiRoot = F.ref(page.hwRoot);
  page.element.appendChild(info.content.instance);
  g.service.setPage(page);
  const r = g.read();
  assert.deepStrictEqual(r.lines.filter(l => l.kind !== 'text'), []);
  assert.ok(texts(r).includes('ATLANTA GA'), JSON.stringify(texts(r)));
});

test('the checklist page\'s boxes and its next button are named though the model hands back no element', () => {
  const g = F.start('MFD');
  const page = new F.View('Da40NgChecklistPage', F.el('div.mfd-page.open'));
  const e = F.el('div.Da40-checklist-item-display', F.el('div.Da40-checklist-checkbox', 'Fuel pumps.....ON'));
  const list = new F.HwList([new F.HwItem(e)], 'Da40-checklist-display-list');
  page.hwRoot = new F.HardwareUiControl({}, [new F.HardwareUiControl(), new F.HardwareUiControl(), list, new F.HardwareUiControl()]);
  page.uiRoot = F.ref(page.hwRoot);
  page.element.appendChild(F.el('div.Da40-checklist-page-container', [F.el('div.checklist-category', 'NORMAL'), F.el('div.checklist-title', 'BEFORE START'),
    list.element, F.el('div.Da40-next-checklist-label', 'Go to Next Checklist?')]));
  g.service.setPage(page);
  const r = g.read();
  assert.deepStrictEqual(r.lines.map(l => [l.text, l.kind]), [['Checklist group: NORMAL', 'combo'], ['Checklist: BEFORE START', 'combo'],
    ['Fuel pumps ... ON', 'check'], ['Go to Next Checklist?', 'button']]);
});

// ---- the segment of the leg being flown (A.M.activeLeg), for the passing call and Ctrl+W

/** The plan of KSAF to KABQ on V263 and the ILS 08. FmsUtils here gives a name's parts as garminsdk's does. */
function route(o) {
  const g = F.start('PFD'), asked = g.asked = [];
  const icao = ident => ({ type: 'A', region: '', airport: '', ident });
  const airports = {
    KSAF: { departures: [{ name: 'POAKE3' }] }, KABQ: { arrivals: [{ name: 'LZZRD4' }],
      approaches: [{ type: 'ILS', runway: '08' }, { type: 'RNAV', subtype: 'GPS', suffix: 'Y', runway: '08', flags: 'LPV' }] }
  };
  const segments = [['Departure', undefined, ['RW33', 'SAF']], ['Enroute', undefined, ['HEGMI']], ['Enroute', 'V263.ABQ', ['ZIASE', 'ABQ']],
    ['Arrival', undefined, ['LZZRD']], ['Approach', undefined, ['CMSTR', 'RW08', 'MISSD']], ['Destination', undefined, ['KABQ']], ['RandomDirectTo', undefined, ['PNM']]];
  const legs = segments.flatMap(([, , names], i) => names.map(name => ({ name, i })));
  const plan = g.plan = { activeLateralLeg: 0, length: legs.length, getLeg: n => legs[n], getSegmentIndex: n => legs[n].i,
    getSegment: i => ({ segmentType: segments[i][0], airway: segments[i][1] }), originAirportIcao: icao('KSAF'), destinationAirportIcao: icao('KABQ'),
    procedureDetails: Object.assign({ departureIndex: 0, arrivalIndex: 0, arrivalFacilityIcaoStruct: icao('KABQ'), approachIndex: 0, approachTransitionIndex: 0 }, o) };
  g.inst = g.doc.querySelector('wtg1000-pfd');
  g.inst.planner = { hasActiveFlightPlan: () => true, getActiveFlightPlan: () => plan };
  g.inst.fms = { facLoader: { getFacility: (type, i) => { asked.push(type + ' ' + i.ident); return g.fails ? Promise.reject(new Error('no')) : Promise.resolve(airports[i.ident]); } } };
  g.window.msfssdk = { FacilityType: { Airport: 'APT' } };
  g.window.garminsdk = { FmsUtils: { getApproachFromPlan: (p, a) => a.approaches[p.procedureDetails.approachIndex], getApproachNameAsParts: a => a,
    isVtfApproachLoaded: p => p.procedureDetails.approachTransitionIndex === -1 } };
  g.fly = name => { plan.activeLateralLeg = legs.findIndex(l => l.name === name); return g.A.M.activeLeg(); };
  g.loaded = async () => { g.A.M.activeLeg(); await new Promise(r => setImmediate(r)); };
  return g;
}

test('a leg comes with the leg before it and the short name of its own segment, from one read', async () => {
  const g = route();
  assert.equal(g.fly('HEGMI'), 'SAF|HEGMI|', 'plain Enroute is no name');
  assert.equal(g.fly('CMSTR'), 'LZZRD|CMSTR|?', 'the airport is still being loaded');
  await g.loaded();
  assert.equal(g.fly('SAF'), 'RW33|SAF|POAKE3');
  assert.equal(g.fly('ZIASE'), 'HEGMI|ZIASE|V263');
  assert.equal(g.fly('LZZRD'), 'ABQ|LZZRD|LZZRD4');
  assert.equal(g.fly('CMSTR'), 'LZZRD|CMSTR|ILS 08');
  assert.equal(g.fly('MISSD'), 'RW08|MISSD|ILS 08', 'a missed approach leg is in the approach');
  assert.equal(g.fly('KABQ'), 'MISSD|KABQ|');
  assert.equal(g.fly('PNM'), 'KABQ|PNM|', 'an off-route Direct-To');
  assert.deepStrictEqual(g.asked, ['APT KSAF', 'APT KABQ'], 'each airport is loaded once');
});

test('the approach\'s name is spaced, without the minimums, and says vectors to final', async () => {
  const g = route({ approachIndex: 1, approachTransitionIndex: -1 });
  await g.loaded();
  assert.equal(g.fly('CMSTR'), 'LZZRD|CMSTR|VTF RNAV GPS Y 08');
  g.plan.procedureDetails.approachTransitionIndex = 0;
  assert.equal(g.fly('CMSTR'), 'LZZRD|CMSTR|RNAV GPS Y 08');
});

test('no procedure is no name, and an airport that cannot be loaded is unknown, not none', async () => {
  let g = route({ departureIndex: -1, approachIndex: -1 });
  await g.loaded();
  assert.equal(g.fly('SAF'), 'RW33|SAF|', 'Origin - KSAF');
  assert.equal(g.fly('CMSTR'), 'LZZRD|CMSTR|');
  g = route();
  g.fails = true;
  await g.loaded();
  assert.equal(g.fly('CMSTR'), 'LZZRD|CMSTR|?');
  delete g.inst.fms;
  g.installAgain();
  assert.equal(g.fly('CMSTR'), 'LZZRD|CMSTR|?', 'the names still come');
  g.inst.planner.hasActiveFlightPlan = () => false;
  assert.equal(g.A.M.activeLeg(), '||');
});

// ------------------------------------------------------------------ what waits to be acknowledged

/** The CAS window as the source draws it: the new messages' list, a divider, the acknowledged ones' list. */
function casWindow(fresh, acked) {
  const g = F.start('PFD');
  const list = rows => F.el('div.cas-display', rows.map(([cls, t]) => F.el('div.annunciation.' + cls, t)));
  g.doc.body.appendChild(F.el('div.annunciations', [list(fresh), F.el('div.annunciations-divider'), list(acked)]));
  g.waits = () => g.rows().rows.filter(r => r.startsWith('CAS to acknowledge'));
  return g;
}

test('the most urgent message not acknowledged is a row of its own, whatever menu the softkeys show', () => {
  let g = casWindow([['caution.new', 'L FUEL LOW'], ['advisory', 'FUEL XFER']], [['warning.acked', 'OIL PRES LO']]);
  assert.deepStrictEqual(g.waits(), ['CAS to acknowledge: Caution']);
  g = casWindow([['caution.new', 'L FUEL LOW'], ['warning.new', 'OIL PRES LO']], []);
  assert.deepStrictEqual(g.waits(), ['CAS to acknowledge: Warning']);
  // The source marks only a caution or a warning "new": an advisory is known by the list it is in.
  g = casWindow([['advisory', 'FUEL XFER']], [['caution.acked', 'L FUEL LOW']]);
  assert.deepStrictEqual(g.waits(), ['CAS to acknowledge: Advisory']);
  // The G1000 does not count a safe-op message, so neither does the key.
  g = casWindow([['safe-op', 'GLOW ON']], [['caution.acked', 'L FUEL LOW'], ['advisory', 'FUEL XFER']]);
  assert.deepStrictEqual(g.waits(), []);
});

test('acknowledging sends the Alerts key\'s own event, and only while something waits', () => {
  const g = casWindow([['caution.new', 'L FUEL LOW']], []), sent = [];
  assert.equal(g.A.acknowledge(), 'not available');
  g.doc.querySelector('wtg1000-pfd').g1000ControlPublisher = { publishEvent: (e, v) => sent.push([e, v]) };
  assert.equal(g.A.acknowledge(), 'ok');
  assert.deepStrictEqual(sent, [['pfd_alert_push', true]]);
  g.doc.querySelector('.annunciation').className = 'annunciation caution acked';
  assert.equal(g.A.acknowledge(), 'nothing');
  assert.equal(sent.length, 1);
});

// ---- the Engine page: what changes on its own there, told by the element a line came from (DA40G-2)

/** The calculator, the same on both variants: a field each with label and value, the one the keys set first. */
const calculator = v => F.el('div.fuel-calculator-container', [F.el('div.fuel-calculator-label', 'Fuel Calculator'),
  ...[['Gallons Remain', v.remain], ['Gallons Used', v.used], ['Endurance', v.endurance], ['Range NM', v.range]]
    .map(([label, value]) => F.el('div.fuel-calculator-field', [F.el('div.field-label', label), F.el('div.field-value', value)]))]);
const dial = (label, value) => F.el('div.dial-gauge-parent', [F.el('div.dial-gauge-label-center', label), F.el('div.dial-gauge-value-center', value)]);
const gauge = (label, value) => F.el('div.engine-page-gauge', [F.el('div.gauge-label', label), F.el('div.gauge-value', value)]);
const gaugeBox = (name, title, kids) => F.el('div.' + name + '-container', [F.el('div.' + name + '-container-label', title), ...kids]);

const NG = { key: 'Da40NgEnginePage', cls: 'da40ng-engine-page', kids: v => [
  F.el('div.dials', [dial('Load %', v.load), dial('Oil bar', v.oil)]), F.el('div.total-service-container', 'Total Service: ' + v.hours),
  gaugeBox('fluids', 'Fluids', [gauge('Coolant °C', v.coolant)]), gaugeBox('electrical', 'Electrical', [gauge('Amps', v.amps)]),
  gaugeBox('fuel-system', 'Fuel System', [gauge('FFlow GPH', v.flow)]), calculator(v)] };
const NG_NO_DIALS = { ...NG, kids: v => NG.kids(v).slice(2) };
const XLS = { key: 'Da40EnginePage', cls: 'da40-engine-page', kids: v => [
  F.el('div.gauge-container', [dial('RPM', v.load), F.el('div.double-gauge-page',
    [F.el('div.dial-gauge-parent', [F.el('div.dial-gauge-label-left', 'PSI'), F.el('div.dial-gauge-value-left', v.oil)])])]),
  gaugeBox('temperature', 'Temperature', [F.el('div.egt-bar-chart', [F.el('div.bar-chart-delta-peak',
    [F.el('span.delta-peak-label', 'Peak:'), F.el('span.delta-peak-value', v.coolant)])])]),
  gaugeBox('electrical', 'Electrical', [gauge('Amps', v.amps)]), calculator(v),
  F.el('div.total-time-container', [F.el('div.total-time-container-label', 'Total Time'), F.el('span', 'Hours'), F.el('span.total-time-value', v.hours)])] };

const FIRST = { load: '3', oil: '5.3', hours: '100.1', coolant: '80', amps: '+22', flow: '5.0', remain: '30.8', used: '7.8', endurance: '5+10', range: '700' };
const LATER = { load: '4', oil: '5.2', hours: '100.2', coolant: '81', amps: '+21', flow: '5.1', remain: '31.8', used: '7.9', endurance: '5+20', range: '720' };

function enginePage(kind, v, lean) {
  const g = F.start('MFD');
  g.window.SimVar = { GetSimVarValue: n => n === 'L:DISP_LEAN_ASSIST' ? (lean ? 1 : 0) : /EGT|CHT/.test(n) ? Number(v.coolant) : 0 };
  g.service.setPage(new F.View(kind.key, F.el('div.mfd-page.open.' + kind.cls, kind.kids(v))));
  return g;
}

for (const [name, kind] of [['NG', NG], ['NG without dials', NG_NO_DIALS], ['XLS', XLS]]) {
  test('of the ' + name + ' engine page only the fuel its keys set can answer them', () => {
    const before = enginePage(kind, FIRST).read().lines, now = enginePage(kind, LATER).read().lines;
    assert.equal(before.length, now.length);
    const changed = now.filter((l, i) => l.text !== before[i].text);
    assert.ok(changed.length > 5, JSON.stringify(changed));
    assert.deepStrictEqual(changed.filter(l => l.state !== 'moving').map(l => l.text), ['Gallons Remain: 31.8']);
    assert.ok(now.filter(l => l.state === 'moving').every(l => changed.includes(l)), 'a heading is not marked');
  });

  test('the ' + name + ' engine page lists every line of the page, marked or not', () => {
    const g = enginePage(kind, FIRST);
    assert.deepStrictEqual(texts(g.read()), Array.from(g.A.page(), t => t.trim()));
  });
}

test('the XLS\'s lean assist is switched by a softkey, so it can answer one', () => {
  assert.equal(find(enginePage(XLS, FIRST, true).read(), 'Lean assist: on').state, '');
});

test('a page with no engine gauges has nothing moving', () => {
  assert.ok(setup().read().lines.every(l => l.state !== 'moving'));
});
