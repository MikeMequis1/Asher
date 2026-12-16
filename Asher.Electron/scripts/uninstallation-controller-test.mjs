/**
 * Renderer contract test for the uninstallation controller, including the complete mode.
 * Run: node --test scripts/uninstallation-controller-test.mjs
 */
import test from 'node:test';
import assert from 'node:assert/strict';
import { UninstallationController } from '../src/renderer/uninstallation-controller.js';

function createClient(result = { success: true, gameFolderPath: 'X:/game' }) {
  return {
    calls: [],
    onOperationStarted() {},
    onProgress() {},
    async invoke(method, params) {
      this.calls.push({ method, params });
      if (method === 'uninstall' || method === 'retryCompleteUninstall') return { result };
      if (method === 'isGameInstalled') return { result: { installed: false } };
      throw new Error(`unexpected method ${method}`);
    },
    async cancel() {}
  };
}

test('complete uninstall sends complete=true and does not require safe-uninstall capability', async () => {
  const client = createClient();
  const controller = new UninstallationController(client);

  const outcome = await controller.startUninstall('X:/game', false, { complete: true });

  assert.equal(outcome, 'completed');
  assert.deepEqual(
    client.calls.find((call) => call.method === 'uninstall')?.params,
    { gameFolderPath: 'X:/game', complete: true }
  );
  assert.equal(controller.state, 'completed');
});

test('ordinary uninstall keeps the existing request shape', async () => {
  const client = createClient();
  const controller = new UninstallationController(client);

  const outcome = await controller.startUninstall('X:/game', true);

  assert.equal(outcome, 'completed');
  assert.deepEqual(
    client.calls.find((call) => call.method === 'uninstall')?.params,
    { gameFolderPath: 'X:/game' }
  );
});

test('complete uninstall sends the captured installation id with the target path', async () => {
  const client = createClient();
  const controller = new UninstallationController(client);

  const outcome = await controller.startUninstall('X:/target', false, {
    complete: true,
    installationId: 'install-a'
  });

  assert.equal(outcome, 'completed');
  assert.deepEqual(
    client.calls.find((call) => call.method === 'uninstall')?.params,
    { gameFolderPath: 'X:/target', complete: true, installationId: 'install-a' }
  );
});

test('retry uses the original operation id and never falls back to the active installation', async () => {
  const client = createClient();
  const controller = new UninstallationController(client);

  const outcome = await controller.startUninstall('X:/target', false, {
    complete: true,
    installationId: 'install-a',
    operationId: 'uninst-123'
  });

  assert.equal(outcome, 'completed');
  const call = client.calls.find((entry) => entry.method === 'retryCompleteUninstall');
  assert.ok(call);
  assert.deepEqual(call.params, { operationId: 'uninst-123' });
  assert.equal(client.calls.some((entry) => entry.method === 'uninstall'), false);
});
