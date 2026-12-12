/**
 * Opt-in module installation in the Patch Manager controller.
 * Run: node --test scripts/optin-module-test.mjs
 */
import test from 'node:test';
import assert from 'node:assert/strict';
import { ModManagerController } from '../src/renderer/mod-manager.js';

function createClient() {
  const state = {
    mods: [{ fileName: 'Existing.Mod.dll', name: 'Existing', description: '', isEnabled: true }],
    optIn: [
      {
        id: 'content-patcher',
        fileName: 'Asher.Patching.ContentPatcher.dll',
        availability: 'available',
        installed: false,
        enabled: false
      }
    ],
    installResult: { success: true, code: 'installed', errorMessage: '' },
    installPending: null
  };

  const client = {
    calls: [],
    invoke(method, params) {
      client.calls.push({ method, params });
      if (method === 'getMods') return Promise.resolve({ result: state.mods });
      if (method === 'listOptInModules') return Promise.resolve({ result: state.optIn });
      if (method === 'installModule') {
        if (state.installPending) return state.installPending;
        if (state.installResult.success) {
          state.optIn = state.optIn.map((module) => ({ ...module, installed: true }));
          state.mods = [
            ...state.mods,
            {
              fileName: 'Asher.Patching.ContentPatcher.dll',
              name: '',
              description: '',
              isEnabled: false
            }
          ];
        }
        return Promise.resolve({ result: state.installResult });
      }
      return Promise.reject(new Error(`unexpected method ${method}`));
    }
  };

  return { client, state };
}

test('load exposes opt-in modules that are not installed', async () => {
  const { client } = createClient();
  const controller = new ModManagerController(client);

  await controller.loadMods();

  assert.equal(controller.loadState, 'loaded');
  assert.equal(controller.optInModules.length, 1);
  assert.equal(controller.optInModules[0].availability, 'available');
  assert.equal(controller.optInModules[0].installed, false);
});

test('install refreshes the lists and reports the success code', async () => {
  const { client } = createClient();
  const controller = new ModManagerController(client);

  await controller.loadMods();
  const code = await controller.installModule('content-patcher');

  assert.equal(code, 'installed');
  assert.equal(controller.moduleError, null);
  assert.equal(controller.installingModuleId, null);
  assert.equal(controller.optInModules[0].installed, true);
  assert.ok(
    controller.mods.some((mod) => mod.fileName === 'Asher.Patching.ContentPatcher.dll')
  );
  assert.ok(client.calls.some((call) => call.method === 'installModule'));
});

test('a failed install keeps the module not installed and exposes a code', async () => {
  const { client, state } = createClient();
  state.installResult = { success: false, code: 'payload_missing', errorMessage: 'missing' };
  const controller = new ModManagerController(client);

  await controller.loadMods();
  const code = await controller.installModule('content-patcher');

  assert.equal(code, null);
  assert.deepEqual(controller.moduleError, { code: 'payload_missing', message: 'missing' });
  assert.equal(controller.optInModules[0].installed, false);
});

test('duplicate clicks are ignored while an install is in flight', async () => {
  const { client, state } = createClient();
  let resolveInstall;
  state.installPending = new Promise((resolve) => {
    resolveInstall = resolve;
  });
  const controller = new ModManagerController(client);
  await controller.loadMods();

  const first = controller.installModule('content-patcher');
  assert.equal(controller.installingModuleId, 'content-patcher');
  assert.equal(await controller.installModule('content-patcher'), null);

  resolveInstall({ result: { success: true, code: 'installed', errorMessage: '' } });
  state.installPending = null;

  assert.equal(await first, 'installed');
  const installCalls = client.calls.filter((call) => call.method === 'installModule');
  assert.equal(installCalls.length, 1);
});

test('a communication failure is reported without inventing success', async () => {
  const { client } = createClient();
  client.invoke = (method) => {
    if (method === 'getMods') return Promise.resolve({ result: [] });
    if (method === 'listOptInModules') {
      return Promise.resolve({
        result: [
          {
            id: 'content-patcher',
            fileName: 'Asher.Patching.ContentPatcher.dll',
            availability: 'available',
            installed: false,
            enabled: false
          }
        ]
      });
    }
    return Promise.reject(new Error('Host is not available'));
  };
  const controller = new ModManagerController(client);
  await controller.loadMods();

  const code = await controller.installModule('content-patcher');

  assert.equal(code, null);
  assert.equal(controller.moduleError.code, 'communication');
});
