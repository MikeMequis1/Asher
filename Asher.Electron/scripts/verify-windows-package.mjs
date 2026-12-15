/**
 * Verify Windows manager package artifacts contain required legal notices.
 *
 * Default checks dist/win-unpacked, Distribution/ (when present), and the portable zip
 * (when present). Run after packaging: node scripts/verify-windows-package.mjs
 */
import crypto from 'node:crypto';
import fs from 'node:fs';
import path from 'node:path';
import { spawnSync } from 'node:child_process';
import { createRequire } from 'node:module';
import { fileURLToPath } from 'node:url';
import {
  distributedComponents,
  loadInventory,
  repoRoot,
  validateManagerPackageDir,
  validatePackageListing
} from './licensing-lib.mjs';
import { validatePayload } from './payload-smoke-test.mjs';

const electronRoot = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const distDir = path.join(electronRoot, 'dist');
let packageDir = path.join(distDir, 'win-unpacked');
let listingFile = null;

for (let i = 2; i < process.argv.length; i += 1) {
  if (process.argv[i] === '--package') packageDir = path.resolve(process.argv[++i]);
  else if (process.argv[i] === '--listing') listingFile = path.resolve(process.argv[++i]);
  else throw new Error(`unknown argument: ${process.argv[i]}`);
}

const inventory = loadInventory();
const failures = [];
const fail = (message) => {
  console.error(`[FAIL] ${message}`);
  failures.push(message);
};
const pass = (message) => console.log(`[OK] ${message}`);

const directoryFailures = validateManagerPackageDir(packageDir, 'windows', inventory);
if (directoryFailures.length === 0) pass(`unpacked package ${packageDir}`);
else for (const message of directoryFailures) fail(message);

function validatePackagedPayload(dir, label) {
  const payloadDir = path.join(dir, 'resources', 'asher-host', 'install-payload');
  const payloadFailures = validatePayload(payloadDir);
  if (payloadFailures.length === 0) {
    pass(`${label} install-payload modules and notices`);
  } else {
    for (const message of payloadFailures) fail(`${label} install-payload: ${message}`);
  }
}

validatePackagedPayload(packageDir, 'unpacked package');

function validateWindowsPackageFiles(dir, label) {
  for (const file of inventory.package.windowsPackageFiles || []) {
    const filePath = path.join(dir, file.path);
    if (!fs.existsSync(filePath)) {
      fail(`${label} missing ${file.path} (${file.component})`);
      continue;
    }
    const actual = crypto.createHash('sha256').update(fs.readFileSync(filePath)).digest('hex');
    if (file.sha256 && actual !== file.sha256.toLowerCase()) {
      fail(`${label} hash mismatch ${file.path}: ${actual} != ${file.sha256}`);
    } else {
      pass(`${label} ${file.path} (${file.component})`);
    }
  }
}

function validateNoDustGameFiles(dir, label) {
  const forbiddenNames = /^(DustAET|DustAET\.real|DustAET\.dll)/i;
  const forbiddenExtensions = /\.(xnb|xwb|xsb|xgs|anm|dsc|dst|nav)$/i;
  const hits = [];
  const walk = (current) => {
    for (const entry of fs.readdirSync(current, { withFileTypes: true })) {
      const full = path.join(current, entry.name);
      if (entry.isDirectory()) {
        walk(full);
      } else if (forbiddenNames.test(entry.name) || forbiddenExtensions.test(entry.name)) {
        hits.push(path.relative(dir, full));
      }
    }
  };
  walk(dir);
  if (hits.length === 0) {
    pass(`${label} contains no Dust game executables/assets/data`);
  } else {
    for (const hit of hits) fail(`${label} contains forbidden Dust content: ${hit}`);
  }
}

validateWindowsPackageFiles(packageDir, 'unpacked package');
validateNoDustGameFiles(packageDir, 'unpacked package');

const ffmpegComponent = inventory.components
  .find((component) => component.id === 'electron')
  ?.bundledComponents?.find((component) => component.id === 'electron-ffmpeg');
if (!ffmpegComponent?.sha256) {
  fail('inventory missing electron-ffmpeg SHA-256');
}

function validateFfmpegBinary(dir, label) {
  const filePath = path.join(dir, 'ffmpeg.dll');
  if (!fs.existsSync(filePath)) {
    fail(`${label} missing ffmpeg.dll`);
    return;
  }
  const bytes = fs.readFileSync(filePath);
  const peOffset = bytes.length > 0x40 ? bytes.readUInt32LE(0x3c) : 0;
  const machine = peOffset + 6 <= bytes.length ? bytes.readUInt16LE(peOffset + 4) : 0;
  const actual = crypto.createHash('sha256').update(bytes).digest('hex');
  if (machine !== 0x8664) {
    fail(`${label} ffmpeg.dll is not PE32 x64 (machine 0x${machine.toString(16)})`);
  }
  if (ffmpegComponent?.sha256 && actual !== ffmpegComponent.sha256.toLowerCase()) {
    fail(`${label} ffmpeg.dll hash mismatch: ${actual} != ${ffmpegComponent.sha256}`);
  } else if (machine === 0x8664) {
    pass(`${label} ffmpeg.dll is official non-proprietary x64 (${actual})`);
  }
}

function validateFfmpegSourceArchive() {
  const sourceName = `Asher-${JSON.parse(fs.readFileSync(path.join(electronRoot, 'package.json'), 'utf8')).version}-ffmpeg-source.zip`;
  const sourcePath = path.join(distDir, sourceName);
  if (!fs.existsSync(sourcePath)) {
    fail(`missing FFmpeg corresponding-source archive ${sourceName}`);
    return;
  }
  const result = spawnSync('tar', ['-tf', sourcePath], { encoding: 'utf8', maxBuffer: 16 * 1024 * 1024 });
  if (result.error || result.status !== 0) {
    fail(`could not list ${sourceName}`);
    return;
  }
  const entries = result.stdout.split(/\r?\n/).filter(Boolean);
  for (const required of ['README.md', 'electron-v45.7.0.tar.gz', 'chromium-ffmpeg-9db86ce5b5b454dfc96c435f9f0723012980c37f.tar.gz']) {
    if (!entries.some((entry) => entry.endsWith(required))) {
      fail(`${sourceName} missing ${required}`);
    }
  }
  if (!result.error && result.status === 0) {
    const hashes = crypto.createHash('sha256').update(fs.readFileSync(sourcePath)).digest('hex');
    pass(`${sourceName} contains Electron + Chromium FFmpeg source (${hashes})`);
  }
}

validateFfmpegBinary(packageDir, 'unpacked package');
validateFfmpegSourceArchive();

function validateAppAsarAssets(dir) {
  const asarPath = path.join(dir, 'resources', 'app.asar');
  if (!fs.existsSync(asarPath)) {
    fail(`package missing resources/app.asar: ${asarPath}`);
    return;
  }
  let asar;
  try {
    const require = createRequire(path.join(electronRoot, 'package.json'));
    asar = require('@electron/asar');
  } catch (err) {
    fail(`@electron/asar unavailable for package asset inspection: ${err.message}`);
    return;
  }
  let entries;
  try {
    entries = asar
      .listPackage(asarPath)
      .map((entry) => entry.replace(/\\/g, '/').replace(/^\/+/, ''))
      .filter(Boolean);
  } catch (err) {
    fail(`could not list app.asar entries: ${err.message}`);
    return;
  }
  const expected = new Map();
  for (const component of distributedComponents(inventory)) {
    for (const binaryPath of component.binaryPaths || []) {
      const normalized = binaryPath.replace(/\\/g, '/');
      // Only source files packed into app.asar live under Asher.Electron/src/.
      if (!normalized.startsWith('Asher.Electron/src/')) continue;
      const asarRelative = normalized.slice('Asher.Electron/'.length);
      const expectedHash =
        component.binarySha256?.[binaryPath] ??
        component.binarySha256?.[normalized] ??
        null;
      expected.set(asarRelative, { component: component.id, hash: expectedHash });
    }
  }
  const allowedDirs = new Set();
  for (const relative of expected.keys()) {
    const segments = relative.split('/');
    for (let i = 1; i < segments.length; i += 1) {
      allowedDirs.add(segments.slice(0, i).join('/'));
    }
  }
  const assetEntries = entries.filter((entry) => entry.startsWith('src/renderer/assets/'));
  for (const entry of assetEntries) {
    if (!expected.has(entry) && !allowedDirs.has(entry)) {
      fail(`app.asar contains unclassified distributed asset: ${entry}`);
    }
  }
  for (const [relative, spec] of expected) {
    if (!entries.includes(relative)) {
      fail(`app.asar missing classified distributed asset (${spec.component}): ${relative}`);
      continue;
    }
    if (!spec.hash) {
      fail(`inventory has no binary SHA-256 for app.asar asset (${spec.component}): ${relative}`);
      continue;
    }
    try {
      // @electron/asar's Filesystem splits paths with path.sep on Windows.
      const asarEntry = relative.split('/').join(path.sep);
      const data = asar.extractFile(asarPath, asarEntry);
      const actual = crypto.createHash('sha256').update(data).digest('hex');
      if (actual !== spec.hash.toLowerCase()) {
        fail(`app.asar asset hash mismatch (${spec.component}) ${relative}: ${actual} != ${spec.hash}`);
      } else {
        pass(`app.asar classified asset ${relative}`);
      }
    } catch (err) {
      fail(`could not extract app.asar asset ${relative}: ${err.message}`);
    }
  }
}

validateAppAsarAssets(packageDir);

const distributionDir = path.join(repoRoot, 'Distribution');
if (fs.existsSync(distributionDir)) {
  const distributionFailures = validateManagerPackageDir(distributionDir, 'windows', inventory);
  if (distributionFailures.length === 0) pass(`Distribution/ ${distributionDir}`);
  else for (const message of distributionFailures) fail(`Distribution/: ${message}`);
  validatePackagedPayload(distributionDir, 'Distribution/');
  validateWindowsPackageFiles(distributionDir, 'Distribution/');
  validateNoDustGameFiles(distributionDir, 'Distribution/');
  validateFfmpegBinary(distributionDir, 'Distribution/');
}

if (listingFile) {
  const entries = fs
    .readFileSync(listingFile, 'utf8')
    .split(/\r?\n/)
    .map((line) => line.trim())
    .filter(Boolean);
  const listingFailures = validatePackageListing(entries, 'windows', inventory);
  if (listingFailures.length === 0) pass(`package listing ${listingFile}`);
  else for (const message of listingFailures) fail(message);
} else if (fs.existsSync(distDir)) {
  const packageVersion = JSON.parse(
    fs.readFileSync(path.join(electronRoot, 'package.json'), 'utf8')
  ).version;
  const expectedZipName = `Asher-${packageVersion}-win-x64.zip`;
  const zipName = fs.existsSync(path.join(distDir, expectedZipName)) ? expectedZipName : null;
  if (!zipName) {
    fail(`missing Windows x64 portable zip ${expectedZipName}`);
  } else {
    const zipPath = path.join(distDir, zipName);
    const result = spawnSync('tar', ['-tf', zipPath], {
      encoding: 'utf8',
      maxBuffer: 64 * 1024 * 1024
    });
    if (result.error || result.status !== 0) {
      fail(`could not list ${zipName}: ${result.error?.message ?? result.stderr ?? 'tar failed'}`);
    } else {
      const entries = result.stdout.split(/\r?\n/).filter(Boolean);
      const zipFailures = validatePackageListing(entries, 'windows', inventory);
      if (zipFailures.length === 0) pass(`zip ${zipName}`);
      else for (const message of zipFailures) fail(`${zipName}: ${message}`);
      const ffmpegEntry = entries.find((entry) => /(?:^|\/)ffmpeg\.dll$/i.test(entry));
      if (!ffmpegEntry) {
        fail(`${zipName} missing ffmpeg.dll`);
      } else {
        const extracted = spawnSync('tar', ['-xOf', zipPath, ffmpegEntry], {
          maxBuffer: 16 * 1024 * 1024
        });
        if (extracted.error || extracted.status !== 0) {
          fail(`${zipName} could not extract ${ffmpegEntry}`);
        } else {
          const actual = crypto.createHash('sha256').update(extracted.stdout).digest('hex');
          if (ffmpegComponent?.sha256 && actual !== ffmpegComponent.sha256.toLowerCase()) {
            fail(`${zipName} ffmpeg.dll hash mismatch: ${actual} != ${ffmpegComponent.sha256}`);
          } else {
            pass(`${zipName} ffmpeg.dll is non-proprietary x64 (${actual})`);
          }
        }
      }
    }
  }
}

if (failures.length > 0) {
  console.error(`[verify-windows] ${failures.length} failure(s)`);
  process.exit(1);
}
console.error('[verify-windows] all checks passed');
