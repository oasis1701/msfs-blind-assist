'use strict';
// The one question the 2.0.0 OIS asks (plan v2-07 Task 6): Flt Ops Clear / Turnaround opens a modal with the heading TURNAROUND START,
// two sentences and the buttons CANCEL and START. The window asks nothing of its own (D4, noquestions.test.js): it reads the OIS's
// question in the OIS's words and offers the OIS's own two buttons. START is the OIS's button: it gets no extra confirmation.
// Fixture: fixtures/ois2_turnaround_question.html (captured live 2026-12-19; CANCEL was pressed, START was not).
const { test } = require('node:test');
const assert = require('node:assert');
const { load } = require('./run');

const QUESTION = 'TURNAROUND START: Are you sure you want to start the turnaround? This will clear all flight related data. Options are not affected.';

test("the turnaround's own question reads with its own answers as buttons", () => {
  const { A } = load('ois2_turnaround_question');
  const out = JSON.parse(A.scrape());
  assert.equal(out.page, 'Flt Ops Sts', 'the page behind keeps its name');
  const els = out.elements;
  assert.deepEqual(els.map(e => [e.kind, e.text]), [['alert', QUESTION], ['button', 'CANCEL'], ['button', 'START']],
    'the question, then its two answers, and nothing of the page behind it');
  assert.equal(els[0].live, 'assertive');
  assert.equal(els[0].key, 'ois-dialog:' + QUESTION);
  assert.ok(els.slice(1).every(e => e.clickable && !e.disabled));
  assert.ok(els.every(e => !('confirm' in e)), 'the window adds no question of its own');
});

test("START is the OIS's own button and is pressed with a plain click", () => {
  const { A, window } = load('ois2_turnaround_question');
  const els = JSON.parse(A.scrape()).elements;
  const start = els.find(e => e.text === 'START'), cancel = els.find(e => e.text === 'CANCEL');
  const log = [];
  for (const b of window.document.querySelectorAll('.turnaround-modal button')) b.addEventListener('click', () => log.push(b.textContent.trim()));
  assert.equal(A.clickElement(cancel.idx), 'ok');
  assert.equal(A.clickElement(start.idx), 'ok');
  assert.deepEqual(log, ['CANCEL', 'START'], 'each answer is one click on the OIS\'s own button');
});

test('the menu entry that asks the question is an ordinary button', () => {
  const { A } = load('ois2_fo_menu_plan');
  const e = JSON.parse(A.scrape()).elements.find(x => x.text === 'Flt Ops Clear / Turnaround');
  assert.deepEqual([e.kind, e.clickable, !!e.disabled, 'confirm' in e], ['button', true, false, false]);
});

test('once the question is closed the page is read again', () => {
  const { A } = load('ois2_turnaround_question', { before: w => w.document.querySelector('.turnaround-modal').classList.add('hidden') });
  const els = JSON.parse(A.scrape()).elements;
  assert.ok(!els.some(e => e.kind === 'alert'));
  assert.ok(els.some(e => e.key === 'button:SIMBRIEF IMPORT'), 'the page behind is read');
});
