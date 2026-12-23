const { test } = require('node:test');
const assert = require('node:assert');
const { load } = require('./run');

// Plan v2-08 Task 6: the GSX page (page-gsx): its options and automation switches, GSX's status with its labels, and GSX's own menu
// (its title line, its items as buttons, the refresh and remote control buttons, the state lines). The expected list was read
// against the fixture's markup.
const shape = e => (e.kind === 'heading' ? 'h' + e.level : (e.controlType || (e.kind === 'static' ? 'line' : e.kind)));
const open = (fixture, before) => {
  const { A, window } = load(fixture, { agent: 'efb', before });
  const scrape = () => JSON.parse(A.scrape()).elements;
  return { A, window, scrape, els: scrape() };
};
const byKey = (els, key) => els.find(e => e.key === key);
const stamped = (window, el) => window.document.querySelector('[data-a350-efb-idx="' + el.idx + '"]');
const shownAll = e => [e].concat([].slice.call(e.querySelectorAll('*'))).forEach(x => x.removeAttribute('data-vis'));

const GSX = [
  ['h1', 'GSX'], ['button', 'Back'], ['button', 'Notifications'], ['button', 'Quick menu'],
  ['h2', 'GSX Options'],
  ['button', 'Integration, on'], ['button', 'Service Notifications, off'], ['button', 'Auto Import Simbrief, on'],
  ['h2', 'Service Automation'],
  ['button', 'Catering, off'], ['button', 'Pushback, off'], ['button', 'Deboarding, off'], ['button', 'GPU Connection on Arrival, off'],
  ['button', 'Chocks on Arrival, off'], ['button', 'Jetways on Arrival, off'],
  ['h2', 'GSX Status'],
  ['line', 'GSX Connection: Connected'], ['line', 'Update State: Up to date'], ['line', 'Info: Our airplane is Parked'],
  ['h2', 'GSX Menu'],
  ['button', 'Refresh menu'], ['button', 'TOGGLE REMOTE CONTROL, OFF'],
  ['line', 'Activate Services at EDHI/Finkenwerder Parking 201R'],
  ['button', 'Request Deboarding'], ['button', 'Request Catering service'], ['button', 'Request Refueling'], ['button', 'Request Boarding'],
  ['button', 'Prepare for Push-back and Departure'], ['button', 'No Jetways here'], ['button', 'Operate Stairs'],
  ['button', 'Additional Services ▶'], ['button', 'Customize this Parking position'], ['button', 'Reposition Aircraft'],
  ['line', 'Our iniBuilds A350 is Parked'], ['line', 'EDHI - Finkenwerder • Germany (civil) • Parking 201R'], ['line', 'BVI'],
  ['line', 'Ramp GA Medium • max wingspan 22m']
];

test('the GSX page reads its options, its status and GSX\'s own menu', () => {
  assert.deepStrictEqual(open('efb_gsx').els.map(e => [shape(e), e.text]), GSX);
});

test('the GSX page\'s title, which repeats the page\'s name, is read once', () => {
  assert.strictEqual(open('efb_gsx').els.filter(e => e.text === 'GSX').length, 1);
});

test('a GSX menu item is pressed as the tablet\'s own button, with no question of the app\'s', () => {
  const { A, window, els } = open('efb_gsx');
  const refuel = els.find(e => e.text === 'Request Refueling');
  assert.ok(refuel.clickable && refuel.idx > 0 && refuel.disabled === false);
  const seen = [];
  ['mouseenter', 'mouseover', 'mousedown', 'mouseup', 'click'].forEach(n => stamped(window, refuel).addEventListener(n, () => seen.push(n)));
  assert.strictEqual(A.clickElement(refuel.idx), 'ok');
  assert.deepStrictEqual(seen, ['mouseenter', 'mouseover', 'mousedown', 'mouseup', 'click']);
  // The menu's items are keyed by their words, so a menu that changes keeps each item's key.
  assert.strictEqual(refuel.key, 'gsx-menu:Request Refueling');
  // A switch is read as a switch with its state.
  assert.strictEqual(byKey(els, 'switch:Integration').announceChange, true);
});

test('GSX\'s menu while it loads, while empty and while idle reads what the tablet shows', () => {
  const loading = open('efb_gsx', w => {
    const box = w.document.querySelector('.gsx-menu__loading');
    shownAll(box);
    box.querySelectorAll('span')[1].textContent = '40%';
    w.document.querySelector('.gsx-menu__content-columns').classList.add('hidden');
  }).els.map(e => e.text);
  assert.ok(loading.includes('GSX loading: 40%'));
  assert.ok(!loading.includes('Request Refueling'));
  const idle = open('efb_gsx', w => {
    const box = w.document.querySelector('.gsx-menu__idle');
    box.classList.remove('hidden');
    shownAll(box);
    w.document.querySelector('.gsx-menu__content-columns').classList.add('hidden');
  }).els;
  const t = idle.map(e => e.text);
  assert.ok(t.includes('Menu is Idle. if refresh does not work, please try opening the GSX app from the toolbar.'));
  assert.ok(byKey(idle, 'gsx:Refresh').clickable);
  const empty = open('efb_gsx', w => {
    const box = w.document.querySelector('.gsx-menu__empty');
    box.classList.remove('hidden');
    shownAll(box);
  }).els.map(e => e.text);
  assert.ok(empty.includes('Toggle the menu to display available GSX services.'));
  // Each of them is absent while the tablet hides it.
  const plain = open('efb_gsx').els.map(e => e.text).join('|');
  assert.ok(!/GSX loading|Menu is Idle|Toggle the menu/.test(plain));
});

test('a GSX status row the tablet hides is not read', () => {
  const t = open('efb_gsx', w => w.document.querySelectorAll('.gsx-status__row')[1].setAttribute('data-hidden', 'true')).els.map(e => e.text);
  assert.ok(!t.some(x => /^Update State/.test(x)));
  assert.ok(t.includes('GSX Connection: Connected'));
});
