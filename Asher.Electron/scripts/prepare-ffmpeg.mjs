/**
 * Prepares the official Electron FFmpeg build without proprietary codecs and the exact
 * corresponding source bundle for the Windows x64 distribution.
 *
 * Downloads are pinned by URL + SHA-256; cached under Asher.Electron/build/ffmpeg/ (gitignored).
 * Run: node scripts/prepare-ffmpeg.mjs
 */
import crypto from 'node:crypto';
import fs from 'node:fs';
import path from 'node:path';
import { spawnSync } from 'node:child_process';
import { Readable } from 'node:stream';
import { pipeline } from 'node:stream/promises';
import { fileURLToPath } from 'node:url';

const electronRoot = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const repoRoot = path.resolve(electronRoot, '..');
const cacheDir = path.join(electronRoot, 'build', 'ffmpeg');
const distDir = path.join(electronRoot, 'dist');
const packageJson = JSON.parse(fs.readFileSync(path.join(electronRoot, 'package.json'), 'utf8'));

const ELECTRON_VERSION = '45.7.0';
const CHROMIUM_VERSION = '156.0.8078.129';
const FFMPEG_REVISION = '9db86ce5b5b454dfc96c435f9f0723012980c37f';
const ELECTRON_SOURCE_TREE_SHA =
  '9c2248e87bee8297fe8a89a29ee02abdf5306eb9638dec67deee53769f33c281';
const FFMPEG_SOURCE_TREE_SHA =
  '97fc014bf365149abdfed3911247e5e883675641cd3959794855f0b686fea46c';
const FFMPEG_ASSET_URL =
  `https://github.com/electron/electron/releases/download/v${ELECTRON_VERSION}/ffmpeg-v${ELECTRON_VERSION}-win32-x64.zip`;
const FFMPEG_ASSET_SHA = '8f978142f682b048c9b592d44d21d460fd82fdd8b67de5601dd9f69e4a9ae67f';
const FFMPEG_DLL_SHA = '747984599af003ef90a65df370362ae70d98f314a2a15c19a389c59caefa167d';

function sha256File(file) {
  return crypto.createHash('sha256').update(fs.readFileSync(file)).digest('hex');
}

function treeDigest(root) {
  const files = [];
  const walk = (dir, relative = '') => {
    const entries = fs
      .readdirSync(dir, { withFileTypes: true })
      .sort((a, b) => (a.name < b.name ? -1 : a.name > b.name ? 1 : 0));
    for (const entry of entries) {
      const full = path.join(dir, entry.name);
      const rel = relative ? `${relative}/${entry.name}` : entry.name;
      if (entry.isDirectory()) walk(full, rel);
      else if (entry.isFile()) files.push(rel);
    }
  };
  walk(root);
  const hash = crypto.createHash('sha256');
  for (const relative of files) {
    const bytes = fs.readFileSync(path.join(root, relative));
    const fileHash = crypto.createHash('sha256').update(bytes).digest('hex');
    hash.update(`${relative}\0${bytes.length}\0${fileHash}\n`);
  }
  return { count: files.length, digest: hash.digest('hex') };
}

async function downloadTo(url, dest) {
  fs.mkdirSync(path.dirname(dest), { recursive: true });
  let lastError = null;
  for (let attempt = 1; attempt <= 3; attempt += 1) {
    console.error(`[prepare-ffmpeg] downloading ${url} (attempt ${attempt})`);
    const temp = `${dest}.part`;
    try {
      const response = await fetch(url, {
        redirect: 'follow',
        headers: { 'User-Agent': 'Asher-Final-Closure' }
      });
      if (!response.ok || !response.body) {
        throw new Error(`download failed (${response.status}): ${url}`);
      }
      await pipeline(Readable.fromWeb(response.body), fs.createWriteStream(temp));
      fs.renameSync(temp, dest);
      return;
    } catch (error) {
      lastError = error;
      fs.rmSync(temp, { force: true });
      if (attempt < 3) await new Promise((resolve) => setTimeout(resolve, 2000 * attempt));
    }
  }
  throw lastError;
}

async function ensureSourceArchive(url, dest, expectedTreeSha, label) {
  const verify = () => {
    const extractDir = fs.mkdtempSync(path.join(cacheDir, 'verify-'));
    try {
      const result = spawnSync('tar', ['-xzf', dest, '-C', extractDir], { encoding: 'utf8' });
      if (result.status !== 0) return null;
      const entries = fs.readdirSync(extractDir, { withFileTypes: true });
      const onlyDirectory = entries.length === 1 && entries[0].isDirectory();
      return treeDigest(onlyDirectory ? path.join(extractDir, entries[0].name) : extractDir);
    } finally {
      fs.rmSync(extractDir, { recursive: true, force: true });
    }
  };
  if (fs.existsSync(dest)) {
    const existing = verify();
    if (existing?.digest === expectedTreeSha) {
      console.error(`[prepare-ffmpeg] cached ${path.basename(dest)} (${label} tree verified)`);
      return existing;
    }
    fs.rmSync(dest, { force: true });
  }
  await downloadTo(url, dest);
  const actual = verify();
  if (actual?.digest !== expectedTreeSha) {
    fs.rmSync(dest, { force: true });
    throw new Error(
      `${label} source tree digest mismatch: ${actual?.digest ?? 'unreadable'} != ${expectedTreeSha}`
    );
  }
  console.error(`[prepare-ffmpeg] saved ${path.basename(dest)} (${label} tree verified)`);
  return actual;
}

async function downloadPinned(url, dest, expectedSha256) {
  fs.mkdirSync(path.dirname(dest), { recursive: true });
  if (fs.existsSync(dest)) {
    if (sha256File(dest) === expectedSha256) {
      console.error(`[prepare-ffmpeg] cached ${path.basename(dest)}`);
      return;
    }
    fs.rmSync(dest, { force: true });
  }
  console.error(`[prepare-ffmpeg] downloading ${url}`);
  const response = await fetch(url, {
    redirect: 'follow',
    headers: { 'User-Agent': 'Asher-Final-Closure' }
  });
  if (!response.ok || !response.body) {
    throw new Error(`download failed (${response.status}): ${url}`);
  }
  const temp = `${dest}.part`;
  await pipeline(Readable.fromWeb(response.body), fs.createWriteStream(temp));
  const actual = sha256File(temp);
  if (actual !== expectedSha256) {
    fs.rmSync(temp, { force: true });
    throw new Error(`SHA-256 mismatch for ${url}: ${actual} != ${expectedSha256}`);
  }
  fs.renameSync(temp, dest);
  console.error(`[prepare-ffmpeg] saved ${path.basename(dest)} (${expectedSha256})`);
}

function readPeMachine(file) {
  const bytes = fs.readFileSync(file);
  if (bytes.length < 0x40 || bytes.toString('latin1', 0, 2) !== 'MZ') {
    throw new Error(`not a PE file: ${file}`);
  }
  const peOffset = bytes.readUInt32LE(0x3c);
  if (peOffset + 6 > bytes.length || bytes.toString('latin1', peOffset, peOffset + 4) !== 'PE\0\0') {
    throw new Error(`missing PE header: ${file}`);
  }
  return bytes.readUInt16LE(peOffset + 4);
}

async function ensureFfmpegDll() {
  const zipPath = path.join(cacheDir, `ffmpeg-v${ELECTRON_VERSION}-win32-x64.zip`);
  await downloadPinned(FFMPEG_ASSET_URL, zipPath, FFMPEG_ASSET_SHA);
  const dllPath = path.join(cacheDir, 'ffmpeg.dll');
  if (fs.existsSync(dllPath) && sha256File(dllPath) !== FFMPEG_DLL_SHA) {
    fs.rmSync(dllPath, { force: true });
  }
  if (!fs.existsSync(dllPath)) {
    const extractDir = fs.mkdtempSync(path.join(cacheDir, 'extract-'));
    try {
      const result = spawnSync('tar', ['-xf', zipPath, '-C', extractDir], { encoding: 'utf8' });
      if (result.status !== 0) {
        throw new Error(`could not extract ${path.basename(zipPath)}: ${result.stderr || result.stdout}`);
      }
      const source = path.join(extractDir, 'ffmpeg.dll');
      if (!fs.existsSync(source)) throw new Error('ffmpeg.dll missing from official asset');
      const actual = sha256File(source);
      if (actual !== FFMPEG_DLL_SHA) {
        throw new Error(`ffmpeg.dll hash mismatch: ${actual} != ${FFMPEG_DLL_SHA}`);
      }
      if (readPeMachine(source) !== 0x8664) {
        throw new Error('official ffmpeg.dll is not Windows x64 (PE machine 0x8664)');
      }
      fs.copyFileSync(source, dllPath);
    } finally {
      fs.rmSync(extractDir, { recursive: true, force: true });
    }
  }
  if (sha256File(dllPath) !== FFMPEG_DLL_SHA) throw new Error('cached ffmpeg.dll hash mismatch');
  if (readPeMachine(dllPath) !== 0x8664) throw new Error('cached ffmpeg.dll is not x64');
  const manifest = {
    electronVersion: ELECTRON_VERSION,
    chromiumVersion: CHROMIUM_VERSION,
    ffmpegRevision: FFMPEG_REVISION,
    binary: {
      url: FFMPEG_ASSET_URL,
      assetSha256: FFMPEG_ASSET_SHA,
      dllSha256: FFMPEG_DLL_SHA,
      architecture: 'x64',
      proprietaryCodecs: false,
      ffmpegBranding: 'Chromium'
    },
    source: {
      electronTag: `v${ELECTRON_VERSION}`,
      electronSourceTreeSha256: ELECTRON_SOURCE_TREE_SHA,
      chromiumFfmpegRevision: FFMPEG_REVISION,
      chromiumFfmpegSourceTreeSha256: FFMPEG_SOURCE_TREE_SHA
    }
  };
  fs.writeFileSync(path.join(cacheDir, 'manifest.json'), `${JSON.stringify(manifest, null, 2)}\n`);
  console.error(`[prepare-ffmpeg] ffmpeg.dll ready (${FFMPEG_DLL_SHA})`);
}

function sourceReadme() {
  return `# Corresponding source for FFmpeg in Asher ${packageJson.version} (Windows x64)

This archive is the corresponding-source bundle for \`ffmpeg.dll\` distributed with Asher
${packageJson.version} for Windows x64. Asher redistributes the official Electron FFmpeg build
without proprietary codecs, unmodified.

## Binary

- Asset: https://github.com/electron/electron/releases/download/v${ELECTRON_VERSION}/ffmpeg-v${ELECTRON_VERSION}-win32-x64.zip
- Asset SHA-256: \`${FFMPEG_ASSET_SHA}\`
- \`ffmpeg.dll\` SHA-256: \`${FFMPEG_DLL_SHA}\`
- Architecture: Windows x64 (PE machine 0x8664)
- Build configuration: \`proprietary_codecs=false\`, \`ffmpeg_branding="Chromium"\`,
  \`is_component_ffmpeg=true\`, \`is_official_build=true\` (Electron \`build/args/ffmpeg.gn\`)
- Asher source changes: none. Asher copies the official \`ffmpeg.dll\` byte-for-byte.

## Exact source revisions

- Electron tag \`v${ELECTRON_VERSION}\`, Chromium \`${CHROMIUM_VERSION}\`, Node.js \`v24.23.0\`
- \`chromium/third_party/ffmpeg\` revision \`${FFMPEG_REVISION}\`
  (from Chromium \`${CHROMIUM_VERSION}\` \`DEPS\`)
- \`electron-v${ELECTRON_VERSION}.tar.gz\` — verified source-tree digest
  \`${ELECTRON_SOURCE_TREE_SHA}\` (3,697 files; tag \`v${ELECTRON_VERSION}\`). Contains the Electron
  build arguments (\`build/args/ffmpeg.gn\`, \`build/args/all.gn\`, \`build/args/release.gn\`),
  \`DEPS\`, and Electron's FFmpeg patches under \`patches/ffmpeg/\` (configured in
  \`patches/config.json\`).
- \`chromium-ffmpeg-${FFMPEG_REVISION}.tar.gz\` — verified source-tree digest
  \`${FFMPEG_SOURCE_TREE_SHA}\` (11,114 files; revision \`${FFMPEG_REVISION}\`). Contains the exact
  Chromium FFmpeg fork: FFmpeg source, \`COPYING.LGPLv2.1\`, \`LICENSE.md\`, \`CREDITS\`,
  \`README.chromium\`, \`BUILD.gn\`, \`ffmpeg_generated.gni\`, \`ffmpeg_options.gni\`,
  \`chromium/config/\`, and \`chromium/patches/\`.

Tree digest algorithm: SHA-256 over sorted file entries in the form
\`<relative-path>\\0<size>\\0<sha256(file)>\\n\`. Archives are verified against these digests after
extraction; archive compression metadata may vary.

## Build recipe

The binary was produced by Electron's release build using Electron v${ELECTRON_VERSION} and the
Chromium source pinned in \`DEPS\` (\`${CHROMIUM_VERSION}\`). Electron applies its FFmpeg patch set
and builds the standalone FFmpeg target with the imported \`build/args/ffmpeg.gn\` arguments.
Electron's own CI action (\`.github/actions/build-electron/action.yml\`) runs the equivalent of:

\`\`\`bash
# after syncing the Electron/Chromium checkouts (see docs/development/build-instructions-gn.md)
e init -f --root=<checkout> --out=ffmpeg --import ffmpeg --target-cpu x64
e build --target electron:electron_ffmpeg_zip
\`\`\`

For a manual build, sync Chromium \`${CHROMIUM_VERSION}\` and Electron \`v${ELECTRON_VERSION}\`,
ensure \`src/third_party/ffmpeg\` is at \`${FFMPEG_REVISION}\`, apply Electron's
\`patches/ffmpeg\` patches as directed by \`patches/config.json\` and Electron's patch tooling, and
configure GN with \`//electron/build/args/ffmpeg.gn\` (exact args: \`is_component_build = false\`,
\`is_component_ffmpeg = true\`, \`is_official_build = true\`, \`ffmpeg_branding = "Chromium"\`,
\`enable_dsyms = false\`, \`proprietary_codecs = false\`). The resulting \`ffmpeg.dll\` is the
Electron FFmpeg library corresponding to the distributed binary.

## License

FFmpeg is licensed under LGPL-2.1-or-later (optional GPL parts are not enabled in this build).
The license texts and notices are in the source archive (\`COPYING.LGPLv2.1\`, \`LICENSE.md\`,
\`CREDITS\`) and in the application's \`LICENSES.chromium.html\`. Asher's own code is MIT-licensed
and is not part of this FFmpeg source bundle.
`;
}

async function ensureSourceBundle() {
  const electronSource = path.join(cacheDir, `electron-v${ELECTRON_VERSION}.tar.gz`);
  const electronSourceUrl = `https://github.com/electron/electron/archive/refs/tags/v${ELECTRON_VERSION}.tar.gz`;
  await ensureSourceArchive(
    electronSourceUrl,
    electronSource,
    ELECTRON_SOURCE_TREE_SHA,
    'Electron'
  );

  const ffmpegSource = path.join(cacheDir, `chromium-ffmpeg-${FFMPEG_REVISION}.tar.gz`);
  const ffmpegSourceUrl =
    `https://chromium.googlesource.com/chromium/third_party/ffmpeg/+archive/${FFMPEG_REVISION}.tar.gz`;
  await ensureSourceArchive(
    ffmpegSourceUrl,
    ffmpegSource,
    FFMPEG_SOURCE_TREE_SHA,
    'Chromium FFmpeg'
  );

  const stageDir = path.join(cacheDir, 'source-stage');
  fs.rmSync(stageDir, { recursive: true, force: true });
  fs.mkdirSync(stageDir, { recursive: true });
  try {
    fs.copyFileSync(electronSource, path.join(stageDir, path.basename(electronSource)));
    fs.copyFileSync(ffmpegSource, path.join(stageDir, path.basename(ffmpegSource)));
    fs.writeFileSync(path.join(stageDir, 'README.md'), sourceReadme(), 'utf8');
    const manifestPath = path.join(cacheDir, 'manifest.json');
    if (fs.existsSync(manifestPath)) {
      fs.copyFileSync(manifestPath, path.join(stageDir, 'manifest.json'));
    }
    fs.mkdirSync(distDir, { recursive: true });
    const sourceZip = path.join(distDir, `Asher-${packageJson.version}-ffmpeg-source.zip`);
    fs.rmSync(sourceZip, { force: true });
    const result = spawnSync('tar', ['-a', '-cf', sourceZip, '-C', stageDir, '.'], {
      encoding: 'utf8'
    });
    if (result.status !== 0) {
      throw new Error(`could not create source zip: ${result.stderr || result.stdout}`);
    }
    console.error(
      `[prepare-ffmpeg] wrote ${sourceZip} (${sha256File(sourceZip)}, ${fs.statSync(sourceZip).size} bytes)`
    );
  } finally {
    fs.rmSync(stageDir, { recursive: true, force: true });
  }
}

if (process.platform !== 'win32') {
  console.error('[prepare-ffmpeg] Windows packaging only; run on Windows.');
  process.exit(1);
}

const installedElectron = JSON.parse(
  fs.readFileSync(path.join(electronRoot, 'node_modules', 'electron', 'package.json'), 'utf8')
).version;
if (installedElectron !== ELECTRON_VERSION) {
  throw new Error(
    `installed electron ${installedElectron} does not match prepare-ffmpeg version ${ELECTRON_VERSION}`
  );
}
fs.mkdirSync(cacheDir, { recursive: true });
await ensureFfmpegDll();
await ensureSourceBundle();
if (!fs.existsSync(path.join(repoRoot, 'licenses', 'third-party', 'ffmpeg', 'SOURCE-OFFER.txt'))) {
  throw new Error('missing licenses/third-party/ffmpeg/SOURCE-OFFER.txt');
}
console.error('[prepare-ffmpeg] done.');
