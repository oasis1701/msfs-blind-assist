'use strict';
const { test } = require('node:test');
const assert = require('node:assert');
const { checklistsPage, load, scrape } = require('./run');

// The Abnormal list in the EFB's order: advisories, cautions, warnings, alphabetical in each.
const ABNORMAL = [
  { code: 'A1', type: 'advisory', title: 'AC BEARING L and/or R' },
  { code: 'B4', type: 'advisory-pfd', title: 'ALT' },
  { code: 'B7', type: 'advisory', title: 'AP FAIL' },
  { code: 'K4', type: 'caution', title: 'BATTERY AMPS L and/or R' },
  { code: 'L1', type: 'caution-clr', title: 'BATTERY OFF L and/or R' },
  { code: 'R1', type: 'warning', title: 'CABIN ALTITUDE' },
  { code: 'R2', type: 'warning-pfd', title: 'PULL UP' },
];
const EMERGENCY = [
  { code: 'A1', title: 'ENGINE FIRE' },
  { code: 'A2', title: 'SMOKE OR FIRE' },
];
const COLOUR_IDX = 3, SECTION_IDX = 1;
const byText = (els, t) => els.find(e => e.text === t);

test('Abnormal reads a Colour list in the EFB order, then only that colour\'s checklists, name first', () => {
  const els = scrape(load(checklistsPage('Abnormal', ABNORMAL)));
  const colour = byText(els, 'Colour'), list = byText(els, 'Checklist');
  assert.deepStrictEqual([colour.options, colour.value, colour.idx], [['Advisory', 'Caution', 'Warning'], 'Advisory', COLOUR_IDX]);
  assert.deepStrictEqual(list.options, ['AC BEARING L and/or R, A1', 'ALT, PFD, B4', 'AP FAIL, B7']);
  assert.strictEqual(list.value, 'AC BEARING L and/or R, A1');
  assert.ok(els.indexOf(colour) < els.indexOf(list), 'Colour comes before Checklist');
  assert.ok(els.some(e => e.kind === 'heading' && / \(1 of 3\)$/.test(e.text)), 'the count is within the colour');
});

test('picking a colour opens its first checklist and lists only that colour', () => {
  const a = load(checklistsPage('Abnormal', ABNORMAL));
  scrape(a);
  assert.strictEqual(a.setValue(COLOUR_IDX, 'Caution'), 'ok');
  const els = scrape(a);
  assert.strictEqual(byText(els, 'Colour').value, 'Caution');
  const list = byText(els, 'Checklist');
  assert.deepStrictEqual(list.options, ['BATTERY AMPS L and/or R, K4', 'BATTERY OFF L and/or R, L1']);
  assert.strictEqual(list.value, 'BATTERY AMPS L and/or R, K4');
  assert.ok(els.some(e => e.text === '1. STEP OF BATTERY AMPS L and/or R'), 'the first caution\'s steps are read');
});

test('choosing the colour already showing keeps the checklist open', () => {
  const a = load(checklistsPage('Abnormal', ABNORMAL));
  scrape(a);
  a.setValue(SECTION_IDX, 'AP FAIL, B7');
  assert.strictEqual(a.setValue(COLOUR_IDX, 'Advisory'), 'ok');
  assert.strictEqual(byText(scrape(a), 'Checklist').value, 'AP FAIL, B7');
});

test('a checklist picked by name sets the colour to its own', () => {
  const a = load(checklistsPage('Abnormal', ABNORMAL));
  scrape(a);
  assert.strictEqual(a.setValue(SECTION_IDX, 'PULL UP, PFD, R2'), 'ok');
  const els = scrape(a);
  assert.strictEqual(byText(els, 'Colour').value, 'Warning');
  assert.strictEqual(byText(els, 'Checklist').value, 'PULL UP, PFD, R2');
});

test('a colour the tab does not have is refused', () => {
  const a = load(checklistsPage('Abnormal', ABNORMAL));
  scrape(a);
  assert.strictEqual(a.setValue(COLOUR_IDX, 'Status'), 'none');
});

test('Emergency has no colours: one list, name first', () => {
  const els = scrape(load(checklistsPage('Emergency', EMERGENCY)));
  assert.strictEqual(byText(els, 'Colour'), undefined);
  assert.deepStrictEqual(byText(els, 'Checklist').options, ['ENGINE FIRE, A1', 'SMOKE OR FIRE, A2']);
});

test('Normal has neither colours nor codes: the title alone', () => {
  const els = scrape(load(checklistsPage('Normal', [{ title: 'PREFLIGHT' }, { title: 'BEFORE START' }])));
  assert.strictEqual(byText(els, 'Colour'), undefined);
  assert.deepStrictEqual(byText(els, 'Checklist').options, ['PREFLIGHT', 'BEFORE START']);
});
