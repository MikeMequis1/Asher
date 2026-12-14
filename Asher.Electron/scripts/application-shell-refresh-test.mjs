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
