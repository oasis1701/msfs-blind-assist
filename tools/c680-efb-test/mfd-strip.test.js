'use strict';
// The MFD agent's engine strip (coherent-c680-mfd-agent.js, eis()): the FLAPS, APU and ELECTRICAL groups in
// the shapes the vendor's SovereignMfdPlugins.js (1.0.7) builds them, measured live 2026-12-05 on MSFS 2020.
// jsdom has no layout, so each element's rectangle is given here; an element under display:none or the
// vendor's "hidden" class has none, as on the page.
const { test } = require('node:test');
const assert = require('node:assert');
const fs = require('fs');
const path = require('path');
const { JSDOM } = require('jsdom');

const AGENT = fs.readFileSync(path.join(__dirname, '..', '..', 'MSFSBlindAssist', 'Resources', 'coherent-c680-mfd-agent.js'), 'utf8');

// The flaps scale as the vendor renders it: the gauge container is the needle's offsetParent; the needle sits
// at left 7 / top 0 and turns about its transform-origin 5px 8px; the SVG labels sit at their x/y attributes
// in an SVG drawn from the same corner (left 7). Label boxes are 12 px high, as wide as their text.
const LABELS = [['UP', 65, 11, 20], ['1', 60, 38, 7], ['2', 42, 60, 7], ['FULL', 0, 74, 27]];
function flaps({ needle, carrot, up, noLabelBoxes }) {
  return '<div class="flaps-section"><span class="eis-title-text">FLAPS</span><div class="flaps-gauge-container">' +
    '<div class="flaps-up' + (up ? ' ' : ' hidden ') + '">UP</div>' +
    '<div class="flaps-indicator-container' + (up ? ' hidden ' : ' ') + '"><svg><path d="M 15 51 a 42 42 0 0 0 34 -44"></path>' +
    LABELS.map(([t, x, y]) => '<text x="' + x + '" y="' + y + '" font-size="12">' + t + '</text>').join('') + '</svg>' +
    '<div class="flaps-needle" style="transform: rotate3d(0, 0, 1, ' + needle + 'deg);"><svg height="8px" width="47px"></svg></div>' +
    '<div class="flaps-cyan-carrot" style="transform: rotate3d(0, 0, 1, ' + carrot + 'deg);"><svg></svg></div>' +
    '</div></div></div>' + (noLabelBoxes ? '<i id="no-label-boxes"></i>' : '');
}

function apu({ on, rpm, egt }) {
  return '<div class="apu-section"><span class="eis-title-text"' + (on ? '' : ' style="display: none;"') + '>APU</span>' +
    '<div class="apu-gauge"><div class="apu-on"' + (on ? '' : ' style="display: none;"') + '>' +
    '<div class="apu-row"><div class="apu-label">RPM%</div><div>' + rpm + '</div></div>' +
    '<div class="apu-row"><div class="apu-label">EGT°C</div>' + egt + '</div></div>' +
    '<div class="apu-off"' + (on ? ' style="display: none;"' : '') + '>APU OFF</div></div></div>';
}

function electrical({ apuGen }) {
  const row = (l, a, b) => '<div>' + a + '</div><div class="electrical-label">' + l + '</div><div class="electrical-row-right-aligned">' + b + '</div>';
  return '<div class="electrical-section"><span class="eis-title-text">ELECTRICAL</span><div class="electrical-row">' +
    row('BATT V', 28, 28) + row('BATT A', 5, 5) + row('GEN V', 0, 0) + row('GEN A', 0, 0) +
    '<div class="electrical-apu-row"' + (apuGen ? '' : ' style="display: none;"') + '><span class="electrical-label">APU</span>' +
    '<span class="electrical-apu-value-label">120<span class="electrical-label">A</span></span>' +
    '<span class="electrical-apu-value-label">28<span class="electrical-label">V</span></span></div></div></div>';
}

function hidden(e) {
  for (let n = e; n && n.nodeType === 1; n = n.parentElement) {
    if (n.style && n.style.display === 'none') return true;
    if (n.classList && n.classList.contains('hidden')) return true;
  }
  return false;
}

// Run the real agent's strip read over `html` (the blocks inside .eis) and return its answer. `data` is the MFD
// plugin's eisDataProvider, reached through wtg3000-mfd → fsInstrument.pluginSystem.plugins as on the page.
function stripRows(html, data) {
  const dom = new JSDOM('<!DOCTYPE html><html><body>' + (data ? '<wtg3000-mfd></wtg3000-mfd>' : '') + '<div class="eis">' + html + '</div></body></html>');
  const { window } = dom;
  const doc = window.document;
  const noLabelBoxes = !!doc.getElementById('no-label-boxes');
  const rect = (l, t, w, h) => ({ left: l, top: t, right: l + w, bottom: t + h, width: w, height: h });
  window.Element.prototype.getBoundingClientRect = function () {
    if (hidden(this)) return rect(0, 0, 0, 0);
    if (this.tagName.toLowerCase() === 'text') {
      if (noLabelBoxes) return rect(0, 0, 0, 0);   // the attribute fallback
      const [, x, y, w] = LABELS.find(([t]) => t === this.textContent);
      return rect(7 + x, y - 10, w, 12);
    }
    if (this.classList.contains('flaps-gauge-container')) return rect(0, 0, 95, 95);
    if (this.tagName.toLowerCase() === 'svg' && this.parentElement.classList.contains('flaps-indicator-container')) return rect(7, 0, 80, 80);
    const x = this.getAttribute('data-x');
    return rect(x ? Number(x) : 0, 0, 10, 10);
  };
  if (data) doc.querySelector('wtg3000-mfd').fsInstrument = { pluginSystem: { plugins: [{}, { eisDataProvider: data }] } };
  for (const n of doc.querySelectorAll('.flaps-needle')) {
    Object.defineProperty(n, 'offsetParent', { get: () => n.closest('.flaps-gauge-container') });
    Object.defineProperty(n, 'offsetLeft', { get: () => 7 });
    Object.defineProperty(n, 'offsetTop', { get: () => 0 });
  }
  window.getComputedStyle = e => ({ visibility: 'visible', transformOrigin: e.classList.contains('flaps-needle') ? '5px 8px' : '' });
  global.window = window; global.document = doc; global.NodeFilter = window.NodeFilter;
  assert.strictEqual(window.eval(AGENT), 'MSFSBA_DISP_INSTALLED');
  const r = JSON.parse(window.__MSFSBA_C680_EIS.eis());
  assert.strictEqual(r.ok, true, r.error);
  return r;
}

// The strip's group rows by title.
function strip(html) {
  const r = stripRows(html);
  return Object.fromEntries(r.rows.map(s => [s.slice(0, s.indexOf(': ')), s.slice(s.indexOf(': ') + 2)]));
}

// Needle and carrot angles are the vendor's (updateFlaps / updateFlapsHandle): only the page's own transforms
// reach the agent; the labels' angles it measures from their boxes.
test('flaps at a detent read as that detent\'s label', () => {
  assert.strictEqual(strip(flaps({ needle: 0, carrot: -1 })).FLAPS, 'UP');
  assert.strictEqual(strip(flaps({ needle: 25.33, carrot: 25.33 })).FLAPS, '1');
  assert.strictEqual(strip(flaps({ needle: 51.66, carrot: 51.67 })).FLAPS, '2');
  assert.strictEqual(strip(flaps({ needle: 77, carrot: 78 })).FLAPS, 'FULL');
});

test('flaps travelling read between two labels, with the selected one', () => {
  assert.strictEqual(strip(flaps({ needle: 38, carrot: 51.67 })).FLAPS, 'between 1 and 2, selected 2');
  assert.strictEqual(strip(flaps({ needle: 12, carrot: -1 })).FLAPS, 'between UP and 1, selected UP');
  assert.strictEqual(strip(flaps({ needle: 25.33, carrot: 78 })).FLAPS, '1, selected FULL');
});

test('the airborne UP text replaces the scale', () => {
  assert.strictEqual(strip(flaps({ needle: 0, carrot: -1, up: true })).FLAPS, 'UP');
});

test('labels without a box are placed from their SVG x/y', () => {
  assert.strictEqual(strip(flaps({ needle: 51.66, carrot: 51.67, noLabelBoxes: true })).FLAPS, '2');
  assert.strictEqual(strip(flaps({ needle: 77, carrot: 78, noLabelBoxes: true })).FLAPS, 'FULL');
});

test('APU reads both rows, the EGT value being a bare text node', () => {
  assert.strictEqual(strip(apu({ on: true, rpm: 100, egt: 412 })).APU, 'RPM% 100, EGT°C 412');
});

test('ELECTRICAL reads the four rows, then the APU generator once, with no label rows of its own', () => {
  assert.strictEqual(strip(electrical({ apuGen: true })).ELECTRICAL,
    'BATT V left 28, right 28; BATT A left 5, right 5; GEN V left 0, right 0; GEN A left 0, right 0; APU 120 A, 28 V');
  assert.strictEqual(strip(electrical({ apuGen: false })).ELECTRICAL,
    'BATT V left 28, right 28; BATT A left 5, right 5; GEN V left 0, right 0; GEN A left 0, right 0');
});

// ---- The blocks without a title (C680-BUGS "Alt+E doesn't show everything", 2026-12-11), in the shapes the vendor's
// renderEis builds them (SovereignMfdPlugins.js 1.0.7, read 2026-12-11).
const subject = v => ({ get: () => v });

function arc(kind, value, { redline, needle, maxHidden, tgtHidden } = {}) {
  return '<div class="' + kind + '-gauge arc-gauge ' + (redline ? kind + '-gauge-redline arc-gauge-redline' : '') + '">' +
    '<div class="arc-gauge-rotate-arc ' + kind + '-gauge-tick n1-bug' + (maxHidden ? ' hidden' : '') + '"><svg></svg></div>' +
    '<div class="arc-gauge-rotate-arc ' + kind + '-gauge-tick n1-tla-bug' + (tgtHidden ? ' hidden' : '') + '"><svg></svg></div>' +
    '<div class="arc-gauge-rotate-arc"><svg class="arc-gauge-needle ' + (needle || '') + '"></svg></div>' +
    '<div class="arc-gauge-digital-readout">' + value + '</div></div>';
}

function engines({ tr1 = '', tr2 = '', mode1 = 'TO', colour1 = 'green', mode2 = 'TO', n1Left = {}, n1Right = {} } = {}) {
  return '<div class="engine-gauges"><div class="gauge-title">N1%</div>' +
    '<div class="thrust-reversers"><div class="left"><div class="">' + tr1 + '</div></div><div class="right"><div class="active">' + tr2 + '</div></div></div>' +
    '<div class="fadec-modes"><div class="fadec-mode fadec-mode-1 fadec-mode-' + colour1 + '"><div class="fadec-mode-main">' + mode1 + '</div></div>' +
    '<div class="fadec-mode fadec-mode-2 fadec-mode-white"><div class="fadec-mode-main">' + mode2 + '</div></div></div>' +
    '<div class="n1-container">' + arc('n1', n1Left.value || '92.0', n1Left) + arc('n1', n1Right.value || '92.1', n1Right) + '</div>' +
    '<div class="itt-container"><div class="gauge-title">ITT°C</div>' + arc('itt', 700, { maxHidden: true, tgtHidden: true }) + arc('itt', 702, { maxHidden: true, tgtHidden: true }) + '</div></div>';
}

const FADEC = { fadecData: subject({ fadec_target_n1_1: 92.44, fadec_max_n1_1: 95.1, fadec_target_n1_2: 92.4, fadec_max_n1_2: 95.1 }),
  surfacesData: subject({ elevator_trim_angle: 4.2, aileron_trim_pct: 1.5, rudder_trim_pct: -2 }) };

test('the engine gauges read N1 and ITT with their limit colours, the T/R boxes and the FADEC mode with its bugs', () => {
  const r = stripRows(engines({ tr1: 'T/R ARMED', tr2: 'T/R DEPLOY', n1Left: { value: '104.0', redline: true }, n1Right: { needle: 'caution', maxHidden: true } }), FADEC);
  assert.deepStrictEqual(r.rows.slice(0, 4), [
    'N1% 104.0 red, 92.1 amber',
    'ITT°C 700 702',
    'T/R: left T/R ARMED, right T/R DEPLOY',
    'FADEC: left TO green, target 92.4, max 95.1; right TO, target 92.4',
  ]);
  assert.deepStrictEqual(r.trim, { stab: 4.2, ail: 1.5, rud: -2 });
});

test('no T/R row while both reversers are stowed and unarmed; the FADEC row without the plugin has no bugs', () => {
  const r = stripRows(engines());
  assert.deepStrictEqual(r.rows, ['N1% 92.0 92.1', 'ITT°C 700 702', 'FADEC: left TO green; right TO']);
  assert.strictEqual(r.trim, null);
});

test('the secondary data say IGN and a limit colour beside their engine', () => {
  const html = '<div class="secondary-engine-data"><div class="sec-eng-data">' +
    '<div class="sec-eng-data-row"><div class="sec-eng-data-value sec-eng-data-value-1">30.2</div><div class="sec-eng-data-ignition sec-eng-data-ignition-1">IGN</div>' +
    '<div class="sec-eng-data-title">N2%</div><div class="sec-eng-data-ignition sec-eng-data-ignition-2 hidden">IGN</div><div class="sec-eng-data-value sec-eng-data-value-2">85.0</div></div>' +
    '<div class="sec-eng-data-row"><div class="sec-eng-data-value sec-eng-data-value-1 sovereign-eis-caution-text">−40</div><div class="sec-eng-data-title">OIL°C</div><div class="sec-eng-data-value sec-eng-data-value-2">60</div></div>' +
    '<div class="sec-eng-data-row"><div class="sec-eng-data-value sec-eng-data-value-1">700</div><div class="sec-eng-data-title">FUEL PPH</div><div class="sec-eng-data-value sec-eng-data-value-2">720</div></div>' +
    '</div></div>';
  assert.deepStrictEqual(stripRows(html).rows, ['N2% 30.2 IGN, 85.0', 'OIL°C -40 amber, 60', 'FUEL PPH 700 720']);
});

function spoilerPanels(up) {
  // Five panels a side: the outline is a path, each panel a rect with a class the vendor sets "" or "hidden".
  const xs = [2, 10, 18, 26, 34, 44, 52, 60, 68, 76];
  return '<div class="flightcontrols-section"><svg width="81" height="29" viewBox="0 0 81 29"><path d="M0 0"></path>' +
    xs.map((x, i) => '<rect x="' + x + '" y="17.6" width="6" height="6" fill="white" class="' + (up.includes(i) ? '' : 'hidden') + '"></rect>').join('') + '</svg></div>';
}

test('the spoiler panels read per side, by where each panel sits', () => {
  assert.deepStrictEqual(stripRows(spoilerPanels([])).rows, ['SPOILER PANELS: all down']);
  assert.deepStrictEqual(stripRows(spoilerPanels([1, 2, 3, 6, 7, 8])).rows, ['SPOILER PANELS: left 3 of 5 up, right 3 of 5 up']);
});

function gearBlock({ up, nose = 'DN', left = 'DN', right = 'DN' }) {
  const box = (t, x) => '<div class="gear-template gear-' + (t === 'DN' ? 'down' : t === 'UP' ? 'up' : 'transition') + '-normal' + (up ? ' hidden' : '') + '"' + (x ? ' data-x="' + x + '"' : '') + '>' + t + '</div>';
  // The boxes are given right leg first, to show the reader names the legs by where they sit.
  return '<div class="gear-section"><span class="eis-title-text">GEAR</span><div class="gear-gauge"><div class="gear-up' + (up ? ' ' : ' hidden') + '">UP</div>' +
    box(nose) + '<div class="main-gear">' + box(right, 40) + box(left, 10) + '</div></div></div>';
}

test('the gear names each leg and keeps one in transit', () => {
  assert.strictEqual(strip(gearBlock({})).GEAR, 'nose DN, left DN, right DN');
  assert.strictEqual(strip(gearBlock({ nose: '', left: 'UP', right: '' })).GEAR, 'nose in transit, left UP, right in transit');
  assert.strictEqual(strip(gearBlock({ up: true, nose: 'UP', left: 'UP', right: 'UP' })).GEAR, 'UP');
});

test('RAT, SAT and ΔISA, the cabin block and APU OFF are read', () => {
  const temps = '<div class="temperature-section"><div class="temp-row"><div>RAT°C</div><div>5</div></div>' +
    '<div class="temp-row"><div>SAT°C</div><div>−12</div></div><div class="temp-row"><div>ΔISA°C</div><div>3</div></div></div>';
  const cabin = '<div class="cabinalt-section"><div class="cabinalt-grid"><span class="cabinalt-grid-span">CABIN ALT</span>' +
    '<span class="cabin-alt-value cabinalt-align-right">8000</span><span class="data-label">FT</span>' +
    '<span class="cabinalt-align-right sovereign-eis-caution-text-only">——</span><span class="data-label">FPM</span>' +
    '<span class="delta-p-row">ΔP</span><span class="delta-p-value delta-p-row">8.8</span><span class="data-label delta-p-row">PSI</span>' +
    '<span class="cabinalt-grid-span">LDG ELEV</span><span class="alt-sel-value fms-set-value cabinalt-align-right">400</span><span class="data-label">FT</span>' +
    '<span class="cabinalt-grid-span" style="display: none;">HI ELEV</span></div></div>';
  assert.deepStrictEqual(stripRows(temps + cabin + apu({ on: false })).rows, [
    'RAT°C 5, SAT°C -12, ΔISA°C 3',
    'CABIN: CABIN ALT 8000 FT, —— amber FPM, ΔP 8.8 PSI, LDG ELEV 400 FMS FT',
    'APU OFF',
  ]);
});
