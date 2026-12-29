const { test } = require('node:test');
const assert = require('node:assert');
const { load } = require('./run');

// Review 2026-10-29 (I6) [A350-12]: while the OIS's STREAMER MODE is on, the IDs and keys the OIS holds are kept secret (a streaming
// pilot's audience hears the screen reader), and a password field always is. A secret field is named by its label and how long it is
// (without the word "hidden": the window shows it as a password box, which the screen reader calls protected; owner check 54,
// 2026-12-20), never by what it holds, and still takes a value.
//
// The 2.0.0 OIS has no credential field and no STREAMER MODE choice in any capture (its Options page holds neither; the account boxes
// moved to the EFB tablet), so the 1.2.8 3RD PARTY page tests are gone and the mechanism is pinned with hand-made rows in the 2.0.0
// field markup: a .selectable-row with an input.input-field__input, and a STREAMER MODE choice in the Options page's own markup
// (.ois-options__field, .multi-options). The values are dummies.
const row = (window, label, type, value) => {
  const r = window.document.createElement('div');
  r.className = 'selectable-row';
  r.innerHTML = '<span class="selectable-row__label">' + label + '</span><span class="selectable-row__value"><div class="input-field">'
    + '<input class="input-field__input" type="' + type + '" value="' + value + '"></div></span>';
  window.document.querySelector('.ois-options__fields').appendChild(r);
};
const streamer = (window, on) => {
  const f = window.document.createElement('div');
  f.className = 'ois-options__field';
  f.innerHTML = '<div class="ois-options__label">STREAMER MODE</div><div class="multi-options btn-group">'
    + '<div class="multi-options__opt"><input class="multi-options__opt-input btn-check" type="radio" name="sm"' + (on ? '' : ' checked') + '><label class="multi-options__opt-label' + (on ? '' : ' active') + '">OFF</label></div>'
    + '<div class="multi-options__opt"><input class="multi-options__opt-input btn-check" type="radio" name="sm"' + (on ? ' checked' : '') + '><label class="multi-options__opt-label' + (on ? ' active' : '') + '">ON</label></div></div>';
  window.document.querySelector('.ois-options__fields').appendChild(f);
};
const IDS = [['SIMBRIEF USER ID', 'u123456'], ['SAYINTENTIONS API KEY', 'k-9f8e7d6c'], ['HOPPIE LOGON', 'abcd']];
const withIds = (on, extra) => w => { IDS.forEach(([l, v]) => row(w, l, 'text', v)); row(w, 'WIND', 'text', '230/10'); if (extra) extra(w); streamer(w, on); };
const inputOf = (window, A, e) => window.document.querySelector('[' + A.ATTR + '="' + e.idx + '"]');
const hidden = (name, value) => name + ', ' + (!value ? 'empty' : value.length === 1 ? '1 character' : value.length + ' characters');
const read = A => JSON.parse(A.scrape()).elements;

test('with STREAMER MODE off the IDs read as fields', () => {
  const els = read(load('ois2_options', { before: withIds(false) }).A);
  for (const [id] of IDS) {
    const f = els.find(e => e.key === 'field:' + id);
    assert.ok(f, id);
    assert.equal(f.text, id);
    assert.ok(!f.secret, id + ' kept secret');
  }
});

test('with STREAMER MODE on each ID is hidden, its length said', () => {
  const { window, A } = load('ois2_options', { before: withIds(true) });
  const els = read(A);
  assert.equal(els.find(e => e.key === 'field:SIMBRIEF USER ID').text, 'SIMBRIEF USER ID, 7 characters');
  for (const [id, value] of IDS) {
    const f = els.find(e => e.key === 'field:' + id);
    assert.equal(f.secret, true, id);
    assert.equal(f.text, hidden(id, value));
    assert.equal(inputOf(window, A, f).value, value, 'the box itself is untouched');
  }
  assert.deepEqual(els.filter(e => e.secret).map(e => e.key), IDS.map(([id]) => 'field:' + id), 'nothing else is kept secret');
  for (const [, value] of IDS) assert.ok(!JSON.stringify(els.map(e => [e.text, e.key])).includes(value), 'no name or key holds ' + value);
});

test('a password field is hidden, with STREAMER MODE on or off', () => {
  for (const on of [false, true]) {
    const { A } = load('ois2_options', { before: w => { row(w, 'HOPPIE', 'password', 'hunter22'); streamer(w, on); } });
    const f = read(A).find(e => e.key === 'field:HOPPIE');
    assert.ok(f, 'the field is still read');
    assert.equal(f.secret, true);
    assert.equal(f.text, hidden('HOPPIE', 'hunter22'));
  }
});

test('a password field on a performance page is hidden too', () => {
  const { A } = load('ois2_toperf_empty', { before: w => {
    const r = w.document.createElement('div');
    r.className = 'selectable-row';
    r.innerHTML = '<span class="selectable-row__label">PASSWORD</span><span class="selectable-row__value"><div class="input-field"><input class="input-field__input" type="password" value=""></div></span>';
    w.document.querySelector('.perf-page:not(.page--hide) .perf-inputs').appendChild(r);
  } });
  const p = read(A).find(e => e.secret);
  assert.ok(p, 'the password field is read');
  assert.equal(p.text, 'PASSWORD, empty');
});

// Completion of final review 3, M1: a set the window flags secret (typed into a secret box) whose index names a plain field at arrival is
// refused, nothing typed; on a secret field it is typed as any set. Values are made up.
test('a secret set arriving on a plain field is refused, on a secret one typed', () => {
  const { window, A } = load('ois2_options', { before: withIds(true) });
  const els = read(A);
  const wind = els.find(e => e.key === 'field:WIND'), hoppie = els.find(e => e.key === 'field:HOPPIE LOGON');
  let typed = 0;
  inputOf(window, A, wind).addEventListener('input', () => { typed++; });
  assert.equal(A.setValue(wind.idx, 'MADEUP9', true), 'not a secret box');
  assert.equal(inputOf(window, A, wind).value, '230/10');
  assert.equal(typed, 0);
  assert.equal(A.setValue(hoppie.idx, 'MADEUP9', true), 'ok');
  assert.equal(inputOf(window, A, hoppie).value, 'MADEUP9');
  // A set without the flag reads as before.
  assert.equal(A.setValue(wind.idx, '240/12'), 'ok');
});

test('a hidden ID still takes a value, typed key by key', () => {
  const { window, A } = load('ois2_options', { before: withIds(true) });
  const f = read(A).find(e => e.key === 'field:HOPPIE LOGON');
  assert.equal(A.setValue(f.idx, 'ABCD'), 'ok');
  assert.equal(inputOf(window, A, f).value, 'ABCD');
});
