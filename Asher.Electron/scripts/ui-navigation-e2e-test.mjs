/**
 * Real Electron UI navigation audit for Asher with isolated --data-dir and a disposable game
 * folder. Tests Home, Settings, Patch Configuration, Patch Manager, real settings persistence,
 * complete uninstall from the UI, restart and first-run screen. Never launches Dust.
 * Run: node scripts/ui-navigation-e2e-test.mjs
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
const workRoot = fs.mkdtempSync(path.join(os.tmpdir(), 'asher-ui-e2e-'));
const dataDir = path.join(workRoot, 'data');
const gameDir = path.join(workRoot, 'game');
fs.mkdirSync(dataDir, { recursive: true });
fs.mkdirSync(gameDir, { recursive: true });

const originalExe = 'original-ui-game-exe';
fs.writeFileSync(path.join(gameDir, 'DustAET.exe'), originalExe);
fs.writeFileSync(path.join(gameDir, 'save.dat'), 'ui-user-save');

let hostManager = null;
let electronChild = null;
let ws = null;
let messageId = 0;
const pendingMessages = new Map();
let electronStderr = '';

function log(message) {
  console.error(`[ui-e2e] ${message}`);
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

async function waitFor(label, predicate, timeoutMs = 15000, intervalMs = 100) {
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

async function startHostSession() {
  hostManager = new HostManager({
    dataDir,
    readyTimeoutMs: 15000,
    shutdownTimeoutMs: 1000,
    killTimeoutMs: 1000,
    requestTimeoutMs: 30000
  });
  await hostManager.start();
  return hostManager.client;
}

async function stopHostSession() {
  if (hostManager) {
    await hostManager.stop();
    hostManager = null;
  }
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
    [
      electronRoot,
      '--data-dir',
      dataDir,
      `--remote-debugging-port=${port}`,
      '--disable-gpu'
    ],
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
  await waitFor(`${viewId} visible`, async () => {
    return await evaluate(`(() => {
      const el = document.getElementById(${JSON.stringify(viewId)});
      return Boolean(el && !el.hidden);
    })()`);
  }, 15000, 100);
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

async function main() {
  // Prepare a real disposable installed game through the Host API.
  let client = await startHostSession();
  const install = await client.request('install', {
    path: gameDir,
    version: 'ui-test',
    isValid: true,
    source: 'ui-navigation-e2e'
  });
  assert.notEqual(install?.success, false, JSON.stringify(install));
  await client.request('markInstalled', { gameFolderPath: gameDir, gameVersion: 'ui-test' });
  await stopHostSession();

  await launchElectron();
  log('Electron launched with isolated data dir');

  await waitForView('home-view');
  const homeState = await evaluate(`(() => ({
    active: document.getElementById('home-active-installation')?.textContent ?? '',
    cards: [...document.querySelectorAll('#home-view .action-card:not([hidden])')].map((el) => el.id),
    sidebar: [...document.querySelectorAll('#sidebar-nav button')].map((el) => el.dataset.screen)
  }))()`);
  assert.ok(homeState.active.length > 0, 'home shows active installation');
  assert.ok(homeState.sidebar.includes('settings'), 'sidebar has Settings');
  assert.ok(homeState.cards.includes('home-card-manager'), 'home shows Patch Manager card');
  log(`Home navigation ok: ${homeState.cards.join(', ')}`);

  await clickNav('settings');
  await waitForView('settings-view');
  await waitFor('installation list rendered', async () => {
    return await evaluate(`document.querySelectorAll('#installation-list .installation-item').length === 1`);
  });
  const installationName = await evaluate(
    `document.querySelector('#installation-list .installation-name')?.textContent ?? ''`
  );
  assert.ok(installationName.length > 0, 'installation list shows game name');

  const changedTheme = await evaluate(`(() => {
    const select = document.getElementById('settings-theme');
    select.value = 'Dark';
    select.dispatchEvent(new Event('change', { bubbles: true }));
    return select.value;
  })()`);
  assert.equal(changedTheme, 'Dark');
  const settingsFile = path.join(dataDir, 'settings.json');
  await waitFor('general settings persisted from UI', () =>
    fs.existsSync(settingsFile) && fs.readFileSync(settingsFile, 'utf8').includes('"Theme": "Dark"')
  );
  log('Settings screen and general settings persistence ok');

  await clickNav('patchConfig');
  await waitForView('patch-config-view');
  await waitFor('patch config tabs visible', async () => {
    return await evaluate(`document.querySelectorAll('[data-patch-tab]:not([hidden])').length >= 3`);
  });
  const patchState = await evaluate(`(() => ({
    tabs: [...document.querySelectorAll('[data-patch-tab]:not([hidden])')].map((el) => el.dataset.patchTab),
    presenceVisible: !document.getElementById('patch-panel-presence').hidden
  }))()`);
  assert.ok(patchState.tabs.includes('language'), 'patch config has language tab');
  assert.ok(patchState.tabs.includes('presence'), 'patch config has presence tab');
  assert.ok(patchState.tabs.includes('fullscreen'), 'patch config has fullscreen tab');

  await evaluate(`document.querySelector('[data-patch-tab="language"]').click()`);
  await waitFor('language panel visible', async () =>
    await evaluate(`!document.getElementById('patch-panel-language').hidden`)
  );
  await evaluate(`(() => {
    const select = document.getElementById('settings-game-language');
    select.value = 'en';
    select.dispatchEvent(new Event('change', { bubbles: true }));
    return true;
  })()`);
  const gameplayFile = path.join(gameDir, 'Asher', 'Mods', 'config', 'gameplay.json');
  await waitFor('patch settings mirrored after UI change', () =>
    fs.existsSync(gameplayFile) && fs.readFileSync(gameplayFile, 'utf8').includes('"Language": "en"')
  );
  assert.ok(fs.readFileSync(settingsFile, 'utf8').includes('"GameLanguage": "en"'));
  log('Patch Configuration screen and patch settings persistence ok');

  await clickNav('manager');
  await waitForView('manager-view');
  await waitFor('mods rendered', async () => {
    return await evaluate(`document.querySelectorAll('#mod-list .mod-item').length > 5`);
  });
  const modCount = await evaluate(`document.querySelectorAll('#mod-list .mod-item').length`);
  log(`Patch Manager screen ok (${modCount} modules)`);

  await clickNav('home');
  await waitForView('home-view');
  await delay(250);
  await evaluate(`document.getElementById('home-card-settings').click()`);
  await waitForView('settings-view');
  await waitFor('installation list rendered again', async () => {
    return await evaluate(`document.querySelectorAll('#installation-list .installation-item').length === 1`);
  });
  await delay(300);

  // Complete uninstall through the real UI flow.
  await evaluate(`window.confirm = () => true`);
  const clickedUninstall = await evaluate(`(() => {
    const buttons = [...document.querySelectorAll('#installation-list button')];
    const target = buttons.find((button) => button.textContent.trim() === 'Uninstall completely');
    if (!target) return { clicked: false, buttons: buttons.map((b) => b.textContent.trim()) };
    target.click();
    return { clicked: true };
  })()`);
  assert.equal(clickedUninstall.clicked, true, `uninstall button: ${JSON.stringify(clickedUninstall)}`);

  await waitForView('uninstall-view');
  await waitForView('uninstall-completed');
  assert.equal(fs.existsSync(path.join(gameDir, 'Asher')), false, 'Asher folder removed by UI uninstall');
  assert.equal(fs.existsSync(path.join(gameDir, 'DustAET.exe')), true, 'game exe restored by UI uninstall');
  assert.equal(fs.readFileSync(path.join(gameDir, 'DustAET.exe'), 'utf8'), originalExe);
  assert.equal(fs.existsSync(path.join(gameDir, 'Uninstall-Asher.cmd')), false, 'recovery helper removed');
  assert.equal(fs.existsSync(settingsFile), false, 'settings removed by complete uninstall');
  assert.equal(fs.existsSync(path.join(dataDir, 'Staging')), false, 'staging removed by complete uninstall');
  log('Complete uninstall completed from the UI');

  await evaluate(`document.getElementById('uninstall-continue').click()`);
  await waitForView('welcome-view');
  log('Post-uninstall navigation returned to first-run Welcome');
  await closeElectron();

  await waitFor('Electron userData removed after quit', () => {
    return !fs.existsSync(path.join(dataDir, 'electron-user-data'));
  }, 12000, 200);
  assert.equal(fs.existsSync(settingsFile), false, 'settings stay removed after restart');

  // Restart after complete uninstall must be a clean first-run experience.
  await launchElectron();
  await waitForView('welcome-view');
  const restartState = await evaluate(`(() => ({
    welcome: !document.getElementById('welcome-view').hidden,
    sidebar: [...document.querySelectorAll('#sidebar-nav button')].map((el) => el.dataset.screen),
    language: document.getElementById('welcome-language')?.value ?? ''
  }))()`);
  assert.equal(restartState.welcome, true);
  assert.ok(restartState.sidebar.includes('setup'), 'restart exposes wizard navigation');
  assert.equal(restartState.language, 'en-US');
  assert.equal(fs.existsSync(path.join(gameDir, 'Asher')), false);
  log('Restart after complete uninstall shows clean first-run Welcome');
  await closeElectron();

  log('all UI navigation checks passed');
}

main()
  .catch((err) => {
    console.error(`[ui-e2e] FAIL: ${err.message}`);
    if (electronStderr) console.error(electronStderr.slice(-2000));
    process.exitCode = 1;
  })
  .finally(async () => {
    try {
      await closeElectron();
    } catch {
      try {
        electronChild?.kill();
      } catch {
        // best effort
      }
    }
    await stopHostSession().catch(() => {});
    try {
      fs.rmSync(workRoot, { recursive: true, force: true });
    } catch {
      // best effort
    }
  });
