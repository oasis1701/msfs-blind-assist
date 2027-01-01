const { test } = require('node:test');
const assert = require('node:assert');
const fs = require('fs');
const path = require('path');
const { load } = require('./run');

// Review of PR 392: the agents number the items from 1 again on every full read, so the number a press carries can name another
// control by the time it lands (Back's number became START's on a question the tablet had just opened). The window therefore sends
// the item's key with each press and each set, and the agent presses only the item of that key on the page as it is now.
const agentOf = f => /^efb_/.test(f) ? 'efb' : /^fap_/.test(f) ? 'fap' : 'ois';
const fixtures = fs.readdirSync(path.join(__dirname, 'fixtures')).filter(f => /^(efb|fap|ois2)_.*\.html$/.test(f)).map(f => f.replace(/\.html$/, ''));
const read = A => JSON.parse(A.scrape()).elements || [];
const tick = () => new Promise(r => setTimeout(r, 0));

// The controls the page's clicks reached, by their words.
function clicks(window) {
  const hit = [];
  window.document.addEventListener('click', e => hit.push(e.target), true);
  return hit;
}

test('every item of the three devices that takes a press or a value carries a key, each its own', () => {
  let n = 0;
  for (const f of fixtures) {
    const seen = {}, A = load(f, { agent: agentOf(f) }).A;
    for (const e of read(A)) {
      if (!e.idx) continue;
      n++;
      assert.strictEqual(A._keys[e.idx], e.key, f + ': the agent holds another key for ' + e.key);
      assert.ok(e.key, f + ': no key on ' + e.text);
      assert.ok(!seen[e.key], f + ': two items share ' + e.key);
      seen[e.key] = true;
    }
  }
  assert.ok(n > 1000, 'the scan found the items: ' + n);
});

for (const fixture of ['efb_dashboard', 'ois2_menu_plan', 'fap_water']) {
  const agent = agentOf(fixture);

  test(agent + ': a press on an item the page no longer holds presses nothing, though its number names another', () => {
    const { window, A } = load(fixture, { agent });
    const b = read(A).filter(e => e.kind === 'button')[1];
    const hit = clicks(window);
    assert.strictEqual(A.clickElement(b.idx, 'button:gone'), 'stale');
    assert.strictEqual(hit.length, 0);
  });

  test(agent + ': a press on an item that moved to another number presses that item', () => {
    const { window, A } = load(fixture, { agent });
    const two = read(A).filter(e => e.kind === 'button' && !e.disabled);
    const wanted = A.find(two[1].idx);
    const hit = clicks(window);
    assert.strictEqual(A.clickElement(two[0].idx, two[1].key), 'ok');
    assert.ok(hit.length === 1 && hit[0] === wanted, 'another item was pressed');   // by reference: two tabs can look alike
  });

  test(agent + ': a press with its own number and key goes as pressed, and one with no key as before', () => {
    const { window, A } = load(fixture, { agent });
    const b = read(A).filter(e => e.kind === 'button' && !e.disabled)[1];
    const el = A.find(b.idx), hit = clicks(window);
    assert.strictEqual(A.clickElement(b.idx, b.key), 'ok');
    assert.strictEqual(A.clickElement(b.idx), 'ok');
    assert.ok(hit.length === 2 && hit[0] === el && hit[1] === el);
    assert.strictEqual(A.clickElement(9999), 'missing');
  });

  test(agent + ': the page changed since the last read is read again before the press', async () => {
    const { window, A } = load(fixture, { agent, gate: true });
    const b = read(A).filter(e => e.kind === 'button' && !e.disabled)[1];
    const el = A.find(b.idx), hit = clicks(window);
    await tick();
    el.remove();                 // the control is gone, and another may take its number
    await tick();
    assert.strictEqual(A.clickElement(b.idx, b.key), 'stale');
    assert.strictEqual(hit.length, 0);
    assert.ok(JSON.parse(A.scrape()).elements, 'the window is given the page as it is now');
  });

  test(agent + ': a set on an item the page no longer holds sets nothing', () => {
    const { window, A } = load(fixture, { agent });
    const b = read(A).filter(e => e.idx)[0];
    const hit = clicks(window);
    assert.strictEqual(A.setValue(b.idx, '1', false, 'field:gone'), 'stale');
    assert.strictEqual(hit.length, 0);
  });
}

test('efb: Back pressed as the tablet opens a question answers no question', async () => {
  const { window, A } = load('efb_dashboard', { agent: 'efb', gate: true });
  const old = read(A).filter(e => e.kind === 'button');
  await tick();
  const q = window.document.createElement('div');
  q.className = 'popup-overlay';
  q.innerHTML = '<h1>TURNAROUND</h1><button>CANCEL</button><button>START</button>';
  window.document.body.appendChild(q);
  await tick();
  const hit = clicks(window);
  // Pressed before the window read the question, and again after the agent numbered its two buttons 1 and 2.
  for (const b of old.slice(0, 2)) assert.strictEqual(A.clickElement(b.idx, b.key), 'stale');
  assert.deepStrictEqual(read(A).filter(e => e.idx).map(e => [e.idx, e.text]), [[1, 'CANCEL'], [2, 'START']]);
  for (const b of old.slice(0, 2)) assert.strictEqual(A.clickElement(b.idx, b.key), 'stale');
  assert.strictEqual(hit.length, 0);
});

test('ois: a button whose words changed in its place is not pressed for the old words', async () => {
  const { window, A } = load('ois2_menu_plan', { gate: true });
  const b = read(A).filter(e => e.kind === 'button' && e.key.indexOf(e.text) >= 0 && !e.disabled)[0];
  const el = A.find(b.idx);
  await tick();
  el.textContent = 'ANOTHER KEY';
  await tick();
  const hit = clicks(window);
  assert.strictEqual(A.clickElement(b.idx, b.key), 'stale');
  assert.strictEqual(hit.length, 0);
});

test('a typed value goes to its own box when the boxes were numbered again', () => {
  const f = fixtures.find(x => /^ois2_/.test(x) && read(load(x).A).filter(e => e.controlType === 'text' && !e.disabled && !e.secret).length > 1);
  const { A } = load(f);
  const boxes = read(A).filter(e => e.controlType === 'text' && !e.disabled && !e.secret);
  const first = A.find(boxes[0].idx), second = A.find(boxes[1].idx), was = first.value;
  assert.strictEqual(A.setValue(boxes[0].idx, '77', false, boxes[1].key), 'ok');
  assert.strictEqual(second.value, '77');
  assert.strictEqual(first.value, was);
});

test('efb: text typed into a secret box is refused as stale with no notice of the agent\'s own', () => {
  const { A } = load('efb_dashboard', { agent: 'efb' });
  const b = read(A).filter(e => e.idx)[0];
  assert.strictEqual(A.setValue(b.idx, 'MADEUP7', true, 'field:gone'), 'stale');
  assert.strictEqual(A.notices.length, 0);
});
