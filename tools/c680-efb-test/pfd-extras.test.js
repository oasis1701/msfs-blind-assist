'use strict';
// The PFD agent (coherent-c680-pfd-agent.js, extras()): the PFD screen beyond BA's SimVar readout, in the shape
// measured on the live aircraft 2026-12-11 (MSFS 2020, WT G3000 1.2.4; classes from the WT G3000 v2 PFD.js and
// garminsdk.js). jsdom has no layout: an element under .gone has no rectangle, as a display:none one on the page;
// reading order follows each element's data-y.
const { test } = require('node:test');
const assert = require('node:assert');
const fs = require('fs');
const path = require('path');
const { JSDOM } = require('jsdom');

const AGENT = fs.readFileSync(path.join(__dirname, '..', '..', 'MSFSBlindAssist', 'Resources', 'coherent-c680-pfd-agent.js'), 'utf8');

function extras(html, existingDisp) {
  const dom = new JSDOM('<!DOCTYPE html><html><body><div class="pfd-instrument-container">' + html + '</div></body></html>');
  const { window } = dom;
  window.Element.prototype.getBoundingClientRect = function () {
    if (this.closest('.gone')) return { left: 0, top: 0, right: 0, bottom: 0, width: 0, height: 0 };
    const yEl = this.closest('[data-y]'), xEl = this.closest('[data-x]');
    const y = yEl ? +yEl.getAttribute('data-y') : 0, x = xEl ? +xEl.getAttribute('data-x') : 0;
    return { left: x, top: y, right: x + 10, bottom: y + 10, width: 10, height: 10 };
  };
  window.getComputedStyle = () => ({ visibility: 'visible', display: 'block' });
  global.window = window; global.document = window.document; global.NodeFilter = window.NodeFilter;
  if (existingDisp) window.__MSFSBA_DISP = existingDisp;
  assert.strictEqual(window.eval(AGENT), 'MSFSBA_DISP_INSTALLED');
  const r = JSON.parse(window.__MSFSBA_C680_PFD.extras());
  assert.strictEqual(r.ok, true, r.error);
  return { rows: r.rows, window };
}

const SCREEN =
  '<div class="horizon-display">5 10</div><div class="fma">AP YD</div><div class="airspeed">190 KT</div><div class="altimeter">5000</div>' +
  '<div class="full-cas-display-2">NO TAKEOFF</div>' +
  '<div class="com-info-box"><div class="com-info-top-line" data-y="2"><span data-x="1">COM</span><span data-x="2">1</span><span data-x="3">121.230</span></div>' +
  '<div class="com-flight-id" data-y="50"><span data-x="1">FLT</span><span data-x="2">ID</span><span data-x="3">HBSOV</span></div></div>' +
  '<div class="radar-altimeter"><div class="radar-altimeter-failed gone">RA FAIL</div><div class="radar-altimeter-operating" data-y="5">' +
  '<div class="radar-altimeter-title" data-x="1">RA</div><div class="radar-altimeter-value" data-x="2">5</div></div></div>' +
  '<div class="minimums gone">MIN 0 FT</div>' +
  '<div class="hsi hsi-active-nav-gps"><div class="hsi-hdgcrs-box" data-y="1" data-x="1"><div class="hsi-hdgcrs-box-title">HDG</div><div class="hsi-hdgcrs-box-value"><span>360</span><span>°</span></div></div>' +
  '<div class="hsi-hdgcrs-box" data-y="1" data-x="5"><div class="hsi-hdgcrs-box-title">DTK</div><div class="hsi-hdgcrs-box-value"><span>158</span><span>°</span></div></div>' +
  '<div class="hsi-rose"><div class="hsi-rose-nav-source">FMS</div><div class="hsi-rose-nav-sensitivity">TERM</div>' +
  '<div class="hsi-rose-hdg-box"><span>296</span><span>°</span></div><svg class="hsi-compass"><text>N</text></svg>' +
  '<div class="hsi-xtk gone">XTK 0.00 NM</div></div></div>' +
  '<div class="traffic-annunc traffic-annunc-taonly">TA ONLY</div>' +
  '<div class="inset-map-container gone">HDG UP</div>' +
  '<div class="bottom-info">' +
  '<div class="bottom-info-cell-a-slot-left"><div data-y="1"><span data-x="1">TAS</span><span data-x="2">2</span><span data-x="3">KT</span></div>' +
  '<div data-y="30"><span data-x="1">GS</span><span data-x="2">0</span><span data-x="3">KT</span></div></div>' +
  '<div class="bottom-info-cell-a-slot-right">' + '%WIND%' + '</div>' +
  '<div class="time-info"><div data-y="1"><span data-x="1">TMR</span><span data-x="2">0:00:00</span></div><div data-y="30"><span data-x="1">UTC</span><span data-x="2">15</span><span data-x="3">:51</span></div></div>' +
  '<div class="nav-status"><div class="nav-status-leg"><div class="nav-status-leg-from"><div class="nav-status-leg-text">KSAF</div></div>' +
  '<div class="nav-status-leg-to"><div class="nav-status-leg-text">SAF</div></div></div>' +
  '<div class="nav-status-fields"><div class="nav-status-field-slot" data-x="1"><span>DIS</span><span>4.9</span><span>NM</span></div>' +
  '<div class="nav-status-field-slot" data-x="5"><span>ETE</span><span>__:__</span></div></div></div>' +
  '<div class="nav-dme-info"><span class="gone">NaN NM</span></div>' +
  '<div class="bottom-info-bearing-info-wrapper">________._ NM___°</div>' +
  '<div class="bottom-info-bearing-info-wrapper"><span data-x="1">NAV1</span><span data-x="2">SAF</span><span data-x="3">4.9 NM</span><span data-x="4">158°</span></div>' +
  '</div>';

test('the PFD reads what the readout does not say, block by block, never the tapes, FMA or CAS', () => {
  const { rows } = extras(SCREEN.replace('%WIND%', '<div class="wind-no-data">NO WIND DATA</div>'));
  assert.deepStrictEqual(rows, [
    'COM 1 121.230, FLT ID HBSOV',
    'RA 5',
    'Nav source: FMS, TERM',
    'HDG 360°, DTK 158°',
    'TA ONLY',
    'TAS 2 KT, GS 0 KT',
    'Wind: NO WIND DATA',
    'Active leg: KSAF to SAF, DIS 4.9 NM, ETE __:__',
    'Bearing 2: NAV1 SAF 4.9 NM 158°',
    'TMR 0:00:00, UTC 15 :51',
  ]);
});

test('the wind box is worded by its option, its arrows giving the side', () => {
  const opt1 = '<div class="wind-option1"><div class="wind-option1-arrows"><svg class="wind-option1-arrow wind-option1-arrow-left"></svg>' +
    '<svg class="wind-option1-arrow wind-option1-arrow-top gone"></svg><svg class="wind-option1-arrow wind-option1-arrow-bottom"></svg></div>' +
    '<div class="wind-option1-crosswind">3</div><div class="wind-option1-headwind">12</div></div>';
  assert.ok(extras(SCREEN.replace('%WIND%', opt1)).rows.includes('Wind: headwind 12, crosswind 3 from the right'));
  const opt3 = '<div class="wind-option3"><div class="wind-option3-direction">270°</div><div class="wind-option3-speed">15 KT</div></div>';
  assert.ok(extras(SCREEN.replace('%WIND%', opt3)).rows.includes('Wind: from 270° at 15 KT'));
});

test('beside the CAS agent it keeps that agent\'s scrape; alone it answers the poll with no rows', () => {
  const cas = { scrape: () => 'cas' };
  assert.strictEqual(extras('', cas).window.__MSFSBA_DISP, cas);
  assert.strictEqual(JSON.parse(extras('').window.__MSFSBA_DISP.scrape()).rows.length, 0);
});

// Measured 2026-12-14 (MYNN, MSFS 2020): the tape holds both VSPEEDS boxes, the landing one first and hidden, the shown
// takeoff one after it; the first-only read said nothing. Either box is said when it is the one shown.
test('the VSPEEDS row says whichever annunciation box the tape shows, not only the first', () => {
  const box = (kind, hidden) => '<div class="airspeed-bottom-display airspeed-vspeed-annunciation airspeed-vspeed-annunciation-' + kind +
    (hidden ? ' gone' : '') + '"><div class="airspeed-vspeed-annunciation-box">VSPEEDS</div></div>';
  assert.deepStrictEqual(extras('<div class="airspeed">' + box('landing', true) + box('takeoff', false) + '</div>').rows,
    ['VSPEEDS flag: takeoff speed bugs not all shown']);
  assert.deepStrictEqual(extras('<div class="airspeed">' + box('landing', false) + box('takeoff', true) + '</div>').rows,
    ['VSPEEDS flag: landing speed bugs not all shown']);
  assert.deepStrictEqual(extras('<div class="airspeed">' + box('landing', true) + box('takeoff', true) + '</div>').rows, []);
});

// garminsdk AirspeedIndicator: below the scale each set bug is an off-scale label (value, then the bug icon's label); on
// the scale the landing bugs show a legend (name, then value). Seen 2026-12-14: "105 AP", "99 RF" with Vapp/Vref accepted.
test('the speed bugs are said as the tape draws their numbers: off-scale labels, then legends', () => {
  const off = (y, value, label, hidden) => '<div class="airspeed-vspeed-offscale-label airspeed-vspeed-color-cyan' + (hidden ? ' gone' : '') + '" data-y="' + y + '">' +
    '<div class="airspeed-vspeed-offscale-label-value">' + value + '</div><div class="airspeed-vspeed-bug-icon" data-x="30"><svg class="airspeed-vspeed-bug-icon-arrow"><path></path></svg>' +
    '<div class="airspeed-vspeed-bug-icon-label">' + label + '</div></div></div>';
  // An on-tape bug draws only its label: never read.
  const onTape = '<div class="airspeed-vspeed-bug-container"><div class="airspeed-speed-bug-translating"><div class="airspeed-speed-bug airspeed-vspeed-bug">' +
    '<div class="airspeed-vspeed-bug-icon"><svg></svg><div class="airspeed-vspeed-bug-icon-label">AP</div></div></div></div></div>';
  let r = extras('<div class="airspeed"><div class="airspeed-tape-container">' + onTape +
    '<div class="airspeed-vspeed-offscale-container">' + off(110, '99', 'RF') + off(100, '105', 'AP') + off(120, '97', '1', true) + '</div></div></div>');
  assert.deepStrictEqual(r.rows, ['Speed bugs: 105 AP, 99 RF']);
  const legend = (y, name, value) => '<div class="airspeed-vspeed-legend" data-y="' + y + '"><div class="airspeed-vspeed-legend-name">' + name + '</div>' +
    '<div class="airspeed-vspeed-legend-value" data-x="30">' + value + '</div></div>';
  r = extras('<div class="airspeed"><div class="airspeed-tape-container"><div class="airspeed-tape-window"><div class="airspeed-vspeed-legend-container">' +
    legend(200, 'RF', '102') + legend(190, 'AP', '109') + '</div></div>' + onTape +
    '<div class="airspeed-vspeed-offscale-container gone">' + off(100, '109', 'AP') + '</div></div></div>');
  assert.deepStrictEqual(r.rows, ['Speed bugs: AP 109, RF 102']);
  // No bug set: no row.
  assert.deepStrictEqual(extras('<div class="airspeed"><div class="airspeed-tape-container">' + onTape + '</div></div>').rows, []);
});

// garminsdk MetricIndicatedAltDisplay / MetricSelectedAltitudeDisplay: each a NumberUnitDisplay (number span, unit span)
// inside a root that is display:none while the PFD Settings Meters Overlay is off. Seen 2026-12-14: 13108 M, 13106 M.
test('the Meters Overlay\'s metric altitude and preselect are read as shown, and not at all when hidden', () => {
  const metric = (hidden, selUnset) => '<div class="altimeter">' +
    '<div class="altimeter-metric-indicatedalt' + (hidden ? ' gone' : '') + '" data-y="10"><div class="altimeter-metric-indicatedalt-value">' +
    '<span class="numberunit-num" data-x="1">13108</span><span class="numberunit-unit-big" data-x="2">M</span></div></div>' +
    '<div class="altimeter-metric-selectedalt' + (hidden ? ' gone' : '') + '" data-y="1">' +
    '<div class="altimeter-metric-selectedalt-text' + (selUnset ? ' gone' : '') + '"><div class="altimeter-metric-selectedalt-value">' +
    '<span class="numberunit-num" data-x="1">13106</span><span class="numberunit-unit-big" data-x="2">M</span></div></div>' +
    '<div class="altimeter-metric-selectedalt-default' + (selUnset ? '' : ' gone') + '">––––</div></div></div>';
  const read = html => JSON.parse(extras(html).window.__MSFSBA_C680_PFD.extras());
  let r = read(metric(false, false));
  assert.strictEqual(r.metricAlt, '13108 M');
  assert.strictEqual(r.metricPreselect, '13106 M');
  assert.deepStrictEqual(r.rows, []);
  r = read(metric(true, false));
  assert.strictEqual(r.metricAlt, '');
  assert.strictEqual(r.metricPreselect, '');
  // The selected box drawing its dashes: no metric preselect.
  r = read(metric(false, true));
  assert.strictEqual(r.metricAlt, '13108 M');
  assert.strictEqual(r.metricPreselect, '');
});

test('the AOA gauge, the VSPEEDS box and a preselect shown as dashes are read (measured 2026-12-12, KICT)', () => {
  // The advanced gauge turns its needle from 0 degrees at 0.2 to -180 at 1.0: -72 degrees is 0.52.
  const aoa = '<div class="aoa aoa-advanced aoa-caution"><div class="aoa-label">AOA</div><div class="aoa-gauge">' +
    '<svg class="aoa-gauge-labels"><text class="aoa-gauge-label">.2</text></svg><svg class="aoa-gauge-needle" style="transform: rotate3d(0, 0, 1, -72deg);"></svg></div></div>';
  const tape = '<div class="airspeed"><div class="airspeed-bottom-display airspeed-vspeed-annunciation airspeed-vspeed-annunciation-takeoff">' +
    '<div class="airspeed-vspeed-annunciation-box">VSPEEDS</div></div></div>';
  const alt = '<div class="altimeter"><div class="altimeter-selectedalt-container"><div class="altimeter-selectedalt-text gone"><span>0</span></div>' +
    '<div class="altimeter-selectedalt-default">––––</div></div></div>';
  const r = extras(tape + alt + aoa);
  assert.deepStrictEqual(r.rows, ['VSPEEDS flag: takeoff speed bugs not all shown', 'AOA 0.52 amber']);
  assert.strictEqual(JSON.parse(r.window.__MSFSBA_C680_PFD.extras()).preselectSet, false);
  const set = extras('<div class="altimeter"><div class="altimeter-selectedalt-text"><span>150</span><span>00</span></div><div class="altimeter-selectedalt-default gone">––––</div></div>');
  assert.strictEqual(JSON.parse(set.window.__MSFSBA_C680_PFD.extras()).preselectSet, true);
  assert.deepStrictEqual(set.rows, []);
  // A gauge with its own readout says that.
  assert.deepStrictEqual(extras('<div class="aoa aoa-simple"><div class="aoa-readout">0.41</div></div>').rows, ['AOA 0.41']);
});
