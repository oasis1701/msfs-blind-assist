'use strict';
const fs = require('fs');
const path = require('path');
const { JSDOM } = require('jsdom');

const RESOURCES = path.join(__dirname, '..', '..', 'MSFSBlindAssist', 'Resources');
const AGENTS = {
  ois: { file: 'coherent-a350-ois-agent.js', global: '__MSFSBA_A350_OIS' },
  fap: { file: 'coherent-a350-fap-agent.js', global: '__MSFSBA_A350_FAP' },
  efb: { file: 'coherent-a350-efb-agent.js', global: '__MSFSBA_A350_EFB' }
};

// Loads a fixture (a page captured live, see README.md) and the agent into
// a jsdom window. data-vis="0" marks an element the OIS drew with no size (a hidden list, a page
// kept in the DOM); everything else measures 100 x 20.
function load(fixtureName, opts) {
  opts = opts || {};
  const html = fs.readFileSync(path.join(__dirname, 'fixtures', fixtureName + '.html'), 'utf8');
  const dom = new JSDOM('<!DOCTYPE html><html><body>' + html + '</body></html>');
  const { window } = dom;
  global.window = window; global.document = window.document;
  for (const k of ['MouseEvent', 'KeyboardEvent', 'Event', 'HTMLInputElement', 'MutationObserver']) global[k] = window[k];
  window.Element.prototype.getBoundingClientRect = function () {
    const r = this.getAttribute('data-rect');   // "top,left,right,bottom", for a test that places one
    if (r) { const p = r.split(',').map(Number); return { top: p[0], left: p[1], right: p[2], bottom: p[3], width: p[2] - p[1], height: p[3] - p[0], x: p[1], y: p[0] }; }
    const zero = this.getAttribute('data-vis') === '0';
    return { top: 0, left: 0, right: zero ? 0 : 100, bottom: zero ? 0 : 20, width: zero ? 0 : 100, height: zero ? 0 : 20, x: 0, y: 0 };
  };
  // jsdom has no innerText; Coherent's reads like textContent here (a <br> adds nothing).
  Object.defineProperty(window.HTMLElement.prototype, 'innerText', { get() { return this.textContent; } });
  if (opts.before) opts.before(window);
  const agent = AGENTS[opts.agent || 'ois'];
  window.eval(fs.readFileSync(path.join(RESOURCES, agent.file), 'utf8'));
  const A = window[agent.global];
  // The agent's dirty gate answers {unchanged:true} when its MutationObserver saw nothing, and jsdom delivers mutations
  // as microtasks: two scrapes in one synchronous test would see the second gated. Each scrape here reads the page in
  // full, unless the test is the gate's own (opts.gate).
  if (!opts.gate) {
    const gated = A.scrape;
    A.scrape = function () { A._dirty = true; return gated.apply(A, arguments); };
  }
  return { window, A };
}

function scrape(fixtureName, opts) {
  const { A } = load(fixtureName, opts);
  return JSON.parse(A.scrape()).elements;
}

// The tablet's own Streamer Mode on a saved Settings page (the 3rd Party tab), set as the tablet's code sets it (read from its script,
// applyStreamerModeToInputs: with Streamer Mode on it makes its three account boxes password inputs, with it off text inputs) and as
// its switch shows it (the hidden input's `checked`). The saved pages hold it off. Made by hand: no page was captured with it on.
function streamerMode(window, on) {
  const section = window.document.querySelector('.settings-section__third-party');
  const sw = [].filter.call(section.querySelectorAll('.switch-button'), x => /Streamer Mode/.test(x.textContent))[0];
  sw.classList.toggle('active', on);
  sw.querySelector('input').checked = on;
  section.querySelectorAll('input.input-field__input').forEach(i => { i.type = on ? 'password' : 'text'; });
}

module.exports = { load, scrape, streamerMode };
