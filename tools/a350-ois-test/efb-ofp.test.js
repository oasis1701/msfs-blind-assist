const { test } = require('node:test');
const assert = require('node:assert');
const { load } = require('./run');

// Plan v2-08 Task 5: the OFP (page-ofp, "View Route Documents" with a SimBrief plan): the section buttons, then the document read line
// by line with its sections as headings (level 2). The fixture holds the whole document in one pre block (2,400 lines), so the scrape
// is timed and every line's key is its section and number, never its text (keys are logged by the shell).
const shape = e => (e.kind === 'heading' ? 'h' + e.level : (e.controlType || (e.kind === 'static' ? 'line' : e.kind)));
const open = (fixture, before) => {
  const { A, window } = load(fixture, { agent: 'efb', before });
  const scrape = () => JSON.parse(A.scrape()).elements;
  return { A, window, scrape, els: scrape() };
};
const byKey = (els, key) => els.find(e => e.key === key);

const FIRST_40 = [
  ['h1', 'Route Documents'],
  ['button', 'Back'],
  ['button', 'Notifications'],
  ['button', 'Quick menu'],
  ['button', 'OFP (selected)'],
  ['button', 'Summary and Fuel'],
  ['button', 'Routing and Impacts'],
  ['button', 'Times and Weights'],
  ['button', 'Flight Log'],
  ['button', 'Wind Information'],
  ['button', 'ATC Flight Plan'],
  ['button', 'Additional Info'],
  ['button', 'Runway Analysis'],
  ['button', 'Airport WX List'],
  ['button', 'NOTAM'],
  ['button', 'Company NOTAM'],
  ['button', 'Graphical Analysis'],
  ['button', 'Flight Maps'],
  ['button', 'Significant Weather Charts'],
  ['button', 'Upper Wind Charts'],
  ['button', 'Vertical Profile'],
  ['h2', 'OFP'],
  ['h2', 'Summary and Fuel'],
  ['line', 'DLH0350 19DEC2026 EDHI-LFBO A359 N359SB RELEASE 0104 19DEC26'],
  ['line', 'OFP 1 FINKENWERDER-BLAGNAC'],
  ['line', 'WX PROG 1900 1903 1906 OBS 1818 1818 1818'],
  ['line', 'ATC C/S DLH350 EDHI/XFW LFBO/TLS CRZ SYS CI 94'],
  ['line', '19DEC2026 N359SB 0135/0155 0349/0357 GND DIST 760'],
  ['line', 'A350-900 / TRENT XWB-84 STA 0355 AIR DIST 795'],
  ['line', 'CTOT:.... G/C DIST 682'],
  ['line', 'AVG WIND 278/037'],
  ['line', 'MAXIMUM TOW 268000 LAW 207000 ZFW 195700 AVG W/C M019'],
  ['line', 'ESTIMATED TOW 184472 LAW 174558 ZFW 168068 AVG ISA M002'],
  ['line', 'AVG FF KGS/HR 5185'],
  ['line', 'FUEL BIAS P00.0'],
  ['line', 'ALTN LEBL TKOF ALTN .......'],
  ['line', 'FL STEPS EDHI/0390/WRB/0410/XAROL/0400/NATOR/0410'],
  ['line', 'DISP RMKS NIL'],
  ['line', 'PLANNED FUEL'],
  ['line', 'FUEL ARPT FUEL TIME']
];

test('the OFP opens with its section buttons and the first lines of its document', () => {
  const { els } = open('efb_ofp_plan');
  assert.deepStrictEqual(els.slice(0, 40).map(e => [shape(e), e.text]), FIRST_40);
  const buttons = els.filter(e => e.key.indexOf('ofp-section:') === 0);
  assert.strictEqual(buttons.length, 17);
  assert.ok(buttons.every(b => b.kind === 'button' && b.clickable === true && b.idx > 0));
});

test('the OFP\'s sections are headings of level 2, in the order of the document', () => {
  const { els } = open('efb_ofp_plan');
  const heads = els.filter(e => e.kind === 'heading' && e.level === 2).map(e => e.text);
  assert.deepStrictEqual(heads, ['OFP', 'Summary and Fuel', 'Routing and Impacts', 'Times and Weights', 'Flight Log', 'Wind Information',
    'ATC Flight Plan', 'Additional Info', 'Runway Analysis', 'Airport WX List', 'NOTAM', 'Company NOTAM', 'Flight Maps',
    'Significant Weather Charts', 'Upper Wind Charts', 'Vertical Profile']);
  // The bold "[ Section ]" line the tablet prints under each is the same words: read once, as the heading.
  assert.ok(!els.some(e => /^\[ .* \]$/.test(e.text)));
  // Rules of dashes and equals signs are decoration, not lines.
  assert.ok(!els.some(e => e.kind === 'static' && /^[-=+*_.\s]+$/.test(e.text)));
});

test('the OFP reads its figures line by line as printed', () => {
  const { els } = open('efb_ofp_plan');
  const texts = els.map(e => e.text);
  for (const t of ['BLOCK FUEL XFW 16903', 'TAXI XFW 499 0020', 'MINIMUM T/OFF FUEL 16404 0315', 'TRIP TLS 9914 0154',
    'DISPATCHER: PATTI MCKNIGHT PIC NAME: ...., .....'])
    assert.ok(texts.indexOf(t) >= 0, t);
  // One line of the OFP is one element, however its columns are spaced.
  assert.ok(texts.every(t => !/ {2}|\n/.test(t)));
  // The bold words inside a line stay in that line.
  assert.ok(texts.some(t => /^TAXILANE I CLSD FOR ACFT CAT F\.$/.test(t)));
});

test('no OFP line holds two NOTAMs', () => {
  const { els } = open('efb_ofp_plan');
  const lines = els.filter(e => e.kind === 'static').map(e => e.text);
  const id = /[A-Z]\d{4}\/\d\d/g;
  // A NOTAM number is never glued to the prose before it, and a line holds one at most.
  assert.deepStrictEqual(lines.filter(t => /[a-zA-Z.]{2}[A-Z]\d{4}\/\d\d/.test(t)), []);
  assert.deepStrictEqual(lines.filter(t => (t.match(id) || []).length > 1), []);
});

test('the lines either side of a NOTAM number are read as the tablet breaks them', () => {
  const lines = open('efb_ofp_plan').els.filter(e => e.kind === 'static').map(e => e.text);
  // Three NOTAMs, each pinned with the line before its number, the number and the line after it.
  for (const [before, number, after] of [
    ['MNM VIS REQUIRED: 800M.', 'C4322/26', 'PERMANENT CHANGES TO ACFT STANDS:'],
    ['205R IN 209.', 'C4296/26', 'OCA(H) VALUES RAISED:'],
    ['MARKED.', 'C4937/26', 'OCA(H) VALUES RAISED AS FOLLOWS:']]) {
    const at = lines.indexOf(number);
    assert.ok(at > 0, number);
    assert.deepStrictEqual(lines.slice(at - 1, at + 2), [before, number, after]);
  }
});

test('a chart picture reads "picture, not readable", under the name the tablet prints', () => {
  const { els } = open('efb_ofp_plan');
  const at = els.findIndex(e => e.text === 'Significant Weather Charts' && e.kind === 'heading');
  assert.deepStrictEqual(els.slice(at, at + 5).map(e => e.text), ['Significant Weather Charts', 'SigWx 1 of 2', 'picture, not readable', 'SigWx 2 of 2', 'picture, not readable']);
  assert.strictEqual(els.filter(e => e.text === 'picture, not readable').length, 7);
  assert.ok(els.every(e => e.text.indexOf('simbrief.com') < 0 && e.text.indexOf('.gif') < 0 && e.text.indexOf('http') < 0));
});

test('every OFP line has a stable key of its section and number, never its text', () => {
  const a = open('efb_ofp_plan').els, b = open('efb_ofp_plan').els;
  assert.deepStrictEqual(a.map(e => e.key), b.map(e => e.key));
  assert.strictEqual(new Set(a.map(e => e.key)).size, a.length);
  const lines = a.filter(e => e.kind === 'static');
  assert.ok(lines.length > 2000);
  assert.ok(lines.every(e => /^ofp:[a-z-]+:\d+$/.test(e.key)), 'a line key');
  assert.ok(a.every(e => e.key.length <= 60));
  // No key holds the line it names, and a key is the same whatever the line says.
  assert.ok(lines.filter(e => e.text.length > 20).every(e => e.key.toLowerCase().indexOf(e.text.toLowerCase().substr(0, 20)) < 0));
  const changed = open('efb_ofp_plan', w => { w.document.querySelector('.ofp-content pre').insertAdjacentText('beforeend', '\nA LINE ADDED AT THE VERY END OF THE DOCUMENT'); }).els;
  assert.deepStrictEqual(changed.slice(0, a.length).map(e => e.key), a.map(e => e.key));
  assert.strictEqual(byKey(a, 'ofp:ofp-summary-and-fuel:1').text, 'DLH0350 19DEC2026 EDHI-LFBO A359 N359SB RELEASE 0104 19DEC26');
});

test('a scrape of the OFP page stays under 150 ms in the harness', () => {
  const { A } = load('efb_ofp_plan', { agent: 'efb' });
  A.scrape();   // the first read builds the page's lookups
  const t0 = process.hrtime.bigint();
  const json = A.scrape();
  const ms = Number(process.hrtime.bigint() - t0) / 1e6;
  assert.ok(JSON.parse(json).elements.length > 2000);
  assert.ok(ms < 150, 'the OFP scrape took ' + ms.toFixed(1) + ' ms');
});

test('the OFP names no account: no user or pilot identifier is read, and no link', () => {
  const { A, els } = open('efb_ofp_plan');
  const json = A.scrape();
  assert.ok(!els.some(e => e.secret));
  for (const word of ['UAD_', 'simbrief.com', 'href', 'src=']) assert.ok(json.indexOf(word) < 0, word);
  // Its header lines print the flight, the aircraft and the dispatcher's template, no logon.
  assert.ok(!els.slice(20, 60).some(e => /\b(USER ID|PILOT ID|USERID|PILOTID|LOGON)\b/i.test(e.text)));
});

test('nothing hidden in the OFP page is read, and a press on a section button is the tablet\'s own press', () => {
  const hidden = open('efb_ofp_plan', w => { w.document.querySelector('.ofp-content').classList.add('hidden'); });
  assert.deepStrictEqual(hidden.els.filter(e => e.kind === 'static').length, 0);
  assert.strictEqual(hidden.els.filter(e => e.key.indexOf('ofp-section:') === 0).length, 17);
  const { A, window, els } = open('efb_ofp_plan');
  const fuel = byKey(els, 'ofp-section:Summary and Fuel');
  const seen = [];
  const target = window.document.querySelector('[data-a350-efb-idx="' + fuel.idx + '"]');
  ['mouseenter', 'mouseover', 'mousedown', 'mouseup', 'click'].forEach(n => target.addEventListener(n, () => seen.push(n)));
  assert.strictEqual(A.clickElement(fuel.idx), 'ok');
  assert.deepStrictEqual(seen, ['mouseenter', 'mouseover', 'mousedown', 'mouseup', 'click']);
  // The picked section reads as selected once the tablet moves it.
  window.document.querySelector('.ofp-section--ofp-ofp > button').classList.remove('active');
  target.classList.add('active');
  const after = JSON.parse(A.scrape()).elements;
  assert.deepStrictEqual(after.filter(e => /selected/.test(e.text)).map(e => e.text), ['Summary and Fuel (selected)']);
});

test('the OFP\'s text is read under a comma-decimal culture the same', () => {
  // Nothing here formats a number: the lines are the tablet's own text. Pinned under de-DE and sv-SE all the same.
  const before = Number.prototype.toLocaleString;
  const texts = open('efb_ofp_plan').els.map(e => e.text);
  Number.prototype.toLocaleString = function () { return String(this).replace('.', ','); };
  try {
    const again = open('efb_ofp_plan').els.map(e => e.text);
    assert.deepStrictEqual(again, texts);
    assert.ok(again.indexOf('FUEL BIAS P00.0') >= 0);
  } finally { Number.prototype.toLocaleString = before; }
});
