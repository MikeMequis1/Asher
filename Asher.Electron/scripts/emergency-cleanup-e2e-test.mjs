/**
 * End-to-end audit test for the generated Uninstall-Asher.cmd / .ps1 complete cleanup script.
 * Uses disposable game/data/env directories only; never touches the real user profile.
 * Run: node scripts/emergency-cleanup-e2e-test.mjs
 */
import assert from 'node:assert/strict';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { spawn, spawnSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';
import { HostManager } from '../src/main/host-manager.js';

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const electronRoot = path.resolve(__dirname, '..');
const electronExe = path.join(electronRoot, 'node_modules', 'electron', 'dist', 'electron.exe');

const workRoot = fs.mkdtempSync(path.join(os.tmpdir(), 'asher-emergency-e2e-'));
const dataDir = path.join(workRoot, 'data');
const gameDir = path.join(workRoot, 'game');
const fakeRoaming = path.join(workRoot, 'roaming');
const fakeLocal = path.join(workRoot, 'local');
const fakeTemp = path.join(workRoot, 'temp');
const fakeHostDir = path.join(workRoot, 'host');
for (const dir of [dataDir, gameDir, fakeRoaming, fakeLocal, fakeTemp, fakeHostDir]) {
  fs.mkdirSync(dir, { recursive: true });
}

function write(fullPath, content) {
  fs.mkdirSync(path.dirname(fullPath), { recursive: true });
  fs.writeFileSync(fullPath, content);
  return fullPath;
}

let manager = null;
let holder = null;

async function main() {
  write(path.join(gameDir, 'DustAET.exe'), 'original-game-exe');
  write(path.join(gameDir, 'DustAET.exe.config'), 'original-game-config');
  write(path.join(gameDir, 'save.dat'), 'user-save');

  manager = new HostManager({
    dataDir,
    readyTimeoutMs: 15000,
    shutdownTimeoutMs: 1000,
    killTimeoutMs: 1000,
    requestTimeoutMs: 30000
  });
  await manager.start();
  const install = await manager.client.request('install', {
    path: gameDir,
    version: 'test',
    isValid: true,
    source: 'emergency-cleanup-e2e'
  });
  assert.notEqual(install?.success, false, JSON.stringify(install));
  await manager.client.request('markInstalled', { gameFolderPath: gameDir, gameVersion: 'test' });
  await manager.stop();
  manager = null;

  assert.ok(fs.existsSync(path.join(gameDir, 'Uninstall-Asher.cmd')));
  assert.ok(fs.existsSync(path.join(gameDir, 'Uninstall-Asher.ps1')));

  // Simulate user profile / staging / Electron data and patch configuration residues.
  write(path.join(fakeRoaming, 'Asher', 'settings.json'), JSON.stringify({
    Installations: [{ Id: 'install-1', Path: gameDir }],
    GameFolderPath: gameDir,
    StagingProfiles: [{
      Id: 'session-1',
      SourceInstallationId: 'install-1',
      SourcePath: gameDir,
      RootPath: path.join(workRoot, 'custom-staging', 'install-1', 'session-1')
    }]
  }));
  write(path.join(workRoot, 'custom-staging', 'install-1', 'session-1', 'profile.txt'), 'profile');
  write(path.join(workRoot, 'custom-staging', 'other.txt'), 'keep');
  write(path.join(fakeLocal, 'Asher', 'Staging', 'default', 'session-1', 'copy.txt'), 'copy');
  write(path.join(fakeRoaming, 'asher-electron', 'Cache', 'entry'), 'cache');
  write(path.join(fakeHostDir, 'settings.json'), JSON.stringify({
    Installations: [{ Id: 'install-1', Path: gameDir }],
    GameFolderPath: gameDir
  }));
  write(path.join(fakeHostDir, 'settings.json.corrupt-1'), '{}');
  write(path.join(fakeHostDir, 'keep.txt'), 'keep');
  write(path.join(gameDir, 'Asher', 'patches', 'content.json'), '{}');
  write(path.join(gameDir, 'Asher', 'Mods', 'Asher.Patching.MusicReplacer', 'music-replacer.json'), '{}');
  write(path.join(gameDir, 'Asher', 'AsherLogs', 'runtime.log'), 'log');

  // Simulate the real manager left open: repo electron.exe holds userData and keeps
  // recreating the game AsherLogs folder while the emergency helper runs.
  const holderApp = path.join(workRoot, 'holder-app');
  fs.mkdirSync(holderApp, { recursive: true });
  write(path.join(holderApp, 'package.json'), JSON.stringify({ name: 'asher-holder', version: '1.0.0', main: 'main.js' }));
  write(path.join(holderApp, 'main.js'), `
const { app } = require('electron');
const fs = require('node:fs');
const path = require('node:path');
const userData = ${JSON.stringify(path.join(fakeRoaming, 'asher-electron'))};
const gameLog = ${JSON.stringify(path.join(gameDir, 'Asher', 'AsherLogs', 'manager.log'))};
app.setPath('userData', userData);
fs.mkdirSync(userData, { recursive: true });
setInterval(() => {
  try {
    fs.mkdirSync(path.dirname(gameLog), { recursive: true });
    fs.writeFileSync(gameLog, String(Date.now()));
  } catch {}
}, 50);
app.whenReady().then(() => {
  fs.writeFileSync(${JSON.stringify(path.join(workRoot, 'holder-ready.txt'))}, String(process.pid));
});
`);
  holder = spawn(electronExe, [holderApp], {
    cwd: electronRoot,
    stdio: ['ignore', 'ignore', 'ignore'],
    windowsHide: true
  });
  const readyDeadline = Date.now() + 15000;
  while (Date.now() < readyDeadline &&
    (!fs.existsSync(path.join(workRoot, 'holder-ready.txt'))
      || !fs.existsSync(path.join(gameDir, 'Asher', 'AsherLogs', 'manager.log')))) {
    await new Promise((resolve) => setTimeout(resolve, 100));
  }
  assert.ok(fs.existsSync(path.join(workRoot, 'holder-ready.txt')), 'holder electron should be ready');
  assert.ok(fs.existsSync(path.join(gameDir, 'Asher', 'AsherLogs', 'manager.log')), 'holder should recreate game logs');

  const env = {
    ...process.env,
    APPDATA: fakeRoaming,
    LOCALAPPDATA: fakeLocal,
    TEMP: fakeTemp,
    TMP: fakeTemp,
    ASHER_HOST_SETTINGS_DIR: fakeHostDir
  };
  const cmdPath = path.join(gameDir, 'Uninstall-Asher.cmd');
  const result = spawnSync(
    process.env.ComSpec || 'cmd.exe',
    ['/c', cmdPath],
    {
      input: 'Y\r\n\r\n',
      encoding: 'utf8',
      env,
      timeout: 30000,
      windowsHide: true
    }
  );
  assert.equal(result.status, 0, `script exit=${result.status}\n${result.stdout}\n${result.stderr}`);
  assert.match(result.stdout, /Removed:/);
  assert.equal(fs.readFileSync(path.join(gameDir, 'DustAET.exe'), 'utf8'), 'original-game-exe');
  assert.equal(fs.readFileSync(path.join(gameDir, 'DustAET.exe.config'), 'utf8'), 'original-game-config');
  assert.equal(fs.readFileSync(path.join(gameDir, 'save.dat'), 'utf8'), 'user-save');
  assert.equal(fs.existsSync(path.join(gameDir, 'DustAET.real.exe')), false);
  assert.equal(fs.existsSync(path.join(gameDir, 'Asher')), false);
  assert.equal(fs.existsSync(path.join(fakeRoaming, 'Asher')), false);
  assert.equal(fs.existsSync(path.join(fakeLocal, 'Asher')), false);
  assert.equal(fs.existsSync(path.join(fakeRoaming, 'asher-electron')), false);
  const exitDeadline = Date.now() + 8000;
  while (Date.now() < exitDeadline && holder.exitCode === null && holder.signalCode === null) {
    await new Promise((resolve) => setTimeout(resolve, 100));
  }
  assert.ok(holder.exitCode !== null || holder.signalCode !== null, 'holder electron should be stopped');
  await new Promise((resolve) => setTimeout(resolve, 500));
  assert.equal(fs.existsSync(path.join(gameDir, 'Asher')), false, 'game AsherLogs must not be recreated');
  assert.equal(fs.existsSync(path.join(fakeRoaming, 'asher-electron')), false, 'locked userData must not be recreated');
  assert.equal(fs.existsSync(path.join(fakeHostDir, 'settings.json')), false);
  assert.equal(fs.existsSync(path.join(fakeHostDir, 'settings.json.corrupt-1')), false);
  assert.equal(fs.existsSync(path.join(fakeHostDir, 'keep.txt')), true);
  assert.equal(fs.existsSync(path.join(workRoot, 'custom-staging', 'install-1', 'session-1')), false);
  assert.equal(fs.existsSync(path.join(workRoot, 'custom-staging', 'other.txt')), true);

  // Helper cleanup runs after the script window closes.
  const deadline = Date.now() + 8000;
  while (Date.now() < deadline &&
    (fs.existsSync(path.join(gameDir, 'Uninstall-Asher.cmd'))
      || fs.existsSync(path.join(gameDir, 'Uninstall-Asher.ps1')))) {
    await new Promise((resolve) => setTimeout(resolve, 200));
  }
  assert.equal(fs.existsSync(path.join(gameDir, 'Uninstall-Asher.cmd')), false, 'cmd helper should self-delete');
  assert.equal(fs.existsSync(path.join(gameDir, 'Uninstall-Asher.ps1')), false, 'ps1 helper should self-delete');

  console.error('[emergency-cleanup-e2e] all checks passed');
}

main()
  .catch((err) => {
    console.error(`[emergency-cleanup-e2e] FAIL: ${err.stack ?? err.message}`);
    process.exitCode = 1;
  })
  .finally(async () => {
    if (manager) {
      await manager.stop().catch(() => {});
    }
    if (holder && holder.exitCode === null && holder.signalCode === null) {
      try {
        holder.kill();
      } catch {
        // best effort
      }
    }
    try {
      fs.rmSync(workRoot, { recursive: true, force: true });
    } catch {
      // best effort
    }
  });
