// coherent-c680-cas-agent.js — MSFSBA in-page agent for the Skyward Citation Sovereign+ PFD's
// crew alerting system (Working Title G3000 "CAS display 2"). Installed by CoherentDisplayClient
// through Runtime.evaluate (no injection) and polled through the shared __MSFSBA_DISP.scrape() contract.
// Also the airspeed tape's colour bands, read on demand (speedBands(), Shift+5) over the same socket:
// the view allows one ([C680-4]).
//
// Read from the PFD's own CAS system (msfssdk CasSystem, WTG3000 PFD.js: wtg3000-pfd → fsInstrument.casSystem;
// read 2026-12-11, MSFS 2020, WT G3000 + Skyward 1.0.7), never from the screen first: the screen shows 12 lines
// (11 split) and scrolls, so a message scrolled out of view would read as cleared ([C680-51]).
//   casActiveMessageSubject.getArray(): every message the PFD shows, in its order; each {uuid, message, priority
//     (the page's AnnunciationType), suffixes, acknowledged, acknowledgedSuffixes}. The screen text is message +
//     " " + suffixes joined by "-" (CasDisplay2.setSlot).
//   allMessages (priority → uuid → message): every active message, with .inhibited while an inhibit hides it and
//     .suppressed; activeInhibitStates: the inhibit states now set (takeoff-op-inhibit, landing-op-inhibit, ...);
//     registeredAlerts.get(uuid).inhibitedBy: the states that hide that alert.
// Rows: "cls|uuid|shown|text", "cls|uuid|new|text" (a warning or caution not acknowledged, flashing),
// "cls|uuid|hidden:state+state|text", "inhibit|state" per active state, and "source|system" last.
// Without the CAS system (another G3000 build) the screen is read: .full-cas-display-2-list's visible
// .cas-display-2-msg rows (severity -warning / -caution / -advisory, -new while unacknowledged; measured 2026-09-10),
// keyed by their text, and "source|screen" last.
// ES5 ONLY (Chromium 49). Returns "MSFSBA_DISP_INSTALLED".
(function () {
  "use strict";
  var A = {}; A.VERSION = 2;
  var CAS_LIST = ".full-cas-display-2-list", CAS_ROW = ".cas-display-2-msg";
  function txt(e) { return (e.innerText || e.textContent || "").replace(/\s+/g, " ").trim(); }
  function clean(s) { return String(s).replace(/[|\r\n]+/g, " ").replace(/\s+/g, " ").trim(); }
  function severity(e) {
    var c = " " + String(e.className) + " ";
    if (c.indexOf("cas-display-2-msg-warning") >= 0) return "warning";
    if (c.indexOf("cas-display-2-msg-caution") >= 0) return "caution";
    if (c.indexOf("cas-display-2-msg-advisory") >= 0) return "advisory";
    return "status";
  }
  function casSystem() {
    var el = document.querySelector("wtg3000-pfd"), inst = el && (el.fsInstrument || el.instrument);
    var cs = inst && inst.casSystem;
    return cs && cs.casActiveMessageSubject && typeof cs.casActiveMessageSubject.getArray === "function" ? cs : null;
  }
  // The page's own AnnunciationType names it (msfssdk: Warning, Caution, Advisory, SafeOp), reverse-mapped. Without it
  // no severity can be told: the read reports itself unavailable (A.cas), never every message as status.
  function annunciationType() { return window.msfssdk && window.msfssdk.AnnunciationType; }
  function clsOf(priority) {
    var e = annunciationType(), n = e ? e[priority] : undefined;
    if (n === "Warning") return "warning"; if (n === "Caution") return "caution"; if (n === "Advisory") return "advisory";
    return "status";
  }
  function textOf(m) { return clean((m.message || "") + (m.suffixes && m.suffixes.length ? " " + m.suffixes.join("-") : "")); }
  function isNew(m, cls) {
    if (cls !== "warning" && cls !== "caution") return false;
    if (m.suffixes && m.suffixes.length) {
      for (var i = 0; i < m.suffixes.length; i++) if (!(m.acknowledgedSuffixes && m.acknowledgedSuffixes.indexOf(m.suffixes[i]) >= 0)) return true;
      return false;
    }
    return !m.acknowledged;
  }
  function fromSystem(cs) {
    var rows = [], shown = {}, list = cs.casActiveMessageSubject.getArray();
    for (var i = 0; i < list.length; i++) {
      var m = list[i], cls = clsOf(m.priority);
      shown[m.priority + "|" + m.uuid] = true;
      rows.push(cls + "|" + clean(m.uuid) + "|" + (isNew(m, cls) ? "new" : "shown") + "|" + textOf(m));
    }
    var active = [];
    if (cs.activeInhibitStates && cs.activeInhibitStates.forEach) cs.activeInhibitStates.forEach(function (s) { active.push(String(s)); });
    if (cs.allMessages && cs.allMessages.forEach) {
      cs.allMessages.forEach(function (byUuid, priority) {
        if (!byUuid || !byUuid.forEach) return;
        byUuid.forEach(function (m, uuid) {
          if (!m || !m.inhibited || m.suppressed || shown[priority + "|" + uuid]) return;
          var def = cs.registeredAlerts && cs.registeredAlerts.get ? cs.registeredAlerts.get(uuid) : null, by = [];
          var states = (def && def.inhibitedBy) || [];
          for (var k = 0; k < states.length; k++) if (active.indexOf(states[k]) >= 0) by.push(clean(states[k]));
          rows.push(clsOf(priority) + "|" + clean(uuid) + "|hidden:" + by.join("+") + "|" + textOf(m));
        });
      });
    }
    for (var a = 0; a < active.length; a++) rows.push("inhibit|" + clean(active[a]));
    return rows;
  }
  function fromScreen() {
    var list = document.querySelector(CAS_LIST); if (!list) return [];
    var out = [], rows = list.querySelectorAll(CAS_ROW);
    for (var i = 0; i < rows.length; i++) {
      var r = rows[i], rect = r.getBoundingClientRect();
      if (rect.width === 0 || rect.height === 0) continue;
      var t = clean(txt(r)); if (!t) continue;
      var cls = severity(r), fresh = (" " + String(r.className) + " ").indexOf(" cas-display-2-msg-new ") >= 0;
      out.push(cls + "|" + t + "|" + (fresh ? "new" : "shown") + "|" + t);
    }
    return out;
  }
  // The last row names the source, "source|system" or "source|screen": the two key a message differently (uuid or
  // text), so the tracker re-baselines when the source changes instead of saying every message cleared and posted.
  // A CAS system whose severities cannot be named reads "state=unavailable" and "why=…", as the MFD agent's FMA does.
  A.cas = function () {
    try {
      var cs = casSystem();
      if (cs && !annunciationType()) return JSON.stringify({ ok: true, source: "system", rows: ["state=unavailable", "why=no msfssdk AnnunciationType on the page"] });
      var source = cs ? "system" : "screen", rows = cs ? fromSystem(cs) : fromScreen();
      rows.push("source|" + source);
      return JSON.stringify({ ok: true, source: source, rows: rows });
    } catch (e) { return JSON.stringify({ ok: false, error: String(e), rows: [] }); }
  };
  // The shared contract: one row per message (above), one per active inhibit, the source last.
  A.scrape = function () {
    var r = JSON.parse(A.cas());
    return JSON.stringify({ ok: r.ok, rows: r.rows, error: r.error });
  };
  // ---- The airspeed tape's colour bands (Shift+5), read on demand -------------------------------------
  // The bands are the aircraft's PANEL.XML <AirspeedIndicator><ColorRanges>, which the PFD parses into
  // instrumentConfig.airspeedIndicator.colorRangeDefinitions (WT PFD.js ColorRangeConfig): per band a colour
  // and two endpoint factories. An AoA endpoint is the PFD's own estimate, sqrt(normAoaIasCoef / normAoa),
  // from the PFD instrument pane's DefaultAoaDataProvider (garminsdk.js): the coefficient is smoothed
  // normAoa x IAS squared, null on the ground or with the AoA or ADC failed, when the PFD draws no AoA band.
  // Each endpoint is resolved against that provider exactly as the tape does and destroyed after; an
  // endpoint this context cannot resolve (another type) reads null. Measured 2026-12-11 on MSFS 2020 at
  // the gate: bands Yellow, Red, BarberPole; the left pane is PfdInstrumentContainer; coefficient null.
  A.speedBands = function () {
    try {
      var el = document.querySelector("wtg3000-pfd"), inst = el && (el.fsInstrument || el.instrument);
      if (!inst) return JSON.stringify({ ok: false, error: "no wtg3000-pfd" });
      var cfg = inst.instrumentConfig && inst.instrumentConfig.airspeedIndicator;
      var defs = cfg && cfg.colorRangeDefinitions;
      if (!defs) return JSON.stringify({ ok: false, error: "no airspeed colour bands" });
      var pc = inst.displayPaneContainerRef && inst.displayPaneContainerRef.instance, aoa = null;
      var panes = ["leftPaneRef", "rightPaneRef"];
      for (var p = 0; p < panes.length && !aoa; p++) {
        try { var v = pc[panes[p]].instance.activeView.get(); if (v && v.aoaDataProvider) aoa = v.aoaDataProvider; } catch (x) { }
      }
      if (!aoa) return JSON.stringify({ ok: false, error: "no PFD AoA data" });
      var coef = aoa.normAoaIasCoef.get();
      var ctx = { normAoaIasCoef: aoa.normAoaIasCoef, estimateIasFromNormAoa: function (n) { return aoa.estimateIasFromNormAoa(n); } };
      function resolve(factory) {
        try {
          var r = factory(ctx), raw = r && r.value, n = typeof raw === "number" ? raw : raw && typeof raw.get === "function" ? raw.get() : NaN;
          if (r && typeof r.destroy === "function") r.destroy();
          return typeof n === "number" && isFinite(n) ? n : null;
        } catch (x) { return null; }
      }
      var bands = [];
      for (var i = 0; i < defs.length; i++) bands.push({ color: String(defs[i].color), min: resolve(defs[i].minimum), max: resolve(defs[i].maximum) });
      var ground = false; try { ground = !!aoa.isOnGround.get(); } catch (x) { }
      var failed = false; try { failed = !!aoa.isDataFailed.get(); } catch (x) { }
      return JSON.stringify({ ok: true, coef: coef === null || coef === undefined ? null : coef, onGround: ground, failed: failed, bands: bands });
    } catch (e) { return JSON.stringify({ ok: false, error: String(e) }); }
  };
  // The PFD's message indicator: an icon in the top-left corner with a word under it, MSG (a system message), CPDLC
  // or ACARS, one ImgTouchButton each in one slot (class "slot-3 message-button", SovereignPfdPlugins.js). On the PFD
  // a button is shown only while its kind waits and the indicator flashes (750 ms lit, 250 ms dark), so the one
  // showing IS the waiting state: photographed 2026-12-17 for all three. The word is the button's own text; with
  // none showing the label is empty.
  A.messageIndicator = function () {
    try {
      var els = document.querySelectorAll(".slot-3.message-button"), label = "";
      for (var i = 0; i < els.length; i++) {
        var e = els[i];
        if (e.classList.contains("touch-button-hidden") || getComputedStyle(e).display === "none") continue;
        label = String(e.textContent || "").replace(/\s+/g, " ").trim();
        if (label) break;
      }
      return JSON.stringify({ ok: true, label: label });
    } catch (e) { return JSON.stringify({ ok: false, error: String(e) }); }
  };
  window.__MSFSBA_C680_CAS = A; window.__MSFSBA_DISP = A;
  return "MSFSBA_DISP_INSTALLED";
})();
