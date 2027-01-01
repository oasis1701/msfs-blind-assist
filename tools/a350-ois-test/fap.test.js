const { test } = require('node:test');
const assert = require('node:assert');
const fs = require('fs');
const path = require('path');
const { load, scrape } = require('./run');

const FAP_FIXTURES = fs.readdirSync(path.join(__dirname, 'fixtures')).filter(f => /^fap_.*\.html$/.test(f)).map(f => f.replace(/\.html$/, '')).sort();

const fap = (name, opts) => scrape(name, Object.assign({ agent: 'fap' }, opts));
const texts = els => els.map(e => e.text);
const buttons = els => els.filter(e => e.kind === 'button').map(e => e.text);

test('the five tabs come first, the selected one said, with the local time after them', () => {
  const els = fap('fap_cabin');
  assert.deepEqual(buttons(els).slice(0, 5), ['Cabin Status tab (selected)', 'Lights tab', 'Temp tab', 'Doors/Slides tab', 'Water/Waste tab']);
  assert.match(els[5].text, /^Local time: \d\d:\d\d$/);
});

test('Cabin Status: its title, its buttons, its tiles and nothing read twice', () => {
  const els = fap('fap_cabin');
  const t = texts(els);
  assert.ok(t.includes('Cabin Status'));
  assert.ok(t.includes('Aircraft-wide Adjustment'));
  for (const b of ['Screen Off', 'Caution', 'Cabin Ready: Off', 'Lights page', 'Temp page', 'Doors/Slides page', 'Water/Waste page', 'Smoke Detect page'])
    assert.ok(buttons(els).includes(b), b);
  assert.equal(new Set(t).size, t.length, 'no line twice: ' + t.join(' | '));
});

test('a tile whose press does nothing says it has no page', () => {
  const els = fap('fap_cabin', { before: w => {
    const imgs = w.document.querySelectorAll('.col > img');
    imgs[4].onclick = () => {
      //this.props.fap.page.set("FAPTemp");
    };
  } });
  assert.ok(buttons(els).includes('Smoke Detect, has no page'));
});

test('Cabin Ready follows the sim, not the paint', () => {
  global.SimVar = { GetSimVarValue: () => 1 };
  try {
    const on = fap('fap_cabin');
    assert.ok(buttons(on).includes('Cabin Ready: On'));
    assert.equal(on.find(e => e.text === 'Cabin Ready: On').announceChange, true);
  } finally { delete global.SimVar; }
});

// The Lights tab as 2.0.0 rebuilt it (plan v2-08 Task 10): real <button>s, a Zones list, Local keys, a Lighting Presets page. The lines
// below were printed from the agent and held against each capture's own texts. Each list starts after the tabs and the local time.
const page = els => els.slice(6).map(e => (e.kind === 'heading' ? 'h' + e.level + ' ' : '') + e.text);
// Night Mode and Main On say what they set: the Cabin's level on Lights Status, the page's own figure on Lighting Presets.
const SIDEBAR_NOW = now => ['Screen Off', 'Caution', 'h2 Aircraft-wide Adjustment', 'h2 General Lights', 'Night Mode, ' + now, 'Main On, ' + now];
const SIDEBAR = cabin => SIDEBAR_NOW('Cabin now ' + cabin);
const LIGHTS_PICTURE = 'Picture: the aircraft from above, the cabin lit in light blue from front to back';

test('Lights: the sidebar, the title, the Zones button closed and the picture', () => {
  const els = fap('fap_lights');
  assert.deepEqual(page(els), SIDEBAR('Low Dim').concat(['Cabin Presets', 'h1 Lights Status', 'Zones', LIGHTS_PICTURE]));
  assert.equal(JSON.parse(load('fap_lights', { agent: 'fap' }).A.scrape()).page, 'Lights Status');
  for (const b of ['Screen Off', 'Caution', 'Cabin Presets', 'Zones']) assert.equal(els.find(e => e.text === b).kind, 'button', b);
});

test('Lights: the Zones button opens the list, each zone with its level', () => {
  const els = fap('fap_lights_zones');
  assert.deepEqual(page(els), SIDEBAR('Low Dim').concat(['Cabin Presets', 'h1 Lights Status', 'Zones (selected)', 'h2 Zones',
    'Cabin: Low Dim', 'Avionics Bay: Low Dim', 'Cargo Bay: Low Dim', LIGHTS_PICTURE]));
  // Opening the list, and picking a zone, change what the key says: said once after the press.
  for (const k of ['Zones (selected)', 'Cabin: Low Dim']) assert.equal(els.find(e => e.text === k).announceChange, true, k);
});

test('Lights: a picked zone is said as picked, and its Local keys say the zone they set', () => {
  const els = fap('fap_lights_cabin');
  assert.deepEqual(page(els), SIDEBAR('Low Dim').concat(['Cabin Presets', 'h1 Lights Status', 'Zones (selected)', 'h2 Zones',
    'Cabin: Low Dim (selected)', 'Avionics Bay: Low Dim', 'Cargo Bay: Low Dim', 'h2 Local',
    'Bright, Cabin now Low Dim', 'Medium Dim, Cabin now Low Dim', 'Low Dim, Cabin now Low Dim', LIGHTS_PICTURE]));
  // No Off key any more, and no key is marked for the zone's level: the level is said with the zone.
  assert.ok(!buttons(els).some(b => /^Off\b|\(current\)/.test(b)), buttons(els).join(' | '));
  assert.deepEqual(page(fap('fap_lights_avionics')), SIDEBAR('Low Dim').concat(['Cabin Presets', 'h1 Lights Status', 'Zones (selected)',
    'h2 Zones', 'Cabin: Low Dim', 'Avionics Bay: Low Dim (selected)', 'Cargo Bay: Low Dim', 'h2 Local',
    'Bright, Avionics Bay now Low Dim', 'Medium Dim, Avionics Bay now Low Dim', 'Low Dim, Avionics Bay now Low Dim', LIGHTS_PICTURE]));
});

test('Lights: a Local key says its result after a press', () => {
  const before = fap('fap_lights_cabin');
  for (const k of ['Bright', 'Medium Dim', 'Low Dim']) assert.equal(before.find(e => e.text === k + ', Cabin now Low Dim').announceChange, true, k);
  // After Medium Dim, captured: the pressed key, under the same key, now says the zone's new level.
  const key = before.find(e => e.text === 'Medium Dim, Cabin now Low Dim').key;
  const after = fap('fap_lights_cabin_medium');
  assert.equal(after.find(e => e.key === key).text, 'Medium Dim, Cabin now Medium Dim');
  assert.ok(buttons(after).includes('Cabin: Medium Dim (selected)'));
  assert.deepEqual(page(after).slice(-5), ['h2 Local', 'Bright, Cabin now Medium Dim', 'Medium Dim, Cabin now Medium Dim',
    'Low Dim, Cabin now Medium Dim', LIGHTS_PICTURE]);
  // The press lands on the key itself.
  const { window, A } = load('fap_lights_cabin', { agent: 'fap' });
  const el = JSON.parse(A.scrape()).elements.find(e => e.text === 'Bright, Cabin now Low Dim');
  let pressed = 0;
  window.document.querySelector('[data-a350-fap-idx="' + el.idx + '"]').addEventListener('click', () => pressed++);
  assert.equal(A.clickElement(el.idx), 'ok');
  assert.equal(pressed, 1);
  assert.equal(window.document.querySelector('[data-a350-fap-idx="' + el.idx + '"]').textContent, 'Bright');
});

test('Lights: Night Mode and Main On say the cabin they set, read with the Zones list closed', () => {
  const night = fap('fap_lights_night'), main = fap('fap_lights_main');
  assert.deepEqual(page(night), SIDEBAR('Dim').concat(['Cabin Presets', 'h1 Lights Status', 'Zones', LIGHTS_PICTURE]));
  assert.deepEqual(page(main), SIDEBAR('Bright').concat(['Cabin Presets', 'h1 Lights Status', 'Zones', LIGHTS_PICTURE]));
  // Before the press (fap_lights) the same keys said Low Dim: the press is heard with its result.
  const key = fap('fap_lights').find(e => e.text === 'Night Mode, Cabin now Low Dim');
  assert.equal(key.announceChange, true);
  assert.equal(night.find(e => e.key === key.key).text, 'Night Mode, Cabin now Dim');
  assert.equal(main.find(e => e.text === 'Main On, Cabin now Bright').announceChange, true);
  // One case on the tab: the Local keys say "Cabin now" too.
  assert.ok(!texts(fap('fap_lights_cabin')).some(t => /cabin now/.test(t)));
});

test('Lighting Presets: Night Mode and Main On say the page\'s own brightness, never the hidden zone list', () => {
  // The hidden list still says Cabin "Low Dim" at every figure (not live while this page shows, measured): never said here.
  const off = fap('fap_lights_presets_teal_off');
  for (const k of ['Night Mode', 'Main On']) assert.ok(texts(off).includes(k + ', brightness now 0 %'), k);
  assert.ok(!texts(off).some(t => /Low Dim/.test(t)), texts(off).join(' | '));
  const sixty = fap('fap_lights_presets_60');
  for (const k of ['Night Mode', 'Main On']) assert.ok(texts(sixty).includes(k + ', brightness now 60 %'), k);
  // A press is confirmed by the figure changing under the same key. No capture was taken after a press on this page; measured live,
  // Night Mode there sets 20 %, so fap_lights_presets (20 %) stands in for the state after a press at 60 %.
  const before = sixty.find(e => e.text === 'Night Mode, brightness now 60 %');
  assert.equal(before.announceChange, true);
  assert.equal(fap('fap_lights_presets').find(e => e.key === before.key).text, 'Night Mode, brightness now 20 %');
});

test('Caution on the Lights tab reads as on the other tabs: a read-out once the handlers can be seen', () => {
  // A live press on it changed nothing (2026-12-19). In a capture the handlers are lost, so there it is a button on every tab.
  const live = w => { for (const b of w.document.querySelectorAll('.is-button')) if (b.textContent !== 'Caution') b.onclick = () => 1; };
  for (const f of ['fap_lights', 'fap_lights_presets', 'fap_cabin']) {
    const els = fap(f, { before: live });
    const caution = els.find(e => e.text === 'Caution');
    assert.equal(caution.kind, 'static', f);
    assert.equal(caution.key, 'readout:Caution', f);
    assert.ok(buttons(els).includes('Screen Off'), f);
  }
  assert.ok(buttons(fap('fap_lights')).includes('Caution'));
});

const PRESETS = ['Deep Blue', 'Aurora Teal', 'Moonlight White', 'Sunlit Amber', 'Crimson Sunset', 'Rose Glow', 'Electric Magenta',
  'Champagne Gold', 'Lavender Sky'];
const presetsPage = (selected, level, color, figure) => SIDEBAR_NOW('brightness now ' + figure).concat(['Cabin Presets (selected)', 'h1 Lighting Presets', 'Back'])
  .concat(PRESETS.map(p => p + (p === selected ? ' (selected)' : '')))
  .concat(['BRT 100%', 'DIM 25%', 'OFF 0%'].map(l => l + (l === level ? ' (selected)' : '')))
  .concat(['h2 LIGHT STATUS', 'SELECTED COLOR: ' + color, 'BRIGHTNESS LEVEL: ' + figure, 'Brightness']);

test('Lighting Presets: the title, Back, the presets, the level keys, the status and the slider', () => {
  const els = fap('fap_lights_presets');
  assert.deepEqual(page(els), presetsPage('Deep Blue', null, 'DEEP BLUE', '20 %'));
  assert.equal(JSON.parse(load('fap_lights_presets', { agent: 'fap' }).A.scrape()).page, 'Lighting Presets');
  const slider = els.find(e => e.text === 'Brightness');
  assert.deepEqual([slider.controlType, slider.value, slider.min, slider.max, slider.step, slider.key], ['range', '20', 0, 100, 1, 'slider:Brightness']);
  for (const p of PRESETS.concat(['BRT 100%', 'DIM 25%', 'OFF 0%'])) {
    const b = els.find(e => e.text.replace(' (selected)', '') === p);
    assert.equal(b.kind, 'button', p);
    assert.equal(b.announceChange, true, p);   // a press changes which one is selected: said once
  }
  assert.deepEqual(page(fap('fap_lights_presets_teal_dim')), presetsPage('Aurora Teal', 'DIM 25%', 'AURORA TEAL', '25 %'));
  assert.deepEqual(page(fap('fap_lights_presets_teal_off')), presetsPage('Aurora Teal', 'OFF 0%', 'AURORA TEAL', '0 %'));
  const sixty = fap('fap_lights_presets_60');
  assert.deepEqual(page(sixty), presetsPage('Deep Blue', null, 'DEEP BLUE', '60 %'));
  assert.equal(sixty.find(e => e.text === 'Brightness').value, '60');
});

test('the Lights tab reads its shown page only', () => {
  const status = page(fap('fap_lights_cabin'));
  for (const hidden of ['h1 Lighting Presets', 'Back', 'Deep Blue', 'BRT 100%', 'h2 LIGHT STATUS', 'SELECTED COLOR', 'Brightness'])
    assert.ok(!status.some(t => t.startsWith(hidden)), hidden);
  const presets = page(fap('fap_lights_presets'));
  for (const hidden of ['h1 Lights Status', 'Zones', 'h2 Zones', 'Cabin:', 'h2 Local', 'Bright,', LIGHTS_PICTURE])
    assert.ok(!presets.some(t => t.startsWith(hidden)), hidden);
});

test('the Brightness slider is set as the tablet sets one, and read back from the panel', () => {
  const { window, A } = load('fap_lights_presets', { agent: 'fap' });
  const slider = JSON.parse(A.scrape()).elements.find(e => e.key === 'slider:Brightness');
  const input = window.document.querySelector('[data-a350-fap-idx="' + slider.idx + '"]');
  const seen = [];
  for (const n of ['input', 'change']) input.addEventListener(n, () => seen.push(n));
  assert.equal(A.setValue(slider.idx, '60'), 'ok');
  assert.deepEqual(seen, ['input', 'change']);
  assert.equal(JSON.parse(A.scrape()).elements.find(e => e.key === 'slider:Brightness').value, '60');
  // A figure only, as the window's slider sends it: a word or a comma decimal is refused, never set as nothing.
  for (const bad of ['high', '60,5', '']) assert.equal(A.setValue(slider.idx, bad), 'not a number', bad);
  assert.equal(input.value, '60');
  const back = JSON.parse(A.scrape()).elements.find(e => e.text === 'Back');
  assert.equal(A.setValue(back.idx, '1'), 'not a field');
  assert.equal(A.setValue(999, '1'), 'missing');
});

test('a Brightness value the panel did not take is said, as the tablet says one', () => {
  const { window, A } = load('fap_lights_presets', { agent: 'fap' });
  const alerts = () => JSON.parse(A.scrape()).elements.filter(e => e.kind === 'alert');
  const slider = JSON.parse(A.scrape()).elements.find(e => e.key === 'slider:Brightness');
  // A value the panel takes is not said.
  A.SET_WAIT_MS = 0;
  assert.equal(A.setValue(slider.idx, '60'), 'ok');
  assert.equal(alerts().length, 0);
  // Before the panel has had its wait, nothing is judged; after it, a value it put back is said.
  A.SET_WAIT_MS = 60000;
  const idx = JSON.parse(A.scrape()).elements.find(e => e.key === 'slider:Brightness').idx;
  window.document.querySelector('[data-a350-fap-idx="' + idx + '"]').addEventListener('change', e => { e.target.value = '20'; });
  assert.equal(A.setValue(idx, '45'), 'ok');
  assert.equal(alerts().length, 0);
  A.SET_WAIT_MS = 0;
  const said = alerts();
  assert.deepEqual(said.map(e => [e.text, e.live]), [['Brightness was not set to 45: the panel shows 20', 'assertive']]);
  // It stays said for the next reads, then goes.
  assert.equal(alerts().length, 1);
  A.notices.forEach(n => { n.until = 0; });
  assert.equal(alerts().length, 0);
});

test('a press on a preset or a level key lands on the button, not on a label inside it', () => {
  const { window, A } = load('fap_lights_presets', { agent: 'fap' });
  const els = JSON.parse(A.scrape()).elements;
  for (const [text, cls] of [['Aurora Teal', 'cabin-presets__preset'], ['DIM 25%', 'cabin-presets__level']]) {
    const el = els.find(e => e.text === text);
    const target = window.document.querySelector('[data-a350-fap-idx="' + el.idx + '"]');
    assert.equal(target.tagName, 'BUTTON', text);
    assert.ok(target.classList.contains(cls), text);
    const hits = [];
    target.addEventListener('click', ev => hits.push(ev.target));
    assert.equal(A.clickElement(el.idx), 'ok');
    assert.deepEqual(hits, [target], text);
  }
});

test('a tile with no press handler is a read-out, once the handlers can be seen', () => {
  const live = w => {
    for (const b of w.document.querySelectorAll('.is-button')) b.onclick = () => 1;
    for (const b of w.document.querySelectorAll('.is-button')) {
      const t = b.textContent;
      if (t === 'Caution' || t === 'Zones' || /^Zone [ABC]/.test(t) || /^\d+ °C$/.test(t.trim())) b.onclick = null;
    }
  };
  const els = fap('fap_temp', { before: live });
  const b = buttons(els), t = texts(els);
  for (const dead of ['Caution', 'Zones (lit green)', 'Requested temperature: 22 °C']) {
    assert.ok(t.includes(dead), dead);
    assert.ok(!b.includes(dead), dead);
  }
  assert.ok(t.some(x => /^Zone A: \d+ °C$/.test(x)));
  assert.ok(!b.some(x => /^Zone A/.test(x)));
  assert.ok(b.includes('Requested temperature up, now 22 °C'));
  assert.ok(b.includes('Screen Off'));
});

test('Temp: the zones, the requested temperature and its two keys carrying the figure', () => {
  const els = fap('fap_temp');
  const b = buttons(els);
  assert.ok(b.some(x => /^Zone A: \d+ °C$/.test(x)), b.join(' | '));
  assert.ok(b.some(x => /^Zone B: \d+ °C$/.test(x)));
  assert.ok(b.some(x => /^Zone C: \d+ °C$/.test(x)));
  assert.ok(b.includes('Requested temperature: 22 °C'));
  assert.ok(b.includes('Requested temperature up, now 22 °C'));
  assert.ok(b.includes('Requested temperature down, now 22 °C'));
  assert.ok(b.includes('Zones (lit green)'));
  assert.ok(texts(els).some(x => /^Scale: 30°C, 24°C, 18°C/.test(x)));
});

test('Temp: the flight deck holding the temperature is said, in place of the keys', () => {
  const els = fap('fap_temp', { before: w => {
    const d = w.document;
    for (const n of d.querySelectorAll('.alert')) { n.removeAttribute('data-vis'); n.parentElement.removeAttribute('data-vis'); n.parentElement.parentElement.removeAttribute('data-vis'); }
    for (const n of d.querySelectorAll('.my-5, .my-5 *, .col-sm-5, .col-sm-5 *')) n.setAttribute('data-vis', '0');
  } });
  assert.ok(texts(els).includes('Temperature controlled by flightdeck, red'), texts(els).join(' | '));
  assert.ok(!buttons(els).some(x => x.startsWith('Requested temperature')));
});

test('Doors: every door by name with its state from the colour, and the legend', () => {
  const els = fap('fap_doors');
  const b = buttons(els);
  for (const d of ['Door 1 Left', 'Door 1 Right', 'Door 2 Left', 'Door 2 Right', 'Door 3 Left', 'Door 3 Right', 'Door 4 Left', 'Door 4 Right'])
    assert.ok(b.some(x => x.startsWith(d + ': ')), d);
  const t = texts(els);
  assert.ok(t.includes('Blue: Door: Locked, Slide: Armed'), t.join(' | '));
  assert.ok(t.includes('Green: Door: Locked, Slide: Disarmed'));
  assert.ok(t.includes('Amber: Moving'));
  assert.ok(t.includes('Red: Door: Open'));
  assert.ok(!t.includes('Door 1 Left'), 'the labels are said with the doors');
});

test('Doors: the colour says the state, and the press lands on the indicator', () => {
  const states = [['rgb(0, 255, 0)', 'locked, slide disarmed, green'], ['blue', 'locked, slide armed, blue'], ['orange', 'moving, amber'], ['rgb(153, 0, 0)', 'open, red']];
  for (const [colour, said] of states) {
    const { window, A } = load('fap_doors', { agent: 'fap' });
    const ind = window.document.querySelector('#door-l2 .door-indicator');
    ind.style.backgroundColor = colour;
    const els = JSON.parse(A.scrape()).elements;
    const door = els.find(e => e.text.startsWith('Door 2 Left: '));
    assert.equal(door.text, 'Door 2 Left: ' + said);
    assert.equal(door.announceChange, true);
    let pressed = 0;
    ind.addEventListener('click', () => pressed++);
    assert.equal(A.clickElement(door.idx), 'ok');
    assert.equal(pressed, 1);
  }
});

test('Water/Waste: the tanks by name with figure, colour and volume; the scale ticks are not lines', () => {
  const els = fap('fap_water');
  const t = texts(els);
  assert.ok(t.includes('Left: 1%, white, Max Volume 530 L'), t.join(' | '));
  assert.ok(t.includes('Right: 1%, white, Max Volume 530 L'));
  assert.ok(t.includes('Quantity: 99%, white'));
  assert.ok(t.includes('Waste Quantity'));
  assert.ok(t.includes('Water Quantity'));
  assert.ok(!t.includes('50%'));
  for (const k of ['Refill Water', 'Empty Waste']) assert.ok(buttons(els).includes(k), k);
});

test('a tank past its mark says the colour it is painted', () => {
  const { window, A } = load('fap_water', { agent: 'fap' });
  const bar = window.document.querySelectorAll('.row.p-3')[1].firstElementChild.firstElementChild;
  bar.style.background = 'orange';
  const t = texts(JSON.parse(A.scrape()).elements);
  assert.ok(t.includes('Quantity: 99%, amber'), t.join(' | '));
});

test('the screen off shows nothing else, and a press on it wakes the screen', () => {
  const { window, A } = load('fap_cabin', { agent: 'fap', before: w => { w.document.querySelector('#iniFAP > img').removeAttribute('data-vis'); } });
  const img = window.document.querySelector('#iniFAP > img');
  let els = JSON.parse(A.scrape());
  assert.equal(els.page, 'Screen off');
  assert.deepEqual(texts(els.elements), ['Screen off', 'Wake the screen']);
  let pressed = 0;
  img.addEventListener('click', () => pressed++);
  assert.equal(A.clickElement(els.elements[1].idx), 'ok');
  assert.equal(pressed, 1);
  img.setAttribute('data-vis', '0');
  els = JSON.parse(A.scrape());
  assert.equal(els.page, 'Cabin Status');
});

test('a toast is an alert while it is up, and gone once it slides off the top', () => {
  const { window, A } = load('fap_water', { agent: 'fap', before: w => {
    const d = w.document.createElement('div');
    d.className = 'notie-container';
    d.innerHTML = '<div class="notie-textbox-inner">Water tank refilled</div>';
    w.document.body.appendChild(d);
  } });
  const up = JSON.parse(A.scrape()).elements.filter(e => e.kind === 'alert');
  assert.deepEqual(up.map(e => e.text), ['Water tank refilled']);
  window.document.querySelector('.notie-container').setAttribute('data-rect', '-112,0,100,-20');
  assert.equal(JSON.parse(A.scrape()).elements.filter(e => e.kind === 'alert').length, 0);
});

test('no page shown: the tabs, and the screen said to be blank', () => {
  const { window, A } = load('fap_cabin', { agent: 'fap' });
  window.document.querySelector('#renderer > .visiblePage').className = 'hiddenPage';
  const r = JSON.parse(A.scrape());
  assert.equal(r.page, 'Blank');
  assert.ok(texts(r.elements).includes('The screen is blank: press a tab'));
  assert.ok(buttons(r.elements).includes('Lights tab'));
});

test('the page is not read again until it changes', async () => {
  const { window, A } = load('fap_cabin', { agent: 'fap', gate: true });
  assert.ok(JSON.parse(A.scrape()).elements);
  await new Promise(r => setTimeout(r, 0));
  assert.deepEqual(JSON.parse(A.scrape()), { ok: true, unchanged: true });
  window.document.querySelector('h1').textContent = 'Changed';
  await new Promise(r => setTimeout(r, 0));
  assert.ok(JSON.parse(A.scrape()).elements);
});

// Second review pass (2026-11-13): as the OIS agent's (gate.test.js): a read that fails answers {ok:false} and must leave the
// next scrape full, never unchanged.
test('a read that fails leaves the next scrape full', async () => {
  const { A } = load('fap_cabin', { agent: 'fap', gate: true });
  A.scrape();
  await new Promise(r => setTimeout(r, 0));
  const visible = A.visible;
  A._dirty = true;
  A.visible = () => { throw new Error('torn read'); };
  assert.equal(JSON.parse(A.scrape()).ok, false);
  A.visible = visible;
  await new Promise(r => setTimeout(r, 0));
  assert.ok(JSON.parse(A.scrape()).elements);
});

// Every capture read whole, its lines held against the capture's own texts (2.0.0, 2026-12-19).
test('the other four tabs on 2.0.0, read whole', () => {
  const side = ['Screen Off', 'Caution'];
  assert.deepEqual(page(fap('fap_cabin')), side.concat(['h2 Aircraft-wide Adjustment', 'Cabin Ready: Off', 'h1 Cabin Status',
    'Lights page', 'Temp page', 'Doors/Slides page', 'Water/Waste page', 'Smoke Detect page']));
  // The Temp capture shows the keys: its "Temperature controlled by flightdeck" line is in the page, hidden (d-none), so not read.
  assert.deepEqual(page(fap('fap_temp')), side.concat(['h1 Temperature', 'Zones (lit green)', 'h2 Zones', 'Zone A: 20 °C', 'Zone B: 21 °C',
    'Zone C: 21 °C', 'h2 Local', 'Scale: 30°C, 24°C, 18°C, a red mark at the requested temperature',
    'Requested temperature up, now 22 °C', 'Requested temperature: 22 °C', 'Requested temperature down, now 22 °C',
    'Picture: the aircraft from above, the cabin in three zones from front to back']));
  const doors = ['Door 1 Left', 'Door 1 Right', 'Door 2 Left', 'Door 2 Right', 'Door 3 Left', 'Door 3 Right', 'Door 4 Left', 'Door 4 Right'];
  assert.deepEqual(page(fap('fap_doors')), side.concat(['h2 Legend', 'Blue: Door: Locked, Slide: Armed', 'Green: Door: Locked, Slide: Disarmed',
    'Amber: Moving', 'Red: Door: Open', 'h1 Doors Status'], doors.map(d => d + ': locked, slide armed, blue'),
    ['Picture: the aircraft from above, four doors along each side']));
  assert.deepEqual(page(fap('fap_water')), side.concat(['h2 Aircraft-wide Adjustment', 'Refill Water', 'Empty Waste', 'h1 Water/Waste Status',
    'h2 Waste Quantity', 'Left: 1%, white, Max Volume 530 L', 'Right: 1%, white, Max Volume 530 L', 'h2 Water Quantity',
    'Quantity: 99%, white', 'Picture: the aircraft from above, ten white marks along the cabin']));
});

test('the FAP has no text field to type into', () => {
  for (const f of FAP_FIXTURES) {
    const els = fap(f);
    assert.ok(!els.some(e => e.controlType && e.controlType !== 'range'), f);
  }
  const { A } = load('fap_cabin', { agent: 'fap' });
  const ready = JSON.parse(A.scrape()).elements.find(e => e.text === 'Cabin Ready: Off');
  assert.equal(A.setValue(ready.idx, 'x'), 'not a field');
});

// Every FAP capture on disk is read by a test in this file, and README.md's FAP table lists exactly those.
test('every FAP capture is read by a test, and the README lists each', () => {
  assert.ok(FAP_FIXTURES.length >= 15, FAP_FIXTURES.join(' '));
  const src = fs.readFileSync(__filename, 'utf8');
  const read = new Set([...src.matchAll(/\b(?:fap|load|scrape)\(\s*'(fap_[a-z0-9_]+)'/g)].map(m => m[1]));
  for (const f of FAP_FIXTURES) assert.ok(read.has(f), f + ' is read by no test');
  const readme = fs.readFileSync(path.join(__dirname, 'README.md'), 'utf8');
  const listed = [...readme.matchAll(/^\| (fap_[a-z0-9_]+) \|/gm)].map(m => m[1]).sort();
  assert.deepEqual(listed, FAP_FIXTURES);
});
