'use strict';
// A toast on the 2.0.0 OIS (plan v2-07 Task 6). No toast was seen in any state of the page captured live, but the page still loads the
// same notie toast library as before (typeof notie is "object", measured 2026-12-19), and the one toast a capture caught (the plan's
// "Aircraft ICAO Code Incorrect") is a notie box in the document's body. So the agent keeps its notie reading, and these tests build a
// notie toast by hand inside a captured 2.0.0 page, as perf2.test.js builds its rows.
const { test } = require('node:test');
const assert = require('node:assert');
const { load } = require('./run');

const scrapeOf = (f, opts) => { const r = load(f, opts); return { ...r, els: JSON.parse(r.A.scrape()).elements }; };
// The toast the OIS shows is a div.notie-container holding div.notie-textbox-inner.
function withToast(inner) {
  return { before: w => {
    const t = w.document.createElement('div');
    t.className = 'notie-container';
    t.innerHTML = inner;
    w.document.body.appendChild(t);
  } };
}

test('a toast is spoken once', () => {
  const { A, els } = scrapeOf('ois2_fltopssts_plan', withToast('<div class="notie-textbox-inner">Autosave completed</div>'));
  const a = els.filter(e => (e.text || '').indexOf('Autosave completed') >= 0);
  assert.equal(a.length, 1, 'once in the read, not once for its box and once for its text');
  assert.deepEqual([a[0].kind, a[0].live, a[0].key], ['alert', 'polite', 'ois-toast:Autosave completed']);
  assert.equal(els.findIndex(e => e === a[0]), 0, 'read before the page it covers');
  // Read again, it is the same toast with the same key: the shell speaks a key once.
  const again = JSON.parse(A.scrape()).elements.filter(e => e.key === 'ois-toast:Autosave completed');
  assert.equal(again.length, 1);
});

test('the toast the plan caught is spoken once, as an alert that queues', () => {
  const { els } = scrapeOf('ois2_fltfolder_empty');
  const a = els.filter(e => /Aircraft ICAO Code Incorrect/.test(e.text || ''));
  assert.equal(a.length, 1);
  assert.deepEqual([a[0].kind, a[0].live, a[0].text], ['alert', 'polite', 'Error: Aircraft ICAO Code Incorrect - Plan Found for B738']);
  assert.equal(a[0].key, 'ois-toast:Error: Aircraft ICAO Code Incorrect - Plan Found for B738');
});

test('the pause toast is plain text, not an alert', () => {
  const text = 'SIMULATION PAUSED: Simulation is currently paused, please un-pause via the toolbar.';
  const { els } = scrapeOf('ois2_fltopssts_plan', withToast('<div class="notie-textbox-inner">' + text + '</div>'));
  const p = els.filter(e => e.text === text);
  assert.equal(p.length, 1);
  assert.equal(p[0].kind, 'static');
  assert.equal(p[0].key, 'ois-toast:' + text);
  assert.ok(!p[0].live);
});

test('a toast that has slid off the screen is not spoken', () => {
  const { els } = scrapeOf('ois2_fltopssts_plan', { before: w => {
    const t = w.document.createElement('div');
    t.className = 'notie-container';
    t.setAttribute('data-rect', '-132,0,300,-112');
    t.innerHTML = '<div class="notie-textbox-inner">Autosave completed</div>';
    w.document.body.appendChild(t);
  } });
  assert.ok(!els.some(e => /Autosave completed/.test(e.text || '')));
});
