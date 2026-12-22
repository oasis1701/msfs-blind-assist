const { test } = require('node:test');
const assert = require('node:assert');
const fs = require('fs');
const path = require('path');
const { load } = require('./run');

// Plan v2-08 Task 3: the page on screen, the header, the dashboard, the quick menu, the notification list and the tablet's own
// questions, on pages captured live (fixtures/efb_*.html). The expected lists below were read against each fixture's markup.
const read = (fixture, before) => {
  const { A, window } = load(fixture, { agent: 'efb', before });
  const r = JSON.parse(A.scrape());
  assert.strictEqual(r.ok, true, r.error);
  // A tablet switched off (efb_power_off) is answered {ok, off} with no element at all (Task 9's gate): nothing is read. Only that
  // fixture: any other read as off would pass the checks below with nothing read, so it fails here.
  assert.strictEqual(!!r.off, fixture === 'efb_power_off', fixture + (r.off ? ' was read as switched off' : ' was not read as switched off'));
  return { A, window, page: r.page, els: r.off ? [] : r.elements };
};
const texts = els => els.map(e => e.text);
// The hover tooltips of the flight info card's keys, read with them (Task 10b).
const SIMBRIEF_TIP = 'SimBrief ID missing';
const NAVIGRAPH_TIP = 'Log in to Navigraph to create flight plans';

// Every other page of the tablet, one fixture each, and the name its page is read under.
const PAGES = [
  ['efb_dashboard', 'Dashboard'], ['efb_flightplanner', 'Flight Planner'], ['efb_flightops', 'Flight Ops'],
  ['efb_ofp_plan', 'Route Documents'], ['efb_groundops', 'Ground Ops'], ['efb_failures', 'Failures & Situations'],
  ['efb_autosave', 'Autosave'], ['efb_settings_efb', 'Settings'], ['efb_charts', 'Charts'],
  ['efb_throttle', 'Throttle Calibration'], ['efb_gsx', 'GSX'], ['efb_panelstate_custom', 'Custom Panel State'],
  ['efb_notepad', 'Notepad'], ['efb_dashboard_full', 'Dashboard'], ['efb_fo_dashboard_full', 'Dashboard']
];

test('the page on screen is named first', () => {
  for (const [fixture, name] of PAGES) {
    const { page, els } = read(fixture);
    assert.strictEqual(page, name, fixture);
    assert.strictEqual(els[0].kind, 'heading', fixture);
    assert.strictEqual(els[0].level, 1, fixture);
    assert.strictEqual(els[0].text, name, fixture);
  }
});

test('Settings, two nested pages, is named once', () => {
  const { els } = read('efb_settings_efb');
  assert.strictEqual(els.filter(e => e.kind === 'heading' && e.level === 1).length, 1);
});

// Every element the agent stamps must be one a pilot could see: not in a hidden page, a hidden box, a closed quick menu or a closed
// notification list.
function assertNothingHiddenStamped(window, fixture) {
  const stamped = window.document.querySelectorAll('[data-a350-efb-idx]');
  for (const e of stamped) {
    assert.ok(!e.closest('.page--hide, .hidden'), fixture + ': a hidden box is stamped: ' + e.outerHTML.slice(0, 80));
    const menu = e.closest('.efb-settings-menu');
    assert.ok(!menu || /(^| )active( |$)/.test(menu.className), fixture + ': a closed quick menu is stamped');
    const list = e.closest('.notification-list');
    assert.ok(!list || list.getAttribute('data-open') === 'true' || !list.contains(e) || e.matches('button.btn-trigger'),
      fixture + ': a closed notification list is stamped');
  }
}

// A heading or a line is not stamped, so the stamp check cannot see it: its words must not be words only a hidden box holds (a hidden
// page, a `hidden` box, a box the tablet drew with no size). A word a shown box also holds is not a leak. The page's own
// name (the level 1 heading) is the app's, taken from the page's class, so it is not compared.
function assertNoHiddenWords(window, els, fixture) {
  const hiddenOnly = new Set(), shownWords = new Set();
  for (const e of window.document.body.querySelectorAll('*')) {
    // The words an element holds itself (its own text nodes), so a heading with a picture inside it still counts.
    const t = [].filter.call(e.childNodes, n => n.nodeType === 3).map(n => n.nodeValue).join(' ').replace(/\s+/g, ' ').trim();
    if (t.length < 6) continue;   // a short word is as likely a part of a shown line
    // The capture marks every undrawn element itself (the root panel carries a mark too, so ancestors are not asked).
    const hidden = !!e.closest('.page--hide, .hidden') || e.getAttribute('data-vis') === '0';
    if (hidden) hiddenOnly.add(t); else shownWords.add(t);
  }
  for (const w of shownWords) hiddenOnly.delete(w);
  for (const e of els.filter(x => x.idx === 0 && ((x.kind === 'heading' && x.level > 1) || x.kind === 'static'))) {
    for (const w of hiddenOnly)
      assert.ok(e.text.indexOf(w) < 0, fixture + ': ' + e.kind + ' "' + e.text.slice(0, 60) + '" holds hidden words "' + w.slice(0, 40) + '"');
  }
}

test('nothing hidden is read', () => {
  const dir = path.join(__dirname, 'fixtures');
  const fixtures = fs.readdirSync(dir).filter(f => /^efb_.*\.html$/.test(f)).map(f => f.replace(/\.html$/, ''));
  assert.ok(fixtures.length >= 50);
  for (const fixture of fixtures) {
    const { window, els } = read(fixture);
    assertNothingHiddenStamped(window, fixture);
    assertNoHiddenWords(window, els, fixture);
  }
  // The full captures keep every page whole; only the dashboard on screen is read, and a closed quick menu or list adds nothing.
  for (const fixture of ['efb_dashboard_full', 'efb_fo_dashboard_full']) {
    const t = texts(read(fixture).els).join('|');
    for (const word of ['Enter ZFW', 'Weight & Balance', 'Load Aircraft', 'Cold and Dark', 'Brightness', 'No Notifications', 'Clear history',
      'Resend Loadsheet', 'Jump Ahead', 'Create New Save', 'Navigraph', 'Back'])
      assert.ok(t.indexOf(word) < 0, fixture + ' reads "' + word + '"');
  }
});

test('a hidden page is not read even when it has a measured box', () => {
  // A page hidden by its class is dropped by the class, whatever the box measures (the OIS agent's rule).
  const { els } = read('efb_dashboard_full', w => {
    w.document.querySelectorAll('.page--hide, .page--hide *').forEach(e => e.removeAttribute('data-vis'));
  });
  const t = texts(els).join('|');
  assert.ok(t.indexOf('Enter ZFW') < 0 && t.indexOf('Weight & Balance') < 0);
  assert.strictEqual(els[0].text, 'Dashboard');
});

test('the dashboard\'s buttons read in their order', () => {
  for (const fixture of ['efb_dashboard', 'efb_dashboard_plan', 'efb_dashboard_full', 'efb_fo_dashboard_full']) {
    const { els } = read(fixture);
    const buttons = els.filter(e => e.key && e.key.indexOf('dash:') === 0);
    // The first officer's dashboard has no Settings entry (efb_fo_dashboard_full draws eight buttons): read as drawn.
    const entries = ['Charts', 'Flight Ops', 'Ground Ops', 'Throttle Calibration', 'Autosave', 'Failures & Situations', 'GSX', 'Notepad'];
    assert.deepStrictEqual(texts(buttons), fixture === 'efb_fo_dashboard_full' ? entries : entries.concat('Settings'), fixture);
    assert.ok(buttons.every(b => b.kind === 'button' && b.clickable === true && b.idx > 0), fixture);
  }
});

test('the dashboard with a plan reads in full', () => {
  const { els } = read('efb_dashboard_plan');
  assert.deepStrictEqual(els.map(e => (e.kind === 'heading' ? '#'.repeat(e.level) + ' ' : e.kind === 'button' ? '[' : '') + e.text + (e.kind === 'button' ? ']' : '')), [
    '# Dashboard', '[Notifications]', '[Quick menu]',
    '[Charts]', '[Flight Ops]', '[Ground Ops]', '[Throttle Calibration]', '[Autosave]', '[Failures & Situations]', '[GSX]', '[Notepad]', '[Settings]',
    // No tooltip: in this capture neither key's carrier has the class `tooltip`, so the tablet shows none on hover (Task 10b fix 1).
    '## Flight Info', '[Simbrief]', 'DLH350', 'EDHI — LFBO', 'Date: DECEMBER 19, 2026', 'Air Time: 01:52', 'ETD: 01:35 UTC',
    'ETA: 03:55 UTC', '[Plan flight?]',
    '## Performance Calculator', 'EDHI Finkenwerder', 'RWY: 23', 'TORA: 3272 M', 'TOW: 230.0 T', 'MTOW: 283.0 T', 'V1: 144', 'VR: 144',
    'V2: 151', 'Conf: 1+F', 'THS: 26.4 %', 'Thrust: FLX 67 °C',
    '## Weather', 'Airports', '[EDHI (selected)]', '[LFBO]', '[LEBL]', '[Refresh weather]', 'VFR', 'Winds: 090/4 kt', 'Ceilling: >9,999 ft',
    'Visibility: 9650 m', '### METAR', 'EDHI 190050Z AUTO 09004KT 060V120 9999 // FEW044/// SCT100/// 04/03 Q0997',
    '## Ground Operations', 'ZFW: 166.3 T', 'MACZFW: 29.4 %', 'GW: 183.2 T', 'MACGW: 29.7 %', 'Fuel in Tanks: 16.9 T', 'Pax: 252',
    'Boarding Completed: -- : --', '[GPU, on]', '[Chocks, on]'
  ]);
});

test('the dashboard\'s summaries read as lines', () => {
  // With a plan: flight info, weather and ground operations, each figure with its label and unit.
  const plan = texts(read('efb_dashboard_plan').els);
  for (const line of ['DLH350', 'EDHI — LFBO', 'ETD: 01:35 UTC', 'Winds: 090/4 kt', 'Visibility: 9650 m', 'ZFW: 166.3 T', 'Fuel in Tanks: 16.9 T'])
    assert.ok(plan.indexOf(line) >= 0, line);
  // Without one: what the tablet shows instead, and nothing it keeps hidden (no callsign, no performance figures).
  const none = read('efb_dashboard').els;
  assert.deepStrictEqual(texts(none).slice(12), ['Flight Info', 'Simbrief', 'Awaiting Data', 'Performance Calculator',
    'Awaiting Data. Initiated through OIS', 'Weather', 'Airports', 'ORIG (selected)', 'DEST', '_ _ _ _', 'Winds: ----', 'Ceilling: ----',
    'Visibility: ----', 'METAR', 'Awaiting Data', 'Ground Operations', 'ZFW: 140.0 T', 'MACZFW: 25.9 %', 'GW: 151.8 T',
    'MACGW: 26.4 %', 'Fuel in Tanks: 11.8 T', 'Pax: 132', 'Boarding Completed: -- : --', 'GPU, on', 'Chocks, on']);
  assert.ok(!texts(none).some(t => /^(V1|VR|V2|DLH350)/.test(t)));
  // A line is not an element a pilot presses.
  assert.ok(none.filter(e => e.kind === 'static').every(e => e.idx === 0 && !e.clickable));
});

test('the dashboard\'s GPU and Chocks switches read with their state', () => {
  const { els } = read('efb_dashboard_plan');
  assert.deepStrictEqual(els.filter(e => e.key && e.key.indexOf('switch:') === 0).map(e => e.text), ['GPU, on', 'Chocks, on']);
  assert.ok(els.filter(e => e.key && e.key.indexOf('switch:') === 0).every(e => e.clickable && e.idx > 0 && e.announceChange === true));
  assert.ok(els.every(e => !e.controlType));   // the dashboard holds no field
});

test('Back reads as Back and is absent on the dashboard', () => {
  assert.ok(!texts(read('efb_dashboard').els).includes('Back'));
  const { A, window, els } = read('efb_autosave');
  assert.deepStrictEqual(texts(els).slice(0, 4), ['Autosave', 'Back', 'Notifications', 'Quick menu']);
  const back = els[1];
  assert.strictEqual(back.kind, 'button');
  assert.strictEqual(back.clickable, true);
  const target = window.document.querySelector('button.btn--back');
  let clicks = 0;
  target.addEventListener('click', () => { clicks++; });
  assert.strictEqual(A.clickElement(back.idx), 'ok');
  assert.strictEqual(clicks, 1);
});

test('the header\'s pictures are named, a printed word is not changed', () => {
  const { els } = read('efb_dashboard_plan');
  assert.deepStrictEqual(texts(els.slice(1, 3)), ['Notifications', 'Quick menu']);
  assert.ok(els.some(e => e.text === 'Plan flight?') && els.some(e => e.text === 'Simbrief'));
});

// The tablet shows a tooltip only through its `.tooltip` style rules: the carrier of data-tooltip needs the class `tooltip` itself
// (measured live 2026-12-19: with a SimBrief ID set the tablet takes the class off and keeps the attribute, so "SimBrief ID missing"
// would be false). In every dashboard capture the Simbrief carrier has only `tooltip--left` and the Plan flight? carrier no class.
const withTooltipClass = sel => w => w.document.querySelectorAll(sel).forEach(e => e.classList.add('tooltip'));
const SIMBRIEF_BOX = '.flight-info-widget__simbrief';
const PLAN_BOX = '[data-tooltip="' + NAVIGRAPH_TIP + '"]';

test('a flight info key whose carrier lacks the class tooltip says no tooltip, in every capture', () => {
  for (const f of ['efb_dashboard', 'efb_dashboard_plan', 'efb_dashboard_notifications', 'efb_dashboard_quickmenu', 'efb_dashboard_full',
    'efb_fo_dashboard_full']) {
    const els = read(f).els;
    assert.strictEqual(els.find(e => e.key === 'card-button:Simbrief').text, 'Simbrief', f);
    assert.ok(!texts(els).some(t => t.indexOf(SIMBRIEF_TIP) >= 0 || t.indexOf(NAVIGRAPH_TIP) >= 0), f);
  }
});

test('a flight info key says its tooltip while its carrier has the class tooltip, once, and a copy not shown says none', () => {
  // The first officer's full dashboard with both carriers given the class: both keys, each with its own tooltip, once, no line of its own.
  const fo = read('efb_fo_dashboard_full', withTooltipClass(SIMBRIEF_BOX + ', ' + PLAN_BOX)).els;
  assert.deepStrictEqual(fo.filter(e => e.key === 'card-button:Simbrief' || e.key === 'card-button:Plan flight?').map(e => [e.text, e.idx > 0]),
    [['Simbrief. ' + SIMBRIEF_TIP, true], ['Plan flight? ' + NAVIGRAPH_TIP, true]]);
  for (const tip of [SIMBRIEF_TIP, NAVIGRAPH_TIP]) {
    assert.strictEqual(texts(fo).filter(t => t.indexOf(tip) >= 0).length, 1, tip);
    assert.ok(!fo.some(e => e.idx === 0 && e.text.indexOf(tip) >= 0), tip);
  }
  // The captain's full dashboard: its Plan flight? is a copy the tablet does not show (data-vis="0"): no key, no tooltip, class or not.
  const cpt = read('efb_dashboard_full', withTooltipClass(SIMBRIEF_BOX + ', ' + PLAN_BOX)).els;
  const sb = cpt.find(e => e.key === 'card-button:Simbrief');
  assert.deepStrictEqual([sb.text, sb.kind, sb.clickable, sb.disabled], ['Simbrief. ' + SIMBRIEF_TIP, 'button', true, false]);
  assert.ok(!cpt.some(e => e.key === 'card-button:Plan flight?'));
  assert.ok(!texts(cpt).some(t => t.indexOf(NAVIGRAPH_TIP) >= 0));
  assert.strictEqual(texts(cpt).filter(t => t.indexOf(SIMBRIEF_TIP) >= 0).length, 1);
});

test('a press reaches the element it names, and a set on a button says it takes no value', () => {
  const { A, window, els } = read('efb_dashboard_plan');
  const charts = els.find(e => e.text === 'Charts');
  const seen = [];
  const target = window.document.querySelector('[data-a350-efb-idx="' + charts.idx + '"]');
  ['mouseenter', 'mouseover', 'mousedown', 'mouseup', 'click'].forEach(n => target.addEventListener(n, () => seen.push(n)));
  assert.strictEqual(A.clickElement(charts.idx), 'ok');
  assert.deepStrictEqual(seen, ['mouseenter', 'mouseover', 'mousedown', 'mouseup', 'click']);
  assert.strictEqual(A.setValue(charts.idx, 'x'), 'not a field');
});

test('the quick menu reads only while open', () => {
  const closed = texts(read('efb_dashboard').els);
  for (const word of ['EFB Power', 'Noise Cancelling', 'Turnaround', 'Adjust EFB Mount', 'Time Acceleration', 'Panel States',
    'Cold and Dark', 'On APU', 'Custom Panel State'])
    assert.ok(!closed.some(t => t.indexOf(word) === 0), word);
  assert.strictEqual(closed.filter(t => t === 'Quick menu').length, 1);   // the header button only, no heading
  const { els } = read('efb_dashboard_quickmenu');
  const open = els.filter(e => e.key && /^(qm|heading:quickmenu|qm-heading|slider|choice)/.test(e.key));
  assert.deepStrictEqual(open.map(e => (e.kind === 'heading' ? '#'.repeat(e.level) + ' ' : '') + e.text), [
    '## Quick menu', 'Brightness', 'EFB Power', 'Noise Cancelling, off', 'Turnaround', 'Adjust EFB Mount', 'Notepad', 'Settings',
    'Time Acceleration', '### Panel States', 'Cold and Dark', 'Ready for Takeoff', 'On APU', 'On GPU', 'Custom Panel State',
    'Cabin Lights']);
  // The sliders and the time acceleration choices (Task 4): a slider with its value, a choice as one set with the picked one.
  const bright = els.find(e => e.text === 'Brightness'), cabin = els.find(e => e.text === 'Cabin Lights'), accel = els.find(e => e.text === 'Time Acceleration');
  assert.deepStrictEqual([bright.controlType, bright.value, bright.min, bright.max, bright.step], ['range', '80', 0, 100, 0.1]);
  assert.deepStrictEqual([cabin.controlType, cabin.value, cabin.min, cabin.max, cabin.step], ['range', '0', 0, 100, 1]);
  assert.deepStrictEqual([accel.controlType, accel.value, accel.options], ['select', 'OFF', ['OFF', '2x', '4x']]);
  // The menu comes before the page's own content, and a press on one of its buttons reaches that button.
  assert.ok(texts(els).indexOf('Quick menu', 3) < texts(els).indexOf('Charts'));
  assert.ok(open.filter(e => e.kind === 'button').every(e => e.clickable === true && e.idx > 0));
  // Jump Ahead (a section the tablet hides) and the closed panel-state question are not read.
  assert.ok(!texts(els).some(t => /Jump Ahead|Confirm Panel State|Waypoint/.test(t)));
});

test('a notification reads once', () => {
  // Closed, the list says nothing, whatever the tablet keeps in it.
  const closed = texts(read('efb_dashboard_plan').els);
  assert.ok(!closed.some(t => /Simbrief imported|Payload set|Please import/.test(t)));
  assert.ok(!closed.includes('Clear history') && !closed.includes('Remove'));
  // Open with one warning: the words once, with their time, then their own remove button (a picture-only key, named by the app),
  // then Clear history.
  const { els } = read('efb_dashboard_notifications');
  const t = texts(els);
  assert.strictEqual(t.filter(x => x.indexOf('Please import from Simbrief first.') >= 0).length, 1);
  assert.deepStrictEqual(t.slice(3, 7), ['Notifications', '01:59 L: Please import from Simbrief first.', 'Remove', 'Clear history']);
  assert.strictEqual(els[3].kind, 'heading');
  assert.ok(els.filter(e => e.kind === 'button').slice(2, 4).every(b => b.clickable && b.idx > 0));
  // Several: opened by hand on the fixture that holds four.
  const four = read('efb_dashboard_plan', w => {
    const list = w.document.querySelector('.notification-list');
    list.setAttribute('data-open', 'true');
    list.querySelectorAll('*').forEach(e => e.removeAttribute('data-vis'));
  }).els;
  const lines = four.filter(e => e.key && e.key.indexOf('notification:') === 0 && e.key !== 'notification:clear').map(e => e.text);
  assert.deepStrictEqual(lines, ['02:22 L: Aircraft load Applied', '02:22 L: Payload set to aircraft.', '02:07 L: Simbrief imported',
    '01:59 L: Please import from Simbrief first.']);
  assert.strictEqual(four.filter(e => e.text === 'Remove').length, 4);
  // Empty: "No Notifications" once.
  const empty = read('efb_dashboard', w => {
    const list = w.document.querySelector('.notification-list');
    list.setAttribute('data-open', 'true');
    list.querySelectorAll('*').forEach(e => e.removeAttribute('data-vis'));
  }).els;
  assert.strictEqual(texts(empty).filter(x => x === 'No Notifications').length, 1);
  assert.ok(!texts(empty).includes('Clear history'));
});

test('the tablet\'s own question reads first with its own buttons', () => {
  const expectQuestion = (fixture, before, text, buttons, field) => {
    const { A, els } = read(fixture, before);
    // First, alone: the question, its name box if it has one, its buttons, and nothing of the page behind it.
    assert.strictEqual(els[0].kind, 'alert', fixture);
    assert.strictEqual(els[0].live, 'assertive', fixture);
    assert.strictEqual(els[0].text, text, fixture);
    const rest = els.slice(1);
    assert.deepStrictEqual(rest.filter(e => e.kind === 'button').map(e => e.text), buttons, fixture);
    assert.deepStrictEqual(rest.filter(e => e.controlType === 'text').map(e => e.text), field ? [field] : [], fixture);
    assert.strictEqual(rest.length, buttons.length + (field ? 1 : 0), fixture);
    assert.ok(rest.filter(e => e.kind === 'button').every(e => e.clickable && e.idx > 0), fixture);
    // The window adds no button of its own.
    assert.ok(!els.some(e => /^(Yes|No|OK)$/i.test(e.text)), fixture);
    return A;
  };
  expectQuestion('efb_autosave_create_question', null, 'Create New Save', ['Cancel', 'Create Save'], 'Enter save name...');
  expectQuestion('efb_quickmenu_onapu_question', null, "Confirm Panel State 'On APU'", ['Cancel', 'Confirm']);
  expectQuestion('efb_quickmenu_panelstate_question', null, "Confirm Panel State 'Cold and Dark'", ['Cancel', 'Confirm']);
  expectQuestion('efb_quickmenu_turnaround_question', null,
    'Turnaround Start: Are you sure you want to start the turnaround? This will clear all flight related data. Options are not affected.',
    ['CANCEL', 'START']);
  // Resend Loadsheet is hidden in every capture: shown here by hand, as the OIS tests show a hidden block, to prove the rule holds for it.
  expectQuestion('efb_groundops_maintenance', w => {
    const q = w.document.querySelector('.popup-resend-loadsheet');
    q.classList.remove('hidden');
    q.removeAttribute('data-vis');
    q.querySelectorAll('*').forEach(e => e.removeAttribute('data-vis'));
  }, 'Resend Loadsheet: Are you sure you want to continue?', ['Cancel', 'Confirm']);
  // Closed (hidden in the capture), the same box says nothing.
  assert.ok(!texts(read('efb_groundops_maintenance').els).some(t => /Resend Loadsheet/.test(t)));
});

test('a question\'s name box has a label and its value (a save name is not secret), and nothing of the page is read through it', () => {
  const { els } = read('efb_autosave_create_question', w => { w.document.querySelector('.autosave-popup input').value = 'My save'; });
  const box = els.find(e => e.controlType === 'text');
  assert.strictEqual(box.text, 'Enter save name...');
  assert.strictEqual(box.value, 'My save');
  assert.ok(!box.secret);
  assert.strictEqual(els.length, 4);   // the question, its box, Cancel, Create Save
});

test('a question nested inside another matched box is read once', () => {
  // The autosave question is a .popup-overlay holding a .popup: both match, the question is one.
  const { els } = read('efb_autosave_create_question', w => {
    const content = w.document.querySelector('.autosave-popup .popup-content');
    content.classList.add('popup');
  });
  assert.strictEqual(els.filter(e => e.kind === 'alert').length, 1);
  assert.strictEqual(els.filter(e => e.text === 'Create Save').length, 1);
  assert.strictEqual(els.filter(e => e.controlType === 'text').length, 1);
});

test('the Settings page reads its tab row and its controls (the page\'s own words are Task 8)', () => {
  const { els } = read('efb_settings_efb');
  const t = texts(els);
  assert.deepStrictEqual(t.slice(0, 13), ['Settings', 'Back', 'Notifications', 'Quick menu', 'Simulation', 'Aircraft', 'Equipment', 'External',
    'Printer', 'EFB (selected)', 'Audio', 'Callout', '3rd Party']);
  assert.ok(t.includes('Autosave Interval [m]'));
});

// Task 10d: the Weather card's airports are one button each (measured live 2026-12-19: a press on a div.wx-icao switches the card).
const weatherCard = els => {
  const from = els.findIndex(e => e.kind === 'heading' && e.text === 'Weather');
  const to = els.findIndex((e, i) => i > from && e.kind === 'static' && /^(EDHI|EDDB) 19\d{4}Z/.test(e.text));
  return els.slice(from, to + 1).map(e => [e.kind, e.text, e.key, e.idx > 0]);
};

test('the weather card reads its airports as buttons, the shown one selected, line by line (card on the origin)', () => {
  assert.deepStrictEqual(weatherCard(read('efb_dashboard_wx_origin').els), [
    ['heading', 'Weather', 'card:Weather', false], ['static', 'Airports', 'wx:airports', false],
    ['button', 'EDHI (selected)', 'wx:origin', true], ['button', 'EDDB', 'wx:destination', true], ['button', 'EDDP', 'wx:alternate', true],
    ['button', 'Refresh weather', 'card-button:Refresh weather', true], ['static', 'VFR', 'wx:category', false],
    ['static', 'Winds: 090/4 kt', 'stat:Winds', false], ['static', 'Ceilling: 5100 ft', 'stat:Ceilling', false],
    ['static', 'Visibility: 9650 m', 'stat:Visibility', false], ['heading', 'METAR', 'card-heading:METAR', false],
    ['static', 'EDHI 190620Z AUTO 09004KT 9999 // OVC051/// 05/03 Q0995', 'wx:report:text', false]]);
});

test('the weather card on the destination: the mark and the card\'s lines follow, the keys do not move', () => {
  assert.deepStrictEqual(weatherCard(read('efb_dashboard_wx_destination').els), [
    ['heading', 'Weather', 'card:Weather', false], ['static', 'Airports', 'wx:airports', false],
    ['button', 'EDHI', 'wx:origin', true], ['button', 'EDDB (selected)', 'wx:destination', true], ['button', 'EDDP', 'wx:alternate', true],
    ['button', 'Refresh weather', 'card-button:Refresh weather', true], ['static', 'VFR', 'wx:category', false],
    ['static', 'Winds: 150/5 kt', 'stat:Winds', false], ['static', 'Ceilling: >9,999 ft', 'stat:Ceilling', false],
    ['static', 'Visibility: >10,000 m', 'stat:Visibility', false], ['heading', 'METAR', 'card-heading:METAR', false],
    ['static', 'EDDB 190620Z AUTO 15005KT CAVOK 02/01 Q0999 NOSIG', 'wx:report:text', false]]);
});

test('an airport button presses its own div.wx-icao (origin, destination, alternate)', () => {
  for (const [key, cls, code] of [['wx:origin', 'wx-origin', 'EDHI'], ['wx:destination', 'wx-destination', 'EDDB'], ['wx:alternate', 'wx-alternate', 'EDDP']]) {
    const { A, window, els } = read('efb_dashboard_wx_origin');
    const b = els.find(e => e.key === key);
    assert.strictEqual(b.kind, 'button');
    assert.strictEqual(b.clickable, true);
    const target = window.document.querySelector('div.wx-icao.' + cls);
    assert.strictEqual(target.textContent.trim(), code);
    const hit = [];
    for (const ev of ['mousedown', 'mouseup', 'click']) target.addEventListener(ev, () => hit.push(ev));
    assert.strictEqual(A.clickElement(b.idx), 'ok', key);
    assert.ok(hit.includes('click'), key + ' reached ' + hit.join());
    assert.strictEqual(window.document.querySelectorAll('[data-a350-efb-idx="' + b.idx + '"]').length, 1);
  }
});

test('an airport with none of the three roles is read after them by its code', () => {
  const { els } = read('efb_dashboard_wx_origin', w => {
    const alt = w.document.querySelector('div.wx-icao.wx-alternate');
    alt.classList.remove('wx-alternate');
    const origin = w.document.querySelector('div.wx-icao.wx-origin');
    origin.parentNode.insertBefore(alt, origin);   // drawn first, with no role
  });
  const a = els.filter(e => e.key && e.key.indexOf('wx:') === 0 && e.kind === 'button');
  assert.deepStrictEqual(a.map(e => [e.text, e.key]), [['EDHI (selected)', 'wx:origin'], ['EDDB', 'wx:destination'], ['EDDP', 'wx:EDDP']]);
});

test('a weather card that draws no airport code reads neither "Airports" nor a button for one', () => {
  const { els } = read('efb_dashboard_wx_origin', w => { w.document.querySelectorAll('.wx-icao').forEach(e => e.remove()); });
  assert.ok(!texts(els).includes('Airports'));
  assert.ok(!els.some(e => e.key && /^wx:(airports|origin|destination|alternate)/.test(e.key)));
  assert.ok(texts(els).includes('Weather') && texts(els).includes('Refresh weather'));
});

test('the old one-line "Airports: " form is read by no dashboard capture', () => {
  for (const f of fs.readdirSync(path.join(__dirname, 'fixtures')).filter(n => /^efb_.*dashboard.*\.html$/.test(n)).map(n => n.replace(/\.html$/, '')))
    assert.ok(!texts(read(f).els).some(t => /^Airports:/.test(t)), f);
});
