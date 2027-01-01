// iniBuilds A350 OIS in-page agent: installed at runtime into an OIS Coherent view
// ("VCockpitNN - iniEfbA350"; the captain's loads ini-efb-a350-cpt.html, the first officer's
// ini-efb-a350-fo.html). It reads the OIS of package 2.0.0 only: plain HTML, every page kept in the document and hidden by a
// class, measured live.
//
// ES5 ONLY. Coherent GT is Chromium 49: var, no arrow functions, no template literals, no
// String.includes / Array.from / Object.assign, and no PointerEvent (a press is mousedown, mouseup,
// click, which the OIS's buttons take; a bare el.click() navigates too but the cyclers want the mouse
// sequence).
//
// Contract, identical to coherent-pmdg-efb-agent.js so the shared FbwEfbForm consumes it:
//   scrape()            -> JSON string {ok, page, elements:[...]}, or {ok, unchanged:true} when the page has not changed
//                          since the last full scrape (the dirty gate, as the MD-11 reader's)
//   clickElement(idx)   -> press the element carrying that stamped idx
//   setValue(idx, text) -> pick an option (a choice row or a group of radios) or type into a field
// Element: {idx,text,value,controlType,kind,clickable,level,disabled,options,min,max,step,key,announceChange,commit,jump}
//   jump: the key of the item the window moves to after the press (the OFP's section buttons). The agent asks no question of its
//   own: a question the OIS itself shows is read as a pop-up, with its own answers as buttons.
//
// What the OIS is made of, and how each reads:
//   button, .is-button               a button; .active marks the selected one ("(selected)")
//   h1-h6, .menu-column-title        headings (a menu column's title: MISSION, PERFORMANCE)
// Every page stays under .renderer, hidden by page--hide, and only the page without it is read; the menu bar's
//   .page-name names the page; button.shortcut-btn (icon only) is named by its icon class; .menu-dropdown lists its entries only
//   while data-open is true; a disabled button.menu-button is sent disabled (the window says "dimmed"). Fields (Task 5): div.selectable-row reads as a
//   text box (its label and unit, key field:<label>), an opener button (AIRPORT, RWY) or a read-out; div.select-popover is one choice
//   control (value + options) while its list is closed and a heading + buttons + Cancel while open; the results block
//   (.perf-page__results) reads line by line and anchors the computed answer; the airport and runway dialog and the OIS's own message
//   lines are read as drawn; the on-screen keypad is never read.
(function () {
  var A = {};
  A.INSTALLED = 'MSFSBA_A350_OIS_INSTALLED';
  A.ATTR = 'data-a350-ois-idx';
  A.OWN = 'data-a350-ois-own';

  A.norm = function (s) { return String(s == null ? '' : s).replace(/\s+/g, ' ').replace(/^\s+|\s+$/g, ''); };

  // Drawn, and not slid off the side of the screen.
  A.visible = function (e) {
    var r = e.getBoundingClientRect();
    return r.width > 0 && r.height > 0 && r.right > 0 && r.left < window.innerWidth;
  };

  // Icon pictures inside buttons, by file: 2.0.0's map and chart keys (the Enroute map's and Terml Chart's sidebars) are
  // pictures, zoomin.png and zoomout.png.
  A.IMAGE_NAMES = { zoomin: 'Zoom in', zoomout: 'Zoom out' };

  // A button's name: its text, or its picture's.
  A.buttonText = function (b) {
    var t = A.norm(b.innerText);
    if (!t) {
      var img = b.querySelector('img');
      var file = img ? (/([^\/]+)\.\w+$/.exec(img.getAttribute('src') || '') || [])[1] : '';
      if (file) return A.IMAGE_NAMES[file] || '';
    }
    return t;
  };

  // The pictures the OIS draws, read as what they are. A chart is a picture: it is said so, never described.
  A.CHART_PICTURE = 'Chart picture (not readable)';
  A.picture = function (e) {
    if (A.hasCls(e, 'leaflet-container')) return 'Map picture (not readable)';
    // 2.0.0: the chart on screen is an image of the viewer; with no chart loaded it carries --empty (and the viewer has no size).
    if (A.hasCls(e, 'chart-viewer__image') && !A.hasCls(e, 'chart-viewer__image--empty')) return A.CHART_PICTURE;
    return '';
  };

  A.ownText = function (e) {
    var s = '';
    for (var c = e.firstChild; c; c = c.nextSibling) if (c.nodeType === 3) s += c.nodeValue;
    return A.norm(s);
  };

  A.cls = function (e) { return typeof e.className === 'string' ? e.className : ''; };
  A.hasCls = function (e, c) { return (' ' + A.cls(e) + ' ').indexOf(' ' + c + ' ') >= 0; };
  // A button the OIS will not act on: disabled, or drawn greyed with no attribute. 2.0.0 draws a disabled menu entry as
  // button.menu-button.disabled (and sets the attribute too).
  A.isDisabled = function (e) { return e.disabled === true || (A.hasCls(e, 'menu-button') && A.hasCls(e, 'disabled')); };

  // The 2.0.0 OIS keeps every page in the document under .renderer; the one on screen is the one without page--hide (the hidden
  // ones keep their markup, and a hidden page's text must never be read as if it were on screen). A measured box alone is not
  // trusted for that: a page hidden by a class is dropped by the class.
  A.HIDDEN_PAGE = 'page--hide';
  // The OIS's own `hidden` class is display none (a closed pop-up, a closed choice list, a warning line that does not apply): what
  // it hides is never read, whatever a measured box says.
  A.inHiddenPage = function (e) { return !!(e.closest && e.closest('.' + A.HIDDEN_PAGE + ', .hidden')); };
  A.shown = function (e) { return A.visible(e) && !A.inHiddenPage(e); };
  A.shownPage = function () {
    var pages = document.querySelectorAll('.renderer > *');
    for (var i = 0; i < pages.length; i++)
      if (!A.hasCls(pages[i], A.HIDDEN_PAGE)) return pages[i];
    return null;
  };
  // The name of the page on screen: the menu bar's .page-name (the AOC page leaves it blank, so it is named by its root). null on a
  // document that is not a 2.0.0 OIS.
  A.shownPageName = function () {
    var pn = document.querySelector('.flt-ops-menu-bar .page-name');
    if (!pn) return null;
    var name = A.norm(pn.textContent);
    if (name) return name;
    var root = A.shownPage();
    return root && A.hasCls(root, 'aoc') ? 'AOC' : '';
  };

  // The eight icon-only shortcut buttons (button.shortcut-btn: no text, title or aria-label), told apart by the class of the one
  // div.icon each holds, named by the page each opens (measured 2026-12-19).
  A.SHORTCUT_ICONS = {
    'icon-plane-outline': 'Terml Chart', 'icon-connections': 'Enroute', 'icon-paper-sheet': 'Flt Folder',
    'icon-plane-weight': 'Loadsheet', 'icon-plane-takeoff': 'T.O Perf', 'icon-plane-landing': 'LDG Perf',
    'icon-cog': 'Options', 'icon-chat-bubbles': 'AOC'
  };
  A.shortcutName = function (b) {
    var icon = b.querySelector('.icon');
    var cls = icon ? A.cls(icon).split(/\s+/) : [];
    for (var i = 0; i < cls.length; i++) if (A.SHORTCUT_ICONS[cls[i]]) return A.SHORTCUT_ICONS[cls[i]];
    var all = b.parentElement && b.parentElement.parentElement ? b.parentElement.parentElement.querySelectorAll('button.shortcut-btn') : [];
    return 'Shortcut ' + (Array.prototype.indexOf.call(all, b) + 1);   // an icon this agent does not know: its place, never nothing
  };
  // The keys that are only a drawn icon (no text): named by the icon, as Zoom in and Zoom out are by their pictures. A mirrored icon is
  // the key's other direction: the OIS draws the second rotate key, and the "previous" page key, with the first group mirrored (live
  // 2026-12-19: the first rotate key turned the chart -90 degrees, the mirrored one +90). The capture keeps that transform as the svg's
  // data-transform; live it is the first g[transform]. Returns {name, key, mark} or null (mark: the key's `active` is its state).
  A.iconMirrored = function (svg) {
    var t = svg.getAttribute('data-transform');
    if (!t) { var g = svg.querySelector('g[transform]'); t = g ? g.getAttribute('transform') : ''; }
    return /^matrix\((-1,|1,0,0,-1,)/.test(String(t || '').replace(/\s+/g, ''));
  };
  A.iconKey = function (b) {
    var svg = b.querySelector('svg.icon'), box = b.firstElementChild;
    if (!svg) {
      // Enroute's aircraft key: a div.icon.icon-plane-outline in a plain button (the shortcut bar's buttons are named before this).
      return box && A.hasCls(box, 'icon-plane-outline') ? { name: 'Aircraft', key: 'button:Aircraft', mark: true } : null;
    }
    var mirrored = A.iconMirrored(svg), name = '', key = '';
    // An svg's className is not a string: its class attribute is read.
    var svgClass = ' ' + (svg.getAttribute('class') || '') + ' ', svgIs = function (c) { return svgClass.indexOf(' ' + c + ' ') >= 0; };
    if (svgIs('icon-rotate')) name = mirrored ? 'Rotate right' : 'Rotate left';
    else if (svgIs('icon-center-to-fit')) name = 'Center to fit';
    else if (svgIs('icon-day-night')) return { name: 'Day / night', key: 'button:Day / night', mark: true };
    else if (svgIs('icon-double-chevron')) {
      var col = b.closest ? b.closest('.charts-manager__column') : null;
      if (b.closest && b.closest('.charts-sidebar__pages')) name = mirrored ? 'Previous chart page' : 'Next chart page';
      else if (b.closest && b.closest('.paged-list__pager')) {
        name = mirrored ? 'Previous page' : 'Next page';
        // Two lists of the charts panel each have a pager: their keys differ.
        key = 'button:' + name + ':' + (col ? (A.hasCls(col, 'charts-manager__column--charts') ? 'available' : 'clips') : 'list');
      }
    }
    return name ? { name: name, key: key || 'button:' + name, mark: false } : null;
  };
  // A menu entry's name: its label (the icon beside it has no text). One the OIS will not open is sent `disabled`, and the window says
  // its state with the one word it uses for every disabled item (", dimmed"; "Unavailable" when pressed): no word of the agent's own
  // (final review 3, M2: "OPS LIBRARY, unavailable, dimmed" was two words for one state).
  A.menuEntryName = function (b) {
    var l = b.querySelector('.menu-button__label');
    return (l && A.text(l)) || A.buttonText(b);
  };

  A.owned = function (e) {
    for (var p = e; p && p !== document.body; p = p.parentElement)
      if (p.getAttribute && p.getAttribute(A.OWN) === '1') return true;
    return false;
  };

  A.own = function (e) { e.setAttribute(A.OWN, '1'); };

  // The decorative bits every page carries: the "EFB" and "iniBuilds" marks.
  A.decor = function (text) { return text === 'EFB' || text === 'iniBuilds'; };

  A.press = function (e) {
    var r = e.getBoundingClientRect();
    var o = { bubbles: true, cancelable: true, clientX: r.left + r.width / 2, clientY: r.top + r.height / 2, button: 0, view: window };
    var names = ['mousedown', 'mouseup', 'click'];
    for (var i = 0; i < names.length; i++) e.dispatchEvent(new MouseEvent(names[i], o));
  };

  // [A350-6] Typing is key events per character, then Enter: a bare value set shows in the field but
  // COMPUTE ignores it.
  A.type = function (t, text) {
    A.press(t);
    t.focus();
    var set = Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, 'value').set;
    set.call(t, '');
    t.dispatchEvent(new Event('input', { bubbles: true }));
    for (var i = 0; i < text.length; i++) {
      var c = text.charAt(i), code = c.charCodeAt(0);
      t.dispatchEvent(new KeyboardEvent('keydown', { key: c, keyCode: code, which: code, bubbles: true }));
      t.dispatchEvent(new KeyboardEvent('keypress', { key: c, keyCode: code, charCode: code, which: code, bubbles: true }));
      // A number box empties a value that is not a number yet ("29.", "-"): set the typed prefix, once it is one.
      var prefix = text.substr(0, i + 1);
      if ((t.type || '').toLowerCase() !== 'number' || /^-?\d+(\.\d+)?$/.test(prefix)) set.call(t, prefix);
      t.dispatchEvent(new Event('input', { bubbles: true }));
      t.dispatchEvent(new KeyboardEvent('keyup', { key: c, keyCode: code, which: code, bubbles: true }));
    }
    t.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', keyCode: 13, which: 13, bubbles: true }));
    t.dispatchEvent(new KeyboardEvent('keyup', { key: 'Enter', keyCode: 13, which: 13, bubbles: true }));
    t.dispatchEvent(new Event('change', { bubbles: true }));
    t.blur();
  };

  // A text with a space where the OIS breaks a line ("...the turnaround?<br>This will..."): Coherent's
  // innerText runs the two together.
  A.text = function (e) {
    var raw = function (n) {
      var s = '';
      for (var c = n.firstChild; c; c = c.nextSibling) {
        if (c.nodeType === 3) s += c.nodeValue;
        else if (c.nodeType === 1) s += c.tagName === 'BR' ? ' ' : raw(c);
      }
      return s;
    };
    return A.norm(raw(e));
  };

  // A cell holding a control of its own (a fuel row's unit button) is read as that control, never as
  // part of a neighbour's label.
  A.CONTROL = 'button, select, input:not([type=hidden])';
  A.holdsControl = function (cell) { return !!(cell.querySelector && cell.querySelector(A.CONTROL)); };

  // OPTIONS > OIS Settings: while STREAMER MODE is ON, the IDs and keys beside it are kept secret, and a password field always
  // is (review 2026-10-29, I6: a streaming pilot's audience hears the screen reader). The scope holding them, or null.
  A.SECRET_LABEL = /\b(ID|KEY|LOGON|PASSWORD|TOKEN)\b/i;
  A.streamerScope = function () {
    // The option fields: a label, then a group of radios, each with its own label (the picked one is the checked radio).
    var fields = document.querySelectorAll('.ois-options__field');
    for (var f = 0; f < fields.length; f++) {
      var fl = fields[f].querySelector('.ois-options__label');
      if (!fl || A.norm(fl.textContent).toUpperCase() !== 'STREAMER MODE') continue;
      var picked = fields[f].querySelector('input[type=radio]:checked'), pl = picked && picked.parentElement ? picked.parentElement.querySelector('label') : null;
      return pl && A.norm(pl.textContent).toUpperCase() === 'ON' ? (fields[f].closest('.ois-options') || document.body) : null;
    }
    return null;
  };
  A.isSecret = function (input, label, scope) {
    return (input.type || '').toLowerCase() === 'password' || (!!scope && scope.contains(input) && A.SECRET_LABEL.test(label || ''));
  };
  // A secret field's name: its label and how long its value is, never what it holds. Without the word "hidden": the window shows it
  // as a password box, which the screen reader already calls protected (owner check 54, 2026-12-20; the tablet's agent says the same).
  A.hiddenName = function (name, value) {
    var n = (value || '').length;
    return name + ', ' + (n === 0 ? 'empty' : n === 1 ? '1 character' : n + ' characters');
  };

  // A dialog: a fixed overlay (or one of the OIS's class-styled pop-ups: the information pop-up, .popup-overlay) over the page with a
  // title, a message and its buttons (TURNAROUND START: CANCEL / START). -> its title
  // and message as one line, owning both; null when e is not one.
  // dry: only read it, owning nothing (the reading order asks which elements are pop-ups before the walk).
  // A box fixed in its own style is a pop-up only with a stacking order of its own, while a fixed panel of a page sets none (a
  // fixed panel that holds a button and says nothing stays in the page: dialog.test.js).
  A.stacked = function (e) { var z = e.style ? e.style.zIndex : ''; return !!z && z !== 'auto' && z !== '0'; };
  // The information pop-up is .popup-overlay (.popup-flysmart); the turnaround's question is .turnaround-modal.
  A.isOverlay = function (e) { return A.hasCls(e, 'popup-overlay') || A.hasCls(e, 'turnaround-modal'); };
  // A pop-up or dialog that is open covers its page, which cannot be reached while it is: it is read alone (what it says is said
  // once, and the pilot hears nothing of the page until it is closed). A choice list and a charts pop-up leave the page
  // readable; a charts panel (AIRPORT MANAGEMENT's rows, CHARTS) covers its whole page.
  A.isModal = function (e) {
    return (A.hasCls(e, 'popup-overlay') || A.hasCls(e, 'turnaround-modal') || A.hasCls(e, 'runway-dialog') || A.hasCls(e, 'charts-panel')) && A.shown(e);
  };
  A.dialogText = function (e, dry) {
    var over = (e.style && e.style.position === 'fixed' && A.stacked(e)) || A.isOverlay(e);
    if (!over || !e.querySelector('button')) return null;
    var h = e.querySelector('h1,h2,h3,h4,h5,h6');
    var title = h ? A.text(h) : '', msg = [];
    if (h && !dry) A.own(h);
    // The message: every text of the overlay outside its title and its controls (it may share a row
    // with a button), each owned so the walk reads only the controls.
    var walk = function (n) {
      for (var k = n.firstElementChild; k; k = k.nextElementSibling) {
        if (k === h) continue;
        // A box holding the title and the message is read
        // child by child: its whole text would repeat the title and run it into the message.
        if (A.holdsControl(k) || (h && k.contains(h))) { walk(k); continue; }
        if (k.matches && k.matches(A.CONTROL)) continue;
        // 2.0.0's information pop-up keeps each line of its text in a paragraph of .popup-body: said as separate sentences.
        var ps = A.hasCls(k, 'popup-body') ? k.querySelectorAll('p') : [], lines = [];
        for (var pi = 0; pi < ps.length; pi++) { var pl = A.text(ps[pi]); if (pl) lines.push(pl); }
        var t = lines.length > 1 ? lines.join(' ') : A.text(k);
        if (t) msg.push(t);
        if (!dry) A.own(k);
      }
    };
    walk(e);
    var m = msg.join(' ');
    // A title that ends in its own colon ("INFORMATION:") is not given a second one.
    return title && m ? title + (/:$/.test(title) ? ' ' : ': ') + m : (title || m);
  };

  // The page's elements in the order a pilot reads the screen, from the document's order (a NodeList): a pop-up first.
  A.readingOrder = function (all) {
    var list = Array.prototype.slice.call(all), n;
    // Pop-ups come first (design D6): a toast and a dialog answer the press just made, so each is read before the page it
    // covers, followed by its own answers. A fixed panel whose dialog text is empty is a panel, not a pop-up, and stays where it is.
    var roots = [];
    for (n = 0; n < list.length; n++) {
      var pe = list[n], pop;
      if (roots.length && roots[roots.length - 1].contains(pe)) continue;
      if (A.hasCls(pe, 'notie-container')) pop = pe.getBoundingClientRect().bottom > 0;
      else if (A.isOverlay(pe)) pop = true;
      // 2.0.0: the airport and runway dialog and an open choice list are drawn over the page they belong to.
      // The pause overlay (why the aircraft paused, RESUME FLIGHT) lies over all of them.
      else if (A.hasCls(pe, 'runway-dialog') || A.hasCls(pe, 'select-popover__overlay') || A.hasCls(pe, 'charts-popup') ||
        A.hasCls(pe, 'charts-panel') || A.hasCls(pe, 'paused-overlay')) pop = A.shown(pe);
      else pop = !!A.dialogText(pe, true);
      if (pop) roots.push(pe);
    }
    if (roots.length) {
      var inRoot = function (el) {
        for (var q = 0; q < roots.length; q++) if (roots[q].contains(el)) return true;
        return false;
      };
      // An open pop-up or dialog is read alone, apart from a toast (it answers a press of its own) and the pause overlay.
      var modal = false;
      for (var mq = 0; mq < roots.length; mq++) if (A.isModal(roots[mq])) modal = true;
      var heard = function (el) {
        for (var h = 0; h < roots.length; h++)
          if (roots[h].contains(el) && (A.isModal(roots[h]) || A.hasCls(roots[h], 'notie-container') || A.hasCls(roots[h], 'paused-overlay'))) return true;
        return false;
      };
      list = modal ? list.filter(heard) : list.filter(inRoot).concat(list.filter(function (el) { return !inRoot(el); }));
      A.covered = modal;
    } else A.covered = false;
    return list;
  };

  // Flt Folder's OFP sections (2.0.0): the section list is a column of button.btn-ofp-section, each in a li whose class names the
  // anchor it scrolls to (ofp-section--ofp-summary-and-fuel -> the empty div#ofp-summary-and-fuel in the OFP's PRE). The button's
  // text is the section's name and its heading's. -> the anchor's id, or ''.
  A.ofpAnchorOf = function (button) {
    var li = button.parentElement, cls = li ? A.cls(li).split(/\s+/) : [];
    for (var i = 0; i < cls.length; i++)
      if (cls[i].indexOf('ofp-section--') === 0 && cls[i] !== 'ofp-section--parent') return cls[i].substr('ofp-section--'.length);
    return '';
  };

  // ---- The 2.0.0 fields and results (plan v2-07 Task 5).
  // A row is div.selectable-row: .selectable-row__label, then .selectable-row__value (a unit and a box, or the value a clickable
  // row shows). A text box is input.input-field__input; a choice row sits in div.select-popover with its choices in the document,
  // in a hidden overlay.
  A.rowLabelText = function (row) { var l = row.querySelector('.selectable-row__label'); return l ? A.text(l) : ''; };
  // The value cell's text beside its box: the unit of a box ("°/kt", "T"), or what a clickable row shows ("EDHI", "SELECT").
  A.rowValueText = function (row) {
    var v = row.querySelector('.selectable-row__value'), parts = [];
    if (!v) return '';
    if (!v.firstElementChild) return A.text(v);
    for (var c = v.firstElementChild; c; c = c.nextElementSibling) {
      if (c.tagName === 'INPUT' || c.querySelector('input')) continue;
      var t = A.text(c);
      if (t) parts.push(t);
    }
    return parts.join(' ');
  };
  A.TEXT_INPUT = /^(text|number|search|tel|email|password|)$/i;
  A.rowInput = function (row) {
    var i = row.querySelector('input');
    return i && A.TEXT_INPUT.test(i.type || '') ? i : null;
  };
  // A choice list is open while its overlay is not hidden.
  A.popoverOpen = function (pop) { var o = pop.querySelector('.select-popover__overlay'); return !!o && A.shown(o); };
  A.popoverOptions = function (pop) {
    var list = [], els = pop.querySelectorAll('.select-popover__option');
    for (var i = 0; i < els.length; i++)
      list.push({ el: els[i], text: A.text(els[i]), selected: A.hasCls(els[i], 'select-popover__option--selected') });
    return list;
  };

  // One line of a results block: "V1: 144 kt", "CONF: 1+F", "FLEX: 67 °C (selected)" (the lit dot beside a thrust). A value the OIS
  // has not filled is a dash and has no unit.
  A.resultLine = function (el) {
    var thrust = el.querySelector('.perf-results__thrust'), label = '', on = false, valueEl = null, unitEl = null, hasBox = false;
    if (thrust) {
      label = A.text(thrust);
      on = !!thrust.querySelector('.perf-results__dot--on');
    }
    var box = el.querySelector('.perf-results__box');
    if (A.hasCls(el, 'perf-results__summary')) {
      label = A.ownText(el);
      valueEl = el.querySelector('.perf-results__summary-value');
      unitEl = el.querySelector('.perf-results__unit');
      hasBox = true;
    } else {
      if (!thrust) label = el.firstElementChild ? A.text(el.firstElementChild) : '';
      if (box) {
        hasBox = true;
        var spans = box.querySelectorAll('span');
        for (var i = 0; i < spans.length; i++) {
          if (A.hasCls(spans[i], 'perf-results__unit')) { if (!unitEl) unitEl = spans[i]; } else if (!valueEl) valueEl = spans[i];
        }
      }
    }
    if (!label) return null;
    var text = label;
    if (hasBox) {
      var v = valueEl ? A.text(valueEl) : '', u = unitEl ? A.text(unitEl) : '';
      text += ': ' + (v || '-') + (v && !/^-+$/.test(v) && u ? ' ' + u : '');
    }
    if (on) text += ' (selected)';
    return { label: label, text: text };
  };

  // What the OIS answers to a press or a text a moment later, said once as a line of the page for A.NOTE_MS: a taken value queued
  // (ois-toast:), a refused one as the tablet's (set-not-taken:).
  A.NOTE_MS = 6000;
  A.notes = {};
  A.note = function (id, text, refused) {
    A.notes[id] = { kind: 'alert', live: refused ? 'assertive' : 'polite', text: text, key: (refused ? 'set-not-taken:' : 'ois-toast:') + id, until: Date.now() + A.NOTE_MS };
  };
  A.noteOf = function (id) {
    var n = A.notes[id];
    if (n && n.until <= Date.now()) { delete A.notes[id]; n = null; }
    return n ? { kind: n.kind, live: n.live, text: n.text, key: n.key } : null;
  };

  // AIRPORT MANAGEMENT's rows: a slot (FROM, TO, ALTN, ARPT1 to ARPT4), its ICAO box, the airport's name (dashes: none), the plan's
  // airport as a button that fills it in, CLEAR.
  A.AIRPORT_ROW = 'airport-management__row';
  A.airportRow = function (row) {
    var q = function (c) { return row.querySelector('.airport-management__' + c); };
    var slot = q('slot'), name = q('name'), fill = q('fill'), shown = name ? A.text(name) : '';
    return { slot: slot ? A.text(slot) : '', input: q('input'), name: /^-*$/.test(shown) ? '' : shown, fill: fill ? fill.querySelector('button') : null, clear: q('clear') };
  };
  // What a row was asked for, until the OIS has answered: its name comes after its code, so a code beside the old name is no answer yet.
  A.AIRPORT_CHECK_MS = 700;    // after it, a typed code the box no longer holds was refused
  A.AIRPORT_WAIT_MS = 5000;
  A.airportAsked = {};
  A.askAirport = function (r, want, typed) { A.airportAsked[r.slot] = { want: want, typed: typed, name: r.name, at: Date.now() }; delete A.notes[r.slot]; };
  A.settleAirport = function (r) {
    var p = A.airportAsked[r.slot];
    if (!p) return;
    var age = Date.now() - p.at, late = age >= A.AIRPORT_WAIT_MS, has = r.input ? A.norm(r.input.value).toUpperCase() : '', text = '', refused = false;
    if (!p.want) {
      if (!has && !r.name) text = r.slot + ': empty';
      else if (late) { text = r.slot + ' was not cleared: the OIS shows ' + (has || r.name); refused = true; }
    } else if (has === p.want) {
      if (r.name && (late || r.name !== p.name)) text = r.slot + ': ' + has + ', ' + r.name;
      else if (late) { text = r.slot + ' was not set to ' + p.want + ': the OIS shows no airport for it'; refused = true; }
    } else if (late || (p.typed && age >= A.AIRPORT_CHECK_MS)) { text = r.slot + ' was not set to ' + p.want + ': the OIS shows ' + (has || 'nothing'); refused = true; }
    if (!text) return;
    delete A.airportAsked[r.slot];
    A.note(r.slot, text, refused);
  };
  // A press on a row's planned airport or CLEAR is answered as a typed code is.
  A.askedByPress = function (e) {
    var row = e.closest ? e.closest('.' + A.AIRPORT_ROW) : null, r = row ? A.airportRow(row) : null;
    if (r && e === r.fill) A.askAirport(r, A.text(e).toUpperCase(), false);
    else if (r && e === r.clear) A.askAirport(r, '', false);
    else if (e.closest && e.closest('.runway-dialog__top')) A._dialogActed = Date.now();
  };
  // The box takes its code as it is left: a blur the view did not send (a view without the focus sends none) is sent.
  A.typeAirport = function (r, text) {
    var e = r.input, want = A.norm(text).toUpperCase(), has = A.norm(e.value).toUpperCase(), asked = A.airportAsked[r.slot], left = false;
    // The window sends a text at Enter and once more as its box is left: the second changes nothing.
    if (asked ? asked.want === want : has === want && (!want || r.name)) return;
    A.askAirport(r, want, true);
    var onBlur = function () { left = true; };
    e.addEventListener('blur', onBlur);
    A.type(e, want);
    e.removeEventListener('blur', onBlur);
    if (!left) e.dispatchEvent(new Event('blur'));
  };

  // CHARTS of an airport just chosen holds its code alone for a second, without its name and categories (live 2026-12-25): its title says
  // so (", loading": the window keeps the focus there), for CHARTS_LOAD_MS at the most.
  A.CHARTS_LOAD_MS = 10000;
  A._chartsAsked = 0;
  A.chartsLoading = function (panel) {
    if (panel.querySelector('.charts-category')) { A._chartsAsked = 0; return false; }
    if (!A._chartsAsked) A._chartsAsked = Date.now();
    return Date.now() - A._chartsAsked < A.CHARTS_LOAD_MS;
  };

  // The airport and runway dialog's runways, said as they appear after an ICAO or a key of the dialog (within DIALOG_WAIT_MS), never
  // as the dialog opens.
  A.DIALOG_WAIT_MS = 15000;
  A._dialogActed = 0;
  A._dialogRuns = null;
  A.noteRunways = function (dlg) {
    var runs = dlg.querySelectorAll('.runway-dialog__list:not(.runway-dialog__list--intersections) .runway-dialog__runway'), names = [];
    for (var i = 0; i < runs.length; i++) names.push(A.text(runs[i]).split(' - ')[0]);
    var now = names.join(', '), before = A._dialogRuns;
    A._dialogRuns = now;
    if (now && before !== null && now !== before && Date.now() - A._dialogActed < A.DIALOG_WAIT_MS)
      A.note('runways', names.length + (names.length === 1 ? ' runway: ' : ' runways: ') + now);
  };

  A.collectPage = function () {
    try {
      var all = document.body.querySelectorAll('*');
      var i, e;
      for (i = 0; i < all.length; i++) {
        all[i].removeAttribute(A.ATTR);
        all[i].removeAttribute(A.OWN);
      }
      var out = [], page = '', idx = 0, seen = {};
      A._secretEls = [];   // the boxes this read stamped as secret (A.setValue's check of a secret set)
      A._keys = {};        // the key of each number this read stamped (A.target)
      // The page on screen is named before the walk, by the menu bar's .page-name.
      var named = A.shownPageName();
      if (named !== null) page = named;
      var streamer = A.streamerScope();
      // Flt Folder: the section buttons (each with the anchor it leads to), the anchors' names and the headings the OFP shows.
      var ofpButtons = [], ofpShown = {}, ofpNames = {};
      var push = function (el, item) {
        if (el) { idx++; el.setAttribute(A.ATTR, String(idx)); item.idx = idx; A._keys[idx] = item.key; } else item.idx = 0;
        out.push(item);
      };

      // A text box of the 2.0.0 OIS, named by its label and unit; a secret one by its length only (A350-12).
      var pushInput = function (input, label, unit, key) {
        var hide = A.isSecret(input, label, streamer);
        if (hide) A._secretEls.push(input);
        push(input, { kind: '', controlType: 'text', text: hide ? A.hiddenName(label, input.value) : (unit ? label + ', ' + unit : label),
          value: input.value, disabled: input.disabled, key: key || 'field:' + label, secret: hide || undefined });
      };
      var pushNote = function (id) { var n = A.noteOf(id); if (n) push(null, n); };
      var alertLine = function (text) { push(null, { kind: 'alert', live: 'assertive', text: text, key: 'ois-result:' + text }); };
      // The results block of T.O PERF and LDG PERF: the OIS's own title, its message line, then one line per figure. Its place in
      // the read is kept (resultsAt) so a computed answer is read where the results are drawn.
      var resultsAt = null, computing = false;
      var readResults = function (block) {
        var head = block.querySelector('.details-panel__header'), title = head ? A.text(head) : '';
        if (title) push(null, { kind: 'heading', level: 2, text: title, key: 'heading:' + title });
        var from = out.length;
        var parts = block.querySelectorAll('.perf-page__message, .perf-results__summary, .perf-results__row, .ldg-perf-results__warning > div, .perf-page__notice');
        for (var q = 0; q < parts.length; q++) {
          var part = parts[q];
          if (!A.shown(part)) continue;
          if (A.hasCls(part, 'perf-page__message')) { var mt = A.text(part); if (mt) alertLine(mt); continue; }
          if (A.hasCls(part, 'perf-page__notice')) {
            var nt2 = A.text(part);
            if (nt2) push(null, { kind: 'alert', live: 'polite', text: nt2, key: 'ois-notice:' + nt2 });
            continue;
          }
          if (A.hasCls(part, 'perf-results__summary') || A.hasCls(part, 'perf-results__row')) {
            var rl3 = A.resultLine(part);
            if (rl3) push(null, { kind: 'static', text: rl3.text, key: 'readout:' + rl3.label });
            continue;
          }
          var wt = A.text(part);   // a warning line of LDG PERF, drawn only while it applies
          // It comes with a valid result: its own key, never the error line's (an error ends the wait for the answer).
          if (wt) push(null, { kind: 'alert', live: 'assertive', text: wt, key: 'ois-warning:' + wt });
        }
        // The runway picture repeats LD, FLD and the stop margins as figures: the read-outs say them.
        var pics = block.querySelectorAll('.ldg-perf-results__runway');
        for (var pc2 = 0; pc2 < pics.length; pc2++) A.own(pics[pc2]);
        A.own(block);
        resultsAt = { from: from, to: out.length };
      };
      // The airport and runway dialog (a click on AIRPORT or RWY opens it): the ICAO box, the three keys the OIS prints, its
      // message line, the runway and intersection lists and the runway's figures.
      var readDialog = function (dlg) {
        A.own(dlg);
        var head = dlg.querySelector('.runway-dialog__header'), title = head ? A.text(head) : '';
        // (ois-panel: the window takes the focus into it as it opens, and back to the button pressed as it closes)
        if (title) push(null, { kind: 'heading', level: 2, text: title, key: 'ois-panel:' + title });
        var icao = dlg.querySelector('.runway-dialog__icao input'), top = dlg.querySelector('.runway-dialog__top');
        if (icao && A.shown(icao)) {
          var il = top && top.firstElementChild && top.firstElementChild.tagName === 'SPAN' ? A.text(top.firstElementChild) : 'ICAO';
          pushInput(icao, il || 'ICAO', '', 'rwy-dialog:' + (il || 'ICAO'));
        }
        var keys = top ? top.querySelectorAll('button') : [];
        for (var kb = 0; kb < keys.length; kb++) {
          var kt = A.text(keys[kb]);
          if (kt && A.shown(keys[kb])) push(keys[kb], { kind: 'button', text: kt, clickable: true, disabled: A.isDisabled(keys[kb]), key: 'rwy-dialog:' + kt });
        }
        var msgEl = dlg.querySelector('.runway-dialog__message'), msg = msgEl ? A.text(msgEl) : '';
        if (msg) push(null, { kind: 'alert', live: 'assertive', text: msg, key: 'ois-result:dialog:' + msg });   // its own line, apart from the page's
        A.noteRunways(dlg);
        pushNote('runways');
        var cols = dlg.querySelectorAll('.runway-dialog__column');
        for (var ci = 0; ci < cols.length; ci++) {
          var ctEl = cols[ci].querySelector('.runway-dialog__column-title'), ct2 = ctEl ? A.text(ctEl) : '';
          if (ct2) push(null, { kind: 'heading', level: 3, text: ct2, key: 'heading:' + ct2 });
          var runs = cols[ci].querySelectorAll('.runway-dialog__runway');
          for (var ru = 0; ru < runs.length; ru++) {
            var rt = A.text(runs[ru]);
            if (rt) push(runs[ru], { kind: 'button', text: rt + (A.hasCls(runs[ru], 'runway-dialog__runway--selected') ? ' (selected)' : ''), clickable: true,
              key: 'runway:' + ct2 + ':' + rt, announceChange: true });
          }
          var dets = cols[ci].querySelectorAll('.runway-dialog__detail');
          for (var di = 0; di < dets.length; di++) {
            var dl = dets[di].firstElementChild ? A.text(dets[di].firstElementChild) : '';
            if (!dl) continue;
            var dIn = dets[di].querySelector('input'), dUnitEl = dets[di].querySelector('.runway-dialog__detail-unit'), dUnit = dUnitEl ? A.text(dUnitEl) : '';
            if (dIn) { pushInput(dIn, dl, dUnit, 'rwy-dialog:' + dl); continue; }
            var dvEl = dets[di].querySelector('.runway-dialog__detail-value'), dv = dvEl ? A.text(dvEl) : '';
            push(null, { kind: 'static', text: dl + ': ' + (dv || '-') + (dv && !/^-+$/.test(dv) && dUnit ? ' ' + dUnit : ''), key: 'rwy-dialog:' + dl });
          }
        }
      };
      var pops = document.querySelectorAll('.popup-overlay');
      for (var pp = 0; pp < pops.length; pp++)
        if (A.shown(pops[pp]) && /Computation is running/i.test(pops[pp].textContent)) computing = true;

      var rwDialog = document.querySelectorAll('.runway-dialog'), rwOpen = false;
      for (var rw = 0; rw < rwDialog.length; rw++) if (A.shown(rwDialog[rw])) rwOpen = true;
      if (!rwOpen) A._dialogRuns = null;
      // What the OIS was asked in a panel that has closed since has no answer to wait for; a line past its time is dropped wherever it stood.
      var amPanel = document.querySelector('.airport-management');
      if (!amPanel || !A.shown(amPanel)) A.airportAsked = {};
      var cmPanel = document.querySelector('.charts-manager');
      if (!cmPanel || !A.shown(cmPanel)) A._chartsAsked = 0;
      for (var nid in A.notes) A.noteOf(nid);

      var walk = A.readingOrder(all);
      for (i = 0; i < walk.length; i++) {
        e = walk[i];
        // 2.0.0's on-screen keypad is the OIS's own way to type into a box; MSFSBA types into the box itself, and its keys are no controls.
        if (A.owned(e) || !A.shown(e) || (e.closest && e.closest('.virtual-keyboard'))) continue;
        var tag = e.tagName;
        // The 2.0.0 menu bar: the page's name (read as the window's title), the header dropdown and the registration.
        if (A.hasCls(e, 'page-name')) { A.own(e); continue; }
        if (A.hasCls(e, 'menu-dropdown__trigger')) {
          var dropdown = e.closest('.menu-dropdown'), dropOpen = !!dropdown && dropdown.getAttribute('data-open') === 'true';
          A.own(e);
          push(e, { kind: 'button', text: 'Menu' + (dropOpen ? ' (expanded)' : ' (collapsed)'), clickable: true, key: 'button:Menu', announceChange: true });
          continue;
        }
        if (A.hasCls(e, 'menu-dropdown__body')) {
          // Closed, it holds the page's own entries again: not read twice. Open, its entries are read (below), its titles are not.
          var openDrop = e.closest('.menu-dropdown');
          if (!openDrop || openDrop.getAttribute('data-open') !== 'true') A.own(e);
          continue;
        }
        if (A.hasCls(e, 'menu-column-title') && e.closest('.menu-dropdown__body')) { A.own(e); continue; }
        if (A.hasCls(e, 'menu-registration')) {
          A.own(e);
          var regEl = e.querySelector('.menu-registration__reg'), typeEl = e.querySelector('.menu-registration__type');
          var reg = regEl ? A.text(regEl) : '', regType = typeEl ? A.text(typeEl) : '';
          if (reg || regType) push(null, { kind: 'static', text: reg && regType ? reg + ', ' + regType : reg || regType, key: 'readout:registration' });
          continue;
        }
        if (A.hasCls(e, 'runway-dialog')) { readDialog(e); continue; }
        if (A.hasCls(e, 'perf-page__results')) { readResults(e); continue; }
        // A choice list: open, its choices are read first as a list of buttons with Cancel (the page under it is read after); closed,
        // the row is one control with its value and its options, and none of the options is a control of its own.
        if (A.hasCls(e, 'select-popover__overlay')) {
          A.own(e);
          var opop = e.closest('.select-popover'), orow = opop ? opop.querySelector('.selectable-row') : null, olabel = orow ? A.rowLabelText(orow) : '';
          if (olabel) push(null, { kind: 'heading', level: 3, text: olabel, key: 'heading:' + olabel });
          var oopts = opop ? A.popoverOptions(opop) : [];
          for (var oi = 0; oi < oopts.length; oi++)
            push(oopts[oi].el, { kind: 'button', text: oopts[oi].text + (oopts[oi].selected ? ' (selected)' : ''), clickable: true, key: 'popover:' + olabel + ':' + oopts[oi].text });
          var ocancel = e.querySelector('.select-popover__cancel');
          if (ocancel) push(ocancel, { kind: 'button', text: A.text(ocancel), clickable: true, key: 'popover:' + olabel + ':' + A.text(ocancel) });
          continue;
        }
        if (A.hasCls(e, 'select-popover')) {
          var prow = e.querySelector('.selectable-row'), plabel = prow ? A.rowLabelText(prow) : '';
          if (prow) A.own(prow);
          if (A.popoverOpen(e)) continue;   // its choices are read as the list that is open
          A.own(e);
          var pvEl = e.querySelector('.select-popover__value'), popts = A.popoverOptions(e), ptxt = [];
          for (var po = 0; po < popts.length; po++) ptxt.push(popts[po].text);
          push(e, { kind: '', controlType: 'select', text: plabel, value: pvEl ? A.text(pvEl) : '', options: ptxt, clickable: true, key: 'field:' + plabel });
          continue;
        }
        if (A.hasCls(e, 'selectable-row')) {
          var srLabel = A.rowLabelText(e), srValue = A.rowValueText(e), srInput = A.rowInput(e);
          A.own(e);
          if (srInput) {
            // Flt Ops Sts marks a row with nothing entered with a visible .flt-ops-sts__missing (hidden once it is filled): said after
            // the label; the key stays the label, so the field is not rebuilt under the pilot when it is filled.
            var srMark = e.querySelector('.flt-ops-sts__missing');
            pushInput(srInput, srLabel, srMark && A.shown(srMark) ? (srValue ? srValue + ', missing' : 'missing') : srValue, 'field:' + srLabel);
          }
          else if (A.hasCls(e, 'selectable-row--clickable'))
            push(e, { kind: 'button', text: srValue ? srLabel + ': ' + srValue : srLabel, clickable: true, key: 'button:' + srLabel });
          else push(null, { kind: 'static', text: srValue ? srLabel + ': ' + srValue : srLabel, key: 'readout:' + srLabel });
          continue;
        }
        // A unit key beside its name (WEIGHT T, ALTIMETER hpa, DISTANCE M, PRESETS Default): each press steps it, so the label carries
        // the state. The presets button opens a menu instead, and the menu's own items are read when it is shown.
        if (A.hasCls(e, 'perf-inputs__unit-switch')) {
          var usBtn = null, usAll = e.querySelectorAll('button.flysmart-btn');
          for (var ub = 0; ub < usAll.length; ub++) if (!usBtn && !A.hasCls(usAll[ub], 'action-menu-button__item')) usBtn = usAll[ub];
          var usName = A.ownText(e);
          if (usBtn && usName && A.shown(usBtn)) {
            A.own(usBtn);
            var usText = usName + ': ' + A.text(usBtn);
            if (A.hasCls(e.parentElement, 'perf-defaults')) push(usBtn, { kind: 'button', text: usText, clickable: true, disabled: A.isDisabled(usBtn), key: 'button:' + usName });
            else push(usBtn, { kind: 'button', text: usText, clickable: true, disabled: A.isDisabled(usBtn), key: 'cycler:' + usName, announceChange: true });
            continue;
          }
        }

        // The Loadsheet's details panel (LOAD AND FUEL, LIMITING WEIGHTS or DOW/DOCG: the one the OIS shows): its header is a
        // heading; each value box is a line of its own, the box's label first ("MAX TAKEOFF WEIGHT T: 283.0"); its sections are
        // headings. A glued "label" "value" would read as one run ("PAX TOTAL--").
        if (A.hasCls(e, 'details-panel__header') || A.hasCls(e, 'load-fuel-details__section-title') || A.hasCls(e, 'flt-folder__title') ||
            A.hasCls(e, 'ois-options__title')) {
          A.own(e);
          var dpt = A.text(e);
          if (dpt) push(null, { kind: 'heading', level: A.hasCls(e, 'load-fuel-details__section-title') ? 3 : 2, text: dpt, key: 'heading:' + dpt });
          continue;
        }
        if (A.hasCls(e, 'value-box')) {
          A.own(e);
          var vbl = e.querySelector('.value-box__label'), vbv = e.querySelector('.value-box__value');
          var vbLabel = vbl ? A.text(vbl) : '', vbValue = vbv ? A.text(vbv) : '';
          if (vbLabel) push(null, { kind: 'static', text: vbLabel + ': ' + (vbValue || '-'), key: 'readout:' + vbLabel });
          continue;
        }
        // The Loadsheet's SET ZFW and SET FUEL: a button that opens a list of four ways to load (INSTANT, REALISTIC - FAST, REALISTIC -
        // REALTIME, LOAD WITH GSX), its choices beside it while it is open (action-menu-button--open). Each choice says whose it is.
        if (A.hasCls(e, 'action-menu-button') && e.closest && e.closest('.loadsheet-footer')) {
          A.own(e);
          var amBtn = null;
          for (var amc = e.firstElementChild; amc; amc = amc.nextElementSibling) if (amc.tagName === 'BUTTON') amBtn = amc;
          var amName = amBtn ? A.text(amBtn) : '';
          if (!amName) continue;
          var amOpen = A.hasCls(e, 'action-menu-button--open');
          push(amBtn, { kind: 'button', text: amName + (amOpen ? ' (expanded)' : ' (collapsed)'), clickable: true, disabled: A.isDisabled(amBtn),
            key: 'button:' + amName, announceChange: true });
          var amItems = e.querySelectorAll('.action-menu-button__item');
          for (var ami = 0; amOpen && ami < amItems.length; ami++) {
            var amText = A.text(amItems[ami]);
            if (amText && A.shown(amItems[ami]))
              push(amItems[ami], { kind: 'button', text: amName + ': ' + amText, clickable: true, disabled: A.isDisabled(amItems[ami]), key: 'button:' + amName + ': ' + amText });
          }
          continue;
        }
        // Flt Folder's section list (the OFP's own contents): under a heading of its own, the open section marked; a press leads to
        // that section's heading in the OFP (`jump`, resolved once the OFP is read: a section with no line of its own leads to the
        // next one that has).
        if (tag === 'BUTTON' && A.hasCls(e, 'btn-ofp-section')) {
          A.own(e);
          var secName = A.text(e), secId = A.ofpAnchorOf(e);
          if (!secName) continue;
          if (!seen.ofpSections) { seen.ofpSections = 1; push(null, { kind: 'heading', level: 2, text: 'Sections', key: 'heading:Sections' }); }
          var secBtn = { kind: 'button', text: secName + (A.hasCls(e, 'active') ? ' (selected)' : ''), clickable: true, disabled: A.isDisabled(e), key: 'button:' + secName };
          push(e, secBtn);
          if (secId) { ofpNames[secId] = secName; ofpButtons.push({ item: secBtn, id: secId }); }
          continue;
        }
        // Terml Chart's rows (live 2026-12-19). In AIRPORT MANAGEMENT and CLIPS MANAGER a row is one pressable item reading its code and
        // text once ("FROM EDHI", "EDHI AGC"), the active one marked. In the CHARTS panel a category is pressable (the active one marked);
        // an available chart's SELECT and ADD CLIP, and a clip's REMOVE, name their chart (the OIS's word first, the row's name after,
        // each with a key that holds the name); a clip's name is pressable too (a click on it opens the chart), read as the name alone.
        if (A.hasCls(e, 'charts-row')) {
          A.own(e);
          var crSel = A.hasCls(e, 'active') ? ' (selected)' : '';
          if (A.hasCls(e, 'charts-category')) {
            var crCat = A.text(e);
            if (crCat) push(e, { kind: 'button', text: crCat + crSel, clickable: true, key: 'ois-chart-category:' + crCat, announceChange: true });
            continue;
          }
          var crNameEl = e.querySelector('.charts-row__name'), crName = crNameEl ? A.text(crNameEl) : '';
          if (crNameEl) {
            if (!crName) continue;
            if (!e.querySelector('.charts-row__add'))
              push(crNameEl.querySelector('span') || crNameEl, { kind: 'button', text: crName, clickable: true, key: 'ois-chart-clip:' + crName });
            var crBtns = e.querySelectorAll('button');
            for (var cb2 = 0; cb2 < crBtns.length; cb2++) {
              var crWord = A.text(crBtns[cb2]);
              if (crWord && A.shown(crBtns[cb2]))
                push(crBtns[cb2], { kind: 'button', text: crWord + ' ' + crName, clickable: true, disabled: A.isDisabled(crBtns[cb2]),
                  key: 'ois-chart-key:' + crWord + ':' + crName });
            }
            continue;
          }
          var crParts = [];
          for (var crc = e.firstElementChild; crc; crc = crc.nextElementSibling) { var crPart = A.text(crc); if (crPart) crParts.push(crPart); }
          var crRow = crParts.join(' ');
          if (crRow) push(e, { kind: 'button', text: crRow + crSel, clickable: true, key: 'ois-chart-row:' + crRow });
          continue;
        }
        // A charts pop-up drawn over the page: AIRPORT MANAGEMENT's list, whose title ends in ">" and opens the panel of that name, and
        // CLIPS MANAGER, whose title counts its clips ("1 / 2"). (ois-panel: as the runway dialog's)
        if (A.hasCls(e, 'charts-popup__title')) {
          A.own(e);
          var cpFirst = e.firstElementChild ? A.text(e.firstElementChild) : A.text(e);
          var cpMore = e.children.length > 1 ? A.text(e.lastElementChild) : '';
          if (!cpFirst) continue;
          if (cpMore === '>') push(e, { kind: 'button', text: cpFirst, clickable: true, key: 'ois-panel:' + cpFirst });
          else push(null, { kind: 'heading', level: 2, text: cpFirst + (cpMore ? ', ' + cpMore : ''), key: 'ois-panel:' + cpFirst });
          continue;
        }
        // A charts panel, drawn over the whole page (read alone): AIRPORT MANAGEMENT, or CHARTS, titled with the airport. Their keys are
        // their own: the window tells the panel from the list it was opened from by it.
        if (A.hasCls(e, 'charts-panel__title')) {
          A.own(e);
          var chartsPanel = e.closest('.charts-manager');
          push(null, { kind: 'heading', level: 2, key: 'ois-panel:' + (chartsPanel ? 'charts' : 'airports'),
            text: (A.text(e) || (chartsPanel ? 'CHARTS' : 'AIRPORT MANAGEMENT')) + (chartsPanel && A.chartsLoading(chartsPanel) ? ', loading' : '') });
          continue;
        }
        if (A.hasCls(e, 'charts-manager__header')) {
          A.own(e);
          var cmHead = A.text(e);
          if (cmHead) push(null, { kind: 'heading', level: 3, text: cmHead, key: 'heading:' + cmHead.replace(/\s*\d+ \/ \d+$/, '') });
          continue;
        }
        if (A.hasCls(e, A.AIRPORT_ROW)) {
          A.own(e);
          var ar = A.airportRow(e), arKey = 'airport-slot:' + ar.slot;
          A.settleAirport(ar);
          if (ar.input) pushInput(ar.input, ar.slot, 'ICAO', arKey);
          if (ar.name) push(null, { kind: 'static', text: ar.slot + ': ' + ar.name, key: arKey + ':name' });
          if (ar.fill && A.shown(ar.fill) && A.text(ar.fill))
            push(ar.fill, { kind: 'button', text: ar.slot + ': use planned ' + A.text(ar.fill), clickable: true, disabled: A.isDisabled(ar.fill), key: arKey + ':fill' });
          if (ar.clear && A.shown(ar.clear))
            push(ar.clear, { kind: 'button', text: A.text(ar.clear) + ' ' + ar.slot, clickable: true, disabled: A.isDisabled(ar.clear), key: arKey + ':clear' });
          pushNote(ar.slot);
          continue;
        }
        // OIS Settings (the Options page): a label over a group of radios, each with its own label; the one checked is the value.
        if (A.hasCls(e, 'tabs__header')) { A.own(e); continue; }   // its one tab repeats the page's title
        if (A.hasCls(e, 'ois-options__field')) {
          A.own(e);
          var ofLabelEl = e.querySelector('.ois-options__label'), ofLabel = ofLabelEl ? A.text(ofLabelEl) : '';
          var ofRadios = e.querySelectorAll('input[type=radio]'), ofOpts = [], ofValue = '';
          for (var orx = 0; orx < ofRadios.length; orx++) {
            var ofl = ofRadios[orx].id ? e.querySelector('label[for="' + ofRadios[orx].id + '"]') : null;
            var ofWord = ofl ? A.text(ofl) : '';
            ofOpts.push(ofWord);
            if (ofRadios[orx].checked) ofValue = ofWord;
          }
          if (ofLabel && ofOpts.length) push(e, { kind: '', controlType: 'select', text: ofLabel, value: ofValue, options: ofOpts, clickable: true, key: 'field:' + ofLabel });
          continue;
        }
        // AOC's tree: a folder's name (INBOXES, REQUESTS, REPORTS) is a heading, a box is pressable with the open one marked; a box
        // that is also a folder (SENT) is pressable.
        if (A.hasCls(e, 'aoc__tree-item')) {
          A.own(e);
          var atx = A.text(e);
          if (!atx) continue;
          if (A.hasCls(e, 'aoc__tree-item--selectable'))
            push(e, { kind: 'button', text: atx + (A.hasCls(e, 'selected') ? ' (selected)' : ''), clickable: true, key: 'aoc:' + atx });
          else push(null, { kind: 'heading', level: 2, text: atx, key: 'heading:' + atx });
          continue;
        }
        var own = A.ownText(e);

        // Pop-ups answer a press and are spoken as they appear: the notie toast ("Please enter a
        // departure airport") and a confirmation dialog, whose buttons are read after it.
        if (A.hasCls(e, 'notie-container')) {
          // A spent toast slides up off the screen (top: -112px) and stays in the DOM at full size.
          if (e.getBoundingClientRect().bottom <= 0) { A.own(e); continue; }
          var inner = e.querySelector('.notie-textbox-inner') || e;
          A.own(inner);
          if (inner !== e) A.own(e);
          var nt = A.text(inner);
          // A confirmation's answers are divs inside the toast (the OIS's notie "Yes" / "Cancel" buttons), pressable
          // after its question; a plain toast has none.
          var answers = e.querySelectorAll('.notie-button');
          // A toast with no answer is queued, never interrupting (the aircraft's "Autosave completed" comes every ten
          // minutes); its pause toast stays on the page as plain text and is not spoken by itself.
          if (nt && answers.length) push(null, { kind: 'alert', live: 'assertive', text: nt, key: 'ois-dialog:' + nt });
          else if (nt && nt.indexOf('SIMULATION PAUSED') === 0) push(null, { kind: 'static', text: nt, key: 'ois-toast:' + nt });
          else if (nt) push(null, { kind: 'alert', live: 'polite', text: nt, key: 'ois-toast:' + nt });
          for (var na = 0; na < answers.length; na++) {
            var answer = A.text(answers[na]);
            if (answer && A.visible(answers[na])) push(answers[na], { kind: 'button', text: answer, clickable: true });
          }
          continue;
        }
        var dlg = A.dialogText(e);
        if (dlg !== null) {
          if (dlg) push(null, { kind: 'alert', live: 'assertive', text: dlg, key: 'ois-dialog:' + dlg });
          continue;
        }

        if (tag === 'BUTTON' && A.hasCls(e, 'shortcut-btn')) {
          // The eight icon-only shortcuts at the top right, under a heading of their own; the page they open is marked while it is
          // on screen (its list item is .active).
          A.own(e);
          if (!seen.shortcuts) { seen.shortcuts = 1; push(null, { kind: 'heading', level: 2, text: 'Shortcuts', key: 'heading:Shortcuts' }); }
          var scName = A.shortcutName(e), scItem = e.closest('.shortcuts-item');
          push(e, { kind: 'button', text: scName + (scItem && A.hasCls(scItem, 'active') ? ' (current page)' : ''), clickable: true,
            disabled: A.isDisabled(e), key: 'ois-shortcut:' + scName });
          continue;
        }
        if (tag === 'BUTTON' && A.hasCls(e, 'menu-button') && e.querySelector('.menu-button__label')) {
          // An entry of the Flt Ops Menu page or of the header dropdown (open): named by its label; the dropdown marks the page on
          // screen (.active) and its entries say they are the menu's.
          A.own(e);
          var meName = A.menuEntryName(e);
          if (!meName) continue;
          if (e.closest('.menu-dropdown__body')) {
            push(e, { kind: 'button', text: 'Menu: ' + meName + (A.hasCls(e, 'active') ? ' (current page)' : ''), clickable: true,
              disabled: A.isDisabled(e), key: 'ois-menu:' + meName });
          } else {
            push(e, { kind: 'button', text: meName, clickable: true, disabled: A.isDisabled(e), key: 'button:' + meName });
          }
          continue;
        }
        // A key that is only an icon (rotate, center to fit, day / night, the pager chevrons, Enroute's aircraft): named by its icon.
        if (tag === 'BUTTON' && !A.norm(e.innerText)) {
          var ik = A.iconKey(e);
          if (ik) {
            A.own(e);
            push(e, { kind: 'button', text: ik.name + (ik.mark && A.hasCls(e, 'active') ? ' (selected)' : ''), clickable: true,
              disabled: A.isDisabled(e), key: ik.key });
            continue;
          }
        }
        if (tag === 'BUTTON' || A.hasCls(e, 'is-button')) {
          var bt = A.buttonText(e);
          A.own(e);
          if (!bt) continue;
          push(e, { kind: 'button', text: bt + (A.hasCls(e, 'active') ? ' (selected)' : ''), clickable: true, disabled: A.isDisabled(e), key: 'button:' + bt });
          continue;
        }

        if (/^H[1-6]$/.test(tag)) {
          var nb = e.nextElementSibling;
          if (nb && (nb.tagName === 'BUTTON' || A.hasCls(nb, 'is-button'))) continue;   // read with its button
          var ht = A.norm(e.innerText).replace(/\s*\*\s*required$/, '');
          A.own(e);
          if (ht) push(null, { kind: 'heading', level: tag === 'H1' ? 2 : 3, text: ht, key: 'heading:' + ht });
          continue;
        }

        // AOC's message table (a row per message: preview, time, the "**" new marker) under its tree (above); its column headings
        // (MSG, ZULU, NEW) are not read.
        if (tag === 'THEAD') { A.own(e); continue; }
        if (tag === 'TR' && e.parentElement && e.parentElement.tagName === 'TBODY' && e.closest('.aoc__table')) {
          A.own(e);
          if (!seen.messages) { seen.messages = 1; push(null, { kind: 'heading', level: 2, text: 'Messages', key: 'heading:Messages' }); }
          var tds = e.querySelectorAll('td');
          var preview = tds[0] ? A.text(tds[0]).replace(/-{3,}\.*|\.{3,}/g, '').replace(/\s+$/, '') : '';
          var zulu = tds[1] ? A.text(tds[1]) : '', isNew = tds[2] ? A.text(tds[2]) !== '' : false;
          push(e, { kind: 'button', text: preview + (zulu ? ', ' + zulu + 'Z' : '') + (isNew ? ', new' : ''), clickable: true, key: 'msg:' + (e.getAttribute('data-uid') || preview) });
          continue;
        }
        if (tag === 'PRE') {
          A.own(e);
          // A line an item: a line breaks at a BR or at a newline in the text, inside any element the PRE holds (the
          // OFP is a PRE of bold runs and text whose breaks are newlines, no BR: split at BR alone, it was one item).
          var lines = [], cur = '';
          var walkPre = function (n) {
            for (var pc = n.firstChild; pc; pc = pc.nextSibling) {
              if (pc.nodeType === 1 && pc.tagName === 'BR') { lines.push(cur); cur = ''; }
              else if (pc.nodeType === 1 && A.hasCls(pc, 'ofp-section-anchor')) {
                // A section's anchor (an empty div): what came before it is a line of its own, the anchor a mark between lines.
                if (A.norm(cur)) { lines.push(cur); cur = ''; }
                lines.push({ anchor: pc.id });
              }
              else if (pc.nodeType === 1 && pc.tagName === 'IMG') {
                // A map or chart of the OFP: a picture, said so (its alt text is the OIS's "Image no longer available").
                if (A.norm(cur)) { lines.push(cur); cur = ''; }
                lines.push({ picture: true });
              }
              else if (pc.nodeType === 1) walkPre(pc);
              else if (pc.nodeType === 3) {
                var parts = pc.nodeValue.split('\n');
                cur += parts[0];
                for (var pk = 1; pk < parts.length; pk++) { lines.push(cur); cur = parts[pk]; }
              }
            }
          };
          walkPre(e);
          lines.push(cur);
          var ofpDue = '';   // the section whose first line is next: a later anchor with no line between replaces it
          // A section's heading comes just before its first line, or its first picture.
          var ofpHeading = function () {
            if (!ofpDue) return;
            push(null, { kind: 'heading', level: 2, text: ofpNames[ofpDue], key: 'ofp:' + ofpDue });
            ofpShown[ofpDue] = 1;
            ofpDue = '';
          };
          for (var li = 0; li < lines.length; li++) {
            if (typeof lines[li] === 'object') {
              // Only an anchor the section list names counts (the pictures' own anchors, ofp-route, ofp-sigw-1, are none).
              if (lines[li].anchor && ofpNames[lines[li].anchor]) ofpDue = lines[li].anchor;
              else if (lines[li].picture) { ofpHeading(); push(null, { kind: 'static', text: A.CHART_PICTURE }); }
              continue;
            }
            var ln = A.norm(lines[li]);
            if (ln && !/^[-.=_*\s]+$/.test(ln)) {
              ofpHeading();
              push(null, { kind: 'static', text: ln });
            }
          }
          continue;
        }

        var pic = A.picture(e);
        if (pic) {
          A.own(e);
          push(null, { kind: 'static', text: pic });
          continue;
        }

        if (!own || A.decor(own)) continue;

        // Inline spans read as their parent's whole text, once.
        if (tag === 'SPAN' && e.parentElement && !A.owned(e.parentElement)) {
          var pt = A.norm(e.parentElement.innerText);
          A.own(e.parentElement);
          if (pt && !A.decor(pt)) push(null, { kind: 'static', text: pt });
          continue;
        }

        // A section title is a heading to jump by: a menu column's ("MISSION", "PERFORMANCE").
        if (A.hasCls(e, 'menu-column-title') && !e.firstElementChild) {
          A.own(e);
          push(null, { kind: 'heading', level: 2, text: own, key: 'heading:' + own });
          continue;
        }

        // A text with inline parts ("28.35 <span>% GWCG</span>") reads whole, once.
        if (e.firstElementChild) {
          A.own(e);
          // LOADSHEET's centre of gravity: "25.90 % ZFWCG" reads name first, as the page's other read-outs do.
          var cg = /^(\S+) % (ZFWCG|GWCG)$/.exec(A.text(e));
          push(null, { kind: 'static', text: cg ? cg[2] + ': ' + cg[1] + ' %' : A.text(e) });
          continue;
        }
        push(null, { kind: 'static', text: own });
      }
      // Each OFP section button leads to its section's heading, or the next one the OFP shows (its own, if none follows). The
      // buttons are in the order of their anchors in the OFP (the list is the OFP's own contents), so "the next one" is the
      // next button along that has a heading.
      for (var ob = 0; ob < ofpButtons.length; ob++) {
        var oj = ob;
        while (oj < ofpButtons.length && !ofpShown[ofpButtons[oj].id]) oj++;
        ofpButtons[ob].item.jump = 'ofp:' + ofpButtons[oj < ofpButtons.length ? oj : ob].id;
      }
      // A.covered is set by this read's own reading order (A.readingOrder, above): computeAnswer reads it to know the page behind an open
      // pop-up was not read this time.
      var arrived = A.computeAnswer(page, out, resultsAt, computing);
      if (arrived) A.answer = { page: page, text: arrived, at: Date.now() };
      // The answer stays ANSWER_KEEP_MS, read right after the results' read-outs, where they are drawn (design D6); a pop-up is
      // read first, so one still up never hides it, and a read the window drops would not lose it.
      var kept = A.answer;
      if (kept && (kept.page !== page || Date.now() - kept.at > A.ANSWER_KEEP_MS)) A.answer = kept = null;
      if (kept) {
        var first = out.length, k;
        if (resultsAt) {
          first = resultsAt.from;   // no read-outs: right under the results' title
          for (k = resultsAt.from; k < resultsAt.to; k++) if (out[k].kind === 'static' && out[k].key && out[k].key.indexOf('readout:') === 0) first = k + 1;
        }
        out.splice(first, 0, { idx: 0, kind: 'alert', live: 'assertive', text: kept.text, key: 'ois-result:compute' });
      }
      return JSON.stringify({ ok: true, page: page, elements: out });
    } catch (err) {
      A._dirty = true;   // a failed read is no read: the next scrape reads the page again, never "unchanged"
      return JSON.stringify({ ok: false, error: String(err && err.message || err) });
    }
  };

  // The dirty gate, as the MD-11 reader's (review 2026-10-29: every 600 ms poll shipped the whole page, 225 KB on the OFP,
  // parsed and hashed by the client each time): a scrape with nothing changed in the DOM since the last full one answers
  // {unchanged:true} and the client keeps what it has. Every FORCE_FULL_EVERY-th scrape is full whatever the flag (a change
  // the observer cannot see: a CSS animation moving a spent toast off the screen), and so is every scrape while a COMPUTE
  // answer is awaited or held, as it changes with time, not the DOM. The observer is disconnected while the page is read:
  // the reader's own stamping would otherwise dirty the next poll (the MD-11's self-trigger trap).
  A._everScraped = false;
  A._dirty = true;
  A._pollCount = 0;
  A._obs = null;
  A.OBSERVER_OPTS = { childList: true, subtree: true, characterData: true, attributes: true };
  A.FORCE_FULL_EVERY = 10;
  A._markDirty = function () { A._dirty = true; };

  A.scrape = function () {
    A._pollCount++;
    var forceFull = !A._everScraped || A._pollCount % A.FORCE_FULL_EVERY === 0 || !!A.answer || !!A.pendingCompute ||
      Object.keys(A.airportAsked).length > 0 || Object.keys(A.notes).length > 0;
    if (!A._dirty && !forceFull) return JSON.stringify({ ok: true, unchanged: true });
    A._dirty = false;   // cleared before the read: a change landing during it dirties the next poll
    A._everScraped = true;
    if (A._obs) { try { A._obs.disconnect(); } catch (e1) {} }
    try { return A.collectPage(); }
    catch (e) { A._dirty = true; throw e; }   // a failed read leaves the page to be read again
    finally { if (A._obs) { try { A._obs.observe(document.body, A.OBSERVER_OPTS); } catch (e2) {} } }
  };

  // COMPUTE (T.O PERF, LDG PERF) answers a few seconds after the press, where a sighted pilot sees the
  // RESULTS read-outs fill in: the window speaks them once as they arrive and hold for a read (the OIS may
  // fill a few first), the press's read-back. Only after a COMPUTE press, on its page, within
  // COMPUTE_WAIT_MS; a COMPUTE ending in an error line says only the error (its own alert), and results
  // emptied while computing wait for their values.
  A.COMPUTE_WAIT_MS = 30000;
  A.ANSWER_KEEP_MS = 3000;
  A.lastResults = null;
  A.pendingCompute = null;
  A.answer = null;
  A.covered = false;   // set by the reading order: a pop-up or dialog is open and the page behind it is not read

  // The lines of the results block (2.0.0: `at` is its range in the read, kept while it is read; the block is found by what it is,
  // never by a heading's words: the OIS titles it with the airport and runway once it holds a result).
  A.resultLines = function (out, at) {
    var lines = [];
    if (!at) return lines;
    for (var i = at.from; i < at.to; i++) {
      var it = out[i];
      if (it.kind === 'static' && it.key && it.key.indexOf('readout:') === 0) lines.push(it.text);
    }
    return lines;
  };

  // An error line of the results block ("ERR: MISSING INPUT DATA"); a warning (key ois-warning:) comes with a valid result and is none.
  A.resultError = function (out, at) {
    if (!at) return false;
    for (var i = at.from; i < at.to; i++)
      if (out[i].kind === 'alert' && out[i].key && out[i].key.indexOf('ois-result:') === 0) return true;
    return false;
  };

  // at: where the results block sits in the read; computing: the OIS's own "Computation is running" pop-up is up.
  A.computeAnswer = function (page, out, at, computing) {
    var p = A.pendingCompute;
    // A pop-up or dialog is open and the page behind it is not read (A.covered): the results are neither seen nor changed by it. The
    // OIS's own "Computation is running" pop-up still means the OIS is working; nothing else is learned until the page is read.
    if (A.covered) {
      if (p && computing && p.page === page) { p.busy = true; p.held = null; }
      return null;
    }
    var lines = A.resultLines(out, at), sig = lines.join('|');
    A.lastResults = { page: page, sig: sig };
    if (!p) return null;
    if (p.page !== page || Date.now() - p.at > A.COMPUTE_WAIT_MS) { A.pendingCompute = null; return null; }
    // A COMPUTE that ends in an error line says only the error, and what the block still shows is an older result, never this
    // press's: nothing of it is spoken as new, now or later.
    if (A.resultError(out, at)) { A.pendingCompute = null; A.answer = null; return null; }
    // While the OIS greys COMPUTE, or shows its own pop-up for the computation, it is still working (live, tour 2: it empties the
    // results but RWY and THS, fills them about a second later, and re-enables the key a few seconds after that): the results are
    // not final. Whatever they show then counts as the press's own, even a refill equal to the old values.
    var working = !!computing;
    for (var c = 0; c < out.length; c++)
      if (out[c].kind === 'button' && out[c].text === 'COMPUTE' && out[c].disabled) working = true;
    if (working) { p.busy = true; p.held = null; return null; }
    if (sig === p.sig && !p.busy) return null;
    var filled = false;
    for (var j = 0; j < lines.length; j++) if (/: /.test(lines[j]) && !/: -+( |$)/.test(lines[j])) filled = true;
    if (!filled) { p.sig = sig; return null; }   // emptied while it computes: the values come next
    if (p.held !== sig) { p.held = sig; return null; }   // filled: said once it holds for a read
    A.pendingCompute = null;
    return 'Results: ' + lines.join(', ');
  };

  A.find = function (idx) { return document.body.querySelector('[' + A.ATTR + '="' + idx + '"]'); };

  // The element a press or a set is for. Every full read numbers the items from 1 again, so a number alone can name another control by
  // the time the press lands: the window sends the item's key with it. A page changed since its last read is read again first, and the
  // item of that key is taken wherever it stands now; null when the page no longer holds it. With no key, the number alone. The next
  // scrape is full whatever the observer saw: a press or a set changes the page, and the window has not seen this read.
  A._keys = {};
  A.target = function (idx, key) {
    if (key && A._dirty) A.scrape();
    A._dirty = true;
    if (key && A._keys[idx] !== key) {
      var at = null, n = 0;
      for (var k in A._keys) if (A._keys[k] === key) { at = k; n++; }
      if (n !== 1) return null;
      idx = at;
    }
    return A.find(idx);
  };

  A.clickElement = function (idx, key) {
    try {
      var e = A.target(idx, key);
      if (!e) return key ? 'stale' : 'missing';
      if (A.norm(e.innerText) === 'COMPUTE' && A.lastResults) {
        A.pendingCompute = { page: A.lastResults.page, sig: A.lastResults.sig, at: Date.now() };
        A.answer = null;   // an answer of an earlier COMPUTE still being held is old once this press is made, never read as its result
      }
      A.askedByPress(e);
      A.press(e);
      return 'ok';
    } catch (err) { return 'error: ' + err.message; }
  };

  // secret (true from the window: text typed into a secret box) goes only into a box the last read stamped secret; anything else the
  // index names now (the page was re-stamped meanwhile) is left untouched (final review 3, M1).
  A._secretEls = [];
  A.setValue = function (idx, text, secret, key) {
    try {
      var e = A.target(idx, key);
      if (!e) return key ? 'stale' : 'missing';
      if (secret === true && A._secretEls.indexOf(e) < 0) return 'not a secret box';
      if (e.querySelector('input[type=radio]')) {
        var labels = e.querySelectorAll('label');
        var want = A.norm(text).toUpperCase();
        for (var i = 0; i < labels.length; i++)
          if (A.norm(labels[i].innerText).toUpperCase() === want) { A.press(labels[i]); return 'ok'; }
        return 'no option ' + text;
      }
      if (A.hasCls(e, 'select-popover')) {
        // A choice row: a click on the row opens its list, a click on a choice picks it and closes it. A choice the row does not
        // have presses nothing, and a list left open is not closed by us (it was the pilot's).
        var pwant = A.norm(text).toUpperCase();
        var findPick = function () {
          var popts = A.popoverOptions(e);
          for (var pi = 0; pi < popts.length; pi++) if (A.norm(popts[pi].text).toUpperCase() === pwant) return popts[pi];
          return null;
        };
        if (!findPick()) return 'no option ' + text;
        var prow = e.querySelector('.selectable-row');
        if (!A.popoverOpen(e) && prow) A.press(prow);
        var pick = findPick();   // read again: the OIS may draw its list afresh when it opens
        if (!pick) return 'no option ' + text;
        A.press(pick.el);
        return 'ok';
      }
      // Typing presses the field first: anything but a text field is no field to type into (review 2026-10-29: a set
      // command whose index had come to name a button placed the chocks, moved a door or connected the GPU).
      if (e.tagName !== 'INPUT' || !/^(text|number|search|tel|email|password|)$/i.test(e.type || '')) return 'not a field';
      var arRow = e.closest('.' + A.AIRPORT_ROW);
      if (arRow) { A.typeAirport(A.airportRow(arRow), String(text)); return 'ok'; }
      A.askedByPress(e);
      A.type(e, String(text));
      return 'ok';
    } catch (err) { return 'error: ' + err.message; }
  };

  // The gate's observer and listeners; a re-injection tears down the ones before it first. A toggle's .checked flip writes
  // no attribute, so a capture-phase change/input listener on the document catches what the observer cannot.
  try { if (window.__MSFSBA_A350_OIS_OBS) window.__MSFSBA_A350_OIS_OBS.disconnect(); } catch (e0) {}
  try {
    var oldHandler = window.__MSFSBA_A350_OIS_HANDLER;
    if (oldHandler) {
      document.removeEventListener('change', oldHandler, true);
      document.removeEventListener('input', oldHandler, true);
    }
  } catch (e1) {}
  try {
    A._obs = new MutationObserver(A._markDirty);
    A._obs.observe(document.body, A.OBSERVER_OPTS);
    window.__MSFSBA_A350_OIS_OBS = A._obs;
  } catch (e2) {
    A._obs = null;
    A.FORCE_FULL_EVERY = 1;   // no observer: never gate (slower, never stale)
  }
  try {
    document.addEventListener('change', A._markDirty, true);
    document.addEventListener('input', A._markDirty, true);
    window.__MSFSBA_A350_OIS_HANDLER = A._markDirty;
  } catch (e3) {}

  window.__MSFSBA_A350_OIS = A;
  return A.INSTALLED;
})();
