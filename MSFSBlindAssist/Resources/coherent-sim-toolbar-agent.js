// MSFS Blind Assist: script for MSFS 2024's own toolbar page.
//
// Runs inside the sim's toolbar page (Coherent page "Toolbar", coui://html_UI/Global/Panel.html,
// the URL every panel page shares; its ui-panel's m_panelInfos.panelID is PANEL_TOOLBAR_REWORKED).
// Evaluated on every call, one-shot: it defines window.__MSFSBA_SIM_TOOLBAR again each time and
// installs nothing else: no listener, no timer. Background: docs/sim-toolbar.md.
//
//   identify()  -> JSON string. {"panelId":"<ui-panel's m_panelInfos.panelID, or ''>"}
//   list(ids)   -> JSON string. {"ok":true,"panels":[{"id","name","state"}]}: each asked ID, in the
//                  asked order, that has a toolbar button. name is the button's shown title (the
//                  sim's own language), state is the panel's state ("Invisible" when closed).
//   toggle(id)  -> JSON string. {"ok":true,"before":"<state>"} after one press of that button,
//                  or {"ok":false,"why":"missing"}.
//
// Panels are found by ID, never by their translated text. A press is the button's own
// manipulator._toggleVisible(), the function the page registers as its click handler. Nothing is
// focused.
//
// ES5 only: the page runs in the sim's Coherent GT engine.
(function () {
  'use strict';

  function trim(s) { return String(s === null || s === undefined ? '' : s).replace(/^\s+|\s+$/g, ''); }

  // An element's text from its text nodes, never textContent: a text-marquee's textContent reads
  // undefined in the sim (docs/sim-toolbar.md, "Traps").
  function textOf(el) {
    var out = '';
    for (var n = el.firstChild; n; n = n.nextSibling) {
      if (n.nodeType === 3) out += n.nodeValue;
      else if (n.nodeType === 1) out += textOf(n);
    }
    return out;
  }

  // A button's shown title: the first [name=Title] in it that holds text. Whether it is rendered
  // is not asked: in the captured toolbar no button's title is.
  function titleOf(button) {
    var titles = button.querySelectorAll('[name=Title]');
    for (var i = 0; i < titles.length; i++) {
      var t = trim(textOf(titles[i]));
      if (t) return t;
    }
    return '';
  }

  function panelDataOf(button) {
    var m = button.manipulator;
    if (!m || typeof m.getData !== 'function') return null;
    var d = m.getData();
    return d && d.panelData ? d.panelData : null;
  }

  function buttonFor(id) {
    var buttons = document.querySelectorAll('[name=IconButton_ToolBar]');
    for (var i = 0; i < buttons.length; i++) {
      var p = panelDataOf(buttons[i]);
      if (p && p.id === id) return { el: buttons[i], panel: p };
    }
    return null;
  }

  function identify() {
    var panel = document.querySelector('ui-panel');
    var infos = panel && panel.m_panelInfos;
    var id = infos && infos.panelID ? String(infos.panelID) : '';
    return JSON.stringify({ panelId: id });
  }

  function list(ids) {
    var panels = [];
    for (var i = 0; i < ids.length; i++) {
      var b = buttonFor(ids[i]);
      if (!b) continue;
      panels.push({ id: ids[i], name: titleOf(b.el), state: trim(b.panel.state) });
    }
    return JSON.stringify({ ok: true, panels: panels });
  }

  function toggle(id) {
    var b = buttonFor(id);
    if (!b || typeof b.el.manipulator._toggleVisible !== 'function') return JSON.stringify({ ok: false, why: 'missing' });
    var before = trim(b.panel.state);
    b.el.manipulator._toggleVisible();
    return JSON.stringify({ ok: true, before: before });
  }

  window.__MSFSBA_SIM_TOOLBAR = { identify: identify, list: list, toggle: toggle };
})();
