const { test } = require('node:test');
const assert = require('node:assert');
const fs = require('fs');
const path = require('path');
const { scrape } = require('./run');

// D4: the agent never asks a question of its own. No element of any fixture's scrape carries a `confirm` field; a question
// the OIS itself shows (a dialog or pop-up) is read as a pop-up, never as a field of a press.
test('no element carries a question', () => {
  const dir = path.join(__dirname, 'fixtures');
  const files = fs.readdirSync(dir).filter(x => x.endsWith('.html'));
  assert.ok(files.length > 0, 'fixtures exist');
  for (const f of files) {
    for (const e of scrape(f.replace(/\.html$/, ''))) {
      assert.ok(!('confirm' in e), f + ': "' + e.text + '" carries a question of the app\'s own');
    }
  }
});
