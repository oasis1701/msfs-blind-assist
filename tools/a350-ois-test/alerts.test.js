const { test } = require('node:test');
const assert = require('node:assert');
const { scrape, load } = require('./run');

// COMPUTE with a field missing: the OIS shows its own error line in the results block ("ERR: SELECT AIRPORT", "ERR: MISSING INPUT
// DATA"). It is a validation error, so the window speaks it as it appears (kind alert, assertive), and reads it once.
// 2.0.0: .perf-page__message (fixtures ois2_toperf_error, ois2_ldgperf_error, captured live 2026-12-19).
test('an OIS error line is one assertive alert', () => {
  for (const f of ['ois2_toperf_error', 'ois2_ldgperf_error']) {
    const els = scrape(f);
    const alerts = els.filter(e => e.kind === 'alert');
    assert.equal(alerts.length, 1, f);
    assert.match(alerts[0].text, /^ERR: /, f);
    assert.equal(alerts[0].live, 'assertive', f);
    assert.ok(!els.some(e => e.kind !== 'alert' && (e.text || '') === alerts[0].text), f + ': not also a plain line');
  }
});

test('a page with no error has no alert', () => {
  for (const f of ['ois2_toperf_result', 'ois2_toperf_filled', 'ois2_ldgperf_result', 'ois2_ldgperf_empty'])
    assert.equal(scrape(f).filter(e => e.kind === 'alert').length, 0, f);
});

// The OIS's own pop-up for a computation or an import tells the pilot what it is doing, in its words; it asks nothing.
test('the OIS\'s own information pop-up is an alert in its own words', () => {
  const a = scrape('ois2_ldgperf_computing').filter(e => e.kind === 'alert');
  assert.deepEqual(a.map(e => [e.text, e.live]), [['INFORMATION: Computation is running... Please wait', 'assertive']]);
  const b = scrape('ois2_fltopssts_importing').filter(e => e.kind === 'alert');
  assert.deepEqual(b.map(e => e.text), ['INFORMATION: Importing from Simbrief']);
});

// A COMPUTE that never answers (a missing input, the OIS's own error line): the red line is spoken as an alert, and no result of an
// older compute is read as new, now or when the block is next read.
test('An_error_line_is_an_alert_and_old_results_are_not_new', () => {
  const { window, A } = load('ois2_toperf_result');
  let now = 5000000;
  window.Date.now = () => now;
  const read = () => JSON.parse(A.scrape()).elements;
  const compute = read().find(e => e.text === 'COMPUTE');
  // An answer of an earlier COMPUTE is still being held (3 s) when COMPUTE is pressed again.
  A.answer = { page: 'T.O Perf', text: 'Results: V1: 144 kt', at: now };
  assert.ok(read().some(e => e.key === 'ois-result:compute'), 'the earlier answer is held');
  assert.equal(A.clickElement(compute.idx), 'ok');
  assert.ok(!read().some(e => e.key === 'ois-result:compute'), 'pressing COMPUTE again makes it old at once');
  // The OIS answers with its error line; what the block still shows is the older result.
  window.document.querySelector('.perf-page:not(.page--hide) .perf-page__message').textContent = 'ERR: MISSING INPUT DATA';
  const els = read();
  const alerts = els.filter(e => e.kind === 'alert');
  assert.deepEqual(alerts.map(e => [e.text, e.live]), [['ERR: MISSING INPUT DATA', 'assertive']]);
  // Later: the line goes, and a refill of the old values arrives inside the wait: not spoken as an answer.
  now += 2000;
  window.document.querySelector('.perf-page:not(.page--hide) .perf-page__message').textContent = ' ';
  const v1 = [...window.document.querySelectorAll('.perf-page:not(.page--hide) .perf-results__row')].find(r => r.firstElementChild.textContent === 'V1');
  v1.querySelector('.perf-results__box span').textContent = '120';
  for (let n = 0; n < 4; n++) {
    now += 1000;
    assert.ok(!read().some(e => e.key === 'ois-result:compute'), 'scrape ' + n + ': the older result is not new');
  }
});
