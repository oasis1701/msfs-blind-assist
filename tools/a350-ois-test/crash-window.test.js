'use strict';
const { test } = require('node:test');
const assert = require('node:assert');
const fs = require('fs');
const path = require('path');
const { JSDOM } = require('jsdom');

// The aircraft's own crash window (ini-crash-report in the center upper unit's view), read by
// coherent-a350-crash-window.js: one expression that evaluates to the shown lines joined by "\n", or "".
const SCRIPT = fs.readFileSync(path.join(__dirname, '..', '..', 'MSFSBlindAssist', 'Resources', 'coherent-a350-crash-window.js'), 'utf8');
const FIXTURE = fs.readFileSync(path.join(__dirname, 'fixtures', 'du_crash_window_shown.html'), 'utf8');

function read(mutate, html) {
  const dom = new JSDOM(html || FIXTURE, { runScripts: 'outside-only' });
  if (mutate) mutate(dom.window.document);
  return dom.window.eval(SCRIPT);
}

const NINE = [
  'The WASM module has encountered a fatal error and stopped responding.',
  'If you are reporting this crash, include the manifest ID below with your report.',
  'Manifest ID',
  '1234567890',
  'Automatic reporting',
  'ENABLED',
  'This crash has been submitted automatically.',
  'Reporting guide',
  'forum.inibuilds.com/topic/25287-how-to-verify-and-report-wasm-crashes/'
];

// The guide block of the fixture is display:none, as captured (automatic reporting on). Counted from the fixture: the
// captured state reads 7 lines (the first 7 of NINE); the guide's two lines appear only in a constructed state.
const showGuide = d => { d.getElementById('guideBlock').style.display = 'block'; };

test('the crash window as captured reads its lines', () => {
  assert.deepEqual(read().split('\n'), NINE.slice(0, 7));
});

// A CONSTRUCTED state, never measured: the guide block shown (the aircraft shows it when automatic reporting is off).
test('a constructed state with the guide block shown reads the guide too', () => {
  assert.deepEqual(read(showGuide).split('\n'), NINE);
});

test('a window inside an ancestor with opacity 0 reads nothing', () => {
  assert.equal(read(d => d.getElementById('iniCrashFrame').style.opacity = '0'), '');
});

test('a window inside a hidden ancestor reads nothing', () => {
  assert.equal(read(d => d.getElementById('iniCrashFrame').style.visibility = 'hidden'), '');
});

test('a block that is not displayed is not read', () => {
  assert.ok(!read().includes('Reporting guide'), 'the guide block is display:none in the capture');
  const t = read(d => d.getElementById('manifestBlock').style.display = 'none');
  assert.ok(!t.includes('Manifest ID'));
  assert.ok(!t.includes('1234567890'));
  assert.ok(!t.includes('If you are reporting'));
  assert.ok(t.includes('ENABLED'));
});

test('a window that is not shown reads nothing', () => {
  assert.equal(read(d => { const w = d.getElementById('CrashWindow'); w.style.visibility = 'hidden'; w.style.opacity = '0'; }), '');
  assert.equal(read(d => d.getElementById('CrashWindow').remove()), '');
  assert.equal(read(d => d.getElementById('CrashWindow').style.display = 'none'), '');
  assert.equal(read(d => d.getElementById('CrashWindow').style.opacity = '0'), '');
  assert.equal(read(null, '<html><body><wasm-instrument></wasm-instrument></body></html>'), '');
});

test('the main message is one line', () => {
  const lines = read().split('\n');
  assert.equal(lines[0], 'The WASM module has encountered a fatal error and stopped responding.');
  assert.ok(!lines.some(l => l === 'a fatal error and stopped responding.'));
});

test('a window with a layout and no box is not shown', () => {
  // jsdom computes no layout; a real view does. When the root has a box, a window with none is not shown.
  const dom = new JSDOM(FIXTURE, { runScripts: 'outside-only' });
  const rect = (w, h) => ({ width: w, height: h, top: 0, left: 0, right: w, bottom: h });
  dom.window.Element.prototype.getBoundingClientRect = function () {
    return this.id === 'CrashWindow' ? rect(0, 0) : rect(100, 20);
  };
  assert.equal(dom.window.eval(SCRIPT), '');
});
