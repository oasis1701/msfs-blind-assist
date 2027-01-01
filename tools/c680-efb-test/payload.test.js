'use strict';
const { test } = require('node:test');
const assert = require('node:assert');
const { load, scrape } = require('./run');

// The Payload cabin in the EFB's shape: a .cabin-switch per seat, named by data-title, "active" while occupied,
// placed absolutely (the passenger seats below the flight deck's, Crew and Extra lower still).
const seat = (title, on, top, left) =>
  `<div class="cabin-switch${on ? ' active' : ''}" data-title="${title}" style="position:absolute; top:${top}px; left:${left}px; width:40px; height:50px"></div>`;
const PAYLOAD_PAGE =
  '<div id="menu-bar"><div class="menu-item active" data-page="services">Services</div></div>' +
  '<div id="page-container"><div class="page active" id="services-page"><div id="cabin-subpage" class="active" style="position:relative; height:900px">' +
  seat('Passenger L1', true, 300, 100) + seat('Passenger R1', false, 300, 200) +
  seat('Pilot', true, 100, 100) + seat('Copilot', true, 100, 200) +
  seat('Crew', true, 500, 100) + seat('Extra', false, 500, 200) +
  '</div></div></div>';

test('the passenger count leads the seats and leaves out the flight deck', () => {
  const items = scrape(load(PAYLOAD_PAGE));
  const at = items.findIndex(e => e.text === 'Passengers: 2 of 4');
  assert.ok(at >= 0, 'no passenger count: ' + items.map(e => e.text).join(' / '));
  // The count, then the seats in the vendor's order, together.
  assert.deepStrictEqual(items.slice(at + 1, at + 7).map(e => e.text),
    ['Passenger L1 occupied', 'Passenger R1 occupied', 'Pilot occupied', 'Copilot occupied', 'Crew occupied', 'Extra occupied']);
  assert.strictEqual(items.filter(e => e.kind === 'checkbox').length, 6);
});
