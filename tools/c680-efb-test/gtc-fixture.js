'use strict';
// Loads a touchscreen page captured from the live aircraft (fixtures/gtc/*.html) into jsdom with the real GTC agent.
// The capture (2026-12-14, MSFS 2020, Citation Sovereign+ parked at MYNN, read through BA's touchscreen window client)
// kept every element the pilot could see, each with its measured rect as data-r="left,top,width,height" and
// data-hidden="1" where it was visibility:hidden; dead views and display:none subtrees were left out. Next to each page,
// <name>.live-rows.json is what the agent of build 2986171 read from the live page at that moment.
const fs = require('fs');
const path = require('path');
const { JSDOM } = require('jsdom');

const AGENT = fs.readFileSync(path.join(__dirname, '..', '..', 'MSFSBlindAssist', 'Resources', 'coherent-gtc-agent.js'), 'utf8');
const DIR = path.join(__dirname, 'fixtures', 'gtc');

function rectOf(e) {
  const r = String(e.getAttribute && e.getAttribute('data-r') || '').split(',').map(Number);
  if (r.length !== 4 || r.some(isNaN)) return { left: 0, top: 0, right: 0, bottom: 0, width: 0, height: 0 };
  return { left: r[0], top: r[1], width: r[2], height: r[3], right: r[0] + r[2], bottom: r[1] + r[3] };
}

// html: a fixture's text. Returns { A, window, pressed }: the agent, the page, and the buttons clicked (their text).
function loadHtml(html, title) {
  const dom = new JSDOM('<!DOCTYPE html><html><head><title>' + (title || 'WTG3000_GTC_2') + '</title></head>' + html.replace(/^<!--[^>]*-->/, '') + '</html>');
  const { window } = dom;
  window.Element.prototype.getBoundingClientRect = function () { return rectOf(this); };
  window.getComputedStyle = function (e) {
    let hidden = false;
    for (let p = e; p && p.getAttribute; p = p.parentNode) if (p.getAttribute('data-hidden') === '1') { hidden = true; break; }
    return { display: e.getAttribute && e.getAttribute('data-none') === '1' ? 'none' : 'block', visibility: hidden ? 'hidden' : 'visible', opacity: '1' };
  };
  // innerText: jsdom has none. As Chromium renders these pages: a <br> and the start of a block (every element the
  // captured pages hold but a span) break the line; text inside a display:none element is not rendered.
  const innerText = n => {
    if (n.nodeType === 3) return n.nodeValue;
    if (n.nodeType !== 1 || n.getAttribute('data-none') === '1') return '';
    if (n.tagName === 'BR') return '\n';
    let s = '';
    for (let c = n.firstChild; c; c = c.nextSibling) s += (c.nodeType === 1 && c.tagName !== 'SPAN' && c.tagName !== 'BR' && s && !s.endsWith('\n') ? '\n' : '') + innerText(c);
    return s;
  };
  Object.defineProperty(window.HTMLElement.prototype, 'innerText', { get() { return innerText(this); }, configurable: true });
  // The capture put an empty comment between adjacent text nodes (EGNX, -, EKCH), which HTML would otherwise merge into one.
  const it = window.document.createNodeIterator(window.document, window.NodeFilter.SHOW_COMMENT);
  const comments = [];
  for (let c = it.nextNode(); c; c = it.nextNode()) comments.push(c);
  comments.forEach(c => c.remove());
  global.window = window; global.document = window.document; global.NodeFilter = window.NodeFilter;
  const pressed = [];
  window.document.addEventListener('click', e => { pressed.push((e.target.textContent || '').trim()); });
  if (window.eval(AGENT) !== 'MSFSBA_DISP_INSTALLED') throw new Error('agent did not install');
  return { A: window.__MSFSBA_GTC, window, pressed };
}

function load(name) {
  const html = fs.readFileSync(path.join(DIR, name + '.html'), 'utf8');
  const m = /^<!-- [^>]*?(WTG3000_GTC_\d) -->/.exec(html);
  return loadHtml(html, m ? m[1] : undefined);
}

function rows(A) { const r = JSON.parse(A.scrape()); if (!r.ok) throw new Error(r.error); return r.rows; }
function liveRows(name) { return JSON.parse(fs.readFileSync(path.join(DIR, name + '.live-rows.json'), 'utf8')).rows; }

module.exports = { load, loadHtml, rows, liveRows, DIR };
