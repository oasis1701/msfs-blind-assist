// MSFS Blind Assist: the panel reader for MSFS 2024's own toolbar panels (Weather, Camera,
// Communication, Custom Toolbar, Basic controls). Installed into the open panel's Coherent page
// (coui://html_UI/Global/Panel.html, the URL every panel page shares) as window.__MSFSBA_SIM_PANEL,
// once per page. Background and measurements: docs/sim-toolbar.md ("Measured", M1 to M15).
//
// ES5 ONLY: the reader must not depend on what the page's engine accepts. var (no const/let), no
// arrow functions, no template literals, no String.includes / Array.from / Object.assign.
//
// Contract, the one the shared tablet window consumes (as coherent-sim-tablet-agent.js):
//   scrape() -> JSON string {ok, unchanged?, page, elements:[...]}
//     page: the page's own panel ID (ui-panel's m_panelInfos.panelID), or ''.
//     Element: {idx,text,value,controlType,kind,clickable,level,live,disabled,options,
//               key?,announceChange?,commit?,commitHint?,min?,max?,step?}
//       kind: 'tab' | 'button' | 'heading' (+level) | 'static' | 'alert'
//       controlType: 'checkbox' | 'select' | 'range' | 'text'
//       commit 'enter' (with its commitHint): a text box the window sets on Enter only (the time).
//   Every full pass stamps idx from 1, in DOM order, as the attribute data-sim-panel-idx.
//   An 'alert' is the reader's own sentence (a typed number or time it refused, a time's read-back,
//   "Live weather on." or "Live weather off." after a press of a Weather tab), not a page element:
//   idx 0, first in the list, in one pass only.
//
// The page is built from the sim's UI framework: ui-resource-element "parts", each named by the last
// segment of its resource-path (".../toggleelement.uxml" is a toggleelement), with the framework's
// state on the element (manipulator, visualFlags, traits). The reader maps each part it knows to an
// item, and reads any other part as its texts and its clickable elements; left out are only the
// parts and controls TBAR-8 names (the panel header, and in Weather the layer editor, the Settings
// section, the "Show 3D thermal" line, the four buttons beside the preset list and the Live tab's
// 24h history) and those TBAR-17 names (Basic controls' assignment browser and settings menus).
// Reading presses, focuses and changes nothing.
//
// Traps (docs/sim-toolbar.md, "Traps"): a text-marquee's textContent reads undefined, so text is
// always read from text nodes; an ancestor's textContent holds hidden text ("NO ALT TEXT"), so text
// is gathered from rendered elements only; entry-point is 1036 x 0 px, so "hidden" means both
// sides 0, or a computed style that hides it.
(function () {
  if (window.__MSFSBA_SIM_PANEL && window.__MSFSBA_SIM_PANEL.INSTALLED === 'MSFSBA_SIM_PANEL_INSTALLED') {
    return window.__MSFSBA_SIM_PANEL.INSTALLED;
  }

  var A = {};
  A.INSTALLED = 'MSFSBA_SIM_PANEL_INSTALLED';
  A.ATTR = 'data-sim-panel-idx';

  // ---------------------------------------------------------------------------------
  // helpers
  // ---------------------------------------------------------------------------------

  A.norm = function (s) { return String(s == null ? '' : s).replace(/\s+/g, ' ').replace(/^ | $/g, ''); };

  // Hidden when both sides of its box are 0, or when its computed style hides it: the test capture.js
  // recorded the fixtures with. Never "both sides above 0": entry-point is 1036 x 0.
  A.isHidden = function (el) {
    if (!el || !el.getBoundingClientRect) return false;
    var r = el.getBoundingClientRect();
    if (r.width <= 0 && r.height <= 0) return true;
    var st = null;
    try { st = window.getComputedStyle(el); } catch (e) { return false; }
    if (!st) return false;
    return st.display === 'none' || st.visibility === 'hidden' || st.opacity === '0';
  };

  A.root = function () { return document.querySelector('ui-panel') || document.body; };

  // A part's name: the last segment of its resource-path without ".uxml"; '' for any other element.
  A.partName = function (el) {
    if (!el || el.nodeType !== 1 || !el.getAttribute) return '';
    var p = el.getAttribute('resource-path');
    if (!p) return '';
    return p.slice(p.lastIndexOf('/') + 1).replace(/\.uxml$/i, '').toLowerCase();
  };
  A.closestPart = function (el, name) {
    for (var n = el; n && n.nodeType === 1; n = n.parentElement) if (A.partName(n) === name) return n;
    return null;
  };
  // The nearest part an element sits in (itself excluded).
  A.ownerPart = function (el) {
    for (var n = el.parentElement; n && n.nodeType === 1; n = n.parentElement) if (A.partName(n)) return n;
    return null;
  };

  A.flags = function (el) { return (el && el.visualFlags) || {}; };
  A.isOff = function (el) { var f = A.flags(el); return !!(f.disabled || f.locked); };
  A.isSelected = function (el) { return !!A.flags(el).selected; };
  A.isClickable = function (el) { return !!(el && el.traits && el.traits.clickable); };
  A.manip = function (el) { return (el && el.manipulator) || {}; };

  A.SKIP_TAGS = { svg: 1, script: 1, style: 1, canvas: 1, img: 1 };

  // The text of an element as one line, from its text nodes (never textContent: a text-marquee
  // reads undefined). 'model' mode reads hidden elements too (a closed dropdown's rows); otherwise
  // only rendered ones. skip(el) leaves an element and all inside it out.
  A.textOf = function (el, model, skip) {
    var parts = [];
    (function rec(n) {
      for (var i = 0; i < n.childNodes.length; i++) {
        var c = n.childNodes[i];
        if (c.nodeType === 3) { if (c.nodeValue) parts.push(c.nodeValue); continue; }
        if (c.nodeType !== 1 || A.SKIP_TAGS[c.tagName.toLowerCase()]) continue;
        if (!model && A.isHidden(c)) continue;
        if (skip && skip(c)) continue;
        rec(c);
      }
    })(el);
    return A.norm(parts.join(' '));
  };
  A.ownText = function (el) {
    var s = '';
    for (var i = 0; i < el.childNodes.length; i++) if (el.childNodes[i].nodeType === 3) s += el.childNodes[i].nodeValue + ' ';
    return A.norm(s);
  };

  // The text an element shows, without the clickables inside it: what a list row's item is checked
  // against before a press (A.push keeps it, clickElement compares it).
  A.shownText = function (el) { return A.textOf(el, false, A.isClickable); };

  // Does a rendered clickable element sit inside this one (itself excluded)?
  A.holdsClickable = function (el) {
    var all = el.getElementsByTagName('*');
    for (var i = 0; i < all.length; i++) if (A.isClickable(all[i]) && !A.isHidden(all[i])) return true;
    return false;
  };

  // ---------------------------------------------------------------------------------
  // names and labels
  // ---------------------------------------------------------------------------------

  // M11: an icon button has no usable text. Its name is its name attribute without its part prefix,
  // split into words ("IconButton_Squared_QuickSave" -> "Quick Save"); when nothing is left (a bare
  // "IconButton_Squared"), the icon file's name (".../Save.svg" -> "Save"). Any other element
  // with no text is named the same way from its name attribute ("Switch_Left" -> "Switch Left").
  A.NAME_PREFIX = /^(IconButton_Squared|Roundediconbutton|IconButton)(_|$)/i;
  A.words = function (s) {
    return A.norm(String(s || '').replace(/_+/g, ' ').replace(/([a-z])([A-Z])/g, '$1 $2'));
  };
  A.iconName = function (el) {
    var n = A.words((el.getAttribute('name') || '').replace(A.NAME_PREFIX, ''));
    if (n) return n;
    var icon = el.getAttribute('icon') || '';
    return A.words(icon.slice(icon.lastIndexOf('/') + 1).replace(/\.svg$/i, ''));
  };

  // A label element is used by its control and is not read again as a line.
  A.claim = function (el) { el.__simPanelClaim = A._scrapeId; };
  A.isClaimed = function (el) { return el.__simPanelClaim === A._scrapeId; };
  // The element or one it sits in is claimed: a label's text can be held by a child of the claimed
  // element, and the walk stamps the line on that child.
  A.isClaimedWithin = function (el) {
    for (var n = el; n && n !== A._rootEl; n = n.parentElement) if (A.isClaimed(n)) return true;
    return false;
  };

  // A control's label:
  //   1. the text of its enclosing settingline* part without the control's own text;
  //   2. else the nearest rendered text beside it in the same parent: before it, else after it
  //      ("Real time" follows its switch in the DOM, and shows left of it). A section title and an
  //      element holding a control are never a label; the search stops at a control;
  //   3. else its name attribute in words (M11).
  A.labelFor = function (ctl) {
    for (var n = ctl.parentElement; n && n !== A._rootEl; n = n.parentElement) {
      if (A.partName(n).indexOf('settingline') === 0) {
        var t = A.textOf(n, false, function (c) { return c === ctl; });
        if (t) return t;
        break;
      }
    }
    var dirs = ['previousElementSibling', 'nextElementSibling'];
    for (var d = 0; d < dirs.length; d++) {
      for (var sib = ctl[dirs[d]]; sib; sib = sib[dirs[d]]) {
        if (A.isHidden(sib) || A.isSectionTitle(sib)) continue;
        if (A.isClickable(sib) || A.holdsClickable(sib)) break;
        var s = A.textOf(sib);
        if (s) { A.claim(sib); return s; }
      }
    }
    return A.iconName(ctl);
  };

  // M10, section titles. No panel marks a title with a heading element or a class: a title is a
  // [name=Title] element holding text only: text of its own, or text in child elements that hold no
  // part and nothing clickable (a text span inside the Title). THE
  // RULE: such a Title is a section title when it is the first one of its own part (the nearest
  // ui-resource-element it sits in), in DOM order. That gives Weather's "Time"
  // (flight_conditions_time), "Weather" (panel_weather_custom) and "Settings"
  // (weather_settings), and Communication's tuned station
  // (communications_focused), and leaves out the labels beside a control (the time block's Month,
  // Day and Year come after its "Time"). A Title inside a clickable part (Camera's view row) is read
  // with its button; a dropdown's Title (its current choice) and an accordion header's are read by
  // their own parts: none of them reaches this test.
  A.isTitleText = function (el) {
    if (el.getAttribute('name') !== 'Title') return false;
    if (A.ownText(el)) return true;
    if (el.querySelector('[resource-path]')) return false;
    var all = el.getElementsByTagName('*');
    for (var i = 0; i < all.length; i++) if (A.isClickable(all[i])) return false;
    return !!A.textOf(el, true);
  };
  A.isSectionTitle = function (el) {
    if (!A.isTitleText(el)) return false;
    var part = A.ownerPart(el);
    if (!part) return false;
    var ts = part.querySelectorAll('[name=Title]');
    for (var i = 0; i < ts.length; i++) {
      if (A.ownerPart(ts[i]) !== part || !A.isTitleText(ts[i])) continue;
      return ts[i] === el;
    }
    return false;
  };

  // Basic controls' presets title ("Keyboard presets config": the chosen device's name, then the
  // sim's words) is a section title too, found by structure, never by its text: the element named
  // Device that is a direct child of an element named Presets inside a controls_settings part.
  A.isPresetsTitle = function (el) {
    var p = el.parentElement;
    return el.getAttribute('name') === 'Device' && !!p && p.getAttribute('name') === 'Presets' && !!A.closestPart(p, 'controls_settings');
  };

  // ---------------------------------------------------------------------------------
  // element records
  // ---------------------------------------------------------------------------------

  A._idx = 0;
  A._nodes = {};
  A._scrapeId = 0;
  // Kept by idx for the pressing half, never returned: a list button's list and direction, and a
  // row item's row index and text as scraped (a row element is reused for other rows, M7); a
  // dropdown's options and its choices' data titles as scraped (the pick's guard).
  A._listOf = {};
  A._rowOf = {};
  A._choicesOf = {};

  A.stamp = function (node) { node.setAttribute(A.ATTR, String(++A._idx)); A._nodes[A._idx] = node; return A._idx; };
  A.el = function (node, f) {
    var o = { idx: node ? A.stamp(node) : ++A._idx, text: '', value: '', controlType: '', kind: '',
              clickable: false, level: 0, live: '', disabled: false, options: null };
    for (var k in f) if (f.hasOwnProperty(k)) o[k] = f[k];
    return o;
  };
  A.button = function (node, text, extra) {
    var f = { kind: 'button', clickable: true, text: text, disabled: A.isOff(node) };
    if (extra) for (var k in extra) if (extra.hasOwnProperty(k)) f[k] = extra[k];
    return A.el(node, f);
  };

  // A key's <path>: the heading above, the label, and a count when that pair repeats.
  A.path = function (label) {
    var p = A._heading + '/' + label;
    var n = (A._paths[p] || 0) + 1;
    A._paths[p] = n;
    return n > 1 ? p + '#' + n : p;
  };

  // ---------------------------------------------------------------------------------
  // part mapping
  // ---------------------------------------------------------------------------------

  // Each handler reads its part and everything inside it, pushing items through A.push.
  A.PARTS = {};

  // Left out, with everything inside it: the panel's own Reduce, Extend and Close.
  A.PARTS.panel_header = function () {};

  // Left out, with everything inside them: Weather's cloud and wind layer editor, the two layer
  // tools (weather_tool: an altitude scale with a bar per layer, worked by dragging, and a button
  // per layer) and the layer detail sections shown for a selected layer (weather_clouds,
  // weather_winds). It is a drawing worked by dragging, which one click() cannot do (TBAR-2); the
  // owner's decision of 2026-12-16 (TBAR-8).
  A.PARTS.weather_tool = function () {};
  A.PARTS.weather_clouds = function () {};
  A.PARTS.weather_winds = function () {};

  // Left out, with everything inside it: Weather's Settings section (precipitation, snow depth,
  // lightning, temperature, pressure and their altitude reference). The owner's decision of
  // 2026-12-17 (TBAR-8): the panel is offered for the time and a weather preset.
  A.PARTS.weather_settings = function () {};

  // Left out by NAME, each inside one part only (TBAR-8, the same decision): the four buttons
  // beside Weather's preset list (Quick Save, Save, Settings, Trash: they save, rename and delete
  // the pilot's own presets through pop-ups the reader does not read), and the "Show 3D thermal"
  // line under the Settings section. The part is the element's own (A.ownerPart): the same name
  // anywhere else is read. And in Basic controls (TBAR-17) the settings button beside each device
  // and each preset line, which opens a menu nobody has pressed an entry of.
  A.LEFT_OUT_IN = {
    flight_conditions_weather: { IconButton_Squared_QuickSave: 1, IconButton_Squared_Save: 1,
                                 IconButton_Squared_Settings: 1, IconButton_Squared_Trash: 1 },
    panel_weather_custom: { Settingline_3DThermal: 1 },
    controls_device: { IconButton_Squared_Settings: 1 },
    controls_preset: { IconButton_Squared_Settings: 1 }
  };
  A.isLeftOut = function (el) {
    var name = el.getAttribute('name');
    if (!name) return false;
    var names = A.LEFT_OUT_IN[A.partName(A.ownerPart(el))];
    return !!(names && names.hasOwnProperty(name));
  };

  // Left out, with everything inside it: the "24h history" of Weather's Live tab (TBAR-8; the
  // owner's decision of 2026-12-17, measured that day). Its bar of hours is worked by dragging a
  // pointer along it, and its "Live" switch only says the pointer stands at the present: the
  // reader has no way to move the pointer, and reads neither.
  A.PARTS.flight_conditions_history = function () {};

  // A status row of Weather's Live tab ("Traffic of the past 24 hrs", "Weather of the past 24 hrs",
  // "Live players"): a title and one of two icons, a tick ([name=On]) or a cross ([name=Off]),
  // with nothing to press. ONE plain line that says the state the icon shows: "<title>: on" or
  // "<title>: off"; the title alone when neither icon or both are shown (never a guess). Its key
  // is its place among the rows, so the window changes the line's text in place when the state
  // changes. A row with no title reads like any part the reader does not know.
  A.PARTS.flight_conditions_live_listitem = function (el) {
    var t = el.querySelector('[name=Title]');
    var title = t && !A.isHidden(t) ? A.textOf(t) : '';
    if (!title) { A.walkChildren(el, false); return; }
    var state = A.rowState(el);
    A.push(A.el(el, { kind: 'static', text: title + (state ? ': ' + state : ''), key: 'status:' + (++A._statusRows) }));
  };

  // Left out, with everything inside them, in Basic controls (TBAR-17), the owner's decision of
  // 2026-12-16: the assignment browser (controls_content: the categories, the search and the list
  // of assignments; controls_description; controls_details and controls_curves, shown from the
  // browser and from a device's menu), which the pilot does not need here and which the sim's own
  // settings menu offers with the sim's narration; and the settings menus of a device and of a
  // preset line (a tooltip_buttons part inside controls_settings), with their settings buttons
  // (by name, A.LEFT_OUT_IN), since nobody has pressed a menu entry and what one opens is not
  // known. Only a tooltip_buttons inside controls_settings is left out: Communication has one of
  // its own, read as any part (a handler returning false leaves the part to the walk, A.walk).
  A.PARTS.controls_content = function () {};
  A.PARTS.controls_description = function () {};
  A.PARTS.controls_details = function () {};
  A.PARTS.controls_curves = function () {};
  A.PARTS.tooltip_buttons = function (el) {
    if (!A.closestPart(el.parentElement, 'controls_settings')) return false;
  };

  // A switch (M1): checked from manipulator.isToggled.
  A.PARTS.toggleelement = function (el) {
    A.push(A.el(el, { controlType: 'checkbox', text: A.labelFor(el),
                      value: A.manip(el).isToggled ? 'true' : 'false', disabled: A.isOff(el) }));
  };

  // The decimals a value is written with, at most 4. A shown text counts every digit it shows
  // ("0.00" -> 2, "29.92" -> 2, "59" -> 0), after its last point or comma, since a box may write its
  // decimals with either ("29,92" -> 2; not measured in the sim); a number counts its own
  // (0.04016077 -> 4, 2.7 -> 1, 1 -> 0).
  A.MAX_DECIMALS = 4;
  A.decimalsOf = function (v) {
    var shown = typeof v !== 'number';
    var s = shown ? A.norm(v) : (isFinite(v) ? v.toFixed(10) : '');
    var dot = shown ? Math.max(s.lastIndexOf('.'), s.lastIndexOf(',')) : s.indexOf('.');
    if (dot < 0) return 0;
    var frac = s.slice(dot + 1).replace(/\D.*$/, '');
    if (!shown) frac = frac.replace(/0+$/, '');
    return Math.min(frac.length, A.MAX_DECIMALS);
  };
  // A number rounded to d decimals, without float noise or an exponent. mode: 'up', 'down' or round.
  A.roundTo = function (v, d, mode) {
    var p = Math.pow(10, d), x = v * p;
    x = mode === 'up' ? Math.ceil(x - 1e-6) : mode === 'down' ? Math.floor(x + 1e-6) : Math.round(x);
    return Number((x / p).toFixed(d));
  };

  // The slider's own step as the grid of a slider with a number box showing d decimals: its
  // decimals and the step, or null. Only a step coarser than 10^-d that is a plain number of at
  // most d decimals, with the slider's minimum and value plain too and the value on the grid
  // (Weather's steps and values are noisy floats, and keep the box's decimals).
  A.ownGrid = function (own, lo, v, d) {
    if (typeof own !== 'number' || !isFinite(own) || isNaN(lo) || isNaN(v)) return null;
    if (own <= Math.pow(10, -d) + 1e-9) return null;
    var ds = A.decimalsOf(own);
    if (ds > d) return null;
    var nums = [own, lo, v];
    for (var i = 0; i < nums.length; i++) if (Math.abs(nums[i] - A.roundTo(nums[i], ds)) > 1e-9) return null;
    var k = (v - lo) / own;
    return Math.abs(k - Math.round(k)) < 1e-6 ? { d: ds, step: A.roundTo(own, ds) } : null;
  };

  // A slider's own numbers (M2), read as the page holds them (only a SET on the Camera panel is
  // converted, A.cameraValue), and written as plain decimals a screen reader can say, on a grid the
  // window's range snaps to: min + k x step holds the value.
  //   With a number box: d = the decimals the box shows (input.value); the value rounded to d, the
  //   minimum rounded up and the maximum down to d, the step 10^-d, the value kept within them.
  //   But where the slider's own step is coarser than that and holds the slider's value
  //   (A.ownGrid), the grid is the slider's own: Camera's Freelook Speed steps by 1 while its box
  //   shows "45.56" (M2), and an arrow key in the window must move what the sim's slider moves.
  //   Without one: d = the decimals of the slider's own step; value, minimum and maximum rounded to
  //   d, the step rounded to d and never below 10^-d.
  A.range = function (slider, label, input) {
    var m = A.manip(slider), c = m.calculator || {};
    var f = { controlType: 'range', text: label, value: '', disabled: A.isOff(slider) };
    var v = typeof m.m_nValue === 'number' ? m.m_nValue : NaN;
    var lo = typeof c.MinValue === 'number' ? c.MinValue : NaN, hi = typeof c.MaxValue === 'number' ? c.MaxValue : NaN;
    var d, step;
    if (input) {
      d = A.decimalsOf(String(input.value == null ? '' : input.value));
      step = Number(Math.pow(10, -d).toFixed(d));
      var own = A.ownGrid(c.Step, lo, v, d);
      if (own) { d = own.d; step = own.step; }
      if (!isNaN(lo)) f.min = A.roundTo(lo, d, 'up');
      if (!isNaN(hi)) f.max = A.roundTo(hi, d, 'down');
    } else {
      d = typeof c.Step === 'number' ? A.decimalsOf(c.Step) : 0;
      var least = Number(Math.pow(10, -d).toFixed(d));
      step = typeof c.Step === 'number' ? Math.max(A.roundTo(c.Step, d), least) : least;
      if (!isNaN(lo)) f.min = A.roundTo(lo, d);
      if (!isNaN(hi)) f.max = A.roundTo(hi, d);
    }
    f.step = step;
    if (!isNaN(v)) {
      var r = A.roundTo(v, d);
      if (f.min !== undefined && r < f.min) r = f.min;
      if (f.max !== undefined && r > f.max) r = f.max;
      f.value = String(r);
    }
    return A.el(slider, f);
  };

  // A slider with its number box (M2, M3) is ONE item, the slider as a range: the box beside it is
  // a second way to set the same number and is not read (the owner's decision of 2026-12-17: a
  // slider where the sim shows a slider, never the same setting twice). The box still gives the
  // range its decimals (A.range). Only a block that shows no slider reads its box, stamped on its
  // input (a set is input.value plus a change event); the input keeps the label it was read with,
  // for the sentence that says a typed number was refused (A.refuseTyped).
  A.PARTS.sliderblock = function (el) {
    var label = A.labelFor(el);
    var slider = el.querySelector('[resource-path$="/sliderelement.uxml"]');
    var box = el.querySelector('[resource-path$="/textbox.uxml"]');
    var input = box && !A.isHidden(box) ? box.querySelector('input') : null;
    if (slider && !A.isHidden(slider)) {
      var range = A.range(slider, label, input);
      if (A.isOff(el)) range.disabled = true;
      A.push(range);
    } else if (input) {
      input.__simPanelLabel = label;
      A.push(A.el(input, { controlType: 'text', text: label, value: String(input.value == null ? '' : input.value),
                           disabled: A.isOff(box) || A.isOff(el) }));
    }
  };

  // A slider on its own, read as a range. In the time block it is the local time's minute of the day
  // (0 to 1439, M9), and it is read as ONE text box instead, stamped on the slider: the time as
  // 24-hour hours and minutes ("03:04"), set by typing a time (A.setTime). Its value is the minute
  // of the block's own CLOCK (A.clockMinute), and the slider's own minute only where the block
  // holds no clock: the page moves the slider's handle only when the clock's minute changes, so
  // after a set the sim did not take the handle holds the typed minute, and the window sends no
  // Enter on a text equal to the box's value. The window sets it on Enter only (commit 'enter'):
  // the clock runs on, and a second set when the pilot leaves the box would set it back to the
  // typed time. The block's title as read now is kept on the slider for the read-back after a set.
  A.TIME_LABEL = 'Local time, hours and minutes';
  A.TIME_HINT = 'Press Enter to set it.';
  A.PARTS.sliderelement = function (el) {
    if (!A.timeBlock(el)) { A.push(A.range(el, A.labelFor(el))); return; }
    el.__simPanelTitle = A._heading;
    var m = A.clockMinute(el);
    if (m === null) m = A.sliderMinute(el);
    A.push(A.el(el, { controlType: 'text', text: A.TIME_LABEL, value: isNaN(m) ? '' : A.hhmm(m), disabled: A.isOff(el),
                      commit: 'enter', commitHint: A.TIME_HINT }));
  };

  // The time slider's own minimum and maximum: its calculator's, else 0 and 1439.
  A.sliderBounds = function (slider) {
    var c = A.manip(slider).calculator || {};
    return [typeof c.MinValue === 'number' ? c.MinValue : 0, typeof c.MaxValue === 'number' ? c.MaxValue : 1439];
  };
  // The time slider's whole minute: m_nValue rounded, kept within its bounds; NaN when it is no number.
  A.sliderMinute = function (slider) {
    var v = A.manip(slider).m_nValue;
    if (typeof v !== 'number' || !isFinite(v)) return NaN;
    var b = A.sliderBounds(slider);
    return Math.min(Math.max(Math.round(v), b[0]), b[1]);
  };
  // The minute of the local day the time block's clock shows, or null when it cannot be told: the
  // block's own data, currentTimeData.localTime.value (M9), the seconds of the local day.
  A.clockMinute = function (slider) {
    var data = A.manip(A.timeBlock(slider)).currentTimeData;
    var s = data && data.localTime ? data.localTime.value : null;
    return typeof s === 'number' && isFinite(s) && s >= 0 ? Math.floor(s / 60) : null;
  };
  // A minute of the day as 24-hour "HH:MM".
  A.hhmm = function (minute) {
    var h = Math.floor(minute / 60), m = minute % 60;
    return (h < 10 ? '0' : '') + h + ':' + (m < 10 ? '0' : '') + m;
  };

  // A dropdown (M4) is ONE select: every choice in list order, and its current choice as the value.
  // Nothing inside the dropdown is read again, open or closed.
  // The value is ALWAYS one of the options, the very same string, whenever the current choice can
  // be told (A.dropdownCurrent): the window marks the option that equals the value, and with none
  // equal its list would stand on the first choice, one arrow key away from a pick nobody meant.
  // Only when it cannot be told is the value the text the dropdown shows.
  // The options and every choice's payload.title as scraped are kept by idx for the pick.
  // Weather's preset list shows no label of its own, and would read by its element's name,
  // "Dropdown": it is named in the reader's own words (the owner's decision of 2026-12-17), and
  // found by the part it sits in, never by a name (TBAR-3).
  A.PRESET_LABEL = 'Weather preset';
  A.PARTS.dropdown = function (el) {
    var texts = A.dropdownTexts(el), options = A.dropdownOptions(el, texts);
    var cur = A.dropdownCurrent(el, texts);
    var label = A.partName(A.ownerPart(el)) === 'flight_conditions_weather' ? A.PRESET_LABEL : A.labelFor(el);
    var item = A.el(el, { controlType: 'select', text: label, value: cur >= 0 ? options[cur] : A.dropdownShown(el),
                          options: options, disabled: A.isOff(el) });
    A._choicesOf[item.idx] = { options: options.slice(0), titles: A.dropdownTitles(el) };
    A.push(item);
  };
  A.dropdownData = function (el) { return (A.manip(el).m_virtualFetcher || {}).m_arrayData || []; };
  // Each choice's payload.title in the dropdown's data, in order.
  A.dropdownTitles = function (el) {
    var data = A.dropdownData(el), out = [];
    for (var i = 0; i < data.length; i++) out.push(String((data[i] && data[i].payload && data[i].payload.title) || ''));
    return out;
  };
  // The text the dropdown shows as its choice: its [name=Title] outside its list.
  A.dropdownShown = function (el) {
    var titles = el.querySelectorAll('[name=Title]');
    for (var i = 0; i < titles.length; i++) {
      if (A.insideNamed(titles[i], 'List', el)) continue;
      return A.textOf(titles[i]);
    }
    return '';
  };
  // Each choice's text, in list order: as its row shows it while the row is in the page, and as its
  // row last showed it once the row has left (the list is windowed, M7, and a row that scrolled out
  // would otherwise fall back to the data's title, a translation key for the sim's own choices).
  // The data's title only for a choice never seen. What a row showed is kept on the dropdown's
  // element, by the choice's index AND its payload.title together, so a list whose data changed
  // never reads a choice with another choice's text.
  A.dropdownTexts = function (el) {
    var rows = {}, wrappers = el.querySelectorAll('[data-virtual-list-index]');
    for (var w = 0; w < wrappers.length; w++) {
      var t = wrappers[w].querySelector('[name=Title]');
      var shown = A.textOf(t || wrappers[w], true);
      if (shown) rows[wrappers[w].getAttribute('data-virtual-list-index')] = shown;
    }
    var seen = el.__simPanelChoiceTexts || (el.__simPanelChoiceTexts = {});
    var titles = A.dropdownTitles(el), out = [];
    for (var j = 0; j < titles.length; j++) {
      var key = j + '\n' + titles[j];
      if (rows.hasOwnProperty(String(j))) seen[key] = rows[String(j)];
      out.push(seen.hasOwnProperty(key) ? seen[key] : A.norm(titles[j]));
    }
    return out;
  };
  // Every choice in list order, " (unavailable)" after a disabled one. The window posts a choice by
  // its option string and the pick finds it by that string (A.pickCheck), so every string names
  // ONE choice: choices that show the same text are numbered in list order ("Storm 1", "Storm 2"),
  // as A.numberNamed numbers buttons, skipping a number that would give another choice's own text.
  A.dropdownOptions = function (el, texts) {
    var data = A.dropdownData(el), opts = [], count = {}, seen = {}, j;
    for (j = 0; j < data.length; j++) count['$' + texts[j]] = (count['$' + texts[j]] || 0) + 1;
    for (j = 0; j < data.length; j++) {
      var p = (data[j] && data[j].payload) || {}, t = texts[j];
      if (count['$' + t] > 1) {
        var numbered;
        do { seen['$' + t] = (seen['$' + t] || 0) + 1; numbered = t + ' ' + seen['$' + t]; } while (count['$' + numbered]);
        t = numbered;
      }
      opts.push(t + (p.disabled ? ' (unavailable)' : ''));
    }
    return opts;
  };
  // The current choice's index in the dropdown's data, or -1 when it cannot be told. The data says
  // it twice (M4, and both captured Weather pages): the dropdown's own manipulator.m_currentItemIdx
  // and payload.selected on one choice. Both the same, or only one of them there: that choice,
  // whatever text the dropdown shows. The two naming different choices: the one whose text the
  // dropdown shows, else the dropdown's own. Neither there: the one choice whose text the dropdown
  // shows. Also asked by the pick ("already the choice", A.pickCheck), so the two always agree.
  A.dropdownCurrent = function (el, texts) {
    var data = A.dropdownData(el), n = data.length, cur = -1, sel = -1, marked = 0, i;
    var own = A.manip(el).m_currentItemIdx;
    if (typeof own === 'number' && own >= 0 && own < n && Math.floor(own) === own) cur = own;
    for (i = 0; i < n; i++) if (data[i] && data[i].payload && data[i].payload.selected) { sel = i; marked++; }
    if (marked !== 1) sel = -1;
    if (cur >= 0 && (sel < 0 || sel === cur)) return cur;
    if (cur < 0 && sel >= 0) return sel;
    var shown = A.dropdownShown(el);
    if (cur >= 0) return shown && texts[sel] === shown && texts[cur] !== shown ? sel : cur;
    var hit = -1, hits = 0;
    if (shown) for (i = 0; i < n; i++) if (texts[i] === shown) { hit = i; hits++; }
    return hits === 1 ? hit : -1;
  };
  A.insideNamed = function (el, name, stop) {
    for (var n = el.parentElement; n && n !== stop; n = n.parentElement) if (n.getAttribute('name') === name) return true;
    return false;
  };

  // A previous/next block (M5): two buttons that say the block's value, never a select (its setter
  // is the panel's own, and nothing says it tells the sim).
  // A Basic controls preset line's block is read by its line's title (A.PARTS.controls_preset).
  A.PARTS.switchblocklight = function (el) {
    if (el.__simPanelPresetScrape === A._scrapeId) { A.presetBlock(el, el.__simPanelPresetTitle); return; }
    A.stepButtons(el, A.labelFor(el), ' ');
  };
  A.blockValue = function (el) { return A.textOf(el, false, function (c) { return A.partName(c) === 'switchelement'; }); };
  // A value with a word after it: "<value>, <mark>"; the one alone when the other is empty.
  A.marked = function (value, mark) { return value && mark ? value + ', ' + mark : value || mark || ''; };
  // The one place a block's two buttons are built: "<label><sep><value>, previous" and "…, next"
  // ("<label>, previous" with no value shown), stamped on its arrows, a hidden arrow left out.
  // mark: a word said after the value (a preset line's "locked"), or nothing.
  A.stepButtons = function (el, label, sep, mark) {
    var value = A.marked(A.blockValue(el), mark);
    var left = el.querySelector('[name=Switch_Left]'), right = el.querySelector('[name=Switch_Right]');
    var p = A.path(label), base = label + (value ? sep + value : '');
    if (left && !A.isHidden(left)) A.push(A.button(left, base + ', previous', { key: 'step-prev:' + p, announceChange: true }));
    if (right && !A.isHidden(right)) A.push(A.button(right, base + ', next', { key: 'step-next:' + p, announceChange: true }));
  };

  // A Basic controls preset line (TBAR-18): its title ("Airplanes controls (4)", claimed, so it is
  // read neither again nor as a heading) and its previous/next block, whose choices are the block's
  // manipulator.datas. One arrow press LOADS the neighboring preset in the sim at once (the sim's
  // SwitchPreset, then LoadPreset), and the list wraps (bLoop): never a choice list, whose pick
  // would step through and load every preset on the way. More than one choice, or datas no array
  // (never hide a control on doubt): "<title>: <value>, previous" and "…, next". One choice or
  // none: one text line "<title>: <value>", as a press would load the same preset again. A line
  // with no title text, or no block, is read as any part.
  // A preset the sim shows its lock icon on reads "<value>, locked" (the owner's decision of
  // 2026-12-18). Measured (M17): the icon is the element named Locked in the line's block, shown
  // on None and on the sim's own presets; it is no visualFlag, and the arrows stay pressable.
  A.PARTS.controls_preset = function (el) {
    var title = null, titles = el.querySelectorAll('[name=Title]'), i;
    for (i = 0; i < titles.length && !title; i++) if (A.ownerPart(titles[i]) === el && !A.isHidden(titles[i])) title = titles[i];
    var text = title ? A.textOf(title) : '';
    var blocks = el.querySelectorAll('[resource-path$="/switchblocklight.uxml"]'), block = null;
    for (i = 0; i < blocks.length && !block; i++) if (!A.isHidden(blocks[i])) block = blocks[i];
    if (text && block) {
      A.claim(title);
      block.__simPanelPresetScrape = A._scrapeId;
      block.__simPanelPresetTitle = text;
    }
    A.walkChildren(el, false);
  };
  A.isArray = function (x) { return Object.prototype.toString.call(x) === '[object Array]'; };
  A.presetLocked = function (block) {
    var icons = block.querySelectorAll('[name=Locked]');
    for (var i = 0; i < icons.length; i++) if (A.ownerPart(icons[i]) === block && !A.isHidden(icons[i])) return true;
    return false;
  };
  A.presetBlock = function (el, title) {
    var datas = A.manip(el).datas, mark = A.presetLocked(el) ? 'locked' : '';
    if (A.isArray(datas) && datas.length <= 1) {
      var value = A.marked(A.blockValue(el), mark);
      A.push(A.el(el, { kind: 'static', text: title + (value ? ': ' + value : '') }));
      return;
    }
    A.stepButtons(el, title, ': ', mark);
  };

  // A tab: a texttab part, or a part in an element named Tabs.
  A.isTab = function (el) {
    return A.partName(el) === 'texttab' || !!(A.partName(el) && el.parentElement && el.parentElement.getAttribute('name') === 'Tabs');
  };

  // A text button, or a tab when it sits in a tab row. With no text: named by M11.
  A.textButton = function (el) {
    var text = A.textOf(el), named = false;
    if (!text) { text = A.iconName(el); named = true; }
    var item = A.button(el, text + (A.isSelected(el) ? ' (selected)' : ''), A.isTab(el) ? { kind: 'tab' } : null);
    if (named) A._byName.push(item);
    A.push(item);
  };

  // A previous/next arrow on its own (not in a switchblocklight, which reads its pair itself): the
  // paging arrows of a row that holds tabs (Communication's COM tabs) read "Tabs, previous" and
  // "Tabs, next"; any other pair "Previous" and "Next". "Holds tabs": the part the arrow sits in
  // holds a tab.
  A.PARTS.switchelement = function (el) {
    var left = el.getAttribute('name') === 'Switch_Left';
    var holder = A.ownerPart(el), tabs = false;
    if (holder) {
      var all = holder.getElementsByTagName('*');
      for (var i = 0; i < all.length && !tabs; i++) tabs = A.isTab(all[i]);
    }
    A.push(A.button(el, tabs ? (left ? 'Tabs, previous' : 'Tabs, next') : (left ? 'Previous' : 'Next')));
  };
  A.PARTS.textbutton_small = A.textButton;
  A.PARTS.texttab = A.textButton;
  A.PARTS.textbutton_small_value = A.textButton;

  // An icon button, named from its text, else by M11. The time block's Less and More step the time
  // and say it: "Time 3:04 AM, less".
  A.iconButton = function (el) {
    var n = el.getAttribute('name');
    if (A.timeBlock(el) && (n === 'IconButton_Squared_Less' || n === 'IconButton_Squared_More')) {
      var less = n === 'IconButton_Squared_Less', block = A.timeBlock(el);
      // One path for the block's two buttons, as for a previous/next block's.
      if (block.__simPanelPathScrape !== A._scrapeId) { block.__simPanelPathScrape = A._scrapeId; block.__simPanelPath = A.path(A._heading); }
      var p = block.__simPanelPath;
      A.push(A.button(el, A._heading + ' ' + A.localTime(el) + (less ? ', less' : ', more'),
                      { key: (less ? 'step-less:' : 'step-more:') + p, announceChange: true }));
      return;
    }
    A.textButton(el);
  };
  A.PARTS.iconbutton_squared = A.iconButton;
  A.PARTS.iconbutton_rounded = A.iconButton;

  A.timeBlock = function (el) { return A.closestPart(el, 'flight_conditions_time'); };
  // The local time as the time block shows it: the rendered texts inside its [name=Time] element.
  // In the sim that ends in the zone (measured 2026-12-17: "3:30 PM UTC+1", which the owner heard
  // and kept); the captured Custom tab renders the time alone there ("3:04 AM").
  A.localTime = function (el) {
    var t = A.timeBlock(el).querySelector('[name=Time]');
    if (!t) return '';
    var inner = '';
    for (var i = 0; i < t.children.length; i++) if (!A.isHidden(t.children[i])) inner += ' ' + A.textOf(t.children[i]);
    return A.norm(inner) || A.textOf(t);
  };

  // An accordion header (Camera's view groups): a button that says whether its group is open.
  A.PARTS.accordion_empty = function (el) {
    var t = el.querySelector('[name=Title]');
    var title = t ? A.textOf(t) : A.textOf(el);
    A.push(A.button(el, title + (A.manip(el).isWrapped ? ' (collapsed)' : ' (expanded)')));
  };

  // A settingline* part holding a control is that control's label: its text goes with the control,
  // and only its controls are read. One holding none (Camera's view row) reads like any other part.
  A.settingLine = function (el) {
    if (!A.holdsClickable(el)) return false;
    A.walkChildren(el, true);
    return true;
  };

  // ---------------------------------------------------------------------------------
  // lists that hold more rows than the DOM (M7)
  // ---------------------------------------------------------------------------------

  // The rows of a virtual list in the DOM: its own [data-virtual-list-index] wrappers that hold a
  // part and do not carry the class "hide". Returns [first index, last index, how many], or null.
  A.domRows = function (list) {
    var ws = list.querySelectorAll('[data-virtual-list-index]'), lo = -1, hi = -1, count = 0;
    for (var i = 0; i < ws.length; i++) {
      var w = ws[i];
      if (A.closestTag(w, 'VIRTUAL-LIST-V2') !== list) continue;
      if ((' ' + (w.className || '') + ' ').indexOf(' hide ') >= 0) continue;
      if (!w.querySelector('[resource-path]')) continue;
      var n = parseInt(w.getAttribute('data-virtual-list-index'), 10);
      if (isNaN(n)) continue;
      if (lo < 0 || n < lo) lo = n;
      if (n > hi) hi = n;
      count++;
    }
    return lo < 0 ? null : [lo, hi, count];
  };
  A.closestTag = function (el, tag) {
    for (var n = el.parentElement; n; n = n.parentElement) if (n.tagName === tag) return n;
    return null;
  };
  // A list's name for its keys: its label, else the nearest named element it sits in ("Accordions").
  A.listLabel = function (list) {
    for (var n = list; n && n !== A._rootEl; n = n.parentElement) {
      var nm = n.getAttribute && n.getAttribute('name');
      if (nm) return A.words(nm);
    }
    return '';
  };

  // A list holding rows the DOM lacks gets "Earlier rows" before its rows and "Later rows" after
  // them; a press on one (the pressing half) scrolls the list. Not page elements: an idx each, and
  // the list kept by idx.
  A.virtualList = function (list) {
    var total = typeof list.getTotalDataSize === 'function' ? list.getTotalDataSize() : 0;
    var rows = A.domRows(list);
    if (!rows || !(total > rows[1] - rows[0] + 1)) { A.walkChildren(list, false); return; }
    var p = A.path(A.listLabel(list));
    var span = ' (showing ' + (rows[0] + 1) + ' to ' + (rows[1] + 1) + ' of ' + total + ')';
    var earlier = A.el(null, { kind: 'button', clickable: true, text: 'Earlier rows' + span, key: 'rows-earlier:' + p,
                               announceChange: true, disabled: rows[0] === 0 });
    A._listOf[earlier.idx] = { list: list, dir: 'earlier' };
    A.push(earlier);
    A.walkChildren(list, false);
    var later = A.el(null, { kind: 'button', clickable: true, text: 'Later rows' + span, key: 'rows-later:' + p,
                             announceChange: true, disabled: rows[1] === total - 1 });
    A._listOf[later.idx] = { list: list, dir: 'later' };
    A.push(later);
  };

  // ---------------------------------------------------------------------------------
  // the walk
  // ---------------------------------------------------------------------------------

  // Every item goes through here: a row item's row index and the text its element shows (A.shownText,
  // before state words and numbering) are kept by idx, and each item notes the heading it sits under
  // (for numbering; dropped before the items are returned).
  A.push = function (item) {
    if (A._row !== null) {
      var node = A._nodes[item.idx];
      A._rowOf[item.idx] = { index: A._row, text: node ? A.shownText(node) : item.text };
    }
    item.__heading = A._heading;
    A._els.push(item);
  };

  // The clock a text line is: 'Time' or 'TimeUTC', else ''. The two clocks of the Custom tab's time
  // block hold their text themselves ([name=Time], [name=TimeUTC]); the Live tab's, in its
  // calendar block, hold it in a child element. So: the nearest named element at or above the
  // line's own, inside one of those two blocks.
  A.clockName = function (el) {
    var block = A.timeBlock(el) || A.closestPart(el, 'flight_conditions_calendar');
    for (var n = el; block && n && n !== block; n = n.parentElement) {
      var name = n.getAttribute('name');
      if (name) return name === 'Time' || name === 'TimeUTC' ? name : '';
    }
    return '';
  };

  // consume: inside a settingline's label or a button's text, the texts are already read.
  A.walkChildren = function (el, consume) {
    for (var i = 0; i < el.children.length; i++) A.walk(el.children[i], consume);
  };

  A.walk = function (el, consume) {
    if (!el || el.nodeType !== 1 || A.SKIP_TAGS[el.tagName.toLowerCase()]) return;
    if (A.isHidden(el) || A.isClaimed(el) || A.isLeftOut(el)) return;

    var savedRow = A._row;
    var vli = el.getAttribute('data-virtual-list-index');
    if (vli !== null && !isNaN(parseInt(vli, 10))) A._row = parseInt(vli, 10);
    try {
      var part = A.partName(el);
      // A handler that returns false leaves the part to be read as any part it has no handler for.
      if (part && A.PARTS.hasOwnProperty(part) && A.PARTS[part](el) !== false) return;
      if (part.indexOf('settingline') === 0 && A.settingLine(el)) return;
      if (el.tagName === 'VIRTUAL-LIST-V2') { A.virtualList(el); return; }

      // Anything else: a clickable element is a button named from its own text (a clickable inside
      // it is read on its own), else from its name attribute.
      if (A.isClickable(el)) {
        var text = A.textOf(el, false, A.isClickable), named = false;
        if (!text) { text = A.iconName(el); named = true; }
        var item = A.button(el, text + (A.isSelected(el) ? ' (selected)' : ''));
        if (named) A._byName.push(item);
        A.push(item);
        A.walkChildren(el, true);
        return;
      }
      if (consume) { A.walkChildren(el, true); return; }

      if (A.isSectionTitle(el) || A.isPresetsTitle(el)) {
        var h = A.textOf(el);
        if (h) { A.push(A.el(el, { kind: 'heading', level: 2, text: h })); A._heading = h; }
        return;
      }
      // An element holding text itself is one line with everything rendered inside it ("UTC+2"
      // "3:04 AM"), unless a clickable sits inside it.
      if (A.ownText(el) && !A.holdsClickable(el)) {
        var line = A.textOf(el);
        if (line) {
          // The two clocks get a key: their text changes every minute, and the window keeps a
          // keyed line's node and changes its text in place, where a line known by its text alone
          // is taken away and built again.
          var clock = A.clockName(el);
          if (clock) A.push(A.el(el, { kind: 'static', text: line, key: 'clock:' + clock }));
          else A.push(A.el(el, { kind: 'static', text: line }));
        }
        return;
      }
      A.walkChildren(el, false);
    } finally {
      A._row = savedRow;
    }
  };

  // Buttons named from their part or icon (M11) that share a name under one heading are numbered
  // in DOM order (two "Add" buttons under one heading read "Add 1" and "Add 2").
  A.numberNamed = function (byName) {
    var count = {}, seen = {}, i, k;
    for (i = 0; i < byName.length; i++) { k = byName[i].__heading + '\n' + byName[i].text; count[k] = (count[k] || 0) + 1; }
    for (i = 0; i < byName.length; i++) {
      k = byName[i].__heading + '\n' + byName[i].text;
      if (count[k] > 1) {
        seen[k] = (seen[k] || 0) + 1;
        var sel = / \(selected\)$/.test(byName[i].text);
        var base = byName[i].text.replace(/ \(selected\)$/, '');
        byName[i].text = base + ' ' + seen[k] + (sel ? ' (selected)' : '');
      }
    }
  };

  A.collect = function () {
    A._idx = 0;
    A._nodes = {};
    A._listOf = {};
    A._rowOf = {};
    A._choicesOf = {};
    A._scrapeId++;
    A._els = [];
    A._byName = [];
    A._heading = '';
    A._paths = {};
    A._row = null;
    A._statusRows = 0;

    var stale = document.querySelectorAll('[' + A.ATTR + ']');
    for (var s = 0; s < stale.length; s++) stale[s].removeAttribute(A.ATTR);

    var root = A.root();
    A._rootEl = root;
    A.walk(root, false);
    A.numberNamed(A._byName);

    // A label is claimed by its control only when the control is reached, after the walk may have
    // read it as a line ("Live Weather" comes before its switch): drop those lines now.
    // The items left are numbered again from 1, so the idx run has no gap.
    var out = [], nodes = {}, listOf = {}, rowOf = {}, choicesOf = {};
    for (var i = 0; i < A._els.length; i++) {
      var e = A._els[i], node = A._nodes[e.idx];
      if (e.kind === 'static' && node && A.isClaimedWithin(node)) { node.removeAttribute(A.ATTR); continue; }
      delete e.__heading;
      var idx = out.length + 1;
      if (node) { node.setAttribute(A.ATTR, String(idx)); nodes[idx] = node; }
      if (A._listOf[e.idx]) listOf[idx] = A._listOf[e.idx];
      if (A._rowOf[e.idx]) rowOf[idx] = A._rowOf[e.idx];
      if (A._choicesOf[e.idx]) choicesOf[idx] = A._choicesOf[e.idx];
      e.idx = idx;
      out.push(e);
    }
    A._nodes = nodes;
    A._listOf = listOf;
    A._rowOf = rowOf;
    A._choicesOf = choicesOf;
    A._idx = out.length;
    return out;
  };

  A.page = function () {
    var panel = document.querySelector('ui-panel');
    var infos = panel && panel.m_panelInfos;
    return infos && infos.panelID ? String(infos.panelID) : '';
  };

  // ---------------------------------------------------------------------------------
  // scrape, with the tablet reader's dirty gate
  // ---------------------------------------------------------------------------------

  A._dirty = true;
  A._everScraped = false;
  A._pollCount = 0;
  A._obs = null;
  A.OBSERVER_OPTS = { childList: true, subtree: true, characterData: true, attributes: true };
  A.FORCE_FULL_EVERY = 10;
  A._markDirty = function () { A._dirty = true; };

  // Sentences waiting for the next full pass, and their items. An alert item is what the shared
  // window speaks by itself, at once and once (PEFB-6): kind 'alert', live 'assertive'. It is not a
  // page element, so it takes idx 0 and leaves every page element's idx as it is; it stands first,
  // where the window's other readers put theirs. Its key is new for every sentence, so the same
  // words said again later are a new alert to the window (every sentence carries a "refused:" key,
  // the time's read-back too: the key only makes each sentence new).
  A._alerts = [];
  A._alertCount = 0;
  A.takeAlerts = function () {
    var out = [];
    for (var i = 0; i < A._alerts.length; i++) {
      out.push({ idx: 0, text: A._alerts[i], value: '', controlType: '', kind: 'alert', clickable: false, level: 0,
                 live: 'assertive', disabled: false, options: null, key: 'refused:' + (++A._alertCount) });
    }
    A._alerts = [];
    return out;
  };
  // A sentence to say: an alert item in the next full pass (a refused typed number or time, a
  // time's read-back).
  A.say = function (sentence) {
    A._alerts.push(sentence);
    A._dirty = true;
  };

  // Basic controls hides its preset lines while the sim loads (TBAR-19, measured, M17): after a
  // preset step and after a device press the presets section shows its loading part for about a
  // tenth of a second, and the element that holds the preset lines is hidden for as long. A pass
  // made then would hand over the panel with no preset line: the window would take the lines away,
  // the button just pressed among them, and build them anew one poll later, with the focus thrown
  // off that button and its read-back never spoken. So while that loading part is shown every
  // scrape answers unchanged, and the reader is marked dirty, so the first scrape after it is a
  // full pass. Never the first read (nothing is shown yet that could be lost), and for 3 seconds
  // at most: a loading mark that stays is then read as the panel shows it.
  // The loading part is found by structure (TBAR-3), as the presets' title is: a loading part that
  // is a direct child of an element named Presets inside a controls_settings part.
  A.HOLD_WHILE_LOADING_MS = 3000;
  A._loadingSince = 0;
  A.presetsLoading = function () {
    var all = document.querySelectorAll('[resource-path$="/loading.uxml"]');
    for (var i = 0; i < all.length; i++) {
      var p = all[i].parentElement;
      if (p && p.getAttribute('name') === 'Presets' && A.closestPart(p, 'controls_settings') && !A.isHidden(all[i])) return true;
    }
    return false;
  };
  A.holdWhileLoading = function () {
    if (!A.presetsLoading()) { A._loadingSince = 0; return false; }
    var now = new Date().getTime();
    if (!A._loadingSince) A._loadingSince = now;
    if (now - A._loadingSince >= A.HOLD_WHILE_LOADING_MS) return false;
    A._dirty = true;
    return true;
  };

  // The observer is disconnected around collect(): collect() stamps idx attributes itself, and an
  // observer left running would re-arm the dirty flag from the reader's own bookkeeping, so
  // "unchanged" could never fire. Every 10th poll is a full pass whatever the flag says.
  // While a paging press's rows load (A._holdUntil, set by clickElement), every scrape answers
  // unchanged; the reader is marked dirty then, so the first scrape after the hold is a full pass.
  // The first full pass after install hands the keyboard back (A.handBackKeyboard).
  // A sentence waiting to be said (A._alerts, A.say) goes out with the next full
  // pass, as alert items before the page's own, and the reader is marked dirty again, so the pass
  // after it is a full one without them: an alert is in exactly one pass.
  // While Basic controls loads its presets (A.holdWhileLoading), every scrape answers unchanged too.
  A.scrape = function () {
    try {
      if (A._holdUntil && new Date().getTime() < A._holdUntil) return JSON.stringify({ ok: true, unchanged: true });
      A._holdUntil = 0;
      if (A._everScraped && A.holdWhileLoading()) return JSON.stringify({ ok: true, unchanged: true });
      A._pollCount++;
      var first = !A._everScraped;
      var forceFull = first || (A._pollCount % A.FORCE_FULL_EVERY === 0);
      if (!A._dirty && !forceFull) return JSON.stringify({ ok: true, unchanged: true });
      A._dirty = false;
      var page = A.page(), els;
      if (A._obs) { try { A._obs.disconnect(); } catch (e1) {} }
      try { els = A.collect(); }
      finally { if (A._obs) { try { A._obs.observe(A.root(), A.OBSERVER_OPTS); } catch (e2) {} } }
      // Only a pass that succeeded counts as the first: after a throw the next pass is full again
      // and still hands the keyboard back.
      A._everScraped = true;
      if (first) A.handBackKeyboard();
      if (A._alerts.length) {
        els = A.takeAlerts().concat(els);
        A._dirty = true;
      }
      return JSON.stringify({ ok: true, page: page, elements: els });
    } catch (e) {
      // The flag was cleared before the pass that failed: the next scrape is a full pass again,
      // not "unchanged" until the 10th poll (a sentence waiting in A._alerts would wait as long).
      A._dirty = true;
      return JSON.stringify({ ok: false, error: String(e && e.message ? e.message : e) });
    }
  };

  // =================================================================================
  // THE ACTING HALF: clickElement, setValue, handBackKeyboard
  // =================================================================================
  //
  // A press goes into a running flight simulator. Every call below is one the measurements show
  // (docs/sim-toolbar.md, "Measured", M1 to M7) or a sequence worked out from the page's own code
  // and never run in the sim (the dropdown pick, marked UNMEASURED). The reader never focuses an
  // element and never sends a pointer sequence: a press is one el.click(). Every refusal returns
  // false having sent nothing; a refused typed number (A.refuseTyped) or typed time (A.setTime) is
  // also said, and so is the time read back after a time set.

  A._holdUntil = 0;
  A.HOLD_AFTER_PAGING_MS = 500;   // M7: a scroll's new rows are all in the DOM within 465 ms

  // The element an idx was stamped on, still in the page; null when it is gone. An item inside a
  // virtual list row must still sit in the row it was read in and show the text it showed then:
  // rows are reused for other rows (M7), so a press on a changed row could hit another row. A
  // changed row refuses, and marks the reader dirty so the next scrape is a full pass.
  A.target = function (idx) {
    var node = A._nodes[idx];
    if (!node || !document.documentElement.contains(node)) return null;
    var row = A._rowOf[idx];
    if (row) {
      var w = node;
      while (w && w.nodeType === 1 && w.getAttribute('data-virtual-list-index') === null) w = w.parentElement;
      var at = w && w.nodeType === 1 ? parseInt(w.getAttribute('data-virtual-list-index'), 10) : NaN;
      if (at !== row.index || A.shownText(node) !== row.text) { A._dirty = true; return null; }
    }
    return node;
  };

  // A press (M1): one el.click(), then the keyboard is handed back. Never on a field: a text box
  // is set by setValue, and a click on one could focus it.
  A.press = function (el) {
    el.click();
    A.handBackKeyboard();
  };
  A.isField = function (el) { return el.tagName === 'INPUT' || el.tagName === 'TEXTAREA'; };

  // clickElement(idx) -> boolean. A page element: one click() (a button, a tab, a switch, an
  // accordion header, a previous/next arrow of a switchblocklight (M5), the time's Less and More).
  // "Earlier rows" and "Later rows": the list's scrollToIndex(n) (M7). false, nothing sent, for a
  // missing, disabled or locked element. A Basic controls preset step may be held first (A.step):
  // true, and sent when the sim has answered the step before it.
  A.clickElement = function (idx) {
    try {
      if (A._listOf.hasOwnProperty(idx)) { A.dropHeldSteps(); return A.pageList(A._listOf[idx]); }
      var el = A.target(idx);
      if (!el || A.isOff(el) || A.isField(el)) return false;
      var line = A.presetLineOf(el);
      if (line) { A.step(el, line); return true; }
      A.dropHeldSteps();
      A.press(el);
      if (A.isWeatherTab(el)) A.startLiveWeatherReadBack();
      return true;
    } catch (e) {
      return false;
    }
  };

  // A Basic controls preset step waits for the sim's answer to the step before it (TBAR-20,
  // measured, M17). The block shows the neighboring preset with the click itself; the sim answers
  // 0.3 to 0.5 s later, when the line's data carries `active` on that preset, and the answer draws
  // the block again from the sim's state, so a click made in between is undone (three presses
  // 0.27 s apart ended two presets on, not three). So after the reader's own step a further step,
  // on any line, is HELD until the line stepped last shows its block's preset active (looked at
  // every 50 ms), for 2 seconds at most after that step was sent: a line the sim never answers for
  // holds no press for ever. Held steps go out in the order pressed, each ONE click (TBAR-2). A
  // first step is never held, whatever its line shows. A press of anything else drops the steps
  // still held, unsent and unsaid: the newer press is what the pilot wants (as a newer dropdown
  // pick replaces an older one, TBAR-9). A held step whose arrow is gone or switched off when its
  // turn comes, or whose click fails, is not sent, and neither are the steps held after it: said
  // once, in the words of the window's own dropped press
  // (CoherentSimToolbarClient.PressDroppedNotice).
  A.STEP_ANSWER_LOOK_MS = 50;
  A.STEP_ANSWER_WAIT_MS = 2000;
  A.STEP_NOT_PRESSED = 'Not pressed: the panel changed. Press it again.';
  A._step = null;        // the reader's last step: its line, its block, when it was sent
  A._stepHeld = [];      // steps pressed since and not yet sent, in order
  A._stepTimer = null;

  // The preset line an element is a previous/next arrow of (an element inside the block of a
  // controls_preset part in a controls_settings part); null for anything else.
  A.presetLineOf = function (el) {
    var block = A.closestPart(el.parentElement, 'switchblocklight');
    var line = block ? A.closestPart(block, 'controls_preset') : null;
    return line && A.closestPart(line, 'controls_settings') ? line : null;
  };
  // For the first 50 ms after a step it never counts as answered: the block moved within 5 ms of
  // the click (M17), and until it has, its line still shows the old preset active.
  A.stepAnswered = function () {
    var s = A._step;
    if (!s) return true;
    var since = new Date().getTime() - s.at;
    if (since >= A.STEP_ANSWER_WAIT_MS) return true;
    if (since < A.STEP_ANSWER_LOOK_MS) return false;
    var data = A.manip(s.line).data, shown = data && s.block ? data[A.manip(s.block).currentDataIndex] : null;
    return !!shown && shown.active === true;
  };
  A.sendStep = function (el, line) {
    A.press(el);
    A._step = { line: line, block: A.closestPart(el.parentElement, 'switchblocklight'), at: new Date().getTime() };
  };
  A.step = function (el, line) {
    if (!A._stepHeld.length && A.stepAnswered()) { A.sendStep(el, line); return; }
    A._stepHeld.push({ el: el, line: line });
    if (!A._stepTimer) A._stepTimer = setTimeout(A.sendHeldSteps, A.STEP_ANSWER_LOOK_MS);
  };
  A.sendHeldSteps = function () {
    A._stepTimer = null;
    try {
      if (A._stepHeld.length && A.stepAnswered()) {
        var held = A._stepHeld.shift();
        if (document.documentElement.contains(held.el) && !A.isOff(held.el)) {
          A.sendStep(held.el, held.line);
        } else {
          A.dropHeldSteps();
          A.say(A.STEP_NOT_PRESSED);
        }
      }
    } catch (e) {
      A.dropHeldSteps();
      A.say(A.STEP_NOT_PRESSED);
    }
    if (A._stepHeld.length) A._stepTimer = setTimeout(A.sendHeldSteps, A.STEP_ANSWER_LOOK_MS);
  };
  A.dropHeldSteps = function () {
    A._stepHeld = [];
    if (A._stepTimer) { clearTimeout(A._stepTimer); A._stepTimer = null; }
  };

  // Weather's Live and Custom tabs are mode switches, not views (measured 2026-12-17: the page's
  // onSelectTab sends the sim EnableLiveBuffer and EnableLiveWeather). A press of Live turns live
  // weather on; a press of Custom leaves it on with the preset list hidden, and unticking Live
  // Weather then gives "Clear skies", never the preset flown with before. So after the reader's
  // own press of one of the two tabs it SAYS the live weather state the panel then shows, once
  // (the owner's decision of that day): "Live weather on." or "Live weather off.". The reader
  // changes nothing more: it never puts a preset back.
  // A Weather tab: a tab whose own part is panel_weather (by structure, TBAR-3).
  A.isWeatherTab = function (el) { return A.isTab(el) && A.partName(A.ownerPart(el)) === 'panel_weather'; };

  // A status row's state by the icon it shows: 'on', 'off', or '' when neither or both are shown.
  A.rowState = function (row) {
    var on = row.querySelector('[name=Completion] [name=On]'), off = row.querySelector('[name=Completion] [name=Off]');
    var isOn = !!on && !A.isHidden(on), isOff = !!off && !A.isHidden(off);
    return isOn === isOff ? '' : isOn ? 'on' : 'off';
  };

  // The live weather state the panel shows, 'on' or 'off'; '' when it shows none. While the Live
  // tab's content is shown: its weather row's icon (the row the page names
  // Flight_Conditions_Live_Listitem_Weather, from the sim's isLiveWeather). While the Custom tab's
  // is: the Live Weather check box, the one switch that sits in that tab's own part.
  A.liveWeather = function () {
    var root = A.root();
    var live = root.querySelector('[resource-path$="/panel_weather_live.uxml"]');
    if (live && !A.isHidden(live)) {
      var row = live.querySelector('[name=Flight_Conditions_Live_Listitem_Weather]');
      return row && !A.isHidden(row) ? A.rowState(row) : '';
    }
    var custom = root.querySelector('[resource-path$="/panel_weather_custom.uxml"]');
    if (!custom || A.isHidden(custom)) return '';
    var all = custom.querySelectorAll('[resource-path$="/toggleelement.uxml"]'), box = null, count = 0;
    for (var i = 0; i < all.length; i++) if (A.ownerPart(all[i]) === custom && !A.isHidden(all[i])) { box = all[i]; count++; }
    return count === 1 ? (A.manip(box).isToggled ? 'on' : 'off') : '';
  };

  // The sim answers a tab press a little later, and what it will answer cannot be known: the state
  // is looked at every 100 ms and said once it has stood for 6 looks in a row; at the 30th look
  // (3 s) it is said as it then stands. A state the panel does not show is never said. A newer
  // tab press drops the older read-back. Measured (M16): the state stood from about 0.4 s on.
  A.LIVE_WEATHER_LOOK_MS = 100;
  A.LIVE_WEATHER_SETTLED = 6;
  A.LIVE_WEATHER_LOOKS = 30;
  A._liveWeatherReadBack = null;
  A.startLiveWeatherReadBack = function () {
    if (A._liveWeatherReadBack) clearTimeout(A._liveWeatherReadBack.timer);
    var rb = { timer: null }, looks = 0, last = '', stood = 0;
    A._liveWeatherReadBack = rb;
    function look() {
      if (A._liveWeatherReadBack !== rb) return;
      looks++;
      var now = '';
      try { now = A.liveWeather(); } catch (e) { now = ''; }
      stood = now && now === last ? stood + 1 : now ? 1 : 0;
      last = now;
      if (stood >= A.LIVE_WEATHER_SETTLED || looks >= A.LIVE_WEATHER_LOOKS) {
        A._liveWeatherReadBack = null;
        if (now) A.say('Live weather ' + now + '.');
        return;
      }
      rb.timer = setTimeout(look, A.LIVE_WEATHER_LOOK_MS);
    }
    rb.timer = setTimeout(look, A.LIVE_WEATHER_LOOK_MS);
  };

  // Paging a list (M7): one scrollToIndex(n), n worked out from the rows in the DOM at the press,
  // never from the last scrape. Later: the row after the last one. Earlier: back by half of the
  // rows shown, at least one. At its end: false, nothing sent. Then every scrape answers unchanged
  // for 500 ms while the rows load (else a poll reads a half-loaded list), then a full pass.
  A.pageList = function (entry) {
    var list = entry.list;
    if (!list || !document.documentElement.contains(list) || typeof list.scrollToIndex !== 'function') return false;
    var rows = A.domRows(list);
    var total = typeof list.getTotalDataSize === 'function' ? list.getTotalDataSize() : 0;
    if (!rows) return false;
    var first = rows[0], last = rows[1], count = rows[2], n;
    if (entry.dir === 'later') {
      if (last >= total - 1) return false;
      n = last + 1;
    } else {
      if (first <= 0) return false;
      n = Math.max(0, first - Math.max(1, Math.floor(count / 2)));
    }
    list.scrollToIndex(n);
    A._holdUntil = new Date().getTime() + A.HOLD_AFTER_PAGING_MS;
    A._dirty = true;
    A.handBackKeyboard();
    return true;
  };

  // setValue(idx, text) -> boolean, by the kind of element the idx was stamped on:
  //   switch (toggleelement, M1): one click() when its state differs from text ('true'/'false');
  //   slider (sliderelement, M2): its block's manipulator.setValue, or a bare slider's own; the time
  //   block's slider takes a typed time (A.setTime);
  //   number box (input, M3): input.value plus a bubbling change event;
  //   dropdown (M4): the pick sequence, A.pick.
  A.setValue = function (idx, text) {
    try {
      var el = A.target(idx);
      if (!el) return false;
      text = String(text == null ? '' : text);
      var part = A.partName(el);
      if (part === 'toggleelement') return A.setSwitch(el, text);
      if (part === 'sliderelement') return A.timeBlock(el) ? A.setTime(el, text) : A.setSlider(el, text);
      if (part === 'dropdown') return A.pick(idx, el, text);
      if (el.tagName === 'INPUT') return A.setBox(el, text);
      return false;
    } catch (e) {
      return false;
    }
  };

  A.setSwitch = function (el, text) {
    if (A.isOff(el) || (text !== 'true' && text !== 'false')) return false;
    if (!!A.manip(el).isToggled === (text === 'true')) return true;
    A.press(el);
    return true;
  };

  // The text as a number, or NaN: a plain decimal only ("29.5", "-130"), never "" or "Infinity".
  A.number = function (text) {
    var s = A.norm(text);
    return /^[-+]?(\d+\.?\d*|\.\d+)$/.test(s) ? Number(s) : NaN;
  };

  // M2: in a sliderblock, sliderblock.manipulator.setValue(value), measured: it sets the text and
  // the slider and commits by itself 300 ms later. A bare sliderelement:
  // sliderelement.manipulator.setValue(value, true), the commit call M2 names (A.setBareSlider);
  // NOT measured on a bare slider. The chosen number is sent as given, except in a slider block of
  // the Camera panel (A.cameraValue, TBAR-12). The time block's bare slider is never set here: it
  // takes a typed time (A.setTime).
  A.setSlider = function (el, text) {
    var v = A.number(text);
    if (A.isOff(el) || isNaN(v)) return false;
    var block = A.closestPart(el.parentElement, 'sliderblock');
    if (block) {
      if (A.isOff(block) || typeof A.manip(block).setValue !== 'function') return false;
      block.manipulator.setValue(A.page() === A.CAMERA ? A.cameraValue(el, v) : v);
    } else {
      if (typeof A.manip(el).setValue !== 'function') return false;
      A.setBareSlider(el, v);
    }
    A.handBackKeyboard();
    return true;
  };
  // The one place a bare slider is set: its own commit call (M2), the time's included (M9: the
  // block's listener sends the value x 60 as the departure time's seconds).
  A.setBareSlider = function (el, v) { el.manipulator.setValue(v, true); };

  // The Camera panel's percent, corrected (TBAR-12; the owner's decision of 2026-12-17). Every
  // slider line of that panel is built by one function of the page, whose listener sends the sim
  // the PERCENT of the range the handle stands at, and the sim stores that percent as the setting:
  // Freelook Speed runs from 10 to 100, so a handle put on 51 stores 45.56 and comes back on 46
  // (M2). So the number the pilot chooses, n, is sent as the slider value whose percent is n, the
  // inverse of the page's own getNormalizeValue: min + e x (max - min), e = n / 100, bent by the
  // slider's curve where it has one (Curve above 1; Camera's are all 1 today). The page rounds
  // what it is sent to the slider's own step, so a number may store up to half a step's percent
  // off: on Freelook Speed a chosen 15, 25 ... 95 stores .56 more and reads one higher. A range
  // from 0 to 100 sends the number itself. With no range to work from, n is sent as it is. The
  // panel is found by its ID (TBAR-3); only its slider BLOCKS are converted, the lines measured.
  A.CAMERA = 'PANEL_CAMERA';
  A.cameraValue = function (slider, n) {
    var c = A.manip(slider).calculator || {};
    var lo = c.MinValue, hi = c.MaxValue;
    if (typeof lo !== 'number' || typeof hi !== 'number' || !(hi > lo)) return n;
    var e = n / 100;
    if (typeof c.Curve === 'number' && c.Curve > 1) e = (Math.exp(e * Math.log(c.Curve)) - 1) / (c.Curve - 1);
    return A.roundTo(lo + e * (hi - lo), A.MAX_DECIMALS);
  };

  // A time the pilot typed, as the minute of the day (0 to 1439), or null. White space around it is
  // ignored, letters in any case. Read: H:MM, HH:MM, H.MM, HH.MM (hours 0 to 23, minutes two
  // digits 00 to 59), HMM and HHMM with no separator; any of those, or one or two digits alone,
  // then AM or PM with one space before it or none (hours 1 to 12; 12 AM is hour 0, 12 PM hour
  // 12). Nothing is guessed: "15" (no AM or PM), "24:00", "3:5", "13:00 PM", "0:30 AM",
  // "15:30:00", "noon" and anything else not listed is null.
  A.typedTime = function (text) {
    var t = String(text == null ? '' : text).replace(/^\s+|\s+$/g, '').toLowerCase();
    var half = /^(.*?) ?([ap]m)$/.exec(t), h, m, r;
    if (half) t = half[1];
    if ((r = /^(\d{1,2})[:.](\d{2})$/.exec(t))) { h = Number(r[1]); m = Number(r[2]); }
    else if ((r = /^(\d{1,2})(\d{2})$/.exec(t))) { h = Number(r[1]); m = Number(r[2]); }
    else if (half && (r = /^(\d{1,2})$/.exec(t))) { h = Number(r[1]); m = 0; }
    else return null;
    if (m > 59) return null;
    if (half) {
      if (h < 1 || h > 12) return null;
      h = h % 12 + (half[2] === 'pm' ? 12 : 0);
    } else if (h > 23) return null;
    return h * 60 + m;
  };

  // A typed time for the time block's bare slider (M9):
  //   1. the slider off, or no setValue: false, nothing sent, nothing said (as A.setSlider);
  //   2. a text A.typedTime refuses, or a minute outside the slider's own bounds: nothing sent,
  //      SAID every time (CORE-7: a validation error always speaks; the window posts this box once
  //      per Enter, each one the pilot's own act), false;
  //   3. the minute the block's CLOCK shows already (A.clockMinute): nothing sent, true; the
  //      read-back said at once, unless one waits from an earlier set;
  //   4. the minute of a set whose read-back still waits: nothing sent, nothing said, true (the
  //      window posts again on a second Enter with the same text: one set, one sentence);
  //   5. else the slider's own commit call (A.setBareSlider), the keyboard handed back, and the
  //      read-back started (A.startTimeReadBack), true.
  // "Already" is never asked of the slider's handle (A.sliderMinute): the page moves the handle
  // only when the clock's minute changes (measured 2026-12-17: a handle moved without a set stayed
  // for 19.9 s), so after a set the sim did not take, the handle holds the typed minute, and
  // every Enter on that time would send nothing and read back the unchanged clock.
  A.TIME_NOT_ENTERED = 'not entered. Type hours and minutes, for example 15:30 or 3:30 PM.';
  A.setTime = function (slider, text) {
    if (A.isOff(slider) || typeof A.manip(slider).setValue !== 'function') return false;
    var minute = A.typedTime(text), b = A.sliderBounds(slider);
    if (minute === null || minute < b[0] || minute > b[1]) {
      var typed = String(text == null ? '' : text).replace(/^\s+|\s+$/g, '');
      A.say(A.TIME_LABEL + ': ' + (typed ? typed + ' ' : '') + A.TIME_NOT_ENTERED);
      return false;
    }
    if (minute === A.clockMinute(slider)) {
      if (!A._timeReadBack) A.say(A.timeReadBack(slider));
      return true;
    }
    if (A._timeReadBack && A._timeReadBack.minute === minute) return true;
    var before = A.localTime(slider);
    A.setBareSlider(slider, minute);
    A.handBackKeyboard();
    A.startTimeReadBack(slider, before, minute);
    return true;
  };

  // The read-back after a time set (CORE-7: a numeric input confirmation always speaks, with what
  // the screen reader cannot say): the block's title as last read and the local time the block
  // shows (A.localTime, the words its Less and More use): "Time 3:30 PM". With no local time text
  // in the block, the slider's own value as "HH:MM".
  A.timeReadBack = function (slider) {
    var title = slider.__simPanelTitle || '', shown = A.localTime(slider), m = A.sliderMinute(slider);
    var time = shown || (isNaN(m) ? '' : A.hhmm(m));
    return title + (title && time ? ' ' : '') + time;
  };
  // From TIME_LOOK_MS after the set, a look every TIME_LOOK_MS, at most TIME_LOOK_MAX looks: the
  // read-back is said as soon as the block's local time differs from the text read before the set,
  // else at the last look with the text shown then (a set the page did not take reads back the old
  // time). One read-back waits at a time for the whole reader: a newer set drops the older one
  // unsaid. A slider gone from the page at a look ends it, saying nothing. It keeps the minute it
  // was set for, so the same minute entered again while it waits is no second set (A.setTime).
  A.TIME_LOOK_MS = 100;
  A.TIME_LOOK_MAX = 20;
  A._timeReadBack = null;
  A.startTimeReadBack = function (slider, before, minute) {
    if (A._timeReadBack) clearTimeout(A._timeReadBack.timer);
    var rb = { timer: null, minute: minute }, looks = 0;
    function look() {
      if (A._timeReadBack !== rb) return;
      try {
        if (!document.documentElement.contains(slider)) { A._timeReadBack = null; return; }
        looks++;
        if (A.localTime(slider) !== before || looks >= A.TIME_LOOK_MAX) {
          A._timeReadBack = null;
          A.say(A.timeReadBack(slider));
          return;
        }
        rb.timer = setTimeout(look, A.TIME_LOOK_MS);
      } catch (e) {
        A._timeReadBack = null;
      }
    }
    A._timeReadBack = rb;
    rb.timer = setTimeout(look, A.TIME_LOOK_MS);
  };

  // A number the pilot typed, by the app's rule for typed numbers (NumberParsing.TryParseTyped,
  // CORE-17): "29.92" and "29,92" both read 29.92. Text that could be a thousands group is
  // REFUSED, never guessed, with either separator (de-DE and sv-SE group with "." where en-US
  // groups with ","): a comma and a point together, a separator more than once, or a lone
  // separator before exactly three digits after a whole part of one or two digits (sign and
  // leading zeros taken off): "5,000", "1.500", "10,000", "-1,500", "1.013,5". A whole part of 0
  // ("0,820") or of three digits ("118,275") is no group. Returns the text with a point, or null.
  A.typedNumber = function (text) {
    var t = A.norm(text);
    var comma = t.indexOf(','), dot = t.indexOf('.');
    if (comma >= 0 && dot >= 0) return null;
    var sep = comma >= 0 ? comma : dot;
    if (sep >= 0) {
      if (t.indexOf(t.charAt(sep), sep + 1) >= 0) return null;
      var whole = t.slice(0, sep).replace(/^[+-]+/, '').replace(/^0+/, '');
      var frac = t.slice(sep + 1);
      if (/^[0-9]{3}$/.test(frac) && (whole.length === 1 || whole.length === 2)) return null;
      if (comma >= 0) t = t.replace(',', '.');
    }
    return isNaN(A.number(t)) ? null : t;
  };

  // M3: input.value = text, then a bubbling change event; never focus(). A number box
  // (ui-input m_options.type 'number') takes the text by A.typedNumber, refusing what it refuses
  // and saying so (A.refuseTyped); any other box gets the text as typed.
  A.setBox = function (input, text) {
    var box = A.closestPart(input, 'textbox');
    if (A.isOff(input) || (box && A.isOff(box)) || A.isOff(A.closestPart(input, 'sliderblock'))) return false;
    var ui = A.closestTag(input, 'UI-INPUT');
    if (ui && ui.m_options && ui.m_options.type === 'number') {
      var typed = text;
      text = A.typedNumber(typed);
      if (text === null) { A.refuseTyped(input, typed); return false; }
      input.__simPanelRefused = null;
    }
    input.value = text;
    input.dispatchEvent(new window.Event('change', { bubbles: true }));
    A.handBackKeyboard();
    return true;
  };

  // A refused typed number is SAID (CORE-7: a validation error always speaks): nothing was sent,
  // and the window's box keeps the typed text for as long as the pilot stays in it, so nothing
  // else tells them. The sentence, "<label>: <typed text> not entered. Type a plain number, with
  // no thousands separator." (no "<label>: " for a box without a label; the typed text trimmed),
  // goes out as an alert item with the next full pass (A.takeAlerts).
  // Once per mistake: the window posts a box on Enter and again when the pilot leaves it, so the
  // box keeps the sentence it was last refused with, and the same one is not said again until
  // another text is refused or a number is accepted for that box.
  A.NOT_ENTERED = 'not entered. Type a plain number, with no thousands separator.';
  A.refuseTyped = function (input, text) {
    var typed = String(text == null ? '' : text).replace(/^\s+|\s+$/g, '');
    var label = input.__simPanelLabel || '';
    var said = (label ? label + ': ' : '') + (typed ? typed + ' ' : '') + A.NOT_ENTERED;
    if (input.__simPanelRefused === said) return;
    input.__simPanelRefused = said;
    A.say(said);
  };

  // M4, a dropdown pick. UNMEASURED live: the pick was never made (docs/sim-toolbar.md, M4: a pick
  // in Weather cannot be put back by its reverse), so this sequence rests on reading the page's own
  // code and on jsdom alone. Change no step of it without a measurement:
  //   1. the choice i: the position of the text in the options as scraped (A._choicesOf); missing
  //      or " (unavailable)": false, nothing sent. Guarded by the list's DATA, never by a row's
  //      shown text: when the data no longer holds as many choices, or choice i's payload.title is
  //      not the one scraped, false, nothing sent, and the reader is marked dirty. The choice that
  //      is the current one already (A.dropdownCurrent, what the item's value is read from): true,
  //      nothing sent;
  //   2. closed (its [name=List] hidden): one dropdown.click(), measured to open the list;
  //   3. 100 ms later, the row [data-virtual-list-index=i] in the dropdown's list (a wrapper
  //      belongs to an index, M7); not there: one scrollToIndex(i), then a look every 100 ms for
  //      at most 1 s;
  //   4. the row there, holding its dropdownlistitem part and not carrying the class "loading":
  //      one click() on that part; 400 ms later, still open: one dropdown.click() to close it;
  //   5. the row never ready: no row click, and the dropdown closed again if this call opened it.
  // A pick SETTLES first, and ONE pick runs at a time, across all dropdowns: the window's closed
  // select fires one setValue per arrow key (measured for the BlueBird 757's tablet window, whose
  // queue waits 300 ms for a newer set: Bbs757EfbCommandQueue.SetSettleMs), and in Weather a pick
  // loads a weather preset. Every pick request that is not refused at once becomes the waiting
  // pick, replacing an older one (the last choice wins), and restarts a 300 ms settle. The waiting
  // pick starts once its 300 ms have passed AND no sequence is running; it is checked again then,
  // from the page as it is (step 1, open or closed): a dropdown gone, or no longer at its idx,
  // gets nothing. Returns true for a pick waiting.
  A.PICK_SETTLE_MS = 300;
  A.PICK_FIRST_LOOK_MS = 100;
  A.PICK_LOOK_EVERY_MS = 100;
  A.PICK_LOOKS = 10;              // 10 x 100 ms after the first look: at most 1 s
  A.PICK_CLOSE_AFTER_MS = 400;
  A._picking = false;
  A._pickWaiting = null;
  A._pickSettled = false;
  A._pickSettleTimer = null;

  A.dropdownOpen = function (dd) {
    var lists = dd.querySelectorAll('[name=List]');
    for (var i = 0; i < lists.length; i++) if (A.ownerPart(lists[i]) === dd) return !A.isHidden(lists[i]);
    return false;
  };

  // Step 1, against the page now: the choice's index to pick, 'shown' when it is the current
  // choice already, or -1 when refused. "Current" is asked of A.dropdownCurrent, as the item's
  // value is, so a pick of the value the window shows never sends anything; only where that cannot
  // tell is the dropdown's shown text compared.
  A.pickCheck = function (idx, dd, text) {
    if (A.target(idx) !== dd || A.partName(dd) !== 'dropdown' || A.isOff(dd)) return -1;
    var kept = A._choicesOf[idx];
    if (!kept) return -1;
    var i = -1;
    for (var k = 0; k < kept.options.length; k++) if (kept.options[k] === text) { i = k; break; }
    if (i < 0 || / \(unavailable\)$/.test(kept.options[i])) return -1;
    var titles = A.dropdownTitles(dd);
    if (titles.length !== kept.titles.length || titles[i] !== kept.titles[i]) { A._dirty = true; return -1; }
    var data = A.manip(dd).m_virtualFetcher.m_arrayData;
    if (data[i] && data[i].payload && data[i].payload.disabled) { A._dirty = true; return -1; }
    var cur = A.dropdownCurrent(dd, A.dropdownTexts(dd));
    if (cur === i || (cur < 0 && A.dropdownShown(dd) === text)) return 'shown';
    return i;
  };

  A.pick = function (idx, dd, text) {
    if (A.pickCheck(idx, dd, text) === -1) return false;
    A._pickWaiting = { idx: idx, dd: dd, text: text };
    A._pickSettled = false;
    if (A._pickSettleTimer !== null) clearTimeout(A._pickSettleTimer);
    A._pickSettleTimer = setTimeout(function () {
      A._pickSettleTimer = null;
      A._pickSettled = true;
      A.startWaitingPick();
    }, A.PICK_SETTLE_MS);
    return true;
  };

  // Starts the waiting pick once it has settled and no sequence runs; called when the settle ends
  // and when a sequence ends.
  A.startWaitingPick = function () {
    if (A._picking || !A._pickSettled || !A._pickWaiting) return;
    var w = A._pickWaiting;
    A._pickWaiting = null;
    A._pickSettled = false;
    try {
      var r = A.pickCheck(w.idx, w.dd, w.text);
      if (typeof r === 'number' && r >= 0) A.runPick(w.dd, r);
    } catch (e) { A._picking = false; }
  };

  // The row for choice i in a dropdown's list: its wrapper not carrying "hide" (as A.domRows).
  A.pickWrapper = function (list, i) {
    var ws = list.querySelectorAll('[data-virtual-list-index="' + i + '"]');
    for (var k = 0; k < ws.length; k++) if ((' ' + (ws[k].className || '') + ' ').indexOf(' hide ') < 0) return ws[k];
    return null;
  };

  // Steps 2 to 5, on timers. Every way out ends in done(), which starts the waiting pick; no
  // exception leaves a timer.
  A.runPick = function (dd, i) {
    A._picking = true;
    var list = dd.querySelector('[name=List] virtual-list-v2');
    var opened = false, scrolled = false, looks = 0, ended = false;
    function here() { return document.documentElement.contains(dd); }
    function done() {
      if (ended) return;
      ended = true;
      A._picking = false;
      A.startWaitingPick();
    }
    function giveUp() {
      try { if (opened && here() && A.dropdownOpen(dd)) A.press(dd); } catch (e) {}
      done();
    }
    function look() {
      try {
        if (!here()) { done(); return; }
        var w = list ? A.pickWrapper(list, i) : null;
        var item = w ? w.querySelector('[resource-path$="/dropdownlistitem.uxml"]') : null;
        var loading = w ? (' ' + (w.className || '') + ' ').indexOf(' loading ') >= 0 : false;
        if (!item || loading) {
          if (!list || looks >= A.PICK_LOOKS) { giveUp(); return; }
          if (!w && !scrolled && typeof list.scrollToIndex === 'function') { scrolled = true; list.scrollToIndex(i); }
          looks++;
          setTimeout(look, A.PICK_LOOK_EVERY_MS);
          return;
        }
        A.press(item);
        setTimeout(function () {
          try { if (here() && A.dropdownOpen(dd)) A.press(dd); } catch (e) {}
          done();
        }, A.PICK_CLOSE_AFTER_MS);
      } catch (e) {
        done();
      }
    }
    try {
      if (!A.dropdownOpen(dd)) { A.press(dd); opened = true; }
      setTimeout(look, A.PICK_FIRST_LOOK_MS);
    } catch (e) {
      done();
    }
  };

  // handBackKeyboard(): blurs a focused input or textarea inside the panel, now and after 0, 150
  // and 400 ms, so a field never keeps the sim's keyboard. Called after the reader's own press or
  // set, and by the first full scrape after install; by nothing else.
  A.HAND_BACK_AFTER_MS = [0, 150, 400];
  A.blurField = function () {
    var a = document.activeElement;
    if (a && A.isField(a) && A.root().contains(a) && typeof a.blur === 'function') a.blur();
  };
  A.handBackKeyboard = function () {
    A.blurField();
    for (var i = 0; i < A.HAND_BACK_AFTER_MS.length; i++) setTimeout(A.blurField, A.HAND_BACK_AFTER_MS[i]);
  };

  try {
    var obs = new MutationObserver(A._markDirty);
    obs.observe(A.root(), A.OBSERVER_OPTS);
    A._obs = obs;
  } catch (e) {
    // No observer -> never gate. Slower, but a stale panel is far worse than a busy one.
    A.scrape = (function (inner) {
      return function () { A._dirty = true; return inner.apply(A, arguments); };
    })(A.scrape);
  }

  window.__MSFSBA_SIM_PANEL = A;
  return A.INSTALLED;
})();
