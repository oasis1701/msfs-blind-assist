'use strict';
// Flt Folder on the 2.0.0 OIS (plan v2-07 Task 6): the SimBrief OFP is a PRE of some 3000 lines whose breaks are newlines in its text,
// bold runs among them, no BR, with an empty anchor div (.ofp-section-anchor, id ofp-<section>) where each section starts; the section
// list is a column of buttons (.btn-ofp-section) beside it. Fixtures: fixtures/ois2_fltfolder_*.html, captured live 2026-12-19.
const { test } = require('node:test');
const assert = require('node:assert');
const { load } = require('./run');

const read = (f, opts) => { const r = load(f, opts); return { ...r, els: JSON.parse(r.A.scrape()).elements }; };
const statics = els => els.filter(e => e.kind === 'static').map(e => e.text);
const elOf = (window, A, e) => window.document.querySelector('[' + A.ATTR + '="' + e.idx + '"]');

const SECTIONS = ['OFP (selected)', 'Summary and Fuel', 'Routing and Impacts', 'Times and Weights', 'Flight Log', 'Wind Information',
  'ATC Flight Plan', 'Additional Info', 'Runway Analysis', 'Airport WX List', 'NOTAM', 'Company NOTAM', 'Graphical Analysis',
  'Flight Maps', 'Significant Weather Charts', 'Upper Wind Charts', 'Vertical Profile'];

test('the flight folder reads line by line', () => {
  const { A, els } = read('ois2_fltfolder_plan');
  assert.equal(JSON.parse(A.scrape()).page, 'Flt Folder');
  const s = statics(els);
  assert.ok(s.includes('[ OFP ]'), s.slice(0, 5).join(' | '));
  assert.ok(s.includes('DLH0350 19DEC2026 EDHI-LFBO A359 N359SB RELEASE 0104 19DEC26'));
  assert.ok(s.includes('MAXIMUM TOW 268000 LAW 207000 ZFW 195700 AVG W/C M019'));
  assert.ok(s.length > 1000, String(s.length));
  assert.ok(s.every(t => t.length < 300), 'no item runs lines together: ' + Math.max(...s.map(t => t.length)));
  assert.ok(!s.some(t => /^[-=.]+$/.test(t)), 'a rule of dashes is no line');
  assert.ok(s.includes('EDHI - LFBO DLH350'), "the footer's flight line is read");
});

test("the folder's title is a heading, and its footer keys are buttons", () => {
  const { els } = read('ois2_fltfolder_plan');
  const title = els.find(e => e.key === 'heading:OFP');
  assert.deepEqual([title.kind, title.level], ['heading', 2]);
  const keys = els.filter(e => e.kind === 'button' && /^(TEXT [-+]|RELOAD OFP)$/.test(e.text)).map(e => e.text);
  assert.deepEqual(keys, ['TEXT -', 'TEXT +', 'RELOAD OFP']);
});

test('the section list is a row of buttons, each leading to its heading in the OFP', () => {
  const { els } = read('ois2_fltfolder_plan');
  const at = els.findIndex(e => e.key === 'heading:Sections');
  assert.ok(at >= 0 && els[at].level === 2, 'a Sections heading');
  const btns = els.slice(at + 1, at + 1 + SECTIONS.length);
  assert.deepEqual(btns.map(b => b.text), SECTIONS);
  assert.ok(btns.every(b => b.kind === 'button' && b.clickable && b.jump), JSON.stringify(btns.map(b => [b.text, b.jump])));
  const heads = els.filter(e => e.kind === 'heading' && /^ofp:/.test(e.key || ''));
  assert.deepEqual(heads.map(h => h.text), ['Summary and Fuel', 'Routing and Impacts', 'Times and Weights', 'Flight Log', 'Wind Information',
    'ATC Flight Plan', 'Additional Info', 'Runway Analysis', 'Airport WX List', 'NOTAM', 'Company NOTAM', 'Flight Maps',
    'Significant Weather Charts', 'Upper Wind Charts', 'Vertical Profile']);
  assert.ok(heads.every(h => h.level === 2));
  const by = {}; btns.forEach(b => { by[b.text] = b.jump; });
  assert.equal(by['Routing and Impacts'], 'ofp:ofp-routing-and-impacts');
  assert.equal(by['OFP (selected)'], 'ofp:ofp-summary-and-fuel', 'no line sits under the first anchor: it leads to the next heading');
  assert.equal(by['Graphical Analysis'], 'ofp:ofp-category-flight-maps', 'a group with no anchor of its own leads to its first member');
  const keys = heads.map(h => h.key);
  btns.forEach(b => assert.ok(keys.indexOf(b.jump) >= 0, b.text + ' names a heading that is there: ' + b.jump));
});

test("the OFP's headings drop no line, and a rule of dashes is still dropped", () => {
  const { els } = read('ois2_fltfolder_plan');
  const s = els.filter(e => e.kind === 'static' && !e.key).map(e => e.text);
  const raw = load('ois2_fltfolder_plan').window.document.querySelector('.flt-folder__content pre').textContent.split('\n')
    .map(l => l.replace(/\s+/g, ' ').trim()).filter(l => l && !/^[-.=_*\s]+$/.test(l));
  const texts = s.filter(t => t !== 'EDHI - LFBO DLH350' && !/not readable/.test(t));
  // The PRE holds 2440 lines that are not a rule. A section's anchor ends the physical line before it, so a title the OIS glued to a
  // rule or to the line above it ("---- FLIGHT LOG", "...RMK/TCAS)[ Additional Info ]") reads as its own line, and the caption of a
  // map ("Route") is a line of its own beside its picture: 2443 lines in all, pinned.
  assert.equal(raw.length, 2440);
  assert.equal(texts.length, 2443);
  for (const t of ['FLIGHT LOG', '[ ATC Flight Plan ]', '[ Additional Info ]', '[ NOTAM ]', 'Route'])
    assert.ok(s.includes(t), 'the title is a line of its own: ' + t);
  const missing = raw.filter(l => !/^[-=]+ /.test(l) && !/ \[ (Additional Info|NOTAM) \]$/.test(l) && !s.includes(l));
  assert.deepEqual(missing, [], 'every line that is not glued to a rule or a title is read');
  assert.ok(s.includes('LSAS0052 LFFF0105 LFBB0142 OPR/DLH PER/C RMK/TCAS)') && s.includes('AIRPORTLIST ENDED'), 'the line before a title keeps its words');
});

test('a map or chart in the OFP is a picture, not a description', () => {
  const { els } = read('ois2_fltfolder_plan');
  const pics = els.filter(e => e.text === 'Chart picture (not readable)');
  assert.equal(pics.length, 7, 'the route map, two SigWx charts, three wind charts and the vertical profile');
  assert.ok(pics.every(p => p.kind === 'static'));
  assert.ok(!statics(els).some(t => /Image no longer available/.test(t)), 'the picture\'s alt text is not read');
  const at = els.indexOf(els.find(e => e.key === 'ofp:ofp-category-flight-maps'));
  assert.ok(at > 0);
  assert.deepEqual(els.slice(at + 1, at + 3).map(e => e.text), ['Route', 'Chart picture (not readable)']);
});

test('a section button is pressed with a click', () => {
  const { A, window, els } = read('ois2_fltfolder_plan');
  const b = els.find(e => e.text === 'Flight Log');
  let clicks = 0;
  elOf(window, A, b).addEventListener('click', () => clicks++);
  assert.equal(A.clickElement(b.idx), 'ok');
  assert.equal(clicks, 1);
});

test('with no plan the folder says so, and reads no section list', () => {
  const { els } = read('ois2_fltfolder_empty');
  assert.ok(statics(els).includes('Not Available'));
  assert.ok(!els.some(e => e.key === 'heading:Sections' || e.key === 'button:Summary and Fuel'));
  assert.ok(!els.some(e => e.kind === 'heading' && /^ofp:/.test(e.key || '')));
  assert.ok(!statics(read('ois2_fltfolder_plan').els).includes('Not Available'), 'the plan hides it');
});
