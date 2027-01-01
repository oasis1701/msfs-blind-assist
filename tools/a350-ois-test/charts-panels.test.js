'use strict';
// Terml Chart's two whole-page panels: the airports (div.airport-management, a row a slot) and the charts of the chosen airport
// (div.charts-manager), and the way from the airport list's title into the first. Found live on 2026-12-24: the first was read as
// flattened text with the page behind it. Fixtures: that evening's pages (README.md).
const { test } = require('node:test');
const assert = require('node:assert');
const { load } = require('./run');

const elsOf = A => JSON.parse(A.scrape()).elements;
const read = (f, opts) => { const r = load(f, opts); return { ...r, els: elsOf(r.A) }; };
const line = e => [e.controlType || e.kind, e.text, ...(e.controlType ? [e.value] : []), ...(e.disabled ? ['dimmed'] : [])];
const byKey = (els, k) => els.find(e => e.key === k);
// The OIS's own answers: a box takes its value as it is left, a planned airport and CLEAR act on their row.
const AIRPORTS = { OMDB: 'Dubai Intl', OTHH: 'Hamad Intl', OEDF: 'King Fahd Intl' };
function ois(window) {
  window.document.querySelectorAll('.airport-management__row').forEach(row => {
    const box = row.querySelector('input'), name = row.querySelector('.airport-management__name'), clear = row.querySelector('.airport-management__clear');
    const show = code => {
      const known = AIRPORTS[code];
      box.value = known ? code : '';
      name.textContent = known || '----';
      clear.disabled = !known; clear.classList.toggle('disabled', !known);
    };
    box.addEventListener('blur', () => show(box.value));
    row.querySelector('.airport-management__fill button').addEventListener('click', ev => show(ev.target.textContent.trim()));
    clear.addEventListener('click', () => show(''));
  });
}
const at = (A, ms, now) => { const real = Date.now; Date.now = () => now + ms; try { return elsOf(A); } finally { Date.now = real; } };
const said = els => els.filter(e => e.kind === 'alert').map(e => [e.text, e.live, e.key.replace(/:.*/, '')]);

test('AIRPORT MANAGEMENT with no airport: read alone, each row named by its slot, in the order drawn', () => {
  const { els } = read('ois2_termlchart_airports_empty');
  const row = (slot, plan) => [['text', slot + ', ICAO', ''], ...(plan ? [['button', slot + ': use planned ' + plan]] : []), ['button', 'CLEAR ' + slot, 'dimmed']];
  assert.deepEqual(els.map(line), [['heading', 'AIRPORT MANAGEMENT'], ...row('FROM', 'OMDB'), ...row('TO', 'OTHH'), ...row('ALTN', 'OEDF'),
    ...row('ARPT1'), ...row('ARPT2'), ...row('ARPT3'), ...row('ARPT4'), ['button', 'ACCEPT']]);
  assert.match(els[0].key, /^ois-panel:/);
});

test('AIRPORT MANAGEMENT with two airports: each box holds its code, the airport\'s name after it, its CLEAR usable', () => {
  const { els } = read('ois2_termlchart_airports_set');
  assert.deepEqual(els.slice(1, 6).map(line), [['text', 'FROM, ICAO', 'OMDB'], ['static', 'FROM: Dubai Intl'], ['button', 'FROM: use planned OMDB'],
    ['button', 'CLEAR FROM'], ['text', 'TO, ICAO', 'OTHH']]);
});

test('a planned airport, CLEAR and ACCEPT press their own button', () => {
  const hits = [];
  const { A, window, els } = read('ois2_termlchart_airports_set', { before: w => w.document.addEventListener('click', ev => hits.push(ev.target), true) });
  const slot = b => b.closest('.airport-management__row') ? b.closest('.airport-management__row').querySelector('.airport-management__slot').textContent : '';
  for (const t of ['TO: use planned OTHH', 'CLEAR FROM', 'ACCEPT']) { const it = els.find(e => e.text === t); assert.equal(A.clickElement(it.idx, it.key), 'ok'); }
  assert.deepEqual(hits.map(b => [slot(b), b.textContent.trim()]), [['TO', 'OTHH'], ['FROM', 'CLEAR'], ['', 'ACCEPT']]);
  assert.ok(window);
});

test('a typed airport is taken over as the box is left, and read back once', () => {
  const { A, window, els } = read('ois2_termlchart_airports_empty', { before: ois });
  const box = byKey(els, 'airport-slot:FROM'), now = Date.now();
  assert.equal(A.setValue(box.idx, 'omdb', false, box.key), 'ok');
  assert.equal(window.document.querySelector('.airport-management__name').textContent, 'Dubai Intl');
  assert.deepEqual(said(at(A, 100, now)), [['FROM: OMDB, Dubai Intl', 'polite', 'ois-toast']], 'queued, as [A350-27] has it');
  assert.deepEqual(said(at(A, 20000, now)), [], 'and gone a few seconds later');
  // Enter sends the text, and leaving the box sends it again: nothing is typed or said twice.
  let clicks = 0;
  window.document.addEventListener('click', () => clicks++, true);
  const again = byKey(elsOf(A), 'airport-slot:FROM');
  assert.equal(A.setValue(again.idx, 'OMDB', false, again.key), 'ok');
  assert.equal(clicks, 0);
  assert.deepEqual(said(elsOf(A)), []);
});

test('a box that never had the page\'s focus is left all the same', () => {
  const { A, window, els } = read('ois2_termlchart_airports_empty', { before: w => { ois(w); w.HTMLInputElement.prototype.focus = function () {}; } });
  const box = byKey(els, 'airport-slot:TO');
  A.setValue(box.idx, 'OTHH', false, box.key);
  assert.equal(window.document.querySelectorAll('.airport-management__name')[1].textContent, 'Hamad Intl');
});

test('a refused airport is said, with what the box shows', () => {
  const { A, els } = read('ois2_termlchart_airports_empty', { before: ois });
  const box = byKey(els, 'airport-slot:ALTN'), now = Date.now();
  A.setValue(box.idx, 'QQQQ', false, box.key);
  assert.deepEqual(said(at(A, 100, now)), [], 'the OIS has a moment to answer');
  assert.deepEqual(said(at(A, 1000, now)), [['ALTN was not set to QQQQ: the OIS shows nothing', 'assertive', 'set-not-taken']]);
});

test('an airport the OIS leaves in its box without a name is said too, and a slow answer is waited for', () => {
  const { A, window, els } = read('ois2_termlchart_airports_set');   // no answers: the box keeps the text, the name stays the old one
  const box = byKey(els, 'airport-slot:FROM'), now = Date.now(), name = window.document.querySelector('.airport-management__name');
  A.setValue(box.idx, 'OEDF', false, box.key);
  assert.deepEqual(said(at(A, 1000, now)), [], 'not "OEDF, Dubai Intl"');
  name.textContent = 'King Fahd Intl';
  assert.deepEqual(said(at(A, 3000, now)).map(a => a[0]), ['FROM: OEDF, King Fahd Intl']);
  const to = byKey(elsOf(A), 'airport-slot:ARPT1');
  A.setValue(to.idx, 'QQQQ', false, to.key);
  assert.deepEqual(said(at(A, 8000, Date.now())).map(a => a[0]).filter(t => /^ARPT1/.test(t)), ['ARPT1 was not set to QQQQ: the OIS shows no airport for it']);
});

test('a planned airport and CLEAR are read back as well', () => {
  const { A, els } = read('ois2_termlchart_airports_empty', { before: ois });
  const press = k => { const it = byKey(elsOf(A), k); assert.equal(A.clickElement(it.idx, it.key), 'ok'); };
  assert.ok(els);
  press('airport-slot:TO:fill');
  assert.deepEqual(said(elsOf(A)).map(a => a[0]), ['TO: OTHH, Hamad Intl']);
  press('airport-slot:TO:clear');
  assert.deepEqual(said(elsOf(A)).map(a => a[0]), ['TO: empty']);
});

test('the read-back comes although nothing else on the page changes', () => {
  const { A, els } = read('ois2_termlchart_airports_set', { gate: true });
  const box = byKey(els, 'airport-slot:FROM'), now = Date.now(), real = Date.now;
  A.setValue(box.idx, 'QQQQ', false, box.key);
  A.scrape(); A._dirty = false; A._pollCount = 0;
  try { Date.now = () => now + 6000; assert.ok(JSON.parse(A.scrape()).elements, 'the gate held the read back'); } finally { Date.now = real; }
});

test('a panel left before the OIS answered waits for nothing any more', () => {
  const { A, window, els } = read('ois2_termlchart_airports_set');
  const box = byKey(els, 'airport-slot:FROM');
  A.setValue(box.idx, 'QQQQ', false, box.key);
  A.note('TO', 'TO: empty');
  window.document.querySelector('.charts-panel').classList.add('hidden');
  const now = Date.now();
  assert.deepEqual(said(at(A, 1000, now)), []);
  at(A, 7000, now);
  assert.deepEqual([Object.keys(A.airportAsked), Object.keys(A.notes)], [[], []], 'every read of the page would be a full one');
});

test('the airport list\'s title leads into AIRPORT MANAGEMENT; the panel\'s own title is another item', () => {
  const hits = [];
  const { A, els } = read('ois2_termlchart_airport_list', { before: w => w.document.addEventListener('click', ev => hits.push(ev.target.className), true) });
  assert.deepEqual(els.slice(0, 3).map(line), [['button', 'AIRPORT MANAGEMENT'], ['button', 'FROM OMDB (selected)'], ['button', 'TO OTHH']]);
  assert.equal(A.clickElement(els[0].idx, els[0].key), 'ok');
  assert.deepEqual(hits, ['charts-popup__title']);
  assert.match(els[0].key, /^ois-panel:/);
  assert.notEqual(els[0].key, read('ois2_termlchart_airports_set').els[0].key, 'the window would take the panel for the list still open');
});

test('CLIPS MANAGER\'s title is no button, and says which clip of how many', () => {
  const { els } = read('ois2_termlchart_clips_open', { before: w => { w.document.querySelector('.charts-popup--clips .charts-popup__title').lastElementChild.textContent = '1 / 2'; } });
  assert.deepEqual(line(els[0]), ['heading', 'CLIPS MANAGER, 1 / 2']);
  assert.equal(els[0].key, 'ois-panel:CLIPS MANAGER');
});

test('CHARTS: read alone and complete, with no clip and with one', () => {
  const cats = ['ALL', 'REF (selected)', 'APT', 'DEP', 'ARR', 'APP'].map(c => ['button', c]);
  const pager = [['button', 'Previous page', 'dimmed'], ['button', 'Next page', 'dimmed'], ['static', 'PAGE 1 / 1']];
  const chart = 'RADAR MNMS ALTS 10-1R';
  const none = read('ois2_termlchart_charts_noclips').els;
  assert.deepEqual(none.map(line), [['heading', 'OMDB, Dubai Intl'], ...cats, ['heading', 'AVAILABLE CHARTS'], ['button', 'SELECT ' + chart],
    ['button', 'ADD CLIP ' + chart], ...pager, ['heading', 'CLIPS 0 / 0'], ['static', 'No clips yet.'], ...pager, ['button', 'BACK']]);
  assert.match(none[0].key, /^ois-panel:/);
  const one = read('ois2_termlchart_charts_clip').els;
  assert.deepEqual(one.map(line), [['heading', 'OMDB, Dubai Intl'], ...cats, ['heading', 'AVAILABLE CHARTS'], ['button', 'SELECT ' + chart],
    ['button', 'ADDED ' + chart, 'dimmed'], ...pager, ['heading', 'CLIPS 1 / 1'], ['button', 'OMDB RADAR MNMS ALTS'],
    ['button', 'REMOVE OMDB RADAR MNMS ALTS'], ...pager, ['button', 'BACK']]);
  assert.equal(none.find(e => /^CLIPS/.test(e.text)).key, one.find(e => /^CLIPS/.test(e.text)).key, 'the count is no new heading');
});

test('a category and a runway say they are selected once pressed', () => {
  assert.ok(read('ois2_termlchart_charts_open').els.filter(e => /^ois-chart-category:/.test(e.key)).every(e => e.announceChange === true));
  const rw = read('ois2_toperf_runway_picked').els.filter(e => /^runway:/.test(e.key || ''));
  assert.ok(rw.length >= 5 && rw.every(e => e.announceChange === true));
});

test('the runways of a typed airport are said as they appear, not as the dialog opens', () => {
  const { A, window, els } = read('ois2_toperf_runway_picked');
  assert.deepEqual(said(els), []);
  const list = window.document.querySelector('.runway-dialog__list'), icao = byKey(els, 'rwy-dialog:ICAO');
  const run = t => '<div class="runway-dialog__runway"><span>' + t + '</span></div>';
  A.setValue(icao.idx, 'OMDB', false, icao.key);
  list.innerHTML = '';
  assert.deepEqual(said(elsOf(A)), []);
  list.innerHTML = run('12L - 4351 M') + run('30R - 4351 M');
  assert.deepEqual(said(elsOf(A)), [['2 runways: 12L, 30R', 'polite', 'ois-toast']]);
  assert.deepEqual(said(at(A, 20000, Date.now())), []);
  // A list that changes by itself, or in a dialog opened later, says nothing.
  A._dialogActed = 0;
  list.innerHTML = run('09 - 3000 M');
  assert.deepEqual(said(elsOf(A)), []);
});

test('RESUME FLIGHT stays reachable while a dialog or a panel is open', () => {
  const pause = w => {
    const o = w.document.querySelector('.paused-overlay');
    for (const n of [o, ...o.querySelectorAll('*')]) { n.removeAttribute('data-vis'); n.classList.remove('hidden'); }
    o.querySelector('h2').textContent = 'PAUSED AT TOD';
  };
  for (const f of ['ois2_termlchart_charts_clip', 'ois2_toperf_airport_open']) {
    const { els } = read(f, { before: pause });
    assert.deepEqual(els.slice(0, 2).map(line), [['heading', 'PAUSED AT TOD'], ['button', 'RESUME FLIGHT']], f);
    assert.match(els[2].key, /^ois-panel:/, f);
  }
  // The tablet draws the same overlay over whatever it shows.
  const tablet = read('efb_dashboard', { agent: 'efb', before: pause }).els;
  assert.deepEqual(tablet.slice(0, 2).map(line), [['heading', 'PAUSED AT TOD'], ['button', 'RESUME FLIGHT']]);
  assert.ok(!read('efb_dashboard', { agent: 'efb' }).els.some(e => e.text === 'RESUME FLIGHT'));
});

// Live 2026-12-25: for a second after CHARTS the panel of an airport just chosen holds its code alone, without name and categories.
test('CHARTS says it is loading until its categories are there, and not for ever', () => {
  const { A, window } = read('ois2_termlchart_charts_clip', { before: w => {
    w.document.querySelectorAll('.charts-manager .charts-category').forEach(c => c.remove());
    w.document.querySelector('.charts-manager .charts-panel__title').textContent = 'OTHH';
  } });
  const now = Date.now(), title = els => els.find(e => e.key === 'ois-panel:charts').text;
  assert.equal(title(at(A, 100, now)), 'OTHH, loading');
  assert.equal(title(at(A, 11000, now)), 'OTHH');
  assert.ok(window);
});
