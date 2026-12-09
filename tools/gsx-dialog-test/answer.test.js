'use strict';
const { test } = require('node:test');
const assert = require('node:assert');
const { load } = require('./run');

function textOf(ctx) { return ctx.document.querySelector('#gsxDlgText').textContent; }

// The fields GSX's page held when each live fixture was captured (2026-12-09).
const INPUT_THREE = { dialog: { n: 7, choice: null } };
const MESSAGE = { dialog: { n: 2, choice: null } };
const PROGRESS = { dialog: { n: 9, choice: null }, progress: { n: 9, value: 20, max: 50, text: 'Phase two of two' } };

// GSX paints its text fields in data-index order. The agent must not depend on that, so the
// last field is moved to the front before answering.
function lastFieldFirst(ctx) {
  const fields = ctx.document.querySelectorAll('.gsx-dialog-field');
  fields[0].parentNode.insertBefore(fields[2], fields[0]);
  return ctx;
}

test('OK on the choice dialog sends the chosen index', () => {
  const ctx = load('choice-egll', { dialog: { n: 1, choice: 0 }, choice: 0 });
  const r = JSON.parse(ctx.A.answer(1, textOf(ctx), 'ok', 1, []));
  assert.deepStrictEqual(r, { ok: true, route: '_answer' });
  assert.deepStrictEqual(ctx.window.__sent, [{ n: 1, answer: 'ok', values: [], choice: 1 }]);
  // The page repaints the choice the way a click would.
  assert.ok(ctx.document.querySelector('[data-choice="1"]').classList.contains('gsx-on'));
  assert.ok(!ctx.document.querySelector('[data-choice="0"]').classList.contains('gsx-on'));
});

test('the live three-way choice sends another row than its default', () => {
  // Measured in the sim on 2026-12-09: answering this dialog with row 2 made the script's
  // choiceBox return 2.
  const ctx = load('choice-three', { dialog: { n: 8, choice: 1 }, choice: 1 });
  const r = JSON.parse(ctx.A.answer(8, 'Select pushback type:', 'ok', 2, []));
  assert.deepStrictEqual(r, { ok: true, route: '_answer' });
  assert.deepStrictEqual(ctx.window.__sent, [{ n: 8, answer: 'ok', values: [], choice: 2 }]);
  assert.ok(ctx.document.querySelector('[data-choice="2"]').classList.contains('gsx-on'));
  assert.ok(!ctx.document.querySelector('[data-choice="1"]').classList.contains('gsx-on'));
});

test('a null choice leaves the page\'s own choice alone', () => {
  const ctx = load('choice-egll', { dialog: { n: 1, choice: 0 }, choice: 0 });
  ctx.A.answer(1, textOf(ctx), 'cancel', null, []);
  assert.deepStrictEqual(ctx.window.__sent, [{ n: 1, answer: 'cancel', values: [], choice: 0 }]);
});

test('Yes, No and Cancel go out under GSX\'s own answer names', () => {
  for (const name of ['yes', 'no', 'cancel']) {
    const ctx = load('message-yes-no-cancel', { dialog: { n: 4, choice: null } });
    const r = JSON.parse(ctx.A.answer(4, textOf(ctx), name, null, []));
    assert.deepStrictEqual(r, { ok: true, route: '_answer' });
    assert.deepStrictEqual(ctx.window.__sent, [{ n: 4, answer: name, values: [], choice: null }]);
  }
});

test('the single live text field takes its value without focus', () => {
  const ctx = load('input-one', { dialog: { n: 6, choice: null } });
  const r = JSON.parse(ctx.A.answer(6, 'Enter fuel amount (kg):', 'ok', null, ['4711']));
  assert.equal(r.ok, true);
  assert.deepStrictEqual(ctx.window.__sent, [{ n: 6, answer: 'ok', values: ['4711'], choice: null }]);
  assert.equal(ctx.window.__focuses, 0);
  assert.equal(ctx.document.activeElement, ctx.document.body);
});

test('typed values go out in data-index order and no input is focused', () => {
  const ctx = lastFieldFirst(load('input-three', INPUT_THREE));
  const r = JSON.parse(ctx.A.answer(7, textOf(ctx), 'ok', null, ['T1', 'B12', '15250']));
  assert.equal(r.ok, true);
  assert.deepStrictEqual(ctx.window.__sent, [{ n: 7, answer: 'ok', values: ['T1', 'B12', '15250'], choice: null }]);
  assert.equal(ctx.window.__focuses, 0);
  assert.equal(ctx.document.activeElement, ctx.document.body);
});

test('a value with quotes, a backslash and a line separator arrives unchanged', () => {
  const ctx = load('input-three', INPUT_THREE);
  // Code point 0x2028 is the Unicode line separator: it ends a line in JavaScript source, so
  // it is built here instead of typed.
  const odd = 'a"b\\c\'d' + String.fromCharCode(0x2028) + 'e';
  ctx.A.answer(7, textOf(ctx), 'ok', null, [odd, '', '0']);
  assert.equal(ctx.window.__sent[0].values[0], odd);
});

test('fewer values than inputs leaves the rest as GSX had them', () => {
  const ctx = lastFieldFirst(load('input-three', INPUT_THREE));
  ctx.A.answer(7, textOf(ctx), 'ok', null, ['T1']);
  assert.deepStrictEqual(ctx.window.__sent[0].values, ['T1', '', '15000']);
});

test('answer refuses more values than the dialog has text fields', () => {
  const ctx = load('message-ok-cancel', MESSAGE);
  const r = JSON.parse(ctx.A.answer(2, textOf(ctx), 'ok', null, ['typed for a field that is gone']));
  assert.deepStrictEqual(r, { ok: false, why: 'changed' });
  assert.deepStrictEqual(ctx.window.__sent, []);
});

test('answer refuses a changed number', () => {
  const ctx = load('choice-egll', { dialog: { n: 1, choice: 0 }, choice: 0 });
  const r = JSON.parse(ctx.A.answer(2, textOf(ctx), 'ok', 1, []));
  assert.deepStrictEqual(r, { ok: false, why: 'changed' });
  assert.deepStrictEqual(ctx.window.__sent, []);
  assert.equal(ctx.el.choice, 0, 'nothing is written before the checks pass');
});

test('answer refuses a changed message', () => {
  const ctx = load('input-three', INPUT_THREE);
  const r = JSON.parse(ctx.A.answer(7, 'Enter something else:', 'ok', null, ['X', 'Y', 'Z']));
  assert.deepStrictEqual(r, { ok: false, why: 'changed' });
  assert.deepStrictEqual(ctx.window.__sent, []);
  assert.equal(ctx.document.querySelector('[data-index="0"]').value, 'DAL123');
});

test('a null text skips the message check', () => {
  const ctx = load('progress', PROGRESS);
  const r = JSON.parse(ctx.A.answer(9, null, 'cancel', null, []));
  assert.equal(r.ok, true);
  assert.deepStrictEqual(ctx.window.__sent, [{ n: 9, answer: 'cancel', values: [], choice: null }]);
});

test('a progress bar without a Cancel button cannot be cancelled', () => {
  const ctx = load('progress-no-cancel', { dialog: { n: 10, choice: null } });
  const r = JSON.parse(ctx.A.answer(10, null, 'cancel', null, []));
  assert.deepStrictEqual(r, { ok: false, why: 'no-button' });
  assert.deepStrictEqual(ctx.window.__sent, []);
});

test('answer refuses a button the dialog does not have', () => {
  const ctx = load('message-ok-cancel', MESSAGE);
  const r = JSON.parse(ctx.A.answer(2, textOf(ctx), 'yes', null, []));
  assert.deepStrictEqual(r, { ok: false, why: 'no-button' });
  assert.deepStrictEqual(ctx.window.__sent, []);
});

test('a dialog that is gone is reported as gone', () => {
  const ctx = load('message-ok-cancel', { dialog: null });
  assert.deepStrictEqual(JSON.parse(ctx.A.answer(2, 'x', 'ok', null, [])), { ok: false, why: 'gone' });
  ctx.el.remove();
  assert.deepStrictEqual(JSON.parse(ctx.A.answer(2, 'x', 'ok', null, [])), { ok: false, why: 'gone' });
});

test('without _answer the button gets one bubbling mousedown', () => {
  // Measured in the sim on 2026-12-09: a mousedown on the live OK button answered the dialog.
  const ctx = load('message-ok-cancel', MESSAGE);
  delete ctx.el._answer;
  const r = JSON.parse(ctx.A.answer(2, textOf(ctx), 'cancel', null, []));
  assert.deepStrictEqual(r, { ok: true, route: 'mousedown' });
  assert.deepStrictEqual(ctx.window.__sent, [{ n: 2, answer: 'cancel', values: [], choice: null }]);
});

test('a page that throws while answering gives an error, never an exception', () => {
  const ctx = load('message-ok-cancel', MESSAGE);
  ctx.el._answer = function () { throw new Error('bus down'); };
  const r = JSON.parse(ctx.A.answer(2, textOf(ctx), 'ok', null, []));
  assert.equal(r.ok, false);
  assert.equal(r.why, 'error');
  assert.ok(r.detail.includes('bus down'));
});
