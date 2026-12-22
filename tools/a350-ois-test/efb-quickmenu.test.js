const { test } = require('node:test');
const assert = require('node:assert');
const { load } = require('./run');

// Plan v2-08 Task 7 (D4): the quick menu's panel states, Turnaround and Adjust EFB Mount. A press is sent as pressed, however much it
// changes the flight; the tablet's own question (Confirm Panel State, Turnaround Start) or pop-up then reads first and alone with
// its own buttons in its own order, and nothing of the page behind it is read or pressable. The app adds no question of its own.
const open = (fixture, before) => {
  const { A, window } = load(fixture, { agent: 'efb', before });
  const scrape = () => JSON.parse(A.scrape()).elements;
  return { A, window, scrape, els: scrape() };
};
const stamped = (window, el) => window.document.querySelector('[data-a350-efb-idx="' + el.idx + '"]');
const PRESS = ['mouseenter', 'mouseover', 'mousedown', 'mouseup', 'click'];

test('a quick menu panel state is pressed at once, with no question of the app\'s', () => {
  for (const name of ['Cold and Dark', 'Ready for Takeoff', 'On APU', 'On GPU', 'Turnaround']) {
    const { A, window, els } = open('efb_dashboard_quickmenu');
    const b = els.find(e => e.key === 'qm:' + name);
    const seen = [];
    PRESS.forEach(n => stamped(window, b).addEventListener(n, () => seen.push(n)));
    assert.strictEqual(A.clickElement(b.idx), 'ok', name);
    assert.deepStrictEqual(seen, PRESS, name);
  }
});

const QUESTIONS = [
  ['efb_quickmenu_onapu_question', "Confirm Panel State 'On APU'", ['Cancel', 'Confirm']],
  ['efb_quickmenu_panelstate_question', "Confirm Panel State 'Cold and Dark'", ['Cancel', 'Confirm']],
  ['efb_quickmenu_turnaround_question', 'Turnaround Start: Are you sure you want to start the turnaround? This will clear all flight related data. Options are not affected.', ['CANCEL', 'START']],
  ['efb_mount_adjust_open', 'Use the cursor within the area to adjust:', ['Reset', 'Done']]
];

test('the tablet\'s question reads first and alone, with its own buttons in its own order', () => {
  for (const [fixture, text, buttons] of QUESTIONS) {
    const { window, els } = open(fixture);
    assert.deepStrictEqual(els.map(e => [e.kind, e.text]), [['alert', text]].concat(buttons.map(b => ['button', b])), fixture);
    assert.ok(!els.some(e => e.kind === 'heading'), fixture + ': the page behind is named');
    // Nothing behind it is pressable: every stamped element is inside the question.
    for (const s of window.document.querySelectorAll('[data-a350-efb-idx]'))
      assert.ok(s.closest('.popup, .popup-overlay, .efb-position-adjusment-popup'), fixture + ': ' + s.outerHTML.slice(0, 60));
  }
});

test('the question\'s answer is the tablet\'s own button, pressed once', () => {
  for (const [fixture, , buttons] of QUESTIONS) {
    const { A, window, els } = open(fixture);
    const yes = els.find(e => e.text === buttons[1]);
    let clicks = 0;
    stamped(window, yes).addEventListener('click', () => { clicks++; });
    assert.strictEqual(A.clickElement(yes.idx), 'ok', fixture);
    assert.strictEqual(clicks, 1, fixture);
  }
});
