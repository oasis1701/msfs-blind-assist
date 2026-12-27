const { test } = require('node:test');
const assert = require('node:assert');
const { load, streamerMode } = require('./run');

// Plan v2-08 Task 4: the control kinds of the tablet (switch, check box, multi-option choice, slider, text box, dropdown, tab row,
// disabled controls) with their state, press and setValue, on pages captured live. The jsdom page has no tablet code behind it, so a
// test that needs the tablet's own answer (a switch that flips, a list that opens) installs it here, as measured live.
const open = (fixture, before) => {
  const { A, window } = load(fixture, { agent: 'efb', before });
  const scrape = () => JSON.parse(A.scrape()).elements;
  return { A, window, scrape, els: scrape() };
};
const byKey = (els, key) => els.find(e => e.key === key);
const trace = (target, names) => {
  const seen = [];
  names.forEach(n => target.addEventListener(n, ev => seen.push(n + (ev.key ? ':' + ev.key : '')), true));
  return seen;
};
const PRESS = ['mouseenter', 'mouseover', 'mousedown', 'mouseup', 'click'];
const stamped = (window, el) => window.document.querySelector('[data-a350-efb-idx="' + el.idx + '"]');

// The tablet's own switch: a click flips the hidden input and the div's class.
const tabletSwitch = sw => sw.addEventListener('click', () => {
  const inp = sw.querySelector('input');
  inp.checked = !inp.checked;
  sw.classList.toggle('active', inp.checked);
});

test('a switch reads on or off and a press flips it', () => {
  const { A, window, scrape, els } = open('efb_settings_simulation', w => w.document.querySelectorAll('.switch-button').forEach(tabletSwitch));
  const perf = byKey(els, 'switch:Performance Mode');
  assert.strictEqual(perf.text, 'Performance Mode, off');
  assert.strictEqual(perf.kind, 'button');
  assert.strictEqual(perf.clickable, true);
  assert.strictEqual(perf.announceChange, true);
  assert.strictEqual(byKey(els, 'switch:Pause at Top of Descent').text, 'Pause at Top of Descent, on');
  // The press is the same five events as every press, on the switch's own div.
  const target = stamped(window, perf);
  assert.ok(target.classList.contains('switch-button'));
  const seen = trace(target, PRESS);
  assert.strictEqual(A.clickElement(perf.idx), 'ok');
  assert.deepStrictEqual(seen, PRESS);
  assert.strictEqual(byKey(scrape(), 'switch:Performance Mode').text, 'Performance Mode, on');
  A.clickElement(byKey(scrape(), 'switch:Performance Mode').idx);
  assert.strictEqual(byKey(scrape(), 'switch:Performance Mode').text, 'Performance Mode, off');
  // The captured pair: HUD off, then on.
  assert.strictEqual(byKey(open('efb_settings_aircraft').els, 'switch:HUD').text, 'HUD, off');
  assert.strictEqual(byKey(open('efb_settings_aircraft_hud_on').els, 'switch:HUD').text, 'HUD, on');
  // The dashboard's own switches (GPU, Chocks) are read the same way.
  assert.deepStrictEqual(open('efb_dashboard_plan').els.filter(e => /^switch:/.test(e.key)).map(e => e.text), ['GPU, on', 'Chocks, on']);
});

test('a switch is set to on or off by its state, pressing only when it differs', () => {
  const { A, window, scrape, els } = open('efb_settings_simulation', w => w.document.querySelectorAll('.switch-button').forEach(tabletSwitch));
  const perf = byKey(els, 'switch:Performance Mode');
  const seen = trace(stamped(window, perf), ['click']);
  assert.strictEqual(A.setValue(perf.idx, 'off'), 'ok');
  assert.deepStrictEqual(seen, []);
  assert.strictEqual(A.setValue(perf.idx, 'on'), 'ok');
  assert.deepStrictEqual(seen, ['click']);
  assert.strictEqual(byKey(scrape(), 'switch:Performance Mode').text, 'Performance Mode, on');
});

test('a check box', () => {
  // No check box exists outside a switch in any capture (evidence: not operated live): read from the markup of a switch's kind.
  const html = '<label for="cb1">Show hints</label><input type="checkbox" id="cb1">';
  const { A, window, scrape } = open('efb_settings_simulation', w => {
    const box = w.document.createElement('div');
    box.innerHTML = html;
    w.document.querySelector('.settings-section__body').appendChild(box);
  });
  const cb = byKey(scrape(), 'check:Show hints');
  assert.deepStrictEqual([cb.controlType, cb.text, cb.value, cb.disabled], ['checkbox', 'Show hints', 'false', false]);
  assert.strictEqual(A.setValue(cb.idx, 'true'), 'ok');
  assert.strictEqual(window.document.getElementById('cb1').checked, true);
  assert.strictEqual(byKey(scrape(), 'check:Show hints').value, 'true');
  assert.strictEqual(A.setValue(cb.idx, 'true'), 'ok');   // already on: not pressed again
  assert.strictEqual(window.document.getElementById('cb1').checked, true);
  // A press is the same five events.
  const seen = trace(window.document.getElementById('cb1'), PRESS);
  A.clickElement(cb.idx);
  assert.deepStrictEqual(seen, PRESS);
});

// The tablet's own multi-option group: a label click moves `active`.
const tabletChoice = (w) => w.document.querySelectorAll('.multi-options__opt-label').forEach(l => l.addEventListener('click', () => {
  const group = l.closest('.multi-options');
  group.querySelectorAll('.multi-options__opt-label').forEach(x => x.classList.toggle('active', x === l));
}));

test('a radio set reads its picked option', () => {
  const { A, window, scrape, els } = open('efb_failures_start', tabletChoice);
  const gps = byKey(els, 'choice:GPS Jamming');
  assert.deepStrictEqual([gps.controlType, gps.text, gps.value, gps.options, gps.clickable], ['select', 'GPS Jamming', 'Disabled', ['Disabled', 'Instant', 'Real World'], true]);
  assert.deepStrictEqual(byKey(els, 'choice:Birdstrike').options, ['Disabled', 'Dynamic']);
  // Picking one presses its label, and the tablet's state follows.
  const real = [].filter.call(window.document.querySelectorAll('.multi-options')[0].querySelectorAll('label'), l => l.textContent === 'Real World')[0];
  const seen = trace(real, PRESS);
  assert.strictEqual(A.setValue(gps.idx, 'real world'), 'ok');
  assert.strictEqual(byKey(scrape(), 'choice:GPS Jamming').value, 'Real World');
  assert.deepStrictEqual(seen, PRESS);
  assert.strictEqual(A.setValue(gps.idx, 'Sometimes'), 'no option Sometimes');
  // A choice the tablet does not offer is not listed and not pressed.
  const off = open('efb_failures_start', w => { tabletChoice(w); w.document.querySelectorAll('.multi-options')[0].querySelectorAll('.multi-options__opt')[1].classList.add('disabled'); });
  const g2 = byKey(off.els, 'choice:GPS Jamming');
  assert.deepStrictEqual(g2.options, ['Disabled', 'Real World']);
  assert.strictEqual(off.A.setValue(g2.idx, 'Instant'), 'option unavailable');
  assert.strictEqual(byKey(off.scrape(), 'choice:GPS Jamming').value, 'Disabled');
  assert.strictEqual(byKey(open('efb_throttle').els, 'choice:Input Axis Count').value, '1 AXIS');   // last: each open takes the global document
});

test('a radio set\'s press is the five-event click on its label', () => {
  const { A, window, els } = open('efb_failures_start', tabletChoice);
  const gps = byKey(els, 'choice:GPS Jamming');
  const label = [].filter.call(window.document.querySelectorAll('.multi-options')[0].querySelectorAll('label'), l => l.textContent === 'Instant')[0];
  const seen = trace(label, PRESS);
  A.setValue(gps.idx, 'Instant');
  assert.deepStrictEqual(seen, PRESS);
});

test('the time acceleration choices read as a set with the picked one', () => {
  const { A, window, scrape, els } = open('efb_dashboard_quickmenu', w => {
    w.document.querySelectorAll('ul.time-compression button').forEach(b => b.addEventListener('click', () => {
      w.document.querySelectorAll('ul.time-compression button').forEach(x => x.classList.toggle('active', x === b));
    }));
  });
  const accel = byKey(els, 'choice:Time Acceleration');
  assert.deepStrictEqual([accel.controlType, accel.value, accel.options], ['select', 'OFF', ['OFF', '2x', '4x']]);
  assert.strictEqual(A.setValue(accel.idx, '4x'), 'ok');
  assert.strictEqual(byKey(scrape(), 'choice:Time Acceleration').value, '4x');
  assert.strictEqual(A.setValue(accel.idx, '8x'), 'no option 8x');
  assert.strictEqual(window.document.querySelector('ul.time-compression button.active').textContent.trim(), '4x');
});

test('a slider reads its value, minimum, maximum and step', () => {
  const quick = open('efb_dashboard_quickmenu').els;
  assert.deepStrictEqual(['Brightness', 'Cabin Lights'].map(k => { const e = byKey(quick, 'slider:' + k); return [e.text, e.controlType, e.value, e.min, e.max, e.step]; }),
    [['Brightness', 'range', '80', 0, 100, 0.1], ['Cabin Lights', 'range', '0', 0, 100, 1]]);
  // The failures page's slider is named by the words the tablet prints before it, its figure with them (Task 6's slider label).
  const fail = byKey(open('efb_failures_start').els, 'slider:Dynamic failure chance per flight');
  assert.deepStrictEqual([fail.text, fail.value, fail.min, fail.max, fail.step], ['Dynamic failure chance per flight: 10%', '10', 0, 100, 5]);
  const thr = open('efb_throttle').els.find(e => e.controlType === 'range');
  assert.strictEqual(thr.text, 'Global Deadzone 2.5%');
  assert.strictEqual(thr.value, '2.5');
});

test('a slider set is read back from the tablet', () => {
  // The tablet follows a set only by the native setter then input and change (the framework ignores a bare value set), and it snaps
  // to its step: the value spoken is what the tablet then holds.
  const { A, window, scrape, els } = open('efb_failures_start');
  const ecam = byKey(els, 'slider:Dynamic failure chance per flight');
  const input = stamped(window, ecam);
  const seen = trace(input, ['input', 'change']);
  input.addEventListener('change', () => { input.value = String(Math.round(parseFloat(input.value) / 5) * 5); });   // the tablet snaps to 5
  assert.strictEqual(A.setValue(ecam.idx, '63'), 'ok');
  assert.deepStrictEqual(seen, ['input', 'change']);
  const after = byKey(scrape(), 'slider:Dynamic failure chance per flight');
  assert.strictEqual(after.value, '65');
  assert.strictEqual(A.setValue(ecam.idx, 'high'), 'not a number');
  // The brightness: a plain set holds.
  const q = open('efb_dashboard_quickmenu');
  const b = byKey(q.els, 'slider:Brightness');
  assert.strictEqual(q.A.setValue(b.idx, '60'), 'ok');
  assert.strictEqual(byKey(q.scrape(), 'slider:Brightness').value, '60');
});

test('a text box takes a typed value the measured way', () => {
  const { A, window, scrape, els } = open('efb_settings_efb');
  const box = byKey(els, 'field:Autosave Interval [m]');
  assert.deepStrictEqual([box.controlType, box.text, box.value, box.commit], ['text', 'Autosave Interval [m]', '60', 'enter']);
  const input = stamped(window, box);
  const seen = trace(input, PRESS.concat(['focus', 'input', 'keydown', 'keypress', 'keyup', 'change', 'blur']));
  assert.strictEqual(A.setValue(box.idx, '20'), 'ok');
  assert.deepStrictEqual(seen, PRESS.concat(['focus', 'input']).concat(
    ['keydown:2', 'keypress:2', 'input', 'keyup:2', 'keydown:0', 'keypress:0', 'input', 'keyup:0', 'keydown:Enter', 'keyup:Enter', 'change', 'blur']));
  assert.strictEqual(byKey(scrape(), 'field:Autosave Interval [m]').value, '20');
  assert.strictEqual(A.setValue(box.idx, 'x'), 'ok');   // a text box takes what it is given; the tablet answers (see "did not take")
  // Anything that is no box takes no value.
  const back = els.find(e => e.key === 'header:back');
  assert.strictEqual(A.setValue(back.idx, 'x'), 'not a field');
});

test('a value the tablet did not take is said', () => {
  const { A, window, scrape, els } = open('efb_settings_efb');
  A.SET_WAIT_MS = 0;
  const box = byKey(els, 'field:Autosave Interval [m]');
  const input = stamped(window, box);
  input.addEventListener('change', () => { input.value = '60'; });   // the tablet refuses the number
  A.setValue(box.idx, '20');
  const said = scrape().filter(e => e.kind === 'alert');
  assert.strictEqual(said.length, 1);
  assert.strictEqual(said[0].text, 'Autosave Interval [m] was not set to 20: the tablet shows 60');
  assert.strictEqual(said[0].live, 'assertive');
  // It stays said for the next reads, then goes.
  assert.strictEqual(scrape().filter(e => e.kind === 'alert').length, 1);
  A.NOTICE_MS = 0;
  A.notices.forEach(n => { n.until = 0; });
  assert.strictEqual(scrape().filter(e => e.kind === 'alert').length, 0);
});

test('a refused value is said though its page was left at once, and one the tablet took is not', () => {
  for (const [shown, want] of [['60', ['Autosave Interval [m] was not set to 20: the tablet shows 60']], ['20', []], ['', []]]) {
    const { A, window, scrape, els } = open('efb_settings_efb');
    A.SET_WAIT_MS = 0;
    const box = byKey(els, 'field:Autosave Interval [m]');
    const input = stamped(window, box);
    input.addEventListener('change', () => { input.value = shown; });   // '': a dialog's box, emptied as it closed
    A.setValue(box.idx, '20');
    input.getBoundingClientRect = () => ({ left: 0, top: 0, right: 0, bottom: 0, width: 0, height: 0 });   // the pilot has gone to another page
    assert.deepStrictEqual(scrape().filter(e => e.kind === 'alert').map(e => e.text), want);
  }
});

test('a value the tablet took is not said, and a choice that stayed is', () => {
  const ok = open('efb_settings_efb');
  ok.A.SET_WAIT_MS = 0;
  const box = byKey(ok.els, 'field:Autosave Interval [m]');
  ok.A.setValue(box.idx, '20');
  assert.strictEqual(ok.scrape().filter(e => e.kind === 'alert').length, 0);
  // Before the tablet has had its wait, nothing is judged.
  const slow = open('efb_dashboard_quickmenu');
  const b = byKey(slow.els, 'slider:Brightness');
  stamped(slow.window, b).addEventListener('change', e => { e.target.value = '80'; });
  slow.A.setValue(b.idx, '60');
  assert.strictEqual(slow.scrape().filter(e => e.kind === 'alert').length, 0);
  slow.A.SET_WAIT_MS = 0;
  assert.strictEqual(slow.scrape().filter(e => e.kind === 'alert')[0].text, 'Brightness was not set to 60: the tablet shows 80');
  // A choice the tablet leaves where it was.
  const keep = open('efb_failures_start');
  keep.A.SET_WAIT_MS = 0;
  const gps = byKey(keep.els, 'choice:GPS Jamming');
  keep.A.setValue(gps.idx, 'Instant');
  assert.strictEqual(keep.scrape().filter(e => e.kind === 'alert')[0].text, 'GPS Jamming was not set to Instant: the tablet shows Disabled');
});

// The tablet's own dropdown: a click on the trigger opens the list, a click on a choice sets it and closes it.
const tabletDropdown = w => w.document.querySelectorAll('div.dropdown').forEach(dd => {
  dd.querySelector('button.dropdown__trigger').addEventListener('click', () => dd.setAttribute('data-expanded', dd.getAttribute('data-expanded') === 'true' ? 'false' : 'true'));
  dd.querySelectorAll('button.dropdown-item').forEach(it => it.addEventListener('click', () => {
    dd.querySelectorAll('button.dropdown-item').forEach(x => x.classList.toggle('active', x === it));
    const lab = dd.querySelector('.dropdown-label'), spans = lab.children;
    (spans.length > 1 ? spans[spans.length - 1] : lab).textContent = it.textContent;
    dd.setAttribute('data-expanded', 'false');
  }));
});

test('a dropdown lists its options', () => {
  const { A, window, scrape, els } = open('efb_settings_simulation', tabletDropdown);
  const irs = byKey(els, 'dropdown:IRS Align Time');
  assert.deepStrictEqual([irs.controlType, irs.text, irs.value, irs.options, irs.clickable], ['select', 'IRS Align Time', 'Real', ['Real', 'Fast', 'Instant'], true]);
  // The options are listed with the list closed, and the agent leaves it closed.
  assert.strictEqual(window.document.querySelectorAll('div.dropdown[data-expanded="true"]').length, 0);
  // A set is the two clicks measured: the trigger, then the choice.
  const dd = stamped(window, irs);
  const trig = dd.querySelector('button.dropdown__trigger'), item = [].filter.call(dd.querySelectorAll('button.dropdown-item'), i => i.textContent === 'Instant')[0];
  const order = [];
  trig.addEventListener('click', () => order.push('trigger'));
  item.addEventListener('click', () => order.push('item'));
  assert.strictEqual(A.setValue(irs.idx, 'instant'), 'ok');
  assert.deepStrictEqual(order, ['trigger', 'item']);
  assert.strictEqual(dd.getAttribute('data-expanded'), 'false');
  assert.strictEqual(byKey(scrape(), 'dropdown:IRS Align Time').value, 'Instant');
  assert.strictEqual(A.setValue(irs.idx, 'Never'), 'no option Never');
  // The failures page's own kind: the failure's name is its label, its mode the value.
  const fail = open('efb_failures_ata24_list_open', tabletDropdown);
  const dc = byKey(fail.els, 'dropdown:DC 1 BUS FAULT');
  assert.deepStrictEqual([dc.value, dc.options], ['Disabled', ['Disabled', 'Instant', 'Dynamic']]);
  assert.strictEqual(fail.A.setValue(dc.idx, 'Dynamic'), 'ok');
  assert.strictEqual(byKey(fail.scrape(), 'dropdown:DC 1 BUS FAULT').value, 'Dynamic');
});

test('a dropdown that draws its list a moment after the first click gets its second click then', async () => {
  const { A, window, scrape, els } = open('efb_settings_simulation', w => {
    w.document.querySelectorAll('div.dropdown').forEach(dd => {
      dd.querySelector('button.dropdown__trigger').addEventListener('click', () => setTimeout(() => dd.setAttribute('data-expanded', 'true'), 20));
      dd.querySelectorAll('button.dropdown-item').forEach(it => it.addEventListener('click', () => {
        if (dd.getAttribute('data-expanded') !== 'true') return;   // a click on a list not drawn yet does nothing
        dd.querySelector('.dropdown-label').textContent = it.textContent;
        dd.setAttribute('data-expanded', 'false');
      }));
    });
  });
  A.OPEN_WAIT_MS = 60;
  const irs = byKey(els, 'dropdown:IRS Align Time');
  assert.strictEqual(A.setValue(irs.idx, 'Fast'), 'ok');
  await new Promise(r => setTimeout(r, 150));
  assert.strictEqual(byKey(scrape(), 'dropdown:IRS Align Time').value, 'Fast');
  assert.strictEqual(window.document.querySelector('div.dropdown[data-expanded="true"]'), null);
});

test('a tab row reads the picked tab as current', () => {
  const { A, window, scrape, els } = open('efb_settings_simulation', w => {
    w.document.querySelectorAll('.tab-item').forEach(t => t.addEventListener('click', () => w.document.querySelectorAll('.tab-item').forEach(x => x.classList.toggle('active', x === t))));
  });
  const tabs = els.filter(e => /^tab:/.test(e.key));
  assert.deepStrictEqual(tabs.map(e => e.text), ['Simulation (selected)', 'Aircraft', 'Equipment', 'External', 'Printer', 'EFB', 'Audio', 'Callout', '3rd Party']);
  assert.ok(tabs.every(e => e.kind === 'button' && e.clickable === true && e.idx > 0));
  const seen = trace(stamped(window, tabs[1]), PRESS);
  assert.strictEqual(A.clickElement(tabs[1].idx), 'ok');
  assert.deepStrictEqual(seen, PRESS);
  assert.deepStrictEqual(scrape().filter(e => /^tab:/.test(e.key)).map(e => e.text).slice(0, 2), ['Simulation', 'Aircraft (selected)']);
  // Ground Ops tabs and the Charts page's tab buttons.
  assert.deepStrictEqual(open('efb_groundops').els.filter(e => /^tab:/.test(e.key)).map(e => e.text), ['Weight & Balance (selected)', 'Ground Services', 'Maintenance']);
  assert.deepStrictEqual(open('efb_charts').els.filter(e => /^tab:/.test(e.key)).map(e => e.text), ['Enroute Charts (selected)', 'Terminal Charts']);
});

test('a disabled control reads as unavailable', () => {
  const { A, window, els } = open('efb_settings_aircraft');
  const brake = byKey(els, 'switch:Brake Fans');
  assert.strictEqual(brake.disabled, true);
  assert.strictEqual(byKey(els, 'switch:HUD').disabled, false);
  const sharklets = byKey(els, 'dropdown:Sharklets');
  assert.strictEqual(sharklets.disabled, true);
  // A press or a set on it reaches nothing.
  const seen = trace(stamped(window, brake), PRESS);
  assert.strictEqual(A.clickElement(brake.idx), 'unavailable');
  assert.strictEqual(A.setValue(brake.idx, 'on'), 'unavailable');
  assert.strictEqual(A.setValue(sharklets.idx, 'Short'), 'unavailable');
  assert.deepStrictEqual(seen, []);
  // A slider and a text box that the tablet disables.
  const mix = open('efb_settings_simulation', w => {
    [].filter.call(w.document.querySelectorAll('input.input-field__input'), i => i.getAttribute('placeholder') === 'Pause at ToD Distance')[0].disabled = true;
    w.document.querySelector('.page-settings input.slider-control').disabled = true;
  });
  assert.strictEqual(byKey(mix.els, 'field:Pause at ToD Distance [nm]').disabled, true);
  assert.strictEqual(mix.els.find(e => e.controlType === 'range').disabled, true);
  assert.strictEqual(mix.A.setValue(byKey(mix.els, 'field:Pause at ToD Distance [nm]').idx, '5'), 'unavailable');
  assert.strictEqual(mix.A.setValue(mix.els.find(e => e.controlType === 'range').idx, '5'), 'unavailable');
});

// A protected box (a password input always; the 3rd Party tab's account boxes while the tablet's Streamer Mode is on, [A350-12]) is
// named by its label and its length, without the word "hidden" (owner check 54: the screen reader already calls a password box
// protected). Its value is nowhere in what is read. efb-settings.test.js holds the Streamer Mode rule itself.
test('a protected box is named by its label and its length only', () => {
  const TYPED = 'ZX9-PRIVATE-4417';
  const { A, window, scrape, els } = open('efb_settings_3rdparty', w => streamerMode(w, true));
  const boxes = ['SimBrief User ID', 'Hoppie Callsign', 'Say Intentions'].map(n => byKey(els, 'field:' + n));
  assert.ok(boxes.every(b => b && b.secret === true && b.value === undefined && b.controlType === 'text'));
  assert.deepStrictEqual(boxes.map(b => b.text), ['SimBrief User ID, empty', 'Hoppie Callsign, empty', 'Say Intentions, empty']);
  // Hand-type a value into one box of the fixture: its length is said, the value appears nowhere in what is read.
  const field = stamped(window, boxes[0]);
  field.value = TYPED;
  let json = A.scrape();
  assert.ok(json.indexOf(TYPED) < 0, 'the value is in the scrape');
  assert.ok(json.indexOf('SimBrief User ID, 16 characters') >= 0);
  assert.ok(json.indexOf('hidden') < 0, 'a protected box\'s name says "hidden"');
  const typed = JSON.parse(json).elements;
  assert.ok(typed.every(e => e.value !== TYPED));
  // Typing into it is allowed, and nothing it returns or says holds the value.
  const hoppie = typed.find(e => e.key === 'field:Hoppie Callsign');
  A.SET_WAIT_MS = 0;
  const res = A.setValue(hoppie.idx, TYPED);
  assert.strictEqual(res, 'ok');
  assert.ok(res.indexOf(TYPED) < 0);
  json = A.scrape();
  assert.ok(json.indexOf(TYPED) < 0);
  assert.ok(json.indexOf('Hoppie Callsign, 16 characters') >= 0);
  field.value = 'Z';
  assert.strictEqual(byKey(scrape(), 'field:SimBrief User ID').text, 'SimBrief User ID, 1 character');
  // A box that kept nothing says so without the value.
  const refuse = open('efb_settings_3rdparty', w => streamerMode(w, true));
  refuse.A.SET_WAIT_MS = 0;
  const sb = byKey(refuse.els, 'field:SimBrief User ID');
  stamped(refuse.window, sb).addEventListener('change', e => { e.target.value = ''; });
  refuse.A.setValue(sb.idx, TYPED);
  const out = refuse.A.scrape();
  assert.ok(out.indexOf(TYPED) < 0);
  assert.ok(out.indexOf('SimBrief User ID was not taken') >= 0);
  // A password input is protected whatever Streamer Mode says (the saved page holds it off).
  const pw = open('efb_settings_3rdparty', w => {
    const i = w.document.querySelector('.settings-section__third-party input.input-field__input');
    i.type = 'password';
    i.value = 'hunter2-hunter2';
  });
  assert.ok(pw.A.scrape().indexOf('hunter2') < 0);
  assert.strictEqual(byKey(pw.els, 'field:SimBrief User ID').text, 'SimBrief User ID, 15 characters');
  assert.ok(pw.A.isSecret(window.document.createElement('input'), 'SimBrief User ID'));
  // A password input with a label that names no secret is protected all the same.
  const plain = open('efb_settings_simulation', w => {
    const i = [].filter.call(w.document.querySelectorAll('input.input-field__input'), x => x.getAttribute('placeholder') === 'Pause at ToD Distance')[0];
    i.type = 'password';
    i.value = '4321987';
  });
  const hidden = plain.scrape().find(e => e.key === 'field:Pause at ToD Distance [nm]');
  assert.strictEqual(hidden.secret, true);
  assert.strictEqual(hidden.value, undefined);
  assert.strictEqual(hidden.text, 'Pause at ToD Distance [nm], 7 characters');
  assert.ok(plain.A.scrape().indexOf('4321987') < 0);
});

// A read-only box is a line of the page, not a field: the window gives it no password box, so nothing would tell the pilot that a
// protected one is protected. There, and only there, the line keeps the word: "<label>, hidden, <length>". (No such box exists on the
// tablet today; the page here is made by hand.)
test('a protected box the tablet shows read-only is a line that still says hidden', () => {
  const { A, els } = open('efb_settings_3rdparty', w => {
    const i = w.document.querySelector('.settings-section__third-party input.input-field__input');
    i.readOnly = true;
    i.value = 'TESTVALUE12345';
  });
  // Streamer Mode off in the saved page: a read-only account box is a line all the same, and a line never holds an account value.
  const line = byKey(els, 'field:SimBrief User ID');
  assert.deepStrictEqual([line.kind, line.text, line.controlType, 'value' in line], ['static', 'SimBrief User ID, hidden, 14 characters', undefined, false]);
  assert.ok(A.scrape().indexOf('TESTVALUE12345') < 0);
});

test('the words that make a box sensitive, and protected wherever it does not follow Streamer Mode', () => {
  const { A, window } = open('efb_settings_3rdparty');
  const box = window.document.createElement('input');   // a box outside the 3rd Party tab
  for (const label of ['SimBrief User ID', 'Hoppie Callsign', 'Say Intentions', 'SayIntentions key', 'Navigraph login', 'Logon', 'Password', 'API token',
    'Account', 'User name', 'Pilot ID', 'KEY']) {
    assert.strictEqual(A.isSensitive(box, label), true, label);
    assert.strictEqual(A.isSecret(box, label), true, label);
  }
  for (const label of ['Pause at ToD Distance [nm]', 'Default THR/RED/ACC Alt [ft]', 'Autosave Interval [m]', 'Enter save name...', 'Passenger', 'Cargokg', 'Preset 1']) {
    assert.strictEqual(A.isSensitive(box, label), false, label);
    assert.strictEqual(A.isSecret(box, label), false, label);
  }
  // The 3rd Party tab's own boxes are sensitive always and protected by the tablet's Streamer Mode (off in the saved page).
  const own = window.document.querySelector('.settings-section__third-party input.input-field__input');
  assert.deepStrictEqual([A.isSensitive(own, 'SimBrief User ID'), A.isSecret(own, 'SimBrief User ID')], [true, false]);
  streamerMode(window, true);
  assert.deepStrictEqual([A.isSensitive(own, 'SimBrief User ID'), A.isSecret(own, 'SimBrief User ID')], [true, true]);
});

test('a plain number box reads its value', () => {
  const sim = open('efb_settings_simulation').els, efb = open('efb_settings_efb').els;
  const plain = [byKey(sim, 'field:Pause at ToD Distance [nm]'), byKey(sim, 'field:Default THR/RED/ACC Alt [ft]'), byKey(efb, 'field:Autosave Interval [m]')];
  assert.deepStrictEqual(plain.map(b => [b.text, b.value, b.secret]), [
    ['Pause at ToD Distance [nm]', '100', undefined], ['Default THR/RED/ACC Alt [ft]', '1000', undefined], ['Autosave Interval [m]', '60', undefined]]);
  assert.strictEqual(byKey(open('efb_settings_efb_typed').els, 'field:Autosave Interval [m]').value, '20');
  // The Create New Save name box has its label and its value.
  const save = open('efb_autosave_create_question', w => { w.document.querySelector('.autosave-popup input').value = 'Gate 12 cold'; }).els;
  const name = save.find(e => e.controlType === 'text');
  assert.deepStrictEqual([name.text, name.value, name.secret], ['Enter save name...', 'Gate 12 cold', undefined]);
});

test('a box with a limit reads the limit, and a read-only box is a line', () => {
  // Weight & Balance names each box by its row and column (Task 6): "Passenger Planned", its loaded figure "Passenger Loaded".
  const { els } = open('efb_groundops');
  assert.strictEqual(byKey(els, 'wb:Payload:Passenger:planned').text, 'Passenger Planned, MAX: 324');
  const loaded = els.find(e => e.key === 'wb:Payload:Passenger:loaded');
  assert.strictEqual(loaded.text, 'Passenger Loaded: 0');
  assert.strictEqual(loaded.kind, 'static');
  assert.strictEqual(loaded.idx, 0);
});

test('a press on a control that is not there says so', () => {
  const { A } = open('efb_settings_simulation');
  assert.strictEqual(A.clickElement(9999), 'missing');
  assert.strictEqual(A.setValue(9999, 'x'), 'missing');
});

// ---- folded in from the review of Task 4 -----------------------------------------------------------------------------------

test('a number the tablet shows in another form is the number that was asked', () => {
  const { A, window, scrape, els } = open('efb_settings_efb');
  A.SET_WAIT_MS = 0;
  const box = byKey(els, 'field:Autosave Interval [m]');
  const input = stamped(window, box);
  input.addEventListener('change', () => { input.value = '20.0'; });   // the tablet re-formats what it took
  A.setValue(box.idx, '20');
  assert.strictEqual(scrape().filter(e => e.kind === 'alert').length, 0);
  const other = stamped(window, byKey(scrape(), 'field:Autosave Interval [m]'));
  other.addEventListener('change', () => { other.value = '020'; });
  A.setValue(byKey(scrape(), 'field:Autosave Interval [m]').idx, '20');
  assert.strictEqual(scrape().filter(e => e.kind === 'alert').length, 0);
  // A different number is still said.
  other.addEventListener('change', () => { other.value = '25'; });
  A.setValue(byKey(scrape(), 'field:Autosave Interval [m]').idx, '20');
  assert.strictEqual(scrape().filter(e => e.kind === 'alert')[0].text, 'Autosave Interval [m] was not set to 20: the tablet shows 25');
});

test('after the item click the trigger is pressed again only for a list this set opened and that is still open', async () => {
  const toggle = d => d.querySelector('button.dropdown__trigger').addEventListener('click', () => d.setAttribute('data-expanded', d.getAttribute('data-expanded') === 'true' ? 'false' : 'true'));
  // A tablet that closes its list a moment after the choice (the old code pressed the trigger at once and reopened it).
  const slow = open('efb_settings_simulation', w => w.document.querySelectorAll('div.dropdown').forEach(dd => {
    toggle(dd);
    dd.querySelectorAll('button.dropdown-item').forEach(it => it.addEventListener('click', () => setTimeout(() => dd.setAttribute('data-expanded', 'false'), 30)));
  }));
  slow.A.OPEN_WAIT_MS = 80;
  const irs = byKey(slow.els, 'dropdown:IRS Align Time');
  const dd = stamped(slow.window, irs);
  let triggers = 0;
  dd.querySelector('button.dropdown__trigger').addEventListener('click', () => { triggers++; });
  assert.strictEqual(slow.A.setValue(irs.idx, 'Fast'), 'ok');
  await new Promise(r => setTimeout(r, 200));
  assert.strictEqual(triggers, 1);   // the opening press only
  assert.strictEqual(dd.getAttribute('data-expanded'), 'false');
  // A tablet that leaves the list open after the choice: this set closes what it opened.
  const stuck = open('efb_settings_simulation', w => w.document.querySelectorAll('div.dropdown').forEach(toggle));
  stuck.A.OPEN_WAIT_MS = 40;
  const s = byKey(stuck.els, 'dropdown:IRS Align Time');
  const sd = stamped(stuck.window, s);
  let presses = 0;
  sd.querySelector('button.dropdown__trigger').addEventListener('click', () => { presses++; });
  stuck.A.setValue(s.idx, 'Fast');
  await new Promise(r => setTimeout(r, 150));
  assert.strictEqual(presses, 2);
  assert.strictEqual(sd.getAttribute('data-expanded'), 'false');
  // A list the pilot already had open is left open.
  const mine = open('efb_settings_simulation', w => w.document.querySelectorAll('div.dropdown').forEach(toggle));
  mine.A.OPEN_WAIT_MS = 40;
  const m = byKey(mine.els, 'dropdown:IRS Align Time');
  const md = stamped(mine.window, m);
  md.setAttribute('data-expanded', 'true');
  let more = 0;
  md.querySelector('button.dropdown__trigger').addEventListener('click', () => { more++; });
  mine.A.setValue(m.idx, 'Fast');
  await new Promise(r => setTimeout(r, 150));
  assert.strictEqual(more, 0);
  assert.strictEqual(md.getAttribute('data-expanded'), 'true');
});

test('a second failed set on a label replaces its notice', () => {
  const { A, window, scrape, els } = open('efb_settings_efb');
  A.SET_WAIT_MS = 0;
  const box = byKey(els, 'field:Autosave Interval [m]');
  stamped(window, box).addEventListener('change', e => { e.target.value = '60'; });
  A.setValue(box.idx, '20');
  assert.strictEqual(scrape().filter(e => e.kind === 'alert')[0].text, 'Autosave Interval [m] was not set to 20: the tablet shows 60');
  A.setValue(byKey(scrape(), 'field:Autosave Interval [m]').idx, '30');
  const alerts = scrape().filter(e => e.kind === 'alert');
  assert.strictEqual(alerts.length, 1);
  assert.strictEqual(alerts[0].text, 'Autosave Interval [m] was not set to 30: the tablet shows 60');
});

test('a slider keeps its key when its printed value moves', () => {
  const key = text => {
    const { els } = open('efb_dashboard_quickmenu', w => { w.document.querySelector('input[type=range]').setAttribute('aria-label', text); });
    return els.find(e => e.controlType === 'range').key;
  };
  assert.strictEqual(key('Control Response (50%)'), 'slider:Control Response');
  assert.strictEqual(key('Control Response (75%)'), 'slider:Control Response');
  assert.strictEqual(key('Global Deadzone 2.5%'), 'slider:Global Deadzone');
  assert.strictEqual(key('ECAM Failures'), 'slider:ECAM Failures');
  assert.strictEqual(key('Preset 1'), 'slider:Preset 1');
  const thr = open('efb_throttle').els.find(e => e.controlType === 'range');
  assert.deepStrictEqual([thr.text, thr.key], ['Global Deadzone 2.5%', 'slider:Global Deadzone']);
});

test('a question reads only its text inputs as text boxes', () => {
  const q = open('efb_autosave_create_question', w => {
    const inp = w.document.querySelector('.autosave-popup input');
    const cb = w.document.createElement('input');
    cb.type = 'checkbox';
    cb.setAttribute('placeholder', 'Keep forever');
    inp.parentElement.appendChild(cb);
  }).els;
  assert.deepStrictEqual(q.filter(e => e.controlType === 'text').map(e => e.text), ['Enter save name...']);
  assert.ok(!q.some(e => /Keep forever/.test(e.text || '')));
});
