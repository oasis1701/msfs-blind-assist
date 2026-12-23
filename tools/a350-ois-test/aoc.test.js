'use strict';
// The AOC page of the 2.0.0 OIS (plan v2-07 Task 6): a tree of folders (INBOXES, REQUESTS, REPORTS) and the boxes in them, a message
// table (MSG, ZULU, NEW), the open message, and CLEAR ALL. No message was received when the page was captured, so the table's rows and
// the open message are built by hand inside a captured page (the rows as the 1.2.8 page drew them: a cell of text, the time, a mark).
// Fixtures: fixtures/ois2_aoc_inbox.html, ois2_aoc_loadsheet.html (captured live 2026-12-19).
const { test } = require('node:test');
const assert = require('node:assert');
const { load } = require('./run');

const read = (f, opts) => { const r = load(f, opts); const j = JSON.parse(r.A.scrape()); return { ...r, els: j.elements, page: j.page }; };
const has = (els, kind, text) => els.some(e => e.kind === kind && e.text === text);

test('the AOC tree: folders are headings, boxes are buttons with the open one selected', () => {
  const { page, els } = read('ois2_aoc_inbox');
  assert.equal(page, 'AOC');
  assert.deepEqual(els.filter(e => e.kind === 'heading' && /^(INBOXES|REQUESTS|REPORTS)$/.test(e.text)).map(e => [e.text, e.level]),
    [['INBOXES', 2], ['REQUESTS', 2], ['REPORTS', 2]]);
  assert.deepEqual(els.filter(e => /^aoc:/.test(e.key || '')).map(e => e.text),
    ['INBOX (selected)', 'OPS', 'METAR', 'SENT', 'LOADSHEET', 'ADC DELAY', 'DIVERSION']);
  assert.ok(has(els, 'button', 'CLEAR ALL'));
  assert.ok(!els.some(e => e.kind === 'static' && /^(INBOX|OPS|METAR|SENT|LOADSHEET|ADC DELAY|DIVERSION)$/.test(e.text)), 'a box is no loose text');
});

test('the open box is the one marked, and a press picks a box', () => {
  const { A, window, els } = read('ois2_aoc_loadsheet');
  assert.ok(has(els, 'button', 'LOADSHEET (selected)'));
  assert.ok(has(els, 'button', 'INBOX') && !has(els, 'button', 'INBOX (selected)'));
  const ops = els.find(e => e.text === 'OPS');
  let clicks = 0;
  window.document.querySelector('[' + A.ATTR + '="' + ops.idx + '"]').addEventListener('click', () => clicks++);
  assert.equal(A.clickElement(ops.idx), 'ok');
  assert.equal(clicks, 1);
});

test('an empty box shows no table headings and no message', () => {
  const { els } = read('ois2_aoc_inbox');
  assert.ok(!els.some(e => /^(MSG|ZULU|NEW)$/.test(e.text || '')), 'no column headings');
  assert.ok(!els.some(e => e.key === 'heading:Messages' || /^msg:/.test(e.key || '')));
});

test('a message is a button with its time and whether it is new, and the open one reads line by line', () => {
  const { els } = read('ois2_aoc_inbox', { before: w => {
    const d = w.document;
    d.querySelector('.aoc__table tbody').removeAttribute('data-vis');
    d.querySelector('.aoc__table tbody').innerHTML = '<tr data-uid="m1"><td>FLIGHTREPORT-------...</td><td>1016</td><td>**</td></tr>'
      + '<tr data-uid="m2"><td>METAR EDHI</td><td>0920</td><td></td></tr>';
    const view = d.querySelector('.aoc__view');
    const shut = view.querySelector('.hidden');
    shut.classList.remove('hidden');
    for (const n of shut.querySelectorAll('*')) n.removeAttribute('data-vis');
    shut.removeAttribute('data-vis');
    shut.querySelector('.aoc__header').innerHTML = '<div>FROM <span class="aoc__value">AOC</span></div><div>RECVD <span class="aoc__value">1016</span></div>';
    shut.querySelector('pre').textContent = 'FLIGHTREPORT\n----------\nAIRFRAME: A350-900\nOUT: 0819Z\n';
  } });
  assert.ok(has(els, 'button', 'FLIGHTREPORT, 1016Z, new'), JSON.stringify(els.map(e => e.text)));
  assert.ok(has(els, 'button', 'METAR EDHI, 0920Z'), 'read: no longer new');
  const msgs = els.findIndex(e => e.key === 'heading:Messages');
  assert.ok(msgs >= 0 && els[msgs].level === 2 && msgs < els.findIndex(e => /^msg:/.test(e.key || '')), 'Messages is a heading before the rows');
  assert.deepEqual(els.filter(e => /^msg:/.test(e.key || '')).map(e => e.key), ['msg:m1', 'msg:m2']);
  for (const l of ['FROM AOC', 'RECVD 1016', 'FLIGHTREPORT', 'AIRFRAME: A350-900', 'OUT: 0819Z'])
    assert.ok(has(els, 'static', l), 'line ' + l);
  assert.ok(!els.some(e => /^[-.]+$/.test(e.text || '')), 'no separator lines');
});

// Captured live with a real message in the inbox (fix round 2): the row and the open message as the OIS draws them.
test('a real message in the inbox reads as one button, with its time and its new mark', () => {
  const { els } = read('ois2_aoc_inbox_message');
  const row = els.find(e => /^LOADSHEET PRELIM/.test(e.text));
  assert.deepEqual([row.kind, row.text, !!row.clickable], ['button', 'LOADSHEET PRELIM 0153 DLH, 0153Z, new', true]);
  assert.equal(els[els.indexOf(row) - 1].text, 'Messages');
});

test('a real message open reads its header and its first lines', () => {
  const { els } = read('ois2_aoc_message_open');
  const i = els.findIndex(e => e.text === 'FROM LOADSHEET');
  assert.ok(i > 0);
  assert.deepEqual(els.slice(i, i + 5).map(e => [e.kind, e.text]),
    [['static', 'FROM LOADSHEET'], ['static', 'RECVD 0153'], ['static', 'LOADSHEET PRELIM 0153'], ['static', 'DLH350/19 19/DEC/26'], ['static', 'XFW TLS N359SB 2/9']]);
  assert.equal(els[i - 1].text, 'LOADSHEET PRELIM 0153 DLH, 0153Z', 'the message is the open row, no longer new');
});
