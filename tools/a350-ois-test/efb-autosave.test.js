const { test } = require('node:test');
const assert = require('node:assert');
const { load } = require('./run');

// Plan v2-08 Task 7: the Autosave page (page-autosave): AUTOSAVES (each save a button named by its time) and CUSTOM SAVES (CREATE
// SAVE NOW, each custom save with its own EDIT and DELETE, or the tablet's "none" line). A press is the tablet's own: loading a save,
// creating one or deleting one shows the tablet's question, which is read first and alone. The app asks nothing of its own.
const shape = e => (e.kind === 'heading' ? 'h' + e.level : (e.controlType || (e.kind === 'static' ? 'line' : e.kind)));
const open = (fixture, before) => {
  const { A, window } = load(fixture, { agent: 'efb', before });
  const scrape = () => JSON.parse(A.scrape()).elements;
  return { A, window, scrape, els: scrape() };
};
const byKey = (els, key) => els.find(e => e.key === key);
const stamped = (window, el) => window.document.querySelector('[data-a350-efb-idx="' + el.idx + '"]');
const shownAll = e => [e].concat([].slice.call(e.querySelectorAll('*'))).forEach(x => x.removeAttribute('data-vis'));
const HEAD = [['h1', 'Autosave'], ['button', 'Back'], ['button', 'Notifications'], ['button', 'Quick menu']];
const saves = times => [['h2', 'AUTOSAVES']].concat(times.map(t => ['button', t]));
const FOUR = ['2026-12-19 00:45:56Z', '2026-12-18 19:27:42Z', '2026-12-18 18:26:27Z', '2026-12-18 17:25:40Z'];
const FIVE = ['2026-12-19 01:18:02Z'].concat(FOUR);

test('the saves read with their time, then the custom saves', () => {
  const none = [['h2', 'CUSTOM SAVES'], ['button', 'CREATE SAVE NOW'], ['line', 'NO CUSTOM SAVES FOUND']];
  assert.deepStrictEqual(open('efb_autosave').els.map(e => [shape(e), e.text]), HEAD.concat(saves(FOUR), none));
  assert.deepStrictEqual(open('efb_autosave_plan').els.map(e => [shape(e), e.text]), HEAD.concat(saves(FIVE), none));
  // One custom save: its name, then its own EDIT and DELETE with that name (alone, "DELETE" does not say which save goes).
  assert.deepStrictEqual(open('efb_autosave_saved').els.map(e => [shape(e), e.text]), HEAD.concat(saves(FIVE),
    [['h2', 'CUSTOM SAVES'], ['button', 'CREATE SAVE NOW'], ['button', 'V2 CHECK'], ['button', 'EDIT V2 CHECK'], ['button', 'DELETE V2 CHECK']]));
});

test('a save\'s buttons are told apart by their save', () => {
  const { els } = open('efb_autosave_saved');
  assert.strictEqual(byKey(els, 'save:CUSTOM SAVES:V2 CHECK').text, 'V2 CHECK');
  assert.strictEqual(byKey(els, 'save:CUSTOM SAVES:V2 CHECK:edit').text, 'EDIT V2 CHECK');
  assert.strictEqual(byKey(els, 'save:CUSTOM SAVES:V2 CHECK:delete').text, 'DELETE V2 CHECK');
  assert.strictEqual(byKey(els, 'save:AUTOSAVES:2026-12-19 01:18:02Z').text, '2026-12-19 01:18:02Z');
  assert.ok(els.filter(e => e.kind === 'button').every(e => e.clickable && e.idx > 0));
});

test('a save is loaded by the tablet\'s own button, with no question of the app\'s', () => {
  const { A, window, els } = open('efb_autosave_saved');
  const save = byKey(els, 'save:AUTOSAVES:2026-12-18 17:25:40Z');
  const seen = [];
  ['mouseenter', 'mouseover', 'mousedown', 'mouseup', 'click'].forEach(n => stamped(window, save).addEventListener(n, () => seen.push(n)));
  assert.strictEqual(A.clickElement(save.idx), 'ok');
  assert.deepStrictEqual(seen, ['mouseenter', 'mouseover', 'mousedown', 'mouseup', 'click']);
});

test('the tablet\'s Load Save question reads first and alone, with its own buttons', () => {
  const { A, window, els } = open('efb_autosave_saved', w => {
    const q = [].filter.call(w.document.querySelectorAll('.autosave-popup'), p => /Load Save/.test(p.textContent))[0];
    q.classList.remove('hidden');
    shownAll(q);
    q.querySelector('.autosave-popup__message span').textContent = 'V2 CHECK';
  });
  assert.deepStrictEqual(els.map(e => [e.kind, e.text]), [['alert', 'Load Save: Load save V2 CHECK?'], ['button', 'Cancel'], ['button', 'Load Save']]);
  let loads = 0;
  stamped(window, els[2]).addEventListener('click', () => { loads++; });
  assert.strictEqual(A.clickElement(els[2].idx), 'ok');
  assert.strictEqual(loads, 1);
});

test('the Create New Save question takes a name and nothing of the page is read through it', () => {
  const { A, window, els } = open('efb_autosave_create_question');
  assert.deepStrictEqual(els.map(e => [e.kind || e.controlType, e.text]), [['alert', 'Create New Save'], ['text', 'Enter save name...'],
    ['button', 'Cancel'], ['button', 'Create Save']]);
  assert.ok(!els.some(e => /AUTOSAVES|CREATE SAVE NOW|2026-12/.test(e.text)));
  // The name box is typed the measured way and is no secret.
  const box = els[1];
  const typed = [];
  stamped(window, box).addEventListener('keydown', ev => typed.push(ev.key));
  assert.strictEqual(A.setValue(box.idx, 'GATE B4'), 'ok');
  assert.deepStrictEqual(typed, ['G', 'A', 'T', 'E', ' ', 'B', '4', 'Enter']);
  assert.ok(!box.secret);
});

// 2026-12-25, live: a name typed and left with Tab was put back to empty, and Create Save then failed ("FAILED, PLEASE ENTER A SAVE
// NAME"). In a question the box counts as typed once it is left, as on the tablet: nothing asks for Enter there.
test('a box in a question is sent when it is left, a box on a page only with Enter', () => {
  assert.strictEqual(open('efb_autosave_create_question').els[1].commit, undefined);
  assert.strictEqual(open('efb_settings_efb').els.find(e => e.controlType === 'text').commit, 'enter');
});

// The banner the tablet slides over its top edge for three seconds (measured 2026-12-25). Until then the window read none of them, so a
// save that failed was silent.
const banner = (text, top) => w => {
  const t = w.document.createElement('div');
  t.className = 'notie-textbox notie-background-error notie-alert notie-container';
  t.style.top = top;
  t.innerHTML = '<div class="notie-textbox-inner"></div>';
  t.firstChild.textContent = text;
  w.document.body.appendChild(t);
};
test('the banner that answers a press is said, on the page and over a question, only while it is shown', () => {
  const FAILED = 'FAILED, PLEASE ENTER A SAVE NAME', said = els => els.filter(e => e.text === FAILED).map(e => [e.kind, e.live, e.key]);
  for (const f of ['efb_autosave_saved', 'efb_autosave_create_question']) {
    assert.deepStrictEqual(said(open(f, banner(FAILED, '0px')).els), [['alert', 'polite', 'ois-toast:' + FAILED]], f);
    assert.deepStrictEqual(said(open(f, banner(FAILED, '-80px')).els), [], f);
  }
  const paused = 'SIMULATION PAUSED: Simulation is currently paused, please un-pause via the toolbar.';
  const line = open('efb_autosave_saved', banner(paused, '0px')).els.find(e => e.text === paused);
  assert.deepStrictEqual([line.kind, line.live], ['static', undefined]);
});
