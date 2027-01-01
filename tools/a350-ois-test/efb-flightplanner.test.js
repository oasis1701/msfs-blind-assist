const { test } = require('node:test');
const assert = require('node:assert');
const { load } = require('./run');

// Plan v2-08 Task 5: the flight planner page, on both captured states (empty, and with a SimBrief plan imported: the page itself is
// the same, the import shows in Flight Ops and in a notification). The expected list is the reviewed reading order of what a sighted
// pilot sees: the section headings, each box with its printed label (the tablet's own words, even the "*"), its MAX hint and unit,
// the dropdowns, the Alternate and Dep Time buttons with their value, the advanced switches and the plan buttons.
const shape = e => (e.kind === 'heading' ? 'h' + e.level : (e.controlType || (e.kind === 'static' ? 'line' : e.kind)));
const open = (fixture, before) => {
  const { A, window } = load(fixture, { agent: 'efb', before });
  const scrape = () => JSON.parse(A.scrape()).elements;
  return { A, window, scrape, els: scrape() };
};
const byKey = (els, key) => els.find(e => e.key === key);

const EXPECTED = [
  ['h1', 'Flight Planner'],
  ['button', 'Back'],
  ['button', 'Notifications'],
  ['button', 'Quick menu'],
  ['text', 'Depart *'],
  ['select', 'Departure RWY'],
  ['text', 'Arrive *'],
  ['select', 'Arrival RWY'],
  ['button', 'Alternate: Auto'],
  ['button', 'Dep Time: NOW +30m'],
  ['text', 'Airline'],
  ['text', 'Callsign'],
  ['text', 'Flight #'],
  ['text', 'Route'],
  ['h2', 'Fueling'],
  ['text', 'Block'],
  ['select', 'Block unit'],
  ['text', 'Arrival'],
  ['select', 'Arrival unit'],
  ['text', 'Taxi, KG'],
  ['text', 'MEL'],
  ['select', 'MEL unit'],
  ['text', 'ATC'],
  ['select', 'ATC unit'],
  ['text', 'Weather'],
  ['select', 'Weather unit'],
  ['text', 'Extra'],
  ['select', 'Extra unit'],
  ['text', 'Tankering'],
  ['select', 'Tankering unit'],
  ['select', 'Cont'],
  ['select', 'Reserve'],
  ['h2', 'Payload'],
  ['text', 'Pax, MAX: 324'],
  ['text', 'Cargo, MAX: 30625'],
  ['h2', 'Additional Options'],
  ['text', 'Cruise alt'],
  ['text', 'REG'],
  ['text', 'Cpt Name'],
  ['text', 'F/O Name'],
  ['select', 'Format'],
  ['button', 'Advanced Options'],
  ['button', 'Detailed Navlog, on'],
  ['button', 'ETOPS Planning, on'],
  ['button', 'Plan Stepclimbs, on'],
  ['button', 'Runway Analysis, on'],
  ['button', 'Include NOTAMS, on'],
  ['button', 'FIR NOTAMS, on'],
  ['line', 'Units: KGS. Units controlled by settings'],
  ['button', 'Generate Plan'],
  ['button', 'Clear']
];

test('the flight planner reads its sections, boxes, lists and buttons in reading order', () => {
  for (const fixture of ['efb_flightplanner', 'efb_flightplanner_plan']) {
    const { els } = open(fixture);
    assert.deepStrictEqual(els.map(e => [shape(e), e.text]), EXPECTED, fixture);
  }
});

test('the flight planner keeps the values and options of its lists', () => {
  const { els } = open('efb_flightplanner_plan');
  assert.deepStrictEqual([byKey(els, 'dropdown:Departure RWY').value, byKey(els, 'dropdown:Departure RWY').options], ['Optimum', ['Optimum']]);
  assert.deepStrictEqual([byKey(els, 'dropdown:Block unit').value, byKey(els, 'dropdown:Block unit').options], ['WGT', ['WGT', 'MINS']]);
  assert.strictEqual(byKey(els, 'dropdown:Cont').value, 'AUTO');
  assert.strictEqual(byKey(els, 'dropdown:Format').value, 'LIDO');
  assert.ok(els.filter(e => e.controlType === 'text').every(e => e.value === '' && e.secret === undefined));
  // The two buttons carry their value in their words and are pressed as buttons.
  assert.ok(['planner:Alternate', 'planner:Dep Time', 'planner:Generate Plan', 'planner:Clear', 'planner:advanced'].every(k => byKey(els, k).clickable === true));
  // Nothing of the popups the page keeps hidden (Alternates Planning, Departure Time, Navigraph) is read.
  const all = JSON.stringify(els);
  for (const word of ['ALTERNATES PLANNING', 'Select UTC Departure Time', 'Navigraph Authentication', 'Confirm Changes', 'Hours'])
    assert.ok(all.indexOf(word) < 0, word);
});

test('the flight planner is the same page with a plan imported, and its Callsign is read as the flight\'s', () => {
  const plain = open('efb_flightplanner').els.map(e => e.key);
  const plan = open('efb_flightplanner_plan').els.map(e => e.key);
  assert.deepStrictEqual(plan, plain);
  // A typed callsign is read as typed: it is the flight's, not a logon.
  const typed = open('efb_flightplanner', w => { [].filter.call(w.document.querySelectorAll('input'), i => i.getAttribute('placeholder') === 'ZZZZ0000')[0].value = 'DLH350'; });
  const cs = byKey(typed.els, 'field:Callsign');
  assert.deepStrictEqual([cs.text, cs.value, cs.secret], ['Callsign', 'DLH350', undefined]);
});

test('a box on the planner that names an account is still secret there, and a password input always', () => {
  const MADE_UP = 'QX7-NOT-A-REAL-ID';
  const { A, scrape } = open('efb_flightplanner', w => {
    const inputs = w.document.querySelectorAll('.page-flight-planner input.input-field__input');
    const airline = [].filter.call(inputs, i => i.getAttribute('placeholder') === 'ZZZ')[0];
    airline.closest('.input-field').querySelector('label').textContent = 'SimBrief User ID';
    airline.value = MADE_UP;
    const reg = [].filter.call(inputs, i => i.getAttribute('placeholder') === 'Registration')[0];
    reg.type = 'password';
    reg.value = MADE_UP;
  });
  const json = A.scrape();
  assert.ok(json.indexOf(MADE_UP) < 0, 'a value is in the scrape');
  const els = scrape();
  assert.strictEqual(byKey(els, 'field:SimBrief User ID').text, 'SimBrief User ID, 17 characters');
  assert.strictEqual(byKey(els, 'field:REG').text, 'REG, 17 characters');
});

test('the Callsign exemption is the flight planner\'s alone and for that exact label', () => {
  const MADE_UP = 'ZX-NOT-A-LOGON';
  const relabel = (fixture, selector, label) => open(fixture, w => {
    const box = w.document.querySelector(selector);
    box.closest('.input-field').querySelector('label').textContent = label;
    box.value = MADE_UP;
  });
  // A box labelled plain "Callsign" anywhere else is secret by rule, as it was before the exemption.
  const outside = relabel('efb_settings_simulation', 'input[placeholder="Pause at ToD Distance"]', 'Callsign');
  const named = outside.els.find(e => e.key === 'field:Callsign');
  assert.deepStrictEqual([named.secret, named.value, named.text], [true, undefined, 'Callsign, 14 characters']);
  assert.ok(outside.A.scrape().indexOf(MADE_UP) < 0);
  // A "Hoppie Callsign" box on the planner page itself is named by its length only.
  const inside = relabel('efb_flightplanner', '.page-flight-planner input[placeholder="ZZZ"]', 'Hoppie Callsign');
  const hoppie = inside.els.find(e => e.key === 'field:Hoppie Callsign');
  assert.deepStrictEqual([hoppie.secret, hoppie.value, hoppie.text], [true, undefined, 'Hoppie Callsign, 14 characters']);
  assert.ok(inside.A.scrape().indexOf(MADE_UP) < 0);
});

test('a box of the flight planner is set by the measured typing and read back', () => {
  const { A, window, scrape, els } = open('efb_flightplanner');
  A.SET_WAIT_MS = 0;
  const depart = byKey(els, 'field:Depart *');
  assert.strictEqual(A.setValue(depart.idx, 'EDDH'), 'ok');
  assert.strictEqual(byKey(scrape(), 'field:Depart *').value, 'EDDH');
  assert.strictEqual(scrape().filter(e => e.kind === 'alert').length, 0);
  // A box the tablet empties again is said.
  window.document.querySelector('[data-a350-efb-idx="' + byKey(scrape(), 'field:Depart *').idx + '"]').addEventListener('change', e => { e.target.value = ''; });
  A.setValue(byKey(scrape(), 'field:Depart *').idx, 'EDDK');
  assert.strictEqual(scrape().filter(e => e.kind === 'alert')[0].text, 'Depart * was not set to EDDK: the tablet shows nothing');
});

test('nothing hidden on the flight planner is read, and a question comes first and alone', () => {
  const hidden = open('efb_flightplanner', w => { w.document.querySelector('.fp-section__fueling').classList.add('hidden'); });
  assert.ok(!hidden.els.some(e => /Fueling|Block|Taxi|Tankering/.test(e.text)));
  const q = open('efb_flightplanner', w => {
    const p = w.document.querySelector('.popup-auth');
    p.classList.remove('hidden');
    p.querySelectorAll('[data-vis]').forEach(x => x.removeAttribute('data-vis'));
    p.removeAttribute('data-vis');
    p.closest('[data-vis]') && p.closest('[data-vis]').removeAttribute('data-vis');
  });
  assert.strictEqual(q.els[0].kind, 'alert');
  assert.ok(/Navigraph Authentication Required/.test(q.els[0].text));
  assert.deepStrictEqual(q.els.filter(e => e.kind === 'button').map(e => e.text), ['Close', 'Settings']);
  assert.ok(!q.els.some(e => e.text === 'Generate Plan'));
});
