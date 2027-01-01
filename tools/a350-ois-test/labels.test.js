const { test } = require('node:test');
const assert = require('node:assert');
const { scrape, load } = require('./run');

// 2.0.0 (plan v2-07 Task 5): a field is a div.selectable-row with its name in .selectable-row__label and its unit beside the box.
// The 1.2.8 rows wrote the OIS's validation result into the label cell ("AIRP" became "<OK>"); 2.0.0 has no such label, so the
// tests of that are gone (the AIRPORT and RWY rows show what was accepted as their value).
const PAGES = ['ois2_toperf_empty', 'ois2_toperf_filled', 'ois2_toperf_result', 'ois2_ldgperf_empty', 'ois2_ldgperf_result'];

// A field, choice row and switch keys on its name, never on what it shows: the shell keys an unkeyed control by its text, and a field
// rebuilt under the pilot's focus loses it (review 2026-10-29).
test('every field and choice row is keyed by its name', () => {
  for (const page of PAGES)
    for (const e of scrape(page).filter(e => ['text', 'select', 'range', 'checkbox'].includes(e.controlType))) {
      assert.ok(/^(field|rwy-dialog):./.test(e.key || ''), page + ': ' + e.text + ' keyed ' + e.key);
    }
});

test('a field keeps its key when its value or its unit changes', () => {
  const { window, A } = load('ois2_toperf_filled');
  const key = els => els.find(e => e.key === 'field:QNH');
  const before = key(JSON.parse(A.scrape()).elements);
  const input = window.document.querySelector('[' + A.ATTR + '="' + before.idx + '"]');
  input.value = '29.92';
  input.closest('.selectable-row').querySelector('.perf-inputs__unit').textContent = 'inHg';
  const after = key(JSON.parse(A.scrape()).elements);
  assert.equal(before.text, 'QNH, hpa');
  assert.equal(after.text, 'QNH, inHg');
  assert.equal(after.value, '29.92');
  assert.equal(after.key, before.key);
});

// The row shows its pick as its value; a press opens its list, so it is a plain button, never a cycler that re-announces.
test('the AIRPORT and RWY rows show what was accepted and are not cyclers', () => {
  const els = scrape('ois2_toperf_result');
  for (const [key, text] of [['button:AIRPORT', 'AIRPORT: EDHI'], ['button:RWY', 'RWY: 23']]) {
    const b = els.find(e => e.key === key);
    assert.equal(b.text, text);
    assert.ok(!b.announceChange, key + ' opens a list: nothing to re-announce');
  }
});

test('no element text carries the OIS angle brackets or a chevron icon', () => {
  for (const f of PAGES) for (const e of scrape(f)) assert.ok(!/[<>]/.test(e.text || ''), f + ': ' + e.text);
});

test('a unit key re-announces its new state', () => {
  const b = scrape('ois2_toperf_result').find(e => e.key === 'cycler:ALTIMETER');
  assert.ok(b && b.announceChange, 'ALTIMETER steps its unit');
  assert.equal(b.text, 'ALTIMETER: hpa');
});
