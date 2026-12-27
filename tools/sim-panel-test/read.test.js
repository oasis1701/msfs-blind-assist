'use strict';
const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('fs');
const path = require('path');
const { load, scrape, lines } = require('./run');

const AGENT = 'coherent-sim-panel-agent.js';
const ATTR = 'data-sim-panel-idx';
const PANELS = ['custom-toolbar', 'communication', 'camera', 'camera-accordion-open', 'camera-accordion-scrolled', 'weather', 'weather-dropdown-open',
  'weather-live', 'basic-controls'];

// One scrape that keeps its page, so a test can find the element an item was stamped on.
function read(fixture, before) {
  const loaded = load(fixture, AGENT);
  if (before) before(loaded.document);
  const r = JSON.parse(loaded.agent.scrape());
  assert.equal(r.ok, true, r.error);
  const node = e => loaded.document.querySelector('[' + ATTR + '="' + e.idx + '"]');
  return Object.assign({ result: r, els: r.elements, node }, loaded);
}

function part(el) {
  const p = el.getAttribute('resource-path') || '';
  return p.slice(p.lastIndexOf('/') + 1).replace(/\.uxml$/, '');
}
function insidePart(el, name) {
  for (let n = el; n; n = n.parentElement) if (n.getAttribute && part(n) === name) return true;
  return false;
}
// Basic controls' assignment browser, left out by name (TBAR-17).
const BROWSER_PARTS = ['controls_content', 'controls_description', 'controls_details', 'controls_curves'];
// What the reader leaves out by name (TBAR-8, and TBAR-17 in Basic controls). Whole parts: the
// panel header, Weather's layer editor, Weather's Settings section, the Live tab's 24h history and
// Basic controls' assignment browser. Elements by their name attribute inside one part: the four
// buttons beside Weather's preset list, the 3D thermal line under the Settings section, and the
// settings button of a Basic controls device or preset line. And Basic controls' settings menus.
const LEFT_OUT_PARTS = ['panel_header', 'weather_tool', 'weather_clouds', 'weather_winds', 'weather_settings', 'flight_conditions_history']
  .concat(BROWSER_PARTS);
const PRESET_BUTTONS = ['IconButton_Squared_QuickSave', 'IconButton_Squared_Save', 'IconButton_Squared_Settings', 'IconButton_Squared_Trash'];
const LEFT_OUT_NAMED = { flight_conditions_weather: PRESET_BUTTONS, panel_weather_custom: ['Settingline_3DThermal'],
  controls_device: ['IconButton_Squared_Settings'], controls_preset: ['IconButton_Squared_Settings'] };
// The nearest part an element sits in (itself excluded), as the reader's A.ownerPart.
function ownerPart(el) {
  for (let n = el.parentElement; n; n = n.parentElement) if (n.getAttribute && part(n)) return n;
  return null;
}
// Inside a settings menu of Basic controls: a tooltip_buttons part that sits in a controls_settings
// part (TBAR-17). Communication's own tooltip_buttons is not one.
function inSettingsMenu(el) {
  for (let n = el; n; n = n.parentElement) {
    if (n.getAttribute && part(n) === 'tooltip_buttons') {
      for (let m = n.parentElement; m; m = m.parentElement) if (m.getAttribute && part(m) === 'controls_settings') return true;
    }
  }
  return false;
}
// A device's or a preset line's settings button (TBAR-17).
function isSettingsButton(el) {
  const o = el.getAttribute('name') === 'IconButton_Squared_Settings' && ownerPart(el);
  return !!o && (part(o) === 'controls_device' || part(o) === 'controls_preset');
}
function leftOut(el) {
  if (inSettingsMenu(el)) return true;
  for (let n = el; n && n.getAttribute; n = n.parentElement) {
    if (LEFT_OUT_PARTS.indexOf(part(n)) >= 0) return true;
    const owner = ownerPart(n);
    if (owner && (LEFT_OUT_NAMED[part(owner)] || []).indexOf(n.getAttribute('name')) >= 0) return true;
  }
  return false;
}
// Weather's Settings section is left out, and its controls still serve the tests of how any
// slider, dropdown or switch is read: renamed to a part the reader does not know, the section
// reads like one (TBAR-8). Pass it to read() as its "before".
function withSettings(document) {
  for (const s of document.querySelectorAll('[resource-path$="/weather_settings.uxml"]')) s.setAttribute('resource-path', 'x/unknown.uxml');
}
// Every text the page renders, outside what is left out by name: a text node whose element is rendered.
function renderedTexts(document, keepLeftOut) {
  const out = [];
  const walker = document.createTreeWalker(document.querySelector('ui-panel'), 4);
  for (let t = walker.nextNode(); t; t = walker.nextNode()) {
    const el = t.parentElement;
    const s = t.nodeValue.replace(/\s+/g, ' ').trim();
    if (s.length < 2 || !el || el.getAttribute('data-vis') !== '1') continue;
    if (!keepLeftOut && leftOut(el)) continue;
    out.push(s);
  }
  return out;
}
function carried(els, s) {
  return els.some(e => (e.text || '').indexOf(s) >= 0 || (e.value || '').indexOf(s) >= 0 ||
    (e.options || []).some(o => o.indexOf(s) >= 0));
}
function find(els, text) { return els.filter(e => e.text === text); }

test('weather: the common parts read as controls', () => {
  const L = lines(scrape('weather'));
  for (const name of ['Real time', 'Live Weather']) assert.ok(L.some(l => l.indexOf('/checkbox|' + name) === 0), name);
  assert.ok(L.indexOf('tab|Custom (selected)') >= 0 || L.indexOf('tab|Live (selected)') >= 0);
  assert.ok(L.some(l => l.indexOf('/select|') === 0));
  assert.ok(L.some(l => l.indexOf('/text|Local time, hours and minutes=') === 0));
  const S = lines(read('weather', withSettings).els);
  assert.ok(S.some(l => l.indexOf('/range|Pressure MSL') === 0));
});

test('a switch reads checked and unavailable from the framework state', () => {
  const { els, node } = read('weather');
  for (const name of ['Real time', 'Live Weather']) {
    const e = find(els, name).filter(x => x.controlType === 'checkbox');
    assert.equal(e.length, 1, name);
    const el = node(e[0]);
    assert.equal(part(el), 'toggleelement', name);
    assert.equal(e[0].value, String(el.manipulator.isToggled), name);
    assert.equal(e[0].disabled, !!el.visualFlags.disabled, name);
  }
  // The fixture's own state: real time is on and disabled, live weather off and free.
  const real = find(els, 'Real time')[0], live = find(els, 'Live Weather').filter(x => x.controlType === 'checkbox')[0];
  assert.deepEqual([real.value, real.disabled, live.value, live.disabled], ['true', true, 'false', false]);
});

// The owner's decision of 2026-12-17 (TBAR-8): the panel is for the time and a weather preset.
test('Weather\'s Settings section, its 3D thermal line and the preset buttons are left out', () => {
  for (const f of ['weather', 'weather-dropdown-open']) {
    const { els, node, document } = read(f);
    // The fixture shows all of them: this is the reader's choice, not the page's.
    assert.equal(document.querySelector('[resource-path$="/weather_settings.uxml"]').getAttribute('data-vis'), '1', f);
    assert.equal(document.querySelector('[name=Settingline_3DThermal]').getAttribute('data-vis'), '1', f);
    for (const b of PRESET_BUTTONS) assert.equal(document.querySelector('[name=' + b + ']').getAttribute('data-vis'), '1', f + ': ' + b);
    for (const e of els) {
      const el = node(e);
      if (el) assert.ok(!leftOut(el), f + ': ' + e.text);
    }
    const L = lines(els);
    for (const gone of ['heading|Settings', '/checkbox|Show 3D thermal=false', 'button|Quick Save [dim]', 'button|Save [dim]',
      'button|Settings [dim]', 'button|Trash [dim]']) assert.equal(L.indexOf(gone), -1, f + ': ' + gone);
    assert.equal(L.filter(l => /^\/(range|text)\|(Precipitation|Snow Depth|Lightning|Temperature MSL|Pressure MSL)/.test(l)).length, 0, f);
    // The Weather section ends the panel: the Live Weather check box and the preset list.
    assert.deepEqual(L.slice(L.indexOf('heading|Weather')), ['heading|Weather', '/checkbox|Live Weather=false', '/select|Weather preset=Clear skies'], f);
  }
});

// The page shows no label beside the preset list, so it read by its element's name, "Dropdown".
// The owner's decision of 2026-12-17: it is named "Weather preset", the reader's own words (as
// the time field's are).
test('Weather\'s preset list is named "Weather preset", found by the part it sits in', () => {
  const presets = e => e.controlType === 'select' && e.options.indexOf('Clear skies') >= 0;
  const { els, node } = read('weather', withSettings);
  const list = els.filter(presets);
  assert.deepEqual(list.map(e => e.text), ['Weather preset']);
  assert.equal(part(ownerPart(node(list[0]))), 'flight_conditions_weather');
  // Any other dropdown keeps its own label: the Settings section's has none, and reads by its name.
  assert.deepEqual(els.filter(e => e.controlType === 'select' && !presets(e)).map(e => e.text), ['Dropdown']);
  // By the part, never by the element's name (TBAR-3): another name changes nothing.
  const renamed = read('weather', doc => {
    doc.querySelector('[resource-path$="/flight_conditions_weather.uxml"] [resource-path$="/dropdown.uxml"]').setAttribute('name', 'Presets');
  }).els.filter(presets);
  assert.deepEqual(renamed.map(e => e.text), ['Weather preset']);
  // The same dropdown in a part the reader does not know reads as any dropdown.
  const moved = read('weather', doc => {
    doc.querySelector('[resource-path$="/flight_conditions_weather.uxml"]').setAttribute('resource-path', 'x/unknown.uxml');
  }).els.filter(presets);
  assert.deepEqual(moved.map(e => e.text), ['Dropdown']);
});

// Weather's Live tab (measured 2026-12-17). Its three rows each show a title and a tick or a
// cross: a state, with nothing to press. The owner's decisions of that day: each row is one line
// that says its state, on or off; the 24h history above them is left out (a bar worked by
// dragging, its pointer, and a switch that follows the bar).
const LIVE_ROW = '[resource-path$="/flight_conditions_live_listitem.uxml"]';
function liveRows(r) {
  return r.els.filter(e => { const n = r.node(e); return n && part(n) === 'flight_conditions_live_listitem'; });
}

test('the Live tab\'s status rows are lines that say on or off', () => {
  const r = read('weather-live');
  assert.deepEqual(liveRows(r).map(e => [e.kind, e.text, e.clickable, e.controlType]), [
    ['static', 'Traffic of the past 24 hrs: off', false, ''],
    ['static', 'Weather of the past 24 hrs: on', false, ''],
    ['static', 'Live players: off', false, '']]);
  // Not headings: nothing sits under them.
  assert.deepEqual(r.els.filter(e => e.kind === 'heading'), []);
  // Each keeps a key of its own, by its place among the rows (no name, no text a state changes),
  // so the window changes the line's text in place when its state changes.
  assert.deepEqual(liveRows(r).map(e => e.key), ['status:1', 'status:2', 'status:3']);
  const unnamed = read('weather-live', doc => { for (const row of doc.querySelectorAll(LIVE_ROW)) row.setAttribute('name', 'Row'); });
  assert.deepEqual(liveRows(unnamed).map(e => e.key), ['status:1', 'status:2', 'status:3']);
});

test('a status row\'s state is the icon it shows; with neither or both shown it reads its title alone', () => {
  const texts = change => liveRows(read('weather-live', doc => {
    const row = doc.querySelectorAll(LIVE_ROW)[1];
    change(row.querySelector('[name=Completion] [name=On]'), row.querySelector('[name=Completion] [name=Off]'), row);
  })).map(e => e.text);
  const show = el => el.setAttribute('data-vis', '1'), hide = el => el.removeAttribute('data-vis');
  assert.equal(texts(() => {})[1], 'Weather of the past 24 hrs: on');
  assert.equal(texts((on, off) => { hide(on); show(off); })[1], 'Weather of the past 24 hrs: off');
  assert.equal(texts((on, off) => { show(on); show(off); })[1], 'Weather of the past 24 hrs');
  assert.equal(texts(on => { hide(on); })[1], 'Weather of the past 24 hrs');
  assert.equal(texts((on, off, row) => { row.removeChild(row.querySelector('[name=Content]')); }).length, 2);
  // The other rows are untouched by one row's change.
  assert.deepEqual(texts((on, off) => { hide(on); show(off); }), ['Traffic of the past 24 hrs: off',
    'Weather of the past 24 hrs: off', 'Live players: off']);
});

test('the Live tab\'s 24h history is left out', () => {
  const r = read('weather-live');
  for (const e of r.els) {
    const el = r.node(e);
    if (el) assert.ok(!insidePart(el, 'flight_conditions_history'), e.text);
  }
  const L = lines(r.els);
  for (const gone of ['heading|24h history', '/checkbox|Live=true [dim]', 'button|12am 6am 12pm 6pm 12am 6am 12pm 6pm', 'button|Gauge Pointer']) {
    assert.equal(L.indexOf(gone), -1, gone);
  }
  assert.equal(r.els.filter(e => e.controlType || e.kind === 'button').length, 0);
  // The date and the two clocks above it stay.
  assert.deepEqual(L.slice(2, 5), ['static|Thursday, December 17, 2026', 'static|2:57 PM UTC+1', 'static|1:57 PM UTC']);
});

test('a preset button\'s name is left out only beside the preset list', () => {
  // The same names in a part the reader does not know are read: nothing is dropped by name alone.
  const { els } = read('weather', doc => {
    doc.querySelector('[resource-path$="/flight_conditions_weather.uxml"]').setAttribute('resource-path', 'x/unknown.uxml');
  });
  const L = lines(els);
  for (const l of ['button|Quick Save [dim]', 'button|Save [dim]', 'button|Settings [dim]', 'button|Trash [dim]']) assert.ok(L.indexOf(l) >= 0, l);
});

test('the panel header is left out', () => {
  for (const f of PANELS) {
    const { els, node } = read(f);
    for (const e of els) {
      const el = node(e);
      if (el) assert.ok(!insidePart(el, 'panel_header'), f + ': ' + e.text);
    }
    assert.equal(find(els, 'Reduce').length + find(els, 'Extend').length + find(els, 'Close').length, 0, f);
  }
});

test('nothing a sighted pilot sees is dropped', () => {
  for (const f of PANELS) {
    const { els, document } = read(f);
    for (const s of renderedTexts(document)) assert.ok(carried(els, s), f + ': "' + s + '"');
  }
});

test('an unknown part still reads', () => {
  const { els, node, document } = read('camera', doc => {
    for (const el of doc.querySelectorAll('[resource-path]')) el.setAttribute('resource-path', 'x/unknown.uxml');
  });
  for (const s of renderedTexts(document, true)) assert.ok(carried(els, s), '"' + s + '"');
  const buttons = new Set(els.filter(e => e.kind === 'button').map(node));
  const clickable = [].filter.call(document.querySelectorAll('[data-vis="1"]'), el => el.traits && el.traits.clickable);
  assert.ok(clickable.length > 20);
  for (const el of clickable) assert.ok(buttons.has(el), el.getAttribute('name'));
});

test('the page is the panel\'s own ID', () => {
  assert.equal(read('weather').result.page, 'PANEL_WEATHER_REWORKED');
  assert.equal(read('camera').result.page, 'PANEL_CAMERA');
  const { agent, document } = load('weather', AGENT);
  const panel = document.querySelector('ui-panel');
  panel.m_panelInfos = undefined;
  assert.equal(JSON.parse(agent.scrape()).page, '');
});

test('a second scrape with nothing changed says unchanged', async () => {
  const { agent, document } = load('camera', AGENT);
  const first = JSON.parse(agent.scrape());
  assert.equal(first.ok, true);
  assert.ok(first.elements.length > 0);
  await new Promise(r => setImmediate(r));
  assert.deepEqual(JSON.parse(agent.scrape()), { ok: true, unchanged: true });
  // A change on the page makes the next scrape a full one again (the observer's record is a microtask).
  [].find.call(document.querySelectorAll('span'), s => !s.children.length && s.textContent === 'Reset position').textContent = 'Reset';
  await new Promise(r => setImmediate(r));
  const third = JSON.parse(agent.scrape());
  assert.equal(third.unchanged, undefined);
  assert.ok(third.elements.some(e => e.text === 'Reset'));
});

test('every full pass stamps idx from 1 in order', () => {
  for (const f of PANELS) {
    const { agent, document } = load(f, AGENT);
    const els = JSON.parse(agent.scrape()).elements;
    const a = els.map(e => e.idx);
    assert.deepEqual(a, a.map((_, i) => i + 1), f);
    // Each stamp on the page names the item it was made for, and no other node keeps one.
    const stamped = document.querySelectorAll('[' + ATTR + ']');
    for (const el of stamped) assert.ok(els[Number(el.getAttribute(ATTR)) - 1], f);
    assert.equal(stamped.length, els.filter(e => !/^rows-/.test(e.key || '')).length, f);
    agent._dirty = true;
    assert.deepEqual(JSON.parse(agent.scrape()).elements.map(e => e.idx), a, f);
  }
});

test('a dropdown is one select, read the same open and closed', () => {
  // The fixtures' open dropdown is the Settings section's AMSL/AGL one.
  const pick = f => read(f, withSettings).els.filter(e => e.controlType === 'select');
  const closed = pick('weather'), open = pick('weather-dropdown-open');
  assert.equal(closed.length, 2);
  const shape = e => [e.text, e.value, e.options];
  assert.deepEqual(open.map(shape), closed.map(shape));
  const amgl = closed[1];
  assert.equal(amgl.value, 'AGL');
  assert.deepEqual(amgl.options, ['AMSL', 'AGL']);
  // The preset list holds 14 choices, 11 of them in the DOM: the rest come from the data as they are.
  const presets = closed[0];
  assert.equal(presets.value, 'Clear skies');
  assert.equal(presets.options.length, 14);
  assert.deepEqual(presets.options.slice(0, 2), ['Live Weather', 'Clear skies']);
  assert.deepEqual(presets.options.slice(-4), ['Weather Preset 1', 'Weather Preset 2', 'Weather Preset 3', 'Weather Preset 4']);
  // The open list adds no button and no line carrying a choice.
  const others = read('weather-dropdown-open', withSettings).els.filter(e => e.controlType !== 'select');
  for (const o of amgl.options) assert.equal(others.filter(e => (e.text || '').indexOf(o) >= 0).length, 0, o);
  assert.equal(read('weather-dropdown-open', withSettings).els.length, read('weather', withSettings).els.length);
});

test('a choice the data marks disabled reads as unavailable', () => {
  const { els } = read('weather', doc => {
    withSettings(doc);
    const d = [].find.call(doc.querySelectorAll('[resource-path$="/dropdown.uxml"]'), x => x.getAttribute('title') === 'TT:WEATHER.AMGL');
    d.manipulator.m_virtualFetcher.m_arrayData[0].payload.disabled = true;
  });
  assert.deepEqual(els.filter(e => e.controlType === 'select')[1].options, ['AMSL (unavailable)', 'AGL']);
});

test('choices that show the same text are numbered, so each option names one choice', () => {
  const options = titles => selects(read('weather', doc => {
    const data = dropdowns(doc).presets.manipulator.m_virtualFetcher.m_arrayData;
    titles.forEach((t, k) => { data[11 + k].payload.title = t; });
    data[13].payload.disabled = true;
  }).els)[0];
  // Choices 11 to 13 have no row in the page: they read as the data holds them.
  const twice = options(['Storm', 'Weather Preset 3', 'Storm']);
  assert.deepEqual(twice.options.slice(-4), ['Weather Preset 1', 'Storm 1', 'Weather Preset 3', 'Storm 2 (unavailable)']);
  assert.equal(new Set(twice.options).size, twice.options.length);
  // A number that would give another choice's own text is skipped.
  assert.deepEqual(options(['Storm', 'Storm 1', 'Storm']).options.slice(-3), ['Storm 2', 'Storm 1', 'Storm 3 (unavailable)']);
  // The value is the current choice's own option, the second of two alike included.
  const current = selects(read('weather', doc => {
    const dd = dropdowns(doc).presets, data = dd.manipulator.m_virtualFetcher.m_arrayData;
    data[11].payload.title = 'Storm'; data[13].payload.title = 'Storm';
    for (const x of data) x.payload.selected = false;
    data[13].payload.selected = true;
    dd.manipulator.m_currentItemIdx = 13;
  }).els)[0];
  assert.equal(current.value, 'Storm 2');
  assert.equal(current.options.indexOf('Storm 2'), 13);
});

test('a label held by a child of the claimed element is not read again as a line', () => {
  // "Real time" follows its switch in the page. Put before it, inside a wrapper: the walk reads the
  // line on the label itself, and the switch then claims the wrapper.
  const { els } = read('weather', doc => {
    const label = doc.querySelector('[name=Live]'), toggle = label.previousElementSibling;
    assert.equal(part(toggle), 'toggleelement');
    const wrap = doc.createElement('div');
    wrap.setAttribute('data-vis', '1');
    toggle.parentNode.insertBefore(wrap, toggle);
    wrap.appendChild(label);
  });
  assert.deepEqual(els.filter(e => e.text === 'Real time').map(e => e.kind || e.controlType), ['checkbox']);
  assert.deepEqual(els.map(e => e.idx), els.map((_, i) => i + 1));
});

// Weather's two dropdowns: the presets list (14 choices, 11 rows in the page) and AMSL/AGL.
function dropdowns(document) {
  const all = [...document.querySelectorAll('[resource-path$="/dropdown.uxml"]')];
  const amgl = all.find(x => x.getAttribute('title') === 'TT:WEATHER.AMGL');
  return { amgl, presets: all.find(x => x !== amgl) };
}
function selects(els) { return els.filter(e => e.controlType === 'select'); }
function fullPass(agent) {
  agent._dirty = true;
  const r = JSON.parse(agent.scrape());
  assert.equal(r.ok, true, r.error);
  return r.elements;
}
// The text a dropdown shows as its choice: its [name=Title] outside its list.
function shownTitle(dd) { return [...dd.querySelectorAll('[name=Title]')].filter(t => !t.closest('[name=List]'))[0]; }
function row(dd, i) { return dd.querySelector('[data-virtual-list-index="' + i + '"]'); }

test('a choice whose row left the page keeps the text its row showed', () => {
  const { els, agent, document } = read('weather');
  const first = selects(els)[0];
  const { presets } = dropdowns(document);
  for (const i of [0, 1, 2]) row(presets, i).remove();
  // A row still in the page that shows nothing (still loading) erases nothing either.
  row(presets, 3).querySelector('[name=Title] span').firstChild.nodeValue = '';
  const again = selects(fullPass(agent))[0];
  assert.deepEqual(again.options.slice(0, 4), ['Live Weather', 'Clear skies', 'Few clouds', 'Scattered clouds']);
  assert.deepEqual(again.options, first.options);
  assert.equal(again.value, 'Clear skies');
  assert.ok(again.options.indexOf(again.value) >= 0);
});

test('a choice never seen in the page reads as the data holds it, and the value is still one of the options', () => {
  const { els } = read('weather', doc => {
    for (const i of [0, 1, 2]) row(dropdowns(doc).presets, i).remove();
  });
  const p = selects(els)[0];
  assert.deepEqual(p.options.slice(0, 4),
    ['TT:MENU.DATA_LIVE_WEATHER', 'TT:MENU.WEATHERTYPE_9CLEAR_SKY', 'TT:MENU.WEATHERTYPE_1SUNNY', 'Scattered clouds']);
  // The data marks choice 1 as the current one: the value is that option, char for char.
  assert.equal(p.value, p.options[1]);
});

test('a remembered choice text is kept by index and data title together', () => {
  const { agent, document } = read('weather');
  const { presets } = dropdowns(document);
  const data = presets.manipulator.m_virtualFetcher.m_arrayData;
  row(presets, 0).remove();
  data[0].payload.title = 'TT:MENU.SOMETHING_ELSE';
  assert.equal(selects(fullPass(agent))[0].options[0], 'TT:MENU.SOMETHING_ELSE');
  data[0].payload.title = 'TT:MENU.DATA_LIVE_WEATHER';
  assert.equal(selects(fullPass(agent))[0].options[0], 'Live Weather');
});

test('a dropdown\'s value is its current choice\'s option, an unavailable one included', () => {
  const { els } = read('weather', doc => {
    withSettings(doc);
    dropdowns(doc).amgl.manipulator.m_virtualFetcher.m_arrayData[1].payload.disabled = true;
  });
  const amgl = selects(els)[1];
  assert.deepEqual(amgl.options, ['AMSL', 'AGL (unavailable)']);
  assert.equal(amgl.value, 'AGL (unavailable)');
});

test('the current choice is the one the dropdown\'s data marks', () => {
  const value = before => selects(read('weather', doc => { withSettings(doc); before(dropdowns(doc).amgl); }).els)[1].value;
  const payloads = dd => dd.manipulator.m_virtualFetcher.m_arrayData.map(x => x.payload);
  // The fixture: m_currentItemIdx 1 and payload.selected on choice 1. The shown text is not asked.
  assert.equal(value(dd => { shownTitle(dd).textContent = ''; }), 'AGL');
  assert.equal(value(dd => { shownTitle(dd).textContent = 'AMSL'; }), 'AGL');
  // One marker alone says it.
  assert.equal(value(dd => { delete dd.manipulator.m_currentItemIdx; shownTitle(dd).textContent = ''; }), 'AGL');
  assert.equal(value(dd => { dd.manipulator.m_currentItemIdx = -1; shownTitle(dd).textContent = ''; }), 'AGL');
  assert.equal(value(dd => { payloads(dd)[1].selected = false; shownTitle(dd).textContent = ''; }), 'AGL');
  // The two markers name different choices: the one the dropdown shows, else the dropdown's own.
  assert.equal(value(dd => { dd.manipulator.m_currentItemIdx = 0; }), 'AGL');
  assert.equal(value(dd => { dd.manipulator.m_currentItemIdx = 0; shownTitle(dd).textContent = 'AMSL'; }), 'AMSL');
  assert.equal(value(dd => { dd.manipulator.m_currentItemIdx = 0; shownTitle(dd).textContent = ''; }), 'AMSL');
});

test('with no marker in the data, the current choice is the one whose text the dropdown shows', () => {
  const unmarked = dd => {
    delete dd.manipulator.m_currentItemIdx;
    for (const x of dd.manipulator.m_virtualFetcher.m_arrayData) x.payload.selected = false;
  };
  const amgl = before => selects(read('weather', doc => { withSettings(doc); const dd = dropdowns(doc).amgl; unmarked(dd); before(dd); }).els)[1];
  assert.equal(amgl(() => {}).value, 'AGL');
  const off = amgl(dd => { dd.manipulator.m_virtualFetcher.m_arrayData[1].payload.disabled = true; });
  assert.deepEqual([off.options, off.value], [['AMSL', 'AGL (unavailable)'], 'AGL (unavailable)']);
  // A shown text no choice reads as: the value is that text as it is.
  assert.equal(amgl(dd => { shownTitle(dd).textContent = 'Feet'; }).value, 'Feet');
});

test('the two clock lines carry a key each', () => {
  const clocks = f => read(f).els.filter(e => e.kind === 'static' && /^clock:/.test(e.key || '')).map(e => [e.text, e.key]);
  assert.deepEqual(clocks('weather'), [['3:04 AM UTC+2', 'clock:Time'], ['1:04 AM UTC', 'clock:TimeUTC']]);
  // The Live tab's two clocks, in its calendar block, as the Custom tab's in its time block.
  assert.deepEqual(clocks('weather-live'), [['2:57 PM UTC+1', 'clock:Time'], ['1:57 PM UTC', 'clock:TimeUTC']]);
  // The date beside them changes once a day, and is a plain line.
  assert.deepEqual(read('weather-live').els.filter(e => e.text === 'Thursday, December 17, 2026').map(e => e.key), [undefined]);
});

test('a previous/next block is two buttons that say their value', () => {
  const { els, node } = read('camera');
  const prev = find(els, 'Camera type Freelook, previous')[0], next = find(els, 'Camera type Freelook, next')[0];
  assert.ok(prev && next);
  assert.equal(node(prev).getAttribute('name'), 'Switch_Left');
  assert.equal(node(next).getAttribute('name'), 'Switch_Right');
  assert.equal(prev.announceChange, true);
  assert.equal(prev.key, 'step-prev:/Camera type');
  assert.equal(next.key, 'step-next:/Camera type');
  const w = read('weather').els;
  assert.equal(find(w, 'Month December, previous')[0].key, 'step-prev:Time/Month');
  assert.equal(find(w, 'Year 2026, next')[0].key, 'step-next:Time/Year');
});

test('the time steps by its Less and More', () => {
  const { els, node } = read('weather');
  const less = find(els, 'Time 3:04 AM, less')[0], more = find(els, 'Time 3:04 AM, more')[0];
  assert.ok(less && more);
  assert.equal(node(less).getAttribute('name'), 'IconButton_Squared_Less');
  assert.equal(node(more).getAttribute('name'), 'IconButton_Squared_More');
  assert.deepEqual([less.key, more.key, less.announceChange, more.announceChange], ['step-less:Time/Time', 'step-more:Time/Time', true, true]);
});

// The owner's decision of 2026-12-17: a slider line is the slider alone. The sim's number box
// beside it is a second way to set the same number, and is not read.
test('a slider is one range item, and the number box beside it is not read', () => {
  const { els, node, document } = read('camera');
  const speed = find(els, 'Freelook Speed');
  assert.deepEqual(speed.map(e => e.controlType), ['range']);
  assert.equal(part(node(speed[0])), 'sliderelement');
  // The slider's own position (46) on the slider's own step (1): coarser than the two decimals its
  // box shows (45.56), and one arrow key in the window moves what the sim's slider moves.
  assert.deepEqual([speed[0].value, speed[0].min, speed[0].max, speed[0].step], ['46', 10, 100, 1]);
  // The page shows the three boxes; none of them is an item, in any fixture.
  assert.equal([...document.querySelectorAll('input')].filter(i => i.getAttribute('data-vis') === '1').length, 3);
  for (const f of PANELS) {
    const r = read(f, withSettings);
    for (const e of r.els) {
      const el = r.node(e);
      if (el) assert.notEqual(el.tagName, 'INPUT', f + ': ' + e.text);
    }
    // The one text box left is the time field of Weather's Custom tab, stamped on the time slider.
    assert.deepEqual(r.els.filter(e => e.controlType === 'text').map(e => e.text),
      f === 'weather' || f === 'weather-dropdown-open' ? ['Local time, hours and minutes'] : [], f);
  }
});

test('a slider block that shows no slider reads its number box', () => {
  // The sim's own option (m_sliderData.visibleSlider): nothing a sighted pilot sees is dropped.
  const boxes = lock => read('camera', doc => {
    for (const s of doc.querySelectorAll('[resource-path$="/sliderblock.uxml"] [resource-path$="/sliderelement.uxml"]')) s.removeAttribute('data-vis');
    const zoom = [].find.call(doc.querySelectorAll('[resource-path$="/settingline.uxml"]'), l => l.manipulator.m_id === 'TT:GAME.PANEL_CAMERA_ZOOM_LEVEL');
    if (lock) zoom.querySelector('[resource-path$="/textbox.uxml"]').visualFlags.locked = true;
  });
  const { els, node } = boxes(false);
  const zoom = find(els, 'Zoom level');
  assert.deepEqual(zoom.map(e => [e.controlType, e.value, e.disabled]), [['text', '50', false]]);
  assert.equal(node(zoom[0]).tagName, 'INPUT');
  assert.deepEqual(find(els, 'Freelook Speed').map(e => [e.controlType, e.value]), [['text', '45.56']]);
  // A number box is unavailable from its parts' visual flags.
  assert.deepEqual(find(boxes(true).els, 'Zoom level').map(e => e.disabled), [true]);
});

test('a slider is unavailable from its own and its block\'s visual flags', () => {
  const zoomLine = doc => [].find.call(doc.querySelectorAll('[resource-path$="/settingline.uxml"]'), l => l.manipulator.m_id === 'TT:GAME.PANEL_CAMERA_ZOOM_LEVEL');
  const off = before => find(read('camera', doc => before(zoomLine(doc))).els, 'Zoom level').map(e => e.disabled);
  assert.deepEqual(off(() => {}), [false]);
  assert.deepEqual(off(l => { l.querySelector('[resource-path$="/sliderelement.uxml"]').visualFlags.disabled = true; }), [true]);
  assert.deepEqual(off(l => { l.querySelector('[resource-path$="/sliderblock.uxml"]').visualFlags = { locked: true }; }), [true]);
});

test('a slider keeps its box\'s decimals where its own step is no plain grid for its value', () => {
  const speed = before => find(read('camera', doc => {
    const line = [].find.call(doc.querySelectorAll('[resource-path$="/settingline.uxml"]'), l => /Freelook Speed/.test(l.textContent));
    before(line.querySelector('[resource-path$="/sliderelement.uxml"]').manipulator);
  }).els, 'Freelook Speed')[0];
  const shape = e => [e.value, e.min, e.max, e.step];
  // The value off the slider's own grid (a typed 45.56), a noisy step, no step: the box's two decimals.
  assert.deepEqual(shape(speed(m => { m.m_nValue = 45.56; })), ['45.56', 10, 100, 0.01]);
  assert.deepEqual(shape(speed(m => { m.calculator.Step = 0.9000000357627869; })), ['46', 10, 100, 0.01]);
  assert.deepEqual(shape(speed(m => { delete m.calculator.Step; })), ['46', 10, 100, 0.01]);
  // A plain step of one decimal that holds the value is the grid.
  assert.deepEqual(shape(speed(m => { m.calculator.Step = 0.5; })), ['46', 10, 100, 0.5]);
});

test('a number box that writes its decimals with a comma gives its slider those decimals', () => {
  const { agent: A } = load('weather', AGENT);
  assert.deepEqual(['29,92', '29.92', '0,00', '59', '1.234,5', ''].map(A.decimalsOf), [2, 2, 2, 0, 1, 0]);
  assert.deepEqual([0.04016077, 2.7, 1].map(A.decimalsOf), [4, 1, 0]);
  const pressure = find(read('weather', doc => {
    withSettings(doc);
    for (const i of doc.querySelectorAll('input')) if (i.value === '29.92') i.value = '29,92';
  }).els, 'Pressure MSL')[0];
  assert.deepEqual([pressure.value, pressure.step], ['29.92', 0.01]);
});

test('the time block\'s slider is one typed time field, set on Enter only', () => {
  const w = read('weather');
  const time = find(w.els, 'Local time, hours and minutes');
  assert.equal(time.length, 1);
  assert.deepEqual([time[0].controlType, time[0].value, time[0].commit, time[0].commitHint],
    ['text', '03:04', 'enter', 'Press Enter to set it.']);
  assert.equal(w.node(time[0]).getAttribute('name'), 'Sliderelement_Time');
  for (const e of w.els) {
    const el = w.node(e);
    if (el) assert.ok(!(e.controlType === 'range' && insidePart(el, 'flight_conditions_time')), e.text);
    assert.ok(!/minute of the day/.test(e.text), e.text);
  }
  // The value is the minute of the block's own clock (currentTimeData.localTime, seconds of the
  // local day) as 24-hour hours and minutes: never the clock text the page shows, and never the
  // slider's handle, which the page moves only when the clock's minute changes (after a set the
  // sim did not take it holds the typed minute, and the window sends no Enter on a text equal to
  // the box's value).
  const timeOf = before => find(read('weather', before).els, 'Local time, hours and minutes')[0].value;
  const clock = doc => doc.querySelector('[resource-path$="/flight_conditions_time.uxml"]').manipulator.currentTimeData;
  const slider = doc => doc.querySelector('[name=Sliderelement_Time]').manipulator;
  const clockAt = s => timeOf(doc => { clock(doc).localTime.value = s; slider(doc).m_nValue = 930; });
  assert.equal(clockAt(0), '00:00');
  assert.equal(clockAt(1439 * 60 + 59), '23:59');
  assert.equal(clockAt(929 * 60 + 36), '15:29');
  assert.equal(clockAt(11040), '03:04');
  // With no clock in the block: the slider's own minute, rounded; empty when that is no number.
  const sliderAt = m => timeOf(doc => { delete clock(doc).localTime; slider(doc).m_nValue = m; });
  assert.equal(sliderAt(0), '00:00');
  assert.equal(sliderAt(1439), '23:59');
  assert.equal(sliderAt(929.6), '15:30');
  assert.equal(sliderAt('184'), '');
  assert.equal(sliderAt(undefined), '');
});

// The decimals a number is written with; an exponent counts as too many.
function decimals(x) {
  const s = String(x);
  if (/e/i.test(s)) return 99;
  const dot = s.indexOf('.');
  return dot < 0 ? 0 : s.length - dot - 1;
}

test('a slider\'s numbers are plain decimals on a grid that holds its value', () => {
  let checked = 0;
  for (const f of PANELS) {
    // With Weather's Settings section read: its sliders hold the noisy steps and values.
    const { els, node } = read(f, withSettings);
    els.forEach(e => {
      if (e.controlType !== 'range') return;
      // The number box beside the slider (not read as an item): the page's own input.
      const block = node(e).closest('[resource-path$="/sliderblock.uxml"]');
      const input = block && block.querySelector('input[data-vis="1"]');
      const box = input ? { value: input.value } : null;
      // d: the decimals the number box shows, else those of the slider's own step; at most 4.
      const d = box ? Math.min(decimals(box.value), 4)
        : Math.min(decimals(Number(node(e).manipulator.calculator.Step.toFixed(10))), 4);
      const what = f + ': ' + e.text;
      for (const x of [e.value, e.min, e.max, e.step]) assert.ok(decimals(x) <= d, what + ' ' + x + ' has more than ' + d + ' decimals');
      if (box) {
        // The box's decimals, or the slider's own step where that is coarser (Camera's Freelook Speed).
        const fine = Number(Math.pow(10, -d).toFixed(d)), own = node(e).manipulator.calculator.Step;
        assert.ok(e.step === fine || (e.step === own && own > fine), what + ': step ' + e.step);
      }
      const v = Number(e.value);
      assert.ok(e.min <= v && v <= e.max, what);
      const k = (v - e.min) / e.step;
      assert.ok(Math.abs(k - Math.round(k)) < 1e-6, what + ': ' + k);
      checked++;
    });
  }
  // Every range item of the fixtures: three in each Camera fixture, five in each Weather one (the time is a text field).
  assert.equal(checked, 19);
  // Weather's two noisy sliders read with their boxes' precision ("59" and "29.92" in the page).
  const w = read('weather', withSettings).els;
  assert.deepEqual(find(w, 'Temperature MSL').map(e => [e.controlType, e.value]), [['range', '59']]);
  assert.deepEqual(find(w, 'Pressure MSL').map(e => [e.controlType, e.value]), [['range', '29.92']]);
  // A box showing "0.00" keeps its two decimals: the grid steps by 0.01.
  const p = find(w, 'Precipitation')[0];
  assert.deepEqual([p.value, p.min, p.max, p.step], ['0', 0, 1.18, 0.01]);
});

test('an accordion header says whether it is open', () => {
  const open = lines(scrape('camera-accordion-open'));
  assert.ok(open.indexOf('button|Pilot (collapsed)') >= 0);
  assert.ok(open.indexOf('button|Instrument (expanded)') >= 0);
  assert.ok(lines(scrape('camera')).indexOf('button|Instrument (collapsed)') >= 0);
});

test('an icon button is named from its part name, else its icon, numbered under one heading', () => {
  // The fixtures' icon buttons with a name of their own sit beside Weather's preset list, and its
  // bare IconButton_Squared ones (named by their icon, numbered under their heading) in Weather's
  // layer editor. Both are left out (TBAR-8): their parts are renamed to an unknown one here, so
  // that they are read like any part the reader does not know.
  const { els } = read('weather', doc => {
    for (const t of doc.querySelectorAll('[resource-path$="/weather_tool.uxml"], [resource-path$="/flight_conditions_weather.uxml"]')) {
      t.setAttribute('resource-path', 'x/unknown.uxml');
    }
  });
  const L = lines(els);
  for (const l of ['button|Quick Save [dim]', 'button|Save [dim]', 'button|Settings [dim]', 'button|Trash [dim]'])
    assert.ok(L.indexOf(l) >= 0, l);
  const U = lines(els);
  const at = h => U.indexOf('heading|' + h);
  assert.deepEqual(U.slice(at('Clouds'), at('Wind')).filter(l => /^button\|Cloud( \d)?$/.test(l)),
    ['button|Cloud 1', 'button|Cloud 2', 'button|Cloud 3']);
  assert.ok(U.slice(at('Wind')).indexOf('button|Cloud') >= 0);
  assert.ok(U.indexOf('button|Add') >= 0);
});

// The owner's decision of 2026-12-16 (TBAR-8): the cloud and wind layer editor, a drawing worked by dragging, is left out.
const LAYER_PARTS = ['weather_tool', 'weather_clouds', 'weather_winds'];

test('Weather\'s layer editor is left out', () => {
  for (const f of ['weather', 'weather-dropdown-open']) {
    const { els, node } = read(f);
    for (const e of els) {
      const el = node(e);
      if (el) for (const p of LAYER_PARTS) assert.ok(!insidePart(el, p), f + ': ' + e.text + ' sits in ' + p);
      assert.ok(!/ layer /.test(e.text) && !/^\d+ ft$/.test(e.text) && e.text !== 'Mean ground level', f + ': ' + e.text);
    }
    assert.equal(els.filter(e => e.kind === 'heading' && (e.text === 'Clouds' || e.text === 'Wind')).length, 0, f);
    const L = lines(els);
    const at = L.indexOf('/checkbox|Live Weather=false');
    assert.deepEqual(L.slice(at + 1), ['/select|Weather preset=Clear skies'], f);
  }
});

test('a tab row\'s paging arrows say so; other arrows say previous and next', () => {
  const L = lines(scrape('communication'));
  assert.ok(L.indexOf('button|Tabs, previous [dim]') >= 0);
  assert.ok(L.indexOf('button|Tabs, next') >= 0);
  const { els } = read('communication', doc => {
    for (const t of doc.querySelectorAll('[resource-path$="/texttab.uxml"]')) t.parentNode.removeChild(t);
  });
  const U = lines(els);
  assert.ok(U.indexOf('button|Previous [dim]') >= 0 && U.indexOf('button|Next') >= 0);
});

test('section titles are headings', () => {
  const heads = f => scrape(f).filter(e => e.kind === 'heading').map(e => e.text + '/' + e.level);
  assert.deepEqual(heads('weather'), ['Time/2', 'Weather/2']);
  assert.deepEqual(heads('weather-dropdown-open'), heads('weather'));
  assert.deepEqual(heads('weather-live'), []);
  assert.deepEqual(heads('camera-accordion-open'), []);
  assert.deepEqual(heads('camera-accordion-scrolled'), []);
  assert.deepEqual(heads('communication'), ['SAMPLE GROUND - 121.900 MHz/2']);
  assert.deepEqual(heads('camera'), []);
  assert.deepEqual(heads('custom-toolbar'), []);
  assert.deepEqual(heads('basic-controls'), ['Devices List/2', 'Keyboard presets config/2']);
});

test('a list with rows outside the DOM offers its earlier and later rows', () => {
  const rows = f => scrape(f).filter(e => /^rows-/.test(e.key || ''));
  const open = rows('camera-accordion-open');
  assert.deepEqual(open.map(e => [e.kind, e.text, !!e.disabled, e.announceChange]), [
    ['button', 'Earlier rows (showing 1 to 12 of 24)', true, true],
    ['button', 'Later rows (showing 1 to 12 of 24)', false, true]]);
  assert.deepEqual(open.map(e => e.key), ['rows-earlier:/Accordions', 'rows-later:/Accordions']);
  const scrolled = rows('camera-accordion-scrolled');
  assert.deepEqual(scrolled.map(e => [e.text, !!e.disabled]), [
    ['Earlier rows (showing 16 to 24 of 24)', false], ['Later rows (showing 16 to 24 of 24)', true]]);
  assert.deepEqual(rows('camera'), []);
  // They sit around the list's rows.
  const L = lines(scrape('camera-accordion-open'));
  const first = L.indexOf('button|Pilot (collapsed)'), last = L.indexOf('button|Main Panel (Right)');
  assert.equal(L[first - 1], 'button|Earlier rows (showing 1 to 12 of 24) [dim]');
  assert.equal(L[last + 1], 'button|Later rows (showing 1 to 12 of 24)');
});

test('the reader keeps each row item\'s index and text, and each list button\'s list, by idx', () => {
  const { agent, document } = load('camera-accordion-scrolled', AGENT);
  const els = JSON.parse(agent.scrape()).elements;
  const cabin = find(els, 'Cabin')[0];
  assert.deepEqual(agent._rowOf[cabin.idx], { index: 15, text: 'Cabin' });
  const later = els.filter(e => e.key && e.key.indexOf('rows-later:') === 0)[0];
  assert.equal(agent._listOf[later.idx].list, document.querySelector('virtual-list-v2'));
  assert.equal(agent._listOf[later.idx].dir, 'later');
  assert.equal(JSON.stringify(els).indexOf('_rowOf'), -1);
});

// --- Basic controls: the device list and the preset lines only (TBAR-17, TBAR-18) ---

// The shown controls_preset parts in order: General, Airplanes, the aircraft's own.
function presetLines(document) {
  return [...document.querySelectorAll('[resource-path$="/controls_preset.uxml"]')].filter(p => p.getAttribute('data-vis') === '1');
}
function presetBlock(line) { return line.querySelector('[resource-path$="/switchblocklight.uxml"]'); }

test('Basic controls: each device is a button, the chosen one selected', () => {
  const { els, node } = read('basic-controls');
  const devices = els.filter(e => { const el = node(e); return el && part(el) === 'textbutton_medium'; });
  assert.deepEqual(devices.map(e => [e.kind, e.text]), [['button', 'Mouse'], ['button', 'Keyboard (selected)'],
    ['button', 'Sample Pedals'], ['button', 'Sample Throttle'], ['button', 'Sample Stick']]);
  for (const e of devices) assert.equal(part(ownerPart(node(e))), 'controls_device', e.text);
  assert.deepEqual(els.filter(e => / \(selected\)$/.test(e.text)).map(e => e.text), ['Keyboard (selected)']);
});

test('Basic controls: the assignment browser and the settings buttons are left out', () => {
  const { els, node } = read('basic-controls');
  for (const e of els) {
    const el = node(e);
    assert.ok(el, e.text);
    for (const p of BROWSER_PARTS) assert.ok(!insidePart(el, p), e.text + ' sits in ' + p);
    assert.ok(!inSettingsMenu(el), e.text + ' sits in a settings menu');
    assert.ok(!isSettingsButton(el), e.text + ' is a settings button');
  }
  for (const s of ['Settings', 'Categories', 'Search by input', 'Description', 'Control listener', 'Cockpit']) {
    assert.equal(els.filter(e => e.text === s || e.text.indexOf(s + ' ') === 0).length, 0, s);
  }
});

test('Basic controls: a settings menu gives no item even when rendered; Communication\'s own is read', () => {
  const showMenus = doc => {
    for (const t of doc.querySelectorAll('[resource-path$="/tooltip_buttons.uxml"]')) {
      let rendered = true;
      for (let n = t.parentElement; n && n.tagName !== 'BODY'; n = n.parentElement) if (n.getAttribute('data-vis') !== '1') rendered = false;
      if (!inSettingsMenu(t) || !rendered) continue;
      t.setAttribute('data-vis', '1');
      for (const c of t.querySelectorAll('*')) c.setAttribute('data-vis', '1');
    }
  };
  const shown = read('basic-controls', showMenus);
  for (const e of shown.els) assert.ok(!inSettingsMenu(shown.node(e)), e.text);
  assert.deepEqual(lines(shown.els), lines(read('basic-controls').els));
  // The menus are rendered: without the handler their entries would be read (each with the hidden
  // value text of its part, which this test renders too).
  const bare = load('basic-controls', AGENT);
  showMenus(bare.document);
  delete bare.agent.PARTS.tooltip_buttons;
  const texts = JSON.parse(bare.agent.scrape()).elements.map(e => e.text);
  for (const s of ['Rename', 'Delete', 'Hardware Settings']) assert.ok(texts.some(t => t.indexOf(s + ' ') === 0), s);
  // Communication's tooltip_buttons is no settings menu: its items are read.
  const c = read('communication');
  assert.ok(c.els.some(e => insidePart(c.node(e) || c.document.body, 'tooltip_buttons')));
});

test('Basic controls: the presets\' title is a heading on its Device element', () => {
  const { els, node } = read('basic-controls');
  const h = find(els, 'Keyboard presets config');
  assert.equal(h.length, 1);
  assert.deepEqual([h[0].kind, h[0].level], ['heading', 2]);
  assert.equal(node(h[0]).getAttribute('name'), 'Device');
  assert.equal(node(h[0]).parentElement.getAttribute('name'), 'Presets');
});

test('Basic controls: a preset line with several presets is its previous and next button', () => {
  const { els, node, document } = read('basic-controls');
  const general = els.filter(e => e.text.indexOf('General controls (3)') === 0);
  assert.deepEqual(general.map(e => [e.kind, e.text, e.key, e.announceChange]), [
    ['button', 'General controls (3): Keyboard Default, previous', 'step-prev:Keyboard presets config/General controls (3)', true],
    ['button', 'General controls (3): Keyboard Default, next', 'step-next:Keyboard presets config/General controls (3)', true]]);
  const block = presetBlock(presetLines(document)[0]);
  assert.equal(node(general[0]), block.querySelector('[name=Switch_Left]'));
  assert.equal(node(general[1]), block.querySelector('[name=Switch_Right]'));
  assert.equal(els.filter(e => e.kind === 'heading' && /controls \(\d+\)$/.test(e.text)).length, 0);
  // With no value shown: the title alone.
  const blank = read('basic-controls', doc => {
    presetBlock(presetLines(doc)[0]).querySelector('[name=Content] .marquee__content').textContent = '';
  }).els.filter(e => e.text.indexOf('General controls (3)') === 0);
  assert.deepEqual(blank.map(e => e.text), ['General controls (3), previous', 'General controls (3), next']);
});

test('Basic controls: a preset line with one preset is a text line, with more or unknown choices buttons', () => {
  const specific = before => read('basic-controls', before).els.filter(e => e.text.indexOf('Specific Sample Aircraft controls (0)') === 0)
    .map(e => [e.kind, e.text, e.clickable]);
  assert.deepEqual(specific(), [['static', 'Specific Sample Aircraft controls (0): None, locked', false]]);
  const two = specific(doc => { presetBlock(presetLines(doc)[2]).manipulator.datas = ['TT:GENERIC.NONE', 'Keyboard 2024 Planes']; });
  assert.deepEqual(two, [['button', 'Specific Sample Aircraft controls (0): None, locked, previous', true],
    ['button', 'Specific Sample Aircraft controls (0): None, locked, next', true]]);
  const unknown = specific(doc => { delete presetBlock(presetLines(doc)[2]).manipulator.datas; });
  assert.deepEqual(unknown, two);
});

// The sim's lock on a preset (M17): the icon named Locked in the line's block, shown on None and on
// the sim's own presets. Never a flag, and the arrows stay pressable.
function lockIcon(block) { return block.querySelector('[name=Locked]'); }

test('Basic controls: a preset that shows the sim\'s lock icon reads "locked" after its name', () => {
  const { els, document } = read('basic-controls');
  // As captured: only the aircraft's own line (None) shows the icon.
  assert.deepEqual(presetLines(document).map(l => lockIcon(presetBlock(l)).getAttribute('data-vis')), [null, null, '1']);
  assert.deepEqual(els.filter(e => /locked/.test(e.text)).map(e => e.text), ['Specific Sample Aircraft controls (0): None, locked']);
  // Shown on a line with several presets: on both buttons, their keys as they were.
  const general = before => read('basic-controls', before).els.filter(e => e.text.indexOf('General controls (3)') === 0).map(e => [e.text, e.key]);
  assert.deepEqual(general(doc => lockIcon(presetBlock(presetLines(doc)[0])).setAttribute('data-vis', '1')), [
    ['General controls (3): Keyboard Default, locked, previous', 'step-prev:Keyboard presets config/General controls (3)'],
    ['General controls (3): Keyboard Default, locked, next', 'step-next:Keyboard presets config/General controls (3)']]);
  // With no name shown: the word alone.
  assert.deepEqual(general(doc => {
    const block = presetBlock(presetLines(doc)[0]);
    lockIcon(block).setAttribute('data-vis', '1');
    block.querySelector('[name=Content] .marquee__content').textContent = '';
  }).map(g => g[0]), ['General controls (3): locked, previous', 'General controls (3): locked, next']);
  // The icon hidden: no word, whatever the block's flags say.
  const none = read('basic-controls', doc => {
    const block = presetBlock(presetLines(doc)[2]);
    lockIcon(block).removeAttribute('data-vis');
    block.visualFlags = Object.assign({}, block.visualFlags, { locked: true });
  }).els.filter(e => e.text.indexOf('Specific Sample Aircraft controls (0)') === 0);
  assert.deepEqual(none.map(e => e.text), ['Specific Sample Aircraft controls (0): None']);
});

test('a previous/next block of another panel reads no lock', () => {
  const shown = read('weather', doc => {
    const icons = doc.querySelectorAll('[resource-path$="/switchblocklight.uxml"] [name=Locked]');
    assert.ok(icons.length > 0);
    for (const i of icons) i.setAttribute('data-vis', '1');
  });
  assert.deepEqual(lines(shown.els), lines(read('weather').els));
});

for (const f of PANELS) test(f + ' reads as recorded', () =>
  assert.deepEqual(lines(scrape(f)), fs.readFileSync(path.join(__dirname, 'expected', f + '.txt'), 'utf8').trim().split(/\r?\n/)));
