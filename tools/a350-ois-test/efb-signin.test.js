const { test } = require('node:test');
const assert = require('node:assert');
const { load } = require('./run');

// Final review 3, I3 (plan v2-10 fix wave B): the tablet's Settings > 3rd Party "Login with Navigraph" opens a pop-up whose
// .navigraph-auth__code shows the sign-in code the pilot types on Navigraph's site. The agent reads that element as its own part, by
// its class (what the tablet prints there is unmeasured), and says it once, last, after the agent's own words "Sign-in code: ", which
// A350SpeechLog.ForTheLog masks in a350_speech.log (A350SpeechLogTests). The alert's key never holds the code. The code is made up.
const CODE = 'QX7-J9KZ';

// The fixture's pop-up, shown (its hidden class and zero sizes taken off), with the made-up code in its code element.
const showPopup = (code) => (w) => {
  const pop = w.document.querySelector('.third-party-navigraph-popup');
  pop.classList.remove('hidden');
  [pop].concat([].slice.call(pop.querySelectorAll('*'))).forEach(e => { if (!e.classList.contains('hidden')) e.removeAttribute('data-vis'); });
  pop.querySelector('.navigraph-auth__code').textContent = code;
};

const withCode = (code) => {
  const { A } = load('efb_settings_3rdparty', { agent: 'efb', before: showPopup(code) });
  const json = A.scrape();
  return { json, els: JSON.parse(json).elements };
};

test('the Navigraph sign-in code is said once, last in its pop-up\'s sentence, under the agent\'s own words', () => {
  const { els } = withCode(CODE);
  const alerts = els.filter(e => e.kind === 'alert');
  assert.strictEqual(alerts.length, 1);
  assert.strictEqual(alerts[0].text,
    'Navigraph Login: This window will close automatically when sucessfully logged in. Sign-in code: ' + CODE);
  assert.strictEqual(alerts[0].text.split(CODE).length, 2, 'the code is said once');
  assert.strictEqual(alerts[0].live, 'assertive');
  // The pop-up's own buttons follow it, as for any question of the tablet's.
  assert.ok(els.some(e => e.kind === 'button' && e.text === 'Refresh Code'));
});

test('the sign-in pop-up\'s key holds no character of the code', () => {
  const { els } = withCode(CODE);
  const alert = els.find(e => e.kind === 'alert');
  assert.strictEqual(alert.key, 'ois-dialog:Navigraph Login: This window will close automatically when sucessfully logged in.');
  for (const ch of CODE.replace(/[^A-Z0-9]/g, '')) assert.ok(alert.key.indexOf(ch) < 0, 'the key holds ' + ch);
  // A new code (Refresh Code) is the same key with a new text: the window says it again (its alert identity is key and text).
  const again = withCode('ZW4-H8QM').els.find(e => e.kind === 'alert');
  assert.strictEqual(again.key, alert.key);
  assert.notStrictEqual(again.text, alert.text);
});

test('a pop-up with no code shown says no code words', () => {
  const { els } = withCode('');
  const alert = els.find(e => e.kind === 'alert');
  assert.strictEqual(alert.text, 'Navigraph Login: This window will close automatically when sucessfully logged in.');
});
