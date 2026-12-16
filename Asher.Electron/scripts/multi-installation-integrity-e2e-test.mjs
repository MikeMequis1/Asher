/**
 * Multi-installation integrity end-to-end test: two registered installations, gameplay sync,
 * conventional uninstall isolation, transactional complete uninstall with staging cleanup failure,
 * retry by operation id after changing the active installation, last-install global cleanup and
 * clean reinstall. Uses disposable directories only.
 * Run: node scripts/multi-installation-integrity-e2e-test.mjs
 */
import assert from 'node:assert/strict';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { spawn } from 'node:child_process';
import { HostManager } from '../src/main/host-manager.js';

const workRoot = fs.mkdtempSync(path.join(os.tmpdir(), 'asher-multi-e2e-'));
const dataDir = path.join(workRoot, 'data');
const gameA = path.join(workRoot, 'game-a');
const gameB = path.join(workRoot, 'game-b');
fs.mkdirSync(dataDir, { recursive: true });
fs.mkdirSync(gameA, { recursive: true });
fs.mkdirSync(gameB, { recursive: true });

function write(fullPath, content) {
  fs.mkdirSync(path.dirname(fullPath), { recursive: true });
  fs.writeFileSync(fullPath, content);
  return fullPath;
}

function exists(fullPath) {
  return fs.existsSync(fullPath);
}

function check(label, condition, details = '') {
  if (!condition) {
    throw new Error(`${label} failed${details ? `: ${details}` : ''}`);
  }
  console.error(`[OK] ${label}`);
}

let manager = null;
const lockProcesses = [];

async function startHost() {
  manager = new HostManager({
    dataDir,
    readyTimeoutMs: 15000,
    shutdownTimeoutMs: 1000,
    killTimeoutMs: 1000,
    requestTimeoutMs: 30000
  });
  await manager.start();
  return manager.client;
}

async function stopHost() {
  if (manager) {
    await manager.stop();
    manager = null;
  }
}

function lockFileWindows(filePath) {
  assert.equal(process.platform, 'win32', 'exclusive file locking helper is Windows-only');
  const ready = filePath + '.locked-ready';
  const escaped = filePath.replace(/'/g, "''");
  const readyEscaped = ready.replace(/'/g, "''");
  const script = `$ErrorActionPreference='Stop'; $fs=[IO.File]::Open('${escaped}','Open','Read','None'); Set-Content -LiteralPath '${readyEscaped}' -Value '1'; Start-Sleep -Seconds 120; $fs.Close()`;
  const child = spawn('powershell.exe', ['-NoProfile', '-Command', script], {
    stdio: 'ignore',
    windowsHide: true
  });
  lockProcesses.push(child);
  const deadline = Date.now() + 10000;
  while (Date.now() < deadline && !exists(ready)) {
    // Busy wait through small sleeps via spawnSync? Use Atomics.wait on a SharedArrayBuffer.
    Atomics.wait(new Int32Array(new SharedArrayBuffer(4)), 0, 0, 50);
  }
  assert.ok(exists(ready), 'lock helper should signal readiness');
  return child;
}

function unlockProcess(child) {
  if (child && child.exitCode === null && child.signalCode === null) {
    try {
      child.kill();
    } catch {
      // best effort
    }
  }
}

async function installAndRegister(client, gameDir, name) {
  const install = await client.request('install', {
    path: gameDir,
    version: 'test',
    isValid: true,
    source: name
  }, { allowFailure: true });
  const installResult = install?.success === false ? install.result ?? install : install;
  check(`${name}: install succeeds`, installResult?.success !== false, JSON.stringify(install));
  await client.request('markInstalled', { gameFolderPath: gameDir, gameVersion: 'test' });
}

async function main() {
  write(path.join(gameA, 'DustAET.exe'), 'original-A');
  write(path.join(gameA, 'DustAET.exe.config'), 'config-A');
  write(path.join(gameA, 'save.dat'), 'save-A');
  write(path.join(gameB, 'DustAET.exe'), 'original-B');
  write(path.join(gameB, 'DustAET.exe.config'), 'config-B');
  write(path.join(gameB, 'save.dat'), 'save-B');

  let client = await startHost();
  await installAndRegister(client, gameA, 'A');
  await installAndRegister(client, gameB, 'B');

  let list = await client.request('listInstallations');
  check('two installations registered', list.length === 2, JSON.stringify(list.map((i) => i.path)));
  const installationA = list.find((i) => path.resolve(i.path) === path.resolve(gameA));
  const installationB = list.find((i) => path.resolve(i.path) === path.resolve(gameB));
  check('both installations report Asher installed', installationA?.asherInstalled && installationB?.asherInstalled);
  check('installations have distinct ids', installationA.id !== installationB.id);

  check('activate A', (await client.request('setActiveInstallation', { installationId: installationA.id }))?.active === true);
  const settings = await client.request('getSettings');
  await client.request('saveSettings', {
    ...settings,
    language: 'pt-BR',
    gameLanguage: 'de',
    gameLanguageEnabled: true,
    fullscreenShortcut: 'Ctrl+Shift+F',
    fullscreenShortcutEnabled: true
  });
  const gameplayA = path.join(gameA, 'Asher', 'Mods', 'config', 'gameplay.json');
  const gameplayB = path.join(gameB, 'Asher', 'Mods', 'config', 'gameplay.json');
  check('gameplay config mirrored to both installations', exists(gameplayA) && exists(gameplayB));
  check('global gameplay preference present in both copies',
    fs.readFileSync(gameplayA, 'utf8').includes('"Language": "de"')
    && fs.readFileSync(gameplayB, 'utf8').includes('"Language": "de"'));
  check('global language preference persisted',
    fs.readFileSync(path.join(dataDir, 'settings.json'), 'utf8').includes('"Language": "pt-BR"'));

  const safeB = await client.request('uninstall', { gameFolderPath: gameB }, { allowFailure: true });
  check('conventional uninstall of B succeeds', safeB?.success !== false, JSON.stringify(safeB));
  check('B restored and its Asher runtime removed',
    fs.readFileSync(path.join(gameB, 'DustAET.exe'), 'utf8') === 'original-B'
    && !exists(path.join(gameB, 'DustAET.real.exe'))
    && !exists(path.join(gameB, 'Asher', 'Asher.Runtime.dll')));
  check('B save preserved', fs.readFileSync(path.join(gameB, 'save.dat'), 'utf8') === 'save-B');
  check('A untouched by B conventional uninstall',
    fs.readFileSync(path.join(gameA, 'DustAET.exe'), 'utf8') !== 'original-A'
    && exists(path.join(gameA, 'DustAET.real.exe'))
    && exists(path.join(gameA, 'Asher', 'Asher.Runtime.dll')));
  check('B registration kept after conventional uninstall',
    (await client.request('listInstallations')).some((i) => i.id === installationB.id));

  await installAndRegister(client, gameB, 'B-reinstall');
  list = await client.request('listInstallations');
  check('reinstalled B still has two registrations', list.length === 2, JSON.stringify(list.map((i) => i.id)));

  await stopHost();
  const settingsPath = path.join(dataDir, 'settings.json');
  const persisted = JSON.parse(fs.readFileSync(settingsPath, 'utf8'));
  persisted.StagingProfiles = [
    {
      Id: 'stg-a',
      DisplayName: 'Staging A',
      SourceInstallationId: installationA.id,
      SourcePath: gameA,
      RootPath: path.join(workRoot, 'custom-staging', installationA.id, 'stg-a'),
      WorkingCopyPath: path.join(workRoot, 'custom-staging', installationA.id, 'stg-a', 'game'),
      SavesPath: path.join(workRoot, 'custom-staging', installationA.id, 'stg-a', 'saves'),
      Status: 'ready',
      IsActive: true
    },
    {
      Id: 'stg-b',
      DisplayName: 'Staging B',
      SourceInstallationId: installationB.id,
      SourcePath: gameB,
      RootPath: path.join(workRoot, 'custom-staging', installationB.id, 'stg-b'),
      WorkingCopyPath: path.join(workRoot, 'custom-staging', installationB.id, 'stg-b', 'game'),
      SavesPath: path.join(workRoot, 'custom-staging', installationB.id, 'stg-b', 'saves'),
      Status: 'ready',
      IsActive: true
    }
  ];
  write(settingsPath, JSON.stringify(persisted, null, 2));
  const profileAFile = write(path.join(persisted.StagingProfiles[0].RootPath, 'profile-a.txt'), 'profile-a');
  const profileBFile = write(path.join(persisted.StagingProfiles[1].RootPath, 'profile-b.txt'), 'profile-b');
  const lockedFile = write(path.join(persisted.StagingProfiles[0].RootPath, 'locked.txt'), 'locked');

  client = await startHost();
  check('staging profiles loaded for both installations',
    (await client.request('listStagingProfiles')).length === 2);
  check('activate A before complete uninstall',
    (await client.request('setActiveInstallation', { installationId: installationA.id }))?.active === true);

  const lockProcess = lockFileWindows(lockedFile);
  let failed;
  try {
    failed = await client.request('uninstall', {
      gameFolderPath: gameA,
      installationId: installationA.id,
      complete: true
    }, { allowFailure: true });
  } finally {
    // Keep lock until after failed cleanup assertions below.
  }
  check('complete uninstall reports failure while staging profile is locked', failed?.success === false, JSON.stringify(failed));
  const failedDto = failed?.result;
  const operationId = failedDto?.operationId;
  check('failure exposes operation id and original installation id',
    Boolean(operationId) && failedDto.installationId === installationA.id,
    JSON.stringify(failedDto));
  check('failure exposes failed stage and safe retry metadata',
    failedDto.failedStage === 'staging_profiles' && failedDto.canRetry === true
    && Array.isArray(failedDto.removedItems) && Array.isArray(failedDto.remainingItems),
    JSON.stringify(failedDto));
  check('failure details identify target, stage, removed and pending work',
    String(failedDto.details).includes(installationA.id)
    && String(failedDto.details).includes('staging_profiles')
    && String(failedDto.details).includes('Already removed')
    && String(failedDto.details).includes('Still pending')
    && String(failedDto.details).includes(operationId),
    failedDto.details);

  list = await client.request('listInstallations');
  check('registration preserved after failed complete uninstall',
    list.some((i) => i.id === installationA.id) && list.some((i) => i.id === installationB.id));
  const activeAfterFailure = list.find((i) => i.isActive);
  check('active installation not silently redirected after failure',
    activeAfterFailure?.id === installationA.id, JSON.stringify(activeAfterFailure));
  let pending = await client.request('listPendingUninstalls');
  check('pending operation persisted for recovery',
    pending.length === 1 && pending[0].operationId === operationId
    && pending[0].installationId === installationA.id
    && pending[0].state === 'cleanup_failed');
  const persistedAfterFailure = JSON.parse(fs.readFileSync(settingsPath, 'utf8'));
  check('catalog, preferences and staging metadata preserved on failure',
    persistedAfterFailure.Installations.length === 2
    && persistedAfterFailure.StagingProfiles.length === 2
    && persistedAfterFailure.Language === 'pt-BR');
  check('failed profile directory and locked file preserved',
    exists(persisted.StagingProfiles[0].RootPath) && exists(lockedFile));

  // Simulate an unexpected exit while the operation was still marked uninstalling.
  await stopHost();
  const interruptedSettings = JSON.parse(fs.readFileSync(settingsPath, 'utf8'));
  interruptedSettings.PendingUninstalls[0].State = 'uninstalling';
  interruptedSettings.PendingUninstalls[0].FailedStage = '';
  interruptedSettings.PendingUninstalls[0].LastError = '';
  write(settingsPath, JSON.stringify(interruptedSettings, null, 2));
  client = await startHost();
  pending = await client.request('listPendingUninstalls');
  check('interrupted operation is recovered after restart as retryable cleanup_failed',
    pending.length === 1
    && pending[0].operationId === operationId
    && pending[0].installationId === installationA.id
    && pending[0].state === 'cleanup_failed'
    && pending[0].failedStage === 'interrupted'
    && pending[0].canRetry === true,
    JSON.stringify(pending));
  list = await client.request('listInstallations');
  check('catalog and preferences survive restart with pending operation',
    list.length === 2
    && JSON.parse(fs.readFileSync(settingsPath, 'utf8')).Language === 'pt-BR');

  check('switch active installation to B before retry',
    (await client.request('setActiveInstallation', { installationId: installationB.id }))?.active === true);

  unlockProcess(lockProcess);
  // Wait for the PowerShell lock process to exit and close the handle.
  const unlockDeadline = Date.now() + 8000;
  while (Date.now() < unlockDeadline && lockProcess.exitCode === null && lockProcess.signalCode === null) {
    Atomics.wait(new Int32Array(new SharedArrayBuffer(4)), 0, 0, 50);
  }
  Atomics.wait(new Int32Array(new SharedArrayBuffer(4)), 0, 0, 200);

  const retried = await client.request('retryCompleteUninstall', { operationId }, { allowFailure: true });
  const retriedDto = retried?.success === false ? retried.result : retried;
  check('retry by operation id succeeds', retriedDto?.success === true, JSON.stringify(retried));
  check('retry reports the same operation and target installation',
    retriedDto.operationId === operationId && retriedDto.installationId === installationA.id,
    JSON.stringify(retriedDto));
  check('retried target restored and its Asher folder removed',
    fs.readFileSync(path.join(gameA, 'DustAET.exe'), 'utf8') === 'original-A'
    && !exists(path.join(gameA, 'DustAET.real.exe'))
    && !exists(path.join(gameA, 'Asher')));
  check('retried target staging profile removed',
    !exists(persisted.StagingProfiles[0].RootPath) && !exists(profileAFile));
  check('other installation game files and Asher folder untouched',
    exists(path.join(gameB, 'Asher', 'Asher.Runtime.dll'))
    && exists(path.join(gameB, 'DustAET.real.exe'))
    && fs.readFileSync(path.join(gameA, 'save.dat'), 'utf8') === 'save-A'
    && fs.readFileSync(path.join(gameB, 'save.dat'), 'utf8') === 'save-B');
  check('other installation staging profile untouched', exists(profileBFile));
  list = await client.request('listInstallations');
  check('only B remains registered and active after retry',
    list.length === 1 && list[0].id === installationB.id && list[0].isActive === true,
    JSON.stringify(list));
  pending = await client.request('listPendingUninstalls');
  check('pending operation cleared after successful retry', pending.length === 0);
  const persistedAfterRetry = JSON.parse(fs.readFileSync(settingsPath, 'utf8'));
  check('catalog and preferences remain available for remaining installation',
    persistedAfterRetry.Installations.length === 1
    && persistedAfterRetry.Installations[0].Id === installationB.id
    && persistedAfterRetry.Language === 'pt-BR'
    && persistedAfterRetry.StagingProfiles.length === 1
    && persistedAfterRetry.StagingProfiles[0].SourceInstallationId === installationB.id);

  const last = await client.request('uninstall', {
    gameFolderPath: gameB,
    installationId: installationB.id,
    complete: true
  }, { allowFailure: true });
  const lastDto = last?.success === false ? last.result : last;
  check('last installation complete uninstall succeeds', lastDto?.success === true, JSON.stringify(last));
  check('last installation restored and cleaned',
    fs.readFileSync(path.join(gameB, 'DustAET.exe'), 'utf8') === 'original-B'
    && !exists(path.join(gameB, 'Asher'))
    && !exists(persisted.StagingProfiles[1].RootPath));
  check('global settings and catalog removed after last installation',
    !exists(settingsPath) && !exists(path.join(dataDir, 'Staging')));

  await stopHost();
  client = await startHost();
  const fresh = await client.request('getSettings');
  const freshMode = await client.request('getApplicationMode');
  check('restart after global cleanup returns to first-run state',
    fresh.firstRun === true && freshMode.mode === 'installWizard'
    && (await client.request('listInstallations')).length === 0);

  await installAndRegister(client, gameA, 'A-after-cleanup');
  const reinstalled = await client.request('listInstallations');
  check('reinstall after full cleanup is consistent',
    reinstalled.length === 1 && reinstalled[0].asherInstalled === true && reinstalled[0].isActive === true
    && fs.readFileSync(path.join(gameA, 'DustAET.exe'), 'utf8') !== 'original-A');
  const finalUninstall = await client.request('uninstall', {
    gameFolderPath: gameA,
    installationId: reinstalled[0].id,
    complete: true
  }, { allowFailure: true });
  check('final cleanup succeeds', (finalUninstall?.success === false ? finalUninstall.result : finalUninstall)?.success === true);

  console.error('[multi-installation-integrity-e2e] all checks passed');
}

main()
  .catch((err) => {
    console.error(`[multi-installation-integrity-e2e] FAIL: ${err.stack ?? err.message}`);
    process.exitCode = 1;
  })
  .finally(async () => {
    for (const child of lockProcesses) unlockProcess(child);
    await stopHost().catch(() => {});
    try {
      fs.rmSync(workRoot, { recursive: true, force: true });
    } catch {
      // best effort
    }
  });
