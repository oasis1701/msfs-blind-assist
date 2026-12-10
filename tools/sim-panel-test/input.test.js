'use strict';
// The panel reader's acting half: clickElement, setValue and handBackKeyboard, on the captured
// fixtures. Every press is asserted as the exact recorded calls, in order (run.js records clicks,
// scrollToIndex and the sliders' setValue in window.__presses, focus() calls in window.__focused).
const test = require('node:test');
const assert = require('node:assert/strict');
const { load } = require('./run');

const AGENT = 'coherent-sim-panel-agent.js';
const sleep = ms => new Promise(r => setTimeout(r, ms));

function read(fixture) {
  const loaded = load(fixture, AGENT);
  const r = JSON.parse(loaded.agent.scrape());
  assert.equal(r.ok, true, r.error);
  return Object.assign({ els: r.elements, A: loaded.agent }, loaded);
}
function find(els, text, controlType) {
  const hit = els.filter(e => e.text === text && (!controlType || e.controlType === controlType));
  assert.equal(hit.length, 1, text + ': ' + hit.length + ' items');
  return hit[0];
}
function findStart(els, prefix) {
  const hit = els.filter(e => (e.text || '').indexOf(prefix) === 0);
  assert.equal(hit.length, 1, prefix + ': ' + hit.length + ' items');
  return hit[0];
}
// The rows of a virtual list as the reader counts them: wrappers without "hide" that hold a part.
function domRows(list) {
  const ns = [];
  for (const w of list.querySelectorAll('[data-virtual-list-index]')) {
    if ((' ' + w.className + ' ').indexOf(' hide ') >= 0 || !w.querySelector('[resource-path]')) continue;
    ns.push(parseInt(w.getAttribute('data-virtual-list-index'), 10));
  }
  return { first: Math.min(...ns), last: Math.max(...ns), count: ns.length };
}
// Weather's AMSL/AGL dropdown (M4), and a stand-in for the sim opening and closing it: a click on
// the dropdown itself shows or hides its [name=List] (what differs between the fixtures weather
// and weather-dropdown-open).
function amslDropdown(document) {
  return document.querySelector('[name=Weather_Settings] [resource-path$="/dropdown.uxml"]');
}
function simulateOpenClose(document, dd) {
  const list = dd.querySelector('[name=List]');
  dd.addEventListener('click', e => {
    if (e.target !== dd) return;
    if (list.getAttribute('data-vis') === '1') list.removeAttribute('data-vis');
    else list.setAttribute('data-vis', '1');
  });
  return list;
}
function selectOf(els) {
  const hit = els.filter(e => e.controlType === 'select' && JSON.stringify(e.options) === '["AMSL","AGL"]');
  assert.equal(hit.length, 1);
  return hit[0];
}

// --- switches and buttons (M1) ---

test('ticking a switch is one click and no focus', () => {
  const { els, A, window } = read('weather');
  const e = find(els, 'Show 3D thermal', 'checkbox');
  assert.equal(A.setValue(e.idx, e.value === 'true' ? 'false' : 'true'), true);
  assert.equal(window.__presses.length, 1);
  assert.equal(window.__presses[0].indexOf('click:'), 0);
  assert.deepEqual(window.__presses, ['click:Toggleelement']);
  assert.deepEqual(window.__focused, []);
});

test('setting a switch to the state it has presses nothing', () => {
  const { els, A, window } = read('weather');
  const e = find(els, 'Show 3D thermal', 'checkbox');
  assert.equal(e.value, 'false');
  assert.equal(A.setValue(e.idx, 'false'), true);
  assert.deepEqual(window.__presses, []);
  assert.deepEqual(window.__focused, []);
});

test('a switch takes only true or false', () => {
  const { els, A, window } = read('weather');
  const e = find(els, 'Show 3D thermal', 'checkbox');
  assert.equal(A.setValue(e.idx, 'on'), false);
  assert.deepEqual(window.__presses, []);
});

test('a disabled or locked control refuses the press', () => {
  const { els, A, window, document } = read('weather');
  // Real time is disabled in the fixture itself (M9).
  const live = find(els, 'Real time', 'checkbox');
  assert.equal(live.disabled, true);
  assert.equal(A.setValue(live.idx, 'false'), false);

  const thermal = find(els, 'Show 3D thermal', 'checkbox');
  const tnode = document.querySelector('[data-sim-panel-idx="' + thermal.idx + '"]');
  tnode.visualFlags = Object.assign({}, tnode.visualFlags, { disabled: true });
  assert.equal(A.setValue(thermal.idx, 'true'), false);
  assert.equal(A.clickElement(thermal.idx), false);

  const add = find(els, 'Add');
  const anode = document.querySelector('[data-sim-panel-idx="' + add.idx + '"]');
  anode.visualFlags = Object.assign({}, anode.visualFlags, { locked: true });
  assert.equal(A.clickElement(add.idx), false);

  // A disabled box refuses a set as well, with no change event.
  const box = find(els, 'Pressure MSL', 'text');
  const input = document.querySelector('[data-sim-panel-idx="' + box.idx + '"]');
  const textbox = input.closest('[resource-path$="/textbox.uxml"]');
  textbox.visualFlags = Object.assign({}, textbox.visualFlags, { disabled: true });
  let changes = 0;
  document.addEventListener('change', () => changes++, true);
  assert.equal(A.setValue(box.idx, '30.00'), false);
  assert.equal(input.value, '29.92');
  assert.equal(changes, 0);

  assert.deepEqual(window.__presses, []);
  assert.deepEqual(window.__focused, []);
});

test('an idx the reader does not know refuses the press', () => {
  const { els, A, window } = read('weather');
  assert.equal(A.clickElement(els.length + 1), false);
  assert.equal(A.clickElement(0), false);
  assert.equal(A.setValue(els.length + 1, 'true'), false);
  assert.deepEqual(window.__presses, []);
});

test('a button press is one click', () => {
  const { els, A, window } = read('camera-accordion-open');
  const e = find(els, 'Reset position');
  assert.equal(A.clickElement(e.idx), true);
  assert.deepEqual(window.__presses, ['click:TextButton_Small_Reset']);
  assert.deepEqual(window.__focused, []);
});

test('a number box is never clicked', () => {
  const { els, A, window } = read('camera');
  const e = find(els, 'Zoom level', 'text');
  assert.equal(A.clickElement(e.idx), false);
  assert.deepEqual(window.__presses, []);
  assert.deepEqual(window.__focused, []);
});

test('previous and next act as M5 measured', () => {
  const { els, A, window } = read('weather');
  assert.equal(A.clickElement(find(els, 'Month December, previous').idx), true);
  assert.equal(A.clickElement(find(els, 'Month December, next').idx), true);
  assert.equal(A.clickElement(find(els, 'Time 3:04 AM, less').idx), true);
  assert.equal(A.clickElement(find(els, 'Time 3:04 AM, more').idx), true);
  assert.deepEqual(window.__presses, ['click:Switch_Left', 'click:Switch_Right',
    'click:IconButton_Squared_Less', 'click:IconButton_Squared_More']);
  assert.deepEqual(window.__focused, []);
});

// --- sliders (M2) and number boxes (M3) ---

test('a slider is set by the call M2 measured, with no focus', () => {
  const { els, A, window } = read('weather');
  // In a slider block: the block's setValue, once.
  assert.equal(A.setValue(find(els, 'Pressure MSL', 'range').idx, '29.5'), true);
  // A bare slider (the time): the slider's own commit call setValue(value, true).
  assert.equal(A.setValue(find(els, 'Time, minute of the day', 'range').idx, '200'), true);
  assert.deepEqual(window.__presses, ['setValue:Sliderblock:29.5', 'setValue:Sliderelement_Time:200,true']);
  assert.deepEqual(window.__focused, []);
});

test('a slider refuses text that is not a number', () => {
  const { els, A, window } = read('weather');
  const e = find(els, 'Pressure MSL', 'range');
  for (const t of ['', ' ', 'abc', '29,92', 'Infinity']) assert.equal(A.setValue(e.idx, t), false, JSON.stringify(t));
  assert.deepEqual(window.__presses, []);
});

test('a slider value is sent as typed, with no percent conversion', () => {
  const { els, A, window } = read('camera-accordion-open');
  const e = find(els, 'Freelook Speed', 'range');
  assert.equal(e.min, 10);
  assert.equal(e.max, 100);
  assert.equal(A.setValue(e.idx, '51'), true);
  assert.deepEqual(window.__presses, ['setValue:Sliderblock:51']);
});

test('a number box is set by the call M3 measured, with no focus', () => {
  const { els, A, window, document } = read('camera');
  const e = find(els, 'Zoom level', 'text');
  const input = document.querySelector('[data-sim-panel-idx="' + e.idx + '"]');
  const seen = [];
  document.addEventListener('change', ev => seen.push({ target: ev.target, bubbles: ev.bubbles, value: ev.target.value }), true);
  assert.equal(A.setValue(e.idx, '51'), true);
  assert.equal(input.value, '51');
  assert.equal(seen.length, 1);
  assert.equal(seen[0].target, input);
  assert.equal(seen[0].bubbles, true);
  assert.equal(seen[0].value, '51');
  assert.deepEqual(window.__presses, []);
  assert.deepEqual(window.__focused, []);
  assert.equal(document.activeElement, document.body);
});

test('a number box takes a decimal comma', () => {
  const { els, A, document } = read('weather');
  const e = find(els, 'Pressure MSL', 'text');
  const input = document.querySelector('[data-sim-panel-idx="' + e.idx + '"]');
  const values = [];
  document.addEventListener('change', ev => values.push(ev.target.value), true);
  assert.equal(A.setValue(e.idx, '29,92'), true);
  assert.equal(input.value, '29.92');
  assert.equal(A.setValue(e.idx, '30.01'), true);
  assert.deepEqual(values, ['29.92', '30.01']);
  // Two commas, or a comma beside a point, are not a decimal comma: refused, nothing sent.
  assert.equal(A.setValue(e.idx, '1,000.5'), false);
  assert.equal(A.setValue(e.idx, '1,0,0'), false);
  assert.equal(A.setValue(e.idx, 'abc'), false);
  assert.deepEqual(values, ['29.92', '30.01']);
});

// --- dropdowns (M4) ---

test('a dropdown choice is picked by the call M4 measured', async () => {
  const { els, A, window, document } = read('weather');
  const dd = amslDropdown(document);
  simulateOpenClose(document, dd);
  const e = selectOf(els);
  assert.equal(e.value, 'AGL');
  assert.equal(A.setValue(e.idx, 'AMSL'), true);
  // The open click at once; the row's click after 100 ms; nothing else.
  assert.deepEqual(window.__presses, ['click:Dropdown']);
  await sleep(250);
  assert.deepEqual(window.__presses, ['click:Dropdown', 'click:Dropdownlistitem']);
  const row = document.querySelector('[data-virtual-list-index="0"] [resource-path$="/dropdownlistitem.uxml"]');
  assert.ok(row);
  assert.deepEqual(window.__focused, []);
  await sleep(450);
});

test('a dropdown pick opens, presses the row and leaves the dropdown closed', async () => {
  const { els, A, window, document } = read('weather');
  const dd = amslDropdown(document);
  const list = simulateOpenClose(document, dd);
  const rowClicks = [];
  document.addEventListener('click', ev => {
    if (ev.target.getAttribute('name') === 'Dropdownlistitem') {
      rowClicks.push(ev.target.closest('[data-virtual-list-index]').getAttribute('data-virtual-list-index'));
    }
  }, true);
  // The fixture "weather" shows AGL, so the pick that sends is AMSL.
  assert.equal(A.setValue(selectOf(els).idx, 'AMSL'), true);
  assert.deepEqual(window.__presses, ['click:Dropdown']);
  assert.equal(list.getAttribute('data-vis'), '1');
  await sleep(50);
  assert.deepEqual(window.__presses, ['click:Dropdown']);
  await sleep(150);   // ~200 ms: the row was pressed at ~100 ms
  assert.deepEqual(window.__presses, ['click:Dropdown', 'click:Dropdownlistitem']);
  assert.deepEqual(rowClicks, ['0']);
  await sleep(200);   // ~400 ms: the close waits 400 ms after the row's click
  assert.deepEqual(window.__presses, ['click:Dropdown', 'click:Dropdownlistitem']);
  await sleep(250);   // ~650 ms: still open, so one click closed it
  assert.deepEqual(window.__presses, ['click:Dropdown', 'click:Dropdownlistitem', 'click:Dropdown']);
  assert.equal(list.getAttribute('data-vis'), null);
  assert.deepEqual(window.__focused, []);
});

test('a dropdown the page closes itself after the pick gets no second click', async () => {
  const { els, A, window, document } = read('weather');
  const dd = amslDropdown(document);
  const list = simulateOpenClose(document, dd);
  document.addEventListener('click', ev => {
    if (ev.target.getAttribute('name') === 'Dropdownlistitem') list.removeAttribute('data-vis');
  }, true);
  assert.equal(A.setValue(selectOf(els).idx, 'AMSL'), true);
  await sleep(650);
  assert.deepEqual(window.__presses, ['click:Dropdown', 'click:Dropdownlistitem']);
});

test('an open dropdown is not clicked open again', async () => {
  const { els, A, window } = read('weather-dropdown-open');
  assert.equal(A.setValue(selectOf(els).idx, 'AMSL'), true);
  assert.deepEqual(window.__presses, []);
  await sleep(200);
  assert.deepEqual(window.__presses, ['click:Dropdownlistitem']);
  await sleep(450);
  // The fixture's list stays shown (nothing here closes it), so the reader closes it.
  assert.deepEqual(window.__presses, ['click:Dropdownlistitem', 'click:Dropdown']);
});

test('picking the choice already shown sends nothing', async () => {
  const { els, A, window } = read('weather');
  assert.equal(A.setValue(selectOf(els).idx, 'AGL'), true);
  await sleep(650);
  assert.deepEqual(window.__presses, []);
});

test('a choice the dropdown lacks, or one unavailable, is refused', async () => {
  const { A, window, document } = read('weather');
  const dd = amslDropdown(document);
  dd.manipulator.m_virtualFetcher.m_arrayData[0].payload.disabled = true;
  A._dirty = true;
  const r = JSON.parse(A.scrape());
  const e = r.elements.filter(x => x.controlType === 'select' && x.value === 'AGL')[0];
  assert.deepEqual(e.options, ['AMSL (unavailable)', 'AGL']);
  assert.equal(A.setValue(e.idx, 'AMSL'), false);
  assert.equal(A.setValue(e.idx, 'AMSL (unavailable)'), false);
  assert.equal(A.setValue(e.idx, 'Feet'), false);
  await sleep(250);
  assert.deepEqual(window.__presses, []);
});

test('a dropdown row that never comes is scrolled to once, and the dropdown left closed', async () => {
  const { A, window, document } = read('weather');
  const dd = amslDropdown(document);
  const list = simulateOpenClose(document, dd);
  dd.querySelector('[data-virtual-list-index="0"]').remove();
  A._dirty = true;
  const r = JSON.parse(A.scrape());
  const e = r.elements.filter(x => x.controlType === 'select' && x.value === 'AGL')[0];
  const choice = e.options[0];   // read from the data, the row being gone
  assert.equal(A.setValue(e.idx, choice), true);
  await sleep(250);
  assert.deepEqual(window.__presses, ['click:Dropdown', 'scrollToIndex:0']);
  await sleep(700);   // ~950 ms: still looking
  assert.deepEqual(window.__presses, ['click:Dropdown', 'scrollToIndex:0']);
  await sleep(350);   // ~1300 ms: gave up after 1 s and closed what it opened
  assert.deepEqual(window.__presses, ['click:Dropdown', 'scrollToIndex:0', 'click:Dropdown']);
  assert.equal(list.getAttribute('data-vis'), null);
});

test('a choice whose option text is the data\'s title is picked while its row shows another text', async () => {
  const { agent: A, window, document } = load('weather', AGENT);
  const dd = amslDropdown(document);
  simulateOpenClose(document, dd);
  // At the scrape row 0 shows nothing, so its option reads as the data's title.
  const span = dd.querySelector('[data-virtual-list-index="0"] [name=Title] span');
  span.firstChild.nodeValue = '';
  const els = JSON.parse(A.scrape()).elements;
  const e = els.filter(x => x.controlType === 'select' && x.value === 'AGL')[0];
  assert.deepEqual(e.options, ['TT:MENU.WEATHER_PRESETS_AMSL', 'AGL']);
  // By the pick the row shows its translated text: the guard is the data, not the row's text.
  span.firstChild.nodeValue = 'AMSL';
  assert.equal(A.setValue(e.idx, 'TT:MENU.WEATHER_PRESETS_AMSL'), true);
  await sleep(650);
  assert.deepEqual(window.__presses, ['click:Dropdown', 'click:Dropdownlistitem', 'click:Dropdown']);
});

test('a pick after the dropdown\'s data changed is refused, and the next scrape is a full pass', async () => {
  const { els, A, window, document } = read('weather');
  const dd = amslDropdown(document);
  A._obs.disconnect();
  dd.manipulator.m_virtualFetcher.m_arrayData[0].payload.title = 'TT:MENU.SOMETHING_ELSE';
  assert.equal(A.setValue(selectOf(els).idx, 'AMSL'), false);
  // A choice count that changed refuses as well.
  dd.manipulator.m_virtualFetcher.m_arrayData[0].payload.title = 'TT:MENU.WEATHER_PRESETS_AMSL';
  dd.manipulator.m_virtualFetcher.m_arrayData.push({ index: 2, payload: { title: 'TT:X' } });
  A._dirty = false;
  assert.equal(A.setValue(selectOf(els).idx, 'AMSL'), false);
  assert.equal(A._dirty, true);
  await sleep(250);
  assert.deepEqual(window.__presses, []);
  const next = JSON.parse(A.scrape());
  assert.equal(next.unchanged, undefined);
  assert.ok(next.elements.length > 0);
});

test('a dropdown row still loading is waited for, not scrolled to', async () => {
  const { els, A, window, document } = read('weather');
  const dd = amslDropdown(document);
  simulateOpenClose(document, dd);
  const w = dd.querySelector('[data-virtual-list-index="0"]');
  w.className += ' loading';
  assert.equal(A.setValue(selectOf(els).idx, 'AMSL'), true);
  await sleep(250);
  assert.deepEqual(window.__presses, ['click:Dropdown']);
  w.className = w.className.replace(' loading', '');
  await sleep(150);
  assert.deepEqual(window.__presses, ['click:Dropdown', 'click:Dropdownlistitem']);
  await sleep(450);
  assert.deepEqual(window.__presses, ['click:Dropdown', 'click:Dropdownlistitem', 'click:Dropdown']);
});

// --- one pick at a time ---

// The presets dropdown (the other select in Weather), and a stand-in for a pick taking effect: a
// row's click shows the row's text as the dropdown's choice.
function presetsDropdown(document) {
  return [...document.querySelectorAll('[resource-path$="/dropdown.uxml"]')].filter(d => d !== amslDropdown(document))[0];
}
function simulatePickShown(dd) {
  const shown = [...dd.querySelectorAll('[name=Title]')].filter(t => !t.closest('[name=List]'))[0];
  dd.addEventListener('click', e => {
    if (e.target.getAttribute('name') !== 'Dropdownlistitem') return;
    shown.textContent = e.target.querySelector('[name=Title] .marquee__content').textContent;
  });
}
function rowClickRecorder(document) {
  const rows = [];
  document.addEventListener('click', ev => {
    if (ev.target.getAttribute('name') === 'Dropdownlistitem') {
      rows.push(ev.target.closest('[data-virtual-list-index]').getAttribute('data-virtual-list-index'));
    }
  }, true);
  return rows;
}

test('picks arrowed through one after another: the first runs, the last waits, the one between is dropped', async () => {
  const { els, A, window, document } = read('weather');
  const dd = presetsDropdown(document);
  const list = simulateOpenClose(document, dd);
  simulatePickShown(dd);
  const rows = rowClickRecorder(document);
  const e = els.filter(x => x.controlType === 'select' && x.value === 'Clear skies')[0];
  assert.equal(A.setValue(e.idx, 'Few clouds'), true);
  await sleep(50);
  assert.equal(A.setValue(e.idx, 'Scattered clouds'), true);
  await sleep(50);
  assert.equal(A.setValue(e.idx, 'Broken clouds'), true);
  await sleep(450);   // ~550 ms: the first has closed its dropdown and the third has opened it
  assert.deepEqual(window.__presses, ['click:Dropdown', 'click:Dropdownlistitem', 'click:Dropdown', 'click:Dropdown']);
  await sleep(600);   // ~1150 ms: the third has ended
  assert.deepEqual(window.__presses, ['click:Dropdown', 'click:Dropdownlistitem', 'click:Dropdown',
    'click:Dropdown', 'click:Dropdownlistitem', 'click:Dropdown']);
  assert.deepEqual(rows, ['2', '4']);
  assert.equal(list.getAttribute('data-vis'), null);
  assert.deepEqual(window.__focused, []);
});

test('a waiting pick for the choice the running one just made sends nothing', async () => {
  const { els, A, window, document } = read('weather');
  const dd = amslDropdown(document);
  simulateOpenClose(document, dd);
  simulatePickShown(dd);
  const e = selectOf(els);
  assert.equal(A.setValue(e.idx, 'AMSL'), true);
  await sleep(50);
  assert.equal(A.setValue(e.idx, 'AMSL'), true);
  await sleep(1100);
  assert.deepEqual(window.__presses, ['click:Dropdown', 'click:Dropdownlistitem', 'click:Dropdown']);
});

test('one pick at a time across dropdowns, and a waiting pick whose dropdown is gone sends nothing', async () => {
  const { els, A, window, document } = read('weather');
  const amsl = amslDropdown(document), presets = presetsDropdown(document);
  simulateOpenClose(document, amsl);
  simulateOpenClose(document, presets);
  const rows = rowClickRecorder(document);
  const p = els.filter(x => x.controlType === 'select' && x.value === 'Clear skies')[0];
  assert.equal(A.setValue(selectOf(els).idx, 'AMSL'), true);
  await sleep(50);
  assert.equal(A.setValue(p.idx, 'Few clouds'), true);   // waits for the AMSL pick
  await sleep(500);   // ~550 ms: AMSL done, the preset pick started
  await sleep(600);   // ~1150 ms: the preset pick done
  assert.deepEqual(window.__presses, ['click:Dropdown', 'click:Dropdownlistitem', 'click:Dropdown',
    'click:Dropdown', 'click:Dropdownlistitem', 'click:Dropdown']);
  assert.deepEqual(rows, ['0', '2']);

  // Now a preset pick runs, an AMSL pick waits, and the AMSL dropdown leaves the page.
  window.__presses.length = 0;
  rows.length = 0;
  assert.equal(A.setValue(p.idx, 'Scattered clouds'), true);
  await sleep(50);
  assert.equal(A.setValue(selectOf(els).idx, 'AMSL'), true);
  amsl.remove();
  await sleep(1100);
  assert.deepEqual(window.__presses, ['click:Dropdown', 'click:Dropdownlistitem', 'click:Dropdown']);
  assert.deepEqual(rows, ['3']);
});

// --- list rows and paging (M7) ---

test('a list row that changed since the scrape refuses the press', () => {
  const { els, A, window, document } = read('camera-accordion-open');
  const e = find(els, 'MCDU (Captain)');
  const node = document.querySelector('[data-sim-panel-idx="' + e.idx + '"]');
  // The observer would mark the reader dirty by itself; without it, only the refusal does.
  A._obs.disconnect();
  const walker = document.createTreeWalker(node, 4);
  let t = walker.nextNode();
  while (t && t.nodeValue.indexOf('MCDU (Captain)') < 0) t = walker.nextNode();
  assert.ok(t);
  t.nodeValue = t.nodeValue.replace('MCDU (Captain)', 'Quickview');
  assert.equal(A.clickElement(e.idx), false);
  assert.deepEqual(window.__presses, []);
  const next = JSON.parse(A.scrape());
  assert.equal(next.unchanged, undefined);
  assert.ok(next.elements.some(x => x.text === 'Quickview'));
});

test('a list row keeps its shown text, so a state word does not refuse its press', () => {
  const { els, A, window, document } = read('camera-accordion-open');
  const e = find(els, 'Instrument (expanded)');
  assert.deepEqual(A._rowOf[e.idx], { index: 1, text: 'Instrument' });
  // The state flips (the press itself would), the shown text stays "Instrument".
  document.querySelector('[data-sim-panel-idx="' + e.idx + '"]').manipulator.isWrapped = true;
  assert.equal(A.clickElement(e.idx), true);
  assert.deepEqual(window.__presses, ['click:Accordion_Empty']);
});

test('Later rows scrolls to the row after the last one', async () => {
  const { els, A, window, document } = read('camera-accordion-open');
  const rows = domRows(document.querySelector('virtual-list-v2'));
  const later = findStart(els, 'Later rows');
  assert.equal(later.disabled, false);
  assert.equal(A.clickElement(later.idx), true);
  assert.deepEqual(window.__presses, ['scrollToIndex:' + (rows.last + 1)]);
  assert.deepEqual(window.__presses, ['scrollToIndex:12']);
  assert.deepEqual(window.__focused, []);
  // Held for 500 ms (M7: the rows arrive within 465 ms), then a full pass.
  assert.deepEqual(JSON.parse(A.scrape()), { ok: true, unchanged: true });
  await sleep(300);
  assert.deepEqual(JSON.parse(A.scrape()), { ok: true, unchanged: true });
  await sleep(250);
  const r = JSON.parse(A.scrape());
  assert.equal(r.unchanged, undefined);
  assert.equal(r.ok, true);
  assert.ok(r.elements.length > 0);
});

test('Earlier rows scrolls back by half of what is shown', () => {
  const { els, A, window, document } = read('camera-accordion-scrolled');
  const rows = domRows(document.querySelector('virtual-list-v2'));
  const earlier = findStart(els, 'Earlier rows');
  assert.equal(earlier.disabled, false);
  assert.equal(A.clickElement(earlier.idx), true);
  const n = Math.max(0, rows.first - Math.max(1, Math.floor(rows.count / 2)));
  assert.deepEqual(window.__presses, ['scrollToIndex:' + n]);
  assert.deepEqual(window.__presses, ['scrollToIndex:11']);
  assert.deepEqual(window.__focused, []);
});

test('a paging button works from the rows in the DOM at the press, not at the scrape', () => {
  const { els, A, window, document } = read('camera-accordion-open');
  const later = findStart(els, 'Later rows');
  const list = document.querySelector('virtual-list-v2');
  // The last row in the DOM goes away after the scrape: Later goes to the row after the new last.
  list.querySelector('[data-virtual-list-index="11"]').className += ' hide';
  assert.equal(A.clickElement(later.idx), true);
  assert.deepEqual(window.__presses, ['scrollToIndex:11']);
});

test('a paging button at its end sends nothing', () => {
  const open = read('camera-accordion-open');
  assert.equal(findStart(open.els, 'Earlier rows').disabled, true);
  assert.equal(open.A.clickElement(findStart(open.els, 'Earlier rows').idx), false);
  assert.deepEqual(open.window.__presses, []);

  const scrolled = read('camera-accordion-scrolled');
  assert.equal(findStart(scrolled.els, 'Later rows').disabled, true);
  assert.equal(scrolled.A.clickElement(findStart(scrolled.els, 'Later rows').idx), false);
  assert.deepEqual(scrolled.window.__presses, []);
  // No hold either: the next scrape is answered as usual.
  assert.equal(JSON.parse(scrolled.A.scrape()).unchanged, true);
});

// --- handing the keyboard back ---

test('after the reader\'s own press a focused field is blurred', async () => {
  const { els, A, window, document } = read('camera');
  const input = document.querySelector('[data-sim-panel-idx="' + find(els, 'Zoom level', 'text').idx + '"]');
  window.__focusDirectly(input);
  assert.equal(document.activeElement, input);
  assert.equal(A.clickElement(find(els, 'Reset position').idx), true);
  await sleep(450);
  assert.equal(document.activeElement, document.body);
  assert.deepEqual(window.__focused, []);
});

test('a field focused again soon after the press is blurred again', async () => {
  const { els, A, window, document } = read('camera');
  const input = document.querySelector('[data-sim-panel-idx="' + find(els, 'Zoom level', 'text').idx + '"]');
  assert.equal(A.clickElement(find(els, 'Reset position').idx), true);
  await sleep(50);
  window.__focusDirectly(input);
  await sleep(150);   // the 150 ms blur
  assert.equal(document.activeElement, document.body);
  window.__focusDirectly(input);
  await sleep(250);   // the 400 ms blur
  assert.equal(document.activeElement, document.body);
});

test('only the first scrape hands the keyboard back', async () => {
  const loaded = load('camera', AGENT);
  const { window, document, agent: A } = loaded;
  const input = document.querySelector('[name=Panel_Camera] input') || document.querySelector('input');
  window.__focusDirectly(input);
  assert.equal(document.activeElement, input);
  assert.equal(JSON.parse(A.scrape()).ok, true);
  assert.equal(document.activeElement, document.body);
  await sleep(450);   // past the first scrape's last blur
  window.__focusDirectly(input);
  A._dirty = true;
  const r = JSON.parse(A.scrape());
  assert.equal(r.unchanged, undefined);   // a full pass
  await sleep(450);
  assert.equal(document.activeElement, input);
  assert.deepEqual(window.__focused, []);
});

test('a field outside the panel is left alone', () => {
  const { A, window, document } = read('camera');
  const outside = document.createElement('input');
  document.body.appendChild(outside);
  window.__focusDirectly(outside);
  A.handBackKeyboard();
  assert.equal(document.activeElement, outside);
});
