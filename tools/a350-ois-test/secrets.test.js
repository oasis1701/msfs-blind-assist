// No fixture keeps the owner's credentials (review 2026-10-29: a capture of OPTIONS > LOGIN WITH NAVIGRAPH kept the
// SimBrief user ID and the Navigraph login code). A capture saves them blank; this fails if a fixture still has one.
const test = require('node:test');
const assert = require('node:assert');
const fs = require('node:fs');
const path = require('node:path');

const dir = path.join(__dirname, 'fixtures');
// The OIS's row labels are upper case; matched as shown text only (a window that starts inside a tag drops the partial
// tag, so an attribute such as id="..." is never read as a label).
const SENSITIVE = /USER ID|\bID\b|API KEY|\bKEY\b|LOGON|PASSWORD|TOKEN|SECRET|\bPIN\b/;
const DUMMY = /^(|0+|X+|0AAA000A)$/;

test('no fixture keeps a credential in a text field', () => {
  for (const f of fs.readdirSync(dir).filter(n => n.endsWith('.html'))) {
    const html = fs.readFileSync(path.join(dir, f), 'utf8');
    // A text box (an input, or a textarea's text), with the text shown before it in its row as its label: 600 characters
    // reach past the OIS's label cell and unit column (tools review 2026-10-30: 300 could stop short of a long row's label).
    for (const m of html.matchAll(/<input\b[^>]*>|<textarea\b[^>]*>([^<]*)<\/textarea>/gi)) {
      const tag = m[0];
      const area = /^<textarea/i.test(tag);
      const type = area ? 'text' : (/\btype="([^"]*)"/i.exec(tag) || [])[1] || 'text';
      if (/^(radio|checkbox|range|button|submit)$/i.test(type)) continue;
      const value = area ? (m[1] || '').trim() : (/\bvalue="([^"]*)"/i.exec(tag) || [])[1] || '';
      const label = html.slice(Math.max(0, m.index - 600), m.index).replace(/^[^<]*>/, ' ').replace(/<[^>]*>/g, ' ');
      if (/^password$/i.test(type) || SENSITIVE.test(label))
        assert.match(value, DUMMY, `${f}: a field labelled as a credential keeps a value`);
    }
  }
});

// Tools review 2026-10-30: the LOGIN WITH NAVIGRAPH capture kept the page's QR code as an embedded image, which holds
// the same login code the text scrub blanks (Navigraph's device-login address with its user_code). A picture can carry
// anything the text scrub removes, so no fixture keeps an embedded (data:) image at all.
test('no fixture keeps an embedded image', () => {
  for (const f of fs.readdirSync(dir).filter(n => n.endsWith('.html'))) {
    const html = fs.readFileSync(path.join(dir, f), 'utf8');
    assert.doesNotMatch(html, /\b(src|srcset|href|xlink:href)\s*=\s*"\s*data:/i, `${f}: an embedded image is kept`);
    assert.doesNotMatch(html, /url\(\s*['"]?data:/i, `${f}: an embedded image is kept in a style`);
  }
});

// The 2.0.0 EFB tablet (plan v2-08 Task 1) labels its boxes in mixed case and names two credentials by words the list
// above does not hold: "Hoppie Callsign" is a logon code and "Say Intentions" a key. A tablet fixture (efb_*) keeps no
// value in a box whose own label or placeholder names an account, and none in any text box of its 3rd Party tab.
const TABLET_SENSITIVE = /simbrief|hoppie|say ?intentions|navigraph|callsign|\buser\b|\bid\b|\bkey\b|logon|login|password|token|secret|\bpin\b|account|e-?mail/i;

test('no efb fixture keeps a credential in a text field', () => {
  for (const f of fs.readdirSync(dir).filter(n => /^efb_.*\.html$/.test(n))) {
    const html = fs.readFileSync(path.join(dir, f), 'utf8');
    const start = html.indexOf('settings-section__third-party');
    const next = start < 0 ? -1 : html.indexOf('class="tab-content settings-section', start);
    const end = start < 0 ? -1 : next < 0 ? html.length : next;
    for (const m of html.matchAll(/<input\b[^>]*>|<textarea\b[^>]*>([^<]*)<\/textarea>/gi)) {
      const tag = m[0];
      const area = /^<textarea/i.test(tag);
      const type = area ? 'text' : (/\btype="([^"]*)"/i.exec(tag) || [])[1] || 'text';
      if (/^(radio|checkbox|range|button|submit)$/i.test(type)) continue;
      const value = area ? (m[1] || '').trim() : (/\bvalue="([^"]*)"/i.exec(tag) || [])[1] || '';
      const placeholder = (/\bplaceholder="([^"]*)"/i.exec(tag) || [])[1] || '';
      const before = html.slice(Math.max(0, m.index - 300), m.index);
      const label = (/<label\b[^>]*>([^<]*)<\/label>\s*$/i.exec(before) || [])[1] || '';
      const thirdParty = m.index > start && m.index < end;
      if (/^password$/i.test(type) || thirdParty || TABLET_SENSITIVE.test(label) || TABLET_SENSITIVE.test(placeholder))
        assert.match(value, DUMMY, `${f}: a tablet field for an account keeps a value`);
    }
  }
});

test('the tablet check reads a mixed-case label, a placeholder and the 3rd Party tab', () => {
  // The same reading as above on three hand-made boxes, so the check cannot pass by matching nothing.
  const read = (html) => {
    const hits = [];
    const start = html.indexOf('settings-section__third-party');
    for (const m of html.matchAll(/<input\b[^>]*>/gi)) {
      const placeholder = (/\bplaceholder="([^"]*)"/i.exec(m[0]) || [])[1] || '';
      const label = (/<label\b[^>]*>([^<]*)<\/label>\s*$/i.exec(html.slice(Math.max(0, m.index - 300), m.index)) || [])[1] || '';
      if ((start >= 0 && m.index > start) || TABLET_SENSITIVE.test(label) || TABLET_SENSITIVE.test(placeholder)) hits.push(label || placeholder || 'tab');
    }
    return hits;
  };
  assert.deepEqual(read('<label class="l">Hoppie Callsign</label><input type="text" value="x">'), ['Hoppie Callsign']);
  assert.deepEqual(read('<input type="text" placeholder="Say Intentions" value="x">'), ['Say Intentions']);
  assert.deepEqual(read('<div class="settings-section__third-party"><label>Other</label><input type="text" value="x"></div>'), ['Other']);
  assert.deepEqual(read('<label>Pause at ToD Distance [nm]</label><input type="text" value="150">'), []);
});

// A hover tooltip (data-tooltip) is read with its control (plan v2-08 Task 10b), so a fixture keeps none that holds a credential.
// A tooltip that names an account (the same patterns as the field labels above) holds no value: no word of four or more characters
// with a digit in it (an ID, a key, a logon code), unless it is one of the dummy values a capture saves.
const tooltipLeak = (tip) => {
  if (!SENSITIVE.test(tip) && !TABLET_SENSITIVE.test(tip)) return null;
  for (const w of tip.split(/[\s,;:()"'.]+/)) if (w.length >= 4 && /\d/.test(w) && !DUMMY.test(w)) return w;
  return null;
};

test('no fixture keeps a credential in a hover tooltip', () => {
  // The check itself, on hand-made tooltips, so it cannot pass by matching nothing.
  assert.strictEqual(tooltipLeak('SimBrief ID missing'), null);
  assert.strictEqual(tooltipLeak('SimBrief ID: 1234567'), '1234567');
  assert.strictEqual(tooltipLeak('Hoppie logon AB12CD34EF'), 'AB12CD34EF');
  assert.strictEqual(tooltipLeak('Navigraph code 0AAA000A'), null);
  assert.strictEqual(tooltipLeak('Pins the taxi, SID, STAR and approach charts of the FMS flight plan.'), null);
  let seen = 0;
  for (const f of fs.readdirSync(dir).filter(n => n.endsWith('.html'))) {
    const html = fs.readFileSync(path.join(dir, f), 'utf8');
    for (const m of html.matchAll(/\bdata-tooltip="([^"]*)"/gi)) {
      seen++;
      assert.strictEqual(tooltipLeak(m[1]), null, `${f}: a tooltip keeps a credential`);
    }
  }
  assert.ok(seen > 0, 'the fixtures hold tooltips to check');
});

// A plan's chart pictures are addressed with the plan's number (SimBrief's `..._UAD_<digits>_ROUTE.gif`): a fixture keeps zeros only.
const PLAN_NUMBER = /_UAD_\d*[1-9]\d*|simbrief\.com\/[^"'\s<>]*?_\d*[1-9]\d{5,}(?=_)/i;

test('no efb fixture keeps a plan number in a chart address', () => {
  assert.ok(PLAN_NUMBER.test('<img src="https://www.simbrief.com/ofp/uads/AAAABBBB_UAD_1234567890_ROUTE.gif">'), 'the check sees a number');
  assert.ok(!PLAN_NUMBER.test('<img src="https://www.simbrief.com/ofp/uads/AAAABBBB_UAD_0000000000_ROUTE.gif">'));
  for (const f of fs.readdirSync(dir).filter(n => /^(efb_|ois2_).*\.html$/.test(n))) {
    const html = fs.readFileSync(path.join(dir, f), 'utf8');
    assert.doesNotMatch(html, PLAN_NUMBER, `${f}: a plan number is kept in a chart address`);
  }
});

// The tablet's sign-in pop-up (final review 3, I3) shows its code in .navigraph-auth__code, whatever it looks like: checked by the
// element's class, not by the code's shape. Its text is empty or the capture's dummy.
const NAVIGRAPH_CODE = /<[^>]*\bclass="[^"]*\bnavigraph-auth__code\b[^"]*"[^>]*>([^<]*)</g;

test('no fixture keeps a sign-in code in the tablet\'s Navigraph code element', () => {
  // The check itself, on made-up pages, so it cannot pass by matching nothing.
  const kept = (html) => [...html.matchAll(NAVIGRAPH_CODE)].map(m => m[1].trim()).filter(t => !DUMMY.test(t));
  assert.deepEqual(kept('<div class="navigraph-auth__code" data-vis="0">qx7-j9kz</div>'), ['qx7-j9kz']);
  assert.deepEqual(kept('<div class="navigraph-auth__code">0AAA000A</div><div class="navigraph-auth__code"> </div>'), []);
  let seen = 0;
  for (const f of fs.readdirSync(dir).filter(n => n.endsWith('.html'))) {
    const html = fs.readFileSync(path.join(dir, f), 'utf8');
    seen += [...html.matchAll(NAVIGRAPH_CODE)].length;
    assert.deepEqual(kept(html), [], `${f}: the Navigraph code element keeps a code`);
  }
  assert.ok(seen > 0, 'the fixtures hold the code element to check');
});

test('no fixture keeps a Navigraph login code', () => {
  for (const f of fs.readdirSync(dir).filter(n => n.endsWith('.html'))) {
    const html = fs.readFileSync(path.join(dir, f), 'utf8');
    for (const m of html.matchAll(/Code:\s*(?:<[^>]*>\s*)*([0-9A-Z]{6,12})</g))
      assert.equal(m[1], '0AAA000A', `${f}: a login code is kept`);
  }
});
