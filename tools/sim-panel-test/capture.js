// Fixture capture for MSFS 2024's own toolbar and its panels (Coherent pages on
// coui://html_UI/Global/Panel.html). Run inside a page; it returns the page's markup as a jsdom
// fixture with the live state baked in. Read-only: it presses, focuses and changes nothing.
//
// On every element:
//   class, id, name, resource-path, type, placeholder, disabled, icon, text, title, subtitle,
//   data-virtual-list-index
//                        kept attributes (icon: an icon button's image URL, the only thing that
//                        tells some of them apart; text, title, subtitle: a part's own translation
//                        key, which tells two parts of one name apart in any language;
//                        data-virtual-list-index: which row of a virtual list a DOM row is)
//   data-vis="1"         the element is rendered (no attribute = hidden)
//   data-rect="t,l,r,b"  its live bounding box
//   data-m               JSON of the manipulator's own data: strings (cut at 200 characters), numbers
//                        and booleans, and its arrays and objects of such values up to four
//                        levels deep (a slider's `calculator`, a dropdown's choices in
//                        `m_virtualFetcher.m_arrayData[i].payload`). Functions, DOM nodes, maps,
//                        sets, promises and null are left out (null inside an array); an object
//                        left with nothing is left out; so is the framework's plumbing (NOISE
//                        below), which says nothing about a control. Plus the primitive values of
//                        the accessors (getters) on its prototype chain, up to but not including
//                        Object.prototype; an own value wins on a name clash
//   data-flags           JSON of el.visualFlags
//   data-traits          the keys of el.traits, comma-joined
//   data-d               JSON of el.manipulator.getData(), where that function exists
//   data-o               JSON of the primitive values of el.m_options, where an element has one
//                        (ui-input: type, min, max, step)
//   data-total           on a virtual list (an element with getTotalDataSize()): the rows it holds,
//                        which can be more than the rows in the DOM
//   data-panel-id        on ui-panel: m_panelInfos.panelID
// Inputs carry their LIVE value/checked as attributes. svg, script, style and canvas are emptied.
// tools/sim-panel-test/run.js restores all of it. ES5: Coherent GT.
//
//   pwsh -File tools/coherent-eval.ps1 -Title Toolbar -ExprFile tools/sim-panel-test/capture.js > out.txt
// then keep the last line of out.txt as fixtures/<page>.html. A panel's page is named by -PageId
// (its title is the panel's shown name; "Toolbar" also matches "Custom Toolbar").
(function () {
  try {
    var MAX = 200;
    var MAX_ITEMS = 200;
    var DEPTH = 4;
    var SKIP = {};
    // Properties that hold the framework's own plumbing (focus navigation, load promises, drag
    // handling, the spawners of child parts): left out wherever they hold an object or an array.
    var NOISE = { navigation: 1, refLoadingPromise: 1, storeWatcherIds: 1, m_traitDraggableHandler: 1, TriggersComponent: 1,
      ChildrenContainer: 1, flightConditionsSingleton: 1, eventHandler: 1, m_visualStates: 1 };
    function noise(name, v) {
      return v !== null && typeof v === 'object' && (NOISE[name] === 1 || /spawner$/i.test(name));
    }
    function hidden(el) {
      var r = el.getBoundingClientRect();
      if (r.width <= 0 && r.height <= 0) return true;
      var st = window.getComputedStyle(el);
      return !st || st.display === 'none' || st.visibility === 'hidden' || st.opacity === '0';
    }
    function esc(s) {
      return String(s).replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;').replace(/"/g, '&quot;');
    }
    function prim(v) {
      var t = typeof v;
      if (t === 'string') return { ok: true, v: v.length > MAX ? v.slice(0, MAX) : v };
      if (t === 'number' || t === 'boolean') return { ok: true, v: v };
      return { ok: false };
    }
    // A bounded copy of a value: a primitive, or an array or object of such copies, `depth`
    // container levels deep. Only data properties are read: an accessor is never called here.
    function snap(v, depth) {
      var p = prim(v);
      if (p.ok) return p.v;
      if (v === null || typeof v !== 'object' || v === window || v.nodeType || depth <= 0) return SKIP;
      var i, s;
      if (Object.prototype.toString.call(v) === '[object Array]') {
        var arr = [];
        for (i = 0; i < v.length && i < MAX_ITEMS; i++) {
          s = snap(v[i], depth - 1);
          arr.push(s === SKIP ? null : s);
        }
        return arr;
      }
      if (Object.prototype.toString.call(v) !== '[object Object]') return SKIP;
      var out = {};
      var any = false;
      var names = Object.getOwnPropertyNames(v);
      for (i = 0; i < names.length && i < MAX_ITEMS; i++) {
        var d = Object.getOwnPropertyDescriptor(v, names[i]);
        if (!d || !('value' in d) || noise(names[i], d.value)) continue;
        s = snap(d.value, depth - 1);
        if (s !== SKIP) { out[names[i]] = s; any = true; }
      }
      return any ? out : SKIP;
    }
    // Own data properties first, then every accessor from the object itself up the prototype
    // chain. A getter is read inside try/catch; a method is never called (a data property on a
    // prototype is skipped, whatever it holds).
    function manip(m) {
      var out = {};
      var seen = {};
      var names, i, d, p, s;
      names = Object.getOwnPropertyNames(m);
      for (i = 0; i < names.length; i++) {
        d = Object.getOwnPropertyDescriptor(m, names[i]);
        if (!d || !('value' in d) || noise(names[i], d.value)) continue;
        s = snap(d.value, DEPTH);
        if (s !== SKIP) { out[names[i]] = s; seen[names[i]] = true; }
      }
      for (var o = m; o && o !== Object.prototype; o = Object.getPrototypeOf(o)) {
        names = Object.getOwnPropertyNames(o);
        for (i = 0; i < names.length; i++) {
          if (seen[names[i]]) continue;
          d = Object.getOwnPropertyDescriptor(o, names[i]);
          if (!d || typeof d.get !== 'function') continue;
          seen[names[i]] = true;
          try {
            p = prim(d.get.call(m));
            if (p.ok) out[names[i]] = p.v;
          } catch (e) { /* a getter that throws is left out */ }
        }
      }
      return out;
    }
    function json(f) {
      try { var s = JSON.stringify(f()); return s === undefined ? null : s; } catch (e) { return null; }
    }
    function attrs(el, visible) {
      var out = '';
      var keep = ['class', 'id', 'name', 'resource-path', 'type', 'placeholder', 'disabled', 'icon', 'text', 'title', 'subtitle', 'data-virtual-list-index'];
      for (var i = 0; i < keep.length; i++) {
        var v = el.getAttribute(keep[i]);
        if (v !== null && (v !== '' || keep[i] === 'disabled')) out += ' ' + keep[i] + '="' + esc(v) + '"';
      }
      if (el.tagName === 'INPUT' || el.tagName === 'TEXTAREA' || el.tagName === 'SELECT') {
        out += ' value="' + esc(el.value == null ? '' : el.value) + '"';
        if (el.checked) out += ' checked';
      }
      if (visible) {
        var r = el.getBoundingClientRect();
        out += ' data-vis="1" data-rect="' + Math.round(r.top) + ',' + Math.round(r.left) + ',' + Math.round(r.right) + ',' + Math.round(r.bottom) + '"';
      }
      var m = el.manipulator;
      if (m && typeof m === 'object') {
        var mj = json(function () { return manip(m); });
        if (mj !== null) out += ' data-m="' + esc(mj) + '"';
        if (typeof m.getData === 'function') {
          var dj = json(function () { return m.getData(); });
          if (dj !== null) out += ' data-d="' + esc(dj) + '"';
        }
      }
      if (el.visualFlags && typeof el.visualFlags === 'object') {
        var fj = json(function () { return el.visualFlags; });
        if (fj !== null) out += ' data-flags="' + esc(fj) + '"';
      }
      if (el.traits && typeof el.traits === 'object') {
        var tk = Object.keys(el.traits);
        if (tk.length) out += ' data-traits="' + esc(tk.join(',')) + '"';
      }
      if (el.m_options && typeof el.m_options === 'object') {
        var oj = json(function () { var s = snap(el.m_options, 1); return s === SKIP ? {} : s; });
        if (oj !== null) out += ' data-o="' + esc(oj) + '"';
      }
      if (typeof el.getTotalDataSize === 'function') {
        var total = null;
        try { total = el.getTotalDataSize(); } catch (e) { total = null; }
        if (typeof total === 'number') out += ' data-total="' + total + '"';
      }
      if (el.tagName === 'UI-PANEL' && el.m_panelInfos && el.m_panelInfos.panelID != null) {
        out += ' data-panel-id="' + esc(el.m_panelInfos.panelID) + '"';
      }
      return out;
    }
    function ser(el, hiddenAbove) {
      var tag = el.tagName.toLowerCase();
      var visible = !hiddenAbove && !hidden(el);
      if (tag === 'svg' || tag === 'script' || tag === 'style' || tag === 'canvas') {
        return '<' + tag + attrs(el, visible) + '></' + tag + '>';
      }
      var s = '<' + tag + attrs(el, visible) + '>';
      for (var i = 0; i < el.childNodes.length; i++) {
        var n = el.childNodes[i];
        if (n.nodeType === 3) s += esc(n.nodeValue);
        else if (n.nodeType === 1) s += ser(n, !visible);
      }
      if (tag === 'input' || tag === 'img' || tag === 'br') return s;
      return s + '</' + tag + '>';
    }
    var root = document.querySelector('ui-panel') || document.body;
    return ser(root, false);
  } catch (e) {
    return 'ERR ' + e + ' ' + (e && e.stack);
  }
})()
