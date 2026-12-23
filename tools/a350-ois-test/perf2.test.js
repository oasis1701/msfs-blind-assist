'use strict';
// T.O PERF and LDG PERF on the 2.0.0 OIS (plan v2-07 Task 5): the inputs, the choice rows, the unit keys, the airport and runway
// dialog, the results block and the OIS's own messages. Fixtures: fixtures/ois2_*.html, captured live 2026-12-19.
const { test } = require('node:test');
const assert = require('node:assert');
const { load } = require('./run');

const read = (f, opts) => { const r = load(f, opts); return { ...r, els: JSON.parse(r.A.scrape()).elements }; };
const byKey = (els, key) => els.find(e => e.key === key);
const texts = els => els.map(e => e.text || '');
const inputOf = (window, A, e) => window.document.querySelector('[' + A.ATTR + '="' + e.idx + '"]');

// Makes a hidden part of a fixture shown (the fixtures hide by class and by data-vis).
const show = (el) => {
  el.classList.remove('hidden');
  for (const n of [el, ...el.querySelectorAll('*')]) { n.removeAttribute('data-vis'); n.classList.remove('hidden'); }
};

// ---- the inputs
test('every T.O PERF input reads with its label and unit', () => {
  const { els } = read('ois2_toperf_filled');
  const want = [['WIND', 'WIND, °/kt', '230/10'], ['OAT', 'OAT, °C', '5'], ['QNH', 'QNH, hpa', '1013'], ['TOW', 'TOW, T', '230']];
  for (const [label, text, value] of want) {
    const f = byKey(els, 'field:' + label);
    assert.ok(f, label + ' is a field');
    assert.equal(f.controlType, 'text', label);
    assert.equal(f.text, text);
    assert.equal(f.value, value, label);
    assert.ok(!f.secret, label + ' is no secret');
  }
  assert.ok(!els.some(e => e.kind === 'static' && !/^readout:/.test(e.key || '') && /^(WIND|OAT|QNH|TOW)/.test(e.text || '')), 'no label is also read as loose text');
});

test('an empty input reads empty, and the airport and runway rows open their dialog', () => {
  const { els } = read('ois2_toperf_empty');
  assert.equal(byKey(els, 'field:WIND').value, '');
  const a = byKey(els, 'button:AIRPORT'), r = byKey(els, 'button:RWY');
  assert.deepEqual([a.kind, a.text, a.clickable], ['button', 'AIRPORT: SELECT', true]);
  assert.deepEqual([r.kind, r.text, r.clickable], ['button', 'RWY: SELECT', true]);
  // The picked capture still has its dialog open, which is read alone (plan v2-07 Task 6): the page's rows once it is closed.
  const picked = read('ois2_toperf_runway_picked', { before: w => w.document.querySelector('.runway-dialog').classList.add('hidden') }).els;
  assert.equal(byKey(picked, 'button:AIRPORT').text, 'AIRPORT: EDHI');
  assert.equal(byKey(picked, 'button:RWY').text, 'RWY: 23');
});

test('a disabled box is read as disabled', () => {
  const { els } = read('ois2_toperf_airport_open');
  const tora = els.find(e => e.key === 'rwy-dialog:TORA');
  assert.ok(tora, 'the runway dialog lists TORA');
  assert.equal(tora.disabled, true, 'a box the OIS fills itself is disabled');
});

// ---- the choice rows
test('a dropdown reads its value and lists its options', () => {
  const { els } = read('ois2_toperf_filled');
  const cases = { 'RWY COND': ['DRY', ['DRY', 'WET']], 'A-ICE': ['OFF (STD)', ['OFF (STD)', 'ON (ENG)', 'ON (ENG & WING)']],
    THRUST: ['FLEX (STD)', ['FLEX (STD)', 'TOGA']], CONF: ['OPTIMUM', ['OPTIMUM', '1+F', '2', '3']], 'AIR COND': ['ON (STD)', ['ON (STD)', 'OFF']] };
  for (const [label, [value, options]] of Object.entries(cases)) {
    const s = byKey(els, 'field:' + label);
    assert.ok(s, label);
    assert.equal(s.controlType, 'select', label);
    assert.equal(s.text, label);
    assert.equal(s.value, value, label);
    assert.deepEqual(s.options, options, label);
  }
});

test('the options of a closed choice row are not controls', () => {
  const { els } = read('ois2_toperf_filled');
  for (const t of ['WET', 'TOGA', 'ON (ENG)', 'ON (ENG & WING)', '1+F', 'Cancel'])
    assert.ok(!els.some(e => e.kind === 'button' && e.text === t), t + ' is not a button while the list is closed');
  assert.ok(!els.some(e => e.kind === 'heading' && e.text === 'RWY COND'), 'a closed list has no heading of its own');
});

test('picking an option presses the row, then the option', () => {
  const { A, window, els } = read('ois2_toperf_filled');
  const s = byKey(els, 'field:RWY COND');
  const pop = inputOf(window, A, s);
  const log = [];
  pop.querySelector('.selectable-row').addEventListener('click', () => log.push('row'));
  pop.querySelectorAll('.select-popover__option').forEach(o => o.addEventListener('click', () => log.push('option:' + o.textContent.trim())));
  pop.querySelector('.select-popover__cancel').addEventListener('click', () => log.push('cancel'));
  assert.equal(A.setValue(s.idx, 'wet'), 'ok');
  assert.deepEqual(log, ['row', 'option:WET']);
  log.length = 0;
  assert.equal(A.setValue(s.idx, 'ICY'), 'no option ICY');
  assert.deepEqual(log, [], 'an option the row does not have presses nothing');
});

test('an open choice row is read as its choices, first', () => {
  const { els } = read('ois2_toperf_thrust_open');
  const at = els.findIndex(e => e.key === 'heading:THRUST');
  assert.equal(at, 0, 'the open list is read before the page it covers');
  assert.equal(els[at].kind, 'heading');
  assert.deepEqual(els.slice(at + 1, at + 4).map(e => [e.kind, e.text, e.clickable]),
    [['button', 'FLEX (STD) (selected)', true], ['button', 'TOGA', true], ['button', 'Cancel', true]]);
  assert.ok(!els.some(e => e.controlType === 'select' && e.key === 'field:THRUST'), 'its row is not read beside its list');
  assert.ok(els.some(e => e.key === 'field:CONF' && e.controlType === 'select'), 'the other rows are still read');
});

test('an option is pressed by a click on it, and Cancel closes the list', () => {
  const { A, window, els } = read('ois2_toperf_thrust_open');
  const log = [];
  window.document.querySelectorAll('.select-popover__option').forEach(o => o.addEventListener('click', () => log.push('option:' + o.textContent.trim())));
  window.document.querySelector('.select-popover__overlay:not(.hidden) .select-popover__cancel').addEventListener('click', () => log.push('cancel'));
  assert.equal(A.clickElement(els.find(e => e.text === 'TOGA').idx), 'ok');
  assert.equal(A.clickElement(els.find(e => e.text === 'Cancel').idx), 'ok');
  assert.deepEqual(log, ['option:TOGA', 'cancel']);
});

// ---- the unit keys (a toggle)
test('a toggle reads its state', () => {
  const { A, window, els } = read('ois2_toperf_filled');
  for (const [name, state] of [['WEIGHT', 'T'], ['ALTIMETER', 'hpa'], ['DISTANCE', 'M']]) {
    const b = byKey(els, 'cycler:' + name);
    assert.ok(b, name);
    assert.equal(b.text, name + ': ' + state);
    assert.equal(b.kind, 'button');
    assert.equal(b.announceChange, true, name + ' speaks its new state after a press');
  }
  assert.equal(byKey(els, 'button:PRESETS').text, 'PRESETS: Default');
  // The OIS flips the unit in place: the same key, the new state.
  const btn = inputOf(window, A, byKey(els, 'cycler:ALTIMETER'));
  btn.textContent = 'inHg';
  assert.equal(byKey(JSON.parse(A.scrape()).elements, 'cycler:ALTIMETER').text, 'ALTIMETER: inHg');
});

test('the presets menu items are read only while the menu is shown', () => {
  assert.ok(!texts(read('ois2_toperf_filled').els).some(t => /^(Save|Load|Reset)$/.test(t)), 'closed');
  const open = read('ois2_toperf_filled', { before: w => w.document.querySelectorAll('.perf-page:not(.page--hide) .action-menu-button__menu, .perf-page:not(.page--hide) .action-menu-button__menu *')
    .forEach(n => n.removeAttribute('data-vis')) });
  const items = open.els.filter(e => ['Save', 'Load', 'Reset'].includes(e.text));
  assert.deepEqual(items.map(e => [e.text, !!e.disabled]), [['Save', true], ['Load', true], ['Reset', false]]);
});

// ---- the airport and runway dialog, the SYNC keys
test('the SYNC keys are named as the OIS prints them', () => {
  for (const f of ['ois2_toperf_airport_open', 'ois2_ldgperf_airport_simbrief']) {
    const { els } = read(f);
    for (const name of ['SYNC FMS', 'SYNC SIMBRIEF', 'ACCEPT']) {
      const b = els.find(e => e.kind === 'button' && e.text === name);
      assert.ok(b, f + ': ' + name);
      assert.equal(b.clickable, true);
    }
  }
  assert.ok(byKey(read('ois2_toperf_filled').els, 'button:SYNC METAR'), 'the page key prints SYNC METAR');
  assert.ok(byKey(read('ois2_ldgperf_empty').els, 'button:SYNC METAR'));
});

test('the airport and runway dialog is read first, with its lists and info', () => {
  const { els } = read('ois2_toperf_runway_picked');
  assert.deepEqual([els[0].kind, els[0].level, els[0].text], ['heading', 2, 'AIRPORT / RUNWAY']);
  const icao = byKey(els, 'rwy-dialog:ICAO');
  assert.deepEqual([icao.controlType, icao.text, icao.value], ['text', 'ICAO', 'EDHI']);
  const heads = els.filter(e => e.kind === 'heading' && e.level === 3).map(e => e.text);
  assert.deepEqual(heads.slice(0, 3), ['RUNWAY', 'INTERSECTION', 'INFO']);
  const runways = els.filter(e => (e.key || '').indexOf('runway:RUNWAY:') === 0);
  assert.deepEqual(runways.map(e => e.text), ['05 - 3272 M', '23 - 3272 M (selected)']);
  assert.ok(runways.every(e => e.kind === 'button' && e.clickable));
  const inter = els.filter(e => (e.key || '').indexOf('runway:INTERSECTION:') === 0).map(e => e.text);
  assert.deepEqual(inter, ['NONE - 3272 M (selected)', 'E/F - 2683 M', 'B - 1801 M']);
  assert.deepEqual(['ELEV', 'SLOPE', 'TODA', 'ASDA', 'ENTRY ANGLE', 'T.O SHIFT'].map(l => byKey(els, 'rwy-dialog:' + l).text),
    ['ELEV: 13 ft', 'SLOPE: 0 %', 'TODA: 3272 M', 'ASDA: 3272 M', 'ENTRY ANGLE: 90 °', 'T.O SHIFT: 0 M']);
  assert.equal(byKey(els, 'rwy-dialog:TORA').text, 'TORA, M');
});

test('a runway of the list is picked by a click on it', () => {
  const { A, window, els } = read('ois2_toperf_runway_picked');
  const log = [];
  window.document.querySelectorAll('.runway-dialog__runway').forEach(r => r.addEventListener('click', () => log.push(r.textContent.trim())));
  assert.equal(A.clickElement(els.find(e => e.text === '05 - 3272 M').idx), 'ok');
  assert.deepEqual(log, ['05 - 3272 M']);
});

test('the dialog message line is an assertive alert', () => {
  const { els } = read('ois2_toperf_airport_open');
  const a = els.filter(e => e.kind === 'alert');
  // The dialog is read alone (Task 6), so its message is said once: the page's line behind it, with the same words, is not read.
  assert.deepEqual(a.map(e => [e.text, e.live, e.key]), [['ERR: SELECT AIRPORT', 'assertive', 'ois-result:dialog:ERR: SELECT AIRPORT']]);
});

// ---- results, line by line
test('a computed result reads line by line', () => {
  const { els } = read('ois2_toperf_result');
  const at = els.findIndex(e => e.kind === 'heading' && e.text === 'EDHI 23');
  assert.ok(at >= 0, 'the results block is titled as the OIS titles it');
  assert.equal(els[at].level, 2);
  const lines = els.slice(at + 1).filter(e => e.kind === 'static' && (e.key || '').indexOf('readout:') === 0).map(e => e.text);
  assert.deepEqual(lines, ['CONF: 1+F', 'MTOW: 283.0 T', 'TOW: 230 T', 'RWY: 23', 'TODA: 3272 M', 'T.O SHIFT: 0 M', 'V1: 144 kt', 'VR: 144 kt',
    'V2: 151 kt', 'TOGA', 'FLEX: 67 °C (selected)', 'FLAPS: 1+F', 'THS: 26.4 %', 'ANTI-ICE: OFF', 'AIR COND: ON', 'THR RED: 1013 ft', 'EO ACCEL: 1013 ft']);
  assert.ok(!texts(els).some(t => /^(7|8|9|\.|\/)$/.test(t)), 'the on-screen keypad is not read');
});

test('an empty result block reads its titles and dashes', () => {
  const { els } = read('ois2_toperf_empty');
  const at = els.findIndex(e => e.kind === 'heading' && e.text === 'RESULTS');
  assert.ok(at >= 0);
  const lines = els.slice(at + 1).filter(e => (e.key || '').indexOf('readout:') === 0).map(e => e.text);
  assert.deepEqual(lines.slice(0, 3), ['CONF: ---', 'MTOW: ---', 'TOW: ---']);
  assert.ok(lines.includes('V1: -') && lines.includes('FLEX: -'));
});

test('the SEND TO FMS key is disabled until there is a result', () => {
  assert.equal(byKey(read('ois2_toperf_empty').els, 'button:SEND TO FMS').disabled, true);
  assert.equal(!!byKey(read('ois2_toperf_result').els, 'button:SEND TO FMS').disabled, false);
});

// ---- the OIS's own message line
test('the performance page error line is an assertive alert', () => {
  const { els } = read('ois2_toperf_error');
  const a = els.filter(e => e.kind === 'alert');
  assert.deepEqual(a.map(e => [e.text, e.live, e.key]), [['ERR: SELECT AIRPORT', 'assertive', 'ois-result:ERR: SELECT AIRPORT']]);
  assert.ok(!els.some(e => e.kind !== 'alert' && /SELECT AIRPORT$/.test(e.text || '') && /^ERR/.test(e.text)), 'not also a plain line');
});

// ---- typing
test('typing sends what was measured: key events per character, then Enter', () => {
  const { A, window, els } = read('ois2_toperf_empty');
  const f = byKey(els, 'field:WIND');
  const input = inputOf(window, A, f);
  const log = [];
  for (const t of ['mousedown', 'mouseup', 'click', 'keydown', 'keypress', 'input', 'keyup', 'change'])
    input.addEventListener(t, ev => log.push(t + (ev.key ? ':' + ev.key : '') + '=' + input.value));
  assert.equal(A.setValue(f.idx, '23'), 'ok');
  assert.deepEqual(log, ['mousedown=', 'mouseup=', 'click=', 'input=',
    'keydown:2=', 'keypress:2=', 'input=2', 'keyup:2=2',
    'keydown:3=2', 'keypress:3=2', 'input=23', 'keyup:3=23',
    'keydown:Enter=23', 'keyup:Enter=23', 'change=23']);
  assert.equal(input.value, '23');
});

// ---- a secret field is named by its length
const addRow = (window, label, type, value) => {
  const row = window.document.createElement('div');
  row.className = 'selectable-row';
  row.innerHTML = '<span class="selectable-row__label">' + label + '</span><span class="selectable-row__value"><div class="input-field">'
    + '<input class="input-field__input" type="' + type + '" value="' + value + '"></div></span>';
  window.document.querySelector('.perf-page:not(.page--hide) .perf-inputs').appendChild(row);
  return row;
};
const streamerOn = (window) => {
  const f = window.document.createElement('div');
  f.className = 'ois-options__field';
  f.innerHTML = '<div class="ois-options__label">STREAMER MODE</div><div class="multi-options btn-group">'
    + '<div class="multi-options__opt"><input class="multi-options__opt-input" type="radio" name="sm"><label class="multi-options__opt-label">OFF</label></div>'
    + '<div class="multi-options__opt"><input class="multi-options__opt-input" type="radio" name="sm" checked><label class="multi-options__opt-label active">ON</label></div></div>';
  window.document.querySelector('.perf-page:not(.page--hide)').appendChild(f);
};
test('a secret field is named by its length', () => {
  const { A } = load('ois2_toperf_empty', { before: w => { addRow(w, 'PASSWORD', 'password', 'hunter2'); addRow(w, 'WORD', 'password', ''); } });
  const els = JSON.parse(A.scrape()).elements;
  const p = byKey(els, 'field:PASSWORD'), w = byKey(els, 'field:WORD');
  assert.equal(p.text, 'PASSWORD, 7 characters');
  assert.equal(p.secret, true);
  assert.equal(w.text, 'WORD, empty');
  assert.ok(!JSON.stringify(els.map(e => [e.text, e.key])).includes('hunter2'), 'the credential is in no name');
});

test('with STREAMER MODE on a field labelled LOGON, ID, KEY or TOKEN is named by its length', () => {
  const rows = [['LOGON', 'abcd'], ['SIMBRIEF USER ID', 'x'], ['API KEY', 'secret-key'], ['TOKEN', '']];
  const on = load('ois2_toperf_empty', { before: w => { rows.forEach(r => addRow(w, r[0], 'text', r[1])); streamerOn(w); } });
  const els = JSON.parse(on.A.scrape()).elements;
  assert.equal(byKey(els, 'field:LOGON').text, 'LOGON, 4 characters');
  assert.equal(byKey(els, 'field:SIMBRIEF USER ID').text, 'SIMBRIEF USER ID, 1 character');
  assert.equal(byKey(els, 'field:API KEY').text, 'API KEY, 10 characters');
  assert.equal(byKey(els, 'field:TOKEN').text, 'TOKEN, empty');
  assert.ok(!byKey(els, 'field:WIND').secret, 'a plain field stays plain');
  assert.ok(!JSON.stringify(els.map(e => [e.text, e.key])).includes('secret-key'));
  const off = load('ois2_toperf_empty', { before: w => rows.forEach(r => addRow(w, r[0], 'text', r[1])) });
  const f = byKey(JSON.parse(off.A.scrape()).elements, 'field:LOGON');
  assert.equal(f.text, 'LOGON');
  assert.ok(!f.secret, 'with STREAMER MODE off it reads as a field');
});

test('a hidden field still takes a value, typed key by key', () => {
  const { A, window } = load('ois2_toperf_empty', { before: w => addRow(w, 'LOGON', 'text', '') && streamerOn(w) });
  const f = byKey(JSON.parse(A.scrape()).elements, 'field:LOGON');
  assert.equal(f.secret, true);
  assert.equal(A.setValue(f.idx, 'ABCD'), 'ok');
  assert.equal(inputOf(window, A, f).value, 'ABCD');
});

// ================= LDG PERF
test('every LDG PERF input reads with its label and unit', () => {
  const { els } = read('ois2_ldgperf_result');
  const want = [['WIND', 'WIND, °/kt', '140/08'], ['OAT', 'OAT, °C', '8'], ['QNH', 'QNH, hpa', '1018'], ['LW', 'LW, T', '174.6'], ['VPILOT', 'VPILOT, kt', '0']];
  for (const [label, text, value] of want) {
    const f = byKey(els, 'field:' + label);
    assert.ok(f, label);
    assert.deepEqual([f.controlType, f.text, f.value], ['text', text, value], label);
  }
  assert.equal(byKey(els, 'button:AIRPORT').text, 'AIRPORT: LFBO');
  assert.equal(byKey(els, 'button:RWY').text, 'RWY: 14R');
});

test('LDG PERF dropdowns read their value and list their options', () => {
  const { els } = read('ois2_ldgperf_result');
  const rc = byKey(els, 'field:RWY COND');
  assert.deepEqual([rc.controlType, rc.text, rc.value], ['select', 'RWY COND', 'Dry']);
  assert.deepEqual(rc.options, ['Dry', 'Wet', 'Compacted Snow', 'Dry Snow', 'Wet Snow', 'Slush', 'Standing Water', 'Ice Cold and Dry']);
  const cases = { CONF: 'CONF FULL', 'LDG TECHNIQUE': 'Manual', 'BRK MODE': 'Manual', REV: 'YES' };
  for (const [label, value] of Object.entries(cases)) {
    const s = byKey(els, 'field:' + label);
    assert.ok(s, label);
    assert.deepEqual([s.controlType, s.value], ['select', value], label);
    assert.ok(s.options.includes(value), label + ': its value is one of its options');
  }
  assert.deepEqual(byKey(els, 'field:LDG TECHNIQUE').options, ['Manual', 'Autoland']);
  assert.deepEqual(byKey(els, 'field:REV').options, ['YES', 'NO']);
  assert.ok(!els.some(e => e.kind === 'button' && ['Autoland', 'NO', 'Medium'].includes(e.text)), 'closed: no option is a control');
  const open = read('ois2_ldgperf_technique_open').els;
  assert.equal(open[0].key, 'heading:LDG TECHNIQUE');
  assert.ok(open.slice(1, 4).some(e => e.kind === 'button' && /^Autoland/.test(e.text)));
});

test('LDG PERF RWY COND takes a choice like every other choice row', () => {
  const { A, window, els } = read('ois2_ldgperf_result');
  const rc = byKey(els, 'field:RWY COND');
  const pop = inputOf(window, A, rc);
  const log = [];
  pop.querySelectorAll('.select-popover__option').forEach(o => o.addEventListener('click', () => log.push(o.textContent.trim())));
  assert.equal(A.setValue(rc.idx, 'standing water'), 'ok');
  assert.deepEqual(log, ['Standing Water']);
  const open = read('ois2_ldgperf_rwycond_open').els;
  assert.equal(open[0].key, 'heading:RWY COND');
  assert.equal(open.filter(e => e.kind === 'button' && (e.key || '').indexOf('popover:RWY COND:') === 0).length, 9, 'eight choices and Cancel');
});

test('LDG PERF toggles read their state', () => {
  const { els } = read('ois2_ldgperf_result');
  for (const [name, state] of [['WEIGHT', 'T'], ['ALTIMETER', 'hpa'], ['DISTANCE', 'M']]) assert.equal(byKey(els, 'cycler:' + name).text, name + ': ' + state);
});

test('a computed LDG PERF result reads line by line, without the picture\'s figures', () => {
  const { els } = read('ois2_ldgperf_result');
  const at = els.findIndex(e => e.kind === 'heading' && e.text === 'LFBO 14R');
  assert.ok(at >= 0);
  const lines = els.slice(at + 1).filter(e => (e.key || '').indexOf('readout:') === 0).map(e => e.text);
  assert.deepEqual(lines, ['RWY: 14R', 'LW: 174.6 T', 'LDA: 3502 M', 'LD: 1234 M', 'FACTORED LD: 1420 M', 'STOP MARGIN / LD: 2268 M', 'STOP MARGIN / FLD: 2082 M']);
  assert.ok(!texts(els).some(t => /^(FLD|LD) \d|STOP MARGIN \(F\)/.test(t)), 'the picture\'s figures repeat the lines');
  assert.ok(!texts(els).some(t => /WARNING|NOT FULLFILL/.test(t)), 'a warning that does not apply is not read');
});

test('a warning line is read once it applies', () => {
  const { els } = read('ois2_ldgperf_result', { before: w => w.document.querySelectorAll('.ldg-perf-results__warning--amber').forEach(show) });
  const a = els.filter(e => e.kind === 'alert');
  assert.deepEqual(a.map(e => [e.text, e.live]), [['WARNING: FACTORED LD ABOVE RUNWAY LENGTH', 'assertive']]);
  assert.ok(!/^ois-result:/.test(a[0].key), 'a warning is no error line');
});

test('the OIS\'s own computing message is read, and it asks nothing', () => {
  const { els } = read('ois2_ldgperf_computing');
  const a = els.find(e => e.kind === 'alert');
  assert.equal(a.text, 'INFORMATION: Computation is running... Please wait');
  assert.equal(a.live, 'assertive');
  assert.ok(!els.some(e => e.kind === 'button' && /^(Close|Confirm)$/.test(e.text)), 'its two hidden buttons are not read');
});

test('the LDG PERF error line is an assertive alert', () => {
  const { els } = read('ois2_ldgperf_error');
  const a = els.filter(e => e.kind === 'alert');
  assert.equal(a.length, 1);
  assert.match(a[0].text, /^ERR: /);
  assert.equal(a[0].live, 'assertive');
  assert.equal(a[0].key, 'ois-result:' + a[0].text);
});

test('LDG PERF takes typing the same way', () => {
  const { A, window, els } = read('ois2_ldgperf_empty');
  const f = byKey(els, 'field:LW');
  assert.equal(A.setValue(f.idx, '175.5'), 'ok');
  assert.equal(inputOf(window, A, f).value, '175.5');
});

test('a secret field on LDG PERF is named by its length', () => {
  const { A } = load('ois2_ldgperf_empty', { before: w => {
    const row = w.document.createElement('div');
    row.className = 'selectable-row';
    row.innerHTML = '<span class="selectable-row__label">PASSWORD</span><span class="selectable-row__value"><div class="input-field"><input class="input-field__input" type="password" value="abc12"></div></span>';
    w.document.querySelector('.perf-page:not(.page--hide) .perf-inputs').appendChild(row);
  } });
  const f = byKey(JSON.parse(A.scrape()).elements, 'field:PASSWORD');
  assert.equal(f.text, 'PASSWORD, 5 characters');
});
