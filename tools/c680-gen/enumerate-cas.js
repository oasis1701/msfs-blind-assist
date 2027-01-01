// Prints every CAS message the Skyward Citation Sovereign+ plugin registers (SovereignMfdPlugins.js,
// casManager.register({uuid, message, suffixes, ...})) as JSON lines:
//   {"uuid":"sov-fire-engine-fire","message":"ENGINE FIRE","suffixes":["L","R"]}
// The plugin is obfuscated: the uuid and suffix values are looked up in the enum objects it fills
// (_0x...['KEY']='value'), and the message text has its spaces written as \x20.
// The C680CasLampPairsTests test compares this list with the definition's announced lights: a light
// whose words name a CAS message must be paired with it, so the two never speak the same thing twice.
// Run: node tools/c680-gen/enumerate-cas.js   (C680_PKG overrides the package folder; MSFS 2020's
// Community folder is tried when the 2024 one is absent; exit 2 when there is no package)
const fs = require('fs'), path = require('path');
const pkg = require('./c680-package').packageFolder();
const files = [
  path.join(pkg, 'SimObjects/Airplanes/cessna-citation-c680/panel/Instruments/G3000/Plugins/SovereignMfdPlugins.js'),
  path.join(pkg, 'html_ui/Pages/VCockpit/Instruments/G3000/Plugins/SovereignMfdPlugins.js'),
].filter(f => fs.existsSync(f));
if (files.length === 0) { console.error('no SovereignMfdPlugins.js in ' + pkg); process.exit(2); }
const js = fs.readFileSync(files[0], 'utf8');
const unescape = s => s.replace(/\\x([0-9a-fA-F]{2})/g, (_, h) => String.fromCharCode(parseInt(h, 16))).replace(/\\'/g, "'");

// Every enum the plugin fills, as TypeScript compiles one: var E;(function(p){p['KEY']='value';...}(E||(E={})));
// The members are written through the IIFE's parameter, so each body is read under the outer name E.
const enums = new Map();   // outer object name -> Map(key -> value)
for (const m of js.matchAll(/\(function\((_0x[0-9a-f]+)\)\{((?:\1\['[A-Za-z0-9_]+'\]='(?:[^'\\]|\\.)*';)+)\}\((_0x[0-9a-f]+)\|\|/g)) {
  const members = enums.get(m[3]) || new Map();
  for (const k of m[2].matchAll(/\['([A-Za-z0-9_]+)'\]='((?:[^'\\]|\\.)*)'/g)) members.set(k[1], unescape(k[2]));
  enums.set(m[3], members);
}
const lookup = ref => {
  const m = /^(_0x[0-9a-f]+)\['([A-Za-z0-9_]+)'\]$/.exec(ref.trim());
  if (m && enums.get(m[1])?.has(m[2])) return enums.get(m[1]).get(m[2]);
  const q = /^'((?:[^'\\]|\\.)*)'$/.exec(ref.trim());
  return q ? unescape(q[1]) : ref.trim();
};

const seen = new Set();
for (const m of js.matchAll(/\['register'\]\(\{'uuid':([^,]+),'message':'((?:[^'\\]|\\.)*)'(?:,'suffixes':\[((?:[^\[\]]|\[[^\]]*\])*)\])?/g)) {
  const entry = {
    uuid: lookup(m[1]),
    message: unescape(m[2]),
    suffixes: m[3] ? m[3].split(/,(?![^\[]*\])/).map(lookup) : [],
  };
  const key = entry.uuid + '|' + entry.message;
  if (seen.has(key)) continue;
  seen.add(key);
  console.log(JSON.stringify(entry));
}
console.error('cas messages', seen.size, 'from', files[0]);
