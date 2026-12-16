/**
 * Real Electron UI test for destructive staging management with two disposable GOG installations:
 * create profiles, identify each installation's profile, persist across Electron restart, simulate a
 * safe removal failure with a locked file, retry removal, ensure the other installation is untouched,
 * and verify empty state persists after another restart.
 * Run: node scripts/ui-staging-management-e2e-test.mjs
 */
import assert from 'node:assert/strict';
import fs from 'node:fs';
import net from 'node:net';
import os from 'node:os';
import path from 'node:path';
import { spawn } from 'node:child_process';
import { fileURLToPath } from 'node:url';
import { HostManager } from '../src/main/host-manager.js';

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const electronRoot = path.resolve(__dirname, '..');
const workRoot = fs.mkdtempSync(path.join(os.tmpdir(), 'asher-ui-staging-e2e-'));
const dataDir = path.join(workRoot, 'data');
const gameA = path.join(workRoot, 'game-a');
const gameB = path.join(workRoot, 'game-b');
for (const dir of [dataDir, gameA, gameB]) fs.mkdirSync(dir, { recursive: true });

let hostManager = null;
let electronChild = null;
let ws = null;
let messageId = 0;
const pendingMessages = new Map();
let electronStderr = '';
let lockProcess = null;

function log(message) {
  console.error(`[ui-staging-e2e] ${message}`);
}

function write(fullPath, content) {
  fs.mkdirSync(path.dirname(fullPath), { recursive: true });
  fs.writeFileSync(fullPath, content);
  return fullPath;
}

function delay(ms) {
  return new Promise((resolve) => setTimeout(resolve, ms));
}

async function waitFor(label, predicate, timeoutMs = 30000, intervalMs = 150) {
  const deadline = Date.now() + timeoutMs;
  let lastError = null;
  while (Date.now() < deadline) {
    try {
      const value = await predicate();
      if (value) return value;
    } catch (err) {
      lastError = err;
    }
    await delay(intervalMs);
  }
  throw new Error(`Timed out waiting for ${label}${lastError ? `: ${lastError.message}` : ''}`);
}

function freePort() {
  return new Promise((resolve, reject) => {
    const server = net.createServer();
    server.once('error', reject);
    server.listen(0, '127.0.0.1', () => {
      const { port } = server.address();
      server.close(() => resolve(port));
    });
  });
}

async function cdpSend(method, params = {}) {
  const id = ++messageId;
  const promise = new Promise((resolve, reject) => pendingMessages.set(id, { resolve, reject }));
  ws.send(JSON.stringify({ id, method, params }));
  return promise;
}

async function evaluate(expression) {
  const result = await cdpSend('Runtime.evaluate', {
    expression,
    awaitPromise: true,
    returnByValue: true
  });
  if (result.exceptionDetails) {
    throw new Error(result.exceptionDetails.text || 'Renderer evaluation failed');
  }
  return result.result?.value;
}

async function launchElectron() {
  const port = await freePort();
  const electronExe = path.join(electronRoot, 'node_modules', 'electron', 'dist', 'electron.exe');
  electronChild = spawn(
    electronExe,
    [electronRoot, '--data-dir', dataDir, `--remote-debugging-port=${port}`, '--disable-gpu'],
    {
      cwd: electronRoot,
      env: { ...process.env },
      stdio: ['ignore', 'pipe', 'pipe'],
      windowsHide: false
    }
  );
  electronChild.stdout.on('data', () => {});
  electronChild.stderr.on('data', (chunk) => {
    electronStderr += chunk.toString('utf8');
  });

  const target = await waitFor('Electron DevTools target', async () => {
    if (electronChild.exitCode !== null) {
      throw new Error(`Electron exited early (${electronChild.exitCode}): ${electronStderr.slice(-1000)}`);
    }
    const response = await fetch(`http://127.0.0.1:${port}/json/list`);
    if (!response.ok) return null;
    const list = await response.json();
    return list.find((entry) => entry?.type === 'page' && entry.webSocketDebuggerUrl) ?? null;
  }, 20000, 200);

  ws = new WebSocket(target.webSocketDebuggerUrl);
  await new Promise((resolve, reject) => {
    const timer = setTimeout(() => reject(new Error('DevTools WebSocket open timeout')), 10000);
    ws.addEventListener('open', () => {
      clearTimeout(timer);
      resolve();
    }, { once: true });
    ws.addEventListener('error', (event) => {
      clearTimeout(timer);
      reject(new Error(`DevTools WebSocket error: ${event?.message ?? 'unknown'}`));
    }, { once: true });
  });
  ws.addEventListener('message', (event) => {
    let message;
    try {
      message = JSON.parse(String(event.data));
    } catch {
      return;
    }
    if (typeof message.id !== 'number') return;
    const waiter = pendingMessages.get(message.id);
    if (!waiter) return;
    pendingMessages.delete(message.id);
    if (message.error) waiter.reject(new Error(message.error.message ?? 'CDP error'));
    else waiter.resolve(message.result);
  });
  await cdpSend('Runtime.enable');
}

async function closeElectron() {
  if (!ws) {
    if (electronChild && electronChild.exitCode === null) electronChild.kill();
    electronChild = null;
    return;
  }
  try {
    await evaluate('window.asher.quitApp()');
  } catch {
    // App may close before replying.
  }
  try {
    ws.close();
  } catch {
    // Ignore.
  }
  ws = null;
  await waitFor('Electron exit', () => electronChild?.exitCode !== null, 10000, 100);
  electronChild = null;
}

async function waitForView(viewId) {
  await waitFor(`${viewId} visible`, async () => evaluate(`(() => {
    const el = document.getElementById(${JSON.stringify(viewId)});
    return Boolean(el && !el.hidden);
  })()`), 15000, 100);
}

async function clickNav(screen) {
  const clicked = await evaluate(`(() => {
    const button = document.querySelector('#sidebar-nav button[data-screen="${screen}"]');
    if (!button) return false;
    button.click();
    return true;
  })()`);
  assert.equal(clicked, true, `sidebar button ${screen} exists`);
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
  const deadline = Date.now() + 10000;
  while (Date.now() < deadline && !fs.existsSync(ready)) {
    Atomics.wait(new Int32Array(new SharedArrayBuffer(4)), 0, 0, 50);
  }
  assert.ok(fs.existsSync(ready), 'lock helper should signal readiness');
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

function createDisposableGogGame(gameDir, label) {
  write(path.join(gameDir, 'DustAET.exe'), `original-${label}`);
  write(path.join(gameDir, 'DustAET.exe.config'), `config-${label}`);
  write(path.join(gameDir, 'save.dat'), `save-${label}`);
  write(path.join(gameDir, 'goggame-1207660094.info'), '{}');
  write(path.join(gameDir, 'PartsWrapped.dll'), 'wrapper');
  write(path.join(gameDir, 'data', 'dialogue', 'prologue.dsc'), 'dialogue');
  write(path.join(gameDir, 'content', 'gfx', 'main.xnb'), 'xnb');
}

async function openSettingsFromHome(client) {
  await waitForView('home-view');
  await clickNav('settings');
  await waitForView('settings-view');
  await waitFor('two installations and staging sections rendered', async () => evaluate(`(() => {
    const items = document.querySelectorAll('#installation-list .installation-item');
    const sections = document.querySelectorAll('#installation-list .installation-staging');
    return items.length === 2 && sections.length === 2;
  })()`));
  void client;
}

async function createStagingThroughUi(installationId, name) {
  const started = await evaluate(`(() => {
    const item = document.querySelector('#installation-list .installation-item[data-installation-id="${installationId}"]');
    if (!item) return false;
    const input = item.querySelector('.staging-name-input');
    if (!input) return false;
    input.value = ${JSON.stringify(name)};
    const button = [...item.querySelectorAll('button')].find((b) => b.textContent.trim() === 'Create staging');
    if (!button) return false;
    button.click();
    return true;
  })()`);
  assert.equal(started, true, `create staging button for ${name}`);
  try {
    await waitFor(`staging profile ${name} ready in UI`, async () => evaluate(`(() => {
      const item = document.querySelector('#installation-list .installation-item[data-installation-id="${installationId}"]');
      const profile = item
        ? [...item.querySelectorAll('.staging-profile')]
            .find((el) => el.textContent.includes(${JSON.stringify(name)}))
        : null;
      return Boolean(profile && profile.textContent.includes('Ready'));
    })()`), 60000, 250);
  } catch (err) {
    const snapshot = await evaluate(`(() => ({
      list: document.getElementById('installation-list')?.innerText ?? '',
      notifications: document.getElementById('notification-host')?.innerText ?? '',
      settingsError: document.getElementById('installation-error')?.innerText ?? ''
    }))()`);
    console.error('[ui-staging-e2e] create snapshot:', JSON.stringify(snapshot));
    const settingsFile = path.join(dataDir, 'settings.json');
    if (fs.existsSync(settingsFile)) {
      console.error('[ui-staging-e2e] profiles:', JSON.stringify(JSON.parse(fs.readFileSync(settingsFile, 'utf8')).StagingProfiles));
    }
    throw err;
  }
}

async function removeStagingThroughUi(installationId, name) {
  const clicked = await evaluate(`(() => {
    const item = document.querySelector('#installation-list .installation-item[data-installation-id="${installationId}"]');
    if (!item) return false;
    const profile = [...item.querySelectorAll('.staging-profile')]
      .find((el) => el.textContent.includes(${JSON.stringify(name)}));
    if (!profile) return false;
    const button = [...profile.querySelectorAll('button')].find((b) => b.textContent.trim() === 'Remove staging');
    if (!button) return false;
    button.click();
    return true;
  })()`);
  assert.equal(clicked, true, `remove staging button for ${name}`);
}

async function main() {
  assert.equal(process.platform, 'win32', 'staging UI destructive lock test is Windows-only');
  createDisposableGogGame(gameA, 'A');
  createDisposableGogGame(gameB, 'B');

  hostManager = new HostManager({
    dataDir,
    readyTimeoutMs: 15000,
    shutdownTimeoutMs: 1000,
    killTimeoutMs: 1000,
    requestTimeoutMs: 30000
  });
  await hostManager.start();
  let client = hostManager.client;
  for (const [game, name] of [[gameA, 'A'], [gameB, 'B']]) {
    const install = await client.request('install', {
      path: game,
      version: 'test',
      isValid: true,
      source: `staging-ui-${name}`
    }, { allowFailure: true });
    const result = install?.success === false ? install.result ?? install : install;
    assert.notEqual(result?.success, false, JSON.stringify(install));
    await client.request('markInstalled', { gameFolderPath: game, gameVersion: 'test' });
  }
  const installations = await client.request('listInstallations');
  assert.equal(installations.length, 2);
  const installationA = installations.find((i) => path.resolve(i.path) === path.resolve(gameA));
  const installationB = installations.find((i) => path.resolve(i.path) === path.resolve(gameB));
  assert.ok(installationA && installationB);
  assert.equal(String(installationA.distribution).toLowerCase(), 'gog');
  assert.equal(String(installationB.distribution).toLowerCase(), 'gog');
  await client.request('setActiveInstallation', { installationId: installationA.id });
  await hostManager.stop();
  hostManager = null;

  const settingsPath = path.join(dataDir, 'settings.json');
  await launchElectron();
  await evaluate(`window.confirm = () => true`);
  await openSettingsFromHome(null);

  await createStagingThroughUi(installationA.id, 'UI Run A');
  let settings = JSON.parse(fs.readFileSync(settingsPath, 'utf8'));
  assert.equal(settings.StagingProfiles.length, 1);
  const profileA = settings.StagingProfiles[0];
  assert.equal(profileA.DisplayName, 'UI Run A');
  assert.equal(profileA.SourceInstallationId, installationA.id);
  assert.equal(profileA.Status, 'ready');
  assert.ok(fs.existsSync(path.join(profileA.RootPath, 'profile.txt')));
  assert.ok(fs.existsSync(path.join(profileA.RootPath, 'hashes.txt')));
  assert.ok(fs.existsSync(path.join(profileA.WorkingCopyPath, 'Asher', 'Asher.Runtime.dll')));
  const bProfilesAfterA = await evaluate(
    `document.querySelectorAll('#installation-list .installation-item[data-installation-id="${installationB.id}"] .staging-profile').length`
  );
  assert.equal(bProfilesAfterA, 0, 'creating A staging must not create a profile for B');
  log('Created and identified staging profile for A through UI');

  await createStagingThroughUi(installationB.id, 'UI Run B');
  settings = JSON.parse(fs.readFileSync(settingsPath, 'utf8'));
  assert.equal(settings.StagingProfiles.length, 2);
  const profileB = settings.StagingProfiles.find((p) => p.DisplayName === 'UI Run B');
  assert.ok(profileB);
  assert.equal(profileB.SourceInstallationId, installationB.id);
  assert.equal(profileB.Status, 'ready');
  assert.notEqual(profileA.RootPath, profileB.RootPath);
  assert.ok(fs.existsSync(path.join(profileB.RootPath, 'profile.txt')));
  assert.ok(fs.existsSync(path.join(profileA.RootPath, 'profile.txt')));
  log('Created independent staging profile for B through UI');

  // Restart Electron and verify both profiles persist and remain attached to the correct installation.
  await closeElectron();
  await launchElectron();
  await evaluate(`window.confirm = () => true`);
  await openSettingsFromHome(null);
  const persistedUi = await evaluate(`(() => {
    const result = {};
    for (const item of document.querySelectorAll('#installation-list .installation-item')) {
      result[item.dataset.installationId] = [...item.querySelectorAll('.staging-profile')]
        .map((el) => el.textContent);
    }
    return result;
  })()`);
  assert.equal(persistedUi[installationA.id].length, 1);
  assert.ok(persistedUi[installationA.id][0].includes('UI Run A'));
  assert.equal(persistedUi[installationB.id].length, 1);
  assert.ok(persistedUi[installationB.id][0].includes('UI Run B'));
  assert.equal(fs.existsSync(path.join(profileA.RootPath, 'profile.txt')), true);
  assert.equal(fs.existsSync(path.join(profileB.RootPath, 'profile.txt')), true);
  log('Staging profiles persisted and remained attached to correct installations after Electron restart');

  // Simulate a safe removal failure by locking a file in A's profile root.
  const lockedFile = write(path.join(profileA.RootPath, 'ui-removal-lock.tmp'), 'locked');
  lockProcess = lockFileWindows(lockedFile);
  await removeStagingThroughUi(installationA.id, 'UI Run A');
  await waitFor('staging removal error banner', async () => evaluate(`Boolean(document.querySelector('#notification-host .action-banner-error'))`));
  await delay(300);
  assert.equal(fs.existsSync(profileA.RootPath), true, 'failed removal must preserve profile directory');
  assert.equal(fs.existsSync(path.join(profileB.RootPath, 'profile.txt')), true,
    'failed removal of A must not touch B profile');
  settings = JSON.parse(fs.readFileSync(settingsPath, 'utf8'));
  assert.equal(settings.StagingProfiles.length, 2, 'failed removal must preserve staging metadata');
  const stillInUi = await evaluate(`(() => {
    const item = document.querySelector('#installation-list .installation-item[data-installation-id="${installationA.id}"]');
    return [...(item?.querySelectorAll('.staging-profile') ?? [])].some((el) => el.textContent.includes('UI Run A'));
  })()`);
  assert.equal(stillInUi, true, 'failed profile remains visible in UI');
  log('Safe locked-file removal failure reported and preserved both profiles');

  unlockProcess(lockProcess);
  lockProcess = null;
  await delay(500);

  await removeStagingThroughUi(installationA.id, 'UI Run A');
  await waitFor('A staging profile removed from UI', async () => evaluate(`(() => {
    const item = document.querySelector('#installation-list .installation-item[data-installation-id="${installationA.id}"]');
    return item && ![...item.querySelectorAll('.staging-profile')].some((el) => el.textContent.includes('UI Run A'));
  })()`), 20000, 150);
  await waitFor('A staging directory removed from disk', () => !fs.existsSync(profileA.RootPath), 10000, 100);
  settings = JSON.parse(fs.readFileSync(settingsPath, 'utf8'));
  assert.equal(settings.StagingProfiles.length, 1);
  assert.equal(settings.StagingProfiles[0].DisplayName, 'UI Run B');
  assert.equal(settings.StagingProfiles[0].SourceInstallationId, installationB.id);
  assert.equal(fs.existsSync(path.join(profileB.RootPath, 'profile.txt')), true, 'removing A must not remove B profile');
  assert.equal(fs.existsSync(path.join(gameB, 'Asher', 'Asher.Runtime.dll')), true, 'removing A must not modify B installation');
  const uiAfterA = await evaluate(`(() => {
    const item = document.querySelector('#installation-list .installation-item[data-installation-id="${installationB.id}"]');
    return [...(item?.querySelectorAll('.staging-profile') ?? [])].map((el) => el.textContent);
  })()`);
  assert.equal(uiAfterA.length, 1);
  assert.ok(uiAfterA[0].includes('UI Run B'));
  log('Removed A staging successfully without touching B installation or B profile');

  await removeStagingThroughUi(installationB.id, 'UI Run B');
  await waitFor('B staging profile removed from UI', async () => evaluate(`(() => {
    const item = document.querySelector('#installation-list .installation-item[data-installation-id="${installationB.id}"]');
    return item && ![...item.querySelectorAll('.staging-profile')].some((el) => el.textContent.includes('UI Run B'));
  })()`), 20000, 150);
  await waitFor('B staging directory removed from disk', () => !fs.existsSync(profileB.RootPath), 10000, 100);
  settings = JSON.parse(fs.readFileSync(settingsPath, 'utf8'));
  assert.equal(settings.StagingProfiles.length, 0);
  assert.equal(settings.Installations.length, 2, 'staging removal must not affect installation registrations');

  // Restart again and confirm the empty staging state persists with installations intact.
  await closeElectron();
  await launchElectron();
  await evaluate(`window.confirm = () => true`);
  await openSettingsFromHome(null);
  await waitFor('no staging profiles rendered after restart', async () => evaluate(`document.querySelectorAll('#installation-list .staging-profile').length === 0`));
  const emptyState = await evaluate(`(() => ({
    items: document.querySelectorAll('#installation-list .installation-item').length,
    profiles: document.querySelectorAll('#installation-list .staging-profile').length
  }))()`);
  assert.equal(emptyState.items, 2);
  assert.equal(emptyState.profiles, 0);
  assert.equal(JSON.parse(fs.readFileSync(settingsPath, 'utf8')).StagingProfiles.length, 0);
  assert.equal(fs.existsSync(path.join(gameA, 'Asher', 'Asher.Runtime.dll')), true);
  assert.equal(fs.existsSync(path.join(gameB, 'Asher', 'Asher.Runtime.dll')), true);
  log('Empty staging state persisted after restart with both installations intact');

  await closeElectron();
  log('all UI staging management checks passed');
}

main()
  .catch((err) => {
    console.error(`[ui-staging-e2e] FAIL: ${err.stack ?? err.message}`);
    if (electronStderr) console.error(electronStderr.slice(-2000));
    process.exitCode = 1;
  })
  .finally(async () => {
    unlockProcess(lockProcess);
    try {
      await closeElectron();
    } catch {
      try {
        electronChild?.kill();
      } catch {
        // best effort
      }
    }
    if (hostManager) await hostManager.stop().catch(() => {});
    try {
      fs.rmSync(workRoot, { recursive: true, force: true });
    } catch {
      // best effort
    }
  });
