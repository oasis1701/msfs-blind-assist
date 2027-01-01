'use strict';
const { test } = require('node:test');
const assert = require('node:assert');
const { load, scrape } = require('./run');

// A value button in the shape the EFB builds one (Services' SimBrief User ID): a <button> whose only
// child is a span with an id ending "-value". Its click handler is the page's; here it opens nothing.
const VALUE_PAGE =
  '<div id="menu-bar"><div class="menu-item active" data-page="services">Services</div></div>' +
  '<div id="page-container"><div class="page active" id="services-page">' +
  '<div class="card"><span class="card-title">SimBrief User ID</span>' +
  '<button id="sb"><span id="simbrief-id-value">123</span></button></div></div></div>';

test('a typed value whose button opens no keypad says why, once', () => {
  const agent = load(VALUE_PAGE);
  assert.ok(scrape(agent).some(e => e.kind === 'input' && e.text === 'SimBrief User ID'));
  assert.strictEqual(agent.typeInto(document.getElementById('sb'), '456'), 'nokeypad');
  const after = scrape(agent);
  const alerts = after.filter(e => e.kind === 'alert');
  assert.deepStrictEqual(alerts.map(a => a.text), ['SimBrief User ID not changed: no keypad opened']);
  // The button now reads as a plain button, and the alert follows it.
  const at = after.findIndex(e => e.kind === 'alert');
  assert.strictEqual(after[at - 1].kind, 'button');
});
