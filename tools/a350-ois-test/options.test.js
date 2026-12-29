'use strict';
// The Options page of the 2.0.0 OIS, "OIS Settings" (plan v2-07 Task 6): four choices (a label and a group of radios, each with its
// own label) and the version line. It has no sign-in, no aircraft or equipment options any more (those are on the EFB tablet).
// Fixture: fixtures/ois2_options.html, captured live 2026-12-19.
const { test } = require('node:test');
const assert = require('node:assert');
const { load } = require('./run');

const read = (f, opts) => { const r = load(f, opts); const j = JSON.parse(r.A.scrape()); return { ...r, els: j.elements, page: j.page }; };
const byKey = (els, key) => els.find(e => e.key === key);

const CHOICES = [['EFB BOOT TIME', ['REAL', 'FAST', 'INSTANT'], 'INSTANT'], ['OIS CURSOR DISPLAY', ['YES', 'NO'], 'YES'],
  ['COMPANY MESSAGE ALERT SOUND', ['NO', 'YES'], 'YES'], ['SYNC CHART CLIPS AND AIRPORTS', ['NO', 'YES'], null]];

test('OIS Settings reads its title, its four choices and the version line', () => {
  const { page, els } = read('ois2_options');
  assert.equal(page, 'Options');
  const title = els.find(e => e.kind === 'heading' && e.text === 'OIS Settings');
  assert.equal(title.level, 2);
  assert.equal(els.filter(e => /OIS Settings/.test(e.text || '')).length, 1, 'the title is read once, not also as the tab');
  const sels = els.filter(e => e.controlType === 'select');
  assert.deepEqual(sels.map(e => e.text), CHOICES.map(c => c[0]));
  for (const [label, options, value] of CHOICES) {
    const s = byKey(els, 'field:' + label);
    assert.deepEqual(s.options, options, label);
    if (value) assert.equal(s.value, value, label);
    assert.ok(options.includes(s.value), label + ' reads the picked option: ' + s.value);
    assert.ok(s.clickable, label);
    assert.equal(s.commit, undefined, label + ': applied as the pilot arrows through it, no Enter asked for');
  }
  const last = els[els.length - 1];
  assert.deepEqual([last.kind, last.text], ['static', 'Current Version: 2.0.0'], 'the version line is read last');
  assert.ok(!els.some(e => e.kind === 'static' && /^(YES|NO|REAL|FAST|INSTANT)$/.test(e.text)), 'no option is also loose text');
});

test('a choice takes a pick by pressing its label', () => {
  const { A, window, els } = read('ois2_options');
  const boot = byKey(els, 'field:EFB BOOT TIME');
  assert.equal(A.setValue(boot.idx, 'fast'), 'ok');
  const radios = [...window.document.querySelectorAll('.ois-options__field')[0].querySelectorAll('input[type=radio]')];
  assert.deepEqual(radios.map(r => r.checked), [false, true, false], 'FAST is now the picked one');
  assert.equal(A.setValue(boot.idx, 'SLOW'), 'no option SLOW');
  const again = JSON.parse(A.scrape()).elements;
  assert.equal(byKey(again, 'field:EFB BOOT TIME').value, 'FAST');
});

test('no field of the page is a secret, and none is hidden by the masking', () => {
  const { els } = read('ois2_options');
  assert.ok(els.every(e => !e.secret));
  assert.ok(!els.some(e => /hidden, /.test(e.text || '')));
});
