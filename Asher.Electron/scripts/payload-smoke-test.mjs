/**
 * Verify install-payload is bundled next to Asher.Host.exe after dotnet build, including the
 * third-party notices that must travel with the distributed binaries.
 * Run: node scripts/payload-smoke-test.mjs
 *
 * The script also runs a negative self-test: a payload without the 0Harmony notice must be rejected.
 */
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import crypto from 'node:crypto';
import { fileURLToPath } from 'node:url';

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const repoRoot = path.resolve(__dirname, '..', '..');

const REQUIRED_MOD_FILES = [
  'Asher.Patching.DebugEnabler.dll',
  'Asher.Patching.IntroSkipper.dll',
  'Asher.Patching.MuteVoiceActing.dll',
  'Asher.Patching.OverheatDisabler.dll',
  'Asher.Patching.ContentPatcher.dll',
  'Asher.Patching.RichPresence.dll',
  'Asher.Patching.PrevStateFix.dll',
  'Asher.Patching.SwitchLang.dll',
  'Asher.Patching.FullscreenSwitch.dll',
  'Asher.Patching.SessionState.dll',
  'Asher.Patching.DisableAirSeek.dll',
  'Asher.Patching.DisableDropDespawn.dll',
  'Asher.Patching.MusicReplacer.dll'
];

// Optional mods may be absent from a valid payload. Each entry carries the reason it is optional.
const OPTIONAL_MOD_FILES = [
  // Needs the XNA 4.0 GAC assemblies at build time.
  'Asher.Patching.GraphicsDeprofiler.dll'
];

const OPTIONAL_MOD_REASONS = new Map([
  ['Asher.Patching.GraphicsDeprofiler.dll', 'needs XNA 4.0 GAC']
]);

/** Runtime files copied into <game>/Asher/. Mirrors WindowsRuntimeDeployment.RequiredRuntimeFiles. */
const REQUIRED_RUNTIME_FILES = [
  'Asher.Launcher.exe',
  'Asher.Runtime.dll',
  'Asher.Runtime.Staging.dll',
  'Asher.SDK.dll',
  '0Harmony.dll',
  'THIRD-PARTY-NOTICES.md'
];

/** Distributed third-party binaries and the notice that must accompany them. */
const THIRD_PARTY_NOTICES = [
  {
    relative: 'THIRD-PARTY-NOTICES.md',
    markers: ['Lib.Harmony', 'MonoMod', 'Mono.Cecil', 'MIT'],
    reason: '0Harmony.dll (Lib.Harmony + MonoMod + Mono.Cecil)'
  }
];

const REQUIRED_SUPPORT_FILES = [
  {
    relative: path.join('Asher.Patching.MusicReplacer', 'FAudio.dll'),
    sha256: '739e1f6c584e52f92bba33b79b256555b05aaf0298f46c2c093dfe49f62e0640'
  },
  { relative: path.join('Asher.Patching.MusicReplacer', 'LICENSE'), sha256: null },
  { relative: path.join('Asher.Patching.MusicReplacer', 'THIRD-PARTY-NOTICES.md'), sha256: null }
];

/**
 * Validate one payload directory. Returns a list of failure messages; an empty list means valid.
 * @param {string} payloadDir
 * @returns {string[]}
 */
export function validatePayload(payloadDir) {
  const failures = [];

  if (!fs.existsSync(payloadDir)) {
    failures.push(`install-payload directory missing: ${payloadDir}`);
    return failures;
  }

  for (const fileName of REQUIRED_RUNTIME_FILES) {
    if (!fs.existsSync(path.join(payloadDir, fileName))) {
      failures.push(`missing ${fileName}`);
    }
  }

  for (const notice of THIRD_PARTY_NOTICES) {
    const noticePath = path.join(payloadDir, notice.relative);
    if (!fs.existsSync(noticePath)) {
      // Reported once with the binary it covers so the negative test can assert on the cause.
      failures.push(`missing third-party notice ${notice.relative} for ${notice.reason}`);
      continue;
    }
    const content = fs.readFileSync(noticePath, 'utf8');
    for (const marker of notice.markers) {
      if (!content.includes(marker)) {
        failures.push(`notice ${notice.relative} does not mention ${marker}`);
      }
    }
  }

  const defaultModsDir = path.join(payloadDir, 'DefaultMods');
  if (!fs.existsSync(defaultModsDir)) {
    failures.push('DefaultMods directory missing');
    return failures;
  }

  const knownMods = [...REQUIRED_MOD_FILES, ...OPTIONAL_MOD_FILES];
  const defaultModEntries = fs.readdirSync(defaultModsDir, { withFileTypes: true });
  const stagedMods = defaultModEntries.filter((entry) => entry.isFile() && entry.name.endsWith('.dll')).map((entry) => entry.name);
  const unexpected = stagedMods.filter((name) => !knownMods.includes(name));
  if (unexpected.length > 0) {
    failures.push(`unexpected mods in DefaultMods: ${unexpected.join(', ')}`);
  }
  const unexpectedDirs = defaultModEntries
    .filter((entry) => entry.isDirectory() && entry.name !== 'Asher.Patching.MusicReplacer')
    .map((entry) => entry.name);
  if (unexpectedDirs.length > 0) {
    failures.push(`unexpected directories in DefaultMods: ${unexpectedDirs.join(', ')}`);
  }

  for (const fileName of REQUIRED_MOD_FILES) {
    if (!fs.existsSync(path.join(defaultModsDir, fileName))) {
      failures.push(`missing default mod ${fileName}`);
    }
  }

  // An optional mod belongs in DefaultMods only. A copy in the payload root would be staged twice
  // by different code paths and defeat the "optional, absent by default" classification.
  const misplacedOptional = OPTIONAL_MOD_FILES.filter((name) =>
    fs.existsSync(path.join(payloadDir, name))
  );
  if (misplacedOptional.length > 0) {
    failures.push(`optional mod staged outside DefaultMods: ${misplacedOptional.join(', ')}`);
  }

  for (const required of REQUIRED_SUPPORT_FILES) {
    const filePath = path.join(defaultModsDir, required.relative);
    if (!fs.existsSync(filePath)) {
      failures.push(`missing required support file: DefaultMods/${required.relative}`);
      continue;
    }
    if (required.sha256 !== null) {
      const hash = crypto.createHash('sha256').update(fs.readFileSync(filePath)).digest('hex');
      if (hash !== required.sha256) {
        failures.push(`support file hash mismatch: DefaultMods/${required.relative} (${hash})`);
      }
    }
  }

  return failures;
}

/**
 * Negative self-test: build a payload with every file but the notice and assert the validator
 * rejects it. Runs on every invocation so a weakened validator is noticed immediately.
 * @returns {string[]}
 */
export function runNegativePayloadTests() {
  const failures = [];
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'asher-payload-neg-'));
  try {
    for (const fileName of REQUIRED_RUNTIME_FILES) {
      if (fileName === 'THIRD-PARTY-NOTICES.md') continue;
      fs.writeFileSync(path.join(dir, fileName), '');
    }
    const defaultModsDir = path.join(dir, 'DefaultMods');
    fs.mkdirSync(defaultModsDir);
    for (const fileName of REQUIRED_MOD_FILES) {
      fs.writeFileSync(path.join(defaultModsDir, fileName), '');
    }
    const supportDir = path.join(defaultModsDir, 'Asher.Patching.MusicReplacer');
    fs.mkdirSync(supportDir);
    for (const support of REQUIRED_SUPPORT_FILES) {
      fs.writeFileSync(path.join(defaultModsDir, support.relative), '');
    }
    fs.mkdirSync(path.join(defaultModsDir, 'Asher.Patching.Audio'));

    const negative = validatePayload(dir);
    const caughtNotice = negative.some(
      (message) => message.includes('THIRD-PARTY-NOTICES.md') && message.includes('Lib.Harmony')
    );
    if (!caughtNotice) {
      failures.push('negative test: payload without the 0Harmony notice was not rejected');
    }
    const caughtLegacyDir = negative.some(
      (message) => message.includes('unexpected directories in DefaultMods') && message.includes('Asher.Patching.Audio')
    );
    if (!caughtLegacyDir) {
      failures.push('negative test: legacy Asher.Patching.Audio directory was not rejected');
    }
  } finally {
    fs.rmSync(dir, { recursive: true, force: true });
  }
  return failures;
}

function main() {
  let failures = 0;

  const fail = (message) => {
    console.error(`[FAIL] ${message}`);
    failures++;
  };
  const pass = (message) => console.error(`[OK] ${message}`);

  const hostDirs = [
    path.join(repoRoot, 'Asher.Host', 'bin', 'x86', 'Debug', 'net8.0'),
    path.join(repoRoot, 'Asher.Host', 'bin', 'x86', 'Release', 'net8.0')
  ];

  // Newest build wins: build:host writes Release, build:host:debug writes Debug, and a stale
  // payload from the other configuration must not decide the result.
  let hostDir = null;
  let newest = 0;
  for (const candidate of hostDirs) {
    const exe = path.join(candidate, 'Asher.Host.exe');
    if (!fs.existsSync(exe)) continue;
    const stamp = fs.statSync(exe).mtimeMs;
    if (stamp > newest) {
      newest = stamp;
      hostDir = candidate;
    }
  }

  if (!hostDir) {
    fail('Asher.Host.exe not found — run: npm run build:host:debug');
    process.exit(1);
  }

  pass(`host output: ${hostDir}`);
  const payloadDir = path.join(hostDir, 'install-payload');
  const payloadFailures = validatePayload(payloadDir);
  if (payloadFailures.length === 0) {
    pass('install-payload structure, mods and third-party notices');
    for (const fileName of REQUIRED_RUNTIME_FILES) pass(fileName);
    for (const fileName of REQUIRED_MOD_FILES) pass(`DefaultMods/${fileName}`);
    for (const notice of THIRD_PARTY_NOTICES) pass(`${notice.relative} (${notice.reason})`);
    for (const support of REQUIRED_SUPPORT_FILES) pass(`DefaultMods/${support.relative}`);
    for (const fileName of OPTIONAL_MOD_FILES) {
      if (fs.existsSync(path.join(payloadDir, 'DefaultMods', fileName))) {
        pass(`DefaultMods/${fileName} (optional, present)`);
      } else {
        console.error(
          `[WARN] optional mod not staged: ${fileName} (${OPTIONAL_MOD_REASONS.get(fileName)})`
        );
      }
    }
  } else {
    for (const message of payloadFailures) fail(message);
  }

  const negativeFailures = runNegativePayloadTests();
  if (negativeFailures.length === 0) {
    pass('negative tests: missing 0Harmony notice and legacy Audio directory are rejected');
  } else {
    for (const message of negativeFailures) fail(message);
  }

  process.exit(failures === 0 ? 0 : 1);
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  main();
}
