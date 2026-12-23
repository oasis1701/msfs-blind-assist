'use strict';
// The smaller pages of the 2.0.0 OIS (plan v2-07 Task 6): Flt Ops Sts, Enroute and the first officer's menu. Fixtures:
// fixtures/ois2_fltopssts_*.html, ois2_enroute_*.html, ois2_fo_menu_plan.html (captured live 2026-12-19).
const { test } = require('node:test');
const assert = require('node:assert');
const { load } = require('./run');

const read = (f, opts) => { const r = load(f, opts); const j = JSON.parse(r.A.scrape()); return { ...r, els: j.elements, page: j.page }; };
const byKey = (els, key) => els.find(e => e.key === key);
const texts = els => els.map(e => e.text || '');
const elOf = (window, A, e) => window.document.querySelector('[' + A.ATTR + '="' + e.idx + '"]');

test('FLT OPS STS reads', () => {
  const { page, els } = read('ois2_fltopssts_plan');
  assert.equal(page, 'Flt Ops Sts');
  const type = byKey(els, 'readout:AIRCRAFT TYPE');
  assert.deepEqual([type.kind, type.text], ['static', 'AIRCRAFT TYPE: A350-900']);
  const boxes = els.filter(e => e.controlType === 'text');
  assert.deepEqual(boxes.map(e => [e.key, e.text, e.value]), [
    ['field:AIRCRAFT REGISTRATION', 'AIRCRAFT REGISTRATION', 'I-JFHV'],
    ['field:FLIGHT NUMBER', 'FLIGHT NUMBER, missing', ''],
    ['field:CALLSIGN', 'CALLSIGN, missing', ''],
    ['field:FROM', 'FROM, missing', ''],
    ['field:TO', 'TO, missing', '']], 'a row with nothing entered carries the OIS\'s missing mark: said, and gone once it is filled');
  assert.deepEqual(els.filter(e => e.kind === 'button' && /^(SIMBRIEF IMPORT|DONE)$/.test(e.text)).map(e => e.text), ['SIMBRIEF IMPORT', 'DONE']);
  assert.ok(!els.some(e => e.kind === 'static' && /^(AIRCRAFT REGISTRATION|FLIGHT NUMBER|CALLSIGN|FROM|TO)/.test(e.text)), 'no label is also loose text');
});

test('FLT OPS STS: a filled page loses its missing marks', () => {
  const { els } = read('ois2_fltopssts_imported');
  assert.deepEqual(els.filter(e => e.controlType === 'text').map(e => [e.key, e.text, e.value]), [
    ['field:AIRCRAFT REGISTRATION', 'AIRCRAFT REGISTRATION', 'I-JFHV'],
    ['field:FLIGHT NUMBER', 'FLIGHT NUMBER', '350'],
    ['field:CALLSIGN', 'CALLSIGN', 'DLH350'],
    ['field:FROM', 'FROM', 'EDHI'],
    ['field:TO', 'TO', 'LFBO']], 'the same keys as before the import: the field is not rebuilt under the pilot');
});

test('FLT OPS STS takes a typed value, and SIMBRIEF IMPORT is a click', () => {
  const { A, window, els } = read('ois2_fltopssts_plan');
  const from = byKey(els, 'field:FROM');
  assert.equal(A.setValue(from.idx, 'EDDH'), 'ok');
  assert.equal(elOf(window, A, from).value, 'EDDH');
  const imp = byKey(els, 'button:SIMBRIEF IMPORT');
  let clicks = 0;
  elOf(window, A, imp).addEventListener('click', () => clicks++);
  assert.equal(A.clickElement(imp.idx), 'ok');
  assert.equal(clicks, 1);
});

test('FLT OPS STS while the import runs: its pop-up alone, the plan after it', () => {
  assert.equal(read('ois2_fltopssts_importing').els.length, 1);
  assert.ok(read('ois2_fltopssts_importing').els[0].text.indexOf('Importing from Simbrief') >= 0);
  const { els } = read('ois2_fltopssts_imported');
  assert.ok(!els.some(e => e.kind === 'alert'), 'nothing is said once it is done');
});

test('an en route page reads', () => {
  for (const f of ['ois2_enroute_empty', 'ois2_enroute_plan']) {
    const { page, els } = read(f);
    assert.equal(page, 'Enroute', f);
    const map = els.filter(e => e.text === 'Map picture (not readable)');
    assert.equal(map.length, 1, f + ': the map is a picture, said once');
    assert.equal(map[0].kind, 'static');
    const b = els.filter(e => e.kind === 'button' && !/^(Menu|Terml|Enroute|Flt|Loadsheet|T\.O|LDG|Options|AOC)/.test(e.text)).map(e => e.text);
    // (these first captures cut the svgs out: the day / night key is blank here and read in ois2_enroute_icons, charts.test.js)
    assert.deepEqual(b, ['Aircraft (selected)', 'Zoom in', 'Zoom out', 'STANDARD', 'IFR HIGH (selected)', 'IFR LOW', 'VFR', 'WORLD'], f + ': the map\'s keys and its types');
    assert.ok(!texts(els).some(t => /WPT|role|png|navigraph/i.test(t)), f + ': nothing hidden, no tile is read');
    const at = els.indexOf(map[0]);
    assert.ok(els.slice(0, at).some(e => e.key === 'ois-shortcut:Enroute'), 'the shortcut bar comes before the page');
    assert.equal(byKey(els, 'ois-shortcut:Enroute').text, 'Enroute (current page)');
  }
  assert.deepEqual(texts(read('ois2_enroute_empty').els), texts(read('ois2_enroute_plan').els), 'the plan changes nothing a pilot can read');
});

test("the first officer's menu reads", () => {
  const { page, els } = read('ois2_fo_menu_plan');
  assert.equal(page, 'Flt Ops Menu');
  // The menu's own columns start at the Performance heading; the shortcut buttons above it carry the same names.
  const rows = els.slice(els.findIndex(e => e.key === 'heading:Performance')).filter(e => e.kind === 'heading' || e.kind === 'button');
  assert.deepEqual(rows.map(e => e.text), ['Performance', 'T.O Perf', 'LDG Perf', 'Loadsheet', 'Documentation', 'OPS LIBRARY',
    'Mission', 'Terml Chart', 'Enroute', 'Flt Folder', 'Utilities', 'Flt Ops Sts', 'Flt Ops Clear / Turnaround']);
  const ops = rows.find(e => /^OPS LIBRARY/.test(e.text));
  assert.equal(ops.disabled, true, 'OPS LIBRARY is unavailable');
  assert.ok(els.some(e => e.key === 'readout:registration'), 'the aircraft registration is read');
});
