// Prints every lit segment of the Skyward Citation Sovereign+ cockpit as JSON lines: each emissive
// or visibility code the model's own templates hand to an Asobo primitive, after expanding the
// cockpit's templates (UseTemplate parameters, Default/Override Parameters, DefaultTemplate-
// Parameters, Condition, Switch) from C680_INT.xml down. Lines:
//   {"kind":"lit","node":..,"param":..,"code":..,"vars":[..],"template":..,"tooltip":..,"jsWritten":[..]}
//   (jsWritten: the segment's L:vars the vendor's SovereignMfdPlugins.js names, so the plugin sets them)
//   {"kind":"asobo","node":..,"template":..,"tooltip":..}   an Asobo composite whose own lamp is not in the package
// The GMC 7200's own lamps come from the sim's Asobo Autopilot templates, read when found (C680_ASOBO, or beside
// the package on MSFS 2020); an ASOBO_GT_ primitive lighting from a bare simvar (EMISSIVE_SIMVAR) reads as (A:<it>, Bool).
// The C680LightsAudit test classifies them against the definition's variables.
// Run: node tools/c680-gen/enumerate-lights.js   (C680_PKG overrides the package folder; MSFS 2020's Community
// folder is tried when the 2024 one is absent; exit 2 when there is no package)
const fs = require('fs'), path = require('path');
const locate = require('./c680-package');
const pkg = locate.packageFolder();
const model = locate.modelFolder(pkg);

// ---- a small XML reader: elements, attributes, text; comments and the prolog dropped ----
function parseXml(src) {
  const root = { name: '#root', attrs: {}, children: [] }, stack = [root];
  const re = /<!--[\s\S]*?-->|<!\[CDATA\[([\s\S]*?)\]\]>|<\?[\s\S]*?\?>|<\/([^>\s]+)\s*>|<([^\s>\/]+)((?:\s+[^\s=\/>]+\s*=\s*"[^"]*")*)\s*(\/?)>|([^<]+)/g;
  let m;
  while ((m = re.exec(src))) {
    const top = stack[stack.length - 1];
    if (m[1] !== undefined) top.children.push({ text: m[1] });
    else if (m[2]) { stack.pop(); }
    else if (m[3]) {
      const attrs = {};
      for (const a of (m[4] || '').matchAll(/([^\s=]+)\s*=\s*"([^"]*)"/g)) attrs[a[1]] = decode(a[2]);
      const el = { name: m[3], attrs, children: [] };
      top.children.push(el);
      if (!m[5]) stack.push(el);
    } else if (m[6] !== undefined) top.children.push({ text: decode(m[6]) });
  }
  return root;
}
function decode(s) { return s.replace(/&gt;/g, '>').replace(/&lt;/g, '<').replace(/&quot;/g, '"').replace(/&apos;/g, "'").replace(/&amp;/g, '&'); }
const elems = el => el.children.filter(c => c.name);
const textOf = el => el.children.map(c => c.name ? '' : c.text).join('').trim();

// ---- templates from every file the interior model includes (RelativeFile), recursively ----
const templates = new Map();
const loaded = new Set();
function load(file) {
  const full = path.join(model, file);
  if (loaded.has(full) || !fs.existsSync(full)) return null;
  loaded.add(full);
  const root = parseXml(fs.readFileSync(full, 'utf8'));
  (function walk(el) {
    for (const c of elems(el)) {
      if (c.name === 'Include' && c.attrs.RelativeFile) load(c.attrs.RelativeFile);
      else if (c.name === 'Template') templates.set(c.attrs.Name, c);
      else walk(c);
    }
  })(root);
  return root;
}
const interior = load('C680_INT.xml');
if (!interior) { console.error('C680_INT.xml not found under ' + model); process.exit(2); }

// ---- the sim's own Asobo autopilot templates (the GMC 7200 buttons' lamps live there, not in the package) ----
// C680_ASOBO names the fs-base-aircraft-common folder; else it is looked for beside the package (MSFS 2020 keeps
// Packages\Community next to Packages\Official\<store>). Only the Autopilot files are read: their ASOBO_GT_
// primitives stay unexpanded, as everywhere else in this audit. Without them the AP lamps list as unchecked.
function asoboCommonDir() {
  const tail = path.join('ModelBehaviorDefs', 'Asobo', 'Common');
  if (process.env.C680_ASOBO) return path.join(process.env.C680_ASOBO, tail);
  const official = path.join(pkg, '..', '..', 'Official');
  if (!fs.existsSync(official)) return null;
  for (const store of fs.readdirSync(official)) {
    const dir = path.join(official, store, 'fs-base-aircraft-common', tail);
    if (fs.existsSync(dir)) return dir;
  }
  return null;
}
const asoboDir = asoboCommonDir();
const asoboFiles = asoboDir ? [path.join(asoboDir, 'Autopilot.xml'), path.join(asoboDir, 'Subtemplates', 'Autopilot_Subtemplates.xml')].filter(f => fs.existsSync(f)) : [];
for (const f of asoboFiles) {
  (function walk(el) {
    for (const c of elems(el)) {
      if (c.name === 'Template' && !/^ASOBO_GT_/.test(c.attrs.Name) && !templates.has(c.attrs.Name)) templates.set(c.attrs.Name, c);
      else walk(c);
    }
  })(parseXml(fs.readFileSync(f, 'utf8')));
}

// ---- expansion ----
function sub(s, scope) {
  for (let i = 0; i < 12; i++) {
    const next = s.replace(/#([A-Za-z0-9_]+)#/g, (all, k) => scope.has(k) ? scope.get(k) : all);
    if (next === s) break; s = next;
  }
  return s;
}
const truthy = v => v !== undefined && v !== '' && !/^(false|0)$/i.test(v.trim());
function conditionHolds(el, scope) {
  const a = el.attrs;
  if (a.Check !== undefined && a.Match !== undefined) return scope.get(sub(a.Check, scope)) === sub(a.Match, scope);
  if (a.Check !== undefined) return scope.has(sub(a.Check, scope));
  if (a.Valid !== undefined) return truthy(scope.get(sub(a.Valid, scope)));
  if (a.NotEmpty !== undefined) { const v = scope.get(sub(a.NotEmpty, scope)); return v !== undefined && v.trim() !== ''; }
  return false;
}
// The children that apply under a Condition or Switch.
function branch(el, scope) {
  if (el.name === 'Condition') {
    const ok = conditionHolds(el, scope), kids = elems(el);
    const t = kids.find(k => k.name === 'True'), f = kids.find(k => k.name === 'False');
    if (t || f) return ok ? (t ? elems(t) : []) : (f ? elems(f) : []);
    return ok ? kids : [];
  }
  const v = scope.get(sub(el.attrs.Param || '', scope));
  const cases = elems(el);
  const hit = cases.find(c => c.name === 'Case' && sub(c.attrs.Value || '', scope) === v);
  if (hit) return elems(hit);
  const def = cases.find(c => c.name === 'Default');
  return def ? elems(def) : [];
}
// Parameter elements (name → raw text) under el, Conditions and Switches resolved against scope.
function paramElements(el, scope) {
  const out = [];
  for (const c of elems(el)) {
    if (c.name === 'Condition' || c.name === 'Switch') out.push(...paramElements({ children: branch(c, scope) }, scope));
    else out.push([sub(c.name, scope), textOf(c)]);
  }
  return out;
}

const lit = new Map(), asobo = new Map();
const LIT_PARAM = /(^|_)(EMISSIVE|VISIBILITY)_CODE$|^EMISSIVE_SIMVAR$/;
function record(templateName, scope, componentNode) {
  for (const [k, v] of scope) {
    if (!LIT_PARAM.test(k)) continue;
    // ASOBO_GT_Emissive_Gauge_Sim lights from a bare simvar name: read it as the code it stands for.
    const raw = sub(v, scope).replace(/\s+/g, ' ').trim();
    const code = k === 'EMISSIVE_SIMVAR' && raw && raw !== '0' && !raw.includes('(') ? `(A:${raw}, Bool)` : raw;
    if (!code) continue;
    const seq = k.match(/^(SEQ\d)_/);
    const seqNode = seq && (scope.get(seq[1] + '_NODE_ID') || scope.get('NODE_ID_' + seq[1]));
    const node = sub(seqNode || scope.get('EMISSIVE_NODE_ID') || scope.get('NODE_ID') || componentNode || '(' + templateName + ')', scope);
    // The lit segment: its own node, or the button's node plus _SEQ1/_SEQ2 (the model's own segment naming)
    // when the call names no segment node, so a template's code and a separate emissive component on that
    // segment group as one light.
    const segment = seq && !seqNode && !node.endsWith('_' + seq[1]) ? node + '_' + seq[1] : node;
    const key = segment + '|' + k + '|' + code;
    if (!lit.has(key)) lit.set(key, { kind: 'lit', node: segment, param: k, code, template: templateName, tooltip: scope.get('TOOLTIPID') || '' });
  }
}
function expand(children, scope, componentNode, depth) {
  if (depth > 60) return;
  for (const el of children) {
    switch (el.name) {
      case 'Component': {
        const s = new Map(scope);
        const node = el.attrs.Node ? sub(el.attrs.Node, s) : componentNode;
        expand(elems(el), s, node, depth + 1);
        break;
      }
      case 'DefaultTemplateParameters':
        for (const [k, v] of paramElements(el, scope)) if (!scope.has(k)) scope.set(k, v);
        break;
      case 'Parameters': {
        const override = el.attrs.Type === 'Override';
        for (const [k, v] of paramElements(el, scope)) if (override || !scope.has(k)) scope.set(k, sub(v, scope));
        break;
      }
      case 'Condition': case 'Switch': expand(branch(el, scope), scope, componentNode, depth + 1); break;
      case 'UseTemplate': {
        const name = sub(el.attrs.Name || '', scope);
        const s = new Map(scope);
        for (const [k, v] of paramElements(el, scope)) s.set(k, sub(v, scope));   // all read against the caller, then set
        const t = templates.get(name);
        // Asobo's helpers that call a template by name (ASOBO_GT_Helper_Suffix_ID_Appender): run the named
        // template with SUFFIX_ID "_<ID>", as the helper does unless told not to append the ID.
        const called = !t && s.has('TEMPLATE_TO_CALL') ? templates.get(s.get('TEMPLATE_TO_CALL')) : null;
        // ASOBO_GT_Helper_Recursive_ID (built into the sim): EXIT_TEMPLATE once per ID 1..MAX_ID, each PARAMn
        // taken from <PARAMn_PREFIX><ID><PARAMn_SUFFIX> when the caller gave one.
        const exit = !t && s.has('EXIT_TEMPLATE') ? templates.get(s.get('EXIT_TEMPLATE')) : null;
        if (exit) {
          const max = parseInt(s.get('MAX_ID') || '1', 10) || 1;
          for (let id = 1; id <= max; id++) {
            const c = new Map(s); c.delete('EXIT_TEMPLATE');
            c.set('ID', String(id));
            c.set('SUFFIX_ID', max > 1 || s.has('USE_CONCATENATED_ID') ? '_' + id : '');
            for (let n = 1; n <= 9; n++) {
              if (!truthy(s.get('PROCESS_PARAM' + n))) continue;
              const from = (s.get('PARAM' + n + '_PREFIX') || '') + id + (s.get('PARAM' + n + '_SUFFIX') || '');
              if (s.has(from)) c.set(s.get('PARAM' + n), s.get(from));
            }
            expand(elems(exit), c, componentNode, depth + 1);
          }
        }
        else if (called) {
          const c = new Map(s); c.delete('TEMPLATE_TO_CALL');
          if (!c.has('SUFFIX_ID')) c.set('SUFFIX_ID', c.has('ID') && !truthy(c.get('DONT_APPEND_ID')) ? '_' + c.get('ID') : '');
          expand(elems(called), c, componentNode, depth + 1);
        }
        else if (t) expand(elems(t), s, componentNode, depth + 1);
        else {
          record(name, s, componentNode);
          // An Asobo composite (not a GT primitive) may carry a lamp of its own, defined in includes the package lacks.
          if (/^ASOBO_/.test(name) && !/^ASOBO_GT_/.test(name) && ![...s.keys()].some(k => LIT_PARAM.test(k))) {
            const node = s.get('EMISSIVE_NODE_ID') || s.get('NODE_ID') || componentNode || '(' + name + ')';
            // Lamps sit on push buttons, the autopilot panel and the ELT; levers, trims and knobs carry none.
            if (s.has('EMISSIVE_NODE_ID') || /_Push_|_AUTOPILOT_|_Switch_ELT_/.test(name))
              asobo.set(node + '|' + name, { kind: 'asobo', node, template: name, tooltip: s.get('TOOLTIPID') || '' });
          }
        }
        break;
      }
      default: break;
    }
  }
}
const behaviors = (function find(el) { if (el.name === 'Behaviors') return el; for (const c of elems(el)) { const r = find(c); if (r) return r; } return null; })(interior);
if (!behaviors) { console.error('no <Behaviors> in ' + path.join(model, 'C680_INT.xml')); process.exit(2); }
expand(elems(behaviors), new Map(), '', 0);

// ---- the variables each segment reads (A:, L:, B:, O:), and which L:vars the vendor plugin JS writes ----
const jsFile = path.join(model, '..', 'panel/Instruments/G3000/Plugins/SovereignMfdPlugins.js');
const jsAlt = path.join(pkg, 'html_ui/Pages/VCockpit/Instruments/G3000/Plugins/SovereignMfdPlugins.js');
const js = [jsFile, jsAlt].filter(f => fs.existsSync(f)).map(f => fs.readFileSync(f, 'utf8')).join('\n');
const varsOf = code => [...new Set([...code.matchAll(/\(([ALBO]):([^,)]+?)(?:,\s*[^)]*)?\)/g)].map(m => m[1] + ':' + m[2].trim()))];
// A screen template records its code once under the caller's node and once under its own name: keep the named one.
const named = new Set([...lit.values()].filter(e => !e.node.startsWith('(')).map(e => e.code));
for (const e of lit.values()) {
  if (e.node.startsWith('(') && named.has(e.code)) continue;
  e.vars = varsOf(e.code);
  // Named in the plugin, whole or as a quoted prefix the plugin completes ('L:FADEC_EXT_RESET_'+side, 'L:SW_SOV_ELEC_AVN_'+n).
  // A numbered name's stem is specific enough alone; a word-suffixed one ("_L") must be a quoted string the plugin extends.
  const prefixed = v => {
    const stem = v.replace(/\d+$/, ''), word = v.replace(/[^_]+$/, '');
    return (stem !== v && js.includes(stem)) || (word !== v && (js.includes("'" + word + "'") || js.includes('"' + word + '"')));
  };
  e.jsWritten = e.vars.filter(v => v.startsWith('L:') && (js.includes(v) || prefixed(v)));
  console.log(JSON.stringify(e));
}
for (const e of asobo.values()) console.log(JSON.stringify(e));
console.error('lit', lit.size, 'asobo', asobo.size, 'templates', templates.size, 'plugin js', js.length > 0, 'asobo autopilot files', asoboFiles.length);
