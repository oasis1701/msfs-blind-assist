'use strict';
// The PFD CAS agent (coherent-c680-cas-agent.js): every message from the PFD's own CAS system (msfssdk CasSystem,
// read 2026-12-11), never only the 12 lines on screen; each keyed by its alert; inhibited ones reported hidden with
// the inhibit states hiding them ([C680-51]). The CAS system here has the fields the agent reads, in msfssdk's shapes.
const { test } = require('node:test');
const assert = require('node:assert');
const fs = require('fs');
const path = require('path');
const { JSDOM } = require('jsdom');

const AGENT = fs.readFileSync(path.join(__dirname, '..', '..', 'MSFSBlindAssist', 'Resources', 'coherent-c680-cas-agent.js'), 'utf8');

// msfssdk's AnnunciationType, as the page carries it: reverse-mapped.
const AnnunciationType = { Warning: 0, Caution: 1, Advisory: 2, SafeOp: 3, 0: 'Warning', 1: 'Caution', 2: 'Advisory', 3: 'SafeOp' };

function rows(html, casSystem) {
  const dom = new JSDOM('<!DOCTYPE html><html><body><wtg3000-pfd></wtg3000-pfd>' + (html || '') + '</body></html>');
  const { window } = dom;
  window.msfssdk = { AnnunciationType };
  if (casSystem) window.document.querySelector('wtg3000-pfd').fsInstrument = { casSystem };
  window.Element.prototype.getBoundingClientRect = function () {
    const hidden = this.style.display === 'none';
    return { left: 0, top: 0, right: hidden ? 0 : 10, bottom: hidden ? 0 : 10, width: hidden ? 0 : 10, height: hidden ? 0 : 10 };
  };
  global.window = window; global.document = window.document;
  assert.strictEqual(window.eval(AGENT), 'MSFSBA_DISP_INSTALLED');
  const r = JSON.parse(window.__MSFSBA_DISP.scrape());
  assert.strictEqual(r.ok, true, r.error);
  return r.rows;
}

function msg(uuid, priority, message, extra) { return Object.assign({ uuid, priority, message, acknowledged: true }, extra); }

function system(shown, all, inhibits, registered) {
  const allMessages = new Map([[0, new Map()], [1, new Map()], [2, new Map()], [3, new Map()]]);
  for (const m of all) allMessages.get(m.priority).set(m.uuid, m);
  return {
    casActiveMessageSubject: { getArray: () => shown },
    allMessages,
    activeInhibitStates: new Set(inhibits),
    registeredAlerts: new Map(Object.entries(registered || {}).map(([u, by]) => [u, { uuid: u, inhibitedBy: by }])),
  };
}

test('every shown message is read, past the twelve the screen shows, keyed by alert, with its side', () => {
  const shown = [];
  for (let i = 1; i <= 14; i++) shown.push(msg('adv-' + i, 2, 'MESSAGE ' + i));
  shown.unshift(msg('ai-rate', 1, 'A/I RATE FAIL', { suffixes: ['L', 'R'], acknowledgedSuffixes: ['L'] }));
  const r = rows('', system(shown, shown, []));
  assert.strictEqual(r.length, 16);
  assert.strictEqual(r[0], 'caution|ai-rate|new|A/I RATE FAIL L-R');
  assert.strictEqual(r[14], 'advisory|adv-14|shown|MESSAGE 14');
  assert.strictEqual(r[15], 'source|system');
});

test('a message an inhibit hides is reported hidden, with the inhibit states that hide it', () => {
  const shown = [msg('fire', 0, 'ENGINE FIRE', { suffixes: ['L'], acknowledged: false, acknowledgedSuffixes: [] })];
  const hidden = msg('ps-heat', 1, 'P/S HEAT ON', { inhibited: true });
  const suppressed = msg('gone', 1, 'SUPPRESSED', { inhibited: true, suppressed: true });
  const r = rows('', system(shown, shown.concat([hidden, suppressed]), ['takeoff-op-inhibit'],
    { 'ps-heat': ['landing-op-inhibit', 'takeoff-op-inhibit'] }));
  assert.deepStrictEqual(r, [
    'warning|fire|new|ENGINE FIRE L',
    'caution|ps-heat|hidden:takeoff-op-inhibit|P/S HEAT ON',
    'inhibit|takeoff-op-inhibit',
    'source|system',
  ]);
});

test('without the CAS system the screen rows are read, keyed by their text', () => {
  const html = '<div class="full-cas-display-2-list">' +
    '<div class="cas-display-2-msg cas-display-2-msg-visible cas-display-2-msg-caution cas-display-2-msg-new">FUEL IMBALANCE</div>' +
    '<div class="cas-display-2-msg cas-display-2-msg-visible cas-display-2-msg-advisory">NO TAKEOFF</div>' +
    '<div class="cas-display-2-msg" style="display: none;"></div></div>';
  assert.deepStrictEqual(rows(html, null), ['caution|FUEL IMBALANCE|new|FUEL IMBALANCE', 'advisory|NO TAKEOFF|shown|NO TAKEOFF', 'source|screen']);
});

test('a CAS system on a page without AnnunciationType reads unavailable, never a list of wrong classes', () => {
  const dom = new JSDOM('<!DOCTYPE html><html><body><wtg3000-pfd></wtg3000-pfd></body></html>');
  const { window } = dom;
  const shown = [msg('fire', 0, 'ENGINE FIRE')];
  window.document.querySelector('wtg3000-pfd').fsInstrument = { casSystem: system(shown, shown, []) };
  global.window = window; global.document = window.document;
  assert.strictEqual(window.eval(AGENT), 'MSFSBA_DISP_INSTALLED');
  const r = JSON.parse(window.__MSFSBA_DISP.scrape());
  assert.strictEqual(r.rows[0], 'state=unavailable');
});
