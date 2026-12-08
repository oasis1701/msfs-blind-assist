'use strict';
const { test } = require('node:test');
const assert = require('node:assert');
const { load } = require('./run');

function textOf(ctx) { return ctx.document.querySelector('#gsxDlgText').textContent; }

test('OK on the choice dialog sends the chosen index', () => {
  const ctx = load('choice-egll', { dialog: { n: 1, choice: 0 }, choice: 0 });
  const r = JSON.parse(ctx.A.answer(1, textOf(ctx), 'ok', 1, []));
  assert.deepStrictEqual(r, { ok: true, route: '_answer' });
  assert.deepStrictEqual(ctx.window.__sent, [{ n: 1, answer: 'ok', values: [], choice: 1 }]);
  // The page repaints the choice the way a click would.
  assert.ok(ctx.document.querySelector('[data-choice="1"]').classList.contains('gsx-on'));
  assert.ok(!ctx.document.querySelector('[data-choice="0"]').classList.contains('gsx-on'));
});

test('a null choice leaves the page\'s own choice alone', () => {
  const ctx = load('choice-egll', { dialog: { n: 1, choice: 0 }, choice: 0 });
  ctx.A.answer(1, textOf(ctx), 'cancel', null, []);
  assert.deepStrictEqual(ctx.window.__sent, [{ n: 1, answer: 'cancel', values: [], choice: 0 }]);
});

test('typed values go out in data-index order and no input is focused', () => {
  const ctx = load('input-three', { dialog: { n: 4 } });
  const r = JSON.parse(ctx.A.answer(4, textOf(ctx), 'ok', null, ['T1', 'B12', '15250']));
  assert.equal(r.ok, true);
  assert.deepStrictEqual(ctx.window.__sent, [{ n: 4, answer: 'ok', values: ['T1', 'B12', '15250'], choice: null }]);
  assert.equal(ctx.window.__focuses, 0);
  assert.equal(ctx.document.activeElement, ctx.document.body);
});

test('a value with quotes, a backslash and a line separator arrives unchanged', () => {
  const ctx = load('input-three', { dialog: { n: 4 } });
  // Code point 0x2028 is the Unicode line separator: it ends a line in JavaScript source, so
  // it is built here instead of typed.
  const odd = 'a"b\\c\'d' + String.fromCharCode(0x2028) + 'e';
  ctx.A.answer(4, textOf(ctx), 'ok', null, [odd, '', '0']);
  assert.equal(ctx.window.__sent[0].values[0], odd);
});

test('fewer values than inputs leaves the rest as GSX had them', () => {
  const ctx = load('input-three', { dialog: { n: 4 } });
  ctx.A.answer(4, textOf(ctx), 'ok', null, ['T1']);
  assert.deepStrictEqual(ctx.window.__sent[0].values, ['T1', '', '15000']);
});

test('answer refuses more values than the dialog has text fields', () => {
  const ctx = load('message-ok-cancel', { dialog: { n: 2 } });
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
  const ctx = load('input-three', { dialog: { n: 4 } });
  const r = JSON.parse(ctx.A.answer(4, 'Enter something else:', 'ok', null, ['X', 'Y', 'Z']));
  assert.deepStrictEqual(r, { ok: false, why: 'changed' });
  assert.deepStrictEqual(ctx.window.__sent, []);
  assert.equal(ctx.document.querySelector('[data-index="0"]').value, 'DAL123');
});

test('a null text skips the message check', () => {
  const ctx = load('progress', { dialog: { n: 7 } });
  const r = JSON.parse(ctx.A.answer(7, null, 'cancel', null, []));
  assert.equal(r.ok, true);
  assert.deepStrictEqual(ctx.window.__sent, [{ n: 7, answer: 'cancel', values: [], choice: null }]);
});

test('answer refuses a button the dialog does not have', () => {
  const ctx = load('message-ok-cancel', { dialog: { n: 2 } });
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
  const ctx = load('message-ok-cancel', { dialog: { n: 2 } });
  delete ctx.el._answer;
  const r = JSON.parse(ctx.A.answer(2, textOf(ctx), 'cancel', null, []));
  assert.deepStrictEqual(r, { ok: true, route: 'mousedown' });
  assert.deepStrictEqual(ctx.window.__sent, [{ n: 2, answer: 'cancel', values: [], choice: null }]);
});

test('a page that throws while answering gives an error, never an exception', () => {
  const ctx = load('message-ok-cancel', { dialog: { n: 2 } });
  ctx.el._answer = function () { throw new Error('bus down'); };
  const r = JSON.parse(ctx.A.answer(2, textOf(ctx), 'ok', null, []));
  assert.equal(r.ok, false);
  assert.equal(r.why, 'error');
  assert.ok(r.detail.includes('bus down'));
});
