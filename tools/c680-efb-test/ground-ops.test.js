'use strict';
const { test } = require('node:test');
const assert = require('node:assert');
const { load, scrape } = require('./run');

// The Services page as the vendor's _applyGroundOpsState (EFB.js 1.0.7) leaves it while ground
// operations are not allowed: each service card and Access switch has `disabled` set on its check box
// and its card carries ground-service-disabled / access-panel-disabled. `inputDisabled` false keeps
// only the card class, so the class alone is shown to refuse the press.
const card = (title, off, inputDisabled = off) =>
  `<div class="ground-service-card${off ? ' ground-service-disabled' : ''}">` +
  `<div class="ground-service-title">${title}</div><input type="checkbox"${inputDisabled ? ' disabled' : ''}></div>`;
const access = (title, off, inputDisabled = off) =>
  `<div class="access-panel${off ? ' access-panel-disabled' : ''}">` +
  `<div class="access-panel-title">${title}</div><input type="checkbox"${inputDisabled ? ' disabled' : ''}></div>`;
const page = body =>
  '<div id="menu-bar"><div class="menu-item active" data-page="ground">Ground</div></div>' +
  '<div id="page-container"><div class="page active" id="ground-page">' + body + '</div></div>';

const find = (items, text) => {
  const it = items.find(e => e.text === text);
  assert.ok(it, 'no "' + text + '" in: ' + items.map(e => e.text).join(' / '));
  return it;
};

test('a greyed service card and Access switch read disabled', () => {
  const items = scrape(load(page(card('GPU Cart', true) + access('Nose Baggage Door', true))));
  assert.strictEqual(find(items, 'GPU Cart').disabled, true);
  assert.strictEqual(find(items, 'Nose Baggage Door open').disabled, true);
});

test('allowed ground operations read enabled and a press goes through', () => {
  const agent = load(page(card('GPU Cart', false) + access('Nose Baggage Door', false)));
  const items = scrape(agent);
  const gpu = find(items, 'GPU Cart'), door = find(items, 'Nose Baggage Door open');
  assert.strictEqual(gpu.disabled, false);
  assert.strictEqual(door.disabled, false);
  assert.strictEqual(agent.clickElement(gpu.idx), 'ok');
  assert.strictEqual(agent.setValue(door.idx, 'true'), 'ok');
  const boxes = document.querySelectorAll('input[type=checkbox]');
  assert.strictEqual(boxes[0].checked, true);
  assert.strictEqual(boxes[1].checked, true);
});

test('a press on a greyed card or Access switch is refused and never reaches the EFB', () => {
  // Only the card class is set, so a click that got through would tick the box.
  const agent = load(page(card('GPU Cart', true, false) + access('Nose Baggage Door', true, false)));
  const items = scrape(agent);
  const gpu = find(items, 'GPU Cart'), door = find(items, 'Nose Baggage Door open');
  assert.strictEqual(gpu.disabled, true);
  assert.strictEqual(door.disabled, true);
  let clicks = 0;
  document.querySelectorAll('input[type=checkbox]').forEach(b => b.addEventListener('click', () => clicks++));
  assert.strictEqual(agent.clickElement(gpu.idx), 'disabled');
  assert.strictEqual(agent.clickElement(door.idx), 'disabled');
  assert.strictEqual(agent.setValue(gpu.idx, 'true'), 'disabled');
  assert.strictEqual(agent.setValue(door.idx, 'true'), 'disabled');
  assert.strictEqual(clicks, 0);
  document.querySelectorAll('input[type=checkbox]').forEach(b => assert.strictEqual(b.checked, false));
});
