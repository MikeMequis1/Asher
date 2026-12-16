/**
 * Event fan-out regression test: every controller must receive progress/operation events.
 * Previously the last registration (uninstall) replaced the install handler, so install progress
 * and the Cancel button never reached the UI.
 * Run: node --test scripts/application-client-events-test.mjs
 */
import test from 'node:test';
import assert from 'node:assert/strict';
import { ApplicationClient } from '../src/renderer/application-client.js';

function createApi() {
  const listeners = { started: [], progress: [] };
  return {
    onOperationStarted(handler) {
      listeners.started.push(handler);
      return () => listeners.started.splice(listeners.started.indexOf(handler), 1);
    },
    onProgress(handler) {
      listeners.progress.push(handler);
      return () => listeners.progress.splice(listeners.progress.indexOf(handler), 1);
    },
    emitStarted(payload) {
      for (const handler of [...listeners.started]) handler(payload);
    },
    emitProgress(payload) {
      for (const handler of [...listeners.progress]) handler(payload);
    }
  };
}

test('progress events reach every registered controller', () => {
  const api = createApi();
  const client = new ApplicationClient(api);
  const install = [];
  const uninstall = [];
  client.onProgress((payload) => install.push(payload));
  client.onProgress((payload) => uninstall.push(payload));

  api.emitProgress({ method: 'install', requestId: 'r1', progress: { percentage: 10 } });

  assert.equal(install.length, 1);
  assert.equal(uninstall.length, 1);
});

test('operation-started events reach every registered controller', () => {
  const api = createApi();
  const client = new ApplicationClient(api);
  const seen = [];
  client.onOperationStarted((payload) => seen.push(`a:${payload.method}`));
  client.onOperationStarted((payload) => seen.push(`b:${payload.method}`));

  api.emitStarted({ method: 'install', requestId: 'r1' });

  assert.deepEqual(seen, ['a:install', 'b:install']);
});

test('structured IPC errors keep message and code in the renderer', async () => {
  const api = {
    ...createApi(),
    async invoke() {
      return { ok: false, error: { code: 'application_error', message: 'Launcher fatal detail' } };
    }
  };
  const client = new ApplicationClient(api);
  await assert.rejects(
    client.invoke('launchGame'),
    (err) => err.message === 'Launcher fatal detail' && err.code === 'application_error'
  );
});

test('successful tagged IPC response is unpacked', async () => {
  const api = {
    ...createApi(),
    async invoke() {
      return { ok: true, requestId: 'r1', result: { value: 42 } };
    }
  };
  const client = new ApplicationClient(api);
  assert.deepEqual(await client.invoke('getSettings'), {
    requestId: 'r1',
    result: { value: 42 }
  });
});

test('unsubscribing stops delivery for that handler only', () => {
  const api = createApi();
  const client = new ApplicationClient(api);
  const kept = [];
  const dropped = [];
  client.onProgress((payload) => kept.push(payload));
  const unsubscribe = client.onProgress((payload) => dropped.push(payload));
  unsubscribe();

  api.emitProgress({ method: 'install', requestId: 'r1', progress: {} });

  assert.equal(kept.length, 1);
  assert.equal(dropped.length, 0);
});
