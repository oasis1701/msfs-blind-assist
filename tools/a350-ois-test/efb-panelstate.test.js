const { test } = require('node:test');
const assert = require('node:assert');
const { load } = require('./run');

// Plan v2-08 Task 7: Custom Panel State (page-custom-panel-state, opened from the quick menu): its printed title, Panel States (the
// four panel states, ten presets each a name box with its Save and Load, the default panel state) and Cabin Lighting Presets (ten
// presets). A panel state pressed is sent as pressed; the tablet's own question then reads first and alone.
const shape = e => (e.kind === 'heading' ? 'h' + e.level : (e.controlType || (e.kind === 'static' ? 'line' : e.kind)));
const open = (fixture, before) => {
  const { A, window } = load(fixture, { agent: 'efb', before });
  const scrape = () => JSON.parse(A.scrape()).elements;
  return { A, window, scrape, els: scrape() };
};
const row = e => [shape(e), e.text].concat(e.controlType === 'select' ? [e.value, e.options.join('/')] : e.controlType === 'text' ? [e.value] : [])
  .concat(e.disabled ? ['unavailable'] : []);
const byKey = (els, key) => els.find(e => e.key === key);
const stamped = (window, el) => window.document.querySelector('[data-a350-efb-idx="' + el.idx + '"]');
const shownAll = e => [e].concat([].slice.call(e.querySelectorAll('*'))).forEach(x => x.removeAttribute('data-vis'));

const presets = () => [].concat.apply([], Array.from({ length: 10 }, (_, i) =>
  [['text', 'Preset ' + (i + 1), ''], ['button', 'Save', 'unavailable'], ['button', 'Load', 'unavailable']]));
const PAGE = [['line', 'Panel State & Ligthing Presets'],
  ['h2', 'Panel States'], ['button', 'Refresh'],
  ['button', 'Cold and Dark'], ['button', 'Ready for Takeoff'], ['button', 'On APU'], ['button', 'On GPU']]
  .concat(presets())
  .concat([['select', 'Default Panel State', 'Cold and Dark', 'Cold and Dark/Ready for Takeoff/On APU/On GPU'],
    ['h2', 'Cabin Lighting Presets'], ['button', 'Refresh']])
  .concat(presets());
const HEAD = [['h1', 'Custom Panel State'], ['button', 'Back'], ['button', 'Notifications'], ['button', 'Quick menu']];

test('Custom Panel State reads its panel states, its presets and the default', () => {
  assert.deepStrictEqual(open('efb_panelstate_custom').els.map(row), HEAD.concat(PAGE));
});

test('with the notification list open the list reads first, then the page', () => {
  const els = open('efb_panelstate_notifications_open').els.map(row);
  assert.deepStrictEqual(els.slice(0, 5), HEAD.concat([['h2', 'Notifications']]));
  assert.deepStrictEqual(els.slice(els.length - PAGE.length), PAGE);
});

test('a preset\'s buttons and box are told apart by their section', () => {
  const { els } = open('efb_panelstate_custom');
  assert.notStrictEqual(byKey(els, 'ps:Panel States:Preset 1').idx, byKey(els, 'ps:Cabin Lighting Presets:Preset 1').idx);
  assert.strictEqual(byKey(els, 'ps:Panel States:Preset 3:save').text, 'Save');
  assert.strictEqual(byKey(els, 'ps:Cabin Lighting Presets:Preset 10:load').text, 'Load');
  // A preset's name is the pilot's own words, no secret.
  assert.ok(els.filter(e => e.controlType === 'text').every(e => !e.secret && e.value === ''));
});

test('a named preset reads its name and its delete key', () => {
  const { els } = open('efb_panelstate_custom', w => {
    const p = w.document.querySelector('.section-panel-states .preset-2');
    p.querySelector('input').value = 'Gate turn';
    const del = p.querySelector('.btn-delete');
    del.classList.remove('hidden');
    shownAll(del);
    p.querySelectorAll('.btn-save, .btn-load').forEach(b => { b.disabled = false; b.classList.remove('disabled'); });
  });
  const i = els.findIndex(e => e.key === 'ps:Panel States:Preset 2');
  assert.deepStrictEqual(els.slice(i, i + 4).map(row), [['text', 'Preset 2', 'Gate turn'], ['button', 'Save'], ['button', 'Load'], ['button', 'Delete']]);
});

test('a panel state is pressed as pressed, and the tablet\'s question reads first and alone', () => {
  const { A, window, els } = open('efb_panelstate_custom');
  const cold = byKey(els, 'ps:Panel States:Cold and Dark');
  const seen = [];
  ['mouseenter', 'mouseover', 'mousedown', 'mouseup', 'click'].forEach(n => stamped(window, cold).addEventListener(n, () => seen.push(n)));
  assert.strictEqual(A.clickElement(cold.idx), 'ok');
  assert.deepStrictEqual(seen, ['mouseenter', 'mouseover', 'mousedown', 'mouseup', 'click']);
  // The page's own confirmation box, shown.
  const q = open('efb_panelstate_custom', w => {
    const box = w.document.querySelector('.section-panel-states .confirm-box-popup');
    box.classList.remove('hidden');
    shownAll(box);
  });
  assert.deepStrictEqual(q.els.map(e => [e.kind, e.text]), [['alert', 'Confirm Panel State'], ['button', 'Cancel'], ['button', 'Confirm']]);
});
