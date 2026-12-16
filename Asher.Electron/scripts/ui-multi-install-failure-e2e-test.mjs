/**
 * Real Electron UI test for two installations where complete uninstall of one fails during staging
 * cleanup. Verifies target identification, persisted failure/retry state, active switch isolation
 * and safe retry by operation id through the UI. Uses disposable data/game directories only.
 * Run: node scripts/ui-multi-install-failure-e2e-test.mjs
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
const workRoot = fs.mkdtempSync(path.join(os.tmpdir(), 'asher-ui-failure-e2e-'));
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
  console.error(`[ui-failure-e2e] ${message}`);
}

function write(fullPath, content) {
  fs.mkdirSync(path.dirname(fullPath), { recursive: true });
  fs.writeFileSync(fullPath, content);
  return fullPath;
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

function delay(ms) {
  return new Promise((resolve) => setTimeout(resolve, ms));
}

async function waitFor(label, predicate, timeoutMs = 20000, intervalMs = 100) {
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

async function cdpSend(method, params = {}) {
  const id = ++messageId;
  const promise = new Promise((resolve, reject) => {
    pendingMessages.set(id, { resolve, reject });
  });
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

async function main() {
  write(path.join(gameA, 'DustAET.exe'), 'original-A');
  write(path.join(gameA, 'save.dat'), 'save-A');
  write(path.join(gameA, 'goggame-1207660094.info'), '{}');
  write(path.join(gameB, 'DustAET.exe'), 'original-B');
  write(path.join(gameB, 'save.dat'), 'save-B');
  write(path.join(gameB, 'goggame-1207660094.info'), '{}');

  hostManager = new HostManager({
    dataDir,
    readyTimeoutMs: 15000,
    shutdownTimeoutMs: 1000,
    killTimeoutMs: 1000,
    requestTimeoutMs: 30000
  });
  await hostManager.start();
  const client = hostManager.client;
  for (const [game, name] of [[gameA, 'A'], [gameB, 'B']]) {
    const install = await client.request('install', {
      path: game,
      version: 'test',
      isValid: true,
      source: name
    }, { allowFailure: true });
    const result = install?.success === false ? install.result ?? install : install;
    assert.notEqual(result?.success, false, JSON.stringify(install));
    await client.request('markInstalled', { gameFolderPath: game, gameVersion: 'test' });
  }
  let list = await client.request('listInstallations');
  const installationA = list.find((i) => path.resolve(i.path) === path.resolve(gameA));
  const installationB = list.find((i) => path.resolve(i.path) === path.resolve(gameB));
  assert.ok(installationA && installationB);
  await client.request('setActiveInstallation', { installationId: installationA.id });
  await hostManager.stop();
  hostManager = null;

  const settingsPath = path.join(dataDir, 'settings.json');
  const persisted = JSON.parse(fs.readFileSync(settingsPath, 'utf8'));
  const profileA = path.join(workRoot, 'custom-staging', installationA.id, 'stg-a');
  const profileB = path.join(workRoot, 'custom-staging', installationB.id, 'stg-b');
  persisted.StagingProfiles = [
    {
      Id: 'stg-a',
      DisplayName: 'Staging A',
      SourceInstallationId: installationA.id,
      SourcePath: gameA,
      RootPath: profileA,
      WorkingCopyPath: path.join(profileA, 'game'),
      SavesPath: path.join(profileA, 'saves'),
      Status: 'ready',
      IsActive: true
    },
    {
      Id: 'stg-b',
      DisplayName: 'Staging B',
      SourceInstallationId: installationB.id,
      SourcePath: gameB,
      RootPath: profileB,
      WorkingCopyPath: path.join(profileB, 'game'),
      SavesPath: path.join(profileB, 'saves'),
      Status: 'ready',
      IsActive: true
    }
  ];
  write(settingsPath, JSON.stringify(persisted, null, 2));
  write(path.join(profileA, 'profile-a.txt'), 'a');
  write(path.join(profileB, 'profile-b.txt'), 'b');
  const lockedFile = write(path.join(profileA, 'locked.txt'), 'locked');
  lockProcess = lockFileWindows(lockedFile);

  await launchElectron();
  await waitForView('home-view');
  await clickNav('settings');
  await waitForView('settings-view');
  await waitFor('two installations rendered', async () =>
    await evaluate(`document.querySelectorAll('#installation-list .installation-item').length === 2`)
  );

  await evaluate(`window.confirm = () => true`);
  const clicked = await evaluate(`(() => {
    const item = document.querySelector('#installation-list .installation-item[data-installation-id="${installationA.id}"]');
    if (!item) return false;
    const button = [...item.querySelectorAll('button')].find((b) => b.textContent.trim() === 'Uninstall completely');
    if (!button) return false;
    button.click();
    return true;
  })()`);
  assert.equal(clicked, true, 'full uninstall button for A exists');

  await waitForView('uninstall-view');
  await waitForView('uninstall-failed');
  const failure = await evaluate(`(() => ({
    headline: document.getElementById('uninstall-failure-message')?.textContent ?? '',
    details: document.getElementById('uninstall-error-details-body')?.textContent ?? '',
    open: document.getElementById('uninstall-error-details')?.open === true
  }))()`);
  assert.match(failure.headline, /staging_profiles/, `headline: ${failure.headline}`);
  assert.equal(failure.open, true, 'failure details expanded');
  assert.ok(failure.details.includes(installationA.id), 'failure details identify target installation id');
  assert.ok(failure.details.includes(gameA), 'failure details identify target folder');
  assert.ok(failure.details.includes('Already removed'), 'failure details list removed work');
  assert.ok(failure.details.includes('Still pending'), 'failure details list pending work');
  assert.ok(failure.details.includes('Retry is safe'), 'failure details state retry safety');
  log('Failure UI shows target, stage, removed and pending work');

  await evaluate(`document.getElementById('uninstall-back-manager').click()`);
  await clickNav('settings');
  await waitForView('settings-view');
  await waitFor('both registrations and pending retry state rendered after failure', async () => {
    return await evaluate(`(() => {
      if (document.querySelectorAll('#installation-list .installation-item').length !== 2) return false;
      const item = document.querySelector('#installation-list .installation-item[data-installation-id="${installationA.id}"]');
      return Boolean(item?.querySelector('.installation-staging-error'));
    })()`);
  });
  const pendingUi = await evaluate(`(() => {
    const item = document.querySelector('#installation-list .installation-item[data-installation-id="${installationA.id}"]');
    if (!item) return null;
    return {
      warning: item.querySelector('.installation-staging-error')?.textContent ?? '',
      retry: [...item.querySelectorAll('button')].some((b) => b.textContent.trim() === 'Retry complete uninstall'),
      active: item.classList.contains('is-active')
    };
  })()`);
  assert.ok(pendingUi, 'failed target installation still listed');
  assert.ok(pendingUi.warning.includes('staging_profiles'), `pending warning: ${pendingUi.warning}`);
  assert.equal(pendingUi.retry, true, 'retry action shown for pending installation');
  assert.equal(pendingUi.active, true, 'target remains active after failure');
  const stagingUi = await evaluate(`(() => ({
    sections: document.querySelectorAll('#installation-list .installation-staging').length,
    profiles: [...document.querySelectorAll('#installation-list .staging-profile')].map((el) => el.textContent),
    actions: [...document.querySelectorAll('#installation-list .installation-staging button')].map((el) => el.textContent.trim())
  }))()`);
  assert.equal(stagingUi.sections, 2, 'staging sections rendered for both GOG installations');
  assert.equal(stagingUi.profiles.length, 2, 'staging profiles rendered for both installations');
  assert.ok(stagingUi.profiles.some((text) => text.includes('Staging A')), 'target staging profile shown');
  assert.ok(stagingUi.profiles.some((text) => text.includes('Staging B')), 'other staging profile shown');
  assert.ok(stagingUi.actions.includes('Create staging'), 'staging creation action visible');
  assert.ok(stagingUi.actions.includes('Validate integrity'), 'staging validation action visible');
  assert.ok(stagingUi.actions.includes('Remove staging'), 'staging removal action visible');
  log('Settings UI keeps registration, shows staging management and pending retry state');

  // Persisted state after manager restart must still identify the original pending target.
  await closeElectron();
  await launchElectron();
  await waitForView('home-view');
  await clickNav('settings');
  await waitForView('settings-view');
  await waitFor('pending retry state restored after restart', async () => {
    return await evaluate(`(() => {
      if (document.querySelectorAll('#installation-list .installation-item').length !== 2) return false;
      const item = document.querySelector('#installation-list .installation-item[data-installation-id="${installationA.id}"]');
      return Boolean(item?.querySelector('.installation-staging-error'));
    })()`);
  });
  const restoredPending = await evaluate(`(() => {
    const item = document.querySelector('#installation-list .installation-item[data-installation-id="${installationA.id}"]');
    return {
      warning: item?.querySelector('.installation-staging-error')?.textContent ?? '',
      retry: [...(item?.querySelectorAll('button') ?? [])].some((b) => b.textContent.trim() === 'Retry complete uninstall')
    };
  })()`);
  assert.ok(restoredPending.warning.includes('staging_profiles'), `restored warning: ${restoredPending.warning}`);
  assert.equal(restoredPending.retry, true, 'retry action restored after restart');
  log('Pending complete-uninstall state restored after Electron restart');

  // Switch active installation to B through the UI radio.
  await evaluate(`(() => {
    const item = document.querySelector('#installation-list .installation-item[data-installation-id="${installationB.id}"]');
    const radio = item?.querySelector('input[type="radio"]');
    if (!radio) return false;
    radio.click();
    return true;
  })()`);
  await waitFor('B becomes active in UI', async () => evaluate(`(() => {
    const item = document.querySelector('#installation-list .installation-item[data-installation-id="${installationB.id}"]');
    return Boolean(item?.classList.contains('is-active'));
  })()`));

  unlockProcess(lockProcess);
  const deadline = Date.now() + 8000;
  while (Date.now() < deadline && lockProcess.exitCode === null && lockProcess.signalCode === null) {
    await delay(50);
  }
  await delay(200);

  const retried = await evaluate(`(() => {
    const item = document.querySelector('#installation-list .installation-item[data-installation-id="${installationA.id}"]');
    const button = [...item.querySelectorAll('button')].find((b) => b.textContent.trim() === 'Retry complete uninstall');
    if (!button) return false;
    button.click();
    return true;
  })()`);
  assert.equal(retried, true, 'retry button clicked for original target');
  await waitForView('uninstall-view');
  await waitForView('uninstall-completed');
  assert.equal(fs.readFileSync(path.join(gameA, 'DustAET.exe'), 'utf8'), 'original-A');
  assert.equal(fs.existsSync(path.join(gameA, 'Asher')), false);
  assert.equal(fs.existsSync(profileA), false);
  assert.equal(fs.existsSync(path.join(gameB, 'Asher', 'Asher.Runtime.dll')), true);
  assert.equal(fs.existsSync(path.join(profileB, 'profile-b.txt')), true);
  const persistedAfter = JSON.parse(fs.readFileSync(settingsPath, 'utf8'));
  assert.deepEqual(persistedAfter.Installations.map((i) => i.Id), [installationB.id]);
  assert.deepEqual(persistedAfter.PendingUninstalls ?? [], []);
  log('Retry from UI removed only original target even after active switched to B');

  await evaluate(`document.getElementById('uninstall-continue').click()`);
  await delay(300);
  await clickNav('settings');
  await waitForView('settings-view');
  await waitFor('one installation remains in UI', async () =>
    await evaluate(`document.querySelectorAll('#installation-list .installation-item').length === 1`)
  );
  const remaining = await evaluate(`(() => {
    const item = document.querySelector('#installation-list .installation-item');
    return { id: item?.dataset.installationId ?? '', active: item?.classList.contains('is-active') === true };
  })()`);
  assert.equal(remaining.id, installationB.id);
  assert.equal(remaining.active, true);
  log('UI state after retry shows only B as active');

  await closeElectron();
  log('all UI multi-installation failure checks passed');
}

main()
  .catch((err) => {
    console.error(`[ui-failure-e2e] FAIL: ${err.stack ?? err.message}`);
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
