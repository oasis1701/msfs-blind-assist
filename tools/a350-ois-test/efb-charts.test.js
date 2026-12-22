const { test } = require('node:test');
const assert = require('node:assert');
const { load } = require('./run');

// Plan v2-08 Task 8: Charts (page-charts). Enroute: the map is a picture; its keys (an icon each, named by their class) with the
// state the tablet lights, and its layers, the one drawn selected. Terminal: what the tablet shows instead of a chart (its sign-in or
// subscription line), the chart viewer's keys, the search box and button, Departure and Arrival, and the chart list. A chart open is
// a picture, not readable; its own texts are read.
const shape = e => (e.kind === 'heading' ? 'h' + e.level : (e.controlType || (e.kind === 'static' ? 'line' : e.kind)));
const open = (fixture, before) => {
  const { A, window } = load(fixture, { agent: 'efb', before });
  const scrape = () => JSON.parse(A.scrape()).elements;
  return { A, window, scrape, els: scrape() };
};
const row = e => [shape(e), e.text].concat(e.disabled ? ['unavailable'] : []);
const byKey = (els, key) => els.find(e => e.key === key);
const stamped = (window, el) => window.document.querySelector('[data-a350-efb-idx="' + el.idx + '"]');
const shownAll = e => [e].concat([].slice.call(e.querySelectorAll('*'))).forEach(x => x.removeAttribute('data-vis'));
const HEAD = [['h1', 'Charts'], ['button', 'Back'], ['button', 'Notifications'], ['button', 'Quick menu']];
const tabs = picked => ['Enroute Charts', 'Terminal Charts'].map(t => ['button', t + (t === picked ? ' (selected)' : '')]);

test('Enroute reads the map as a picture, its keys with their state and its layers', () => {
  assert.deepStrictEqual(open('efb_charts').els.map(row), HEAD.concat(tabs('Enroute Charts'), [
    ['line', 'iniBuilds NAV'],
    ['line', 'picture, not readable'],
    ['button', 'Follow plane, on'], ['button', 'Zoom in'], ['button', 'Zoom out'], ['button', 'Dark theme, on'],
    ['button', 'Standard'], ['button', 'IFR High (selected)'], ['button', 'IFR Low'], ['button', 'VFR'], ['button', 'World']
  ]));
});

test('the layer drawn selected follows the tablet\'s current layer, day or night', () => {
  const { els } = open('efb_charts', w => w.document.querySelector('.navigraph-map-controls').setAttribute('data-currentlayer', 'ngVFRDay'));
  assert.deepStrictEqual(els.filter(e => /^charts-layer:/.test(e.key)).map(e => e.text), ['Standard', 'IFR High', 'IFR Low', 'VFR (selected)', 'World']);
  // IFR Low is not taken for IFR (its name starts the same).
  const low = open('efb_charts', w => w.document.querySelector('.navigraph-map-controls').setAttribute('data-currentlayer', 'ngIFRLowNight')).els;
  assert.deepStrictEqual(low.filter(e => /^charts-layer:/.test(e.key) && /selected/.test(e.text)).map(e => e.text), ['IFR Low (selected)']);
});

const TERMINAL = HEAD.concat(tabs('Terminal Charts'), [
  ['line', 'iniBuilds NAV'],
  ['button', 'Fit'], ['button', 'Zoom in'], ['button', 'Zoom out'],
  ['button', 'Pan up'], ['button', 'Pan left'], ['button', 'Pan right'], ['button', 'Pan down'],
  ['button', 'Rotate left', 'unavailable'], ['button', 'Rotate right', 'unavailable'],
  ['button', 'Dark theme'], ['button', 'Center chart'], ['button', 'Charts (selected)'],
  ['text', 'Search'], ['button', 'Search'], ['button', 'Departure: ----'], ['button', 'Arrival: ----']
]);

test('Terminal with no chart open reads the viewer\'s keys, the search and the airports', () => {
  assert.deepStrictEqual(open('efb_charts_terminal').els.map(row), TERMINAL);
  // Nothing of the hidden Enroute tab is read.
  assert.ok(!open('efb_charts_terminal').els.some(e => /Follow plane|IFR High/.test(e.text)));
});

test('the sign-in and subscription lines read when the tablet shows them, alone with the tabs', () => {
  for (const [cls, text] of [['navigraph__unauthorized', 'Please connect to Navigraph from the EFB Settings.'],
    ['navigraph__no-subscription', 'Your Navigraph account does not have a charts subscription.']]) {
    const { els } = open('efb_charts_terminal', w => {
      shownAll(w.document.querySelector('.' + cls));
      w.document.querySelector('.terminal-charts-section__body').setAttribute('data-vis', '0');
    });
    assert.deepStrictEqual(els.map(row), HEAD.concat(tabs('Terminal Charts'), [['line', 'iniBuilds NAV'], ['h2', text]]), cls);
  }
});

test('a chart open on the tablet is a picture, not readable', () => {
  const { els } = open('efb_charts_terminal', w => {
    const img = w.document.querySelector('.charts-chart-viewer__image img');
    img.setAttribute('data-active', 'true');
    shownAll(w.document.querySelector('.pan-container'));
  });
  const i = els.findIndex(e => e.key === 'charts:chart');
  assert.ok(i > 0);
  assert.strictEqual(els[i].text, 'picture, not readable');
  assert.strictEqual(els[i + 1].text, 'Fit');
});

test('the center key is named by its icon\'s class and pressed as the tablet\'s own', () => {
  // The viewer's key between Dark theme and Charts prints no word; its icon is svg.icon-center-to-fit.
  const { A, window, els } = open('efb_charts_terminal');
  const center = byKey(els, 'charts-key:Center chart');
  assert.strictEqual(center.text, 'Center chart');
  const el = stamped(window, center);
  assert.ok(el.querySelector('svg.icon-center-to-fit'));
  const seen = [];
  ['mouseenter', 'mouseover', 'mousedown', 'mouseup', 'click'].forEach(n => el.addEventListener(n, () => seen.push(n)));
  assert.strictEqual(A.clickElement(center.idx), 'ok');
  assert.deepStrictEqual(seen, ['mouseenter', 'mouseover', 'mousedown', 'mouseup', 'click']);
});

test('a key with no words and no class the app knows reads "Unnamed key" with its place, never dropped', () => {
  // A synthetic key: the tablet adds one to the viewer whose icon the app has no name for.
  const { A, window, els } = open('efb_charts_terminal', w => {
    const center = w.document.querySelector('.charts-chart-controls svg.icon-center-to-fit');
    center.setAttribute('class', 'icon icon-something-new');
  });
  const keys = els.filter(e => /^charts-key:/.test(e.key));
  const unnamed = keys.find(e => /^Unnamed key/.test(e.text));
  assert.strictEqual(unnamed.text, 'Unnamed key 11 of 12');
  assert.strictEqual(keys[keys.indexOf(unnamed) - 1].text, 'Dark theme');
  let clicks = 0;
  stamped(window, unnamed).addEventListener('click', () => { clicks++; });
  assert.strictEqual(A.clickElement(unnamed.idx), 'ok');
  assert.strictEqual(clicks, 1);
});

test('a viewer key is pressed as the tablet\'s own', () => {
  const { A, window, els } = open('efb_charts_terminal');
  const fit = byKey(els, 'charts-key:Fit');
  let clicks = 0;
  stamped(window, fit).addEventListener('click', () => { clicks++; });
  assert.strictEqual(A.clickElement(fit.idx), 'ok');
  assert.strictEqual(clicks, 1);
  assert.strictEqual(A.clickElement(byKey(els, 'charts-key:Rotate left').idx), 'unavailable');
});

test('the chart list of an airport', { skip: 'needs a capture: the tablet\'s Terminal Charts with an airport\'s chart list loaded' }, () => {});
test('a multi-page chart reads page n of m', { skip: 'needs a capture: a multi-page chart open on the tablet' }, () => {});
