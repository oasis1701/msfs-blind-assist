const { test } = require('node:test');
const assert = require('node:assert');
const { load, streamerMode } = require('./run');

// Plan v2-08 Task 8: Settings (page-settings). The tab row, Reset Data Collection and the version the tablet prints under it, then
// the tab on screen only: its headings, switches with their state, lists with their value, boxes, sliders, the choice of cabin
// announcements, and the field buttons named by their field ("EFB Position Adjustment: Open"). [A350-12] (the owner's decision of
// 2026-12-20, "Follow Streamer Mode"): the boxes of the 3rd Party tab follow the tablet's own Streamer Mode switch, read in plain
// (name and value) while it is off, protected (named by label and length) while it is on or cannot be read; a password box anywhere,
// and a box named ID, KEY, LOGON, PASSWORD or TOKEN, is protected always. An account box's value is in its own `value` and nowhere
// else. Every value typed here is made up.
const shape = e => (e.kind === 'heading' ? 'h' + e.level : (e.controlType || (e.kind === 'static' ? 'line' : e.kind)));
const open = (fixture, before) => {
  const { A, window } = load(fixture, { agent: 'efb', before });
  const scrape = () => JSON.parse(A.scrape()).elements;
  return { A, window, scrape, els: scrape() };
};
const row = e => [shape(e), e.text].concat(e.controlType === 'select' || e.controlType === 'range' || e.controlType === 'text' && !e.secret ? [e.value] : [])
  .concat(e.disabled ? ['unavailable'] : []);
const byKey = (els, key) => els.find(e => e.key === key);
const stamped = (window, el) => window.document.querySelector('[data-a350-efb-idx="' + el.idx + '"]');
// Whether a scrape holds a made-up account value anywhere but in the `value` of a box flagged sensitive (an account box read in
// plain): in a name, a key, a notice, a tooltip, another element's value. Compared without case, as a tooltip is.
const outsideItsBox = (json, value) => {
  const r = JSON.parse(json);
  const rest = (r.elements || []).map(e => (e.sensitive === true && e.controlType === 'text' ? Object.assign({}, e, { value: '' }) : e));
  return JSON.stringify(Object.assign({}, r, { elements: rest })).toLowerCase().indexOf(value.toLowerCase()) >= 0;
};
const ACCOUNT_BOXES = ['SimBrief User ID', 'Hoppie Callsign', 'Say Intentions'];
const accountInputs = w => w.document.querySelectorAll('.settings-section__third-party input.input-field__input');

const TABS =['Simulation', 'Aircraft', 'Equipment', 'External', 'Printer', 'EFB', 'Audio', 'Callout', '3rd Party'];
const TOP = picked => [['h1', 'Settings'], ['button', 'Back'], ['button', 'Notifications'], ['button', 'Quick menu']]
  .concat(TABS.map(t => ['button', t + (t === picked ? ' (selected)' : '')]))
  .concat([['button', 'Reset Data Collection'], ['line', 'Current Version: 2.0.0']]);
// A control's hover tooltip (data-tooltip) is read with it: a greyed control says it as its reason, right after its name and state
// (the shell then adds its own word for a greyed control); an available one says it after its state, as one more sentence.
const LIVERY = 'Option managed by livery';
const sw = (name, on, off, tip) => ['button', name + ', ' + (on ? 'on' : 'off') + (tip ? (off ? ', ' : '. ') + tip : '')]
  .concat(off ? ['unavailable'] : []);

const SIMULATION = [['select', 'Weight Units', 'Metric - KGs'], ['select', 'IRS Align Time', 'Real'], ['select', 'Link Instruments', 'All'],
  ['select', 'Cpny Fpln Request', 'Real'], sw('Performance Mode', false), sw('FX Performance Mode', false), sw('Sim Rate Reminder', false),
  sw('Pause at Top of Descent', true), ['text', 'Pause at ToD Distance [nm]', '100'], ['select', 'Display Refresh Rate', '30 FPS'],
  ['text', 'Default THR/RED/ACC Alt [ft]', '1000'],
  sw('AP Disconnect Protection', true, false, 'Inhibits un-commanded autopilot disconnect when enabled.'), sw('OANS Auto Zoom', false),
  sw('Auto Import Winds', true), sw('Auto GPU Disconnect', false), sw('Auto Tiller Disconnect', true), sw('Rudder Controls Tiller', true),
  sw('Auto Step Climb', true), sw('Auto Import Step Climb', true),
  sw('Auto Disarm Slides', true, false, 'Disarms the doors when the beacon is switched off on the ground with engines off.'),
  sw('FMS Keyboard Follows Cursor', false, false, 'On: keyboard entry opens straight on the next field when the cursor jumps. Off: only the cursor moves.'),
  ['range', 'Control Response (50%). Recommended: 50', '50']];
const AIRCRAFT = hud => [sw('VSD Plan Mode', false), sw('Brake Fans', false, true, LIVERY), sw('ADF', false, true, LIVERY), sw('HUD', hud),
  sw('SATCOM', true, true, LIVERY), sw('Cabin Lights Persistence', true, false, 'Keeps the cabin light levels and colour from your last flight.'),
  ['select', 'Sharklets, ' + LIVERY, 'Long', 'unavailable']];
const EQUIPMENT = [['select', 'Standby Nav Display, ' + LIVERY, 'Covered', 'unavailable'], sw('Taxi Camera Light', false, true, LIVERY),
  ['select', 'Battery Type, ' + LIVERY, 'Li-Ion', 'unavailable'], ['select', 'SCS Outlets, ' + LIVERY, '2', 'unavailable'],
  sw('FWD Lav Vent', false, true, LIVERY), ['select', 'Light Type, ' + LIVERY, 'HID', 'unavailable'], ['select', 'No Smoking Signs', 'Auto'],
  sw('HUD Covers', true), sw('Auto Derotate', true), ['select', 'Display Type', 'New']];
const EXTERNAL = [sw('Wing Hooks', false, true, LIVERY), sw('Fuel Jettison', false, true, LIVERY), sw('SSA Probe', false, true, LIVERY)];
const PRINTER = [sw('Auto Print Initial FPL', false), sw('Auto Print TakeOff Data', false)];
const EFB = interval => [sw('On-Screen Keyboard', true), sw('Auto Brightness', false), sw('Autosave Enabled', true), sw('Save Notepad', false),
  ['select', 'Preferred Seat', 'CPT'], ['text', 'Autosave Interval [m]', interval], ['button', 'EFB Position Adjustment: Open']];
const VOLUMES = ['Master Volume', 'External Engine', 'Internal Engine', 'Systems', 'Manipulations', 'Announcements', 'Ground Services', 'Environment',
  'Aural Callouts', 'Low Frequency Gain', 'Cockpit Wind'];
const AUDIO = VOLUMES.map(v => ['range', v, v === 'Master Volume' ? '80' : '100'])
  .concat([['button', 'Recommended Volumes: Apply'], sw('Noise Cancelling Headset', false), sw('Thrust Detent', true),
    sw('Flaps audible in the cockpit', false), sw('Engine take off whine', true), sw('Gear bump noise', true), sw('Cabin chimes in the cockpit', false),
    ['select', 'Cabin announcements, ' + LIVERY, 'German', 'unavailable']]);
const CALLOUT = [['h2', 'Altitude Callouts']].concat(['5', '10', '20', '30', '40', '50', '60', '70', '80', '90', '100', '200', '300', '400', '500',
  '1000', '2000', '2500'].map(f => sw(f + ' ft', true)));
// The saved page holds Streamer Mode off: its account boxes read as any other box (the capture kept no value: each is empty).
const THIRD = [sw('Streamer Mode', false), ['text', 'SimBrief User ID', ''], ['text', 'Hoppie Callsign', ''],
  ['text', 'Say Intentions', ''], ['select', 'CPDLC Source', 'SayIntentions'],
  // NavData Source's field carries its tooltip with only `tooltip--left` here: the tablet shows it only once the field also has the
  // class `tooltip` (an engine running or the aircraft moving), so none is read.
  ['select', 'NavData Source', 'Sim Default'],
  sw('Use Navigraph Charts', false), ['select', 'MSFS Charts Source', 'LIDO'], sw('Auto Day/Night Charts', false),
  sw('Auto Pin SID/STAR/Taxi', true, false, 'Pins the taxi, SID, STAR and approach charts of the FMS flight plan. Some charts may not be found, ' +
    'depending on the chart source and the charts it has for the airport.'),
  ['button', 'Sync'],
  sw('Sync Pinned Charts across EFB/OIS', true, false, 'Charts pinned on one EFB or OIS are pinned on all of them. When off, each display keeps ' +
    'its own pinned charts.'),
  sw('Map Plane Pink Highlight', true),
  ['h2', 'Navigraph'], ['button', 'Navigraph Login: Logout of Navigraph'], ['line', 'NavData Management: Cycle: 2612 r1'],
  ['button', 'NavData Management: Check AIRAC']];

test('each settings tab reads its own controls, in the tablet\'s order', () => {
  for (const [fixture, tab, list] of [['efb_settings_simulation', 'Simulation', SIMULATION], ['efb_settings_aircraft', 'Aircraft', AIRCRAFT(false)],
    ['efb_settings_aircraft_hud_on', 'Aircraft', AIRCRAFT(true)], ['efb_settings_equipment', 'Equipment', EQUIPMENT],
    ['efb_settings_external', 'External', EXTERNAL], ['efb_settings_printer', 'Printer', PRINTER], ['efb_settings_efb', 'EFB', EFB('60')],
    ['efb_settings_efb_typed', 'EFB', EFB('20')], ['efb_settings_audio', 'Audio', AUDIO], ['efb_settings_callout', 'Callout', CALLOUT],
    ['efb_settings_3rdparty', '3rd Party', THIRD]])
    assert.deepStrictEqual(open(fixture).els.map(row), TOP(tab).concat(list), fixture);
});

test('an open list reads as the same list: its choices are the list\'s own', () => {
  assert.deepStrictEqual(open('efb_settings_simulation_dropdown_open').els.map(row), TOP('Simulation').concat(SIMULATION));
  assert.deepStrictEqual(byKey(open('efb_settings_simulation_dropdown_open').els, 'dropdown:IRS Align Time').options, ['Real', 'Fast', 'Instant']);
});

test('a field button is pressed as the tablet\'s own', () => {
  const { A, window, els } = open('efb_settings_efb');
  const adj = byKey(els, 'settings-button:EFB Position Adjustment');
  const seen = [];
  ['mouseenter', 'mouseover', 'mousedown', 'mouseup', 'click'].forEach(n => stamped(window, adj).addEventListener(n, () => seen.push(n)));
  assert.strictEqual(A.clickElement(adj.idx), 'ok');
  assert.deepStrictEqual(seen, ['mouseenter', 'mouseover', 'mousedown', 'mouseup', 'click']);
  // Reset Data Collection is the tablet's; whatever it asks, it asks itself.
  assert.strictEqual(byKey(els, 'settings:Reset Data Collection').clickable, true);
});

test('a greyed control says its tooltip as its reason, and keeps its key and its press refusal', () => {
  const { A, els } = open('efb_settings_equipment');
  const nav = byKey(els, 'dropdown:Standby Nav Display');
  assert.deepStrictEqual([nav.text, nav.value, nav.disabled, nav.key], ['Standby Nav Display, ' + LIVERY, 'Covered', true, 'dropdown:Standby Nav Display']);
  const cam = byKey(els, 'switch:Taxi Camera Light');
  assert.deepStrictEqual([cam.text, cam.disabled, cam.announceChange], ['Taxi Camera Light, off, ' + LIVERY, true, true]);
  assert.strictEqual(A.clickElement(cam.idx), 'unavailable');
  // The tooltip is the control's: no line of the page says it on its own.
  assert.ok(!els.some(e => e.text === LIVERY));
});

test('an available control says its tooltip after its state, as one more sentence', () => {
  const els = open('efb_settings_3rdparty').els;
  // NavData Source: its carrier has only `tooltip--left` in the capture, so the tablet shows nothing on hover and nothing is read; the
  // same page with the carrier given the class `tooltip` (the tablet's own condition) reads it after the list's name.
  assert.strictEqual(byKey(els, 'dropdown:NavData Source').text, 'NavData Source');
  const moving = open('efb_settings_3rdparty', w => { w.document.querySelector('.third-party-navdata-field').classList.add('tooltip'); }).els;
  const navdata = byKey(moving, 'dropdown:NavData Source');
  assert.deepStrictEqual([navdata.text, navdata.value, navdata.disabled, navdata.key],
    ['NavData Source. NavData Source cannot be changed while an engine is running or the aircraft is moving', 'Sim Default', false,
      'dropdown:NavData Source']);
  // A field's tooltip (on the setting's wrapper, around the switch) is said with that switch.
  assert.strictEqual(byKey(els, 'switch:Auto Pin SID/STAR/Taxi').text, 'Auto Pin SID/STAR/Taxi, on. Pins the taxi, SID, STAR and approach ' +
    'charts of the FMS flight plan. Some charts may not be found, depending on the chart source and the charts it has for the airport.');
  // A tooltip on the switch's own part (inside it) is said with the switch.
  assert.strictEqual(byKey(open('efb_settings_simulation').els, 'switch:AP Disconnect Protection').text,
    'AP Disconnect Protection, on. Inhibits un-commanded autopilot disconnect when enabled.');
});

// Owner check 39 (fix wave item 9): after a press the window says the control's name and its new state only. The hover text stays in
// the control's line (above); a control the pilot presses whose line carries one also gives the line without it (pressText), which
// the window says around the press in place of the whole line.
test('a pressed control\'s hover text stays in its line, and the line without it is given for the press', () => {
  const TIP = 'Keeps the cabin light levels and colour from your last flight.';
  const o = open('efb_settings_aircraft', w => w.document.querySelectorAll('.switch-button').forEach(sw => sw.addEventListener('click', () => {
    const inp = sw.querySelector('input');
    inp.checked = !inp.checked;
    sw.classList.toggle('active', inp.checked);
  })));
  const cabin = byKey(o.els, 'switch:Cabin Lights Persistence');
  assert.deepStrictEqual([cabin.text, cabin.pressText, cabin.announceChange, cabin.key],
    ['Cabin Lights Persistence, on. ' + TIP, 'Cabin Lights Persistence, on', true, 'switch:Cabin Lights Persistence']);
  // The measured case: the switch pressed. Its line still holds the hover text; what is said of the press is the name and new state.
  assert.strictEqual(o.A.clickElement(cabin.idx), 'ok');
  const pressed = byKey(o.scrape(), 'switch:Cabin Lights Persistence');
  assert.deepStrictEqual([pressed.text, pressed.pressText], ['Cabin Lights Persistence, off. ' + TIP, 'Cabin Lights Persistence, off']);
  // A greyed control says its hover text as its reason: the line without it is its name and state.
  const cam = byKey(open('efb_settings_equipment').els, 'switch:Taxi Camera Light');
  assert.deepStrictEqual([cam.text, cam.pressText], ['Taxi Camera Light, off, ' + LIVERY, 'Taxi Camera Light, off']);
  // A control with no hover text gives none (its line is already its name and state), and neither does a list, a slider or a line.
  for (const f of ['efb_settings_simulation', 'efb_settings_aircraft', 'efb_settings_equipment', 'efb_settings_external', 'efb_settings_audio',
    'efb_settings_3rdparty', 'efb_settings_efb', 'efb_settings_printer', 'efb_settings_callout'])
    for (const e of open(f).els) {
      if (!('pressText' in e)) continue;
      assert.strictEqual(e.kind, 'button', f + ' ' + e.key);
      assert.ok(e.text.indexOf(e.pressText) === 0 && e.text.length > e.pressText.length, f + ' ' + e.key);
    }
  const sim = open('efb_settings_simulation').els;
  assert.ok(!('pressText' in byKey(sim, 'switch:Performance Mode')));
  assert.strictEqual(byKey(sim, 'switch:AP Disconnect Protection').pressText, 'AP Disconnect Protection, on');
  const moving = open('efb_settings_3rdparty', w => { w.document.querySelector('.third-party-navdata-field').classList.add('tooltip'); }).els;
  assert.ok(!('pressText' in byKey(moving, 'dropdown:NavData Source')), 'a list is not pressed: its line is read as before');
});

test('a tooltip is said once, never by a copy the tablet does not show, and an empty one is none', () => {
  // A wrapper and the control's own part both carrying it: said once.
  const twice = open('efb_settings_3rdparty', w => {
    const f = [].filter.call(w.document.querySelectorAll('.third-party-tooltip-field'), x => /Auto Pin/.test(x.textContent))[0];
    const part = f.querySelector('.switch-button__control');
    part.setAttribute('data-tooltip', f.getAttribute('data-tooltip'));
    part.classList.add('tooltip');
  });
  const pin = byKey(twice.els, 'switch:Auto Pin SID/STAR/Taxi');
  assert.strictEqual(pin.text.split('Pins the taxi').length, 2, pin.text);
  // The field around Auto Pin also holds Sync: its tooltip is said by the first control of the field, Auto Pin, not by Sync too.
  assert.strictEqual(byKey(twice.els, 'settings-button:Sync').text, 'Sync');
  // Every settings tab: each tooltip text the page shows is in one element at most, and every hidden copy (data-vis="0") in none.
  for (const f of ['efb_settings_simulation', 'efb_settings_aircraft', 'efb_settings_equipment', 'efb_settings_external', 'efb_settings_audio',
    'efb_settings_3rdparty', 'efb_settings_efb', 'efb_settings_printer', 'efb_settings_callout']) {
    const texts = open(f).els.map(e => e.text);
    for (const tip of ['Pins the taxi', 'pinned on one EFB', 'cannot be changed while', 'Keeps the cabin light', 'Inhibits un-commanded',
      'Disarms the doors', 'keyboard entry opens'])
      assert.ok(texts.filter(t => t.indexOf(tip) >= 0).length <= 1, f + ' ' + tip);
  }
  assert.ok(!open('efb_settings_efb').els.some(e => /managed by livery|Pins the taxi|cannot be changed|Inhibits/.test(e.text)));
  // No Smoking Signs carries data-tooltip="": no tooltip.
  assert.strictEqual(byKey(open('efb_settings_equipment').els, 'dropdown:No Smoking Signs').text, 'No Smoking Signs');
});

test('a data-tooltip whose carrier lacks the class tooltip is not read: the tablet shows none', () => {
  // A made-up carrier with only `tooltip--left` (as SimBrief's and NavData Source's fields in every capture), then the same with
  // the class `tooltip` added (the tablet's own condition for showing it), on No Smoking Signs.
  const TIP = 'Made-up tip for this test.';
  const smoking = w => [].filter.call(w.document.querySelectorAll('.settings-section__ois-options.active .dropdown-field'),
    x => /No Smoking Signs/.test(x.textContent))[0];   // the Equipment tab on screen
  const plant = cls => w => {
    const dd = smoking(w);
    dd.setAttribute('data-tooltip', TIP);
    dd.className += ' ' + cls;
  };
  assert.strictEqual(byKey(open('efb_settings_equipment', plant('tooltip--left')).els, 'dropdown:No Smoking Signs').text, 'No Smoking Signs');
  assert.strictEqual(byKey(open('efb_settings_equipment', plant('tooltip tooltip--left')).els, 'dropdown:No Smoking Signs').text,
    'No Smoking Signs. ' + TIP);
  // The class must be on the carrier itself: one on an element around it does not show the carrier's tooltip.
  const around = open('efb_settings_equipment', w => {
    plant('tooltip--left')(w);
    smoking(w).parentElement.classList.add('tooltip');
  }).els;
  assert.strictEqual(byKey(around, 'dropdown:No Smoking Signs').text, 'No Smoking Signs');
});

test('a tooltip on a field with no control of its own is said with that field\'s line', () => {
  const MADE_UP = 'Made-up tip for this test.';
  const { els } = open('efb_settings_3rdparty', w => {
    const s = w.document.querySelector('.third-party-status');
    s.setAttribute('data-tooltip', MADE_UP);
    s.classList.add('tooltip');
  });
  assert.strictEqual(byKey(els, 'settings-status:NavData Management').text, 'NavData Management: Cycle: 2612 r1. ' + MADE_UP);
  assert.strictEqual(els.filter(e => e.text.indexOf(MADE_UP) >= 0).length, 1);
});

test('a tooltip holding the value of a credential field is never read', () => {
  // A made-up page: the 3rd Party tab's SimBrief box holds a made-up value, and a tooltip elsewhere on the page repeats it.
  const MADE_UP = 'QX7-FAKE-0000';
  // Streamer Mode on or off: an account box's value is never read out of a tooltip (off, it is in the box's own value only).
  for (const streamer of [false, true]) for (const tip of ['Logged in as ' + MADE_UP, 'Logged in as ' + MADE_UP.toLowerCase()]) {
    const { A, els } = open('efb_settings_3rdparty', w => {
      w.document.querySelector('.settings-section__third-party input.input-field__input').value = MADE_UP;
      const f = [].filter.call(w.document.querySelectorAll('.third-party-tooltip-field'), x => /Auto Pin/.test(x.textContent))[0];
      f.setAttribute('data-tooltip', tip);
      streamerMode(w, streamer);
    });
    assert.strictEqual(byKey(els, 'switch:Auto Pin SID/STAR/Taxi').text, 'Auto Pin SID/STAR/Taxi, on');
    assert.ok(!outsideItsBox(A.scrape(), MADE_UP), tip);
    assert.strictEqual(A.scrape().toLowerCase().indexOf(MADE_UP.toLowerCase()) >= 0, !streamer, tip);
  }
  // A box the agent names by length only (a label naming a key) on another tab counts too. The planted tooltip sits on AP Disconnect
  // Protection's track (shown, class `tooltip`): with another value in the box it is read (the positive control), with the made-up
  // value it is not.
  const plant = value => w => {
    const i = [].filter.call(w.document.querySelectorAll('input.input-field__input'), x => x.getAttribute('placeholder') === 'TRED Altitude')[0];
    i.closest('.input-field').querySelector('label').textContent = 'API KEY';
    i.value = value;
    w.document.querySelector('.settings-section__simulation .switch-button__control.tooltip').setAttribute('data-tooltip', 'Key ' + MADE_UP);
  };
  assert.strictEqual(byKey(open('efb_settings_simulation', plant('OTHER-VALUE-9')).els, 'switch:AP Disconnect Protection').text,
    'AP Disconnect Protection, on. Key ' + MADE_UP);
  const hidden = open('efb_settings_simulation', plant(MADE_UP));
  assert.strictEqual(byKey(hidden.els, 'switch:AP Disconnect Protection').text, 'AP Disconnect Protection, on');
  assert.ok(hidden.A.scrape().indexOf(MADE_UP) < 0);
});

test('a credential compares as the tooltip is read: spaces collapsed, any case, and a short one as a whole word only', () => {
  // The secret box's value carries extra spaces: still found in the tooltip that holds it with single spaces.
  const plant = (value, tip) => w => {
    w.document.querySelector('.settings-section__third-party input.input-field__input').value = value;
    const f = [].filter.call(w.document.querySelectorAll('.third-party-tooltip-field'), x => /Auto Pin/.test(x.textContent))[0];
    f.setAttribute('data-tooltip', tip);
  };
  const pinText = (value, tip) => byKey(open('efb_settings_3rdparty', plant(value, tip)).els, 'switch:Auto Pin SID/STAR/Taxi').text;
  assert.strictEqual(pinText('  QX7   FAKE ', 'User qx7 fake'), 'Auto Pin SID/STAR/Taxi, on');
  // A value of spaces only is no value: it hides nothing.
  assert.strictEqual(pinText('   ', 'Pins charts'), 'Auto Pin SID/STAR/Taxi, on. Pins charts');
  // A value shorter than 3 characters hides a tooltip only where it stands as a whole word.
  assert.strictEqual(pinText('ab', 'Pins about charts'), 'Auto Pin SID/STAR/Taxi, on. Pins about charts');
  assert.strictEqual(pinText('ab', 'Pins AB charts'), 'Auto Pin SID/STAR/Taxi, on');
  assert.strictEqual(pinText('7', 'Pins 7 charts'), 'Auto Pin SID/STAR/Taxi, on');
  assert.strictEqual(pinText('7', 'Pins 17 charts'), 'Auto Pin SID/STAR/Taxi, on. Pins 17 charts');
});

test('the mark under a slider is read with it: Recommended, at the position it marks', () => {
  const s = byKey(open('efb_settings_simulation').els, 'slider:Control Response');
  assert.deepStrictEqual([s.text, s.value, s.key], ['Control Response (50%). Recommended: 50', '50', 'slider:Control Response']);
  // The volume's own figure ("80%" beside it) is its value, said once by the slider.
  const audio = open('efb_settings_audio').els;
  assert.deepStrictEqual([byKey(audio, 'slider:Master Volume').text, byKey(audio, 'slider:Master Volume').value], ['Master Volume', '80']);
  assert.ok(!audio.some(e => e.text === '80%'));
  // A mark at no position the page states is read as the word it shows.
  const plain = open('efb_settings_simulation', w => { w.document.querySelector('.slider-control-marker').removeAttribute('style'); });
  assert.strictEqual(byKey(plain.els, 'slider:Control Response').text, 'Control Response (50%). Recommended');
});

// The owner's decision of 2026-12-20 (check 54, "Follow Streamer Mode", [A350-12]). The tablet's own code makes the three boxes
// password inputs while its Streamer Mode is on (run.js, streamerMode); the saved pages hold it off.
const VALUE = 'TESTVALUE12345';
const filled = w => accountInputs(w).forEach(i => { i.value = VALUE; });
const protectedRow = f => [f + ', 14 characters', true, false, undefined];
const read = e => [e.text, e.secret, 'value' in e, e.sensitive];

test('the account boxes follow the tablet\'s own Streamer Mode: read in plain while it is off, protected while it is on', () => {
  // Off: name and value, as any other box; flagged sensitive, the value in the box's own `value` and nowhere else.
  const off = open('efb_settings_3rdparty', filled);
  assert.strictEqual(byKey(off.els, 'switch:Streamer Mode').text, 'Streamer Mode, off');
  for (const f of ACCOUNT_BOXES) {
    const e = byKey(off.els, 'field:' + f);
    assert.deepStrictEqual([e.text, e.value, e.sensitive, e.secret, e.controlType, e.commit], [f, VALUE, true, undefined, 'text', 'enter'], f);
  }
  assert.deepStrictEqual(off.els.filter(e => e.sensitive).map(e => e.key), ACCOUNT_BOXES.map(f => 'field:' + f), 'only the account boxes are flagged');
  assert.ok(!outsideItsBox(off.A.scrape(), VALUE));
  // Switched while the page is read: the next read follows it, each way. (One page at a time: run.js reads the page loaded last.)
  streamerMode(off.window, true);
  assert.ok(off.A.scrape().indexOf(VALUE) < 0);
  assert.deepStrictEqual(read(byKey(off.scrape(), 'field:Hoppie Callsign')), protectedRow('Hoppie Callsign'));
  streamerMode(off.window, false);
  assert.strictEqual(byKey(off.scrape(), 'field:Hoppie Callsign').value, VALUE);
  // On: protected, named by label and length, the value nowhere.
  const on = open('efb_settings_3rdparty', w => { filled(w); streamerMode(w, true); });
  assert.strictEqual(byKey(on.els, 'switch:Streamer Mode').text, 'Streamer Mode, on');
  for (const f of ACCOUNT_BOXES) assert.deepStrictEqual(read(byKey(on.els, 'field:' + f)), protectedRow(f), f);
  assert.ok(on.A.scrape().indexOf(VALUE) < 0);
  // The lengths a protected box says.
  const lengths = open('efb_settings_3rdparty', w => { const i = accountInputs(w); i[0].value = ''; i[1].value = 'X'; i[2].value = VALUE; streamerMode(w, true); });
  assert.deepStrictEqual(ACCOUNT_BOXES.map(f => byKey(lengths.els, 'field:' + f).text),
    ['SimBrief User ID, empty', 'Hoppie Callsign, 1 character', 'Say Intentions, 14 characters']);
});

test('a box of the 3rd Party tab that names no account follows Streamer Mode the same way and is as sensitive', () => {
  // The tablet may add a box to the tab: whatever its label, it holds an account's identity.
  const region = on => open('efb_settings_3rdparty', w => {
    const i = accountInputs(w)[0];
    i.closest('.input-field').querySelector('label').textContent = 'Region';
    i.setAttribute('placeholder', 'Region');
    i.value = VALUE;
    streamerMode(w, on);
  });
  const off = region(false);
  assert.deepStrictEqual([byKey(off.els, 'field:Region').text, byKey(off.els, 'field:Region').value, byKey(off.els, 'field:Region').sensitive], ['Region', VALUE, true]);
  assert.ok(!outsideItsBox(off.A.scrape(), VALUE));
  const on = region(true);
  assert.deepStrictEqual(read(byKey(on.els, 'field:Region')), protectedRow('Region'));
  assert.ok(on.A.scrape().indexOf(VALUE) < 0);
});

// A name is spoken and logged ("<name> was not taken", "<name> not changed"), so an account box's name is its label and nothing the
// tablet prints beside it. The saved page prints no description under the three boxes; nothing says a later tablet will not, and
// such a line could repeat what the box holds. The description here is made up (fix round 1 of the fix wave, 2026-12-20).
test('an account box\'s name is its label only: a description line the tablet prints under it is left out, Streamer Mode off or on', () => {
  const described = (on, words) => open('efb_settings_3rdparty', w => {
    filled(w);
    accountInputs(w).forEach(i => {
      const d = w.document.createElement('small');
      d.className = 'input-field__desc';
      d.textContent = words;
      i.closest('.input-field').appendChild(d);
    });
    streamerMode(w, on);
  });
  for (const words of ['Linked as ' + VALUE, 'Your account name']) {
    const off = described(false, words);
    for (const f of ACCOUNT_BOXES) {
      const e = byKey(off.els, 'field:' + f);
      assert.deepStrictEqual([e.text, e.value, e.sensitive, e.key], [f, VALUE, true, 'field:' + f], words);
    }
    assert.ok(!outsideItsBox(off.A.scrape(), VALUE), words);
    const on = described(true, words);
    for (const f of ACCOUNT_BOXES) assert.deepStrictEqual(read(byKey(on.els, 'field:' + f)), protectedRow(f), words);
    assert.ok(on.A.scrape().indexOf(VALUE) < 0, words);
  }
  // Any other box keeps the description the tablet prints under it in its name, as before.
  const plain = open('efb_settings_simulation', w => {
    const i = [].filter.call(w.document.querySelectorAll('input.input-field__input'), x => x.getAttribute('placeholder') === 'TRED Altitude')[0];
    const d = w.document.createElement('small');
    d.className = 'input-field__desc';
    d.textContent = 'Between 400 and 5000';
    i.closest('.input-field').appendChild(d);
  });
  assert.ok(plain.els.some(e => e.controlType === 'text' && /, Between 400 and 5000$/.test(e.text) && !e.sensitive), 'a plain box lost its description');
});

test('an account box is protected whenever Streamer Mode cannot be read as off (fail closed)', () => {
  const streamerSwitch = w => [].filter.call(w.document.querySelectorAll('.settings-section__third-party .switch-button'), x => /Streamer Mode/.test(x.textContent))[0];
  const cases = {
    'the switch on, the boxes not masked by the tablet': w => { streamerSwitch(w).classList.add('active'); streamerSwitch(w).querySelector('input').checked = true; },
    'the switch checked without its class': w => { streamerSwitch(w).querySelector('input').checked = true; },
    'the switch with its class, not checked': w => { streamerSwitch(w).classList.add('active'); },
    'the switch gone from the tab': w => { streamerSwitch(w).parentNode.removeChild(streamerSwitch(w)); },
    'the switch without its input': w => { const i = streamerSwitch(w).querySelector('input'); i.parentNode.removeChild(i); },
    'the switch under another name': w => { streamerSwitch(w).querySelector('label').textContent = 'Privacy'; },
    'a Streamer Mode switch on another tab only': w => {
      const s = streamerSwitch(w);
      w.document.querySelector('.settings-section__simulation').appendChild(s);
    },
    'two Streamer Mode switches that disagree': w => {
      const copy = streamerSwitch(w).cloneNode(true);
      copy.classList.add('active'); copy.querySelector('input').checked = true;
      streamerSwitch(w).parentNode.appendChild(copy);
    },
    'the boxes password inputs, the switch off': w => { accountInputs(w).forEach(i => { i.type = 'password'; }); }
  };
  for (const name of Object.keys(cases)) {
    const { A, els } = open('efb_settings_3rdparty', w => { filled(w); cases[name](w); });
    for (const f of ACCOUNT_BOXES) assert.deepStrictEqual(read(byKey(els, 'field:' + f)), protectedRow(f), name + ': ' + f);
    assert.ok(A.scrape().indexOf(VALUE) < 0, name);
  }
  // One box alone a password input: that box is protected, the others follow the switch.
  const one = open('efb_settings_3rdparty', w => { filled(w); accountInputs(w)[1].type = 'password'; });
  assert.deepStrictEqual(ACCOUNT_BOXES.map(f => !!byKey(one.els, 'field:' + f).secret), [false, true, false]);
});

test('turning Streamer Mode on is never missed by the reader\'s own change gate', () => {
  const { A, window } = load('efb_settings_3rdparty', { agent: 'efb', gate: true, before: filled });
  assert.ok(A.scrape().indexOf(VALUE) >= 0);
  assert.deepStrictEqual(JSON.parse(A.scrape()), { ok: true, unchanged: true });
  streamerMode(window, true);   // no wait: the gate must not answer "unchanged" on the very next read
  const next = A.scrape();
  assert.ok(next.indexOf('"unchanged"') < 0, 'the read after the switch was skipped');
  assert.ok(next.indexOf(VALUE) < 0);
  assert.strictEqual(byKey(JSON.parse(next).elements, 'field:SimBrief User ID').text, 'SimBrief User ID, 14 characters');
});

test('a value typed into an account box reaches the box and nothing else, Streamer Mode off or on', () => {
  // The fixture keeps nothing typed: its boxes hold no value attribute.
  const fixture = open('efb_settings_3rdparty');
  const boxes = accountInputs(fixture.window);
  assert.strictEqual(boxes.length, 3);
  for (const b of boxes) assert.ok(!b.hasAttribute('value'), b.getAttribute('placeholder'));
  // Typed into (a made-up value, through the agent's own set, flagged by the window or not): the tablet's own box holds it; nothing
  // the agent writes to the page holds it, and what it returns holds it only in that box's own value, and only with Streamer Mode off.
  for (const streamer of [false, true]) for (const flagged of [false, true]) {
    const { A, window, els } = open('efb_settings_3rdparty', w => streamerMode(w, streamer));
    A.SET_WAIT_MS = 0;
    for (const f of ACCOUNT_BOXES) {
      const box = byKey(els, 'field:' + f);
      const res = flagged ? A.setValue(box.idx, VALUE, true) : A.setValue(box.idx, VALUE);
      assert.strictEqual(res, 'ok', f);
      assert.strictEqual(stamped(window, box).value, VALUE, 'the tablet\'s box holds what was typed');
    }
    const json = A.scrape(), after = JSON.parse(json).elements;
    assert.ok(!outsideItsBox(json, VALUE), 'streamer ' + streamer);
    assert.strictEqual(json.indexOf(VALUE) >= 0, !streamer);
    assert.ok(!after.some(e => e.kind === 'alert'), 'a set the tablet took says nothing');
    for (const el of window.document.querySelectorAll('*'))
      for (const a of el.attributes)
        if (/^data-|^title$|^aria-/.test(a.name)) assert.ok(a.value.indexOf(VALUE) < 0, el.tagName + ' ' + a.name);
    assert.strictEqual(byKey(after, 'field:SimBrief User ID').text, streamer ? 'SimBrief User ID, 14 characters' : 'SimBrief User ID');
  }
});

test('a set the tablet refuses on an account box says the box was not taken, never the value, Streamer Mode off or on', () => {
  for (const streamer of [false, true]) for (const flagged of [false, true]) {
    const o = open('efb_settings_3rdparty', w => streamerMode(w, streamer));
    o.A.SET_WAIT_MS = 0;
    const sb = byKey(o.els, 'field:SimBrief User ID');
    stamped(o.window, sb).addEventListener('change', e => { e.target.value = ''; });   // the tablet keeps nothing
    assert.strictEqual(flagged ? o.A.setValue(sb.idx, VALUE, true) : o.A.setValue(sb.idx, VALUE), 'ok');
    const json = o.A.scrape();
    assert.ok(json.indexOf(VALUE) < 0, 'streamer ' + streamer + ', flagged ' + flagged);
    assert.deepStrictEqual(JSON.parse(json).elements.filter(e => e.kind === 'alert').map(e => e.text), ['SimBrief User ID was not taken']);
  }
});

test('a password box anywhere in settings, and a box named ID, KEY, LOGON, PASSWORD or TOKEN, is named by its length only', () => {
  const MADE_UP = 'made-up-77';
  // Whatever the tablet's Streamer Mode says: only the 3rd Party tab's own boxes follow it.
  for (const label of ['Pilot ID', 'API KEY', 'LOGON', 'PASSWORD', 'TOKEN']) {
    const { A, els } = open('efb_settings_simulation', w => {
      const i = [].filter.call(w.document.querySelectorAll('input.input-field__input'), x => x.getAttribute('placeholder') === 'TRED Altitude')[0];
      i.closest('.input-field').querySelector('label').textContent = label;
      i.value = MADE_UP;
    });
    const box = byKey(els, 'field:' + label);
    assert.deepStrictEqual([box.text, box.secret, 'value' in box, box.sensitive], [label + ', 10 characters', true, false, undefined], label);
    assert.ok(A.scrape().indexOf(MADE_UP) < 0, label);
  }
});
