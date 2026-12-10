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
      var title = b.el.querySelector('[name=Title]');
      panels.push({ id: ids[i], name: trim(title ? title.textContent : ''), state: trim(b.panel.state) });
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
