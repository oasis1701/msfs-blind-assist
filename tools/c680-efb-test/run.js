'use strict';
const fs = require('fs');
const path = require('path');
const { JSDOM } = require('jsdom');

const AGENT = path.join(__dirname, '..', '..', 'MSFSBlindAssist', 'Resources', 'coherent-c680-efb-agent.js');

// A Checklists page in the shape the vendor's EFB.js (1.0.7) builds it: buildChecklistQuickNav writes
// one .cl-nav-section-item per checklist into #cl-nav-sections (an Abnormal entry carries
// cl-nav-type-<type>, its tab code in .cl-nav-tab-label and its title in .cl-nav-title), and each
// checklist is a .cl-checklist-group with a .cl-group-header and a .cl-group-body.
// entries: [{ title, code, type }] in the EFB's order; type is omitted on Normal and Emergency.
function checklistsPage(tab, entries) {
  const nav = entries.map((e, i) =>
    '<div class="cl-nav-section-item' + (e.type ? ' cl-nav-type-' + e.type : '') + (i === 0 ? ' active' : '') + '" data-cl-scroll-target="cl-x-' + i + '">' +
    (e.code ? '<span class="cl-nav-tab-label">' + e.code + '</span>' : '') +
    '<span class="cl-nav-title">' + e.title + '</span></div>').join('');
  const groups = entries.map((e, i) =>
    '<div class="cl-checklist-group" id="cl-x-' + i + '">' +
    '<div class="cl-group-header' + (e.type ? ' cl-cas-' + e.type : ' cl-cas-header') + '">' +
    (e.code ? '<span class="cl-group-header-tab">' + e.code + '</span>' : '') +
    '<span class="cl-group-header-title">' + e.title + '</span></div>' +
    '<div class="cl-group-body"><div class="checklist-item"><span class="checklist-number">1.</span>' +
    '<span class="checklist-action">STEP OF ' + e.title + '</span></div></div></div>').join('');
  return '<div id="menu-bar"><div class="menu-item" data-page="home">Home</div>' +
    '<div class="menu-item active" data-page="checklists">Checklists</div></div>' +
    '<div id="page-container"><div class="page active" id="checklists-page">' +
    '<div class="sub-nav-item active">' + tab + '</div>' +
    '<div id="cl-nav-sections">' + nav + '</div>' + groups + '</div></div>';
}

// Load a page and the real agent into jsdom. A click on a list entry makes it the active one, as the
// EFB's own handler does.
function load(html) {
  const dom = new JSDOM('<!DOCTYPE html><html><body>' + html + '</body></html>');
  const { window } = dom;
  const doc = window.document;
  global.window = window; global.document = doc; global.NodeFilter = window.NodeFilter;   // the page walk's TreeWalker
  window.Element.prototype.getBoundingClientRect = function () { return { left: 0, top: 0, right: 10, bottom: 10, width: 10, height: 10 }; };
  window.getComputedStyle = function () { return { visibility: 'visible', pointerEvents: 'auto' }; };
  const navSections = doc.getElementById('cl-nav-sections');   // only a Checklists page has one
  if (navSections) navSections.addEventListener('click', function (ev) {
    const item = ev.target.closest('.cl-nav-section-item'); if (!item) return;
    doc.querySelectorAll('.cl-nav-section-item').forEach(n => n.classList.remove('active'));
    item.classList.add('active');
  });
  window.eval(fs.readFileSync(AGENT, 'utf8'));
  return window.__MSFSBA_C680_EFB;
}

function scrape(agent) {
  const r = JSON.parse(agent.scrape());
  if (!r.ok) throw new Error(r.error);
  return r.elements;
}

module.exports = { checklistsPage, load, scrape };
