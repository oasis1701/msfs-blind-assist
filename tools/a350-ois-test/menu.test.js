const { test } = require('node:test');
const assert = require('node:assert');
const { scrape } = require('./run');

// The 2.0.0 OIS menus (plan v2-07 Task 4). Fixtures: fixtures/ois2_*.html.
const { load: load2 } = require('./run');
const entry = (els, t) => els.find(e => e.text === t);
const allTexts = els => els.map(e => e.text || '');

test('the Flt Ops Menu reads its columns as headings and its buttons under them', () => {
  const els = scrape('ois2_menu_start');
  const heads = els.map((e, i) => (e.kind === 'heading' ? i : -1)).filter(i => i >= 0);
  const names = heads.map(i => els[i].text);
  assert.deepEqual(names.filter(n => n !== 'Shortcuts'), ['Performance', 'Documentation', 'Mission', 'Utilities']);
  const under = n => els.slice(heads[n] + 1, heads[n + 1] === undefined ? undefined : heads[n + 1]).filter(e => e.kind === 'button' && !/^ois-shortcut:/.test(e.key || '')).map(e => e.text);
  const at = h => names.indexOf(h);
  assert.deepEqual(under(at('Performance')), ['T.O Perf', 'LDG Perf', 'Loadsheet']);
  assert.deepEqual(under(at('Documentation')), ['OPS LIBRARY']);
  assert.deepEqual(under(at('Mission')), ['Terml Chart', 'Enroute', 'Flt Folder']);
  assert.deepEqual(under(at('Utilities')), ['Flt Ops Sts', 'Flt Ops Clear / Turnaround']);
  for (const h of ['Performance', 'Documentation', 'Mission', 'Utilities']) assert.equal(els[heads[at(h)]].level, 2, h);
  // The closed header dropdown holds the same entries, and none of them is read.
  assert.ok(!els.some(e => /^Menu: /.test(e.text || '')));
  assert.equal(els.filter(e => e.key === 'button:T.O Perf').length, 1);
});

// Final review 3, M2: a disabled entry is said with ONE word for its state, the one the window uses for every other disabled item
// (the shell's ", dimmed", added from `disabled`; "Unavailable" when pressed). The agent adds none of its own.
test('OPS LIBRARY is a disabled entry with no state word of the agent\'s', () => {
  const els = scrape('ois2_menu_start');
  const op = entry(els, 'OPS LIBRARY');
  assert.ok(op, 'OPS LIBRARY');
  assert.equal(op.kind, 'button');
  assert.equal(op.disabled, true);
  assert.equal(op.key, 'button:OPS LIBRARY');
  assert.ok(!els.some(e => /unavailable/i.test(e.text || '')), 'no entry carries the agent\'s own state word');
});

test('each shortcut button is named by what it opens', () => {
  const NAMES = ['Terml Chart', 'Enroute', 'Flt Folder', 'Loadsheet', 'T.O Perf', 'LDG Perf', 'Options', 'AOC'];
  const els = scrape('ois2_menu_start');
  const bar = els.filter(e => /^ois-shortcut:/.test(e.key || ''));
  assert.deepEqual(bar.map(e => e.text), NAMES);
  assert.ok(bar.every(e => e.kind === 'button' && e.clickable && e.idx > 0));
  const head = els.findIndex(e => e.key === 'heading:Shortcuts');
  assert.ok(head >= 0 && els[head].level === 2);
  assert.equal(els[head + 1].key, 'ois-shortcut:Terml Chart');
  // The page on screen is marked where a button opens it.
  assert.ok(allTexts(scrape('ois2_toperf_result')).includes('T.O Perf (current page)'));
  assert.ok(allTexts(scrape('ois2_options')).includes('Options (current page)'));
  assert.ok(allTexts(scrape('ois2_aoc_inbox')).includes('AOC (current page)'));
  assert.equal(els.filter(e => / \(current page\)$/.test(e.text || '') && /^ois-shortcut:/.test(e.key || '')).length, 0);
});

test('a header dropdown opens and lists its items', () => {
  const closed = scrape('ois2_menu_start').find(e => e.key === 'button:Menu');
  assert.deepEqual([closed.text, closed.kind, closed.clickable, closed.announceChange], ['Menu (collapsed)', 'button', true, true]);
  const els = scrape('ois2_menu_dropdown_open');
  const trigger = els.find(e => e.key === 'button:Menu');
  assert.equal(trigger.text, 'Menu (expanded)');
  const items = els.filter(e => /^ois-menu:/.test(e.key || '')).map(e => e.text);
  assert.deepEqual(items, ['Menu: Flt Ops Menu', 'Menu: T.O Perf', 'Menu: LDG Perf', 'Menu: Loadsheet', 'Menu: OPS LIBRARY',
    'Menu: Terml Chart', 'Menu: Enroute', 'Menu: Flt Folder', 'Menu: Flt Ops Sts (current page)', 'Menu: Flt Ops Clear / Turnaround']);
  assert.equal(entry(els, 'Menu: OPS LIBRARY').disabled, true);
  // The page on screen is still read, once.
  assert.equal(els.filter(e => e.text === 'SIMBRIEF IMPORT').length, 1);
  // The trigger takes a press like any button.
  const { window, A } = load2('ois2_menu_start');
  const idx = JSON.parse(A.scrape()).elements.find(e => e.key === 'button:Menu').idx;
  let clicked = 0;
  window.document.querySelector('.menu-dropdown__trigger').addEventListener('click', () => clicked++);
  assert.equal(A.clickElement(idx), 'ok');
  assert.equal(clicked, 1);
});

test("the first officer's menu reads the same", () => {
  const strip = els => els.map(e => [e.kind, e.text, e.key, e.level, e.disabled || false]);
  assert.deepEqual(strip(scrape('ois2_fo_menu_plan')), strip(scrape('ois2_menu_plan')));
  assert.ok(allTexts(scrape('ois2_fo_menu_plan')).includes('OPS LIBRARY'));
});

// Review 2026-10-29 (I2), kept for the 2.0.0 OIS, which has buttons too: a set command whose index names a button went to
// typing, whose first act is a press. setValue acts only on fields and choices; anything else is "not a field", untouched.
test('a set command on a button presses nothing', () => {
  const { window, A } = load2('ois2_menu_plan');
  const els = JSON.parse(A.scrape()).elements;
  let clicks = 0;
  window.document.addEventListener('click', () => clicks++, true);
  window.document.addEventListener('mousedown', () => clicks++, true);
  const buttons = els.filter(e => e.kind === 'button').slice(0, 5);
  assert.ok(buttons.length >= 3, 'buttons on the menu');
  for (const b of buttons) assert.equal(A.setValue(b.idx, '1'), 'not a field', b.text);
  assert.equal(clicks, 0);
});
