// Finds the Skyward Citation Sovereign+ package for the c680-gen tools: C680_PKG when set (that folder only), else
// MSFS 2024's Community folder, else MSFS 2020's. With none found, says where it looked and exits 2, which the tests
// read as "not installed here" (a missing package never prints an empty list and exit 0).
const fs = require('fs'), path = require('path');

const PACKAGE = 'skyward-cessna-citation-c680';

function candidates() {
  if (process.env.C680_PKG) return [process.env.C680_PKG];
  return [
    path.join(process.env.LOCALAPPDATA || '', 'Packages/Microsoft.Limitless_8wekyb3d8bbwe/LocalCache/Packages/Community', PACKAGE),
    path.join(process.env.APPDATA || '', 'Microsoft Flight Simulator/Packages/Community', PACKAGE),
  ];
}

/** The package folder; exits 2 when there is none. */
function packageFolder() {
  const list = candidates();
  const pkg = list.find(p => fs.existsSync(p));
  if (!pkg) { console.error('no C680 package in ' + list.join(' or ')); process.exit(2); }
  return pkg;
}

/** The package's model folder; exits 2 when the package or the folder is missing. */
function modelFolder(pkg) {
  const model = path.join(pkg || packageFolder(), 'SimObjects/Airplanes/cessna-citation-c680/model');
  if (!fs.existsSync(model)) { console.error('no model folder at ' + model); process.exit(2); }
  return model;
}

module.exports = { packageFolder, modelFolder };
