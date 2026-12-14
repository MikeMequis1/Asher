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
