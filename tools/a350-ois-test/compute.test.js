'use strict';
const { test } = require('node:test');
const assert = require('node:assert');
const { load } = require('./run');

// COMPUTE's results arrive a few seconds after the press (T.O PERF, live), where a sighted pilot sees them appear: the window
// speaks them once as they arrive and hold (a read later: the OIS may still be filling them), as the read-back of the press. The
// answer stays first among the alerts for a few seconds (the window speaks only its first alert, once), so a pop-up still up
// never hides it. 2.0.0 (plan v2-07 Task 5): the answer is read where the results block is drawn; fixtures: ois2_toperf_result,
// ois2_ldgperf_result (captured live 2026-12-19).

const COMPUTED = {
  CONF: '2', MTOW: '283.5', TOW: '231', RWY: '23', TODA: '3272', 'T.O SHIFT': '0', V1: '141', VR: '142', V2: '150', FLEX: '66',
  FLAPS: '2', THS: '28.4', 'ANTI-ICE': 'OFF', 'AIR COND': 'ON', 'THR RED': '1026', 'EO ACCEL': '1026',
};
const ANSWER = 'Results: CONF: 2, MTOW: 283.5 T, TOW: 231 T, RWY: 23, TODA: 3272 M, T.O SHIFT: 0 M, V1: 141 kt, VR: 142 kt, V2: 150 kt, '
  + 'TOGA, FLEX: 66 °C (selected), FLAPS: 2, THS: 28.4 %, ANTI-ICE: OFF, AIR COND: ON, THR RED: 1026 ft, EO ACCEL: 1026 ft';

const page = window => window.document.querySelector('.perf-page:not(.page--hide)');

// The results block's cells, by label: a summary (label, then its value span) or a row (a label span, then a box whose first span
// that is not a unit holds the value).
function cell(window, label) {
  for (const s of page(window).querySelectorAll('.perf-results__summary'))
    if ([...s.childNodes].filter(n => n.nodeType === 3).map(n => n.nodeValue).join('').trim() === label) return s.querySelector('.perf-results__summary-value');
  for (const r of page(window).querySelectorAll('.perf-results__row'))
    if (r.firstElementChild && r.firstElementChild.textContent.replace(/\s+/g, ' ').trim() === label) {
      const box = r.querySelector('.perf-results__box');
      return box && [...box.querySelectorAll('span')].find(sp => !sp.classList.contains('perf-results__unit'));
    }
  return null;
}
function fill(window, values) {
  for (const [label, value] of Object.entries(values)) {
    const c = cell(window, label);
    if (!c) continue;
    c.textContent = value;
    c.removeAttribute('data-vis');
  }
}
// The OIS emptied the results: its summaries read ---, its boxes hold nothing.
function empty(window, labels) {
  for (const label of labels) {
    const c = cell(window, label);
    if (!c) continue;
    c.textContent = c.className.includes('summary') ? '---' : '';
  }
}
const alerts = A => JSON.parse(A.scrape()).elements.filter(e => e.kind === 'alert');
const answers = A => JSON.parse(A.scrape()).elements.filter(e => e.key === 'ois-result:compute');
const loadT = (opts) => load('ois2_toperf_result', opts);

function pressCompute(A) {
  const compute = JSON.parse(A.scrape()).elements.find(e => e.text === 'COMPUTE');
  assert.equal(A.clickElement(compute.idx), 'ok');
}
const computeButton = window => Array.from(page(window).querySelectorAll('button')).find(b => b.textContent.trim() === 'COMPUTE');

test('the results COMPUTE brings are spoken once, as they arrive and hold', () => {
  const { window, A } = loadT();
  let now = 1000000;
  window.Date.now = () => now;
  pressCompute(A);
  assert.deepEqual(alerts(A), [], 'still computing: nothing to say yet');
  fill(window, COMPUTED);
  assert.deepEqual(alerts(A), [], 'just filled: the OIS may still be filling');
  const said = alerts(A);
  assert.deepEqual(said.map(a => a.text), [ANSWER]);
  assert.equal(said[0].live, 'assertive');
  now += 1000;
  assert.equal(alerts(A).length, 1, 'kept a few seconds: the window speaks it once');
  now += A.ANSWER_KEEP_MS;
  assert.deepEqual(alerts(A), [], 'then the results read as lines, and no alert');
});

// Tour 2, live: after the press the OIS empties the results and greys COMPUTE until it has finished (a few seconds, beyond the
// values filling). The partly emptied results were spoken as the answer and the real values never were.
test('results are not spoken while COMPUTE is still working', () => {
  const { window, A } = loadT();
  pressCompute(A);
  computeButton(window).disabled = true;
  empty(window, Object.keys(COMPUTED));
  fill(window, { RWY: '34R', THS: '30.6' });
  for (let n = 0; n < 4; n++) assert.deepEqual(answers(A), [], 'still computing, scrape ' + n);
  fill(window, COMPUTED);
  computeButton(window).disabled = false;
  assert.deepEqual(answers(A), [], 'just enabled: held for a read');
  const said = answers(A);
  assert.equal(said.length, 1);
  assert.match(said[0].text, /V1: 141 kt/);
});

test('a COMPUTE that stays greyed after its values fill is answered once it re-enables', () => {
  const { window, A } = loadT();
  pressCompute(A);
  computeButton(window).disabled = true;
  empty(window, Object.keys(COMPUTED));
  fill(window, { RWY: '34R', THS: '30.6' });
  A.scrape();
  fill(window, COMPUTED);
  for (let n = 0; n < 4; n++) assert.deepEqual(answers(A), [], 'values filled, still greyed, scrape ' + n);
  computeButton(window).disabled = false;
  assert.deepEqual(answers(A), [], 'held for a read');
  assert.equal(answers(A).length, 1);
});

// The OIS's own "Computation is running...Please wait" pop-up (LDG PERF) is up while it works, as a greyed COMPUTE is.
test('results are not spoken while the OIS shows its computing pop-up', () => {
  const { window, A } = load('ois2_ldgperf_result');
  pressCompute(A);
  const pop = [...window.document.querySelectorAll('.popup-overlay')].find(p => /Computation is running/.test(p.textContent));
  for (const n of [pop, ...pop.querySelectorAll('*')]) { n.removeAttribute('data-vis'); n.classList.remove('hidden'); }
  window.document.querySelectorAll('.popup-btn-cancel, .popup-btn-confirm').forEach(b => b.classList.add('hidden'));
  fill(window, { LD: '1300', 'FACTORED LD': '1495' });
  for (let n = 0; n < 4; n++) assert.deepEqual(answers(A), [], 'the pop-up is up, scrape ' + n);
  pop.classList.add('hidden');
  assert.deepEqual(answers(A), [], 'just gone: held for a read');
  assert.equal(answers(A).length, 1);
});

// Review 2026-10-28 (minor 5): "filled" meant any line with a value, so results arriving a few at a time were spoken incomplete
// and the press's answer was spent.
test('results still filling are spoken once they hold', () => {
  const { window, A } = loadT();
  pressCompute(A);
  fill(window, { V1: '141' });
  assert.deepEqual(alerts(A), [], 'a few values: they may still be filling');
  fill(window, COMPUTED);
  assert.deepEqual(alerts(A), [], 'changed again: wait for them to hold');
  const said = alerts(A);
  assert.equal(said.length, 1);
  assert.match(said[0].text, /^Results: CONF: 2, MTOW: 283.5 T/);
});

// The answer was in one read only and last among the alerts; the window speaks only its first alert, so a pop-up still up hid it.
test('the answer is still there when a pop-up is up, and the pop-up is read first', () => {
  const { window, A } = loadT();
  pressCompute(A);
  fill(window, COMPUTED);
  alerts(A);
  assert.equal(alerts(A).length, 1, 'the answer arrives on the second read');
  // A pop-up that opens now covers the page, which is not read (Task 6): the answer already given is still kept for a few seconds.
  const pop = [...window.document.querySelectorAll('.popup-overlay')].find(p => /Computation is running/.test(p.textContent));
  for (const n of [pop, ...pop.querySelectorAll('*')]) { n.removeAttribute('data-vis'); n.classList.remove('hidden'); }
  pop.querySelector('.popup-body').innerHTML = '<p>Importing from Simbrief</p>';
  window.document.querySelectorAll('.popup-btn-cancel, .popup-btn-confirm').forEach(b => b.classList.add('hidden'));
  const els = JSON.parse(A.scrape()).elements;
  assert.equal(els[0].text, 'INFORMATION: Importing from Simbrief');
  const said = els.filter(e => e.kind === 'alert').map(e => e.text);
  assert.equal(said.length, 2);
  assert.match(said[1], /^Results: /);
});

test('the COMPUTE answer is a result right after its read-outs, where they are drawn', () => {
  const { window, A } = loadT();
  pressCompute(A);
  fill(window, COMPUTED);
  alerts(A);
  const els = JSON.parse(A.scrape()).elements;
  const at = els.findIndex(e => e.key === 'ois-result:compute');
  assert.ok(at > 0, 'never first');
  assert.equal(els[at].kind, 'alert');
  assert.match(els[at].text, /^Results: /);
  const head = els.findIndex(e => e.key === 'heading:EDHI 23');
  assert.ok(head >= 0 && head < at);
  let lastReadout = -1;
  els.forEach((e, i) => { if (i > head && e.key && e.key.indexOf('readout:') === 0) lastReadout = i; });
  assert.ok(lastReadout > head);
  assert.equal(at, lastReadout + 1, 'right after the last results read-out');
  assert.ok(at < els.findIndex(e => e.key === 'button:SYNC METAR'), 'before the page\'s keys');
  assert.ok(!els.some(e => e.key === 'heading:Shortcut bar'), 'the shortcut bar is no anchor on 2.0.0');
});

test('with no results read-outs the answer goes right under the results\' title', () => {
  const { window, A } = loadT();
  pressCompute(A);
  fill(window, COMPUTED);
  alerts(A);
  assert.equal(alerts(A).length, 1, 'the answer has arrived');
  page(window).querySelectorAll('.perf-results__line, .perf-results__columns').forEach(n => n.remove());
  const els = JSON.parse(A.scrape()).elements;
  const at = els.findIndex(e => e.key === 'ois-result:compute');
  assert.ok(at > 0);
  assert.equal(els[at - 1].key, 'heading:EDHI 23');
});

test('results that change with no COMPUTE press are not spoken', () => {
  const { window, A } = loadT();
  A.scrape();
  fill(window, COMPUTED);
  assert.deepEqual(alerts(A), []);
});

// Pressing COMPUTE again: if the OIS empties the results while it computes, the refilled values are the press's answer even
// when they match the last ones.
test('results emptied while computing are spoken when they come back', () => {
  const { window, A } = loadT();
  fill(window, COMPUTED);
  pressCompute(A);
  empty(window, Object.keys(COMPUTED));
  assert.deepEqual(alerts(A), []);
  fill(window, COMPUTED);
  assert.deepEqual(alerts(A), []);
  assert.equal(alerts(A).length, 1);
});

// A COMPUTE that fails fills a cell or two beside the OIS's error line: the error is the answer, already spoken as its own alert.
test('a COMPUTE that ends in an error says only the error', () => {
  const { window, A } = loadT();
  pressCompute(A);
  page(window).querySelector('.perf-page__message').textContent = 'ERR: MISSING INPUT DATA';
  fill(window, { RWY: '04', THS: '28.4' });
  assert.deepEqual(alerts(A).map(a => a.text), ['ERR: MISSING INPUT DATA']);
});

test('LDG PERF results are spoken the same way', () => {
  const { window, A } = load('ois2_ldgperf_result');
  const labels = ['RWY', 'LW', 'LDA', 'LD', 'FACTORED LD', 'STOP MARGIN / LD', 'STOP MARGIN / FLD'];
  const before = Object.fromEntries(labels.map(l => [l, cell(window, l).textContent]));
  empty(window, labels);
  A.scrape();
  pressCompute(A);
  fill(window, before);
  assert.deepEqual(alerts(A), []);
  const said = alerts(A);
  assert.equal(said.length, 1);
  assert.equal(said[0].text, 'Results: RWY: 14R, LW: 174.6 T, LDA: 3502 M, LD: 1234 M, FACTORED LD: 1420 M, STOP MARGIN / LD: 2268 M, STOP MARGIN / FLD: 2082 M');
});

// A warning ("WARNING: FACTORED LD ABOVE RUNWAY LENGTH") comes with a valid result: it is no error line, and the answer is spoken.
test('an LDG PERF warning showing does not suppress the computed answer', () => {
  const { window, A } = load('ois2_ldgperf_result');
  const labels = ['RWY', 'LW', 'LDA', 'LD', 'FACTORED LD', 'STOP MARGIN / LD', 'STOP MARGIN / FLD'];
  const before = Object.fromEntries(labels.map(l => [l, cell(window, l).textContent]));
  empty(window, labels);
  A.scrape();
  pressCompute(A);
  const w = window.document.querySelector('.ldg-perf-results__warning--amber');
  for (const n of [w, ...w.querySelectorAll('*')]) { n.removeAttribute('data-vis'); n.classList.remove('hidden'); }
  fill(window, before);
  assert.deepEqual(answers(A), [], 'held for a read');
  const said = answers(A);
  assert.equal(said.length, 1);
  assert.match(said[0].text, /^Results: RWY: 14R, LW: 174.6 T/);
  assert.ok(alerts(A).some(a => a.text === 'WARNING: FACTORED LD ABOVE RUNWAY LENGTH'), 'the warning is still read');
});

// Review 2026-11-04 (Critical): a number box sanitises a value that is not yet a number ("29.", "-") to "", and the agent appended
// each character to the box's value: 29.92 typed into T.O PERF's inHg QNH left 92, -5 into the OAT left 5. 2.0.0's boxes are text
// boxes (the OIS filters what is typed, force-numeric); a number box is made of one here to stand for any box that takes a sign.
for (const [label, typed] of [['QNH', '29.92'], ['OAT', '-5'], ['OAT', '-12.5']]) {
  for (const type of ['text', 'number']) {
    test(`a number typed into a ${type} box ${label} keeps its point and its sign (${typed})`, () => {
      const { window, A } = load('ois2_toperf_empty');
      const field = JSON.parse(A.scrape()).elements.find(e => e.controlType === 'text' && e.key === 'field:' + label);
      assert.ok(field, label);
      const input = window.document.querySelector('[' + A.ATTR + '="' + field.idx + '"]');
      input.type = type;
      assert.equal(A.setValue(field.idx, typed), 'ok');
      assert.equal(input.value, typed);
    });
  }
}
