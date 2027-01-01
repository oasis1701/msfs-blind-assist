'use strict';
const { test } = require('node:test');
const assert = require('node:assert');
const F = require('./fakes');

const id = (g, text) => { const l = g.line(text); assert.ok(l && l.id > 0, text); return l.id; };
const empty = (list, what) => list.forEach((c, i) => assert.deepStrictEqual(c.log, [], (what || 'control') + ' ' + i));

function tenButtons() {
  const g = F.start('MFD');
  g.buttons = Array.from({ length: 10 }, (_, i) => new F.ActionButton('Button ' + (i + 1), () => {}));
  g.page = g.service.setPage(F.setupPage('SystemSetupPage', [['Box', g.buttons.map((b, i) => ['Row ' + i, b])]]));
  g.page.scrollController.isEnabled = false;
  return g;
}

function plan() {
  const g = F.start('MFD');
  g.opened = [];
  const props = { onUpperKnobInc: c => { g.opened.push(c); return true; }, onClr: c => { g.cleared = c; return true; },
    onEnter: c => { g.entered = c; return true; }, onRemoved: () => { g.removed = true; } };
  g.legs = [new F.FixInfo('MTL', '127', '91.7', 2500, props), new F.FixInfo('AHN', '064', '52.3', 0, props), new F.FixInfo('ODF', '010', '20', 0, props, { altOff: true })];
  g.sections = [F.section('departure', 'Origin - KPDK', [new F.FixInfo('RW21L', '___', '____', undefined, props)], false, props), F.section('enroute', 'Enroute', g.legs, true, props)];
  g.page = g.service.setPage(F.flightPlanPage(g.sections));
  return g;
}

test('an agent installed again never gives a new control the id of an old one', () => {
  const g = tenButtons();
  const old = id(g, 'Button 1');
  g.read();
  g.installAgain();
  const added = ['A', 'B', 'C'].map(n => new F.ActionButton('Added ' + n, () => {}));
  added.forEach(b => { g.page.add(b); g.page.element.appendChild(b.element); });
  const r = g.read(), ids = r.lines.filter(l => l.id > 0).map(l => l.id);
  assert.equal(ids.length, 13);
  assert.equal(new Set(ids).size, 13, ids.join());
  assert.equal(id(g, 'Button 1'), old);
  assert.deepStrictEqual(g.act(id(g, 'Added A'), 'ent'), { ok: true });
  assert.deepStrictEqual(added[0].log, ['Enter']);
  empty(g.buttons);
});

test('a page loaded afresh does not take up the ids of the one before', () => {
  const first = id(tenButtons(), 'Button 1');
  const until = Date.now() + 5; while (Date.now() < until);
  assert.notEqual(id(tenButtons(), 'Button 1'), first);
});

test('clr on a heading reaches the heading and no leg', () => {
  const g = F.start('MFD');
  let header = null, leg = null;
  const props = { onClrHeader: c => { header = c || true; return true; }, onClr: c => { leg = c; return true; } };
  const airway = F.section('enroute', 'Airway - V222.MTL', [new F.FixInfo('AHN', '064', '52.3', 0, props)], false, props);
  const plain = F.section('destination', 'Destination - KCHA', [new F.FixInfo('KCHA', '010', '20', 0, props)], false);
  g.page = g.service.setPage(F.flightPlanPage([airway, plain]));
  const line = g.line('Airway - V222.MTL');
  assert.equal(line.kind, 'text');
  assert.equal(line.state, 'heading');
  assert.deepStrictEqual(g.act(line.id, 'clr'), { ok: true });
  assert.ok(header);
  assert.equal(leg, null);
  // One the G1000 gives no CLR of its own is no heading to clear.
  assert.equal(g.line('Destination - KCHA').state, '');
});

/** The weather box and what fills it, as the published source does (MFDFPLWeather): the selection's airport, a moment later. */
function weatherPlan(departure) {
  const g = F.start('MFD'), metar = F.el('div'), sel = F.subject(null);
  const leg = (name, icao, active) => new F.FixInfo(name, '127', '91.7', 0, { onFocused: () => sel.set({ name, leg: { fixIcao: icao } }) }, { active });
  // The cursor is on a waypoint's name; the fakes' name controls report it to their leg.
  const legs = [leg('KABQ', 'A      KABQ '), leg('SAF', 'V       SAF ')];
  const from = F.section('departure', 'Origin - KLAM', [], false), to = F.section('destination', 'Destination - KSAF', [], false), on = F.section('enroute', 'Enroute', legs, false);
  from.header.props.onFocused = () => sel.set({ segmentType: 'Departure' });
  to.header.props.onFocused = () => sel.set({ segmentType: 'Destination' });
  g.page = g.service.setPage(F.flightPlanPage([from, on, to]));
  g.page.hwRoot.selectionSub = sel;
  g.page.element.appendChild(F.groupbox('Selected Waypoint Weather', F.el('div.mfd-fpl-weather', metar)));
  g.doc.querySelector('wtg1000-mfd').planner = { hasActiveFlightPlan: () => true,
    getActiveFlightPlan: () => ({ originAirport: 'A      KLAM ', destinationAirport: 'A      KSAF ', procedureDetails: { departureIndex: departure ? 0 : -1 } }) };
  g.arrives = t => { metar.textContent = t; };
  g.weather = () => JSON.parse(g.A.weather());
  g.row = () => g.read().lines.map(l => l.text).filter(t => /Weather/.test(t));
  return g;
}

test('a selected airport gives its own METAR once it is there, and never the last airport\'s', () => {
  const g = weatherPlan();
  assert.deepStrictEqual(g.row(), ['Selected Waypoint Weather: none selected']);
  assert.deepStrictEqual(g.weather(), { box: true, airport: '', metar: '' });
  assert.deepStrictEqual(g.act(id(g, 'KABQ'), 'focus'), { ok: true });
  assert.deepStrictEqual(g.weather(), { box: true, airport: 'KABQ', metar: '' });
  assert.deepStrictEqual(g.row(), ['Selected Waypoint Weather: none for KABQ']);
  g.arrives('KABQ 301452Z 27010KT 10SM CLR 05/M03 A3012');
  assert.equal(g.weather().metar, 'KABQ 301452Z 27010KT 10SM CLR 05/M03 A3012');
  assert.deepStrictEqual(g.row(), ['Selected Waypoint Weather: KABQ 301452Z 27010KT 10SM CLR 05/M03 A3012']);
  assert.deepStrictEqual(g.act(id(g, 'Destination'), 'focus'), { ok: true });
  assert.deepStrictEqual(g.weather(), { box: true, airport: 'KSAF', metar: '' }, 'the box still shows KABQ');
  assert.deepStrictEqual(g.keys, [], 'nothing is pressed');
});

test('a navaid has no weather, and the origin heading has while no departure is loaded', () => {
  let g = weatherPlan();
  g.act(id(g, 'SAF'), 'focus');
  assert.equal(g.weather().airport, '');
  assert.deepStrictEqual(g.row(), ['Selected Waypoint Weather: none for SAF']);
  g.act(id(g, 'Origin'), 'focus');
  assert.equal(g.weather().airport, 'KLAM');
  g = weatherPlan(true);
  g.act(id(g, 'Origin'), 'focus');
  assert.equal(g.weather().airport, '');
  assert.deepStrictEqual(g.row(), ['Selected Waypoint Weather: none']);
});

test('the checklist page opens its lists with ENT, and never turns the knob that leaves the box', () => {
  const g = F.start('MFD');
  const page = new F.View('Da40NgChecklistPage', F.el('div.mfd-page.open'));
  const group = new F.HardwareUiControl({ onEnter: () => true }), title = new F.HardwareUiControl({});
  page.hwRoot = new F.HardwareUiControl({}, [group, title]);
  page.uiRoot = F.ref(page.hwRoot);
  page.element.appendChild(F.el('div', [F.el('div.checklist-category', 'NORMAL'), F.el('div.checklist-title', 'BEFORE START')]));
  g.service.setPage(page);
  assert.deepStrictEqual(g.act(id(g, 'Checklist group'), 'open'), { ok: true });
  assert.deepStrictEqual(g.keys, ['AS1000_MFD_ENT_Push']);
});

for (const checklist of ['Da40NgChecklistPage', 'Da40ChecklistPage']) {
  test('the page box opens ' + checklist + ' with its own softkeys, as the aircraft\'s softkey does, and once', () => {
    const g = F.start('MFD'), map = { name: 'navmap-root' }, own = { name: 'da40-checklist' };
    // SoftKeyMenuSystem.ts: a stack of menus, and a page that puts up its own clears it first.
    const menus = { menuStack: [{}, map], getMenu: n => ({ 'da40-checklist': own, 'navmap-root': map })[n],
      pushMenu(n) { this.menuStack.push(this.getMenu(n)); } };
    const page = key => { const v = new F.View(key, F.el('div.mfd-page.open')); v.props = { menuSystem: menus }; return v; };
    const pages = { [checklist]: page(checklist), NavMapPage: page('NavMapPage') };
    Object.keys(pages).forEach(k => g.service.registeredViews.set(k, () => pages[k]));
    g.service.open = key => g.service.setPage(pages[key]);
    g.service.open('NavMapPage');
    assert.equal(g.A.goPage(checklist), 'ok');
    assert.equal(g.service.openPageKey.get(), checklist);
    assert.deepStrictEqual(menus.menuStack.slice(1), [map, own]);
    assert.equal(g.A.goPage(checklist), 'ok');
    assert.deepStrictEqual(menus.menuStack.slice(1), [map, own], 'opened again over itself');
    menus.menuStack.length = 2;
    assert.equal(g.A.goPage('NavMapPage'), 'ok');
    assert.deepStrictEqual(menus.menuStack.slice(1), [map], 'no other page gets it');
    delete pages[checklist].props;
    assert.equal(g.A.goPage(checklist), 'ok', 'a page without a menu system still opens');
  });
}

test('ent on the ninth field presses it and no other', () => {
  const g = tenButtons();
  assert.deepStrictEqual(g.act(id(g, 'Button 9'), 'ent'), { ok: true });
  assert.deepStrictEqual(g.buttons[8].log, ['Enter']);
  empty(g.buttons.filter((b, i) => i !== 8));
  assert.deepStrictEqual(g.keys, ['AS1000_MFD_ENT_Push']);
});

test('focus puts the cursor there and presses nothing', () => {
  const g = tenButtons();
  assert.deepStrictEqual(g.act(id(g, 'Button 4'), 'focus'), { ok: true });
  assert.equal(g.buttons[3].getIsFocused(), true);
  assert.deepStrictEqual(g.keys, []);
});

test('a nested path focuses each level', () => {
  const g = F.start('MFD');
  const page = new F.View('MapSettingsPage', F.el('div.mfd-page.open'));
  const inner = [1, 2, 3].map(n => new F.UiControl({ onEnter: () => true }, F.el('div', 'Entry ' + n)));
  const first = new F.List([new F.UiControl({}, F.el('div', 'Other'))]), list = new F.List(inner);
  const group = new F.UiControlGroup(); group.add(first); group.add(list);
  page.add(group); page.element.appendChild(first.element); page.element.appendChild(list.element);
  g.service.setPage(page); page.scrollController.isEnabled = false;
  assert.deepStrictEqual(g.act(id(g, 'Entry 3'), 'ent'), { ok: true });
  assert.equal(group.getIsFocused() && list.getIsFocused() && inner[2].getIsFocused(), true);
  assert.deepStrictEqual(inner[2].log, ['Enter']);
  empty(inner.slice(0, 2));
});

test('a dimmed field presses nothing', () => {
  const g = tenButtons();
  const at = id(g, 'Button 3');
  g.buttons[2].setIsEnabled(false);
  assert.deepStrictEqual(g.act(at, 'ent'), { ok: false, why: 'dimmed' });
  empty(g.buttons);
  assert.deepStrictEqual(g.keys, []);
});

test('focus landing elsewhere presses nothing', () => {
  const g = tenButtons();
  g.page.scrollController.skew = 1;               // the page puts the cursor on the next control
  g.page.scrollController.gotoNext = g.page.scrollController.gotoPrev = () => true;   // and the knob moves nothing
  assert.deepStrictEqual(g.act(id(g, 'Button 3'), 'ent'), { ok: false, why: 'missed' });
  empty(g.buttons);
  assert.ok(!g.keys.some(k => /ENT/.test(k)));
});

test('where the direct move misses, the knob walks to the line', () => {
  const g = tenButtons();
  g.page.scrollController.skew = -2;
  assert.deepStrictEqual(g.act(id(g, 'Button 5'), 'ent'), { ok: true });
  assert.deepStrictEqual(g.buttons[4].log, ['Enter']);
  empty(g.buttons.filter((b, i) => i !== 4));
});

test('a leg the cursor will not stay on presses nothing', () => {
  const g = plan();
  g.legs[0].nameCtl.refuses = g.legs[1].nameCtl;
  const at = id(g, 'MTL');
  g.page.hwRoot.tryScroll = () => true;
  g.sections.forEach(s => { s.tryScroll = () => true; });
  g.legs.forEach(l => { l.tryScroll = l.nameCtl.tryScroll = () => true; });
  assert.deepStrictEqual(g.act(at, 'ent'), { ok: false, why: 'missed' });
  assert.equal(g.entered, undefined);
});

test('a control gone since the read presses nothing', () => {
  const g = plan();
  const at = id(g, 'MTL');
  const list = g.sections[1].registeredControls[1];
  list.registeredControls.shift(); g.legs[0].parent = undefined; g.legs[0].element.remove();
  assert.deepStrictEqual(g.act(at, 'ent'), { ok: false, why: 'gone' });
  assert.equal(g.entered, undefined);
  assert.deepStrictEqual(g.keys, []);
});

test('a line under an open dialog presses nothing', () => {
  const g = plan();
  const at = id(g, 'MTL');
  const ok = [];
  const d = g.service.open(F.messageDialog('Remove AHN?', [['OK', () => ok.push(1)], ['CANCEL']]));
  assert.deepStrictEqual(g.act(at, 'ent'), { ok: false, why: 'gone' });
  empty(d.scrollController.controls, 'dialog button');
  assert.deepStrictEqual([ok, g.keys], [[], []]);
});

test('Airport Information turns its cursor on with the push first', () => {
  const g = F.start('MFD');
  const page = new F.View('AirportInformation', F.el('div.mfd-page.open'));
  const num = F.el('div.mfd-nearest-airport-frequency-number', '118.700');
  const freq = new F.HwItem(F.el('div.mfd-nearest-airport-frequency', [F.el('div', 'TOWER'), num]), { onEnter: () => { g.loaded = true; return true; } }, num);
  const other = new F.HwItem(F.el('div.mfd-nearest-airport-frequency', [F.el('div', 'GROUND'), F.el('div', '121.6')]));
  const sub = new F.HardwareUiControl({}, [new F.HwList([other, freq])]);
  page.element.appendChild(sub.registeredControls[0].element);
  page.currentPage = F.subject(sub);
  page.scrollController.isEnabled = false;
  page.processHEvent = evt => { if (evt === 'UpperKnobPush') { if (sub.isFocused) sub.blur(); else sub.focus('MostRecent'); return true; } return sub.onInteractionEvent(evt); };
  g.service.setPage(page);
  assert.deepStrictEqual(g.act(id(g, 'TOWER'), 'ent'), { ok: true });
  assert.deepStrictEqual(g.keys, ['AS1000_MFD_FMS_Upper_PUSH', 'AS1000_MFD_ENT_Push']);
  assert.equal(g.loaded, true);
});

function numberPage(ctl) {
  const g = F.start('MFD');
  g.page = g.service.setPage(F.setupPage('SystemSetupPage', [['Nearest Airport', [['Minimum Length', new F.G1000UiControlWrapper(ctl)]]]]));
  g.page.scrollController.isEnabled = false;
  return g;
}

test('number sends 4 5 0 0 then ENT', () => {
  const ctl = new F.GenericNumberInput(3000, 5, 'FT');
  const g = numberPage(ctl);
  assert.deepStrictEqual(g.act(id(g, 'Minimum Length'), 'number', '4500'), { ok: true });
  assert.deepStrictEqual(ctl.log, ['4', '5', '0', '0', 'Enter']);
  assert.equal(ctl.props.value.get(), 4500);
});

test('a number the field cannot hold is refused before anything is sent', () => {
  const ctl = new F.GenericNumberInput(3000, 5, 'FT');
  const g = numberPage(ctl);
  for (const bad of ['123456', '45x', '', '-20', '4.5']) {
    assert.deepStrictEqual(g.act(id(g, 'Minimum Length'), 'number', bad), { ok: false, why: 'badtext' }, bad);
  }
  assert.deepStrictEqual([ctl.log, g.keys], [[], []]);
});

test('a time offset takes hours, minutes and a sign, and no ENT once it has accepted by itself', () => {
  const ctl = new F.GenericNumberInput(0, 3, '');
  const sign = F.subject(1);
  ctl.signValues = [sign];
  ctl.handle = function (evt) {                    // TimeNumberInput accepts on the last digit
    if (/^\d$/.test(evt)) { this.isEditing = true; if (this.log.length === 4) { this.isEditing = false; this.accepted = sign.get(); } return true; }
    return false;
  };
  const g = numberPage(ctl);
  assert.deepStrictEqual(g.act(id(g, 'Minimum Length'), 'number', '-5:30'), { ok: true });
  assert.deepStrictEqual([ctl.log, ctl.accepted], [['0', '5', '3', '0'], -1]);
  assert.deepStrictEqual(g.act(id(g, 'Minimum Length'), 'number', '25:00'), { ok: false, why: 'badtext' });
});

test('altitude goes to the ConstraintSelector and clr on the leg goes to the name', () => {
  const g = plan();
  assert.deepStrictEqual(g.act(id(g, 'MTL'), 'altitude', '5000'), { ok: true });
  assert.deepStrictEqual([g.legs[0].alt.log, g.legs[0].alt.value], [['5', '0', '0', '0', 'Enter'], 5000]);
  assert.deepStrictEqual(g.act(id(g, 'MTL'), 'clr'), { ok: true });
  assert.equal(g.cleared, g.legs[0]);
  assert.ok(!g.legs[0].alt.log.includes('Clr'));
  assert.deepStrictEqual(g.act(id(g, 'MTL'), 'altclr'), { ok: true });
  assert.equal(g.removed, true);
});

test('an altitude the leg does not take is dimmed', () => {
  const g = plan();
  assert.deepStrictEqual(g.act(id(g, 'ODF'), 'altitude', '5000'), { ok: false, why: 'dimmed' });
  assert.deepStrictEqual(g.act(id(g, 'RW21L'), 'altclr'), { ok: false, why: 'dimmed' });
  assert.deepStrictEqual(g.keys, []);
});

test('open on a leg and on a blank row turns the small knob there', () => {
  const g = plan();
  assert.deepStrictEqual(g.act(id(g, 'AHN'), 'open'), { ok: true });
  assert.deepStrictEqual(g.act(id(g, 'Enroute, blank row'), 'open'), { ok: true });
  assert.deepStrictEqual(g.opened, [g.legs[1], g.sections[1].empty]);
});

test('type puts the text in that box, and empty clears it', () => {
  const g = F.start('MFD');
  const v = new F.View('DirectTo', F.el('div.popout-dialog.open'));
  const w = v.add(new F.WaypointInput('', '', '')); v.element.appendChild(w.element);
  g.service.open(v);
  assert.deepStrictEqual(g.act(id(g, 'Waypoint'), 'type', 'mtl'), { ok: true });
  assert.equal(w.input.getRawText(), 'MTL');
  assert.equal(w.input.getIsActivated(), true);
  assert.deepStrictEqual(g.keys, []);
  assert.deepStrictEqual(g.act(id(g, 'Waypoint'), 'type', '--'), { ok: false, why: 'badtext' });
  assert.deepStrictEqual(g.act(id(g, 'Waypoint'), 'empty'), { ok: true });
  assert.equal(w.input.getRawText(), '');
});

test('digits fill the timer from the right', () => {
  const g = F.start('PFD');
  const v = new F.View('TimerRef', F.el('div.popout-dialog.open'));
  const t = v.add(new F.DigitsInput([0, 9, 9, 9, 9], [':', '', ':'])); v.element.appendChild(t.element);
  g.service.open(v);
  assert.deepStrictEqual(g.act(id(g, '0:99:99'), 'digits', '1230'), { ok: true });
  assert.deepStrictEqual(t.accepted, [0, 1, 2, 3, 0]);
  assert.deepStrictEqual(g.act(id(g, '0:12:30'), 'digits', '123456'), { ok: false, why: 'badtext' });
});

test('plus and minus turn the small knob on that line', () => {
  const g = F.start('MFD');
  const steps = [];
  g.service.setPage(F.setupPage('EnginePage', []));
  g.service.open(F.menu([new F.PopoutMenuItem('Engine Damage: ON'), new F.PopoutMenuItem('Trim Speed: 1.0 (Scroll w/ inner FMS knob)', { step: d => steps.push(d) })]));
  const at = id(g, 'Trim Speed');
  assert.deepStrictEqual([g.act(at, 'inc'), g.act(at, 'dec')], [{ ok: true }, { ok: true }]);
  assert.deepStrictEqual(steps, [1, -1]);
});

test('directto and menu go to the line first', () => {
  const g = plan();
  g.act(id(g, 'AHN'), 'directto');
  assert.ok(g.legs[1].nameCtl.log.includes('DirectTo'));
  g.act(id(g, 'MTL'), 'menu');
  assert.ok(g.legs[0].nameCtl.log.includes('Menu'));
});

test('a bezel key goes as pressed', () => {
  const g = tenButtons();
  assert.deepStrictEqual(g.act(0, 'key', 'FPL_Push'), { ok: true });
  assert.deepStrictEqual(g.keys, ['AS1000_MFD_FPL_Push']);
});

test('back closes the window, and with nothing open answers gone', () => {
  const g = plan();
  assert.deepStrictEqual(g.act(0, 'back'), { ok: false, why: 'gone' });
  const d = g.service.open(F.messageDialog('Remove MTL?', [['OK'], ['CANCEL']]));
  assert.deepStrictEqual(g.act(0, 'back', 'SetRunway'), { ok: false, why: 'gone' }, 'another window than the one read');
  assert.deepStrictEqual(g.act(0, 'back', 'MessageDialog'), { ok: true });
  assert.equal(d.closed, 1);
  assert.deepStrictEqual(g.keys, []);
});

test('accept sends ENT only while there is something to accept', () => {
  const g = plan();
  assert.deepStrictEqual(g.act(0, 'accept', 'FPLPage'), { ok: false, why: 'gone' });
  const v = new F.View('WptInfo', F.el('div.popout-dialog.open'));
  const w = v.add(new F.WaypointInput('MTL', '', '')); v.element.appendChild(w.element);
  g.service.open(v); v.scrollController.gotoIndex(0); w.input.activate();
  assert.deepStrictEqual(g.act(0, 'accept', 'SetRunway'), { ok: false, why: 'gone' });
  assert.deepStrictEqual(g.act(0, 'accept', 'WptInfo'), { ok: true });
  assert.deepStrictEqual(g.keys, ['AS1000_MFD_ENT_Push']);
});

test('the page selector over the page is closed before the press', () => {
  const g = tenButtons();
  const at = id(g, 'Button 2');
  const sel = g.service.open(F.menu([new F.PopoutMenuItem('Navigation Map', { action: () => { g.wrong = true; } })], 'PageSelect'));
  assert.deepStrictEqual(g.act(at, 'ent'), { ok: true });
  assert.equal(sel.closed, 1);
  assert.equal(g.wrong, undefined);
  assert.deepStrictEqual(g.buttons[1].log, ['Enter']);
});

test('without an instrument nothing is claimed', () => {
  const g = tenButtons();
  g.doc.querySelector('wtg1000-mfd').remove();
  assert.equal(g.act(1, 'ent').ok, false);
  assert.deepStrictEqual(g.act(0, 'key', 'FPL_Push'), { ok: false, why: 'noinstrument' });
});
