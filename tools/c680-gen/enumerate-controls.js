// Prints every interaction node the Skyward Citation Sovereign+ model declares — the NODE_ID
// (else ID / ANIM_NAME) of every UseTemplate of an interaction template in SOV_Logic.xml,
// SOV_Animations.xml and SOV_Circuit_Breakers.xml (where the package has it), outside XML
// comments — one per line, sorted. The interaction-surface test compares this list with the
// definition's coverage map.
// Run: node tools/c680-gen/enumerate-controls.js   (C680_PKG overrides the package folder; MSFS 2020's Community
// folder is tried when the 2024 one is absent; exit 2 when there is no package)
const fs = require('fs'), path = require('path');
const model = require('./c680-package').modelFolder();
const INTERACTION = /^(ASOBO_GT_Switch|ASOBO_GT_Push_Button|ASOBO_GT_Toggle|ASOBO_Interaction_Base_Template|SW_SOV_.*(Push|Switch|Knob|Lever|Button|Handle|Toggle)|SW_SOV_GT_Switch|SKYWARD_GT_Circuit_Breaker|ASOBO_ELECTRICAL_|ASOBO_HANDLING_|ASOBO_AUTOPILOT_|ASOBO_SAFETY_|ASOBO_FUEL_|ASOBO_ENGINE_|ASOBO_LIGHTING_|ASOBO_INSTRUMENT_|WT_G3000_|SW_Sovereign_)/;
const nodes = new Set();
for (const file of ['SOV_Logic.xml', 'SOV_Animations.xml', 'SOV_Circuit_Breakers.xml']) {
  if (!fs.existsSync(path.join(model, file))) continue;   // MSFS 2020 ships no SOV_Circuit_Breakers.xml
  const xml = fs.readFileSync(path.join(model, file), 'utf8').replace(/<!--[\s\S]*?-->/g, '');   // a commented-out node is not in the model
  for (const m of xml.matchAll(/<UseTemplate Name="([^"]+)"\s*(\/>|>([\s\S]*?)<\/UseTemplate>)/g)) {
    const name = m[1]; if (!INTERACTION.test(name)) continue;
    const body = m[3] || '';
    const id = (body.match(/<NODE_ID>([^<#]+)<\/NODE_ID>/) || body.match(/<ANIM_NAME>([^<#]+)<\/ANIM_NAME>/) || body.match(/<ID>([^<#]+)<\/ID>/) || [])[1];
    nodes.add(id ? id.trim() : '(' + name + ')');
  }
}
for (const n of [...nodes].sort()) console.log(n);
console.error('nodes', nodes.size);
