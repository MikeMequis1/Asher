/**
 * Repository and optional package licensing verification.
 *
 * Run from repository root or Asher.Electron:
 *   node Asher.Electron/scripts/licensing-verify.mjs
 *   node scripts/licensing-verify.mjs --windows-payload <install-payload>
 *   node scripts/licensing-verify.mjs --linux-package <unpacked-dir>
 */
import fs from 'node:fs';
import path from 'node:path';
import {
  distributedComponents,
  loadInventory,
  validateManagerPackageDir,
  validatePackageListing,
  validateRepository,
  validateRuntimePayload
} from './licensing-lib.mjs';

function parseArgs(argv) {
  const args = {};
  for (let i = 0; i < argv.length; i += 1) {
    const key = argv[i];
    if (key === '--windows-payload') {
      args.windowsPayload = path.resolve(argv[++i]);
    } else if (key === '--linux-payload') {
      args.linuxPayload = path.resolve(argv[++i]);
    } else if (key === '--windows-package') {
      args.windowsPackage = path.resolve(argv[++i]);
    } else if (key === '--linux-package') {
      args.linuxPackage = path.resolve(argv[++i]);
    } else if (key === '--windows-listing') {
      args.windowsListing = path.resolve(argv[++i]);
    } else if (key === '--linux-listing') {
      args.linuxListing = path.resolve(argv[++i]);
    } else if (key === '--help' || key === '-h') {
      args.help = true;
    } else {
      throw new Error(`unknown argument: ${key}`);
    }
  }
  return args;
}

const args = parseArgs(process.argv.slice(2));
if (args.help) {
  console.log(
    'usage: node licensing-verify.mjs [--windows-payload DIR] [--linux-payload DIR] ' +
      '[--windows-package DIR] [--linux-package DIR] [--windows-listing FILE] [--linux-listing FILE]'
  );
  process.exit(0);
}

const inventory = loadInventory();
const failures = [];

const section = (label, list) => {
  if (list.length === 0) {
    console.log(`[OK] ${label}`);
  } else {
    for (const failure of list) console.error(`[FAIL] ${label}: ${failure}`);
    failures.push(...list);
  }
};

section('repository licensing files', validateRepository());
if (args.windowsPayload) {
  section('Windows runtime payload notices', validateRuntimePayload(args.windowsPayload, 'windows', inventory));
}
if (args.linuxPayload) {
  section('Linux runtime payload notices', validateRuntimePayload(args.linuxPayload, 'linux', inventory));
}
if (args.windowsPackage) {
  section(
    'Windows manager package notices',
    validateManagerPackageDir(args.windowsPackage, 'windows', inventory)
  );
}
if (args.linuxPackage) {
  section(
    'Linux manager package notices',
    validateManagerPackageDir(args.linuxPackage, 'linux', inventory)
  );
}
if (args.windowsListing) {
  const entries = fs
    .readFileSync(args.windowsListing, 'utf8')
    .split(/\r?\n/)
    .map((line) => line.trim())
    .filter(Boolean);
  section('Windows package listing notices', validatePackageListing(entries, 'windows', inventory));
}
if (args.linuxListing) {
  const entries = fs
    .readFileSync(args.linuxListing, 'utf8')
    .split(/\r?\n/)
    .map((line) => line.trim())
    .filter(Boolean);
  section('Linux package listing notices', validatePackageListing(entries, 'linux', inventory));
}

console.log(
  `[licensing] inventory ${inventory.components.length} components, ` +
    `${distributedComponents(inventory).length} distributed, ${failures.length} failure(s)`
);
process.exit(failures.length === 0 ? 0 : 1);
