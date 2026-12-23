const { test } = require('node:test');
const assert = require('node:assert');

// The 2.0.0 OIS (plan v2-07 Task 4): every page stays in the document, hidden by page--hide; the menu bar names the page.
// Fixtures: fixtures/ois2_*.html, captured live.
const { load: load2 } = require('./run');
const NAMES2 = {
  ois2_menu_start: 'Flt Ops Menu', ois2_menu_plan: 'Flt Ops Menu', ois2_fo_menu_plan: 'Flt Ops Menu',
  ois2_menu_dropdown_open: 'Flt Ops Sts', ois2_fltopssts_plan: 'Flt Ops Sts', ois2_turnaround_question: 'Flt Ops Sts',
  ois2_toperf_result: 'T.O Perf', ois2_fo_toperf_shared: 'T.O Perf', ois2_ldgperf_result: 'LDG Perf',
  ois2_loadsheet_simbrief: 'Loadsheet', ois2_termlchart_plan: 'Terml Chart', ois2_enroute_plan: 'Enroute',
  ois2_fltfolder_plan: 'Flt Folder', ois2_options: 'Options', ois2_aoc_inbox: 'AOC', ois2_aoc_loadsheet: 'AOC'
};
const ROOTS2 = {
  ois2_menu_start: 'efb-menu', ois2_menu_dropdown_open: 'flt-ops-sts', ois2_toperf_result: 'perf-page', ois2_ldgperf_result: 'perf-page',
  ois2_loadsheet_simbrief: 'loadsheet-page', ois2_termlchart_plan: 'charts-page', ois2_enroute_plan: 'enroute-page',
  ois2_fltfolder_plan: 'flt-folder', ois2_options: 'ois-options', ois2_aoc_inbox: 'aoc', ois2_fltopssts_plan: 'flt-ops-sts'
};

test('the page on screen is the one without page--hide', () => {
  for (const [f, cls] of Object.entries(ROOTS2)) {
    const { A, window } = load2(f);
    const shown = A.shownPage();
    assert.ok(shown, f + ': a page is on screen');
    assert.ok(shown.classList.contains(cls), f + ': ' + shown.className);
    assert.ok(!shown.classList.contains('page--hide'), f);
    // The two performance pages exist side by side: the one on screen is the one that is not hidden.
    if (cls === 'perf-page') assert.equal(window.document.querySelectorAll('.perf-page.page--hide').length, 1, f);
  }
});

// A hidden page keeps its markup in the document, and a measured box would show it: the read must go by the class too.
test('Nothing_of_a_hidden_page_is_read', () => {
  for (const f of ['ois2_menu_start', 'ois2_toperf_result', 'ois2_fltfolder_plan', 'ois2_loadsheet_simbrief', 'ois2_ldgperf_result']) {
    const strip = w => w.document.querySelectorAll('.page--hide, .page--hide *').forEach(n => n.removeAttribute('data-vis'));
    const { A, window } = load2(f, { before: strip });
    const hidden = new Set();
    window.document.querySelectorAll('.page--hide *').forEach(n => {
      const t = n.children.length === 0 ? (n.textContent || n.value || '').replace(/\s+/g, ' ').trim() : '';
      if (t.length >= 3) hidden.add(t);
    });
    assert.ok(hidden.size > 0, f + ': the fixture has hidden text to test with');
    // The same words on the page on screen are not a hidden page's: a hidden text is tested only when no shown text holds it as a word.
    let shownText = '';
    window.document.querySelectorAll('body *').forEach(n => {
      if (n.closest('.page--hide')) return;
      for (const c of n.childNodes) if (c.nodeType === 3) shownText += ' | ' + c.nodeValue.replace(/\s+/g, ' ').trim();
      shownText += ' | ' + (n.value || '');
    });
    const esc = s => s.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
    const word = t => new RegExp('(^|[^A-Za-z0-9])' + esc(t) + '($|[^A-Za-z0-9])');
    const els = JSON.parse(A.scrape()).elements;
    let tested = 0;
    for (const t of hidden) {
      if (word(t).test(shownText)) continue;
      tested++;
      for (const e of els) assert.ok(!word(t).test((e.text || '') + ' | ' + String(e.value || '')), f + ': "' + t + '" of a hidden page is read in "' + e.text + '"');
    }
    assert.ok(tested > 0, f + ': some hidden text is tested');
  }
});

test('the page name comes from page-name', () => {
  for (const [f, name] of Object.entries(NAMES2)) assert.equal(JSON.parse(load2(f).A.scrape()).page, name, f);
});
