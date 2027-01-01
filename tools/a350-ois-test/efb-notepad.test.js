const { test } = require('node:test');
const assert = require('node:assert');
const { load } = require('./run');

// Plan v2-08 Task 5: the notepad (page-notepad): its tool buttons named by their tips, then its text box, the pilot's own free text
// (read as a text box with its value, never secret; typing sets it the measured way).
const shape = e => (e.kind === 'heading' ? 'h' + e.level : (e.controlType || (e.kind === 'static' ? 'line' : e.kind)));
const open = (fixture, before) => {
  const { A, window } = load(fixture, { agent: 'efb', before });
  const scrape = () => JSON.parse(A.scrape()).elements;
  return { A, window, scrape, els: scrape() };
};
const byKey = (els, key) => els.find(e => e.key === key);
const stamped = (window, el) => window.document.querySelector('[data-a350-efb-idx="' + el.idx + '"]');

const EXPECTED = [
  ['h1', 'Notepad'],
  ['button', 'Back'],
  ['button', 'Notifications'],
  ['button', 'Quick menu'],
  ['button', 'Type (selected)'],
  ['button', 'Pen'],
  ['button', 'Eraser'],
  ['button', 'White / black (selected)'],
  ['button', 'Blue'],
  ['button', 'Green'],
  ['button', 'Amber'],
  ['button', 'Red'],
  ['button', 'Small text'],
  ['button', 'Medium text (selected)'],
  ['button', 'Large text'],
  ['button', 'On-screen keyboard (selected)'],
  ['button', 'Grid (selected)'],
  ['button', 'Light mode'],
  ['button', 'Clear page'],
  ['text', 'Notepad text']
];

test('the notepad reads its tools with the picked ones selected, then its text box', () => {
  const { els } = open('efb_notepad');
  assert.deepStrictEqual(els.map(e => [shape(e), e.text]), EXPECTED);
  // The pen widths, undo and redo are hidden by the tablet until a pen is picked: not read.
  assert.ok(!els.some(e => /Thin line|Medium line|Thick line|Undo|Redo/.test(e.text)));
  const box = byKey(els, 'field:Notepad text');
  assert.deepStrictEqual([box.controlType, box.value, box.secret, box.commit], ['text', '', undefined, undefined]);
});

test('the notepad\'s text is read as a text box with its value, whatever the words in it', () => {
  const words = 'Remember: user key, password reminder for the hotel and the SimBrief ID line';
  const { els } = open('efb_notepad', w => { w.document.querySelector('textarea.notepad__text').value = words; });
  const box = byKey(els, 'field:Notepad text');
  assert.strictEqual(box.value, words);
  assert.strictEqual(box.text, 'Notepad text');
  assert.strictEqual(box.secret, undefined);
});

test('a box whose dialog closed before it was read back is not said to have refused', () => {
  const { A, window, scrape, els } = open('efb_notepad');
  A.SET_WAIT_MS = 0;
  const box = byKey(els, 'field:Notepad text');
  const area = stamped(window, box);
  assert.strictEqual(A.setValue(box.idx, 'CRUISE'), 'ok');
  area.value = '';
  area.getBoundingClientRect = () => ({ left: 0, top: 0, right: 0, bottom: 0, width: 0, height: 0 });
  assert.strictEqual(scrape().filter(e => e.kind === 'alert').length, 0);
});

test('typing into the notepad is the measured typing, and the tablet\'s own value is read back', () => {
  const { A, window, scrape, els } = open('efb_notepad');
  A.SET_WAIT_MS = 0;
  const box = byKey(els, 'field:Notepad text');
  const area = stamped(window, box);
  const seen = [];
  ['mousedown', 'click', 'focus', 'input', 'keydown', 'keypress', 'keyup', 'change', 'blur'].forEach(n => area.addEventListener(n, ev => seen.push(n + (ev.key ? ':' + ev.key : ''))));
  assert.strictEqual(A.setValue(box.idx, 'QNH 1004'), 'ok');
  assert.strictEqual(seen[0], 'mousedown');
  assert.strictEqual(seen[1], 'click');
  assert.strictEqual(seen[2], 'focus');
  assert.deepStrictEqual(seen.slice(3, 8), ['input', 'keydown:Q', 'keypress:Q', 'input', 'keyup:Q']);
  assert.deepStrictEqual(seen.slice(-3), ['keyup:4', 'change', 'blur']);
  assert.strictEqual(byKey(scrape(), 'field:Notepad text').value, 'QNH 1004');
  assert.strictEqual(scrape().filter(e => e.kind === 'alert').length, 0);
  // A text the tablet does not keep is said.
  area.addEventListener('change', () => { area.value = 'QNH 1004'; });
  A.setValue(byKey(scrape(), 'field:Notepad text').idx, 'QFE 998');
  assert.strictEqual(scrape().filter(e => e.kind === 'alert')[0].text, 'Notepad text was not set to QFE 998: the tablet shows QNH 1004');
});

const TWO_LINES = 'Gate B12\nCall ops on 121.8\n\n  Code 4471';

test('a multi-line note reads with its lines joined by a space', () => {
  const { els } = open('efb_notepad', w => { w.document.querySelector('textarea.notepad__text').value = TWO_LINES; });
  assert.strictEqual(byKey(els, 'field:Notepad text').value, 'Gate B12 Call ops on 121.8 Code 4471');
  // The words never fuse, and a single-line note is read as it is.
  const one = open('efb_notepad', w => { w.document.querySelector('textarea.notepad__text').value = 'Gate  B12'; }).els;
  assert.strictEqual(byKey(one, 'field:Notepad text').value, 'Gate  B12');
});

test('setting a note to its own joined text types nothing', () => {
  const { A, window, scrape } = open('efb_notepad', w => { w.document.querySelector('textarea.notepad__text').value = TWO_LINES; });
  A.SET_WAIT_MS = 0;
  const box = byKey(scrape(), 'field:Notepad text');
  const area = stamped(window, box);
  const seen = [];
  ['mousedown', 'click', 'focus', 'input', 'keydown', 'change', 'blur'].forEach(n => area.addEventListener(n, () => seen.push(n)));
  assert.strictEqual(A.setValue(box.idx, box.value), 'ok');
  assert.deepStrictEqual(seen, []);
  assert.strictEqual(area.value, TWO_LINES);
  assert.strictEqual(scrape().filter(e => e.kind === 'alert').length, 0);
  // A different text still replaces the note.
  assert.strictEqual(A.setValue(box.idx, 'Gate B14'), 'ok');
  assert.strictEqual(area.value, 'Gate B14');
});

test('a note set does not send Enter', () => {
  const { A, window, els } = open('efb_notepad');
  const box = byKey(els, 'field:Notepad text');
  const keys = [];
  ['keydown', 'keyup', 'keypress'].forEach(n => stamped(window, box).addEventListener(n, ev => keys.push(ev.key)));
  A.setValue(box.idx, 'Hi');
  assert.deepStrictEqual(keys, ['H', 'H', 'H', 'i', 'i', 'i']);
  assert.ok(keys.indexOf('Enter') < 0);
});

test('a tool button is pressed as the tablet\'s own press and the picked one moves', () => {
  const { A, window, scrape, els } = open('efb_notepad', w => {
    w.document.querySelectorAll('.notepad__toolbar .notepad__group:first-child .notepad__button').forEach((b, _i, all) => b.addEventListener('click', () => all.forEach(x => x.classList.toggle('active', x === b))));
  });
  const pen = byKey(els, 'notepad:Pen');
  const seen = [];
  ['mouseenter', 'mouseover', 'mousedown', 'mouseup', 'click'].forEach(n => stamped(window, pen).addEventListener(n, () => seen.push(n)));
  assert.strictEqual(A.clickElement(pen.idx), 'ok');
  assert.deepStrictEqual(seen, ['mouseenter', 'mouseover', 'mousedown', 'mouseup', 'click']);
  assert.deepStrictEqual(scrape().slice(4, 7).map(e => e.text), ['Type', 'Pen (selected)', 'Eraser']);
});

test('the notepad\'s own question is read first and alone', () => {
  const { els } = open('efb_notepad', w => {
    w.document.querySelector('.confirm-box-popup').classList.remove('hidden');
    w.document.querySelectorAll('.confirm-box-popup [data-vis]').forEach(x => x.removeAttribute('data-vis'));
    w.document.querySelector('.confirm-box-popup').removeAttribute('data-vis');
    const up = w.document.querySelector('.confirm-box-popup').closest('[data-vis]');
    if (up) up.removeAttribute('data-vis');
  });
  assert.deepStrictEqual(els.map(e => [e.kind, e.text]), [['alert', 'Clear the notepad?'], ['button', 'Cancel'], ['button', 'Confirm']]);
});

test('nothing hidden on the notepad is read', () => {
  const { els } = open('efb_notepad', w => { w.document.querySelector('textarea.notepad__text').classList.add('hidden'); });
  assert.ok(!els.some(e => e.controlType === 'text'));
});
