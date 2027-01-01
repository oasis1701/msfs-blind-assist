'use strict';
const { test } = require('node:test');
const assert = require('node:assert');
const { load, scrape } = require('./run');

// The vendor's menu bar (#menu-bar .menu-item[data-page], the open one "active") and, on a page with
// tabs, its .sub-nav-item row.
const menu = '<div id="menu-bar">' +
  '<div class="menu-item" data-page="home">Home</div>' +
  '<div class="menu-item active" data-page="services">Services</div>' +
  '<div class="menu-item" data-page="settings">Settings</div></div>';
const page = tabs => menu + '<div id="page-container"><div class="page active" id="services-page">' +
  tabs.map((t, i) => '<div class="sub-nav-item' + (i === 0 ? ' active' : '') + '">' + t + '</div>').join('') +
  '<p>Body text</p></div></div>';

const lead = (items, n) => items.slice(0, n).map(e => (e.kind === 'heading' ? '# ' : '') + e.text);

test('the page buttons and the open page\'s tabs each sit under their own heading', () => {
  const items = scrape(load(page(['Ground', 'Access'])));
  assert.deepStrictEqual(lead(items, 9), [
    '# Pages', 'Home', 'Services (current page)', 'Settings',
    '# Services', 'Ground (selected)', 'Access',
    '# Ground', 'Body text']);
});

test('a page with no tabs has only the Pages heading before its own', () => {
  const items = scrape(load(page([])));
  assert.deepStrictEqual(lead(items, 6), ['# Pages', 'Home', 'Services (current page)', 'Settings', '# Services', 'Body text']);
});
