'use strict';
// Add-on apps built from plain boxes, captured live on 2026-12-24: DominicDesignTeam's EFB 1.0.0 (Tan Son
// Nhat gate 14), Evaporate 2.1.1, AtmosphereMod 0.10.0, UTL Ride Advisor 6.4.819, FS24 Native Tonemapper
// 1.1.3 with its list of looks open. The capture could not see their listeners: data-h was added from each
// app's own code, so these read as live, with the debugger's getEventListeners (window.__gel). Evaporate
// and the tonemapper listen on one box around their whole page, their buttons having only a pointer cursor
// (data-ptr); what each of Evaporate's boxes sets (data-do, data-act) was added from its code too.
const { test } = require('node:test');
const assert = require('node:assert');
const { load, lines } = require('./run');

const APPS = ['addon-ddt', 'addon-evaporate', 'addon-atmosphere-haze', 'addon-atmosphere-presets', 'addon-utl', 'addon-dialog'];
function open(name, opts) {
  const p = load(name, Object.assign({ listeners: 'bound' }, opts));
  p.read = () => { p.A._dirty = true; return JSON.parse(p.A.scrape(p.window.__gel)).elements; };
  p.at = text => {
    const e = p.read().find(x => x.text === text);
    assert.ok(e, text + '\n in\n' + lines(p.read()).join('\n'));
    return e;
  };
  p.press = text => p.A.clickElement(p.at(text).idx, p.window.__gel);
  p.set = (text, value) => p.A.setValue(p.at(text).idx, value, p.window.__gel);
  return p;
}
const read = name => lines(open(name).read());
// A page of a test's own in the tablet. row: a switch with its words after it.
function made(html, opts) {
  const p = open('home', opts);
  p.document.body.setAttribute('data-vis', '1');
  p.document.body.setAttribute('data-rect', '0,0,1000,1000');
  p.document.body.innerHTML = html;
  return p;
}
const V = 'data-vis="1"';
const switchRow = (label, on, top) => `<div class="row" ${V} data-rect="${top},0,300,${top + 20}">` +
  `<div class="mk-switch${on ? ' mk-switch--on' : ''}" data-h="click" ${V} data-rect="${top},0,40,${top + 20}"></div>` +
  `<span ${V} data-rect="${top},50,200,${top + 20}">${label}</span></div>`;
const ticks = p => p.read().filter(e => e.controlType === 'checkbox').map(e => e.text + '=' + e.value);
const has = (l, ...want) => { for (const w of want) assert.ok(l.includes(w), w + '\n in\n' + l.join('\n')); };

test('one listener for the whole page: its boxes are the buttons, never the page', () => {
  const p = open('addon-evaporate'), l = lines(p.read());
  has(l, 'static|Ground for', 'button|Real time', 'button|Report a problem', 'button|Drying speed: Slower');
  assert.equal(p.press('Real time'), true);
  assert.equal(p.window.__presses.length, 1, 'one click, which the page\'s own listener hears');
});

test('the one that is on of several choices says selected, never "Off (on)"', () => {
  has(read('addon-evaporate'),
    'button|Sim date (selected)', 'button|Real time',
    'button|Sim clock (selected)', 'button|Real clock',
    'button|Drying speed: Normal (selected)', 'button|Drying speed: Slower',
    'button|Big puddles: Damp (selected)', 'button|Big puddles: Off',
    'button|Ground look: Auto (selected)', 'button|Ground look: Soaked',
    'button|Real Snow: On (selected)', 'button|Real Snow: Off',
    'button|Wet patches on snow: More (selected)', 'button|Wet patches on snow: Normal',
    'button|Evaporate: On (selected)', 'button|Evaporate: Off',
    'button|Text size: Normal (selected)', 'button|Text size: Large');
  has(read('addon-atmosphere-haze'), 'button|Sky & Haze (selected)');
});

test('toggles side by side that do not exclude each other say on, never selected', () => {
  const toggle = (text, attrs) => `<div ${attrs} data-h="click" ${V}>${text}</div>`;
  const page = (...a) => lines(made(`<div ${V}>${toggle('Wind', a[0])}${toggle('Clouds', a[1])}${toggle('Rain', a[2])}</div>`).read());
  for (const [on, off] of [['data-on="1"', 'data-on="0"'], ['class="is-on"', ''], ['class="toggled"', ''], ['class="pressed"', '']]) {
    assert.deepEqual(page(on, off, off), ['button|Wind (on)', 'button|Clouds', 'button|Rain'], on);
    assert.deepEqual(page(on, on, off), ['button|Wind (on)', 'button|Clouds (on)', 'button|Rain'], on);
  }
  assert.deepEqual(page('data-state="on"', 'data-state="on"', 'data-state="off"'), ['button|Wind (on)', 'button|Clouds (on)', 'button|Rain (off)']);
  // each names what it sets, and they set different things
  const sets = (n, on) => `data-do="/set?${n}=1"${on ? ' data-on="1"' : ''}`;
  assert.deepEqual(page(sets('wind', true), sets('clouds'), sets('rain')), ['button|Wind (on)', 'button|Clouds', 'button|Rain']);
});

test('rows of On and Off buttons are no one choice: their words repeat, or a name stands between them', () => {
  const b = (text, on) => `<button class="${on ? 'on' : ''}" data-h="click" ${V}>${text}</button>`, t = w => `<span ${V}>${w}</span>`;
  const page = html => lines(made(`<div ${V}>${html}</div>`).read()).filter(x => /^button/.test(x)).join(' / ');
  assert.doesNotMatch(page(t('Wind') + b('On', true) + t('Clouds') + b('Off') + t('Rain') + b('Off')), /selected/);
  assert.doesNotMatch(page(t('Wind') + b('On', true) + t('Clouds') + b('Off')), /selected/, 'a name between them');
  assert.doesNotMatch(page('Wind ' + b('On', true) + ' Clouds ' + b('Off')), /selected/, 'bare words between them');
  assert.doesNotMatch(page(b('On', true) + b('Off') + b('Off')), /selected/, 'a word twice');
  assert.match(page(t('Wind') + b('On', true) + b('Off') + t('needs a restart')), /On \(selected\)/, 'words around the choice are its name');
});

test('choices that exclude each other say selected: a radio group, a tab strip, a choice box, On beside Off', () => {
  const box = (text, on) => `<div class="opt${on ? ' on' : ''}" data-h="click" ${V}>${text}</div>`;
  for (const group of ['role="radiogroup"', 'role="tablist"', 'class="choice"', 'class="segmented-control"', 'class="tabs"']) {
    assert.deepEqual(lines(made(`<div ${group} ${V}>${box('Low', true)}${box('High')}</div>`).read()), ['button|Low (selected)', 'button|High'], group);
  }
  assert.deepEqual(lines(made(`<div ${V}>${box('On')}${box('Off', true)}</div>`).read()), ['button|On', 'button|Off (selected)']);
  assert.deepEqual(lines(made(`<div role="radiogroup" ${V}>${box('Low', true)}${box('High', true)}</div>`).read()),
    ['button|Low (on)', 'button|High (on)'], 'two on are no choice');
});

test('a button that is on by itself, with no other choice beside it, says on', () => {
  const p = open('addon-evaporate');
  const on = [...p.document.querySelectorAll('[data-on]')].find(e => e.textContent === 'Sim date');
  on.parentNode.removeChild(on.previousElementSibling);
  has(lines(p.read()), 'button|Sim date (on)');
});

test('DominicDesignTeam: both jetways and their steppers can be pressed', () => {
  const p = open('addon-ddt');
  has(lines(p.read()), 'button|L1 CONNECTED (connected)', 'button|L2 MSFS JETWAY - TAP TO TOGGLE', 'button|DIAG', 'button|HOOD 40%', 'button|MSFS jetway: L2 <>');
  assert.equal(p.press('L2 MSFS JETWAY - TAP TO TOGGLE'), true);
  assert.equal(p.window.__presses.length, 1);
  assert.match(p.window.__presses[0], /^click:L2/);
});

test('a bare minus or plus says what it steps, and its new value after a press, on the same node', () => {
  const p = open('addon-ddt');
  has(lines(p.read()), 'button|Decrease HOOD 40%', 'button|Increase HOOD 40%', 'button|Decrease PUSH 0.5 m', 'button|Increase PUSH 0.5 m');
  const before = p.at('Increase HOOD 40%');
  assert.equal(before.announceChange, true);
  [...p.document.querySelectorAll('.jw-mode')][0].textContent = 'HOOD 45%';
  assert.equal(p.at('Increase HOOD 45%').key, before.key);
});

test('a map\'s plus and minus, titled by the page, are no steppers', () => {
  has(read('addon-utl'), 'button|Zoom in', 'button|Zoom out');
});

test('a button repeated on every row says its row', () => {
  has(read('addon-atmosphere-presets'), 'button|AirborneGeek_V3: Load', 'button|AirborneGeek_V3: Delete', 'button|Import from a file');
  has(read('addon-atmosphere-haze'), 'button|Haze strength: What it does', 'button|Haze colour: Less (0.4 humid white)', 'button|Haze colour: More (0.4 humid white)');
});

test('a switch with no words, or only its state beside it, is a tick box named by its row', () => {
  const p = open('addon-atmosphere-haze'), l = lines(p.read());
  has(l, '/checkbox|AtmosphereMod=true', '/checkbox|Mod Atmosphere=true', '/checkbox|Haze from METAR=true',
    '/checkbox|Distant clouds fade creamy, not grey=false', '/checkbox|Real-world sky colours=true');
  assert.ok(!l.includes('static|On'), 'the state is the tick box\'s');
  const sw = p.read().find(e => e.text === 'Haze from METAR' && e.controlType).idx;
  assert.equal(p.A.setValue(sw, 'true', p.window.__gel), true);
  assert.equal(p.window.__presses.length, 0, 'already on: nothing pressed');
  const again = p.read().find(e => e.text === 'Haze from METAR' && e.controlType).idx;
  assert.equal(p.A.setValue(again, 'false', p.window.__gel), true);
  assert.deepEqual(p.window.__presses, ['click:']);
});

// AtmosphereMod 0.10.0's value row, as its AtmoUI.js builds it (valueBar, repeatButton): the bar takes its
// value from where the mouse goes down and moves; Less and More step at once and then keep stepping until a
// mouseup reaches the document, which they listen for only while held.
function valueRow(p, caption, v) {
  const doc = p.document, W = p.window;
  const label = [...doc.querySelectorAll('.label span')].find(e => e.textContent === caption);
  const row = label.closest('.row'), bar = row.querySelector('.bar'), clip = bar.querySelector('.bclip');
  const [t, left, right, b] = bar.getAttribute('data-rect').split(',').map(Number);
  const snap = x => Math.round(Math.max(v.min, Math.min(v.max, x)) / v.step) * v.step;
  const s = { value: v.value, held: 0, drags: 0, let: 0 };
  // While the METAR sets the value (v.metar), the row shows the METAR's, but for a bar being dragged.
  const show = dragging => {
    const x = v.metar !== undefined && !dragging ? v.metar : s.value;
    for (const e of bar.querySelectorAll('.btext')) e.textContent = v.format(x);
    clip.setAttribute('data-rect', [t, left, Math.round(left + (right - left) * (x - v.min) / (v.max - v.min)), b].join(','));
  };
  const change = (x, dragging) => { s.value = x; show(dragging); };
  const at = e => snap(v.min + Math.max(0, Math.min(1, (e.clientX - left) / (right - left))) * (v.max - v.min));
  bar.addEventListener('mousedown', e => {
    s.drags++;
    change(at(e), true);
    const move = m => change(at(m), true);
    const up = () => { s.let++; show(); doc.removeEventListener('mousemove', move); doc.removeEventListener('mouseup', up); };
    doc.addEventListener('mousemove', move); doc.addEventListener('mouseup', up);
  });
  row.querySelectorAll('.sbtn').forEach((btn, i) => btn.addEventListener('mousedown', () => {
    change(snap(s.value + (i ? 1 : -1) * v.step));
    s.held++;
    const stop = () => { s.held--; doc.removeEventListener('mouseup', stop); };
    doc.addEventListener('mouseup', stop);
  }));
  show();
  return s;
}
const STRENGTH = { min: 0, max: 200, step: 5, value: 100, format: x => x + ' %' };

test('AtmosphereMod: a value bar is a slider that takes a typed value, never a button pressed at its middle', () => {
  const p = open('addon-atmosphere-haze'), s = valueRow(p, 'Haze strength', STRENGTH);
  const l = lines(p.read());
  has(l, '/text|Haze strength (slider)=100 %', '/text|Haze layer top (slider)=1.5 km', '/text|Haze colour (slider)=0.4 humid white');
  assert.ok(!l.some(x => /^button\|[^(]*100 %/.test(x)), 'no button to press it by');
  assert.equal(p.set('Haze strength (slider)', '130'), true);
  assert.equal(s.value, 130);
  assert.equal(p.at('Haze strength (slider)').value, '130 %');
  assert.equal(p.set('Haze strength (slider)', '-5'), true);
  assert.equal(s.value, 125, '"-5" is from where it is');
  assert.equal(p.set('Haze strength (slider)', 'much'), false);
  assert.equal(s.value, 125);
  assert.deepEqual([s.drags, s.let], [2, 2], 'one drag per typed value, let go');
});

test('AtmosphereMod: a value the METAR sets still takes the pilot\'s own, in one drag', () => {
  const p = open('addon-atmosphere-haze');
  const s = valueRow(p, 'Haze layer top', { min: 0.5, max: 6, step: 0.1, value: 1, metar: 1.5, format: x => x.toFixed(1) + ' km' });
  assert.equal(p.set('Haze layer top (slider)', '3.2'), true);
  assert.equal(s.value.toFixed(1), '3.2');
  assert.equal(p.at('Haze layer top (slider)').value, '1.5 km', 'the row goes on showing the METAR\'s');
  assert.deepEqual([s.drags, s.let], [1, 1]);
});

test('a value bar whose words do not follow it is let go where it stood, and the set refused', () => {
  const p = open('addon-atmosphere-haze'), at = [];
  const bar = [...p.document.querySelectorAll('.bar')][0];
  let held = 0;
  bar.addEventListener('mousedown', e => { held++; at.push(e.clientX); });
  p.document.addEventListener('mousemove', e => { if (held) at.push(e.clientX); });
  p.document.addEventListener('mouseup', () => held--);
  assert.equal(p.set('Haze strength (slider)', '130'), false);
  assert.equal(held, 0);
  assert.equal(Math.round(at[at.length - 1]), 407, 'back at half, where it stood');
});

test('a switch with its words after it is named by its own row, never the row above or a heading', () => {
  const h = `<h2 ${V} data-rect="0,0,300,20">Lights</h2>`, title = `<div ${V} data-rect="0,0,300,20">Lights</div>`;
  const two = switchRow('Beacon lights', true, 30) + switchRow('Strobe lights', false, 70);
  const box = html => made(`<div ${V} data-rect="0,0,300,200">${html}</div>`);
  for (const head of ['', h, title]) {
    assert.deepEqual(ticks(box(head + two)), ['Beacon lights=true', 'Strobe lights=false'], head);
    assert.deepEqual(ticks(box(head + two + switchRow('Cabin lights', false, 110))), ['Beacon lights=true', 'Strobe lights=false', 'Cabin lights=false'], head);
    assert.deepEqual(ticks(box(head + switchRow('Beacon lights', true, 30))), ['Beacon lights=true'], head);
  }
  assert.ok(!lines(box(two).read()).includes('static|Beacon lights'), 'its words are read with it');
  assert.deepEqual(ticks(box(two.replace(/<span[^>]*>([^<]*)<\/span>/g, ' $1'))), ['Beacon lights=true', 'Strobe lights=false'], 'bare text after it');
  assert.deepEqual(ticks(box(h + two.replace(/<span.*?<\/span>/g, ''))), ['Switch=true', 'Switch=false'], 'no words of its own');
  const p = box(h + two), strobe = p.at('Strobe lights');
  let clicks = 0;
  p.document.querySelectorAll('.mk-switch')[1].addEventListener('click', () => clicks++);
  assert.equal(p.A.setValue(strobe.idx, 'true', p.window.__gel), true);
  assert.equal(clicks, 1);
});

test('switches and their words side by side in one box, with no row of their own', () => {
  let left;
  const s = on => `<div class="mk-switch${on ? ' mk-switch--on' : ''}" data-h="click" ${V} data-rect="40,${left += 50},${left + 40},60"></div>`;
  const t = (words, top = 40) => `<span ${V} data-rect="${top},${left += 50},${left + 40},${top + 20}">${words}</span>`;
  const box = build => { left = 0; return ticks(made(`<div ${V} data-rect="0,0,900,200">${build()}</div>`)); };
  const want = ['Beacon lights=true', 'Strobe lights=false'];
  assert.deepEqual(box(() => t('Beacon lights') + s(1) + t('Strobe lights') + s(0)), want, 'words before');
  assert.deepEqual(box(() => s(1) + t('Beacon lights') + s(0) + t('Strobe lights')), want, 'words after');
  assert.deepEqual(box(() => t('Lights', 0) + s(1) + t('Beacon lights') + s(0) + t('Strobe lights')), want, 'words after, under a title');
  assert.deepEqual(box(() => t('Beacon lights') + s(1) + t('Strobe lights') + s(0) + t('Saved on this PC', 80)), want, 'words before, over a hint');
  assert.deepEqual(box(() => t('Lights') + s(1) + t('Beacon lights') + s(0) + t('Strobe lights')), ['Switch=true', 'Switch=false'], 'no telling which: never a guess');
});

test('a native tick box or radio with no label is named by the words of its own row, and sets the one it names', () => {
  const rect = (top, l, w) => `${V} data-rect="${top},${l},${l + w},${top + 20}"`;
  const inp = (type, top, l) => `<input type="${type}" name="u" ${rect(top, l, 20)}>`;
  const w = (text, top, l, tag = 'span') => `<${tag} ${rect(top, l, 80)}>${text}</${tag}>`;
  const box = html => made(`<div ${V} data-rect="0,0,900,300">${html}</div>`);
  for (const type of ['radio', 'checkbox']) {
    const g = type === 'radio' ? ' (one of a group)' : '';
    const want = ['Metric' + g + '=false', 'Imperial' + g + '=false'];
    const m = inp(type, 40, 0) + w('Metric', 40, 30), i = inp(type, 40, 200) + w('Imperial', 40, 230);
    const layouts = {
      'after, under a title': w('Units', 0, 0, 'div') + m + i,
      'after, the title on their line': w('Units', 40, 0) + m + i,
      'after, no title': m + i,
      'after, under a heading': w('Units', 0, 0, 'h2') + m + i,
      'after, as bare text': inp(type, 40, 0) + ' Metric ' + inp(type, 40, 200) + ' Imperial',
      'after, as bare text under a title': w('Units', 0, 0, 'div') + inp(type, 40, 0) + ' Metric ' + inp(type, 40, 200) + ' Imperial',
      'after, as labels tied to nothing': w('Units', 0, 0, 'div') + inp(type, 40, 0) + w('Metric', 40, 30, 'label') + inp(type, 40, 200) + w('Imperial', 40, 230, 'label'),
      'after, a row each': w('Units', 0, 0, 'div') + `<div ${rect(40, 0, 300)}>${m}</div><div ${rect(70, 0, 300)}>${inp(type, 70, 0)}${w('Imperial', 70, 30)}</div>`,
      'before': w('Metric', 40, 0) + inp(type, 40, 100) + w('Imperial', 40, 200) + inp(type, 40, 300),
      'before, as bare text': 'Metric ' + inp(type, 40, 100) + ' Imperial ' + inp(type, 40, 300),
      'before, a row each': `<div ${rect(40, 0, 300)}>${w('Metric', 40, 0)}${inp(type, 40, 100)}</div><div ${rect(70, 0, 300)}>${w('Imperial', 70, 0)}${inp(type, 70, 100)}</div>`,
    };
    for (const [name, html] of Object.entries(layouts)) {
      const p = box(html), at = `${type}, ${name}`;
      assert.deepEqual(ticks(p), want, at);
      assert.ok(!lines(p.read()).some(l => /^static\|.*(Metric|Imperial)/.test(l)), at + ': its words are read with it\n' + lines(p.read()).join('\n'));
      assert.equal(p.set('Metric' + g, 'true'), true);
      assert.deepEqual([...p.document.querySelectorAll('input')].map(x => x.checked), [true, false], at);
    }
    assert.deepEqual(ticks(box(w('Weather', 0, 0, 'div') + inp(type, 40, 0) + w('Show clouds', 40, 30))), ['Show clouds' + g + '=false'], 'one alone under a title');
    assert.deepEqual(ticks(box(w('Show clouds', 40, 0) + inp(type, 40, 100) + w('needs a restart', 70, 0))), ['Show clouds' + g + '=false'], 'one alone over a hint');
    assert.deepEqual(ticks(box(w('Units', 0, 0, 'div') + inp(type, 40, 0) + inp(type, 40, 200))).map(x => x.replace(g, '')),
      type === 'radio' ? ['Option=false', 'Option=false'] : ['Checkbox=false', 'Checkbox=false'], 'no words of their own: never the title');
    assert.deepEqual(ticks(box(w('Units', 0, 0, 'div') + m + inp(type, 40, 200)))[0], want[0], 'the title is not taken where the last has no words');
    assert.deepEqual(ticks(box(w('Metric', 0, 0, 'div') + inp(type, 30, 0) + w('Imperial', 60, 0, 'div') + inp(type, 90, 0))), want, 'each under its own caption');
    assert.deepEqual(ticks(box(m + `<input type="number" ${rect(40, 200, 60)}>`)), [want[0]], 'words between it and a field');
  }
});

test('a box masked by the page\'s style alone is a password box too', () => {
  const p = made(`<div ${V}><div ${V}>Code</div><input id="p" type="text" value="hunter2" ${V}></div>`), plain = p.window.getComputedStyle;
  assert.equal(p.read().find(x => x.controlType === 'text').value, 'hunter2');
  for (const mask of ['disc', 'circle', 'square']) {
    const q = made(`<div ${V}><div ${V}>Code</div><input id="p" type="text" value="hunter2" ${V}></div>`);
    q.window.getComputedStyle = el => Object.assign(plain(el), { webkitTextSecurity: el.id === 'p' ? mask : 'none' });
    const e = q.read().find(x => x.controlType === 'text');
    assert.deepEqual([e.text, e.value, e.secret], ['Code, 7 characters', '', true], mask);
    q.window.getComputedStyle = plain;                                    // shown in plain by the page itself
    q.A._dirty = true;
    assert.ok(!q.A.scrape(q.window.__gel).includes('hunter2'), 'once protected, protected');
  }
});

test('a password is never in what is read: its name and its length are', () => {
  for (const html of [
    `<label ${V} for="p">Password</label><input id="p" type="password" value="hunter2" ${V}>`,
    `<div ${V}>Password</div><div class="textbox" ${V}><input type="password" value="hunter2" ${V}></div>`,
    `<div ${V}>Password</div><input type="text" autocomplete="current-password" value="hunter2" ${V}>`,
  ]) {
    const p = made(`<div ${V}>${html}</div>`), whole = () => { p.A._dirty = true; return p.A.scrape(p.window.__gel); };
    const e = p.read().find(x => x.controlType === 'text');
    assert.equal(e.text, 'Password, 7 characters', html);
    assert.equal(e.secret, true);
    assert.equal(e.value, '');
    assert.ok(!whole().includes('hunter2'));
    assert.equal(p.A.setValue(e.idx, 'letmein!!', p.window.__gel), true);
    assert.equal(p.document.querySelector('input').value, 'letmein!!');
    assert.ok(!whole().includes('letmein'));
    const after = p.read().find(x => x.controlType === 'text');
    assert.equal(after.text, 'Password, 9 characters');
    assert.equal(after.key, e.key, 'the box is not rebuilt as its length changes');
    p.document.querySelector('input').type = 'text';                    // the page's own "show password"
    assert.ok(!whole().includes('letmein'), 'once protected, protected');
  }
});

test('AtmosphereMod: Less and More step once and are let go', () => {
  for (const hook of [false, true]) {              // seen by getEventListeners, or by the reader's own hook
    const p = open('addon-atmosphere-haze', { hook });
    const s = valueRow(p, 'Haze strength', STRENGTH);
    const gel = p.window.__gel, ups = [];
    if (!hook) {                                    // the debugger's answer for the document itself
      const add = p.document.addEventListener.bind(p.document), rem = p.document.removeEventListener.bind(p.document);
      p.document.addEventListener = (t, f) => { if (t === 'mouseup') ups.push(f); add(t, f); };
      p.document.removeEventListener = (t, f) => { if (t === 'mouseup') ups.splice(ups.indexOf(f), 1); rem(t, f); };
      p.window.__gel = el => el === p.document ? { mouseup: ups.slice() } : el.getAttribute ? gel(el) : {};
    } else {
      p.window.__gel = el => el.getAttribute ? gel(el) : {};
    }
    assert.equal(p.press('Haze strength: More (100 %)'), true);
    assert.equal(s.value, 105);
    assert.equal(s.held, 0, 'left pressed, it would run to the end of its range');
    has(lines(p.read()), 'button|Haze strength: More (105 %)');
    assert.equal(p.press('Haze strength: Less (105 %)'), true);
    assert.equal(s.value, 100);
    assert.equal(s.held, 0);
  }
});

test('a held button whose row the page redraws as it goes down is let go too', () => {
  for (const hook of [false, true]) {
    const p = made(`<div id="r" ${V}></div>`, { hook }), d = p.document, r = d.getElementById('r'), ups = [];
    if (!hook) p.window.__gel = el => el === d ? { mouseup: ups.slice() } : el.nodeName === 'DIV' && el.textContent === 'More' && el !== r ? { mousedown: [1] } : {};
    let held = 0;
    const more = () => {
      const b = d.createElement('div');
      b.textContent = 'More';
      b.setAttribute('data-vis', '1');
      b.addEventListener('mousedown', () => {
        held++;
        const stop = () => { held--; ups.pop(); d.removeEventListener('mouseup', stop); };
        ups.push(stop);
        d.addEventListener('mouseup', stop);
        r.innerHTML = '';
        r.appendChild(more());
      });
      return b;
    };
    r.appendChild(more());
    assert.equal(p.press('More'), true);
    assert.equal(held, 0, 'hook ' + hook);
  }
});

test('a lone mousedown listener that holds nothing still gets the mousedown alone', () => {
  const p = load('atlas-route-string', { hook: true }), el = p.document.createElement('div'), seen = [];
  el.addEventListener('mousedown', () => seen.push('down'));
  p.document.addEventListener('mouseup', () => seen.push('up'));       // listening before the press
  p.document.body.appendChild(el);
  p.A.press(el);
  assert.deepEqual(seen, ['down']);
});

test('words drawn twice over each other are a slider only when they are a value', () => {
  const twice = t => lines(made(`<div ${V}><div data-ptr="1" ${V} data-rect="0,0,100,20"><span ${V} data-rect="0,0,100,20">${t}</span>` +
    `<span ${V} data-rect="0,0,50,20"><b ${V} data-rect="0,0,100,20">${t}</b></span></div></div>`).read()).join('\n');
  for (const t of ['Gate 12', 'A350', '2 jetways here', '12 Left']) assert.doesNotMatch(twice(t), /slider/, t);
  for (const t of ['100 %', '\u00d74.0', '1.5 km', '-5', '0.05', '12 kts']) assert.match(twice(t), /\(slider\)=/, t);
});

test('UTL: a web page\'s own tick box and list', () => {
  const p = open('addon-utl'), els = p.read(), l = lines(els);
  has(l, '/checkbox|Taller profile=false', '/checkbox|Follow aircraft=false');
  assert.ok(!l.includes('static|Taller profile'), 'its label is read with it');
  const list = els.find(e => e.controlType === 'select');
  assert.equal(list.value, 'Now');
  let told = 0;
  p.A.find(list.idx).addEventListener('change', () => told++);
  assert.equal(p.A.setValue(list.idx, list.options[1]), true);
  assert.equal(p.A.find(list.idx).selectedIndex, 1);
  assert.equal(told, 1);
  assert.equal(p.A.setValue(list.idx, 'No such time'), false);
});

test('an open dialog is read first, its name as an alert, and the page it covers after it', () => {
  const els = open('addon-dialog').read(), l = lines(els), at = l.indexOf('alert|Choose a tone mapper');
  assert.equal(at, 1, l.slice(0, 5).join('\n'));
  assert.equal(els[at].live, 'assertive');
  assert.ok(l.indexOf('button|Natural eye (selected)') < l.indexOf('button|FS24 default'));
  assert.equal(l.filter(x => x === 'button|Custom curve').length, 1, 'read once');
  has(l, 'button|Eye simulation');
  const p = open('addon-dialog');
  assert.equal(p.press('FS24 default'), true);
  assert.equal(p.window.__presses.filter(x => x.startsWith('click:')).length, 1, 'one click');
  assert.equal(p.window.__presses.length, 1, 'and nothing else, though the page\'s box also listens to mousedown');
});

test('nothing that can be pressed or set is nameless', () => {
  for (const f of APPS) for (const e of open(f).read()) assert.ok(e.text && !/^[-+]$/.test(e.text) || !e.clickable && !e.controlType, f + ' ' + JSON.stringify(e));
});

// ---- the completeness review of 2026-12-24 ----

test('a set is answered: taken, taken with the value a slider landed on, or refused', () => {
  const p = open('addon-atmosphere-haze');
  valueRow(p, 'Haze strength', STRENGTH);
  const answer = (text, value) => p.A.answerSet(p.at(text).idx, value, p.window.__gel);
  assert.equal(answer('Haze strength (slider)', '+5'), 'set:105 %');
  assert.equal(answer('Haze strength (slider)', '500'), 'set:200 %', 'its end, never the 500 typed');
  assert.equal(answer('Haze strength (slider)', 'much'), 'refused');
  assert.equal(p.A.answerSet(99999, '1', p.window.__gel), 'refused');
  const q = made(`<label ${V}>Name <input type="text" ${V}></label><label ${V}>Volume <input type="range" min="0" max="10" ${V}></label>` +
    `<label ${V}><input type="radio" checked ${V}> Metric</label>`);
  const answerQ = (i, value) => q.A.answerSet(q.read()[i].idx, value, q.window.__gel);
  assert.equal(answerQ(0, 'x'), 'set');
  assert.equal(answerQ(1, '50'), 'set:10');
  assert.equal(answerQ(2, 'false'), 'refused', 'a radio is unset by picking another');
});

test('AtmosphereMod: a slider the METAR shows its own value in tells the value the pilot\'s drag reached', () => {
  const p = open('addon-atmosphere-haze');
  valueRow(p, 'Haze layer top', { min: 0.5, max: 6, step: 0.1, value: 1, metar: 1.5, format: x => x.toFixed(1) + ' km' });
  assert.equal(p.A.answerSet(p.at('Haze layer top (slider)').idx, '3.2', p.window.__gel), 'set:3.2 km');
});

test('a fold of the browser\'s own says whether it is open, and only an open one is read', () => {
  const p = made(`<details class="nf-card nf-preferences" ${V}><summary data-ptr="1" ${V}>Shortcuts &amp; preferences</summary>` +
    `<div ${V}><button ${V}>Pause all changes</button></div></details>`);
  assert.deepEqual(lines(p.read()), ['button|Shortcuts & preferences (collapsed)']);
  const before = p.at('Shortcuts & preferences (collapsed)');
  assert.equal(before.announceChange, true);
  p.document.querySelector('details').open = true;
  assert.deepEqual(lines(p.read()), ['button|Shortcuts & preferences (expanded)', 'button|Pause all changes']);
  assert.equal(p.at('Shortcuts & preferences (expanded)').key, before.key);
});

test('a pair of buttons around one slider or box say its value, on a key that leaves it out', () => {
  has(read('addon-atmosphere-haze'), 'button|Haze strength: Less (100 %)', 'button|Haze strength: More (100 %)', 'button|Haze colour: More (0.4 humid white)');
  const stepper = (names, box, out) => `<div class="nf-slider" ${V}><div ${V}><label for="e" ${V}>Exposure</label>${out ? `<output ${V}>${out}</output>` : ''}</div>` +
    `<div class="nf-stepper" ${V}><button aria-label="${names[0]}" ${V}>-</button>${box}<button aria-label="${names[1]}" ${V}>+</button></div></div>`;
  const p = made(stepper(['Decrease Exposure', 'Increase Exposure'], `<input id="e" type="range" aria-label="Exposure" min="-5" max="5" value="0" ${V}>`, '0.00 EV'));
  has(lines(p.read()), 'button|Decrease Exposure (0.00 EV)', 'button|Increase Exposure (0.00 EV)');
  const before = p.at('Increase Exposure (0.00 EV)');
  assert.equal(before.announceChange, true);
  p.document.querySelector('output').textContent = '0.10 EV';
  assert.equal(p.at('Increase Exposure (0.10 EV)').key, before.key);
  // Any other two buttons around a control are no pair.
  const other = made(stepper(['Play', 'Mute'], `<input id="e" type="range" aria-label="Exposure" value="0" ${V}>`));
  has(lines(other.read()), 'button|Play', 'button|Mute');
});

test('a bare minus and plus around a box with no name of its own say what the box is, and its value', () => {
  const p = made(`<div ${V}><span ${V}>Passengers</span><button ${V}>-</button><input type="number" value="12" ${V}><button ${V}>+</button></div>`);
  assert.deepEqual(lines(p.read()), ['button|Decrease Passengers (12)', '/text|Passengers=12', 'button|Increase Passengers (12)']);
  const key = p.at('Increase Passengers (12)').key;
  p.document.querySelector('input').value = '13';
  assert.equal(p.at('Increase Passengers (13)').key, key);
});

test('a switch drawn over a tick box that is not shown is that tick box', () => {
  const toggle = (attrs, label) => `<div class="row" ${V}><span ${V}>${label}</span><label class="switch" data-ptr="1" ${V}><input type="checkbox" ${attrs}><span class="slider round" ${V}></span></label></div>`;
  const p = made(toggle('checked', 'Beacon lights') + toggle('', 'Strobes') +
    `<div ${V}><input type="checkbox" id="u" disabled><label for="u" ${V}>Use metric</label></div>`);
  assert.deepEqual(lines(p.read()), ['/checkbox|Beacon lights=true', '/checkbox|Strobes=false', '/checkbox|Use metric=false [dim]']);
  assert.equal(p.set('Strobes', 'true'), true);
  assert.deepEqual(ticks(p), ['Beacon lights=true', 'Strobes=true', 'Use metric=false']);
});

test('a slider or number box a page draws itself is read with its value and set by its keys', () => {
  const p = made(`<div ${V}><span ${V}>Volume</span><div role="slider" aria-valuemin="0" aria-valuemax="100" aria-valuenow="40" tabindex="0" ${V}></div></div>` +
    `<div role="spinbutton" aria-label="Crew" aria-valuenow="2" ${V}>2</div><div role="slider" aria-label="Deaf" aria-valuenow="5" ${V}></div>`);
  const vol = p.document.querySelector('[role=slider]'), crew = p.document.querySelector('[role=spinbutton]');
  vol.addEventListener('keydown', e => vol.setAttribute('aria-valuenow', Math.max(0, Math.min(100, +vol.getAttribute('aria-valuenow') + ({ ArrowRight: 5, ArrowLeft: -5 }[e.key] || 0)))));
  crew.addEventListener('keydown', e => { const v = +crew.getAttribute('aria-valuenow') + ({ ArrowUp: 1, ArrowDown: -1 }[e.key] || 0); crew.setAttribute('aria-valuenow', v); crew.textContent = v; });
  assert.deepEqual(lines(p.read()), ['/text|Volume (slider)=40', '/text|Crew=2', '/text|Deaf (slider)=5']);
  const answer = (text, value) => p.A.answerSet(p.at(text).idx, value, p.window.__gel);
  assert.equal(answer('Volume (slider)', '62'), 'set:60', 'its nearest step');
  assert.equal(answer('Volume (slider)', '-10'), 'set:50');
  assert.equal(answer('Volume (slider)', '400'), 'set:100');
  assert.equal(answer('Crew', '4'), 'set:4');
  assert.equal(answer('Volume (slider)', '100'), 'set:100');
  assert.equal(answer('Volume (slider)', '120'), 'refused', 'at its end already');
  assert.equal(answer('Deaf (slider)', '9'), 'unsure', 'its keys do nothing, or the page follows later');
});

test('a slider whose page shows the step only later is not said to be unchanged', async () => {
  const p = made(`<div role="slider" aria-label="Fog" aria-valuemin="0" aria-valuemax="10" aria-valuenow="4" ${V}></div>`);
  const fog = p.document.querySelector('[role=slider]');
  let v = 4;
  fog.addEventListener('keydown', () => { v++; setTimeout(() => fog.setAttribute('aria-valuenow', v), 0); });
  assert.equal(p.A.answerSet(p.at('Fog (slider)').idx, '6', p.window.__gel), 'unsure');
  await new Promise(r => setTimeout(r, 20));
  assert.equal(p.at('Fog (slider)').value, '5');
});

test('a typed thousand is read as the slider writes it, and its own words back change nothing', () => {
  const p = open('addon-atmosphere-haze');
  const s = valueRow(p, 'Haze strength', { min: 950, max: 1050, step: 1, value: 1013, format: x => String(x).replace(/^(\d)(\d{3})$/, '$1,$2') + ' hPa' });
  const answer = value => p.A.answerSet(p.at('Haze strength (slider)').idx, value, p.window.__gel);
  assert.equal(answer('1,020'), 'set:1,020 hPa');
  assert.equal(answer('1,020 hPa'), 'set:1,020 hPa', 'Enter again on the box\'s own text');
  assert.equal(answer('980'), 'set:980 hPa');
  assert.equal(answer('1,013'), 'set:1,013 hPa', 'its read-out groups only from a thousand on');
  assert.equal(s.value, 1013);
  const q = made(`<div role="slider" aria-label="QNH" aria-valuemin="950" aria-valuemax="1050" aria-valuenow="1013" aria-valuetext="1,013 hPa" ${V}></div>`);
  const qnh = q.document.querySelector('[role=slider]');
  let keys = 0;
  qnh.addEventListener('keydown', e => {
    keys++;
    const v = +qnh.getAttribute('aria-valuenow') + (e.key === 'ArrowRight' ? 1 : -1);
    qnh.setAttribute('aria-valuenow', v);
    qnh.setAttribute('aria-valuetext', String(v).replace(/^(\d)(\d{3})$/, '$1,$2') + ' hPa');
  });
  const answerQ = value => q.A.answerSet(q.read()[0].idx, value, q.window.__gel);
  assert.equal(answerQ('1,013 hPa'), 'set:1,013 hPa');
  assert.equal(keys, 0);
  assert.equal(answerQ('1,016'), 'set:1,016 hPa');
  assert.equal(answerQ('998'), 'set:998 hPa');
  assert.equal(answerQ('1,001'), 'set:1,001 hPa');
});

test('a number box never takes ten for ten thousand, and says the value it holds', () => {
  const p = made(`<label ${V}>Fuel <input type="number" value="5" ${V}></label><label ${V}>Bags <input type="number" step="1" min="0" max="20000" value="5" ${V}></label>` +
    `<label ${V}>Feet <input type="number" min="1000" max="45000" value="2000" ${V}></label><label ${V}>Rate <input type="number" min="0" max="20" step="0.001" value="2" ${V}></label>`);
  const box = text => p.A.find(p.at(text).idx), answer = (text, value) => p.A.answerSet(p.at(text).idx, value, p.window.__gel);
  assert.equal(answer('Fuel', '10,000'), 'refused', 'ten, or ten thousand');
  assert.equal(box('Fuel').value, '5');
  assert.equal(answer('Fuel', '+10,000'), 'refused');
  assert.equal(answer('Fuel', '1,234,567'), 'set:1234567');
  assert.equal(answer('Fuel', '0,125'), 'set:0.125');
  assert.equal(answer('Fuel', '0,5'), 'set:0.5');
  assert.equal(answer('Bags (0 to 20000)', '10,000'), 'refused', 'both fit');
  assert.equal(answer('Bags (0 to 20000)', '10,500'), 'set:10500', 'its step takes no half');
  assert.equal(answer('Feet (1000 to 45000)', '10,000'), 'set:10000', 'its least is a thousand');
  assert.equal(answer('Rate (0 to 20)', '1,125'), 'set:1.125', 'its most is twenty');
  const os = made(`<div class="textbox" ${V}><input type="number" aria-label="Pilot" value="5" ${V}></div>`);
  assert.equal(os.A.answerSet(os.at('Pilot').idx, '900', os.window.__gel), 'set', 'the OS\'s own box limits its number a tick later');
});

test('a tick box the page puts back is not said to be taken', () => {
  const p = made(`<label ${V}><input type="checkbox" ${V}> Auto</label><label ${V}><input type="checkbox" ${V}> Beacon</label>`);
  const auto = p.document.querySelector('input');
  auto.addEventListener('change', () => { auto.checked = false; });
  const answer = text => p.A.answerSet(p.at(text).idx, 'true', p.window.__gel);
  assert.equal(answer('Auto'), 'unsure', 'the page may still tick it, once its server answers');
  assert.equal(answer('Beacon'), 'set');
});

test('a text a page lets the pilot edit in place is a text box', () => {
  const p = made(`<div ${V}><span ${V}>Remarks</span><div contenteditable="true" ${V}>none</div></div>`);
  let heard = 0;
  p.document.querySelector('[contenteditable]').addEventListener('input', () => heard++);
  assert.deepEqual(lines(p.read()), ['/text|Remarks=none']);
  assert.equal(p.set('Remarks', 'late'), true);
  assert.equal(heard, 1);
  assert.equal(p.at('Remarks').value, 'late');
});

test('grouped choices say their group, and a list that takes several is one tick box per choice', () => {
  const p = made(`<label ${V}>Runway <select ${V}><optgroup label="North"><option>09</option></optgroup><optgroup label="South"><option>09</option><option>27</option></optgroup></select></label>` +
    `<label ${V}>Layers <select multiple ${V}><option selected>Wind</option><option>Rain</option></select></label>`);
  const rwy = p.at('Runway');
  assert.deepEqual([rwy.value, rwy.options], ['North: 09', ['North: 09', 'South: 09', 'South: 27']]);
  assert.equal(p.set('Runway', 'South: 09'), true);
  assert.equal(p.at('Runway').value, 'South: 09');
  assert.deepEqual(ticks(p), ['Layers: Wind=true', 'Layers: Rain=false']);
  assert.equal(p.set('Layers: Rain', 'true'), true);
  assert.deepEqual(ticks(p), ['Layers: Wind=true', 'Layers: Rain=true']);
});

test('a message that comes up is an alert; the status lines a page opened with are lines that speak their change', () => {
  const p = made(`<div ${V}><p role="status" ${V}>Ready</p><button ${V}>Save</button></div>`);
  let status = p.at('Ready');
  assert.deepEqual([status.kind, status.live], ['static', 'polite']);
  const line = p.document.querySelector('p');
  line.textContent = 'Working';
  assert.equal(p.at('Working').key, status.key, 'the same line, so the change is spoken');
  const toast = p.document.createElement('div');
  toast.innerHTML = 'Preset saved';
  for (const [a, v] of [['role', 'status'], ['data-vis', '1']]) toast.setAttribute(a, v);
  line.parentNode.appendChild(toast);
  assert.equal(p.at('Preset saved').kind, 'alert');
  assert.equal(p.at('Preset saved').kind, 'alert', 'and stays the same alert while it shows');
  toast.remove();
  assert.ok(!p.read().some(e => e.text === 'Preset saved'));
  assert.equal(made(`<div role="alert" ${V}>No connection</div>`).read()[0].kind, 'alert');
});

test('a message gone before the next read is still said, once', async () => {
  const p = made(`<div ${V}><button ${V}>Save</button></div>`);
  p.read();
  const toast = p.document.createElement('div');
  toast.setAttribute('role', 'alert');
  toast.setAttribute('data-vis', '1');
  toast.textContent = 'Could not save';
  p.document.body.appendChild(toast);
  await new Promise(r => setTimeout(r, 5));
  toast.remove();
  await new Promise(r => setTimeout(r, 5));
  const said = p.read().filter(e => e.kind === 'alert');
  assert.deepEqual(said.map(e => e.text), ['Could not save']);
  assert.equal(p.read().filter(e => e.kind === 'alert')[0].key, said[0].key, 'the same one for the next reads');
  p.A._gone.forEach(g => { g.until = 0; });
  assert.ok(!p.read().some(e => e.kind === 'alert'));
});
