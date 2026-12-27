const { test } = require('node:test');
const assert = require('node:assert');
const { load } = require('./run');

// Plan v2-08 Task 6: the Ground Ops page (page-ground-services): its three tabs, Weight & Balance (every figure with its label and
// unit, the planned boxes with their limit, the loaded figures, the Enter ZFW and Load Aircraft panels with their choices and times),
// Ground Services (the connections with their state, the services, the sliders, pushback; the doors in efb-doors.test.js) and Maintenance (each
// system's heading with its status, its figures, its buttons). Only the tab on screen is read. The expected lists were read against
// each fixture's markup.
const shape = e => (e.kind === 'heading' ? 'h' + e.level : (e.controlType || (e.kind === 'static' ? 'line' : e.kind)));
const open = (fixture, before) => {
  const { A, window } = load(fixture, { agent: 'efb', before });
  const scrape = () => JSON.parse(A.scrape()).elements;
  return { A, window, scrape, els: scrape() };
};
const list = els => els.map(e => [shape(e), e.text].concat(e.controlType === 'text' || e.controlType === 'range' ? [e.value] : []));
const byKey = (els, key) => els.find(e => e.key === key);
const stamped = (window, el) => window.document.querySelector('[data-a350-efb-idx="' + el.idx + '"]');
const PRESS = ['mouseenter', 'mouseover', 'mousedown', 'mouseup', 'click'];

const HEAD = [['h1', 'Ground Ops'], ['button', 'Back'], ['button', 'Notifications'], ['button', 'Quick menu']];
const tabs = picked => ['Weight & Balance', 'Ground Services', 'Maintenance'].map(t => ['button', t + (t === picked ? ' (selected)' : '')]);
const ACTIONS = (zfw, load) => [['button', 'Enter ZFW' + (zfw ? ' (selected)' : '')], ['button', 'Water Refill'], ['button', 'Load With GSX'],
  // Import Simbrief's tooltip carrier has only `tooltip--left` in every capture: the tablet shows none, none is read (Task 10b fix 1).
  ['button', 'Import Simbrief'], ['button', 'Load Aircraft' + (load ? ' (selected)' : '')]];
// The graph above the weights and the wheels picture on Maintenance are pictures the reader cannot read: they get no line (the
// owner, 2026-12-19: "if it's not readable then it just shouldn't be there"). Their figures are the page's own, read beside them.
const WB = (f, panel, zfw, load) => [
  ['line', 'ZFW: ' + f.zfw + ' T'], ['line', 'MACZFW: ' + f.maczfw + ' %'], ['line', 'GW: ' + f.gw + ' T'], ['line', 'MACGW: ' + f.macgw + ' %'],
  ['h2', 'Payload'], ['button', 'Resend Loadsheet'],
  ['text', 'Passenger Planned, MAX: 324', f.pax], ['line', 'Passenger Loaded: ' + f.paxLoaded],
  ['text', 'Cargo Planned, MAX: 30625, kg', f.cargo], ['line', 'Cargo Loaded: ' + f.cargoLoaded + ' kg'],
  ['h2', 'Fuel'],
  ['text', 'Amount Planned, MAX: 110523, kg', f.fuel], ['line', 'Amount Loaded: ' + f.fuelLoaded + ' kg'],
  ['h2', 'Water'],
  ['text', 'Amount Planned, MAX: 1500, lt', f.water], ['line', 'Amount Loaded: ' + f.waterLoaded + ' lt']
].concat(panel || []).concat(ACTIONS(zfw, load));

const NO_PLAN = { zfw: '140.0', maczfw: '25.9', gw: '151.8', macgw: '26.4', pax: '132', paxLoaded: '0', cargo: '14500', cargoLoaded: '0',
  fuel: '63821', fuelLoaded: '11814', water: '0', waterLoaded: '1258' };
const PLANNED = { zfw: '140.0', maczfw: '25.9', gw: '151.7', macgw: '26.4', pax: '252', paxLoaded: '0', cargo: '6287', cargoLoaded: '0',
  fuel: '16903', fuelLoaded: '11736', water: '907', waterLoaded: '1221' };

test('Weight & Balance reads every figure with its label and unit', () => {
  assert.deepStrictEqual(list(open('efb_groundops').els), HEAD.concat(tabs('Weight & Balance'), WB(NO_PLAN)));
  // After the SimBrief import the planned boxes hold the plan's figures.
  assert.deepStrictEqual(list(open('efb_groundops_plan').els), HEAD.concat(tabs('Weight & Balance'), WB(PLANNED)));
  // After the load: the loaded figures and the new weights, and the banner that says so while it slides over the page.
  const loaded = list(open('efb_groundops_loaded').els), banner = l => l[0] === 'alert' && l[1] === 'Aircraft load Applied';
  assert.strictEqual(loaded.filter(banner).length, 1);
  assert.deepStrictEqual(loaded.filter(l => !banner(l)), HEAD.concat(tabs('Weight & Balance'), WB({ zfw: '166.3', maczfw: '29.4',
    gw: '183.2', macgw: '29.7', pax: '252', paxLoaded: '252', cargo: '6287', cargoLoaded: '6287', fuel: '16903', fuelLoaded: '16903',
    water: '907', waterLoaded: '1220' })));
});

test('every Weight & Balance figure is one line with its label, and a loaded figure is no field', () => {
  const { els } = open('efb_groundops_loaded');
  assert.ok(!els.some(e => /^[\d.]+( [a-zA-Z%]+)?$/.test(e.text)), 'a bare figure');
  assert.ok(!els.some(e => /: *(T|%|kg|lt)?$/.test(e.text)), 'a label without its value');
  const loaded = els.filter(e => / Loaded: /.test(e.text));
  assert.strictEqual(loaded.length, 4);
  assert.ok(loaded.every(e => e.kind === 'static' && e.idx === 0 && !e.controlType));
  // The planned boxes are the tablet's own boxes: typed the measured way, and the two Amount boxes are told apart.
  assert.notStrictEqual(byKey(els, 'wb:Fuel:Amount:planned').idx, byKey(els, 'wb:Water:Amount:planned').idx);
  assert.ok(els.filter(e => e.controlType === 'text').every(e => e.commit === 'enter' && !e.secret));
});

test('Enter ZFW shows its box with the limit and SET', () => {
  const { els } = open('efb_groundops_enter_zfw');
  const panel = [['text', 'ZFW, MAX: 195700.15 kg', '168068'], ['button', 'SET']];
  assert.deepStrictEqual(list(els), HEAD.concat(tabs('Weight & Balance'), WB(PLANNED, panel, true)));
  // Closed, the panel and its box say nothing (the box keeps its value in the page).
  assert.ok(!open('efb_groundops_load_pressed').els.some(e => /^ZFW,|^SET$/.test(e.text)));
});

test('Load Aircraft shows its choices, each with its time, and a choice is pressed as the tablet\'s own button', () => {
  const { A, window, els } = open('efb_groundops_load_pressed');
  const choices = ['Both: Real Time, 25:12', 'Both: Fast, 06:18', 'Both: Instant, 00:00', 'Fuel: Real Time, 01:07', 'Fuel: Fast, 00:22',
    'Fuel: Instant, 00:00', 'Payload: Real Time, 25:12', 'Payload: Fast, 06:18', 'Payload: Instant, 00:00'];
  const planned = Object.assign({}, PLANNED, { gw: '151.7', fuelLoaded: '11734', waterLoaded: '1220' });
  assert.deepStrictEqual(list(els), HEAD.concat(tabs('Weight & Balance'), WB(planned, choices.map(c => ['button', c]), false, true)));
  // D4: a choice that loads fuel and payload at once is sent as pressed, with no question of the app's own.
  const instant = els.find(e => e.text === 'Both: Instant, 00:00');
  const seen = [];
  PRESS.forEach(n => stamped(window, instant).addEventListener(n, () => seen.push(n)));
  assert.strictEqual(A.clickElement(instant.idx), 'ok');
  assert.deepStrictEqual(seen, PRESS);
  // After the load the tablet greys its Real Time and Fast choices (nothing left to load at a rate): they read unavailable and a press
  // reaches nothing; Instant stays.
  const after = open('efb_groundops_services_plan', w => {
    w.document.querySelectorAll('.gops-section').forEach(s => s.classList.toggle('active', s.classList.contains('gops-section__weight-balance')));
    const sec = w.document.querySelector('.gops-section__weight-balance');
    [sec].concat([].slice.call(sec.querySelectorAll('*'))).forEach(e => e.removeAttribute('data-vis'));
    const ground = w.document.querySelector('.gops-section__ground');
    [ground].concat([].slice.call(ground.querySelectorAll('*'))).forEach(e => e.setAttribute('data-vis', '0'));
    w.document.querySelectorAll('.wb-actions-section__panel').forEach(p => p.classList.toggle('hidden', !p.classList.contains('wb-actions-section__panel-load-aircraft')));
    w.document.querySelectorAll('.wb-actions-section__panel.hidden, .wb-actions-section__panel.hidden *').forEach(e => e.setAttribute('data-vis', '0'));
  });
  const grey = after.els.filter(e => /^(Both|Fuel|Payload): /.test(e.text));
  assert.deepStrictEqual(grey.map(e => [e.text, e.disabled]), ['Both', 'Fuel', 'Payload'].reduce((rows, w) => rows.concat([
    [w + ': Real Time, 00:00', true], [w + ': Fast, 00:00', true], [w + ': Instant, 00:00', false]]), []));
  assert.strictEqual(after.A.clickElement(grey[0].idx), 'unavailable');
});

test('Water Refill, which the tablet greys, reads unavailable', () => {
  const { A, els } = open('efb_groundops');
  const water = byKey(els, 'wb-action:Water Refill');
  assert.strictEqual(water.disabled, true);
  assert.strictEqual(A.clickElement(water.idx), 'unavailable');
  assert.ok(els.filter(e => /^wb-action:/.test(e.key) && e.text !== 'Water Refill').every(e => e.disabled === false));
});

test('Ground Services reads the connections with their state, the services, the sliders and pushback', () => {
  const services = (els) => list(els);
  const expected = HEAD.concat(tabs('Ground Services'), [
    // These two captures emptied the doors picture (they save every <svg> empty): no door to read. The doors are
    // efb-doors.test.js's, from the captures that keep the picture.
    ['h2', 'Doors'],
    ['h2', 'Connections'],
    ['button', 'GPU, on'], ['button', 'Chocks, on'], ['button', 'A/C Cart, off'], ['button', 'Air Cart, off'],
    ['button', 'Avionics Bay Door, off'], ['button', 'Avionics Bay Lights, off'],
    ['button', 'Jetway'], ['button', 'Ramp Truck'], ['button', 'Luggage'], ['button', 'Catering'],
    ['range', 'Cargo Bay Lights', '0'], ['range', 'Snow', '0'], ['range', 'Dirt', '0'],
    ['h3', 'Pushback'], ['button', 'Pushback left'], ['button', 'STOP'], ['button', 'Pushback right'], ['button', 'Pushback straight']
  ]);
  assert.deepStrictEqual(services(open('efb_groundops_services').els), expected);
  assert.deepStrictEqual(services(open('efb_groundops_services_plan').els), expected);
  const { els } = open('efb_groundops_services');
  const snow = byKey(els, 'slider:Snow');
  assert.deepStrictEqual([snow.min, snow.max, snow.step], [0, 2, 0.01]);
  assert.ok(els.filter(e => /^toggle:/.test(e.key)).every(e => e.announceChange === true && e.clickable && e.idx > 0));
});

test('a connection\'s state follows the tablet and a press is the tablet\'s own click', () => {
  const { A, window, scrape, els } = open('efb_groundops_services', w => {
    w.document.querySelectorAll('button.toggle-btn').forEach(b => b.addEventListener('click', () => b.classList.toggle('active')));
  });
  const cart = byKey(els, 'toggle:A/C Cart');
  assert.strictEqual(cart.text, 'A/C Cart, off');
  const seen = [];
  PRESS.forEach(n => stamped(window, cart).addEventListener(n, () => seen.push(n)));
  assert.strictEqual(A.clickElement(cart.idx), 'ok');
  assert.deepStrictEqual(seen, PRESS);
  assert.strictEqual(byKey(scrape(), 'toggle:A/C Cart').text, 'A/C Cart, on');
});

// A capture now keeps a picture that holds words (Task 10c); these fixtures were captured with every picture emptied. A later
// capture of the same page keeps the weight and balance graph's axis figures and the level bars' MIN: the readers read the same lines
// from both forms, and nothing of the graph is read (its values are the page's own figures, read beside it). The kept structure
// below is made up (no capture of it exists): words in groups and paths with the capture's emptied path data.
const keptPictures = w => {
  const figures = [];
  for (let i = 0; i < 43; i++) figures.push('<text id="Axis_' + i + '">' + (i < 22 ? 100 + i * 5 : 15 + (i - 22)) + '</text>');
  w.document.querySelectorAll('svg.weight-balance-graph__svg').forEach(s => {
    s.innerHTML = '<g id="Graph"><path class="envelope" d="M0 0"></path><g class="axis">' + figures.join('') + '</g><text>ZFW</text></g>';
  });
  w.document.querySelectorAll('svg.fluid-level-indicator__svg, svg.fluid-level-indicator-horizontal__svg').forEach(s => {
    s.innerHTML = '<g><path class="level" d="M0 0"></path><text class="min-label">MIN</text></g>';
  });
};

test('a picture the capture keeps with its words reads the same lines as the emptied one, and the graph is no line', () => {
  for (const f of ['efb_groundops', 'efb_groundops_loaded', 'efb_groundops_maintenance', 'efb_groundops_services']) {
    const kept = open(f, keptPictures);
    assert.ok(kept.window.document.querySelectorAll('svg text').length > 0, f + ': the made-up words are in the page');
    assert.deepStrictEqual(list(kept.els), list(open(f).els), f);
  }
  const wb = open('efb_groundops', keptPictures).els;
  assert.ok(!wb.some(e => /^\d+$/.test(e.text) || e.text === 'MIN' || e.text === 'ZFW'), 'no figure of the graph is read as a line');
});

// The owner (2026-12-19), of the line above ZFW: "this is superfluous, if it's not readable then it just shouldn't be there". The
// graph and the wheels picture are on screen in these captures, and no line stands for them.
test('a Ground Ops picture the reader cannot read gets no line', () => {
  for (const f of ['efb_groundops', 'efb_groundops_plan', 'efb_groundops_loaded', 'efb_groundops_maintenance', 'efb_groundops_maintenance_alert',
    'efb_groundops_services']) {
    const { els, window } = open(f);
    assert.ok(!els.some(e => /picture/i.test(e.text)), f + ': ' + JSON.stringify(els.filter(e => /picture/i.test(e.text)).map(e => e.text)));
    assert.ok(!els.some(e => e.key === 'wb:graph' || /picture$/.test(e.key || '')), f + ': a picture key');
    assert.ok(window.document.querySelector('.weight-balance-graph, .maintenance-wheels'), f + ': the capture holds the picture');
  }
});

test('a ground service running', { skip: 'needs a capture: a ground service running (Jetway, Catering, refueling with its progress)' }, () => {});

test('Maintenance reads each system with its status, its figures and its buttons', () => {
  const MAINT = HEAD.concat(tabs('Maintenance'), [
    ['h2', 'Hydraulics, Normal'],
    ['line', 'MIN: 10 L'], ['line', 'MAX: 70 L'], ['line', 'Yellow: 42.7 L'], ['line', 'Green: 43.5 L'],
    ['button', 'Refill Hydraulic Fluid'],
    ['h2', 'Engine Oil, Normal'],
    ['line', 'MIN: 3.7 qt'], ['line', 'ENG 1: 23.5 qt'], ['line', 'ENG 2: 23.5 qt'],
    ['button', 'Refill Engine Oil'],
    ['h2', 'Batteries, Normal'],
    ['line', 'MIN: 5 %'], ['line', 'BATT 1: 95.4 %'], ['line', 'EMER 1: 95.4 %'], ['line', 'EMER 2: 95.4 %'], ['line', 'BATT 2: 95.4 %'],
    ['button', 'Service Batteries'],
    ['h2', 'APU, Normal'],
    ['line', 'MIN: 4.25 qt'], ['line', 'Oil: 10.5 qt'], ['line', 'Hours: 1'], ['line', 'Start Cycles: 1'],
    ['button', 'Service APU'], ['button', 'Open APU Cowl'],
    ['h2', 'Landing Gear, Normal'],
    ['line', 'Tire Wear: 1 %'], ['line', 'Brake Wear: 1 %'],
    ['button', 'Replace Tires'], ['button', 'Replace Brakes'],
    ['h2', 'Covers & Panels, Normal'],
    ['button', 'Covers, off'], ['button', 'Stow RAT, off'], ['button', 'L Eng Cowl, off'], ['button', 'R Eng Cowl, off'], ['button', 'HYD Panels, off'],
    ['button', 'Reset Slides'], ['button', 'Close Exterior Panels'], ['button', 'Reset Brake Temps']
  ]);
  assert.deepStrictEqual(list(open('efb_groundops_maintenance').els), MAINT);
  // Captured later: the batteries and the APU oil moved; no system shows an alert, and the Resend Loadsheet question stays hidden.
  const later = list(open('efb_groundops_maintenance_alert').els);
  assert.deepStrictEqual(later, MAINT.map(r => r[1] === 'Oil: 10.5 qt' ? ['line', 'Oil: 10.4 qt'] : /: 95\.4 %$/.test(r[1]) ? ['line', r[1].replace('95.4', '95.0')] : r));
});

test('a system in alert says so in its heading, and the tab\'s alert mark is read', () => {
  const { els } = open('efb_groundops_maintenance', w => {
    const item = w.document.querySelector('.section-hyd');
    item.querySelector('.header-button--normal').classList.add('hidden');
    const alert = item.querySelector('.header-button--alert');
    alert.classList.remove('hidden');
    [alert].concat([].slice.call(alert.querySelectorAll('*'))).forEach(e => e.removeAttribute('data-vis'));
    const mark = w.document.querySelector('.tab-item__extra');
    [mark].concat([].slice.call(mark.querySelectorAll('*'))).forEach(e => e.removeAttribute('data-vis'));
    mark.querySelector('button').classList.remove('hidden');
  });
  assert.strictEqual(byKey(els, 'maint:Hydraulics').text, 'Hydraulics, Alert');
  assert.strictEqual(byKey(els, 'tab:Maintenance').text, 'Maintenance, Alert (selected)');
});

test('a maintenance alert question', { skip: 'needs a capture: a maintenance alert shown (efb_groundops_maintenance_alert holds none)' }, () => {});

test('only the tab on screen is read', () => {
  const wb = open('efb_groundops').els.map(e => e.text).join('|');
  assert.ok(!/Pushback|Hydraulics|GPU|Jetway/.test(wb));
  const sv = open('efb_groundops_services').els.map(e => e.text).join('|');
  assert.ok(!/Passenger|Hydraulics|Load Aircraft/.test(sv));
  const mt = open('efb_groundops_maintenance').els.map(e => e.text).join('|');
  assert.ok(!/Passenger|Pushback|Jetway|Resend Loadsheet/.test(mt));
});

test('the Resend Loadsheet question reads first, alone, with the tablet\'s buttons', () => {
  const { A, window, els } = open('efb_groundops', w => {
    const q = w.document.querySelector('.popup-resend-loadsheet');
    q.classList.remove('hidden');
    [q].concat([].slice.call(q.querySelectorAll('*'))).forEach(e => e.removeAttribute('data-vis'));
  });
  assert.deepStrictEqual(els.map(e => [e.kind, e.text]), [['alert', 'Resend Loadsheet: Are you sure you want to continue?'],
    ['button', 'Cancel'], ['button', 'Confirm']]);
  const confirm = els[2];
  let clicks = 0;
  stamped(window, confirm).addEventListener('click', () => { clicks++; });
  assert.strictEqual(A.clickElement(confirm.idx), 'ok');
  assert.strictEqual(clicks, 1);
});

test('a figure is read as the tablet prints it under a comma-decimal culture', () => {
  const saved = Number.prototype.toLocaleString;
  Number.prototype.toLocaleString = function () { return String(this).replace('.', ','); };
  try {
    const { els } = open('efb_groundops_maintenance');
    assert.strictEqual(byKey(els, 'maint:APU:MIN').text, 'MIN: 4.25 qt');
    assert.strictEqual(open('efb_groundops').els.find(e => /^ZFW:/.test(e.text)).text, 'ZFW: 140.0 T');
  } finally { Number.prototype.toLocaleString = saved; }
});

test('a loaded figure the tablet moves by its box\'s property alone is read on the next poll, not "unchanged"', async () => {
  // The tablet's framework writes a box's value as a property: no attribute changes, no event fires, the observer sees nothing.
  // While the aircraft loads, Fuel Loaded climbs that way: the gate compares the page's box values before it answers "unchanged".
  const tick = () => new Promise(r => setTimeout(r, 0));
  const { A, window } = load('efb_groundops_plan', { agent: 'efb', gate: true });
  assert.ok(JSON.parse(A.scrape()).elements);
  await tick();
  assert.deepStrictEqual(JSON.parse(A.scrape()), { ok: true, unchanged: true });
  const fuel = window.document.querySelectorAll('.section-row__loaded input');
  const box = [].filter.call(fuel, i => /Amount/.test(i.closest('.section-row').textContent))[0];
  box.value = '12500';
  await tick();
  const again = JSON.parse(A.scrape());
  assert.ok(again.elements, 'the moved figure is read');
  assert.strictEqual(again.elements.find(e => e.key === 'wb:Fuel:Amount:loaded').text, 'Amount Loaded: 12500 kg');
  await tick();
  assert.deepStrictEqual(JSON.parse(A.scrape()), { ok: true, unchanged: true }, 'and then the page is unchanged again');
});
