'use strict';
const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('fs');
const path = require('path');
const { load, scrape, lines } = require('./run');

const AGENT = 'coherent-sim-panel-agent.js';
const ATTR = 'data-sim-panel-idx';
const PANELS = ['custom-toolbar', 'communication', 'camera', 'camera-accordion-open', 'camera-accordion-scrolled', 'weather', 'weather-dropdown-open',
  'basic-controls'];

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
// Basic controls' assignment browser, left out by name (TBAR-14).
const BROWSER_PARTS = ['controls_content', 'controls_description', 'controls_details', 'controls_curves'];
// The nearest part an element sits in (itself excluded), as the reader's A.ownerPart.
function ownerPart(el) {
  for (let n = el.parentElement; n; n = n.parentElement) if (n.getAttribute && part(n)) return n;
  return null;
}
// Inside a settings menu of Basic controls: a tooltip_buttons part that sits in a controls_settings
// part (TBAR-14). Communication's own tooltip_buttons is not one.
function inSettingsMenu(el) {
  for (let n = el; n; n = n.parentElement) {
    if (n.getAttribute && part(n) === 'tooltip_buttons') {
      for (let m = n.parentElement; m; m = m.parentElement) if (m.getAttribute && part(m) === 'controls_settings') return true;
    }
  }
  return false;
}
// A device's or a preset line's settings button (TBAR-14).
function isSettingsButton(el) {
  const o = el.getAttribute('name') === 'IconButton_Squared_Settings' && ownerPart(el);
  return !!o && (part(o) === 'controls_device' || part(o) === 'controls_preset');
}
// Every text the page renders, outside the parts left out by name (TBAR-8: the panel header and
// Weather's layer editor; TBAR-14: Basic controls' browser and settings menus): a text node whose
// element is rendered.
function renderedTexts(document, keepLeftOut) {
  const out = [];
  const walker = document.createTreeWalker(document.querySelector('ui-panel'), 4);
  for (let t = walker.nextNode(); t; t = walker.nextNode()) {
    const el = t.parentElement;
    const s = t.nodeValue.replace(/\s+/g, ' ').trim();
    if (s.length < 2 || !el || el.getAttribute('data-vis') !== '1') continue;
    if (!keepLeftOut && ['panel_header', 'weather_tool', 'weather_clouds', 'weather_winds'].concat(BROWSER_PARTS).some(p => insidePart(el, p))) continue;
    if (!keepLeftOut && inSettingsMenu(el)) continue;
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
  for (const name of ['Real time', 'Live Weather', 'Show 3D thermal']) assert.ok(L.some(l => l.indexOf('/checkbox|' + name) === 0), name);
  assert.ok(L.indexOf('tab|Custom (selected)') >= 0 || L.indexOf('tab|Live (selected)') >= 0);
  assert.ok(L.some(l => l.indexOf('/range|Pressure MSL') === 0));
  assert.ok(L.some(l => l.indexOf('/text|Pressure MSL=') === 0));
});

test('a switch reads checked and unavailable from the framework state', () => {
  const { els, node } = read('weather');
  for (const name of ['Real time', 'Show 3D thermal']) {
    const e = find(els, name).filter(x => x.controlType === 'checkbox');
    assert.equal(e.length, 1, name);
    const el = node(e[0]);
    assert.equal(part(el), 'toggleelement', name);
    assert.equal(e[0].value, String(el.manipulator.isToggled), name);
    assert.equal(e[0].disabled, !!el.visualFlags.disabled, name);
  }
  // The fixture's own state: real time is on and disabled, the thermals off and free.
  const real = find(els, 'Real time')[0], thermal = find(els, 'Show 3D thermal')[0];
  assert.deepEqual([real.value, real.disabled, thermal.value, thermal.disabled], ['true', true, 'false', false]);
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
  const pick = f => read(f).els.filter(e => e.controlType === 'select');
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
  const others = read('weather-dropdown-open').els.filter(e => e.controlType !== 'select');
  for (const o of amgl.options) assert.equal(others.filter(e => (e.text || '').indexOf(o) >= 0).length, 0, o);
  assert.equal(read('weather-dropdown-open').els.length, read('weather').els.length);
});

test('a choice the data marks disabled reads as unavailable', () => {
  const { els } = read('weather', doc => {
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
    dropdowns(doc).amgl.manipulator.m_virtualFetcher.m_arrayData[1].payload.disabled = true;
  });
  const amgl = selects(els)[1];
  assert.deepEqual(amgl.options, ['AMSL', 'AGL (unavailable)']);
  assert.equal(amgl.value, 'AGL (unavailable)');
});

test('the current choice is the one the dropdown\'s data marks', () => {
  const value = before => selects(read('weather', doc => before(dropdowns(doc).amgl)).els)[1].value;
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
  const amgl = before => selects(read('weather', doc => { const dd = dropdowns(doc).amgl; unmarked(dd); before(dd); }).els)[1];
  assert.equal(amgl(() => {}).value, 'AGL');
  const off = amgl(dd => { dd.manipulator.m_virtualFetcher.m_arrayData[1].payload.disabled = true; });
  assert.deepEqual([off.options, off.value], [['AMSL', 'AGL (unavailable)'], 'AGL (unavailable)']);
  // A shown text no choice reads as: the value is that text as it is.
  assert.equal(amgl(dd => { shownTitle(dd).textContent = 'Feet'; }).value, 'Feet');
});

test('the two clock lines carry a key each', () => {
  const { els } = read('weather');
  assert.deepEqual(els.filter(e => e.kind === 'static' && e.key).map(e => [e.text, e.key]),
    [['3:04 AM UTC+2', 'clock:Time'], ['1:04 AM UTC', 'clock:TimeUTC']]);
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

test('a slider reads its own numbers, its number box beside it', () => {
  const { els, node } = read('camera');
  const speed = find(els, 'Freelook Speed');
  assert.deepEqual(speed.map(e => e.controlType), ['range', 'text']);
  // The slider's own position (46) on the slider's own step (1): coarser than the two decimals its
  // box shows (45.56), and one arrow key in the window moves what the sim's slider moves.
  assert.deepEqual([speed[0].value, speed[0].min, speed[0].max, speed[0].step], ['46', 10, 100, 1]);
  assert.equal(speed[1].value, '45.56');
  assert.equal(node(speed[1]).tagName, 'INPUT');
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
  // The value is the slider's own minute, as 24-hour hours and minutes, never the clock text.
  const at = m => find(read('weather', doc => { doc.querySelector('[name=Sliderelement_Time]').manipulator.m_nValue = m; }).els,
    'Local time, hours and minutes')[0].value;
  assert.equal(at(0), '00:00');
  assert.equal(at(1439), '23:59');
  assert.equal(at(929.6), '15:30');
  assert.equal(at('184'), '');
  assert.equal(at(undefined), '');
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
    const { els, node } = read(f);
    els.forEach((e, i) => {
      if (e.controlType !== 'range') return;
      const box = els[i + 1] && els[i + 1].controlType === 'text' && els[i + 1].text === e.text ? els[i + 1] : null;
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
  // Weather's two noisy sliders read with their boxes' precision.
  const w = read('weather').els;
  for (const name of ['Temperature MSL', 'Pressure MSL']) {
    const pair = find(w, name);
    assert.deepEqual(pair.map(e => e.controlType), ['range', 'text'], name);
    assert.equal(decimals(pair[0].value), decimals(pair[1].value), name);
  }
  assert.deepEqual(find(w, 'Temperature MSL').map(e => e.value), ['59', '59']);
  assert.deepEqual(find(w, 'Pressure MSL').map(e => e.value), ['29.92', '29.92']);
  // A box showing "0.00" keeps its two decimals: the grid steps by 0.01.
  const p = find(w, 'Precipitation')[0];
  assert.deepEqual([p.value, p.min, p.max, p.step], ['0', 0, 1.18, 0.01]);
});

test('a number box is unavailable from its parts\' visual flags', () => {
  const { els } = read('camera', doc => {
    const zoom = [].find.call(doc.querySelectorAll('[resource-path$="/settingline.uxml"]'), l => l.manipulator.m_id === 'TT:GAME.PANEL_CAMERA_ZOOM_LEVEL');
    zoom.querySelector('[resource-path$="/textbox.uxml"]').visualFlags.locked = true;
  });
  assert.deepEqual(find(els, 'Zoom level').map(e => e.disabled), [false, true]);
});

test('an accordion header says whether it is open', () => {
  const open = lines(scrape('camera-accordion-open'));
  assert.ok(open.indexOf('button|Pilot (collapsed)') >= 0);
  assert.ok(open.indexOf('button|Instrument (expanded)') >= 0);
  assert.ok(lines(scrape('camera')).indexOf('button|Instrument (collapsed)') >= 0);
});

test('an icon button is named from its part name, else its icon, numbered under one heading', () => {
  const L = lines(scrape('weather'));
  for (const l of ['button|Quick Save [dim]', 'button|Save [dim]', 'button|Settings [dim]', 'button|Trash [dim]'])
    assert.ok(L.indexOf(l) >= 0, l);
  // A bare IconButton_Squared is named by its icon, numbered under its heading. The fixtures' only
  // ones sit in Weather's layer editor, which is left out (TBAR-8): renamed to an unknown part here,
  // so that it is read like any part the reader does not know.
  const { els } = read('weather', doc => {
    for (const t of doc.querySelectorAll('[resource-path$="/weather_tool.uxml"]')) t.setAttribute('resource-path', 'x/unknown.uxml');
  });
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
    assert.deepEqual(L.slice(at + 1, at + 7), ['/select|Dropdown=Clear skies', 'button|Quick Save [dim]', 'button|Save [dim]',
      'button|Settings [dim]', 'button|Trash [dim]', 'heading|Settings'], f);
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
  assert.deepEqual(heads('weather'), ['Time/2', 'Weather/2', 'Settings/2']);
  assert.deepEqual(heads('weather-dropdown-open'), heads('weather'));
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

// --- Basic controls: the device list and the preset lines only (TBAR-14, TBAR-15) ---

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
  assert.deepEqual(specific(), [['static', 'Specific Sample Aircraft controls (0): None', false]]);
  const two = specific(doc => { presetBlock(presetLines(doc)[2]).manipulator.datas = ['TT:GENERIC.NONE', 'Keyboard 2024 Planes']; });
  assert.deepEqual(two, [['button', 'Specific Sample Aircraft controls (0): None, previous', true],
    ['button', 'Specific Sample Aircraft controls (0): None, next', true]]);
  const unknown = specific(doc => { delete presetBlock(presetLines(doc)[2]).manipulator.datas; });
  assert.deepEqual(unknown, two);
});

for (const f of PANELS) test(f + ' reads as recorded', () =>
  assert.deepEqual(lines(scrape(f)), fs.readFileSync(path.join(__dirname, 'expected', f + '.txt'), 'utf8').trim().split(/\r?\n/)));
