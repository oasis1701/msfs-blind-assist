// coherent-c680-mfd-agent.js — MSFSBA in-page agent for the Skyward Citation Sovereign+ MFD: the
// autopilot's FMA (polled continuously through the shared __MSFSBA_DISP.scrape() contract), the
// engine indication strip, the display panes and the FMS destination (each read on demand).
// Installed by CoherentDisplayClient through Runtime.evaluate (no injection).
//
// Measured 2026-09-10 on the live aircraft: the strip is .eis; the primary gauges are
// .arc-gauge (title .gauge-title, values .arc-gauge-digital-readout), the secondary rows
// .sec-eng-data-row (.sec-eng-data-title, .sec-eng-data-value), and each system group is a
// *-section carrying an .eis-title-text (TRIM, FUEL QTY, FLAPS, GEAR, APU, HYDRAULICS,
// ELECTRICAL). TRIM, FUEL QTY, FLAPS, APU, HYDRAULICS and ELECTRICAL are read by class (eisGroup);
// any other group's row is its visible leaf texts read left to right, line by line.
// Syntax: ES5 (no let/const, arrows, classes or template strings) plus function declarations inside blocks under
// strict mode (A.speeds' val), which Coherent GT's Chromium 49 runs: A.speeds read the live MFD 2026-12-11.
// Returns "MSFSBA_DISP_INSTALLED".
(function () {
  "use strict";
  var A = {}; A.VERSION = 1;
  function txt(e) { return (e.innerText || e.textContent || "").replace(/\s+/g, " ").trim(); }
  function visible(e) {
    var r = e.getBoundingClientRect(); if (!(r.width > 0 && r.height > 0)) return false;
    try { return window.getComputedStyle(e).visibility !== "hidden"; } catch (x) { return true; }
  }
  // Every visible leaf inside `root`, sorted top-to-bottom then left-to-right, joined line by line.
  function leavesInReadingOrder(root, skipText) { return readingOrderLines(root, skipText).join(", "); }
  // The same leaves as lines: those within 10 px of height side by side, space-joined.
  function readingOrderLines(root, skipText) {
    var items = []; var els = root.querySelectorAll("*");
    for (var i = 0; i < els.length; i++) {
      var e = els[i]; if (e.children.length || !visible(e)) continue;
      var t = txt(e); if (!t || t === skipText) continue;
      var r = e.getBoundingClientRect(); items.push({ t: t, x: Math.round(r.left), y: Math.round(r.top + r.height / 2) });
    }
    items.sort(function (a, b) { return (Math.round(a.y / 10) - Math.round(b.y / 10)) || (a.x - b.x); });
    var lines = []; var cur = null; var cy = -999;
    for (var j = 0; j < items.length; j++) {
      if (Math.abs(items[j].y - cy) > 10) { if (cur !== null) lines.push(cur); cur = items[j].t; cy = items[j].y; }
      else cur += " " + items[j].t;
    }
    if (cur !== null) lines.push(cur);
    return lines;
  }
  // Four strip groups need reading by class, not by position (measured 2026-09-15, in flight):
  // TRIM is three pointer gauges of which only the stabilizer has a number (.elevator-trim-readout);
  // FUEL QTY names every figure (.fuel-total-value, .fuel-qty-left/right, .fuel-temp-left/right);
  // HYDRAULICS' values are spans with a child, which a leaf walk skipped ("PRESSURE VOLUME, PSI CU IN"
  // with no numbers); ELECTRICAL puts each .electrical-label BETWEEN its left and right value, which a
  // position sort jumbled ("28 28 GEN V"). Null means "read the group generically".
  //
  // Three more read by class (measured 2026-12-05, MSFS 2020, Skyward 1.0.7, APU running):
  // FLAPS has no number at all: an SVG scale of <text> labels (UP, 1, 2, FULL) and a white .flaps-needle and a
  // cyan .flaps-cyan-carrot (the selected position), each placed only by its style.transform rotation
  // (.flaps-up "UP" replaces the scale airborne after 30 s flaps up). See flapsPosition.
  // APU's EGT value is a bare TEXT NODE of its .apu-row beside the .apu-label, which a leaf walk skips.
  // ELECTRICAL's .electrical-apu-row (shown while the APU generator is on) nests its own .electrical-label
  // spans ("APU", "A", "V"), which are not rows: only labels that are children of the .electrical-row are.
  function one(root, sel) { var e = root.querySelector(sel); return e && visible(e) ? txt(e) : ""; }
  // An element's text nodes in order, trimmed, without those inside `skip` (an element or null).
  function textPieces(el, skip) {
    var pieces = [], w = document.createTreeWalker(el, NodeFilter.SHOW_TEXT, null, false), n;
    while ((n = w.nextNode())) {
      if (skip && skip.contains(n)) continue;
      var pt = String(n.nodeValue || "").replace(/\s+/g, " ").trim(); if (pt) pieces.push(pt);
    }
    return pieces;
  }
  // The rotation in degrees an element's own style.transform gives it ("rotate3d(0, 0, 1, 25.33deg)"), or NaN.
  function rotationOf(e) {
    var m = e ? /(-?[\d.]+)deg\s*\)\s*$/.exec(String(e.style.transform || "")) : null;
    return m ? parseFloat(m[1]) : NaN;
  }
  // The flap position as the scale's own labels name it. The needle and the carrot turn about the same point
  // (the needle's transform-origin), clockwise from pointing right, as each label sits from that point; so each
  // label's angle is measured from the page (its centre seen from the needle's pivot) and the needle is named by
  // the nearest. Needle and carrot both at one detent (within 2.5 deg: the vendor parks them a degree apart)
  // means the flaps are at the selected position; otherwise the needle is read on its own ("between 1 and 2"
  // while it travels) and the carrot is added as ", selected <label>".
  function flapsPosition(group) {
    var box = group.querySelector(".flaps-indicator-container"), needle = group.querySelector(".flaps-needle");
    if (!box || !needle) return null;
    var p = needle.offsetParent || needle.parentElement, pr = p.getBoundingClientRect(), o = [0, 0];
    try { var om = /(-?[\d.]+)px\s+(-?[\d.]+)px/.exec(window.getComputedStyle(needle).transformOrigin || ""); if (om) o = [parseFloat(om[1]), parseFloat(om[2])]; } catch (x) { }
    var px = pr.left + (needle.offsetLeft || 0) + o[0], py = pr.top + (needle.offsetTop || 0) + o[1];
    var svg = box.querySelector("svg"), sr = svg ? svg.getBoundingClientRect() : { left: 0, top: 0 };
    var texts = box.querySelectorAll("text"), labels = [];
    for (var i = 0; i < texts.length; i++) {
      var name = txt(texts[i]); if (!name) continue;
      var r = texts[i].getBoundingClientRect(), cx, cy;
      if (r.width > 0 && r.height > 0) { cx = r.left + r.width / 2; cy = r.top + r.height / 2; }
      else { cx = sr.left + parseFloat(texts[i].getAttribute("x") || 0); cy = sr.top + parseFloat(texts[i].getAttribute("y") || 0); }
      labels.push({ name: name, a: Math.atan2(cy - py, cx - px) * 180 / Math.PI });
    }
    var n = rotationOf(needle), c = rotationOf(group.querySelector(".flaps-cyan-carrot"));
    if (!labels.length || isNaN(n)) return null;
    labels.sort(function (a, b) { return a.a - b.a; });
    function nearest(a) {
      var best = 0;
      for (var k = 1; k < labels.length; k++) if (Math.abs(labels[k].a - a) < Math.abs(labels[best].a - a)) best = k;
      return best;
    }
    function describe(a) {
      var k = nearest(a), d = a - labels[k].a, j = d < 0 ? k - 1 : k + 1;
      if (j < 0 || j >= labels.length || Math.abs(d) <= Math.abs(labels[j].a - labels[k].a) / 4) return labels[k].name;
      return "between " + labels[Math.min(j, k)].name + " and " + labels[Math.max(j, k)].name;
    }
    if (isNaN(c)) return describe(n);
    if (Math.abs(n - c) <= 2.5) return labels[nearest(c)].name;
    return describe(n) + ", selected " + labels[nearest(c)].name;
  }
  function eisGroup(group) {
    var c = " " + group.className + " ";
    if (c.indexOf(" trim-section ") >= 0) {
      var stab = one(group, ".elevator-trim-readout");
      return stab ? "stabilizer " + stab.replace("−", "-") : "";
    }
    if (c.indexOf(" fuel-section ") >= 0) {
      // The unit the group draws beside the total (.fuel-lbs-label), else the avionics' own weight unit.
      return "total " + one(group, ".fuel-total-value") + " " + (one(group, ".fuel-lbs-label") || avionicsWeightUnit()) +
        ", left " + one(group, ".fuel-qty-left") + ", right " + one(group, ".fuel-qty-right") +
        ", fuel temperature left " + one(group, ".fuel-temp-left") + ", right " + one(group, ".fuel-temp-right") + " °C";
    }
    if (c.indexOf(" hydraulics-section ") >= 0) {
      // Each value named by its own class (SovereignMfdPlugins.js 1.0.7, read 2026-12-18): the accumulator pressure is
      // .hydraulics-pressure-row, the reservoir volume .hydraulics-value-white; a hidden one is left out, never shifted.
      var hydValue = function (sel) {
        var v = group.querySelector(sel); if (!v || !visible(v)) return "";
        var unit = v.nextElementSibling && hasClass(v.nextElementSibling, "hydraulics-label") ? txt(v.nextElementSibling) : "";
        // The unit can be a child of the value span ("3000<span>PSI</span>"): join the pieces with a space.
        return textPieces(v, null).join(" ") + (unit ? " " + unit : "");
      };
      var hp = hydValue(".hydraulics-pressure-row"), hv = hydValue(".hydraulics-value-white"), hyd = [];
      if (hp) hyd.push("pressure " + hp);
      if (hv) hyd.push("volume " + hv);
      return hyd.length ? hyd.join(", ") : null;
    }
    if (c.indexOf(" electrical-section ") >= 0) {
      var labels = group.querySelectorAll(".electrical-label"), rows = [];
      for (var k = 0; k < labels.length; k++) {
        var lp = labels[k].parentElement;
        if (!lp || !/ electrical-row /.test(" " + lp.className + " ") || !visible(labels[k])) continue;
        var l = labels[k].previousElementSibling, r = labels[k].nextElementSibling;
        rows.push(txt(labels[k]) + " left " + (l ? txt(l) : "") + ", right " + (r ? txt(r) : ""));
      }
      var apu = group.querySelector(".electrical-apu-row");
      if (apu && visible(apu)) {
        var av = apu.querySelectorAll(".electrical-apu-value-label"), ap = [];
        for (var m = 0; m < av.length; m++) if (visible(av[m])) ap.push(textPieces(av[m], null).join(" "));
        if (ap.length) rows.push("APU " + ap.join(", "));
      }
      return rows.length ? rows.join("; ") : null;
    }
    if (c.indexOf(" apu-section ") >= 0) {
      if (one(group, ".apu-off")) return one(group, ".apu-off");
      var arows = group.querySelectorAll(".apu-row"), out = [];
      for (var q = 0; q < arows.length; q++) {
        if (!visible(arows[q])) continue;
        var al = arows[q].querySelector(".apu-label");
        out.push(((al ? txt(al) + " " : "") + textPieces(arows[q], al).join(" ")).trim());
      }
      return out.length ? out.join(", ") : null;
    }
    if (c.indexOf(" flaps-section ") >= 0) {
      // The vendor toggles a "hidden" class on .flaps-up and on the scale's container.
      var up = group.querySelector(".flaps-up:not(.hidden)");
      if (up && visible(up)) return txt(up);
      return flapsPosition(group);
    }
    return null;
  }
  // ---- The engine indication strip (Alt+E) ------------------------------------------------------
  // Read block by block in the strip's own order: the vendor's renderEis (SovereignMfdPlugins.js, Skyward 1.0.7, read
  // 2026-12-11) builds .eis from these blocks, several of them without a title (engine gauges with the T/R and FADEC
  // boxes, secondary data, spoiler panels, gear, temperatures, cabin), which a title-only walk never read.
  // Colours are said as words where the page paints a limit: "red" for the vendor's warning classes
  // (sovereign-eis-warning-text, arc-gauge-redline, the needle's .warning), "amber" for its caution classes.
  function hasClass(e, c) { return !!e && (" " + String(e.getAttribute("class") || "") + " ").replace(/\s+/g, " ").indexOf(" " + c + " ") >= 0; }
  function limitColour(e) {
    if (!e) return "";
    var c = " " + String(e.getAttribute("class") || "") + " ";
    if (/ sovereign-eis-warning-text | arc-gauge-redline | warning /.test(c)) return "red";
    if (/ sovereign-eis-caution-text(-only)? | caution /.test(c)) return "amber";
    return "";
  }
  // Values side by side, left engine first: "85.2 85.3"; once one carries a word, comma-separated ("104.0 red, 85.3").
  function pair(parts) {
    for (var i = 0; i < parts.length; i++) if (/\s/.test(parts[i])) return parts.join(", ");
    return parts.join(" ");
  }
  function minus(s) { return String(s).replace(/−/g, "-"); }
  // The MFD plugin that renders the strip, for the values the strip draws only as a pointer (N1 target and max bugs,
  // aileron and rudder trim): its eisDataProvider is what renderEis hands the strip.
  function eisData() {
    try {
      var el = document.querySelector("wtg3000-mfd"), inst = el && (el.fsInstrument || el.instrument), ps = inst && inst.pluginSystem;
      var list = ps && ps.plugins ? ps.plugins : [];
      for (var i = 0; i < list.length; i++) if (list[i] && list[i].eisDataProvider) return list[i].eisDataProvider;
    } catch (x) { }
    return null;
  }
  function subjGet(s) { try { return s && typeof s.get === "function" ? s.get() : null; } catch (x) { return null; } }
  function arcValue(g) {
    var reads = g.querySelectorAll(".arc-gauge-digital-readout");
    for (var k = 0; k < reads.length; k++) { var rv = txt(reads[k]); if (rv) return minus(rv); }
    return "--";
  }
  function arcColour(g) {
    var c = limitColour(g); if (c) return c;
    var needle = g.querySelector(".arc-gauge-needle"); return limitColour(needle);
  }
  // A bug tick the gauge draws (hidden while its value is off the scale).
  function tickShown(g, cls) { var t = g.querySelector("." + cls); return !!t && !hasClass(t, "hidden"); }
  function fixed1(v) { return typeof v === "number" && isFinite(v) ? v.toFixed(1) : null; }
  function engineGauges(block, rows, data) {
    // Their titles ("N1%", "ITT°C") are separate .gauge-title elements in the strip, paired with the arcs by kind.
    var titles = {}, tl = document.querySelectorAll(".gauge-title");
    for (var q = 0; q < tl.length; q++) { var tt = txt(tl[q]); if (/^N1/i.test(tt)) titles.n1 = tt; else if (/^ITT/i.test(tt)) titles.itt = tt; }
    var byKind = {}, order = [], arcsOf = {}, arcs = block.querySelectorAll(".arc-gauge");
    for (var i = 0; i < arcs.length; i++) {
      var g = arcs[i], c = String(g.className);
      var kind = /n1-gauge/.test(c) ? "n1" : /itt-gauge/.test(c) ? "itt" : c.replace(/\s+/g, " ").trim();
      var col = arcColour(g);
      if (!byKind[kind]) { byKind[kind] = []; arcsOf[kind] = []; order.push(kind); }
      byKind[kind].push(arcValue(g) + (col ? " " + col : ""));
      arcsOf[kind].push(g);
    }
    for (var o = 0; o < order.length; o++) rows.push((titles[order[o]] || order[o].toUpperCase()) + " " + pair(byKind[order[o]]));
    // T/R ARMED / UNLOCK / DEPLOY per engine (updateTrIndication); nothing drawn while stowed and unarmed.
    var tr = block.querySelector(".thrust-reversers");
    if (tr) {
      var l = tr.querySelector(".left"), r = tr.querySelector(".right"), lt = l ? txt(l) : "", rt = r ? txt(r) : "";
      if (lt || rt) rows.push("T/R: left " + (lt || "none") + ", right " + (rt || "none"));
    }
    // FADEC mode per engine (.fadec-mode-1/-2, coloured by fadec-mode-<colour>) with the N1 target (T bug) and max (V bug).
    var fd = data ? subjGet(data.fadecData) : null, sides = [];
    for (var e = 1; e <= 2; e++) {
      var box = block.querySelector(".fadec-mode-" + e), mode = box ? txt(box.querySelector(".fadec-mode-main") || box) : "";
      var colour = ""; if (box) { var m = /fadec-mode-(cyan|green|magenta|amber)\b/.exec(String(box.className)); if (m) colour = m[1]; }
      var parts = [mode ? mode + (colour ? " " + colour : "") : "no mode"];
      var n1 = arcsOf.n1 ? arcsOf.n1[e - 1] : null;
      if (fd && n1) {
        var tgt = fixed1(fd["fadec_target_n1_" + e]), max = fixed1(fd["fadec_max_n1_" + e]);
        if (tgt !== null && tickShown(n1, "n1-tla-bug")) parts.push("target " + tgt);
        if (max !== null && tickShown(n1, "n1-bug")) parts.push("max " + max);
      }
      sides.push((e === 1 ? "left " : "right ") + parts.join(", "));
    }
    if (block.querySelector(".fadec-modes")) rows.push("FADEC: " + sides.join("; "));
  }
  function secondaryData(block, rows) {
    var secs = block.querySelectorAll(".sec-eng-data-row");
    for (var s = 0; s < secs.length; s++) {
      var row = secs[s]; if (!visible(row)) continue;
      var st = row.querySelector(".sec-eng-data-title"), sn = st ? txt(st) : "", sv = [];
      for (var side = 1; side <= 2; side++) {
        var v = row.querySelector(".sec-eng-data-value-" + side);
        if (!v || !visible(v)) continue;
        var col = limitColour(v), ign = row.querySelector(".sec-eng-data-ignition-" + side);
        sv.push(minus(txt(v)) + (col ? " " + col : "") + (ign && visible(ign) && !hasClass(ign, "hidden") ? " " + txt(ign) : ""));
      }
      if (sn || sv.length) rows.push((sn ? sn + " " : "") + pair(sv));
    }
  }
  // The spoiler panels: one white rect per panel, shown while that panel is up (SPD_BRK_*_IBD / MID / OBD pins).
  // The fixed outline has no class; a panel rect carries "" or "hidden". Its side is where it sits in the picture.
  function spoilers(block, rows) {
    var svg = block.querySelector("svg"); if (!svg) return;
    var vb = String(svg.getAttribute("viewBox") || "").split(/\s+/), mid = vb.length === 4 ? parseFloat(vb[0]) + parseFloat(vb[2]) / 2 : parseFloat(svg.getAttribute("width") || 0) / 2;
    var rects = svg.querySelectorAll("rect"), n = { l: 0, r: 0 }, up = { l: 0, r: 0 };
    for (var i = 0; i < rects.length; i++) {
      if (!rects[i].hasAttribute("class")) continue;
      var side = parseFloat(rects[i].getAttribute("x") || 0) < mid ? "l" : "r";
      n[side]++; if (!hasClass(rects[i], "hidden")) up[side]++;
    }
    if (!n.l && !n.r) return;
    rows.push("SPOILER PANELS: " + (up.l + up.r === 0 ? "all down" : "left " + up.l + " of " + n.l + " up, right " + up.r + " of " + n.r + " up"));
  }
  // The gear: one box per leg, "DN", "UP" or empty while in transit; all replaced by "UP" 30 s after retraction.
  // The nose box sits above .main-gear, whose two boxes are the left and right legs, by position.
  function gear(group) {
    var upText = group.querySelector(".gear-up");
    if (upText && !hasClass(upText, "hidden") && visible(upText)) return txt(upText);
    var boxes = group.querySelectorAll(".gear-template"), nose = [], mains = [];
    for (var i = 0; i < boxes.length; i++) {
      if (hasClass(boxes[i], "hidden")) continue;
      var t = txt(boxes[i]) || "in transit";
      var inMain = boxes[i].parentElement && hasClass(boxes[i].parentElement, "main-gear");
      if (inMain) mains.push({ t: t, x: boxes[i].getBoundingClientRect().left }); else nose.push(t);
    }
    mains.sort(function (a, b) { return a.x - b.x; });
    var out = [];
    if (nose.length) out.push("nose " + nose[0]);
    if (mains.length === 2) out.push("left " + mains[0].t, "right " + mains[1].t);
    else for (var m = 0; m < mains.length; m++) out.push(mains[m].t);
    return out.join(", ");
  }
  // RAT, SAT and ΔISA: each .temp-row is a label and a value.
  function temperatures(block, rows) {
    var trs = block.querySelectorAll(".temp-row"), out = [];
    for (var i = 0; i < trs.length; i++) if (visible(trs[i])) out.push(minus(textPieces(trs[i], null).join(" ")));
    if (out.length) rows.push(out.join(", "));
  }
  // The cabin block: a grid of label, value and unit spans read in order; a unit ends a phrase. The landing
  // elevation or selected altitude says whether the FMS (fms-set-value) or the pilot (man-set-value) set it.
  function cabin(block, rows) {
    var grid = block.querySelector(".cabinalt-grid") || block, spans = grid.children, phrases = [], cur = [];
    for (var i = 0; i < spans.length; i++) {
      var s = spans[i]; if (!visible(s)) continue;
      var t = minus(txt(s)); if (!t) continue;
      var c = " " + String(s.className) + " ";
      if (/ cabinalt-grid-span /.test(c) && cur.length) { phrases.push(cur.join(" ")); cur = []; }
      if (/ fms-set-value /.test(c)) t += " FMS"; else if (/ man-set-value /.test(c)) t += " manual";
      var col = limitColour(s); if (col) t += " " + col;
      cur.push(t);
      if (/ data-label /.test(c)) { phrases.push(cur.join(" ")); cur = []; }
    }
    if (cur.length) phrases.push(cur.join(" "));
    if (phrases.length) rows.push("CABIN: " + phrases.join(", "));
  }
  function titledGroups(block, rows) {
    var titles = block.querySelectorAll(".eis-title-text");
    for (var t = 0; t < titles.length; t++) {
      var el = titles[t]; if (!visible(el)) continue;
      var group = el.parentElement; if (!group) continue;
      var special = hasClass(group, "gear-section") ? gear(group) : eisGroup(group);
      rows.push(txt(el) + ": " + (special !== null ? special : leavesInReadingOrder(group, txt(el))));
    }
    return titles.length;
  }
  A.eis = function () {
    try {
      var rows = [], strip = document.querySelector(".eis");
      if (!strip) return JSON.stringify({ ok: false, error: "no .eis", rows: [] });
      var data = eisData(), blocks = strip.children;
      for (var b = 0; b < blocks.length; b++) {
        var block = blocks[b];
        if (hasClass(block, "engine-gauges")) engineGauges(block, rows, data);
        else if (hasClass(block, "secondary-engine-data")) secondaryData(block, rows);
        else if (hasClass(block, "flightcontrols-section")) spoilers(block, rows);
        else if (hasClass(block, "temperature-section")) temperatures(block, rows);
        else if (hasClass(block, "cabinalt-section")) cabin(block, rows);
        else if (hasClass(block, "apu-section") && !one(block, ".eis-title-text")) { var off = one(block, ".apu-off"); if (off) rows.push(off); }
        else titledGroups(block, rows);
      }
      // The trim pointers in the page's own values, for MSFSBA to word as the TRIM row ([C680-49]).
      var sd = data ? subjGet(data.surfacesData) : null, trim = null;
      if (sd && typeof sd.elevator_trim_angle === "number") trim = { stab: sd.elevator_trim_angle, ail: sd.aileron_trim_pct, rud: sd.rudder_trim_pct };
      return JSON.stringify({ ok: true, rows: rows, trim: trim });
    } catch (e) { return JSON.stringify({ ok: false, error: String(e), rows: [] }); }
  };
  // ---- The autopilot's flight mode annunciator (FMA) --------------------------------------------
  // The G3000 autopilot runs on THIS view (WTG3000MfdInstrument builds G3000Autopilot), and the PFD's
  // FMA is drawn from what it publishes. Measured on the ground 2026-12-05 (MSFS 2020, WT G3000 1.2.3):
  // wtg3000-mfd → .fsInstrument → .autopilot.fmaData.get() is the fma_data object, its numbers are WT
  // enums whose NAMES the page carries (msfssdk.APLateralModes, APVerticalModes, APAltitudeModes,
  // VNavPathMode; garminsdk.FmaVNavState; reverse-mapped, so Enum[3] === "GPSS"), and the bus's cache
  // holds g3000_at_fma_data (the autothrottle's mode texts), vnav_path_mode and, once the CWS button
  // has been used, cws_active (never published = false, as the PFD plugin reads it). Read, never
  // subscribed: a poll survives a reconnect and a panel reload, a subscription would leave handlers
  // behind. Each install draws a random session id, so the reader knows a reconnect from a change.
  // Every value is returned as "key=value" rows: the poll's change test compares rows.
  var SESSION = String(Math.floor(Math.random() * 1e9));
  function enumObj(name) {
    var spaces = [window.msfssdk, window.garminsdk, window.wtg3000common, window];
    for (var i = 0; i < spaces.length; i++) { var s = spaces[i]; if (s && s[name] && typeof s[name] === "object") return s[name]; }
    return null;
  }
  // A mode's NAME from the page's own enum; a number the enum does not name (a vendor director) as "#n".
  function nameOf(enumName, value) {
    if (value === undefined || value === null) return "";
    var e = enumObj(enumName), n = e ? e[value] : undefined;
    return typeof n === "string" ? n : "#" + value;
  }
  function cached(bus, topic) {
    try { var c = bus && bus._eventCache, e = c && (c.get ? c.get(topic) : c[topic]); return e ? e.data : undefined; } catch (x) { return undefined; }
  }
  A.fma = function () {
    try {
      var rows = ["session=" + SESSION];
      var el = document.querySelector("wtg3000-mfd"), inst = el && (el.fsInstrument || el.instrument);
      var ap = inst && inst.autopilot, subj = ap && ap.fmaData;
      var d = subj && typeof subj.get === "function" ? subj.get() : null;
      if (!d) { rows.push("state=unavailable", "why=" + (!el ? "no wtg3000-mfd" : !inst ? "no fsInstrument" : !ap ? "no autopilot" : "no fmaData")); return JSON.stringify({ ok: true, rows: rows }); }
      if (!enumObj("APLateralModes") || !enumObj("APVerticalModes")) { rows.push("state=unavailable", "why=no autopilot mode enums on the page"); return JSON.stringify({ ok: true, rows: rows }); }
      var pathMode = cached(inst.bus, "vnav_path_mode");
      if (pathMode === undefined) { try { pathMode = SimVar.GetSimVarValue("L:WTAP_VNav_Path_Mode", "number"); } catch (x) { } }
      rows.push("state=ok",
        "lateralActive=" + nameOf("APLateralModes", d.lateralActive),
        "lateralArmed=" + nameOf("APLateralModes", d.lateralArmed),
        "lateralModeFailed=" + (d.lateralModeFailed ? 1 : 0),
        "verticalActive=" + nameOf("APVerticalModes", d.verticalActive),
        "verticalArmed=" + nameOf("APVerticalModes", d.verticalArmed),
        "verticalApproachArmed=" + nameOf("APVerticalModes", d.verticalApproachArmed),
        "verticalAltitudeArmed=" + nameOf("APAltitudeModes", d.verticalAltitudeArmed),
        "altitudeCaptureArmed=" + (d.altitideCaptureArmed ? 1 : 0),   // WT's own spelling
        "vnavState=" + nameOf("FmaVNavState", d.vnavState),
        "vnavPathMode=" + nameOf("VNavPathMode", pathMode));
      var at = cached(inst.bus, "g3000_at_fma_data");
      if (at && typeof at === "object") rows.push("atStatus=" + String(at.status || ""), "atActive=" + String(at.activeMode || ""), "atArmed=" + String(at.armedMode || ""));
      else rows.push("atStatus=unavailable");
      rows.push("cws=" + (cached(inst.bus, "cws_active") ? 1 : 0));
      return JSON.stringify({ ok: true, rows: rows });
    } catch (e) { return JSON.stringify({ ok: true, rows: ["session=" + SESSION, "state=unavailable", "why=" + String(e)] }); }
  };
  // The client's continuous poll reads the FMA; the engine strip, the panes and the destination are
  // read on demand through their own functions (InvokeAsync), over the same socket ([C680-4]).
  A.scrape = A.fma;
  // Distance to the destination: the avionics' own figure, L:WT_LNavData_Destination_Distance (WT SDK
  // LNavDataVars.DestinationDistance, nautical miles; the nav bar's DTG field), the distance along the plan to the
  // destination with the missed approach left out. The leg sum this read before counted the missed approach and its
  // hold (2026-12-13: 1292 NM with an approach loaded against about 1021 to the runway). The plan itself still says
  // whether there is a plan, the destination's name and the active leg (Ctrl+W).
  // One LNav figure. The WT G3000 v2 (the avionics MSFS 2024 loads) publishes it on the event bus only, topic
  // lnavdata_<name> with LNavUtils.getEventBusTopicSuffix(fms.lnavIndex), "" for index 0: live 2026-12-23 the bus
  // held destination 177.5 NM, waypoint 3.78 NM and bearing 204.5 with a plan loaded at the stand, while all three
  // L:WT_LNavData vars read 0 (Output D said "0 miles"). MSFS 2020's G3000 writes the L:var, the fallback.
  function lnav(inst, fms, topic, lvar, unit) {
    var i = fms && typeof fms.lnavIndex === "number" ? fms.lnavIndex : 0;
    var v = cached(inst.bus, topic + (i > 0 ? "_" + i : ""));
    return typeof v === "number" && isFinite(v) ? v : SimVar.GetSimVarValue(lvar, unit);
  }
  A.dest = function () {
    try {
      var el = document.querySelector("wtg3000-mfd"), inst = el && (el.fsInstrument || el.instrument), fms = inst && inst.fms;
      if (!fms || !fms.hasPrimaryFlightPlan || !fms.hasPrimaryFlightPlan()) return JSON.stringify({ ok: true, plan: false });
      var plan = fms.getPrimaryFlightPlan();
      // The FMS keeps a primary plan object with no legs after power-up; the PFD then draws no course deviation and no
      // active leg (measured 2026-12-12, KICT cold start: length 0), so a plan counts only once it has a leg.
      if (!(plan.length > 0)) return JSON.stringify({ ok: true, plan: false });
      // 2024 GUESS (never measured on MSFS 2024): the vendor's own is2024 branch (SovereignMfdPlugins.js,
      // getActiveOriginDestinationKey) reads destinationAirportIcao through ICAO.tryValueToStringV2 there; its V2 string
      // ends in the ident, as the 2020 plan.destinationAirport's V1 string does.
      var is2024 = !!(window.InputBar && window.InputBar.MENU_BUTTON_A === "KEY_MENU_SR_VALID"), sdk = window.msfssdk;
      var destRaw = !is2024 ? plan.destinationAirport
        : plan.destinationAirportIcao === undefined || !(sdk && sdk.ICAO) ? "" : sdk.ICAO.tryValueToStringV2(plan.destinationAirportIcao);
      var destIcao = String(destRaw || "").trim().split(/\s+/).pop() || "";
      var act = plan.tryGetLeg(plan.activeLateralLeg);
      var dtg = lnav(inst, fms, "lnavdata_destination_distance", "L:WT_LNavData_Destination_Distance", "nautical miles");
      var remainingNm = typeof dtg === "number" && isFinite(dtg) && dtg >= 0 ? dtg : null;
      // The active leg's distance and magnetic bearing, the avionics' own (WT SDK LNavDataVars.WaypointDistance and
      // WaypointBearingMag; in flight 2026-12-17 they read 5.6 NM and 107 against the stock GPS frame's 5.5 and 107).
      // The stock frame reads 0 on the ground with the plan loaded; null here when the avionics have none either.
      var wd = lnav(inst, fms, "lnavdata_waypoint_distance", "L:WT_LNavData_Waypoint_Distance", "nautical miles");
      var wb = lnav(inst, fms, "lnavdata_waypoint_bearing_mag", "L:WT_LNavData_Waypoint_Bearing_Mag", "degrees");
      var legOk = typeof wd === "number" && isFinite(wd) && wd > 0 && typeof wb === "number" && isFinite(wb);
      // The distance itself is measured from the aircraft to the active leg's own end point (the plan's calculated
      // endLat/endLon), great circle: the LNav distance var still holds the passed fix's distance for a moment after
      // the plan sequences, so the passing call read "Next SEKUN, 0.0 miles" (2026-12-18). The var is the fallback.
      // A leg the FMS has not calculated has null end coordinates, which isFinite takes as 0: that read the distance to
      // latitude 0, longitude 0. Only two real numbers count; any other end point keeps the var.
      var calc = act && act.calculated, toEnd = null;
      if (calc && typeof calc.endLat === "number" && isFinite(calc.endLat) && typeof calc.endLon === "number" && isFinite(calc.endLon)) {
        var la1 = SimVar.GetSimVarValue("PLANE LATITUDE", "degrees") * Math.PI / 180, lo1 = SimVar.GetSimVarValue("PLANE LONGITUDE", "degrees") * Math.PI / 180;
        var la2 = calc.endLat * Math.PI / 180, lo2 = calc.endLon * Math.PI / 180;
        var h = Math.pow(Math.sin((la2 - la1) / 2), 2) + Math.cos(la1) * Math.cos(la2) * Math.pow(Math.sin((lo2 - lo1) / 2), 2);
        var nm = 2 * Math.asin(Math.min(1, Math.sqrt(h))) * 3440.065;
        if (isFinite(nm) && nm > 0) toEnd = nm;
      }
      if (toEnd !== null) { wd = toEnd; legOk = typeof wb === "number" && isFinite(wb); }
      // The leg before the active one, for the waypoint passing call: the fix just passed once the plan sequences.
      var before = plan.activeLateralLeg > 0 ? plan.tryGetLeg(plan.activeLateralLeg - 1) : null;
      return JSON.stringify({ ok: true, plan: true, dest: destIcao, remainingNm: remainingNm, next: (act && act.name) || "",
        prev: (before && before.name) || "", legNm: legOk ? wd : null, legBearing: legOk ? wb : null });
    } catch (e) { return JSON.stringify({ ok: false, error: String(e) }); }
  };
  // One MFD half: its title bar text, then the pane's content as reading-order lines. The left
  // pane is the pilot's (GTC 2 drives it), the right the copilot's (GTC 3). Measured 2026-09-10:
  // .display-pane.display-pane-left / -right, .display-pane-title-text, .display-pane-content.
  // ---- Synoptics as sentences -------------------------------------------------------------------
  // The Electrical / Fuel / Hydraulic synoptics are SVG diagrams whose labels and values are
  // unclassed <tspan>s, so a reading-order walk gave "28 | V | L | WSHLD | R | WSHLD | 28 | V".
  // Measured 2026-09-15 (in flight): the diagram's GROUP IDS are stable and name each part
  // (L-GEN-OUTPUT, L-AVN-BUS, LEFT-BOOST-PUMP, FUEL-TRANSFER-VALVE, Frame 6 …), and state is drawn
  // as colour — green #00BF4A = powered / running / open, white = off / closed; a valve is a circle
  // with ONE visible line, green through the pipe when open, white across it when closed; the amber
  // GEN OFF box shows only when that generator is off. The fuel tank figures are HTML
  // (.fuel-qty-display-value / .fuel-temp-display-value, left / right).
  function colorOf(e) {
    var v = (e.getAttribute("stroke") || "") + " " + (e.getAttribute("fill") || "");
    try { var cs = window.getComputedStyle(e); v += " " + cs.stroke + " " + cs.fill; } catch (x) { }
    v = v.toLowerCase();
    if (/00bf4a|0, 191, 74/.test(v)) return "green";
    if (/ffe160|c8c800|255, 225, 96|200, 200, 0/.test(v)) return "amber";
    if (/ff3232|255, 50, 50|red/.test(v)) return "red";
    if (/white|#fff|255, 255, 255/.test(v)) return "white";
    return "";
  }
  function g(root, id) {
    var list = root.querySelectorAll("g[id]");
    for (var i = 0; i < list.length; i++) if (list[i].getAttribute("id") === id && visible(list[i])) return list[i];
    return null;
  }
  function shapeColor(group, sel) {
    var s = group ? group.querySelector(sel) : null; return s ? colorOf(s) : "";
  }
  // Numbers with the unit drawn beside them, top to bottom: "28 V, 45 A".
  function valuesIn(group) {
    var ts = group.querySelectorAll("text"), nums = [], units = [];
    for (var i = 0; i < ts.length; i++) {
      if (!visible(ts[i])) continue;
      var t = (ts[i].textContent || "").replace(/\s+/g, " ").trim(); if (!t) continue;
      var r = ts[i].getBoundingClientRect(), c = (r.top + r.bottom) / 2;
      if (/^[-−+]?\d+(\.\d+)?$/.test(t)) nums.push({ t: t.replace("−", "-"), y: c, x: r.left });
      else if (/^(V|A|°C|PSI|LBS|CU IN|%)$/.test(t)) units.push({ t: t, y: c, x: r.left });
    }
    nums.sort(function (a, b) { return a.y - b.y; });
    var out = [];
    for (var n = 0; n < nums.length; n++) {
      var u = null; for (var k = 0; k < units.length; k++) if (Math.abs(units[k].y - nums[n].y) < 8 && units[k].x > nums[n].x) { if (!u || units[k].x < u.x) u = units[k]; }
      out.push(nums[n].t + (u ? " " + u.t : ""));
    }
    return out.join(", ");
  }
  // A valve group: its visible line's colour. Green = open, white = closed.
  function valveState(group) {
    if (!group) return "";
    var lines = group.querySelectorAll("line");
    for (var i = 0; i < lines.length; i++) {
      var cs = window.getComputedStyle(lines[i]); if (cs.display === "none" || cs.visibility === "hidden") continue;
      var c = colorOf(lines[i]); return c === "green" ? "open" : c === "white" ? "closed" : c;
    }
    return "";
  }
  // The diagram's abbreviated states as words: "CLSD" is closed (the bus tie's box).
  function statusWord(t) { return /^CLSD$/i.test(t) ? "closed" : /^OPEN$/i.test(t) ? "open" : t; }
  function onOff(c) { return c === "green" ? "on" : c === "white" ? "off" : c || "unknown"; }
  function synElectrical(root, rows) {
    function out(id, name) {
      var grp = g(root, id); if (!grp) return;
      var c = shapeColor(grp, "rect"), off = /-GEN-OUTPUT$/.test(id) ? g(root, id.replace("-OUTPUT", "-OFF")) : null;   // only the two engine generators have a GEN OFF box
      var state = off ? "GEN OFF" : c === "green" ? "online" : c === "white" ? "offline" : "";
      var v = valuesIn(grp);
      rows.push(name + ": " + [state, v].filter(function (x) { return !!x; }).join(", "));
    }
    out("L-GEN-OUTPUT", "Left generator"); out("R-GEN-OUTPUT", "Right generator"); out("APU-GEN-OUTPUT", "APU generator");
    out("L-BATT-OUTPUT", "Left battery"); out("R-BATT-OUTPUT", "Right battery");
    // External power is a circle, green on line and white off it, cart or no cart (measured 2026-12-29, MSFS 2024).
    var ext = root.querySelector("[id='EXT-PWR-GEN']"), extColour = ext && visible(ext) ? colorOf(ext) : "";
    if (extColour) rows.push("External power: " + (extColour === "green" ? "online" : "offline"));
    out("L-TRU", "Left TRU"); out("R-TRU", "Right TRU");
    var buses = ["L-AVN", "L-INT", "L-ELEC", "L-EMER", "R-AVN", "R-INT", "R-ELEC", "R-EMER"], on = [], offl = [];
    for (var i = 0; i < buses.length; i++) {
      var b = g(root, buses[i] + "-BUS"); if (!b) continue;
      (shapeColor(b, "rect") === "green" ? on : offl).push(buses[i].replace("-", " "));
    }
    if (on.length) rows.push("Powered buses: " + on.join(", "));
    if (offl.length) rows.push("Unpowered buses: " + offl.join(", "));
    var lw = g(root, "L-WSHLD"), rw = g(root, "R-WSHLD");
    if (lw || rw) rows.push("Windshield heat: left " + onOff(shapeColor(lw, "rect")) + ", right " + onOff(shapeColor(rw, "rect")));
    var ts = root.querySelectorAll("text");
    for (var t = 0; t < ts.length; t++) { var tt = (ts[t].textContent || "").replace(/\s+/g, " ").trim(); if (/^BUS\s*TIE/.test(tt) && visible(ts[t])) rows.push("Bus tie: " + statusWord(tt.replace(/^BUS\s*TIE\s*/, ""))); }
  }
  // The unit the synoptic draws in a tank's quantity frame (SovereignMfdPlugins.js 1.0.7: an SVG text beside each
  // .fuel-qty-frame, read 2026-12-18): the frame nearest the figure, its group's non-numeric text. Else the unit the
  // engine strip draws beside its fuel total (the same vendor figures), else the avionics' own weight unit.
  function tankUnit(root, q) {
    var qr = q.getBoundingClientRect(), qx = qr.left + qr.width / 2, qy = qr.top + qr.height / 2;
    var frames = root.querySelectorAll(".fuel-qty-frame"), best = null, bd = Infinity;
    for (var i = 0; i < frames.length; i++) {
      if (!visible(frames[i])) continue;
      var r = frames[i].getBoundingClientRect(), d = Math.pow(r.left + r.width / 2 - qx, 2) + Math.pow(r.top + r.height / 2 - qy, 2);
      if (d < bd) { bd = d; best = frames[i]; }
    }
    var texts = best && best.parentNode ? best.parentNode.querySelectorAll("text") : [];
    for (var k = 0; k < texts.length; k++) {
      var t = (texts[k].textContent || "").replace(/\s+/g, " ").trim();
      if (t && !/^[-−+]?[\d.,]+$/.test(t) && visible(texts[k])) return t;
    }
    var strip = document.querySelector(".fuel-lbs-label");
    return (strip && visible(strip) && txt(strip)) || avionicsWeightUnit();
  }
  function synFuel(root, rows) {
    function side(which) {
      var q = root.querySelector(".fuel-qty-display-value." + which), tmp = root.querySelector(".fuel-temp-display-value." + which);
      // A figure the page paints amber or red (its caution / warning class: the low-fuel tank) says its colour.
      var col = limitColour(q);
      if (q && visible(q)) {
        var unit = tankUnit(root, q);
        rows.push((which === "left" ? "Left" : "Right") + " tank: " + txt(q) + (unit ? " " + unit : "") + (col ? " " + col : "") + (tmp ? ", " + txt(tmp) : ""));
      }
    }
    side("left"); side("right");
    function pump(id, name, onBox) {
      var p = g(root, id); if (!p) return;
      var boxOn = onBox ? g(root, onBox) : null;
      rows.push(name + ": " + (boxOn ? "on" : onOff(shapeColor(p, "circle, path"))));
    }
    pump("LEFT-BOOST-PUMP", "Left boost pump", "L-BST-PMP-ON"); pump("1-PUMP", "Right boost pump", "R-BST-PMP-ON");
    pump("LEFT-MOTIVE-PUMP", "Left motive flow pump"); pump("RIGHT-MOTIVE-PUMP", "Right motive flow pump");
    function valve(id, name) { var v = valveState(g(root, id)); if (v) rows.push(name + ": " + v); }
    valve("LEFT-SHUTOFF-VALVE", "Left fuel shutoff valve"); valve("RIGHT-SHUTOFF-VALVE", "Right fuel shutoff valve");
    valve("FUEL-TRANSFER-VALVE", "Crossfeed valve"); valve("APU-SHUTOFF-VALVE", "APU fuel valve");
  }
  function synHydraulic(root, rows) {
    var f1 = g(root, "Frame 1"); if (f1) { var v = valuesIn(f1); if (v) rows.push("System pressure: " + v); }
    var ts = root.querySelectorAll("text"), qty = "", unit = "";
    for (var i = 0; i < ts.length; i++) {
      if (!visible(ts[i])) continue; var t = (ts[i].textContent || "").trim();
      if (t === "CU IN") { unit = t; var prev = ts[i].previousElementSibling || ts[i].nextElementSibling; if (prev && /^\d/.test((prev.textContent || "").trim())) qty = prev.textContent.trim(); }
    }
    if (qty) rows.push("Reservoir: " + qty + " " + unit);
    function pump(id, name) { var p = g(root, id); if (p) rows.push(name + ": " + onOff(shapeColor(p, "circle"))); }
    pump("Frame 6", "Left engine hydraulic pump"); pump("Frame 6_2", "Right engine hydraulic pump"); pump("Frame 9", "Electric hydraulic pump");
    function valve(id, name) { var v = valveState(g(root, id)); if (v) rows.push(name + ": " + v); }
    valve("LEFT-FW-SHUTOFF-VALVE", "Left hydraulic firewall valve"); valve("RIGHT-FW-SHUTOFF-VALVE", "Right hydraulic firewall valve");
    valve("LEFT-ENGINE-VALVE", "Left engine hydraulic valve"); valve("RIGHT-ENGINE-VALVE", "Right engine hydraulic valve");
    var list = g(root, "HYDRAULIC-LIST");
    if (list) { var names = []; var lt = list.querySelectorAll("text"); for (var k = 0; k < lt.length; k++) { var n = (lt[k].textContent || "").trim(); if (n) names.push(n); } if (names.length) rows.push("Hydraulic users: " + names.join(", ")); }
  }

  // ---- The map pane's Flight Plan Text inset ----------------------------------------------------
  // Read from the WT G3000 v2 source (wtg3000common.js: NavigationMapPaneView, FlightPlanTextPanel,
  // FlightPlanTextRow, AltitudeConstraintDisplay; checked 2026-12-11): the map pane's root
  // .nav-map-pane carries nav-map-pane-inset-fpl while Flight Plan Text is the inset; the panel's
  // .column-headers .distance first line is LEG or CUM (the cumulative setting); direct-to-random on
  // the panel is the "Offroute D→" line above the first row. Five .flight-plan-text-row, "hidden"
  // when empty, carry leg / segment / approach, active-leg and hdg (a heading leg) classes and the
  // data fields .name .dtk .distance .altitude .fuel .ete .eta; CSS hides every data field of a
  // segment row and of the plan's first leg, and fuel and ETA on a half pane. Values are the screen's
  // own text (blank fields are underscores); the C# side (C680FlightPlanText) words them.
  function cls(e) { return e ? " " + String(e.getAttribute("class") || "") + " " : ""; }
  // The text the pilot sees inside `el`: its text nodes whose parent shows, space-joined.
  function shownText(el) {
    if (!el || !visible(el)) return "";
    var pieces = [], w = document.createTreeWalker(el, NodeFilter.SHOW_TEXT, null, false), n;
    while ((n = w.nextNode())) {
      var p = n.parentNode; if (p && p.nodeType === 1 && p !== el && !visible(p)) continue;
      var t = String(n.nodeValue || "").replace(/\s+/g, " ").trim(); if (t) pieces.push(t);
    }
    return pieces.join(" ").replace(/\s+°/g, "°").trim();
  }
  var ALT_KINDS = ["at", "atorabove", "atorbelow", "between", "unused"];
  function fplText(map) {
    var res = { inset: hasClass(map, "nav-map-pane-inset-fpl"), cum: false, offroute: false, rows: [] };
    var panel = res.inset ? map.querySelector(".flight-plan-text-panel") : null;
    if (!panel || !visible(panel)) { res.inset = false; return res; }
    var head = panel.querySelector(".column-headers .distance");
    res.cum = !!head && /^CUM/i.test(txt(head.firstElementChild || head));
    res.offroute = hasClass(panel, "direct-to-random");
    var rows = panel.querySelectorAll(".flight-plan-text-row");
    for (var i = 0; i < rows.length; i++) {
      var row = rows[i]; if (hasClass(row, "hidden") || !visible(row)) continue;
      var o = {
        kind: hasClass(row, "leg") ? "leg" : hasClass(row, "approach") ? "approach" : "segment",
        name: shownText(row.querySelector(".name")), active: hasClass(row, "active-leg"), heading: hasClass(row, "hdg"),
        dtk: shownText(row.querySelector(".dtk")), dis: shownText(row.querySelector(".distance")),
        fuel: shownText(row.querySelector(".fuel")), ete: shownText(row.querySelector(".ete")), eta: shownText(row.querySelector(".eta")), alt: null
      };
      // The altitude shows when one of its lines does. The field's own box is no test: it measured 0 wide while its
      // "FL410" showed (2026-12-13, MSFS 2020), the line overflowing it; a field the CSS hides hides its lines too.
      var altBox = row.querySelector(".altitude");
      var disp = altBox ? altBox.querySelector(".altitude-constraint-display") : null;
      var l1 = disp && disp.querySelector(".line-1 .line-inner"), l2 = disp && disp.querySelector(".line-2 .line-inner");
      if (disp && ((l1 && visible(l1)) || (l2 && visible(l2)))) {
        var kind = ""; for (var k = 0; k < ALT_KINDS.length; k++) if (hasClass(disp, "altitude-constraint-display-" + ALT_KINDS[k])) kind = ALT_KINDS[k];
        o.alt = { kind: kind, l1: l1 ? txt(l1) : "", l2: l2 ? txt(l2) : "", cyan: hasClass(disp, "altitude-constraint-display-cyan"), edited: hasClass(disp, "edited"), invalid: hasClass(disp, "invalid") };
      }
      if (o.name || o.dtk || o.dis) res.rows.push(o);
    }
    return res;
  }
  // A map's labels as lines (measured 2026-12-11, MSFS 2020: the navigation, Traffic and Connext Weather
  // maps): .map-orientation ("HDG UP"), the other texts of the .map-indicator-group-* corners, each its
  // own line ("TCAS: TA ONLY", "ADS-B: AIRB", "UNRESTRICTED"), and the range rings' .map-range-display
  // labels ("1 NM", "2 NM"), smallest first. The compass rose's "N" and the picture are not read.
  function mapRows(map, rows) {
    var os = map.querySelectorAll(".map-orientation");
    for (var oi = 0; oi < os.length; oi++) if (shownText(os[oi])) { rows.push("Orientation: " + shownText(os[oi])); break; }
    var groups = map.querySelectorAll("[class*='map-indicator-group']");
    for (var i = 0; i < groups.length; i++) {
      var kids = groups[i].children;
      for (var k = 0; k < kids.length; k++) {
        if (hasClass(kids[k], "map-orientation")) continue;
        var t = shownText(kids[k]); if (t) rows.push(t);
      }
    }
    var ranges = [], rs = map.querySelectorAll(".map-range-display");
    for (var r = 0; r < rs.length; r++) { var rt = shownText(rs[r]); if (rt) ranges.push({ t: rt, v: parseFloat(rt) }); }
    ranges.sort(function (a, b) { return a.v - b.v; });
    var names = []; for (var n = 0; n < ranges.length; n++) names.push(ranges[n].t);
    if (names.length) rows.push(paneRange = (names.length > 1 ? "Range rings: " : "Range: ") + names.join(", "));
  }
  // The part of the map pane a touchscreen page can scroll: the shown inset's class camel-cased
  // ("flight-plan-text-inset" is "FlightPlanTextInset"), which the GTC agent looks up as the page's
  // isControlling<Part> subject (coherent-gtc-agent.js, openController). "" with no inset shown.
  function insetPart(map) {
    var box = map.querySelector(".nav-map-pane-inset-container"); if (!box) return "";
    var kids = box.children;
    for (var i = 0; i < kids.length; i++) {
      if (!visible(kids[i])) continue;
      var names = String(kids[i].getAttribute("class") || "").split(/\s+/);
      for (var k = 0; k < names.length; k++)
        if (/-inset$/.test(names[k])) return names[k].replace(/(^|-)([a-z])/g, function (m, d, c) { return c.toUpperCase(); });
    }
    return "";
  }
  // The MFD's top strip, the navigation data bar (measured 2026-12-11): .nav-data-bar holds eight
  // .nav-data-field, each a .nav-data-field-title ("GS", "DTK", "ETA") and its value's text pieces ("0" "KT",
  // "303" "°", "__" ": __" "UTC"). Returned as the screen shows them; the C# side words them.
  A.navBar = function () {
    try {
      var bar = document.querySelector(".nav-data-bar"), out = [];
      if (!bar || !visible(bar)) return JSON.stringify({ ok: true, fields: out });
      var fs = bar.querySelectorAll(".nav-data-field");
      for (var i = 0; i < fs.length; i++) {
        if (!visible(fs[i])) continue;
        var t = fs[i].querySelector(".nav-data-field-title"), title = t ? shownText(t) : "";
        var pieces = [], kids = fs[i].children;
        for (var k = 0; k < kids.length; k++) if (kids[k] !== t) { var s = shownText(kids[k]); if (s) pieces.push(s); }
        out.push({ title: title, value: pieces.join(" ") });
      }
      return JSON.stringify({ ok: true, fields: out });
    } catch (e) { return JSON.stringify({ ok: false, error: String(e), fields: [] }); }
  };
  // The view a pane shows, named from its key in the G3000's display pane settings (wtg3000common
  // DisplayPanesUserSettings 'displayPaneView' of DisplayPaneIndex.LeftMfd / RightMfd): "procedure-preview" is
  // "Procedure preview". "" when the settings cannot be read.
  function viewName(side) {
    try {
      var C = window.wtg3000common, el = document.querySelector("wtg3000-mfd"), inst = el && (el.fsInstrument || el.instrument);
      var idx = C.DisplayPaneIndex[side === "right" ? "RightMfd" : "LeftMfd"];
      var key = String(C.DisplayPanesUserSettings.getDisplayPaneManager(inst.bus, idx).getSetting("displayPaneView").value || "");
      key = key.replace(/-/g, " "); return key.charAt(0).toUpperCase() + key.slice(1);
    } catch (x) { return ""; }
  }
  // ---- The Traffic Map pane's intruders ----------------------------------------------------------------
  // The intruders are drawn on a canvas, so they are read from the map that draws them (WT G3000 v2 source, 2026-12-12):
  // the MFD instrument's displayPaneContainerRef holds each pane (leftPaneRef / rightPaneRef), whose activeViewEntry is
  // the shown view; on DisplayPaneViewKeys.TrafficMap that is a TrafficMapPaneView, whose compiledMap.context carries the
  // traffic layer (msfssdk MapSystemTrafficLayer, key MapSystemKeys.Traffic) and the modules it draws from. The layer
  // draws, per MapSystemTrafficLayer.DRAW_GROUPS group the module's alertLevelVisibility flags allow, each icon of
  // intruderIcons[alertLevel]; the Garmin icon (garminsdk MapTrafficIntruderIcon.drawIcon) skips an off-scale icon
  // unless its options draw off-scale TAs and RAs, and skips an other or proximate intruder outside the module's
  // altitudeRestrictionAbove / Below band. The layer is hidden outside TA ONLY, TA/RA and TEST (updateVisibility):
  // shown false. Per drawn intruder: its alert level by the TcasAlertLevel enum's name, the distance from the own
  // airplane, the angle on the screen from the airplane's nose (the heading-up map's projected positions), the altitude
  // label as drawIconAltitudeLabel draws it (hundreds of feet, relative or absolute) and the vertical speed arrow
  // (drawIconVSArrow: |vertical speed| at least VERTICAL_SPEED_THRESHOLD). null when the pane is not the Traffic Map
  // or its map cannot be reached.
  function trafficRead(side) {
    try {
      var S = window.msfssdk, G = window.garminsdk, C = window.wtg3000common;
      var el = document.querySelector("wtg3000-mfd"), inst = el && (el.fsInstrument || el.instrument);
      var cont = inst.displayPaneContainerRef.instance;
      var pane = (side === "right" ? cont.rightPaneRef : cont.leftPaneRef).instance;
      var entry = pane.activeViewEntry.get();
      if (!entry || entry.key !== C.DisplayPaneViewKeys.TrafficMap || !entry.view || !entry.view.compiledMap) return null;
      var ctx = entry.view.compiledMap.context;
      var layer = ctx.getLayer(S.MapSystemKeys.Traffic);
      var tm = ctx.model.getModule(S.MapSystemKeys.Traffic), own = ctx.model.getModule(S.MapSystemKeys.OwnAirplaneProps);
      var gm = G.GarminMapKeys ? ctx.model.getModule(G.GarminMapKeys.Traffic) : null;
      if (!layer || !layer.intruderIcons || !tm || !own) return null;
      var res = { shown: !!layer.isVisible(), labels: gm ? !!gm.showIntruderLabel.get() : true, relative: !!tm.isAltitudeRelative.get(), intruders: [] };
      if (!res.shown) return res;
      var U = S.UnitType, L = S.TcasAlertLevel;
      var flags = tm.alertLevelVisibility.get(), groups = (S.MapSystemTrafficLayer || layer.constructor).DRAW_GROUPS;
      var above = tm.altitudeRestrictionAbove.get().asUnit(U.METER), below = tm.altitudeRestrictionBelow.get().asUnit(U.METER);
      var vsMin = G.MapTrafficIntruderIcon.VERTICAL_SPEED_THRESHOLD.asUnit(U.MPS);
      var ownPos = own.position.get(), ownPx = ctx.projection.project(ownPos, new Float64Array(2));
      for (var gi = 0; gi < groups.length; gi++) {
        var grp = groups[gi];
        if ((flags & grp.alertLevelVisFlag) !== grp.alertLevelVisFlag) continue;
        layer.intruderIcons[grp.alertLevel].forEach(function (icon) {
          var it = icon.intruder, level = it.alertLevel.get();
          if (!it.isPredictionValid) return;   // no position: nothing drawn
          var tara = level === L.TrafficAdvisory || level === L.ResolutionAdvisory;
          if (icon.isOffScale && (!(icon.options && icon.options.drawOffScale) || !tara)) return;
          var dz = it.relativePositionVec[2];
          if (!tara && (dz > above || dz < -below)) return;
          var p = icon.projectedPos;
          if (!isFinite(p[0]) || !isFinite(p[1])) return;
          if (ctx.projection.isInProjectedBounds && !ctx.projection.isInProjectedBounds(p)) return;
          var feet = res.relative ? U.METER.convertTo(dz, U.FOOT) : it.altitude.asUnit(U.FOOT);
          var vs = it.velocityVec[2];
          res.intruders.push({
            level: String(L[level]),
            nm: U.GA_RADIAN.convertTo(it.position.distance(ownPos), U.NMILE),
            deg: Math.atan2(p[0] - ownPx[0], ownPx[1] - p[1]) * 180 / Math.PI,
            alt: Math.round(feet / 100),
            trend: Math.abs(vs) >= vsMin ? (vs > 0 ? 1 : -1) : 0,
            offScale: !!icon.isOffScale
          });
        });
      }
      return res;
    } catch (x) { return null; }
  }
  // ---- The weather radar pane ------------------------------------------------------------------------
  // Read from the WT G3000 v2 source (wtg3000common.js WeatherRadarPaneView, garminsdk.js WeatherRadar; measured on
  // the ground 2026-12-12): .weather-radar-indicator-mode is the mode (Off, Standby, Weather, Fail), the
  // .weather-radar-banner the state across the picture (OFF, STANDBY, RADAR FAIL), the .weather-radar-range-label
  // (horizontal scan) or .weather-radar-vertical-range-label (vertical) the range rings, and the info box its
  // .weather-radar-indicator-info-row title and value pairs (Tilt "UP 0.00°", BRG "L 0°", Gain "Calibrated"). The
  // returns are the sim's own picture, which the page cannot read (Coherent refuses getImageData).
  function radarRows(radar, rows) {
    var mode = shownText(radar.querySelector(".weather-radar-indicator-mode"));
    rows.push("Weather radar: " + (mode || "unknown"));
    var banner = shownText(radar.querySelector(".weather-radar-banner"));
    if (banner && banner.toLowerCase() !== mode.toLowerCase()) rows.push(banner);
    var vertical = radar.querySelectorAll(".weather-radar-vertical-range-label"), labels = radar.querySelectorAll(".weather-radar-range-label");
    var rings = [], list = labels, scan = "horizontal";
    var anyVert = false; for (var v = 0; v < vertical.length; v++) if (shownText(vertical[v])) { anyVert = true; break; }
    if (anyVert) { list = vertical; scan = "vertical"; }
    for (var i = 0; i < list.length; i++) { var t = shownText(list[i]); if (t) rings.push({ t: t, v: parseFloat(t) }); }
    rings.sort(function (a, b) { return a.v - b.v; });
    if (rings.length) {
      var names = []; for (var r = 0; r < rings.length; r++) names.push(rings[r].t);
      rows.push(paneRange = "Range: " + names[names.length - 1] + (names.length > 1 ? ", rings " + names.join(", ") : "") + (/^Weather$/i.test(mode) ? ", " + scan + " scan" : ""));
    }
    var info = radar.querySelectorAll(".weather-radar-indicator-info-row");
    for (var k = 0; k < info.length; k++) {
      var title = shownText(info[k].querySelector(".weather-radar-indicator-info-title")), value = shownText(info[k].querySelector(".weather-radar-indicator-info-value"));
      if (title && value) rows.push(title + ": " + value);
    }
    var features = radar.querySelectorAll(".weather-radar-indicator-feature-status-item");   // "GND CLTR Suppress" (2026-12-29)
    for (var f = 0; f < features.length; f++) if (!hasClass(features[f], "hidden") && shownText(features[f])) rows.push(shownText(features[f]));
    var scale = radar.querySelector(".weather-radar-indicator-scale");
    if (scale && visible(scale) && !hasClass(scale, "hidden")) {
      var sl = scale.querySelectorAll(".weather-radar-indicator-scale-label"), words = [];
      for (var s = 0; s < sl.length; s++) { var st = shownText(sl[s]); if (st) words.push(st); }
      if (words.length) rows.push("Scale: " + words.join(" to "));
    }
  }
  // ---- The Summary synoptic (the vendor's, SovereignMfdPlugins.js 1.0.7) ------------------------------
  // Blocks .summary-*-container, each a .summary-block-title ("O2 PRESSURE", "LIGHTS", "AUTO TEST", "NO TAKEOFF") over
  // a grid (.summary-two-col-grid / .summary-three-col-grid) whose leading .title spans are the column headers and
  // whose other spans are the cells, row by row; a cell's colour is its class (syn-value-display-green, -white,
  // -warning #ffc760 amber). O2 PRESSURE is one .o2-pressure-component per bottle (left, then right when the
  // aircraft has two), each its .o2-pressure-value and unit.
  function colourWord(e) {
    var c = cls(e);
    if (/ syn-value-display-warning /.test(c)) return "amber";
    return limitColour(e);
  }
  // Whether an element paints anything of its own: a size on screen and a background or a border in a colour that shows.
  function paints(c) { return !!c && !/^transparent$/i.test(c) && !/^rgba\([^)]*,\s*0(\.0*)?\s*\)$/i.test(c); }
  function drawsBox(e) {
    if (!e || !visible(e)) return false;
    try {
      var cs = window.getComputedStyle(e);
      if (paints(cs.backgroundColor)) return true;
      var sides = ["Top", "Right", "Bottom", "Left"];
      for (var s = 0; s < sides.length; s++)
        if (parseFloat(cs["border" + sides[s] + "Width"]) > 0 && cs["border" + sides[s] + "Style"] !== "none" && paints(cs["border" + sides[s] + "Color"])) return true;
    } catch (x) { }
    return false;
  }
  function summaryRows(root, rows) {
    var blocks = root.children;
    for (var b = 0; b < blocks.length; b++) {
      var block = blocks[b]; if (!visible(block)) continue;
      var title = shownText(block.querySelector(".summary-block-title"));
      var o2 = block.querySelectorAll(".o2-pressure-component"), bottles = [];
      for (var o = 0; o < o2.length; o++) if (visible(o2[o])) bottles.push(shownText(o2[o].querySelector(".o2-pressure-label")) || shownText(o2[o]));
      if (bottles.length) { rows.push(title + ": " + (bottles.length === 2 ? "left " + bottles[0] + ", right " + bottles[1] : bottles.join(", "))); continue; }
      var grid = block.querySelector("[class*='-col-grid']");
      if (!grid) { var all = shownText(block); if (all) rows.push(all); continue; }
      var cells = grid.children, heads = [], rest = [];
      for (var c = 0; c < cells.length; c++) {
        if (hasClass(cells[c], "title")) heads.push(shownText(cells[c])); else rest.push(cells[c]);
      }
      var cols = Math.max(heads.length, 1);
      rows.push(title);
      for (var r = 0; r + cols <= rest.length; r += cols) {
        var label = shownText(rest[r]); if (!label) continue;
        var parts = [];
        for (var k = 1; k < cols; k++) {
          var cell = rest[r + k], value = shownText(cell), col = colourWord(cell);
          // A cell with no text is said only when it draws a box (NO TAKEOFF's "active on previous takeoff"), and then only
          // an alert colour. The vendor leaves the cell an empty 0 x 0 span carrying its row's colour class, which draws
          // nothing (measured 2026-12-14: PARK BRAKE and FLAPS CHECK rows), so the class alone never speaks it.
          if (!value) { if (col && col !== "green" && heads[k] && drawsBox(cell)) parts.push(heads[k].toLowerCase() + ": " + col); continue; }
          parts.push(value + (col && col !== "green" ? " " + col : ""));
        }
        rows.push(label + ": " + (parts.length ? parts.join(", ") : "none"));
      }
    }
  }
  // ---- The GPS Status pane (wtg3000common.js GpsStatusPane) -------------------------------------------------
  // .gps-status-box sections, each an <h2> title; SATELLITE STATUS and GPS STATUS are tables of label and value cells;
  // GPS SIGNAL STRENGTH is one .gps-status-bargraph-item per satellite, its .gps-status-bargraph-prn number and a "D"
  // shown while differential corrections apply to it; the CONSTELLATION is a canvas picture.
  function gpsStatusRows(root, rows) {
    var boxes = root.querySelectorAll(".gps-status-box");
    for (var b = 0; b < boxes.length; b++) {
      var box = boxes[b]; if (!visible(box)) continue;
      var title = shownText(box.querySelector("h2"));
      var items = box.querySelectorAll(".gps-status-bargraph-item");
      if (items.length) {
        var prns = [], diff = 0;
        for (var i = 0; i < items.length; i++) {
          if (!visible(items[i])) continue;
          var prn = shownText(items[i].querySelector(".gps-status-bargraph-prn")); if (!prn) continue;
          prns.push(prn);
          var ds = items[i].querySelectorAll("span"), d = false;
          for (var k = 0; k < ds.length; k++) if (shownText(ds[k]) === "D") d = true;
          if (d) diff++;
        }
        rows.push(title + ": " + prns.length + " satellites" + (diff ? ", " + diff + " with differential corrections" : "") + (prns.length ? " (" + prns.join(", ") + ")" : ""));
        continue;
      }
      var trs = box.querySelectorAll("tr");
      if (!trs.length) continue;   // the constellation picture
      if (title) rows.push(title);
      for (var t = 0; t < trs.length; t++) {
        var tds = trs[t].querySelectorAll("td"), parts = [];
        for (var c = 0; c < tds.length; c++) { var tt = shownText(tds[c]); if (tt) parts.push(tt); }
        if (parts.length) rows.push(parts.length > 1 ? parts[0] + ": " + parts.slice(1).join(" ") : parts[0]);
      }
    }
  }
  // The range row the pane read last shows (a map's rings, the radar's range), returned as the reply's `range`: a map
  // knob turn changes it, not the touchscreen page, so the touchscreen window speaks it after the turn (2026-12-13).
  var paneRange = "";
  A.pane = function (side) {
    paneRange = "";
    var s = paneRead(side);
    if (!paneRange) return s;
    try { var o = JSON.parse(s); o.range = paneRange; return JSON.stringify(o); } catch (e) { return s; }
  };
  function paneRead(side) {
    try {
      var pane = document.querySelector(".display-pane.display-pane-" + (side === "right" ? "right" : "left"));
      if (!pane) return JSON.stringify({ ok: false, error: "no " + side + " pane", rows: [] });
      var title = pane.querySelector(".display-pane-title-text"); var content = pane.querySelector(".display-pane-content") || pane;
      // Some views leave the title bar blank (Procedure Preview, Waypoint Info, Nearest: measured 2026-12-12); they are
      // named by the view the pane shows, its DisplayPaneViewKeys key ("procedure-preview" is "Procedure preview").
      var rows = ["Pane: " + ((title ? txt(title) : "") || viewName(side))];
      // The checklist pane (measured 2026-09-15): .checklist-pane-item rows, an actionable one being
      // label + a dot leader + action, with complete / incomplete checkbox icons and
      // checklist-pane-item-selected on the current item. Read "Fuel: Check; Verify Reserves, done".
      var clItems = content.querySelectorAll(".checklist-pane-item");
      var clVisible = []; for (var ci = 0; ci < clItems.length; ci++) if (visible(clItems[ci])) clVisible.push(clItems[ci]);
      if (clVisible.length) {
        var intro = content.querySelectorAll("[class*='checklist-pane-title'], [class*='checklist-pane-header']");
        for (var hi = 0; hi < intro.length; hi++) {
          if (!visible(intro[hi]) || !txt(intro[hi])) continue;
          var nested = false; for (var hj = 0; hj < intro.length; hj++) if (hj !== hi && intro[hi].contains(intro[hj])) { nested = true; break; }
          if (!nested) rows.push(txt(intro[hi]));   // the header container and its title lines both match: keep the innermost
        }
        for (var k = 0; k < clVisible.length; k++) {
          var it = clVisible[k];
          var lab = it.querySelector(".checklist-pane-item-content-actionable-label"), act = it.querySelector(".checklist-pane-item-content-actionable-action");
          var line = lab ? txt(lab) + (act && txt(act) ? ": " + txt(act) : "") : txt(it).replace(/(\s*\.){3,}/g, " ").replace(/\s+/g, " ").trim();
          if (!line) continue;
          var done = it.querySelector(".checklist-pane-item-checkbox-complete");
          if (lab && done) line += visible(done) ? ", done" : ", not done";
          if ((" " + it.className + " ").indexOf(" checklist-pane-item-selected ") >= 0) line += ", current item";
          rows.push(line);
        }
        return JSON.stringify({ ok: true, rows: rows });
      }
      // The navigation map: the map itself is a picture ([C680-15]); its labels and its Flight Plan Text
      // inset are read. `scroll` names the inset a touchscreen page can scroll (see insetPart).
      var map = content.querySelector(".nav-map-pane");
      if (map && visible(map)) { mapRows(map, rows); return JSON.stringify({ ok: true, rows: rows, fpl: fplText(map), scroll: insetPart(map) }); }
      if (g(content, "Electrical")) { synElectrical(content, rows); return JSON.stringify({ ok: true, rows: rows }); }
      if (g(content, "Fuel")) { synFuel(content, rows); return JSON.stringify({ ok: true, rows: rows }); }
      if (g(content, "Hydraulic")) { synHydraulic(content, rows); return JSON.stringify({ ok: true, rows: rows }); }
      var radar = content.querySelector(".weather-radar-pane");
      if (radar && visible(radar)) { radarRows(radar, rows); return JSON.stringify({ ok: true, rows: rows, radar: true }); }
      var summary = content.querySelector(".summary-synoptic-container");
      if (summary && visible(summary)) { summaryRows(summary, rows); return JSON.stringify({ ok: true, rows: rows }); }
      var boxes = content.querySelector(".gps-status-pane");
      if (boxes && visible(boxes)) { gpsStatusRows(boxes, rows); return JSON.stringify({ ok: true, rows: rows }); }
      // Any other map (Traffic, Connext Weather, Procedure Preview, Waypoint Info, Nearest): its labels, never its
      // picture. Told by its map labels, not a root class: the Connext map is .common-map, the Traffic map only
      // .traffic-map, and a pane keeps the maps it is not showing, their labels hidden (measured 2026-12-11). Procedure
      // Preview carries only its range label (2026-12-12). mapRows reads only what shows.
      var labels = content.querySelectorAll(".map-orientation, [class*='map-indicator-group'], .map-range-display");
      for (var li = 0; li < labels.length; li++)
        if (visible(labels[li])) {
          mapRows(content, rows);
          // The Traffic Map's intruders, which the pane draws on a canvas (trafficRead); the C# side words them.
          var traffic = trafficRead(side);
          return JSON.stringify(traffic ? { ok: true, rows: rows, traffic: traffic } : { ok: true, rows: rows });
        }
      var chart = content.querySelector(".chart-pane");
      if (!chart || !visible(chart)) Array.prototype.push.apply(rows, readingOrderLines(content, null));
      else {
        // Its scale bar ("0 | 1 NM") measures the picture, so only the source and any banner ("No Available Charts") are read.
        var banners = chart.querySelectorAll(".chart-pane-banner");
        for (var bi = 0; bi < banners.length; bi++) { var bt = shownText(banners[bi]); if (bt) rows.push((hasClass(banners[bi], "chart-pane-source-banner") ? "Source: " : "") + bt); }
      }
      chartRows(content, rows);
      return JSON.stringify({ ok: true, rows: rows });
    } catch (e) { return JSON.stringify({ ok: false, error: String(e), rows: [] }); }
  }
  // A chart is a picture ([C680-15]), but the touchscreen's Range knob zooms it and its Rotate buttons turn it, and only
  // its transform shows either. 100% is the whole chart fitted to the pane; the zoom is the pane's range, so a knob turn
  // says it. Two panes draw charts:
  // - the avionics' own (.chart-pane; garminsdk GarminChartDisplay), measured 2026-12-26 on MSFS 2024: its
  //   .terminal-chart-display-img-window is the chart's full size in px under "matrix(a, b, …)", which holds scale and turn;
  // - the Navigraph plugin's (NavigraphG3000MfdPlugin.js, package 1.0.7), #chart-container: "translate(…%) scale(<fit>)
  //   translate(…px) scale(<zoom>) rotate(<deg>)", the last scale the pilot's zoom, 1 as fitted.
  function cssOf(e, prop) { return (e.style && e.style[prop]) || (new RegExp("(?:^|;)\\s*" + prop + ":\\s*([^;]*)").exec(String(e.getAttribute("style") || "")) || [])[1] || ""; }
  function ownChart(content) {
    var win = content.querySelector(".terminal-chart-display-img-window"), box = win && win.parentNode, img = win && win.querySelector("img");
    if (!win || !visible(win) || !img || !img.getAttribute("src")) return null;
    var m = /matrix\(\s*([-\d.e]+)\s*,\s*([-\d.e]+)/.exec(cssOf(win, "transform")); if (!m) return null;
    var a = parseFloat(m[1]), b = parseFloat(m[2]), deg = Math.round(Math.atan2(b, a) * 180 / Math.PI), side = Math.abs(deg) % 180 === 90;
    var w = parseFloat(cssOf(win, side ? "height" : "width")), h = parseFloat(cssOf(win, side ? "width" : "height"));
    var fit = Math.min(parseFloat(cssOf(box, "width")) / w, parseFloat(cssOf(box, "height")) / h);
    return fit > 0 ? { zoom: Math.sqrt(a * a + b * b) / fit, deg: deg } : null;
  }
  function pluginChart(content) {
    var box = content.querySelector("#chart-container"), img = box && box.querySelector("#chart-img");
    if (!box || !visible(box) || !img || !img.getAttribute("src")) return null;
    var css = cssOf(box, "transform"), scales = css.match(/scale\([^)]*\)/g), turn = /rotate\((-?[\d.]+)deg\)/.exec(css);
    return scales && scales.length > 1 ? { zoom: parseFloat(scales[scales.length - 1].slice(6)), deg: turn ? Math.round(parseFloat(turn[1])) : 0 } : null;
  }
  function chartRows(content, rows) {
    var c = ownChart(content) || pluginChart(content); if (!c || !(c.zoom > 0)) return;
    rows.push(paneRange = "Chart zoom: " + Math.round(c.zoom * 100) + "%");
    var deg = ((c.deg % 360) + 360) % 360;
    if (deg) rows.push("Chart turned: " + (deg > 180 ? 360 - deg + " degrees left" : deg + " degrees" + (deg < 180 ? " right" : "")));
  }
  // ---- Reference V-speeds and the weight unit (Shift+1 to Shift+6) ---------------------------------
  // The V-speed bugs the PFD draws are G3000 user settings, synced across the displays (WT
  // wtg3000common.js VSpeedUserSettingManager): per speed vSpeedDefaultValue_<name> (the panel's own
  // VSpeeds value), vSpeedUserValue_<name> (typed on the touchscreen's Speed Bugs page) and
  // vSpeedFmsValue_<name> (set when the pilot accepts Takeoff or Landing Data, MFD.js FmsVSpeedManager);
  // -1 is "none". The bug shows the user value, else the FMS value, else the default (garminsdk.js
  // VSpeedBug value). Each group is read from the instrument's own manager, names and labels ("V1",
  // "Vr", "Vfto") included. The weight unit is the avionics' own units setting (garminsdk
  // UnitsUserSettings 'unitsWeight': "pounds" or "kilograms"), the one the touchscreen's Units page sets.
  // Measured 2026-12-11 on MSFS 2020 at the gate: groups Takeoff (1, r, 2, fto), Landing (app, ref),
  // Configuration (f1, gr, f2, ff); unit "kilograms".
  function avionicsWeightUnit() {
    try {
      var el = document.querySelector("wtg3000-mfd"), inst = el && (el.fsInstrument || el.instrument);
      return inst ? String(window.garminsdk.UnitsUserSettings.getManager(inst.bus).getSetting("unitsWeight").value || "") : "";
    } catch (x) { return ""; }
  }
  A.speeds = function () {
    try {
      var el = document.querySelector("wtg3000-mfd"), inst = el && (el.fsInstrument || el.instrument);
      var res = { ok: true, unit: "", groups: [] };
      if (!inst) return JSON.stringify({ ok: false, error: "no wtg3000-mfd" });
      res.unit = avionicsWeightUnit();
      var m = inst.vSpeedSettingManager;
      if (!m || !m.vSpeedGroups) { res.error = "no V-speed settings"; return JSON.stringify(res); }
      function val(prefix, name) { var s = m.tryGetSetting(prefix + name); return s ? Number(s.value) : -1; }
      m.vSpeedGroups.forEach(function (group) {
        var speeds = [];
        for (var i = 0; i < group.vSpeedDefinitions.length; i++) {
          var d = group.vSpeedDefinitions[i];
          speeds.push({ name: String(d.name), label: String(d.label || d.name), def: val("vSpeedDefaultValue_", d.name),
            user: val("vSpeedUserValue_", d.name), fms: val("vSpeedFmsValue_", d.name) });
        }
        res.groups.push({ type: String(group.type), speeds: speeds });
      });
      // The touchscreen's Flap Speeds page (GtcFlapSpeedsPage): the FMS speed settings' configuration speeds, by index;
      // the gear's is among them. Read live 2026-12-26 on MSFS 2024: Flaps 1 190, Gear 190, Flaps 2 160, Flaps Full 120.
      var fm = inst.fmsSpeedsSettingManager, defs = fm && fm.configurationSpeedDefinitions;
      if (defs) {
        res.flaps = [];
        for (var f = 0; f < defs.length; f++) {
          var fs = defs[f].type === "flaps" ? fm.tryGetSetting("fmsSpeedConfigurationLimit_" + f) : null;
          if (fs) res.flaps.push({ name: String(defs[f].name), value: Number(fs.value) });
        }
      }
      return JSON.stringify(res);
    } catch (e) { return JSON.stringify({ ok: false, error: String(e) }); }
  };
  // Cached values on the MFD's avionics event bus, by topic: the Working Title user settings the touchscreens set
  // ("trafficOperatingMode", "cabinAltitudeMode") and the vendor's test results ("autopilot-state"). Measured
  // 2026-12-16 on MSFS 2020: each is in the bus's cache under its own name; a setting's sync message
  // (usersetting_sync_<name>, {value, syncTime}) is the fallback. One JSON object, topic to text; a topic the cache
  // does not hold is left out.
  A.bus = function (topics) {
    try {
      var el = document.querySelector("wtg3000-mfd"), inst = el && (el.fsInstrument || el.instrument);
      if (!inst) return JSON.stringify({ ok: false, error: "no wtg3000-mfd" });
      var out = {}, list = String(topics || "").split(",");
      for (var i = 0; i < list.length; i++) {
        var t = list[i]; if (!t) continue;
        var v = cached(inst.bus, t);
        if (v === undefined) { var s = cached(inst.bus, "usersetting_sync_" + t); if (s && typeof s === "object" && "value" in s) v = s.value; }
        if (v !== undefined && v !== null) out[t] = typeof v === "object" ? JSON.stringify(v) : String(v);
      }
      return JSON.stringify({ ok: true, values: out });
    } catch (e) { return JSON.stringify({ ok: false, error: String(e) }); }
  };
  window.__MSFSBA_C680_EIS = A; window.__MSFSBA_DISP = A;
  return "MSFSBA_DISP_INSTALLED";
})();
