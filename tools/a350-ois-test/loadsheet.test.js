'use strict';
// The Loadsheet page of the 2.0.0 OIS (plan v2-07 Task 6): its rows, the ZFW and fuel boxes, the SET ZFW / SET FUEL menus and
// the details panel (a table of value boxes, read row by row with the box's own label first). Fixtures: fixtures/ois2_loadsheet_*.html,
// captured live 2026-12-19.
const { test } = require('node:test');
const assert = require('node:assert');
const { load } = require('./run');

const read = (f, opts) => { const r = load(f, opts); return { ...r, els: JSON.parse(r.A.scrape()).elements }; };
const texts = els => els.map(e => e.text || '');
const byKey = (els, key) => els.find(e => e.key === key);
const elOf = (window, A, e) => window.document.querySelector('[' + A.ATTR + '="' + e.idx + '"]');

test('the loadsheet reads its tables row by row', () => {
  const { els } = read('ois2_loadsheet_simbrief');
  const at = els.findIndex(e => e.key === 'heading:DETAILS - LOAD AND FUEL');
  assert.ok(at >= 0, 'the details panel has its own heading');
  assert.deepEqual([els[at].kind, els[at].level], ['heading', 2]);
  // Each value box is a line of its own, the box's label first, in the order the OIS draws them.
  assert.deepEqual(texts(els.slice(at + 1, at + 8)),
    ['PAX TOTAL: --', 'TOTAL CARGO T: --', 'FWD HOLD T: --', 'AFT HOLD T: --', 'BULK T: --', '% GWCG: 26.4', 'STANDARD DISTRIBUTION']);
  assert.deepEqual(els.slice(at + 1, at + 7).map(e => e.kind), Array(6).fill('static'));
  const section = els[at + 7];
  assert.deepEqual([section.kind, section.level], ['heading', 3], 'a section title is a heading');
  // The left list: the OIS's own rows in its own words, a box with the label as printed.
  const t = texts(els);
  for (const line of ['CONFIG: A350-900 (STD)', 'ZFWCG %MAC: 25.9']) assert.ok(t.includes(line), 'missing ' + line);
  for (const glued of ['PAX TOTAL--', 'FWD HOLD T--', 'BULK T--', '% GWCG26.4']) assert.ok(!t.includes(glued), 'no label glued to its value: ' + glued);
});

test('the details of LIMITING WEIGHTS and DOW/DOCG replace the load and fuel table', () => {
  const closed = read('ois2_loadsheet_simbrief').els;
  assert.ok(!texts(closed).some(x => /MAX TAKEOFF|DRY OPERATING/.test(x)), 'the hidden details are not read');
  assert.ok(!closed.some(e => e.text === 'BACK'), 'BACK is hidden until a detail is open');

  const lim = read('ois2_loadsheet_limiting_open').els;
  const at = lim.findIndex(e => e.key === 'heading:DETAILS - LIMITING WEIGHTS');
  assert.ok(at >= 0);
  assert.deepEqual(texts(lim.slice(at + 1, at + 5)),
    ['MAX TAXI WEIGHT T: --', 'MAX TAKEOFF WEIGHT T: 283.0', 'MAX LANDING WEIGHT T: 207.0', 'MAX ZERO FUEL WEIGHT T: 195.7']);
  assert.ok(!texts(lim).some(x => /PAX TOTAL|DRY OPERATING/.test(x)), 'only the open detail is read');
  assert.equal(byKey(lim, 'button:BACK').kind, 'button');

  const dow = read('ois2_loadsheet_dow_open').els;
  const d = dow.findIndex(e => e.key === 'heading:DETAILS - DOW/DOCG');
  assert.ok(d >= 0);
  assert.deepEqual(texts(dow.slice(d + 1, d + 3)), ['DRY OPERATING WEIGHT T: 140.0', 'DRY OPERATING CG %MAC: --.-']);
  assert.ok(!texts(dow).some(x => /MAX TAKEOFF|PAX TOTAL/.test(x)));
});

test('the LIMITING WEIGHTS and DOW/DOCG rows are buttons that press their row', () => {
  const { A, window, els } = read('ois2_loadsheet_empty');
  for (const name of ['LIMITING WEIGHTS', 'DOW/DOCG']) {
    const b = byKey(els, 'button:' + name);
    assert.ok(b, name);
    assert.deepEqual([b.kind, b.text, b.clickable, !!b.disabled], ['button', name, true, false]);
    let clicks = 0;
    elOf(window, A, b).addEventListener('click', () => clicks++);
    assert.equal(A.clickElement(b.idx), 'ok');
    assert.equal(clicks, 1, name + ' was clicked once');
  }
});

test('ZFW and the fuel boxes read with their labels and take a typed value', () => {
  const { A, window, els } = read('ois2_loadsheet_simbrief');
  const want = [['ZFW T', '168.1'], ['FOB T', '16.9'], ['TRIP FUEL T', '10.0'], ['TAXI FUEL T', '0.5']];
  assert.deepEqual(els.filter(e => e.controlType === 'text').map(e => [e.text, e.value]), want);
  for (const [label] of want) assert.ok(!els.some(e => e.kind === 'static' && e.text === label), label + ' is not also loose text');
  const zfw = byKey(els, 'field:ZFW T');
  assert.equal(A.setValue(zfw.idx, '170.5'), 'ok');
  assert.equal(elOf(window, A, zfw).value, '170.5');
  assert.deepEqual(read('ois2_loadsheet_empty').els.filter(e => e.controlType === 'text').map(e => [e.text, e.value]),
    [['ZFW T', ''], ['FOB T', ''], ['TRIP FUEL T', ''], ['TAXI FUEL T', '']], 'an empty page reads empty boxes');
});

test('SET ZFW and SET FUEL are disabled until SimBrief fills the page, then open their four choices', () => {
  const empty = read('ois2_loadsheet_empty').els;
  for (const k of ['button:SET ZFW', 'button:SET FUEL']) assert.equal(byKey(empty, k).disabled, true, k + ' while empty');
  assert.equal(!!byKey(empty, 'button:IMPORT SIMBRIEF').disabled, false, 'IMPORT SIMBRIEF is always on');

  const filled = read('ois2_loadsheet_simbrief').els;
  const zfwBtn = filled.find(e => /^SET ZFW/.test(e.text)), fuelBtn = filled.find(e => /^SET FUEL/.test(e.text));
  assert.deepEqual([zfwBtn.text, !!zfwBtn.disabled, zfwBtn.announceChange], ['SET ZFW (collapsed)', false, true]);
  assert.deepEqual([fuelBtn.text, !!fuelBtn.disabled, fuelBtn.announceChange], ['SET FUEL (collapsed)', false, true]);
  assert.ok(!texts(filled).includes('INSTANT'), 'a closed menu is not read');

  const CHOICES = ['INSTANT', 'REALISTIC - FAST', 'REALISTIC - REALTIME', 'LOAD WITH GSX'];
  for (const [fixture, name] of [['ois2_loadsheet_zfw_set', 'SET ZFW'], ['ois2_loadsheet_fuel_set', 'SET FUEL']]) {
    const { A, window, els } = read(fixture);
    const at = els.findIndex(e => e.key === 'button:' + name);
    assert.equal(els[at].text, name + ' (expanded)', fixture);
    assert.deepEqual(els.slice(at + 1, at + 5).map(e => [e.kind, e.text, e.clickable]), CHOICES.map(c => ['button', name + ': ' + c, true]), fixture);
    const other = name === 'SET ZFW' ? 'SET FUEL' : 'SET ZFW';
    assert.ok(els.some(e => e.text === other + ' (collapsed)'), 'the other menu stays closed');
    const picked = els[at + 1];
    let clicks = 0;
    elOf(window, A, picked).addEventListener('click', () => clicks++);
    assert.equal(A.clickElement(picked.idx), 'ok');
    assert.equal(clicks, 1, 'a choice is pressed with a click');
  }
});

test("the loadsheet's own pop-ups are not read while they are shut", () => {
  const t = texts(read('ois2_loadsheet_simbrief').els);
  assert.ok(!t.some(x => /REQUEST FINAL LOADSHEET|Are you sure|INFORMATION/.test(x)), 'neither pop-up is read');
  assert.ok(!t.includes('STOP'), 'STOP is hidden');
  assert.ok(!t.some(x => x === 'Close' || x === 'Confirm' || x === 'Cancel'));
});
