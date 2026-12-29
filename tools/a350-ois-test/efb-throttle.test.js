const { test } = require('node:test');
const assert = require('node:assert');
const { load } = require('./run');

// Plan v2-08 Task 7: Throttle Calibration (page-throttle-calibration): Throttle Actions (its instruction and its SET buttons),
// Throttle Options (switches, the axis count, the deadzone slider), then each throttle axis: its position with its label, and the
// detents the tablet draws on it. Options the tablet hides (the reverse positions, the per-detent deadzones) are not read.
const shape = e => (e.kind === 'heading' ? 'h' + e.level : (e.controlType || (e.kind === 'static' ? 'line' : e.kind)));
const open = (fixture, before) => {
  const { A, window } = load(fixture, { agent: 'efb', before });
  const scrape = () => JSON.parse(A.scrape()).elements;
  return { A, window, scrape, els: scrape() };
};
const row = e => [shape(e), e.text].concat(e.controlType === 'select' ? [e.value, e.options.join('/')] : e.controlType === 'range' ? [e.value] : []);
const byKey = (els, key) => els.find(e => e.key === key);
const shownAll = e => [e].concat([].slice.call(e.querySelectorAll('*'))).forEach(x => x.removeAttribute('data-vis'));

test('Throttle Calibration reads its actions, its options and each axis', () => {
  assert.deepStrictEqual(open('efb_throttle').els.map(row), [
    ['h1', 'Throttle Calibration'], ['button', 'Back'], ['button', 'Notifications'], ['button', 'Quick menu'],
    ['h2', 'Throttle Actions'], ['line', 'Move throttles to the desired position, then select an action.'],
    ['button', 'SET TOGA POSITION'], ['button', 'SET FLEX/MCT POSITION'], ['button', 'SET CLB POSITION'], ['button', 'SET IDLE POSITION'],
    ['button', 'RESET CALIBRATION'],
    ['h2', 'Throttle Options'], ['button', 'Use Global Deadzone, on'], ['button', 'Reversers On Axis, off'],
    ['select', 'Input Axis Count', '1 AXIS', '1 AXIS/2 AXIS'], ['range', 'Global Deadzone 2.5%', '2.5'],
    ['line', 'ENG 1: 50%'], ['line', 'IDLE, CLMB, FLEX, TOGA'],
    ['line', 'ENG 2: 50%'], ['line', 'IDLE, CLMB, FLEX, TOGA']
  ]);
});

test('an axis follows the lever, and the reverse detents read once the tablet draws them', () => {
  const { els } = open('efb_throttle', w => {
    const ax = w.document.querySelector('.throttle-axis--1');
    ax.querySelector('.throttle-axis__heading strong').textContent = '73%';
    ax.querySelectorAll('.throttle-axis__detent.hidden').forEach(d => { d.classList.remove('hidden'); shownAll(d); });
  });
  assert.strictEqual(byKey(els, 'throttle:axis:ENG 1').text, 'ENG 1: 73%');
  assert.strictEqual(byKey(els, 'throttle:detents:ENG 1').text, 'MAX-R, IDLE-R, IDLE, CLMB, FLEX, TOGA');
  assert.strictEqual(byKey(els, 'throttle:detents:ENG 2').text, 'IDLE, CLMB, FLEX, TOGA');
});

test('the per-detent deadzones read once the tablet shows them, and the hidden reverse actions never', () => {
  const plain = open('efb_throttle').els.map(e => e.text).join('|');
  assert.ok(!/REV POSITION|Select Detent Deadzone|TOGA Deadzone/.test(plain));
  const { els } = open('efb_throttle', w => {
    const box = w.document.querySelector('.throttle-detent-deadzones');
    box.classList.remove('hidden');
    shownAll(box);
    box.querySelectorAll('.throttle-option.hidden').forEach((o, i) => { if (i === 0) o.classList.remove('hidden'); });
    box.querySelectorAll('.multi-options__opt.hidden').forEach(o => o.setAttribute('data-vis', '0'));
  });
  const detent = byKey(els, 'choice:Select Detent Deadzone');
  assert.deepStrictEqual([detent.value, detent.options], ['TOGA', ['TOGA', 'FLEX', 'CLB', 'IDLE']]);
  assert.strictEqual(byKey(els, 'slider:TOGA Deadzone').text, 'TOGA Deadzone 2.5%');
  assert.ok(!els.some(e => /FLEX\/MCT Deadzone/.test(e.text)));
});

test('the calibration question reads only the message the tablet shows', () => {
  const { els } = open('efb_throttle', w => {
    const q = w.document.querySelector('.popup-throttle-calibration');
    q.classList.remove('hidden');
    shownAll(q);
    q.querySelectorAll('.hidden').forEach(h => h.setAttribute('data-vis', '0'));
  });
  assert.deepStrictEqual(els.map(e => [e.kind, e.text]), [
    ['alert', 'Throttle Calibration: Please restart the simulator to apply the updated throttle calibration.'], ['button', 'Dismiss']]);
});
