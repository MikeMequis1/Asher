/**
 * Stage 76 host data isolation checks (real Asher.Host process, no UI, no game launch).
 * Usage: node scripts/host-data-isolation-test.mjs [workDir]
 */
import assert from 'node:assert/strict';
import crypto from 'node:crypto';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { spawnSync } from 'node:child_process';
import { HostManager } from '../src/main/host-manager.js';
import { resolveHostPath } from '../src/main/resolve-host-path.js';

const workRoot = process.argv[2]
  ? path.resolve(process.argv[2])
  : path.join(os.tmpdir(), `asher-stage76-${Date.now()}`);
const isolatedDir = path.join(workRoot, 'isolated-data');
const missingDir = path.join(workRoot, 'missing-data');
const fileAsDir = path.join(workRoot, 'not-a-directory');
const fakeGame = path.join(workRoot, 'fake-game');
const realSettings = path.join(process.env.APPDATA ?? '', 'Asher', 'settings.json');

function snapshot(file) {
  if (!fs.existsSync(file)) return { exists: false };
  const buffer = fs.readFileSync(file);
  return {
    exists: true,
    size: buffer.length,
    sha256: crypto.createHash('sha256').update(buffer).digest('hex'),
    mtimeMs: fs.statSync(file).mtimeMs
  };
}

function runHostDirect(args) {
  const hostPath = resolveHostPath();
  return spawnSync(hostPath, args, {
    encoding: 'utf8',
    timeout: 15000,
    windowsHide: true
  });
}

const realBefore = snapshot(realSettings);
const hostPath = resolveHostPath();
const hostDirSettings = path.join(path.dirname(hostPath), 'settings.json');
const hostDirBefore = snapshot(hostDirSettings);

fs.mkdirSync(workRoot, { recursive: true });
fs.mkdirSync(isolatedDir, { recursive: true });
fs.mkdirSync(fakeGame, { recursive: true });
fs.writeFileSync(fileAsDir, 'file');

// B: invalid data directories must fail closed before services start.
for (const [label, args, pattern] of [
  ['missing directory', ['--jsonl', '--data-dir', missingDir], /does not exist/i],
  ['missing value', ['--jsonl', '--data-dir'], /requires a directory path/i],
  ['empty value', ['--jsonl', '--data-dir', ''], /requires a directory path/i],
  ['file as directory', ['--jsonl', '--data-dir', fileAsDir], /points to a file, not a directory/i]
]) {
  const result = runHostDirect(args);
  assert.equal(result.status, 2, `${label}: expected exit 2, got ${result.status} stderr=${result.stderr}`);
  assert.match(result.stderr, pattern, `${label}: unexpected stderr`);
  assert.match(result.stdout, /^$/, `${label}: must not emit JSONL`);
}
assert.equal(fs.existsSync(missingDir), false, 'Host must not create a missing --data-dir');
assert.deepEqual(snapshot(realSettings), realBefore, 'failed launches must not touch AppData');

// HostManager must fail closed and keep the data-dir argument when validation fails.
const invalidManager = new HostManager({
  dataDir: missingDir,
  readyTimeoutMs: 5000,
  shutdownTimeoutMs: 100,
  killTimeoutMs: 100,
  requestTimeoutMs: 1000
});
await assert.rejects(invalidManager.start(), /does not exist/i);
assert.equal(invalidManager.status, 'error');
assert.deepEqual(invalidManager.lastStartArgs, ['--jsonl', '--data-dir', missingDir]);
assert.deepEqual(snapshot(realSettings), realBefore, 'failed HostManager must not touch AppData');

// A: real Host started through HostManager with --data-dir writes only the isolated dir.
const manager = new HostManager({
  dataDir: isolatedDir,
  readyTimeoutMs: 15000,
  shutdownTimeoutMs: 1000,
  killTimeoutMs: 1000,
  requestTimeoutMs: 10000
});
await manager.start();
assert.deepEqual(manager.lastStartArgs, ['--jsonl', '--data-dir', isolatedDir]);
const settings = await manager.client.request('getSettings');
assert.equal(settings.language, 'en-US');
await manager.client.request('saveSettings', {
  ...settings,
  language: 'pt-BR',
  theme: 'Dark'
});
const isolatedSettings = path.join(isolatedDir, 'settings.json');
assert.equal(fs.existsSync(isolatedSettings), true, 'isolated settings.json must be created');
const saved = JSON.parse(fs.readFileSync(isolatedSettings, 'utf8'));
assert.equal(saved.Language, 'pt-BR');
assert.equal(saved.Theme, 'Dark');
const reread = await manager.client.request('getSettings');
assert.equal(reread.language, 'pt-BR');
await manager.stop();

// Restart must reuse the same data-dir and read back isolated settings.
// A fake installation lets launchGame fail before process start, verifying structured JSONL errors.
const fakeAsherDir = path.join(fakeGame, 'Asher');
fs.mkdirSync(fakeAsherDir, { recursive: true });
fs.writeFileSync(path.join(fakeGame, 'DustAET.real.exe'), '');
for (const runtimeFile of ['Asher.Runtime.dll', 'Asher.SDK.dll', '0Harmony.dll']) {
  fs.writeFileSync(path.join(fakeAsherDir, runtimeFile), '');
}
saved.Installations = [
  {
    Id: 'fake',
    DisplayName: 'Fake',
    Path: fakeGame,
    Distribution: 'Other',
    Version: '1.0',
    AsherState: 'installed',
    AsherVersion: '1.0',
    AddedAtUtc: null
  }
];
saved.ActiveInstallationId = 'fake';
saved.GameFolderPath = fakeGame;
saved.IsInstalled = true;
fs.writeFileSync(isolatedSettings, JSON.stringify(saved, null, 2));

let launchError = null;
const restartedSettings = await manager.start().then(async () => {
  const value = await manager.client.request('getSettings');
  const response = await manager.client.request('launchGame', undefined, { allowFailure: true });
  launchError = response.error;
  assert.equal(response.error?.code, 'game_executable_missing');
  assert.equal(response.error?.params?.path, path.join(fakeGame, 'DustAET.exe'));
  assert.equal(response.result?.errorCode, 'game_executable_missing');
  await manager.stop();
  return value;
});
assert.equal(restartedSettings.language, 'pt-BR');
assert.deepEqual(manager.lastStartArgs, ['--jsonl', '--data-dir', isolatedDir]);

assert.deepEqual(snapshot(hostDirSettings), hostDirBefore, 'host folder must not receive settings.json');
assert.deepEqual(snapshot(realSettings), realBefore, 'AppData settings must remain byte-identical');

console.log(
  JSON.stringify(
    {
      ok: true,
      workRoot,
      hostPath,
      isolatedSettings: snapshot(isolatedSettings),
      realSettingsBefore: realBefore,
      realSettingsAfter: snapshot(realSettings),
      checks: {
        missingDirectoryExit: 2,
        missingValueExit: 2,
        emptyValueExit: 2,
        fileAsDirectoryExit: 2,
        hostManagerStartArgs: manager.lastStartArgs,
        isolatedRoundTrip: saved.Language,
        restartRoundTrip: restartedSettings.language,
        launchErrorCode: launchError?.code,
        launchErrorParams: launchError?.params
      }
    },
    null,
    2
  )
);
