// MSFS Blind Assist: reader and answer script for GSX's handler dialogs.
//
// Runs inside GSX's own dialog page (Coherent page "GSX", .../FSDT_GSX_Windows/FSDT_GSX_Dialog.html),
// which is listed by the sim's debugger only while a dialog is open. GSX draws there what an
// airport or aircraft profile asks through messageBox, inputBox, choiceBox and progressBar. No
// screen reader sees the page, and GSX's Remote API does not publish it.
//
// Evaluated on every call by CoherentGsxDialogClient (one-shot, GDLG-1): it defines
// window.__MSFSBA_GSX_DIALOG again each time and installs nothing else: no listener, no timer,
// no change to the page until answer() is called.
//
//   read()   -> JSON string. {"present":false} | the dialog | {"present":true,"unreadable":true,...}
//               | {"error":...}. Changes nothing and focuses nothing.
//   answer(n, text, answer, choice, values) -> JSON string. {"ok":true,"route":...} |
//               {"ok":false,"why":"gone"|"changed"|"no-button"|"error"}.
//
// Rules (.claude/rules/gsx-dialogs.md):
//   GDLG-2  never focus a GSX input: focus hands the pilot's keyboard to the sim. Write .value only.
//   GDLG-3  answer() re-checks the dialog number and the message before it writes anything; a
//           mismatch is refused, never applied to the dialog now showing.
//   GDLG-4  a layout this script does not understand is reported as unreadable, never guessed at,
//           and never answered.
//
// ES5 only: the page runs in the sim's Coherent GT engine.
(function () {
  'use strict';

  var MAX_CHARS = 4000;

  function panel() { return document.querySelector('ingamepanel-gsx-dialog'); }

  function layoutOf(el) {
    return el.layoutHost || el.querySelector('[data-gsx-layout]') || el;
  }

  function list(nodes) { return Array.prototype.slice.call(nodes || []); }

  function trim(s) { return String(s === null || s === undefined ? '' : s).replace(/^\s+|\s+$/g, ''); }

  function hasClass(node, name) {
    var cls = node.getAttribute ? node.getAttribute('class') : '';
    return (' ' + (cls || '') + ' ').indexOf(' ' + name + ' ') >= 0;
  }

  function closestWithClass(node, name, stopAt) {
    for (var cur = node.parentNode; cur && cur !== stopAt && cur.nodeType === 1; cur = cur.parentNode) {
      if (hasClass(cur, name)) return cur;
    }
    return null;
  }

  function intAttr(node, name) { return parseInt(node.getAttribute(name), 10); }

  // The layout's text the way a reader would meet it: one line per text node, in page order.
  function plainText(host) {
    var parts = [];
    (function walk(node) {
      for (var child = node.firstChild; child; child = child.nextSibling) {
        if (child.nodeType === 3) {
          var t = trim(child.nodeValue);
          if (t) parts.push(t);
        } else if (child.nodeType === 1) {
          var tag = String(child.nodeName).toLowerCase();
          if (tag !== 'svg' && tag !== 'script' && tag !== 'style') walk(child);
        }
      }
    })(host);
    return parts.join('\n').slice(0, MAX_CHARS);
  }

  // The layout's markup for the log, without icons and without anything typed or prefilled.
  function safeHtml(host) {
    var copy = host.cloneNode(true);
    list(copy.querySelectorAll('svg')).forEach(function (svg) { svg.parentNode.removeChild(svg); });
    list(copy.querySelectorAll('input, textarea')).forEach(function (input) {
      input.removeAttribute('value');
      if (String(input.nodeName).toLowerCase() === 'textarea') input.textContent = '';
    });
    return String(copy.innerHTML).slice(0, MAX_CHARS);
  }

  function sortedInputs(host) {
    return list(host.querySelectorAll('.gsx-dialog-input')).sort(function (a, b) {
      return intAttr(a, 'data-index') - intAttr(b, 'data-index');
    });
  }

  function caption(el) {
    var ui = el.querySelector('ingame-ui') || document.querySelector('ingame-ui');
    return (ui && trim(ui.getAttribute('title'))) || 'GSX';
  }

  function clampPercent(value) {
    if (typeof value !== 'number' || isNaN(value)) return 0;
    return Math.max(0, Math.min(100, Math.round(value)));
  }

  // What GSX painted wins; with no number painted, what GSX would compute from its own record
  // (FSDT_GSX_Dialog.js _showProgress), and only when that record is this dialog's.
  function percentOf(el, gaugeText) {
    var painted = gaugeText ? /-?\d+/.exec(String(gaugeText.textContent)) : null;
    if (painted) return clampPercent(parseInt(painted[0], 10));
    var p = el.progress;
    if (!p || !el.dialog || p.n !== el.dialog.n) return 0;
    return clampPercent((p.value / Math.max(1, p.max)) * 100);
  }

  function read() {
    try {
      var el = panel();
      if (!el || !el.dialog) return JSON.stringify({ present: false });
      var host = layoutOf(el);
      var textEl = host.querySelector('#gsxDlgText');
      var gaugeFill = host.querySelector('#gsxDlgGaugeFill');
      var gaugeText = host.querySelector('#gsxDlgGaugeText');
      var hasGauge = !!(gaugeFill || gaugeText);
      var understood = !!textEl;

      var buttons = list(host.querySelectorAll('[data-answer]')).map(function (b) {
        var label = b.querySelector('.gsx-icon-label');
        return { answer: String(b.getAttribute('data-answer')), text: trim((label || b).textContent) };
      });
      if (buttons.length === 0 && !hasGauge) understood = false;

      var fieldChoice = typeof el.choice === 'number' && !isNaN(el.choice) ? el.choice : null;
      var choices = list(host.querySelectorAll('.gsx-prompt-choice')).map(function (row) {
        var index = intAttr(row, 'data-choice');
        if (isNaN(index)) understood = false;
        return { index: index, text: trim(row.textContent),
          selected: fieldChoice === null ? hasClass(row, 'gsx-on') : fieldChoice === index };
      });

      var inputs = sortedInputs(host).map(function (input) {
        var index = intAttr(input, 'data-index');
        if (isNaN(index)) understood = false;
        var field = closestWithClass(input, 'gsx-dialog-field', host);
        var label = field ? field.querySelector('.gsx-dialog-label') : null;
        return { index: index, label: label ? trim(label.textContent) : '',
          value: String(input.value === null || input.value === undefined ? '' : input.value) };
      });

      var plain = plainText(host);
      if (!understood) {
        return JSON.stringify({ present: true, unreadable: true, plain: plain, html: safeHtml(host) });
      }
      return JSON.stringify({
        present: true,
        n: el.dialog.n,
        caption: caption(el),
        text: String(textEl.textContent),
        choices: choices,
        inputs: inputs,
        buttons: buttons,
        progress: hasGauge ? { percent: percentOf(el, gaugeText) } : null,
        plain: plain
      });
    } catch (e) {
      return JSON.stringify({ error: String(e && e.message ? e.message : e) });
    }
  }

  function refuse(why, detail) {
    var r = { ok: false, why: why };
    if (detail !== undefined) r.detail = detail;
    return JSON.stringify(r);
  }

  function answer(n, text, answerName, choice, values) {
    try {
      var el = panel();
      if (!el || !el.dialog) return refuse('gone');
      // GDLG-3: every check comes before the first write.
      if (el.dialog.n !== n) return refuse('changed');
      var host = layoutOf(el);
      if (text !== null && text !== undefined) {
        var textEl = host.querySelector('#gsxDlgText');
        if (!textEl || String(textEl.textContent) !== text) return refuse('changed');
      }
      var button = null;
      list(host.querySelectorAll('[data-answer]')).forEach(function (b) {
        if (!button && b.getAttribute('data-answer') === answerName) button = b;
      });
      if (!button) return refuse('no-button');
      var inputs = sortedInputs(host);
      var typed = values && typeof values.length === 'number' ? values : [];
      if (typed.length > inputs.length) return refuse('changed');

      if (typeof choice === 'number' && !isNaN(choice)) {
        el.choice = choice;
        if (typeof el._showChoice === 'function') el._showChoice();
      }
      // GDLG-2: .value only, never focus().
      for (var i = 0; i < typed.length; i++) {
        if (typed[i] !== null && typed[i] !== undefined) inputs[i].value = String(typed[i]);
      }

      if (typeof el._answer === 'function') {
        el._answer(answerName);
        return JSON.stringify({ ok: true, route: '_answer' });
      }
      // GSX's window answers a mousedown on a [data-act] control (FSDT_GSX_Window.js).
      var ev;
      if (typeof MouseEvent === 'function') {
        ev = new MouseEvent('mousedown', { bubbles: true, cancelable: true });
      } else {
        ev = document.createEvent('MouseEvents');
        ev.initMouseEvent('mousedown', true, true, window, 1, 0, 0, 0, 0, false, false, false, false, 0, null);
      }
      button.dispatchEvent(ev);
      return JSON.stringify({ ok: true, route: 'mousedown' });
    } catch (e) {
      return refuse('error', String(e && e.message ? e.message : e));
    }
  }

  window.__MSFSBA_GSX_DIALOG = { read: read, answer: answer };
})();
