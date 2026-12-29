'use strict';
// The OIS's pop-ups on 2.0.0 (plan v2-07 Task 6): the information pop-up and the question of the turnaround. The agent asks nothing of
// its own (D4); what the OIS shows it reads as a pop-up, in the OIS's words, with the OIS's own buttons. Fixtures: fixtures/ois2_*.html.
const { test } = require('node:test');
const assert = require('node:assert');
const fs = require('fs');
const path = require('path');
const { scrape, load } = require('./run');

test("the information pop-up says what it says and asks nothing", () => {
  const els = scrape('ois2_fltopssts_importing');
  assert.equal(els.length, 1);
  assert.equal(els[0].text, 'INFORMATION: Importing from Simbrief', 'its title and its text, with one colon');
  assert.ok(!els.some(e => e.kind === 'button' && /^(Close|Confirm)$/.test(e.text)), 'its Close and Confirm are hidden, so not offered');
  const comp = scrape('ois2_ldgperf_computing')[0];
  assert.equal(comp.text, 'INFORMATION: Computation is running... Please wait', 'its lines are separate sentences');
});

test('a pop-up that is shut is not read, whatever it says', () => {
  const t = scrape('ois2_loadsheet_simbrief').map(e => e.text || '');
  assert.ok(!t.some(x => /REQUEST FINAL LOADSHEET|Are you sure you want to continue/.test(x)), 'the loadsheet request pop-up is shut');
});

test('only the pop-ups the OIS shows are read as pop-ups', () => {
  const dir = path.join(__dirname, 'fixtures');
  const shown = {};
  for (const f of fs.readdirSync(dir).filter(x => /^ois2_.*\.html$/.test(x))) {
    const alerts = scrape(f.replace(/\.html$/, '')).filter(e => /^ois-dialog:/.test(e.key || ''));
    if (alerts.length) shown[f] = alerts.map(e => e.text);
  }
  assert.deepEqual(shown, {
    'ois2_fltopssts_importing.html': ['INFORMATION: Importing from Simbrief'],
    'ois2_ldgperf_computing.html': ['INFORMATION: Computation is running... Please wait'],
    'ois2_turnaround_question.html': ['TURNAROUND START: Are you sure you want to start the turnaround? This will clear all flight related data. Options are not affected.']
  });
});

// The OIS draws a message line in its own class and `hidden` is display none: nothing the OIS hides is read as if it were shown.
test('the hidden class hides what a sighted pilot does not see', () => {
  const dir = path.join(__dirname, 'fixtures');
  const esc = s => s.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
  const word = t => new RegExp('(^|[^A-Za-z0-9])' + esc(t) + '($|[^A-Za-z0-9])');
  let checked = 0;
  for (const f of fs.readdirSync(dir).filter(x => /^ois2_.*\.html$/.test(x))) {
    // A box measured with a size would not hide a thing the class hides, so the capture's own sizes under .hidden are taken away:
    // only the class is left to keep the text unread.
    const strip = w => w.document.querySelectorAll('.hidden, .hidden *').forEach(n => n.removeAttribute('data-vis'));
    const { A, window } = load(f.replace(/\.html$/, ''), { before: strip });
    const hidden = new Set();
    for (const h of window.document.querySelectorAll('.hidden')) {
      if (h.closest('.page--hide')) continue;
      for (const n of [h, ...h.querySelectorAll('*')]) {
        const t = n.children.length ? '' : (n.textContent || '').replace(/\s+/g, ' ').trim();
        if (t.length >= 3) hidden.add(t);
      }
    }
    // The same words on the screen's own shown text are not the hidden element's: a hidden text is tested only when no shown text holds it.
    // A shown row may be read from several nodes ("EDHI" and "AGC" as one row's "EDHI AGC"): each shown element's texts are joined too.
    let shownText = '';
    const joined = n => { let s = ''; const w = window.document.createTreeWalker(n, 4); while (w.nextNode()) if (!w.currentNode.parentElement.closest('.page--hide, .hidden')) s += ' ' + w.currentNode.nodeValue; return s.replace(/\s+/g, ' ').trim(); };
    window.document.querySelectorAll('body *').forEach(n => {
      if (n.closest('.page--hide, .hidden')) return;
      for (const c of n.childNodes) if (c.nodeType === 3) shownText += ' | ' + c.nodeValue.replace(/\s+/g, ' ').trim();
      shownText += ' | ' + (n.value || '') + ' | ' + joined(n);
    });
    const els = JSON.parse(A.scrape()).elements;
    for (const t of hidden) {
      if (word(t).test(shownText)) continue;
      checked++;
      for (const e of els) assert.ok(!word(t).test((e.text || '') + ' | ' + String(e.value || '')), f + ': "' + t + '" under .hidden is read in "' + e.text + '"');
    }
  }
  assert.ok(checked > 20, 'the fixtures do hold hidden text: ' + checked);
});

// A pop-up is keyed by what it is (the shell speaks a key once): the 2.0.0 pop-ups are covered here, the toast in toasts.test.js.
test('a pop-up is keyed by its own words', () => {
  for (const f of ['ois2_fltopssts_importing', 'ois2_ldgperf_computing', 'ois2_turnaround_question']) {
    const a = scrape(f)[0];
    assert.equal(a.key, 'ois-dialog:' + a.text, f);
  }
});

// A fixed panel that holds a button but says nothing (no title, no message) is a panel, not a pop-up: it stays in the page.
// No 2.0.0 capture has one, so one is built by hand inside a captured page (the rule is dialogText's, unchanged by 2.0.0).
test('a panel that only looks like a pop-up stays in place', () => {
  const els = scrape('ois2_loadsheet_simbrief', { before: w => {
    const p = w.document.createElement('div');
    p.setAttribute('style', 'position: fixed; z-index: 100');
    p.innerHTML = '<button type="button">Text +</button>';
    w.document.querySelector('.loadsheet-page').appendChild(p);
  } });
  const at = els.findIndex(e => e.text === 'Text +');
  assert.ok(at > 5, 'read in the page, not first: ' + at);
  assert.ok(!els.some(e => e.kind === 'alert'), 'no pop-up is spoken');
  assert.ok(els.length > 20, 'the page is read with it');
});
