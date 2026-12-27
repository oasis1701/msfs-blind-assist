'use strict';
// The speed readers (Shift+1 to Shift+6): the MFD agent's speeds() (V-speed settings and the weight unit) and the
// PFD agent's speedBands() (the airspeed tape's colour bands). Each runs the real agent in a bare node:vm context
// holding only the objects it touches, shaped as WT G3000 1.2.4 builds them (MFD.js, PFD.js, garminsdk.js,
// wtg3000common.js; read 2026-12-11) and as the live page showed them on 2026-12-11.
const { test } = require('node:test');
const assert = require('node:assert');
const fs = require('fs');
const path = require('path');
const vm = require('vm');

const RES = path.join(__dirname, '..', '..', 'MSFSBlindAssist', 'Resources');
const MFD = fs.readFileSync(path.join(RES, 'coherent-c680-mfd-agent.js'), 'utf8');
const PFD = fs.readFileSync(path.join(RES, 'coherent-c680-cas-agent.js'), 'utf8');

function run(agent, element, inst, extra) {
  const ctx = {};
  ctx.window = ctx;
  ctx.SimVar = { GetSimVarValue: () => 0 };
  ctx.document = { querySelector: sel => (sel === element ? (inst ? { fsInstrument: inst } : null) : null), querySelectorAll: () => [] };
  Object.assign(ctx, extra || {});
  vm.createContext(ctx);
  assert.strictEqual(vm.runInContext(agent, ctx), 'MSFSBA_DISP_INSTALLED');
  return ctx;
}

// A VSpeedUserSettingManager: vSpeedGroups (a Map by type) and its settings by name.
function vSpeedManager(groups, values) {
  const settings = {};
  const map = new Map();
  for (const [type, defs] of Object.entries(groups)) {
    map.set(type, { type, vSpeedDefinitions: defs.map(([name, label, def]) => {
      settings['vSpeedDefaultValue_' + name] = def;
      settings['vSpeedUserValue_' + name] = -1;
      settings['vSpeedFmsValue_' + name] = -1;
      return { name, label, defaultValue: def };
    }) });
  }
  Object.assign(settings, values || {});
  return { vSpeedGroups: map, tryGetSetting: n => (n in settings ? { value: settings[n] } : null) };
}

const GROUPS = {
  Takeoff: [['1', 'V1', 110], ['r', 'Vr', 113], ['2', 'V2', 121], ['fto', 'Vfto', 185]],
  Landing: [['app', 'Vapp', 117], ['ref', 'Vref', 110]],
};

function garmin(unit) {
  return { garminsdk: { UnitsUserSettings: { getManager: () => ({ getSetting: n => (n === 'unitsWeight' ? { value: unit } : null) }) } } };
}

test('speeds() gives each group\'s speeds with default, user and FMS values, and the weight unit', () => {
  const inst = { bus: {}, vSpeedSettingManager: vSpeedManager(GROUPS, { vSpeedFmsValue_ref: 104, vSpeedFmsValue_app: 111, vSpeedUserValue_1: 98 }) };
  const r = JSON.parse(run(MFD, 'wtg3000-mfd', inst, garmin('kilograms')).__MSFSBA_C680_EIS.speeds());
  assert.strictEqual(r.ok, true);
  assert.strictEqual(r.unit, 'kilograms');
  assert.deepStrictEqual(r.groups.map(g => g.type), ['Takeoff', 'Landing']);
  assert.deepStrictEqual(r.groups[1].speeds, [
    { name: 'app', label: 'Vapp', def: 117, user: -1, fms: 111 },
    { name: 'ref', label: 'Vref', def: 110, user: -1, fms: 104 },
  ]);
  assert.strictEqual(r.groups[0].speeds[0].user, 98);
});

test('speeds() gives the Flap Speeds page\'s settings as they stand, without the gear\'s', () => {
  // The FMS speed settings as read live on MSFS 2024 (2026-12-26), flaps 2 changed by the pilot.
  const defs = [['flaps', 'Flaps 1'], ['gear', 'Gear'], ['flaps', 'Flaps 2'], ['flaps', 'Flaps Full']].map(([type, name]) => ({ type, name }));
  const values = [190, 190, 150, 120];
  const inst = { bus: {}, vSpeedSettingManager: vSpeedManager(GROUPS),
    fmsSpeedsSettingManager: { configurationSpeedDefinitions: defs, tryGetSetting: n => ({ value: values[+n.split('_')[1]] }) } };
  const r = JSON.parse(run(MFD, 'wtg3000-mfd', inst).__MSFSBA_C680_EIS.speeds());
  assert.deepStrictEqual(r.flaps, [{ name: 'Flaps 1', value: 190 }, { name: 'Flaps 2', value: 150 }, { name: 'Flaps Full', value: 120 }]);
});

test('speeds() without the units manager leaves the unit empty and still reads the speeds', () => {
  const inst = { bus: {}, vSpeedSettingManager: vSpeedManager(GROUPS) };
  const r = JSON.parse(run(MFD, 'wtg3000-mfd', inst).__MSFSBA_C680_EIS.speeds());
  assert.strictEqual(r.ok, true);
  assert.strictEqual(r.unit, '');
  assert.strictEqual(r.groups.length, 2);
});

test('speeds() with no MFD instrument says so', () => {
  const r = JSON.parse(run(MFD, 'wtg3000-mfd', null).__MSFSBA_C680_EIS.speeds());
  assert.strictEqual(r.ok, false);
});

// The PFD: its instrument config's colour bands, and the instrument pane's AoA data provider.
function subject(v) { return { get: () => v, map: f => subject(f(v)), destroy() {} }; }
function aoaFactory(normAoa) {
  // WT SpeedConfig.resolveAoa: a value mapped from normAoaIasCoef through estimateIasFromNormAoa.
  return ctx => ({ value: ctx.normAoaIasCoef.map(c => (c === null ? NaN : ctx.estimateIasFromNormAoa(normAoa))), destroy() {} });
}
function iasFactory(ias) { return () => ({ value: ias }); }
const BANDS = [
  { color: 'Yellow', minimum: aoaFactory(0.9), maximum: aoaFactory(0.7) },
  { color: 'Red', minimum: iasFactory(40), maximum: aoaFactory(0.9) },
  { color: 'BarberPole', minimum: () => { throw new Error('needs machToIas'); }, maximum: iasFactory(999) },
];
function pfd(coef, onGround) {
  const aoa = {
    normAoaIasCoef: subject(coef),
    estimateIasFromNormAoa: n => Math.sqrt((coef === null ? NaN : coef) / n),
    isOnGround: subject(!!onGround), isDataFailed: subject(false),
  };
  return {
    instrumentConfig: { airspeedIndicator: { colorRangeDefinitions: BANDS } },
    displayPaneContainerRef: { instance: {
      leftPaneRef: { instance: { activeView: subject({ aoaDataProvider: aoa }) } },
      rightPaneRef: { instance: { activeView: subject({}) } },
    } },
  };
}

test('speedBands() resolves each band\'s ends as the PFD tape does', () => {
  const coef = 0.45 * 150 * 150;   // normAoa 0.45 at 150 knots
  const r = JSON.parse(run(PFD, 'wtg3000-pfd', pfd(coef)).__MSFSBA_C680_CAS.speedBands());
  assert.strictEqual(r.ok, true);
  assert.strictEqual(r.onGround, false);
  const by = Object.fromEntries(r.bands.map(b => [b.color, b]));
  assert.ok(Math.abs(by.Yellow.max - Math.sqrt(coef / 0.7)) < 1e-9);
  assert.ok(Math.abs(by.Red.max - Math.sqrt(coef / 0.9)) < 1e-9);
  assert.strictEqual(by.Red.min, 40);
  assert.strictEqual(by.BarberPole.min, null);   // a type this context cannot resolve reads null
});

test('speedBands() on the ground: no coefficient, AoA ends null', () => {
  const r = JSON.parse(run(PFD, 'wtg3000-pfd', pfd(null, true)).__MSFSBA_C680_CAS.speedBands());
  assert.strictEqual(r.ok, true);
  assert.strictEqual(r.coef, null);
  assert.strictEqual(r.onGround, true);
  assert.strictEqual(r.bands.find(b => b.color === 'Yellow').max, null);
});

test('speedBands() with no PFD instrument says so', () => {
  const r = JSON.parse(run(PFD, 'wtg3000-pfd', null).__MSFSBA_C680_CAS.speedBands());
  assert.strictEqual(r.ok, false);
});
