'use strict';
// A pop-up the OIS draws over its page (plan v2-07 Task 6): while one is open it is read first and alone, because the page behind it
// cannot be reached and reading it would only repeat what the pop-up says. Fixtures: fixtures/ois2_*.html (captured live 2026-12-19).
const { test } = require('node:test');
const assert = require('node:assert');
const { load } = require('./run');

const read = (f, opts) => { const r = load(f, opts); return { ...r, els: JSON.parse(r.A.scrape()).elements, page: JSON.parse(r.A.scrape()).page }; };
const texts = els => els.map(e => e.text || '');
const withToast = inner => ({ before: w => {
  const t = w.document.createElement('div');
  t.className = 'notie-container';
  t.innerHTML = inner;
  w.document.body.appendChild(t);
} });

test('an open pop-up is read first and alone', () => {
  for (const [f, say, page] of [['ois2_fltopssts_importing', 'INFORMATION: Importing from Simbrief', 'Flt Ops Sts'],
    ['ois2_ldgperf_computing', 'INFORMATION: Computation is running... Please wait', 'LDG Perf']]) {
    const r = read(f);
    assert.equal(r.els.length, 1, f + ': nothing of the page behind it is read: ' + JSON.stringify(texts(r.els)));
    assert.deepEqual([r.els[0].kind, r.els[0].live, r.els[0].text, r.els[0].key], ['alert', 'assertive', say, 'ois-dialog:' + say], f);
    assert.equal(r.page, page, f + ': the page keeps its name');
  }
});

test('the airport and runway dialog is read alone, and its message once', () => {
  const { els } = read('ois2_toperf_airport_open');
  assert.equal(els[0].text, 'AIRPORT / RUNWAY', 'first');
  assert.ok(!els.some(e => e.key === 'button:Menu' || e.key === 'field:WIND' || e.key === 'button:AIRPORT'), 'the page behind it is not read');
  assert.equal(texts(els).filter(t => t === 'ERR: SELECT AIRPORT').length, 1, 'the message is spoken once, not once for the dialog and once for the page');
  assert.ok(els.some(e => e.key === 'rwy-dialog:ACCEPT' && e.clickable), 'its own keys are still there');
});

test('the same page is read whole once its pop-up is shut', () => {
  const open = read('ois2_fltopssts_importing').els;
  const shut = read('ois2_fltopssts_importing', { before: w => w.document.querySelector('.popup-overlay').classList.add('hidden') }).els;
  assert.equal(open.length, 1);
  assert.ok(shut.length > 10, String(shut.length));
  assert.ok(!shut.some(e => e.kind === 'alert'), 'a shut pop-up says nothing');
  assert.ok(shut.some(e => e.key === 'button:SIMBRIEF IMPORT'), 'its buttons are read again');
});

test('a toast is still spoken while a pop-up is open', () => {
  const { els } = read('ois2_fltopssts_importing', withToast('<div class="notie-textbox-inner">Autosave completed</div>'));
  assert.deepEqual(texts(els).sort(), ['Autosave completed', 'INFORMATION: Importing from Simbrief']);
});

test('an open choice list is read first, with the rest of the page after it', () => {
  const { els } = read('ois2_toperf_thrust_open');
  assert.equal(els[0].key, 'heading:THRUST');
  assert.ok(els.length > 20, 'the page behind a choice list is still read');
});
