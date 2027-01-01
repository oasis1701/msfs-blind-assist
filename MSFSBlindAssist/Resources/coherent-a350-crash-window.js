// The aircraft's own crash window: the element <ini-crash-report> in the view of the center upper display unit.
// One expression (ES5): "" when the window is not shown, else the text lines of the shown blocks joined by "\n",
// each whitespace-collapsed and trimmed, in document order, one line per leaf block of text.
(function () {
  var doc = document;
  var win = doc.querySelector('ini-crash-report #CrashWindow') || doc.getElementById('CrashWindow');
  if (!win) return '';

  function style(e) { return window.getComputedStyle(e); }

  // The window is shown only when it is visible, not transparent, displayed, and (when the engine reports
  // layout) has a box. jsdom computes no layout (every box is 0), so the box check applies only when the
  // document's root reports a non-zero box: the real view always does.
  function shown(e) {
    for (var p = e; p && p.nodeType === 1; p = p.parentNode) {
      var ps = style(p);
      if (ps.display === 'none' || ps.visibility === 'hidden' || ps.visibility === 'collapse' || parseFloat(ps.opacity) === 0) return false;
    }
    var s = style(e);
    if (s.visibility !== 'visible') return false;
    if (parseFloat(s.opacity) === 0) return false;
    var root = doc.documentElement.getBoundingClientRect();
    if (root.width > 0 || root.height > 0) {
      var r = e.getBoundingClientRect();
      if (!(r.width > 0 && r.height > 0)) return false;
    }
    return true;
  }
  if (!shown(win)) return '';

  var lines = [];
  function add(t) {
    t = String(t || '').replace(/\s+/g, ' ').replace(/^ | $/g, '');
    if (t) lines.push(t);
  }

  function walk(e) {
    var s = style(e);
    if (s.display === 'none' || s.visibility === 'hidden' || s.visibility === 'collapse') return;
    var tag = e.tagName.toLowerCase();
    if (tag === 'svg' || tag === 'script' || tag === 'style') return;
    var hasElement = false, i;
    for (i = 0; i < e.childNodes.length; i++) if (e.childNodes[i].nodeType === 1) { hasElement = true; break; }
    if (!hasElement) { add(e.textContent); return; }
    for (i = 0; i < e.childNodes.length; i++) {
      var c = e.childNodes[i];
      if (c.nodeType === 1) walk(c);
      else if (c.nodeType === 3) add(c.nodeValue);
    }
  }
  walk(win);
  return lines.join('\n');
})()
