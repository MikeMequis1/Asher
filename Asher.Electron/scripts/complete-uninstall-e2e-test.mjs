/**
 * End-to-end audit test for installation, navigation-relevant persisted state, patch
 * configuration, complete uninstall, restart and clean reinstall. Uses only disposable
 * directories and a dummy game folder; never launches Dust or touches real user data.
 * Run: node scripts/complete-uninstall-e2e-test.mjs
 */
import assert from 'node:assert/strict';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { HostManager } from '../src/main/host-manager.js';

const workRoot = fs.mkdtempSync(path.join(os.tmpdir(), 'asher-complete-e2e-'));
const dataDir = path.join(workRoot, 'data');
const gameDir = path.join(workRoot, 'game');
fs.mkdirSync(dataDir, { recursive: true });
fs.mkdirSync(gameDir, { recursive: true });

function write(relative, content) {
  const full = path.join(relative);
  fs.mkdirSync(path.dirname(full), { recursive: true });
  fs.writeFileSync(full, content);
  return full;
}

function exists(file) {
  return fs.existsSync(file);
}

let manager = null;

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

function check(label, condition, details = '') {
  if (!condition) {
    throw new Error(`${label} failed${details ? `: ${details}` : ''}`);
  }
  console.error(`[OK] ${label}`);
}

async function main() {
  const originalExe = 'original-game-exe';
  const originalConfig = 'original-game-config';
  const saveData = 'user-save-data';
  write(path.join(gameDir, 'DustAET.exe'), originalExe);
  write(path.join(gameDir, 'DustAET.exe.config'), originalConfig);
  write(path.join(gameDir, 'save.dat'), saveData);
  const outsideFile = write(path.join(workRoot, 'outside.txt'), 'preserve-me');

  let client = await startHost();

  const initial = await client.request('getSettings');
  const initialMode = await client.request('getApplicationMode');
  check('initial state is first-run', initial.language === 'en-US' && initial.firstRun === true);
  check('initial mode is install wizard', initialMode.mode === 'installWizard');
  check('initial installation list is empty', (await client.request('listInstallations')).length === 0);

  const install = await client.request('install', {
    path: gameDir,
    version: 'test',
    isValid: true,
    source: 'complete-uninstall-e2e'
  });
  check('install succeeds', install?.success !== false, JSON.stringify(install));
  await client.request('markInstalled', { gameFolderPath: gameDir, gameVersion: 'test' });
  check('game Asher folder created', exists(path.join(gameDir, 'Asher')));
  check('original executable backed up', exists(path.join(gameDir, 'DustAET.real.exe')));
  check('recovery helpers created', exists(path.join(gameDir, 'Uninstall-Asher.cmd')) && exists(path.join(gameDir, 'Uninstall-Asher.ps1')));

  const stateAfterInstall = await client.request('getSettings');
  await client.request('saveSettings', {
    ...stateAfterInstall,
    language: 'pt-BR',
    theme: 'Dark',
    gameLanguage: 'en',
    gameLanguageEnabled: true,
    fullscreenShortcut: 'Ctrl+Shift+F',
    richPresenceEnabled: true,
    richPresencePreset: 'detailed'
  });
  const settingsPath = path.join(dataDir, 'settings.json');
  const savedSettings = fs.readFileSync(settingsPath, 'utf8');
  check('general settings persisted', savedSettings.includes('"Language": "pt-BR"') && savedSettings.includes('"Theme": "Dark"'));
  const gameplayPath = path.join(gameDir, 'Asher', 'Mods', 'config', 'gameplay.json');
  check('patch gameplay config mirrored into installation', exists(gameplayPath));
  const gameplay = fs.readFileSync(gameplayPath, 'utf8');
  check('patch settings have changed values', gameplay.includes('"Ctrl+Shift+F"') && gameplay.includes('"en"'));

  write(path.join(gameDir, 'Asher', 'patches', 'content.json'), '{}');
  write(path.join(gameDir, 'Asher', 'patches', 'content-v2.json'), '{}');
  write(path.join(gameDir, 'Asher', 'patches', 'assets', 'bg.png'), 'png');
  write(
    path.join(gameDir, 'Asher', 'Mods', 'Asher.Patching.MusicReplacer', 'music-replacer.json'),
    '{}'
  );
  write(
    path.join(gameDir, 'Asher', 'Mods', 'Asher.Patching.MusicReplacer', 'Assets', 'theme.wav'),
    'wav'
  );
  write(path.join(gameDir, 'Asher', 'AsherLogs', 'runtime.log'), 'log');
  write(path.join(gameDir, 'Asher', 'Mods', 'Custom.Mod.dll'), 'custom');
  write(path.join(gameDir, 'Asher.App', 'legacy.txt'), 'legacy');
  write(path.join(gameDir, 'Asher.Backup', 'legacy.txt'), 'legacy');
  write(path.join(gameDir, 'patches', 'legacy.txt'), 'legacy');
  write(path.join(dataDir, 'Staging', 'default', 'session-1', 'copy.txt'), 'copy');
  write(path.join(dataDir, 'settings.json.corrupt-1'), '{}');
  const unrelatedInDataDir = write(path.join(dataDir, 'unrelated.txt'), 'preserve-me-too');

  const uninstall = await client.request('uninstall', {
    gameFolderPath: gameDir,
    complete: true
  });
  check('complete uninstall succeeds', uninstall?.success === true, JSON.stringify(uninstall));
  check('uninstall reports removed Asher path', String(uninstall?.details ?? '').includes(path.join(gameDir, 'Asher')));

  check('original executable restored', fs.readFileSync(path.join(gameDir, 'DustAET.exe'), 'utf8') === originalExe);
  check('original config restored', fs.readFileSync(path.join(gameDir, 'DustAET.exe.config'), 'utf8') === originalConfig);
  check('game save preserved', fs.readFileSync(path.join(gameDir, 'save.dat'), 'utf8') === saveData);
  check('outside file preserved', fs.readFileSync(outsideFile, 'utf8') === 'preserve-me');
  check('renamed executable removed', !exists(path.join(gameDir, 'DustAET.real.exe')));
  check('Asher folder removed', !exists(path.join(gameDir, 'Asher')));
  check('legacy Asher dirs removed', !exists(path.join(gameDir, 'Asher.App')) && !exists(path.join(gameDir, 'Asher.Backup')) && !exists(path.join(gameDir, 'patches')));
  check('recovery helpers removed', !exists(path.join(gameDir, 'Uninstall-Asher.cmd')) && !exists(path.join(gameDir, 'Uninstall-Asher.ps1')));
  check('application settings removed', !exists(settingsPath) && !exists(path.join(dataDir, 'settings.json.corrupt-1')));
  check('staging data removed', !exists(path.join(dataDir, 'Staging')));
  check('unrelated data in isolated root preserved', exists(unrelatedInDataDir));

  await stopHost();
  client = await startHost();

  const afterRestart = await client.request('getSettings');
  const modeAfterRestart = await client.request('getApplicationMode');
  const installationsAfterRestart = await client.request('listInstallations');
  check('restart returns to first-run defaults', afterRestart.language === 'en-US' && afterRestart.theme === 'Light' && afterRestart.firstRun === true);
  check('restart mode is install wizard', modeAfterRestart.mode === 'installWizard');
  check('registrations were removed', installationsAfterRestart.length === 0);
  check('no Asher folder recreated after restart', !exists(path.join(gameDir, 'Asher')));
  const contentState = await client.request('getContentPatcherState');
  check('no patch manifest state after cleanup', contentState.v1ManifestPresent === false && contentState.v2ManifestPresent === false);

  const reinstall = await client.request('install', {
    path: gameDir,
    version: 'test',
    isValid: true,
    source: 'complete-uninstall-e2e-reinstall'
  });
  check('clean reinstall succeeds', reinstall?.success !== false, JSON.stringify(reinstall));
  await client.request('markInstalled', { gameFolderPath: gameDir, gameVersion: 'test' });
  const afterReinstall = await client.request('getSettings');
  check('reinstall behaves as fresh setup', afterReinstall.firstRun === false && afterReinstall.language === 'en-US');
  const reinstalled = await client.request('listInstallations');
  check('reinstall registers active installation', reinstalled.length === 1 && reinstalled[0].isActive === true && reinstalled[0].asherInstalled === true);

  const finalUninstall = await client.request('uninstall', {
    gameFolderPath: gameDir,
    complete: true
  });
  check('second complete uninstall succeeds', finalUninstall?.success === true, JSON.stringify(finalUninstall));
  check('final cleanup leaves no Asher folder', !exists(path.join(gameDir, 'Asher')));
  check('final cleanup leaves no settings', !exists(settingsPath));

  console.error('[complete-uninstall-e2e] all checks passed');
}

main()
  .catch((err) => {
    console.error(`[complete-uninstall-e2e] FAIL: ${err.message}`);
    process.exitCode = 1;
  })
  .finally(async () => {
    await stopHost().catch(() => {});
    try {
      fs.rmSync(workRoot, { recursive: true, force: true });
    } catch {
      // best effort
    }
  });
