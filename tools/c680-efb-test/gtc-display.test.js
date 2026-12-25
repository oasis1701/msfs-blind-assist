'use strict';
// The GTC agent's display controls (coherent-gtc-agent.js: displayPane, openController, controllerTitle,
// scrollArrow, pressRow, pressExpand). The service and its view stacks are in the shape the WT G3000 v2 source
// keeps them (GTC.js GtcService.registeredViews, thisGtcSelectedPane, activeView, controlModeHomePages;
// GtcFlightPlanPage.isControllingFlightPlanTextInset; the MFD Home buttons' onPressed handlers; wtg3000common.js
// DisplayPaneIndex and GtcViewKeys; checked 2026-12-11), and the button bar's arrows as measured on GTC 2 that day.
const { test } = require('node:test');
const assert = require('node:assert');
const fs = require('fs');
const path = require('path');
const { JSDOM } = require('jsdom');

const AGENT = fs.readFileSync(path.join(__dirname, '..', '..', 'MSFSBlindAssist', 'Resources', 'coherent-gtc-agent.js'), 'utf8');

const subject = v => ({ get: () => v, set(x) { v = x; } });
const el = children => ({ instance: {}, props: {}, children: children || null });
// An ImgTouchButton whose press opens a page, its handler as the WT source writes it.
const imgButton = (label, onPressed) => { const instance = { props: { label, onPressed } }; return { instance, props: instance.props, children: [el()] }; };
const wrapper = tree => ({ getOrDefault: () => ({ props: { children: [{ instance: {}, props: {}, children: [tree] }] } }) });

// One GTC: its DOM (the page's buttons and the button bar), its service, and the presses it saw.
function load({ body, active, controlling, pane }) {
  const dom = new JSDOM('<!DOCTYPE html><html><head><title>WTG3000_GTC_2</title></head><body><wtg3000-gtc></wtg3000-gtc>' + body + '</body></html>');
  const { window } = dom;
  window.Element.prototype.getBoundingClientRect = function () {
    return this.closest('.gone') ? { left: 0, top: 0, right: 0, bottom: 0, width: 0, height: 0 } : { left: 0, top: 0, right: 10, bottom: 10, width: 10, height: 10 };
  };
  global.window = window; global.document = window.document; global.NodeFilter = window.NodeFilter;
  const pressed = [];
  window.document.addEventListener('click', e => { const b = e.target.closest('.touch-button'); if (b) pressed.push(b.getAttribute('data-name') || b.textContent.trim()); });
  window.wtg3000common = {
    DisplayPaneIndex: { 2: 'LeftMfd', 3: 'RightMfd', LeftMfd: 2, RightMfd: 3 },
    GtcViewKeys: { FlightPlan: 'FlightPlan', Procedures: 'Procedures' },
  };
  class GtcService { static getViewStackKey(mode, overlay, i) { return mode + (overlay ? 'Overlay' : '') + i; } }
  const svc = new GtcService();
  const home = el([el([
    imgButton('Direct To', function () { this.props.gtcService.changePageTo(msfsWtg3000Common.GtcViewKeys.DirectTo); }),
    imgButton('Flight Plan', function () { return this.props.gtcService.changePageTo(msfsWtg3000Common.GtcViewKeys.FlightPlan); }),
    imgButton('PROC', function () { return this.props.gtcService.changePageTo(msfsWtg3000Common.GtcViewKeys.Procedures); }),
  ])]);
  const fplPage = { isControllingFlightPlanTextInset: subject(!!controlling), _title: subject('Active Flight Plan') };
  svc.registeredViews = new Map([['MFD' + pane, new Map([
    ['MfdHome', { key: 'MfdHome', ref: {}, wrapperRef: wrapper(home) }],
    ['FlightPlan', { key: 'FlightPlan', ref: fplPage, wrapperRef: wrapper(el()) }],
    ['Charts', { key: 'Charts', ref: undefined, wrapperRef: undefined }],
  ])]]);
  svc.thisGtcSelectedPane = subject(pane);
  svc.activeControlMode = subject('MFD');
  svc.controlModeHomePages = { PFD: 'PfdHome', MFD: 'MfdHome', NAV_COM: 'NavComHome' };
  svc.activeView = subject({ key: active });
  window.document.querySelector('wtg3000-gtc').fsInstrument = { gtcService: svc };
  assert.strictEqual(window.eval(AGENT), 'MSFSBA_DISP_INSTALLED');
  return { A: window.__MSFSBA_GTC, pressed, svc, fplPage };
}

const bar = (upDisabled, downDisabled) => '<div class="button-bar">' +
  '<div class="touch-button" data-name="Back">Back</div><div class="touch-button" data-name="Home">Home</div>' +
  '<div class="touch-button touch-button-img up-button slot-5' + (upDisabled ? ' touch-button-disabled' : '') + '" data-name="up"></div>' +
  '<div class="touch-button touch-button-img down-button slot-5' + (downDisabled ? ' touch-button-disabled' : '') + '" data-name="down"></div>' +
  '<div class="gone"><div class="touch-button touch-button-img up-button slot-5 waypoint-arrow-button touch-button-hidden" data-name="wpt-up"></div></div></div>';
const homePage = '<div class="gtc-main-content"><div class="gtc-view"><div class="touch-button">Direct To</div><div class="touch-button">Flight Plan</div><div class="touch-button">PROC</div></div></div>';

test('the pane this touchscreen drives is named by the page\'s own enum', () => {
  const { A } = load({ body: homePage + bar(), active: 'MfdHome', pane: 3 });
  assert.deepStrictEqual(JSON.parse(A.displayPane()), { ok: true, index: 3, pane: 'RightMfd', mode: 'MFD' });
});

test('from another page: Home first, then the home button whose press opens the driving page', () => {
  let g = load({ body: '<div class="gtc-main-content"><div class="gtc-view"><div class="touch-button">Timer</div></div></div>' + bar(), active: 'Timer', pane: 2 });
  assert.strictEqual(g.A.openController('FlightPlanTextInset'), 'home');
  assert.deepStrictEqual(g.pressed, ['Home']);
  g = load({ body: homePage + bar(), active: 'MfdHome', pane: 2 });
  assert.strictEqual(g.A.openController('FlightPlanTextInset'), 'pressed');
  assert.deepStrictEqual(g.pressed, ['Flight Plan'], 'the button named by its handler, not Direct To or PROC');
  assert.strictEqual(g.A.controllerTitle('FlightPlanTextInset'), 'Active Flight Plan');
});

test('a page already driving the part presses nothing; a part no page drives answers none', () => {
  const g = load({ body: homePage + bar(), active: 'FlightPlan', controlling: true, pane: 2 });
  assert.strictEqual(g.A.openController('FlightPlanTextInset'), 'open');
  assert.strictEqual(g.A.openController('VerticalSituationDisplayInset'), 'none');
  assert.deepStrictEqual(g.pressed, []);
});

test('the button bar\'s arrows scroll; a disabled one is the end; the waypoint arrows are never pressed', () => {
  let g = load({ body: homePage + bar(false, true), active: 'FlightPlan', controlling: true, pane: 2 });
  assert.strictEqual(g.A.scrollArrow(-1), 'ok');
  assert.strictEqual(g.A.scrollArrow(1), 'end');
  assert.deepStrictEqual(g.pressed, ['up']);
  g = load({ body: homePage, active: 'FlightPlan', controlling: true, pane: 2 });
  assert.strictEqual(g.A.scrollArrow(1), 'none');
});

test('Expand presses the row\'s own Expand option, never Expand All; with none it closes the options', () => {
  const options = '<div class="gtc-main-content"><div class="gtc-view"><div class="touch-button touch-button-disabled">Collapse Airway</div>' +
    '<div class="touch-button">Expand Airway</div><div class="touch-button">Expand All</div></div></div>';
  let g = load({ body: options + bar(), active: 'FlightPlan', controlling: true, pane: 2 });
  assert.strictEqual(g.A.pressExpand(), 'Expand Airway');
  assert.deepStrictEqual(g.pressed, ['Expand Airway']);
  const expanded = '<div class="gtc-main-content"><div class="gtc-view"><div class="touch-button">Collapse Airway</div>' +
    '<div class="touch-button touch-button-disabled">Expand Airway</div><div class="touch-button">Expand All</div></div></div>';
  g = load({ body: expanded + bar(), active: 'FlightPlan', controlling: true, pane: 2 });
  assert.strictEqual(g.A.pressExpand(), 'Collapse Airway');
  g = load({ body: '<div class="gtc-main-content"><div class="gtc-view"><div class="touch-button">Insert Before</div></div></div>' + bar(), active: 'FlightPlan', controlling: true, pane: 2 });
  assert.strictEqual(g.A.pressExpand(), '');
  assert.deepStrictEqual(g.pressed, ['Back']);
});

test('a display line presses the touchscreen row of the same text', () => {
  const g = load({ body: '<div class="gtc-main-content"><div class="gtc-view"><div class="touch-button">Airway – V611.CIM (collapsed)</div></div></div>' + bar(),
    active: 'FlightPlan', controlling: true, pane: 2 });
  assert.strictEqual(g.A.pressRow('Airway – V611.CIM (collapsed)'), 'ok');
  assert.strictEqual(g.A.pressRow('Airway – J80.FTI'), 'none');
  assert.deepStrictEqual(g.pressed, ['Airway – V611.CIM (collapsed)']);
});

// The bottom bar's message slot as SovereignGtcPlugins.js builds it: MSG, CPDLC and ACARS each an ImgTouchButton of class
// slot-3, only the one slot3ButtonState names showing (the others touch-button-hidden).
const slotBar = shown => '<div class="button-bar"><div class="touch-button" data-name="Home">Home</div>' +
  ['MSG', 'CPDLC', 'ACARS'].map(l => '<div class="touch-button touch-button-img slot-3 high-res message-button' + (l === shown ? '' : ' touch-button-hidden') +
    '" data-name="' + l + '"><div class="touch-button-label">' + l + '</div></div>').join('') + '</div>';

test('Ctrl+G presses whatever the message slot shows, found by its slot', () => {
  for (const shown of ['MSG', 'CPDLC']) {
    const g = load({ body: homePage + slotBar(shown), active: 'MfdHome', pane: 2 });
    assert.strictEqual(g.A.messageSlot(), shown);
    assert.strictEqual(g.A.pressMessageSlot(), 'ok');
    assert.deepStrictEqual(g.pressed, [shown]);
  }
  const none = load({ body: homePage + bar(), active: 'MfdHome', pane: 2 });
  assert.strictEqual(none.A.messageSlot(), '');
  assert.strictEqual(none.A.pressMessageSlot(), 'none');
  assert.deepStrictEqual(none.pressed, []);
});
