'use strict';
// The MFD agent's map pane (coherent-c680-mfd-agent.js, pane()): the Flight Plan Text inset in the shape the
// WT G3000 v2 source builds it (wtg3000common.js: NavigationMapPaneView, FlightPlanTextPanel, FlightPlanTextRow,
// AltitudeConstraintDisplay; checked 2026-12-11). jsdom has no layout: an element under the classes the WT CSS
// hides (display:none) has no rectangle, as on the page.
const { test } = require('node:test');
const assert = require('node:assert');
const fs = require('fs');
const path = require('path');
const { JSDOM } = require('jsdom');

const AGENT = fs.readFileSync(path.join(__dirname, '..', '..', 'MSFSBlindAssist', 'Resources', 'coherent-c680-mfd-agent.js'), 'utf8');

function alt(kind, l1, cyan, zeroWide) {
  return '<div class="altitude data-field' + (zeroWide ? ' zero-wide' : '') + '"><div class="altitude-constraint-display altitude-constraint-display-' + kind + (cyan ? ' altitude-constraint-display-cyan' : '') + '">' +
    '<div class="altitudes"><div class="lines-box"><div class="line line-1"><div class="line-inner">' + l1 + '<span class="FT">FT</span></div></div>' +
    '<div class="line line-2"><div class="line-inner">' + l1 + '<span class="FT">FT</span></div></div></div></div></div></div>';
}
// One FlightPlanTextRow as rendered: classes on the row, the name and the data fields.
function row(classes, name, f) {
  f = f || {};
  return '<div class="flight-plan-text-row ' + classes + '"><div class="name"><span class="normal-name">' + (f.normal || '') + '</span>' +
    '<span class="leg-name"><span>' + name + '</span><span class="leg-suffix"></span></span></div>' +
    '<div class="hdg data-field">hdg</div>' +
    '<div class="dtk data-field"><span class="bearing-display"><span>' + (f.dtk || '___') + '</span><span>°</span></span><span class="dtk-string"></span></div>' +
    '<div class="distance data-field"><span class="distance-display"><span>' + (f.dis || '____') + '</span><span>NM</span></span><span class="distance-string"></span></div>' +
    (f.alt || '<div class="altitude data-field"></div>') +
    '<div class="fuel data-field"><span>' + (f.fuel || '_____') + '</span><span>LB</span></div>' +
    '<div class="ete data-field">' + (f.ete || '__:__') + '</div>' +
    '<div class="eta data-field"><span>' + (f.eta || '__:__') + '</span><span class="time-sec">:12</span><span>LCL</span></div></div>';
}
function mapPane({ inset, half, cum, offroute, rows }) {
  return '<div class="display-pane display-pane-left' + (half ? ' display-pane-half' : '') + '"><div class="display-pane-title"><span class="display-pane-title-text">Navigation Map</span></div>' +
    '<div class="display-pane-content"><div class="nav-map-pane nav-map-pane-inset-' + (inset ? 'fpl' : 'none') + '"><div class="map">ARS KEKAD 10 NM</div>' +
    '<div class="nav-map-pane-inset-container"><div class="vertical-situation-display-inset">VSD Not Available</div>' +
    '<div class="flight-plan-text-inset"><div class="flight-plan-text-panel pane-inset-panel' + (offroute ? ' direct-to-random' : '') + '">' +
    '<div class="pane-inset-panel-title">Active Flight Plan</div><div class="column-headers"><div class="dtk">DTK</div>' +
    '<div class="distance"><div>' + (cum ? 'CUM' : 'LEG') + '</div><div>DIS</div></div></div>' +
    '<div class="direct-to-random-label">Offroute D</div><div class="text-rows">' + rows.join('') + '</div></div></div>' +
    '<div class="flight-plan-progress-inset">Flight Plan Progress Not Available</div></div></div></div></div>';
}

// What the WT CSS hides (wtg3000common.css): an inset not chosen, empty rows, the hdg field off heading legs,
// every data field of segment / approach / first-leg rows, the altitude off show-altitude, line 2 off between,
// the ETA's seconds, and fuel and ETA on a half pane.
function hiddenByCss(e) {
  const has = (n, c) => n.classList && n.classList.contains(c);
  const up = c => e.closest('.' + c);
  const r = up('flight-plan-text-row');
  if (up('flight-plan-text-inset') && !up('nav-map-pane-inset-fpl')) return true;
  if (up('vertical-situation-display-inset') || up('flight-plan-progress-inset')) return true;
  if (up('direct-to-random-label') && !up('direct-to-random')) return true;
  if (up('time-sec') || up('dtk-string') || up('distance-string')) return true;
  if (!r) return false;
  if (has(r, 'hidden')) return true;
  if (up('normal-name') && has(r, 'leg')) return true;
  if (up('leg-name') && !has(r, 'leg')) return true;
  const field = up('data-field');
  if (!field) return false;
  if (has(r, 'segment') || has(r, 'approach') || has(r, 'first-leg')) return true;
  if (has(field, 'hdg') && !has(r, 'hdg')) return true;
  if (has(field, 'altitude') && !has(r, 'show-altitude')) return true;
  if (up('line-2') && !up('altitude-constraint-display-between')) return true;
  if ((has(field, 'fuel') || has(field, 'eta')) && e.closest('.display-pane-half')) return true;
  return false;
}

function pane(html) {
  const dom = new JSDOM('<!DOCTYPE html><html><body>' + html + '</body></html>');
  const { window } = dom;
  window.Element.prototype.getBoundingClientRect = function () {
    if (hiddenByCss(this)) return { left: 0, top: 0, right: 0, bottom: 0, width: 0, height: 0 };
    // A box the page lays out 0 wide while its content overflows it and shows (the altitude field, 2026-12-13).
    if (this.classList.contains('zero-wide')) return { left: 0, top: 0, right: 0, bottom: 36, width: 0, height: 36 };
    return { left: 0, top: 0, right: 10, bottom: 10, width: 10, height: 10 };
  };
  window.getComputedStyle = () => ({ visibility: 'visible' });
  global.window = window; global.document = window.document; global.NodeFilter = window.NodeFilter;
  assert.strictEqual(window.eval(AGENT), 'MSFSBA_DISP_INSTALLED');
  const r = JSON.parse(window.__MSFSBA_C680_EIS.pane('left'));
  assert.strictEqual(r.ok, true, r.error);
  return r;
}

const ROWS = [
  row('segment', '', { normal: 'Enroute' }),
  row('leg first-leg', 'ESSA'),
  row('leg active-leg show-altitude', 'ARS', { dtk: '192', dis: '12.3', fuel: '4210', ete: '03:41', eta: '14:05', alt: alt('atorabove', '5000', true) }),
  row('leg hdg', '(4000)', { dtk: '215' }),
  row('hidden', ''),
];

test('the map pane reads its Flight Plan Text inset, not the map picture', () => {
  const r = pane(mapPane({ inset: true, rows: ROWS }));
  assert.deepStrictEqual(r.rows, ['Pane: Navigation Map']);
  assert.strictEqual(r.fpl.inset, true);
  assert.strictEqual(r.fpl.cum, false);
  assert.strictEqual(r.fpl.offroute, false);
  assert.deepStrictEqual(r.fpl.rows.map(x => [x.kind, x.name, x.active, x.heading]),
    [['segment', 'Enroute', false, false], ['leg', 'ESSA', false, false], ['leg', 'ARS', true, false], ['leg', '(4000)', false, true]]);
  const ars = r.fpl.rows[2];
  assert.deepStrictEqual([ars.dtk, ars.dis, ars.fuel, ars.ete, ars.eta], ['192°', '12.3 NM', '4210 LB', '03:41', '14:05 LCL']);
  assert.deepStrictEqual(ars.alt, { kind: 'atorabove', l1: '5000FT', l2: '5000FT', cyan: true, edited: false, invalid: false });
  assert.strictEqual(r.fpl.rows[1].dtk, '', 'the first leg shows no data');
  assert.strictEqual(r.fpl.rows[3].alt, null, 'no altitude off show-altitude');
});

test('an altitude field measuring 0 wide still reads the altitude its line shows', () => {
  const rows = [row('leg active-leg show-altitude', 'DAAVE', { dtk: '104', dis: '6.4', alt: alt('unused', 'FL410', false, true) })];
  const r = pane(mapPane({ inset: true, rows }));
  assert.deepStrictEqual(r.fpl.rows[0].alt, { kind: 'unused', l1: 'FL410FT', l2: 'FL410FT', cyan: false, edited: false, invalid: false });
});

test('a half pane has no fuel or ETA, and the header says CUM', () => {
  const r = pane(mapPane({ inset: true, half: true, cum: true, rows: ROWS }));
  assert.strictEqual(r.fpl.cum, true);
  assert.deepStrictEqual([r.fpl.rows[2].fuel, r.fpl.rows[2].eta, r.fpl.rows[2].dis], ['', '', '12.3 NM']);
});

test('offroute is read from the panel', () => {
  assert.strictEqual(pane(mapPane({ inset: true, offroute: true, rows: ROWS })).fpl.offroute, true);
});

test('another inset, or none, reads as off', () => {
  const r = pane(mapPane({ inset: false, rows: ROWS }));
  assert.deepStrictEqual(r.fpl, { inset: false, cum: false, offroute: false, rows: [] });
  assert.strictEqual(r.scroll, '', 'no inset shown: nothing to scroll');
});

test('the shown inset names the part a touchscreen page scrolls, its class camel-cased', () => {
  assert.strictEqual(pane(mapPane({ inset: true, rows: ROWS })).scroll, 'FlightPlanTextInset');
});
