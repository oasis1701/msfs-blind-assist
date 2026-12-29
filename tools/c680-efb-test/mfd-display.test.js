'use strict';
// The MFD agent's top strip (navBar) and its other map panes (pane(): Traffic, Connext Weather), in the shape
// measured on the live aircraft 2026-12-11 (MSFS 2020, WT G3000 1.2.4): .nav-data-bar of .nav-data-field
// (.nav-data-field-title and the value's pieces), and a .common-map with .map-orientation, the
// .map-indicator-group-* corners and .map-range-display labels.
const { test } = require('node:test');
const assert = require('node:assert');
const fs = require('fs');
const path = require('path');
const { JSDOM } = require('jsdom');

const AGENT = fs.readFileSync(path.join(__dirname, '..', '..', 'MSFSBlindAssist', 'Resources', 'coherent-c680-mfd-agent.js'), 'utf8');

function load(html) {
  const dom = new JSDOM('<!DOCTYPE html><html><body>' + html + '</body></html>');
  const { window } = dom;
  window.Element.prototype.getBoundingClientRect = function () {
    return this.closest('.hide, [data-size="0"]') ? { left: 0, top: 0, right: 0, bottom: 0, width: 0, height: 0 } : { left: 0, top: 0, right: 10, bottom: 10, width: 10, height: 10 };
  };
  // A fixture element paints a background only when it says so (data-bg), as the browser's transparent default.
  window.getComputedStyle = e => ({ visibility: 'visible', backgroundColor: (e && e.getAttribute && e.getAttribute('data-bg')) || 'rgba(0, 0, 0, 0)' });
  global.window = window; global.document = window.document; global.NodeFilter = window.NodeFilter;
  assert.strictEqual(window.eval(AGENT), 'MSFSBA_DISP_INSTALLED');
  return window.__MSFSBA_C680_EIS;
}

const field = (title, value) => '<div class="nav-data-bar-field-slot"><div class="nav-data-field nav-data-field-gps">' +
  '<div class="nav-data-field-title">' + title + '</div><div>' + value + '</div></div></div>';

test('the top strip is each field\'s title and its value as the screen shows it', () => {
  const A = load('<div class="nav-data-bar">' +
    field('GS', '<span class="numberunit-num">0</span><span class="numberunit-unit-small">KT</span>') +
    field('TRK', '<span class="bearing-num">303</span><span class="bearing-unit">°</span>') +
    field('ETE', '__:__') +
    field('ETA', '<span class="time-hour">14</span><span class="time-min">: 05</span><span class="time-suffix">UTC</span>') +
    '<div class="hide">' + field('LDG', '12:00') + '</div></div>');
  const r = JSON.parse(A.navBar());
  assert.strictEqual(r.ok, true);
  assert.deepStrictEqual(r.fields, [
    { title: 'GS', value: '0 KT' }, { title: 'TRK', value: '303°' }, { title: 'ETE', value: '__:__' }, { title: 'ETA', value: '14 : 05 UTC' }]);
});

test('a traffic map reads its labels, ranges smallest first, never the compass letter or the picture', () => {
  const A = load('<div class="display-pane display-pane-left"><div class="display-pane-title-text">Traffic Map</div><div class="display-pane-content">' +
    '<div class="hide"><div class="map-indicator-group-top-left"><div class="map-orientation">NORTH UP</div></div></div>' +
    '<div class="traffic-map"><div><div class="map-range-display"><div><span>2</span><span>NM</span></div></div></div>' +
    '<div><div class="map-range-display"><div><span>1</span><span>NM</span></div></div></div>' +
    '<div class="map-minicompass"><div>N</div></div>' +
    '<div class="map-indicator-group-top-left"><div class="map-orientation">HDG UP</div></div>' +
    '<div class="map-indicator-group-top-right"><div class="traffic-map-opmode">TCAS: TA ONLY</div><div class="traffic-map-adsb-opmode">ADS-B: AIRB</div>' +
    '<div class="traffic-map-altmode">UNRESTRICTED</div></div></div></div></div>');
  const r = JSON.parse(A.pane('left'));
  assert.deepStrictEqual(r.rows, ['Pane: Traffic Map', 'Orientation: HDG UP', 'TCAS: TA ONLY', 'ADS-B: AIRB', 'UNRESTRICTED', 'Range rings: 1 NM, 2 NM']);
  assert.strictEqual(r.scroll, undefined, 'no inset on a traffic map');
  assert.strictEqual(r.range, 'Range rings: 1 NM, 2 NM', 'the range a map knob turn changes');
});

test('a map with one range reads it as the range', () => {
  const A = load('<div class="display-pane display-pane-right"><div class="display-pane-title-text">Connext Weather</div><div class="display-pane-content">' +
    '<div class="connext-map common-map"><div class="map-range-display"><div><span>2.5</span><span>NM</span></div></div>' +
    '<div class="map-indicator-group-top-left"><div class="map-orientation">HDG UP</div></div></div></div></div>');
  const r = JSON.parse(A.pane('right'));
  assert.deepStrictEqual(r.rows, ['Pane: Connext Weather', 'Orientation: HDG UP', 'Range: 2.5 NM']);
  assert.strictEqual(r.range, 'Range: 2.5 NM');
});

// The display pane settings a blank title is named from (wtg3000common DisplayPanesUserSettings, DisplayPaneIndex).
function withPaneViews(views) {
  global.window.wtg3000common = {
    DisplayPaneIndex: { LeftPfd: 0, LeftMfd: 1, RightMfd: 2, RightPfd: 3 },
    DisplayPanesUserSettings: { getDisplayPaneManager: (bus, i) => ({ getSetting: () => ({ value: views[i] }) }) },
  };
  const el = global.document.createElement('wtg3000-mfd'); el.fsInstrument = { bus: {} }; global.document.body.appendChild(el);
}

test('a pane with a blank title is named by its view; a map with only a range reads it (measured 2026-12-12, KICT)', () => {
  const A = load('<div class="display-pane display-pane-left"><div class="display-pane-title-text"></div><div class="display-pane-content">' +
    '<div class="procedure-preview-map"><div class="map-minicompass"><div>N</div></div>' +
    '<div class="map-range-display"><div><span>250</span><span>FT</span></div></div></div></div></div>');
  withPaneViews({ 1: 'procedure-preview' });
  assert.deepStrictEqual(JSON.parse(A.pane('left')).rows, ['Pane: Procedure preview', 'Range: 250 FT']);
});

test('the weather radar reads its mode, banner, range rings and settings, never the picture (measured 2026-12-12)', () => {
  const pane = (mode, banner, scaleHidden) => '<div class="display-pane display-pane-right"><div class="display-pane-title-text">Weather Radar</div>' +
    '<div class="display-pane-content"><div class="weather-radar-pane"><div class="weather-radar-bing-container"><img src=""></div>' +
    '<div class="weather-radar-range-label weather-radar-range-label-4"><span>20</span><span>NM</span></div>' +
    '<div class="weather-radar-range-label"><span>5</span><span>NM</span></div><div class="weather-radar-range-label"><span>15</span><span>NM</span></div>' +
    '<div class="weather-radar-range-label"><span>10</span><span>NM</span></div>' +
    '<div class="weather-radar-vertical-range-label hide"><span>20</span><span>NM</span></div>' +
    '<div class="weather-radar-indicator weather-radar-indicator-mode">' + mode + '</div>' +
    '<div class="weather-radar-indicator weather-radar-indicator-scale' + (scaleHidden ? ' hidden hide' : '') + '"><div class="weather-radar-indicator-scale-title">Scale</div>' +
    '<div class="weather-radar-indicator-scale-label weather-radar-indicator-scale-label-heavy">Heavy</div><div class="weather-radar-indicator-scale-label weather-radar-indicator-scale-label-light">Light</div></div>' +
    '<div class="weather-radar-indicator weather-radar-indicator-info">' +
    '<div class="weather-radar-indicator-info-row"><div class="weather-radar-indicator-info-title">Tilt</div><div class="weather-radar-indicator-info-value">UP 0.00°</div></div>' +
    '<div class="weather-radar-indicator-info-row"><div class="weather-radar-indicator-info-title">BRG</div><div class="weather-radar-indicator-info-value">L 0°</div></div>' +
    '<div class="weather-radar-indicator-info-row"><div class="weather-radar-indicator-info-title">Gain</div><div class="weather-radar-indicator-info-value">Calibrated</div></div></div>' +
    '<div class="weather-radar-indicator weather-radar-indicator-feature-status"><div class="weather-radar-indicator-feature-status-item hidden">Altitude Comp Tilt</div>' +
    '<div class="weather-radar-indicator-feature-status-item">GND CLTR Suppress</div></div>' +
    '<div class="weather-radar-banner' + (banner ? '' : ' hidden hide') + '">' + banner + '</div></div></div></div>';
  let A = load(pane('Off', 'OFF', true));
  let r = JSON.parse(A.pane('right'));
  assert.deepStrictEqual(r.rows, ['Pane: Weather Radar', 'Weather radar: Off', 'Range: 20 NM, rings 5 NM, 10 NM, 15 NM, 20 NM',
    'Tilt: UP 0.00°', 'BRG: L 0°', 'Gain: Calibrated', 'GND CLTR Suppress']);
  assert.strictEqual(r.radar, true);
  assert.strictEqual(r.range, 'Range: 20 NM, rings 5 NM, 10 NM, 15 NM, 20 NM');
  A = load(pane('Fail', 'RADAR FAIL', true));
  assert.deepStrictEqual(JSON.parse(A.pane('right')).rows.slice(1, 3), ['Weather radar: Fail', 'RADAR FAIL']);
  A = load(pane('Weather', '', false));
  r = JSON.parse(A.pane('right')).rows;
  assert.ok(r.includes('Range: 20 NM, rings 5 NM, 10 NM, 15 NM, 20 NM, horizontal scan'), r.join(' | '));
  assert.ok(r.includes('Scale: Heavy to Light'));
});

test('the Summary synoptic reads each block as statements, columns and colours named (vendor 1.0.7 render)', () => {
  const A = load('<div class="display-pane display-pane-right"><div class="display-pane-title-text">Summary</div><div class="display-pane-content">' +
    '<div class="summary-synoptic-container">' +
    '<div class="summary-o2-container"><div class="summary-block-title">O2 PRESSURE</div><div class="summary-o2-row-dual">' +
    '<div class="o2-pressure-component"><svg><rect></rect></svg><div class="o2-pressure-label"><div class="o2-pressure-value">1800</div><div>PSI</div></div></div>' +
    '<div class="o2-pressure-component"><svg><rect></rect></svg><div class="o2-pressure-label"><div class="o2-pressure-value">1700</div><div>PSI</div></div></div></div></div>' +
    '<div class="summary-lights-container"><div class="summary-block-title">LIGHTS</div><div class="summary-two-col-grid">' +
    '<span class="title">SYSTEM</span><span class="title">STATUS</span><span>NAV</span><span class="syn-value-display-green">ON</span>' +
    '<span>BEACON</span><span class="syn-value-display-white">OFF</span></div></div>' +
    '<div class="summary-no-takeoff-container"><div class="summary-block-title">NO TAKEOFF</div><div class="summary-three-col-grid">' +
    '<span class="title">MESSAGE<br>INPUT</span><span class="title"><br>CURRENT<br>STATUS</span><span class="title">ACTIVE ON<br>PREVIOUS<br>TAKEOFF</span>' +
    '<span>CABIN DOOR</span><span class="syn-value-display-green">OK</span><span class="syn-value-display-green"></span>' +
    '<span>STABILIZER TRIM</span><span class="syn-value-display-warning">CHECK</span><span class="syn-value-display-warning" data-bg="rgb(255, 199, 96)"></span>' +
    '</div></div></div></div></div>');
  assert.deepStrictEqual(JSON.parse(A.pane('right')).rows, ['Pane: Summary', 'O2 PRESSURE: left 1800 PSI, right 1700 PSI',
    'LIGHTS', 'NAV: ON', 'BEACON: OFF',
    'NO TAKEOFF', 'CABIN DOOR: OK', 'STABILIZER TRIM: CHECK amber, active on previous takeoff: amber']);
});

// Measured 2026-12-14 (MYNN, MSFS 2020): the vendor leaves the "active on previous takeoff" cell an empty 0 x 0 span with
// its row's colour class and no background or border; the screen draws nothing there, so nothing is said for it.
test('the Summary says no colour for an empty cell that draws nothing, whatever its class', () => {
  const grid = cells => '<div class="display-pane display-pane-right"><div class="display-pane-title-text">Summary</div><div class="display-pane-content">' +
    '<div class="summary-synoptic-container"><div class="summary-no-takeoff-container"><div class="summary-block-title">NO TAKEOFF</div><div class="summary-three-col-grid">' +
    '<span class="title">MESSAGE<br>INPUT</span><span class="title"><br>CURRENT<br>STATUS</span><span class="title">ACTIVE ON<br>PREVIOUS<br>TAKEOFF</span>' +
    cells + '</div></div></div></div></div>';
  let A = load(grid('<span>PARK BRAKE</span><span class="syn-value-display-warning">CHECK</span><span class="syn-value-display-warning" data-size="0"></span>' +
    '<span>FLAPS</span><span class="syn-value-display-warning">CHECK</span><span class="syn-value-display-warning" data-size="0"></span>' +
    '<span>CABIN DOOR</span><span class="syn-value-display-green">OK</span><span class="syn-value-display-green" data-size="0"></span>'));
  assert.deepStrictEqual(JSON.parse(A.pane('right')).rows, ['Pane: Summary', 'NO TAKEOFF', 'PARK BRAKE: CHECK amber', 'FLAPS: CHECK amber', 'CABIN DOOR: OK']);
  // A sized cell still says nothing while it paints no background or border (transparent).
  A = load(grid('<span>PARK BRAKE</span><span class="syn-value-display-warning">CHECK</span><span class="syn-value-display-warning"></span>'));
  assert.deepStrictEqual(JSON.parse(A.pane('right')).rows, ['Pane: Summary', 'NO TAKEOFF', 'PARK BRAKE: CHECK amber']);
  // A painted box with no size draws nothing either.
  A = load(grid('<span>PARK BRAKE</span><span class="syn-value-display-warning">CHECK</span><span class="syn-value-display-warning" data-size="0" data-bg="rgb(255, 199, 96)"></span>'));
  assert.deepStrictEqual(JSON.parse(A.pane('right')).rows, ['Pane: Summary', 'NO TAKEOFF', 'PARK BRAKE: CHECK amber']);
});

test('the GPS Status pane reads its tables as rows and the satellites as one line (WT GpsStatusPane)', () => {
  const sat = (prn, d) => '<div class="gps-status-bargraph-item"><div class="gps-status-bargraph-prn">' + prn + '</div>' +
    '<div class="gps-status-bargraph-bar inverse"><span class="hide">D</span></div><div class="gps-status-bargraph-bar"><span' + (d ? '' : ' class="hide"') + '>D</span></div></div>';
  const A = load('<div class="display-pane display-pane-right"><div class="display-pane-title-text">GPS1 Status</div><div class="display-pane-content">' +
    '<div class="gps-status-pane"><div class="gps-status-leftcol"><div class="gps-status-sigstrength gps-status-box"><h2>GPS SIGNAL STRENGTH</h2>' +
    '<div class="gps-status-satellites">' + sat('002', false) + sat('005', true) + sat('011', true) + '</div></div></div>' +
    '<div class="gps-status-rightcol"><div class="gps-status-constellation gps-status-box"><h2>CONSTELLATION</h2><canvas></canvas></div>' +
    '<div class="gps-status-satstatus gps-status-box"><h2>SATELLITE STATUS</h2><table>' +
    '<tr><td>EPU</td><td><span>0.4</span><span>NM</span></td></tr><tr><td>HDOP</td><td>0.6</td></tr></table>' +
    '<table><tr><td>Time</td><td><span>19</span><span>:</span><span>51</span><span>UTC</span></td></tr></table></div>' +
    '<div class="gps-status-gpsstatus gps-status-box"><h2>GPS STATUS</h2><table><tr><td>PILOT</td><td>GPS1</td></tr></table></div></div></div></div></div>');
  assert.deepStrictEqual(JSON.parse(A.pane('right')).rows, ['Pane: GPS1 Status',
    'GPS SIGNAL STRENGTH: 3 satellites, 2 with differential corrections (002, 005, 011)',
    'SATELLITE STATUS', 'EPU: 0.4 NM', 'HDOP: 0.6', 'Time: 19 : 51 UTC', 'GPS STATUS', 'PILOT: GPS1']);
});

// The Navigraph chart pane as NavigraphG3000MfdPlugin.js renders it (package 1.0.7): the last scale is the pilot's zoom.
const CHART = (zoom, deg, src) => '<div class="display-pane display-pane-left"><div class="display-pane-title-text">MMMX–ILS 05R (11-1)</div><div class="display-pane-content">' +
  '<div class="flex"><span class="hidden" data-size="0">No Available Charts</span><div id="chart-container" class="absolute" style="width: 1000px; transform: translate(0%, 0%) scale(0.63) translate(-12px, 4px) scale(' + zoom + ') rotate(' + deg + 'deg);">' +
  '<img id="chart-img" src="' + src + '"/></div></div></div></div>';

test('a chart pane reads its zoom as the range a knob turn changes, and which way it is turned', () => {
  const read = (zoom, deg, src = 'blob:1') => JSON.parse(load(CHART(zoom, deg, src)).pane('left'));
  assert.strictEqual(read(1, 0).range, 'Chart zoom: 100%');
  assert.strictEqual(read(0.9, 0).range, 'Chart zoom: 90%');
  assert.strictEqual(read(1.3225, 0).range, 'Chart zoom: 132%');
  assert.ok(!read(1, 0).rows.some(r => r.startsWith('Chart turned')));
  assert.ok(read(1, 90).rows.includes('Chart turned: 90 degrees right'));
  assert.ok(read(1, -90).rows.includes('Chart turned: 90 degrees left'));
  assert.ok(read(1, 540).rows.includes('Chart turned: 180 degrees'));
  assert.ok(!read(1, 360).rows.some(r => r.startsWith('Chart turned')));
  assert.strictEqual(read(1, 0, '').range, undefined, 'no chart loaded');
});

// The avionics' own chart pane, its sizes and scales as measured on MSFS 2024 (2026-12-26, ESGG, one knob click apart).
const OWN_CHART = (a, b, src) => '<div class="display-pane display-pane-left"><div class="display-pane-title-text">ESGG-AIRPORT</div><div class="display-pane-content"><div class="chart-pane">' +
  '<div class="terminal-chart-display" style="width: 495px; height: 748px; overflow: hidden;"><div class="terminal-chart-display-img-window" style="position: absolute; width: 1786px; height: 3000px; transform: translate3d(-645.5px, -1126px, 0px) matrix(' + [a, b, -b, a].join(', ') + ', 0, 0);">' +
  '<img class="terminal-chart-display-img" src="' + src + '"/></div><div class="terminal-chart-display-scale-bar"><span>0</span><span>1</span><span> NM</span></div></div>' +
  '<div class="chart-pane-banner chart-pane-source-banner">Navigraph</div><div class="chart-pane-banner chart-pane-failure-banner hide">No Available Charts</div></div></div></div>';

test('the avionics\' own chart pane reads its source and its zoom, 100% the whole chart, never the scale bar', () => {
  const read = (a, b = 0, src = 'blob:1') => JSON.parse(load(OWN_CHART(a, b, src)).pane('left'));
  assert.deepStrictEqual(read(0.24933333333333332).rows, ['Pane: ESGG-AIRPORT', 'Source: Navigraph', 'Chart zoom: 100%']);
  assert.strictEqual(read(0.27715565509518475).range, 'Chart zoom: 111%');
  assert.strictEqual(read(0.3919572863240101).range, 'Chart zoom: 157%');
  // Turned a quarter, the chart's height fits the pane's width: 495 / 3000.
  assert.deepStrictEqual(read(0, 0.165).rows.slice(2), ['Chart zoom: 100%', 'Chart turned: 90 degrees right']);
  assert.strictEqual(read(0.3, 0, '').range, undefined, 'no chart loaded');
});

test('the destination reads no plan while the FMS plan has no legs (power-up, measured 2026-12-12)', () => {
  const A = load('');
  const el = global.document.createElement('wtg3000-mfd');
  el.fsInstrument = { fms: { hasPrimaryFlightPlan: () => true, getPrimaryFlightPlan: () => ({ length: 0 }) } };
  global.document.body.appendChild(el);
  assert.deepStrictEqual(JSON.parse(A.dest()), { ok: true, plan: false });
});

// ---- The Traffic Map's intruders (trafficRead), from the map that draws them -----------------------------------
// A stub of the WT G3000 v2 objects the agent reaches (2026-12-12 source): the MFD instrument's displayPaneContainerRef,
// the pane's activeViewEntry on DisplayPaneViewKeys.TrafficMap, its compiledMap.context with the traffic layer
// (intruderIcons per TcasAlertLevel, DRAW_GROUPS), the traffic module's filters and the own airplane's position.
const unit = f => ({ f, convertTo(v, to) { return v * f / to.f; } });
const U = { METER: unit(1), FOOT: unit(0.3048), MPS: unit(1), FPM: unit(0.00508), NMILE: unit(1852), GA_RADIAN: unit(1852 * 3440.065) };
const num = (v, u) => ({ asUnit: t => v * u.f / t.f });
const LEVEL = { None: 0, ProximityAdvisory: 1, TrafficAdvisory: 2, ResolutionAdvisory: 3 };
const LEVELS = Object.assign({}, LEVEL, { 0: 'None', 1: 'ProximityAdvisory', 2: 'TrafficAdvisory', 3: 'ResolutionAdvisory' });
const VIS = { Other: 1, ProximityAdvisory: 2, TrafficAdvisory: 4, ResolutionAdvisory: 8, All: 15 };

// One intruder: its level's name, distance (NM), screen angle (degrees from the nose), relative altitude (feet) and
// vertical speed (fpm); offScale as the layer last drew it; px overrides the projected position.
function intruder(level, nm, deg, ft, fpm, extra) {
  const e = extra || {};
  const r = e.offScale ? 400 : nm * 40, a = deg * Math.PI / 180;
  return {
    isOffScale: !!e.offScale, options: { drawOffScale: true },
    projectedPos: e.px || [500 + r * Math.sin(a), 500 - r * Math.cos(a)],
    intruder: {
      alertLevel: { get: () => LEVEL[level] }, isPredictionValid: e.valid !== false,
      relativePositionVec: [0, 0, ft * 0.3048], velocityVec: [0, 0, fpm * 0.00508],
      altitude: num(30000 + ft, U.FOOT), position: { distance: () => U.NMILE.convertTo(nm, U.GA_RADIAN) },
    },
  };
}

function withTrafficPane(icons, opts) {
  const o = Object.assign({ key: 'traffic-map', shown: true, vis: VIS.All, aboveFt: 2700, belowFt: 2700, relative: true, labels: true }, opts || {});
  const byLevel = { 0: new Map(), 1: new Map(), 2: new Map(), 3: new Map() };
  icons.forEach(i => byLevel[i.intruder.alertLevel.get()].set(i.intruder, i));
  const layer = { intruderIcons: byLevel, isVisible: () => o.shown };
  const modules = {
    traffic: { alertLevelVisibility: { get: () => o.vis }, isAltitudeRelative: { get: () => o.relative },
      altitudeRestrictionAbove: { get: () => num(o.aboveFt, U.FOOT) }, altitudeRestrictionBelow: { get: () => num(o.belowFt, U.FOOT) } },
    ownAirplaneProps: { position: { get: () => ({}) } },
    garminTraffic: { showIntruderLabel: { get: () => o.labels } },
  };
  const ctx = {
    getLayer: k => (k === 'traffic' ? layer : undefined), model: { getModule: k => modules[k] },
    projection: { project: (p, out) => { out[0] = 500; out[1] = 500; return out; }, isInProjectedBounds: p => p[0] >= 0 && p[0] <= 1000 && p[1] >= 0 && p[1] <= 1000 },
  };
  const entry = { key: o.key, view: { compiledMap: { context: ctx } } };
  const pane = { instance: { activeViewEntry: { get: () => entry } } };
  global.window.msfssdk = {
    UnitType: U, TcasAlertLevel: LEVELS, MapSystemKeys: { Traffic: 'traffic', OwnAirplaneProps: 'ownAirplaneProps' },
    MapSystemTrafficLayer: { DRAW_GROUPS: [
      { alertLevelVisFlag: VIS.Other, alertLevel: 0 }, { alertLevelVisFlag: VIS.ProximityAdvisory, alertLevel: 1 },
      { alertLevelVisFlag: VIS.TrafficAdvisory, alertLevel: 2 }, { alertLevelVisFlag: VIS.ResolutionAdvisory, alertLevel: 3 }] },
  };
  global.window.garminsdk = { GarminMapKeys: { Traffic: 'garminTraffic' }, MapTrafficIntruderIcon: { VERTICAL_SPEED_THRESHOLD: num(500, U.FPM) } };
  global.window.wtg3000common = {
    DisplayPaneIndex: { LeftPfd: 0, LeftMfd: 1, RightMfd: 2, RightPfd: 3 }, DisplayPaneViewKeys: { TrafficMap: 'traffic-map' },
    DisplayPanesUserSettings: { getDisplayPaneManager: () => ({ getSetting: () => ({ value: o.key }) }) },
  };
  const el = global.document.createElement('wtg3000-mfd');
  el.fsInstrument = { bus: {}, displayPaneContainerRef: { instance: { leftPaneRef: pane, rightPaneRef: pane } } };
  global.document.body.appendChild(el);
}

const TRAFFIC_PANE = '<div class="display-pane display-pane-left"><div class="display-pane-title-text">Traffic Map</div><div class="display-pane-content">' +
  '<div class="traffic-map"><div class="map-range-display"><div><span>6</span><span>NM</span></div></div>' +
  '<div class="map-indicator-group-top-left"><div class="map-orientation">HDG UP</div></div>' +
  '<div class="map-indicator-group-top-right"><div class="traffic-map-opmode">TCAS: TA/RA</div><div class="traffic-map-altmode">NORMAL</div></div></div></div></div>';

test('the Traffic Map lists the intruders its map draws, by its own filters (WT G3000 v2 source, 2026-12-12)', () => {
  const A = load(TRAFFIC_PANE);
  withTrafficPane([
    intruder('TrafficAdvisory', 3, 60, 500, -800),
    intruder('ResolutionAdvisory', 1.5, 0, -300, 1200),
    intruder('ProximityAdvisory', 4, -90, 1000, 0),
    intruder('None', 5, 180, -2000, 0),
    intruder('None', 2, 30, 4000, 0),                                    // above the NORMAL band: not drawn
    intruder('None', 9, 45, 0, 0, { offScale: true }),                    // beyond the range, not an advisory: not drawn
    intruder('TrafficAdvisory', 8, -120, 200, 0, { offScale: true }),     // an advisory beyond the range: drawn at the ring
    intruder('None', 4, 10, 0, 0, { valid: false }),                      // no position: not drawn
    intruder('None', 4, 10, 0, 0, { px: [1200, 500] }),                   // outside the pane: not seen
  ]);
  const r = JSON.parse(A.pane('left'));
  assert.deepStrictEqual(r.rows, ['Pane: Traffic Map', 'Orientation: HDG UP', 'TCAS: TA/RA', 'NORMAL', 'Range: 6 NM']);
  assert.strictEqual(r.traffic.shown, true);
  const got = r.traffic.intruders.map(i => [i.level, Math.round(i.nm * 10) / 10, Math.round(i.deg), i.alt, i.trend, i.offScale]);
  assert.deepStrictEqual(got, [
    ['None', 5, 180, -20, 0, false],
    ['ProximityAdvisory', 4, -90, 10, 0, false],
    ['TrafficAdvisory', 3, 60, 5, -1, false],
    ['TrafficAdvisory', 8, -120, 2, 0, true],
    ['ResolutionAdvisory', 1.5, 0, -3, 1, false],
  ]);
});

test('the Traffic Map leaves out the alert levels its mode hides, and an advisory shows outside the altitude band', () => {
  const A = load(TRAFFIC_PANE);
  withTrafficPane([intruder('None', 2, 0, 0, 0), intruder('TrafficAdvisory', 2, 0, 5000, 0)], { vis: VIS.All & ~VIS.Other });
  assert.deepStrictEqual(JSON.parse(A.pane('left')).traffic.intruders.map(i => i.level), ['TrafficAdvisory']);
});

test('the Traffic Map reports no traffic while its layer is hidden (TCAS standby), and none on another map', () => {
  let A = load(TRAFFIC_PANE);
  withTrafficPane([intruder('TrafficAdvisory', 2, 0, 0, 0)], { shown: false });
  assert.deepStrictEqual(JSON.parse(A.pane('left')).traffic, { shown: false, labels: true, relative: true, intruders: [] });
  A = load(TRAFFIC_PANE);
  withTrafficPane([intruder('TrafficAdvisory', 2, 0, 0, 0)], { key: 'connext-weather' });
  assert.strictEqual(JSON.parse(A.pane('left')).traffic, undefined);
});

test('the Electrical synoptic says whether external power is on line (measured 2026-12-29)', () => {
  const page = colour => '<div class="display-pane display-pane-left"><div class="display-pane-content"><svg><g id="Electrical">' +
    (colour ? '<circle id="EXT-PWR-GEN" stroke="' + colour + '"></circle>' : '') + '</g></svg></div></div>';
  const said = colour => JSON.parse(load(page(colour)).pane('left')).rows.filter(x => /^External power/.test(x));
  assert.deepStrictEqual(said('#00BF4A'), ['External power: online']);
  assert.deepStrictEqual(said('white'), ['External power: offline']);
  assert.deepStrictEqual(said(''), []);
});
