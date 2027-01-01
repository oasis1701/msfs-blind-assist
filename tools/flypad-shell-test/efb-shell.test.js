'use strict';
// Tests for the SHIPPING EFB shell — the PageHtml verbatim string inside
// MSFSBlindAssist/Forms/FBWA380/FbwEfbForm.cs, the one document every EFB window (the flyPad, both
// PMDG tablets and the MD-11 EFB) actually renders. The string is extracted from the C# source,
// loaded under jsdom and driven through window.__render exactly as the form does, so a change to
// the shipping script is what these tests see. flypad-shell.html (reconcile.test.js) is a
// hand-maintained reconcile spec with no live region and no click announce; it cannot stand in
// for the announce behaviour pinned here.

const test = require('node:test');
const assert = require('node:assert');
const fs = require('fs');
const path = require('path');
const { JSDOM } = require('jsdom');

const FORM = path.join(__dirname, '..', '..', 'MSFSBlindAssist', 'Forms', 'FBWA380', 'FbwEfbForm.cs');

// Pull the PageHtml verbatim string out of the C# source: "" is the verbatim escape for one
// quote, and the two {{...}} placeholders are what BuildPageHtml fills at runtime.
function shippingShellHtml() {
  const src = fs.readFileSync(FORM, 'utf8');
  const marker = 'PageHtml = @"';
  const start = src.indexOf(marker);
  assert.ok(start >= 0, 'PageHtml verbatim string not found in FbwEfbForm.cs');
  const open = start + marker.length;
  const close = src.indexOf('</html>";', open);
  assert.ok(close > open, 'PageHtml verbatim string has no </html>"; terminator');
  return src.slice(open, close + '</html>'.length)
    .replace(/""/g, '"')
    .replace(/\{\{TITLE\}\}/g, 'EFB')
    .replace(/\{\{NOUN\}\}/g, 'EFB');
}

function loadShell(t) {
  const html = shippingShellHtml();
  const dom = new JSDOM(html, { runScripts: 'outside-only' });
  const { window } = dom;
  const posted = [];
  window.chrome = { webview: { postMessage(m) { posted.push(m); }, addEventListener() {}, removeEventListener() {} } };
  const scripts = [...html.matchAll(/<script>([\s\S]*?)<\/script>/g)].map((m) => m[1]);
  assert.strictEqual(scripts.length, 1, 'expected exactly one inline <script> in PageHtml');
  // runScripts:'outside-only' gives window.eval the jsdom window's OWN realm, so the shell's bare
  // `document`/`window`/`setTimeout` resolve there. The MD-11 reader harness (tools/md11-efb-test/
  // run.js) documents the other case — a jsdom built WITHOUT runScripts hands back Node's own eval,
  // where those bare identifiers resolve against the Node global instead — so the Node globals are
  // pointed at this window too. Harmless when the realm eval is in force, and the difference stops
  // being a silent nothing-defined failure if a jsdom upgrade changes which one applies.
  //
  // Put them back when the test ends: this window is jsdom's, not Node's, and a leaked one
  // outliving its test is exactly the failure the assignment above exists to make visible.
  const prev = { window: global.window, document: global.document, had: 'window' in global };
  global.window = window;
  global.document = window.document;
  if (t && typeof t.after === 'function') {
    t.after(() => {
      if (prev.had) { global.window = prev.window; global.document = prev.document; }
      else { delete global.window; delete global.document; }
    });
  }
  window.eval(scripts[0]);
  assert.strictEqual(typeof window.__render, 'function', 'shell did not define window.__render');
  return {
    window,
    posted,
    render(page, items) { window.__render({ page, items }); },
    buttonByLabel(prefix) {
      return [...window.document.querySelectorAll('#list button')].find((b) => b.textContent.indexOf(prefix) === 0);
    },
    // What the aria-live region holds — the audible channel. announce() clears the region and
    // writes the text 30 ms later, so the read waits past that timer.
    async spoken() { await new Promise((r) => setTimeout(r, 80)); return window.document.getElementById('live').textContent; },
  };
}

// Items in the shape BuildRenderJson posts.
const btn = (idx, text, extra) => Object.assign({ idx, kind: 'button', controlType: '', text, clickable: true, level: 0, live: '', disabled: false }, extra || {});
const tab = (idx, text) => ({ idx, kind: 'tab', controlType: '', text, clickable: true, level: 0, live: '', disabled: false });

// The MD-11 reader stamps the arrow's key ('step-next:Runway'). Keyed by its label instead, the
// button would be a NEW node once '(now 06L)' became '(now 06R)': rebuilt under the pilot's focus,
// its new label never spoken.
test('a control flagged announceChange speaks its new label after the pilot\'s own press', async (t) => {
  const s = loadShell(t);
  s.render('Perf', [btn(5, 'Runway next (now 06L)', { announceChange: true, key: 'step-next:Runway' })]);
  assert.strictEqual(await s.spoken(), 'EFB page: Perf');
  const b = s.buttonByLabel('Runway next');
  assert.ok(b, 'stepper button not rendered');
  b.focus(); b.click();
  assert.strictEqual(await s.spoken(), 'Activating Runway next (now 06L)');
  assert.deepStrictEqual(s.posted, [JSON.stringify({ type: 'click', idx: '5' })]);
  // The next scrape shows the field one step on: patched in place (focus kept) and spoken.
  s.render('Perf', [btn(5, 'Runway next (now 06R)', { announceChange: true, key: 'step-next:Runway' })]);
  assert.strictEqual(s.buttonByLabel('Runway next'), b, 'stepper button was rebuilt instead of patched');
  assert.strictEqual(b.textContent, 'Runway next (now 06R)', 'visible label did not update');
  assert.strictEqual(await s.spoken(), 'Runway next (now 06R)');
});

// The MD-11 door/GPU/chocks tiles carry their state after a colon, and the flip a press produces is
// the OUTCOME the pilot asked for — the same class as the stepper, flagged the same way and keyed
// the same way (by the tile's name, 'tile:Passenger 1L').
test('a flagged tile speaks the state its own press produced', async (t) => {
  const s = loadShell(t);
  s.render('Services', [btn(9, 'Passenger 1L: Closed', { announceChange: true, key: 'tile:Passenger 1L' })]);
  assert.strictEqual(await s.spoken(), 'EFB page: Services');
  const door = s.buttonByLabel('Passenger 1L');
  door.focus(); door.click();
  assert.strictEqual(await s.spoken(), 'Activating Passenger 1L: Closed');
  s.render('Services', [btn(9, 'Passenger 1L: Open', { announceChange: true, key: 'tile:Passenger 1L' })]);
  assert.strictEqual(s.buttonByLabel('Passenger 1L'), door, 'tile was rebuilt instead of patched');
  assert.strictEqual(await s.spoken(), 'Passenger 1L: Open');
});

test('a control without the flag stays silent when its label changes after a press', async (t) => {
  const s = loadShell(t);
  // The PMDG tablet's nav bar: the pressed tab gains ' (current page)' on the next scrape.
  s.render('Dashboard', [tab(1, 'Dashboard (current page)'), tab(2, 'Performance'), btn(7, 'Baggage')]);
  assert.strictEqual(await s.spoken(), 'EFB page: Dashboard');
  const perf = s.buttonByLabel('Performance');
  perf.focus(); perf.click();
  assert.strictEqual(await s.spoken(), 'Activating Performance');
  s.render('Dashboard', [tab(1, 'Dashboard'), tab(2, 'Performance (current page)'), btn(7, 'Baggage')]);
  assert.strictEqual(s.buttonByLabel('Performance'), perf, 'tab was rebuilt instead of patched');
  assert.strictEqual(perf.textContent, 'Performance (current page)', 'visible label did not update');
  assert.strictEqual(await s.spoken(), 'Activating Performance', 'the press echo "(current page)" was announced');
  // The flyPad's service tiles: the pressed tile gains ' (called)'.
  const bag = s.buttonByLabel('Baggage');
  bag.focus(); bag.click();
  assert.strictEqual(await s.spoken(), 'Activating Baggage');
  s.render('Dashboard', [tab(1, 'Dashboard'), tab(2, 'Performance (current page)'), btn(7, 'Baggage (called)')]);
  assert.strictEqual(s.buttonByLabel('Baggage'), bag, 'tile was rebuilt instead of patched');
  assert.strictEqual(bag.textContent, 'Baggage (called)', 'visible label did not update');
  assert.strictEqual(await s.spoken(), 'Activating Baggage', 'the press echo "(called)" was announced');
});

// B5 (review round 2 of PR 189): the reconcile key is EXPLICIT, or it is the label — never a text
// heuristic. The flyPad ATC page repeats 'Set Active' / 'Set Standby' on every frequency card, so its
// agent prefixes the card: 'UNICOM 122.800: Set Active'. The after-colon strip this shell briefly
// carried keyed both buttons 'UNICOM 122.800', held apart only by DOM order, so a re-sort patched the
// Set Standby label onto the node the pilot was sitting on.
test('without a key, two labels that differ only after a colon are two keys, and a re-sort keeps each on its own node', (t) => {
  const s = loadShell(t);
  s.render('ATC', [btn(3, 'UNICOM 122.800: Set Active'), btn(4, 'UNICOM 122.800: Set Standby')]);
  const active = s.buttonByLabel('UNICOM 122.800: Set Active');
  const standby = s.buttonByLabel('UNICOM 122.800: Set Standby');
  assert.ok(active && standby && active !== standby, 'both ATC buttons rendered');
  assert.strictEqual(active.getAttribute('data-key'), 'btn|UNICOM 122.800: Set Active#1');
  assert.strictEqual(standby.getAttribute('data-key'), 'btn|UNICOM 122.800: Set Standby#1');
  s.render('ATC', [btn(3, 'UNICOM 122.800: Set Standby'), btn(4, 'UNICOM 122.800: Set Active')]);
  assert.strictEqual(s.buttonByLabel('UNICOM 122.800: Set Active'), active, 'Set Active was re-homed onto another node');
  assert.strictEqual(s.buttonByLabel('UNICOM 122.800: Set Standby'), standby, 'Set Standby was re-homed onto another node');
  assert.strictEqual(active.getAttribute('data-idx'), '4', 'the moved node carries its own current idx');
  assert.strictEqual(standby.getAttribute('data-idx'), '3');
});

// The MD-11 State page swaps 'Ready to Fly: Set as default' for its check mark, which the reader
// reads as 'Ready to Fly is the default' — no suffix rule relates the two labels, the agent's key does.
test('an explicit key keeps a control on its node when its label changes shape', (t) => {
  const s = loadShell(t);
  s.render('State', [btn(12, 'Ready to Fly: Set as default', { key: 'tile-action:Ready to Fly' })]);
  const b = s.buttonByLabel('Ready to Fly');
  assert.strictEqual(b.getAttribute('data-key'), 'btn|k:tile-action:Ready to Fly#1');
  s.render('State', [btn(12, 'Ready to Fly is the default', { key: 'tile-action:Ready to Fly' })]);
  assert.strictEqual(s.buttonByLabel('Ready to Fly'), b, 'the keyed control was rebuilt instead of patched');
  assert.strictEqual(b.textContent, 'Ready to Fly is the default', 'visible label did not update');
});

// The MD-11 State page once more, now for the control that REPLACES the one just pressed. The check
// mark the EFB swaps in is stamped on no DOM node, so a press on it could only reach the reader's
// A.find(idx) -> null and be dropped with nothing said; the reader emits it DISABLED instead. This
// is what the shell then owes the pilot: the node survives (same key), the outcome of their press is
// still spoken because the element is flagged, and a further press is refused out loud and posts
// nothing — rather than the shell's cheerful "Activating Ready to Fly is the default" over a control
// that does nothing.
test('a flagged control that arrives disabled keeps its node, speaks its outcome, then refuses a press', async (t) => {
  const s = loadShell(t);
  s.render('State', [btn(12, 'Ready to Fly: Set as default', { announceChange: true, key: 'tile-action:Ready to Fly' })]);
  assert.strictEqual(await s.spoken(), 'EFB page: State');
  const b = s.buttonByLabel('Ready to Fly');
  b.focus(); b.click();
  assert.strictEqual(await s.spoken(), 'Activating Ready to Fly: Set as default');
  assert.deepStrictEqual(s.posted, [JSON.stringify({ type: 'click', idx: '12' })]);

  s.render('State', [btn(12, 'Ready to Fly is the default', { announceChange: true, disabled: true, key: 'tile-action:Ready to Fly' })]);
  assert.strictEqual(s.buttonByLabel('Ready to Fly'), b, 'the keyed control was rebuilt instead of patched');
  assert.strictEqual(b.textContent, 'Ready to Fly is the default, dimmed', 'visible label did not update');
  assert.strictEqual(b.getAttribute('data-disabled'), 'true');
  assert.strictEqual(await s.spoken(), 'Ready to Fly is the default, dimmed', 'the outcome of the press went unspoken');

  b.click();
  assert.strictEqual(await s.spoken(), 'Unavailable');
  assert.deepStrictEqual(s.posted, [JSON.stringify({ type: 'click', idx: '12' })], 'the refused press posted a command');
});

// The A350 OIS writes its result into a field's label after Enter ("AIRP" becomes "AIRP, OK"); its reader keys the field by
// name (review 2026-10-29, OIS I4), so the field the pilot just typed into keeps its node and the focus.
const field = (idx, text, value, extra) => Object.assign({ idx, kind: '', controlType: 'text', text, value, clickable: false, level: 0, live: '', disabled: false }, extra || {});
test('a keyed field keeps its node and the focus when its label gains a result', (t) => {
  const s = loadShell(t);
  s.render('T.O PERF', [field(4, 'AIRP', 'VCBI', { key: 'field:AIRP' })]);
  const inp = s.window.document.querySelector('#list input');
  inp.focus();
  s.render('T.O PERF', [field(4, 'AIRP, OK', 'VCBI', { key: 'field:AIRP' })]);
  assert.strictEqual(s.window.document.querySelector('#list input'), inp, 'the field was rebuilt');
  assert.strictEqual(s.window.document.activeElement, inp, 'the focus left the field');
  assert.strictEqual(inp.getAttribute('aria-label'), 'AIRP, OK', 'the result is not in the name');
});

// The A350 OIS's IDs under STREAMER MODE (review 2026-10-29, OIS I6): a field the reader flags secret is a password field,
// so neither the screen reader nor the screen shows what it holds, and it is a plain field again once no longer secret.
test('a secret field is a password field, and plain again once no longer secret', (t) => {
  const s = loadShell(t);
  s.render('Options', [field(8, 'HOPPIE LOGON, 4 characters', 'ABCD', { key: 'field:HOPPIE LOGON', secret: true })]);
  const inp = s.window.document.querySelector('#list input');
  assert.strictEqual(inp.type, 'password');
  assert.strictEqual(inp.value, 'ABCD', 'the box keeps the value it holds, never an empty one');
  s.render('Options', [field(8, 'HOPPIE LOGON', 'ABCD', { key: 'field:HOPPIE LOGON' })]);
  assert.strictEqual(s.window.document.querySelector('#list input'), inp, 'the field was rebuilt');
  assert.strictEqual(inp.type, 'text');
  s.render('Options', [field(8, 'HOPPIE LOGON, 4 characters', 'ABCD', { key: 'field:HOPPIE LOGON', secret: true })]);
  assert.strictEqual(inp.type, 'password');
});

test('a slider or a choice kept on its node is named by its new label', (t) => {
  const s = loadShell(t);
  const slider = { idx: 2, kind: '', controlType: 'range', text: 'MASTER VOLUME', value: '50', min: 0, max: 100, step: 1, clickable: false, level: 0, live: '', disabled: false, key: 'field:MASTER VOLUME' };
  s.render('Options', [slider, choice(7, 'NAVDATA', 'MSFS', ['NAVIGRAPH', 'MSFS'], { commit: 'enter', key: 'choice:NAVDATA' })]);
  const rg = s.window.document.querySelector('#list input[type=range]');
  const sel = selectOf(s, 'NAVDATA');
  s.render('Options', [Object.assign({}, slider, { text: 'MASTER VOLUME, muted' }),
    choice(7, 'NAVDATA, restart needed', 'MSFS', ['NAVIGRAPH', 'MSFS'], { commit: 'enter', key: 'choice:NAVDATA' })]);
  assert.strictEqual(s.window.document.querySelector('#list input[type=range]'), rg, 'the slider was rebuilt');
  assert.strictEqual(rg.getAttribute('aria-label'), 'MASTER VOLUME, muted');
  assert.strictEqual(selectOf(s, 'NAVDATA'), sel, 'the choice was rebuilt');
  assert.strictEqual(sel.getAttribute('aria-label'), 'NAVDATA, restart needed, Enter applies');
});

test('the explicit key wins over the label: the same text under another key is another node', (t) => {
  const s = loadShell(t);
  s.render('Perf', [btn(5, 'Runway next', { key: 'step-next:Runway' })]);
  const first = s.buttonByLabel('Runway next');
  s.render('Perf', [btn(5, 'Runway next', { key: 'step-next:Arrival Runway' })]);
  assert.notStrictEqual(s.buttonByLabel('Runway next'), first, 'a different key was patched onto the old node');
});

// With the heuristics gone, an element WITHOUT a key is keyed by its whole label again (the flyPad's
// and the PMDG tablet's keys are exactly what they were before PR 189).
test('without a key, "(now …)" and an after-colon tail are part of the key again', (t) => {
  const s = loadShell(t);
  s.render('Perf', [btn(5, 'Runway next (now 06L)'), btn(6, 'GPU: Connect')]);
  const step = s.buttonByLabel('Runway next');
  const gpu = s.buttonByLabel('GPU');
  assert.strictEqual(step.getAttribute('data-key'), 'btn|Runway next (now 06L)#1');
  assert.strictEqual(gpu.getAttribute('data-key'), 'btn|GPU: Connect#1');
  s.render('Perf', [btn(5, 'Runway next (now 06R)'), btn(6, 'GPU: Disconnect')]);
  assert.notStrictEqual(s.buttonByLabel('Runway next'), step, 'an unkeyed "(now …)" change was patched in place');
  assert.notStrictEqual(s.buttonByLabel('GPU'), gpu, 'an unkeyed after-colon change was patched in place');
});

// A choice as BuildRenderJson posts it (the A350 OIS turns radio groups into these).
const choice = (idx, text, value, options, extra) => Object.assign({ idx, kind: '', controlType: 'select', text, value, options, clickable: true, level: 0, live: '', disabled: false }, extra || {});
const selectOf = (s, label) => [...s.window.document.querySelectorAll('#list select')].find((e) => e.getAttribute('aria-label').indexOf(label) === 0);
const key = (s, el, k) => el.dispatchEvent(new s.window.KeyboardEvent('keydown', { key: k, bubbles: true }));
function arrowTo(s, el, value) { key(s, el, 'ArrowDown'); el.value = value; el.dispatchEvent(new s.window.Event('change', { bubbles: true })); }

// Review 2026-10-29 (OIS I1): in WebView2 the arrows on a closed select change its value and fire 'change' at each step,
// and the shell committed every change, so a pilot arrowing just to hear the options pressed each one on the OIS: the
// NAVDATA source, the CPDLC source, the throttle calibration, the failures switch. A choice the agent flags
// commit: 'enter' is applied on Enter (or a mouse pick) only; left without Enter it shows its applied value again.
test('a choice flagged commit enter is applied on Enter, never by the arrows', (t) => {
  const s = loadShell(t);
  s.render('Options', [choice(7, 'NAVDATA', 'NAVIGRAPH', ['NAVIGRAPH', 'MSFS', 'DEFAULT'], { commit: 'enter' })]);
  const sel = selectOf(s, 'NAVDATA');
  sel.focus();
  arrowTo(s, sel, 'MSFS');
  arrowTo(s, sel, 'DEFAULT');
  assert.deepStrictEqual(s.posted, [], 'an arrow step was applied');
  key(s, sel, 'Enter');
  assert.deepStrictEqual(s.posted, [JSON.stringify({ type: 'set', idx: '7', value: 'DEFAULT', controlType: 'select' })]);
});

test('a choice flagged commit enter left without Enter shows its applied value again', (t) => {
  const s = loadShell(t);
  s.render('Options', [choice(7, 'NAVDATA', 'NAVIGRAPH', ['NAVIGRAPH', 'MSFS', 'DEFAULT'], { commit: 'enter' })]);
  const sel = selectOf(s, 'NAVDATA');
  sel.focus();
  arrowTo(s, sel, 'MSFS');
  sel.blur();
  assert.strictEqual(sel.value, 'NAVIGRAPH');
  assert.deepStrictEqual(s.posted, []);
});

test('a choice flagged commit enter takes a mouse pick at once and says how it applies', (t) => {
  const s = loadShell(t);
  s.render('Options', [choice(7, 'NAVDATA', 'NAVIGRAPH', ['NAVIGRAPH', 'MSFS'], { commit: 'enter' })]);
  const sel = selectOf(s, 'NAVDATA');
  assert.strictEqual(sel.getAttribute('aria-label'), 'NAVDATA, Enter applies');
  sel.value = 'MSFS';
  sel.dispatchEvent(new s.window.Event('change', { bubbles: true }));   // no key before it: a click
  assert.deepStrictEqual(s.posted, [JSON.stringify({ type: 'set', idx: '7', value: 'MSFS', controlType: 'select' })]);
});

// Every other EFB's choices are applied as they change, as before.
test('a choice without the flag is applied as it changes', (t) => {
  const s = loadShell(t);
  s.render('Settings', [choice(3, 'Weight unit', 'KG', ['KG', 'LBS'])]);
  const sel = selectOf(s, 'Weight unit');
  sel.focus();
  arrowTo(s, sel, 'LBS');
  assert.deepStrictEqual(s.posted, [JSON.stringify({ type: 'set', idx: '3', value: 'LBS', controlType: 'select' })]);
});

// Review 2026-10-29 (OIS I1): a group with nothing picked (CABIN LIGHTING) arrives with the value '', and the select showed
// its first option as if it were picked; picking that option then changed nothing. It shows "(none)", which cannot be
// picked, and stays so as the page refreshes.
test('a choice whose value is none of its options shows (none), not its first option', (t) => {
  const s = loadShell(t);
  s.render('Options', [choice(9, 'CABIN LIGHTING', '', ['FULL', 'DIM', 'NIGHT'])]);
  const sel = selectOf(s, 'CABIN LIGHTING');
  assert.strictEqual(sel.options[sel.selectedIndex].textContent, '(none)');
  assert.ok(sel.options[0].disabled, 'the placeholder can be picked');
  s.render('Options', [choice(9, 'CABIN LIGHTING', '', ['FULL', 'DIM', 'NIGHT']), btn(10, 'BACK')]);
  assert.strictEqual(selectOf(s, 'CABIN LIGHTING').options[selectOf(s, 'CABIN LIGHTING').selectedIndex].textContent, '(none)');
  s.render('Options', [choice(9, 'CABIN LIGHTING', 'DIM', ['FULL', 'DIM', 'NIGHT'])]);
  const now = selectOf(s, 'CABIN LIGHTING');
  assert.strictEqual(now.value, 'DIM');
  assert.ok(![...now.options].some((o) => o.textContent === '(none)'), 'the placeholder stayed once a value was picked');
});

// Plan 06 Task 2, the owner's answer to question 17 (2026-10-31): on the A350's OIS and FAP focus follows what the press did.
// The form asks for it per payload (focus: true); every other EFB keeps the behaviour pinned above.
const follow = (s, page, items) => s.window.__render({ page, items, focus: true });

test('with focus following, a press whose button the new page lacks puts focus on its title, said once', async (t) => {
  const s = loadShell(t);
  follow(s, 'FLT OPS MENU', [btn(1, 'LOADSHEET'), btn(2, 'T.O PERF')]);
  await s.spoken();
  const perf = s.buttonByLabel('T.O PERF');
  perf.focus(); perf.click();
  assert.strictEqual(await s.spoken(), 'Activating T.O PERF');
  follow(s, 'T.O PERF', [btn(3, 'SYNC FMGS'), btn(4, 'COMPUTE')]);
  const title = s.window.document.getElementById('pgttl');
  assert.strictEqual(s.window.document.activeElement, title, 'focus did not move to the new page');
  assert.strictEqual(title.textContent, 'EFB: T.O PERF');
  assert.strictEqual(await s.spoken(), 'Activating T.O PERF', 'the title was said a second time through the live region');
});

test('with focus following, a page that changes by itself leaves focus alone and is announced', async (t) => {
  const s = loadShell(t);
  follow(s, 'GROUND', [btn(1, 'CLOSE ALL')]);
  await s.spoken();
  follow(s, 'LOADSHEET', [btn(2, 'SET FUEL')]);   // nobody pressed anything, focus was not in the list
  assert.notStrictEqual(s.window.document.activeElement, s.window.document.getElementById('pgttl'));
  assert.strictEqual(await s.spoken(), 'EFB page: LOADSHEET');
});

test('with focus following, a pressed control rebuilt under a new label keeps focus at its place', async (t) => {
  const s = loadShell(t);
  follow(s, 'T.O PERF', [btn(1, 'SYNC FMGS'), btn(2, 'COMPUTE'), btn(3, 'SEND TO FMGS')]);
  const compute = s.buttonByLabel('COMPUTE');
  compute.focus(); compute.click();
  // The OIS writes its result into the button's label, which no suffix rule strips: a new node.
  follow(s, 'T.O PERF', [btn(1, 'SYNC FMGS'), btn(2, 'COMPUTE DONE'), btn(3, 'SEND TO FMGS')]);
  assert.strictEqual(s.window.document.activeElement, s.buttonByLabel('COMPUTE DONE'), 'focus left the pressed control');
});

// Since #328 every EFB keeps the focus on a focused control rebuilt in its place (the shared focus rescue, pinned by
// 'a focused button rebuilt by a label change keeps the focus in its place'), following or not; what following still
// adds is the page title taking the focus.
test('without focus following, a page change only announces; a rebuilt control keeps focus through the shared rescue', async (t) => {
  const s = loadShell(t);
  s.render('Dashboard', [btn(1, 'Ground'), btn(2, 'Arm')]);
  await s.spoken();
  const arm = s.buttonByLabel('Arm');
  arm.focus(); arm.click();
  s.render('Dashboard', [btn(1, 'Ground'), btn(2, 'Armed now')]);
  assert.strictEqual(s.window.document.activeElement, s.buttonByLabel('Armed now'));
  const ground = s.buttonByLabel('Ground');
  ground.focus(); ground.click();
  s.render('Ground', [btn(3, 'Doors')]);
  assert.notStrictEqual(s.window.document.activeElement, s.window.document.getElementById('pgttl'));
  assert.strictEqual(await s.spoken(), 'EFB page: Ground');
});

// A dialog's card as the A350 OIS posts it (no key). main's flyPad notice tests below keep the name alertItem.
const dialogItem = (idx, text) => ({ idx, kind: 'alert', controlType: '', text, clickable: false, level: 0, live: 'assertive', disabled: false });

test('with focus following, a dialog takes focus on its first button and gives it back to its opener when it closes', (t) => {
  const s = loadShell(t);
  follow(s, 'FLT OPS MENU', [btn(1, 'FLT OPS PLAN'), btn(2, 'TURNAROUND')]);
  const turn = s.buttonByLabel('TURNAROUND');
  turn.focus(); turn.click();
  follow(s, 'FLT OPS MENU', [dialogItem(3, 'TURNAROUND START: Are you sure?'), btn(4, 'CANCEL'), btn(5, 'START'),
    btn(1, 'FLT OPS PLAN'), btn(2, 'TURNAROUND')]);
  const cancel = s.buttonByLabel('CANCEL');
  assert.strictEqual(s.window.document.activeElement, cancel, 'focus did not go to the dialog');
  cancel.click();
  follow(s, 'FLT OPS MENU', [btn(1, 'FLT OPS PLAN'), btn(2, 'TURNAROUND')]);
  assert.strictEqual(s.window.document.activeElement, s.buttonByLabel('TURNAROUND'), 'focus did not come back to the opener');
});

// The A350's tablet shows its question alone, so the button pressed leaves with the page (Autosave's CREATE SAVE NOW, 2026-12-24:
// the focus came back on "Quick menu", whose number the dialog's own button had). A second question keeps the first one's opener.
test('with focus following, a dialog that replaces the page still gives focus back to its opener', (t) => {
  const s = loadShell(t);
  const page = [btn(1, 'Back'), btn(2, 'Notifications'), btn(3, 'Quick menu'), btn(4, 'CREATE SAVE NOW')];
  follow(s, 'Autosave', page);
  const create = s.buttonByLabel('CREATE SAVE NOW');
  create.focus(); create.click();
  follow(s, 'Autosave', [dialogItem(1, 'Create New Save'), btn(2, 'Cancel'), btn(3, 'Create Save')]);
  const save = s.buttonByLabel('Create Save');
  save.focus(); save.click();
  follow(s, 'Autosave', [dialogItem(1, 'A save of that name exists. Replace it?'), btn(2, 'No'), btn(3, 'Yes')]);
  const yes = s.buttonByLabel('Yes');
  yes.focus(); yes.click();
  follow(s, 'Autosave', page.concat([btn(5, 'JEDDAH')]));
  assert.strictEqual(s.window.document.activeElement, s.buttonByLabel('CREATE SAVE NOW'), 'focus did not come back to the opener');
});

// A value the tablet or the FAP refused is told in a line for a few seconds (set-not-taken:). It is no question: it neither takes the
// focus nor counts as a dialog that stood before the press.
test('with focus following, a refusal line moves no focus, and a dialog opened beside it still gives focus back', (t) => {
  const s = loadShell(t);
  const refused = { idx: 0, kind: 'alert', controlType: '', text: 'Load ZFW was not set', clickable: false, level: 0, live: 'assertive', disabled: false, key: 'set-not-taken:ZFW' };
  const page = [btn(1, 'Back'), btn(2, 'Load'), btn(3, 'CREATE SAVE NOW')];
  follow(s, 'Autosave', page);
  const load = s.buttonByLabel('Load');
  load.focus(); load.click();
  follow(s, 'Autosave', [refused].concat(page));
  assert.strictEqual(s.window.document.activeElement, s.buttonByLabel('Load'), 'the refusal line took the focus');
  const create = s.buttonByLabel('CREATE SAVE NOW');
  create.focus(); create.click();
  follow(s, 'Autosave', [dialogItem(1, 'Create New Save'), btn(2, 'Cancel'), btn(4, 'Create Save')]);
  const cancel = s.buttonByLabel('Cancel');
  assert.strictEqual(s.window.document.activeElement, cancel);
  cancel.click();
  follow(s, 'Autosave', page);
  assert.strictEqual(s.window.document.activeElement, s.buttonByLabel('CREATE SAVE NOW'), 'focus did not come back to the opener');
});

// Plan 27 Task 11 (D11, D6, D4): only the OIS agent emits the 'ois-' keys and 'jump', so the FAP's windows are unchanged.
const popup = (text, key) => ({ idx: 0, kind: 'alert', controlType: '', text, clickable: false, level: 0, live: 'assertive', disabled: false, key });
const nodeByIdx = (s, idx) => s.window.document.querySelector('#list [data-idx="' + idx + '"]');

test('with focus following, a bar press keeps focus on the bar button and announces the page', async (t) => {
  const s = loadShell(t);
  follow(s, 'GROUND', [btn(1, 'LOADSHEET', { key: 'ois-bar:LOADSHEET' }), btn(2, 'CLOSE ALL')]);
  await s.spoken();
  const bar = s.buttonByLabel('LOADSHEET');
  bar.focus(); bar.click();
  follow(s, 'LOADSHEET', [btn(9, 'LOADSHEET (current page)', { key: 'ois-bar:LOADSHEET' }), btn(10, 'SET FUEL')]);
  assert.strictEqual(s.window.document.activeElement, s.buttonByLabel('LOADSHEET (current page)'), 'focus left the bar button');
  assert.strictEqual(await s.spoken(), 'EFB page: LOADSHEET');
});

test('with focus following, a bar press from the menu page keeps focus on the bar button', async (t) => {
  const s = loadShell(t);
  follow(s, 'FLT OPS MENU', [btn(2, 'LOADSHEET', { key: 'button:LOADSHEET' }), btn(20, 'LOADSHEET', { key: 'ois-bar:LOADSHEET' })]);
  await s.spoken();
  nodeByIdx(s, 20).click();   // buttonByLabel would return the menu's first
  follow(s, 'LOADSHEET', [btn(9, 'LOADSHEET (current page)', { key: 'ois-bar:LOADSHEET' }), btn(10, 'SET FUEL')]);
  assert.strictEqual(s.window.document.activeElement, nodeByIdx(s, 9), 'focus did not go to the bar button');
  assert.strictEqual(await s.spoken(), 'EFB page: LOADSHEET');
});

test('with focus following, a FAP tab press still puts focus on the title', (t) => {
  const s = loadShell(t);
  follow(s, 'FAP', [btn(3, 'Lights', { key: 'tab:Lights' }), btn(4, 'Doors', { key: 'tab:Doors' })]);
  const lights = s.buttonByLabel('Lights');
  lights.focus(); lights.click();
  follow(s, 'FAP LIGHTS', [btn(3, 'Lights', { key: 'tab:Lights' }), btn(5, 'Landing')]);
  assert.strictEqual(s.window.document.activeElement, s.window.document.getElementById('pgttl'));
});

test('with focus following, a tab press keeps focus on the tab', async (t) => {
  const s = loadShell(t);
  follow(s, 'OPTIONS, OIS SETTINGS', [btn(1, 'OIS SETTINGS (current page)', { key: 'ois-tab:OIS SETTINGS' }), btn(2, 'CALLOUTS', { key: 'ois-tab:CALLOUTS' })]);
  await s.spoken();
  const tb = s.buttonByLabel('CALLOUTS');
  tb.focus(); tb.click();
  follow(s, 'OPTIONS, CALLOUTS', [btn(1, 'OIS SETTINGS', { key: 'ois-tab:OIS SETTINGS' }), btn(2, 'CALLOUTS (current page)', { key: 'ois-tab:CALLOUTS' })]);
  assert.strictEqual(s.window.document.activeElement, s.buttonByLabel('CALLOUTS (current page)'));
  assert.strictEqual(await s.spoken(), 'EFB page: OPTIONS, CALLOUTS');
});

test('with focus following, a toast the press brought up leaves focus on the control pressed', (t) => {
  const s = loadShell(t);
  follow(s, 'FLT OPS PLAN', [btn(2, 'CLEAR'), btn(1, 'LOAD')]);
  const load = s.buttonByLabel('LOAD');
  load.focus(); load.click();
  follow(s, 'FLT OPS PLAN', [popup('Please enter a departure airport', 'ois-toast:Please enter a departure airport'), btn(2, 'CLEAR'), btn(1, 'LOAD')]);
  assert.strictEqual(s.window.document.activeElement, load);
});

test('with focus following, a COMPUTE result leaves focus on COMPUTE', (t) => {
  const s = loadShell(t);
  follow(s, 'T.O PERF', [btn(1, 'COMPUTE'), btn(2, 'SEND TO FMGS')]);
  const c = s.buttonByLabel('COMPUTE');
  c.focus(); c.click();
  follow(s, 'T.O PERF', [btn(1, 'COMPUTE'), popup('Results: V1 140', 'ois-result:compute'), btn(2, 'SEND TO FMGS')]);
  assert.strictEqual(s.window.document.activeElement, c);
});

test('with focus following, an OIS warning line leaves focus on COMPUTE like a result', (t) => {
  const s = loadShell(t);
  follow(s, 'LDG Perf', [btn(1, 'COMPUTE'), btn(2, 'CLEAR')]);
  const c = s.buttonByLabel('COMPUTE');
  c.focus(); c.click();
  follow(s, 'LDG Perf', [btn(1, 'COMPUTE'), popup('WARNING: FACTORED LD ABOVE RUNWAY LENGTH', 'ois-warning:WARNING: FACTORED LD ABOVE RUNWAY LENGTH'), btn(2, 'CLEAR')]);
  assert.strictEqual(s.window.document.activeElement, c);
});

test('with focus following, an arrowed choice keeps focus through a toast', (t) => {
  const s = loadShell(t);
  follow(s, 'OPTIONS', [choice(7, 'NAVDATA', 'NAVIGRAPH', ['NAVIGRAPH', 'MSFS'])]);
  const sel = selectOf(s, 'NAVDATA');
  sel.focus();
  arrowTo(s, sel, 'MSFS');
  follow(s, 'OPTIONS', [popup('NAVDATA changed', 'ois-toast:NAVDATA changed'), choice(7, 'NAVDATA', 'NAVIGRAPH', ['NAVIGRAPH', 'MSFS'])]);
  assert.strictEqual(s.window.document.activeElement, selectOf(s, 'NAVDATA'));
});

test('with focus following, a section button moves focus to its heading', (t) => {
  const s = loadShell(t);
  const heading = { idx: 0, kind: 'heading', level: 2, text: 'Routing', key: 'ofp:RoutingAndImpacts', controlType: '', clickable: false, live: '', disabled: false };
  const items = [btn(1, 'Routing', { jump: 'ofp:RoutingAndImpacts' }), heading];
  follow(s, 'OFP', items);
  const b = s.buttonByLabel('Routing');
  b.focus(); b.click();
  follow(s, 'OFP', items.concat([btn(2, 'Fuel', { jump: '' })]));
  const h = s.window.document.querySelector('#list h2');
  assert.strictEqual(s.window.document.activeElement, h);
  assert.strictEqual(h.getAttribute('tabindex'), '-1');
});

const h2 = (text, key) => ({ idx: 0, kind: 'heading', level: 2, text, key, controlType: '', clickable: false, live: '', disabled: false });
const para = (text) => ({ idx: 0, kind: 'static', controlType: '', text, clickable: false, level: 0, live: '', disabled: false });

test('a press after a section jump keeps its own focus', (t) => {
  const s = loadShell(t);
  const items = [btn(1, 'Routing', { key: 'button:Routing', jump: 'ofp:Routing' }), btn(5, 'LOAD', { key: 'button:LOAD' }), h2('Routing', 'ofp:Routing')];
  follow(s, 'OFP', items);
  nodeByIdx(s, 1).focus(); nodeByIdx(s, 1).click();
  follow(s, 'OFP', items);   // the press changed nothing the agent reads: an identical payload
  assert.strictEqual(s.window.document.activeElement.tagName, 'H2', 'the jump did not land');
  const load = nodeByIdx(s, 5);
  load.focus(); load.click();
  follow(s, 'OFP', items.concat([para('Loaded')]));
  assert.strictEqual(s.window.document.activeElement, load);
});

test('a jump whose heading never came does not fire on a later press', (t) => {
  const s = loadShell(t);
  const items = [btn(1, 'Fuel', { key: 'button:Fuel', jump: 'ofp:Fuel' }), btn(5, 'LOAD', { key: 'button:LOAD' })];
  follow(s, 'OFP', items);
  nodeByIdx(s, 1).focus(); nodeByIdx(s, 1).click();
  follow(s, 'OFP', items.concat([para('x')]));   // the heading is not shown
  const load = nodeByIdx(s, 5);
  load.focus(); load.click();
  follow(s, 'OFP', items.concat([para('x'), h2('Fuel', 'ofp:Fuel')]));
  assert.strictEqual(s.window.document.activeElement, load);
});

test('a bar press after a section jump keeps focus on the bar button', (t) => {
  const s = loadShell(t);
  const bar = (cur) => btn(30, 'OFP' + (cur ? ' (current page)' : ''), { key: 'ois-bar:OFP' });
  const ofp = [bar(true), btn(1, 'Routing', { key: 'button:Routing', jump: 'ofp:Routing' }), h2('Routing', 'ofp:Routing')];
  follow(s, 'OFP', ofp);
  nodeByIdx(s, 1).focus(); nodeByIdx(s, 1).click();
  follow(s, 'OFP', ofp);
  follow(s, 'GROUND', [bar(false)]);
  nodeByIdx(s, 30).focus(); nodeByIdx(s, 30).click();
  follow(s, 'OFP', ofp);
  assert.strictEqual(s.window.document.activeElement, nodeByIdx(s, 30));
});

test('with focus following, a list that opens under a button takes focus on its first item, and back on the button when it closes', (t) => {
  const s = loadShell(t);
  follow(s, 'OPTIONS', [btn(1, 'PANEL STATES (collapsed)'), btn(2, 'AIRCRAFT')]);
  const states = s.buttonByLabel('PANEL STATES');
  states.focus(); states.click();
  follow(s, 'OPTIONS', [btn(1, 'PANEL STATES (expanded)'), btn(5, 'COLD & DARK'), btn(6, 'TURNAROUND'), btn(2, 'AIRCRAFT')]);
  const cold = s.buttonByLabel('COLD & DARK');
  assert.strictEqual(s.window.document.activeElement, cold, 'focus did not go to the list');
  cold.click();
  follow(s, 'OPTIONS', [btn(1, 'PANEL STATES (collapsed)'), btn(2, 'AIRCRAFT')]);
  assert.strictEqual(s.window.document.activeElement, s.buttonByLabel('PANEL STATES'), 'focus did not come back to the button');
});

// Flown 2026-12-23: Terml Chart's AIRPORT opened AIRPORT MANAGEMENT above the button, unsaid; choosing TO OEJN dropped the focus on Menu.
test('with focus following, a panel the press opened is said and takes the focus, and gives it back as it closes', (t) => {
  const s = loadShell(t);
  const head = { idx: 0, kind: 'heading', controlType: '', text: 'AIRPORT MANAGEMENT', clickable: false, level: 2, key: 'ois-panel:AIRPORT MANAGEMENT' };
  follow(s, 'Terml Chart', [btn(1, 'Menu'), btn(2, 'AIRPORT'), btn(3, 'CHARTS')]);
  const airport = s.buttonByLabel('AIRPORT');
  airport.focus();
  airport.click();
  follow(s, 'Terml Chart', [head, btn(4, 'FROM OMDB'), btn(5, 'TO OEJN'), btn(1, 'Menu'), btn(2, 'AIRPORT'), btn(3, 'CHARTS')]);
  assert.strictEqual(s.window.document.activeElement, s.buttonByLabel('FROM OMDB'), 'focus did not go into the panel');
  const to = s.buttonByLabel('TO OEJN');
  to.focus();
  to.click();
  follow(s, 'Terml Chart', [btn(1, 'Menu'), btn(2, 'AIRPORT'), btn(3, 'CHARTS'), btn(6, 'ARR')]);
  assert.strictEqual(s.window.document.activeElement, s.buttonByLabel('AIRPORT'), 'focus did not come back to the button that opened it');
});

// Terml Chart's airport list: its title opens the whole-page panel in its place.
test('with focus following, a panel that follows another gives the focus back to the button that opened the first', async (t) => {
  const s = loadShell(t);
  const title = (key, kind, idx) => ({ idx, kind, controlType: '', text: 'AIRPORT MANAGEMENT', clickable: kind === 'button', level: kind === 'button' ? 0 : 2, key });
  const page = [btn(1, 'Menu'), btn(2, 'AIRPORT'), btn(3, 'CHARTS')];
  follow(s, 'Terml Chart', page);
  s.buttonByLabel('AIRPORT').focus();
  s.buttonByLabel('AIRPORT').click();
  follow(s, 'Terml Chart', [title('ois-panel:AIRPORT MANAGEMENT', 'button', 4), btn(5, 'FROM OMDB'), ...page]);
  assert.strictEqual(await s.spoken(), 'AIRPORT MANAGEMENT');
  assert.strictEqual(s.window.document.activeElement, s.buttonByLabel('FROM OMDB'));
  s.buttonByLabel('AIRPORT MANAGEMENT').focus();
  s.buttonByLabel('AIRPORT MANAGEMENT').click();
  follow(s, 'Terml Chart', [title('ois-panel:airports', 'heading', 0), btn(6, 'FROM: use planned OMDB'), btn(7, 'ACCEPT')]);
  assert.strictEqual(await s.spoken(), 'AIRPORT MANAGEMENT');
  assert.strictEqual(s.window.document.activeElement, s.buttonByLabel('FROM: use planned OMDB'));
  s.buttonByLabel('ACCEPT').focus();
  s.buttonByLabel('ACCEPT').click();
  follow(s, 'Terml Chart', page);
  assert.strictEqual(s.window.document.activeElement.textContent, 'AIRPORT', 'focus did not come back to the button that opened the first');
});

// Live 2026-12-25: CHARTS pressed on an airport just chosen shows "OTHH" and no category for a second; the focus went to
// "Previous page, dimmed" and stayed there.
test('with focus following, a panel still loading keeps the focus on its title, then says it whole and goes in', async (t) => {
  const s = loadShell(t);
  const head = text => ({ idx: 0, kind: 'heading', controlType: '', text, clickable: false, level: 2, key: 'ois-panel:charts' });
  const page = [btn(1, 'AIRPORT'), btn(2, 'CHARTS')];
  const pager = [btn(8, 'Previous page, dimmed'), btn(9, 'BACK')];
  const open = () => {
    s.buttonByLabel('CHARTS').focus();
    s.buttonByLabel('CHARTS').click();
    follow(s, 'Terml Chart', [head('OTHH, loading'), ...pager]);
  };
  follow(s, 'Terml Chart', page);
  open();
  assert.strictEqual(s.window.document.activeElement.textContent, 'OTHH, loading');
  follow(s, 'Terml Chart', [head('OTHH, Hamad Intl'), btn(5, 'ALL'), btn(6, 'REF'), ...pager]);
  assert.strictEqual(await s.spoken(), 'OTHH, Hamad Intl');
  assert.strictEqual(s.window.document.activeElement, s.buttonByLabel('ALL'));
  s.buttonByLabel('BACK').focus();
  s.buttonByLabel('BACK').click();
  follow(s, 'Terml Chart', page);
  assert.strictEqual(s.window.document.activeElement, s.buttonByLabel('CHARTS'), 'focus did not come back');
  // A pilot who has moved on meanwhile stays where they are.
  open();
  s.buttonByLabel('BACK').focus();
  follow(s, 'Terml Chart', [head('OTHH, Hamad Intl'), btn(5, 'ALL'), btn(6, 'REF'), ...pager]);
  assert.strictEqual(s.window.document.activeElement, s.buttonByLabel('BACK'));
});

// Live 2026-12-25: the window opened with AIRPORT MANAGEMENT already up; ACCEPT left the focus on "Zoom out, dimmed".
test('with focus following, a panel nobody saw open closes onto the page title', (t) => {
  const s = loadShell(t);
  const head = { idx: 0, kind: 'heading', controlType: '', text: 'AIRPORT MANAGEMENT', clickable: false, level: 2, key: 'ois-panel:airports' };
  follow(s, 'Terml Chart', [head, btn(4, 'CLEAR FROM'), btn(5, 'ACCEPT')]);
  s.buttonByLabel('ACCEPT').focus();
  s.buttonByLabel('ACCEPT').click();
  follow(s, 'Terml Chart', [btn(1, 'Menu'), btn(2, 'AIRPORT'), btn(3, 'Zoom out, dimmed')]);
  assert.strictEqual(s.window.document.activeElement, s.window.document.getElementById('pgttl'));
});

test('with focus following, a panel already open when the page is first read leaves focus alone', (t) => {
  const s = loadShell(t);
  const head = { idx: 0, kind: 'heading', controlType: '', text: 'CLIPS MANAGER', clickable: false, level: 2, key: 'ois-panel:CLIPS MANAGER' };
  follow(s, 'Terml Chart', [btn(1, 'Menu'), btn(2, 'CLIPS')]);
  s.buttonByLabel('Menu').focus();
  follow(s, 'Terml Chart', [head, btn(4, 'OMDB AIRPORT'), btn(1, 'Menu'), btn(2, 'CLIPS')]);
  assert.strictEqual(s.window.document.activeElement, s.buttonByLabel('Menu'));
});

test('with focus following, a dialog that appears by itself leaves focus where it was', (t) => {
  const s = loadShell(t);
  follow(s, 'LOADSHEET', [btn(1, 'SET FUEL'), btn(2, 'SET ZFW')]);
  const zfw = s.buttonByLabel('SET ZFW');
  zfw.focus();   // reading, no press
  follow(s, 'LOADSHEET', [dialogItem(3, 'REFUEL: complete'), btn(4, 'OK'), btn(1, 'SET FUEL'), btn(2, 'SET ZFW')]);
  assert.strictEqual(s.window.document.activeElement, zfw);
});

// The flyPad's error notices: the pilot presses an error's Dismiss button and the next scrape no
// longer lists it. Removing the focused node would drop focus to <body> and the screen reader
// somewhere arbitrary; the shell moves it to the control that followed it, else the page heading.
const alertItem = (text, key) => ({ idx: 0, kind: 'alert', controlType: '', text, clickable: false, level: 0, live: 'assertive', disabled: false, key });
test('dismissing a focused notice moves focus to the next control, or the page heading', (t) => {
  const s = loadShell(t);
  const notice = [alertItem('Error: OFP airport is invalid', 'notice:1'), btn(100001, 'Dismiss: OFP airport is invalid', { key: 'notice-dismiss:1' })];
  s.render('Performance', notice.concat([btn(7, 'Calculate')]));
  s.buttonByLabel('Dismiss').focus();
  s.render('Performance', [btn(7, 'Calculate')]);
  assert.strictEqual(s.window.document.activeElement, s.buttonByLabel('Calculate'));

  s.render('Performance', notice);
  s.buttonByLabel('Dismiss').focus();
  s.render('Performance', []);
  assert.strictEqual(s.window.document.activeElement.id, 'pgttl');
});

// A focused unkeyed button whose label changes is rebuilt as a new node in the same place: focus
// goes to that rebuilt button, never to the control after it (Enter would then press the wrong one).
test('a focused button rebuilt by a label change keeps the focus in its place', (t) => {
  const s = loadShell(t);
  s.render('Ground', [btn(1, 'Back'), btn(2, 'GPU Connect'), btn(3, 'Next')]);
  s.buttonByLabel('GPU Connect').focus();
  s.render('Ground', [btn(1, 'Back'), btn(2, 'GPU Disconnect'), btn(3, 'Next')]);
  assert.strictEqual(s.window.document.activeElement, s.buttonByLabel('GPU Disconnect'));
});

// A notice at the top of the page going (a warning expiring, an error cleared by a retry) must not
// move the controls below it: a node moved by insertBefore loses the focus.
test('a notice going from above keeps the focus on the control the pilot is on', (t) => {
  const s = loadShell(t);
  const notice = [alertItem('Warning: Aircraft needs to be powered to load presets', 'notice:2')];
  s.render('Performance', notice.concat([btn(6, 'Clear'), btn(7, 'Calculate')]));
  const calc = s.buttonByLabel('Calculate');
  calc.focus();
  s.render('Performance', [btn(6, 'Clear'), btn(7, 'Calculate')]);
  assert.strictEqual(s.window.document.activeElement, calc);
});

// The removed control was the last one on the page: focus stays near it, on the control before it,
// never back at the top of the document.
test('a focused last control going moves the focus to the control before it', (t) => {
  const s = loadShell(t);
  s.render('Ground', [btn(1, 'Back'), btn(2, 'Catering'), btn(3, 'Fuel Truck')]);
  s.buttonByLabel('Fuel Truck').focus();
  s.render('Ground', [btn(1, 'Back'), btn(2, 'Catering')]);
  assert.strictEqual(s.window.document.activeElement, s.buttonByLabel('Catering'));
});

// The A350 tablet's Update Navdata goes once the update is in, and the control before it is Logout of Navigraph (2026-12-24):
// the focus goes to the status line of the field instead, which reads the new cycle.
test('a last button going under its settings status line moves the focus to that line, never to the button before it', (t) => {
  const s = loadShell(t);
  const status = (text) => ({ idx: 0, kind: 'static', controlType: '', text, clickable: false, level: 0, disabled: false, key: 'settings-status:NavData Management' });
  s.render('Settings', [btn(1, 'Logout of Navigraph'), status('NavData Management: Cycle: 2612 r1'), btn(2, 'Check AIRAC'), btn(3, 'Update Navdata')]);
  s.buttonByLabel('Update Navdata').focus();
  s.render('Settings', [btn(1, 'Logout of Navigraph'), status('NavData Management: Cycle: 2613 r1')]);
  assert.strictEqual(s.window.document.activeElement.textContent, 'NavData Management: Cycle: 2613 r1');
});

// Under the A350 tablet's PIN filter a chart unpinned leaves the list with its pin: the quiet press had no line left to say
// ", off" and the pilot heard nothing (live 2026-12-25).
test('a pin that leaves the list at the pilot\'s own press says that it is off', async (t) => {
  const s = loadShell(t);
  const row = (idx, name, on) => [btn(idx, name, { key: 'charts-chart:' + name, announceChange: true }),
    btn(idx + 1, 'Pin ' + name + ', ' + (on ? 'on' : 'off'), { key: 'charts-chart:pin:' + name, announceChange: true, quietPress: true })];
  s.render('Charts', row(1, 'ILS RWY 34L 21-3', true).concat(row(3, 'AIRPORT 20-9', true)));
  s.buttonByLabel('Pin ILS RWY 34L 21-3, on').focus();
  s.buttonByLabel('Pin ILS RWY 34L 21-3, on').click();
  s.render('Charts', row(1, 'AIRPORT 20-9', true));
  assert.strictEqual(await s.spoken(), 'Pin ILS RWY 34L 21-3, off');
  assert.strictEqual(s.window.document.activeElement, s.buttonByLabel('AIRPORT 20-9'));
});

test('a pin that leaves the list by itself, or with its page, says nothing', async (t) => {
  const s = loadShell(t);
  const pin = btn(1, 'Pin AIRPORT 20-9, on', { key: 'charts-chart:pin:AIRPORT 20-9', announceChange: true, quietPress: true });
  s.render('Charts', [pin, btn(2, 'Fit')]);
  const said = await s.spoken();
  s.render('Charts', [btn(1, 'Fit')]);
  assert.strictEqual(await s.spoken(), said);
});

// With no control before it that stays, a notice listed at the top in the same render is not the
// focused control's place: the control rebuilt there (same agent idx) keeps the focus, and a control
// that simply went hands it to the next one, never to the new notice's Dismiss button.
test('with nothing before it, a rebuilt first control keeps the focus over a new notice above it', (t) => {
  const s = loadShell(t);
  const notice = [alertItem('Error: Could not fetch airport', 'notice:3'), btn(100003, 'Dismiss: Could not fetch airport', { key: 'notice-dismiss:3' })];
  s.render('Ground', [btn(2, 'GPU Connect'), btn(3, 'Next')]);
  s.buttonByLabel('GPU Connect').focus();
  s.render('Ground', notice.concat([btn(2, 'GPU Disconnect'), btn(3, 'Next')]));
  assert.strictEqual(s.window.document.activeElement, s.buttonByLabel('GPU Disconnect'));

  s.render('Ground', [btn(5, 'Fuel Truck'), btn(6, 'Next')]);
  s.buttonByLabel('Fuel Truck').focus();
  s.render('Ground', notice.concat([btn(5, 'Next')]));    // the agent re-stamps Next as idx 5
  assert.strictEqual(s.window.document.activeElement, s.buttonByLabel('Next'));
});

// A control that stays but is moved by a re-sort loses the focus to insertBefore: it gets it back.
test('a focused control moved by a re-sort keeps the focus', (t) => {
  const s = loadShell(t);
  s.render('Ground', [btn(1, 'Catering'), btn(2, 'Baggage'), btn(3, 'Fuel Truck')]);
  const fuel = s.buttonByLabel('Fuel Truck');
  fuel.focus();
  s.render('Ground', [btn(1, 'Fuel Truck'), btn(2, 'Catering'), btn(3, 'Baggage')]);
  assert.strictEqual(s.buttonByLabel('Fuel Truck'), fuel, 'the node was rebuilt, not moved');
  assert.strictEqual(s.window.document.activeElement, fuel);
});

// ---- opt-in Enter-only edit box (item key commit = 'enter') ----
const fld = (idx, text, value, extra) => Object.assign({ idx, kind: 'field', controlType: 'text', text, value, clickable: false, level: 0, live: '', disabled: false }, extra || {});
const keydown = (win, el, k) => el.dispatchEvent(new win.KeyboardEvent('keydown', { key: k, bubbles: true, cancelable: true }));
const sets = (s) => s.posted.map((m) => JSON.parse(m)).filter((m) => m.type === 'set');
// The pilot typing: the box's text changes and the browser fires 'input', as a keystroke does (the Enter-only box counts only
// text typed since the shell last wrote it, so a test that sets the value without the event is no typing).
const typeIn = (win, box, v) => { box.value = v; box.dispatchEvent(new win.Event('input', { bubbles: true })); };

test('An_enter_only_box_posts_on_enter_only', (t) => {
  const s = loadShell(t);
  s.render('Fuel', [fld(3, 'Zero fuel weight', '100', { commit: 'enter' })]);
  const box = s.window.document.querySelector('input.in');
  typeIn(s.window, box, '250');
  box.dispatchEvent(new s.window.Event('change', { bubbles: true }));
  assert.strictEqual(sets(s).length, 0, 'change must not post');
  keydown(s.window, box, 'Enter');
  assert.deepStrictEqual(sets(s), [{ type: 'set', idx: '3', value: '250', controlType: 'text' }]);
});

test('Leaving_an_enter_only_box_restores_it', async (t) => {
  const s = loadShell(t);
  s.render('Fuel', [fld(3, 'Zero fuel weight', '100', { commit: 'enter' })]);
  const box = s.window.document.querySelector('input.in');
  typeIn(s.window, box, '250');
  box.dispatchEvent(new s.window.Event('blur'));
  assert.strictEqual(box.value, '100');
  assert.strictEqual(sets(s).length, 0);
  assert.strictEqual(await s.spoken(), 'Zero fuel weight not changed');
});

test('A_box_without_commit_posts_on_change_as_before', (t) => {
  const s = loadShell(t);
  s.render('Fuel', [fld(3, 'Zero fuel weight', '100')]);
  const box = s.window.document.querySelector('input.in');
  box.value = '250';
  box.dispatchEvent(new s.window.Event('change', { bubbles: true }));
  assert.deepStrictEqual(sets(s), [{ type: 'set', idx: '3', value: '250', controlType: 'text' }]);
  box.value = '260';
  box.dispatchEvent(new s.window.Event('blur'));
  assert.strictEqual(box.value, '260', 'no restore without commit');
});

// Left after Enter, before the read-back came: the box shows what the tablet shows (D2), its text before the typing, and says
// nothing (the set is on its way); the read-back's value then shows in it.
test('An_enter_only_box_left_before_the_read_back_shows_the_tablets_text_until_it_arrives', async (t) => {
  const s = loadShell(t);
  s.render('Fuel', [fld(3, 'Zero fuel weight', '100', { commit: 'enter' })]);
  const box = s.window.document.querySelector('input.in');
  typeIn(s.window, box, '250');
  keydown(s.window, box, 'Enter');
  assert.strictEqual(sets(s).length, 1);
  box.dispatchEvent(new s.window.Event('blur'));
  assert.strictEqual(box.value, '100');
  assert.strictEqual(await s.spoken(), 'EFB page: Fuel', 'only the page announce, nothing about the box');
  s.render('Fuel', [fld(3, 'Zero fuel weight', '250', { commit: 'enter' })]);
  assert.strictEqual(box.value, '250');
});

// The final review's I1. The read-back arrives while the pilot is still in the box (the normal case after Enter), in the tablet's
// own text: the Airport box upper-cases "kpdx". The box keeps the pilot's text while they are in it, and leaving it shows the
// tablet's text with nothing said: the runner said "Airport: KPDX", and "Airport not changed" after it would be wrong. A second
// Enter on the text the pilot typed types it again (the re-review's N1): the shell cannot tell a read-back from the push of a
// failed typing, and after a failure Enter is the pilot's retry.
test('An_enter_only_box_left_after_the_tablet_changed_the_text_shows_it_and_says_nothing', async (t) => {
  const s = loadShell(t);
  s.render('PERF calc', [fld(3, 'Airport', 'KSEA', { commit: 'enter' })]);
  const box = s.window.document.querySelector('input.in');
  box.focus();
  box.value = 'kpdx';
  box.dispatchEvent(new s.window.Event('input', { bubbles: true }));
  keydown(s.window, box, 'Enter');
  s.render('PERF calc', [fld(3, 'Airport', 'KPDX', { commit: 'enter' })]);
  assert.strictEqual(s.window.document.activeElement, box, 'the re-render kept the focus');
  assert.strictEqual(box.value, 'kpdx', 'the box the pilot is in is never written');
  keydown(s.window, box, 'Enter');
  assert.deepStrictEqual(sets(s).map((m) => m.value), ['kpdx', 'kpdx'], 'a second Enter on the typed text types it again');
  box.blur();
  assert.strictEqual(box.value, 'KPDX');
  assert.strictEqual(await s.spoken(), 'EFB page: PERF calc', 'only the page announce, nothing about the box');
});

// The tablet took none of it (Airport drops digits, so "k1" leaves KSEA): the window's next read shows the same value, so no new value
// arrives at all. Leaving the box shows the tablet's text again, and says nothing (the runner said what the tablet reads).
test('An_enter_only_box_whose_text_the_tablet_rejected_shows_the_tablets_text_on_leaving', async (t) => {
  const s = loadShell(t);
  s.render('PERF calc', [fld(3, 'Airport', 'KSEA', { commit: 'enter' })]);
  const box = s.window.document.querySelector('input.in');
  box.focus();
  box.value = 'k1';
  box.dispatchEvent(new s.window.Event('input', { bubbles: true }));
  keydown(s.window, box, 'Enter');
  s.render('PERF calc', [fld(3, 'Airport', 'KSEA', { commit: 'enter' })]);
  box.blur();
  assert.strictEqual(box.value, 'KSEA');
  assert.strictEqual(await s.spoken(), 'EFB page: PERF calc', 'only the page announce, nothing about the box');
  assert.strictEqual(sets(s).length, 1);
});

// A long text goes in several runs, and the window may read the box between them: a partial value arrives, then the final one (the
// scrub's made-up key, 44 characters: two runs). In the box throughout, the pilot leaves it showing the final value with nothing
// said; left between the two, it shows the partial one, silently, and follows the final one when it arrives.
const acarsKey = (v) => [fld(4, 'Sayintentions ACARS key', v, { commit: 'enter' })];
const longKey = 'MADEUPMADEUPMADEUPMADEUPMADEUPMADEUPMADEUPMA', partKey = longKey.slice(0, 40);

function enterLongKey(s) {
  s.render('AIRAC data', acarsKey(''));
  const box = s.window.document.querySelector('input.in');
  box.focus();
  box.value = longKey;
  box.dispatchEvent(new s.window.Event('input', { bubbles: true }));
  keydown(s.window, box, 'Enter');
  return box;
}

test('An_enter_only_box_takes_a_partial_value_then_the_final_one_while_the_pilot_is_in_it', async (t) => {
  const s = loadShell(t);
  const box = enterLongKey(s);
  s.render('AIRAC data', acarsKey(partKey));
  s.render('AIRAC data', acarsKey(longKey));
  box.blur();
  assert.strictEqual(box.value, longKey);
  assert.strictEqual(sets(s).length, 1);
  assert.strictEqual(await s.spoken(), 'EFB page: AIRAC data', 'only the page announce, nothing about the box');
});

test('An_enter_only_box_left_between_a_partial_value_and_the_final_one_follows_the_final_one', async (t) => {
  const s = loadShell(t);
  const box = enterLongKey(s);
  s.render('AIRAC data', acarsKey(partKey));
  box.blur();
  assert.strictEqual(box.value, partKey);
  s.render('AIRAC data', acarsKey(longKey));
  assert.strictEqual(box.value, longKey);
  assert.strictEqual(await s.spoken(), 'EFB page: AIRAC data', 'only the page announce, nothing about the box');
});

// Typing again after the read-back is a new edit: leaving the box without Enter then puts the tablet's text back and says so, as
// any edit left without Enter does.
test('Typing_again_after_the_read_back_is_a_new_edit_that_leaving_does_not_type', async (t) => {
  const s = loadShell(t);
  s.render('PERF calc', [fld(3, 'Airport', 'KSEA', { commit: 'enter' })]);
  const box = s.window.document.querySelector('input.in');
  box.focus();
  box.value = 'kpdx';
  box.dispatchEvent(new s.window.Event('input', { bubbles: true }));
  keydown(s.window, box, 'Enter');
  s.render('PERF calc', [fld(3, 'Airport', 'KPDX', { commit: 'enter' })]);
  box.value = 'KPDXY';
  box.dispatchEvent(new s.window.Event('input', { bubbles: true }));
  box.blur();
  assert.strictEqual(box.value, 'KPDX');
  assert.strictEqual(sets(s).length, 1);
  assert.strictEqual(await s.spoken(), 'Airport not changed');
});

// The re-review's N1. A typing that failed ("the tablet's keyboard did not come up", "not typed") leaves the item's value as it was,
// and the pilot's natural retry is Enter again on the text they typed: it types it again.
test('After_a_failed_typing_a_second_Enter_types_it_again', (t) => {
  const s = loadShell(t);
  s.render('PERF calc', [fld(3, 'Airport', 'KSEA', { commit: 'enter' })]);
  const box = s.window.document.querySelector('input.in');
  box.focus();
  typeIn(s.window, box, 'KPDX');
  keydown(s.window, box, 'Enter');
  s.render('PERF calc', [fld(3, 'Airport', 'KSEA', { commit: 'enter' })]);   // the failure's push: the value unchanged
  keydown(s.window, box, 'Enter');
  assert.deepStrictEqual(sets(s).map((m) => m.value), ['KPDX', 'KPDX']);
});

// The pilot sits in a box they have not typed in while BlueBird changes its value (PERF calc fills the runway length from the
// airport): the box shows the tablet's new value, Enter posts nothing (it would type the stale one back), and leaving says nothing.
test('An_untouched_box_the_pilot_is_in_follows_the_tablet_and_Enter_posts_nothing', async (t) => {
  const s = loadShell(t);
  s.render('PERF calc', [fld(4, 'Length (FT)', '3500', { commit: 'enter' })]);
  const box = s.window.document.querySelector('input.in');
  box.focus();
  s.render('PERF calc', [fld(4, 'Length (FT)', '4000', { commit: 'enter' })]);
  assert.strictEqual(box.value, '4000');
  keydown(s.window, box, 'Enter');
  assert.strictEqual(sets(s).length, 0);
  box.blur();
  assert.strictEqual(box.value, '4000');
  assert.strictEqual(await s.spoken(), 'EFB page: PERF calc', 'only the page announce, nothing about the box');
});

// Enter, then left before the read-back (the box shows the tablet's old text), then back in when the read-back arrives: the box shows
// the read-back, since nothing was typed since the shell wrote it, and Enter posts nothing (it would type the old text back over it).
test('Back_in_the_box_left_before_the_read_back_it_shows_the_read_back_and_Enter_posts_nothing', (t) => {
  const s = loadShell(t);
  s.render('PERF calc', [fld(3, 'Airport', 'KSEA', { commit: 'enter' })]);
  const box = s.window.document.querySelector('input.in');
  box.focus();
  typeIn(s.window, box, 'kpdx');
  keydown(s.window, box, 'Enter');
  box.blur();
  assert.strictEqual(box.value, 'KSEA');
  box.focus();
  s.render('PERF calc', [fld(3, 'Airport', 'KPDX', { commit: 'enter' })]);
  assert.strictEqual(box.value, 'KPDX');
  keydown(s.window, box, 'Enter');
  assert.deepStrictEqual(sets(s).map((m) => m.value), ['kpdx']);
});

// The final review's M6: nothing on an Enter-only box said that only Enter types it. It carries that as its accessible description
// (aria-description, which NVDA says after the box's name, role and value when it gets the focus); a box with no commit key, every
// other EFB's, carries none.
test('An_enter_only_box_says_that_Enter_types_it_and_another_box_says_nothing_more', (t) => {
  const s = loadShell(t);
  s.render('PERF calc', [fld(3, 'Airport', 'KSEA', { commit: 'enter' }), fld(4, 'Zero fuel weight', '100')]);
  const [enterOnly, other] = s.window.document.querySelectorAll('input.in');
  assert.strictEqual(enterOnly.getAttribute('aria-description'), 'Press Enter to type it on the tablet.');
  assert.strictEqual(enterOnly.getAttribute('aria-label'), 'Airport', 'the name stays the label alone');
  assert.strictEqual(other.getAttribute('aria-description'), null);
  assert.strictEqual(other.getAttribute('aria-describedby'), null);
});

// A reader whose Enter-only box sets something other than the tablet's typing (the in-sim toolbar's Weather time) gives its own
// sentence as commitHint; the box says that one instead of the tablet's, and its name stays the label alone.
test('An_enter_only_box_says_the_readers_own_hint_when_it_gives_one', (t) => {
  const s = loadShell(t);
  s.render('Panels', [fld(3, 'Local time, hours and minutes', '03:04', { commit: 'enter', commitHint: 'Press Enter to set it.' })]);
  const box = s.window.document.querySelector('input.in');
  assert.strictEqual(box.getAttribute('aria-description'), 'Press Enter to set it.');
  assert.strictEqual(box.getAttribute('aria-label'), 'Local time, hours and minutes', 'the name stays the label alone');
});

test('Enter_with_the_text_unchanged_posts_and_says_nothing', async (t) => {
  const s = loadShell(t);
  s.render('Fuel', [fld(3, 'Zero fuel weight', '100', { commit: 'enter' })]);
  const box = s.window.document.querySelector('input.in');
  keydown(s.window, box, 'Enter');
  assert.strictEqual(sets(s).length, 0);
  assert.strictEqual(await s.spoken(), 'EFB page: Fuel', 'only the page announce, nothing about the box');
});

// D4: the shell asks no question of its own, so every press is announced as "Activating" and posts a bare click, whatever
// the agent's item carries (an old `confirm` field is ignored).
test('a press says Activating and posts a click with no question', async (t) => {
  const s = loadShell(t);
  s.render('MAINTENANCE', [btn(5, 'DEPLOY/STOW RAT', { confirm: 'Deploy or stow the RAT now?' }), btn(6, 'Other')]);
  assert.strictEqual(await s.spoken(), 'EFB page: MAINTENANCE');
  const b = s.buttonByLabel('DEPLOY/STOW RAT');
  b.focus(); b.click();
  assert.strictEqual(await s.spoken(), 'Activating DEPLOY/STOW RAT');
  assert.deepStrictEqual(JSON.parse(s.posted[0]), { type: 'click', idx: '5' });
  const o = s.buttonByLabel('Other');
  o.focus(); o.click();
  assert.strictEqual(await s.spoken(), 'Activating Other');
  assert.deepStrictEqual(JSON.parse(s.posted[1]), { type: 'click', idx: '6' });
});

// Review of PR 364: window.__setWaiting puts the window's waiting line (with the sim's refusal reason)
// in place before the tablet's first content, and must never touch the page once content has rendered,
// or a late push would overwrite the first text line of the real tablet.
test('the waiting line changes before the first render and never after it', (t) => {
  const s = loadShell(t);
  const first = () => s.window.document.querySelector('#list p.txt');
  assert.strictEqual(first().textContent, 'Waiting for the EFB…', 'the page\'s own initial line');
  s.window.__setWaiting('Waiting for the EFB. The simulator keeps closing the connection; another program may be using it.');
  assert.strictEqual(first().textContent, 'Waiting for the EFB. The simulator keeps closing the connection; another program may be using it.');
  s.render('Dashboard', [{ idx: 1, kind: 'text', controlType: '', text: 'Flight plan loaded', clickable: false, level: 0, live: '', disabled: false }]);
  assert.strictEqual(first().textContent, 'Flight plan loaded');
  s.window.__setWaiting('Waiting for the EFB…');
  assert.strictEqual(first().textContent, 'Flight plan loaded', 'a waiting line pushed after the render changed the content');
  assert.strictEqual(s.window.document.querySelectorAll('#list p.txt').length, 1);
});

// The gate (an OIS whose screen is off): while closed the window renders its line and at most one button as a page named ''
// with payload.gate; when it opens, the page is announced again ONCE although it is the page the window showed before it
// closed. Without payload.gate a blank page name changes nothing about what is announced: every other window behaves as before.
const gpara = (idx, text) => ({ idx, kind: 'text', controlType: '', text, clickable: false, level: 0, live: '', disabled: false });

test('A_gate_that_opens_reads_the_page_again_once', async (t) => {
  const s = loadShell(t);
  s.render('OFP', [gpara(1,'Routing')]);
  assert.strictEqual(await s.spoken(), 'EFB page: OFP');
  s.window.document.getElementById('live').textContent = '';
  s.window.__render({ page: '', items: [gpara(-1, 'Screen off'), btn(-70001, 'Turn the screen on')], gate: true });
  assert.deepStrictEqual([...s.window.document.querySelectorAll('#list > *')].map((n) => n.textContent),
    ['Screen off', 'Turn the screen on'], 'the page is withheld from the document');
  assert.strictEqual(await s.spoken(), '', 'closing says nothing through the page; the app speaks the gate line');
  s.render('OFP', [gpara(1,'Routing')]);
  assert.strictEqual(await s.spoken(), 'EFB page: OFP', 'the page is read again when the gate opens');
  assert.deepStrictEqual([...s.window.document.querySelectorAll('#list > *')].map((n) => n.textContent), ['Routing']);
});

test('A_blank_page_name_without_a_gate_announces_nothing_new', async (t) => {
  const s = loadShell(t);
  s.render('OFP', [gpara(1,'Routing')]);
  await s.spoken();
  s.window.document.getElementById('live').textContent = '';
  s.render('', [gpara(1,'x')]);
  assert.strictEqual(await s.spoken(), '', 'a render with no gate flag and no page says nothing');
  s.render('OFP', [gpara(1,'Routing')]);
  assert.strictEqual(await s.spoken(), '', 'the same page again is not a new page');
});

// The A350's final review 3, I2 with M1 and M3: one rule for a secret box (only the A350's OIS and tablet agents flag one). It sends
// only text typed since it took the focus, never an empty one, so Enter on it untouched keeps the stored credential; whether the typed
// text is secret is decided when it is typed, from the box it was typed into, and travels with the set (secret: true) so the agent
// never quotes it. A set from any other box posts exactly what it did. Values are made up.
const SECRET = 'MADEUP-7Q4Z';

// A secret set carries the label of the box it was typed into (as the window names it, without its ", <length>"), so the window can say "<label> was not taken"
// when the newest push no longer holds that box (FbwEfbForm.SetRefusal). Enter in a secret box that sends nothing says
// "<label> not changed" once, the label alone (never a value, never a length): the screen reader says nothing on Enter.
const liveCleared = (s) => { s.window.document.getElementById('live').textContent = ''; };

test('A_tablet_secret_box_sends_only_text_typed_and_never_an_empty_one', async (t) => {
  const s = loadShell(t);
  s.render('Settings', [fld(5, 'SimBrief User ID, 7 characters', '', { commit: 'enter', secret: true, key: 'field:SimBrief User ID' })]);
  const box = s.window.document.querySelector('input.in');
  box.focus();
  await s.spoken(); liveCleared(s);
  keydown(s.window, box, 'Enter');
  assert.strictEqual(sets(s).length, 0, 'Enter with nothing typed sends nothing');
  assert.strictEqual(await s.spoken(), 'SimBrief User ID not changed');
  typeIn(s.window, box, SECRET);
  typeIn(s.window, box, '');
  liveCleared(s);
  keydown(s.window, box, 'Enter');
  assert.strictEqual(sets(s).length, 0, 'text typed and erased empties no credential');
  assert.strictEqual(await s.spoken(), 'SimBrief User ID not changed');
  typeIn(s.window, box, SECRET);
  liveCleared(s);
  keydown(s.window, box, 'Enter');
  assert.deepStrictEqual(sets(s), [{ type: 'set', idx: '5', value: SECRET, controlType: 'text', secret: true, label: 'SimBrief User ID' }]);
  assert.strictEqual(await s.spoken(), '', 'a box typed into sends, and says nothing');
});

test('An_ois_secret_box_holding_its_masked_value_sends_nothing_untouched', async (t) => {
  const s = loadShell(t);
  s.render('Options', [field(8, 'HOPPIE LOGON, 4 characters', 'ABCD', { key: 'field:HOPPIE LOGON', secret: true })]);
  const box = s.window.document.querySelector('#list input');
  box.focus();
  await s.spoken(); liveCleared(s);
  keydown(s.window, box, 'Enter');
  box.dispatchEvent(new s.window.Event('change', { bubbles: true }));
  assert.strictEqual(sets(s).length, 0, 'an untouched secret box sends nothing');
  assert.strictEqual(await s.spoken(), 'HOPPIE LOGON not changed', 'Enter says it, the change event does not');
  typeIn(s.window, box, '');
  keydown(s.window, box, 'Enter');
  assert.strictEqual(sets(s).length, 0, 'an emptied secret box sends nothing');
  assert.strictEqual(await s.spoken(), 'HOPPIE LOGON not changed');
  typeIn(s.window, box, 'WXYZ');
  liveCleared(s);
  keydown(s.window, box, 'Enter');
  assert.deepStrictEqual(sets(s), [{ type: 'set', idx: '8', value: 'WXYZ', controlType: 'text', secret: true, label: 'HOPPIE LOGON' }]);
  assert.strictEqual(await s.spoken(), '');
  // Typed since it took the focus: back in the box with nothing new typed, Enter sends nothing again.
  box.blur(); box.focus();
  keydown(s.window, box, 'Enter');
  assert.strictEqual(sets(s).length, 1);
});

test('A_value_typed_into_a_secret_box_stays_secret_when_the_box_is_re_rendered_plain', (t) => {
  const s = loadShell(t);
  s.render('Settings', [fld(5, 'Hoppie Callsign, empty', '', { commit: 'enter', secret: true, key: 'field:Box' })]);
  const box = s.window.document.querySelector('input.in');
  box.focus();
  typeIn(s.window, box, SECRET);
  // A push between the typing and Enter has the index name a plain box now: the set still says secret and names the box typed into.
  s.render('Settings', [fld(6, 'Autosave Interval [m]', '20', { commit: 'enter', key: 'field:Box' })]);
  keydown(s.window, box, 'Enter');
  assert.deepStrictEqual(sets(s), [{ type: 'set', idx: '6', value: SECRET, controlType: 'text', secret: true, label: 'Hoppie Callsign' }]);
});

test('A_plain_box_posts_no_secret_flag', (t) => {
  const s = loadShell(t);
  s.render('Fuel', [fld(3, 'Zero fuel weight', '100', { commit: 'enter' }), fld(4, 'Block fuel', '9')]);
  const [a, b] = s.window.document.querySelectorAll('input.in');
  typeIn(s.window, a, '');
  keydown(s.window, a, 'Enter');
  keydown(s.window, b, 'Enter');
  assert.deepStrictEqual(sets(s), [{ type: 'set', idx: '3', value: '', controlType: 'text' }, { type: 'set', idx: '4', value: '9', controlType: 'text' }]);
});

// The A350's fix wave of 2026-12-20, item 12 (owner check 54): a protected box's name carries its length without the word "hidden"
// (the screen reader already calls a password box protected). The label the window says in "<label> not changed" and sends with a
// secret set is the name without that length.
test('A_protected_box_is_named_by_label_and_length_and_says_its_label_alone', async (t) => {
  const s = loadShell(t);
  for (const [name, label] of [['SimBrief User ID, 13 characters', 'SimBrief User ID'], ['Hoppie Callsign, 1 character', 'Hoppie Callsign'],
    ['Say Intentions, empty', 'Say Intentions']]) {
    s.render('Settings', [fld(5, name, '', { commit: 'enter', secret: true, key: 'field:' + label })]);
    const box = s.window.document.querySelector('input.in');
    assert.strictEqual(box.type, 'password');
    assert.strictEqual(box.getAttribute('aria-label'), name);
    box.blur(); box.focus();
    await s.spoken(); liveCleared(s);
    keydown(s.window, box, 'Enter');
    assert.strictEqual(await s.spoken(), label + ' not changed');
    typeIn(s.window, box, SECRET);
    keydown(s.window, box, 'Enter');
    assert.deepStrictEqual(sets(s).pop(), { type: 'set', idx: '5', value: SECRET, controlType: 'text', secret: true, label });
  }
});

// The same label alone when the pilot types into a protected Enter-only box and leaves it without Enter: never the length its name
// carries, and the name the box has NOW (its node lives on while the tablet's Streamer Mode turns it protected or plain).
test('A_protected_box_left_with_unsent_text_says_its_label_alone', async (t) => {
  const s = loadShell(t);
  s.render('Settings', [fld(5, 'SimBrief User ID, 13 characters', '', { commit: 'enter', secret: true, key: 'field:SimBrief User ID' })]);
  const box = s.window.document.querySelector('input.in');
  box.focus();
  await s.spoken(); liveCleared(s);
  typeIn(s.window, box, SECRET);
  box.blur();
  assert.strictEqual(await s.spoken(), 'SimBrief User ID not changed');
  assert.strictEqual(box.value, '');
  assert.strictEqual(sets(s).length, 0);
  // Built protected, read in plain since: the name it has now, without the length it had.
  s.render('Settings', [fld(5, 'SimBrief User ID', 'TESTVALUE12345', { commit: 'enter', sensitive: true, key: 'field:SimBrief User ID' })]);
  assert.strictEqual(s.window.document.querySelector('input.in'), box);
  box.focus();
  await s.spoken(); liveCleared(s);
  typeIn(s.window, box, 'TESTVALUE99999');
  box.blur();
  assert.strictEqual(await s.spoken(), 'SimBrief User ID not changed');
  assert.strictEqual(box.value, 'TESTVALUE12345');
});

// Item 13 (owner check 54): the tablet's account boxes follow its own Streamer Mode. With it off the agent sends such a box in plain
// and flags it `sensitive`: the window shows and reads its value as any other box's, a set from it still travels as a secret set
// (flag and label, so no notice or confirmation ever quotes it), and the page's own speech never holds the value. The value is made up.
const ACCOUNT = 'TESTVALUE12345';
const accountBox = (idx, value, extra) => fld(idx, 'SimBrief User ID', value, Object.assign({ commit: 'enter', sensitive: true, key: 'field:SimBrief User ID' }, extra || {}));

test('An_account_box_in_plain_shows_its_value_and_sends_a_secret_set', async (t) => {
  const s = loadShell(t);
  const heard = [];
  new s.window.MutationObserver(() => heard.push(s.window.document.getElementById('live').textContent))
    .observe(s.window.document.getElementById('live'), { childList: true, characterData: true, subtree: true });
  s.render('Settings', [accountBox(5, ACCOUNT)]);
  const box = s.window.document.querySelector('input.in');
  assert.strictEqual(box.type, 'text', 'read as any other box');
  assert.strictEqual(box.value, ACCOUNT);
  assert.strictEqual(box.getAttribute('aria-label'), 'SimBrief User ID');
  assert.strictEqual(box.getAttribute('autocomplete'), 'off');
  // Enter with nothing typed sends nothing and says nothing, as in any Enter-only box.
  box.focus();
  await s.spoken(); liveCleared(s);
  keydown(s.window, box, 'Enter');
  assert.strictEqual(sets(s).length, 0);
  assert.strictEqual(await s.spoken(), '');
  // Typed text goes as a secret set, naming the box it was typed into.
  typeIn(s.window, box, 'TESTVALUE99999');
  keydown(s.window, box, 'Enter');
  assert.deepStrictEqual(sets(s), [{ type: 'set', idx: '5', value: 'TESTVALUE99999', controlType: 'text', secret: true, label: 'SimBrief User ID' }]);
  // The value is shown, so the pilot can clear it on purpose, as a sighted pilot clears the tablet's box.
  s.render('Settings', [accountBox(5, 'TESTVALUE99999')]);
  typeIn(s.window, box, '');
  keydown(s.window, box, 'Enter');
  assert.deepStrictEqual(sets(s)[1], { type: 'set', idx: '5', value: '', controlType: 'text', secret: true, label: 'SimBrief User ID' });
  // Typed and left without Enter: the label alone is said.
  typeIn(s.window, box, 'TESTVALUE00000');
  box.blur();
  assert.strictEqual(await s.spoken(), 'SimBrief User ID not changed');
  assert.ok(!heard.some((h) => /TESTVALUE/.test(h)), 'the page said an account value: ' + heard.join(' | '));
});

test('An_account_box_follows_streamer_mode_on_its_own_node', (t) => {
  const s = loadShell(t);
  s.render('Settings', [accountBox(5, ACCOUNT)]);
  const box = s.window.document.querySelector('input.in');
  // Streamer Mode turned on: the same node becomes a password box and what it showed is gone.
  s.render('Settings', [fld(5, 'SimBrief User ID, 14 characters', '', { commit: 'enter', secret: true, key: 'field:SimBrief User ID' })]);
  assert.strictEqual(s.window.document.querySelector('input.in'), box, 'the box was rebuilt');
  assert.strictEqual(box.type, 'password');
  assert.strictEqual(box.value, '');
  assert.strictEqual(box.getAttribute('aria-label'), 'SimBrief User ID, 14 characters');
  // Protected again: Enter untouched sends nothing.
  box.focus();
  keydown(s.window, box, 'Enter');
  assert.strictEqual(sets(s).length, 0);
  // And off again: plain, its value shown.
  box.blur();
  s.render('Settings', [accountBox(5, ACCOUNT)]);
  assert.strictEqual(box.type, 'text');
  assert.strictEqual(box.value, ACCOUNT);
  box.focus();
  typeIn(s.window, box, 'TESTVALUE99999');
  keydown(s.window, box, 'Enter');
  assert.deepStrictEqual(sets(s), [{ type: 'set', idx: '5', value: 'TESTVALUE99999', controlType: 'text', secret: true, label: 'SimBrief User ID' }]);
});

test('Text_typed_into_an_account_box_stays_a_secret_set_when_the_index_names_another_box', (t) => {
  const s = loadShell(t);
  s.render('Settings', [accountBox(5, ACCOUNT, { key: 'field:Box' })]);
  const box = s.window.document.querySelector('input.in');
  box.focus();
  typeIn(s.window, box, 'TESTVALUE99999');
  s.render('Settings', [fld(6, 'Autosave Interval [m]', '20', { commit: 'enter', key: 'field:Box' })]);
  keydown(s.window, box, 'Enter');
  assert.deepStrictEqual(sets(s), [{ type: 'set', idx: '6', value: 'TESTVALUE99999', controlType: 'text', secret: true, label: 'SimBrief User ID' }]);
});

// Item 9 (owner check 39): the tablet agent reads a control's hover text into its line; around the pilot's own press the window says
// the line without it (the agent's `pressText`: the control's name and state). The line itself keeps the hover text. A control
// without `pressText` (every other reader's) is said as before, which the tests at the top of this file pin.
const TIP = 'Keeps the cabin light levels and colour from your last flight.';
const cabin = (state, extra) => btn(7, 'Cabin Lights Persistence, ' + state + '. ' + TIP,
  Object.assign({ announceChange: true, key: 'switch:Cabin Lights Persistence', pressText: 'Cabin Lights Persistence, ' + state }, extra || {}));

test('A_press_says_the_name_and_the_new_state_only_never_the_hover_text', async (t) => {
  const s = loadShell(t);
  s.render('Settings', [cabin('off')]);
  assert.strictEqual(await s.spoken(), 'EFB page: Settings');
  const b = s.buttonByLabel('Cabin Lights Persistence');
  assert.strictEqual(b.textContent, 'Cabin Lights Persistence, off. ' + TIP, 'the hover text stays in the control\'s line');
  b.focus(); b.click();
  assert.strictEqual(await s.spoken(), 'Activating Cabin Lights Persistence, off');
  s.render('Settings', [cabin('on')]);
  assert.strictEqual(s.buttonByLabel('Cabin Lights Persistence'), b, 'the switch was rebuilt instead of patched');
  assert.strictEqual(b.textContent, 'Cabin Lights Persistence, on. ' + TIP);
  assert.strictEqual(await s.spoken(), 'Cabin Lights Persistence, on');
  // Pressed again, the press echo follows the new state.
  b.click();
  assert.strictEqual(await s.spoken(), 'Activating Cabin Lights Persistence, on');
});

test('A_press_that_changes_only_the_hover_text_says_no_state_again', async (t) => {
  const s = loadShell(t);
  s.render('Settings', [cabin('off')]);
  const b = s.buttonByLabel('Cabin Lights Persistence');
  b.focus(); b.click();
  assert.strictEqual(await s.spoken(), 'Activating Cabin Lights Persistence, off');
  s.render('Settings', [btn(7, 'Cabin Lights Persistence, off. Another hover text.',
    { announceChange: true, key: 'switch:Cabin Lights Persistence', pressText: 'Cabin Lights Persistence, off' })]);
  assert.strictEqual(b.textContent, 'Cabin Lights Persistence, off. Another hover text.');
  assert.strictEqual(await s.spoken(), 'Activating Cabin Lights Persistence, off', 'an unchanged name and state was said again');
});

test('A_press_text_that_appears_or_goes_with_the_hover_text_still_says_the_new_state', async (t) => {
  const s = loadShell(t);
  // No hover text before the press (no pressText), one after it.
  s.render('Settings', [btn(7, 'Cabin Lights Persistence, off', { announceChange: true, key: 'switch:Cabin Lights Persistence' })]);
  const b = s.buttonByLabel('Cabin Lights Persistence');
  b.focus(); b.click();
  assert.strictEqual(await s.spoken(), 'Activating Cabin Lights Persistence, off');
  s.render('Settings', [cabin('on')]);
  assert.strictEqual(await s.spoken(), 'Cabin Lights Persistence, on');
  // And gone again after the next press: the plain label is the name and state.
  b.click();
  assert.strictEqual(await s.spoken(), 'Activating Cabin Lights Persistence, on');
  s.render('Settings', [btn(7, 'Cabin Lights Persistence, off', { announceChange: true, key: 'switch:Cabin Lights Persistence' })]);
  assert.strictEqual(await s.spoken(), 'Cabin Lights Persistence, off');
  b.click();
  assert.strictEqual(await s.spoken(), 'Activating Cabin Lights Persistence, off');
});

test('A_greyed_control_with_a_press_text_says_it_dimmed_after_the_press_that_greyed_it', async (t) => {
  const s = loadShell(t);
  s.render('Settings', [cabin('off')]);
  const b = s.buttonByLabel('Cabin Lights Persistence');
  b.focus(); b.click();
  await s.spoken();
  s.render('Settings', [btn(7, 'Cabin Lights Persistence, on, Option managed by livery',
    { announceChange: true, disabled: true, key: 'switch:Cabin Lights Persistence', pressText: 'Cabin Lights Persistence, on' })]);
  assert.strictEqual(b.textContent, 'Cabin Lights Persistence, on, Option managed by livery, dimmed');
  assert.strictEqual(await s.spoken(), 'Cabin Lights Persistence, on, dimmed');
});

// The owner, owner check 69 (2026-12-20): "Drop it on switches". A switch of the A350's tablet says its read-back after a press
// and nothing at the press itself (quietPress: only that reader's switches carry it); a plain key, which has no read-back, and
// every other reader's control keep the echo.
const quietCabin = (state, extra) => cabin(state, Object.assign({ quietPress: true }, extra || {}));

test('A_switch_with_a_quiet_press_says_only_its_read_back', async (t) => {
  const s = loadShell(t);
  s.render('Settings', [quietCabin('off')]);
  assert.strictEqual(await s.spoken(), 'EFB page: Settings');
  const b = s.buttonByLabel('Cabin Lights Persistence');
  b.focus(); b.click();
  assert.strictEqual(await s.spoken(), 'EFB page: Settings', 'the press itself was echoed');
  assert.deepStrictEqual(s.posted, [JSON.stringify({ type: 'click', idx: '7' })], 'the press was not sent');
  s.render('Settings', [quietCabin('on')]);
  assert.strictEqual(b.textContent, 'Cabin Lights Persistence, on. ' + TIP);
  assert.strictEqual(await s.spoken(), 'Cabin Lights Persistence, on');
  // And back: the read-back alone again.
  b.click();
  assert.strictEqual(await s.spoken(), 'Cabin Lights Persistence, on');
  s.render('Settings', [quietCabin('off')]);
  assert.strictEqual(await s.spoken(), 'Cabin Lights Persistence, off');
});

test('A_dimmed_switch_with_a_quiet_press_still_says_unavailable', async (t) => {
  const s = loadShell(t);
  s.render('Settings', [quietCabin('on', { disabled: true })]);
  const b = s.buttonByLabel('Cabin Lights Persistence');
  b.focus(); b.click();
  assert.strictEqual(await s.spoken(), 'Unavailable');
  assert.deepStrictEqual(s.posted, [], 'the refused press posted a command');
});

test('A_quiet_press_comes_and_goes_with_the_readers_word', async (t) => {
  const s = loadShell(t);
  s.render('Settings', [cabin('off')]);
  const b = s.buttonByLabel('Cabin Lights Persistence');
  b.focus();
  // The reader starts to mark it: the same node, patched, is quiet from then on.
  s.render('Settings', [quietCabin('off')]);
  assert.strictEqual(s.buttonByLabel('Cabin Lights Persistence'), b, 'the switch was rebuilt instead of patched');
  await s.spoken();
  b.click();
  assert.strictEqual(await s.spoken(), 'EFB page: Settings');
  // And stops: the echo is back.
  s.render('Settings', [cabin('off')]);
  b.click();
  assert.strictEqual(await s.spoken(), 'Activating Cabin Lights Persistence, off');
});

test('A_plain_key_beside_a_quiet_switch_keeps_its_press_echo', async (t) => {
  const s = loadShell(t);
  s.render('Settings', [quietCabin('off'), btn(8, 'Reset Settings')]);
  const key = s.buttonByLabel('Reset Settings');
  key.focus(); key.click();
  assert.strictEqual(await s.spoken(), 'Activating Reset Settings');
});

// Item 14 (owner check 50): a word said after a list's value (the tablet's "armed" or "active" on a failure). It is in the shown
// text of the option that is the list's value, never in any option's value: a pick posts the mode alone.
const MODES = ['Disabled', 'Instant', 'Dynamic'];
const optionsOf = (sel) => [...sel.options].map((o) => [o.value, o.textContent]);

test('A_list_says_its_value_note_after_its_value_and_a_pick_posts_the_value_alone', (t) => {
  const s = loadShell(t);
  s.render('Failures', [choice(4, 'GEN 1A FAULT', 'Dynamic', MODES, { key: 'dropdown:GEN 1A FAULT', valueNote: 'armed' }),
    choice(5, 'GEN 1B FAULT', 'Disabled', MODES, { key: 'dropdown:GEN 1B FAULT' })]);
  const gen = selectOf(s, 'GEN 1A FAULT');
  assert.strictEqual(gen.getAttribute('aria-label'), 'GEN 1A FAULT', 'the mark is no part of the name');
  assert.strictEqual(gen.value, 'Dynamic');
  assert.strictEqual(gen.options[gen.selectedIndex].textContent, 'Dynamic, armed');
  assert.deepStrictEqual(optionsOf(gen), [['Disabled', 'Disabled'], ['Instant', 'Instant'], ['Dynamic', 'Dynamic, armed']]);
  assert.deepStrictEqual(optionsOf(selectOf(s, 'GEN 1B FAULT')), MODES.map((m) => [m, m]), 'a list without a note is as before');
  // A pick posts the mode alone, also the marked one picked again.
  gen.value = 'Instant'; gen.dispatchEvent(new s.window.Event('change', { bubbles: true }));
  gen.value = 'Dynamic'; gen.dispatchEvent(new s.window.Event('change', { bubbles: true }));
  assert.deepStrictEqual(sets(s), [{ type: 'set', idx: '4', value: 'Instant', controlType: 'select' }, { type: 'set', idx: '4', value: 'Dynamic', controlType: 'select' }]);
  // The failure fires: the same node, the mark following the value.
  s.render('Failures', [choice(4, 'GEN 1A FAULT', 'Instant', MODES, { key: 'dropdown:GEN 1A FAULT', valueNote: 'active' }),
    choice(5, 'GEN 1B FAULT', 'Disabled', MODES, { key: 'dropdown:GEN 1B FAULT' })]);
  assert.strictEqual(selectOf(s, 'GEN 1A FAULT'), gen, 'the list was rebuilt');
  assert.strictEqual(gen.value, 'Instant');
  assert.deepStrictEqual(optionsOf(gen), [['Disabled', 'Disabled'], ['Instant', 'Instant, active'], ['Dynamic', 'Dynamic']]);
  // The mark gone: the plain modes again.
  s.render('Failures', [choice(4, 'GEN 1A FAULT', 'Disabled', MODES, { key: 'dropdown:GEN 1A FAULT' }),
    choice(5, 'GEN 1B FAULT', 'Disabled', MODES, { key: 'dropdown:GEN 1B FAULT' })]);
  assert.deepStrictEqual(optionsOf(gen), MODES.map((m) => [m, m]));
});

test('A_list_whose_value_is_none_of_its_options_says_the_note_after_that_value', (t) => {
  const s = loadShell(t);
  s.render('Failures', [choice(4, 'ENG 1 FAIL', 'Dynamic', ['Disabled'], { key: 'dropdown:ENG 1 FAIL', valueNote: 'active' })]);
  const eng = selectOf(s, 'ENG 1 FAIL');
  assert.deepStrictEqual(optionsOf(eng), [['Dynamic', 'Dynamic, active'], ['Disabled', 'Disabled']]);
  assert.strictEqual(eng.options[0].disabled, true);
});

// Review of PR 392: the A350's three agents number their items from 1 again on every full read, so their windows ask (checkKey)
// for the item's key with each press and set, and the agent acts only on the item of that key. No other window asks for it.
test('a window that checks its presses gets the key of the item pressed or set, and no other window does', (t) => {
  const s = loadShell(t);
  const items = (from) => [btn(from + 1, 'Back', { key: 'header:back' }),
    choice(from + 2, 'Mode', 'A', ['A', 'B'], { key: 'dropdown:Mode' }),
    { idx: from + 3, kind: '', controlType: 'checkbox', text: 'Chocks', value: 'false', key: 'check:Chocks' },
    { idx: from + 4, kind: '', controlType: 'range', text: 'Brightness', value: '20', min: 0, max: 100, step: 1, key: 'slider:Brightness' },
    { idx: from + 5, kind: '', controlType: 'text', text: 'ICAO', value: '', key: 'field:ICAO' },
    btn(from + 6, 'No key')];
  const act = () => {
    s.posted.length = 0;
    const change = (el) => el.dispatchEvent(new s.window.Event('change', { bubbles: true }));
    s.buttonByLabel('Back').click();
    const sel = selectOf(s, 'Mode'); sel.value = 'B'; change(sel);
    const box = s.window.document.querySelector('input[type=checkbox]'); box.checked = !box.checked; change(box);
    const rng = s.window.document.querySelector('input[type=range]'); rng.value = '60'; change(rng);
    const txt = s.window.document.querySelector('input[type=text]'); txt.value = 'EDDF'; change(txt);
    s.buttonByLabel('No key').click();
    return s.posted.map((p) => JSON.parse(p)).map((m) => [m.idx, m.key]);
  };
  const keys = ['header:back', 'dropdown:Mode', 'check:Chocks', 'slider:Brightness', 'field:ICAO', undefined];
  s.window.__render({ page: 'P', items: items(0), checkKey: true });
  assert.deepStrictEqual(act(), keys.map((k, i) => [String(i + 1), k]));
  // The same nodes, numbered again.
  s.window.__render({ page: 'P', items: items(10), checkKey: true });
  assert.deepStrictEqual(act(), keys.map((k, i) => [String(i + 11), k]));
  // A window that does not ask posts exactly what it did.
  s.render('P', items(0));
  assert.deepStrictEqual(act(), keys.map((k, i) => [String(i + 1), undefined]));
});
