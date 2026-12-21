'use strict';
const fs = require('fs');
const path = require('path');
const { JSDOM } = require('jsdom');

const RESOURCES = path.join(__dirname, '..', '..', 'MSFSBlindAssist', 'Resources');

function parseAttr(el, name) {
  const v = el.getAttribute(name);
  return v === null ? undefined : JSON.parse(v);
}

// What a test reads a pressed or focused element by: its name attribute, else its text.
function label(el) {
  return el.getAttribute('name') || (el.textContent || '').replace(/\s+/g, ' ').trim().slice(0, 40);
}

// Load a captured fixture (capture.js) into jsdom, restore the sim framework's state on its
// elements, then evaluate MSFSBlindAssist/Resources/<agentFile>.
// Visibility, as tools/sim-tablet-test: a rendered element carries data-vis="1" and its live box as
// data-rect="top,left,right,bottom"; anything without data-vis is hidden.
// Restored: el.manipulator (the data-m values; getData() returning data-d; _toggleVisible()
// recording 'toggle:' + panelData.id), el.visualFlags (data-flags), el.traits (data-traits, one
// empty object per key), ui-panel's m_panelInfos (data-panel-id), an input part's m_options
// (data-o) and a virtual list's getTotalDataSize() (data-total).
// As in the sim, a text-marquee's textContent and innerHTML read undefined (the sim's class gives
// them a setter only): its text is its child span.marquee__content's. jsdom has no innerText.
// Recorded: every click on any element as 'click:' + (name attribute || text) in
// window.__presses, every focus() call in window.__focused (the same label), and a virtual list's
// scrollToIndex(n) as 'scrollToIndex:' + n in window.__presses (the fixture's rows do not move),
// and a slider block's or slider element's manipulator.setValue(...) as
// 'setValue:' + name + ':' + the arguments joined by a comma.
// Returns { window, document, agent }: agent is the window.__MSFSBA_* object the script defined.
function load(fixtureName, agentFile) {
  const html = fs.readFileSync(path.join(__dirname, 'fixtures', fixtureName + '.html'), 'utf8');
  const dom = new JSDOM('<!DOCTYPE html><html><body>' + html + '</body></html>');
  const { window } = dom;
  const doc = window.document;
  global.window = window; global.document = doc;
  // window.eval resolves bare identifiers against the Node global (a jsdom quirk), so a script's
  // `new MutationObserver(...)` needs it here too (as tools/sim-tablet-test/run.js).
  global.MutationObserver = window.MutationObserver;

  const vis = el => el.getAttribute && el.getAttribute('data-vis') === '1';
  window.getComputedStyle = function (el) {
    return { display: vis(el) ? 'block' : 'none', visibility: 'visible', opacity: '1' };
  };
  window.Element.prototype.getBoundingClientRect = function () {
    const r = this.getAttribute('data-rect') || (vis(this) ? '0,0,100,20' : '0,0,0,0');
    const p = r.split(',').map(Number);
    return { top: p[0], left: p[1], right: p[2], bottom: p[3], width: p[2] - p[1], height: p[3] - p[0], x: p[1], y: p[0] };
  };

  window.__presses = [];
  window.__focused = [];
  doc.addEventListener('click', e => window.__presses.push('click:' + label(e.target)), true);
  // A test that needs a field focused the way the sim's own panel would focus it calls this; the
  // reader's own focus() calls are recorded instead.
  const realFocus = window.HTMLElement.prototype.focus;
  window.__focusDirectly = el => realFocus.call(el);
  window.HTMLElement.prototype.focus = function () { window.__focused.push(label(this)); };

  for (const el of doc.querySelectorAll('[data-m], [data-d]')) {
    const m = Object.assign({}, parseAttr(el, 'data-m'));
    const d = parseAttr(el, 'data-d');
    if (d !== undefined) {
      m.getData = () => d;
      m._toggleVisible = () => window.__presses.push('toggle:' + (d && d.panelData ? d.panelData.id : ''));
    }
    el.manipulator = m;
  }
  for (const el of doc.querySelectorAll('[data-flags]')) el.visualFlags = parseAttr(el, 'data-flags');
  for (const el of doc.querySelectorAll('[data-traits]')) {
    el.traits = {};
    for (const k of el.getAttribute('data-traits').split(',')) el.traits[k] = {};
  }
  for (const el of doc.querySelectorAll('ui-panel[data-panel-id]')) {
    el.m_panelInfos = { panelID: el.getAttribute('data-panel-id') };
  }
  for (const el of doc.querySelectorAll('[data-o]')) el.m_options = parseAttr(el, 'data-o');
  for (const el of doc.querySelectorAll('[data-total]')) {
    const total = Number(el.getAttribute('data-total'));
    el.getTotalDataSize = () => total;
  }
  for (const el of doc.querySelectorAll('virtual-list-v2')) {
    el.scrollToIndex = n => { window.__presses.push('scrollToIndex:' + n); };
  }
  // M2: a slider block's and a slider element's manipulator.setValue, recorded and nothing else.
  for (const el of doc.querySelectorAll('[resource-path$="/sliderblock.uxml"], [resource-path$="/sliderelement.uxml"]')) {
    if (!el.manipulator) el.manipulator = {};
    el.manipulator.setValue = function () {
      window.__presses.push('setValue:' + label(el) + ':' + Array.prototype.join.call(arguments, ','));
    };
  }
  for (const el of doc.querySelectorAll('text-marquee')) {
    for (const prop of ['textContent', 'innerHTML']) {
      Object.defineProperty(el, prop, { get: undefined, set() {}, configurable: true });
    }
  }

  const before = new Set(Object.keys(window));
  window.eval(fs.readFileSync(path.join(RESOURCES, agentFile), 'utf8'));
  const name = Object.keys(window).find(k => k.indexOf('__MSFSBA_') === 0 && !before.has(k));
  return { window, document: doc, agent: name ? window[name] : undefined };
}

// The panel reader's elements for a fixture. The reader is read only when this is called.
function scrapeResult(fixtureName) {
  const { agent } = load(fixtureName, 'coherent-sim-panel-agent.js');
  const r = JSON.parse(agent.scrape());
  if (!r.ok) throw new Error('scrape failed: ' + r.error);
  return r;
}

function scrape(fixtureName) { return scrapeResult(fixtureName).elements; }

// One readable line per element, the shape the whole-page assertions compare against.
function lines(els) {
  return els.map(e => (e.kind || ('/' + e.controlType)) + '|' + e.text + (e.value ? '=' + e.value : '') + (e.disabled ? ' [dim]' : ''));
}

module.exports = { load, scrape, lines };

// `node run.js <fixture>` prints a fixture's elements, for writing a test.
if (require.main === module) {
  console.log(lines(scrape(process.argv[2])).join('\n'));
}
