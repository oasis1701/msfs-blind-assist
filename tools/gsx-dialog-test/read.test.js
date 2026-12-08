'use strict';
const { test } = require('node:test');
const assert = require('node:assert');
const { load } = require('./run');

function read(fixture, fields, mutate) {
  const ctx = load(fixture, fields);
  if (mutate) mutate(ctx);
  return JSON.parse(ctx.A.read());
}

test('the live EGLL choice dialog reads in full', () => {
  const r = read('choice-egll', { dialog: { n: 1, choice: 0 }, choice: 0 });
  assert.equal(r.present, true);
  assert.equal(r.n, 1);
  assert.equal(r.caption, 'iniBuilds EGLL London Heathrow - GSX Profile');
  assert.ok(r.text.startsWith('WELCOME TO iniBuilds EGLL London Heathrow!\n\nNEW FEATURE:'), r.text.slice(0, 80));
  assert.ok(r.text.endsWith('with this feature.'));
  assert.deepStrictEqual(r.choices, [
    { index: 0, text: 'AUTOMATIC (RECOMMENDED)', selected: true },
    { index: 1, text: 'MANUAL', selected: false }]);
  assert.deepStrictEqual(r.buttons, [{ answer: 'ok', text: 'OK' }, { answer: 'cancel', text: 'Cancel' }]);
  assert.deepStrictEqual(r.inputs, []);
  assert.equal(r.progress, null);
  assert.equal(r.unreadable, undefined);
});

test('the selected choice follows the element field, not the painted class', () => {
  // The fixture paints choice 0; the field says 1 (the pilot of a second screen clicked it).
  const r = read('choice-egll', { dialog: { n: 1, choice: 0 }, choice: 1 });
  assert.deepStrictEqual(r.choices.map((c) => c.selected), [false, true]);
});

test('with no choice field the painted class decides', () => {
  const r = read('choice-egll', { dialog: { n: 1 }, choice: null });
  assert.deepStrictEqual(r.choices.map((c) => c.selected), [true, false]);
});

test('inputs come in data-index order with their labels and values', () => {
  const r = read('input-three', { dialog: { n: 4 } });
  assert.deepStrictEqual(r.inputs, [
    { index: 0, label: 'Callsign', value: 'DAL123' },
    { index: 1, label: 'Gate', value: '' },
    { index: 2, label: 'Fuel (kg)', value: '15000' }]);
  assert.equal(r.caption, 'Flight Info');
  assert.equal(r.text, 'Enter flight details:');
});

test('an input reads the value typed since, not the attribute', () => {
  const r = read('input-three', { dialog: { n: 4 } }, ({ document }) => {
    document.querySelector('[data-index="1"]').value = 'B12';
  });
  assert.equal(r.inputs[1].value, 'B12');
});

test('a progress bar reads its percent and its Cancel button', () => {
  const r = read('progress', { dialog: { n: 7 }, progress: { n: 7, value: 40, max: 100, text: 'Loading passengers...' } });
  assert.deepStrictEqual(r.progress, { percent: 40 });
  assert.deepStrictEqual(r.buttons, [{ answer: 'cancel', text: 'Cancel' }]);
  assert.equal(r.text, 'Loading passengers...');
});

test('a progress bar without a Cancel button is still understood', () => {
  const r = read('progress', { dialog: { n: 7 } }, ({ document }) => {
    document.querySelector('.gsx-prompt-buttons').remove();
  });
  assert.equal(r.unreadable, undefined);
  assert.deepStrictEqual(r.buttons, []);
  assert.deepStrictEqual(r.progress, { percent: 40 });
});

test('progress percent is clamped', () => {
  const gauge = (text) => ({ document }) => { document.querySelector('#gsxDlgGaugeText').textContent = text; };
  assert.equal(read('progress', { dialog: { n: 7 } }, gauge('250 %')).progress.percent, 100);
  assert.equal(read('progress', { dialog: { n: 7 } }, gauge('-3 %')).progress.percent, 0);
  // No number painted: the element's own progress field decides, as GSX computes it.
  assert.equal(read('progress', { dialog: { n: 7 }, progress: { n: 7, value: 1, max: 0 } }, gauge('NaN %')).progress.percent, 100);
  assert.equal(read('progress', { dialog: { n: 7 }, progress: { n: 7, value: 25, max: 50 } }, gauge('')).progress.percent, 50);
  assert.equal(read('progress', { dialog: { n: 7 } }, gauge('NaN %')).progress.percent, 0);
  // A progress record of ANOTHER dialog is not this one's.
  assert.equal(read('progress', { dialog: { n: 7 }, progress: { n: 6, value: 9, max: 10 } }, gauge('')).progress.percent, 0);
});

test('a missing title falls back to GSX', () => {
  const r = read('message-ok-cancel', { dialog: { n: 2 } }, ({ document }) => {
    document.querySelector('ingame-ui').removeAttribute('title');
  });
  assert.equal(r.caption, 'GSX');
});

test('no dialog field means not present', () => {
  assert.deepStrictEqual(read('message-ok-cancel', { dialog: null }), { present: false });
});

test('no dialog element means not present', () => {
  const r = read('message-ok-cancel', { dialog: { n: 2 } }, ({ el }) => el.remove());
  assert.deepStrictEqual(r, { present: false });
});

test('a layout with no message is unreadable and carries its plain text', () => {
  const r = read('message-ok-cancel', { dialog: { n: 2 } }, ({ document }) => {
    document.querySelector('#gsxDlgText').removeAttribute('id');
  });
  assert.equal(r.present, true);
  assert.equal(r.unreadable, true);
  assert.ok(r.plain.includes('Override pushback direction?'));
  assert.ok(r.plain.includes('OK'));
});

test('a message with no button and no gauge is unreadable', () => {
  const r = read('message-ok-cancel', { dialog: { n: 2 } }, ({ document }) => {
    document.querySelector('.gsx-prompt-buttons').remove();
  });
  assert.equal(r.unreadable, true);
});

test('a choice row GSX gave no number is not understood', () => {
  const r = read('choice-egll', { dialog: { n: 1, choice: 0 }, choice: 0 }, ({ document }) => {
    document.querySelector('[data-choice="1"]').removeAttribute('data-choice');
  });
  assert.equal(r.unreadable, true);
  assert.ok(r.plain.includes('MANUAL'));
});

test('a text field GSX gave no number is not understood', () => {
  const r = read('input-three', { dialog: { n: 4 } }, ({ document }) => {
    document.querySelector('[data-index="1"]').removeAttribute('data-index');
  });
  assert.equal(r.unreadable, true);
});

test('unreadable html carries no input value', () => {
  const r = read('input-three', { dialog: { n: 4 } }, ({ document }) => {
    document.querySelector('#gsxDlgText').removeAttribute('id');
    document.querySelector('[data-index="1"]').value = 'TYPED-SECRET';
  });
  assert.equal(r.unreadable, true);
  assert.ok(r.html.includes('gsx-dialog-input'));
  assert.ok(!r.html.includes('DAL123'), 'a default value is still a value');
  assert.ok(!r.html.includes('TYPED-SECRET'));
  assert.ok(r.html.length <= 4000);
});

test('read never focuses anything and changes nothing', () => {
  const ctx = load('input-three', { dialog: { n: 4 } });
  const before = ctx.el.outerHTML;
  ctx.A.read();
  assert.equal(ctx.window.__focuses, 0);
  assert.equal(ctx.document.activeElement, ctx.document.body);
  assert.equal(ctx.el.outerHTML, before);
});

test('a page that throws gives an error, never an exception', () => {
  const ctx = load('message-ok-cancel', { dialog: { n: 2 } });
  Object.defineProperty(ctx.el, 'dialog', { get() { throw new Error('boom'); } });
  const r = JSON.parse(ctx.A.read());
  assert.ok(typeof r.error === 'string' && r.error.includes('boom'));
});
