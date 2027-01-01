'use strict';
const { test } = require('node:test');
const assert = require('node:assert');
const { load } = require('./run');

function read(fixture, fields, mutate) {
  const ctx = load(fixture, fields);
  if (mutate) mutate(ctx);
  return JSON.parse(ctx.A.read());
}

test('the live EGLL choice dialog reads in full', () => {
  const r = read('choice-egll', { dialog: { n: 1, choice: 0 }, choice: 0 });
  assert.equal(r.present, true);
  assert.equal(r.n, 1);
  assert.equal(r.caption, 'iniBuilds EGLL London Heathrow - GSX Profile');
  assert.ok(r.text.startsWith('WELCOME TO iniBuilds EGLL London Heathrow!\n\nNEW FEATURE:'), r.text.slice(0, 80));
  assert.ok(r.text.endsWith('with this feature.'));
  assert.deepStrictEqual(r.choices, [
    { index: 0, text: 'AUTOMATIC (RECOMMENDED)', selected: true },
    { index: 1, text: 'MANUAL', selected: false }]);
  assert.deepStrictEqual(r.buttons, [{ answer: 'ok', text: 'OK' }, { answer: 'cancel', text: 'Cancel' }]);
  assert.deepStrictEqual(r.inputs, []);
  assert.equal(r.progress, null);
  assert.equal(r.unreadable, undefined);
});

test('the selected choice follows the element field, not the painted class', () => {
  // The fixture paints choice 0; the field says 1 (the pilot of a second screen clicked it).
  const r = read('choice-egll', { dialog: { n: 1, choice: 0 }, choice: 1 });
  assert.deepStrictEqual(r.choices.map((c) => c.selected), [false, true]);
});

test('with no choice field the painted class decides', () => {
  const r = read('choice-egll', { dialog: { n: 1 }, choice: null });
  assert.deepStrictEqual(r.choices.map((c) => c.selected), [true, false]);
});

// The fields GSX's page held when each live fixture was captured (2026-12-09).
const INPUT_THREE = { dialog: { n: 7, choice: null } };
const PROGRESS = { dialog: { n: 9, choice: null }, progress: { n: 9, value: 20, max: 50, text: 'Phase two of two' } };
const PROGRESS_NO_CANCEL = { dialog: { n: 10, choice: null }, progress: { n: 10, value: 25, max: 100, text: 'No Cancel button here' } };

test('the four live message boxes read with their own buttons', () => {
  const ok = read('message-ok', { dialog: { n: 1, choice: null } });
  assert.equal(ok.caption, 'MSFSBA TEST 1 - message OK');
  assert.equal(ok.text, 'One button only.\nThis is the second line.');
  assert.deepStrictEqual(ok.buttons, [{ answer: 'ok', text: 'OK' }]);
  // The page's own header (its title, its minimize and close buttons) is not the dialog.
  assert.equal(ok.plain, 'One button only.\nThis is the second line.\nOK');

  const okCancel = read('message-ok-cancel', { dialog: { n: 2, choice: null } });
  assert.equal(okCancel.text, 'Fuel < 5000 kg & rising? "Quoted" text, 50 % done.');
  assert.deepStrictEqual(okCancel.buttons, [{ answer: 'ok', text: 'OK' }, { answer: 'cancel', text: 'Cancel' }]);

  const yesNo = read('message-yes-no', { dialog: { n: 3, choice: null } });
  assert.equal(yesNo.text, 'Apply de-icing?');
  assert.deepStrictEqual(yesNo.buttons, [{ answer: 'yes', text: 'Yes' }, { answer: 'no', text: 'No' }]);

  const yesNoCancel = read('message-yes-no-cancel', { dialog: { n: 4, choice: null } });
  assert.equal(yesNoCancel.text, 'Save the changes?\n\nThird line, after an empty one.');
  assert.deepStrictEqual(yesNoCancel.buttons,
    [{ answer: 'yes', text: 'Yes' }, { answer: 'no', text: 'No' }, { answer: 'cancel', text: 'Cancel' }]);
  for (const r of [ok, okCancel, yesNo, yesNoCancel]) {
    assert.equal(r.unreadable, undefined);
    assert.deepStrictEqual(r.choices, []);
    assert.deepStrictEqual(r.inputs, []);
    assert.equal(r.progress, null);
  }
});

test('a message box a script gave no caption is titled GSX by GSX itself', () => {
  const r = read('message-no-caption', { dialog: { n: 5, choice: null } });
  assert.equal(r.caption, 'GSX');
  assert.equal(r.text, 'MSFSBA TEST 5 - no caption and no icon given.');
});

test('a single text field has no label of its own', () => {
  const r = read('input-one', { dialog: { n: 6, choice: null } });
  assert.equal(r.text, 'Enter fuel amount (kg):');
  assert.deepStrictEqual(r.inputs, [{ index: 0, label: '', value: '15000' }]);
  assert.deepStrictEqual(r.buttons, [{ answer: 'ok', text: 'OK' }, { answer: 'cancel', text: 'Cancel' }]);
});

test('the live three-way choice reads its default row', () => {
  const r = read('choice-three', { dialog: { n: 8, choice: 1 }, choice: 1 });
  assert.equal(r.caption, 'MSFSBA TEST 8 - choice of three');
  assert.equal(r.text, 'Select pushback type:');
  assert.deepStrictEqual(r.choices, [
    { index: 0, text: 'Any', selected: false },
    { index: 1, text: 'Towbar', selected: true },
    { index: 2, text: 'Towbarless', selected: false }]);
});

test('inputs come in data-index order with their labels and values', () => {
  // GSX paints them in order; the reader must not depend on that, so the last field is moved first.
  const r = read('input-three', INPUT_THREE, ({ document }) => {
    const fields = document.querySelectorAll('.gsx-dialog-field');
    fields[0].parentNode.insertBefore(fields[2], fields[0]);
  });
  assert.deepStrictEqual(r.inputs, [
    { index: 0, label: 'Callsign', value: 'DAL123' },
    { index: 1, label: 'Gate', value: '' },
    { index: 2, label: 'Fuel (kg)', value: '15000' }]);
  assert.equal(r.caption, 'MSFSBA TEST 7 - input three fields');
  assert.equal(r.text, 'Enter flight details:');
});

test('an input reads the value typed since, not the attribute', () => {
  const r = read('input-three', INPUT_THREE, ({ document }) => {
    document.querySelector('[data-index="1"]').value = 'B12';
  });
  assert.equal(r.inputs[1].value, 'B12');
});

test('a progress bar reads its percent and its Cancel button', () => {
  const r = read('progress', PROGRESS);
  assert.deepStrictEqual(r.progress, { percent: 40 });
  assert.deepStrictEqual(r.buttons, [{ answer: 'cancel', text: 'Cancel' }]);
  assert.equal(r.text, 'Phase two of two');
  assert.equal(r.caption, 'MSFSBA TEST 9 - progress with Cancel');
});

test('a progress bar without a Cancel button is still understood', () => {
  // Live: GSX keeps the button row and leaves it empty.
  const r = read('progress-no-cancel', PROGRESS_NO_CANCEL);
  assert.equal(r.unreadable, undefined);
  assert.deepStrictEqual(r.buttons, []);
  assert.deepStrictEqual(r.progress, { percent: 25 });
  assert.equal(r.text, 'No Cancel button here');
  // And with no button row at all.
  const bare = read('progress-no-cancel', PROGRESS_NO_CANCEL, ({ document }) => {
    document.querySelector('.gsx-prompt-buttons').remove();
  });
  assert.equal(bare.unreadable, undefined);
  assert.deepStrictEqual(bare.progress, { percent: 25 });
});

test('progress percent is clamped', () => {
  const gauge = (text) => ({ document }) => { document.querySelector('#gsxDlgGaugeText').textContent = text; };
  const bare = { dialog: { n: 9 } };
  assert.equal(read('progress', bare, gauge('250 %')).progress.percent, 100);
  assert.equal(read('progress', bare, gauge('-3 %')).progress.percent, 0);
  // No number painted: the element's own progress field decides, as GSX computes it.
  assert.equal(read('progress', { dialog: { n: 9 }, progress: { n: 9, value: 1, max: 0 } }, gauge('NaN %')).progress.percent, 100);
  assert.equal(read('progress', { dialog: { n: 9 }, progress: { n: 9, value: 25, max: 50 } }, gauge('')).progress.percent, 50);
  assert.equal(read('progress', bare, gauge('NaN %')).progress.percent, 0);
  // A progress record of ANOTHER dialog is not this one's.
  assert.equal(read('progress', { dialog: { n: 9 }, progress: { n: 8, value: 9, max: 10 } }, gauge('')).progress.percent, 0);
});

test('a missing title falls back to GSX', () => {
  const r = read('message-ok-cancel', { dialog: { n: 2 } }, ({ document }) => {
    document.querySelector('ingame-ui').removeAttribute('title');
  });
  assert.equal(r.caption, 'GSX');
});

test('no dialog field means not present', () => {
  assert.deepStrictEqual(read('message-ok-cancel', { dialog: null }), { present: false });
});

test('no dialog element means not present', () => {
  const r = read('message-ok-cancel', { dialog: { n: 2 } }, ({ el }) => el.remove());
  assert.deepStrictEqual(r, { present: false });
});

test('a layout with no message is unreadable and carries its plain text', () => {
  const r = read('message-ok-cancel', { dialog: { n: 2 } }, ({ document }) => {
    document.querySelector('#gsxDlgText').removeAttribute('id');
  });
  assert.equal(r.present, true);
  assert.equal(r.unreadable, true);
  assert.ok(r.plain.includes('Fuel < 5000 kg & rising?'));
  assert.ok(r.plain.includes('OK'));
});

test('a message with no button and no gauge is unreadable', () => {
  const r = read('message-ok-cancel', { dialog: { n: 2 } }, ({ document }) => {
    document.querySelector('.gsx-prompt-buttons').remove();
  });
  assert.equal(r.unreadable, true);
});

test('a choice row GSX gave no number is not understood', () => {
  const r = read('choice-egll', { dialog: { n: 1, choice: 0 }, choice: 0 }, ({ document }) => {
    document.querySelector('[data-choice="1"]').removeAttribute('data-choice');
  });
  assert.equal(r.unreadable, true);
  assert.ok(r.plain.includes('MANUAL'));
});

test('a text field GSX gave no number is not understood', () => {
  const r = read('input-three', INPUT_THREE, ({ document }) => {
    document.querySelector('[data-index="1"]').removeAttribute('data-index');
  });
  assert.equal(r.unreadable, true);
});

test('a dialog whose number is not a whole number is not understood', () => {
  // The answer is refused unless the number matches, and the app reads a number that is not a
  // whole one as 0: such a dialog would open a window that can never be answered.
  for (const n of ['3', undefined, null, 2.5, NaN, Infinity]) {
    const r = read('message-ok-cancel', { dialog: { n: n } });
    assert.equal(r.unreadable, true, String(n));
    assert.equal(r.n, undefined, String(n));
    assert.ok(r.plain.includes('OK'), String(n));
  }
  assert.equal(read('message-ok-cancel', { dialog: { n: 0 } }).n, 0);
});

test('unreadable html carries no input value', () => {
  const r = read('input-three', INPUT_THREE, ({ document }) => {
    document.querySelector('#gsxDlgText').removeAttribute('id');
    document.querySelector('[data-index="1"]').value = 'TYPED-SECRET';
  });
  assert.equal(r.unreadable, true);
  assert.ok(r.html.includes('gsx-dialog-input'));
  assert.ok(!r.html.includes('DAL123'), 'a default value is still a value');
  assert.ok(!r.html.includes('TYPED-SECRET'));
  assert.ok(r.html.length <= 4000);
});

test('read never focuses anything, and changes nothing while no field has the cursor', () => {
  const ctx = load('input-three', INPUT_THREE);
  const before = ctx.el.outerHTML;
  ctx.A.read();
  assert.equal(ctx.window.__focuses, 0);
  assert.equal(ctx.document.activeElement, ctx.document.body);
  assert.equal(ctx.el.outerHTML, before);
});

// GDLG-12: GSX puts the cursor in its own first text field, and with the cursor there a key
// pressed in the simulator goes into that field. The reader takes the cursor off, once, and
// only in a dialog's first seconds.
const INPUT_ONE = { dialog: { n: 6, choice: null } };

// The reader notes when it first read a dialog; this moves that moment into the past.
function secondsPass(ctx, seconds) {
  ctx.el.__msfsbaCursor.since -= seconds * 1000;
}

// What GSX does by itself when a text entry appears: focus() on a field.
function gsxFocuses(ctx, index) {
  const input = ctx.document.querySelector('[data-index="' + index + '"]');
  input.focus();
  assert.equal(ctx.document.activeElement, input);
  return input;
}

test('the first read takes the cursor off the text field GSX focused', () => {
  const ctx = load('input-one', INPUT_ONE);
  const input = gsxFocuses(ctx, 0);
  let blurs = 0;
  // GSX's own blur handler hangs here: it is what gives the simulator its keys back.
  input.addEventListener('blur', () => blurs++);
  const before = ctx.el.outerHTML;

  const r = JSON.parse(ctx.A.read());

  assert.equal(r.cursorOff, true);
  assert.equal(ctx.document.activeElement, ctx.document.body);
  assert.equal(blurs, 1);
  assert.equal(r.inputs[0].value, '15000');
  assert.equal(input.value, '15000');
  assert.equal(ctx.el.outerHTML, before);
  assert.equal(ctx.window.__focuses, 1, 'the only focus is the one GSX made');
});

test('the cursor is taken off once: a later click on the field is left alone', () => {
  const ctx = load('input-one', INPUT_ONE);
  gsxFocuses(ctx, 0);
  assert.equal(JSON.parse(ctx.A.read()).cursorOff, true);

  // A sighted user clicks GSX's own field to type there.
  const input = gsxFocuses(ctx, 0);
  const r = JSON.parse(ctx.A.read());

  assert.equal(ctx.document.activeElement, input);
  assert.equal(r.n, 6);
});

test('once the cursor was taken off, every read of that dialog says so', () => {
  // The read that took it off can be lost on its way back; the next one still carries the flag.
  const ctx = load('input-one', INPUT_ONE);
  gsxFocuses(ctx, 0);
  assert.equal(JSON.parse(ctx.A.read()).cursorOff, true);

  assert.equal(JSON.parse(ctx.A.read()).cursorOff, true);
  secondsPass(ctx, 60);
  assert.equal(JSON.parse(ctx.A.read()).cursorOff, true);
  assert.equal(ctx.window.__focuses, 1);
});

test('a field that gets the cursor after a dialog\'s first seconds keeps it', () => {
  // GSX did not put the cursor there, so nothing was taken off. Seconds later someone clicks
  // the field to type in GSX's own panel: that is theirs.
  const ctx = load('input-one', INPUT_ONE);
  assert.equal(JSON.parse(ctx.A.read()).cursorOff, undefined);
  secondsPass(ctx, 4);

  const input = gsxFocuses(ctx, 0);
  const r = JSON.parse(ctx.A.read());

  assert.equal(r.cursorOff, undefined);
  assert.equal(ctx.document.activeElement, input);
  assert.equal(JSON.parse(ctx.A.read()).cursorOff, undefined);
  assert.equal(ctx.document.activeElement, input);
});

test('a field GSX focuses only after the first read still loses the cursor', () => {
  const ctx = load('input-one', INPUT_ONE);
  assert.equal(JSON.parse(ctx.A.read()).cursorOff, undefined);

  gsxFocuses(ctx, 0);

  assert.equal(JSON.parse(ctx.A.read()).cursorOff, true);
  assert.equal(ctx.document.activeElement, ctx.document.body);
});

test('the cursor is taken off whichever field has it', () => {
  const ctx = load('input-three', INPUT_THREE);
  gsxFocuses(ctx, 2);

  assert.equal(JSON.parse(ctx.A.read()).cursorOff, true);
  assert.equal(ctx.document.activeElement, ctx.document.body);
});

test('the next dialog on the same page has its own turn', () => {
  const ctx = load('input-one', INPUT_ONE);
  gsxFocuses(ctx, 0);
  assert.equal(JSON.parse(ctx.A.read()).cursorOff, true);

  secondsPass(ctx, 60);
  ctx.el.dialog = { n: 7, choice: null };
  gsxFocuses(ctx, 0);

  assert.equal(JSON.parse(ctx.A.read()).cursorOff, true);
  assert.equal(ctx.document.activeElement, ctx.document.body);
});

test('the next dialog does not inherit the flag', () => {
  const ctx = load('input-one', INPUT_ONE);
  gsxFocuses(ctx, 0);
  assert.equal(JSON.parse(ctx.A.read()).cursorOff, true);

  ctx.el.dialog = { n: 7, choice: null };

  assert.equal(JSON.parse(ctx.A.read()).cursorOff, undefined);
});

test('a layout that is not understood keeps its cursor', () => {
  const ctx = load('input-three', INPUT_THREE);
  ctx.document.querySelector('#gsxDlgText').removeAttribute('id');
  const input = gsxFocuses(ctx, 0);

  const r = JSON.parse(ctx.A.read());

  assert.equal(r.unreadable, true);
  assert.equal(r.cursorOff, undefined);
  assert.equal(ctx.document.activeElement, input);
});

test('only GSX\'s dialog fields lose the cursor, nothing else on the page', () => {
  const ctx = load('input-one', INPUT_ONE);
  const other = ctx.document.createElement('input');
  ctx.document.body.appendChild(other);
  other.focus();

  const r = JSON.parse(ctx.A.read());

  assert.equal(r.cursorOff, undefined);
  assert.equal(ctx.document.activeElement, other);
});

test('a field that will not let go does not fail the read, and is tried again', () => {
  const ctx = load('input-one', INPUT_ONE);
  const input = gsxFocuses(ctx, 0);
  const realBlur = input.blur;
  input.blur = () => { throw new Error('no'); };

  const r = JSON.parse(ctx.A.read());
  assert.equal(r.n, 6);
  assert.equal(r.cursorOff, undefined);
  assert.equal(ctx.document.activeElement, input);

  input.blur = realBlur;
  assert.equal(JSON.parse(ctx.A.read()).cursorOff, true);
});

test('a page that throws gives an error, never an exception', () => {
  const ctx = load('message-ok-cancel', { dialog: { n: 2 } });
  Object.defineProperty(ctx.el, 'dialog', { get() { throw new Error('boom'); } });
  const r = JSON.parse(ctx.A.read());
  assert.ok(typeof r.error === 'string' && r.error.includes('boom'));
});
