const { test } = require('node:test');
const assert = require('node:assert');
const fs = require('fs');
const path = require('path');
const { load } = require('./run');

// The owner, owner check 69 (2026-12-20): "Drop it on switches". On the A350's tablet a switch says only its read-back after a press
// ("Cabin Lights Persistence, off"); the window's echo at the press itself ("Activating Cabin Lights Persistence, on") goes. The
// reader marks its switches for that (quietPress): a control whose line ends in its state, on or off, and is read back after a
// press. A plain key has no read-back and keeps the echo, so it is never marked; neither is a door key or a list.
const names = (prefix) => fs.readdirSync(path.join(__dirname, 'fixtures')).filter(f => f.indexOf(prefix) === 0 && /\.html$/.test(f))
  .map(f => f.replace(/\.html$/, ''));
const scrapeOf = (fixture, agent) => {
  const out = JSON.parse(load(fixture, { agent }).A.scrape());
  return out.elements || [];
};
const isSwitch = e => e.kind === 'button' && e.announceChange === true && /, (on|off)$/.test(e.pressText || e.text);

test('every on/off switch of the tablet is marked for a quiet press, and nothing else is', () => {
  let switches = 0;
  const kinds = {};
  for (const f of names('efb_'))
    for (const e of scrapeOf(f, 'efb')) {
      if (isSwitch(e)) {
        switches++;
        kinds[String(e.key).split(':')[0]] = true;
        assert.strictEqual(e.quietPress, true, f + ' ' + e.key + ': a switch with no quiet press');
      } else assert.ok(!('quietPress' in e), f + ' ' + e.key + ': a quiet press on a control that is no switch');
    }
  assert.ok(switches > 50, 'the scan found the switches: ' + switches);
  // The three kinds the tablet has: a settings switch, a latching key (the ground connections, the maintenance covers) and the
  // quick menu's on/off keys.
  for (const k of ['switch', 'toggle', 'qm']) assert.ok(kinds[k], 'no switch of kind ' + k + ' was seen: ' + Object.keys(kinds));
});

test('the settings switch the owner pressed is quiet, with its name and state as its press text', () => {
  const cabin = scrapeOf('efb_settings_aircraft', 'efb').find(e => e.key === 'switch:Cabin Lights Persistence');
  assert.deepStrictEqual([cabin.pressText, cabin.announceChange, cabin.quietPress], ['Cabin Lights Persistence, on', true, true]);
});

test('a dimmed switch is marked too: the window says Unavailable for it whatever its mark', () => {
  const cam = scrapeOf('efb_settings_equipment', 'efb').find(e => e.key === 'switch:Taxi Camera Light');
  assert.deepStrictEqual([cam.disabled, cam.quietPress], [true, true]);
});

test('the OIS has no on/off switch and marks nothing', () => {
  for (const f of names('ois2_'))
    for (const e of scrapeOf(f, 'ois'))
      assert.ok(!('quietPress' in e), f + ' ' + e.key);
});
