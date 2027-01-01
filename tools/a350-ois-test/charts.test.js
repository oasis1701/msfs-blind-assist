'use strict';
// Terml Chart on the 2.0.0 OIS (plan v2-07 Task 6). The pages with no chart are the first captures; the chart panels (AIRPORT, CLIPS,
// CHARTS, a chart open) were captured live with a chart loaded (fix round 2) and are read as they are. Only the page keys of a chart
// of several pages are built by hand (that block is hidden for one page).
// Fixtures: fixtures/ois2_termlchart_*.html, fixtures/ois2_enroute_icons.html.
const { test } = require('node:test');
const assert = require('node:assert');
const { load } = require('./run');

const read = (f, opts) => { const r = load(f, opts); return { ...r, els: JSON.parse(r.A.scrape()).elements }; };
const texts = els => els.map(e => e.text || '');
const buttons = els => els.filter(e => e.kind === 'button').map(e => e.text);

// Makes a hidden part of a fixture shown (the fixtures hide by class and by data-vis).
const show = (el) => {
  for (const n of [el, ...el.querySelectorAll('*')]) { n.removeAttribute('data-vis'); n.classList.remove('hidden'); }
};

test('a page with no chart reads what it says and its keys', () => {
  const { A, els } = read('ois2_termlchart_plan');
  assert.equal(JSON.parse(A.scrape()).page, 'Terml Chart');
  assert.ok(els.some(e => e.kind === 'static' && e.text === 'No airport selected.'));
  const b = els.filter(e => e.kind === 'button' && /^(AIRPORT|CLIPS|CHARTS|Zoom in|Zoom out)$/.test(e.text));
  assert.deepEqual(b.map(e => [e.text, !!e.disabled]), [['AIRPORT', false], ['CLIPS', false], ['CHARTS', true], ['Zoom in', true], ['Zoom out', true]]);
  assert.ok(!texts(els).some(t => /AIRPORT MANAGEMENT|CLIPS MANAGER|1 \/ 0/.test(t)), 'the hidden panels and the page counter are not read');
  assert.ok(!els.some(e => e.text === 'Chart picture (not readable)'), 'no chart, no picture');
});

// A press on item `text` of a capture: what the page's own click handler would get (a listener on the document records the target).
const press = (f, text, opts) => {
  const hits = [];
  const { A, els } = read(f, { ...opts, before: w => { w.document.addEventListener('click', ev => hits.push(ev.target), true); if (opts && opts.before) opts.before(w); } });
  const it = els.find(e => e.text === text);
  assert.ok(it, 'no item ' + text + ' in ' + JSON.stringify(texts(els)));
  assert.equal(A.clickElement(it.idx), 'ok');
  return hits[0];
};

test('AIRPORT MANAGEMENT: a row is one pressable item, read once, the active one marked', () => {
  const { els } = read('ois2_termlchart_airport_open');
  assert.equal(els[0].text, 'AIRPORT MANAGEMENT', 'the panel drawn over the page is read first, under its own title');
  assert.deepEqual(els.slice(1, 3).map(e => [e.kind, e.text, !!e.clickable, e.key]),
    [['button', 'FROM EDHI (selected)', true, 'ois-chart-row:FROM EDHI'], ['button', 'TO LFBO', true, 'ois-chart-row:TO LFBO']]);
  assert.ok(!texts(els).some(t => /^(FROM|TO|FROMEDHI|TOLFBO)$/.test(t)), 'no second reading of a row as plain text');
  assert.ok(!els.some(e => /^CLIPS MANAGER/.test(e.text || '')), 'the other panel stays shut');
  const hit = press('ois2_termlchart_airport_open', 'TO LFBO');
  assert.equal(hit.className, 'charts-row', 'the press goes to the row');
});

test('CLIPS MANAGER: a clip is one pressable item, read once, with its pager keys named', () => {
  const { els } = read('ois2_termlchart_clips_open');
  assert.equal(els[0].text, 'CLIPS MANAGER, 2 / 2');
  assert.deepEqual(els.slice(1, 3).map(e => [e.kind, e.text, !!e.clickable]), [['button', 'EDHI AGC (selected)', true], ['button', 'LFBO AGC', true]]);
  assert.ok(!texts(els).some(t => /^(EDHI|LFBO|EDHIAGC|LFBOAGC)$/.test(t)), 'no second reading of a row as plain text');
  const pager = els.slice(3, 6);
  assert.deepEqual(pager.map(e => [e.kind, e.text, !!e.disabled]), [['button', 'Previous page', true], ['button', 'Next page', true], ['static', 'PAGE 1 / 1', false]]);
});

test('CHARTS: a category is pressable and the active one marked', () => {
  const { els } = read('ois2_termlchart_charts_open');
  const cats = els.filter(e => /^(ALL|SID|SIDPT|AFC|AGC|AOI|IAC)( \(selected\))?$/.test(e.text) && e.kind === 'button');
  assert.deepEqual(cats.map(e => e.text), ['ALL', 'SID (selected)', 'SIDPT', 'AFC', 'AGC', 'AOI', 'IAC']);
  assert.ok(cats.every(e => e.clickable));
  assert.ok(!els.some(e => e.kind === 'static' && cats.some(c => c.text.replace(' (selected)', '') === e.text)), 'a category is not also plain text');
  assert.equal(new Set(cats.map(e => e.key)).size, 7);
  assert.equal(press('ois2_termlchart_charts_open', 'AGC').className, 'charts-row charts-category');
});

test('CHARTS: SELECT, ADD CLIP and REMOVE name their chart, each with a key of its own', () => {
  const { els } = read('ois2_termlchart_charts_open');
  const bs = buttons(els);
  for (const t of ['SELECT RNAV SIDs RWY 23 23', 'ADD CLIP RNAV SIDs RWY 23 23', 'SELECT SIDs RWY 05/23 05, 23', 'ADD CLIP RNAV SIDs RWY 05 05',
    'REMOVE EDHI AGC', 'REMOVE LFBO AGC']) assert.ok(bs.includes(t), t + ' in ' + JSON.stringify(bs));
  assert.ok(!bs.some(t => /^(SELECT|ADD CLIP|REMOVE)$/.test(t)), 'no key without its chart');
  assert.ok(!texts(els).includes('RNAV SIDs RWY 23 23'), 'an available chart\'s name is in its keys, not said again');
  const keys = els.filter(e => /^(SELECT|ADD CLIP|REMOVE) /.test(e.text)).map(e => e.key);
  assert.equal(keys.length, 8);
  assert.equal(new Set(keys).size, 8, 'two rows never share a key: ' + keys);
  assert.ok(keys.every(k => /RNAV SIDs RWY 23 23|SIDs RWY 05\/23 05, 23|RNAV SIDs RWY 05 05|EDHI AGC|LFBO AGC/.test(k)));
  assert.equal(press('ois2_termlchart_charts_open', 'REMOVE LFBO AGC').textContent, 'REMOVE');
  assert.ok(buttons(els).includes('BACK'));
});

test('CHARTS: a clip\'s name is a button with the name alone, and a press goes to the name', () => {
  const { els } = read('ois2_termlchart_charts_open');
  const clips = els.filter(e => e.kind === 'button' && /^(EDHI|LFBO) AGC$/.test(e.text));
  assert.deepEqual(clips.map(e => e.text), ['EDHI AGC', 'LFBO AGC']);
  assert.ok(clips.every(e => e.clickable));
  const at = els.indexOf(clips[0]);
  assert.equal(els[at + 1].text, 'REMOVE EDHI AGC', 'its REMOVE follows it');
  assert.equal(press('ois2_termlchart_charts_open', 'EDHI AGC').textContent.replace(/\s+/g, ' ').trim(), 'EDHI AGC');
});

test('CHARTS: the pager of each column is read, its keys named, unavailable when disabled', () => {
  const { els } = read('ois2_termlchart_charts_open');
  const pk = els.filter(e => /^(Previous|Next) page$/.test(e.text));
  assert.deepEqual(pk.map(e => [e.text, !!e.disabled, !!e.clickable]), [['Previous page', true, true], ['Next page', true, true], ['Previous page', true, true], ['Next page', true, true]]);
  assert.equal(new Set(pk.map(e => e.key)).size, 4, 'the two columns\' keys differ: ' + pk.map(e => e.key));
});

test('a chart open: the keys that are only a picture are named from the picture', () => {
  const { els } = read('ois2_termlchart_chart_open');
  const i = els.findIndex(e => e.text === 'CHARTS');
  assert.deepEqual(els.slice(i, i + 7).map(e => e.text), ['CHARTS', 'Rotate left', 'Rotate right', 'Center to fit', 'Zoom in', 'Zoom out', 'Day / night']);
  assert.ok(els.slice(i + 1, i + 7).every(e => e.kind === 'button' && e.clickable));
  assert.equal(new Set(els.slice(i, i + 7).map(e => e.key)).size, 7);
  assert.equal(els.filter(e => e.text === 'Chart picture (not readable)').length, 1, 'the chart is a picture, said once');
  const hit = press('ois2_termlchart_chart_open', 'Rotate right');
  assert.equal(hit.tagName, 'BUTTON');
  assert.match(hit.querySelector('svg').getAttribute('data-transform'), /^matrix\(-1/, 'the mirrored key is the one pressed');
});

test('the Day / night key says when it is on', () => {
  const on = els => els.find(e => /^Day \/ night/.test(e.text)).text;
  assert.equal(on(read('ois2_termlchart_chart_open').els), 'Day / night');
  assert.equal(on(read('ois2_termlchart_chart_open', { before: w => w.document.querySelector('.charts-sidebar > button:last-child').classList.add('active') }).els), 'Day / night (selected)');
});

test('the rotate key is told from its mirror by the mirror the live page draws on its first group', () => {
  // Live the svg holds <g transform="matrix(-1,0,0,1,24,0)">; the capture keeps it as data-transform on the svg.
  const { els } = read('ois2_termlchart_chart_open', { before: w => {
    const d = w.document, svgs = d.querySelectorAll('svg.icon-rotate');
    svgs[0].removeAttribute('data-transform'); svgs[1].removeAttribute('data-transform');
    svgs[1].innerHTML = '<g transform="matrix(-1,0,0,1,24,0)"></g>';
  } });
  assert.deepEqual(els.filter(e => /^Rotate /.test(e.text)).map(e => e.text), ['Rotate left', 'Rotate right']);
});

test('Enroute: the aircraft key and the day / night key are named, marked while on', () => {
  const { els } = read('ois2_enroute_icons');
  const ac = els.find(e => /^Aircraft/.test(e.text)), dn = els.find(e => /^Day \/ night/.test(e.text));
  assert.deepEqual([ac.kind, ac.text, !!ac.clickable], ['button', 'Aircraft (selected)', true]);
  assert.deepEqual([dn.kind, dn.text, !!dn.clickable], ['button', 'Day / night (selected)', true]);
  assert.ok(els.some(e => e.text === 'Terml Chart') && !els.some(e => /^Aircraft/.test(e.text) && e !== ac), 'the shortcut bar\'s plane is still Terml Chart');
});

test('a chart of several pages: its page keys and its page number are read between them', () => {
  // The block is hidden in the capture (one page): shown by hand, as the OIS shows it for a chart of several pages.
  const { els } = read('ois2_termlchart_chart_open', { before: w => {
    const pages = w.document.querySelector('.charts-sidebar__pages');
    show(pages);
    pages.querySelector('.charts-sidebar__page').textContent = '1 / 3';
    pages.lastElementChild.removeAttribute('disabled'); pages.lastElementChild.classList.remove('disabled');
  } });
  const i = els.findIndex(e => e.text === 'Previous chart page');
  assert.deepEqual(els.slice(i, i + 3).map(e => [e.kind, e.text, !!e.disabled]), [['button', 'Previous chart page', true], ['static', '1 / 3', false], ['button', 'Next chart page', false]]);
  assert.ok(!els.some(e => /^(Previous|Next) page$/.test(e.text)), 'apart from the paged lists\' keys');
});

test('the page is read in the same way with and without a plan', () => {
  assert.deepEqual(texts(read('ois2_termlchart_empty').els), texts(read('ois2_termlchart_plan').els));
});
