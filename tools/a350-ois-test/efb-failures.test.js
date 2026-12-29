const { test } = require('node:test');
const assert = require('node:assert');
const { load } = require('./run');

// Plan v2-08 Task 7: Failures & Situations (page-failure). The chapters are a tab row (Situations, ATA 21 ... ATA 70); the ECAM
// failures block (the dynamic failure chance, Reset, Set all ATAs) sits under it; only the open chapter is read, its name a level 2
// heading, each failure a list with its mode as the tablet shows it (Disabled, Instant, Dynamic). Situations: each its name (level
// 3), its description and its choice. The expected lists were read against each fixture's markup.
const shape = e => (e.kind === 'heading' ? 'h' + e.level : (e.controlType || (e.kind === 'static' ? 'line' : e.kind)));
const open = (fixture, before) => {
  const { A, window } = load(fixture, { agent: 'efb', before });
  const scrape = () => JSON.parse(A.scrape()).elements;
  return { A, window, scrape, els: scrape() };
};
const row = e => [shape(e), e.text].concat(e.controlType === 'select' ? [e.value, e.options.join('/')] : e.controlType === 'range' ? [e.value] : []);
const byKey = (els, key) => els.find(e => e.key === key);
const stamped = (window, el) => window.document.querySelector('[data-a350-efb-idx="' + el.idx + '"]');
const PRESS = ['mouseenter', 'mouseover', 'mousedown', 'mouseup', 'click'];

const CHAPTERS = ['Situations', 'ATA 21 - Air Conditioning', 'ATA 22 - Auto Flight System', 'ATA 23 - Communications', 'ATA 24 - Electrical Power',
  'ATA 26 - Fire Protection', 'ATA 27 - Flight Controls', 'ATA 28 - Fuel', 'ATA 29 - Hydraulic System', 'ATA 30 - Ice and Rain Protection',
  'ATA 31 - Indicating/Recording', 'ATA 34 - Navigation', 'ATA 36 - Bleed Air', 'ATA 49 - Auxiliary Power Unit (APU)', 'ATA 70 - Engines'];
const TOP = picked => [['h1', 'Failures & Situations'], ['button', 'Back'], ['button', 'Notifications'], ['button', 'Quick menu']]
  .concat(CHAPTERS.map(c => ['button', c + (c === picked ? ' (selected)' : '')]))
  .concat([['h2', 'ECAM Failures'], ['range', 'Dynamic failure chance per flight: 10%', '10'], ['button', 'Reset'], ['button', 'Set all ATAs to dynamic']]);

const situation = (name, desc, options) => [['h3', name], ['line', desc], ['select', name, 'Disabled', options]];
const SITUATIONS = [['h2', 'Situations']].concat(
  situation('GPS Jamming', 'Real World will use positional data to enable GPS jamming based on real world reports of GPS jamming.', 'Disabled/Instant/Real World'),
  situation('Close Ash Encounter', 'Simulate aircraft contamination due to entering an ash cloud, the cloud appears 1 NM ahead of current heading', 'Disabled/Dynamic'),
  situation('Ash Encounter', 'Simulate aircraft contamination due to entering an ash cloud, the cloud appears randomly between 92 and 200 NM ahead of current heading', 'Disabled/Dynamic'),
  situation('Engine 1 or 2 Oil Leak', 'Simulate an oil leak on a single (random) engine', 'Disabled/Instant/Dynamic'),
  situation('Engine 1 or 2 Hi N1 Vib', 'Simulate high N1 vibration on a single (random) engine', 'Disabled/Dynamic'),
  situation('Engine 1 or 2 Hi N2 Vib', 'Simulate high N2 vibration on a single (random) engine', 'Disabled/Dynamic'),
  situation('Engine 1 or 2 Hi N3 Vib', 'Simulate high N3 vibration on a single (random) engine', 'Disabled/Dynamic'),
  situation('Birdstrike', 'Simulate the failure of a single (random) engine due to a bird strike', 'Disabled/Dynamic'),
  situation('Dual Engine Failure', 'Simulate the failure of both engines', 'Disabled/Dynamic'),
  situation('Depressurization', 'Simulate a cabin depressurisation event', 'Disabled/Dynamic'));

const ATA24 = ['DC 1 BUS FAULT', 'DC 2 BUS FAULT', 'AC 1A BUS FAULT', 'AC 1B BUS FAULT', 'AC 2A BUS FAULT', 'AC 2B BUS FAULT', 'AC EMER 1 BUS FAULT',
  'AC EMER 2 BUS FAULT', 'AC 1A 115 BUS FAULT', 'AC 1A 230 BUS FAULT', 'AC 1B 115 BUS FAULT', 'AC 1B 230 BUS FAULT', 'AC 2A 115 BUS FAULT',
  'AC 2A 230 BUS FAULT', 'AC 2B 115 BUS FAULT', 'AC 2B 230 BUS FAULT', 'AC EMER 1 115 BUS', 'AC EMER 1 230 BUS', 'AC EMER 2 115 BUS',
  'AC EMER 2 230 BUS', 'DC EMER 1 BUS FAULT', 'DC EMER 2 BUS FAULT', 'GEN 1A FAULT', 'GEN 1B FAULT', 'GEN 2A FAULT', 'GEN 2B FAULT',
  'ATU 1A FAULT', 'ATU 1B FAULT', 'ATU 2A FAULT', 'ATU 2B FAULT', 'BAT 1 FAULT', 'BAT 2 FAULT', 'BAT EMER 1 FAULT', 'BAT EMER 2 FAULT'];

test('the Situations chapter reads each situation with its description and its choice', () => {
  assert.deepStrictEqual(open('efb_failures').els.map(row), TOP('Situations').concat(SITUATIONS));
  // The same page captured later in the session.
  assert.deepStrictEqual(open('efb_failures_start').els.map(row), TOP('Situations').concat(SITUATIONS));
});

test('an ATA chapter is a level 2 heading over its failures, each with its mode', () => {
  const expected = TOP('ATA 24 - Electrical Power').concat([['h2', 'ATA 24 - Electrical Power']],
    ATA24.map(f => ['select', f, 'Disabled', 'Disabled/Instant/Dynamic']));
  assert.deepStrictEqual(open('efb_failures_ata24').els.map(row), expected);
  // With DC 1 BUS FAULT's list open the page reads the same: its choices are the list's own.
  assert.deepStrictEqual(open('efb_failures_ata24_list_open').els.map(row), expected);
});

test('a chapter the tablet greys reads its failures unavailable, without the choice it does not offer', () => {
  const { A, els } = open('efb_failures_ata70');
  assert.deepStrictEqual(els.map(row), TOP('ATA 70 - Engines').concat([['h2', 'ATA 70 - Engines']],
    ['RANDOM ENGINE FAIL', 'ENG 1 FAIL', 'ENG 2 FAIL'].map(f => ['select', f, 'Disabled', 'Disabled/Dynamic'])));
  const eng1 = byKey(els, 'dropdown:ENG 1 FAIL');
  assert.strictEqual(eng1.disabled, true);
  assert.strictEqual(A.setValue(eng1.idx, 'Dynamic'), 'unavailable');
});

test('a list whose every choice is greyed keeps its value, unavailable, offering nothing', () => {
  // The tablet greys ENG 1 FAIL's Dynamic too: a sighted pilot still sees "Disabled" on the list.
  const { A, els } = open('efb_failures_ata70', w => {
    const dd = [].filter.call(w.document.querySelectorAll('.tab-content.active .failure-dropdown'), d => /ENG 1 FAIL/.test(d.textContent))[0];
    dd.querySelectorAll('button.dropdown-item').forEach(i => i.classList.add('disabled'));
  });
  const eng1 = byKey(els, 'dropdown:ENG 1 FAIL');
  assert.deepStrictEqual(row(eng1), ['select', 'ENG 1 FAIL', 'Disabled', '']);
  assert.deepStrictEqual([eng1.options, eng1.disabled], [[], true]);
  assert.strictEqual(A.setValue(eng1.idx, 'Dynamic'), 'unavailable');
  // The same on a list the tablet does not grey as a whole: only its items.
  const { els: own } = open('efb_failures_ata24', w => {
    const dd = [].filter.call(w.document.querySelectorAll('.tab-content.active .failure-dropdown'), d => /GEN 1A FAULT/.test(d.textContent))[0];
    dd.querySelectorAll('button.dropdown-item').forEach(i => i.classList.add('disabled'));
  });
  const gen = byKey(own, 'dropdown:GEN 1A FAULT');
  assert.deepStrictEqual([gen.value, gen.options, gen.disabled], ['Disabled', [], true]);
});

test('only the open chapter\'s failures are read', () => {
  const ata24 = open('efb_failures_ata24').els;
  const failures = ata24.filter(e => /^dropdown:/.test(e.key));
  assert.strictEqual(failures.length, 34);
  const t = ata24.map(e => e.text).join('|');
  for (const other of ['ENG 1 FAIL', 'RANDOM ENGINE FAIL', 'GPS Jamming', 'Birdstrike', 'Simulate'])
    assert.ok(t.indexOf(other) < 0, other);
  assert.strictEqual(ata24.filter(e => e.kind === 'heading' && e.level === 2).map(e => e.text).join('|'), 'ECAM Failures|ATA 24 - Electrical Power');
  // Situations open: no ATA chapter's failure is read.
  assert.ok(!open('efb_failures').els.some(e => /^dropdown:/.test(e.key)));
  // Every stamped element sits in the open chapter, the tab row or the ECAM block.
  const { window } = open('efb_failures_ata24');
  for (const e of window.document.querySelectorAll('[data-a350-efb-idx]')) {
    const tab = e.closest('.tab-content');
    assert.ok(!tab || tab.getAttribute('data-tab-id') === 'ata-24', e.outerHTML.slice(0, 80));
  }
});

test('a scrape of the failures page stays under 150 ms in the harness', () => {
  // The largest failures fixture (the Situations chapter captured later) and the chapter with the most failures (ATA 24).
  for (const fixture of ['efb_failures_start', 'efb_failures_ata24']) {
    const { A } = load(fixture, { agent: 'efb' });
    A.scrape();   // warm-up: the first read of a page pays jsdom's own start-up
    const t0 = process.hrtime.bigint();
    const r = JSON.parse(A.scrape());
    const ms = Number(process.hrtime.bigint() - t0) / 1e6;
    assert.ok(r.elements.length > 20, fixture);
    assert.ok(ms < 150, fixture + ': ' + ms.toFixed(1) + ' ms');
  }
});

test('a failure\'s mode is set through its own list and read back from the tablet', () => {
  const { A, window, scrape, els } = open('efb_failures_ata24', w => w.document.querySelectorAll('div.dropdown').forEach(dd => {
    dd.querySelector('button.dropdown__trigger').addEventListener('click', () => dd.setAttribute('data-expanded', dd.getAttribute('data-expanded') === 'true' ? 'false' : 'true'));
    dd.querySelectorAll('button.dropdown-item').forEach(it => it.addEventListener('click', () => {
      dd.querySelectorAll('button.dropdown-item').forEach(x => x.classList.toggle('active', x === it));
      const spans = dd.querySelector('.dropdown-label').children;
      spans[spans.length - 1].textContent = it.textContent;
      dd.setAttribute('data-expanded', 'false');
    }));
  }));
  const gen = byKey(els, 'dropdown:GEN 1A FAULT');
  // D4: arming a failure is sent as pressed: no question of the app's own.
  const order = [];
  const dd = stamped(window, gen);
  dd.querySelector('button.dropdown__trigger').addEventListener('click', () => order.push('trigger'));
  [].filter.call(dd.querySelectorAll('button.dropdown-item'), i => i.textContent === 'Dynamic')[0].addEventListener('click', () => order.push('Dynamic'));
  assert.strictEqual(A.setValue(gen.idx, 'Dynamic'), 'ok');
  assert.deepStrictEqual(order, ['trigger', 'Dynamic']);
  assert.strictEqual(byKey(scrape(), 'dropdown:GEN 1A FAULT').value, 'Dynamic');
});

// Owner check 50 (fix wave item 14). The tablet's style sheet draws a failure's list yellow while the failure is armed (class `armed`
// on the .failure-dropdown) and red once it is active (class `failure-active`); its own code sets `armed` only while the failure is not
// active. No saved page shows either state (none was armed in the capture session): the pages below are the saved ATA 24 page with the
// class added by hand, DERIVED FROM THE STYLE SHEET AND THE TABLET'S CODE, NOT CAPTURED LIVE. The mark is the tablet's own word for
// the class, said after the mode (valueNote: the window says it after the list's value); the mode itself stays the list's value, so
// picking a mode still matches the tablet's own option.
const failureList = (w, name) => [].filter.call(w.document.querySelectorAll('.tab-content.active .failure-dropdown'),
  d => d.querySelector('.dropdown-label').children[0].textContent === name)[0];
const inMode = (dd, mode) => {
  dd.querySelectorAll('button.dropdown-item').forEach(x => x.classList.toggle('active', x.textContent === mode));
  const spans = dd.querySelector('.dropdown-label').children;
  spans[spans.length - 1].textContent = mode;
};
const marked = (name, mode, classes) => w => { const dd = failureList(w, name); inMode(dd, mode); classes.forEach(c => dd.classList.add(c)); };
const said = e => [e.text, e.value, e.valueNote, e.options.join('/'), e.key];

test('a failure armed and a failure active (the class added to a saved page: derived from the style sheet, not captured live)', () => {
  const armed = byKey(open('efb_failures_ata24', marked('GEN 1A FAULT', 'Dynamic', ['armed'])).els, 'dropdown:GEN 1A FAULT');
  assert.deepStrictEqual(said(armed), ['GEN 1A FAULT', 'Dynamic', 'armed', 'Disabled/Instant/Dynamic', 'dropdown:GEN 1A FAULT']);
  const active = byKey(open('efb_failures_ata24', marked('GEN 1A FAULT', 'Dynamic', ['failure-active'])).els, 'dropdown:GEN 1A FAULT');
  assert.deepStrictEqual(said(active), ['GEN 1A FAULT', 'Dynamic', 'active', 'Disabled/Instant/Dynamic', 'dropdown:GEN 1A FAULT']);
  // Both classes at once: active wins (the tablet itself takes `armed` off an active failure).
  const both = byKey(open('efb_failures_ata24', marked('BAT 1 FAULT', 'Instant', ['armed', 'failure-active'])).els, 'dropdown:BAT 1 FAULT');
  assert.deepStrictEqual(said(both), ['BAT 1 FAULT', 'Instant', 'active', 'Disabled/Instant/Dynamic', 'dropdown:BAT 1 FAULT']);
  // Every other failure of the page, and every failure of a page with no class, carries no mark at all.
  const page = open('efb_failures_ata24', marked('GEN 1A FAULT', 'Dynamic', ['armed'])).els.filter(e => /^dropdown:/.test(e.key));
  assert.deepStrictEqual(page.filter(e => 'valueNote' in e).map(e => e.key), ['dropdown:GEN 1A FAULT']);
  for (const fixture of ['efb_failures_ata24', 'efb_failures_ata70', 'efb_failures_start'])
    assert.ok(!open(fixture).els.some(e => 'valueNote' in e), fixture);
});

test('an armed or active failure\'s mode is still set through its own list: the mark is no part of the value', () => {
  const { A, window, scrape, els } = open('efb_failures_ata24', w => {
    marked('GEN 1A FAULT', 'Dynamic', ['armed'])(w);
    marked('BAT 1 FAULT', 'Dynamic', ['failure-active'])(w);
    w.document.querySelectorAll('div.dropdown').forEach(dd => {
      dd.querySelector('button.dropdown__trigger').addEventListener('click', () => dd.setAttribute('data-expanded', dd.getAttribute('data-expanded') === 'true' ? 'false' : 'true'));
      dd.querySelectorAll('button.dropdown-item').forEach(it => it.addEventListener('click', () => { inMode(dd, it.textContent); dd.setAttribute('data-expanded', 'false'); }));
    });
  });
  A.SET_WAIT_MS = 0;
  const alerts = () => scrape().filter(e => e.kind === 'alert').map(e => e.text);
  const gen = byKey(els, 'dropdown:GEN 1A FAULT'), order = [];
  const dd = stamped(window, gen);
  dd.querySelector('button.dropdown__trigger').addEventListener('click', () => order.push('trigger'));
  dd.querySelectorAll('button.dropdown-item').forEach(i => i.addEventListener('click', () => order.push(i.textContent)));
  // The mode the list already shows, picked again (the window's list offers it as "Dynamic"): the tablet's own option is pressed
  // and no "was not set to" follows.
  assert.strictEqual(A.setValue(gen.idx, 'Dynamic'), 'ok');
  assert.deepStrictEqual(order, ['trigger', 'Dynamic']);
  assert.deepStrictEqual(alerts(), []);
  // Another mode: pressed and read back, the mark still the tablet's (the class is the tablet's to change).
  assert.strictEqual(A.setValue(byKey(scrape(), 'dropdown:GEN 1A FAULT').idx, 'Instant'), 'ok');
  assert.deepStrictEqual(said(byKey(scrape(), 'dropdown:GEN 1A FAULT')), ['GEN 1A FAULT', 'Instant', 'armed', 'Disabled/Instant/Dynamic', 'dropdown:GEN 1A FAULT']);
  assert.deepStrictEqual(alerts(), []);
  assert.strictEqual(A.setValue(byKey(scrape(), 'dropdown:BAT 1 FAULT').idx, 'Disabled'), 'ok');
  assert.strictEqual(byKey(scrape(), 'dropdown:BAT 1 FAULT').value, 'Disabled');
  assert.deepStrictEqual(alerts(), []);
});

test('a marked failure whose list offers nothing says the mark at the end of its name, never nowhere', () => {
  // A list with no choice to offer is shown by the window as a plain box, which has no value of a list to say a mark after.
  const { els } = open('efb_failures_ata70', w => {
    const dd = failureList(w, 'ENG 1 FAIL');
    dd.querySelectorAll('button.dropdown-item').forEach(i => i.classList.add('disabled'));
    inMode(dd, 'Dynamic');
    dd.classList.add('failure-active');
  });
  const eng1 = byKey(els, 'dropdown:ENG 1 FAIL');
  assert.deepStrictEqual([eng1.text, eng1.value, eng1.options, eng1.disabled, 'valueNote' in eng1], ['ENG 1 FAIL, active', 'Dynamic', [], true, false]);
});

test('a situation is chosen by its own option and its choice reads back', () => {
  const { A, window, scrape, els } = open('efb_failures', w => w.document.querySelectorAll('.multi-options').forEach(m => {
    m.querySelectorAll('label.multi-options__opt-label').forEach(l => l.addEventListener('click', () => {
      m.querySelectorAll('label.multi-options__opt-label').forEach(x => x.classList.toggle('active', x === l));
      m.querySelectorAll('input').forEach(i => { i.checked = i.id === l.getAttribute('for'); });
    }));
  }));
  const oil = byKey(els, 'choice:Engine 1 or 2 Oil Leak');
  const label = [].filter.call(stamped(window, oil).querySelectorAll('label'), l => l.textContent === 'Instant')[0];
  const seen = [];
  PRESS.forEach(n => label.addEventListener(n, () => seen.push(n)));
  assert.strictEqual(A.setValue(oil.idx, 'Instant'), 'ok');
  assert.deepStrictEqual(seen, PRESS);
  assert.strictEqual(byKey(scrape(), 'choice:Engine 1 or 2 Oil Leak').value, 'Instant');
  // A choice the tablet does not offer is not pressed.
  assert.strictEqual(A.setValue(byKey(els, 'choice:Birdstrike').idx, 'Instant'), 'option unavailable');
});

test('Set all ATAs and Reset are the tablet\'s buttons, read with the wording it shows', () => {
  const { A, window, els } = open('efb_failures');
  const all = byKey(els, 'failures:master');
  assert.strictEqual(all.text, 'Set all ATAs to dynamic');
  let clicks = 0;
  stamped(window, all).addEventListener('click', () => { clicks++; });
  assert.strictEqual(A.clickElement(all.idx), 'ok');
  assert.strictEqual(clicks, 1);
  // The tablet swaps its two wordings by hiding one.
  const swapped = open('efb_failures', w => {
    const spans = w.document.querySelectorAll('.btn-master-failure > span');
    spans[0].classList.remove('hidden');
    [spans[0]].concat([].slice.call(spans[0].querySelectorAll('*'))).forEach(e => e.removeAttribute('data-vis'));
    spans[1].classList.add('hidden');
  }).els;
  assert.strictEqual(byKey(swapped, 'failures:master').text, 'Set all ATAs to disabled');
  assert.strictEqual(byKey(els, 'failures:Reset').text, 'Reset');
});

test('while the failure list is awaited the tablet\'s words are read', () => {
  const { els } = open('efb_failures', w => {
    const wait = w.document.querySelector('.page-failure__loading');
    wait.classList.remove('hidden');
    wait.removeAttribute('data-vis');
    w.document.querySelector('.page-failure__body').classList.add('hidden');
  });
  assert.deepStrictEqual(els.slice(4).map(e => [shape(e), e.text]), [['line', 'Waiting for the aircraft failure list...']]);
});
