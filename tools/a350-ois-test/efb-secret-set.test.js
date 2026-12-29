const { test } = require('node:test');
const assert = require('node:assert');
const { load, streamerMode } = require('./run');

// Final review 3, I2 with M1 and M3 (plan v2-10 fix wave B): one rule for a secret box. The window decides whether a typed value is
// secret when it is typed, from the box it was typed into, and sends that with the set (setValue's third argument); the agent then
// never quotes it in a "was not set to" notice, whatever box the index names when the set arrives (it names the field, and at most the
// length). A credential is never emptied by accident: an empty set into a secret box types nothing and the box keeps its value.
// Values are made up.
const TYPED = 'MADEUP-7Q4Z';
const open = (fixture, before) => {
  const { A, window } = load(fixture, { agent: 'efb', before });
  const scrape = () => JSON.parse(A.scrape()).elements;
  return { A, window, scrape, els: scrape() };
};
const byKey = (els, key) => els.find(e => e.key === key);
const stamped = (window, el) => window.document.querySelector('[data-a350-efb-idx="' + el.idx + '"]');

// Completion of M1: a set flagged secret whose index names, at arrival, anything but a secret box (the page was re-stamped between the
// window's render and the set) is refused: nothing is typed, no switch turned, no slider moved, no choice picked, and the notice names
// no value and no box.
const REFUSED = 'The page changed, nothing was typed.';
const noticeOf = (o) => o.scrape().filter(e => e.kind === 'alert').map(e => e.text);
const counting = (el) => { let n = 0; ['input', 'change', 'click', 'mousedown', 'keydown'].forEach(t => el.addEventListener(t, () => { n++; }, true)); return () => n; };

test('a secret set arriving on a plain box is refused: nothing typed, the notice names no value', () => {
  const o = open('efb_settings_efb');
  const box = byKey(o.els, 'field:Autosave Interval [m]');
  const input = stamped(o.window, box), before = input.value, events = counting(input);
  assert.strictEqual(o.A.setValue(box.idx, TYPED, true), 'not a secret box');
  assert.strictEqual(input.value, before);
  assert.strictEqual(events(), 0, 'nothing was typed into the box');
  const json = o.A.scrape();
  assert.ok(json.indexOf(TYPED) < 0, 'the typed secret is in the scrape');
  assert.deepStrictEqual(JSON.parse(json).elements.filter(e => e.kind === 'alert').map(e => e.text), [REFUSED]);
});

test('a secret set arriving on a switch, a slider or a choice is refused: nothing turned', () => {
  const sw = open('efb_settings_simulation');
  const perf = byKey(sw.els, 'switch:Performance Mode');
  const swEl = stamped(sw.window, perf), swEvents = counting(swEl);
  assert.strictEqual(sw.A.setValue(perf.idx, 'on', true), 'not a secret box');
  assert.strictEqual(swEvents(), 0, 'the switch was pressed');
  assert.deepStrictEqual(noticeOf(sw), [REFUSED]);
  const q = open('efb_dashboard_quickmenu');
  const b = byKey(q.els, 'slider:Brightness');
  const slider = stamped(q.window, b), value = slider.value;
  assert.strictEqual(q.A.setValue(b.idx, '60', true), 'not a secret box');
  assert.strictEqual(slider.value, value);
  const f = open('efb_failures_start');
  const gps = byKey(f.els, 'choice:GPS Jamming');
  const gEvents = counting(stamped(f.window, gps));
  assert.strictEqual(f.A.setValue(gps.idx, 'Instant', true), 'not a secret box');
  assert.strictEqual(gEvents(), 0);
});

// An account box is a secret set's box whatever the tablet's Streamer Mode says: protected (on) or read in plain (off, as the saved
// page holds it), text typed into it travels flagged and no notice of it quotes the text ([A350-12]).
test('a secret set arriving on a secret box is typed, and a refusal there quotes no value', () => {
  for (const streamer of [false, true]) {
    const o = open('efb_settings_3rdparty', w => streamerMode(w, streamer));
    o.A.SET_WAIT_MS = 0;
    const sb = byKey(o.els, 'field:SimBrief User ID');
    stamped(o.window, sb).addEventListener('change', e => { e.target.value = ''; });   // the tablet keeps nothing
    assert.strictEqual(o.A.setValue(sb.idx, TYPED, true), 'ok');
    const json = o.A.scrape();
    assert.ok(json.indexOf(TYPED) < 0);
    assert.ok(json.indexOf('SimBrief User ID was not taken') >= 0);
  }
});

test('a set without the flag reads as before', () => {
  const { A, window, els } = open('efb_settings_efb');
  A.SET_WAIT_MS = 0;
  const box = byKey(els, 'field:Autosave Interval [m]');
  stamped(window, box).addEventListener('change', e => { e.target.value = '60'; });
  A.setValue(box.idx, '20');
  assert.strictEqual(A.scrape().indexOf('Autosave Interval [m] was not set to 20: the tablet shows 60') >= 0, true);
});

test('an empty set into a protected box types nothing: the stored credential stays', () => {
  // Protected: the tablet's Streamer Mode on (the window shows nothing of the box, so an empty set can only be an accident).
  const { A, window, els } = open('efb_settings_3rdparty', w => streamerMode(w, true));
  const sb = byKey(els, 'field:SimBrief User ID');
  const input = stamped(window, sb);
  input.value = TYPED;   // the credential the tablet holds
  let typed = 0;
  input.addEventListener('input', () => { typed++; });
  assert.strictEqual(A.setValue(sb.idx, ''), 'secret not emptied');
  assert.strictEqual(A.setValue(sb.idx, '', true), 'secret not emptied');
  assert.strictEqual(input.value, TYPED);
  assert.strictEqual(typed, 0, 'nothing was typed into the box');
  // Read in plain (Streamer Mode off): the window shows the value, so the pilot clears it on purpose, as a sighted pilot clears the
  // tablet's own box; flagged or not, the notice (none here) would name no value.
  for (const flagged of [false, true]) {
    const off = open('efb_settings_3rdparty', w => { w.document.querySelector('.settings-section__third-party input.input-field__input').value = TYPED; });
    off.A.SET_WAIT_MS = 0;
    const box = byKey(off.els, 'field:SimBrief User ID');
    assert.strictEqual(flagged ? off.A.setValue(box.idx, '', true) : off.A.setValue(box.idx, ''), 'ok');
    assert.strictEqual(stamped(off.window, box).value, '');
    assert.ok(off.A.scrape().indexOf(TYPED) < 0);
  }
  // Streamer Mode turned on between the window's render and the set: the box is protected when the set arrives, and nothing is emptied.
  const late = open('efb_settings_3rdparty', w => { w.document.querySelector('.settings-section__third-party input.input-field__input').value = TYPED; });
  const lateBox = byKey(late.els, 'field:SimBrief User ID');
  streamerMode(late.window, true);
  assert.strictEqual(late.A.setValue(lateBox.idx, '', true), 'secret not emptied');
  assert.strictEqual(stamped(late.window, lateBox).value, TYPED);
  // A plain box still takes an empty set (the pilot clears a number to type it again).
  const plain = open('efb_settings_efb');
  const box = byKey(plain.els, 'field:Autosave Interval [m]');
  assert.strictEqual(plain.A.setValue(box.idx, ''), 'ok');
  assert.strictEqual(stamped(plain.window, box).value, '');
});
