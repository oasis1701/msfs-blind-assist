'use strict';
const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('fs');
const path = require('path');
const { load } = require('./run');

const IDS = ['PANEL_WEATHER_REWORKED', 'PANEL_CAMERA', 'PANEL_ATC', 'PANEL_SETTINGS', 'PANEL_CONTROLS'];
// The sim's own toolbar buttons. Every other button is an add-on's, and a fixture names none.
const SIM_IDS = IDS.concat(['PANEL_EFB', 'PANEL_ACTIVE_PAUSE']);
const AGENT = 'coherent-sim-toolbar-agent.js';

function line(document, id) {
  return [].find.call(document.querySelectorAll('[resource-path$="/settingline.uxml"]'), l => l.manipulator && l.manipulator.m_id === id);
}

test('the toolbar fixture holds the five panel buttons by ID', () => {
  const { document } = load('toolbar', AGENT);
  const ids = [].map.call(document.querySelectorAll('[name=IconButton_ToolBar]'), b => b.manipulator.getData().panelData.id);
  for (const id of IDS) assert.ok(ids.indexOf(id) >= 0, id);
  assert.equal(document.querySelector('ui-panel').m_panelInfos.panelID, 'PANEL_TOOLBAR_REWORKED');
});

test('the toolbar fixture names no add-on panel', () => {
  const { document } = load('toolbar', AGENT);
  const others = [].map.call(document.querySelectorAll('[name=IconButton_ToolBar]'), b => b.manipulator.getData())
    .filter(d => SIM_IDS.indexOf(d.panelData.id) < 0);
  assert.ok(others.length > 0);
  others.forEach((d, i) => {
    assert.equal(d.panelData.id, 'PANEL_ADDON_' + (i + 1));
    assert.equal(d.panelData.name, 'Add-on Panel ' + (i + 1));
    assert.equal(d.buttonData.icon, 'ICON_ADDON_' + (i + 1));
  });
});

test('the custom-toolbar fixture names no add-on panel', () => {
  const { document } = load('custom-toolbar', AGENT);
  // One row per toolbar button but the toolbar's own and this panel's. A row of the sim's carries a
  // translation key as m_id; an add-on's row carries its name there and as its shown text.
  const expected = [['TT:GAME.PANEL_NAME_CONTROLS', 'Basic controls'], ['TT:GAME.PANEL_NAME_WEATHER', 'Weather'], ['TT:GENERIC.EFB', 'EFB'],
    ['TT:GAME.PANEL_NAME_CAMERA', 'Camera'], ['TT:GAME.PANEL_NAME_COMMUNICATION', 'Communication'],
    ['TT:INPUT.KEY_ACTIVE_PAUSE_TOGGLE', 'TOGGLE ACTIVE PAUSE']];
  for (let n = 1; n <= 5; n++) expected.push(['Add-on Panel ' + n, 'Add-on Panel ' + n]);
  const rows = [].map.call(document.querySelectorAll('[resource-path$="/settingline.uxml"]'),
    r => [r.manipulator.m_id, [].map.call(r.querySelectorAll('.marquee__content'), s => s.textContent.trim()).join(' | ')]);
  assert.deepEqual(rows, expected);
  // The panel's own data lists every toolbar button, with the toolbar itself.
  const others = document.querySelector('[name=Panel_Settings]').manipulator.m_toolbarPanelData
    .filter(d => SIM_IDS.concat('PANEL_TOOLBAR_REWORKED').indexOf(d.panelData.id) < 0);
  assert.equal(others.length, 5);
  others.forEach((d, i) => {
    assert.deepEqual([d.panelData.id, d.buttonData.id], ['PANEL_ADDON_' + (i + 1), 'PANEL_ADDON_' + (i + 1)]);
    assert.equal(d.panelData.name, 'Add-on Panel ' + (i + 1));
    assert.equal(d.buttonData.icon, 'ICON_ADDON_' + (i + 1));
  });
});

// An allow list: the fixture holds these names and no other, so the test names no real hardware.
test('the basic-controls fixture names only neutral devices, presets and aircraft', () => {
  const { document } = load('basic-controls', AGENT);
  const parts = name => [].filter.call(document.querySelectorAll('[resource-path$="/' + name + '.uxml"]'), p => p.getAttribute('data-vis') === '1');
  const DEVICES = ['Mouse', 'Keyboard', 'Sample Pedals', 'Sample Throttle', 'Sample Stick'];
  const devices = parts('controls_device');
  assert.deepEqual(devices.map(d => d.manipulator.device.displayName), DEVICES);
  assert.deepEqual(devices.map(d => d.manipulator.device.rawName), DEVICES);
  assert.deepEqual(devices.map(d => d.querySelector('[name=TextButton_Medium_Device_1] .marquee__content').textContent.trim()), DEVICES);
  assert.deepEqual(devices.map(d => d.querySelector('[name=IconButton_Squared_Settings] [name=AltText]').textContent.trim()),
    DEVICES.map(n => 'Action Settings, ' + n));
  const FILE = /^(|inputprofile_100[1-3]|keyboard_20(20|24)_(transversal|planes)\.xml)$/;
  const PRESETS = ['TT:GENERIC.NONE', 'Keyboard Default', 'Keyboard 2024 Transversal', 'Keyboard 2020 Transversal',
    'Keyboard Airplanes Default', 'Custom Preset 1', 'Keyboard 2024 Planes', 'Keyboard 2020 Planes'];
  const lines = parts('controls_preset');
  assert.equal(lines.length, 3);
  for (const line of lines) {
    for (const d of line.manipulator.data) {
      assert.ok(FILE.test(d.fileName), d.fileName);
      assert.ok(PRESETS.indexOf(d.displayName) >= 0, d.displayName);
    }
    for (const n of line.querySelector('[resource-path$="/switchblocklight.uxml"]').manipulator.datas) assert.ok(PRESETS.indexOf(n) >= 0, n);
  }
  assert.equal(lines[2].querySelector('[name=Title]').textContent.trim(), 'Specific Sample Aircraft controls (0)');
  const raw = fs.readFileSync(path.join(__dirname, 'fixtures', 'basic-controls.html'), 'utf8');
  assert.ok(!/inputprofile_\d{5,}/.test(raw));
});

for (const f of ['weather', 'weather-live', 'camera', 'communication', 'custom-toolbar']) test(f + ' carries framework state', () => {
  const { document } = load(f, AGENT);
  assert.ok(document.querySelectorAll('ui-resource-element[data-vis="1"]').length > 0);
});

test('each panel fixture is its own panel page', () => {
  const pages = { weather: 'PANEL_WEATHER_REWORKED', 'weather-dropdown-open': 'PANEL_WEATHER_REWORKED',
    'weather-live': 'PANEL_WEATHER_REWORKED', camera: 'PANEL_CAMERA',
    'camera-accordion-open': 'PANEL_CAMERA', 'camera-accordion-scrolled': 'PANEL_CAMERA', communication: 'PANEL_ATC',
    'custom-toolbar': 'PANEL_SETTINGS', 'basic-controls': 'PANEL_CONTROLS' };
  for (const f of Object.keys(pages)) {
    assert.equal(load(f, AGENT).document.querySelector('ui-panel').m_panelInfos.panelID, pages[f], f);
  }
});

test('the weather-live fixture shows the Live tab: its three status rows, each with one of its two icons', () => {
  const { document } = load('weather-live', AGENT);
  const shown = el => el.getAttribute('data-vis') === '1';
  assert.ok(shown(document.querySelector('[resource-path$="/panel_weather_live.uxml"]')));
  assert.ok(!shown(document.querySelector('[resource-path$="/panel_weather_custom.uxml"]')));
  assert.ok(document.querySelector('[name=TextButton_Small_Live]').visualFlags.selected);
  const rows = [].map.call(document.querySelectorAll('[resource-path$="/flight_conditions_live_listitem.uxml"]'), r =>
    [r.getAttribute('name'), r.querySelector('[name=Title]').textContent.trim(),
      shown(r.querySelector('[name=Completion] [name=On]')), shown(r.querySelector('[name=Completion] [name=Off]'))]);
  assert.deepEqual(rows, [
    ['Flight_Conditions_Live_Listitem_Traffic', 'Traffic of the past 24 hrs', false, true],
    ['Flight_Conditions_Live_Listitem_Weather', 'Weather of the past 24 hrs', true, false],
    ['Flight_Conditions_Live_Listitem_Players', 'Live players', false, true]]);
  // The 24h history, with its switch, its bar and its pointer, is shown too.
  const history = document.querySelector('[resource-path$="/flight_conditions_history.uxml"]');
  assert.ok(shown(history));
  for (const sel of ['[resource-path$="/toggleelement.uxml"]', '[resource-path$="/flight_conditions_history_timeline.uxml"]',
    '[resource-path$="/gauge_pointer.uxml"]']) assert.ok(shown(history.querySelector(sel)), sel);
});

test('no weather fixture names a saved preset by its own name', () => {
  for (const f of ['weather', 'weather-dropdown-open', 'weather-live']) {
    const dd = load(f, AGENT).document.querySelector('[resource-path$="/flight_conditions_weather.uxml"] [resource-path$="/dropdown.uxml"]');
    const titles = dd.manipulator.m_virtualFetcher.m_arrayData.map(c => c.payload.title);
    const saved = titles.filter(t => t.indexOf('TT:') !== 0);
    assert.ok(saved.length > 0, f);
    saved.forEach((t, i) => assert.equal(t, 'Weather Preset ' + (i + 1), f));
  }
});

test('a weather switch keeps its state', () => {
  const t = load('weather', AGENT).document.querySelector('[resource-path$="toggleelement.uxml"]');
  assert.equal(typeof t.manipulator.isToggled, 'boolean');
  assert.equal(typeof t.visualFlags, 'object');
  assert.ok(t.traits.clickable);
});

test('a text-marquee reads no text itself, as in the sim; its span does', () => {
  const { document } = load('camera', AGENT);
  const marquee = line(document, 'TT:GAME.PANEL_CAMERA_ZOOM_LEVEL').querySelector('text-marquee[name=Text]');
  assert.equal(marquee.textContent, undefined);
  assert.equal(marquee.innerHTML, undefined);
  assert.equal(marquee.querySelector('.marquee__content').textContent, 'Zoom level');
});

test('a number box keeps its options, a slider its range and step', () => {
  const zoom = line(load('camera', AGENT).document, 'TT:GAME.PANEL_CAMERA_ZOOM_LEVEL');
  const options = zoom.querySelector('ui-input').m_options;
  assert.deepEqual([options.type, options.min, options.max, options.step], ['number', 0, 100, 1]);
  assert.equal(zoom.querySelector('input').value, '50');
  const data = zoom.querySelector('[resource-path$="/sliderblock.uxml"]').manipulator.m_sliderData;
  assert.deepEqual([data.value, data.rangeMin, data.rangeMax, data.nValueStep], [50, 0, 100, 1]);
  const calculator = zoom.querySelector('[resource-path$="/sliderelement.uxml"]').manipulator.calculator;
  assert.deepEqual([calculator.MinValue, calculator.MaxValue, calculator.Step], [0, 100, 1]);
});

test('a virtual list keeps the rows it holds, which can be more than its DOM rows', () => {
  const closed = load('camera', AGENT).document.querySelector('virtual-list-v2');
  assert.equal(closed.getTotalDataSize(), 4);
  assert.equal(closed.querySelectorAll('[data-virtual-list-index]').length, 4);
  const open = load('camera-accordion-open', AGENT).document.querySelector('virtual-list-v2');
  assert.equal(open.getTotalDataSize(), 24);
  const rows = [].map.call(open.querySelectorAll('[data-virtual-list-index]'), r => Number(r.getAttribute('data-virtual-list-index')));
  assert.deepEqual(rows, [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11]);
});

test('a scroll of a virtual list is recorded and moves no row', () => {
  const { window, document } = load('camera-accordion-open', AGENT);
  const list = document.querySelector('virtual-list-v2');
  list.scrollToIndex(23);
  assert.deepEqual(window.__presses, ['scrollToIndex:23']);
  assert.equal(list.querySelectorAll('[data-virtual-list-index]').length, 12);
});

test('the scrolled fixture holds the end of the list, and the panel data every row', () => {
  const { document } = load('camera-accordion-scrolled', AGENT);
  const list = document.querySelector('virtual-list-v2');
  assert.equal(list.getTotalDataSize(), 24);
  const rows = [].map.call(list.querySelectorAll('[data-virtual-list-index]'), r => Number(r.getAttribute('data-virtual-list-index')));
  assert.deepEqual(rows, [15, 16, 17, 18, 19, 20, 21, 22, 23]);
  const titles = [].map.call(list.querySelectorAll('[data-virtual-list-index] [name=Title]'), t => t.textContent.trim());
  assert.deepEqual(titles.slice(-3), ['Cabin Seat (Right Aft)', 'Quickview', 'Smartcam targets']);
  const held = document.querySelector('[name=Panel_Camera]').manipulator.m_visibleQuickCamsData;
  assert.equal(held.length, 24);
  assert.equal(held[2].data.value.descriptionType, 'MCDU (Captain)');
});

test('the open accordion fixture differs from the closed one by that accordion', () => {
  const wrapped = f => [].map.call(load(f, AGENT).document.querySelectorAll('[resource-path$="/accordion_empty.uxml"]'), a => a.manipulator.isWrapped);
  assert.deepEqual(wrapped('camera'), [true, true, true, true]);
  assert.deepEqual(wrapped('camera-accordion-open'), [true, false]);
});

test('a dropdown keeps its choices while closed, and its list shows only when open', () => {
  const dropdown = f => [].find.call(load(f, AGENT).document.querySelectorAll('[resource-path$="/dropdown.uxml"]'), d => d.getAttribute('title') === 'TT:WEATHER.AMGL');
  const closed = dropdown('weather');
  const choices = closed.manipulator.m_virtualFetcher.m_arrayData.map(c => c.payload.title + (c.payload.selected ? '*' : ''));
  assert.deepEqual(choices, ['TT:MENU.WEATHER_PRESETS_AMSL', 'TT:MENU.WEATHER_PRESETS_AMGL*']);
  assert.equal(closed.manipulator.m_currentItemIdx, 1);
  assert.equal(closed.querySelector('[name=List]').getAttribute('data-vis'), null);
  assert.equal(dropdown('weather-dropdown-open').querySelector('[name=List]').getAttribute('data-vis'), '1');
});
