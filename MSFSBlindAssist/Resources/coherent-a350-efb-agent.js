// iniBuilds A350 EFB tablet (2.0.0) in-page agent: installed at runtime into a tablet Coherent view
// ("VCockpitNN - iniEfbA350V2_1" for the captain's, "_2" for the first officer's; its page URL ends
// ini-efb-a350-v2.html?Index=1 / ?Index=2). Plan v2-08. Model: coherent-a350-ois-agent.js.
//
// ES5 ONLY (Coherent GT is Chromium 49): var, no arrow functions, no template literals, no for-of.
//
// Contract, identical to coherent-a350-ois-agent.js so the shared EFB shell consumes it:
//   scrape()            -> JSON string {ok, page, elements:[...]}; {ok, unchanged:true} when nothing changed since the last full
//                          scrape (the dirty gate); {ok, off:true} while the tablet is switched off
//   clickElement(idx)   -> press the element carrying that stamped idx
//   setValue(idx, text, secret) -> set a field, slider or choice; secret (true: typed into a secret box) keeps the text out of any notice
//   powerOn()           -> press the cover of a tablet switched off (the window's gate button)
// Element: {idx,text,value,controlType,kind,clickable,level,disabled,options,min,max,step,key,announceChange,commit,jump,secret,
//           sensitive,pressText,valueNote,quietPress}
//   secret:    a protected box, named by its label and its length; its value is never in the element
//   sensitive: an account box read in plain (the tablet's Streamer Mode off): its value is in `value` and nowhere else
//   pressText: a control's line without its hover text, which the window says around the pilot's own press
//   valueNote: a word the window says after a list's value (a failure's "armed" or "active")
//   quietPress: an on/off switch (a settings switch, a latching key, a quick menu on/off key): the window says nothing at the
//              press itself, only the read-back of its new state (the owner, check 69: "Drop it on switches"). A plain key has
//              no read-back and is never marked.
//
// What the tablet is made of: every page stays in the document under .page-renderer and the
// hidden ones carry page--hide; the page on screen is the one without it (Settings is two nested .page elements, an unnamed
// wrapper around .page-settings: the innermost shown .page with a page-<name> class). The header (button.btn--back, the bell
// button.btn-trigger, button.btn--hamburger) has no text: each is named by its picture. The quick menu (.efb-settings-menu.active)
// and the notification list (.notification-list[data-open=true]) are read only while open. The tablet's own questions are
// .popup-overlay and .popup boxes (not hidden), read first and alone with their own buttons.
// Task 3 reads the page's name, the header, the quick menu, the notification list, the questions and the dashboard; Task 4 the
// control kinds (switch, check box, multi-option choice, slider, text box, dropdown, tab row) with press and setValue; the other
// pages (Tasks 5 to 8) are added after it.
(function () {
  var A = {};
  A.INSTALLED = 'MSFSBA_A350_EFB_INSTALLED';
  A.ATTR = 'data-a350-efb-idx';

  // Two notions, kept apart ([A350-12], the owner's decision of 2026-12-20, "Follow Streamer Mode"):
  //
  // SENSITIVE (A.isSensitive): a box holding an account's identity. A password input always, every box of the Settings page's 3rd
  // Party tab whatever its label, and any box whose label (or placeholder) names SimBrief, Hoppie, Say Intentions, Navigraph, an ID,
  // key, logon, login, password, token, user, account or callsign. Its value is in the box's own `value` at most (and only while the
  // box is not protected): never in a name, a key, a notice, a tooltip, a line or a log, whatever the tablet's Streamer Mode says.
  //
  // PROTECTED (A.isSecret): a sensitive box the window shows as a password box, named by its label and its length, its value nowhere.
  // A password input always. A box of the 3rd Party tab follows the tablet's own Streamer Mode switch on that tab: read in plain
  // (name and value, flagged `sensitive`) only while that switch is read as off, protected while it is on or cannot be read
  // (A.streamerOff: fail closed). A sensitive box anywhere else is protected always: no Streamer Mode of the tablet governs it.
  A.SECRET_WORDS = /(^|[^a-z0-9])(simbrief|hoppie|say ?intentions|navigraph|id|key|logon|login|password|token|user|account|callsign)([^a-z0-9]|$)/i;
  A.THIRD_PARTY = '.settings-section__third-party';
  A.isSensitive = function (input, label) {
    if (String(input.type || '').toLowerCase() === 'password') return true;
    if (input.closest && input.closest(A.THIRD_PARTY)) return true;
    // The flight planner's Callsign is the flight's (DLH350, which the dashboard reads out), not a logon: the one box there whose word
    // would otherwise hide it. Any other box that names an account is sensitive there as everywhere.
    if (/^callsign$/i.test(A.norm(label)) && input.closest && input.closest('.page-flight-planner')) return false;
    return A.SECRET_WORDS.test(label || '') || A.SECRET_WORDS.test(input.getAttribute('placeholder') || '');
  };
  A.isSecret = function (input, label) {
    if (!A.isSensitive(input, label)) return false;
    if (String(input.type || '').toLowerCase() === 'password') return true;
    var tab = input.closest ? input.closest(A.THIRD_PARTY) : null;
    return !tab || !A.streamerOff(tab);
  };
  // Whether the tablet's Streamer Mode is read as OFF on its 3rd Party tab: the one switch (div.switch-button) there printed "Streamer
  // Mode", whose hidden check box is not checked and which does not carry the class `active` (the two agree in every saved page; the
  // tablet's own code makes the tab's boxes password inputs while it is on, which A.isSecret reads first). No such switch, two of
  // them, one without its check box, or the two signs disagreeing: not read as off, so the boxes stay protected.
  A.STREAMER_LABEL = /^streamer mode$/i;
  A.streamerOff = function (tab) {
    var sws = tab.querySelectorAll('.switch-button'), found = null;
    for (var i = 0; i < sws.length; i++) {
      var lab = sws[i].querySelector('label.switch-button__label');
      if (!lab || !A.STREAMER_LABEL.test(A.text(lab))) continue;
      if (found) return false;
      found = sws[i];
    }
    if (!found) return false;
    var inp = found.querySelector('input.switch-button__input');
    return !!inp && String(inp.type || '').toLowerCase() === 'checkbox' && inp.checked === false && !A.hasCls(found, 'active');
  };
  // A protected box's name: its label and how long its value is, never what it holds. Without the word "hidden": the window shows it
  // as a password box, which the screen reader already calls protected (owner check 54).
  A.lengthWords = function (value) {
    var n = String(value || '').length;
    return n === 0 ? 'empty' : n === 1 ? '1 character' : n + ' characters';
  };
  A.hiddenName = function (name, value) { return name + ', ' + A.lengthWords(value); };
  // The same for a line of the page (a read-only box): a line is no password box, so there the word stays.
  A.hiddenLine = function (name, value) { return name + ', hidden, ' + A.lengthWords(value); };

  // The tablet's font sets some words with a ligature ("Reﬁll Hydraulic Fluid"): read as the two letters it draws.
  A.norm = function (s) {
    return String(s == null ? '' : s).replace(/\uFB01/g, 'fi').replace(/\uFB02/g, 'fl').replace(/\s+/g, ' ').replace(/^\s+|\s+$/g, '');
  };
  A.cls = function (e) { return e && typeof e.className === 'string' ? e.className : (e && e.getAttribute ? (e.getAttribute('class') || '') : ''); };
  A.hasCls = function (e, c) { return (' ' + A.cls(e) + ' ').indexOf(' ' + c + ' ') >= 0; };

  // Drawn, and not slid off the side of the screen.
  A.visible = function (e) {
    var r = e.getBoundingClientRect();
    return r.width > 0 && r.height > 0 && r.right > 0 && r.left < window.innerWidth;
  };

  // A text with a space where the tablet breaks a line ("...the turnaround?<br>This will...").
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
  // The same, without what the tablet hides inside it (a button that keeps both of its wordings, one hidden: "Set all ATAs to
  // dynamic" over "... disabled"; a question's two messages, one hidden), and without `skip`, an element read as its own part.
  A.shownText = function (e, skip) {
    var raw = function (n) {
      var s = '';
      for (var c = n.firstChild; c; c = c.nextSibling) {
        if (c.nodeType === 3) s += c.nodeValue;
        else if (c.nodeType === 1) {
          if (c.tagName === 'BR') { s += ' '; continue; }
          if (c === skip || A.hasCls(c, 'hidden') || !A.visible(c)) continue;
          s += raw(c);
        }
      }
      return s;
    };
    return A.norm(raw(e));
  };
  // A key whose only "text" is a glyph of the tablet's icon font (the private use area) has no words: the app names it.
  A.words = function (t) { return /^[\uE000-\uF8FF\s]*$/.test(t || '') ? '' : t; };

  // The tablet's own `hidden` class is display none, and a page hidden by page--hide keeps its markup: what either hides is never
  // read, whatever a measured box says.
  A.HIDDEN_PAGE = 'page--hide';
  A.inHidden = function (e) { return !!(e.closest && e.closest('.' + A.HIDDEN_PAGE + ', .hidden')); };
  A.shown = function (e) { return A.visible(e) && !A.inHidden(e); };

  A.find = function (idx) { return document.body.querySelector('[' + A.ATTR + '="' + idx + '"]'); };

  // A press, as the tablet's framework takes it (measured: mouseenter, mouseover, mousedown, mouseup, click at the center).
  A.press = function (e) {
    var r = e.getBoundingClientRect();
    var o = { bubbles: true, cancelable: true, clientX: r.left + r.width / 2, clientY: r.top + r.height / 2, button: 0, view: window };
    var names = ['mouseenter', 'mouseover', 'mousedown', 'mouseup', 'click'];
    for (var i = 0; i < names.length; i++) {
      var init = { bubbles: names[i] !== 'mouseenter', cancelable: true, clientX: o.clientX, clientY: o.clientY, button: 0, view: window };
      e.dispatchEvent(new MouseEvent(names[i], init));
    }
  };

  // The pages' names as the pilot knows them: the dashboard's entry that opens the page, or the title the page prints.
  A.PAGE_NAMES = {
    'dashboard': 'Dashboard', 'flight-planner': 'Flight Planner', 'flight-plan': 'Flight Ops', 'ofp': 'Route Documents',
    'ground-services': 'Ground Ops', 'failure': 'Failures & Situations', 'autosave': 'Autosave', 'settings': 'Settings',
    'charts': 'Charts', 'throttle-calibration': 'Throttle Calibration', 'gsx': 'GSX',
    'custom-panel-state': 'Custom Panel State', 'notepad': 'Notepad'
  };
  // The name of a .page: from its page-<name> class, or null when it has none (Settings' unnamed wrapper).
  A.pageKey = function (p) {
    var cls = A.cls(p).split(/\s+/);
    for (var i = 0; i < cls.length; i++) if (/^page-[a-z]/.test(cls[i])) return cls[i].substr(5);
    return null;
  };
  A.shownPage = function () {
    var pages = document.querySelectorAll('.page-renderer .page'), found = null;
    for (var i = 0; i < pages.length; i++) {
      var p = pages[i];
      if (A.pageKey(p) === null || A.inHidden(p) || !A.visible(p)) continue;
      found = p;   // document order: the innermost of nested pages is the later one
    }
    return found;
  };
  A.pageName = function (p) {
    var key = A.pageKey(p);
    if (A.PAGE_NAMES[key]) return A.PAGE_NAMES[key];
    var words = key.split('-');
    for (var i = 0; i < words.length; i++) words[i] = words[i].charAt(0).toUpperCase() + words[i].substr(1);
    return words.join(' ');
  };

  // The three header buttons carry a picture only; the app names them. A button with printed words reads them unchanged.
  A.buttonName = function (b) {
    if (A.hasCls(b, 'btn--back')) return 'Back';
    if (A.hasCls(b, 'btn--hamburger')) return 'Quick menu';
    if (A.hasCls(b, 'btn-trigger') && b.querySelector('.icon-bell')) return 'Notifications';
    if (A.hasCls(b, 'refresh-icon')) return 'Refresh weather';
    if (A.hasCls(b, 'dashboard-button')) { var l = b.querySelector('.dashboard-button__label'); return l ? A.text(l) : A.text(b); }
    if (A.hasCls(b, 'btn-power-off') || A.hasCls(b, 'btn-toggle')) {
      var lab = b.querySelector('[class$="__label"]');
      if (lab) return A.text(lab);
    }
    return A.text(b);
  };

  // A line of a card's stats: "label: value unit". The unit is read only when the tablet shows it (small.unit.hidden is not drawn).
  A.valueText = function (v) {
    var s = '';
    for (var c = v.firstChild; c; c = c.nextSibling) {
      if (c.nodeType === 3) s += c.nodeValue;
      else if (c.nodeType === 1 && A.shown(c)) s += ' ' + A.text(c);
    }
    return A.norm(s);
  };
  // A box of several spans ("Awaiting Data" over "Initiated through OIS"): one sentence a span.
  A.spans = function (e) {
    var kids = [];
    for (var k = e.firstElementChild; k; k = k.nextElementSibling) { var t = A.text(k); if (t && A.shown(k)) kids.push(t); }
    return kids.length > 1 ? kids.join('. ') : A.text(e);
  };

  // The tablet switched off: the quick menu's EFB Power shows div.power-off-overlay, a black cover over the whole page; while the tablet is on the cover carries the class `hidden`.
  // No variable says it (L:INI_EFB1_POWERED / _2 follow the aircraft's supply, not the tablet).
  A.cover = function () { return document.querySelector('.power-off-overlay'); };
  A.isOff = function () { var c = A.cover(); return !!c && !A.hasCls(c, 'hidden'); };

  // Switches the tablet on as a sighted pilot does: a press on the cover (the window's gate button sends this). A tablet that is on
  // is not pressed: the click would land on whatever lies under the hidden cover.
  A.powerOn = function () {
    A._dirty = true;
    try {
      if (!A.isOff()) return 'not off';
      A.press(A.cover());
      return 'ok';
    } catch (err) { return 'error: ' + err.message; }
  };

  // The dirty gate, as the OIS agent's (coherent-a350-ois-agent.js): every 600 ms poll shipped the whole page (250 KB on the OFP) for
  // the client to parse and hash, so a scrape with nothing changed in the DOM since the last full one answers {unchanged:true} and the
  // client keeps what it has. Every FORCE_FULL_EVERY-th scrape is full whatever the flag (a change the observer cannot see), and so is
  // every scrape while a set awaits its read-back or a notice of one is held (A.settledNotices: they change with time, not the DOM).
  // The observer is disconnected while the page is read: the reader's own stamping would otherwise dirty the next poll. A press, a set
  // and the cover's press mark the page dirty; a read that fails leaves it dirty, never "unchanged" on stale indexes.
  A._everScraped = false;
  A._dirty = true;
  A._pollCount = 0;
  A._obs = null;
  A.OBSERVER_OPTS = { childList: true, subtree: true, characterData: true, attributes: true };
  A.FORCE_FULL_EVERY = 10;
  A._markDirty = function () { A._dirty = true; };
  // What the observer cannot see: the tablet's framework writes a box's value (and a check box's state) as a property, with no
  // attribute and no event (Weight & Balance's loaded figures climb that way while the aircraft loads). A hash of every box's value
  // and state is compared before a scrape answers "unchanged". Only the hash is kept: a secret box's value is held nowhere. A box's
  // kind is in it too: the tablet's Streamer Mode turned on (its switch checked, its account boxes made password inputs) is read by
  // the very next scrape, whatever the observer has seen by then ([A350-12]).
  A._propSig = function () {
    var els = document.body.querySelectorAll('input, textarea'), h = els.length;
    for (var i = 0; i < els.length; i++) {
      var v = String(els[i].value) + (els[i].checked ? '\u0001' : '\u0000') + String(els[i].type || '');
      for (var c = 0; c < v.length; c++) h = ((h << 5) - h + v.charCodeAt(c)) | 0;
      h = ((h << 5) - h + 31) | 0;
    }
    return h;
  };
  A._lastSig = null;

  A.scrape = function () {
    A._pollCount++;
    var forceFull = !A._everScraped || A._pollCount % A.FORCE_FULL_EVERY === 0 || A.pending.length > 0 || A.notices.length > 0;
    var sig = A._propSig();
    if (!A._dirty && !forceFull && sig === A._lastSig) return JSON.stringify({ ok: true, unchanged: true });
    A._lastSig = sig;
    A._dirty = false;   // cleared before the read: a change landing during it dirties the next poll
    A._everScraped = true;
    if (A._obs) { try { A._obs.disconnect(); } catch (e1) {} }
    try { return A.collectPage(); }
    catch (err) {
      A._dirty = true;   // a failed read is no read: the next scrape reads the page again
      return JSON.stringify({ ok: false, error: String(err && err.message || err) });
    }
    finally { if (A._obs) { try { A._obs.observe(document.body, A.OBSERVER_OPTS); } catch (e2) {} } }
  };

  A.collectPage = function () {
    var stamped = document.body.querySelectorAll('[' + A.ATTR + ']'), i;
    for (i = 0; i < stamped.length; i++) stamped[i].removeAttribute(A.ATTR);
    A._keys = {};   // the key of each number this read stamps (A.target)
    // A tablet switched off shows nothing but its cover, to a sighted pilot too: nothing is read, nothing is stamped (so nothing is
    // pressable), and the client's gate says so.
    if (A.isOff()) return JSON.stringify({ ok: true, off: true });
    var out = [], idx = 0, seen = {};
    A._secretValues = null;   // the credential boxes' values, read once a scrape and only when a tooltip is found (A.tipsOf)
    A._tipBoxesSaid = [];     // the tooltips said in this scrape, each by one control only
    // el: the element a press or a set reaches (stamped), or null for a line. A control's hover tooltip is said with it (A.withTips);
    // its key stays the control's own. A control the pilot presses (a button: a switch, a key) whose line took a tooltip also gives
    // that line without it (pressText): after a press the window says the control's name and its new state only, never the hover
    // text again (owner check 39). A control with no tooltip gives none: its line is what is said, as before.
    var push = function (el, item) {
      if (el) { idx++; el.setAttribute(A.ATTR, String(idx)); item.idx = idx; } else item.idx = 0;
      if (el && typeof item.text === 'string') {
        var bare = item.text;
        item.text = A.withTips(bare, A.tipsOf(el), item.disabled === true);
        if (item.kind === 'button' && bare && item.text !== bare) item.pressText = bare;
      }
      var k = item.key;
      if (k) { seen[k] = (seen[k] || 0) + 1; if (seen[k] > 1) item.key = k + '#' + seen[k]; }
      if (el) A._keys[idx] = item.key;
      out.push(item);
    };
    var heading = function (level, text, key) { push(null, { kind: 'heading', level: level, text: text, key: key || 'heading:' + text }); };
    var line = function (text, key) { push(null, { kind: 'static', text: text, key: key || 'line:' + text }); };
    var button = function (b, text, key, extra) {
      var item = { kind: 'button', text: text, clickable: true, disabled: b.disabled === true || A.hasCls(b, 'disabled'), key: key };
      if (extra) for (var p in extra) item[p] = extra[p];
      push(b, item);
    };

    var page = A.shownPage(), pageName = page ? A.pageName(page) : '';

    // The pause overlay lies over everything the tablet shows: why the aircraft paused, and RESUME FLIGHT. (The pause itself is a call-out.)
    var paused = document.querySelector('.paused-overlay');
    if (paused && A.shown(paused)) {
      var pw = paused.querySelectorAll('h2, p, button');
      for (i = 0; i < pw.length; i++) {
        var pt = A.shown(pw[i]) ? A.shownText(pw[i]) : '';
        if (!pt) continue;
        if (pw[i].tagName === 'BUTTON') button(pw[i], pt, 'paused:' + pt);
        else if (pw[i].tagName === 'H2') heading(2, pt, 'paused:title');
        else line(pt, 'paused:' + i);
      }
    }

    A.readToasts(push);

    // The tablet's own questions: read first and alone, each with its own buttons (D4: the window adds none).
    var questions = document.body.querySelectorAll('.popup-overlay, .popup, .efb-position-adjusment-popup'), modal = [], q2;
    for (i = 0; i < questions.length; i++) if (A.shown(questions[i])) modal.push(questions[i]);
    // A box inside another matched box is the same question: read it once, with the outer one.
    var outer = [];
    for (i = 0; i < modal.length; i++) {
      var nested = false;
      for (q2 = 0; q2 < modal.length; q2++) if (q2 !== i && modal[q2].contains(modal[i])) nested = true;
      if (!nested) outer.push(modal[i]);
    }
    if (outer.length) {
      for (i = 0; i < outer.length; i++) A.readQuestion(outer[i], push);
      return JSON.stringify({ ok: true, page: pageName, elements: out });
    }

    if (pageName) heading(1, pageName, 'page:' + pageName);

    // A value the tablet did not take, said once for a few seconds (after a set from the window).
    var notices = A.settledNotices();
    for (i = 0; i < notices.length; i++)
      push(null, { kind: 'alert', live: 'assertive', text: notices[i].text, key: 'set-not-taken:' + notices[i].key });

    // The header.
    var back = document.querySelector('button.btn--back');
    if (back && A.shown(back)) button(back, 'Back', 'header:back');
    var bell = document.querySelector('button.btn-trigger');
    if (bell && A.shown(bell)) button(bell, 'Notifications', 'header:notifications');
    var burger = document.querySelector('button.btn--hamburger');
    if (burger && A.shown(burger)) button(burger, 'Quick menu', 'header:quickmenu');

    // The notification list, only while open.
    var list = document.querySelector('.notification-list');
    if (list && list.getAttribute('data-open') === 'true') A.readNotifications(list, heading, line, button, push);

    // The quick menu, only while open.
    var menu = document.querySelector('.efb-settings-menu');
    if (menu && A.hasCls(menu, 'active')) A.readQuickMenu(menu, heading, button, push);

    var reader = page ? A.PAGE_READERS[A.pageKey(page)] : null;
    if (reader) reader(page, heading, line, button, push, pageName);
    else if (page) A.readControls(page, push);   // a page the tablet adds later: its controls at least
    return JSON.stringify({ ok: true, page: pageName, elements: out });
  };

  // The Navigraph sign-in pop-up's code (Settings > 3rd Party, "Login with Navigraph"): the pilot types it on Navigraph's site, so it is
  // said, once, as its own part, last, after these words of the agent's own, by which A350SpeechLog.ForTheLog drops it from
  // a350_speech.log ([A350-12]). Found by its element, never by the words the tablet prints there (unmeasured). The alert's key never
  // holds it. Keep the words as A350SpeechLog has them.
  A.SIGN_IN_CODE_WORDS = 'Sign-in code: ';
  A.SIGN_IN_CODE = '.navigraph-auth__code';

  // The banner the tablet slides over its top edge for three seconds in answer to a press ("Aircraft load Applied", "FAILED, PLEASE ENTER
  // A SAVE NAME"; measured 2026-12-25: a div.notie-container under the body, its style's top 0px while shown and minus its height before
  // and after). Read before a question too, and spoken as the OIS's are: queued, with the pause banner as a plain line (the pause is a
  // call-out). One that holds an account box's value is not read ([A350-12]).
  A.readToasts = function (push) {
    var toasts = document.querySelectorAll('.notie-container');
    for (var i = 0; i < toasts.length; i++) {
      var e = toasts[i], top = parseFloat(e.style.top);
      if (isFinite(top) ? top < 0 : e.getBoundingClientRect().bottom <= 0) continue;
      var t = A.norm((e.querySelector('.notie-textbox-inner') || e).textContent);
      if (!t || A.holdsSecret(t)) continue;
      push(null, t.indexOf('SIMULATION PAUSED') === 0 ? { kind: 'static', text: t, key: 'ois-toast:' + t } :
        { kind: 'alert', live: 'polite', text: t, key: 'ois-toast:' + t });
    }
  };

  // A question of the tablet's own: its title and text as one alert, its name box, then its buttons as printed.
  A.readQuestion = function (q, push) {
    // Only the words it shows: a question can keep a second message hidden in its body (Throttle Calibration's reset wording).
    var h = q.querySelector('h1,h2,h3,h4,h5,h6'), title = h ? A.shownText(h) : '', body = [];
    var codeEl = q.querySelector(A.SIGN_IN_CODE), code = codeEl && A.shown(codeEl) ? A.shownText(codeEl) : '';
    var parts = q.querySelectorAll('.popup-body, .popup__body, .desc');
    for (var i = 0; i < parts.length; i++) { var t = A.shownText(parts[i], codeEl); if (t) body.push(t); }
    var msg = body.join(' '), text = title && msg ? title + (/:$/.test(title) ? ' ' : ': ') + msg : (title || msg);
    var said = code ? A.sentence(text, A.SIGN_IN_CODE_WORDS + code) : text;
    if (said) push(null, { kind: 'alert', live: 'assertive', text: said, key: 'ois-dialog:' + (text || 'sign-in code') });
    var fields = q.querySelectorAll('input');
    for (var f = 0; f < fields.length; f++) {
      if (!/^(text|search|tel|email|number|password|)$/i.test(fields[f].type || '')) continue;
      // The box is named by its placeholder (the tablet prints no label); its value is the pilot's own words, read unless it is a secret.
      var ph = A.norm(fields[f].getAttribute('placeholder') || '');
      A.readTextBox(fields[f], ph || title || 'Text', push);
    }
    var buttons = q.querySelectorAll('button');
    for (var b = 0; b < buttons.length; b++) {
      var bt = A.text(buttons[b]);
      if (bt && A.shown(buttons[b])) push(buttons[b], { kind: 'button', text: bt, clickable: true, key: 'dialog-button:' + bt });
    }
  };

  // The open notification list, once: each notification is its time and words, then its own remove button; "No Notifications" when empty.
  A.readNotifications = function (list, heading, line, button, push) {
    heading(2, 'Notifications', 'heading:notifications');
    var items = list.querySelectorAll('.notification-item, .no-notification');
    for (var i = 0; i < items.length; i++) {
      var it = items[i];
      if (!A.shown(it)) continue;
      if (A.hasCls(it, 'no-notification')) { line(A.text(it), 'notification:none'); continue; }
      var timeEl = it.querySelector('.notification-item__time'), body = it.querySelector('.notification-item__text');
      var time = timeEl ? A.text(timeEl) : '', words = body ? A.text(body) : '';
      line((time ? time + ': ' : '') + words, 'notification:' + time + ':' + words);
      var rm = it.querySelector('button.notification-item__remove');
      // The key is a picture (a cross); the app names it, as it names Back.
      if (rm && A.shown(rm)) button(rm, 'Remove', 'notification-remove:' + time + ':' + words);
    }
    var clear = list.querySelector('button.btn-clear-all');
    if (clear && A.shown(clear)) button(clear, A.text(clear), 'notification:clear');
  };

  // The open quick menu: its buttons, its sliders (Brightness, Cabin Lights: the heading over a slider is its label), its time
  // acceleration choices (one set, OFF / 2x / 4x with the picked one) and the headings over the rest.
  A.readQuickMenu = function (menu, heading, button, push) {
    heading(2, 'Quick menu', 'heading:quickmenu');
    var els = menu.querySelectorAll('h3, button, input[type=range], ul.time-compression');
    for (var i = 0; i < els.length; i++) {
      var e = els[i];
      if (!A.shown(e) || (e.closest && e.closest('.popup, .popup-overlay'))) continue;
      if (e.tagName === 'INPUT') { A.readSlider(e, push); continue; }
      if (A.hasCls(e, 'time-compression')) { A.readChoice(e, push, 'Time Acceleration'); continue; }
      if (e.closest && e.closest('ul.time-compression')) continue;   // its buttons are the set's options
      if (e.tagName === 'H3') {
        // A heading over a slider alone (Brightness, Cabin Lights) is that slider's label.
        var box = e.closest('.efb-settings-menu__section');
        if (e.parentElement && A.hasCls(e.parentElement, 'setting-item')) continue;
        if (box && (!box.querySelector('button') || box.querySelector('ul.time-compression'))) continue;
        heading(3, A.text(e), 'qm-heading:' + A.text(e));
        continue;
      }
      var name = A.buttonName(e), extra = null;
      if (A.hasCls(e, 'btn-toggle')) {
        var st = e.querySelector('.btn-toggle__state'), off = st && A.hasCls(st, 'is-off'), on = st && A.hasCls(st, 'is-on');
        if (off || on) { name += ', ' + (on ? 'on' : 'off'); extra = { announceChange: true, quietPress: true }; }
      } else if (A.hasCls(e, 'active')) name += ' (selected)';
      button(e, name, 'qm:' + A.buttonName(e), extra);
    }
  };

  // The dashboard: its entries, then the cards, each read as lines.
  A.readDashboard = function (page, heading, line, button, push) {
    var i, entries = page.querySelectorAll('button.dashboard-button');
    for (i = 0; i < entries.length; i++)
      if (A.shown(entries[i])) button(entries[i], A.buttonName(entries[i]), 'dash:' + A.buttonName(entries[i]));
    var cards = page.querySelectorAll('.card');
    for (i = 0; i < cards.length; i++) if (A.shown(cards[i])) A.readCard(cards[i], heading, line, button, push);
  };

  A.readCard = function (card, heading, line, button, push) {
    var els = card.querySelectorAll('.header-title, button, .wx-icao, .card-stats, .card-stats-row, .awaiting-data-text, .flight-callsign, ' +
      '.flight-destination, .airport-icao, .wx-type__label, h3.section-title, .selected-weather-report, .wx-awaiting-data, .ground-sidebar__top, ' +
      '.switch-button, .missing-flight-plan p, .wx-category, h3.wx-title, p.wx-info, .summary-routing__body li');
    var wxDone = false, i;
    for (i = 0; i < els.length; i++) {
      var e = els[i];
      if (!A.shown(e)) continue;
      var sw = e.closest && e.closest('.switch-button');
      if (sw) { if (sw === e) A.readSwitch(e, push); continue; }   // a switch is read as one control, never by its parts
      var t;
      if (A.hasCls(e, 'header-title')) { t = A.text(e); if (t) heading(2, t, 'card:' + t); }
      else if (e.tagName === 'BUTTON') {
        t = A.buttonName(e);
        if (t) button(e, t, 'card-button:' + t);
      } else if (A.hasCls(e, 'wx-icao')) {
        // The airports of the weather card (the tablet draws them as a row in the header): read together where the first stands, as
        // "Airports" and one button per code in the card's order. A press shows that airport's weather; the shown one is the active one.
        if (wxDone) continue;
        wxDone = true;
        A.readWxAirports(card, line, button);
      } else if (A.hasCls(e, 'card-stats') || A.hasCls(e, 'card-stats-row')) {
        var lab = e.querySelector('[class$="__label"]'), val = e.querySelector('[class$="__value"]'), unit = e.querySelector('.card-stats-row__unit');
        var l = lab ? A.text(lab) : '', v = val ? A.valueText(val) : '';
        if (unit && A.shown(unit)) v = A.norm(v + ' ' + A.text(unit));
        // A label with no value of its own (the tablet draws a unit beside an empty figure) is not read: no label without its value.
        if (l && val && !A.bareText(val)) continue;
        // A figure the tablet marks with a warning (the plan's navdata source is not the one in the sim) says so.
        if (e.getAttribute('data-status') === 'warning' && v) v += ', warning';
        if (l || v) line(l ? l + ': ' + v : v, 'stat:' + l);
      } else if (A.hasCls(e, 'awaiting-data-text')) { t = A.spans(e); if (t) line(t, 'awaiting:' + t); }
      else if (A.hasCls(e, 'flight-callsign')) { t = A.text(e); if (t) line(t, 'flight:callsign'); }
      else if (A.hasCls(e, 'flight-destination')) {
        t = A.norm(Array.prototype.map.call(e.children, function (c) { return A.text(c); }).join(' '));
        if (t.replace(/[\s—-]/g, '')) line(t, 'flight:route');
      } else if (A.hasCls(e, 'airport-icao')) {
        var nm = e.parentElement && e.parentElement.querySelector('.airport-name');
        t = A.norm(A.text(e) + ' ' + (nm ? A.text(nm) : ''));
        if (t) line(t, 'airport');
      } else if (A.hasCls(e, 'wx-type__label') || A.hasCls(e, 'wx-category')) { t = A.text(e); if (t) line(t, 'wx:category'); }
      else if (A.hasCls(e, 'wx-info')) { t = A.text(e); if (t) line(t, 'wx:info'); }
      else if (e.tagName === 'LI') { t = A.text(e); if (t) line(t, 'route:' + t.substr(0, 24)); }
      else if (e.tagName === 'H3') { t = A.text(e); if (t) heading(3, t, 'card-heading:' + t); }
      else if (A.hasCls(e, 'selected-weather-report') || A.hasCls(e, 'wx-awaiting-data')) { t = A.text(e); if (t) line(t, 'wx:report:' + (A.hasCls(e, 'wx-awaiting-data') ? 'none' : 'text')); }
      else if (A.hasCls(e, 'ground-sidebar__top')) {
        var ps = e.querySelectorAll('p');
        t = ps.length > 1 ? A.text(ps[0]) + ': ' + A.text(ps[1]) : A.text(e);
        if (t) line(t, 'ground:boarding');
      } else if (e.tagName === 'P') { t = A.text(e); if (t) line(t, 'card-text:' + t); }
    }
  };
  // The weather card's airport codes (div.wx-icao, the press is on the div): a plain line "Airports", then a button per code, origin,
  // destination, alternate, then any other by its code. The shown one reads "(selected)" as a tab does; each key is stable so focus
  // stays on the pressed airport when the mark moves.
  A.readWxAirports = function (card, line, button) {
    var icaos = card.querySelectorAll('.wx-icao'), roles = ['origin', 'destination', 'alternate'], items = [], i, r;
    for (i = 0; i < icaos.length; i++) {
      var code = A.text(icaos[i]);
      if (!code || !A.shown(icaos[i])) continue;
      var role = '';
      for (r = 0; r < roles.length && !role; r++) if (A.hasCls(icaos[i], 'wx-' + roles[r])) role = roles[r];
      items.push({ el: icaos[i], code: code, rank: role ? roles.indexOf(role) : roles.length, at: i, key: 'wx:' + (role || code) });
    }
    if (!items.length) return;
    items.sort(function (a, b) { return a.rank - b.rank || a.at - b.at; });   // the ones with no role keep the order drawn
    line('Airports', 'wx:airports');
    for (i = 0; i < items.length; i++)
      button(items[i].el, items[i].code + (A.hasCls(items[i].el, 'wx-icao--active') ? ' (selected)' : ''), items[i].key);
  };
  // The text a figure holds itself, without the small unit and other boxes drawn inside it.
  A.bareText = function (v) {
    var s = '';
    for (var c = v.firstChild; c; c = c.nextSibling) if (c.nodeType === 3) s += c.nodeValue;
    return A.norm(s);
  };

  // ---- the control kinds (Task 4) --------------------------------------------------------------------------------------------
  // Switch, check box, multi-option choice, slider, text box, dropdown and tab row, read from the tablet's own markup.
  // A control's label is the tablet's printed label, unchanged; its state
  // is read from the tablet, never kept here.

  A.isDisabled = function (e) {
    return e.disabled === true || A.hasCls(e, 'disabled') || e.getAttribute('aria-disabled') === 'true';
  };

  // The printed label of a group of controls with none of its own (a heading, a label or a name just before it, in the box or in the
  // boxes around it).
  A.nearLabel = function (e) {
    var n = e;
    for (var up = 0; up < 3 && n && n.parentElement; up++) {
      for (var s = n.previousElementSibling; s; s = s.previousElementSibling) {
        if (!(/^H[1-6]$/.test(s.tagName) || /(label|name|title)/.test(A.cls(s)))) continue;
        var t = A.text(s);
        if (t) return t;
      }
      n = n.parentElement;
    }
    return '';
  };

  // A switch (div.switch-button): its printed name and, from the hidden input's `checked`, on or off. Pressed on the div itself.
  A.readSwitch = function (sw, push) {
    var inp = sw.querySelector('input.switch-button__input'), lab = sw.querySelector('label.switch-button__label');
    var name = (lab ? A.text(lab) : '') || A.nearLabel(sw) || 'Switch';
    var on = inp ? inp.checked : A.hasCls(sw, 'active');
    push(sw, { kind: 'button', text: name + ', ' + (on ? 'on' : 'off'), clickable: true, disabled: A.isDisabled(sw) || !!(inp && inp.disabled),
      key: 'switch:' + name, announceChange: true, quietPress: true });
  };

  // A check box outside a switch (none exists in any capture: read from the markup, its press unproven live).
  A.checkBoxLabel = function (cb) {
    var lab = cb.id ? document.body.querySelector('label[for="' + cb.id + '"]') : null;
    if (!lab && cb.closest) lab = cb.closest('label');
    return (lab ? A.text(lab) : '') || A.norm(cb.getAttribute('aria-label') || '') || A.nearLabel(cb) || 'Check box';
  };
  A.readCheckBox = function (cb, push) {
    var name = A.checkBoxLabel(cb);
    push(cb, { kind: '', controlType: 'checkbox', text: name, value: cb.checked ? 'true' : 'false', disabled: A.isDisabled(cb), key: 'check:' + name });
  };

  // ---- hover tooltips (Task 10b) ----------------------------------------------------------------------------------------------
  // A sighted pilot hovering a control sees its tooltip: the attribute data-tooltip, non-empty, on an element that has the class
  // `tooltip` itself and is shown, on the control itself, on the box around it (a setting's field, the dashboard's Simbrief and Plan
  // flight? keys) or on a part inside it (a switch's track). The tablet's style sheet shows a tooltip only through `.tooltip` rules
  // (measured live 2026-12-19): a carrier with only `tooltip--left`, or no class, shows nothing, and the tablet takes the class off
  // and keeps the attribute when the condition ends (with a SimBrief ID set, "SimBrief ID missing" stays in the page, unshown). It is
  // the control's: said with it, once (a wrapper and a part with the same words say them once), never as a line of its own, never from
  // a copy the tablet does not show. A greyed control says it as its reason, right after its name and state ("Standby Nav Display, Option
  // managed by livery": the shell then adds its own word for greyed, ", dimmed" on a button, the reader's "unavailable" on a list); an
  // available one after its state, as one more sentence. A tooltip holding the value of a credential box (A.isSensitive) is never read.
  // A box around several controls (Auto Pin SID/STAR/Taxi's field also holds Sync) says its tooltip with the first of them only.
  A._tipBoxesSaid = [];
  A.tipsOf = function (e) {
    var said = [], seen = {};
    var add = function (n) {
      var t = A.norm(n.getAttribute('data-tooltip') || '');
      if (!t || !A.hasCls(n, 'tooltip') || A._tipBoxesSaid.indexOf(n) >= 0 || !A.shown(n) || A.holdsSecret(t)) return;
      A._tipBoxesSaid.push(n);   // said by this control, even where its words are already said by a part of it
      if (seen[t.toLowerCase()]) return;
      seen[t.toLowerCase()] = true;
      said.push(t);
    };
    if (!e || !e.getAttribute) return said;
    add(e);
    var inner = e.querySelectorAll('[data-tooltip]');
    for (var i = 0; i < inner.length; i++) add(inner[i]);
    for (var p = e.parentElement; p && p !== document.body; p = p.parentElement) if (p.hasAttribute('data-tooltip')) add(p);
    return said;
  };
  A.sentence = function (a, b) { return !a ? b : a + (/[.?!]$/.test(a) ? ' ' : '. ') + b; };
  A.withTips = function (text, tips, greyed) {
    for (var i = 0; i < tips.length; i++) text = greyed ? (text ? text + ', ' : '') + tips[i] : A.sentence(text, tips[i]);
    return text;
  };
  // The values of the sensitive boxes (a password box, a box of the 3rd Party tab, a box whose label names an account: A.isSensitive,
  // so whatever the tablet's Streamer Mode says), shown or not, normalised as a tooltip is (A.norm: white space collapsed and trimmed)
  // and compared without case; a value empty after that hides nothing. Kept for one scrape only, never returned or logged.
  A._secretValues = null;
  A.secretValues = function () {
    if (A._secretValues) return A._secretValues;
    var vals = [], boxes = document.body.querySelectorAll('input');
    for (var i = 0; i < boxes.length; i++) {
      var b = boxes[i];
      if (!/^(text|search|tel|email|number|password|)$/i.test(b.type || '')) continue;   // a switch's check box holds "on", no credential
      var v = A.norm(b.value).toLowerCase();
      if (v && A.isSensitive(b, A.boxLabel(b))) vals.push(v);
    }
    A._secretValues = vals;
    return vals;
  };
  // A tooltip holds a secret value when it contains it; a value of one or two characters only where it stands as a whole word (no
  // letter or digit either side), so a lone "7" does not silence every tooltip with a 7 in a number. What stays read then holds those
  // characters only inside a longer word, which says nothing of the value.
  A.SHORT_SECRET = 3;
  A.holdsSecret = function (t) {
    var vals = A.secretValues(), low = A.norm(t).toLowerCase();
    for (var i = 0; i < vals.length; i++) {
      var v = vals[i], at = low.indexOf(v);
      if (v.length >= A.SHORT_SECRET) { if (at >= 0) return true; continue; }
      for (; at >= 0; at = low.indexOf(v, at + 1)) {
        var before = at > 0 ? low.charAt(at - 1) : '', after = low.charAt(at + v.length);
        if (!/[a-z0-9]/.test(before) && !/[a-z0-9]/.test(after)) return true;
      }
    }
    return false;
  };

  // A slider: its value, minimum, maximum and step, as the tablet's range input holds them.
  // Its name: an aria-label, else the plain words just before it (or before the box that marks its scale: "Snow", "Dynamic failure
  // chance per flight: 10%"), else a label near it.
  A.sliderLabel = function (r) {
    var aria = A.norm(r.getAttribute('aria-label') || '');
    if (aria) return aria;
    var host = r.parentElement && A.hasCls(r.parentElement, 'slider-control-marked') ? r.parentElement : r, before = host.previousElementSibling;
    if (before && before.tagName === 'SPAN' && A.text(before)) return A.text(before);
    return A.nearLabel(r) || 'Slider';
  };
  // The marks the tablet prints under a slider ("Recommended" under Control Response), each as its word and the position it marks: the
  // slider's value where the mark is drawn (its `left: calc(N% ...)` along the track, snapped to the slider's step), or the word alone
  // when the page states no position. The figure beside a volume ("80%") is the slider's own value, which the slider already says. A
  // mark that is a figure itself (the failure chance's scale, "10%", "30%", "70%") is the scale's, read as before: not at all.
  A.sliderMarks = function (r) {
    var host = r.parentElement && A.hasCls(r.parentElement, 'slider-control-marked') ? r.parentElement : null, out = [];
    if (!host) return out;
    var marks = host.querySelectorAll('.slider-control-marker');
    for (var i = 0; i < marks.length; i++) {
      var word = A.shown(marks[i]) ? A.shownText(marks[i]) : '';
      if (!word || /^-?[\d.,]+\s*%?$/.test(word)) continue;
      var m = /left\s*:\s*(?:calc\(\s*)?(-?[\d.]+)%/.exec(marks[i].getAttribute('style') || ''), at = '';
      if (m) {
        var min = parseFloat(r.min || '0'), max = parseFloat(r.max || '100'), step = parseFloat(r.step || '1') || 1;
        var v = min + Math.round(parseFloat(m[1]) * (max - min) / 100 / step) * step;
        if (isFinite(v)) at = String(Math.round(v * 1000) / 1000);
      }
      out.push(word + (at ? ': ' + at : ''));
    }
    return out;
  };
  A.readSlider = function (r, push) {
    var name = A.sliderLabel(r), text = name, marks = A.sliderMarks(r);
    for (var i = 0; i < marks.length; i++) text = A.sentence(text, marks[i]);
    push(r, { kind: '', controlType: 'range', text: text, value: r.value, min: parseFloat(r.min || '0'), max: parseFloat(r.max || '100'),
      step: parseFloat(r.step || '1'), disabled: A.isDisabled(r), key: 'slider:' + A.sliderKeyName(name) });
  };
  // A slider's key drops a printed value at the end of its label ("Control Response (50%)", "Global Deadzone 2.5%"), which moves with
  // the slider; the spoken label stays as printed.
  A.sliderKeyName = function (name) {
    return A.norm(name.replace(/\s*(\(\s*-?[\d.,]+\s*%?\s*\)|-?[\d.,]+\s*%)\s*$/, '').replace(/:\s*$/, '')) || name;
  };

  // A text box. Its label is the printed one (div.input-field > label.input-field__label), else its placeholder (the tablet repeats the
  // name there). A protected box (A.isSecret) is named by its label and its length only, its value nowhere; an account box read in
  // plain (sensitive, not protected: the tablet's Streamer Mode off) is a box as any other, flagged `sensitive` so the window keeps
  // its value out of everything it says. A read-only box is a line, not a field, and a line never holds a sensitive value.
  A.boxLabel = function (input) {
    var field = input.closest && input.closest('.input-field'), lab = field ? field.querySelector('label.input-field__label') : null;
    return (lab ? A.text(lab) : '') || A.norm(input.getAttribute('placeholder') || '') || A.norm(input.getAttribute('aria-label') || '') ||
      A.nearLabel(field || input) || 'Text box';
  };
  // opts.unit: the unit the tablet prints beside the box; opts.desc: a limit it prints elsewhere than under the box; opts.key: the
  // key, where two boxes share a label (Fuel's and Water's Amount). A text area (the notepad) is a box with no Enter commit, and so is a
  // box in a question: its own button takes what stands in the box, so the name typed is sent when the box is left, Enter or not.
  A.readTextBox = function (input, label, push, opts) {
    opts = opts || {};
    label = label || A.boxLabel(input);
    var sensitive = A.isSensitive(input, label), secret = sensitive && A.isSecret(input, label);
    var field = input.closest && input.closest('.input-field');
    var descEl = field ? field.querySelector('small.input-field__desc') : null, desc = descEl && A.shown(descEl) ? A.text(descEl) : '';
    desc = desc || opts.desc || '';
    var key = opts.key || 'field:' + label;
    if (input.readOnly) {
      var shown = sensitive ? A.hiddenLine(label, input.value) : (A.norm(input.value) ? (label ? label + ': ' : '') + A.norm(input.value) : '');
      if (shown) push(null, { kind: 'static', text: shown, key: key });
      return;
    }
    // A name is spoken and logged ("<name> was not taken"), so a sensitive box's is its label and nothing the tablet prints beside it:
    // a description line or a unit there is the tablet's text, which nothing keeps from repeating what the box holds. (A protected
    // box's name never took one; the saved 3rd Party page prints none.)
    var name = secret ? A.hiddenName(label, input.value) : sensitive ? label : label + (desc ? ', ' + desc : '') + (opts.unit ? ', ' + opts.unit : '');
    var item = { kind: '', controlType: 'text', text: name, disabled: A.isDisabled(input), key: key };
    if (input.tagName !== 'TEXTAREA' && !(input.closest && input.closest('.popup-overlay, .popup'))) item.commit = 'enter';
    // A text area's line breaks are read as a space (the shell's box is one line: breaks would fuse the words).
    if (secret) item.secret = true; else item.value = input.tagName === 'TEXTAREA' ? String(input.value).replace(/\s*[\r\n]+\s*/g, ' ') : input.value;
    if (sensitive && !secret) item.sensitive = true;
    push(input, item);
  };

  // The choices of a set, each { text, el, selected, disabled }: a multi-option group (its labels), the quick menu's time acceleration
  // (its buttons) and a dropdown (its items, which stay in the document while the list is closed).
  A.choiceOptions = function (e) {
    var out = [], i, o;
    if (A.hasCls(e, 'multi-options')) {
      var opts = e.querySelectorAll('.multi-options__opt');
      for (i = 0; i < opts.length; i++) {
        var lab = opts[i].querySelector('label.multi-options__opt-label'), inp = opts[i].querySelector('input');
        if (!lab || A.hasCls(opts[i], 'hidden')) continue;   // a choice the tablet hides (the reverse detents) is not offered
        out.push({ text: A.text(lab), el: lab, selected: A.hasCls(lab, 'active') || !!(inp && inp.checked),
          disabled: A.isDisabled(opts[i]) || A.isDisabled(lab) || !!(inp && inp.disabled) });
      }
    } else if (A.hasCls(e, 'dropdown')) {
      var items = e.querySelectorAll('button.dropdown-item');
      for (i = 0; i < items.length; i++) out.push({ text: A.text(items[i]), el: items[i], selected: A.hasCls(items[i], 'active'), disabled: A.isDisabled(items[i]) });
    } else {
      var bts = e.querySelectorAll('button');
      for (i = 0; i < bts.length; i++) out.push({ text: A.text(bts[i]), el: bts[i], selected: A.hasCls(bts[i], 'active'), disabled: A.isDisabled(bts[i]) });
    }
    return out;
  };
  // A dropdown's label and its shown value. The trigger's label is the value; the failures page's own kind holds two spans in it (the
  // failure's name, then its mode): the name is the label and the mode the value.
  A.dropdownParts = function (dd) {
    var lab = dd.querySelector('.dropdown-label'), spans = lab ? lab.children : [], field = dd.closest('.dropdown-field');
    var fl = field ? field.querySelector('label.dropdown-field__label') : null;
    if (spans.length > 1) return { label: A.text(spans[0]), value: A.text(spans[spans.length - 1]) };
    // The unit list beside a fuel figure (WGT, MINS) has no label of its own: it is that figure's unit.
    var entry = dd.closest('.fuel-entry'), efl = entry ? entry.querySelector('label.input-field__label') : null;
    if (efl && A.hasCls(dd, 'weigth-unit-dropdown')) return { label: A.text(efl) + ' unit', value: lab ? A.text(lab) : '' };
    return { label: (fl ? A.text(fl) : '') || A.nearLabel(dd) || 'Choice', value: lab ? A.text(lab) : '' };
  };
  A.choiceValue = function (e) {
    if (A.hasCls(e, 'dropdown')) return A.dropdownParts(e).value;
    var o = A.choiceOptions(e);
    for (var i = 0; i < o.length; i++) if (o[i].selected) return o[i].text;
    return '';
  };
  A.readChoice = function (e, push, label) {
    var o = A.choiceOptions(e), names = [], all = o.length > 0, i;
    if (!o.length) return;
    label = label || A.nearLabel(e) || 'Choice';
    for (i = 0; i < o.length; i++) { if (!o[i].disabled) names.push(o[i].text); all = all && o[i].disabled; }
    push(e, { kind: '', controlType: 'select', text: label, value: A.choiceValue(e), options: names, clickable: true, disabled: all, key: 'choice:' + label });
  };
  A.readDropdown = function (dd, push) {
    // A choice the tablet greys in the list (a failure's Instant where it has none) is not offered, as in a multi-option set.
    var p = A.dropdownParts(dd), o = A.choiceOptions(dd), names = [];
    // A list whose every choice is greyed still shows its value to a sighted pilot: it reads it, unavailable, offering nothing (as
    // readChoice words a greyed set). A list with no choice at all is not a list.
    for (var i = 0; i < o.length; i++) if (!o[i].disabled) names.push(o[i].text);
    if (!o.length) return;
    var trig = dd.querySelector('button.dropdown__trigger');
    var item = { kind: '', controlType: 'select', text: p.label, value: p.value, options: names, clickable: true,
      disabled: !names.length || A.isDisabled(dd) || !!(trig && A.isDisabled(trig)), key: 'dropdown:' + p.label };
    // A failure's list says the tablet's mark after its mode (valueNote: the window says it after the list's value, which stays the
    // mode, so a pick still matches the tablet's own option). A list offering nothing is shown as a plain box: the mark ends its name.
    var mark = A.failureMark(dd);
    if (mark && names.length) item.valueNote = mark;
    else if (mark) item.text = p.label + ', ' + mark;
    push(dd, item);
  };
  // The tablet colours a failure's list (its style sheet, on the .failure-dropdown itself): yellow while the failure is armed (class
  // `armed`), red once it is active (class `failure-active`). Each is said by the tablet's own name for it; active wins (the tablet
  // takes `armed` off an active failure). Read from the style sheet and the tablet's code: no page was captured in either state.
  A.failureMark = function (dd) {
    if (!A.hasCls(dd, 'failure-dropdown')) return '';
    return A.hasCls(dd, 'failure-active') ? 'active' : A.hasCls(dd, 'armed') ? 'armed' : '';
  };

  // A tab (div.tab-item, or the Charts page's button.tab-btn): the picked one reads as selected; a lit alert mark on it is its tablet word.
  A.readTab = function (t, push) {
    var lab = t.querySelector('.tab-item__label'), name = lab ? A.text(lab) : A.text(t), extra = t.querySelector('.tab-item__extra button');
    var text = name + (extra && A.shown(extra) ? ', ' + A.text(extra) : '') + (A.hasCls(t, 'active') ? ' (selected)' : '');
    push(t, { kind: 'button', text: text, clickable: true, disabled: A.isDisabled(t), key: 'tab:' + name });
  };

  // Every control of a page in document order. The page's own words and buttons are the page tasks' (5 to 8).
  A.CONTROLS = '.switch-button, .multi-options, input[type=range], input[type=checkbox], input.input-field__input, .dropdown, .tab-item, button.tab-btn';
  A.readControls = function (root, push) {
    var els = root.querySelectorAll(A.CONTROLS);
    for (var i = 0; i < els.length; i++) {
      var e = els[i];
      if (!A.shown(e) || (e.closest && e.closest('.popup, .popup-overlay'))) continue;
      if (e.tagName === 'INPUT') {
        if (e.closest('.switch-button')) continue;   // a switch is read as one control
        if (e.type === 'range') A.readSlider(e, push);
        else if (e.type === 'checkbox') A.readCheckBox(e, push);
        else A.readTextBox(e, null, push);
      } else if (A.hasCls(e, 'switch-button')) A.readSwitch(e, push);
      else if (A.hasCls(e, 'multi-options')) A.readChoice(e, push);
      else if (A.hasCls(e, 'dropdown')) A.readDropdown(e, push);
      else A.readTab(e, push);
    }
  };

  // ---- the flight planning pages (Task 5) --------------------------------------------------------------------------------------
  // The flight planner, Flight Ops (read by readCard, as the dashboard's cards are), the OFP and the notepad.

  // The flight planner: its section headings (the one that repeats the page's name is not read twice), its boxes with their label, MAX
  // hint and unit, its dropdowns, the Alternate and Dep Time buttons with their value, the advanced switches and the plan buttons.
  A.readPlanner = function (page, heading, line, button, push, pageName) {
    var els = page.querySelectorAll('.fp-section__header, input.input-field__input, .dropdown, button.btn-field, .switch-button, ' +
      'button.btn-adv, .adv-units, .fp-section__body-bottom button');
    for (var i = 0; i < els.length; i++) {
      var e = els[i], t;
      if (!A.shown(e) || (e.closest && e.closest('.popup, .popup-overlay'))) continue;
      if (A.hasCls(e, 'fp-section__header')) { t = A.text(e); if (t && t !== pageName) heading(2, t, 'fp-section:' + t); }
      else if (e.tagName === 'INPUT') {
        var field = e.closest('.input-field'), unit = field && field.parentElement ? field.parentElement.querySelector('.fuel-entry__unit') : null;
        A.readTextBox(e, null, push, { unit: unit && A.shown(unit) ? A.text(unit) : '' });
      } else if (A.hasCls(e, 'dropdown')) A.readDropdown(e, push);
      else if (A.hasCls(e, 'switch-button')) A.readSwitch(e, push);
      else if (A.hasCls(e, 'btn-field')) {
        var lab = e.parentElement && e.parentElement.querySelector('label.input-field__label'), name = lab ? A.text(lab) : '';
        button(e, (name ? name + ': ' : '') + A.text(e), 'planner:' + (name || A.text(e)));
      } else if (A.hasCls(e, 'btn-adv')) button(e, A.text(e), 'planner:advanced');
      else if (A.hasCls(e, 'adv-units')) {
        var small = e.querySelector('small'), main = A.bareText(e);
        t = main + (small && A.text(small) ? '. ' + A.text(small) : '');
        if (t) line(t, 'planner:units');
      } else { t = A.text(e); if (t) button(e, t, 'planner:' + t); }
    }
  };

  // The OFP: its section buttons (the picked one reads as selected), then the document line by line. A section the tablet names with a
  // button is a heading (level 2) where its anchor sits; a chart picture reads "picture, not readable". Every line has a key of its
  // section and its number there, never its text. The text is the tablet's own pre block, read once.
  A.OFP_DECORATION = /^[-=+*_.\s]*$/;
  A.readOfp = function (page, heading, line, button, push) {
    var names = {}, buttons = page.querySelectorAll('button.btn-ofp-section'), i;
    for (i = 0; i < buttons.length; i++) {
      var b = buttons[i], li = b.closest('li'), nm = A.text(b), cls = li ? A.cls(li).split(/\s+/) : [];
      for (var c = 0; c < cls.length; c++) if (cls[c].indexOf('ofp-section--ofp-') === 0) names[cls[c].substr(13)] = nm;
      if (A.shown(b)) button(b, nm + (A.hasCls(b, 'active') ? ' (selected)' : ''), 'ofp-section:' + nm, { disabled: A.isDisabled(b) });
    }
    var content = page.querySelector('.ofp-content');
    if (!content || !A.shown(content)) return;
    var bracketed = {};
    for (var k in names) bracketed['[ ' + names[k].toLowerCase() + ' ]'] = true;
    var slug = 'start', n = 0, cur = '';
    var emit = function (t, key) { n++; line(t, 'ofp:' + slug + ':' + n); };
    var flush = function () {
      var t = A.norm(cur);
      cur = '';
      if (!t || A.OFP_DECORATION.test(t) || bracketed[t.toLowerCase()]) return;
      emit(t);
    };
    var walk = function (node) {
      for (var ch = node.firstChild; ch; ch = ch.nextSibling) {
        if (ch.nodeType === 3) {
          var parts = ch.nodeValue.split('\n');
          for (var p = 0; p < parts.length; p++) { cur += parts[p]; if (p < parts.length - 1) flush(); }
        } else if (ch.nodeType === 1) {
          var tag = ch.tagName;
          // A block element (the fixture holds div, h2 and pre; the rest are listed in case the tablet adds one) is a line break for a
          // sighted pilot: it ends the pending line before and after, so a NOTAM's number never fuses with the prose before it.
          var block = /^(H[1-6]|DIV|P|UL|OL|LI|BR|HR|TABLE|TR|PRE)$/.test(tag);
          if (block) flush();
          if (tag === 'H2') continue;   // an empty rule between sections, no heading
          if (tag === 'IMG') { flush(); emit('picture, not readable'); continue; }
          if (tag === 'DIV' && A.hasCls(ch, 'ofp-section-anchor')) {
            if (names[ch.id]) { slug = ch.id; n = 0; heading(2, names[ch.id], 'ofp-heading:' + ch.id); }
            continue;
          }
          walk(ch);
          if (block) flush();
        }
      }
    };
    var pre = content.querySelector('pre');
    if (pre) { walk(pre); flush(); }
  };

  // The notepad: its tool buttons named by their tip (the picked ones read as selected), then its text box.
  A.textAreaLabel = function (t) { return A.hasCls(t, 'notepad__text') ? 'Notepad text' : (A.norm(t.getAttribute('aria-label') || '') || A.nearLabel(t) || 'Text'); };
  A.readNotepad = function (page, push) {
    var bts = page.querySelectorAll('.notepad__toolbar button'), i;
    for (i = 0; i < bts.length; i++) {
      var b = bts[i];
      if (!A.shown(b)) continue;
      var tip = b.querySelector('.notepad__tip'), name = tip ? A.text(tip) : A.text(b);
      if (name) push(b, { kind: 'button', text: name + (A.hasCls(b, 'active') ? ' (selected)' : ''), clickable: true, disabled: A.isDisabled(b), key: 'notepad:' + name });
    }
    var ta = page.querySelector('textarea');
    if (ta && A.shown(ta)) A.readTextBox(ta, A.textAreaLabel(ta), push);
  };

  // ---- the ground services pages (Task 6) ----------------------------------------------------------------------------------------
  // Ground Ops (Weight & Balance, Ground Services, Maintenance: only the tab on screen) and the GSX page.

  // The shown one of a tab row's bodies (the tablet keeps them all, the others hidden).
  A.shownTab = function (body) {
    if (!body) return null;
    for (var k = body.firstElementChild; k; k = k.nextElementSibling) if (A.hasCls(k, 'tab-content') && A.shown(k)) return k;
    return null;
  };
  A.readTabRow = function (root, push) {
    var tabs = root.querySelectorAll('.tab-item');
    for (var i = 0; i < tabs.length; i++) if (A.shown(tabs[i])) A.readTab(tabs[i], push);
  };
  // A figure the tablet draws as "<label> <value> <unit>" in boxes of its own: one line, "label: value unit".
  A.figureText = function (label, value, unit) {
    value = A.norm(value);
    if (!value) return '';
    return (label ? label + ': ' : '') + value + (unit ? ' ' + unit : '');
  };
  A.childText = function (box, sel) { var c = box.querySelector(sel); return c && A.shown(c) ? A.shownText(c) : ''; };
  // A stats box (div.card-stats): its label, its value with the unit the tablet shows.
  A.statText = function (e) {
    var lab = e.querySelector('[class$="__label"]'), val = e.querySelector('[class$="__value"]');
    if (!val || !A.bareText(val)) return '';
    return A.figureText(lab ? A.text(lab) : '', A.valueText(val));
  };
  // A latching button of the tablet's (div.toggle-btn__state lit while on): its name and on or off.
  A.readToggle = function (b, push, keyPrefix) {
    var name = A.childText(b, '.toggle-btn__children') || A.shownText(b);
    push(b, { kind: 'button', text: name + ', ' + (A.hasCls(b, 'active') ? 'on' : 'off'), clickable: true, disabled: A.isDisabled(b),
      key: (keyPrefix || 'toggle:') + name, announceChange: true, quietPress: true });
  };

  A.readGround = function (page, heading, line, button, push) {
    A.readTabRow(page.querySelector('.tabs__header') || page, push);
    var sec = A.shownTab(page.querySelector('.tabs__body'));
    if (!sec) return;
    if (A.hasCls(sec, 'gops-section__weight-balance')) A.readWeightBalance(sec, heading, line, button, push);
    else if (A.hasCls(sec, 'gops-section__ground')) A.readGroundServices(sec, heading, line, button, push);
    else if (A.hasCls(sec, 'gops-section__maintenance')) A.readMaintenance(sec, heading, line, button, push);
    else A.readControls(sec, push);
  };

  // Weight & Balance: the weights, then Payload, Fuel and Water, each row's planned box (its limit and unit) and its loaded figure (a
  // line: the tablet's box is read-only), then the action panel that is open and the action buttons. The graph above the weights
  // (.weight-balance-graph) is a picture the reader cannot read, and gets no line (the owner, 2026-12-19: "if it's not readable then
  // it just shouldn't be there"); nothing of it is ever read as a line of its own.
  A.readWeightBalance = function (sec, heading, line, button, push) {
    var els = sec.querySelectorAll('.wb-weight-stats-section .card-stats, .wb-section__header, .section-row, ' +
      '.wb-actions-section__panel, .wb-actions-section__options button'), section = '', i;
    for (i = 0; i < els.length; i++) {
      var e = els[i], t;
      if (!A.shown(e) || (e.closest && e.closest('.popup, .popup-overlay'))) continue;
      if (A.hasCls(e, 'card-stats')) { t = A.statText(e); if (t) line(t, 'stat:' + t.split(':')[0]); }
      else if (A.hasCls(e, 'wb-section__header')) {
        var title = e.querySelector('.header-title');
        section = title ? A.shownText(title) : A.bareText(e) || A.shownText(e);
        if (section) heading(2, section, 'wb:' + section);
        var hb = e.querySelectorAll('.header-options button');
        for (var h = 0; h < hb.length; h++) if (A.shown(hb[h])) { t = A.shownText(hb[h]); if (t) button(hb[h], t, 'wb-button:' + t); }
      } else if (A.hasCls(e, 'section-row')) A.readWbRow(e, section, line, push);
      else if (A.hasCls(e, 'wb-actions-section__panel')) A.readWbPanel(e, button, push);
      else { t = A.shownText(e); if (t) button(e, t + (A.hasCls(e, 'active') ? ' (selected)' : ''), 'wb-action:' + t); }
    }
  };
  // One row: "Passenger Planned, MAX: 324" (a box), "Passenger Loaded: 0" (a line); the unit the row prints after both.
  A.readWbRow = function (row, section, line, push) {
    if (A.hasCls(row, 'section-row--header')) return;
    var head = row.parentElement && row.parentElement.querySelector('.section-row--header');
    var col = function (c, fallback) { var x = head ? head.querySelector('.section-row__' + c) : null; return (x && A.text(x)) || fallback; };
    var labEl = row.querySelector('.section-row__label'), nameEl = row.querySelector('.section-row__label-name');
    var name = nameEl ? A.text(nameEl) : (labEl ? A.text(labEl) : ''), unit = A.childText(row, '.section-row__label-unit');
    var planned = row.querySelector('.section-row__planned input'), loaded = row.querySelector('.section-row__loaded input');
    var key = 'wb:' + section + ':' + name;
    if (planned && A.shown(planned))
      A.readTextBox(planned, name + ' ' + col('planned', 'Planned'), push, { unit: unit, key: key + ':planned' });
    if (loaded && A.shown(loaded)) {
      var loadedLabel = name + ' ' + col('loaded', 'Loaded');
      if (loaded.readOnly) line(A.figureText(loadedLabel, loaded.value, unit) || loadedLabel + ': none', key + ':loaded');
      else A.readTextBox(loaded, loadedLabel, push, { unit: unit, key: key + ':loaded' });
    }
  };
  // The panel an action button opened: Enter ZFW's box (its limit printed under it) and SET; Load Aircraft's choices, each its
  // words then its time ("Both: Real Time, 25:12"); Water Refill's and Load With GSX's buttons.
  A.readWbPanel = function (panel, button, push) {
    var els = panel.querySelectorAll('input, button'), i;
    for (i = 0; i < els.length; i++) {
      var e = els[i];
      if (!A.shown(e)) continue;
      if (e.tagName === 'INPUT') {
        var desc = A.childText(panel, '.desc-zfw-max');
        A.readTextBox(e, A.hasCls(panel, 'wb-actions-section__panel-enter-zfw') ? 'ZFW' : null, push, { desc: desc, key: 'wb:panel:' + (A.hasCls(panel, 'wb-actions-section__panel-enter-zfw') ? 'zfw' : 'box') });
        continue;
      }
      var lab = e.querySelector('.btn-panel__label'), val = e.querySelector('.btn-panel__value');
      var name = lab ? A.shownText(lab) : A.shownText(e), t = name + (lab && val && A.shown(val) && A.text(val) ? ', ' + A.text(val) : '');
      if (name) button(e, t, 'wb-panel:' + name);
    }
  };

  // Ground Services: Doors (the picture of the aircraft from above, its only control for the doors and slides: A.readDoors),
  // Connections (the latching connections, the services, the sliders) and Pushback (its direction keys carry a picture only: named
  // by their class, as Back is).
  A.PUSHBACK_KEYS = { 'btn-left': 'Pushback left', 'btn-right': 'Pushback right', 'btn-down': 'Pushback straight' };

  // The doors picture (svg.ground-doors__svg). Its three keys first, as drawn
  // above the aircraft (arm or disarm the slides, Loading Config, Close Doors), then each door (g.door#Door_<ID>) in the cabin's order,
  // front to back and left before right, then the cargo doors front to back (the picture's own order is back to front); a door the
  // app does not know follows, in the picture's order. A door is its drawn name and the state its mark's class draws (the mark,
  // path.door-state-path, is what a press reaches); a door with no mark is its name alone. The RAT is its drawn word only: one of its
  // states was seen, the other cannot be told. A door and the arm key read back their new words after a press, as a latching key does.
  A.DOOR_ORDER = ['1L', '1R', '2L', '2R', '3L', '3R', '4L', '4R', 'FWDCargo', 'AFTCargo', 'BulkCargo'];
  A.DOOR_STATES = { active: 'open', armed: 'armed', transit: 'in transit' };
  A.DOOR_KEYS = [['arm-slides', 'arm'], ['loading-config', 'loading'], ['doors-close', 'close']];
  A.doorState = function (mark) {
    var cls = A.cls(mark).split(/\s+/), extra = [];
    for (var i = 0; i < cls.length; i++) if (cls[i] && cls[i] !== 'door-state-path') extra.push(cls[i]);
    if (!extra.length) return 'closed';
    // One mark the tablet draws in one state; a class the app does not know, or two at once, is never guessed.
    return extra.length === 1 && A.DOOR_STATES.hasOwnProperty(extra[0]) ? A.DOOR_STATES[extra[0]] : 'state not known';
  };
  A.doorId = function (g) { return String(g.getAttribute('id') || '').replace(/^Door_/, ''); };
  A.readDoor = function (g, line, button) {
    var id = A.doorId(g), label = g.querySelector('text'), name = (label ? A.text(label) : '') || A.norm('Door ' + id);
    var mark = g.querySelector('.door-state-path'), key = 'ground:door:' + id;
    if (!mark || A.inHidden(mark)) { line(name, key); return; }
    button(mark, name + ', ' + A.doorState(mark), key, { announceChange: true });
  };
  A.readDoors = function (box, line, button) {
    var i, g, t;
    for (i = 0; i < A.DOOR_KEYS.length; i++) {
      g = box.querySelector('g.' + A.DOOR_KEYS[i][0]);
      if (!g || !A.shown(g)) continue;
      t = A.text(g);
      // The arm key's words are its state ("Arm All Doors", "Disarm All Doors"): read back after a press.
      if (t) button(g, t, 'ground:doors:' + A.DOOR_KEYS[i][1], A.DOOR_KEYS[i][1] === 'arm' ? { announceChange: true } : null);
    }
    var doors = box.querySelectorAll('g.door'), known = {}, rest = [];
    for (i = 0; i < doors.length; i++) {
      g = doors[i];
      if (!A.shown(g)) continue;
      var id = A.doorId(g);
      if (A.DOOR_ORDER.indexOf(id) >= 0 && !known[id]) known[id] = g; else rest.push(g);
    }
    for (i = 0; i < A.DOOR_ORDER.length; i++) if (known[A.DOOR_ORDER[i]]) A.readDoor(known[A.DOOR_ORDER[i]], line, button);
    for (i = 0; i < rest.length; i++) A.readDoor(rest[i], line, button);
    var rat = box.querySelector('#Door_Rat');
    if (rat && A.shown(rat)) { t = A.text(rat); if (t) line(t, 'ground:doors:rat'); }
  };
  A.readGroundServices = function (sec, heading, line, button, push) {
    var els = sec.querySelectorAll('.gops-column__header-title, .ground-doors, button.toggle-btn, button.service-btn, .slider-option, ' +
      '.pushback-options__title, button.pushbash-option');
    for (var i = 0; i < els.length; i++) {
      var e = els[i], t;
      if (!A.shown(e)) continue;
      if (A.hasCls(e, 'gops-column__header-title')) { t = A.text(e); if (t) heading(2, t, 'ground:' + t); }
      else if (A.hasCls(e, 'ground-doors')) A.readDoors(e, line, button);
      else if (A.hasCls(e, 'toggle-btn')) A.readToggle(e, push);
      else if (A.hasCls(e, 'slider-option')) { var r = e.querySelector('input[type=range]'); if (r && A.shown(r)) A.readSlider(r, push); }
      else if (A.hasCls(e, 'pushback-options__title')) { t = A.text(e); if (t) heading(3, t, 'ground:pushback'); }
      else {
        t = A.shownText(e);
        for (var k in A.PUSHBACK_KEYS) if (!t && A.hasCls(e, k)) t = A.PUSHBACK_KEYS[k];
        // A pushback key with no class the app knows is never dropped: its place among the pushback keys.
        if (!t && A.hasCls(e, 'pushbash-option')) t = A.unnamedKey(e, sec.querySelectorAll('button.pushbash-option'));
        if (t) button(e, t, 'ground-button:' + t);
      }
    }
  };

  // Maintenance: each system a heading with the status its header shows ("Hydraulics, Normal"), its figures one line each with their
  // label and unit, its latching buttons with their state and its buttons. Its drawing of the wheels (.maintenance-wheels) is a
  // picture the reader cannot read and gets no line, as the Weight & Balance graph gets none. A figure the tablet
  // labels only by its bar's colour (the hydraulic systems Green and Yellow) or not at all (the APU's oil) is named from its class.
  A.readMaintenance = function (sec, heading, line, button, push) {
    var els = sec.querySelectorAll('.ground-maintenance__item-header, .marker-vertical, .marker-horizontal, .hyd-indicator, ' +
      '.engine-oil-indicator, .battery-indicator, .oil-indicator, .apu-card, .card-stats, button');
    var title = '', i;
    for (i = 0; i < els.length; i++) {
      var e = els[i], t;
      if (!A.shown(e) || (e.closest && e.closest('.popup, .popup-overlay'))) continue;
      if (e.closest && e.closest('.ground-maintenance__item-header') && !A.hasCls(e, 'ground-maintenance__item-header')) continue;
      if (A.hasCls(e, 'ground-maintenance__item-header')) {
        var tEl = e.querySelector('.header-title'), states = e.querySelectorAll('.header-button__label'), said = [];
        title = tEl ? A.text(tEl) : '';
        for (var s = 0; s < states.length; s++) if (A.shown(states[s])) said.push(A.text(states[s]));
        if (title) heading(2, title + (said.length ? ', ' + said.join(', ') : ''), 'maint:' + title);
        continue;
      }
      var key = 'maint:' + title + ':';
      if (A.hasCls(e, 'marker-vertical') || A.hasCls(e, 'marker-horizontal')) {
        var ml = A.childText(e, '.marker-label');
        t = A.figureText(ml, A.childText(e, '.marker-value'), A.childText(e, '.marker-unit'));
        if (t) line(t, key + ml);
      } else if (A.hasCls(e, 'hyd-indicator')) {
        var bar = e.querySelector('.fluid-level-indicator-horizontal'), m = /(^|\s)hyd-([a-z]+)(\s|$)/.exec(A.cls(bar)), sys = m ? m[2].charAt(0).toUpperCase() + m[2].substr(1) : '';
        t = A.figureText(sys, A.childText(e, '.hyd-indicator-value'), A.childText(e, '.hyd-indicator-unit'));
        if (t) line(t, key + sys);
      } else if (A.hasCls(e, 'engine-oil-indicator')) {
        // Both labels say "ENG": which engine shows from the drawing's side alone, and in its bar's class (live 2026-12-26).
        var eb = /(^|\s)engine-oil-(\d)(\s|$)/.exec(A.cls(e.querySelector('.engine-oil'))), el = A.childText(e, '.engine-oil-indicator-label');
        if (eb && !/\d/.test(el)) el += ' ' + eb[2];
        t = A.figureText(el, A.childText(e, '.engine-oil-indicator-value'), A.childText(e, '.engine-oil-indicator-unit'));
        if (t) line(t, key + el);
      } else if (A.hasCls(e, 'battery-indicator')) {
        var bl = A.childText(e, '.battery-indicator__label');
        t = A.figureText(bl, A.childText(e, '.battery-indicator-value'), A.childText(e, '.battery-indicator-unit'));
        if (t) line(t, key + bl);
      } else if (A.hasCls(e, 'oil-indicator')) {
        t = A.figureText('Oil', A.childText(e, '.oil-indicator-value'), A.childText(e, '.oil-indicator-unit'));
        if (t) line(t, key + 'Oil');
      } else if (A.hasCls(e, 'apu-card')) {
        var al = A.childText(e, '.apu-card__title');
        t = A.figureText(al, A.childText(e, '.apu-card__value'));
        if (t) line(t, key + al);
      } else if (A.hasCls(e, 'card-stats')) { t = A.statText(e); if (t) line(t, key + t.split(':')[0]); }
      else if (A.hasCls(e, 'toggle-btn')) A.readToggle(e, push, 'maint-toggle:' + title + ':');
      else { t = A.shownText(e); if (t) button(e, t, 'maint-button:' + title + ':' + t); }
    }
  };

  // The GSX page: GSX's options and automation (switches), its status rows ("GSX Connection: Connected"), and GSX's own menu: its
  // refresh (a picture: named by its title) and remote control buttons (the latter with the state it prints), the menu's title line
  // and items, and the state lines. The page's title repeats its name and is not read twice.
  A.readGsx = function (page, heading, line, button, push) {
    var els = page.querySelectorAll('.page-gsx__body h2, .switch-button, .gsx-status__row, .gsx-menu button, .gsx-menu__header, ' +
      '.gsx-menu__loading, .gsx-menu__empty, .gsx-menu__idle p, .status-line'), n = 0;
    for (var i = 0; i < els.length; i++) {
      var e = els[i], t;
      if (!A.shown(e)) continue;
      if (e.tagName === 'H2') { t = A.text(e); if (t) heading(2, t, 'gsx-heading:' + t); }
      else if (A.hasCls(e, 'switch-button')) A.readSwitch(e, push);
      else if (A.hasCls(e, 'gsx-status__row')) {
        if (e.getAttribute('data-hidden') === 'true') continue;
        var parts = [];
        for (var k = e.firstElementChild; k; k = k.nextElementSibling) if (A.shown(k) && A.text(k)) parts.push(A.text(k));
        if (parts.length) line(parts.length > 1 ? parts[0] + ': ' + parts.slice(1).join(' ') : parts[0], 'gsx-status:' + parts[0]);
      } else if (e.tagName === 'BUTTON') {
        if (A.hasCls(e, 'gsx-menu__item')) { t = A.childText(e, '.gsx_menu-label') || A.shownText(e); if (t) button(e, t, 'gsx-menu:' + t); continue; }
        var state = e.querySelector('b'), name = A.words(state ? A.bareText(e) : A.shownText(e));
        name = name || A.norm(e.getAttribute('title') || '');
        if (name) button(e, name + (state && A.shown(state) && A.text(state) ? ', ' + A.text(state) : ''), 'gsx:' + name);
      } else if (A.hasCls(e, 'gsx-menu__loading')) {
        var sp = [];
        for (var c = e.firstElementChild; c; c = c.nextElementSibling) if (A.shown(c) && A.text(c)) sp.push(A.text(c));
        if (sp.length) line(sp.join(' '), 'gsx:loading');
      } else if (e.tagName === 'P') { t = A.spans(e); if (t) line(t, 'gsx:idle'); }
      else if (A.hasCls(e, 'status-line')) { n++; t = A.shownText(e); if (t) line(t, 'gsx-state:' + n); }
      else { t = A.shownText(e); if (t) line(t, 'gsx:' + A.cls(e).split(/\s+/)[0]); }
    }
  };

  // ---- failures, saves and panel states (Task 7) --------------------------------------------------------------------------------

  // Failures & Situations: the chapters (a tab row), the ECAM failures block, then the open chapter only: its name a level 2 heading;
  // Situations each its name (level 3), its description and its choice; an ATA chapter each failure a list holding its mode. A chapter
  // the tablet greys reads its failures unavailable. While the tablet waits for the aircraft's list it shows one line, read alone.
  A.readFailures = function (page, heading, line, button, push) {
    var wait = page.querySelector('.page-failure__loading');
    if (wait && A.shown(wait)) { var w = A.shownText(wait); if (w) line(w, 'failures:loading'); }
    var body = page.querySelector('.page-failure__body');
    if (!body || !A.shown(body)) return;
    var head = body.querySelector('.tabs__header');
    if (head) A.readTabRow(head, push);
    var reset = body.querySelector('.failure-reset');
    if (reset && A.shown(reset)) {
      var els = reset.querySelectorAll('h2, input[type=range], button'), t;
      for (var i = 0; i < els.length; i++) {
        var e = els[i];
        if (!A.shown(e)) continue;
        if (e.tagName === 'H2') { t = A.text(e); if (t) heading(2, t, 'failures:' + t); }
        else if (e.tagName === 'INPUT') A.readSlider(e, push);
        else if (A.hasCls(e, 'btn-master-failure')) { t = A.shownText(e); if (t) button(e, t, 'failures:master'); }
        else { t = A.shownText(e); if (t) button(e, t, 'failures:' + t); }
      }
    }
    var chapter = A.shownTab(body.querySelector('.tabs__body'));
    if (!chapter) return;
    // Only the open chapter's own nodes are walked: the others (about 2,000 nodes on this page) are never queried.
    var parts = chapter.querySelectorAll('h3, p, .multi-options, .failure-dropdown'), name = '';
    for (var p = 0; p < parts.length; p++) {
      var x = parts[p], s;
      if (!A.shown(x)) continue;
      if (x.tagName === 'H3') {
        s = A.text(x);
        if (!s) continue;
        if (A.hasCls(x, 'failure-category__name')) heading(2, s, 'failures:chapter');
        else { name = s; heading(3, s, 'situation:' + s); }
      } else if (x.tagName === 'P') { s = A.shownText(x); if (s) line(s, 'situation:' + name + ':text'); }
      else if (A.hasCls(x, 'multi-options')) A.readChoice(x, push, name);
      else A.readDropdown(x, push);
    }
  };

  // Autosave: each column its title (level 2), its create button, its "none" line, each save a button named by its time or its
  // name, and a custom save's own EDIT and DELETE, said with the save they act on.
  A.readAutosave = function (page, heading, line, button) {
    var cols = page.querySelectorAll('.autosave-column');
    for (var c = 0; c < cols.length; c++) {
      if (!A.shown(cols[c])) continue;
      var titleEl = cols[c].querySelector('.autosave-column__title'), col = titleEl ? A.text(titleEl) : '';
      if (col) heading(2, col, 'save-column:' + col);
      var els = cols[c].querySelectorAll('.autosave-column__create, .autosave-column__empty, .autosave-save-row'), t;
      for (var i = 0; i < els.length; i++) {
        var e = els[i];
        if (!A.shown(e)) continue;
        if (A.hasCls(e, 'autosave-column__create')) { t = A.shownText(e); if (t) button(e, t, 'save:' + col + ':create'); }
        else if (A.hasCls(e, 'autosave-column__empty')) { t = A.shownText(e); if (t) line(t, 'save:' + col + ':none'); }
        else {
          var bs = e.querySelectorAll('button'), save = '';
          for (var b = 0; b < bs.length; b++) {
            if (!A.shown(bs[b])) continue;
            t = A.shownText(bs[b]);
            if (!t) continue;
            if (A.hasCls(bs[b], 'autosave-save-row__button--load')) { save = t; button(bs[b], t, 'save:' + col + ':' + t); }
            else button(bs[b], save ? t + ' ' + save : t, 'save:' + col + ':' + save + ':' + (A.hasCls(bs[b], 'autosave-save-row__button--rename') ? 'edit' :
              A.hasCls(bs[b], 'autosave-save-row__button--delete') ? 'delete' : t));
          }
        }
      }
    }
  };

  // Custom Panel State: the title it prints (not the page's name: read as a line), each section its heading and Refresh, the panel
  // states, each preset its name box (the placeholder its name), Save, Load and, once named, its delete key (an "X": read as Delete),
  // and the default panel state; every key told apart by its section.
  A.readPanelState = function (page, heading, line, button, push, pageName) {
    var title = page.querySelector('.page-custom-panel-state__header'), tt = title ? A.shownText(title) : '';
    if (tt && tt !== pageName) line(tt, 'ps:title');
    var secs = page.querySelectorAll('.page-custom-panel-state__body > .section');
    for (var s = 0; s < secs.length; s++) {
      var sec = secs[s];
      if (!A.shown(sec)) continue;
      var ht = sec.querySelector('.header-title'), name = ht ? A.text(ht) : '';
      if (name) heading(2, name, 'ps:' + name);
      var els = sec.querySelectorAll('.header-button, .default-panel-item button, .preset-input-field, .section-area__label'), t;
      for (var i = 0; i < els.length; i++) {
        var e = els[i];
        if (!A.shown(e) || (e.closest && e.closest('.popup'))) continue;
        if (A.hasCls(e, 'header-button')) { t = A.childText(e, '.header-button__label') || A.shownText(e); if (t) button(e, t, 'ps:' + name + ':' + t); }
        else if (A.hasCls(e, 'section-area__label')) {
          var dd = e.parentElement && e.parentElement.querySelector('.dropdown');
          if (dd && A.shown(dd)) A.readPresetDropdown(dd, A.text(e), push);
        } else if (A.hasCls(e, 'preset-input-field')) {
          var input = e.querySelector('input'), preset = input ? A.norm(input.getAttribute('placeholder') || '') : '';
          if (input && A.shown(input)) A.readTextBox(input, preset, push, { key: 'ps:' + name + ':' + preset });
          // The box first (it names the row), then Save, Load and Delete: the tablet draws Delete left of the box, the row's name.
          var kinds = [['save', '.btn-save'], ['load', '.btn-load'], ['delete', '.btn-delete']];
          for (var b = 0; b < kinds.length; b++) {
            var btn = e.querySelector('button' + kinds[b][1]);
            if (!btn || !A.shown(btn)) continue;
            t = kinds[b][0] === 'delete' ? 'Delete' : A.shownText(btn);
            if (t) button(btn, t, 'ps:' + name + ':' + preset + ':' + kinds[b][0]);
          }
        } else { t = A.shownText(e); if (t) button(e, t, 'ps:' + name + ':' + t); }
      }
    }
  };
  // The default panel state's list: named by the label beside it.
  A.readPresetDropdown = function (dd, label, push) {
    var o = A.choiceOptions(dd), names = [];
    for (var i = 0; i < o.length; i++) if (!o[i].disabled) names.push(o[i].text);
    if (!names.length) return;
    push(dd, { kind: '', controlType: 'select', text: label, value: A.dropdownParts(dd).value, options: names, clickable: true,
      disabled: A.isDisabled(dd), key: 'dropdown:' + label });
  };

  // Throttle Calibration: each panel its heading, its instruction, its buttons and its options (switches, the axis count, the
  // deadzone sliders, the per-detent ones once the tablet shows them), then each axis: its position with its name, and the detents
  // the tablet draws on it, bottom to top.
  A.readThrottle = function (page, heading, line, button, push) {
    var els = page.querySelectorAll('.throttle-sidebar h2, .throttle-sidebar p, .throttle-sidebar button, .throttle-sidebar .switch-button, ' +
      '.throttle-sidebar .multi-options, .throttle-sidebar input[type=range], .throttle-axis'), t;
    for (var i = 0; i < els.length; i++) {
      var e = els[i];
      if (!A.shown(e)) continue;
      if (e.tagName === 'H2') { t = A.text(e); if (t) heading(2, t, 'throttle:' + t); }
      else if (e.tagName === 'P') { t = A.shownText(e); if (t) line(t, 'throttle:text:' + i); }
      else if (e.tagName === 'BUTTON') { t = A.shownText(e); if (t) button(e, t, 'throttle-button:' + t); }
      else if (e.tagName === 'INPUT') A.readSlider(e, push);
      else if (A.hasCls(e, 'switch-button')) A.readSwitch(e, push);
      else if (A.hasCls(e, 'multi-options')) A.readChoice(e, push);
      else {
        var hd = e.querySelector('.throttle-axis__heading'), axis = hd ? A.childText(hd, 'span') : '', pos = hd ? A.childText(hd, 'strong') : '';
        if (axis) line(A.figureText(axis, pos) || axis, 'throttle:axis:' + axis);
        var ds = e.querySelectorAll('.throttle-axis__detent'), names = [];
        for (var d = 0; d < ds.length; d++) if (A.shown(ds[d])) { var n = A.shownText(ds[d]); if (n) names.push(n); }
        if (names.length) line(names.join(', '), 'throttle:detents:' + axis);
      }
    }
  };

  // ---- settings and charts (Task 8) -------------------------------------------------------------------------------------------

  // Settings: the tab row, Reset Data Collection and the version printed under it, then the tab on screen: its headings, its controls
  // (the Task 4 kinds), its field buttons named by their field ("EFB Position Adjustment: Open") and a field's status line. A hover
  // tooltip is read with its control only while the tablet shows it: a non-empty data-tooltip on a shown element that has the class
  // `tooltip` itself (A.tipsOf: a greyed one's as its reason, "Standby Nav Display, Option managed by livery"; an available one's as
  // one more sentence; NavData Source's field has only `tooltip--left` until an engine runs or the aircraft moves, so it says nothing
  // until then), and a field's with its status line where the field has no control of its own.
  // The mark under Control Response is read with that slider ("Recommended: 50", A.sliderMarks); the figure beside a volume ("80%") is
  // not, as the slider says its value itself.
  A.fieldLabel = function (e) {
    var f = e.closest && e.closest('.setting-field'), l = f ? f.querySelector('.setting-field__label') : null;
    return l && A.shown(l) ? A.shownText(l) : '';
  };
  A.readSettings = function (page, heading, line, button, push) {
    var head = page.querySelector('.tabs__header'), t;
    if (head) {
      A.readTabRow(head, push);
      var bs = head.querySelectorAll('.header-bottom button');
      for (var b = 0; b < bs.length; b++) if (A.shown(bs[b])) { t = A.shownText(bs[b]); if (t) button(bs[b], t, 'settings:' + t); }
      var ver = head.querySelector('.current-version');
      if (ver && A.shown(ver)) {
        t = A.figureText(A.childText(ver, '.current-version__label'), A.childText(ver, '.current-version__value'));
        if (t) line(t, 'settings:version');
      }
    }
    var sec = A.shownTab(page.querySelector('.tabs__body'));
    if (!sec) return;
    var els = sec.querySelectorAll('h2, .switch-button, .multi-options, input, .dropdown, button.setting-field__button, .third-party-status');
    for (var i = 0; i < els.length; i++) {
      var e = els[i], lab;
      if (!A.shown(e) || (e.closest && e.closest('.popup, .popup-overlay'))) continue;
      if (e.tagName === 'H2') { t = A.text(e); if (t) heading(2, t, 'settings-heading:' + t); }
      else if (e.tagName === 'INPUT') {
        if (e.closest('.switch-button') || e.closest('.multi-options')) continue;
        if (e.type === 'range') A.readSlider(e, push);
        else if (e.type === 'checkbox') A.readCheckBox(e, push);
        else A.readTextBox(e, null, push);
      } else if (A.hasCls(e, 'switch-button')) A.readSwitch(e, push);
      else if (A.hasCls(e, 'multi-options')) A.readChoice(e, push);
      else if (A.hasCls(e, 'dropdown')) A.readDropdown(e, push);
      else if (e.tagName === 'BUTTON') {
        t = A.shownText(e); lab = A.fieldLabel(e);
        if (t) button(e, lab ? lab + ': ' + t : t, 'settings-button:' + (lab || t));
      } else {
        t = A.shownText(e); lab = A.fieldLabel(e);
        if (t) line(A.withTips(lab ? lab + ': ' + t : t, A.tipsOf(e), false), 'settings-status:' + (lab || t));
      }
    }
  };

  // Charts: the tabs, the brand the header prints, then the tab on screen. Its keys draw only an icon: each is named by its class
  // (CHART_KEYS), or by its icon's class (ICON_KEYS: the svg.icon-* the tablet draws in it), with the state the tablet lights (Follow
  // plane and Dark theme on the map) or "(selected)" (Charts). A key with no words and no class the app knows is never dropped: it
  // reads "Unnamed key n of m", its place among the keys of its group. The map and an open chart are pictures.
  A.ICON_KEYS = [['icon-center-to-fit', 'Center chart']];
  A.iconKey = function (b) {
    var icons = b.querySelectorAll('svg');
    for (var i = 0; i < icons.length; i++)
      for (var k = 0; k < A.ICON_KEYS.length; k++) if (A.hasCls(icons[i], A.ICON_KEYS[k][0])) return A.ICON_KEYS[k][1];
    return '';
  };
  // The name of a key that has none: its place among the shown keys of its group.
  A.unnamedKey = function (b, group) {
    var shown = [], i;
    for (i = 0; i < group.length; i++) if (A.shown(group[i])) shown.push(group[i]);
    for (i = 0; i < shown.length; i++) if (shown[i] === b) return 'Unnamed key ' + (i + 1) + ' of ' + shown.length;
    return 'Unnamed key';
  };
  A.CHART_KEYS = [['btn-follow-plane', 'Follow plane', 'state'], ['btn-zoom-in', 'Zoom in'], ['btn-zoom-out', 'Zoom out'],
    ['btn-dark-theme', 'Dark theme', 'state'], ['btn-waypoints', ''], ['btn-fit', 'Fit'], ['control-button--up', 'Pan up'],
    ['control-button--left', 'Pan left'], ['control-button--right', 'Pan right'], ['control-button--down', 'Pan down'],
    ['theme-toggle', 'Dark theme'], ['charts-toggle', '', 'selected'], ['pins-toggle', '', 'selected']];
  A.chartKey = function (b) {
    for (var k = 0; k < A.CHART_KEYS.length; k++) if (A.hasCls(b, A.CHART_KEYS[k][0])) return A.CHART_KEYS[k];
    var icon = A.iconKey(b);
    if (icon) return ['', icon];
    // The rotate keys carry an arrow glyph and no class of their own (nor an icon's): the glyph is all that tells them apart.
    var g = A.shownText(b);
    if (g === '\u21A9') return ['', 'Rotate left'];
    if (g === '\u21AA') return ['', 'Rotate right'];
    return null;
  };
  A.readChartKey = function (b, button, group) {
    var k = A.chartKey(b), words = A.words(A.shownText(b));
    if (/^[\u2190-\u21FF\u2600-\u27BF\u25A0-\u25FF]+$/.test(words)) words = '';   // an arrow, the plane, the half moon: a picture
    var name = (k && k[1]) || words || A.unnamedKey(b, group || [b]);
    var text = name;
    if (k && k[2] === 'state') text += A.hasCls(b, 'active') ? ', on' : ', off';
    else if (k && k[2] === 'selected' && A.hasCls(b, 'active')) text += ' (selected)';
    button(b, text, 'charts-key:' + name, k && k[2] === 'state' ? { announceChange: true, quietPress: true } : { announceChange: true });
  };
  // The charts of a list (the airport's, and the PINS box's): a chart's name and its number, apart; the open one selected. The tablet
  // opens a chart on a click on its description alone (one on the row does nothing, live 2026-12-25); its pin is a key of its own.
  A.readChartRows = function (box, prefix, button) {
    for (var r = box ? box.firstElementChild : null; r; r = r.nextElementSibling) {
      if (!A.shown(r)) continue;
      var desc = r.querySelector('.charts-chart-item__description'), pin = r.querySelector('.charts-chart-item__pin');
      var name = A.childText(r, '.charts-chart-item__description-name'), number = A.childText(r, '.charts-chart-item__description-index');
      var t = name ? name + (number ? ' ' + number : '') : A.shownText(r);
      if (!t) continue;
      button(desc || r, t + (A.hasCls(r, 'selected') || A.hasCls(r, 'active') ? ' (selected)' : ''), prefix + t, { announceChange: true });
      if (pin && A.shown(pin)) button(pin, 'Pin ' + t + ', ' + (A.hasCls(r, 'pinned') ? 'on' : 'off'), prefix + 'pin:' + t, { announceChange: true, quietPress: true });
    }
  };
  A.readCharts = function (page, heading, line, button, push) {
    var tabs = page.querySelectorAll('.page-charts__header button.tab-btn'), t, i;
    for (i = 0; i < tabs.length; i++) if (A.shown(tabs[i])) A.readTab(tabs[i], push);
    var brand = page.querySelector('.page-charts__header-right');
    if (brand && A.shown(brand)) { var sp = []; for (var c = brand.firstElementChild; c; c = c.nextElementSibling) if (A.shown(c) && A.text(c)) sp.push(A.text(c)); if (sp.length) line(sp.join(' '), 'charts:brand'); }
    var enroute = page.querySelector('.tab-enroute');
    if (enroute && A.shown(enroute)) {
      var map = enroute.querySelector('.navigraph-map__map');
      if (map && A.shown(map)) line('picture, not readable', 'charts:map');
      var ctl = enroute.querySelector('.navigraph-map-controls'), cur = ctl ? ctl.getAttribute('data-currentlayer') || '' : '';
      var keys = enroute.querySelectorAll('.navigraph-map-controls__controls button'), layers = enroute.querySelectorAll('.navigraph-map-controls__layers button');
      for (i = 0; i < keys.length; i++) if (A.shown(keys[i])) A.readChartKey(keys[i], button, keys);
      // The layer drawn selected: the longest layer id the current layer starts with (ngIFRHiNight is IFR High; ngIFRLowNight IFR Low).
      var best = null, bestLen = 0;
      for (i = 0; i < layers.length; i++) {
        var m = /(^|\s)layer--([A-Za-z0-9]+)/.exec(A.cls(layers[i]));
        if (m && cur.indexOf(m[2]) === 0 && m[2].length > bestLen) { best = layers[i]; bestLen = m[2].length; }
      }
      for (i = 0; i < layers.length; i++) {
        if (!A.shown(layers[i])) continue;
        t = A.shownText(layers[i]);
        if (t) button(layers[i], t + (layers[i] === best ? ' (selected)' : ''), 'charts-layer:' + t, { announceChange: true });
      }
    }
    var term = page.querySelector('.tab-charts');
    if (term && A.shown(term)) A.readTerminalCharts(term, heading, line, button, push);
  };
  A.readTerminalCharts = function (term, heading, line, button, push) {
    var notes = term.querySelectorAll('.navigraph__unauthorized, .navigraph__no-subscription'), t, i;
    for (i = 0; i < notes.length; i++) if (A.shown(notes[i])) { t = A.shownText(notes[i]); if (t) heading(2, t, 'charts:note:' + i); }
    var body = term.querySelector('.terminal-charts-section__body');
    if (!body || !A.shown(body)) return;
    var img = body.querySelector('.charts-chart-viewer__image img');
    if (img && img.getAttribute('data-active') === 'true' && A.shown(img)) line('picture, not readable', 'charts:chart');
    var keys = body.querySelectorAll('.charts-chart-controls button');
    for (i = 0; i < keys.length; i++) if (A.shown(keys[i])) A.readChartKey(keys[i], button, keys);
    var search = body.querySelector('.charts-search-input__input'), go = body.querySelector('.charts-search-input__button');
    if (search && A.shown(search)) A.readTextBox(search, go ? A.shownText(go) || 'Search' : 'Search', push, { key: 'charts:search' });
    if (go && A.shown(go)) { t = A.shownText(go); if (t) button(go, t, 'charts:search-button'); }
    var dep = body.querySelector('.charts-icao-populate .btn-departure'), arr = body.querySelector('.charts-icao-populate .btn-arrival');
    if (dep && A.shown(dep)) button(dep, 'Departure: ' + A.shownText(dep), 'charts:departure');
    if (arr && A.shown(arr)) button(arr, 'Arrival: ' + A.shownText(arr), 'charts:arrival');
    // The chart list: its filters (PIN: the pinned charts) and its charts.
    var filters = body.querySelectorAll('.charts-sidebar__filters .chart-filter');
    for (i = 0; i < filters.length; i++) {
      if (!A.shown(filters[i])) continue;
      t = A.childText(filters[i], '.chart-filter__label');
      if (t) button(filters[i], t + (A.hasCls(filters[i], 'active') ? ' (selected)' : ''), 'charts-filter:' + t, { announceChange: true });
    }
    var lists = body.querySelectorAll('.charts-sidebar__charts-body');
    for (var l = 0; l < lists.length; l++) {
      if (A.shown(lists[l])) A.readChartRows(lists[l], 'charts-chart:', button);
    }
    // The box the Pins key opens over the chart.
    var pins = body.querySelector('.charts-pins-box');
    if (pins && A.shown(pins)) {
      t = A.childText(pins, '.charts-pins-box__header');
      if (t) heading(2, t, 'charts:pins');
      A.readChartRows(pins.querySelector('.charts-pins-box__rows'), 'charts-pin:', button);
    }
  };

  // Each page's reader, by the page's class (page-<name>); a page with none is read by its controls (A.readControls).
  A.PAGE_READERS = {
    'dashboard': function (p, h, l, b, push) { A.readDashboard(p, h, l, b, push); },
    'flight-planner': function (p, h, l, b, push, name) { A.readPlanner(p, h, l, b, push, name); },
    'flight-plan': function (p, h, l, b, push) { A.readCard(p, h, l, b, push); },
    'ofp': function (p, h, l, b, push) { A.readOfp(p, h, l, b, push); },
    'notepad': function (p, h, l, b, push) { A.readNotepad(p, push); },
    'ground-services': function (p, h, l, b, push) { A.readGround(p, h, l, b, push); },
    'gsx': function (p, h, l, b, push) { A.readGsx(p, h, l, b, push); },
    'failure': function (p, h, l, b, push) { A.readFailures(p, h, l, b, push); },
    'autosave': function (p, h, l, b) { A.readAutosave(p, h, l, b); },
    'custom-panel-state': function (p, h, l, b, push, name) { A.readPanelState(p, h, l, b, push, name); },
    'throttle-calibration': function (p, h, l, b, push) { A.readThrottle(p, h, l, b, push); },
    'settings': function (p, h, l, b, push) { A.readSettings(p, h, l, b, push); },
    'charts': function (p, h, l, b, push) { A.readCharts(p, h, l, b, push); }
  };

  // ---- operating them ---------------------------------------------------------------------------------------------------------

  // Typing into a text box, the measured way: a click, the focus, the value emptied, then per character keydown, keypress, the value set
  // to the typed prefix, input, keyup; then Enter and change, then blur. A bare value set shows in the box but the tablet ignores it.
  A.type = function (t, text) {
    A.press(t);
    t.focus();
    // The page's own native setter for this kind of box (an input or a text area), found on the box's own prototype chain.
    var proto = Object.getPrototypeOf(t);
    while (proto && !Object.getOwnPropertyDescriptor(proto, 'value')) proto = Object.getPrototypeOf(proto);
    var set = Object.getOwnPropertyDescriptor(proto, 'value').set;
    set.call(t, '');
    t.dispatchEvent(new Event('input', { bubbles: true }));
    for (var i = 0; i < text.length; i++) {
      var c = text.charAt(i), code = c.charCodeAt(0);
      t.dispatchEvent(new KeyboardEvent('keydown', { key: c, keyCode: code, which: code, bubbles: true }));
      t.dispatchEvent(new KeyboardEvent('keypress', { key: c, keyCode: code, charCode: code, which: code, bubbles: true }));
      var prefix = text.substr(0, i + 1);
      if ((t.type || '').toLowerCase() !== 'number' || /^-?\d+(\.\d+)?$/.test(prefix)) set.call(t, prefix);
      t.dispatchEvent(new Event('input', { bubbles: true }));
      t.dispatchEvent(new KeyboardEvent('keyup', { key: c, keyCode: code, which: code, bubbles: true }));
    }
    // No Enter into a text area until it is measured: the tablet may turn it into a new line.
    if (t.tagName !== 'TEXTAREA') {
      t.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', keyCode: 13, which: 13, bubbles: true }));
      t.dispatchEvent(new KeyboardEvent('keyup', { key: 'Enter', keyCode: 13, which: 13, bubbles: true }));
    }
    t.dispatchEvent(new Event('change', { bubbles: true }));
    t.blur();
  };

  A.wantOn = function (text) { return /^(true|on|1|yes)$/i.test(A.norm(text)); };

  // A dropdown is set by the two clicks measured: the trigger opens the list, a choice picks it and closes it. When the tablet draws
  // the list a moment after the first click, the second click follows once it is drawn.
  A.pickDropdown = function (dd, want) {
    var trig = dd.querySelector('button.dropdown__trigger');
    if (!trig) return 'not a field';
    var find = function () {
      var o = A.choiceOptions(dd);
      for (var i = 0; i < o.length; i++) if (A.norm(o[i].text).toUpperCase() === A.norm(want).toUpperCase()) return o[i];
      return null;
    };
    var first = find();
    if (!first) return 'no option ' + want;
    if (first.disabled) return 'option unavailable';
    // The trigger is pressed again to close the list only when this set opened it and, after the wait the open path also takes, the
    // list is still open; a list the pilot already had open is left as it was.
    var opened = dd.getAttribute('data-expanded') !== 'true';
    var choose = function () {
      var pick = find();
      if (pick) A.press(pick.el);
      if (opened) setTimeout(function () { if (dd.getAttribute('data-expanded') === 'true') A.press(trig); }, A.OPEN_WAIT_MS);
    };
    if (opened) A.press(trig);
    if (dd.getAttribute('data-expanded') === 'true') choose();
    else setTimeout(choose, A.OPEN_WAIT_MS);
    return 'ok';
  };
  A.OPEN_WAIT_MS = 250;

  // A set of choices pressed by its own option (a multi-option label, a time acceleration button).
  A.pickOption = function (e, want) {
    var o = A.choiceOptions(e);
    for (var i = 0; i < o.length; i++)
      if (A.norm(o[i].text).toUpperCase() === A.norm(want).toUpperCase()) {
        if (o[i].disabled) return 'option unavailable';
        A.press(o[i].el);
        return 'ok';
      }
    return 'no option ' + want;
  };

  // A value the tablet did not take. After a set the control is read again once the tablet has had A.SET_WAIT_MS to answer; when it
  // shows something else (a slider snapped to its step, a box that refused the text, a choice that stayed) that is said, for
  // A.NOTICE_MS, as an alert of the page. A secret box says only that it was not taken, never a value.
  A.SET_WAIT_MS = 700;
  A.NOTICE_MS = 6000;
  A.pending = [];
  A.notices = [];
  A.watchSet = function (e, want, label, secret) {
    var keep = [];
    for (var i = 0; i < A.pending.length; i++) if (A.pending[i].el !== e) keep.push(A.pending[i]);
    keep.push({ el: e, want: want, label: label, secret: secret, at: Date.now() });
    A.pending = keep;
  };
  A.isNumber = function (t) { return /^-?(\d+\.?\d*|\.\d+)$/.test(t); };
  // A set the window marked secret (typed into a secret box), or one into a secret box, never quotes what was typed, whatever control
  // the index names when it arrives (final review 3, M1): the notice names the control and says it was not taken.
  A.differs = function (p) {
    var said = A.differsAsSaid(p);
    return said && p.secret ? p.label + ' was not taken' : said;
  };
  A.differsAsSaid = function (p) {
    var e = p.el, w = p.want, cur, said;
    if (e.tagName === 'INPUT' && e.type === 'range') {
      cur = e.value;
      return parseFloat(cur) === parseFloat(w) ? '' : p.label + ' was not set to ' + w + ': the tablet shows ' + cur;
    }
    if (e.tagName === 'INPUT' && e.type === 'checkbox' || A.hasCls(e, 'switch-button')) {
      var inp = A.hasCls(e, 'switch-button') ? e.querySelector('input') : e, on = inp ? inp.checked : A.hasCls(e, 'active'), wantOn = A.wantOn(w);
      return on === wantOn ? '' : p.label + ' was not set to ' + (wantOn ? 'on' : 'off') + ': the tablet shows ' + (on ? 'on' : 'off');
    }
    if (e.tagName === 'INPUT' || e.tagName === 'TEXTAREA') {
      cur = String(e.value);
      if (p.secret) return cur.length === w.length ? '' : p.label + ' was not taken';
      said = A.norm(cur);
      // A number box compares as numbers: "20" shown as "20.0" or "020" is what was asked.
      if (A.isNumber(said) && A.isNumber(A.norm(w)) && parseFloat(said) === parseFloat(A.norm(w))) return '';
      return said === A.norm(w) ? '' : p.label + ' was not set to ' + w + ': the tablet shows ' + (said || 'nothing');
    }
    cur = A.choiceValue(e);
    if (A.norm(cur).toUpperCase() === A.norm(w).toUpperCase()) return '';
    return p.label + ' was not set to ' + w + ': the tablet shows ' + (cur || 'nothing');
  };
  A.isEmptied = function (e) { return (e.tagName === 'INPUT' || e.tagName === 'TEXTAREA') && A.norm(String(e.value)) === ''; };
  A.settledNotices = function () {
    var now = Date.now(), keep = [], i;
    for (i = 0; i < A.pending.length; i++) {
      var p = A.pending[i];
      if (now - p.at < A.SET_WAIT_MS) { keep.push(p); continue; }
      // (a dialog closed since: its box is hidden and EMPTIED, never refused; flown 2026-12-23, "Create Save" pressed at once. A
      // control only hidden, its page left within the wait, still holds its value and is judged as any other.)
      if (!document.body.contains(p.el) || !A.shown(p.el) && A.isEmptied(p.el)) continue;
      var said = A.differs(p);
      if (said) {
        var rest = [];   // one notice a label: a second failed set replaces the first
        for (var n = 0; n < A.notices.length; n++) if (A.notices[n].key !== p.label) rest.push(A.notices[n]);
        rest.push({ text: said, key: p.label, until: now + A.NOTICE_MS });
        A.notices = rest;
      }
    }
    A.pending = keep;
    var live = [];
    for (i = 0; i < A.notices.length; i++) if (A.notices[i].until > now) live.push(A.notices[i]);
    A.notices = live;
    return live;
  };

  // A text box a secret set may go into, as the set arrives: a sensitive one (A.isSensitive, on its own label), protected or read in
  // plain. The window flags text typed into either kind, and the tablet's Streamer Mode may have changed since it was typed.
  A.isSecretBox = function (e) {
    return e.tagName === 'INPUT' && /^(text|number|search|tel|email|password|)$/i.test(e.type || '') && !e.readOnly && A.isSensitive(e, A.boxLabel(e));
  };
  A.SECRET_SET_REFUSED = 'The page changed, nothing was typed.';
  A.refuseSecretSet = function () {
    var rest = [];
    for (var n = 0; n < A.notices.length; n++) if (A.notices[n].key !== 'secret-set') rest.push(A.notices[n]);
    rest.push({ text: A.SECRET_SET_REFUSED, key: 'secret-set', until: Date.now() + A.NOTICE_MS });
    A.notices = rest;
  };

  // The element a press or a set is for, as the OIS agent's A.target: every full read numbers the items from 1 again, so the window
  // sends the item's key with the number. A page changed since its last read is read again first, and the item of that key is taken
  // wherever it stands now; null when the page no longer holds it (a question the tablet has just opened is read alone). With no key,
  // the number alone. The next scrape is full whatever the observer saw: the page changes, and the window has not seen this read.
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

  // Presses the element the stamped index names. A disabled control is not pressed (the tablet ignores it too), and nothing is
  // pressed on a tablet that has gone off since the page was read (the press is dropped, never sent to a page nobody sees).
  A.clickElement = function (idx, key) {
    try {
      if (A.isOff()) { A._dirty = true; return 'off'; }
      var e = A.target(idx, key);
      if (!e) return key ? 'stale' : 'missing';
      if (A.isDisabled(e)) return 'unavailable';
      A.press(e);
      return 'ok';
    } catch (err) { return 'error: ' + err.message; }
  };

  // Sets a field, slider or choice: a choice by its option, a switch or check box to on or off, a slider by the native setter with
  // input and change, a text box by typing, a dropdown by its two clicks. Anything else takes no value and says so. The control is
  // read again by the next scrapes (A.settledNotices): a value the tablet did not take is said there. `secret` (true from the window
  // for text typed into a secret box, decided where it was typed) keeps the value out of any notice, and so does any set into a
  // sensitive box, flagged or not. An empty set into a PROTECTED box types nothing: a stored credential the window does not show is
  // never emptied by accident (final review 3, I2 and M3). An account box read in plain (the tablet's Streamer Mode off) shows its
  // value, so the pilot clears it on purpose, as on the tablet itself.
  A.setValue = function (idx, text, secret, key) {
    try {
      if (A.isOff()) { A._dirty = true; return 'off'; }   // nothing is typed into a tablet that has gone off
      var e = A.target(idx, key);
      if (!e) return key ? 'stale' : 'missing';
      var want = String(text == null ? '' : text), res, label, sent = secret === true;
      // Text typed into a secret box goes only into a secret box: one whose index now names anything else (the page was re-stamped
      // between the window's render and this set) types nothing, turns nothing, and says so with no value and no box named.
      if (sent && !A.isSecretBox(e)) { A.refuseSecretSet(); return 'not a secret box'; }
      if (A.isDisabled(e)) return 'unavailable';
      if (A.hasCls(e, 'multi-options') || A.hasCls(e, 'time-compression')) {
        label = A.hasCls(e, 'time-compression') ? 'Time Acceleration' : (A.nearLabel(e) || 'Choice');
        res = A.pickOption(e, want);
      } else if (A.hasCls(e, 'dropdown')) {
        label = A.dropdownParts(e).label;
        res = A.pickDropdown(e, want);
      } else if (A.hasCls(e, 'switch-button') || (e.tagName === 'INPUT' && e.type === 'checkbox')) {
        label = A.hasCls(e, 'switch-button') ? ((e.querySelector('label') ? A.text(e.querySelector('label')) : '') || 'Switch') : A.checkBoxLabel(e);
        var inp = A.hasCls(e, 'switch-button') ? e.querySelector('input') : e;
        if ((inp ? inp.checked : A.hasCls(e, 'active')) !== A.wantOn(want)) A.press(e);
        res = 'ok';
      } else if (e.tagName === 'INPUT' && e.type === 'range') {
        if (!isFinite(parseFloat(want))) return 'not a number';
        var set = Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, 'value').set;
        set.call(e, want);
        e.dispatchEvent(new Event('input', { bubbles: true }));
        e.dispatchEvent(new Event('change', { bubbles: true }));
        label = A.sliderKeyName(A.sliderLabel(e));   // without the figure its label prints ("... per flight: 10%"), which the notice says
        res = 'ok';
      } else if ((e.tagName === 'TEXTAREA' || (e.tagName === 'INPUT' && /^(text|number|search|tel|email|password|)$/i.test(e.type || ''))) && !e.readOnly) {
        label = e.tagName === 'TEXTAREA' ? A.textAreaLabel(e) : A.boxLabel(e);
        // The shell shows a note on one line, so it sends that text back for any edit: the note's own text with its white space
        // collapsed is no change, and nothing is typed (typing would rewrite the line breaks).
        if (e.tagName === 'TEXTAREA' && A.norm(want) === A.norm(e.value)) return 'ok';
        var isBox = e.tagName !== 'TEXTAREA', quiet = sent || (isBox && A.isSensitive(e, label));
        if (want === '' && isBox && A.isSecret(e, label)) return 'secret not emptied';
        A.type(e, want);
        A.watchSet(e, want, label, quiet);
        return 'ok';
      } else return 'not a field';
      if (res === 'ok') A.watchSet(e, want, label, sent);
      return res;
    } catch (err) { return 'error: ' + err.message; }
  };

  // The gate's observer and listeners; a re-injection tears down the ones before it first. A switch's .checked flip writes no
  // attribute, so a capture-phase change/input listener on the document catches what the observer cannot.
  try { if (window.__MSFSBA_A350_EFB_OBS) window.__MSFSBA_A350_EFB_OBS.disconnect(); } catch (e0) {}
  try {
    var oldHandler = window.__MSFSBA_A350_EFB_HANDLER;
    if (oldHandler) {
      document.removeEventListener('change', oldHandler, true);
      document.removeEventListener('input', oldHandler, true);
    }
  } catch (e1) {}
  try {
    A._obs = new MutationObserver(A._markDirty);
    A._obs.observe(document.body, A.OBSERVER_OPTS);
    window.__MSFSBA_A350_EFB_OBS = A._obs;
  } catch (e2) {
    A._obs = null;
    A.FORCE_FULL_EVERY = 1;   // no observer: never gate (slower, never stale)
  }
  try {
    document.addEventListener('change', A._markDirty, true);
    document.addEventListener('input', A._markDirty, true);
    window.__MSFSBA_A350_EFB_HANDLER = A._markDirty;
  } catch (e3) {}

  window.__MSFSBA_A350_EFB = A;
  return A.INSTALLED;
})();
