// coherent-gtc-agent.js — MSFSBA in-page agent for a Working Title G3000 GTC (touchscreen
// controller) view on the Skyward Citation Sovereign+. Installed by CoherentDisplayClient
// through Runtime.evaluate (NO injection, no Community package) and polled through the shared
// __MSFSBA_DISP.scrape() contract.
//
// Measured 2026-09-09/10 on the live aircraft: buttons are .touch-button / .bg-img-touch-button,
// disabled ones carry touch-button-disabled, hidden ones touch-button-hidden or a zero-size
// rect; the page title is the visible .gtc-view-title-inner-text; a click is a
// mousedown / mouseup / click triple at the button's centre (navigation, the keyboard, the
// keypad and the transponder all answer); knobs are the WT H: events
// AS3000_TSC_Vertical_<n>_<Name> (the four Sovereign GTCs are all VERTICAL units).
// ES5 ONLY (Chromium 49). Returns "MSFSBA_DISP_INSTALLED".
(function () {
  "use strict";
  var A = {}; A.VERSION = 1; A._buttons = [];
  // U+0338 is the Garmin font's slashed zero ("EME0̸1", "L60̸3"): a screen reader speaks the
  // combining overlay, so it is dropped (measured 2026-09-15 on the Active Flight Plan page).
  // U+00D0 "Ð" is Garmin's direct-to glyph ("VNAV Ð" is Vertical Direct To). An empty entry field
  // is a run of underscores ("_____ LB", "_.__°", "__:__ UTC") that a screen reader reads as
  // "underline underline …", so it reads "blank". The Weight and Fuel worksheet puts its
  // operators in cells of their own ("@ | = | 0 | LB", "– | _____ | LB"), so a lone operator reads
  // as a word (measured 2026-09-15).
  var OPERATORS = { "+": "plus", "-": "minus", "–": "minus", "−": "minus", "=": "equals", "@": "at" };
  function clean(s) {
    var t = String(s || "").replace(/̸/g, "").replace(/Ð/g, "Direct To")
      .replace(/_+(?:[.:]_+)*/g, " blank ").replace(/[–—-]{2,}(?:[.:][–—-]{2,})+/g, " blank ")   // "––:––", PFD Settings' Time Offset with none set (2026-12-14)
      .replace(/[–—-]{3,}/g, " blank ")   // "–––" is a field with no data (Airport Information Time / Fuel)
      .replace(/ @ /g, " at ").replace(/\s+/g, " ").trim();
    return OPERATORS.hasOwnProperty(t) ? OPERATORS[t] : t;
  }
  function txt(e) { return clean(e.innerText || e.textContent || ""); }
  // A zero-size rect OR visibility:hidden (the frequency buttons' digit-entry slots keep their
  // size while hidden) means the pilot cannot see it.
  function visible(e) {
    var r = e.getBoundingClientRect(); if (!(r.width > 0 && r.height > 0)) return false;
    try { return window.getComputedStyle(e).visibility !== "hidden"; } catch (x) { return true; }
  }
  function hasClass(e, c) { return (" " + String(e.className) + " ").indexOf(" " + c + " ") >= 0; }
  // A .gtc-view the pilot cannot see or touch, though it is still display:block with a real rect
  // (measured 2026-09-15): the page a press slides away keeps gtc-page-close-*-animation and sits
  // off-screen at x=-480 for ~1 s before it gains "hidden"; a page under a full popup (the Timer
  // page under its Enter Time keypad) gains "occlude-hidden" and fades to opacity 0. Reading either
  // is what left the previous page's buttons in the list after a press.
  function deadView(v) {
    var c = " " + String(v.className) + " ";
    return c.indexOf(" hidden ") >= 0 || c.indexOf(" occlude-hidden ") >= 0 || /-close-[a-z-]*animation/.test(c);
  }
  // The topmost open popup, or null. Only it can be touched: a popup does not always mark the page
  // under it (Audio & Radios slides down over PFD Home in the OVERLAY stack with
  // gtc-popup-no-background-occlusion, and Home keeps no occlude-hidden — measured 2026-09-15), and
  // a press outside an open popup closes it rather than reaching the page. Overlay-stack popups
  // sit above main-stack ones; within a stack the one opened last (last in the DOM) is on top.
  // Computed once per scrape (A._top), since every visibility test consults it.
  function findTopPopup() {
    var ps = document.querySelectorAll(".gtc-popup-wrapper"), top = null, topOverlay = false, topCovered = false;
    for (var i = 0; i < ps.length; i++) {
      if (deadView(ps[i]) || !visible(ps[i])) continue;
      var overlay = !!ancestorWith(ps[i], "gtc-overlay-view-stack");
      // A popup under another of its own stack carries occlude-darken. DOM order alone is not enough: Charts Options'
      // choice lists (Preferred Source, Light Mode) reuse a dialog that stands BEFORE it in the page (2026-12-29).
      var covered = hasClass(ps[i], "occlude-darken");
      if (!top || (overlay && !topOverlay) || (overlay === topOverlay && (topCovered || !covered))) { top = ps[i]; topOverlay = overlay; topCovered = covered; }
    }
    return top;
  }
  // The nearest enclosing .gtc-view decides; an element outside every view (the radio bar, the
  // bottom bar, the title bar) is live.
  function inDeadView(e) {
    var p = e;
    while (p && p !== document) {
      if (hasClass(p, "gtc-view")) return deadView(p) || (A._top !== null && A._top !== undefined && p !== A._top);
      p = p.parentNode;
    }
    return false;
  }
  function inPopup(e) {
    var p = e;
    while (p && p !== document) { if (hasClass(p, "gtc-popup-wrapper")) return true; p = p.parentNode; }
    return false;
  }
  // Tabs (Audio & Radios Pilot / Copilot / Pass, the PERF and setup pages) are not touch buttons:
  // .gtc-tab with .gtc-tab-label, gtc-tab-selected, gtc-tab-disabled (measured 2026-09-15).
  var BUTTONS = ".touch-button, .bg-img-touch-button, .gtc-tab";
  function isButton(e) { return hasClass(e, "touch-button") || hasClass(e, "bg-img-touch-button") || hasClass(e, "gtc-tab"); }
  function isDisabled(e) { return hasClass(e, "touch-button-disabled") || hasClass(e, "gtc-tab-disabled"); }
  function isHidden(e) { return hasClass(e, "touch-button-hidden") || !visible(e) || inDeadView(e); }
  // Inside a button the list names. A "button" that holds buttons is a group, not a button (the list keeps the
  // innermost): Temperature's Cockpit and Cabin zones are touch-buttons holding their − and + and, outside those, the
  // zone name and its Selected / Current / Supply readouts, which were dropped as button text (measured 2026-12-14).
  function insideButton(e) {
    var p = e.parentNode;
    while (p && p !== document) { if (isButton(p) && !p.querySelector(BUTTONS)) return true; p = p.parentNode; }
    return false;
  }
  function inChrome(e) {
    var p = e.parentNode;
    while (p && p !== document) {
      if (hasClass(p, "gtc-view-title") || hasClass(p, "label-bar") || hasClass(p, "gtc-nav-com-top-bar") || hasClass(p, "button-bar")) return true;
      p = p.parentNode;
    }
    return false;
  }
  function gtcIndex() { var m = /WTG3000_GTC_(\d)/.exec(document.title || ""); return m ? m[1] : "1"; }
  function main() { return document.querySelector(".gtc-main-content") || document.body; }

  // The title bar keeps one slot per open view (title-1, title-2 …) and its container names
  // the slot in front with show-title-N; only that slot is the current page.
  // A slide-out popup (the VNAV Constraint menu) leaves the title bar on the page underneath and
  // carries its own .gtc-panel-title (measured 2026-09-15), so the topmost live popup's panel title
  // wins; a full popup such as the Enter Time keypad does move the title bar.
  // Only a SLIDE-OUT carries its title that way: a full popup's .gtc-panel-title can be a group
  // heading inside it (the leg altitude keypad's "Mode" over Flight Level / MSL / AGL, while the
  // bar said "Enter Altitude"; measured 2026-12-03).
  function livePopupTitle() {
    var top = findTopPopup(); if (!top || !/-slideout-/.test(String(top.className))) return "";
    var h = top.querySelector(".gtc-panel-title");
    return h ? txt(h) : "";
  }
  // A popup that sets no title leaves the bar on an EMPTY slot (`empty-title`), and the fallback
  // below then read the page underneath: the Airport / Waypoint Identifier Lookup keyboard names
  // itself only in its own `.wpt-dialog-input-label` (measured 2026-12-03, MSFS 2020, WT G3000
  // 1.2.3), and was read as "Active Flight Plan". That label is the prompt only until a key is
  // typed; then it names the match ("Heathrow", or "BRAZIL" for EG001). So the label the popup
  // OPENED with is its title, kept while that popup stays on top, and the live label stays a row.
  function popupHeading() {
    var top = findTopPopup();
    if (!top) { A._headFor = null; return ""; }
    if (A._headFor !== top) {
      var h = top.querySelector(".wpt-dialog-input-label");
      A._headFor = top; A._head = h && visible(h) ? txt(h) : "";
    }
    return A._head;
  }
  A.title = function () {
    var ph = popupHeading();
    var pt = livePopupTitle(); if (pt) return pt;
    var bar = document.querySelector(".gtc-view-title");
    if (bar) {
      if (hasClass(bar, "empty-title") && ph) return ph;
      var m = /show-title-(\d+)/.exec(String(bar.className));
      if (m) { var slot = bar.querySelector(".gtc-view-title-inner-text.title-" + m[1]); if (slot && txt(slot)) return txt(slot); }
    }
    var ts = document.querySelectorAll(".gtc-view-title-inner-text"); var last = "";
    for (var i = 0; i < ts.length; i++) if (visible(ts[i]) && txt(ts[i])) last = txt(ts[i]);
    return last;
  };
  // A button's label with a space between its parts ("COM1 124.850", not "COM1124.850").
  // Walks TEXT NODES, not leaf elements: the VNAV Constraint altitude button renders "4000" as a
  // bare text node beside its <span>FT</span>, and a leaf-element walk kept only "FT".
  // Directly adjacent text nodes of ONE element display run together ("EGNX" "-" "EKCH" is how the
  // ACARS request list renders EGNX-EKCH), so they join with no separator; text split by an
  // element (a <br>, a <span>) or in different elements joins with `sep`.
  function collect(root, keep, sep) {
    var out = [], lastParent = null; var w = document.createTreeWalker(root, NodeFilter.SHOW_TEXT, null, false); var n;
    while ((n = w.nextNode())) {
      var raw = String(n.nodeValue || ""); if (!clean(raw)) continue;
      var p = n.parentNode; if (!keep(p)) continue;
      var prev = n.previousSibling;
      if (p === lastParent && out.length && prev && prev.nodeType === 3) out[out.length - 1] += raw;   // "Wind REQ<br>ALT" keeps its space
      // A line break inside one caption is a space, whatever joins the parts: a list row read
      // "Altitude/Vertical, Speed" for Avionics Settings' "Altitude/Vertical<br>Speed" (measured 2026-12-14).
      else if (p === lastParent && out.length && prev && prev.nodeName === "BR" && prev.previousSibling && prev.previousSibling.nodeType === 3) out[out.length - 1] += " " + raw;
      else out.push(raw);
      lastParent = p;
    }
    var parts = []; for (var i = 0; i < out.length; i++) { var t = clean(out[i]); if (t) parts.push(t); }
    return parts.join(sep);
  }
  function labelOf(e) {
    var t = collect(e, function (p) { return !(p && p !== e && !visible(p)); }, " ");   // hidden digit placeholders inside the frequency buttons are skipped
    return t || txt(e) || pictureName(e);
  }
  // A button that is only a picture is named by the picture's own file name, the one word the page gives it
  // (measured 2026-12-14): the Flight Plan page's Direct To is icon_small_direct_to.png, Temperature's − and + are
  // icon_minus_left / icon_plus_right, Cabin Management's overhead dimmer icon_volume_plus_up / _minus_down, the
  // Recorder's arrows icon_playback_backward / _forward. They were dropped from the list (no text node). The file
  // name's size and kind words are not names; a plus or minus picture is that sign, whatever arrow it also draws.
  var PICTURE_NOISE = /^(icon|img|image|small|sm|large|lg|big|btn|button|buttonbar|png|svg)$/i;
  // The file names' own abbreviations, said in full: the avionics' chart page has icon_cht_ccw_rotate.png and icon_cht_cw_rotate.png (2026-12-26).
  var PICTURE_WORDS = { ccw: "counterclockwise", cw: "clockwise", cht: "chart" };
  function pictureWords(img) {
    var file = String(img.getAttribute("src") || "").split(/[\/\\]/).pop().replace(/\.[a-z0-9]+$/i, "");
    var words = file.split(/[_\-\s.]+/), out = [];
    for (var i = 0; i < words.length; i++) if (words[i] && !PICTURE_NOISE.test(words[i])) {
      var w = words[i].toLowerCase(); out.push(PICTURE_WORDS.hasOwnProperty(w) ? PICTURE_WORDS[w] : w);
    }
    return out;
  }
  function pictureName(e) {
    var imgs = e.querySelectorAll("img");
    for (var i = 0; i < imgs.length; i++) {
      if (!visible(imgs[i])) continue;
      var w = pictureWords(imgs[i]); if (!w.length) continue;
      for (var j = 0; j < w.length; j++) if (w[j] === "plus" || w[j] === "minus") { w = [w[j]]; break; }
      return w.join(" ").replace(/\b\w/g, function (c) { return c.toUpperCase(); });
    }
    return "";
  }
  // Buttons that read the same and differ only in their picture are told apart by it: the chart page's two "Rotate"
  // buttons are ICON_ROTATE_LEFT.png and ICON_ROTATE_RIGHT.png ("Rotate Left", "Rotate Right"). The picture's words
  // that are not in the label already, and only where every one of the twins has some and no two have the same.
  function nameTwins(list) {
    var groups = {};
    for (var i = 0; i < list.length; i++) if (!list[i].leg) (groups["=" + list[i].label] = groups["=" + list[i].label] || []).push(list[i]);
    for (var key in groups) {
      if (!groups.hasOwnProperty(key) || groups[key].length < 2) continue;
      var twins = groups[key], said = [], seen = {}, told = true;
      for (var j = 0; j < twins.length && told; j++) {
        var imgs = twins[j].el.querySelectorAll("img"), words = [], lower = " " + twins[j].label.toLowerCase() + " ";
        for (var k = 0; k < imgs.length && !words.length; k++) {
          if (!visible(imgs[k])) continue;
          words = pictureWords(imgs[k]).filter(function (w) { return lower.indexOf(" " + w + " ") < 0; });
        }
        var t = words.join(" ").replace(/\b\w/g, function (c) { return c.toUpperCase(); });
        if (!t || seen["=" + t]) told = false;
        seen["=" + t] = true; said.push(t);
      }
      if (told) for (var n = 0; n < twins.length; n++) twins[n].label += " " + said[n];
    }
  }
  // A labelled button whose picture is a level (Map Detail's map_declutter_03.png: the only place the page shows the
  // detail level, measured 2026-12-14) says it: the picture's words not already in the label, its number as a number.
  // A picture without a number (a directory button's icon) repeats the label and is not read.
  function pictureLevel(e, label) {
    var imgs = e.querySelectorAll("img");
    for (var i = 0; i < imgs.length; i++) {
      if (!visible(imgs[i])) continue;
      var w = pictureWords(imgs[i]), n = w.length ? w[w.length - 1] : "";
      if (!/^\d+$/.test(n)) continue;
      var lower = " " + label.toLowerCase() + " ", keep = [];
      for (var j = 0; j < w.length - 1; j++) if (lower.indexOf(" " + w[j] + " ") < 0) keep.push(w[j]);
      keep.push(String(parseInt(n, 10)));
      return keep.join(" ");
    }
    return "";
  }

  // What the label alone does not say (measured 2026-09-15 on Audio & Radios):
  // - a toggle button (touch-button-toggle: NAV1, COM1, MIC, Marker, High Sense, OBS …) shows its
  //   state ONLY as the toggle-status-bar-on class on its status bar → ", on" / ", off";
  // - a radio row's frequency button holds .active-freq and .stby-freq → "110.50, standby 113.90";
  // - a radio row's volume is a slider whose .vol-label sits outside every button → spoken on the
  //   row's first button ("NAV1, on, volume 100%") and dropped from the text rows.
  function decorate(e, label) {
    var base = label;
    var level = pictureLevel(e, label); if (level) label += ", " + level;
    var act = e.querySelector(".active-freq"), stby = e.querySelector(".stby-freq");
    if (act && stby) {
      // Whatever else the button says (the ADF button's "Mode ADF", a navaid ident) follows.
      var rest = " " + label + " ";
      rest = rest.replace(" " + txt(act) + " ", " ").replace(" " + txt(stby) + " ", " ");
      label = txt(act) + ", standby " + txt(stby) + (clean(rest) ? ", " + clean(rest) : "");
    }
    // Utilities → Initialization: a task's tick is an image that carries `hidden` until done.
    var tick = e.querySelector(".init-page-task-item-check-icon");
    if (tick) label += hasClass(tick, "hidden") ? ", not completed" : ", completed";
    if (hasClass(e, "gtc-tab")) {
      var tl = e.querySelector(".gtc-tab-label");
      label = (tl ? txt(tl) : label) + " tab" + (hasClass(e, "gtc-tab-selected") ? ", selected" : "");
    }
    // State (measured 2026-09-15, in flight): a toggle's status bar carries toggle-status-bar-on;
    // a CHOICE button (touch-button-set-value: PFD map Off / HSI Map / Inset Map, Traffic Auto /
    // TA Only, Relative / Absolute) carries the same class on the chosen one. A toggle whose text IS
    // a state word is also a choice in practice (Exterior Lights "Navigation: On | Off", "Beacon:
    // Normal | On | Off"; Traffic "On" / "Standby"), so it reads "selected", never "On, on".
    var sbar = e.querySelector(".toggle-status-bar");
    var lit = !!sbar && hasClass(sbar, "toggle-status-bar-on");
    // A state word on a toggle alone (PFD Settings' Meters Overlay "Enable") is a switch, not one of a choice: it
    // read "Enable, selected" and, off, nothing (2026-12-14).
    if (hasClass(e, "touch-button-set-value") || (hasClass(e, "touch-button-toggle") && ((STATE_WORD.test(base) && toggleTwins(e) >= 2) || toggleChoice(e)))) {
      if (lit) label += ", selected";
    } else if (hasClass(e, "touch-button-toggle")) {
      if (sbar) label += lit ? ", on" : ", off";
    }
    // The current choice in a list of choices carries touch-button-highlight (PFD Settings' Wind list: Option 1 of
    // Option 1–3 and Off), and MFD Home's pane selector the half shows carries gtc-button-selected (Map Settings,
    // Traffic Settings, Chart Selection: the label also changes, but which is current only shows as the class).
    // Measured 2026-12-14; neither was said.
    else if (hasClass(e, "touch-button-highlight") || hasClass(e, "gtc-button-selected")) label += ", selected";
    var item = ancestorWith(e, "list-item");
    if (item && liveRowButtons(item)[0] === e) {
      var vol = item.querySelector(".vol-label");
      if (vol && visible(vol) && txt(vol)) label += ", volume " + txt(vol);
    }
    // A list row's own text names what its button acts on: ACARS Flight Plan Request rows are
    // "BVI4MF / EGNX-EKCH / Ready for Import" beside an [Import] or [Request] button, and read as
    // four bare "Request" buttons without it (measured 2026-09-15).
    var rt = item ? rowText(item) : "";
    if (rt) {
      // A later button of the row says whose it is: Nearest VOR's and Nearest Weather's frequency buttons read
      // "BRG 163°, DIS 4.9 NM, 110.60" beside "…, SAF SANTA FE" (2026-12-29).
      var named = liveRowButtons(item), whose = named.length >= 2 && named[0] !== e && !BARE_VALUE.test(labelOf(named[0])) ? labelOf(named[0]) : "";
      return rt + ", " + (whose && base.indexOf(whose) < 0 ? whose + ": " : "") + label;
    }
    // A group title beside the buttons ("XPDR/TCAS Mode", "Altitude Display", "ADS-B" over their
    // choices; the Exterior Lights <label> "Navigation" before On / Off) names them.
    var gl = groupLabel(e);
    if (gl) return gl + ": " + label;
    // A list row of buttons with no text of its own: the first button names the others. A value beside a named
    // setting said nothing by itself ("[60 seconds]", "[0+45]", "[Leg-Leg]", "[FL180]"; measured 2026-12-14), nor
    // did a radio row's MIC and frequency.
    if (item) {
      var rbs = liveRowButtons(item);
      // Not where a directory button (picture and caption, gtc-directory-button) leads or follows: Audio & Radios'
      // last row holds Checklist and Services, which name only themselves.
      if (rbs.length >= 2 && rbs.length <= 4 && rbs[0] !== e && sameLine(rbs[0], e) && !hasClass(e, "gtc-directory-button") && !hasClass(rbs[0], "gtc-directory-button")) {
        var lead = labelOf(rbs[0]);
        // The ADF's frequency button holds its name only in "Mode ADF", so a frequency pair is always named.
        if (lead && (base.indexOf(lead) < 0 || (act && stby && base.indexOf(lead) > 0)) && !BARE_VALUE.test(lead)) return lead + ": " + label;
      }
    }
    // Toggles laid out in pairs, the second of each reading the same (Cabin Briefing: English | Priority, German |
    // Priority …; 2026-12-29): each says the one to its left, whose it is.
    var pair = pairedWith(e, base); if (pair) label = pair + " " + label;
    // Where the button sits on the page: the section heading over it, and on a grid its column (see placeName).
    var place = placeName(e, base);
    if (place) return place + ": " + label;
    // A row of buttons with no text of its own: the first names the rest (Speed Bugs "Vapp" then
    // "117 KT"; map settings "Traffic" then "Settings", "Connext Radar" then "1000 NM"). ONLY for a
    // button that says nothing by itself — a bare value or a generic word: MFD Home lays its
    // directory buttons out four to a row, and "Map Settings: TAWS" is wrong (measured 2026-09-15).
    // Nor for a button that carries its own picture and caption (a directory button): Utilities' "Setup" read
    // "Screen Cleaning: Setup" (measured 2026-12-14).
    var row = item || e.parentNode;
    if (row && row.nodeType === 1 && BARE_VALUE.test(base) && !e.querySelector("img")) {
      var peers = row.querySelectorAll(".touch-button, .bg-img-touch-button");
      if (peers.length >= 2 && peers.length <= 4 && peers[0] !== e && sameLine(peers[0], e)) {
        var firstBase = labelOf(peers[0]);
        // A first button that is itself a bare value names nothing: the keypads lay their digits out
        // three to a row, and "2" read "1: 2" (measured 2026-12-03 on the Airport Identifier Lookup).
        if (firstBase && firstBase !== base && !BARE_VALUE.test(firstBase)) return firstBase + ": " + label;
      }
    }
    return label;
  }
  // A set of toggles that is one choice, told by structure rather than by its words: twin toggles
  // (the same classes) under a group title, exactly one lit. The Timer's "Count: Up | Down" read
  // "Up, on" / "Down, off" (measured 2026-12-03). TAWS Inhibit and GPWS Inhibit are twin toggles
  // too, but independent and untitled, so the title is required.
  function toggleClasses(b) { return String(b.className).replace(/\btouch-button-disabled\b/g, "").replace(/\s+/g, " ").trim(); }
  function toggleChoice(e) {
    var p = e.parentNode; if (!p || p.nodeType !== 1 || hasClass(p, "list-item")) return false;
    var cls = toggleClasses(e), twins = 0, litCount = 0;
    for (var c = p.firstElementChild; c; c = c.nextElementSibling) {
      if (!hasClass(c, "touch-button-toggle") || toggleClasses(c) !== cls) continue;
      twins++;
      var sb = c.querySelector(".toggle-status-bar"); if (sb && hasClass(sb, "toggle-status-bar-on")) litCount++;
    }
    if (twins < 2 || litCount !== 1) return false;
    return !!groupLabel(e);   // marks the title, as decorate's own groupLabel call does next
  }
  // How many toggles share the button's parent (itself included).
  function toggleTwins(e) {
    var p = e.parentNode, n = 0; if (!p || p.nodeType !== 1) return 1;
    for (var c = p.firstElementChild; c; c = c.nextElementSibling) if (hasClass(c, "touch-button-toggle")) n++;
    return n;
  }
  var STATE_WORD = /^(On|Off|Normal|Auto|Standby|Enabled?|Disabled?|Manual|Dim|Bright|Norm)$/i;
  var BARE_VALUE = /^(blank|[-−+]?[\d.,:]+\s*(KT|KTS|NM|FT|M|MIN|SEC|S|LB|LBS|KG|GAL|%|°|FPM|MHZ|KHZ|HPA|IN)?|Settings|Options|Setup|Edit)$/i;
  var UNIT = /^(KT|KTS|NM|FT|M|MIN|SEC|S|LB|LBS|KG|GAL|%|°|°\s?[CF]|FPM|MHZ|KHZ|HPA|IN|L)$/i;
  function sameLine(a, b) { var ra = a.getBoundingClientRect(), rb = b.getBoundingClientRect(); return Math.abs((ra.top + ra.bottom) / 2 - (rb.top + rb.bottom) / 2) < 12; }
  // The title of the button's own group: a <label>, or an element whose class ENDS in "title"
  // (xpdr-tcas-group-title, tfc-settings-group-title), that comes BEFORE the group's first button.
  // Narrow on purpose (measured 2026-09-15): a "-label" class is usually a value caption — Landing
  // Data's "Landing Weight" sits AFTER its buttons and captions a number, and Weight and Fuel's
  // "wf-label-value-row" is a label + value line — and either would have named unrelated buttons.
  // Marked so the text rows do not repeat it.
  function groupLabel(e) {
    var p = e.parentNode; if (!p || p.nodeType !== 1 || hasClass(p, "list-item")) return "";
    var buttons = p.querySelectorAll(".touch-button, .bg-img-touch-button"); if (buttons.length > 8) return "";
    for (var c = p.firstElementChild; c; c = c.nextElementSibling) {
      if (isButton(c) || c.querySelector(".touch-button, .bg-img-touch-button")) return "";   // reached a button first: no title precedes the group
      var cls = String(c.className);
      if (c.tagName !== "LABEL" && !/(^|\s)[\w-]*title(\s|$)/i.test(cls)) continue;
      var t = txt(c); if (!t || !visible(c)) continue;
      c.__msfsbaGroupTitle = A._stamp;
      return t;
    }
    return "";
  }
  // ---- Where a button sits: section headings and grid columns ---------------------------------------------------
  // Pages laid out as tables named nothing on their buttons (measured 2026-12-14): Propulsion lists "[A] [A]
  // [Normal, selected] [On] [Off] [Normal, selected] …" under "FADEC In Control" and "Ignition" with the engines as
  // columns "L | Engine | R"; Temperature's − and + sit under "Cockpit" and "Cabin"; Cabin Management's buttons
  // under "Shades", "Lights", "Cabin Control"; Cabin Pressure's under "Mode" and "Landing Elevation".
  // A heading is text of its own (outside every button and the bars) in an <h1>–<h6> or a <label>, or whose class
  // ends in header, heading or title, or in label when it captions no value. It names the buttons it spans: the
  // nearest such heading above a button whose width covers the button's.
  // A column header is a cell of a header row: an element whose children are two or more short texts with a
  // letter, on one line, with no buttons. It names a button that spans the centre of that cell and of no other.
  // Only a terse button takes its column (a value, a state word, a letter: "A", "Normal"). Never on a keyboard or
  // keypad page, whose keys typing presses by their own labels.
  var HEADING_CLASS = /(^|\s)([\w-]+-)?(header|heading|subheading|title|label)(\s|$)/;
  function ownText(el) { var s = ""; for (var c = el.firstChild; c; c = c.nextSibling) if (c.nodeType === 3) s += c.nodeValue; return clean(s); }
  function placeTexts() {
    if (A._placeFor === A._stamp) return A._place;
    var out = [], all = main().getElementsByTagName("*");
    for (var i = 0; i < all.length; i++) {
      var el = all[i], t = ownText(el); if (!t) continue;
      if (isButton(el) || insideButton(el) || inChrome(el) || inDeadView(el) || !visible(el) || ancestorWith(el, "list-item") || ancestorWith(el, "gtc-panel-title")) continue;
      var r = el.getBoundingClientRect(); if (!(r.width > 0 && r.height > 0)) continue;
      out.push({ el: el, t: textOf(el) || t, r: r });
    }
    A._place = out; A._placeFor = A._stamp; return out;
  }
  function isHeading(el) {
    if (/^H[1-6]$/.test(el.tagName) || el.tagName === "LABEL") return true;
    return HEADING_CLASS.test(String(el.className)) && !valueOf(el);   // a caption with a value is a readout
  }
  function keyboardPage() {
    if (A._kbFor === A._stamp) return A._kb;
    var seen = {}, bs = document.querySelectorAll(BUTTONS);
    for (var i = 0; i < bs.length; i++) if (!isHidden(bs[i])) seen[labelOf(bs[i])] = true;
    A._kb = (seen.A && seen.B && seen.C) || (seen["0"] && seen["1"]); A._kbFor = A._stamp; return A._kb;
  }
  function viewOf(e) { return ancestorWith(e, "gtc-view"); }
  function headingOver(e) {
    var rb = e.getBoundingClientRect(), best = null, ts = placeTexts(), v = viewOf(e);
    for (var i = 0; i < ts.length; i++) {
      var h = ts[i], r = h.r;
      if (!isHeading(h.el) || viewOf(h.el) !== v || r.bottom > rb.top + 2 || r.left > rb.left + 4 || r.right < rb.right - 4) continue;
      // Its own section only: PFD Home's "Scroll CAS" spans Minimums and PFD Settings below its Up / Down too.
      if (!h.el.parentNode || !h.el.parentNode.contains(e)) continue;
      if (!best || r.bottom > best.r.bottom) best = h;
    }
    return best ? best.t : "";
  }
  function headerCells(row) {
    var cells = [];
    for (var c = row.firstElementChild; c; c = c.nextElementSibling) {
      if (!visible(c) || !(c.getBoundingClientRect().width > 0)) continue;
      var t = textOf(c);
      if (!t || t.length > 24 || !/[A-Za-z]/.test(t) || c.querySelector(BUTTONS) || isButton(c)) return null;
      if (cells.length && !sameLine(cells[0].el, c)) return null;
      cells.push({ el: c, t: t, r: c.getBoundingClientRect() });
    }
    return cells.length >= 2 ? cells : null;
  }
  // The one cell whose centre the span [left, right] covers, or null.
  function cellOver(cells, left, right) {
    var hit = null;
    for (var i = 0; i < cells.length; i++) {
      var mid = (cells[i].r.left + cells[i].r.right) / 2;
      if (mid >= left && mid <= right) { if (hit) return null; hit = cells[i]; }
    }
    return hit;
  }
  function columnOver(e) {
    var rb = e.getBoundingClientRect(), ts = placeTexts(), v = viewOf(e), rows = [], best = null;
    for (var i = 0; i < ts.length; i++) { var p = ts[i].el.parentNode; if (p && rows.indexOf(p) < 0) rows.push(p); }
    for (var j = 0; j < rows.length; j++) {
      if (viewOf(rows[j]) !== v) continue;
      var cells = headerCells(rows[j]); if (!cells || cells[0].r.bottom > rb.top + 2) continue;
      var hit = cellOver(cells, rb.left, rb.right);
      if (hit && (!best || hit.r.bottom > best.r.bottom)) best = hit;
    }
    return best ? best.t : "";
  }
  var TERSE = /^\S{1,3}$/;
  // A panel inside another panel names its buttons: Load Frequency holds one .gtc-panel per radio, "COM1" and "COM2"
  // in its .gtc-panel-title over an Active and a Standby button (WT GtcLoadFrequencyDialog). The outer panel's title is
  // the page's.
  function innerPanelTitle(e) {
    var p = ancestorWith(e, "gtc-panel"); if (!p || !ancestorWith(p.parentNode, "gtc-panel")) return "";
    for (var c = p.firstElementChild; c; c = c.nextElementSibling) if (hasClass(c, "gtc-panel-title") && visible(c)) return txt(c);
    return "";
  }
  function pairedWith(e, base) {
    var left = e.previousElementSibling;
    if (!hasClass(e, "touch-button-toggle") || !left || !hasClass(left, "touch-button-toggle") || !sameLine(left, e)) return "";
    var lead = labelOf(left), mine = 0, leads = 0;
    for (var c = e.parentNode.firstElementChild; c; c = c.nextElementSibling) {
      if (!hasClass(c, "touch-button-toggle")) continue;
      var t = labelOf(c); if (t === base) mine++; if (t === lead) leads++;
    }
    return mine >= 2 && leads === 1 ? lead : "";
  }
  // A value button the page gives no caption (WT's `no-label`) is captioned by its panel's title: Direct To Hold's
  // "Inbound" under Direction and "Time" under Leg Length (2026-12-29).
  function uncaptionedTitle(e) {
    var p = hasClass(e, "no-label") ? ancestorWith(e, "gtc-panel") : null;
    for (var c = p && p.firstElementChild; c; c = c.nextElementSibling)
      if (hasClass(c, "gtc-panel-title") && visible(c) && txt(c) !== A.title()) return txt(c);
    return "";
  }
  function placeName(e, base) {
    if (keyboardPage() || ancestorWith(e, "list-item")) return "";
    var panel = innerPanelTitle(e) || uncaptionedTitle(e); if (panel) return panel;
    var parts = [], h = headingOver(e); if (h) parts.push(h);
    if (TERSE.test(base) || BARE_VALUE.test(base) || STATE_WORD.test(base)) { var col = columnOver(e); if (col && col !== h) parts.push(col); }
    return parts.join(", ");
  }
  // The visible text of a list row that sits outside every button (and is not a volume label).
  // A unit in an element of its own stays with its number: Nearest Airport rows are "100 | ° | 33.7 |
  // NM | VFR | 4950 | FT | EGFE Haverfordwest", read "100°, 33.7 NM, VFR, 4950 FT, EGFE Haverfordwest".
  function rowKeep(p) { return !!p && p.nodeType === 1 && visible(p) && !isButton(p) && !insideButton(p) && !hasClass(p, "vol-label"); }
  function rowText(item) {
    var cols = columnsFor(item);
    if (cols) return columnText(item, cols);
    return collect(item, rowKeep, ", ").replace(/, (°)/g, "$1").replace(/, (NM|FT|KT|LB|LBS|GAL|MHZ|MHz|KHZ|kHz|MIN|SEC|%|FPM|M)(?=,|$)/g, " $1");
  }
  // A list under a header row is a table: each row's text is read with its column's header (Nearest Airport,
  // "Airport | BRG | DIS | APPR/RWY" over rows read "182°, 0.6 NM, ILS, 11129 FT, MYNN …"; measured 2026-12-14).
  // The header row is found before the row or before one of its containers, above it on screen.
  function columnsFor(item) {
    var top = item.getBoundingClientRect().top;
    for (var p = item, depth = 0; p && p !== document && depth < 10; p = p.parentNode, depth++) {   // Nearest's header is 7 levels up
      for (var s = p.previousElementSibling; s; s = s.previousElementSibling) {
        if (!visible(s)) continue;
        var cand = [s]; for (var c = s.firstElementChild; c; c = c.nextElementSibling) cand.push(c);
        for (var i = 0; i < cand.length; i++) {
          // Named a header by the page (nearest-page-header): a row of text before a list is not one by its looks alone
          // (Avionics Settings' "Magnetic Variance | 0°E" is a list row above the next).
          if (!/header/i.test(String(cand[i].className))) continue;
          var cells = headerCells(cand[i]);
          if (cells && cells[0].r.bottom <= top + 2) return cells;
        }
      }
    }
    return null;
  }
  function columnText(item, cells) {
    var groups = [], w = document.createTreeWalker(item, NodeFilter.SHOW_TEXT, null, false), n;
    while ((n = w.nextNode())) {
      var t = clean(n.nodeValue), p = n.parentNode; if (!t || !rowKeep(p)) continue;
      var r = p.getBoundingClientRect(), mid = (r.left + r.right) / 2, col = null;
      for (var i = 0; i < cells.length; i++) if (mid >= cells[i].r.left && mid <= cells[i].r.right) { col = cells[i]; break; }
      var g = groups.length ? groups[groups.length - 1] : null;
      if (g && g.col === col) g.parts.push(t); else groups.push({ col: col, parts: [t] });
    }
    var out = [];
    for (var j = 0; j < groups.length; j++) {
      var v = groups[j].parts.join(" ").replace(/ (°)/g, "$1"), h = groups[j].col ? groups[j].col.t : "";
      out.push(h && h !== v ? h + " " + v : v);
    }
    return out.join(", ");
  }
  // A list row's buttons the pilot can see and touch, in order. A row whose only button is hidden is text: PFD
  // Settings' "Time Offset ––:––" keeps a display:none offset button, and the whole row went unread (2026-12-14).
  function liveRowButtons(item) {
    var bs = item.querySelectorAll(".touch-button, .bg-img-touch-button"), out = [];
    for (var i = 0; i < bs.length; i++) if (!isHidden(bs[i]) && !bs[i].querySelector(BUTTONS)) out.push(bs[i]);
    return out;
  }
  // A list row's text is spoken on its buttons (see decorate), so the text rows drop it.
  function ownedByRowButton(e) {
    var item = ancestorWith(e, "list-item");
    return !!(item && liveRowButtons(item).length);
  }

  // Every page carries two persistent bars — the radio bar on top (.gtc-nav-com-top-bar: Audio &
  // Radios, COM1/2 and their standbys, MIC, MON) and the button bar at the bottom (.button-bar:
  // XPDR, squawk, Back, Home, MSG, Full/Half). They are listed AFTER the page's own buttons, each
  // under its own marker row, so the page content comes first (measured 2026-09-10).
  // The bar's Enter (WT's `enter-button`, labelled by the page through enterButtonLabel) belongs to
  // the page that shows it, so it is listed with the page's buttons and Ctrl+R's hidden bars never
  // take it away: a lookup could not be confirmed with the bars hidden (live, 2026-12-03).
  // So is INIT (WT's `init-button`, in Home's slot while the preflight Initialization is not accepted): with the bars
  // hidden an Initialization left open showed nowhere (the user, 2026-12-14). Both are WT's own class names for the
  // page's buttons in the bar, never labels.
  function barOf(e) {
    if (ancestorWith(e, "enter-button") || ancestorWith(e, "init-button")) return "";
    var p = e.parentNode;
    while (p && p !== document) {
      if (hasClass(p, "gtc-nav-com-top-bar")) return "top";
      if (hasClass(p, "button-bar")) return "bottom";
      p = p.parentNode;
    }
    return "";
  }
  function ancestorWith(e, c) {
    var p = e;
    while (p && p !== document) { if (hasClass(p, c)) return p; p = p.parentNode; }
    return null;
  }
  function one(root, sel) { var e = root.querySelector(sel); return e ? txt(e) : ""; }
  // "3000FT" / "FL120FT" / "_____FT" → "3000 feet" / "flight level 120" / "".
  function altText(line) {
    if (!line) return "";
    var inner = line.querySelector(".line-inner"); var t = inner ? txt(inner) : txt(line);
    t = t.replace(/FT$/, "").trim();
    if (!t || /^(FL ?)?blank$/.test(t)) return "";   // "_____" / "FL___" after clean()
    var fl = /^FL(\d+)$/.exec(t); if (fl) return "flight level " + fl[1];
    return t + " feet";
  }
  // One leg row of the Active Flight Plan page as a sentence. Measured 2026-09-15 against the
  // WT G3000 v2 source (FlightPlanLegData / AltitudeConstraintDisplay / SpeedConstraintDisplay):
  // the altitude display's altitude-constraint-display-{at,atorabove,atorbelow,between} is a
  // constraint, -unused with a number is VNAV's predicted altitude (CH645 9821 between the 12000
  // and 5000 constraints), -cyan on a constraint means DESIGNATED (VNAV flies it) and its absence
  // means published but not designated; `edited` differs from the published value and `invalid`
  // is the crossed-out constraint VNAV cannot meet. The FPA box shows the phase word (CLIMB)
  // instead of an angle when it carries show-phase; the speed display's at/above/below and
  // ias/mach classes give the speed constraint. A between constraint's line 2 is the lower bound.
  // part: undefined = the whole leg; "alt" = only its altitude; "spd" = only its FPA / speed.
  function legSummary(item, part) {
    var parts = [];
    var name = one(item, ".leg-name"), sub = one(item, ".leg-sub-label"), sup = one(item, ".leg-super-label");
    parts.push(sub && sub !== name ? name + " " + sub : name);
    if (sup) parts.push(sup);
    if (hasClass(item, "active-leg")) parts.push("active leg");
    var icon = item.querySelector(".leg-icon");
    if (icon && /fly_over/.test(String(icon.getAttribute("src")))) parts.push("fly-over");
    // An airway-exit row writes "MADUX exit Airway Q70" (name included), so it replaces the name.
    var exit = one(item, ".airway-exit-text");
    if (exit) { if (exit.indexOf(name) === 0) parts[0] = exit; else parts.push(/\bexit\b/i.test(exit) ? exit : "exit " + exit); }

    var headN = parts.length;
    var box = item.querySelector(".flight-plan-altitude-box");
    var disp = box && !hasClass(box, "hidden") ? box.querySelector(".altitude-constraint-display") : null;
    if (disp) {
      var l1 = altText(disp.querySelector(".line-1")), l2 = altText(disp.querySelector(".line-2"));
      var a = "";
      if (hasClass(disp, "altitude-constraint-display-at") && l1) a = "at " + l1;
      else if (hasClass(disp, "altitude-constraint-display-atorabove") && l1) a = "at or above " + l1;
      else if (hasClass(disp, "altitude-constraint-display-atorbelow") && l1) a = "at or below " + l1;
      else if (hasClass(disp, "altitude-constraint-display-between") && l1) a = "between " + (l2 || "?") + " and " + l1;
      else if (l1) a = "predicted " + l1;
      if (a) {
        var constraint = a.indexOf("predicted ") !== 0;
        if (constraint && !hasClass(disp, "altitude-constraint-display-cyan")) a += ", not designated";
        if (hasClass(disp, "edited")) a += ", edited";
        if (hasClass(disp, "invalid")) a += ", invalid";
        parts.push(a);
      }
    }

    var altN = parts.length;
    var sbox = item.querySelector(".flight-plan-fpa-speed-box");
    if (sbox && !hasClass(sbox, "touch-button-hidden")) {
      var fpa = sbox.querySelector(".flight-path-angle-display");
      if (fpa) {
        if (hasClass(fpa, "show-phase")) { var ph = one(fpa, ".phase"); if (ph) parts.push(ph.toLowerCase()); }
        else {
          var num = one(fpa, ".numberunit-num").replace(/−/g, "-");
          if (num && num !== "blank") parts.push("angle " + num + " degrees" + (hasClass(fpa, "edited") ? ", edited" : ""));
        }
      }
      var spd = sbox.querySelector(".speed-constraint-display");
      if (spd) {
        var v = hasClass(spd, "mach") ? one(spd, ".mach").replace(/^M\s*/, "Mach ") : one(spd, ".speed-number-unit .numberunit-num");
        if (v && !/blank/.test(v) && !/NaN/.test(v)) {
          if (!hasClass(spd, "mach")) v += " knots";
          var kind = hasClass(spd, "above") ? "at or above " : hasClass(spd, "below") ? "at or below " : "at ";
          parts.push(kind + v + (hasClass(spd, "edited") ? ", edited" : "") + (hasClass(spd, "invalid") ? ", invalid" : ""));
        }
      }
    }
    if (part === "alt") return parts.slice(headN, altN).join(", ");
    if (part === "spd") return parts.slice(altN).join(", ");
    return parts.join(", ");
  }

  // A keyboard's "123..." / "ABC..." layout toggle: `keyboard-mode` on the waypoint lookup keyboard,
  // `mode-button` inside a `.keyboard-dialog` (WT GTC.js, 2020 1.2.3). The pilot types every key,
  // so it is never listed (the user's choice, 2026-12-03).
  function isLayoutToggle(e) { return hasClass(e, "keyboard-mode") || (hasClass(e, "mode-button") && !!ancestorWith(e, "keyboard-dialog")); }
  function liveLayoutToggle() {
    var ts = document.querySelectorAll(".keyboard-mode, .keyboard-dialog .mode-button");
    for (var i = 0; i < ts.length; i++) if (!isHidden(ts[i]) && !isDisabled(ts[i])) return ts[i];
    return null;
  }
  // Order: an open popup's buttons (what the pilot just opened), the page's own, the radio bar, the
  // bottom bar. A flight-plan leg is ONE row, its waypoint button labelled with the whole leg and
  // marked `menu` when it has boxes; its altitude and FPA/speed boxes are kept after every listed
  // button, unlisted, and reached through A.legBoxes / A.legBox (the window's context menu). The
  // user chose one row per leg with a context menu (2026-12-03), after rows under each leg took too
  // much room.
  A.buttons = function () {
    // _stamp marks group titles on page elements; those marks outlive a re-installed agent, so a new
    // install starts at a random value rather than 1 (the EFB agent hid a whole table that way).
    A._top = findTopPopup(); A._stamp = (A._stamp || Math.floor(Math.random() * 1e9) * 1000) + 1;
    var popup = [], main = [], top = [], bottom = [], sub = []; var bs = document.querySelectorAll(BUTTONS);
    for (var i = 0; i < bs.length; i++) {
      var e = bs[i]; if (isHidden(e)) continue;
      if (e.querySelector(BUTTONS)) continue;   // keep the innermost button
      var leg = ancestorWith(e, "flight-plan-leg-list-item");
      if (leg) {
        if (hasClass(e, "flight-plan-leg-button")) {
          var lb = { el: e, label: legSummary(leg), enabled: !isDisabled(e), bar: "", leg: leg };
          (inPopup(e) ? popup : main).push(lb);
        } else if (ancestorWith(e, "flight-plan-altitude-box") || hasClass(e, "flight-plan-fpa-speed-box")) {
          var kind = hasClass(e, "flight-plan-fpa-speed-box") ? "spd" : "alt";
          var said = legSummary(leg, kind);
          sub.push({ el: e, label: (kind === "alt" ? "Altitude: " : "Speed and angle: ") + (said || "none"), enabled: !isDisabled(e), bar: "sub", leg: leg, kind: kind });
        }
        continue;
      }
      if (isLayoutToggle(e)) continue;   // typing never needs it: A.press flips the layout itself
      var base = labelOf(e), t = decorate(e, base); if (!t) continue;
      var b = { el: e, label: t, base: base, enabled: !isDisabled(e), bar: barOf(e) };
      (b.bar === "top" ? top : b.bar === "bottom" ? bottom : inPopup(e) ? popup : main).push(b);
    }
    // A leg with boxes says so (the window shows a context-menu token); altitude sorts first.
    sub.sort(function (x, y) { return x.kind === y.kind ? 0 : x.kind === "alt" ? -1 : 1; });
    nameTwins(popup.concat(main));
    var legs = popup.concat(main);
    for (var j = 0; j < legs.length; j++) if (legs[j].leg) for (var q = 0; q < sub.length; q++) if (sub[q].leg === legs[j].leg) { legs[j].menu = true; break; }
    var out = popup.concat(main, top, bottom, sub);
    for (var k = 0; k < out.length; k++) out[k].i = k;
    A._buttons = out; return out;
  };

  // A caption and its value are sibling elements: VNAV Profile's .label "VS REQ" over .data "____ FPM"
  // (measured 2026-09-15), Takeoff / Landing Data's -vspeed-name "V1" over -vspeed-value "100 KT" and
  // -result-title "Headwind" over -result-value "3 KT", Weight and Fuel's wf-label "Basic Operating
  // Weight" beside wf-unit-value (measured 2026-12-03, MSFS 2020, WT G3000 1.2.3; the WT source names
  // every caption -label, -title or -name and every value -value). Read apart, the captions lined up
  // in one row and the values in the next ("Headwind | R-XWIND", "3 | KT | 1 | KT").
  // Measured 2026-12-14, the Sovereign's own pages and more WT ones name them otherwise, and read apart as well
  // ("BRG | DIS" over "182 ° | 0.6 NM", "Status" over "Ready To Execute", "Hours" over "41"):
  // - a caption may also be a <label> (Temperature's "Selected"), a "subheading" (Propulsion) or end in -header
  //   (Direct To's waypoint-bearing-header);
  // - its value may be an element with no class at all (Airport Information's -field-title "Elev" over a bare div
  //   holding "13 FT", Airport Weather's -row-title rows), or one whose class is the caption's without "-label"
  //   (System Tests' system-test-status-label "Status" beside system-test-status).
  var CAPTION = /(^|\s)(label|subheading|heading|[\w-]+-(label|title|name|header))(\s|$)/;
  var CAPTIONS = "label, [class*='label'], [class*='title'], [class*='name'], [class*='head']";
  var VALUE = /(^|\s)(data|value|[\w-]+-value)(\s|$)/;
  function isCaption(e) { return e.tagName === "LABEL" || CAPTION.test(String(e.className)); }
  function liveText(e) { return !(isButton(e) || insideButton(e) || inDeadView(e) || !visible(e) || inChrome(e) || ancestorWith(e, "gtc-panel-title")); }
  function hasCaptionInside(e) { var cs = e.querySelectorAll(CAPTIONS); for (var i = 0; i < cs.length; i++) if (isCaption(cs[i])) return true; return false; }
  function valueOf(cap) {
    var v = cap.nextElementSibling;
    if (!v || isButton(v) || v.querySelector(BUTTONS) || !visible(v)) return null;
    var vc = String(v.className);
    if (VALUE.test(vc)) return v;
    var stems = String(cap.className).split(/\s+/);
    for (var i = 0; i < stems.length; i++) if (/-label$/.test(stems[i]) && hasClass(v, stems[i].replace(/-label$/, ""))) return v;
    // A bare value, or the one other element with text in the caption's own field (the bearing box beside "BRG";
    // its arrow picture has none).
    var withText = 0;
    for (var c = cap.parentNode && cap.parentNode.firstElementChild; c; c = c.nextElementSibling) if (c !== cap && clean(c.textContent)) withText++;
    var only = withText === 1;
    if ((!vc.replace(/\s+/g, "") || (only && !isCaption(v))) && !hasCaptionInside(v) && textOf(v)) return v;
    return null;
  }
  function textOf(e) { return collect(e, function (p) { return !(p && p !== e && !visible(p)); }, " "); }
  // A row whose text is arithmetic around buttons (Weight and Fuel: "[Passengers 8] @ [WT Each 210 LB]
  // = 1680 LB", "– | _____ | LB" after Fuel Reserves; measured 2026-12-03): the operators alone read
  // "at | equals | 1680 | LB", tied to nothing. The row is read whole, buttons by their labels, in the
  // order the pilot sees it. The row is the smallest element holding the operator and a button, grown
  // while its parent adds no button.
  function buttonCount(e) { var n = 0, bs = e.querySelectorAll(BUTTONS); for (var i = 0; i < bs.length; i++) if (!isHidden(bs[i])) n++; return n; }
  function mathRow(e) {
    var p = e;
    while (p && p !== main() && p !== document && buttonCount(p) === 0) p = p.parentNode;
    if (!p || p === main() || p === document) return null;
    var n = buttonCount(p); if (n > 3) return null;
    while (p.parentNode && p.parentNode !== main() && p.parentNode.nodeType === 1 && buttonCount(p.parentNode) === n) p = p.parentNode;
    return p;
  }
  function mathText(row) {
    var out = [], used = [], w = document.createTreeWalker(row, NodeFilter.SHOW_TEXT, null, false), n;
    while ((n = w.nextNode())) {
      var e = n.parentNode; if (!e || e.nodeType !== 1 || !visible(e) || !clean(n.nodeValue)) continue;
      var b = isButton(e) ? e : null;
      for (var q = e; !b && q && q !== row; q = q.parentNode) if (isButton(q)) b = q;
      if (b) { if (used.indexOf(b) < 0) { used.push(b); out.push(labelOf(b)); } continue; }
      out.push(clean(n.nodeValue));
    }
    // An operator with nothing after it is dropped: the weight a fuel volume converts to is hidden
    // when the fuel unit is already a weight ("Fuel On Board 1320 KG plus", live 2026-12-04).
    while (out.length && isOperatorWord(out[out.length - 1])) out.pop();
    return out.join(" ");
  }
  function isOperatorWord(w) { for (var k in OPERATORS) if (OPERATORS.hasOwnProperty(k) && OPERATORS[k] === w) return true; return false; }
  function visiblePrev(e) { var p = e.previousElementSibling; while (p && !visible(p)) p = p.previousElementSibling; return p; }
  // A page split into a .gtc-panel and the column beside it (Takeoff Data: the airport and runway on
  // the left, the results panel on the right) is read column by column: by screen row alone, "EGLL"
  // shared a row with "V1 | Vr" (measured 2026-12-03). The block is the panel, or the element beside
  // one; text in neither keeps its own place.
  function blockOf(e) {
    for (var p = e; p && p !== main() && p !== document; p = p.parentNode) {
      if (p.nodeType !== 1) continue;
      if (hasClass(p, "gtc-panel")) return p;
      var par = p.parentNode; if (!par || par.nodeType !== 1) continue;
      for (var c = par.firstElementChild; c; c = c.nextElementSibling) if (c !== p && hasClass(c, "gtc-panel")) return p;
    }
    return null;
  }
  function place(it) {
    var b = blockOf(it.p);
    if (!b) { it.bt = it.y; it.bb = it.y; it.bl = it.x; it.blk = null; return; }
    var r = b.getBoundingClientRect(); it.bt = r.top; it.bb = r.bottom; it.bl = r.left; it.blk = b;
  }
  // Two blocks side by side (their heights overlap) read left first; otherwise the higher first.
  function blockOrder(a, b) {
    if (a.blk === b.blk && a.blk) return 0;
    if (!a.blk && !b.blk) return 0;
    var overlap = a.bt < b.bb && b.bt < a.bb;
    if (overlap && a.bl !== b.bl) return a.bl - b.bl;
    return Math.round(a.bt / 14) - Math.round(b.bt / 14);
  }

  // A slider (WT TouchSlider: .touch-slider, its thumb .touch-slider-slider-thumb inside .touch-slider-slider-container)
  // was not read at all: Temperature's Cockpit and Cabin sliders, Cabin Pressure's rate (measured 2026-12-14). It is
  // one row: its name, where its thumb sits as a share of the travel (to-top: 100% at the top; to-right: at the
  // right), and the mark the thumb sits on ("Normal" beside the rate slider). Its name is its own class
  // (cabin-rate-slider: "Cabin Rate"), else the heading over it. A radio row's volume slider is said on the row's
  // first button already ("volume 100%") and is not repeated.
  function sliderText(s) {
    if (!visible(s) || inDeadView(s) || inChrome(s)) return "";
    var item = ancestorWith(s, "list-item"); if (item && item.querySelector(".vol-label")) return "";
    var box = s.querySelector(".touch-slider-slider-container") || s, thumb = s.querySelector(".touch-slider-slider-thumb");
    if (!thumb) return "";
    var rc = box.getBoundingClientRect(), rt = thumb.getBoundingClientRect(), vertical = hasClass(s, "touch-slider-vertical");
    var travel = vertical ? rc.height - rt.height : rc.width - rt.width; if (!(travel > 0)) return "";
    var share = vertical ? (rc.bottom - rt.bottom) / travel : (rt.left - rc.left) / travel;
    if (hasClass(s, "touch-slider-to-bottom") || hasClass(s, "touch-slider-to-left")) share = 1 - share;
    var pct = Math.max(0, Math.min(100, Math.round(share * 100)));
    var own = [], cls = String(s.className).split(/\s+/);
    for (var i = 0; i < cls.length; i++) if (/-slider$/.test(cls[i]) && !/^touch-/.test(cls[i])) own = cls[i].replace(/-slider$/, "").split("-");
    var name = own.length ? own.join(" ").replace(/\b\w/g, function (c) { return c.toUpperCase(); }) : headingOver(s);
    var mark = "", ts = placeTexts(), lo = vertical ? rt.top : rt.left, hi = vertical ? rt.bottom : rt.right;
    for (var j = 0; j < ts.length && !mark; j++) {
      var r = ts[j].r, mid = vertical ? (r.top + r.bottom) / 2 : (r.left + r.right) / 2;
      var gap = vertical ? Math.max(rc.left - r.right, r.left - rc.right) : Math.max(rc.top - r.bottom, r.top - rc.bottom);
      if (mid >= lo && mid <= hi && gap <= 80 && viewOf(ts[j].el) === viewOf(s)) mark = ts[j].t;
    }
    return (name ? name + " slider" : "Slider") + ": " + pct + "%" + (mark ? ", at " + mark : "") + (hasClass(s, "touch-slider-disabled") ? ", disabled" : "");
  }
  // Running text with inline highlights is read whole, one row per line (<br>): the Airport Text NOTAM Weather page
  // writes each NOTAM into one .acars-list-content-text with its keywords in <b> ("A3779/26 - <b>RWY 08L</b> PAPI
  // <b>U/S</b><br>…"); read by element, every bold word became a row of its own and the text was left with holes
  // (2026-12-14, 189 <b> and 325 <br> in one message). A paragraph is an element holding text of its own beside a
  // highlight (<b>, <strong>, <i>, <em>, <u>).
  var INLINE = /^(B|STRONG|I|EM|U|SMALL|SPAN)$/;
  function richParagraph(e) {
    var p = /^(B|STRONG|I|EM|U|SMALL)$/.test(e.tagName) ? e.parentNode : e;
    if (!p || p.nodeType !== 1) return null;
    var own = false, inline = false;
    for (var c = p.firstChild; c; c = c.nextSibling) {
      if (c.nodeType === 3 && clean(c.nodeValue)) own = true;
      else if (c.nodeType === 1 && /^(B|STRONG|I|EM|U)$/.test(c.tagName)) inline = true;   // a <br> alone keeps "Nassau<br>BAHAMAS" one row
    }
    return own && inline ? p : null;
  }
  function paraLines(p) {
    var lines = [], cur = "";
    (function walk(n) {
      for (var c = n.firstChild; c; c = c.nextSibling) {
        if (c.nodeType === 3) cur += c.nodeValue;
        else if (c.nodeType === 1 && c.tagName === "BR") { if (clean(cur)) lines.push(clean(cur)); cur = ""; }
        else if (c.nodeType === 1 && INLINE.test(c.tagName) && visible(c)) walk(c);
      }
    })(p);
    if (clean(cur)) lines.push(clean(cur));
    return lines;
  }
  // Text outside buttons, one line per screen row, an open popup's text first. Built from text
  // nodes (see labelOf); a popup's own .gtc-panel-title is the page title and is not repeated.
  // A caption with its value, a section of them, and an arithmetic row are each one row of their own
  // (`solo`), never joined to whatever else sits at that height.
  A.rows = function () {
    A._top = findTopPopup();
    var items = [];
    var pairStamp = (A._stamp || 0) + 0.5;
    function add(t, el, solo) {
      var r = el.getBoundingClientRect();
      var it = { t: t, x: Math.round(r.left), y: Math.round(r.top + r.height / 2), pop: inPopup(el) ? 0 : 1, p: el, o: items.length, solo: !!solo };
      items.push(it); return it;
    }
    var caps = main().querySelectorAll(CAPTIONS), pairs = [];
    for (var li = 0; li < caps.length; li++) {
      var lab = caps[li];
      if (!isCaption(lab) || !liveText(lab) || lab.querySelector(BUTTONS)) continue;
      var val = valueOf(lab); if (!val) continue;
      var lt = textOf(lab); if (!lt) continue;
      pairs.push({ lab: lab, val: val, cap: lt, v: textOf(val) || "blank" });
    }
    // A section title with no value of its own, over captions with values ("Takeoff Field Length" over
    // Available and Required; Landing Data's "Actual Landing DIS" over Available, REQD REF, REQD REF10):
    // one row, "Takeoff Field Length: Available 12008 FT, Required 2763 FT". Its following siblings are
    // taken while each holds a pair and no button.
    var merged = [];
    for (var si = 0; si < caps.length; si++) {
      var st = caps[si];
      if (!/(^|\s)[\w-]+-title(\s|$)/.test(String(st.className)) || valueOf(st) || !liveText(st) || st.querySelector(BUTTONS)) continue;
      var stt = textOf(st); if (!stt) continue;
      var parts = [], sibs = [];
      for (var sb = st.nextElementSibling; sb; sb = sb.nextElementSibling) {
        if (sb.querySelector(BUTTONS) || isButton(sb)) break;
        var inside = [];
        for (var pi = 0; pi < pairs.length; pi++) if (sb.contains(pairs[pi].lab)) inside.push(pairs[pi]);
        if (!inside.length) break;
        for (var ii = 0; ii < inside.length; ii++) { parts.push(inside[ii].cap + " " + inside[ii].v); merged.push(inside[ii]); }
        sibs.push(sb);
      }
      if (!parts.length) continue;
      st.__msfsbaPair = pairStamp; for (var sj = 0; sj < sibs.length; sj++) sibs[sj].__msfsbaPair = pairStamp;
      add(stt + ": " + parts.join(", "), st, true);
    }
    for (var pj = 0; pj < pairs.length; pj++) {
      var pr = pairs[pj]; pr.lab.__msfsbaPair = pairStamp; pr.val.__msfsbaPair = pairStamp;
      if (merged.indexOf(pr) < 0) add(pr.cap.replace(/\s*:$/, "") + ": " + pr.v, pr.lab, true);   // User Waypoint draws its own colon ("DIS:")
    }
    var sl = main().querySelectorAll(".touch-slider");
    for (var sk = 0; sk < sl.length; sk++) { var st2 = sliderText(sl[sk]); if (st2) add(st2, sl[sk], true); }
    var ow = document.createTreeWalker(main(), NodeFilter.SHOW_TEXT, null, false), on;
    while ((on = ow.nextNode())) {
      if (!OPERATORS.hasOwnProperty(String(on.nodeValue || "").trim())) continue;
      var oe = on.parentNode; if (!oe || oe.nodeType !== 1 || !liveText(oe) || ancestorWithProp(oe, "__msfsbaPair", pairStamp)) continue;
      // An operator is a cell of its own. The "-" between EGNX and EKCH is a text node inside "EGNX-EKCH"
      // (the ACARS request list): read as arithmetic, every list row came out a second time as a text row,
      // "BVI9601 KMIA minus MYNN Ready for Import Import" (measured 2026-12-14). A list row is read on its button.
      if (clean(oe.textContent) !== clean(on.nodeValue) || ownedByRowButton(oe)) continue;
      var mr = mathRow(oe); if (!mr || mr.__msfsbaPair === pairStamp) continue;
      mr.__msfsbaPair = pairStamp;
      add(mathText(mr), mr, true);
    }
    var w = document.createTreeWalker(main(), NodeFilter.SHOW_TEXT, null, false); var n;
    while ((n = w.nextNode())) {
      var t = clean(n.nodeValue); if (!t) continue;
      var e = n.parentNode; if (!e || e.nodeType !== 1) continue;
      var para = richParagraph(e);
      if (para) { if (para.__msfsbaPara === pairStamp) continue; para.__msfsbaPara = pairStamp; e = para; }
      var prev = items.length ? items[items.length - 1] : null;
      if (prev && prev.p === e && n.previousSibling && n.previousSibling.nodeType === 3) { prev.t = clean(prev.t + n.nodeValue); continue; }   // one element's adjacent text nodes run together
      var r = e.getBoundingClientRect(); if (r.width === 0 || r.height === 0) continue;
      if (insideButton(e) || isButton(e)) continue;   // buttons are listed separately
      if (inChrome(e)) continue;       // the title slots, the knob label bar and the two button bars are rendered elsewhere
      if (inDeadView(e) || !visible(e)) continue;   // a page sliding away, or covered by a popup
      if (ancestorWith(e, "flight-plan-leg-list-item")) continue;   // the leg row's own button carries the whole leg
      if (ancestorWith(e, "gtc-panel-title")) continue;
      if (ownedByRowButton(e)) continue;   // a list row's text and volume are spoken on its buttons
      if (ancestorWithProp(e, "__msfsbaGroupTitle", A._stamp)) continue;   // a group title is spoken on its buttons
      if (ancestorWithProp(e, "__msfsbaPair", pairStamp)) continue;   // already read as "caption: value"
      // An entry field draws one element per character slot (`.cursor-input-slots`): typed EGLL read
      // "E | G | L | L | blank | blank" and a frequency "1 | 2 | 4 | . | 8 | 5 | 0" (measured
      // 2026-12-03). The field is ONE item, its characters joined, its empty "_" slots dropped.
      if (para) {
        var pls = paraLines(para);
        for (var pk = 0; pk < pls.length; pk++) items.push({ t: pls[pk], x: Math.round(r.left), xr: Math.round(r.right), y: Math.round(r.top + r.height / 2), pop: inPopup(e) ? 0 : 1, p: e, o: items.length, solo: true });
        continue;
      }
      var slots = ancestorWith(e, "cursor-input-slots");
      if (slots) {
        var ch = t === "blank" ? "" : t, f = null;
        for (var fi = items.length - 1; fi >= 0; fi--) if (items[fi].slots === slots) { f = items[fi]; break; }
        if (f) { f.t = f.t === "blank" ? (ch || "blank") : f.t + ch; continue; }
        t = ch || "blank";
      }
      items.push({ t: t, x: Math.round(r.left), xr: Math.round(r.right), y: Math.round(r.top + r.height / 2), pop: inPopup(e) ? 0 : 1, p: e, o: items.length, slots: slots });
    }
    // A state drawn only as a picture beside its name: Charts Options' sources (icon_lru_status_ok.png) and ACARS' links
    // (link_status_green.png). The picture's word after "status" follows the name ("LIDO: ok"; 2026-12-29).
    for (var sp = 0; sp < items.length; sp++) {
      var holder = items[sp].solo ? null : items[sp].p.parentNode, pics = holder && holder.nodeType === 1 ? holder.querySelectorAll("img") : [];
      if (pics.length !== 1 || !visible(pics[0]) || clean(holder.textContent) !== items[sp].t) continue;
      var state = /_status_([a-z]+)\.\w+$/i.exec(String(pics[0].getAttribute("src") || ""));
      if (state) items[sp].t += ": " + state[1].toLowerCase();
    }
    for (var pl = 0; pl < items.length; pl++) place(items[pl]);
    // Popup first, then block (column), then screen row; same parent keeps document order (x ties
    // inside one element); otherwise x.
    items.sort(function (a, b) {
      return (a.pop - b.pop) || blockOrder(a, b) || (Math.round(a.y / 14) - Math.round(b.y / 14)) || (a.p === b.p ? a.o - b.o : a.x - b.x);
    });
    var lines = []; var cur = null; var cy = -999; var cp = -1; var lastP = null; var lastIt = null; var cb = null; var cs = false;
    for (var j = 0; j < items.length; j++) {
      var it = items[j];
      if (cur === null || it.solo || cs || it.pop !== cp || it.blk !== cb || Math.abs(it.y - cy) > 14) {
        if (cur !== null) lines.push(cur);
        cur = it.t; cy = it.y; cp = it.pop; cb = it.blk; cs = it.solo;
      }
      // "3000" + <span>FT</span> reads "3000 FT", not "3000 | FT"; so does a number element followed
      // by its unit element (NumberUnitDisplay's numberunit-num + numberunit-unit: Takeoff Data's
      // runway length read "12008 | FT", measured 2026-12-03). A hidden element between them does
      // not count: NumberUnitDisplay keeps a display:none numberunit-unit-big there (measured live
      // 2026-12-04, "10802 | FT").
      // A time drawn as touching spans of one parent ("22" ":05" ":21" "UTC", the Avionics Settings clock, measured
      // 2026-12-14) runs together where the next part starts with its own separator: "22:05:21 UTC".
      else if (lastIt && lastIt.p.parentNode === it.p.parentNode && it.x - lastIt.xr <= 2 && it.x >= lastIt.x && /^[:.]/.test(it.t)) cur += it.t;
      else cur += (it.p === lastP || (lastP && visiblePrev(it.p) === lastP && UNIT.test(it.t) && /(\d|blank)$/.test(cur)) ? " " : " | ") + it.t;
      lastP = it.p; lastIt = it;
    }
    if (cur !== null) lines.push(cur);
    return lines;
  };

  function ancestorWithProp(e, prop, value) {
    var p = e; while (p && p !== document) { if (p[prop] === value) return p; p = p.parentNode; }
    return null;
  }
  // The label bar draws the knob push/hold hints with arrow glyphs ("Push:1–2 Hold:↕"). ↕ is the
  // only one the WT G3000 uses (every label in its GTC.js, 2020 1.2.3) and means hold to swap
  // active and standby (a long push swapped COM1, measured 2026-12-03); stripping it left a bare
  // "Hold". It reads "swap"; any other arrow is dropped, as before.
  // Spoken plainly (the user's ask 2026-12-16: the en dash was read out): each part after its
  // "push:" / "hold:", a range "a–b" as words (spokenRange), and the map knob's "− Range +" (turn
  // for range) as "Range", never "minus Range plus". The labels the WT G3000 GTC.js and the
  // Sovereign plugin draw: "COM1 Freq / Push:1–2 Hold:↕", "NAV1 Freq / Hold:↕", "Pilot NAV1 Volume
  // / Push: ID", "Data Entry / Push:Enter Hold:↕", "Select Item / Push: Check", "− Range + / Push:Pan".
  function knobText(e) {
    // "COM1 Freq\nPush:1–2 Hold:↕" → "COM1 Freq, push: COM 1 or 2, hold: swap".
    // innerText only: the map knob's hidden "Pane" text is not on screen.
    var t = clean(String(e.innerText !== undefined ? e.innerText : e.textContent).replace(/↕/g, "swap").replace(/[←-⇿]/g, "")
      .replace(/'(?=Hold:)/g, "").replace(/\n/g, " "));
    t = t.replace(/\s*−\s*([^−+]*?[^\s−+])\s*\+/g, ", $1");   // "Pane − Range +" → "Pane, Range"
    var parts = (" " + t).split(/\s*\b(?=(?:Push|Hold):)/);   // the space: a label that starts "Push:" has no name
    var name = clean(parts[0]).replace(/^,\s*/, "").replace(/,$/, "");
    var out = name ? [name] : [];
    for (var i = 1; i < parts.length; i++) {
      var m = /^(Push|Hold):\s*(.*)$/.exec(parts[i]); if (!m) continue;
      var v = clean(m[2]);
      out.push(m[1].toLowerCase() + (v ? ": " + spokenRange(v, name) : ""));
    }
    return out.join(", ");
  }
  // "1–2" on a knob named "COM1 Freq" → "COM 1 or 2": two values read "or", more read "to"
  // ("1–4" → "1 to 4"); the knob's own unit ("COM" of "COM1") is said when the range holds its number.
  // A word range ("Pan–Point") reads "or". Anything else stays as drawn.
  function spokenRange(v, name) {
    var m = /^(\d+)\s*[–—-]\s*(\d+)$/.exec(v);
    if (m) {
      var lo = +m[1], hi = +m[2];
      var unit = /^([A-Za-z]+)(\d+)$/.exec(String(name).split(" ")[0] || "");
      var pre = unit && (+unit[2] === lo || +unit[2] === hi) ? unit[1] + " " : "";
      return pre + m[1] + (Math.abs(hi - lo) === 1 ? " or " : " to ") + m[2];
    }
    m = /^(\S+)\s*[–—]\s*(\S+)$/.exec(v);
    return m ? m[1] + " or " + m[2] : v;
  }
  A.knobLabel = function () {
    var d = document.querySelector(".label-bar-label.dual-knob");
    var c = document.querySelector(".label-bar-label.center-knob");
    return (d ? knobText(d) : "") + " / " + (c ? knobText(c) : "");
  };
  // Every knob the label bar names, in its order: "<kind>|<label>". The kind is the label's own
  // class (dual-knob, center-knob, map-knob); a knob with an empty label does nothing on this page
  // and is left out (PFD Home's map knob, measured 2026-12-03).
  A.knobs = function () {
    var out = [], ls = document.querySelectorAll(".label-bar-label.knob");
    for (var i = 0; i < ls.length; i++) {
      var m = /\b([a-z]+-knob)\b/.exec(String(ls[i].className)); if (!m) continue;
      var t = knobText(ls[i]); if (!t || !visible(ls[i])) continue;
      out.push(m[1] + "|" + t);
    }
    return out;
  };

  // A dark screen: the sim's own power element (#Electricity, every VCockpit instrument's) carries
  // state="off" and is display:none, while its title bar still holds the last page's text, which was
  // read as "Active Flight Plan" with the avionics off (measured 2026-12-03, MSFS 2020).
  // Which popup is on top, as a number ("0" for none): a popup can open without changing the title
  // (Remove Waypoint's "Remove LARGA?" confirmation still reads "Waypoint Options"; measured
  // 2026-12-03), and the window must still move its cursor to the new layer. The mark is an expando
  // on the popup element, so it starts from a RANDOM value per install (C680-10).
  function layerId() {
    var t = findTopPopup(); if (!t) return "0";
    if (typeof t.__msfsbaLayer !== "number") { A._layerSeq = (A._layerSeq || Math.floor(Math.random() * 1e9) * 1000) + 1; t.__msfsbaLayer = A._layerSeq; }
    return String(t.__msfsbaLayer);
  }
  function screenOff() { var e = document.getElementById("Electricity"); return !!e && e.getAttribute("state") === "off"; }
  A.scrape = function () {
    try {
      if (screenOff()) return JSON.stringify({ ok: true, rows: ["Screen: off"] });
      var rows = ["Page: " + A.title(), "Layer: " + layerId()];
      var bs = A.buttons(); var lastBar = "";   // buttons first: labelling them marks the group titles the text rows then skip
      var text = A.rows(); for (var i = 0; i < text.length; i++) rows.push(text[i]);
      for (var k = 0; k < bs.length; k++) {
        if (bs[k].bar === "sub") break;   // a leg's boxes: reached through its context menu, never listed
        if (bs[k].bar !== lastBar) { rows.push(bs[k].bar === "top" ? "Radio bar:" : "Bottom bar:"); lastBar = bs[k].bar; }
        rows.push("[" + bs[k].label + "]" + (bs[k].enabled ? "" : " (disabled)") + (bs[k].menu ? " (menu)" : ""));
      }
      var ks = A.knobs(); for (var q = 0; q < ks.length; q++) rows.push("Knob: " + ks[q]);   // walked with Ctrl+Left/Right, never listed
      return JSON.stringify({ ok: true, rows: rows });
    } catch (e) { return JSON.stringify({ ok: false, error: String(e), rows: [] }); }
  };

  function clickEl(e) {
    var r = e.getBoundingClientRect(); var x = r.left + r.width / 2, y = r.top + r.height / 2;
    function ev(type) { var m = document.createEvent("MouseEvents"); m.initMouseEvent(type, true, true, window, 1, x, y, x, y, false, false, false, false, 0, null); return m; }
    e.dispatchEvent(ev("mousedown")); e.dispatchEvent(ev("mouseup")); e.dispatchEvent(ev("click"));
  }
  // By index AND the label the pilot heard: A._buttons is rebuilt on every read, so the index alone
  // can name a different button once the page moved under a list the window had not re-read.
  A.click = function (i, label) {
    var b = A._buttons[i];
    if (!b || !b.el || isHidden(b.el)) return "stale";
    if (typeof label === "string" && b.label !== label) return "stale";
    clickEl(b.el); return "ok";
  };
  // By the label the pilot hears OR the button's own text: callers name buttons by their text
  // ("Home", "Aircraft Systems", a synoptic, a keyboard key), and the spoken label may carry ", on",
  // " tab" or a list row's text in front. The exact spoken label wins over a text-only match.
  function pressOnce(label) {
    var bs = A.buttons(), byText = null;
    for (var i = 0; i < bs.length; i++) {
      if (!bs[i].enabled) continue;
      if (bs[i].label === label) { clickEl(bs[i].el); return "ok"; }
      if (!byText && bs[i].base === label) byText = bs[i];
    }
    if (byText) { clickEl(byText.el); return "ok"; }
    return "none";
  }
  // Ctrl+Home. The bar draws no Home on a home page (SovereignGtcPlugins.js slot2ButtonState: Home only while
  // activeViewIsNotAHomePage), and a second press lands there while the first is still being said: "home", so the
  // window says where the pilot is and not that Home is missing.
  A.pressHome = function () {
    var r = pressOnce("Home"); if (r !== "none") return r;
    try { var svc = gtcService(); if (svc && subjectGet(svc.activeViewIsNotAHomePage, true) === false) return "home"; } catch (e) { }
    return r;
  };
  // The button bar's message slot: the Sovereign builds its MSG, CPDLC and ACARS buttons in one slot, each an
  // ImgTouchButton of class slot-3 shown only while slot3ButtonState names it (SovereignGtcPlugins.js, 1.0.7, read
  // 2026-12-13), so the slot holds whichever button shows. Found by the slot, never by a label list.
  var MESSAGE_SLOT = "slot-3";
  function messageSlotButton() {
    var bs = A.buttons();
    for (var i = 0; i < bs.length; i++) if (bs[i].bar === "bottom" && ancestorWith(bs[i].el, MESSAGE_SLOT)) return bs[i];
    return null;
  }
  // The slot's button as the list reads it, " (disabled)" when greyed out; "" with none showing.
  A.messageSlot = function () { var b = messageSlotButton(); return b ? b.label + (b.enabled ? "" : " (disabled)") : ""; };
  // An overlay popup (Audio & Radios slides out over every page, in the overlay stack) stays on top of whatever the
  // slot opens in the main stack: Ctrl+G from it said "MSG" and the touchscreen still showed Audio & Radios, the
  // Notifications page opened underneath (measured 2026-12-14; the bar's Back then closed the slide-out and showed
  // it). So the slide-out is closed first, by the bar's slot-1 button (Back), as the pilot would.
  A.pressMessageSlot = function () {
    var b = messageSlotButton(); if (!b) return "none";
    if (!b.enabled) return "disabled";
    var top = A._top;
    if (top && ancestorWith(top, "gtc-overlay-view-stack")) {
      for (var i = 0; i < A._buttons.length; i++) {
        var k = A._buttons[i];
        if (k.bar === "bottom" && k.enabled && ancestorWith(k.el, "slot-1")) { clickEl(k.el); break; }
      }
    }
    clickEl(b.el); return "ok";
  };
  // A typed character the keyboard does not show on its current layout: flip the layout with its
  // own (unlisted) toggle, press, and flip back if the character is on neither layout.
  A.press = function (label) {
    var r = pressOnce(label); if (r !== "none" || String(label).length !== 1) return r;
    var t = liveLayoutToggle(); if (!t) return r;
    clickEl(t); r = pressOnce(label);
    if (r === "none") clickEl(t);
    return r;
  };
  // A leg's boxes, by the leg row's label as the list shows it: "alt|Altitude: at 4000 feet" lines,
  // altitude first. Read fresh at the moment the menu opens, never from an index the list holds.
  function legByLabel(label) {
    var bs = A.buttons();
    for (var i = 0; i < bs.length; i++) if (bs[i].leg && bs[i].bar !== "sub" && bs[i].label === label) return { leg: bs[i].leg, all: bs };
    return null;
  }
  A.legBoxes = function (label) {
    var f = legByLabel(label); if (!f) return "";
    var out = [];
    for (var i = 0; i < f.all.length; i++) if (f.all[i].bar === "sub" && f.all[i].leg === f.leg) out.push(f.all[i].kind + "|" + f.all[i].label + (f.all[i].enabled ? "" : " (disabled)"));
    return out.join("\n");
  };
  A.legBox = function (label, kind) {
    var f = legByLabel(label); if (!f) return "stale";
    for (var i = 0; i < f.all.length; i++) {
      var b = f.all[i];
      if (b.bar === "sub" && b.leg === f.leg && b.kind === kind) { if (!b.enabled) return "disabled"; clickEl(b.el); return "ok"; }
    }
    return "none";
  };
  // A knob action by the knob's label-bar kind. The kind → H: event family is the one fixed map:
  // the WT GTC's events exist only in its code (GTC.js, 2020 1.2.3: RightKnob_Small/Large_INC/DEC,
  // RightKnob_Push(_Long), MiddleKnob_INC/DEC/Push, Joystick_INC/DEC/Push/Up/Down/Left/Right).
  // "inc2"/"dec2" turn a dual knob's outer ring; a kind without the action answers "none".
  var KNOB_EVENTS = {
    "dual-knob": { inc: "RightKnob_Small_INC", dec: "RightKnob_Small_DEC", inc2: "RightKnob_Large_INC", dec2: "RightKnob_Large_DEC", push: "RightKnob_Push", hold: "RightKnob_Push_Long" },
    "center-knob": { inc: "MiddleKnob_INC", dec: "MiddleKnob_DEC", push: "MiddleKnob_Push" },
    "map-knob": { inc: "Joystick_INC", dec: "Joystick_DEC", push: "Joystick_Push", up: "Joystick_Up", down: "Joystick_Down", left: "Joystick_Left", right: "Joystick_Right" }
  };
  A.knobAct = function (kind, action) {
    var ev = KNOB_EVENTS[kind] && KNOB_EVENTS[kind][action];
    return ev ? A.knob(ev) : "none";
  };
  // What a turn changed when the page shows nothing: a radio volume knob's label names its radio
  // ("Pilot COM1 Volume"), and the sim's "<COM|NAV> VOLUME:<n>" holds the value (the GTC's own
  // Audio & Radios page reads com_volume_n / nav_volume_n, which are those variables).
  // A frequency knob's label names its radio too ("COM1 Freq"): its value is that radio's standby, as the
  // screen draws it (standbyOf), said when the knob is picked.
  A.knobValue = function (kind) {
    var ls = document.querySelectorAll(".label-bar-label." + kind); if (!ls.length) return "";
    var label = knobText(ls[0]);
    var m = /\b(COM|NAV)(\d)\s+Volume\b/i.exec(label);
    if (m) {
      var v = SimVar.GetSimVarValue(m[1].toUpperCase() + " VOLUME:" + m[2], "percent");
      return typeof v === "number" ? "volume " + Math.round(v) + "%" : "";
    }
    m = /\b(COM|NAV)(\d)\s+Freq\b/i.exec(label);
    return m ? standbyOf(m[1].toUpperCase(), m[2]) : "";
  };
  // "STBY 124.300" for a radio, in the words a turn's read-back uses. The radio bar's own area for it
  // (.navcom-area-com1 holds .frequency-stby; measured live 2026-12-17), else the one radio row on the
  // page that names the radio and holds a .stby-freq (the Audio & Radios rows). "" when the screen shows none.
  function standbyOf(band, n) {
    var area = document.querySelector(".gtc-nav-com-top-bar .navcom-area-" + band.toLowerCase() + n);
    var e = area && area.querySelector(".frequency-stby");
    if (e && visible(e)) return "STBY " + txt(e);
    var named = new RegExp("\\b" + band + "\\s?" + n + "\\b"), st = document.querySelectorAll(".stby-freq"), found = "";
    for (var i = 0; i < st.length; i++) {
      if (!visible(st[i])) continue;
      for (var p = st[i].parentElement, up = 0; p && up < 4; p = p.parentElement, up++) {
        if (!named.test(txt(p))) continue;
        var t = txt(st[i]);
        if (found && found !== t) return "";
        found = t;
        break;
      }
    }
    return found ? "STBY " + found : "";
  }
  A.knob = function (name) { var ev = "H:AS3000_TSC_Vertical_" + gtcIndex() + "_" + name; SimVar.SetSimVarValue(ev, "number", 1); return ev; };
  // ---- The display this touchscreen controls (the window's Display stop) -------------------------
  // Read from the WT G3000 v2 source (GTC.js GtcService, GtcFlightPlanPage, GtcList, the GTC button bar;
  // wtg3000common.js DisplayPaneIndex, GtcViewKeys; checked 2026-12-11) and on the live aircraft:
  // - thisGtcSelectedPane is the display pane this touchscreen drives, an index the page's own
  //   DisplayPaneIndex enum names (LeftMfd, RightMfd, LeftPfd …).
  // - A touchscreen page that drives part of that pane while it is open carries a subject named
  //   isControlling<Part> (GtcFlightPlanPage.isControllingFlightPlanTextInset: the map's Flight Plan Text
  //   inset follows the page's list while it is open on the pane's touchscreen in MFD mode). <Part> is the
  //   display element's class camel-cased (.flight-plan-text-inset), which the MFD agent reports.
  // - That page's list moves a page at a time with the button bar's own arrows (.up-button /
  //   .down-button, touch-button-disabled at either end; the waypoint-arrow pair belongs to other pages).
  // - Its view is opened from the control mode's home page, by the button whose press handler names it
  //   (changePageTo(GtcViewKeys.FlightPlan), or the key quoted): the button the pilot presses.
  // Each function answers a short word the window acts on.
  function labelText(l) {
    if (l && typeof l.get === "function") l = l.get();
    return clean(String(l == null ? "" : l).replace(/<br\s*\/?>/gi, " ").replace(/\n/g, " "));
  }
  function gtcService() { var host = document.querySelector("wtg3000-gtc"), inst = host && (host.fsInstrument || host.instrument); return inst && inst.gtcService; }
  function subjectGet(s, dflt) { return s && typeof s.get === "function" ? s.get() : dflt; }
  function wtCommon() { return window.wtg3000common || window.msfsWtg3000Common || {}; }
  function activeMode(svc) { return String(subjectGet(svc.activeControlMode, "") || ""); }
  function modeViews(svc, mode) {
    var pane = subjectGet(svc.thisGtcSelectedPane, -1);
    var key = svc.constructor && svc.constructor.getViewStackKey ? svc.constructor.getViewStackKey(mode, false, pane) : null;
    return key && svc.registeredViews ? svc.registeredViews.get(key) : null;
  }
  function homeKey(svc, mode) { return svc.controlModeHomePages ? String(svc.controlModeHomePages[mode] || "") : ""; }
  A.displayPane = function () {
    try {
      var svc = gtcService(); if (!svc) return JSON.stringify({ ok: false, error: "no gtcService" });
      var p = subjectGet(svc.thisGtcSelectedPane, -1), names = wtCommon().DisplayPaneIndex;
      return JSON.stringify({ ok: true, index: p, pane: names && typeof names[p] === "string" ? names[p] : String(p), mode: activeMode(svc) });
    } catch (e) { return JSON.stringify({ ok: false, error: String(e) }); }
  };
  // The page (view entry) that drives `part` in the current control mode, or null.
  function controllerOf(svc, part) {
    var views = modeViews(svc, activeMode(svc)), found = null, prop = "isControlling" + part;
    if (!views) return null;
    views.forEach(function (entry, key) {
      var inst = entry && entry.ref;
      if (!found && inst && inst[prop] && typeof inst[prop].get === "function") found = { key: String(key), inst: inst, prop: prop };
    });
    return found;
  }
  // The home page's button that opens `viewKey`: its label, or "".
  function homeButtonFor(svc, viewKey) {
    var mode = activeMode(svc), views = modeViews(svc, mode), entry = views && views.get(homeKey(svc, mode));
    var w = entry && entry.wrapperRef && entry.wrapperRef.getOrDefault ? entry.wrapperRef.getOrDefault() : null;
    if (!w || !w.props) return "";
    var keys = wtCommon().GtcViewKeys || {}, stack = [].concat(w.props.children || []), seen = 0;
    while (stack.length && seen++ < 20000) {
      var n = stack.pop(); if (!n) continue;
      if (n instanceof Array) { for (var a = n.length - 1; a >= 0; a--) stack.push(n[a]); continue; }
      var p = n.instance && n.instance.props;
      if (p && typeof p.onPressed === "function") {
        var src = String(p.onPressed), m, re = /GtcViewKeys\.(\w+)/g;
        var hit = src.indexOf("'" + viewKey + "'") >= 0 || src.indexOf('"' + viewKey + '"') >= 0;
        while (!hit && (m = re.exec(src))) hit = keys[m[1]] === viewKey;
        if (hit) return labelText(p.label);
      }
      if (n.children) for (var k = n.children.length - 1; k >= 0; k--) stack.push(n.children[k]);
    }
    return "";
  }
  // One step toward the page that drives `part`: "open" (it is open and drives it), "home" (Home pressed:
  // call again once it shows), "pressed" (its home button pressed: call again), "none" (no page drives
  // it in this mode), "nobutton" (no button reaches it).
  A.openController = function (part) {
    try {
      var svc = gtcService(); if (!svc) return "none";
      var c = controllerOf(svc, part); if (!c) return "none";
      if (c.inst[c.prop].get()) return "open";
      var av = subjectGet(svc.activeView, null);
      if (!av || String(av.key) !== homeKey(svc, activeMode(svc))) return pressOnce("Home") === "ok" ? "home" : "nobutton";
      var label = homeButtonFor(svc, c.key);
      return label && pressOnce(label) === "ok" ? "pressed" : "nobutton";
    } catch (e) { return "none"; }
  };
  // The driving page's title ("Active Flight Plan"), for what the window says.
  A.controllerTitle = function (part) {
    try { var svc = gtcService(), c = svc && controllerOf(svc, part); return c && c.inst._title ? labelText(c.inst._title) : ""; } catch (e) { return ""; }
  };
  // The button bar's arrow: "ok" pressed, "end" shown but disabled (the list is at that end), "none".
  A.scrollArrow = function (dir) {
    A._top = findTopPopup();
    var bs = document.querySelectorAll(dir < 0 ? ".up-button" : ".down-button");
    for (var i = 0; i < bs.length; i++) {
      var b = bs[i]; if (hasClass(b, "waypoint-arrow-button") || isHidden(b)) continue;
      if (isDisabled(b)) return "end";
      clickEl(b); return "ok";
    }
    return "none";
  };
  // Press the driving page's row for a display line (an airway): the line's own text, as the list
  // labels it. "ok", or "none" when the page has no such row.
  A.pressRow = function (text) { return pressOnce(clean(text)); };
  // In the options the row opened: its Expand option, or Collapse when it is expanded already (never the
  // "… All" ones, which act on every airway). The label pressed, or "" after closing the options.
  A.pressExpand = function () {
    var bs = A.buttons(), pick = null, words = ["Expand ", "Collapse "];
    for (var w = 0; w < words.length && !pick; w++)
      for (var i = 0; i < bs.length; i++) {
        var l = bs[i].base || bs[i].label || "";
        if (bs[i].enabled && l.indexOf(words[w]) === 0 && !/\bAll$/.test(l)) { pick = bs[i]; break; }
      }
    if (!pick) { pressOnce("Back"); return ""; }
    clickEl(pick.el); return pick.base || pick.label;
  };
  A.state = function () { return JSON.stringify({ title: A.title(), knobs: A.knobLabel(), gtc: gtcIndex() }); };

  window.__MSFSBA_GTC = A; window.__MSFSBA_DISP = A;
  return "MSFSBA_DISP_INSTALLED";
})();
