const { test } = require('node:test');
const assert = require('node:assert');
const { load } = require('./run');

// Plan v2-08 Task 2: the harness loads the tablet agent (opts.agent 'efb'); Task 3 reads the page's name and the header.
test('the agent installs and scrapes an element list', () => {
  const { window, A } = load('efb_autosave', { agent: 'efb' });
  assert.strictEqual(window.__MSFSBA_A350_EFB, A);
  assert.strictEqual(A.INSTALLED, 'MSFSBA_A350_EFB_INSTALLED');
  const r = JSON.parse(A.scrape());
  assert.strictEqual(r.ok, true);
  assert.ok(Array.isArray(r.elements));
  // The page's name and the header first; the page's own list is Task 7's (efb-autosave.test.js).
  assert.deepStrictEqual(r.elements.slice(0, 4).map(e => e.text), ['Autosave', 'Back', 'Notifications', 'Quick menu']);
});

test('an unknown index answers as the OIS agent does', () => {
  const { A } = load('efb_autosave', { agent: 'efb' });
  assert.strictEqual(A.clickElement(99), 'missing');
  assert.strictEqual(A.setValue(99, 'x'), 'missing');
});
