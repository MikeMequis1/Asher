import test from 'node:test';
import assert from 'node:assert/strict';
import { ApplicationShell } from '../src/renderer/application-shell.js';

function createClient() {
  return {
    onHostStatusChanged() {},
    async runPreflight() {
      return { requiresComponents: false };
    },
    async getHostStatus() {
      return { status: 'ready', message: 'connected' };
    },
    async invoke(method) {
      switch (method) {
        case 'getApplicationMode':
          return { result: { mode: 'installWizard' } };
        case 'getSettings':
          return {
            result: {
              gameFolderPath: '',
              language: 'en-US',
              theme: 'Light'
            }
          };
        case 'getPlatformInfo':
          return {
            result: {
              kind: 'windows',
              usesLauncherSwap: true,
              supportsRecoveryHelper: true
            }
          };
        case 'listInstallations':
          return { result: [] };
        default:
          return { result: null };
      }
    }
  };
}

test('activeHasAsher reports whether the selected installation has Asher', async () => {
  globalThis.window = { asher: {} };
  globalThis.document = { getElementById: () => null };
  const shell = new ApplicationShell({
    onHostStatusChanged() {},
    async runPreflight() {
      return { requiresComponents: false };
    },
    async getHostStatus() {
      return { status: 'ready', message: 'connected' };
    },
    async invoke(method) {
      switch (method) {
        case 'getApplicationMode':
          return { result: { mode: 'manager' } };
        case 'getSettings':
          return { result: { gameFolderPath: 'D:/Steam/Dust', language: 'en-US', theme: 'Light' } };
        case 'getPlatformInfo':
          return { result: { kind: 'windows', usesLauncherSwap: true, supportsRecoveryHelper: true } };
        case 'listInstallations':
          return {
            result: [
              {
                id: 'steam',
                path: 'D:/Steam/Dust',
                distribution: 'Steam',
                availability: 'valid',
                asherInstalled: false,
                isActive: true
              }
            ]
          };
        case 'getGameFolderInfo':
          return { result: { path: 'D:/Steam/Dust', isFolderValid: true, isValid: true } };
        case 'getInstallState':
          return { result: { state: 'notInstalled', canUninstall: false, canRestore: false } };
        default:
          return { result: null };
      }
    }
  });

  await shell.start();

  assert.equal(shell.canShowManager, true);
  assert.equal(shell.activeHasAsher, false);
});

test('home launch state comes from the active original installation, not staging profiles', async () => {
  globalThis.window = { asher: {} };
  globalThis.document = { getElementById: () => null };
  const shell = new ApplicationShell({
    onHostStatusChanged() {},
    async runPreflight() {
      return { requiresComponents: false };
    },
    async getHostStatus() {
      return { status: 'ready', message: 'connected' };
    },
    async invoke(method) {
      switch (method) {
        case 'getApplicationMode':
          return { result: { mode: 'manager' } };
        case 'getSettings':
          return { result: { gameFolderPath: 'D:/GOG/Dust', language: 'en-US', theme: 'Light' } };
        case 'getPlatformInfo':
          return { result: { kind: 'windows', usesLauncherSwap: true, supportsRecoveryHelper: true } };
        case 'listInstallations':
          return {
            result: [
              {
                id: 'gog',
                path: 'D:/GOG/Dust',
                distribution: 'GOG',
                availability: 'valid',
                asherInstalled: false,
                isActive: true
              }
            ]
          };
        case 'getGameFolderInfo':
          return { result: { path: 'D:/GOG/Dust', isFolderValid: true, isValid: true } };
        case 'getInstallState':
          return { result: { state: 'notInstalled', canUninstall: false, canRestore: false } };
        default:
          return { result: null };
      }
    }
  });

  await shell.start();

  assert.equal(shell.applicationState.activeStaging, undefined);
  assert.equal(shell.canLaunchGame, false);
});

test('first-run wizard keeps wizard navigation until Finish', async () => {
  globalThis.window = { asher: {} };
  globalThis.document = { getElementById: () => null };

  let mode = 'installWizard';
  let installed = false;
  let registrations = [];
  const client = {
    onHostStatusChanged() {},
    async runPreflight() {
      return { requiresComponents: false };
    },
    async getHostStatus() {
      return { status: 'ready', message: 'connected' };
    },
    async invoke(method) {
      switch (method) {
        case 'getApplicationMode':
          return { result: { mode } };
        case 'getSettings':
          return {
            result: {
              gameFolderPath: registrations.length ? 'D:/Dust' : '',
              language: 'en-US',
              theme: 'Light'
            }
          };
        case 'getPlatformInfo':
          return {
            result: { kind: 'windows', usesLauncherSwap: true, supportsRecoveryHelper: true }
          };
        case 'listInstallations':
          return { result: registrations };
        case 'getGameFolderInfo':
          return {
            result: registrations.length ? { path: 'D:/Dust', isFolderValid: true, isValid: true } : null
          };
        case 'getInstallState':
          return {
            result: {
              state: installed ? 'installed' : 'notInstalled',
              canUninstall: installed,
              canRestore: installed
            }
          };
        default:
          return { result: null };
      }
    }
  };

  const shell = new ApplicationShell(client);
  const entered = [];
  shell.onEnterScreen = async (screen) => {
    entered.push(screen);
  };

  await shell.start();
  assert.equal(shell.screen, 'welcome');
  assert.equal(shell.isManagerMode, false);
  entered.length = 0;

  mode = 'manager';
  registrations = [
    {
      id: 'dust',
      path: 'D:/Dust',
      availability: 'valid',
      asherInstalled: false,
      asherState: 'notInstalled',
      isActive: true
    }
  ];
  await shell.onConfigurationSaved();
  assert.equal(shell.screen, 'install');
  assert.equal(shell.canShowManager, true);
  assert.equal(shell.isManagerMode, false);

  installed = true;
  registrations = [
    {
      id: 'dust',
      path: 'D:/Dust',
      availability: 'valid',
      asherInstalled: true,
      asherState: 'installed',
      isActive: true
    }
  ];
  await shell.refreshApplicationState();
  assert.equal(shell.isManagerMode, false);

  await shell.finishInstallation();
  assert.equal(shell.isManagerMode, true);
  assert.equal(shell.screen, 'home');
  assert.deepEqual(entered, ['install', 'home']);
});

test('background state refresh keeps the active screen and never re-enters loading', async () => {
  globalThis.window = { asher: {} };
  globalThis.document = { getElementById: () => null };
  const shell = new ApplicationShell(createClient());
  const phases = [];
  shell.onChange = () => phases.push(shell.phase);

  await shell.start();
  await shell.navigateTo('settings');
  assert.equal(shell.screen, 'settings');
  phases.length = 0;

  await shell.refreshApplicationState();

  assert.equal(shell.screen, 'settings');
  assert.equal(shell.phase, 'ready');
  assert.deepEqual(phases, ['ready']);
});
