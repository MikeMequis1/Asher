/**
 * electron-builder afterPack hook (Windows): replace the default Electron FFmpeg library with
 * the official Electron build without proprietary codecs (prepared by prepare-ffmpeg.mjs).
 */
const crypto = require('node:crypto');
const fs = require('node:fs');
const path = require('node:path');
const { pathToFileURL } = require('node:url');

const CACHE_DIR = path.resolve(__dirname, '..', 'build', 'ffmpeg');
const MANIFEST_PATH = path.join(CACHE_DIR, 'manifest.json');
const CACHED_DLL = path.join(CACHE_DIR, 'ffmpeg.dll');

function sha256File(file) {
  return crypto.createHash('sha256').update(fs.readFileSync(file)).digest('hex');
}

module.exports = async function afterPackWindows(context) {
  if (context.electronPlatformName !== 'win32') return;
  if (context.arch !== 1 && context.arch !== 'x64') {
    throw new Error(
      `[afterPack] Windows package must be x64; run prepare:ffmpeg and build with --x64`
    );
  }
  if (!fs.existsSync(MANIFEST_PATH) || !fs.existsSync(CACHED_DLL)) {
    throw new Error('[afterPack] missing prepared FFmpeg; run: npm run prepare:ffmpeg');
  }
  const manifest = JSON.parse(fs.readFileSync(MANIFEST_PATH, 'utf8'));
  const expected = manifest?.binary?.dllSha256;
  if (!expected) throw new Error('[afterPack] FFmpeg manifest has no dllSha256');
  if (manifest.binary.proprietaryCodecs !== false) {
    throw new Error('[afterPack] FFmpeg manifest is not the non-proprietary build');
  }
  if (sha256File(CACHED_DLL) !== expected) {
    throw new Error('[afterPack] cached ffmpeg.dll hash mismatch');
  }

  const target = path.join(context.appOutDir, 'ffmpeg.dll');
  fs.copyFileSync(CACHED_DLL, target);
  const actual = sha256File(target);
  if (actual !== expected) {
    throw new Error(`[afterPack] installed ffmpeg.dll hash mismatch: ${actual} != ${expected}`);
  }
  console.error(`[afterPack] installed non-proprietary x64 ffmpeg.dll (${actual})`);

  // Generate once into appOutDir before zip/NSIS targets archive it. sync-distribution only copies.
  const { writeLeiaMe } = await import(pathToFileURL(path.join(__dirname, 'write-leia-me.mjs')).href);
  const leiaMePath = writeLeiaMe(context.appOutDir);
  console.error(`[afterPack] wrote ${path.basename(leiaMePath)} (${sha256File(leiaMePath)})`);
};
