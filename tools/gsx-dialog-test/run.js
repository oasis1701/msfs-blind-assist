'use strict';
const fs = require('fs');
const path = require('path');
const { JSDOM } = require('jsdom');

const AGENT = path.join(__dirname, '..', '..', 'MSFSBlindAssist', 'Resources', 'coherent-gsx-dialog-agent.js');

// Load a fixture and the real agent into jsdom. A fixture is GSX's dialog page from its custom
// element down, captured in the sim through the debugger (the element's outerHTML, svg icons
// dropped); each fixture's first line says where and when. jsdom does not know the element,
// so the parts of GSX's page code the agent meets are put on it here: the fields, and _showChoice
// and _answer TRANSCRIBED from GSX's FSDT_GSX_Dialog.js (files of 2026-12-03). _answer records
// what it would send over GSX's bus in window.__sent. This pins the AGENT, not GSX: a change to
// GSX's page has to be re-transcribed here and checked against the agent.
// fields: { dialog, choice, progress } as GSX's bus would have set them.
function load(fixtureName, fields) {
  const html = fs.readFileSync(path.join(__dirname, 'fixtures', fixtureName + '.html'), 'utf8');
  const dom = new JSDOM('<!DOCTYPE html><html><body>' + html + '</body></html>');
  const { window } = dom;
  const doc = window.document;
  // window.eval resolves bare identifiers against the Node global (a jsdom quirk).
  global.window = window; global.document = doc; global.MouseEvent = window.MouseEvent;

  const el = doc.querySelector('ingamepanel-gsx-dialog');
  const f = fields || {};
  el.layoutHost = el.querySelector('[data-gsx-layout]');
  el.dialog = f.dialog === undefined ? null : f.dialog;
  el.choice = f.choice === undefined ? null : f.choice;
  el.progress = f.progress === undefined ? null : f.progress;
  el.inputs = Array.prototype.slice.call(el.layoutHost.querySelectorAll('.gsx-dialog-input'));
  window.__sent = [];
  window.__focuses = 0;
  for (const input of el.inputs) input.addEventListener('focus', () => window.__focuses++);

  el._showChoice = function () {
    if (!this.layoutHost) return;
    Array.prototype.forEach.call(this.layoutHost.querySelectorAll('.gsx-prompt-choice'), (row) => {
      row.classList.toggle('gsx-on', parseInt(row.getAttribute('data-choice'), 10) === this.choice);
    });
  };
  const gsxAnswer = function (answer) {
    if (!this.dialog || !answer) return;
    if (this.layoutHost && !this.layoutHost.querySelector('[data-answer="' + answer + '"]')) return;
    const values = this.inputs.slice().sort((a, b) => parseInt(a.getAttribute('data-index'), 10) -
      parseInt(b.getAttribute('data-index'), 10)).map((input) => input.value);
    window.__sent.push({ n: this.dialog.n, answer: answer, values: values,
      choice: typeof this.choice === 'number' && !isNaN(this.choice) ? this.choice : null });
  };
  el._answer = gsxAnswer;
  // GSX's window base class routes a mousedown on a [data-act] control to its action.
  el.layoutHost.addEventListener('mousedown', (e) => {
    const control = e.target && e.target.closest ? e.target.closest('[data-act]') : null;
    if (control && control.getAttribute('data-act') === 'dialog.answer') gsxAnswer.call(el, control.getAttribute('data-answer'));
  });

  window.eval(fs.readFileSync(AGENT, 'utf8'));
  return { window, document: doc, el, A: window.__MSFSBA_GSX_DIALOG };
}

module.exports = { load };

// `node run.js <fixture>` prints what the agent reads from a fixture, for writing a test.
if (require.main === module) {
  const { A } = load(process.argv[2], { dialog: { n: 1, choice: 0 }, choice: 0 });
  console.log(JSON.stringify(JSON.parse(A.read()), null, 2));
}
