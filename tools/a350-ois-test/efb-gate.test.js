const { test } = require('node:test');
const assert = require('node:assert');
const fs = require('fs');
const path = require('path');
const { load } = require('./run');

// Plan v2-08 Task 9. The tablet agent's dirty gate, as the OIS agent's (gate.test.js): every poll shipped the whole page (250 KB
// on the OFP), so a scrape with nothing changed since the last full one answers {unchanged:true}. And the tablet's own on and
// off: div.power-off-overlay without the class
// `hidden` is a tablet switched off, a black cover over the whole page; a click on the cover switches it on.
const tick = () => new Promise(r => setTimeout(r, 0));
const tablet = (fixture, opts) => load(fixture, Object.assign({ agent: 'efb', gate: true }, opts || {}));
const cover = window => window.document.querySelector('.power-off-overlay');
const switchOff = window => { cover(window).classList.remove('hidden'); cover(window).removeAttribute('data-vis'); };
const switchOn = window => { cover(window).classList.add('hidden'); cover(window).setAttribute('data-vis', '0'); };

test('the tablet: an unchanged page is answered as unchanged, a changed one in full', async () => {
  const { window, A } = tablet('efb_dashboard');
  assert.ok(JSON.parse(A.scrape()).elements, 'the first scrape is full');
  await tick();
  assert.deepStrictEqual(JSON.parse(A.scrape()), { ok: true, unchanged: true }, 'its own stamping does not dirty the page');
  window.document.querySelector('.dashboard-button__label').textContent = 'CHANGED';
  await tick();
  const again = JSON.parse(A.scrape());
  assert.ok(again.elements, 'a change reads the page again');
  assert.ok(again.elements.some(e => e.text === 'CHANGED'));
});

test('the tablet: every tenth scrape is full whatever the observer saw', async () => {
  const { A } = tablet('efb_dashboard');
  const answers = [];
  for (let i = 0; i < A.FORCE_FULL_EVERY + 1; i++) { answers.push(JSON.parse(A.scrape()).unchanged === true); await tick(); }
  assert.strictEqual(A.FORCE_FULL_EVERY, 10);
  assert.strictEqual(answers.filter(u => !u).length, 2, 'the first and the tenth are full');
});

test('the tablet: a read that throws leaves the page dirty', async () => {
  const { A } = tablet('efb_dashboard');
  A.scrape();
  await tick();
  const collect = A.collectPage;
  A._dirty = true;
  A.collectPage = () => { throw new Error('torn read'); };
  assert.strictEqual(JSON.parse(A.scrape()).ok, false, 'the failed read says so');
  A.collectPage = collect;
  await tick();
  assert.ok(JSON.parse(A.scrape()).elements, 'and the page is read again at once');

  // A failure inside the page walk too.
  const shown = A.shownPage;
  A._dirty = true;
  A.shownPage = () => { throw new Error('torn read'); };
  assert.strictEqual(JSON.parse(A.scrape()).ok, false);
  A.shownPage = shown;
  await tick();
  assert.ok(JSON.parse(A.scrape()).elements);
});

test('the tablet: a press and a set make the next scrape full', async () => {
  const { A } = tablet('efb_settings_efb');
  const els = JSON.parse(A.scrape()).elements;
  await tick();
  assert.ok(JSON.parse(A.scrape()).unchanged, 'nothing changed yet');
  const button = els.find(e => e.kind === 'button' && e.idx > 0 && !e.disabled);
  A.clickElement(button.idx);
  assert.ok(JSON.parse(A.scrape()).elements, 'a press reads the page again');
  await tick();
  assert.ok(JSON.parse(A.scrape()).unchanged);
  const box = JSON.parse((A._dirty = true, A.scrape())).elements.find(e => e.controlType === 'text');
  await tick();
  assert.ok(JSON.parse(A.scrape()).unchanged);
  A.setValue(box.idx, '20');
  assert.ok(JSON.parse(A.scrape()).elements, 'a set reads the page again');
});

// A set is read back a moment later (A.settledNotices, time not DOM): every scrape is full while one awaits or a notice is held.
test('the tablet: while a set awaits its read-back every scrape is full', async () => {
  const { A } = tablet('efb_settings_efb');
  A.scrape();
  await tick();
  A.pending = [{ el: null, want: '', label: 'x', at: Date.now() }];
  assert.ok(JSON.parse(A.scrape()).elements);
  A.pending = [];
  A.notices = [{ text: 'x was not taken', key: 'x', until: Date.now() + 5000 }];
  await tick();
  assert.ok(JSON.parse(A.scrape()).elements);
});

test('the tablet: going off and coming back on are read at once, never unchanged', async () => {
  const { window, A } = tablet('efb_dashboard');
  A.scrape();
  await tick();
  assert.ok(JSON.parse(A.scrape()).unchanged);
  switchOff(window);
  await tick();
  assert.deepStrictEqual(JSON.parse(A.scrape()), { ok: true, off: true }, 'off at once');
  await tick();
  switchOn(window);
  await tick();
  const on = JSON.parse(A.scrape());
  assert.notStrictEqual(on.unchanged, true);
  assert.notStrictEqual(on.off, true);
  assert.ok(on.elements.length > 0, 'the page at once');
});

test('A_tablet_that_is_off_closes_the_gate: the agent on efb_power_off reports off and reads no element', () => {
  const { window, A } = tablet('efb_power_off');
  assert.deepStrictEqual(JSON.parse(A.scrape()), { ok: true, off: true });
  assert.strictEqual(window.document.querySelectorAll('[' + A.ATTR + ']').length, 0, 'nothing is stamped, so nothing is pressable');
  assert.strictEqual(A.isOff(), true);
});

test('a page whose cover carries the class hidden is not off', () => {
  for (const fixture of ['efb_dashboard', 'efb_settings_efb', 'efb_ofp_plan']) {
    const { window, A } = tablet(fixture);
    assert.ok(/power-off-overlay hidden/.test(cover(window).className), fixture + ' holds a hidden cover');
    assert.strictEqual(A.isOff(), false, fixture);
    const r = JSON.parse(A.scrape());
    assert.notStrictEqual(r.off, true, fixture);
    assert.ok(r.elements.length > 0, fixture);
  }
});

test('the press command clicks the cover', () => {
  const { window, A } = tablet('efb_power_off');
  const seen = [];
  ['mouseenter', 'mouseover', 'mousedown', 'mouseup', 'click'].forEach(n => cover(window).addEventListener(n, () => seen.push(n)));
  assert.strictEqual(A.powerOn(), 'ok');
  assert.deepStrictEqual(seen, ['mouseenter', 'mouseover', 'mousedown', 'mouseup', 'click'], 'the same press as every press');
  assert.strictEqual(A._dirty, true, 'and the next scrape reads the page again');

  // A tablet that is on is not pressed: a click on a hidden cover would land on whatever lies under it.
  const on = tablet('efb_dashboard');
  let clicked = 0;
  cover(on.window).addEventListener('click', () => clicked++);
  assert.strictEqual(on.A.powerOn(), 'not off');
  assert.strictEqual(clicked, 0);
});

test('a press or a set that reaches a tablet gone off is dropped', () => {
  const { window, A } = tablet('efb_settings_efb');
  const els = JSON.parse(A.scrape()).elements;
  const button = els.find(e => e.kind === 'button' && e.idx > 0 && !e.disabled);
  const box = els.find(e => e.controlType === 'text');
  const target = window.document.querySelector('[' + A.ATTR + '="' + button.idx + '"]');
  let clicked = 0;
  target.addEventListener('click', () => clicked++);
  switchOff(window);
  assert.strictEqual(A.clickElement(button.idx), 'off');
  assert.strictEqual(clicked, 0);
  const field = window.document.querySelector('[' + A.ATTR + '="' + box.idx + '"]');
  const before = field.value;
  assert.strictEqual(A.setValue(box.idx, '42'), 'off');
  assert.strictEqual(field.value, before);
});

test('the tablet agent writes nothing to the console', () => {
  const src = fs.readFileSync(path.join(__dirname, '..', '..', 'MSFSBlindAssist', 'Resources', 'coherent-a350-efb-agent.js'), 'utf8');
  assert.doesNotMatch(src, /console\./, 'a typed value (a 3rd Party account) must never reach a log');
});
