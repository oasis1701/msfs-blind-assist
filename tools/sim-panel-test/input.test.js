'use strict';
// The panel reader's acting half: clickElement, setValue and handBackKeyboard, on the captured
// fixtures. Every press is asserted as the exact recorded calls, in order (run.js records clicks,
// scrollToIndex and the sliders' setValue in window.__presses, focus() calls in window.__focused).
const test = require('node:test');
const assert = require('node:assert/strict');
const { load } = require('./run');

const AGENT = 'coherent-sim-panel-agent.js';
const TIME = 'Local time, hours and minutes';
const sleep = ms => new Promise(r => setTimeout(r, ms));

function read(fixture, before) {
  const loaded = load(fixture, AGENT);
  if (before) before(loaded.document);
  const r = JSON.parse(loaded.agent.scrape());
  assert.equal(r.ok, true, r.error);
  return Object.assign({ els: r.elements, A: loaded.agent }, loaded);
}
// Weather's Settings section is left out (TBAR-8), and its controls still serve the tests of how
// any slider or dropdown is set: renamed to a part the reader does not know, the section reads
// like one. Pass it to read() as its "before".
function withSettings(document) {
  for (const s of document.querySelectorAll('[resource-path$="/weather_settings.uxml"]')) s.setAttribute('resource-path', 'x/unknown.uxml');
}
// A slider block reads as its slider alone; only a block that shows no slider reads its number box
// (the sim's own option, m_sliderData.visibleSlider). The number box tests hide every block's
// slider, Weather's Settings section included. Pass it to read() as its "before".
function boxesOnly(document) {
  withSettings(document);
  for (const s of document.querySelectorAll('[resource-path$="/sliderblock.uxml"] [resource-path$="/sliderelement.uxml"]')) s.removeAttribute('data-vis');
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
  const e = find(els, 'Live Weather', 'checkbox');
  assert.equal(A.setValue(e.idx, e.value === 'true' ? 'false' : 'true'), true);
  assert.equal(window.__presses.length, 1);
  assert.equal(window.__presses[0].indexOf('click:'), 0);
  assert.deepEqual(window.__presses, ['click:Toggleelement_Live']);
  assert.deepEqual(window.__focused, []);
});

test('setting a switch to the state it has presses nothing', () => {
  const { els, A, window } = read('weather');
  const e = find(els, 'Live Weather', 'checkbox');
  assert.equal(e.value, 'false');
  assert.equal(A.setValue(e.idx, 'false'), true);
  assert.deepEqual(window.__presses, []);
  assert.deepEqual(window.__focused, []);
});

test('a switch takes only true or false', () => {
  const { els, A, window } = read('weather');
  const e = find(els, 'Live Weather', 'checkbox');
  assert.equal(A.setValue(e.idx, 'on'), false);
  assert.deepEqual(window.__presses, []);
});

test('a disabled or locked control refuses the press', () => {
  const { els, A, window, document } = read('weather', boxesOnly);
  // Real time is disabled in the fixture itself (M9).
  const live = find(els, 'Real time', 'checkbox');
  assert.equal(live.disabled, true);
  assert.equal(A.setValue(live.idx, 'false'), false);

  const weather = find(els, 'Live Weather', 'checkbox');
  const tnode = document.querySelector('[data-sim-panel-idx="' + weather.idx + '"]');
  tnode.visualFlags = Object.assign({}, tnode.visualFlags, { disabled: true });
  assert.equal(A.setValue(weather.idx, 'true'), false);
  assert.equal(A.clickElement(weather.idx), false);

  const more = find(els, 'Time 3:04 AM, more');
  const mnode = document.querySelector('[data-sim-panel-idx="' + more.idx + '"]');
  mnode.visualFlags = Object.assign({}, mnode.visualFlags, { locked: true });
  assert.equal(A.clickElement(more.idx), false);

  // A disabled box refuses a set as well, with no change event.
  const box = find(els, 'Pressure MSL', 'text');   // read with withSettings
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
  const { els, A, window } = read('camera', boxesOnly);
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

// --- Basic controls: a device and a preset step (TBAR-18) ---

// The shown preset lines of Basic controls, in order: General, Airplanes, the aircraft's own.
function presetLine(document, n) {
  return [...document.querySelectorAll('[resource-path$="/controls_preset.uxml"]')].filter(p => p.getAttribute('data-vis') === '1')[n];
}
const AIRPLANES_NEXT = 'Airplanes controls (4): Keyboard Airplanes Default, next';

test('a preset step is one click on its own arrow, nothing focused', () => {
  const { els, A, window, document } = read('basic-controls');
  const targets = [];
  document.addEventListener('click', e => targets.push(e.target), true);
  assert.equal(A.clickElement(find(els, AIRPLANES_NEXT).idx), true);
  assert.deepEqual(window.__presses, ['click:Switch_Right']);
  assert.deepEqual(targets, [presetLine(document, 1).querySelector('[name=Switch_Right]')]);
  assert.deepEqual(window.__focused, []);
});

// The shown device parts of Basic controls, in order: Mouse, Keyboard, then the controllers.
function devicePart(document, n) {
  return [...document.querySelectorAll('[resource-path$="/controls_device.uxml"]')].filter(p => p.getAttribute('data-vis') === '1')[n];
}

test('a device press is one click on its button', () => {
  const { els, A, window, document } = read('basic-controls');
  const targets = [];
  document.addEventListener('click', e => targets.push(e.target), true);
  assert.equal(A.clickElement(find(els, 'Mouse').idx), true);
  assert.deepEqual(window.__presses, ['click:TextButton_Medium_Device_1']);
  assert.deepEqual(targets, [devicePart(document, 0).querySelector('[name=TextButton_Medium_Device_1]')]);
  assert.deepEqual(window.__focused, []);
});

test('a preset arrow is judged by its own flags only', () => {
  const off = read('basic-controls');
  const arrow = presetLine(off.document, 1).querySelector('[name=Switch_Right]');
  arrow.visualFlags = Object.assign({}, arrow.visualFlags, { disabled: true });
  assert.equal(off.A.clickElement(find(off.els, AIRPLANES_NEXT).idx), false);
  assert.deepEqual(off.window.__presses, []);
  // A flag on the block refuses nothing: the arrow is still pressed. (The sim's lock on a preset
  // is an icon in the block, M17, and its arrows stay pressable.)
  const locked = read('basic-controls');
  const block = presetLine(locked.document, 1).querySelector('[resource-path$="/switchblocklight.uxml"]');
  block.visualFlags = Object.assign({}, block.visualFlags, { locked: true });
  assert.equal(locked.A.clickElement(find(locked.els, AIRPLANES_NEXT).idx), true);
  assert.deepEqual(locked.window.__presses, ['click:Switch_Right']);
  assert.deepEqual(locked.window.__focused, []);
});

// --- Basic controls: the sim loading (TBAR-19) and a step's answer (TBAR-20), as measured (M17) ---

const tick = () => new Promise(r => setImmediate(r));
// Waits until cond() holds, for 2 seconds at most.
async function until(cond) {
  for (let i = 0; i < 100 && !cond(); i++) await sleep(20);
  assert.ok(cond(), 'not reached within 2 seconds');
}
const isPresetItem = e => /controls \(\d+\)/.test(e.text);

// A stand-in for the sim loading in the shown presets section: its loading part shows and the
// element that holds the preset lines is hidden; then the other way round.
function setLoading(document, on) {
  const section = [...document.querySelectorAll('[name=Presets]')].filter(p => p.getAttribute('data-vis') === '1')[0];
  const loading = [...section.children].filter(c => (c.getAttribute('resource-path') || '').endsWith('/loading.uxml'))[0];
  const list = [...section.children].filter(c => c.getAttribute('name') === 'List')[0];
  if (on) { loading.setAttribute('data-vis', '1'); list.removeAttribute('data-vis'); }
  else { loading.removeAttribute('data-vis'); list.setAttribute('data-vis', '1'); }
}

test('while the presets load a read answers unchanged, and reads the lines again after', async () => {
  const { els, A, document } = read('basic-controls');
  assert.equal(els.filter(isPresetItem).length, 5);
  setLoading(document, true);
  await tick();   // the observer has seen the change: without the hold this read would be a full one
  assert.deepEqual(JSON.parse(A.scrape()), { ok: true, unchanged: true });
  assert.deepEqual(JSON.parse(A.scrape()), { ok: true, unchanged: true });
  setLoading(document, false);
  const r = pass(A);
  assert.equal(r.unchanged, undefined);
  assert.deepEqual(r.elements, els);
  // A loading mark that is not the presets section's own holds nothing.
  const other = [...document.querySelectorAll('[resource-path$="/loading.uxml"]')].filter(l => l.parentElement.getAttribute('name') !== 'Presets')[0];
  other.setAttribute('data-vis', '1');
  await tick();
  assert.equal(pass(A).unchanged, undefined);
});

test('a first read is never held, and a loading mark that stays is held for 3 seconds at most', async () => {
  // Installed while the panel loads: read as the panel shows it, with no preset line.
  const first = load('basic-controls', AGENT);
  setLoading(first.document, true);
  const r1 = pass(first.agent);
  assert.equal(r1.unchanged, undefined);
  assert.equal(r1.elements.filter(isPresetItem).length, 0);

  const { A, document } = read('basic-controls');
  assert.equal(A.HOLD_WHILE_LOADING_MS, 3000);
  A.HOLD_WHILE_LOADING_MS = 100;
  setLoading(document, true);
  await tick();
  assert.deepEqual(JSON.parse(A.scrape()), { ok: true, unchanged: true });
  await sleep(150);
  const stuck = pass(A);
  assert.equal(stuck.unchanged, undefined);
  assert.equal(stuck.elements.filter(isPresetItem).length, 0);
  // The time is counted anew for the next load.
  setLoading(document, false);
  await tick();
  assert.equal(pass(A).elements.filter(isPresetItem).length, 5);
  setLoading(document, true);
  await tick();
  assert.deepEqual(JSON.parse(A.scrape()), { ok: true, unchanged: true });
});

// A stand-in for the sim's own page at a preset line's arrows: a click moves the block's index at
// once, wrapping; the sim's answer comes when the test calls answer(), and puts the active flag on
// the preset the block then shows.
function simulateSteps(document, n) {
  const line = presetLine(document, n), block = line.querySelector('[resource-path$="/switchblocklight.uxml"]');
  const count = block.manipulator.datas.length;
  const right = block.querySelector('[name=Switch_Right]'), left = block.querySelector('[name=Switch_Left]');
  const step = by => () => { block.manipulator.currentDataIndex = (block.manipulator.currentDataIndex + by + count) % count; };
  right.addEventListener('click', step(1));
  left.addEventListener('click', step(-1));
  return { line, block, right, left,
    answer() { line.manipulator.data.forEach((d, i) => { d.active = i === block.manipulator.currentDataIndex; }); } };
}
function clickTargets(document) {
  const targets = [];
  document.addEventListener('click', e => targets.push(e.target), true);
  return targets;
}

test('a second preset step is held until the sim has answered the first', async () => {
  const { els, A, window, document } = read('basic-controls');
  const sim = simulateSteps(document, 1);
  const next = find(els, AIRPLANES_NEXT).idx;
  assert.equal(A.clickElement(next), true);
  assert.deepEqual(window.__presses, ['click:Switch_Right']);
  assert.equal(sim.block.manipulator.currentDataIndex, 2);
  // Pressed again before the answer: taken, and not sent.
  assert.equal(A.clickElement(next), true);
  await sleep(250);
  assert.deepEqual(window.__presses, ['click:Switch_Right']);
  // The sim answers: the held press goes out, once.
  sim.answer();
  await until(() => window.__presses.length === 2);
  assert.equal(sim.block.manipulator.currentDataIndex, 3);
  await sleep(250);
  assert.deepEqual(window.__presses, ['click:Switch_Right', 'click:Switch_Right']);
  assert.deepEqual(window.__focused, []);
});

test('held preset steps go out in the order pressed, one for each answer, whichever line', async () => {
  const { els, A, document } = read('basic-controls');
  const air = simulateSteps(document, 1), gen = simulateSteps(document, 0);
  const targets = clickTargets(document);
  assert.equal(A.clickElement(find(els, AIRPLANES_NEXT).idx), true);
  assert.equal(A.clickElement(find(els, 'General controls (3): Keyboard Default, previous').idx), true);
  assert.equal(A.clickElement(find(els, AIRPLANES_NEXT).idx), true);
  await sleep(250);
  assert.deepEqual(targets, [air.right]);
  air.answer();
  await until(() => targets.length === 2);
  await sleep(250);
  assert.deepEqual(targets, [air.right, gen.left]);
  gen.answer();
  await until(() => targets.length === 3);
  assert.deepEqual(targets, [air.right, gen.left, air.right]);
  assert.deepEqual([air.block.manipulator.currentDataIndex, gen.block.manipulator.currentDataIndex], [3, 2]);
});

test('a first preset step is sent at once, and one with no answer holds the next for 2 seconds at most', async () => {
  const { els, A, window, document } = read('basic-controls');
  const sim = simulateSteps(document, 1);
  // A line that shows no active preset before any press: the first press is not held.
  sim.line.manipulator.data.forEach(d => { d.active = false; });
  const next = find(els, AIRPLANES_NEXT).idx;
  assert.equal(A.STEP_ANSWER_WAIT_MS, 2000);
  A.STEP_ANSWER_WAIT_MS = 300;
  assert.equal(A.clickElement(next), true);
  assert.deepEqual(window.__presses, ['click:Switch_Right']);
  assert.equal(A.clickElement(next), true);
  await sleep(150);
  assert.deepEqual(window.__presses, ['click:Switch_Right']);
  await until(() => window.__presses.length === 2);
  // After an answer, a later press is sent at once again.
  sim.answer();
  await sleep(100);
  assert.equal(A.clickElement(next), true);
  assert.deepEqual(window.__presses, ['click:Switch_Right', 'click:Switch_Right', 'click:Switch_Right']);
});

test('a step pressed in the same moment as the one before is held, even while the block has not moved yet', async () => {
  const { els, A, window, document } = read('basic-controls');
  // A page that moves the block's index a moment after the click, not with it.
  const line = presetLine(document, 1), block = line.querySelector('[resource-path$="/switchblocklight.uxml"]');
  block.querySelector('[name=Switch_Right]').addEventListener('click', () => setTimeout(() => { block.manipulator.currentDataIndex++; }, 5));
  const next = find(els, AIRPLANES_NEXT).idx;
  assert.equal(A.clickElement(next), true);
  assert.equal(A.clickElement(next), true);
  assert.deepEqual(window.__presses, ['click:Switch_Right']);
  await sleep(250);
  assert.deepEqual(window.__presses, ['click:Switch_Right']);
  line.manipulator.data.forEach((d, i) => { d.active = i === block.manipulator.currentDataIndex; });
  await until(() => window.__presses.length === 2);
});

test('a press of anything else drops the preset steps still held, unsent and unsaid', async () => {
  const { els, A, window, document } = read('basic-controls');
  const sim = simulateSteps(document, 1);
  const next = find(els, AIRPLANES_NEXT).idx;
  assert.equal(A.clickElement(next), true);
  assert.equal(A.clickElement(next), true);
  assert.equal(A.clickElement(find(els, 'Mouse').idx), true);
  sim.answer();
  await sleep(300);
  assert.deepEqual(window.__presses, ['click:Switch_Right', 'click:TextButton_Medium_Device_1']);
  assert.deepEqual(alertTexts(pass(A)), []);
});

test('a held preset step whose arrow is gone, switched off or fails by then is said, never sent', async () => {
  const NOT_PRESSED = 'Not pressed: the panel changed. Press it again.';
  for (const spoil of [sim => sim.line.parentElement.removeChild(sim.line),
    sim => { sim.right.visualFlags = Object.assign({}, sim.right.visualFlags, { disabled: true }); },
    sim => { sim.right.click = () => { throw new Error('the page failed'); }; }]) {
    const { els, A, window, document } = read('basic-controls');
    const sim = simulateSteps(document, 1);
    const next = find(els, AIRPLANES_NEXT).idx;
    assert.equal(A.clickElement(next), true);
    assert.equal(A.clickElement(next), true);
    sim.answer();
    spoil(sim);
    await sleep(300);
    assert.deepEqual(window.__presses, ['click:Switch_Right']);
    assert.deepEqual(alertTexts(pass(A)), [NOT_PRESSED]);
  }
});

// --- sliders (M2) and number boxes (M3) ---

test('a slider is set by the call M2 measured, with no focus', () => {
  const { els, A, window } = read('weather', withSettings);
  // In a slider block: the block's setValue, once.
  assert.equal(A.setValue(find(els, 'Pressure MSL', 'range').idx, '29.5'), true);
  // A bare slider (the time, reached through the typed time): the slider's own commit call setValue(value, true).
  assert.equal(A.setValue(find(els, TIME, 'text').idx, '3:20'), true);
  assert.deepEqual(window.__presses, ['setValue:Sliderblock:29.5', 'setValue:Sliderelement_Time:200,true']);
  assert.deepEqual(window.__focused, []);
});

test('a slider refuses text that is not a number', () => {
  const { els, A, window } = read('weather', withSettings);
  const e = find(els, 'Pressure MSL', 'range');
  for (const t of ['', ' ', 'abc', '29,92', 'Infinity']) assert.equal(A.setValue(e.idx, t), false, JSON.stringify(t));
  assert.deepEqual(window.__presses, []);
});

// Camera's slider lines store, in the sim, the PERCENT of the slider's range its handle stands at
// (M2, and the page's own code: one listener for every slider line of the panel). The owner's
// decision of 2026-12-17 (TBAR-12): the number the pilot chooses is the number the sim stores, so
// on the Camera panel a chosen N is sent as the slider value whose percent of the range is N.
test('on the Camera panel a slider block is sent the value whose percent of its range is the chosen number', () => {
  const { els, A, window } = read('camera-accordion-open');
  const speed = find(els, 'Freelook Speed', 'range');
  assert.deepEqual([speed.min, speed.max], [10, 100]);
  for (const n of ['46', '50', '100', '10']) assert.equal(A.setValue(speed.idx, n), true, n);
  // A range from 0 to 100 is its own percent.
  assert.equal(A.setValue(find(els, 'Zoom level', 'range').idx, '37'), true);
  assert.deepEqual(window.__presses, ['setValue:Sliderblock:51.4', 'setValue:Sliderblock:55',
    'setValue:Sliderblock:100', 'setValue:Sliderblock:19', 'setValue:Sliderblock:37']);
  assert.deepEqual(window.__focused, []);
});

test('a Camera slider with a curve is sent the value the page\'s own curve puts at that percent', () => {
  // The page's getNormalizeValue: percent = 100 x log(e x (Curve - 1) + 1) / log(Curve), e the
  // handle's share of the range. Its inverse at 50 percent with Curve 10: (10^0.5 - 1) / 9.
  const { els, A, window } = read('camera', doc => {
    const line = [].find.call(doc.querySelectorAll('[resource-path$="/settingline.uxml"]'), l => /Freelook Speed/.test(l.textContent));
    line.querySelector('[resource-path$="/sliderelement.uxml"]').manipulator.calculator.Curve = 10;
  });
  assert.equal(A.setValue(find(els, 'Freelook Speed', 'range').idx, '50'), true);
  assert.deepEqual(window.__presses, ['setValue:Sliderblock:31.6228']);
});

test('a slider is sent the chosen number on every other panel, and where a Camera slider is not a slider line', () => {
  // Weather's sliders store their own value (M2).
  const w = read('weather', withSettings);
  assert.equal(A_set(w, 'Temperature MSL', '59'), true);
  assert.deepEqual(w.window.__presses, ['setValue:Sliderblock:59']);
  // The same page under another panel ID: the percent is Camera's alone (found by ID, TBAR-3).
  const other = read('camera', doc => { doc.querySelector('ui-panel').m_panelInfos = { panelID: 'PANEL_OTHER' }; });
  assert.equal(A_set(other, 'Freelook Speed', '46'), true);
  assert.deepEqual(other.window.__presses, ['setValue:Sliderblock:46']);
  // A Camera slider outside a slider block has no measured listener: sent as chosen.
  const bare = read('camera', doc => {
    for (const b of doc.querySelectorAll('[resource-path$="/sliderblock.uxml"]')) b.setAttribute('resource-path', 'x/unknown.uxml');
  });
  const s = bare.els.filter(e => e.controlType === 'range' && e.min === 10)[0];
  assert.equal(bare.A.setValue(s.idx, '46'), true);
  assert.deepEqual(bare.window.__presses, ['setValue:Sliderelement:46,true']);
  // A Camera slider block whose range cannot be told: sent as chosen.
  for (const broken of [c => { delete c.MinValue; }, c => { c.MaxValue = c.MinValue; }, c => { c.MaxValue = '100'; }]) {
    const r = read('camera', doc => {
      const line = [].find.call(doc.querySelectorAll('[resource-path$="/settingline.uxml"]'), l => /Freelook Speed/.test(l.textContent));
      broken(line.querySelector('[resource-path$="/sliderelement.uxml"]').manipulator.calculator);
    });
    assert.equal(A_set(r, 'Freelook Speed', '46'), true);
    assert.deepEqual(r.window.__presses, ['setValue:Sliderblock:46']);
  }
});
function A_set(r, name, text) { return r.A.setValue(find(r.els, name, 'range').idx, text); }

test('a number box is set by the call M3 measured, with no focus', () => {
  const { els, A, window, document } = read('camera', boxesOnly);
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

test('a number box takes typed numbers by the app\'s rule', () => {
  const { els, A, window, document } = read('weather', boxesOnly);
  const e = find(els, 'Pressure MSL', 'text');
  const input = document.querySelector('[data-sim-panel-idx="' + e.idx + '"]');
  const values = [];
  document.addEventListener('change', ev => values.push(ev.target.value), true);
  // A decimal comma (a German or Swedish keyboard) is a point; no group with a whole part of 0 or
  // of three digits.
  for (const [typed, sent] of [['29,92', '29.92'], ['30.01', '30.01'], ['0,820', '0.820'], ['118,275', '118.275']]) {
    assert.equal(A.setValue(e.idx, typed), true, typed);
    assert.equal(input.value, sent, typed);
  }
  assert.deepEqual(values, ['29.92', '30.01', '0.820', '118.275']);
  // What could be a thousands group, or is no number, is refused: no change event, no press.
  for (const typed of ['5,000', '1.500', '10,000', '-1,500', '1.013,5', '1,2,3', '1,000.5', 'abc', '']) {
    assert.equal(A.setValue(e.idx, typed), false, JSON.stringify(typed));
  }
  assert.equal(input.value, '118.275');
  assert.deepEqual(values, ['29.92', '30.01', '0.820', '118.275']);
  assert.deepEqual(window.__presses, []);
  assert.deepEqual(window.__focused, []);
});

test('the typed-number rule mirrors NumberParsing.TryParseTyped', () => {
  const { A } = read('weather');
  const cases = {
    '29.92': '29.92', '29,92': '29.92', ' 29,92 ': '29.92', '-130': '-130', '+5': '+5', '0,820': '0.820',
    '00,820': '00.820', '118,275': '118.275', '1013,5': '1013.5', '5': '5', '-0,500': '-0.500',
    '5,000': null, '1.500': null, '10,000': null, '-1,500': null, '1.013,5': null, '1,2,3': null,
    '1..5': null, 'NaN': null, 'Infinity': null, '': null, '1 000': null,
  };
  for (const k of Object.keys(cases)) assert.equal(A.typedNumber(k), cases[k], JSON.stringify(k));
});

// --- a refused typed number is said (CORE-7) ---

const NOT_ENTERED = 'not entered. Type a plain number, with no thousands separator.';
function pass(A) {
  const r = JSON.parse(A.scrape());
  assert.equal(r.ok, true, r.error);
  return r;
}
function alertTexts(r) { return (r.elements || []).filter(e => e.kind === 'alert').map(e => e.text); }

test('a refused typed number is said by one alert item, in one pass only', async () => {
  const { els, A, window, document } = read('weather', boxesOnly);
  const box = find(els, 'Pressure MSL', 'text');   // read with withSettings
  const stamps = document.querySelectorAll('[data-sim-panel-idx]').length;
  assert.equal(A.setValue(box.idx, ' 5,000 '), false);
  const r1 = pass(A);
  assert.deepEqual(alertTexts(r1), ['Pressure MSL: 5,000 ' + NOT_ENTERED]);
  // The alert comes first, as the window's other readers put theirs, and takes no idx of the page.
  const a = r1.elements[0];
  assert.deepEqual([a.kind, a.live, a.idx, a.clickable, a.controlType, a.value], ['alert', 'assertive', 0, false, '', '']);
  assert.equal(typeof a.key, 'string');
  assert.ok(a.key.length > 0);
  // Every other item is the one it was: the same idx, in the same order.
  assert.deepEqual(r1.elements.slice(1), els);
  assert.equal(document.querySelectorAll('[data-sim-panel-idx]').length, stamps);
  // The next pass is a full one without it; the one after says unchanged.
  const r2 = pass(A);
  assert.equal(r2.unchanged, undefined);
  assert.deepEqual(r2.elements, els);
  await new Promise(r => setImmediate(r));
  assert.deepEqual(pass(A), { ok: true, unchanged: true });
  assert.equal(document.querySelector('[data-sim-panel-idx="' + box.idx + '"]').value, '29.92');
  assert.deepEqual(window.__presses, []);
  assert.deepEqual(window.__focused, []);
});

test('the same refused text for a box is said once, until another text or an accepted number', () => {
  const { els, A } = read('weather', boxesOnly);
  const box = find(els, 'Pressure MSL', 'text');   // read with withSettings
  const said = typed => 'Pressure MSL: ' + typed + ' ' + NOT_ENTERED;
  assert.equal(A.setValue(box.idx, '5,000'), false);
  assert.deepEqual(alertTexts(pass(A)), [said('5,000')]);
  // The window posts a box on Enter and again when it is left: the second one says nothing.
  assert.equal(A.setValue(box.idx, '5,000'), false);
  assert.deepEqual(alertTexts(pass(A)), []);
  assert.equal(A.setValue(box.idx, ' 5,000'), false);
  assert.deepEqual(alertTexts(pass(A)), []);
  // Another refused text is said, and after it the first one again.
  assert.equal(A.setValue(box.idx, '1.500'), false);
  assert.deepEqual(alertTexts(pass(A)), [said('1.500')]);
  assert.equal(A.setValue(box.idx, '5,000'), false);
  assert.deepEqual(alertTexts(pass(A)), [said('5,000')]);
  // An accepted number clears what the box remembers.
  assert.equal(A.setValue(box.idx, '29,95'), true);
  assert.deepEqual(alertTexts(pass(A)), []);
  assert.equal(A.setValue(box.idx, '5,000'), false);
  assert.deepEqual(alertTexts(pass(A)), [said('5,000')]);
});

test('each refused box is said, with a key of its own', () => {
  const { els, A } = read('weather', boxesOnly);
  assert.equal(A.setValue(find(els, 'Pressure MSL', 'text').idx, '5,000'), false);
  assert.equal(A.setValue(find(els, 'Temperature MSL', 'text').idx, '5,000'), false);
  const first = pass(A).elements.filter(e => e.kind === 'alert');
  assert.deepEqual(first.map(e => e.text), ['Pressure MSL: 5,000 ' + NOT_ENTERED, 'Temperature MSL: 5,000 ' + NOT_ENTERED]);
  assert.notEqual(first[0].key, first[1].key);
  // A later refusal never reuses a key: the window takes an alert with a new key as a new one.
  assert.equal(A.setValue(find(els, 'Pressure MSL', 'text').idx, '1.500'), false);
  const later = pass(A).elements.filter(e => e.kind === 'alert');
  assert.equal(later.length, 1);
  assert.ok(first.every(e => e.key !== later[0].key));
});

test('a refused text that is no number is said the same way', () => {
  const { els, A } = read('weather', boxesOnly);
  const box = find(els, 'Pressure MSL', 'text');   // read with withSettings
  for (const [typed, said] of [['abc', 'Pressure MSL: abc '], ['1e3', 'Pressure MSL: 1e3 '], ['', 'Pressure MSL: '], ['   ', null]]) {
    assert.equal(A.setValue(box.idx, typed), false, JSON.stringify(typed));
    // Only blanks is the empty box again: said once.
    assert.deepEqual(alertTexts(pass(A)), said === null ? [] : [said + NOT_ENTERED], JSON.stringify(typed));
  }
});

test('a refused number in a box with no label is said without one', () => {
  const { agent: A, document } = load('camera', AGENT);
  boxesOnly(document);
  const line = [].find.call(document.querySelectorAll('[resource-path$="/settingline.uxml"]'),
    l => l.manipulator.m_id === 'TT:GAME.PANEL_CAMERA_ZOOM_LEVEL');
  line.querySelector('text-marquee[name=Text] span').textContent = '';
  line.querySelector('[resource-path$="/sliderblock.uxml"]').removeAttribute('name');
  const input = line.querySelector('input');
  const box = pass(A).elements.filter(e => e.controlType === 'text' && e.idx === Number(input.getAttribute('data-sim-panel-idx')))[0];
  assert.equal(box.text, '');
  assert.equal(A.setValue(box.idx, '5,000'), false);
  assert.deepEqual(alertTexts(pass(A)), ['5,000 ' + NOT_ENTERED]);
});

test('an accepted number and a box that is not a number box say nothing', () => {
  const { els, A, document } = read('camera', boxesOnly);
  const box = find(els, 'Zoom level', 'text');
  assert.equal(A.setValue(box.idx, '51'), true);
  assert.deepEqual(alertTexts(pass(A)), []);
  // Any other box takes the text as typed, a thousands group included.
  document.querySelector('[data-sim-panel-idx="' + box.idx + '"]').closest('ui-input').m_options.type = 'text';
  assert.equal(A.setValue(box.idx, '5,000'), true);
  assert.deepEqual(alertTexts(pass(A)), []);
});

// --- the typed time (the time block's bare slider) ---

const TIME_NOT_ENTERED = 'not entered. Type hours and minutes, for example 15:30 or 3:30 PM.';

test('a typed time reads by the table, and nothing else is guessed', () => {
  const { A } = read('weather');
  const cases = {
    '3:04': 184, '03:04': 184, '15:30': 930, '0:00': 0, '23:59': 1439,
    '15.30': 930,
    '930': 570, '1530': 930, '0304': 184,
    '3:30 PM': 930, '3:30pm': 930, '12:15 am': 15, '12 PM': 720, '3 pm': 900, '1130 PM': 1410,
    '  15:30  ': 930, '3:30 Pm': 930, '3.30 PM': 930, '12:00 AM': 0, '12:59 PM': 779, '11:59 pm': 1439,
  };
  for (const k of Object.keys(cases)) assert.equal(A.typedTime(k), cases[k], JSON.stringify(k));
  for (const k of ['', '15', '24:00', '12:60', '3:5', '13:00 PM', '0:30 AM', '15:30:00', '3:30 P', 'noon', '-3:30', '1e3', '15,30',
    '   ', '12345', '3:30 PMX', 'pm', null, undefined]) {
    assert.equal(A.typedTime(k), null, JSON.stringify(k));
  }
});

test('a typed time sets the slider by its own commit call, with no focus', () => {
  const { els, A, window } = read('weather');
  assert.equal(A.setValue(find(els, TIME, 'text').idx, '15:30'), true);
  assert.deepEqual(window.__presses, ['setValue:Sliderelement_Time:930,true']);
  assert.deepEqual(window.__focused, []);
});

test('a refused time sends nothing and is said every time', () => {
  const { els, A, window } = read('weather');
  const box = find(els, TIME, 'text');
  const said = TIME + ': 25:00 ' + TIME_NOT_ENTERED;
  assert.equal(A.setValue(box.idx, ' 25:00 '), false);
  assert.deepEqual(alertTexts(pass(A)), [said]);
  assert.equal(A.setValue(box.idx, '25:00'), false);
  assert.deepEqual(alertTexts(pass(A)), [said]);
  assert.equal(A.setValue(box.idx, ''), false);
  assert.deepEqual(alertTexts(pass(A)), [TIME + ': ' + TIME_NOT_ENTERED]);
  assert.deepEqual(window.__presses, []);
});

test('a time outside the slider\'s own range is refused', () => {
  const { els, A, window, document } = read('weather');
  document.querySelector('[name=Sliderelement_Time]').manipulator.calculator.MaxValue = 600;
  assert.equal(A.setValue(find(els, TIME, 'text').idx, '15:30'), false);
  assert.deepEqual(alertTexts(pass(A)), [TIME + ': 15:30 ' + TIME_NOT_ENTERED]);
  assert.deepEqual(window.__presses, []);
});

test('a disabled time field refuses, sending and saying nothing', () => {
  const { els, A, window, document } = read('weather');
  const slider = document.querySelector('[name=Sliderelement_Time]');
  slider.visualFlags = Object.assign({}, slider.visualFlags, { disabled: true });
  assert.equal(A.setValue(find(els, TIME, 'text').idx, '15:30'), false);
  assert.equal(A.setValue(find(els, TIME, 'text').idx, 'noon'), false);
  assert.deepEqual(alertTexts(pass(A)), []);
  assert.deepEqual(window.__presses, []);
});

test('the time it shows already sends nothing and reads back at once', () => {
  const { els, A, window } = read('weather');
  assert.equal(A.setValue(find(els, TIME, 'text').idx, '3:04 AM'), true);
  assert.deepEqual(window.__presses, []);
  assert.deepEqual(alertTexts(pass(A)), ['Time 3:04 AM']);
});

// "Already" is asked of the block's clock (currentTimeData.localTime, seconds of the local day),
// never of the slider's handle: the page moves the handle only when the clock's minute changes
// (measured 2026-12-17: a handle moved without a set stayed where it was for 19.9 s), so after a
// set the sim did not take, the handle holds the typed minute while the clock shows the old one.
test('a time the handle holds but the clock does not show is sent', () => {
  const { els, A, window, document } = read('weather');
  document.querySelector('[name=Sliderelement_Time]').manipulator.m_nValue = 930;
  assert.equal(A.setValue(find(els, TIME, 'text').idx, '15:30'), true);
  assert.deepEqual(window.__presses, ['setValue:Sliderelement_Time:930,true']);
});

test('the time the clock shows sends nothing, wherever the handle stands', () => {
  const { els, A, window, document } = read('weather');
  document.querySelector('[name=Sliderelement_Time]').manipulator.m_nValue = 930;
  assert.equal(A.setValue(find(els, TIME, 'text').idx, '3:04'), true);
  assert.deepEqual(window.__presses, []);
  assert.deepEqual(alertTexts(pass(A)), ['Time 3:04 AM']);
});

test('the clock\'s minute is its seconds without the part of a minute', () => {
  const { els, A, window, document } = read('weather');
  const data = document.querySelector('[resource-path$="/flight_conditions_time.uxml"]').manipulator.currentTimeData;
  data.localTime.value = 184 * 60 + 59;
  assert.equal(A.setValue(find(els, TIME, 'text').idx, '3:04'), true);
  assert.deepEqual(window.__presses, []);
  assert.equal(A.setValue(find(els, TIME, 'text').idx, '3:05'), true);
  assert.deepEqual(window.__presses, ['setValue:Sliderelement_Time:185,true']);
});

test('with no clock to ask, a typed time is sent', () => {
  for (const gone of [d => { delete d.localTime; }, d => { d.localTime.value = 'soon'; }, d => { d.localTime.value = -60; }]) {
    const { els, A, window, document } = read('weather');
    gone(document.querySelector('[resource-path$="/flight_conditions_time.uxml"]').manipulator.currentTimeData);
    assert.equal(A.setValue(find(els, TIME, 'text').idx, '3:04'), true);
    assert.deepEqual(window.__presses, ['setValue:Sliderelement_Time:184,true']);
  }
});

test('a time entered again after its read-back said the old time is sent again', async () => {
  const { els, A, window, document } = read('weather');
  const box = find(els, TIME, 'text');
  assert.equal(A.setValue(box.idx, '15:30'), true);
  // The stub records the call only; the sim's slider would now hold the minute, and here the sim
  // does not take the set: the clock stays.
  document.querySelector('[name=Sliderelement_Time]').manipulator.m_nValue = 930;
  let said = [];
  await waitFor(() => (said = alertTexts(pass(A))).length > 0, 'the read-back', 4000);
  assert.deepEqual(said, ['Time 3:04 AM']);
  assert.equal(A.setValue(box.idx, '15:30'), true);
  assert.deepEqual(window.__presses, ['setValue:Sliderelement_Time:930,true', 'setValue:Sliderelement_Time:930,true']);
});

// The block's local time as it shows it ("3:04 AM", beside its zone).
function localTimeText(document) {
  return document.querySelector('[resource-path$="/flight_conditions_time.uxml"] [name=Time] b');
}

test('a set time reads back what the block then shows', async () => {
  const { els, A, document } = read('weather');
  assert.equal(A.setValue(find(els, TIME, 'text').idx, '15:30'), true);
  await sleep(150);
  assert.deepEqual(alertTexts(pass(A)), [], 'not said before the block changes');
  localTimeText(document).textContent = '3:30 PM';
  let said = [];
  await waitFor(() => (said = alertTexts(pass(A))).length > 0, 'the read-back', 1000);
  assert.deepEqual(said, ['Time 3:30 PM']);
  await sleep(300);
  assert.deepEqual(alertTexts(pass(A)), []);
});

test('a set the block never shows reads back the old time after the twentieth look', async () => {
  const { els, A } = read('weather');
  const asked = Date.now();
  assert.equal(A.setValue(find(els, TIME, 'text').idx, '15:30'), true);
  let said = [];
  await waitFor(() => (said = alertTexts(pass(A))).length > 0, 'the read-back', 4000);
  assert.ok(Date.now() - asked >= 1950, 'said after ' + (Date.now() - asked) + ' ms');
  assert.deepEqual(said, ['Time 3:04 AM']);
});

test('a newer time set drops the older read-back', async () => {
  const { els, A, window, document } = read('weather');
  const box = find(els, TIME, 'text');
  assert.equal(A.setValue(box.idx, '15:30'), true);
  await sleep(50);
  assert.equal(A.setValue(box.idx, '16:00'), true);
  await sleep(150);
  localTimeText(document).textContent = '4:00 PM';
  await sleep(300);
  assert.deepEqual(alertTexts(pass(A)), ['Time 4:00 PM']);
  await sleep(2300);
  assert.deepEqual(alertTexts(pass(A)), []);
  assert.deepEqual(window.__presses, ['setValue:Sliderelement_Time:930,true', 'setValue:Sliderelement_Time:960,true']);
});

// The window posts again on a second Enter with the same text: one set, one sentence.
test('the same time entered again while its read-back waits says one sentence', async () => {
  const { els, A, window, document } = read('weather');
  const box = find(els, TIME, 'text');
  assert.equal(A.setValue(box.idx, '15:30'), true);
  assert.deepEqual(window.__presses, ['setValue:Sliderelement_Time:930,true']);
  // The stub records the call only; the sim's slider would now hold the minute.
  document.querySelector('[name=Sliderelement_Time]').manipulator.m_nValue = 930;
  assert.equal(A.setValue(box.idx, '15:30'), true);
  assert.deepEqual(window.__presses, ['setValue:Sliderelement_Time:930,true']);
  localTimeText(document).textContent = '3:30 PM';
  let said = [];
  await waitFor(() => (said = said.concat(alertTexts(pass(A)))).length > 0, 'the read-back', 1000);
  await sleep(300);
  said = said.concat(alertTexts(pass(A)));
  assert.deepEqual(said, ['Time 3:30 PM']);
});

test('a time slider gone from the page reads nothing back', async () => {
  const { els, A, document } = read('weather');
  assert.equal(A.setValue(find(els, TIME, 'text').idx, '15:30'), true);
  document.querySelector('[name=Sliderelement_Time]').remove();
  await sleep(300);
  assert.equal(A._timeReadBack, null);
  assert.deepEqual(alertTexts(pass(A)), []);
});

test('with no local time text, the read-back says the slider\'s own time', async () => {
  const { els, A, document } = read('weather');
  document.querySelector('[resource-path$="/flight_conditions_time.uxml"] [name=Time]').remove();
  assert.equal(A.setValue(find(els, TIME, 'text').idx, '3:04'), true);
  assert.deepEqual(alertTexts(pass(A)), ['Time 03:04']);
});

// --- dropdowns (M4) ---

// Waits, up to a generous limit, until no pick is running, waiting or settling.
async function pickIdle(A, limit = 5000) {
  const end = Date.now() + limit;
  while (A._picking || A._pickWaiting || A._pickSettleTimer !== null) {
    assert.ok(Date.now() < end, 'the pick did not end');
    await sleep(25);
  }
}
async function waitFor(pred, what, limit = 3000) {
  const end = Date.now() + limit;
  while (!pred()) {
    assert.ok(Date.now() < end, 'waited for ' + what);
    await sleep(10);
  }
}

test('a dropdown choice is picked by the call M4 measured', async () => {
  const { els, A, window, document } = read('weather', withSettings);
  const dd = amslDropdown(document);
  const list = simulateOpenClose(document, dd);
  const e = selectOf(els);
  assert.equal(e.value, 'AGL');
  assert.equal(A.setValue(e.idx, 'AMSL'), true);
  await pickIdle(A);
  assert.deepEqual(window.__presses, ['click:Dropdown', 'click:Dropdownlistitem', 'click:Dropdown']);
  assert.equal(list.getAttribute('data-vis'), null);
  assert.equal(A.dropdownOpen(dd), false);
  assert.deepEqual(window.__focused, []);
});

test('a single pick settles for 300 ms, then opens, presses the row and leaves the dropdown closed', async () => {
  const { els, A, window, document } = read('weather', withSettings);
  const dd = amslDropdown(document);
  const list = simulateOpenClose(document, dd);
  const rows = rowClickRecorder(document);
  // The fixture "weather" shows AGL, so the pick that sends is AMSL.
  const asked = Date.now();
  assert.equal(A.setValue(selectOf(els).idx, 'AMSL'), true);
  assert.deepEqual(window.__presses, []);
  await sleep(150);
  assert.deepEqual(window.__presses, []);
  await waitFor(() => window.__presses.length > 0, 'the opening click');
  assert.ok(Date.now() - asked >= 295, 'opened after ' + (Date.now() - asked) + ' ms');
  assert.deepEqual(window.__presses, ['click:Dropdown']);
  assert.equal(list.getAttribute('data-vis'), '1');
  await pickIdle(A);
  assert.deepEqual(window.__presses, ['click:Dropdown', 'click:Dropdownlistitem', 'click:Dropdown']);
  assert.deepEqual(rows, ['0']);
  assert.equal(list.getAttribute('data-vis'), null);
  assert.deepEqual(window.__focused, []);
});

test('a dropdown the page closes itself after the pick gets no second click', async () => {
  const { els, A, window, document } = read('weather', withSettings);
  const dd = amslDropdown(document);
  const list = simulateOpenClose(document, dd);
  document.addEventListener('click', ev => {
    if (ev.target.getAttribute('name') === 'Dropdownlistitem') list.removeAttribute('data-vis');
  }, true);
  assert.equal(A.setValue(selectOf(els).idx, 'AMSL'), true);
  await pickIdle(A);
  assert.deepEqual(window.__presses, ['click:Dropdown', 'click:Dropdownlistitem']);
});

test('an open dropdown is not clicked open again', async () => {
  const { els, A, window } = read('weather-dropdown-open', withSettings);
  assert.equal(A.setValue(selectOf(els).idx, 'AMSL'), true);
  await pickIdle(A);
  // The fixture's list stays shown (nothing here closes it), so the reader closes it.
  assert.deepEqual(window.__presses, ['click:Dropdownlistitem', 'click:Dropdown']);
});

test('picking the choice already shown sends nothing', async () => {
  const { els, A, window } = read('weather', withSettings);
  assert.equal(A.setValue(selectOf(els).idx, 'AGL'), true);
  await pickIdle(A);
  assert.deepEqual(window.__presses, []);
});

test('picking the current choice sends nothing, whatever text the dropdown shows', async () => {
  // The dropdown shows nothing (its text not there yet): the data still marks AGL as the choice.
  const { els, A, window, document } = read('weather', withSettings);
  const dd = amslDropdown(document);
  simulateOpenClose(document, dd);
  [...dd.querySelectorAll('[name=Title]')].filter(t => !t.closest('[name=List]'))[0].textContent = '';
  assert.equal(A.setValue(selectOf(els).idx, 'AGL'), true);
  await pickIdle(A);
  assert.deepEqual(window.__presses, []);
  // Another choice is still picked.
  assert.equal(A.setValue(selectOf(els).idx, 'AMSL'), true);
  await pickIdle(A);
  assert.deepEqual(window.__presses, ['click:Dropdown', 'click:Dropdownlistitem', 'click:Dropdown']);
});

test('picking the current choice by the option it reads as sends nothing', async () => {
  // The current preset's row was never in the page, so its option is the data's title, while the
  // dropdown itself shows "Clear skies": the value is that option, and a pick of it is no pick.
  const { agent: A, window, document } = load('weather', AGENT);
  const dd = presetsDropdown(document);
  simulateOpenClose(document, dd);
  for (const i of [0, 1, 2]) dd.querySelector('[data-virtual-list-index="' + i + '"]').remove();
  const e = JSON.parse(A.scrape()).elements.filter(x => x.controlType === 'select')[0];
  assert.equal(e.value, 'TT:MENU.WEATHERTYPE_9CLEAR_SKY');
  assert.equal(A.setValue(e.idx, e.value), true);
  await pickIdle(A);
  assert.deepEqual(window.__presses, []);
});

test('the second of two choices that show the same text is the one picked', async () => {
  const { agent: A, window, document } = load('weather', AGENT);
  const dd = presetsDropdown(document);
  simulateOpenClose(document, dd);
  const rows = rowClickRecorder(document);
  for (const i of [3, 7]) dd.querySelector('[data-virtual-list-index="' + i + '"] [name=Title] span').firstChild.nodeValue = 'Storm';
  const e = JSON.parse(A.scrape()).elements.filter(x => x.controlType === 'select')[0];
  assert.deepEqual([e.options[3], e.options[7]], ['Storm 1', 'Storm 2']);
  // The text both show names neither.
  assert.equal(A.setValue(e.idx, 'Storm'), false);
  assert.equal(A.setValue(e.idx, 'Storm 2'), true);
  await pickIdle(A);
  assert.deepEqual(rows, ['7']);
});

test('a choice the dropdown lacks, or one unavailable, is refused', async () => {
  const { A, window, document } = read('weather', withSettings);
  const dd = amslDropdown(document);
  dd.manipulator.m_virtualFetcher.m_arrayData[0].payload.disabled = true;
  A._dirty = true;
  const r = JSON.parse(A.scrape());
  const e = r.elements.filter(x => x.controlType === 'select' && x.value === 'AGL')[0];
  assert.deepEqual(e.options, ['AMSL (unavailable)', 'AGL']);
  assert.equal(A.setValue(e.idx, 'AMSL'), false);
  assert.equal(A.setValue(e.idx, 'AMSL (unavailable)'), false);
  assert.equal(A.setValue(e.idx, 'Feet'), false);
  assert.equal(A._pickWaiting, null);
  await sleep(400);
  assert.deepEqual(window.__presses, []);
});

test('a choice found newly unavailable at the pick is refused and marks the reader dirty', async () => {
  const { els, A, window, document } = read('weather', withSettings);
  const dd = amslDropdown(document);
  A._obs.disconnect();
  dd.manipulator.m_virtualFetcher.m_arrayData[0].payload.disabled = true;
  A._dirty = false;
  assert.equal(A.setValue(selectOf(els).idx, 'AMSL'), false);
  assert.equal(A._dirty, true);
  await sleep(400);
  assert.deepEqual(window.__presses, []);
});

test('a dropdown row that never comes is scrolled to once, and the dropdown left closed', async () => {
  const { A, window, document } = read('weather', withSettings);
  const dd = amslDropdown(document);
  const list = simulateOpenClose(document, dd);
  dd.querySelector('[data-virtual-list-index="0"]').remove();
  A._dirty = true;
  const r = JSON.parse(A.scrape());
  const e = r.elements.filter(x => x.controlType === 'select' && x.value === 'AGL')[0];
  const choice = e.options[0];   // the text its row showed at the first read, the row being gone
  assert.equal(A.setValue(e.idx, choice), true);
  await waitFor(() => window.__presses.length >= 2, 'the scroll');
  assert.deepEqual(window.__presses, ['click:Dropdown', 'scrollToIndex:0']);
  await pickIdle(A);   // gave up after 1 s and closed what it opened
  assert.deepEqual(window.__presses, ['click:Dropdown', 'scrollToIndex:0', 'click:Dropdown']);
  assert.equal(list.getAttribute('data-vis'), null);
});

test('a dropdown row carrying "hide" is not the row pressed', async () => {
  const { els, A, window, document } = read('weather', withSettings);
  const dd = amslDropdown(document);
  simulateOpenClose(document, dd);
  dd.querySelector('[data-virtual-list-index="0"]').className += ' hide';
  assert.equal(A.setValue(selectOf(els).idx, 'AMSL'), true);
  await pickIdle(A);
  assert.deepEqual(window.__presses, ['click:Dropdown', 'scrollToIndex:0', 'click:Dropdown']);
});

test('a choice whose option text is the data\'s title is picked while its row shows another text', async () => {
  const { agent: A, window, document } = load('weather', AGENT);
  withSettings(document);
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
  await pickIdle(A);
  assert.deepEqual(window.__presses, ['click:Dropdown', 'click:Dropdownlistitem', 'click:Dropdown']);
});

test('a pick after the dropdown\'s data changed is refused, and the next scrape is a full pass', async () => {
  const { els, A, window, document } = read('weather', withSettings);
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
  await sleep(400);
  assert.deepEqual(window.__presses, []);
  const next = JSON.parse(A.scrape());
  assert.equal(next.unchanged, undefined);
  assert.ok(next.elements.length > 0);
});

test('a dropdown row still loading is waited for, not scrolled to', async () => {
  const { els, A, window, document } = read('weather', withSettings);
  const dd = amslDropdown(document);
  simulateOpenClose(document, dd);
  const w = dd.querySelector('[data-virtual-list-index="0"]');
  w.className += ' loading';
  assert.equal(A.setValue(selectOf(els).idx, 'AMSL'), true);
  await waitFor(() => window.__presses.length > 0, 'the opening click');
  await sleep(300);   // the row has been looked at and is still loading: no scroll, no press
  assert.deepEqual(window.__presses, ['click:Dropdown']);
  w.className = w.className.replace(' loading', '');
  await pickIdle(A);
  assert.deepEqual(window.__presses, ['click:Dropdown', 'click:Dropdownlistitem', 'click:Dropdown']);
});

// --- one pick at a time, after it settles ---

// The presets dropdown (the other select in Weather), and a stand-in for a pick taking effect: a
// row's click makes the row the dropdown's choice, in its data (m_currentItemIdx, payload.selected:
// what the reader takes the current choice from) and in the text it shows.
function presetsDropdown(document) {
  return [...document.querySelectorAll('[resource-path$="/dropdown.uxml"]')].filter(d => d !== amslDropdown(document))[0];
}
function simulatePickShown(dd) {
  const shown = [...dd.querySelectorAll('[name=Title]')].filter(t => !t.closest('[name=List]'))[0];
  dd.addEventListener('click', e => {
    if (e.target.getAttribute('name') !== 'Dropdownlistitem') return;
    const i = Number(e.target.closest('[data-virtual-list-index]').getAttribute('data-virtual-list-index'));
    dd.manipulator.m_currentItemIdx = i;
    dd.manipulator.m_virtualFetcher.m_arrayData.forEach((x, k) => { x.payload.selected = k === i; });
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
function presetsOf(els) {
  return els.filter(x => x.controlType === 'select' && x.value === 'Clear skies')[0];
}

test('picks arrowed through one after another: only the last is ever pressed', async () => {
  const { els, A, window, document } = read('weather');
  const dd = presetsDropdown(document);
  const list = simulateOpenClose(document, dd);
  simulatePickShown(dd);
  const rows = rowClickRecorder(document);
  const e = presetsOf(els);
  assert.equal(A.setValue(e.idx, 'Few clouds'), true);
  await sleep(50);
  assert.equal(A.setValue(e.idx, 'Scattered clouds'), true);
  await sleep(50);
  assert.equal(A.setValue(e.idx, 'Broken clouds'), true);
  await pickIdle(A);
  assert.deepEqual(window.__presses, ['click:Dropdown', 'click:Dropdownlistitem', 'click:Dropdown']);
  assert.deepEqual(rows, ['4']);
  assert.equal(list.getAttribute('data-vis'), null);
  assert.deepEqual(window.__focused, []);
});

test('a pick asked for during a running one waits for it, then settles', async () => {
  const { els, A, window, document } = read('weather');
  const dd = presetsDropdown(document);
  simulateOpenClose(document, dd);
  simulatePickShown(dd);
  const rows = rowClickRecorder(document);
  const e = presetsOf(els);
  assert.equal(A.setValue(e.idx, 'Few clouds'), true);
  await waitFor(() => rows.length === 1, 'the first row');
  assert.equal(A.setValue(e.idx, 'Broken clouds'), true);
  await pickIdle(A);
  assert.deepEqual(window.__presses, ['click:Dropdown', 'click:Dropdownlistitem', 'click:Dropdown',
    'click:Dropdown', 'click:Dropdownlistitem', 'click:Dropdown']);
  assert.deepEqual(rows, ['2', '4']);
});

test('a waiting pick for the choice the running one just made sends nothing', async () => {
  const { els, A, window, document } = read('weather', withSettings);
  const dd = amslDropdown(document);
  simulateOpenClose(document, dd);
  simulatePickShown(dd);
  const rows = rowClickRecorder(document);
  const e = selectOf(els);
  assert.equal(A.setValue(e.idx, 'AMSL'), true);
  await waitFor(() => rows.length === 1, 'the row');
  assert.equal(A.setValue(e.idx, 'AMSL'), true);
  await pickIdle(A);
  assert.deepEqual(window.__presses, ['click:Dropdown', 'click:Dropdownlistitem', 'click:Dropdown']);
});

test('one pick at a time across dropdowns, and a waiting pick whose dropdown is gone sends nothing', async () => {
  const { els, A, window, document } = read('weather', withSettings);
  const amsl = amslDropdown(document), presets = presetsDropdown(document);
  simulateOpenClose(document, amsl);
  simulateOpenClose(document, presets);
  const rows = rowClickRecorder(document);
  const p = presetsOf(els);
  assert.equal(A.setValue(selectOf(els).idx, 'AMSL'), true);
  await waitFor(() => window.__presses.length >= 1, 'the AMSL opening click');
  assert.equal(A.setValue(p.idx, 'Few clouds'), true);   // waits for the AMSL pick
  await pickIdle(A);
  assert.deepEqual(window.__presses, ['click:Dropdown', 'click:Dropdownlistitem', 'click:Dropdown',
    'click:Dropdown', 'click:Dropdownlistitem', 'click:Dropdown']);
  assert.deepEqual(rows, ['0', '2']);

  // Now a preset pick runs, an AMSL pick waits, and the AMSL dropdown leaves the page.
  window.__presses.length = 0;
  rows.length = 0;
  assert.equal(A.setValue(p.idx, 'Scattered clouds'), true);
  await waitFor(() => window.__presses.length >= 1, 'the preset opening click');
  assert.equal(A.setValue(selectOf(els).idx, 'AMSL'), true);
  amsl.remove();
  await pickIdle(A);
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
  const input = document.querySelector('[name=Panel_Camera] input');
  window.__focusDirectly(input);
  assert.equal(document.activeElement, input);
  assert.equal(A.clickElement(find(els, 'Reset position').idx), true);
  await sleep(450);
  assert.equal(document.activeElement, document.body);
  assert.deepEqual(window.__focused, []);
});

test('a field focused again soon after the press is blurred again', async () => {
  const { els, A, window, document } = read('camera');
  const input = document.querySelector('[name=Panel_Camera] input');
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

test('a first scrape that fails leaves the hand-back to the next full pass', () => {
  const { window, document, agent: A } = load('camera', AGENT);
  const input = document.querySelector('input');
  const collect = A.collect;
  A.collect = function () { A.collect = collect; throw new Error('boom'); };
  window.__focusDirectly(input);
  assert.equal(JSON.parse(A.scrape()).ok, false);
  assert.equal(document.activeElement, input);
  const r = JSON.parse(A.scrape());
  assert.equal(r.ok, true);
  assert.ok(r.elements.length > 0);
  assert.equal(document.activeElement, document.body);
});

test('a later pass that fails is tried again at the next scrape, not at the 10th', async () => {
  const { A, document } = read('camera');
  await new Promise(r => setImmediate(r));
  assert.deepEqual(JSON.parse(A.scrape()), { ok: true, unchanged: true });
  // The page changes, and the pass that reads it throws.
  [].find.call(document.querySelectorAll('span'), s => !s.children.length && s.textContent === 'Reset position').textContent = 'Reset';
  await new Promise(r => setImmediate(r));
  const collect = A.collect;
  A.collect = function () { A.collect = collect; throw new Error('boom'); };
  assert.equal(JSON.parse(A.scrape()).ok, false);
  await new Promise(r => setImmediate(r));
  const next = JSON.parse(A.scrape());
  assert.equal(next.unchanged, undefined);
  assert.ok(next.elements.some(e => e.text === 'Reset'));
});

test('a field outside the panel is left alone', () => {
  const { A, window, document } = read('camera');
  const outside = document.createElement('input');
  document.body.appendChild(outside);
  window.__focusDirectly(outside);
  A.handBackKeyboard();
  assert.equal(document.activeElement, outside);
});

// --- Weather's Live and Custom tabs say the live weather state ---
//
// Measured 2026-12-17: the two tabs are mode switches. A press of Live turns the sim's live
// weather on; a press of Custom leaves it on, with the preset list hidden, and the preset the
// pilot flew with is gone either way. The owner's decision of that day: after the reader's own
// press of one of the two tabs it says, once, the live weather state the panel then shows.

const WEATHER_ROW = '[name=Flight_Conditions_Live_Listitem_Weather]';
function setRow(document, on) {
  const row = document.querySelector(WEATHER_ROW);
  const set = (el, shown) => { if (shown) el.setAttribute('data-vis', '1'); else el.removeAttribute('data-vis'); };
  set(row.querySelector('[name=Completion] [name=On]'), on);
  set(row.querySelector('[name=Completion] [name=Off]'), !on);
}
// The Live Weather check box: the one switch whose own part is the Custom tab's (the time block's
// "Real time" switch carries the same name, Toggleelement_Live, and sits in the time block).
function liveWeatherBox(document) {
  const custom = document.querySelector('[resource-path$="/panel_weather_custom.uxml"]');
  const own = [].filter.call(custom.querySelectorAll('[resource-path$="/toggleelement.uxml"]'),
    t => t.parentElement.closest('[resource-path]') === custom);
  assert.equal(own.length, 1);
  return own[0];
}
async function saidAfter(A, limit = 4000) {
  let said = [];
  await waitFor(() => (said = alertTexts(pass(A))).length > 0, 'the live weather sentence', limit);
  return said;
}

test('a press of a Weather tab says the state the Live tab\'s weather row shows', async () => {
  for (const [on, sentence] of [[true, 'Live weather on.'], [false, 'Live weather off.']]) {
    const { els, A, window, document } = read('weather-live', doc => setRow(doc, on));
    assert.equal(A.clickElement(find(els, 'Live (selected)').idx), true);
    assert.deepEqual(window.__presses, ['click:TextButton_Small_Live']);
    assert.deepEqual(await saidAfter(A), [sentence]);
    // Once: nothing more is said.
    await sleep(400);
    assert.deepEqual(alertTexts(pass(A)), []);
    assert.deepEqual(window.__focused, []);
  }
});

test('a press of a Weather tab says the Live Weather check box\'s state while the Custom tab shows', async () => {
  for (const [on, sentence] of [[false, 'Live weather off.'], [true, 'Live weather on.']]) {
    const { els, A, document } = read('weather', doc => { liveWeatherBox(doc).manipulator.isToggled = on; });
    // The check box is the one switch that sits in the Custom tab's own part.
    assert.equal(find(els, 'Live Weather', 'checkbox').value, String(on));
    assert.equal(A.clickElement(find(els, 'Custom (selected)').idx), true);
    assert.deepEqual(await saidAfter(A), [sentence]);
  }
});

test('the live weather state is said once it has stood for six looks', async () => {
  const { els, A, document } = read('weather-live', doc => setRow(doc, false));
  const pressed = Date.now();
  assert.equal(A.clickElement(find(els, 'Custom').idx), true);
  await sleep(350);
  assert.deepEqual(alertTexts(pass(A)), [], 'not said while it may still change');
  // The sim answers: the row's icon changes.
  setRow(document, true);
  const changed = Date.now();
  assert.deepEqual(await saidAfter(A), ['Live weather on.']);
  assert.ok(Date.now() - changed >= 450, 'said ' + (Date.now() - changed) + ' ms after the change');
  assert.ok(Date.now() - pressed < 2000, 'said ' + (Date.now() - pressed) + ' ms after the press');
});

test('a live weather state that keeps changing is said as it stands at the thirtieth look', async () => {
  const { els, A, document } = read('weather-live');
  const pressed = Date.now();
  assert.equal(A.clickElement(find(els, 'Live (selected)').idx), true);
  let on = true, said = [];
  const flip = setInterval(() => { on = !on; setRow(document, on); }, 300);
  try {
    // Thirty timer hops again, each of which runs late on a busy machine: a wide limit.
    await waitFor(() => (said = alertTexts(pass(A))).length > 0, 'the live weather sentence', 10000);
  } finally { clearInterval(flip); }
  assert.ok(Date.now() - pressed >= 2900, 'said after ' + (Date.now() - pressed) + ' ms');
  assert.equal(said.length, 1);
  assert.ok(said[0] === 'Live weather on.' || said[0] === 'Live weather off.', said[0]);
});

test('a live weather state the panel does not show is never said', async () => {
  const cases = {
    'neither icon shown': doc => { for (const i of doc.querySelectorAll(WEATHER_ROW + ' [name=Completion] > *')) i.removeAttribute('data-vis'); },
    'no weather row': doc => { const r = doc.querySelector(WEATHER_ROW); r.parentNode.removeChild(r); },
    'neither tab\'s content shown': doc => { doc.querySelector('[resource-path$="/panel_weather_live.uxml"]').removeAttribute('data-vis'); }
  };
  // The read-back gives up at its thirtieth look, thirty timer hops of 100 ms after the press, and
  // every hop runs late: measured 3.3 to 3.4 s on an idle PC, and more on a busy CI runner, where
  // a fixed wait of 3.4 s found the read-back still looking. So wait for the give-up itself, then
  // check that nothing was said.
  const runs = Object.keys(cases).map(async name => {
    const { els, A } = read('weather-live', cases[name]);
    assert.equal(A.clickElement(find(els, 'Live (selected)').idx), true, name);
    assert.notEqual(A._liveWeatherReadBack, null, name + ': the press starts a read-back');
    await waitFor(() => A._liveWeatherReadBack === null, name + ': the read-back to give up', 15000);
    assert.deepEqual(alertTexts(pass(A)), [], name);
  });
  await Promise.all(runs);
});

test('a newer Weather tab press drops the older read-back', async () => {
  const { els, A, window } = read('weather-live');
  assert.equal(A.clickElement(find(els, 'Custom').idx), true);
  await sleep(300);
  const second = Date.now();
  assert.equal(A.clickElement(find(els, 'Live (selected)').idx), true);
  assert.deepEqual(window.__presses, ['click:TextButton_Small_Custom', 'click:TextButton_Small_Live']);
  const said = await saidAfter(A);
  assert.deepEqual(said, ['Live weather on.']);
  assert.ok(Date.now() - second >= 550, 'said ' + (Date.now() - second) + ' ms after the second press');
  await sleep(800);
  assert.deepEqual(alertTexts(pass(A)), []);
});

test('a Weather tab is known by the part it sits in, and no other press says the live weather state', async () => {
  // Another name on the tab changes nothing (TBAR-3).
  const renamed = read('weather-live', doc => { doc.querySelector('[name=TextButton_Small_Live]').setAttribute('name', 'Tab_A'); });
  assert.equal(renamed.A.clickElement(find(renamed.els, 'Live (selected)').idx), true);
  assert.deepEqual(await saidAfter(renamed.A), ['Live weather on.']);
  // Camera's tabs, a Weather button that is no tab, and a tab the sim has disabled: nothing.
  const camera = read('camera');
  assert.equal(camera.A.clickElement(find(camera.els, 'External').idx), true);
  const weather = read('weather');
  assert.equal(weather.A.clickElement(find(weather.els, 'Month December, next').idx), true);
  const off = read('weather-live', doc => { doc.querySelector('[name=TextButton_Small_Custom]').visualFlags.disabled = true; });
  assert.equal(off.A.clickElement(off.els.filter(e => e.text === 'Custom')[0].idx), false);
  // The same tab row in a part that is not Weather's.
  const moved = read('weather-live', doc => { doc.querySelector('[resource-path$="/panel_weather.uxml"]').setAttribute('resource-path', 'x/unknown.uxml'); });
  assert.equal(moved.A.clickElement(find(moved.els, 'Live (selected)').idx), true);
  await sleep(1000);
  for (const r of [camera, weather, off, moved]) {
    assert.deepEqual(alertTexts(pass(r.A)), []);
    assert.equal(r.A._liveWeatherReadBack, null);
  }
});
