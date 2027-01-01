'use strict';
// plan v2-07 Task 7: the agent reads the 2.0.0 OIS only, so its tests read 2.0.0 captures only. A fixture is `ois2_` (the OIS on
// 2.0.0), `fap_` (the FAP's, another plan's), `efb_` (a tablet's, another plan's) or `du_` (a 2.0.0 display unit's view: the
// aircraft's crash window, crash-window.test.js); nothing of the 1.2.8 OIS is kept.
const { test } = require('node:test');
const assert = require('node:assert');
const fs = require('fs');
const path = require('path');

const ALLOWED = /^(ois2_|fap_|efb_|du_)/;
const FIXTURES = path.join(__dirname, 'fixtures');

// The fixture names a test file's source loads. A literal first argument that is markup (starts with "<": a loader called with inline
// HTML, as secrets.test.js does) is not a fixture name.
const fixtureNames = src => {
  const names = [];
  // A fixture named in a call that loads one (a literal first argument), or as a 1.2.8 capture's own `_128` suffix anywhere in a
  // test.
  for (const m of src.matchAll(/\b(?:load2?|scrape|read|memoOf|fixtureHtml)\(\s*['"]([^'"]+)['"]/g)) names.push(m[1]);
  for (const m of src.matchAll(/\b[a-z][a-z0-9]*(?:_[a-z0-9]+)*_128\b/g)) names.push(m[0]);
  return names.filter(n => n.charAt(0) !== '<');
};

test('the guard judges fixture names only', () => {
  assert.deepStrictEqual(fixtureNames("load('<label class=\"x\">Name</label>', {})"), []);
  assert.deepStrictEqual(fixtureNames("load('efb_notepad')"), ['efb_notepad']);
  assert.ok(fixtureNames("load('oldpage_128')").some(n => !ALLOWED.test(n)));
  assert.ok(fixtureNames("scrape('home_page')").some(n => !ALLOWED.test(n)));
});

test('no test reads a 1.2.8 fixture', () => {
  const files = fs.readdirSync(__dirname).filter(f => /\.test\.js$/.test(f) && f !== 'fixtures.test.js');
  assert.ok(files.length > 10, 'the test files are found');
  let named = 0;
  for (const f of files) {
    const src = fs.readFileSync(path.join(__dirname, f), 'utf8');
    const names = fixtureNames(src);
    for (const n of names) {
      named++;
      assert.ok(ALLOWED.test(n), f + ': "' + n + '" is not a 2.0.0 (ois2_), FAP (fap_), tablet (efb_) or display unit (du_) fixture');
    }
  }
  assert.ok(named > 50, 'fixtures are named in the tests: ' + named);
});

test('no 1.2.8 fixture is left', () => {
  const files = fs.readdirSync(FIXTURES).filter(f => /\.html$/.test(f));
  assert.ok(files.length > 0, 'fixtures exist');
  for (const f of files) assert.ok(ALLOWED.test(f), f + ' is a fixture of the 1.2.8 OIS: delete it, with its README row');
});
