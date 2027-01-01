const { test } = require('node:test');
const assert = require('node:assert');
const { load } = require('./run');

// Plan v2-08 Task 10c: the Ground Services tab's Doors section is the picture of the aircraft from above (svg.ground-doors__svg), the
// tablet's only control for the doors and the slides. The five fixtures were captured live with the picture's structure put
// back. Each line is [kind, text, key].
const open = (fixture, before) => {
  const { A, window } = load(fixture, { agent: 'efb', before });
  const scrape = () => JSON.parse(A.scrape()).elements;
  return { A, window, scrape, els: scrape() };
};
const shape = e => (e.kind === 'heading' ? 'h' + e.level : (e.controlType || (e.kind === 'static' ? 'line' : e.kind)));
// The Doors section: from its heading up to the next heading (Connections).
const doorsSection = els => {
  const at = els.findIndex(e => e.key === 'ground:Doors');
  assert.ok(at >= 0, 'the Doors heading is read');
  const end = els.findIndex((e, i) => i > at && e.kind === 'heading');
  return els.slice(at + 1, end < 0 ? els.length : end);
};
const rows = els => els.map(e => [shape(e), e.text, e.key]);
const byKey = (els, key) => els.find(e => e.key === key);
const stamped = (window, el) => window.document.querySelector('[data-a350-efb-idx="' + el.idx + '"]');
const PRESS = ['mouseenter', 'mouseover', 'mousedown', 'mouseup', 'click'];

const ORDER = ['1L', '1R', '2L', '2R', '3L', '3R', '4L', '4R', 'FWDCargo', 'AFTCargo', 'BulkCargo'];
const NAMES = { FWDCargo: 'FWD Cargo', AFTCargo: 'AFT Cargo', BulkCargo: 'Bulk Cargo' };
const doors = (states, arm) => [
  ['button', arm || 'Arm All Doors', 'ground:doors:arm'],
  ['button', 'Loading Config', 'ground:doors:loading'],
  ['button', 'Close Doors', 'ground:doors:close']
].concat(ORDER.map(id => ['button', (NAMES[id] || 'Door ' + id) + ', ' + (states[id] || 'closed'), 'ground:door:' + id]))
  .concat([['line', 'RAT', 'ground:doors:rat']]);
const PAX = ['1L', '1R', '2L', '2R', '3L', '3R', '4L', '4R'];

test('every door closed: the three keys, then each door closed, then the RAT', () => {
  assert.deepStrictEqual(rows(doorsSection(open('efb_groundops_services_doors_closed').els)), doors({}));
});

test('the slides armed: the eight passenger doors armed, the cargo doors closed, the key says Disarm All Doors', () => {
  const armed = {};
  PAX.forEach(id => { armed[id] = 'armed'; });
  assert.deepStrictEqual(rows(doorsSection(open('efb_groundops_services_doors_armed').els)), doors(armed, 'Disarm All Doors'));
});

test('door 1L open, then the forward cargo door in transit, then open', () => {
  assert.deepStrictEqual(rows(doorsSection(open('efb_groundops_services_door_1l_open').els)), doors({ '1L': 'open' }));
  assert.deepStrictEqual(rows(doorsSection(open('efb_groundops_services_door_1l_open_fwd_cargo_transit').els)),
    doors({ '1L': 'open', FWDCargo: 'in transit' }));
  assert.deepStrictEqual(rows(doorsSection(open('efb_groundops_services_door_1l_fwd_cargo_open').els)),
    doors({ '1L': 'open', FWDCargo: 'open' }));
});

test('the doors are read front to back, left before right, then the cargo doors, though the picture draws them back to front', () => {
  const { window, els } = open('efb_groundops_services_doors_closed');
  const drawn = [].map.call(window.document.querySelectorAll('svg.ground-doors__svg g.door'), g => g.id.replace(/^Door_/, ''));
  assert.deepStrictEqual(drawn, ['4R', '4L', '3R', '3L', 'BulkCargo', 'AFTCargo', 'FWDCargo', '2R', '2L', '1R', '1L']);
  assert.deepStrictEqual(doorsSection(els).filter(e => /^ground:door:/.test(e.key)).map(e => e.key.substr(12)), ORDER);
});

test('a door and the arm key keep their item key when their words change; each reads back after a press', () => {
  const closed = open('efb_groundops_services_doors_closed').els, armed = open('efb_groundops_services_doors_armed').els;
  assert.strictEqual(byKey(closed, 'ground:doors:arm').text, 'Arm All Doors');
  assert.strictEqual(byKey(armed, 'ground:doors:arm').text, 'Disarm All Doors');
  const fwd = ['efb_groundops_services_doors_closed', 'efb_groundops_services_door_1l_open_fwd_cargo_transit',
    'efb_groundops_services_door_1l_fwd_cargo_open'].map(f => byKey(open(f).els, 'ground:door:FWDCargo').text);
  assert.deepStrictEqual(fwd, ['FWD Cargo, closed', 'FWD Cargo, in transit', 'FWD Cargo, open']);
  // The new state is the one thing the screen reader cannot say: read back as the page's latching keys are (A.readToggle).
  const section = doorsSection(closed);
  assert.ok(section.filter(e => /^ground:door:/.test(e.key)).every(e => e.announceChange === true && e.clickable && e.idx > 0));
  assert.strictEqual(byKey(section, 'ground:doors:arm').announceChange, true);
  assert.ok(!byKey(section, 'ground:doors:loading').announceChange && !byKey(section, 'ground:doors:close').announceChange);
  assert.ok(!section.some(e => e.text === 'picture, not readable'));
});

test('a press on a door lands on its state mark, and a key\'s on its own group', () => {
  const { A, window, els } = open('efb_groundops_services_doors_closed');
  const marks = {
    'ground:door:1L': '#Door_1L path.door-state-path', 'ground:door:FWDCargo': '#Door_FWDCargo path.door-state-path',
    'ground:door:BulkCargo': '#Door_BulkCargo path.door-state-path',
    'ground:doors:arm': 'g.arm-slides', 'ground:doors:loading': 'g.loading-config', 'ground:doors:close': 'g.doors-close'
  };
  for (const key of Object.keys(marks)) {
    const item = byKey(els, key), target = window.document.querySelector(marks[key]);
    assert.strictEqual(stamped(window, item), target, key);
    const seen = [];
    PRESS.forEach(n => target.addEventListener(n, () => seen.push(n)));
    assert.strictEqual(A.clickElement(item.idx), 'ok', key);
    assert.deepStrictEqual(seen, PRESS, key);
  }
});

test('a press on a door is the tablet\'s own: its new state is read on the next scrape', () => {
  const { A, scrape, els } = open('efb_groundops_services_doors_closed', w => {
    const mark = w.document.querySelector('#Door_1L path.door-state-path');
    mark.addEventListener('click', () => mark.classList.toggle('active'));
  });
  assert.strictEqual(A.clickElement(byKey(els, 'ground:door:1L').idx), 'ok');
  assert.strictEqual(byKey(scrape(), 'ground:door:1L').text, 'Door 1L, open');
});

test('a state mark the app does not know reads "state not known", and a door with no mark reads its name only', () => {
  const { els } = open('efb_groundops_services_doors_closed', w => {
    w.document.querySelector('#Door_2R path.door-state-path').classList.add('blocked');
    w.document.querySelector('#Door_3L path.door-state-path').classList.add('active', 'armed');
    const m = w.document.querySelector('#Door_4L path.door-state-path');
    m.parentNode.removeChild(m);
  });
  assert.strictEqual(byKey(els, 'ground:door:2R').text, 'Door 2R, state not known');
  assert.strictEqual(byKey(els, 'ground:door:3L').text, 'Door 3L, state not known');
  const bare = byKey(els, 'ground:door:4L');
  assert.deepStrictEqual([shape(bare), bare.text, bare.idx, bare.clickable], ['line', 'Door 4L', 0, undefined]);
});

test('a door the app does not know is read after the eleven, in the picture\'s order, by its drawn text', () => {
  const { els } = open('efb_groundops_services_doors_closed', w => {
    const svg = w.document.querySelector('svg.ground-doors__svg');
    ['5L', '5R'].forEach(id => {
      const g = w.document.querySelector('#Door_1L').cloneNode(true);
      g.setAttribute('id', 'Door_' + id);
      g.querySelector('text').textContent = 'Door ' + id;
      svg.insertBefore(g, svg.querySelector('#Door_4R'));
    });
  });
  const keys = doorsSection(els).filter(e => /^ground:door:/.test(e.key));
  assert.deepStrictEqual(keys.map(e => e.text).slice(-3), ['Bulk Cargo, closed', 'Door 5L, closed', 'Door 5R, closed']);
});

test('a door the capture marks as not drawn is not read, and neither is a RAT with no word', () => {
  const { els } = open('efb_groundops_services_doors_closed', w => {
    const g = w.document.querySelector('#Door_2L');
    [g].concat([].slice.call(g.querySelectorAll('*'))).forEach(e => e.setAttribute('data-vis', '0'));
    w.document.querySelector('#Door_Rat_Text').textContent = '';
  });
  const section = doorsSection(els);
  assert.ok(!byKey(section, 'ground:door:2L'));
  assert.ok(!byKey(section, 'ground:doors:rat'));
  assert.strictEqual(section.length, 3 + 10);
});

test('the old capture, its picture emptied, reads the Doors heading and no door, with no error', () => {
  const { A } = load('efb_groundops_services', { agent: 'efb' });
  const res = JSON.parse(A.scrape());
  assert.strictEqual(res.ok, true);
  assert.deepStrictEqual(doorsSection(res.elements), []);
});
