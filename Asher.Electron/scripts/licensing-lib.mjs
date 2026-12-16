/**
 * Shared licensing inventory and validation helpers.
 *
 * Single source of component/license expectations: licensing/third-party-inventory.json.
 * Used by repository checks, package verifiers and tests so lists are not duplicated in scripts.
 */
import crypto from 'node:crypto';
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

export const repoRoot = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..', '..');

const MIT_TEMPLATE = `MIT License

{copyright}

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.`;

export const RUNTIME_NOTICE_MARKERS = ['Lib.Harmony', '2.4.2', 'MonoMod', 'Mono.Cecil', 'MIT'];
export const AUDIO_NOTICE_MARKERS = ['FAudio', '26.12', 'zlib'];

export function loadInventory(root = repoRoot) {
  const file = path.join(root, 'licensing', 'third-party-inventory.json');
  return JSON.parse(fs.readFileSync(file, 'utf8'));
}

export function sha256File(filePath) {
  return crypto.createHash('sha256').update(fs.readFileSync(filePath)).digest('hex');
}

export function distributedComponents(inventory, platform = null) {
  return inventory.components.filter(
    (component) =>
      component.distributed === true &&
      (!platform || (component.platforms || []).includes(platform))
  );
}

export function uniqueLicenseFilePaths(inventory, canonicalOnly = false) {
  const paths = [];
  for (const component of distributedComponents(inventory)) {
    for (const licenseFile of component.licenseFiles || []) {
      if (canonicalOnly && !licenseFile.path.startsWith('licenses/')) continue;
      if (!paths.includes(licenseFile.path)) paths.push(licenseFile.path);
    }
  }
  return paths.sort();
}

export function requiredPackageRootFiles(inventory) {
  return [
    'LICENSE',
    'THIRD-PARTY-NOTICES.md',
    ...inventory.package.electronNoticeFiles,
    ...uniqueLicenseFilePaths(inventory, true)
  ];
}

export function readExpectedLinuxModules(root = repoRoot) {
  const file = path.join(root, 'Asher.Linux', 'expected-modules.txt');
  if (!fs.existsSync(file)) {
    throw new Error(`missing Linux expected modules list: ${file}`);
  }
  return fs
    .readFileSync(file, 'utf8')
    .split(/\r?\n/)
    .map((line) => line.replace(/#.*/, '').trim())
    .filter(Boolean)
    .sort();
}

export function linuxPayloadForbiddenReason(entry) {
  const normalized = entry.replace(/\\/g, '/');
  const lower = normalized.toLowerCase();
  const base = path.posix.basename(lower);
  if (base === 'faudio.dll') return 'Windows-only FAudio binary';
  if (base === 'asher.patching.musicreplacer.dll') return 'Windows-only MusicReplacer module';
  if (base === 'fna.dll') return 'FNA reference assembly (must be compile-only)';
  if (/^microsoft\.xna\.framework.*\.dll$/.test(base)) return 'Microsoft XNA assembly';
  if (lower.includes('defaultmods/asher.patching.musicreplacer/')) return 'Windows-only MusicReplacer support folder';
  return null;
}

export function normalizeText(text) {
  return text.replace(/^\uFEFF/, '').replace(/\r\n/g, '\n').trimEnd();
}

export function licenseFileFailures(root, inventory) {
  const failures = [];
  for (const component of inventory.components) {
    if (component.distributed === true) {
      if (!component.spdx || ['UNKNOWN', 'REVIEW_REQUIRED'].includes(component.spdx)) {
        failures.push(
          `distributed component ${component.id} has no verified SPDX license (${component.spdx})`
        );
      }
      if (component.status !== 'VERIFIED') {
        failures.push(
          `distributed component ${component.id} has non-verified status ${component.status}`
        );
      }
      if (!component.licenseFiles || component.licenseFiles.length === 0) {
        failures.push(`distributed component ${component.id} has no canonical license file`);
      }
      for (const bundled of component.bundledComponents || []) {
        if (!bundled.spdx || ['UNKNOWN', 'REVIEW_REQUIRED'].includes(bundled.spdx)) {
          failures.push(
            `bundled component ${bundled.id || bundled.name} has no verified SPDX license (${bundled.spdx})`
          );
        }
        if (!bundled.noticeFile) {
          failures.push(`bundled component ${bundled.id || bundled.name} has no notice file`);
        }
      }
    }
    for (const licenseFile of component.licenseFiles || []) {
      const fullPath = path.join(root, licenseFile.path);
      if (!fs.existsSync(fullPath)) {
        failures.push(`missing license text ${licenseFile.path} (${component.id})`);
        continue;
      }
      if (licenseFile.sha256) {
        const actual = sha256File(fullPath);
        if (actual.toLowerCase() !== licenseFile.sha256.toLowerCase()) {
          failures.push(
            `license hash mismatch ${licenseFile.path}: ${actual} != ${licenseFile.sha256}`
          );
        }
      }
      if (licenseFile.verified !== true) {
        failures.push(`license text ${licenseFile.path} is not marked verified`);
      }
    }
    for (const [binaryPath, expectedHash] of Object.entries(component.binarySha256 || {})) {
      const fullPath = path.join(root, binaryPath);
      if (!fs.existsSync(fullPath)) {
        failures.push(`missing binary ${binaryPath} (${component.id})`);
        continue;
      }
      const actual = sha256File(fullPath);
      if (actual.toLowerCase() !== expectedHash.toLowerCase()) {
        failures.push(`binary hash mismatch ${binaryPath}: ${actual} != ${expectedHash}`);
      }
    }
    for (const noticePath of component.extraNoticeFiles || []) {
      if (noticePath.includes('generated')) continue;
      if (!fs.existsSync(path.join(root, noticePath))) {
        failures.push(`missing notice ${noticePath} (${component.id})`);
      }
    }
  }
  return failures;
}

export function distributedAssetClassificationFailures(root, inventory = loadInventory(root)) {
  const failures = [];
  const classified = new Set();
  for (const component of distributedComponents(inventory)) {
    for (const binaryPath of component.binaryPaths || []) {
      const normalized = binaryPath.replace(/\\/g, '/');
      if (normalized.startsWith('Asher.Electron/src/')) {
        classified.add(normalized);
      }
    }
  }

  const assetsRoot = path.join(root, 'Asher.Electron', 'src', 'renderer', 'assets');
  if (fs.existsSync(assetsRoot)) {
    const walk = (dir) => {
      for (const entry of fs.readdirSync(dir, { withFileTypes: true })) {
        const full = path.join(dir, entry.name);
        if (entry.isDirectory()) {
          walk(full);
        } else if (entry.isFile()) {
          const relative = path.relative(root, full).replace(/\\/g, '/');
          if (!classified.has(relative)) {
            failures.push(`distributed asset is not classified in licensing inventory: ${relative}`);
          }
        }
      }
    };
    walk(assetsRoot);
  }

  for (const relative of classified) {
    if (!fs.existsSync(path.join(root, relative))) {
      failures.push(`classified distributed asset missing on disk: ${relative}`);
    }
  }
  return failures;
}

export function validateRepository(root = repoRoot) {
  const failures = [];
  const inventory = loadInventory(root);
  failures.push(...distributedAssetClassificationFailures(root, inventory));

  if (inventory.project.licenseSpdx !== 'MIT') {
    failures.push(`project license must be MIT, found ${inventory.project.licenseSpdx}`);
  }

  const licensePath = path.join(root, inventory.project.licenseFile);
  if (!fs.existsSync(licensePath)) {
    failures.push('missing root LICENSE');
  } else {
    const actual = normalizeText(fs.readFileSync(licensePath, 'utf8'));
    const expected = MIT_TEMPLATE.replace('{copyright}', inventory.project.copyright);
    if (actual !== expected) {
      failures.push('LICENSE does not match the MIT template and recorded copyright line');
    }
    if (/\[year\]|\[fullname\]|placeholder/i.test(actual)) {
      failures.push('LICENSE contains unresolved placeholder text');
    }
  }

  failures.push(...licenseFileFailures(root, inventory));

  for (const forbidden of inventory.package.forbiddenRootLicenseFiles || []) {
    if (fs.existsSync(path.join(root, forbidden))) {
      failures.push(`redundant root license file must be removed: ${forbidden}`);
    }
  }

  const rootNoticePath = path.join(root, inventory.documents.rootNotice);
  if (!fs.existsSync(rootNoticePath)) {
    failures.push(`missing ${inventory.documents.rootNotice}`);
  } else {
    const rootNotice = fs.readFileSync(rootNoticePath, 'utf8');
    for (const component of distributedComponents(inventory)) {
      if (!rootNotice.includes(component.name)) {
        failures.push(`root notice does not mention ${component.name}`);
      }
      if (!rootNotice.includes(component.version)) {
        failures.push(`root notice does not mention ${component.name} version ${component.version}`);
      }
      for (const licenseFile of component.licenseFiles || []) {
        if (!rootNotice.includes(licenseFile.path)) {
          failures.push(`root notice does not reference ${licenseFile.path}`);
        }
      }
      for (const bundled of component.bundledComponents || []) {
        if (!rootNotice.includes(bundled.name)) {
          failures.push(`root notice does not mention bundled component ${bundled.name}`);
        }
        if (!rootNotice.includes(bundled.version)) {
          failures.push(
            `root notice does not mention bundled component ${bundled.name} version ${bundled.version}`
          );
        }
      }
    }
    if (!/does not replace|não substitui/i.test(rootNotice)) {
      failures.push('root notice must state that the Asher MIT license does not replace third-party licenses');
    }
  }

  const runtimeNoticePath = path.join(root, inventory.documents.runtimeNotice);
  if (!fs.existsSync(runtimeNoticePath)) {
    failures.push(`missing ${inventory.documents.runtimeNotice}`);
  } else {
    const notice = fs.readFileSync(runtimeNoticePath, 'utf8');
    for (const marker of RUNTIME_NOTICE_MARKERS) {
      if (!notice.includes(marker)) {
        failures.push(`runtime notice does not contain marker ${marker}`);
      }
    }
  }

  const audioNoticePath = path.join(root, inventory.documents.audioNotice);
  if (!fs.existsSync(audioNoticePath)) {
    failures.push(`missing ${inventory.documents.audioNotice}`);
  } else {
    const notice = fs.readFileSync(audioNoticePath, 'utf8');
    for (const marker of AUDIO_NOTICE_MARKERS) {
      if (!notice.includes(marker)) {
        failures.push(`MusicReplacer notice does not contain marker ${marker}`);
      }
    }
  }

  const audioLicensePath = path.join(root, inventory.documents.audioLicense);
  const faudio = inventory.components.find((component) => component.id === 'faudio');
  if (!fs.existsSync(audioLicensePath)) {
    failures.push(`missing ${inventory.documents.audioLicense}`);
  } else if (faudio) {
    const expected = faudio.licenseFiles[0].sha256.toLowerCase();
    const actual = sha256File(audioLicensePath);
    if (actual !== expected) {
      failures.push(`MusicReplacer module LICENSE hash mismatch: ${actual} != ${expected}`);
    }
  }

  const docsPath = path.join(root, inventory.documents.licensingDoc);
  if (!fs.existsSync(docsPath)) {
    failures.push(`missing ${inventory.documents.licensingDoc}`);
  } else {
    const docs = fs.readFileSync(docsPath, 'utf8');
    for (const needle of ['MIT', 'THIRD-PARTY-NOTICES.md', 'CycloneDX', 'Dust: An Elysian Tail']) {
      if (!docs.includes(needle)) {
        failures.push(`docs/Licensing.md does not mention ${needle}`);
      }
    }
    if (/Project license: not chosen|There is \*\*no root `LICENSE`\*\*/i.test(docs)) {
      failures.push('docs/Licensing.md still contains the retired no-license statement');
    }
  }

  for (const readme of ['README.md', 'README.pt-BR.md']) {
    const readmePath = path.join(root, readme);
    if (!fs.existsSync(readmePath)) {
      failures.push(`missing ${readme}`);
      continue;
    }
    const text = fs.readFileSync(readmePath, 'utf8');
    for (const needle of ['LICENSE', 'THIRD-PARTY-NOTICES.md', 'docs/Licensing.md']) {
      if (!text.includes(needle)) {
        failures.push(`${readme} does not reference ${needle}`);
      }
    }
  }

  const packagePath = path.join(root, 'Asher.Electron', 'package.json');
  if (!fs.existsSync(packagePath)) {
    failures.push('missing Asher.Electron/package.json');
  } else {
    const packageJson = JSON.parse(fs.readFileSync(packagePath, 'utf8'));
    const extraFiles = JSON.stringify(packageJson.build?.extraFiles ?? []);
    for (const requiredSource of ['../LICENSE', '../THIRD-PARTY-NOTICES.md', '../licenses/third-party']) {
      if (!extraFiles.includes(requiredSource)) {
        failures.push(`Asher.Electron package build.extraFiles missing ${requiredSource}`);
      }
    }
  }

  const windowsStaging = path.join(root, 'Asher.Host', 'InstallPayload.targets');
  if (fs.existsSync(windowsStaging)) {
    const text = fs.readFileSync(windowsStaging, 'utf8');
    for (const needle of ['THIRD-PARTY-NOTICES.md', 'native\\LICENSE']) {
      if (!text.includes(needle)) failures.push(`InstallPayload.targets does not reference ${needle}`);
    }
  }

  const expectedModulesPath = path.join(root, 'Asher.Linux', 'expected-modules.txt');
  if (!fs.existsSync(expectedModulesPath)) {
    failures.push('missing Asher.Linux/expected-modules.txt');
  } else {
    const expectedModules = readExpectedLinuxModules(root);
    if (!expectedModules.includes('Asher.Patching.ContentPatcher')) {
      failures.push('Linux expected modules list omits Asher.Patching.ContentPatcher');
    }
  }

  const linuxBuild = path.join(root, 'Asher.Linux', 'build.sh');
  if (fs.existsSync(linuxBuild) && !fs.readFileSync(linuxBuild, 'utf8').includes('THIRD-PARTY-NOTICES.md')) {
    failures.push('Asher.Linux/build.sh does not stage THIRD-PARTY-NOTICES.md');
  }
  const linuxManagedBuild = path.join(root, 'Asher.Linux', 'build-managed.sh');
  if (fs.existsSync(linuxManagedBuild)) {
    const text = fs.readFileSync(linuxManagedBuild, 'utf8');
    for (const needle of ['expected-modules.txt', 'FNA_ZIP_SHA256', 'Roslyn/bincore/csc.dll']) {
      if (!text.includes(needle)) failures.push(`build-managed.sh does not reference ${needle}`);
    }
  }
  const linuxStage = path.join(root, 'Asher.Electron', 'scripts', 'stage-linux-payload.mjs');
  if (fs.existsSync(linuxStage)) {
    const text = fs.readFileSync(linuxStage, 'utf8');
    for (const needle of ['THIRD-PARTY-NOTICES.md', 'expected-modules.txt']) {
      if (!text.includes(needle)) failures.push(`stage-linux-payload.mjs does not reference ${needle}`);
    }
  }
  const linuxDeployment = path.join(root, 'Asher.Services', 'Platform', 'LinuxRuntimeDeployment.cs');
  if (
    fs.existsSync(linuxDeployment) &&
    !fs.readFileSync(linuxDeployment, 'utf8').includes('THIRD-PARTY-NOTICES.md')
  ) {
    failures.push('LinuxRuntimeDeployment.cs does not require THIRD-PARTY-NOTICES.md');
  }

  return failures;
}

export function validateRuntimePayload(payloadDir, platform, inventory = loadInventory()) {
  const failures = [];
  if (!fs.existsSync(payloadDir)) {
    failures.push(`runtime payload missing: ${payloadDir}`);
    return failures;
  }

  const noticePath = path.join(payloadDir, 'THIRD-PARTY-NOTICES.md');
  if (!fs.existsSync(noticePath)) {
    failures.push(`missing runtime notice ${noticePath}`);
  } else {
    const notice = fs.readFileSync(noticePath, 'utf8');
    for (const marker of RUNTIME_NOTICE_MARKERS) {
      if (!notice.includes(marker)) {
        failures.push(`payload runtime notice missing marker ${marker}`);
      }
    }
  }

  if (platform === 'windows') {
    const audioDir = path.join(payloadDir, 'DefaultMods', 'Asher.Patching.MusicReplacer');
    const faudio = inventory.components.find((component) => component.id === 'faudio');
    const faudioHash = faudio.binarySha256['Patches/Asher.Patching.MusicReplacer/native/FAudio.dll'];
    const faudioLicenseHash = faudio.licenseFiles[0].sha256;
    const required = [
      ['FAudio.dll', faudioHash],
      ['LICENSE', faudioLicenseHash]
    ];
    for (const [name, expectedHash] of required) {
      const filePath = path.join(audioDir, name);
      if (!fs.existsSync(filePath)) {
        failures.push(`missing MusicReplacer support file ${filePath}`);
      } else {
        const actual = sha256File(filePath);
        if (actual.toLowerCase() !== expectedHash.toLowerCase()) {
          failures.push(`MusicReplacer support file hash mismatch ${filePath}: ${actual} != ${expectedHash}`);
        }
      }
    }
    const audioNotice = path.join(audioDir, 'THIRD-PARTY-NOTICES.md');
    if (!fs.existsSync(audioNotice)) {
      failures.push(`missing MusicReplacer support notice ${audioNotice}`);
    } else {
      const text = fs.readFileSync(audioNotice, 'utf8');
      for (const marker of [...AUDIO_NOTICE_MARKERS, faudioHash]) {
        if (!text.includes(marker)) failures.push(`MusicReplacer notice missing marker ${marker}`);
      }
    }
  }

  return failures;
}

export function validateLinuxPayloadDir(payloadDir, inventory = loadInventory(), root = repoRoot) {
  const failures = [];
  if (!fs.existsSync(payloadDir)) {
    failures.push(`Linux runtime payload missing: ${payloadDir}`);
    return failures;
  }
  failures.push(...validateRuntimePayload(payloadDir, 'linux', inventory));
  const expectedModules = readExpectedLinuxModules(root);
  if (expectedModules.length === 0) {
    failures.push('Linux expected modules list is empty');
  }

  const expectedModuleFiles = expectedModules.map((name) => `${name}.dll`).sort();
  const modsDir = path.join(payloadDir, 'DefaultMods');
  if (!fs.existsSync(modsDir)) {
    failures.push(`Linux payload DefaultMods directory missing: ${modsDir}`);
  } else {
    const present = fs
      .readdirSync(modsDir)
      .filter((name) => name.startsWith('Asher.Patching.') && name.endsWith('.dll'))
      .sort();
    for (const expected of expectedModuleFiles) {
      if (!present.includes(expected)) {
        failures.push(`Linux payload missing expected module: ${expected}`);
      }
    }
    for (const mod of present) {
      if (!expectedModuleFiles.includes(mod)) {
        failures.push(`Linux payload has unexpected module: ${mod}`);
      }
    }
  }

  const walk = (dir, relative = '') => {
    for (const entry of fs.readdirSync(dir, { withFileTypes: true })) {
      const rel = relative ? `${relative}/${entry.name}` : entry.name;
      if (entry.isDirectory()) {
        walk(path.join(dir, entry.name), rel);
      } else if (entry.isFile()) {
        const reason = linuxPayloadForbiddenReason(rel);
        if (reason) failures.push(`Linux payload contains forbidden ${reason}: ${rel}`);
      }
    }
  };
  walk(payloadDir);
  return failures;
}

export function validateLinuxPayloadListing(entries, inventory = loadInventory(), root = repoRoot) {
  const failures = [];
  const expectedModules = readExpectedLinuxModules(root).map((name) => `${name}.dll`).sort();
  if (expectedModules.length === 0) failures.push('Linux expected modules list is empty');
  const normalized = entries.map((entry) => entry.replace(/\\/g, '/').replace(/^\.\//, ''));

  for (const entry of normalized) {
    const reason = linuxPayloadForbiddenReason(entry);
    if (reason) failures.push(`Linux package listing contains forbidden ${reason}: ${entry}`);
  }

  const payloadPrefix = 'resources/asher-host/install-payload/';
  const payloadEntries = normalized.filter((entry) =>
    entry === payloadPrefix.slice(0, -1) || entry.includes(`/${payloadPrefix}`)
  );
  if (payloadEntries.length === 0) {
    failures.push('Linux package listing missing resources/asher-host/install-payload/');
    return failures;
  }
  const mods = new Set();
  for (const entry of payloadEntries) {
    const marker = `/${payloadPrefix}DefaultMods/`;
    const start = entry.indexOf(marker);
    if (start === -1) continue;
    const rest = entry.slice(start + marker.length);
    if (rest && !rest.includes('/') && rest.startsWith('Asher.Patching.') && rest.endsWith('.dll')) {
      mods.add(rest);
    }
  }
  for (const expected of expectedModules) {
    if (!mods.has(expected)) failures.push(`Linux package listing missing expected module: ${expected}`);
  }
  for (const mod of [...mods].sort()) {
    if (!expectedModules.includes(mod)) {
      failures.push(`Linux package listing has unexpected module: ${mod}`);
    }
  }
  return failures;
}

export function packageRootLicenseFailures(packageDir, inventory = loadInventory()) {
  const failures = [];
  for (const forbidden of inventory.package.forbiddenRootLicenseFiles || []) {
    if (fs.existsSync(path.join(packageDir, forbidden))) {
      failures.push(`package root contains redundant license file: ${forbidden}`);
    }
  }
  for (const relative of requiredPackageRootFiles(inventory)) {
    const filePath = path.join(packageDir, relative);
    if (!fs.existsSync(filePath)) {
      failures.push(`package root missing ${relative}`);
      continue;
    }
    const stat = fs.statSync(filePath);
    if (!stat.isFile() || stat.size === 0) {
      failures.push(`package root file empty or not a file: ${relative}`);
      continue;
    }
    const component = distributedComponents(inventory).find((item) =>
      (item.licenseFiles || []).some((licenseFile) => licenseFile.path === relative)
    );
    if (component) {
      const expected = component.licenseFiles.find((licenseFile) => licenseFile.path === relative).sha256;
      const actual = sha256File(filePath);
      if (expected && actual.toLowerCase() !== expected.toLowerCase()) {
        failures.push(`packaged license hash mismatch ${relative}: ${actual} != ${expected}`);
      }
    }
  }
  const chromiumPath = path.join(packageDir, 'LICENSES.chromium.html');
  if (fs.existsSync(chromiumPath)) {
    if (fs.statSync(chromiumPath).size < 1024) {
      failures.push('LICENSES.chromium.html is unexpectedly small');
    } else {
      const chromiumNotices = fs.readFileSync(chromiumPath, 'utf8');
      for (const marker of [
        'Chromium software is made available as source code',
        'Node.js is licensed for use as follows',
        'FFmpeg'
      ]) {
        if (!chromiumNotices.includes(marker)) {
          failures.push(`LICENSES.chromium.html does not contain marker ${marker}`);
        }
      }
    }
  }
  const electronPath = path.join(packageDir, 'LICENSE.electron.txt');
  if (fs.existsSync(electronPath)) {
    const text = fs.readFileSync(electronPath, 'utf8');
    if (!text.includes('Electron') && !text.includes('GitHub')) {
      failures.push('LICENSE.electron.txt does not contain Electron attribution');
    }
  }
  return failures;
}

export function validateManagerPackageDir(packageDir, platform, inventory = loadInventory()) {
  const failures = [];
  if (!fs.existsSync(packageDir)) {
    failures.push(`package directory missing: ${packageDir}`);
    return failures;
  }
  failures.push(...packageRootLicenseFailures(packageDir, inventory));
  if (platform === 'windows') {
    for (const file of inventory.package.windowsPackageFiles || []) {
      if (file.unpackedRequired !== false && !fs.existsSync(path.join(packageDir, file.path))) {
        failures.push(`Windows package missing ${file.path} (${file.component})`);
      }
    }
  }
  const runtimeNoticeRelative =
    platform === 'linux'
      ? inventory.package.linuxRuntimeNotice
      : inventory.package.windowsRuntimeNotice;
  const payloadDir = path.dirname(path.join(packageDir, runtimeNoticeRelative));
  if (platform === 'linux') {
    failures.push(...validateLinuxPayloadDir(payloadDir, inventory));
  } else {
    failures.push(...validateRuntimePayload(payloadDir, platform, inventory));
  }
  return failures;
}

export function validatePackageListing(entries, platform, inventory = loadInventory()) {
  const failures = [];
  const normalized = entries.map((entry) => entry.replace(/\\/g, '/').replace(/^\.\//, ''));
  const has = (relative) =>
    normalized.some((entry) => entry === relative || entry.endsWith(`/${relative}`));

  for (const forbidden of inventory.package.forbiddenRootLicenseFiles || []) {
    const present = normalized.some((entry) => {
      const parts = entry.split('/');
      return parts[parts.length - 1] === forbidden && !parts.includes('licenses');
    });
    if (present) failures.push(`${platform} package listing contains redundant license file: ${forbidden}`);
  }

  const required = new Set([
    'LICENSE',
    'THIRD-PARTY-NOTICES.md',
    ...inventory.package.electronNoticeFiles,
    ...uniqueLicenseFilePaths(inventory, true)
  ]);
  required.add(
    platform === 'linux'
      ? inventory.package.linuxRuntimeNotice
      : inventory.package.windowsRuntimeNotice
  );
  if (platform === 'windows') {
    required.add('resources/asher-host/install-payload/DefaultMods/Asher.Patching.MusicReplacer/LICENSE');
    required.add('resources/asher-host/install-payload/DefaultMods/Asher.Patching.MusicReplacer/FAudio.dll');
    required.add('resources/asher-host/install-payload/DefaultMods/Asher.Patching.MusicReplacer/THIRD-PARTY-NOTICES.md');
    // Note: resources/elevate.exe is injected by the NSIS target into win-unpacked and the
    // installer; electron-builder's ZIP target can be built before that injection. The helper's
    // license is always present through licenses/third-party/elevate/LICENSE.txt.
    for (const file of inventory.package.windowsPackageFiles || []) {
      if (file.requiredInListingPlatforms?.includes(platform)) required.add(file.path);
    }
  }
  for (const relative of required) {
    if (!has(relative)) failures.push(`${platform} package listing missing ${relative}`);
  }
  if (platform === 'linux') {
    failures.push(...validateLinuxPayloadListing(normalized, inventory));
  }
  return failures;
}
