'use strict';
const test = require('node:test');
const assert = require('node:assert/strict');
const { load } = require('./run');

const IDS = ['PANEL_WEATHER_REWORKED', 'PANEL_CAMERA', 'PANEL_ATC', 'PANEL_SETTINGS', 'PANEL_CONTROLS'];
const AGENT = 'coherent-sim-toolbar-agent.js';

function button(document, id) {
  return [].filter.call(document.querySelectorAll('[name=IconButton_ToolBar]'),
    b => b.manipulator.getData().panelData.id === id)[0];
}

test('identify names the toolbar page', () => {
  const T = load('toolbar', AGENT).agent;
  assert.deepEqual(JSON.parse(T.identify()), { panelId: 'PANEL_TOOLBAR_REWORKED' });
});

test('identify on a page with no ui-panel gives an empty id', () => {
  const { document, agent: T } = load('toolbar', AGENT);
  document.body.innerHTML = '';
  assert.deepEqual(JSON.parse(T.identify()), { panelId: '' });
});

test('list gives the asked panels in the asked order', () => {
  const T = load('toolbar', AGENT).agent;
  const r = JSON.parse(T.list(IDS));
  assert.equal(r.ok, true);
  assert.deepEqual(r.panels.map(p => p.id), IDS);
  assert.deepEqual(r.panels.map(p => p.name), ['Weather', 'Camera', 'Communication', 'Custom Toolbar', 'Basic controls']);
  r.panels.forEach(p => assert.equal(p.state, 'Invisible'));
});

test('list leaves out an ID the toolbar has no button for', () => {
  const { document, agent: T } = load('toolbar', AGENT);
  const camera = button(document, 'PANEL_CAMERA');
  camera.parentNode.removeChild(camera);
  const r = JSON.parse(T.list(IDS));
  assert.equal(r.ok, true);
  assert.deepEqual(r.panels.map(p => p.id), ['PANEL_WEATHER_REWORKED', 'PANEL_ATC', 'PANEL_SETTINGS', 'PANEL_CONTROLS']);
});

test('the name is read from the page, whatever the language', () => {
  const { document, agent: T } = load('toolbar', AGENT);
  button(document, 'PANEL_WEATHER_REWORKED').querySelector('[name=Title]').textContent = 'Wetter';
  const r = JSON.parse(T.list(['PANEL_WEATHER_REWORKED']));
  assert.deepEqual(r.panels, [{ id: 'PANEL_WEATHER_REWORKED', name: 'Wetter', state: 'Invisible' }]);
});

test('toggle presses that ID once through _toggleVisible', () => {
  const { window, agent: T } = load('toolbar', AGENT);
  assert.deepEqual(JSON.parse(T.toggle('PANEL_CAMERA')), { ok: true, before: 'Invisible' });
  assert.deepEqual(window.__presses, ['toggle:PANEL_CAMERA']);
  assert.deepEqual(window.__focused, []);
});

test('toggle of an unknown ID presses nothing', () => {
  const { window, agent: T } = load('toolbar', AGENT);
  assert.deepEqual(JSON.parse(T.toggle('PANEL_NOT_THERE')), { ok: false, why: 'missing' });
  assert.deepEqual(window.__presses, []);
});
