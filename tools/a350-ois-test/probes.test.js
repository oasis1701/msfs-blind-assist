const { test } = require('node:test');
const assert = require('node:assert');
const fs = require('fs');
const path = require('path');
const { JSDOM } = require('jsdom');

// The side probes the C# client sends to a candidate view to learn which product and which crew side it is ([A350-8]): the
// view's own loaded page, never its VCockpit number. The probe constants are read from the C# source, so what runs here is
// exactly what the client sends.
const CLIENT = path.join(__dirname, '..', '..', 'MSFSBlindAssist', 'SimConnect', 'CoherentPmdgEfbClient.cs');

function probe(name) {
  const m = new RegExp(name + '\\s*=\\s*"((?:[^"\\\\]|\\\\.)*)"').exec(fs.readFileSync(CLIENT, 'utf8'));
  assert.ok(m, name + ' is a string constant of CoherentPmdgEfbClient');
  return JSON.parse('"' + m[1] + '"');   // the C# literal's escapes are JSON's
}

// The OIS page the probe runs on, and the side that page loaded: one named place, an `ois2_...` fixture (the first officer's
// menu, as the fixture records it).
const OIS_FIXTURE = { name: 'ois2_fo_menu_plan', side: 'FO' };

// The tablet pages its probe runs on, and the Index each loaded: the captain's and the first officer's dashboards.
const TABLET_FIXTURES = [{ name: 'efb_dashboard', side: '1' }, { name: 'efb_fo_dashboard_full', side: '2' }];

function sideOf(html, expression) {
  const { window } = new JSDOM('<!DOCTYPE html><html><body>' + html + '</body></html>', { runScripts: 'outside-only' });
  return window.eval(expression);
}

function fixtureHtml(name) {
  return fs.readFileSync(path.join(__dirname, 'fixtures', name + '.html'), 'utf8');
}

test('The_side_probes_tell_the_two_products_apart', () => {
  const ois = probe('A350OisSideProbe');

  // The OIS: the side is the page the view loaded.
  const html = fixtureHtml(OIS_FIXTURE.name);
  assert.match(html, /ini-efb-a350-(cpt|fo)/, 'the fixture is an OIS page that names the page it loaded');
  assert.strictEqual(sideOf(html, ois), OIS_FIXTURE.side, 'the OIS fixture answers its own side');
  const other = OIS_FIXTURE.side === 'FO' ? 'CPT' : 'FO';
  const swapped = html.replace(/ini-efb-a350-(cpt|fo)/g, 'ini-efb-a350-' + other.toLowerCase());
  assert.strictEqual(sideOf(swapped, ois), other, 'the other side of the same page answers the other side');

  // A page that is no OIS answers no side, so the client never takes it for one.
  assert.strictEqual(sideOf('<div id="somethingElse">hello</div>', ois), '');

  // The tablet (plan 08): the side is the Index its page loaded (ini-efb-a350-v2.html?Index=1 the captain's, =2 the first
  // officer's), read from the instrument element the view holds, never from its VCockpit number.
  const efb = probe('A350EfbSideProbe');
  for (const t of TABLET_FIXTURES) {
    const page = fixtureHtml(t.name);
    assert.match(page, /ini-efb-a350-v2\.html\?Index=[12]/, t.name + ' is a tablet page that names its Index');
    assert.strictEqual(sideOf(page, efb), t.side, t.name + ' answers its own side');
    // The other product's probe on it: no side, so the OIS client never takes a tablet view for an OIS.
    assert.strictEqual(sideOf(page, ois), '', 'the OIS probe answers nothing on ' + t.name);
  }
  // The tablet's probe on the OIS page and on a page of neither: no side, so the tablet client never takes an OIS view.
  assert.strictEqual(sideOf(html, efb), '', 'the tablet probe answers nothing on the OIS page');
  assert.strictEqual(sideOf('<div id="somethingElse">hello</div>', efb), '');
});

test('The_tablet_is_found_by_its_Index: its client resolves views by its own title needle and its side probe', () => {
  const src = fs.readFileSync(CLIENT, 'utf8');
  const factory = /public static CoherentPmdgEfbClient ForA350Efb\(bool firstOfficer\)\s*=>\s*new\(([^;]+)\);/.exec(src);
  assert.ok(factory, 'ForA350Efb is a factory of the client');
  const args = factory[1];
  assert.match(args, /"iniEfbA350V2"/, 'the tablet views are titled iniEfbA350V2_1 and _2');
  assert.match(args, /"coherent-a350-efb-agent\.js"/);
  assert.match(args, /"__MSFSBA_A350_EFB"/);
  assert.match(args, /firstOfficer \? "2" : "1"/);
  assert.match(args, /A350EfbSideProbe/);
  // The OIS's needle "iniEfbA350" is a prefix of the tablet's title: its probe, not its needle, keeps it off the tablet views
  // (above); the tablet's needle never matches an OIS view ("VCockpitNN - iniEfbA350").
  assert.ok(!'VCockpit03 - iniEfbA350'.toLowerCase().includes('iniEfbA350V2'.toLowerCase()));
});
