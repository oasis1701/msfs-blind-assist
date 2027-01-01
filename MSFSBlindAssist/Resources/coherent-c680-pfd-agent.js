// coherent-c680-pfd-agent.js — MSFSBA in-page agent for one Skyward Citation Sovereign+ PFD (WT G3000
// PFD view): what the PFD screen shows beyond the PFD readout BA builds from SimVars (C680PfdReadout: the
// FMA, autopilot, speed, altitude, vertical speed, heading, baro, minimums, VNAV and the deviation needles).
// Read on demand (__MSFSBA_C680_PFD.extras()). Installed by CoherentDisplayClient, or added beside the CAS
// agent on the pilot PFD's socket (one inspector socket per view, [C680-4]); it never replaces the
// __MSFSBA_DISP another agent installed there.
//
// Measured 2026-12-11 on the live aircraft (MSFS 2020, WT G3000 1.2.4), classes from the WT G3000 v2 source
// (PFD.js, garminsdk.js): the instruments are the children of .pfd-instrument-container; the bottom
// strip .bottom-info holds .bottom-info-cell-a-slot-left (TAS, GS) and -right (the wind), .time-info (TMR,
// UTC), .nav-status (the active leg, DIS, ETE), .nav-dme-info and the two .bottom-info-bearing-info-wrapper
// (bearing pointers 1 and 2). A blank field is underscores; the C# side words those.
// Syntax: ES5 (no let/const, arrows, classes or template strings) plus function declarations inside blocks under
// strict mode (wind()'s arrow), which Coherent GT's Chromium 49 runs: this agent has read the live PFD since
// 2026-12-11. Returns "MSFSBA_DISP_INSTALLED".
(function () {
  "use strict";
  var A = {}; A.VERSION = 1;
  function cls(e) { return e ? " " + String(e.getAttribute("class") || "") + " " : ""; }
  function hasCls(e, c) { return cls(e).indexOf(" " + c + " ") >= 0; }
  function visible(e) {
    if (!e) return false;
    var r = e.getBoundingClientRect(); if (!(r.width > 0 && r.height > 0)) return false;
    try { var cs = window.getComputedStyle(e); return cs.visibility !== "hidden" && cs.display !== "none"; } catch (x) { return true; }
  }
  // The text the pilot sees inside `el`: text nodes whose parents show, outside SVG drawings, in reading
  // order (top to bottom, then left to right), lines joined with ", ".
  function shownLines(el, skip) {
    if (!el || !visible(el)) return "";
    var items = [], w = document.createTreeWalker(el, NodeFilter.SHOW_TEXT, null, false), n;
    while ((n = w.nextNode())) {
      var p = n.parentNode, t = String(n.nodeValue || "").replace(/\s+/g, " ").trim();
      if (!t || !p || p.nodeType !== 1 || !visible(p)) continue;
      if (skip && skip(p)) continue;
      var s = p, inSvg = false; while (s && s !== el) { if (String(s.tagName).toLowerCase() === "svg") { inSvg = true; break; } s = s.parentNode; }
      if (inSvg) continue;
      var r = p.getBoundingClientRect(); items.push({ t: t, x: r.left, y: r.top + r.height / 2 });
    }
    items.sort(function (a, b) { return (Math.abs(a.y - b.y) > 8 ? a.y - b.y : 0) || (a.x - b.x); });
    var lines = [], cur = null, cy = -999;
    for (var i = 0; i < items.length; i++) {
      if (Math.abs(items[i].y - cy) > 8) { if (cur !== null) lines.push(cur); cur = items[i].t; cy = items[i].y; }
      else cur += " " + items[i].t;
    }
    if (cur !== null) lines.push(cur);
    return lines.join(", ").replace(/\s+°/g, "°");
  }
  function one(root, sel) { var e = root ? root.querySelector(sel) : null; return e && visible(e) ? shownLines(e) : ""; }
  // The rotation in degrees of an element's own style.transform ("rotate3d(0, 0, 1, 40deg)"), or NaN.
  function rotationOf(e) {
    var m = e ? /(-?[\d.]+)deg\s*\)\s*$/.exec(String(e.style.transform || "")) : null;
    return m ? parseFloat(m[1]) : NaN;
  }
  // The wind box (garminsdk WindDisplay): option 1 is headwind / crosswind with arrows (the bottom arrow
  // shows for a headwind, the top one for a tailwind, the left one for wind from the right, the right one
  // for wind from the left); option 2 a speed and an arrow turned to the wind relative to the nose;
  // option 3 the direction the wind is from and its speed. NO WIND DATA is its own text.
  function wind(slot) {
    if (!slot || !visible(slot)) return "";
    var nd = slot.querySelector(".wind-no-data"); if (nd && visible(nd)) return "Wind: " + shownLines(nd);
    var o1 = slot.querySelector(".wind-option1");
    if (o1 && visible(o1)) {
      var parts = [], hw = one(o1, ".wind-option1-headwind"), xw = one(o1, ".wind-option1-crosswind");
      function arrow(side) { var a = o1.querySelector(".wind-option1-arrow-" + side); return a && visible(a); }
      if (hw) parts.push((arrow("top") ? "tailwind " : "headwind ") + hw);
      if (xw) parts.push("crosswind " + xw + (arrow("left") ? " from the right" : arrow("right") ? " from the left" : ""));
      return parts.length ? "Wind: " + parts.join(", ") : "";
    }
    var o2 = slot.querySelector(".wind-option2");
    if (o2 && visible(o2)) {
      var sp = one(o2, ".wind-option2-speed"), rot = rotationOf(o2.querySelector(".wind-option2-arrow"));
      return "Wind: " + sp + (isNaN(rot) ? "" : ", arrow at " + Math.round(((rot % 360) + 360) % 360) + "° from the nose");
    }
    var o3 = slot.querySelector(".wind-option3");
    if (o3 && visible(o3)) return "Wind: from " + one(o3, ".wind-option3-direction") + " at " + one(o3, ".wind-option3-speed");
    return "";
  }
  // The blocks the PFD readout already says from SimVars, and the CAS list (its own window and
  // announcements): never read here, except the AOA gauge and the speed tape's VSPEEDS box, which the readout
  // does not say (read by A.extras before this list applies). Everything else on the screen is.
  var SAID_ELSEWHERE = ["horizon-display", "fma", "full-cas-display-2", "airspeed", "altimeter", "vsi-container", "vdi", "aoa", "bottom-info"];
  function saidElsewhere(e) { for (var i = 0; i < SAID_ELSEWHERE.length; i++) if (hasCls(e, SAID_ELSEWHERE[i])) return true; return false; }
  // A block's name for its line, from its own first class ("traffic-annunc" is "Traffic annunc"), when the
  // block's text does not name itself.
  function blockName(e) {
    var c = String(e.getAttribute("class") || "").split(/\s+/)[0] || "";
    c = c.replace(/-/g, " "); return c.charAt(0).toUpperCase() + c.slice(1);
  }
  // The AOA gauge (garminsdk AoaIndicator): the digital readout when the gauge has one, else the needle's rotation
  // turned back into the normalized angle of attack the gauge draws: the advanced gauge (.aoa-advanced) turns from 0
  // degrees at 0.2 to -180 at 1.0, the simple one from 0 at 0 to 90 at 1.0. aoa-caution / aoa-warning colour it.
  function aoa(block) {
    var ro = block.querySelector(".aoa-readout"), value = ro && visible(ro) ? shownLines(ro) : "";
    if (!value) {
      var rot = rotationOf(block.querySelector(".aoa-gauge-needle"));
      if (isNaN(rot)) return "";
      var adv = hasCls(block, "aoa-advanced"), min = adv ? 0.2 : 0, max = adv ? -180 : 90;
      var n = min + (rot / max) * (1 - min); n = Math.max(0, Math.min(1, n));
      value = n.toFixed(2);
    }
    var col = hasCls(block, "aoa-warning") ? " red" : hasCls(block, "aoa-caution") ? " amber" : "";
    return "AOA " + value + col;
  }
  // The V-speed bugs' numbers as the tape draws them (garminsdk AirspeedIndicator, WT G3000 PFD.js): below the tape's
  // scale (on the ground) each set bug is an off-scale label, its value then its bug label ("105 AP"); with the speed
  // on the scale the landing bugs (Vapp AP, Vref RF) also show a legend, its name then its value ("AP 105"). A bug
  // drawn on the tape itself carries only its label, never a number, so it is not read. Each shown item is said as it
  // reads, top to bottom.
  function speedBugs(tape) {
    var els = tape.querySelectorAll(".airspeed-vspeed-offscale-label, .airspeed-vspeed-legend"), items = [];
    for (var i = 0; i < els.length; i++) {
      if (!visible(els[i])) continue;
      var t = shownLines(els[i]).replace(/,\s*/g, " "); if (!t) continue;
      var r = els[i].getBoundingClientRect(); items.push({ t: t, x: r.left, y: r.top, i: i });
    }
    items.sort(function (a, c) { return (a.y - c.y) || (a.x - c.x) || (a.i - c.i); });
    var out = []; for (var k = 0; k < items.length; k++) out.push(items[k].t);
    return out.join(", ");
  }
  A.extras = function () {
    try {
      var root = document.querySelector(".pfd-instrument-container"), rows = [];
      if (!root || !visible(root)) return JSON.stringify({ ok: true, rows: rows });
      // The preselect box shows dashes until the preselect is first moved (msfssdk AltitudeSelectManager initOnInput:
      // 'alt_select_is_initialized'); the SimVar then still reads 0, so the readout is told (measured 2026-12-12).
      var dashes = root.querySelector(".altimeter-selectedalt-default"), selText = root.querySelector(".altimeter-selectedalt-text");
      var preselectSet = dashes && visible(dashes) ? false : (selText && visible(selText) ? true : null);
      // The Meters Overlay (PFD Settings) shows the indicated and the selected altitude in metres beside the tape
      // (garminsdk MetricIndicatedAltDisplay, MetricSelectedAltitudeDisplay: display:none while the overlay is off).
      // Their own text, number and unit ("13108 M"); "" when hidden. A selected box showing its dashes is not read:
      // the preselect row already says not set.
      var metricAlt = one(root, ".altimeter-metric-indicatedalt-value");
      var metricPreselect = one(root, ".altimeter-metric-selectedalt-text");
      var kids = root.children;
      for (var i = 0; i < kids.length; i++) {
        var b = kids[i]; if (!visible(b)) continue;
        if (hasCls(b, "aoa")) { var ao = aoa(b); if (ao) rows.push(ao); continue; }
        if (hasCls(b, "airspeed")) {
          // The speed tape's VSPEEDS box (garminsdk AirspeedVSpeedAnnunciation): shown while not every takeoff V-speed
          // bug is on (-takeoff) or, on an approach, not every landing one (-landing). The tape renders one box per kind,
          // each hiding itself with display:none, the landing one first (measured 2026-12-14): every box is checked.
          var vsas = b.querySelectorAll(".airspeed-vspeed-annunciation");
          for (var va = 0; va < vsas.length; va++)
            if (visible(vsas[va])) rows.push("VSPEEDS flag: " + (hasCls(vsas[va], "airspeed-vspeed-annunciation-landing") ? "landing" : "takeoff") + " speed bugs not all shown");
          var bugs = speedBugs(b); if (bugs) rows.push("Speed bugs: " + bugs);
          continue;
        }
        if (saidElsewhere(b)) continue;
        if (hasCls(b, "hsi")) {
          // The HSI: its nav source and scale ("FMS", "TERM"), the heading-bug and course boxes ("HDG 360°",
          // "DTK 158°"), and its other labels; the rose's own heading readout is the readout's heading.
          var src = one(b, ".hsi-rose-nav-source"), sens = one(b, ".hsi-rose-nav-sensitivity"), boxes = [];
          var bx = b.querySelectorAll(".hsi-hdgcrs-box");
          for (var k = 0; k < bx.length; k++) { var t = shownLines(bx[k]); if (t) boxes.push(t); }
          if (src) rows.push("Nav source: " + src + (sens ? ", " + sens : ""));
          if (boxes.length) rows.push(boxes.join(", "));
          var rest = shownLines(b, function (p) {
            var q = p; while (q && q !== b) { if (hasCls(q, "hsi-hdgcrs-box") || hasCls(q, "hsi-rose-nav-source") || hasCls(q, "hsi-rose-nav-sensitivity") || hasCls(q, "hsi-rose-hdg-box") || hasCls(q, "hsi-compass")) return true; q = q.parentNode; }
            return false;
          });
          if (rest) rows.push("HSI: " + rest);
          continue;
        }
        if (hasCls(b, "inset-map-container")) { rows.push("Inset map shown"); continue; }
        var text = shownLines(b);
        if (!text) continue;
        // A block whose text starts with its own caption ("COM 1 …", "RA 5", "TA ONLY") reads as is.
        rows.push(/^[A-Z]/.test(text) ? text : blockName(b) + ": " + text);
      }
      var bottom = root.querySelector(".bottom-info");
      if (bottom && visible(bottom)) {
        var speeds = one(bottom, ".bottom-info-cell-a-slot-left"); if (speeds) rows.push(speeds);
        var w = wind(bottom.querySelector(".bottom-info-cell-a-slot-right")); if (w) rows.push(w);
        var leg = bottom.querySelector(".nav-status-leg");
        if (leg && visible(leg)) {
          var from = one(leg, ".nav-status-leg-from .nav-status-leg-text"), to = one(leg, ".nav-status-leg-to .nav-status-leg-text");
          // Each field slot ("DIS 4.9 NM", "ETE __:__") is its own item; side by side they would run together.
          var slots = bottom.querySelectorAll(".nav-status-field-slot"), fl = [];
          for (var f = 0; f < slots.length; f++) { var st = shownLines(slots[f]); if (st) fl.push(st); }
          var fields = fl.length ? fl.join(", ") : one(bottom, ".nav-status-fields");
          if (from || to) rows.push("Active leg: " + (from ? from + " to " : "to ") + to + (fields ? ", " + fields : ""));
        }
        var alert = one(bottom, ".nav-status-alert-text"); if (alert) rows.push(alert);
        var dme = bottom.querySelector(".nav-dme-info");
        var dmeText = dme && visible(dme) ? shownLines(dme) : "";
        if (dmeText && !/NaN/.test(dmeText)) rows.push("NAV DME: " + dmeText);
        var brgs = bottom.querySelectorAll(".bottom-info-bearing-info-wrapper");
        for (var j = 0; j < brgs.length; j++) {
          var bi = shownLines(brgs[j]);
          if (bi && /[A-Za-z0-9]/.test(bi.replace(/NM|°/g, ""))) rows.push("Bearing " + (j + 1) + ": " + bi);
        }
        var time = one(bottom, ".time-info"); if (time) rows.push(time);
      }
      return JSON.stringify({ ok: true, rows: rows, preselectSet: preselectSet, metricAlt: metricAlt, metricPreselect: metricPreselect });
    } catch (e) { return JSON.stringify({ ok: false, error: String(e), rows: [] }); }
  };
  window.__MSFSBA_C680_PFD = A;
  // The pilot PFD's socket already runs the CAS agent's __MSFSBA_DISP; the copilot PFD's client polls this one.
  if (!window.__MSFSBA_DISP) window.__MSFSBA_DISP = { scrape: function () { return JSON.stringify({ ok: true, rows: [] }); } };
  return "MSFSBA_DISP_INSTALLED";
})();
