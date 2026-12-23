'use strict';
// The MFD agent (coherent-c680-mfd-agent.js): the active leg's distance in dest() (great circle to the leg's calculated
// end point, else the avionics' LNav distance var), the units the fuel figures say (the unit the page draws, else the
// avionics' own weight-unit setting) and the strip's HYDRAULICS values named by their own classes. Shapes from the
// vendor's SovereignMfdPlugins.js 1.0.7 (read 2026-12-18) and the WT G3000 v2 FMS objects the agent reaches.
const { test } = require('node:test');
const assert = require('node:assert');
const fs = require('fs');
const path = require('path');
const { JSDOM } = require('jsdom');

const AGENT = fs.readFileSync(path.join(__dirname, '..', '..', 'MSFSBlindAssist', 'Resources', 'coherent-c680-mfd-agent.js'), 'utf8');

// Every element is 10 px square at its data-rect "left,top" (0,0 without one); hidden ones (display:none or the
// vendor's "hidden" class, on it or an ancestor) have no box, as on the page.
function load(html, { simvars = {}, weightUnit, fms, bus = {} } = {}) {
  const dom = new JSDOM('<!DOCTYPE html><html><body>' + html + '</body></html>');
  const { window } = dom;
  const hidden = e => { for (let n = e; n && n.nodeType === 1; n = n.parentElement) if ((n.style && n.style.display === 'none') || (n.classList && n.classList.contains('hidden'))) return true; return false; };
  window.Element.prototype.getBoundingClientRect = function () {
    if (hidden(this)) return { left: 0, top: 0, right: 0, bottom: 0, width: 0, height: 0 };
    const [l, t] = (this.getAttribute('data-rect') || '0,0').split(',').map(Number);
    return { left: l, top: t, right: l + 10, bottom: t + 10, width: 10, height: 10 };
  };
  window.getComputedStyle = () => ({ visibility: 'visible', display: 'block' });
  window.SimVar = { GetSimVarValue: name => (name in simvars ? simvars[name] : 0) };
  if (weightUnit !== undefined || fms) {
    const el = window.document.createElement('wtg3000-mfd');
    el.fsInstrument = { bus: { _eventCache: new Map(Object.entries(bus).map(([k, v]) => [k, { data: v }])) }, fms };
    window.document.body.appendChild(el);
    window.garminsdk = { UnitsUserSettings: { getManager: () => ({ getSetting: n => ({ value: n === 'unitsWeight' ? weightUnit : '' }) }) } };
  }
  global.window = window; global.document = window.document; global.NodeFilter = window.NodeFilter;
  global.SimVar = window.SimVar;   // the agent's bare SimVar, as the page's global (the eval runs in Node's scope)
  assert.strictEqual(window.eval(AGENT), 'MSFSBA_DISP_INSTALLED');
  return window.__MSFSBA_C680_EIS;
}

// ---- dest(): the active leg's distance -------------------------------------------------------------------------
// One degree of a great circle on the agent's earth (3440.065 NM radius).
const DEGREE_NM = 2 * Math.PI * 3440.065 / 360;

function planWith(endLat, endLon) {
  const legs = [{ name: 'KSAF' }, { name: 'SEKUN', calculated: { endLat, endLon } }];
  return { hasPrimaryFlightPlan: () => true, getPrimaryFlightPlan: () => ({ length: 2, activeLateralLeg: 1, destinationAirport: 'D KABQ', tryGetLeg: i => legs[i] || null }) };
}

const LNAV = { 'L:WT_LNavData_Destination_Distance': 42.5, 'L:WT_LNavData_Waypoint_Distance': 7.5, 'L:WT_LNavData_Waypoint_Bearing_Mag': 107 };

test('a leg with a calculated end point reads the great-circle distance from the aircraft to it', () => {
  const along = (planeLat, planeLon, endLat, endLon) => JSON.parse(load('', {
    fms: planWith(endLat, endLon), simvars: Object.assign({ 'PLANE LATITUDE': planeLat, 'PLANE LONGITUDE': planeLon }, LNAV) }).dest());
  const east = along(0, 0, 0, 1);   // one degree along the equator
  assert.strictEqual(east.next, 'SEKUN');
  assert.strictEqual(east.prev, 'KSAF');
  assert.strictEqual(east.legBearing, 107);
  assert.ok(Math.abs(east.legNm - DEGREE_NM) < 1e-6, String(east.legNm));
  const north = along(35, -106, 36, -106);   // one degree along a meridian
  assert.ok(Math.abs(north.legNm - DEGREE_NM) < 1e-6, String(north.legNm));
  assert.strictEqual(north.remainingNm, 42.5);
});

// The WT G3000 v2 (MSFS 2024) publishes the LNav figures on the event bus only: live 2026-12-23 the bus held
// destination 177.5 NM, waypoint 3.78 NM and bearing 204.5 while the three L:vars read 0 and Output D said "0 miles".
test('the LNav figures come from the event bus when it holds them, the L:vars otherwise', () => {
  const bus = { lnavdata_destination_distance: 177.5, lnavdata_waypoint_distance: 3.78, lnavdata_waypoint_bearing_mag: 204.5 };
  const v2 = JSON.parse(load('', { fms: planWith(null, null), bus, simvars: { 'PLANE LATITUDE': 57, 'PLANE LONGITUDE': 12 } }).dest());
  assert.strictEqual(v2.remainingNm, 177.5);
  assert.strictEqual(v2.legNm, 3.78);
  assert.strictEqual(v2.legBearing, 204.5);
  // A second FMS's figures carry its index in the topic (LNavUtils.getEventBusTopicSuffix).
  const second = Object.assign(planWith(null, null), { lnavIndex: 1 });
  const r = JSON.parse(load('', { fms: second, bus: { lnavdata_destination_distance_1: 90, lnavdata_destination_distance: 5 } }).dest());
  assert.strictEqual(r.remainingNm, 90);
  // MSFS 2020: nothing on the bus, the L:vars answer.
  const v1 = JSON.parse(load('', { fms: planWith(null, null), simvars: LNAV }).dest());
  assert.strictEqual(v1.remainingNm, 42.5);
  assert.strictEqual(v1.legNm, 7.5);
});

test('a leg with no calculated end point falls back to the avionics\' LNav distance, never latitude 0, longitude 0', () => {
  for (const [lat, lon] of [[null, null], [undefined, undefined], [NaN, NaN], [null, -106], [35, undefined]]) {
    const r = JSON.parse(load('', { fms: planWith(lat, lon), simvars: Object.assign({ 'PLANE LATITUDE': 35, 'PLANE LONGITUDE': -106 }, LNAV) }).dest());
    assert.strictEqual(r.legNm, 7.5, 'end ' + lat + ', ' + lon);
    assert.strictEqual(r.legBearing, 107);
  }
});

// The destination ident. MSFS 2020: the plan's V1 string (unchanged). MSFS 2024: 2024 GUESS (never measured on MSFS
// 2024), the vendor's is2024 branch (InputBar.MENU_BUTTON_A 'KEY_MENU_SR_VALID') reads destinationAirportIcao through
// ICAO.tryValueToStringV2 (type 1, region 2, airport 8, ident 8, as msfssdk builds it).
function destPlan(fields) {
  return { hasPrimaryFlightPlan: () => true, getPrimaryFlightPlan: () => Object.assign({ length: 2, activeLateralLeg: 1, tryGetLeg: () => null }, fields) };
}
function destOn(fields, is2024) {
  const agent = load('', { fms: destPlan(fields), simvars: LNAV });
  if (is2024) {
    window.InputBar = { MENU_BUTTON_A: 'KEY_MENU_SR_VALID' };
    window.msfssdk = { ICAO: { tryValueToStringV2: v => v.type + v.region.padEnd(2, ' ') + v.airport.padEnd(8, ' ') + v.ident.padEnd(8, ' ') } };
  } else window.InputBar = { MENU_BUTTON_A: 'KEY_MENU_VALID' };
  return JSON.parse(agent.dest()).dest;
}

test('MSFS 2020 reads the destination ident from the plan\'s V1 string', () => {
  assert.strictEqual(destOn({ destinationAirport: 'A      KABQ ', destinationAirportIcao: { type: 'A', region: '', airport: '', ident: 'XXXX' } }, false), 'KABQ');
});

test('MSFS 2024 reads the destination ident from destinationAirportIcao, as the vendor\'s is2024 branch does', () => {
  assert.strictEqual(destOn({ destinationAirport: 'A      XXXX ', destinationAirportIcao: { type: 'A', region: '', airport: '', ident: 'KABQ' } }, true), 'KABQ');
  assert.strictEqual(destOn({ destinationAirport: 'A      XXXX ' }, true), '');   // no destination: empty, as the vendor's EMPTY_V2
});

test('no flight plan still reads as no plan', () => {
  assert.deepStrictEqual(JSON.parse(load('', { fms: { hasPrimaryFlightPlan: () => false } }).dest()), { ok: true, plan: false });
  assert.deepStrictEqual(JSON.parse(load('').dest()), { ok: true, plan: false });
});

// ---- The fuel units --------------------------------------------------------------------------------------------
// The Fuel synoptic: the tank figures are HTML over the SVG, each in a .fuel-qty-frame whose group draws the unit.
function fuelPane({ drawnUnit = 'LBS' } = {}) {
  const frame = (x, id) => '<g><rect class="fuel-qty-frame" data-rect="' + x + ',80"></rect>' +
    (drawnUnit ? '<g id="Group 1' + id + '"><text id="LBS' + id + '"><tspan>' + drawnUnit + '</tspan></text></g>' : '') + '</g>';
  return '<div class="display-pane display-pane-left"><div class="display-pane-title-text">Fuel</div><div class="display-pane-content">' +
    '<div class="fuel-qty-display-value left" data-rect="58,82">1200</div><div class="fuel-qty-display-value right caution" data-rect="346,82">60</div>' +
    '<div class="fuel-temp-display-value left">15°C</div><div class="fuel-temp-display-value right">14°C</div>' +
    '<svg><g id="Fuel">' + frame(57, '') + frame(345, '_2') + '</g></svg></div></div>';
}

const tanks = A => JSON.parse(A.pane('left')).rows.filter(r => / tank: /.test(r));

test('the synoptic\'s tank figures say the unit the synoptic draws in their frame', () => {
  assert.deepStrictEqual(tanks(load(fuelPane(), { weightUnit: 'kilograms' })), ['Left tank: 1200 LBS, 15°C', 'Right tank: 60 LBS amber, 14°C']);
});

test('with no unit drawn, the tank figures say the avionics\' weight unit', () => {
  assert.deepStrictEqual(tanks(load(fuelPane({ drawnUnit: '' }), { weightUnit: 'pounds' })), ['Left tank: 1200 pounds, 15°C', 'Right tank: 60 pounds amber, 14°C']);
});

function fuelStrip(lbsLabel) {
  return '<div class="eis"><div class="fuel-section"><span class="eis-title-text">FUEL QTY</span><div class="fuel-top-row">' +
    '<div class="fuel-total-label">TOT</div><div class="fuel-total-value">2400</div>' + (lbsLabel ? '<div class="fuel-lbs-label">' + lbsLabel + '</div>' : '') + '</div>' +
    '<div class="fuel-bottom-row"><div class="fuel-qty-left">1200</div><div class="fuel-qty-right">1200</div></div>' +
    '<div class="fuel-temp-left">15</div><div class="fuel-temp-right">14</div></div></div>';
}

const fuelRow = A => JSON.parse(A.eis()).rows.find(r => r.startsWith('FUEL QTY: '));

test('the strip\'s FUEL QTY says the unit drawn beside the total, else the avionics\' weight unit', () => {
  assert.strictEqual(fuelRow(load(fuelStrip('LBS'), { weightUnit: 'kilograms' })), 'FUEL QTY: total 2400 LBS, left 1200, right 1200, fuel temperature left 15, right 14 °C');
  assert.strictEqual(fuelRow(load(fuelStrip(''), { weightUnit: 'kilograms' })), 'FUEL QTY: total 2400 kilograms, left 1200, right 1200, fuel temperature left 15, right 14 °C');
});

// ---- HYDRAULICS ------------------------------------------------------------------------------------------------
function hydraulics({ pressureHidden } = {}) {
  return '<div class="eis"><div class="hydraulics-section"><span class="eis-title-text">HYDRAULICS</span><div class="hydraulics-grid">' +
    '<span>PRESSURE</span><span>VOLUME</span>' +
    '<span class="hydraulics-value hydraulics-pressure-row' + (pressureHidden ? ' hidden' : '') + '">3000<span class="hydraulics-label">PSI</span></span>' +
    '<span class="hydraulics-value-white">250<span class="hydraulics-label">CU IN</span></span></div></div></div>';
}

const hydRow = A => JSON.parse(A.eis()).rows.find(r => r.startsWith('HYDRAULICS: '));

test('HYDRAULICS names each value by its own class', () => {
  assert.strictEqual(hydRow(load(hydraulics())), 'HYDRAULICS: pressure 3000 PSI, volume 250 CU IN');
});

test('a hidden pressure value never makes the volume read as pressure', () => {
  assert.strictEqual(hydRow(load(hydraulics({ pressureHidden: true }))), 'HYDRAULICS: volume 250 CU IN');
});
