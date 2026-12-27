const { test } = require('node:test');
const assert = require('node:assert');
const { load } = require('./run');

// Plan v2-08 Task 5: the Flight Ops page (page-flight-plan): Flight Info with its SimBrief import button, the plan's summary, load,
// both airports with their weather, and the routing. Without a plan the tablet prints "----" and the page is read as printed;
// "efb_ofp" is this same page (View Route Documents with no plan raises a warning and stays).
const shape = e => (e.kind === 'heading' ? 'h' + e.level : (e.controlType || (e.kind === 'static' ? 'line' : e.kind)));
const open = (fixture, before) => {
  const { A, window } = load(fixture, { agent: 'efb', before });
  const scrape = () => JSON.parse(A.scrape()).elements;
  return { A, window, scrape, els: scrape() };
};
const byKey = (els, key) => els.find(e => e.key === key);
// The hover tooltips of Flight Info's keys (Task 10b): read only while their carrier has the class `tooltip`, which it has in no
// Flight Ops capture (the tablet shows no tooltip there), so every list below reads the keys' printed words alone.
const SIMBRIEF_TIP = 'SimBrief ID missing';
const NAVIGRAPH_TIP = 'Log in to Navigraph to create flight plans';

const NO_PLAN = [
  ['h1', 'Flight Ops'],
  ['button', 'Back'],
  ['button', 'Notifications'],
  ['button', 'Quick menu'],
  ['h2', 'Flight Info'],
  ['button', 'Simbrief'],
  ['line', 'No flight plan imported'],
  ['button', 'Plan flight?'],
  ['h2', 'Flight Plan Summary'],
  ['line', 'Initial Altitude: ----'],
  ['line', 'Cruise: ----'],
  ['line', 'Distance: ---- nm'],
  ['line', 'Trip Wind: ----'],
  ['line', 'Component: ----'],
  ['line', 'ISA: ----'],
  ['line', 'Source: Sim Default'],
  ['line', 'AIRAC: 2612 r1'],
  ['line', 'Unit: KG'],
  ['h2', 'Planned Load'],
  ['line', 'EZFW: ---- T'],
  ['line', 'ETOW: ---- T'],
  ['line', 'ELW: ---- T'],
  ['line', 'PAX: 132'],
  ['line', 'MZFW: ---- T'],
  ['line', 'MTOW: ---- T'],
  ['line', 'MLW: ---- T'],
  ['line', 'Block Fuel: ---- T'],
  ['line', 'Enroute Burn: ---- T'],
  ['line', 'Finres - ALTN Fuel: ---- T'],
  ['h2', 'Origin Info'],
  ['button', 'Refresh'],
  ['line', 'Planned Rwy: ----'],
  ['h3', 'METAR'],
  ['h3', 'TAF'],
  ['h2', 'Destination Info'],
  ['button', 'Refresh'],
  ['line', 'Planned Rwy: ----'],
  ['h3', 'METAR'],
  ['h3', 'TAF'],
  ['h2', 'Routing'],
  ['button', 'View Route Documents'],
  ['line', '----']
];

const WITH_PLAN = [
  ['h1', 'Flight Ops'],
  ['button', 'Back'],
  ['button', 'Notifications'],
  ['button', 'Quick menu'],
  ['h2', 'Flight Info'],
  ['button', 'Simbrief'],
  ['line', 'DLH350'],
  ['line', 'EDHI — LFBO'],
  ['line', 'Date: DECEMBER 19, 2026'],
  ['line', 'Air Time: 01:52'],
  ['line', 'ETD: 01:35 UTC'],
  ['line', 'ETA: 03:55 UTC'],
  ['button', 'Plan flight?'],
  ['h2', 'Flight Plan Summary'],
  ['line', 'Initial Altitude: FL 390'],
  ['line', 'Cruise: CI 94'],
  ['line', 'Distance: 760 nm'],
  ['line', 'Trip Wind: 278/37'],
  ['line', 'Component: M19'],
  ['line', 'ISA: M02'],
  ['line', 'Source: Sim Default, warning'],
  ['line', 'AIRAC: 2612 r1'],
  ['line', 'Unit: KG'],
  ['h2', 'Planned Load'],
  ['line', 'EZFW: 168.1 T'],
  ['line', 'ETOW: 184.5 T'],
  ['line', 'ELW: 174.6 T'],
  ['line', 'PAX: 252'],
  ['line', 'MZFW: 195.7 T'],
  ['line', 'MTOW: 268.0 T'],
  ['line', 'MLW: 207.0 T'],
  ['line', 'Block Fuel: 16.9 T'],
  ['line', 'Enroute Burn: 9.9 T'],
  ['line', 'Finres - ALTN Fuel: 5.2 T'],
  ['h2', 'Origin Info'],
  ['button', 'Refresh'],
  ['line', 'EDHI FINKENWERDER'],
  ['line', 'Planned Rwy: 05'],
  ['line', 'VFR'],
  ['line', 'Ceilling: >9,999 ft'],
  ['line', 'Visibility: 9650 m'],
  ['h3', 'METAR'],
  ['line', 'EDHI 190050Z AUTO 09004KT 060V120 9999 // FEW044/// SCT100/// 04/03 Q0997'],
  ['h3', 'TAF'],
  ['line', 'EDHI 181722Z 1818/1821 12008KT CAVOK'],
  ['h2', 'Destination Info'],
  ['button', 'Refresh'],
  ['line', 'LFBO BLAGNAC'],
  ['line', 'Planned Rwy: 14R'],
  ['line', 'VFR'],
  ['line', 'Ceilling: >9,999 ft'],
  ['line', 'Visibility: >10,000 m'],
  ['h3', 'METAR'],
  ['line', 'LFBO 190030Z AUTO 13008KT CAVOK 08/07 Q1004'],
  ['h3', 'TAF'],
  ['line', 'LFBO 182300Z 1900/2006 11008KT 9999 SCT050TCUTEMPO 1904/1908 4000 -RA BKN050TCUTEMPO 1912/1918 14015G30KT 4000 -SHRA BKN040TCU BKN050CBPROB40 TEMPO 1914/1916 1500 SHRABECMG 1918/1920 CAVOKTEMPO 2002/2006 4000 -SHRA BKN020TCU SCT030CB'],
  ['h2', 'Routing'],
  ['button', 'View Route Documents'],
  ['line', 'FPL-DLH350-IS'],
  ['line', 'A359/H-SDE2E3GHIJ3J4J5LM1ORWXY/LB1D1'],
  ['line', 'EDHI0135'],
  ['line', 'N0483F390 IDEKO9E IDEKO N850 WRB/N0484F410 N850 XAROL/N0483F400 DCT BOMBI DCT GIGET DCT ABUKA DCT KRH DCT NATOR/N0483F410 DCT LUTIX DCT BENOT DCT NEMOS DCT NINTU DCT MEBAK DCT REPSI DCT LERGA DCT MINSO DCT NARAK NARAK8S'],
  ['line', 'LFBO0154 LEBL'],
  ['line', 'PBN/A1B1C1D1L1O1S2 DOF/261219 REG/N359SB EET/EDVV0010 EDUU0022 LSAS0052 LFFF0105 LFBB0142 OPR/DLH PER/C RMK/TCAS']
];

test('Flight Ops without a plan is read as the tablet prints it', () => {
  assert.deepStrictEqual(open('efb_flightops').els.map(e => [shape(e), e.text]), NO_PLAN);
  // View Route Documents with no plan stays on this page: the tablet answers with its banner, said first.
  assert.deepStrictEqual(open('efb_ofp').els.map(e => [shape(e), e.text]), [['alert', 'Please import from Simbrief first.']].concat(NO_PLAN));
});

test('Flight Ops with the SimBrief plan reads every figure with its label and unit', () => {
  const { els } = open('efb_flightops_plan');
  assert.deepStrictEqual(els.map(e => [shape(e), e.text]), WITH_PLAN);
  // Every figure is one line with its label: no bare number, no label without its value.
  const stats = els.filter(e => /^stat:/.test(e.key));
  assert.ok(stats.length >= 20);
  assert.ok(stats.every(e => /^[^:]+: \S/.test(e.text)), 'a stat without label and value');
  assert.ok(!els.some(e => /^\S+: *(T|nm|ft|m)?$/.test(e.text)));
});

test('the import and the plan buttons are pressed as the tablet\'s own buttons', () => {
  const { A, window, els } = open('efb_flightops_plan');
  const simbrief = byKey(els, 'card-button:Simbrief');
  assert.deepStrictEqual([simbrief.text, simbrief.kind, simbrief.clickable, simbrief.disabled], ['Simbrief', 'button', true, false]);
  let clicks = 0;
  window.document.querySelector('[data-a350-efb-idx="' + simbrief.idx + '"]').addEventListener('click', () => { clicks++; });
  assert.strictEqual(A.clickElement(simbrief.idx), 'ok');
  assert.strictEqual(clicks, 1);
  assert.deepStrictEqual(els.filter(e => e.kind === 'button').map(e => e.text).slice(3),
    ['Simbrief', 'Plan flight?', 'Refresh', 'Refresh', 'View Route Documents']);
  // The two Refresh keys differ, so a press reaches the right airport.
  assert.notStrictEqual(byKey(els, 'card-button:Refresh').idx, byKey(els, 'card-button:Refresh#2').idx);
});

test('the account hint on the import button is read only while the tablet shows it, and no account identifier is on the page', () => {
  // In the capture its carrier has only `tooltip--left`: the tablet shows no tooltip, and a stale "SimBrief ID missing" is not said.
  const { els } = open('efb_flightops_plan');
  assert.ok(JSON.stringify(els).indexOf(SIMBRIEF_TIP) < 0);
  assert.ok(!els.some(e => e.secret));
  // The same page with the carrier given the class `tooltip` (the tablet's own condition for showing it): said by the import button
  // alone, once, no line of its own.
  const shown = open('efb_flightops_plan', w => w.document.querySelectorAll('.flight-info-widget__simbrief').forEach(e => e.classList.add('tooltip'))).els;
  assert.deepStrictEqual(shown.filter(e => e.text.indexOf(SIMBRIEF_TIP) >= 0).map(e => [e.key, e.text]),
    [['card-button:Simbrief', 'Simbrief. ' + SIMBRIEF_TIP]]);
  // Plan flight?'s carrier keeps no class: no Navigraph tooltip.
  assert.ok(!shown.some(e => e.text.indexOf(NAVIGRAPH_TIP) >= 0));
});

test('the page keeps a plan\'s ceiling, an empty figure and a warning to what the tablet draws', () => {
  // A figure the tablet draws only a unit for is not read as a label without a value.
  const { els } = open('efb_flightops');
  assert.ok(!els.some(e => /Ceilling|Visibility/.test(e.text)));
  assert.ok(!els.some(e => /^(ft|m)$/.test(e.text)));
  // A plan's source warning is spoken; a matching one is not.
  const plan = open('efb_flightops_plan').els;
  assert.strictEqual(byKey(plan, 'stat:Source').text, 'Source: Sim Default, warning');
  assert.strictEqual(byKey(plan, 'stat:AIRAC').text, 'AIRAC: 2612 r1');
});

test('nothing hidden on Flight Ops is read', () => {
  const { els } = open('efb_flightops_plan', w => { w.document.querySelector('.summary-routing-section').classList.add('hidden'); });
  assert.ok(!els.some(e => /Routing|FPL-DLH350/.test(e.text)));
  // With a plan the "No flight plan imported" box is hidden by the tablet and stays unread.
  assert.ok(!open('efb_flightops_plan').els.some(e => /No flight plan imported/.test(e.text)));
});
