// coherent-c680-efb-agent.js — MSFSBA in-page agent for the Skyward Citation Sovereign+ vendor
// EFB (the "VCockpit - EFB" view). Installed by CoherentPmdgEfbClient.ForC680() through
// Runtime.evaluate (no injection) and read through the shared EFB element contract that the
// tablet window (FbwEfbForm) renders as a web page: scrape() -> {ok, page, elements[]},
// clickElement(idx), setValue(idx, text).
//
// Measured 2026-09-09/10: pages are #menu-bar .menu-item[data-page] (home, ground, flight,
// checklists, settings) and #page-container .page.active; each page's tabs are .sub-nav-item
// (the active one carries "active"); the Services cards are .ground-service-card with an
// input[type=checkbox]; Settings rows are .settings-option-row with a .settings-option-title
// and either a checkbox or .settings-selector-btn choices (the chosen one carries "active").
// A page or tab is reached by a mousedown/mouseup/click triple; a checkbox or selector button
// by .click() (proven: chocks and Meter Overlay flipped their L:vars).
//
// Measured 2026-09-15 (reading order and the page-specific layouts):
// - Pages lay blocks SIDE BY SIDE (Payload: FUEL QTY | WEIGHT & BALANCE; Hydraulics: RESERVOIR |
//   PRESSURE), so reading strictly by screen row interleaved the columns. Items are ordered by
//   COLUMN first: a container whose visible children include two tall (>= 60 px) blocks that sit
//   beside each other is a column container, and each item's key is its path of column left edges;
//   absolutely positioned children (the Access panels over the aircraft picture) are placed by
//   position instead.
// - Text is gathered from TEXT NODES: a leaf-element walk lost "relevant key is shown." after an
//   inline element and could not see a card's own prose.
// - Home: .hw widgets (.hw-head title; .hw-stat = value ABOVE label) read "Flight: ground speed 0
//   kts, …"; .cover-alert rows carry icon-only Remove cover / Dismiss buttons named only by data-tip.
// - Services > Access: .access-panel = title + input[type=checkbox] (the door's L:var, checked =
//   open) + a button to the linked Services tab.
// - Services > O2 / N2: .gas-gauge-card = label + an SVG dial whose reading is the text element
//   with an id ending "-value-svg"; the dial's tick labels are noise.
// - Flight: the OFP is <pre id="ofp-text"> of ~2,100 lines: one preformatted element.
// - Checklists: every category is pre-rendered (Abnormal ~9,800 elements, Emergency ~9,300), so a
//   whole-page walk every poll is expensive. That page has its own reader that touches ONE
//   section, picked in the "Checklist" choice list (#cl-nav-sections .cl-nav-section-item,
//   data-cl-scroll-target = the .cl-checklist-group id).
//
// Vendor facts (EFB.js 1.0.7, read 2026-12-03):
// - Ground operations are allowed only on the ground below 3 kt (isGroundOpsAllowed). Otherwise
//   _applyGroundOpsState sets `disabled` on every service-card and Access switch (their card gets
//   ground-service-disabled / access-panel-disabled), on the O2/N2, hydraulic, water and lavatory
//   buttons, and pointer-events:none on the battery terminals. Those controls read "dimmed" here
//   and a press on one is refused, never sent.
// - Keypad popups (.payload-keyboard-overlay, .navigraph-keyboard-overlay, #string-keyboard-overlay
//   with .string-kb-visible) have a .keyboard-display, digit keys [data-number], letter/digit keys
//   [data-key] (upper case; the string keyboard's case follows its CAPS button), a decimal key
//   [data-decimal] on the water and lavatory pads, Clear (empties the entry), Cancel and a confirm
//   button. The entry is offered as one text box: Enter types it on the keys (A.typeEntry).
// ES5 ONLY (Chromium 49). Returns "MSFSBA_C680_EFB_INSTALLED".
(function () {
  "use strict";
  var A = {}; A.VERSION = 3; A._clTarget = ""; A._map = {};
  // Marks left on page elements outlive this agent: a re-install (reconnect) must not start counting
  // where an earlier install's marks already sit, or read N of the new agent matches read N of the old
  // one and silently hides content (C680-10). Ownership marks and control idx stamps start at random.
  var scrapeId = Math.floor(Math.random() * 1e9) * 1000;
  var idxOwner = (Math.floor(Math.random() * 1e6) + 1) * 1000, nextIdx = idxOwner;
  var SECTION_IDX = 1, ENTRY_IDX = 2, COLOUR_IDX = 3;   // the synthetic controls; stamps start at 1000 or more
  var TYPED_FLASH_MS = 6000;            // how long the "entry reads …" line stays after typing
  var FULL_EVERY = 10;                  // an unchanged read still sends everything every 10th poll
  A._lastJson = ""; A._unchangedRun = 0; A._typed = null;

  function clean(s) { return String(s || "").replace(/\s+/g, " ").trim(); }
  function txt(e) { return clean(e.innerText || e.textContent || ""); }
  function visible(e) {
    var r = e.getBoundingClientRect(); if (!(r.width > 0 && r.height > 0)) return false;
    try { return window.getComputedStyle(e).visibility !== "hidden"; } catch (x) { return true; }
  }
  function hasClass(e, c) { return !!e && e.nodeType === 1 && (" " + String(e.className) + " ").indexOf(" " + c + " ") >= 0; }
  function clickEl(e) {
    var r = e.getBoundingClientRect(); var x = r.left + r.width / 2, y = r.top + r.height / 2;
    function ev(type) { var m = document.createEvent("MouseEvents"); m.initMouseEvent(type, true, true, window, 1, x, y, x, y, false, false, false, false, 0, null); return m; }
    e.dispatchEvent(ev("mousedown")); e.dispatchEvent(ev("mouseup")); e.dispatchEvent(ev("click"));
  }
  function page() { return document.querySelector("#page-container .page.active") || document.querySelector(".page.active") || document.body; }
  function one(root, sel) { var e = root.querySelector(sel); return e ? txt(e) : ""; }
  function cap(s) { s = String(s || ""); return s.charAt(0) + s.slice(1).toLowerCase(); }
  function inside(e, sel) { var p = e; while (p && p !== document) { if (p.matches && p.matches(sel)) return p; p = p.parentNode; } return null; }

  // A keypad / keyboard popup ("Set SimBrief User ID": digits, Clear, Cancel, Set ID) sits OUTSIDE
  // the page container; while one is up it is what the pilot must see and press.
  function overlay() {
    var ovs = document.querySelectorAll(".payload-keyboard-overlay, .keyboard-overlay, [class*='keyboard-popup'], [class*='-overlay'], [class*='modal']");
    for (var i = 0; i < ovs.length; i++) if (visible(ovs[i]) && txt(ovs[i])) return ovs[i];
    return null;
  }
  // Buttons here are mostly styled DIVs: anything whose class names a button/btn, plus real <button>s.
  var BTN_CLASS = /(^|\s)([a-z0-9]+-)*(btn|button)(-[a-z0-9-]+)?(\s|$)/i;
  function isButton(e) {
    if (!e || e.nodeType !== 1) return false;
    if (e.tagName === "BUTTON") return true;
    if (e.getAttribute && e.getAttribute("role") === "button") return true;
    var c = String(e.className);
    if (!BTN_CLASS.test(c)) return false;
    if (/selector-btn|menu-item|sub-nav/.test(c)) return false;   // selector choices and nav are handled elsewhere
    return true;
  }
  function insideButton(e) { var p = e; while (p && p !== document) { if (isButton(p)) return true; p = p.parentNode; } return false; }
  // A button's name: its text, else the tooltip / title / aria-label an icon-only button carries, else
  // the last word of its id (the Sim Rate "simrate-decrease" / "simrate-increase" carry only an SVG).
  function buttonLabel(e) {
    var t = txt(e);
    if (!t) t = clean(e.getAttribute("data-tip") || e.getAttribute("title") || e.getAttribute("aria-label") || "");
    if (!t && e.id) { var w = String(e.id).split(/[-_]/); t = w[w.length - 1]; }
    return t;
  }
  function selectedSuffix(e) { return hasClass(e, "active") || hasClass(e, "selected") ? " (selected)" : ""; }
  // The vendor greys a control out by its `disabled` property and, for the ground-service and Access
  // switches, a class on the card (_applyGroundOpsState).
  function isDisabled(e) {
    if (e.disabled === true || hasClass(e, "disabled")) return true;
    return !!inside(e, ".ground-service-disabled, .access-panel-disabled");
  }
  // Text of a subtree from its text nodes; directly adjacent text nodes join with no separator.
  function textOf(root, sep, skip) {
    var out = [], last = null; var w = document.createTreeWalker(root, NodeFilter.SHOW_TEXT, null, false); var n;
    while ((n = w.nextNode())) {
      var raw = String(n.nodeValue || ""); if (!clean(raw)) continue;
      var p = n.parentNode; if (p && p.nodeType === 1 && p !== root && !visible(p)) continue;
      if (skip && skip(p)) continue;
      if (p === last && out.length && n.previousSibling && n.previousSibling.nodeType === 3) out[out.length - 1] += raw;
      else out.push(raw);
      last = p;
    }
    var parts = []; for (var i = 0; i < out.length; i++) { var t = clean(out[i]); if (t) parts.push(t); }
    return parts.join(sep === undefined ? " " : sep);
  }

  // ---- elements of the contract ----------------------------------------------------------------
  // A control's idx is stamped on its DOM element once and kept, so a press made against an older
  // read still reaches the same control, or none when it has gone (never whatever now sits at that
  // position). A._map is rebuilt every read: idx -> { el, how }.
  function stamp(e) {
    if (e.__msfsbaIdxOwner !== idxOwner) { e.__msfsbaIdx = ++nextIdx; e.__msfsbaIdxOwner = idxOwner; }
    return e.__msfsbaIdx;
  }
  function reg(e, how) { var i = stamp(e); A._map[i] = { el: e, how: how }; return i; }
  function textItem(t, key) { var it = { kind: "text", text: t }; if (key) it.key = key; return it; }
  function headItem(t, level, key) { var it = { kind: "heading", text: t, level: level }; if (key) it.key = key; return it; }
  // how: "mouse" (the mousedown/mouseup/click triple, for the vendor's styled divs) or "click"
  // (el.click(), for the selector choices and checkboxes).
  function btnItem(el, label, how, key, announce) {
    var it = { kind: "button", text: label, clickable: true, disabled: isDisabled(el), idx: reg(el, how || "mouse") };
    if (key) it.key = key;
    if (announce) it.announceChange = true;
    return it;
  }
  function tabItem(el, label, key) { return { kind: "tab", text: label, clickable: true, idx: reg(el, "mouse"), key: key }; }
  function cbItem(el, label) {
    return { kind: "checkbox", controlType: "checkbox", text: label, value: el.checked ? "true" : "false", disabled: isDisabled(el), idx: reg(el, "check") };
  }
  // A setting's choices (.settings-selector-btn, the chosen one "active") as ONE radio group named
  // by the setting; the window posts only the choice the pilot stops on.
  function radioItem(container, btns, name) {
    var opts = [], val = "", anyEnabled = false;
    for (var i = 0; i < btns.length; i++) {
      if (!visible(btns[i])) continue;
      var lab = txt(btns[i]); if (!lab) continue;
      opts.push(lab);
      if (hasClass(btns[i], "active") || hasClass(btns[i], "selected")) val = lab;
      if (!isDisabled(btns[i])) anyEnabled = true;
    }
    if (!opts.length) return null;
    return { kind: "radiogroup", controlType: "radiogroup", text: name, value: val, options: opts, disabled: !anyEnabled, idx: reg(container, "radio"), key: "rg:" + name };
  }
  // A value button that opens a keypad: a <button> whose only child is the value span, its id ending
  // "-value" (Cargo Bay "payload-13-value", "simbrief-id-value", the ACARS "…-key-value"). It reads as a
  // text box: Enter opens the keypad, types and confirms (A.typeInto). A button proved at use not to
  // open a keypad is marked and reads as a button again.
  function valueSpan(b) {
    if (!b || b.tagName !== "BUTTON" || b.__msfsbaNoKeypad === idxOwner || b.children.length !== 1) return null;
    var s = b.children[0];
    return s.tagName === "SPAN" && /-value$/.test(s.id || "") ? s : null;
  }
  var NAME_CLASS = /(^|\s)[a-z0-9-]*(title|label)(\s|$)/i, UNIT_CLASS = /(^|\s)[a-z0-9-]*unit[a-z0-9-]*(\s|$)/i;
  // The field's name: the nearest title or label around it (the card's title, the station's label),
  // with the unit shown beside it.
  function fieldName(b) {
    var p = b.parentNode, name = "", unit = "";
    for (var up = 0; up < 4 && p && p.nodeType === 1 && !name; up++, p = p.parentNode) {
      var all = p.querySelectorAll("*");
      for (var i = 0; i < all.length; i++) {
        var e = all[i]; if (b.contains(e) || !visible(e)) continue;
        var cn = String(e.className);
        if (!name && NAME_CLASS.test(cn) && !UNIT_CLASS.test(cn)) name = txt(e);
        if (!unit && UNIT_CLASS.test(cn)) unit = txt(e);
      }
    }
    return (name || "Value") + (unit ? " (" + unit + ")" : "");
  }
  function fieldItems(b, name) {
    var s = valueSpan(b), v = txt(s);
    if (/placeholder/.test(String(s.className)) || /^-+$/.test(v)) v = "";   // "Insert Key here", "------": nothing set
    name = name || fieldName(b);
    // A value the EFB shows only as stars (the SimBrief ID, the ACARS keys) is masked in the window
    // too, from the first time it is seen so.
    if (/^\*+$/.test(v)) b.__msfsbaMasked = idxOwner;
    var out = keypadField(b, name, v);
    if (b.__msfsbaMasked === idxOwner) out[0].masked = true;
    return out;
  }
  // A value the EFB takes on a keypad when its element is tapped (a value button, the FUEL QTY
  // figures): an Enter-only text box, then, for six seconds after typing, what it reads or why the
  // value did not go in, said once (CORE-7).
  function keypadField(el, name, v) {
    var out = [{ kind: "input", controlType: "text", text: name, value: v, clickable: true, commit: "enter", disabled: isDisabled(el), idx: reg(el, "keypad"), key: "field:" + name }];
    if (A._typed && A._typed.btn === el && new Date().getTime() - A._typed.at < TYPED_FLASH_MS)
      out.push({ kind: "alert", text: name + (A._typed.fail ? " " + A._typed.fail : " reads " + (v || "nothing")), key: "typed:" + A._typed.n });
    return out;
  }

  // ---- column-aware ordering -------------------------------------------------------------------
  // Payload's FUEL QTY panel (380x210) and WEIGHT & BALANCE table (600x599) are ABSOLUTELY placed
  // inside a full-screen container, so an absolute child counts when it is a real panel (>= 180 px
  // tall, >= 150 wide); the Access door panels (125 px, scattered over the aircraft picture) do not.
  function isColumnContainer(p) {
    if (p.__msfsbaColId === scrapeId) return p.__msfsbaCol;
    var tall = [], kids = p.children;
    for (var i = 0; i < kids.length; i++) {
      var k = kids[i]; var r = k.getBoundingClientRect(); if (!(r.width >= 40 && r.height >= 60)) continue;
      var pos = ""; try { pos = window.getComputedStyle(k).position; } catch (x) { }
      if ((pos === "absolute" || pos === "fixed") && !(r.height >= 180 && r.width >= 150)) continue;
      tall.push(r);
    }
    var col = false;
    for (var a = 0; a < tall.length && !col; a++)
      for (var b = 0; b < tall.length && !col; b++)
        if (a !== b && tall[a].right <= tall[b].left + 4 && tall[a].top < tall[b].bottom && tall[b].top < tall[a].bottom) col = true;
    p.__msfsbaColId = scrapeId; p.__msfsbaCol = col;
    return col;
  }
  // The key is the path of LEFT EDGES of the column blocks an element sits in, outermost first, so
  // columns read left to right whatever order the markup lists them in.
  function colKey(e, root) {
    var path = [], q = e;
    while (q && q !== root && q.parentNode && q.parentNode !== document) {
      var p = q.parentNode;
      if (p.nodeType === 1 && isColumnContainer(p)) path.unshift(Math.round(q.getBoundingClientRect().left));
      if (p === root) break;
      q = p;
    }
    return path;
  }
  function cmpKey(a, b) {
    var n = Math.min(a.length, b.length);
    for (var i = 0; i < n; i++) if (a[i] !== b[i]) return a[i] - b[i];
    return 0;
  }
  function sameKey(a, b) { if (a.length !== b.length) return false; for (var i = 0; i < a.length; i++) if (a[i] !== b[i]) return false; return true; }

  // ---- navigation: the pages, the active page's tabs ---------------------------------------------
  // From textContent: innerText spaced out the subscripts of "O<sub>2</sub> / N<sub>2</sub>".
  function navText(e) { return clean(e.textContent); }
  function pageName() { var mi = document.querySelector("#menu-bar .menu-item.active"); return mi ? navText(mi) : ""; }
  function tabName(p) { var sn = p.querySelectorAll(".sub-nav-item"); for (var s = 0; s < sn.length; s++) if (hasClass(sn[s], "active")) return navText(sn[s]); return ""; }
  // Each row of buttons sits under its own heading, so the page buttons and the open page's tabs do
  // not run together and H moves between them: "Pages" over the menu bar, the open page's name over
  // its tabs. A row with no buttons gets no heading.
  function navItems(p, out, pn) {
    var mi = document.querySelectorAll("#menu-bar .menu-item"), pages = [];
    for (var i = 0; i < mi.length; i++) {
      var lab = navText(mi[i]); if (!lab) continue;
      pages.push(tabItem(mi[i], lab + (hasClass(mi[i], "active") ? " (current page)" : ""), "page:" + (mi[i].getAttribute("data-page") || lab)));
    }
    if (pages.length) out.push(headItem("Pages", 2, "nav:pages"));
    Array.prototype.push.apply(out, pages);
    var sn = p.querySelectorAll(".sub-nav-item"), tabs = [];
    for (var j = 0; j < sn.length; j++) {
      if (!visible(sn[j])) continue;
      var tl = navText(sn[j]); if (!tl) continue;
      tabs.push(tabItem(sn[j], tl + (hasClass(sn[j], "active") ? " (selected)" : ""), "tab:" + tl));
    }
    if (tabs.length) out.push(headItem(pn || "Page", 2, "nav:tabs"));
    Array.prototype.push.apply(out, tabs);
  }

  // ---- checklists --------------------------------------------------------------------------------
  function isChecklists(p) { return p && p.id === "checklists-page"; }
  // A list entry is the tab code (.cl-nav-tab-label, "K4") then the title (.cl-nav-title). The label
  // puts the title first ("BATTERY AMPS L and/or R, K4") so first-letter navigation lands on the
  // message, as the pilot finds it in the paper book by name. An Abnormal entry carries its CAS colour
  // as cl-nav-type-<colour>[-pfd|-clr]; -pfd (the PFD's own annunciation) is said, as in the header.
  function navSections() {
    var out = [], seen = {}, ns = document.querySelectorAll("#cl-nav-sections .cl-nav-section-item");
    for (var i = 0; i < ns.length; i++) {
      var id = ns[i].getAttribute("data-cl-scroll-target") || ""; if (!id || !document.getElementById(id)) continue;
      var title = clText(ns[i].querySelector(".cl-nav-title")), code = clText(ns[i].querySelector(".cl-nav-tab-label"));
      var ty = /cl-nav-type-([a-z]+)(-pfd|-clr)?(\s|$)/.exec(String(ns[i].className));
      var lab = title ? title + (ty && ty[2] === "-pfd" ? ", PFD" : "") + (code ? ", " + code : "") : (txt(ns[i]) || id);
      // A choice is picked by its label, so a label the category repeats gets a number.
      var n = (seen[lab] = (seen[lab] || 0) + 1);
      out.push({ id: id, label: n > 1 ? lab + " (" + n + ")" : lab, colour: ty ? ty[1].charAt(0).toUpperCase() + ty[1].slice(1) : "", active: hasClass(ns[i], "active"), el: ns[i] });
    }
    return out;
  }
  function currentSection(secs) {
    for (var i = 0; i < secs.length; i++) if (secs[i].id === A._clTarget) return i;
    for (var j = 0; j < secs.length; j++) if (secs[j].active) return j;
    return secs.length ? 0 : -1;
  }
  // The colours a category's entries carry, in the EFB's own order (none on Normal and Emergency).
  function colours(secs) {
    var out = [];
    for (var i = 0; i < secs.length; i++) if (secs[i].colour && out.indexOf(secs[i].colour) < 0) out.push(secs[i].colour);
    return out;
  }
  function pickSection(s) { A._clTarget = s.id; clickEl(s.el); }
  // Checklist text is read from textContent: the vendor draws some content only when its category is
  // showing, and a visibility test would drop a header built of SVG message boxes. The vendor's
  // renderer also leaves the literal text "undefined" where it lost an item (Abnormal "This CAS
  // message indicates:" followed by three "undefined" lines, measured 2026-09-15) — said as missing.
  var MISSING = "(item missing from the aircraft's EFB)";
  function clText(e) { var t = clean(e ? e.textContent : ""); return t === "undefined" ? MISSING : t; }
  // Rows are items: a heading row is a level-3 heading, everything else a line of text. A step the
  // EFB lets the pilot tick (setupChecklistItems: a step, a step with its continuation lines, or a
  // run of memory items ticked as one) is a check box, checked when the EFB marks it "completed".
  function stepText(c) {
    var num = clText(c.querySelector(".checklist-number")), action = clText(c.querySelector(".checklist-action")), state = clText(c.querySelector(".checklist-state"));
    if (hasClass(c, "checklist-bullet")) return "• " + action + (state ? ": " + state : "");
    var row = (num ? num + " " : "") + action;
    if (state && !hasClass(c, "checklist-no-state")) row += ": " + state;
    if (hasClass(c, "checklist-memory")) row += ", memory item";
    return row;
  }
  function tickItem(el, text, doneClass) {
    return { kind: "checkbox", controlType: "checkbox", text: text, value: hasClass(el, doneClass) ? "true" : "false", idx: reg(el, "tick:" + doneClass) };
  }
  function checklistRows(node, rows) {
    var kids = node.children;
    for (var i = 0; i < kids.length; i++) {
      var c = kids[i];
      if (hasClass(c, "checklist-item")) {
        // A memory item is ticked with its group (below); every other step on its own.
        if (hasClass(c, "checklist-memory")) rows.push(textItem(stepText(c)));
        else rows.push(tickItem(c, stepText(c), "completed"));
      } else if (hasClass(c, "checklist-item-group")) {
        // A step and its continuation lines ("state only" lines), ticked as one.
        var gi = c.querySelector(".checklist-item"), conts = c.querySelectorAll(".checklist-continuation"), gt = gi ? stepText(gi) : "";
        for (var ct = 0; ct < conts.length; ct++) { var cs = clText(conts[ct]); if (cs) gt += "; " + cs; }
        rows.push(tickItem(c, gt, "completed"));
      } else if (hasClass(c, "checklist-memory-group")) {
        rows.push(tickItem(c, "Memory items done", "memory-group-completed"));
        checklistRows(c, rows);
      } else if (hasClass(c, "checklist-division")) {
        var lv = /checklist-division-(\d)/.exec(String(c.className)); var level = lv ? parseInt(lv[1], 10) : 1;
        rows.push(textItem((level > 1 ? "Condition, level " + level + ": " : "Condition: ") + clText(c.querySelector(".division-text"))));
      } else if (hasClass(c, "checklist-tag-row")) {
        rows.push(textItem(clText(c) + ":"));   // CAUTION / WARNING
      } else if (hasClass(c, "checklist-divider")) {
        // "NOTE" introduces the rows after it; anything else is a heading, often dash-decorated
        // ("-WHEN PASSING 10'000'-", "- - WHEN CLEARED TO LAND - -", "MAXIMUM GLIDE AIRSPEED (KIAS)").
        var dt = clText(c).replace(/^[-–—\s]+|[-–—\s]+$/g, "");
        if (/^(NOTES?|CAUTION|WARNING)$/i.test(dt)) rows.push(textItem(dt + ":")); else if (dt) rows.push(headItem(dt, 3));
      } else if (hasClass(c, "checklist-subtitle")) {
        rows.push(headItem(clText(c), 3));
      } else if (hasClass(c, "checklist-plain")) {
        var pt = clText(c); if (pt) rows.push(textItem(pt));
      } else if (hasClass(c, "checklist-table-container")) {
        var trs = c.querySelectorAll("tr");
        for (var t = 0; t < trs.length; t++) {
          var cells = [], cs = trs[t].children;
          for (var k = 0; k < cs.length; k++) { var ct = clText(cs[k]); if (ct) cells.push(ct); }
          if (cells.length) rows.push(textItem(cells.join(" | ")));
        }
      } else if (c.children.length) {
        checklistRows(c, rows);   // memory groups, division content, anything nesting the above
      } else {
        var lt = clText(c); if (lt) rows.push(textItem(lt));
      }
    }
  }
  // One checklist: its header ("title, severity, code") and body rows. Header severity is
  // cl-cas-{warning,caution,advisory} with two variants (measured over all 354 checklists,
  // 2026-09-15): "-pfd" is drawn INVERSE (a filled block) — the PFD's own annunciation (AP, ALT,
  // PULL UP, RWY TOO SHORT), not a CAS list message — and "-clr" is a title built from several
  // message boxes, some drawn as SVG text. Plain cl-cas-header (the Emergency procedures) has none.
  function groupRows(group, fallbackTitle) {
    var head = group.querySelector(".cl-group-header");
    var titleEl = head ? head.querySelector(".cl-group-header-title") || head : null;
    var title = titleEl ? clText(titleEl) : (fallbackTitle || "");
    var sev = head ? /cl-cas-(warning|caution|advisory)(-pfd|-clr)?(\s|$)/.exec(String(head.className)) : null;
    var kind = sev ? (sev[2] === "-pfd" ? "PFD " + sev[1] : sev[1]) : "";
    var code = head ? one(head, ".cl-group-header-tab") : "";
    var rows = [];
    var body = group.querySelector(".cl-group-body"); if (body) checklistRows(body, rows);
    return { title: title + (kind ? ", " + kind : "") + (code ? ", " + code : ""), rows: rows };
  }
  // A category whose entries carry CAS colours (Abnormal) reads as the paper book does: a Colour
  // list picks the section (Warning, Caution, Advisory), and the Checklist list holds only that
  // colour's checklists. Picking a colour opens its first checklist.
  function checklistItems(out) {
    var all = navSections(), cur = currentSection(all);
    if (cur < 0) { out.push(textItem("No checklists on this tab")); return; }
    var cols = colours(all), secs = all;
    if (cols.length) {
      var colour = all[cur].colour || cols[0];
      out.push({ kind: "select", controlType: "select", text: "Colour", value: colour, options: cols, idx: COLOUR_IDX, key: "cl-colour" });
      secs = []; for (var s = 0; s < all.length; s++) if (all[s].colour === colour) secs.push(all[s]);
      cur = secs.indexOf(all[cur]); if (cur < 0) cur = 0;
    }
    var labels = []; for (var i = 0; i < secs.length; i++) labels.push(secs[i].label);
    out.push({ kind: "select", controlType: "select", text: "Checklist", value: secs[cur].label, options: labels, idx: SECTION_IDX, key: "cl-select" });
    var g = groupRows(document.getElementById(secs[cur].id), secs[cur].label);
    out.push(headItem(g.title + " (" + (cur + 1) + " of " + secs.length + ")", 2, "cl-title"));
    for (var r = 0; r < g.rows.length; r++) out.push(g.rows[r]);
  }
  // Diagnostic: any checklist by its group id, whichever category is showing (audits every section
  // without scrolling the EFB).
  A.readChecklist = function (id) {
    var g = document.getElementById(id); if (!g) return "none";
    var r = groupRows(g, ""), t = [];
    for (var i = 0; i < r.rows.length; i++) t.push((r.rows[i].level ? "Heading: " : "") + r.rows[i].text);
    return JSON.stringify({ title: r.title, rows: t });
  };

  // ---- popups ----------------------------------------------------------------------------------
  function popupHeader(ov) { var head = ov.querySelector(".keyboard-header, [class*='header'], [class*='title']"); return head ? txt(head) : txt(ov).slice(0, 40); }
  function entryDisplay(ov) { return ov.querySelector(".keyboard-display") || ov.querySelector("[class*='display']"); }
  // The keypad's own keys: typing replaces them, so they are not listed while the entry box is.
  function isPadKey(e) {
    return e.hasAttribute("data-number") || e.hasAttribute("data-key") || e.hasAttribute("data-decimal") ||
      hasClass(e, "clear") || hasClass(e, "paste") || e.id === "string-caps-btn";
  }
  function popupItems(ov, out) {
    var head = popupHeader(ov), disp = entryDisplay(ov);
    if (disp) {
      out.push({ kind: "input", controlType: "text", text: head || "Entry", value: txt(disp), clickable: true, commit: "enter", idx: ENTRY_IDX, key: "entry" });
      // What the keys put in the entry, said once after typing (CORE-7: a typed value is confirmed).
      if (A._typed && A._typed.ov === ov && new Date().getTime() - A._typed.at < TYPED_FLASH_MS)
        out.push({ kind: "alert", text: (head || "Entry") + (A._typed.fail ? " " + A._typed.fail : " reads " + (txt(disp) || "nothing")), key: "typed:" + A._typed.n });
    } else {
      // A message popup (the SimBrief aircraft warning): its words are an alert, spoken as it appears.
      var msg = textOf(ov, " ", function (p) { return insideButton(p); });
      if (msg) out.push({ kind: "alert", text: msg, key: "popup" });
    }
    var items = [], els = ov.querySelectorAll("*");
    for (var i = 0; i < els.length; i++) {
      var e = els[i]; if (!visible(e) || !isButton(e)) continue;
      if (disp && isPadKey(e)) continue;
      if (Array.prototype.some.call(e.querySelectorAll("*"), isButton)) continue;
      var t = buttonLabel(e); if (!t) continue;
      var r = e.getBoundingClientRect(); items.push({ y: Math.round(r.top + r.height / 2), x: Math.round(r.left), it: btnItem(e, t) });
    }
    items.sort(function (a, b) { return (Math.round(a.y / 16) - Math.round(b.y / 16)) || (a.x - b.x); });
    for (var j = 0; j < items.length; j++) out.push(items[j].it);
  }
  // Types `value` on the popup's keys: Clear, then one key per character. Every character is checked
  // for a key first, so a value with a character the pad lacks presses nothing. The string keyboard's
  // letters follow its CAPS button, which is pressed to match each letter's case.
  // Why a typed value did not go in, said once (CORE-7: a validation error always speaks). The
  // keypad's own keys decide what it takes: the SimBrief User ID pad has digits only.
  function failText(r) {
    if (r.indexOf("nokey:") === 0) return "not changed: the EFB's keypad has no key for " + r.slice(6);
    if (r === "noconfirm") return "not confirmed: the keypad has no confirm key";
    return "not changed: no keypad opened";
  }
  // A typed value that failed on a button no longer read as a field (it opened no keypad, so it is a
  // plain button from then on; or the keypad had no confirm key): keypadField cannot say why, so the
  // read says it once after that button, else at the end (CORE-7: a validation error always speaks).
  function typedFailAlert(out) {
    var t = A._typed;
    if (!t || !t.fail || !t.btn || new Date().getTime() - t.at >= TYPED_FLASH_MS) return;
    var key = "typed:" + t.n;
    for (var i = 0; i < out.length; i++) if (out[i].key === key) return;
    var alert = { kind: "alert", text: fieldName(t.btn) + " " + t.fail, key: key };
    var at = out.length;
    for (var j = 0; j < out.length; j++) if (out[j].idx && out[j].idx === t.btn.__msfsbaIdx && t.btn.__msfsbaIdxOwner === idxOwner) { at = j + 1; break; }
    out.splice(at, 0, alert);
  }
  function typedFail(btn, r) {
    A._typed = { btn: btn, at: new Date().getTime(), n: (A._typed ? A._typed.n : 0) + 1, fail: failText(r) };
  }
  A.typeEntry = function (value) {
    var ov = overlay(); if (!ov || !entryDisplay(ov)) return "none";
    var s = String(value || "").replace(/\s+/g, ""), keys = [], i;
    function keyFor(ch) {
      if (ch === ".") return ov.querySelector("[data-decimal]");
      return ov.querySelector("[data-number='" + ch + "']") || ov.querySelector("[data-key='" + ch.toUpperCase() + "']");
    }
    for (i = 0; i < s.length; i++) {
      var k = keyFor(s.charAt(i));
      if (!k) {
        A._typed = { ov: ov, at: new Date().getTime(), n: (A._typed ? A._typed.n : 0) + 1, fail: failText("nokey:" + s.charAt(i)) };
        return "nokey:" + s.charAt(i);
      }
      keys.push(k);
    }
    var clear = ov.querySelector(".keyboard-control-btn.clear"); if (clear) clear.click();
    var caps = ov.querySelector("#string-caps-btn"), capsLabel = ov.querySelector("#string-caps-label");
    for (i = 0; i < keys.length; i++) {
      var ch = s.charAt(i);
      if (caps && /[a-z]/i.test(ch)) {
        var on = !capsLabel || /ON/.test(capsLabel.textContent || "");
        if (on !== (ch === ch.toUpperCase())) caps.click();
      }
      keys[i].click();
    }
    A._typed = { ov: ov, at: new Date().getTime(), n: (A._typed ? A._typed.n : 0) + 1 };
    return "ok";
  };
  // A value field's Enter: what a sighted pilot does. Press the value button, which opens its keypad;
  // type on the keys (A.typeEntry); press the keypad's confirm button. A character the keypad has no
  // key for presses Cancel instead, so nothing changes. A button that opens no keypad is marked, and
  // reads as a button from the next read on.
  A.typeInto = function (btn, value) {
    clickEl(btn);
    var ov = overlay();
    if (!ov || !entryDisplay(ov)) { btn.__msfsbaNoKeypad = idxOwner; typedFail(btn, "nokeypad"); return "nokeypad"; }
    var r = A.typeEntry(value);
    if (r !== "ok") {
      var cancel = ov.querySelector(".keyboard-control-btn.cancel"); if (cancel) cancel.click();
      A._typed = { btn: btn, at: new Date().getTime(), n: (A._typed ? A._typed.n : 0) + 1, fail: failText(r) };
      return r;
    }
    var ok = ov.querySelector(".keyboard-control-btn.confirm");
    if (!ok) { typedFail(btn, "noconfirm"); return "noconfirm"; }
    ok.click();
    A._typed = { btn: btn, at: new Date().getTime(), n: A._typed.n };
    return "ok";
  };

  // ---- owned blocks: page-specific layouts read as whole units ----------------------------------
  // Each builder owns its element; the block is placed in reading order by that element, and
  // nothing inside it is read again by the generic walk.
  var STAT_NAMES = { GS: "ground speed", ALT: "altitude", HDG: "heading", FUEL: "fuel" };
  function blocksOf(p) {
    var blocks = [];
    function own(el, items) { el.__msfsbaOwned = scrapeId; if (items.length) blocks.push({ el: el, items: items }); }
    var i, q;
    // Services cards: a checkbox card is one check box named by its title; a card of selector
    // choices (Settings > ATC network) reads its title, prose and one button per choice; any other
    // card its title then buttons.
    var cards = p.querySelectorAll(".ground-service-card");
    for (i = 0; i < cards.length; i++) {
      var card = cards[i]; if (!visible(card)) continue;
      var rows = []; var cb = card.querySelector("input[type=checkbox]");
      var titleEl = card.querySelector(".ground-service-title, .card-title, h3, h4");
      var sel = card.querySelectorAll(".settings-selector-btn");
      if (cb && !sel.length) rows.push(cbItem(cb, titleEl ? txt(titleEl) : textOf(card).slice(0, 60)));
      else {
        var heading = titleEl ? txt(titleEl) : "";
        if (heading) rows.push(headItem(heading, 3));
        var desc = card.querySelectorAll(".ground-service-description");
        for (q = 0; q < desc.length; q++) if (visible(desc[q])) { var dt = textOf(desc[q]); if (dt) rows.push(textItem(dt)); }
        // A card's choices (Settings > the ATC network) are named by the card's title, else the
        // section it sits in ("CPDLC / ACARS Configuration").
        if (sel.length) {
          var box = inside(card, ".ground-section-box"), boxTitle = box ? one(box, ".ground-section-title") : "";
          var ri = radioItem(sel[0].parentNode, sel, heading || boxTitle || "Choice"); if (ri) rows.push(ri);
        }
        var cbs = card.querySelectorAll("*");
        for (q = 0; q < cbs.length; q++) {
          var be = cbs[q]; if (!visible(be) || !isButton(be) || hasClass(be, "settings-selector-btn")) continue;   // selector choices were listed above (they are real <button>s)
          if (Array.prototype.some.call(be.querySelectorAll("*"), isButton)) continue;
          if (valueSpan(be)) { var fi = fieldItems(be, heading); for (var f = 0; f < fi.length; f++) rows.push(fi[f]); continue; }
          var bl = buttonLabel(be); if (bl) rows.push(btnItem(be, bl + selectedSuffix(be)));
        }
        if (!rows.length) { var ct = textOf(card); if (ct) rows.push(textItem(ct)); }
      }
      own(card, rows);
    }
    // Settings rows: a check box, or a radio group of the setting's choices.
    var srows = p.querySelectorAll(".settings-option-row");
    for (i = 0; i < srows.length; i++) {
      var row = srows[i]; if (!visible(row) || row.__msfsbaOwned === scrapeId || inside(row, ".ground-service-card")) continue;
      var t = row.querySelector(".settings-option-title"); var rn = t ? txt(t) : textOf(row).slice(0, 40);
      var rcb = row.querySelector("input[type=checkbox]"); var btns = row.querySelectorAll(".settings-selector-btn");
      var rr = [], track = row.querySelector(".settings-slider-track");
      var rdesc = row.querySelector(".settings-option-desc"), rdt = rdesc && visible(rdesc) ? textOf(rdesc) : "";
      if (rcb) rr.push(cbItem(rcb, rn));
      else if (btns.length) { var rgi = radioItem(row, btns, rn); if (rgi) rr.push(rgi); }
      else if (track) {
        // A slider (Manual Brightness): 0 to 100, its value from the percentage the EFB shows.
        var sv = row.querySelector(".settings-slider-value"), pct = parseInt(sv ? sv.textContent : "", 10);
        rr.push({ kind: "range", controlType: "range", text: rn, value: isNaN(pct) ? "" : String(pct), min: 0, max: 100, step: 1, idx: reg(track, "slider") });
      }
      else {
        var rest = textOf(row, " ", insideButton).replace(rn, "").trim();   // the buttons follow as buttons
        rr.push(textItem(rn + (rest ? ": " + rest : "")));
        // A row whose value opens a keypad ("SimBrief User ID: ****** [*]") keeps its button.
        var rbs = row.querySelectorAll("*");
        for (q = 0; q < rbs.length; q++) {
          var rb = rbs[q]; if (!visible(rb) || !isButton(rb) || Array.prototype.some.call(rb.querySelectorAll("*"), isButton)) continue;
          if (valueSpan(rb)) { var rfi = fieldItems(rb, rn); for (var rf = 0; rf < rfi.length; rf++) rr.push(rfi[rf]); continue; }
          var rbl = buttonLabel(rb); if (rbl) rr.push(btnItem(rb, rn + ": " + rbl));
        }
        rdt = "";   // the row's text above already holds its description
      }
      // The line under a setting's name ("Use automatic or manual backlight control on GH-3900").
      if (rdt) rr.push(textItem(rdt));
      own(row, rr);
    }
    // Home widgets. The map widget is a canvas with icon zoom buttons: nothing to read.
    var hws = p.querySelectorAll(".hw");
    for (i = 0; i < hws.length; i++) {
      var hw = hws[i]; if (!visible(hw)) continue;
      if (hasClass(hw, "hw-map")) { own(hw, []); continue; }
      var head = one(hw, ".hw-head"), parts = [], stats = hw.querySelectorAll(".hw-stat");
      // The stat labels are "GS kts" / "ALT ft" / "HDG" / "FUEL kg", uppercased by CSS: spoken as words.
      if (stats.length) for (q = 0; q < stats.length; q++) {
        var lblEl = stats[q].querySelector(".hw-stat-lbl"), words = clean(lblEl ? lblEl.textContent : "").split(" ");
        var name = STAT_NAMES[String(words[0]).toUpperCase()] || words[0];
        parts.push(name + " " + one(stats[q], ".hw-stat-val") + (words.length > 1 ? " " + words.slice(1).join(" ").toLowerCase() : ""));
      }
      else {
        var kids = hw.children;
        for (q = 0; q < kids.length; q++) if (!hasClass(kids[q], "hw-head") && visible(kids[q])) { var kt = textOf(kids[q]); if (kt) parts.push(kt); }
      }
      if (hw.id === "hw-route") {
        var dep = one(hw, "#departure"), arr = one(hw, "#arrival"), rem = one(hw, "#home-tl-remaining");
        parts = [dep + " to " + arr]; if (rem) parts.push(rem);
      }
      own(hw, [textItem((head ? cap(head) + ": " : "") + parts.join(", "), "hw:" + (hw.id || head))]);
    }
    // Home cover alerts: the alert, then its icon-only Remove cover / Dismiss buttons.
    var alerts = p.querySelectorAll(".cover-alert");
    for (i = 0; i < alerts.length; i++) {
      var al = alerts[i]; if (!visible(al)) continue;
      var lab = one(al, ".cover-alert-label"), what = lab.replace(/\s+installed$/i, "");
      var ar = [textItem(lab)];
      var rm = al.querySelector(".cover-alert-btn-remove"), ds = al.querySelector(".cover-alert-btn-dismiss");
      if (rm && visible(rm)) ar.push(btnItem(rm, "Remove " + what));
      if (ds && visible(ds)) ar.push(btnItem(ds, "Dismiss " + what + " alert"));
      own(al, ar);
    }
    // Services > Access panels (placed over the aircraft picture): the door's switch, checked = open.
    var aps = p.querySelectorAll(".access-panel");
    for (i = 0; i < aps.length; i++) {
      var ap = aps[i]; if (!visible(ap)) continue;
      var at = one(ap, ".access-panel-title"), acb = ap.querySelector("input[type=checkbox]"), abtn = ap.querySelector(".access-panel-button");
      var apr = [];
      if (acb) apr.push(cbItem(acb, at + " open"));
      if (abtn && visible(abtn)) apr.push(btnItem(abtn, at + ": go to " + txt(abtn)));
      own(ap, apr);
    }
    // Services > O2 / N2 gauges.
    var gs = p.querySelectorAll(".gas-gauge-card");
    for (i = 0; i < gs.length; i++) {
      var g = gs[i]; if (!visible(g)) continue;
      var gl = one(g, ".gas-gauge-label"), val = g.querySelector("[id$='-value-svg']");
      // The gauge draws a bare number: the vendor's EFB.js (1.0.7, read 2026-12-18) divides the tank's pascals by 6895,
      // so its figure is PSI, a unit the page never writes.
      var gr = [textItem(cap(gl) + ": " + (val ? clean(val.textContent) + " PSI" : "no reading"), "gas:" + gl)];
      var fb = g.querySelectorAll("button");
      for (q = 0; q < fb.length; q++) if (visible(fb[q])) gr.push(btnItem(fb[q], buttonLabel(fb[q])));
      own(g, gr);
    }
    // Services > Payload (measured 2026-09-15): the FUEL QTY panel's two tank figures carry no text
    // label, only ids; a payload station (Cargo Bay) is label + unit + a value button that opens a
    // keypad; the SimBrief import chips sit either side of a bare "+".
    // The three figures open the keypad when tapped (setupFuelQtyPanel: total, left, right), so each
    // is a text box: "Fuel quantity total (LBS)".
    var fq = p.querySelector(".fuel-qty-panel");
    if (fq && visible(fq)) {
      var unit = one(fq, "#fuel-qty-unit-label"), fr = [];
      var figs = [fq.querySelector("#fuel-qty-total"), fq.querySelector("#fuel-qty-left"), fq.querySelector("#fuel-qty-right")];
      for (q = 0; q < figs.length; q++) {
        if (!figs[q]) continue;
        var fw = String(figs[q].id).split("-"), fv = txt(figs[q]);
        var ff = keypadField(figs[q], "Fuel quantity " + fw[fw.length - 1] + (unit ? " (" + unit + ")" : ""), /^[\s—-]*$/.test(fv) ? "" : fv);
        for (var fx = 0; fx < ff.length; fx++) fr.push(ff[fx]);
      }
      own(fq, fr);
    }
    // Payload > the cabin seats: a switch per seat (.cabin-switch, named by data-title) that puts a
    // person's weight on that station or takes it off; "active" while occupied.
    // The count leads the seats ("Passengers: 3 of 10"), so nobody walks every seat to learn it: every cabin seat
    // but the two flight-deck ones (the vendor's "Pilot" and "Copilot"; Crew and Extra carry passengers, user
    // 2026-12-09), occupied while "active". The count and every seat are ONE block, in the vendor's order (Pilot,
    // Copilot, the passenger rows, Crew, Extra), placed where the first seat is: read one by one, the seats sorted by
    // their spots on the cabin picture and the count landed among them (live 2026-12-09).
    var seats = p.querySelectorAll(".cabin-switch[data-title]"), paxSeats = 0, paxIn = 0, seatItems = [], firstSeat = null;
    for (i = 0; i < seats.length; i++) {
      var seat = seats[i]; if (!visible(seat)) continue;
      if (!/pilot$/i.test(seat.getAttribute("data-title") || "")) { paxSeats++; if (hasClass(seat, "active")) paxIn++; }
      seatItems.push({ kind: "checkbox", controlType: "checkbox", text: seat.getAttribute("data-title") + " occupied", value: hasClass(seat, "active") ? "true" : "false", idx: reg(seat, "tick:active") });
      if (firstSeat) own(seat, []); else firstSeat = seat;
    }
    if (firstSeat) own(firstSeat, (paxSeats > 0 ? [textItem("Passengers: " + paxIn + " of " + paxSeats, "pax:count")] : []).concat(seatItems));
    var stations = p.querySelectorAll("[class*='payload-station-']");
    for (i = 0; i < stations.length; i++) {
      var st = stations[i]; if (!visible(st) || !/(^|\s)payload-station-\d+(\s|$)/.test(String(st.className))) continue;
      var sb = st.querySelector("button");
      var sl = one(st, ".payload-station-label"), su = one(st, ".payload-unit-display");
      own(st, sb && valueSpan(sb) ? fieldItems(sb, sl + (su ? " (" + su + ")" : ""))
        : sb ? [btnItem(sb, sl + ": " + txt(sb) + (su ? " " + su : ""), "mouse", "station:" + sl)]
        : [textItem(sl + ": " + textOf(st), "station:" + sl)]);
    }
    var imp = p.querySelector(".simbrief-import-compound");
    if (imp && visible(imp)) {
      var ir = [], chips = imp.querySelectorAll("button");
      for (q = 0; q < chips.length; q++) if (visible(chips[q])) ir.push(btnItem(chips[q], "SimBrief Import: " + txt(chips[q])));
      own(imp, ir);
    }
    // Any table (the Payload WEIGHT & BALANCE table): one line per table row, cells joined, so a
    // cell drawn taller than its neighbours ("Gross Weight" over "31582 lbs") stays with its row.
    var tables = p.querySelectorAll("table");
    for (i = 0; i < tables.length; i++) {
      var tb = tables[i]; if (!visible(tb) || tb.__msfsbaOwned === scrapeId) continue;
      var tr = [], trs = tb.querySelectorAll("tr");
      for (q = 0; q < trs.length; q++) {
        if (!visible(trs[q])) continue;
        if (Array.prototype.some.call(trs[q].querySelectorAll("*"), function (x) { return x.__msfsbaOwned === scrapeId; })) continue;   // a row holding a block another reader owns (the SimBrief import chips)
        var cells = [], tds = trs[q].children;
        for (var z = 0; z < tds.length; z++) { var cellText = textOf(tds[z]); if (cellText) cells.push(cellText); }
        if (cells.length) tr.push(textItem(cells.join(" | "), "row:" + cells[0]));
      }
      own(tb, tr);
    }
    // Services > Electrical: each battery is a title, a "24V / LEFT BATTERY" drawing, a "+" terminal
    // (data-lvar L:BAT_DISC_*; pointer-events:none while ground operations are not allowed), the
    // status and voltage. The terminal button says what it will do, and its new words are spoken
    // after a press (announceChange): no other line says the terminal moved.
    var bats = p.querySelectorAll(".battery-system");
    for (i = 0; i < bats.length; i++) {
      var bt = bats[i]; if (!visible(bt)) continue;
      var bn = cap(one(bt, ".battery-title")), status = one(bt, ".connection-status"), volts = one(bt, ".voltage-display"), rating = one(bt, ".battery-labels");
      var br = [textItem(bn + ": " + [rating, status.toLowerCase(), volts].filter(function (x) { return !!x; }).join(", "), "bat:" + bn)];
      var term = bt.querySelector(".terminal");
      if (term) {
        var ti = btnItem(term, bn + ": " + (/disconnect/i.test(status) ? "connect" : "disconnect") + " the terminal", "mouse", "term:" + bn, true);
        var pe = ""; try { pe = window.getComputedStyle(term).pointerEvents; } catch (x) { }
        if (pe === "none") ti.disabled = true;
        br.push(ti);
      }
      own(bt, br);
    }
    // Preformatted text (the Flight page OFP): one preformatted element, rules of dashes dropped.
    var pres = p.querySelectorAll("pre");
    for (i = 0; i < pres.length; i++) {
      var pre = pres[i]; if (!visible(pre)) continue;
      var lines = String(pre.textContent || "").split(/\r?\n/), pr = [];
      for (q = 0; q < lines.length; q++) { var ln = String(lines[q]).replace(/\s+$/, ""); if (clean(ln) && !/^[-=_\s]+$/.test(ln)) pr.push(ln); }
      own(pre, pr.length ? [{ kind: "text", controlType: "pre", text: pr.join("\n"), key: "pre:" + (pre.id || i) }] : []);
    }
    return blocks;
  }
  function hasOwnText(e) {
    for (var c = e.firstChild; c; c = c.nextSibling) if (c.nodeType === 3 && clean(c.nodeValue)) return true;
    return false;
  }
  function isInline(e) { try { return window.getComputedStyle(e).display === "inline"; } catch (x) { return false; } }
  // The element to read whole when `pe` is part of running prose: a block that has text of its own
  // AND inline element children. Null for ordinary single-element text.
  function paragraphOf(pe) {
    var block = pe;
    if (isInline(pe) && pe.parentNode && pe.parentNode.nodeType === 1 && hasOwnText(pe.parentNode)) block = pe.parentNode;
    if (!hasOwnText(block) || isButton(block)) return null;
    for (var c = block.firstElementChild; c; c = c.nextElementSibling) if (isInline(c) && clean(c.textContent)) return block;
    return null;
  }
  function owned(e) { var p = e; while (p && p !== document) { if (p.__msfsbaOwned === scrapeId) return true; p = p.parentNode; } return false; }
  // A loose input's name: its <label>, else the text just before it in its parent.
  function inputLabel(e) {
    var l = inside(e, "label"); if (l) { var lt = textOf(l); if (lt) return lt; }
    if (e.id) { var f = document.querySelector("label[for='" + e.id + "']"); if (f && txt(f)) return txt(f); }
    var ph = clean(e.getAttribute("placeholder") || e.getAttribute("aria-label") || "");
    if (ph) return ph;
    var par = e.parentNode; return par && par.nodeType === 1 ? textOf(par).slice(0, 60) : "";
  }
  function isNav(e) { return inside(e, ".sub-nav-item") || inside(e, "#menu-bar") || inside(e, ".sub-nav"); }

  function pageItems(p, out) {
    var items = [];   // { key, x, y, it, p(parent for same-line joins) } or { key, x, y, block }
    var blocks = blocksOf(p);
    // Home's cover alerts live in their own absolutely placed column; listed together right after
    // the clock and date, since each is something to clear before flight.
    var hh = document.getElementById("home-header"), alertY = hh ? Math.round(hh.getBoundingClientRect().bottom) + 1 : 0;
    for (var b = 0; b < blocks.length; b++) {
      var br = blocks[b].el.getBoundingClientRect();
      var isAlert = hasClass(blocks[b].el, "cover-alert");
      items.push({ key: isAlert ? [] : colKey(blocks[b].el, p), x: isAlert ? 0 : Math.round(br.left), y: isAlert ? alertY : Math.round(br.top), block: blocks[b] });
    }
    // Everything else: buttons, check boxes and text boxes as controls, text in reading order.
    var els = p.querySelectorAll("*");
    for (var i = 0; i < els.length; i++) {
      var e = els[i];
      if (!isButton(e) && !(e.tagName === "INPUT")) continue;
      if (!visible(e) || owned(e) || isNav(e)) continue;
      var r = e.getBoundingClientRect();
      if (e.tagName === "INPUT") {
        if (insideButton(e)) continue;
        var nm = inputLabel(e);
        var ii = e.type === "checkbox" ? cbItem(e, nm || "Switch")
          : { kind: "input", controlType: "text", text: nm || "Text box", value: e.value || "", clickable: true, commit: "enter", disabled: isDisabled(e), idx: reg(e, "text") };
        items.push({ key: colKey(e, p), x: Math.round(r.left), y: Math.round(r.top + r.height / 2), it: ii });
        continue;
      }
      if (Array.prototype.some.call(e.querySelectorAll("*"), isButton)) continue;   // keep the innermost button
      if (valueSpan(e)) {
        var vf = fieldItems(e, "");
        for (var v = 0; v < vf.length; v++) items.push({ key: colKey(e, p), x: Math.round(r.left), y: Math.round(r.top + r.height / 2), it: vf[v] });
        continue;
      }
      var bt = buttonLabel(e); if (!bt) continue;
      items.push({ key: colKey(e, p), x: Math.round(r.left), y: Math.round(r.top + r.height / 2), it: btnItem(e, bt + selectedSuffix(e)) });
    }
    var w = document.createTreeWalker(p, NodeFilter.SHOW_TEXT, null, false), n;
    while ((n = w.nextNode())) {
      var raw = clean(n.nodeValue); if (!raw) continue;
      var pe = n.parentNode; if (!pe || pe.nodeType !== 1) continue;
      if (pe.tagName === "SCRIPT" || pe.tagName === "STYLE") continue;
      var prev = items.length ? items[items.length - 1] : null;
      if (prev && prev.p === pe && n.previousSibling && n.previousSibling.nodeType === 3) { prev.it.text = clean(prev.it.text + n.nodeValue); continue; }
      if (!visible(pe) || owned(pe) || insideButton(pe) || isNav(pe)) continue;
      if (inside(pe, "label") && pe.parentNode && inside(pe, "label").querySelector("input")) continue;   // a loose input's own label
      // A paragraph that wraps over several lines with an inline highlight inside ("consists of a
      // <span>2 GAL potable water tank</span>, pump …" on Vanity Service) is read WHOLE, in markup
      // order: split into text nodes, the highlight sorted onto its own line and left a hole.
      // A section or panel title (a class ending "-title": "Installed Equipment", "WEIGHT & BALANCE",
      // the Electrical generators, the Hydraulics tanks) is a heading; titles a block reader owns were
      // skipped above. The page's own title (.switch-label: "Ground Access Page") repeats the tab's
      // heading above.
      var sect = null;
      for (var sq = pe; sq && sq !== p && !sect; sq = sq.parentNode) if (sq.nodeType === 1 && /(^|\s)[a-z0-9-]+-title(\s|$)/i.test(String(sq.className))) sect = sq;
      if (sect) {
        sect.__msfsbaOwned = scrapeId;
        var sr = sect.getBoundingClientRect();
        items.push({ key: colKey(sect, p), x: Math.round(sr.left), y: Math.round(sr.top + sr.height / 2), it: headItem(textOf(sect), 3) });
        continue;
      }
      if (inside(pe, ".switch-label")) continue;
      var para = paragraphOf(pe);
      if (para) {
        para.__msfsbaOwned = scrapeId;
        var pr = para.getBoundingClientRect();
        items.push({ key: colKey(para, p), x: Math.round(pr.left), y: Math.round(pr.top + 8), it: textItem(textOf(para).replace(/ ([,.;:])/g, "$1")) });
        continue;
      }
      var tr = pe.getBoundingClientRect();
      items.push({ key: colKey(pe, p), x: Math.round(tr.left), y: Math.round(tr.top + tr.height / 2), it: textItem(raw), p: pe });
    }
    for (var o = 0; o < items.length; o++) items[o].o = o;   // Chromium 49's sort is not stable: document order breaks ties
    items.sort(function (a, c) { return cmpKey(a.key, c.key) || (Math.round(a.y / 16) - Math.round(c.y / 16)) || (a.x - c.x) || (a.o - c.o); });

    // Text on one screen line in one column joins into one line ("Gross Weight | 31582 lbs").
    var cur = null, cy = -999, curKey = null, curP = null;
    function flush() { if (cur !== null) { out.push(cur); cur = null; } }
    for (var j = 0; j < items.length; j++) {
      var it = items[j];
      if (it.block) { flush(); for (var k = 0; k < it.block.items.length; k++) out.push(it.block.items[k]); continue; }
      var plain = it.it.kind === "text" && !it.it.key;
      if (cur === null || !plain || !(cur.kind === "text" && !cur.key) || !sameKey(it.key, curKey) || Math.abs(it.y - cy) > 16) {
        flush(); cur = it.it; cy = it.y; curKey = it.key; curP = it.p;
      } else { cur.text += (it.p && it.p === curP ? " " : " | ") + it.it.text; curP = it.p; }
    }
    flush();
  }

  A.scrape = function () {
    try {
      scrapeId++;
      A._map = {};
      var out = [], pageLabel;
      var ov = overlay();
      if (ov) {
        pageLabel = "Popup: " + popupHeader(ov);
        popupItems(ov, out);
      } else {
        var p = page(), pn = pageName(), tab = tabName(p);
        pageLabel = pn + (tab ? ", " + tab : "");
        navItems(p, out, pn);
        out.push(headItem(tab || pn || "Page", 2, "content"));
        if (isChecklists(p)) checklistItems(out); else pageItems(p, out);
      }
      typedFailAlert(out);
      for (var i = 0; i < out.length; i++) if (!out[i].idx) out[i].idx = 0;
      var json = JSON.stringify({ ok: true, page: pageLabel, elements: out });
      // Nothing changed: say so, but send everything every FULL_EVERY reads all the same.
      if (json === A._lastJson && ++A._unchangedRun < FULL_EVERY) return '{"ok":true,"unchanged":true}';
      A._lastJson = json; A._unchangedRun = 0;
      return json;
    } catch (e) { return JSON.stringify({ ok: false, error: String(e), elements: [] }); }
  };

  function live(m) { return !!m && !!m.el && document.body.contains(m.el); }
  // "ok", "none" (the control has gone since the read) or "disabled" (greyed out: never pressed).
  A.clickElement = function (idx) {
    var m = A._map[idx]; if (!live(m)) return "none";
    if (isDisabled(m.el)) return "disabled";
    if (m.how === "mouse" && hasClass(m.el, "terminal")) {
      var pe = ""; try { pe = window.getComputedStyle(m.el).pointerEvents; } catch (x) { }
      if (pe === "none") return "disabled";
    }
    if (m.how === "click" || m.how === "check") { try { m.el.click(); } catch (x) { clickEl(m.el); } return "ok"; }
    clickEl(m.el); return "ok";
  };
  A.setValue = function (idx, value) {
    if (idx === SECTION_IDX) {
      var secs = navSections();
      for (var i = 0; i < secs.length; i++) if (secs[i].label === value) { pickSection(secs[i]); return "ok"; }
      return "none";
    }
    if (idx === COLOUR_IDX) {
      var all = navSections(), cur = currentSection(all);
      if (cur >= 0 && all[cur].colour === value) return "ok";
      for (var k = 0; k < all.length; k++) if (all[k].colour === value) { pickSection(all[k]); return "ok"; }
      return "none";
    }
    if (idx === ENTRY_IDX) return A.typeEntry(value);
    var m = A._map[idx]; if (!live(m)) return "none";
    if (m.how === "radio") {
      // The choice by its label, among the group's buttons as they are now.
      var cs = m.el.querySelectorAll(".settings-selector-btn"), want = String(value).toLowerCase();
      for (var c = 0; c < cs.length; c++) {
        if (!visible(cs[c]) || txt(cs[c]).toLowerCase() !== want) continue;
        if (isDisabled(cs[c])) return "disabled";
        try { cs[c].click(); } catch (x) { clickEl(cs[c]); }
        return "ok";
      }
      return "none";
    }
    if (isDisabled(m.el)) return "disabled";
    if (m.how === "keypad") return A.typeInto(m.el, value);
    if (m.how.indexOf("tick:") === 0) {
      // A checklist step, a memory run or a cabin seat: the EFB toggles it on click.
      if (hasClass(m.el, m.how.slice(5)) !== (String(value) === "true")) { try { m.el.click(); } catch (x) { clickEl(m.el); } }
      return "ok";
    }
    if (m.how === "slider") return A.slide(m.el, parseFloat(value));
    if (m.how === "check") {
      var want = String(value) === "true";
      if (m.el.checked !== want) { try { m.el.click(); } catch (x) { clickEl(m.el); } }
      return "ok";
    }
    if (m.how === "text") {
      m.el.value = String(value);
      var ev = document.createEvent("HTMLEvents"); ev.initEvent("input", true, true); m.el.dispatchEvent(ev);
      var ch = document.createEvent("HTMLEvents"); ch.initEvent("change", true, true); m.el.dispatchEvent(ch);
      return "ok";
    }
    return "none";
  };
  // A settings slider, as a sighted pilot drags it: press on the track, move until the percentage the
  // EFB shows is the one asked for, release (the EFB writes its L:var on the release). The point is
  // found from the EFB's own read-out, a few corrections at most, so its thumb size and padding never
  // need to be known here.
  A.slide = function (track, pct) {
    if (isNaN(pct)) return "none";
    pct = Math.max(0, Math.min(100, Math.round(pct)));
    var row = inside(track, ".settings-slider-container"), sv = row ? row.querySelector(".settings-slider-value") : null;
    var r = track.getBoundingClientRect(), y = r.top + r.height / 2, x = r.left + r.width * pct / 100;
    function ev(target, type, cx) { var m = document.createEvent("MouseEvents"); m.initMouseEvent(type, true, true, window, 1, cx, y, cx, y, false, false, false, false, 0, null); target.dispatchEvent(m); }
    ev(track, "mousedown", x);
    for (var i = 0; i < 6 && sv; i++) {
      var got = parseInt(sv.textContent, 10); if (isNaN(got) || got === pct) break;
      x += (pct - got) * r.width / 100 * 0.9;
      ev(document, "mousemove", x);
    }
    ev(document, "mouseup", x);
    return "ok";
  };
  window.__MSFSBA_C680_EFB = A;
  return "MSFSBA_C680_EFB_INSTALLED";
})();
