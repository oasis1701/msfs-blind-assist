'use strict';
// The MFD agent's FMA read (coherent-c680-mfd-agent.js, fma()): mode NAMES come from the page's own
// enums, never from a copy of their numbers. Runs the real agent in a bare node:vm context holding
// only what fma() touches: the wtg3000-mfd element, the WT namespaces and the bus cache.
const { test } = require('node:test');
const assert = require('node:assert');
const fs = require('fs');
const path = require('path');
const vm = require('vm');

const AGENT = fs.readFileSync(path.join(__dirname, '..', '..', 'MSFSBlindAssist', 'Resources', 'coherent-c680-mfd-agent.js'), 'utf8');

// A TypeScript numeric enum as the page carries it: Enum.NAME === n and Enum[n] === "NAME".
function tsEnum(names, start) {
  const e = {};
  names.forEach((n, i) => { e[e[n] = i + (start || 0)] = n; });
  return e;
}

function page({ fma, cache, spaces, noMfd }) {
  const ctx = {};
  ctx.window = ctx;
  ctx.SimVar = { GetSimVarValue: () => 0 };
  const el = noMfd ? null : { fsInstrument: { bus: { _eventCache: new Map(Object.entries(cache || {}).map(([k, v]) => [k, { data: v, synced: true }])) },
    autopilot: fma === undefined ? undefined : { fmaData: { get: () => fma } } } };
  ctx.document = { querySelector: sel => (sel === 'wtg3000-mfd' ? el : null), querySelectorAll: () => [] };
  Object.assign(ctx, spaces || {});
  vm.createContext(ctx);
  assert.strictEqual(vm.runInContext(AGENT, ctx), 'MSFSBA_DISP_INSTALLED');
  return ctx;
}

// Numbered differently from WT 1.2.3 on purpose: the agent must name each mode from this map.
const SPACES = {
  msfssdk: {
    APLateralModes: tsEnum(['NONE', 'LOC', 'GPSS', 'HEADING', 'ROLL'], 0),
    APVerticalModes: tsEnum(['NONE', 'ALT', 'PATH', 'GS', 'CAP', 'VS'], 0),
    APAltitudeModes: tsEnum(['NONE', 'ALTV', 'ALTS'], 0),
    VNavPathMode: tsEnum(['None', 'PathArmed', 'PathActive'], 0),
  },
  garminsdk: { FmaVNavState: tsEnum(['OFF', 'ARMED', 'ACTIVE'], 0) },
};
const FMA = { lateralActive: 2, lateralArmed: 1, verticalActive: 2, verticalArmed: 0, verticalApproachArmed: 3,
  verticalAltitudeArmed: 1, altitideCaptureArmed: true, altitideCaptureValue: 5000, lateralModeFailed: false, vnavState: 2 };

function rows(ctx) {
  const r = JSON.parse(ctx.__MSFSBA_DISP.scrape());
  assert.strictEqual(r.ok, true);
  return Object.fromEntries(r.rows.map(s => [s.slice(0, s.indexOf('=')), s.slice(s.indexOf('=') + 1)]));
}

test('the poll reads the FMA, each mode named by the page\'s own enum', () => {
  const r = rows(page({ fma: FMA, spaces: SPACES, cache: { vnav_path_mode: 2,
    g3000_at_fma_data: { status: 'On', armedMode: '', activeMode: 'SPD', isActiveModeFail: false } } }));
  assert.strictEqual(r.state, 'ok');
  assert.deepStrictEqual([r.lateralActive, r.lateralArmed, r.verticalActive, r.verticalApproachArmed, r.verticalAltitudeArmed, r.vnavState, r.vnavPathMode],
    ['GPSS', 'LOC', 'PATH', 'GS', 'ALTV', 'ACTIVE', 'PathActive']);
  assert.strictEqual(r.altitudeCaptureArmed, '1');
  assert.deepStrictEqual([r.atStatus, r.atActive, r.atArmed], ['On', 'SPD', '']);
});

test('a number the enum does not name comes back as #n (the vendor\'s CWS directors)', () => {
  const r = rows(page({ fma: { ...FMA, lateralActive: 899, verticalActive: 898 }, spaces: SPACES }));
  assert.deepStrictEqual([r.lateralActive, r.verticalActive], ['#899', '#898']);
});

test('cws_active never published reads off; published true reads on', () => {
  assert.strictEqual(rows(page({ fma: FMA, spaces: SPACES })).cws, '0');
  assert.strictEqual(rows(page({ fma: FMA, spaces: SPACES, cache: { cws_active: true } })).cws, '1');
});

test('no autothrottle data on the bus says so instead of inventing modes', () => {
  assert.strictEqual(rows(page({ fma: FMA, spaces: SPACES })).atStatus, 'unavailable');
});

test('a page without the FMA path or the enums is unavailable, with the reason, and never throws', () => {
  assert.deepStrictEqual([rows(page({ noMfd: true, spaces: SPACES })).state, rows(page({ noMfd: true, spaces: SPACES })).why], ['unavailable', 'no wtg3000-mfd']);
  assert.strictEqual(rows(page({ fma: undefined, spaces: SPACES })).why, 'no autopilot');
  assert.strictEqual(rows(page({ fma: FMA, spaces: {} })).state, 'unavailable');
});

test('each install has its own session, so a re-install reads as a reconnect', () => {
  const a = rows(page({ fma: FMA, spaces: SPACES })).session, b = rows(page({ fma: FMA, spaces: SPACES })).session;
  assert.ok(a && b);
  assert.notStrictEqual(a, b);
});
