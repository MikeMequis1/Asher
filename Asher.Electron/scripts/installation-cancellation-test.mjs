/**
 * Deterministic cancellation test for the installation screen state machine.
 * Run: node --test scripts/installation-cancellation-test.mjs
 *
 * The host-side cancellation is covered by Asher.Services.Tests (InstallCancellationTests).
 * Here the renderer contract is pinned: cancel -> cancelled, then Try Again -> completed.
 */
import test from 'node:test';
import assert from 'node:assert/strict';
import { InstallationController } from '../src/renderer/installation-controller.js';

function createClient() {
  const listeners = { started: null, progress: null };
  let pendingReject = null;
  let mode = 'pending';

  const client = {
    calls: [],
    cancelled: [],
    installs: 0,
    onOperationStarted(handler) {
      listeners.started = handler;
    },
    onProgress(handler) {
      listeners.progress = handler;
    },
    invoke(method, params) {
      client.calls.push({ method, params });
      if (method === 'isGameInstalled') {
        return Promise.resolve({ result: { installed: true, markers: 'test' } });
      }
      if (method === 'markInstalled') {
        return Promise.resolve({ result: true });
      }
      if (method !== 'install') {
        return Promise.reject(new Error(`unexpected method ${method}`));
      }
      client.installs += 1;
      if (mode === 'complete') {
        return Promise.resolve({
          result: { success: true, message: 'ok', gameFolderPath: params.path }
        });
      }
      return new Promise((resolve, reject) => {
        pendingReject = reject;
      });
    },
    cancel(requestId) {
      client.cancelled.push(requestId);
      queueMicrotask(() => {
        listeners.progress?.({
          method: 'install',
          requestId,
          progress: { percentage: 10, message: 'step', details: '' }
        });
        const error = new Error('Operation was cancelled.');
        error.code = 'cancelled';
        pendingReject?.(error);
      });
      return Promise.resolve({ result: { cancelled: true, targetRequestId: requestId } });
    },
    startOperation(requestId) {
      listeners.started?.({ method: 'install', requestId });
    },
    setMode(next) {
      mode = next;
    }
  };

  return client;
}

const folder = { path: 'X:/game', isValid: true, version: '1.0.0', source: 'test' };

test('cancel during install reaches the cancelled state with real progress', async () => {
  const client = createClient();
  const controller = new InstallationController(client);

  const running = controller.startInstall(folder);
  client.startOperation('req-1');

  assert.equal(controller.state, 'installing');
  assert.equal(controller.requestId, 'req-1');
  assert.equal(controller.canCancel, true);

  const cancelCall = controller.cancelInstall();
  assert.equal(controller.state, 'cancelling');
  await cancelCall;
  assert.deepEqual(client.cancelled, ['req-1']);

  const outcome = await running;
  assert.equal(outcome, 'cancelled');
  assert.equal(controller.state, 'cancelled');
  assert.equal(controller.progress.percentage, 10);
});

test('Try Again after a cancellation completes the installation', async () => {
  const client = createClient();
  const controller = new InstallationController(client);

  const running = controller.startInstall(folder);
  client.startOperation('req-1');
  await controller.cancelInstall();
  await running;
  assert.equal(controller.state, 'cancelled');

  controller.reset();
  assert.equal(controller.state, 'idle');

  client.setMode('complete');
  const outcome = await controller.startInstall(folder);
  assert.equal(outcome, 'completed');
  assert.equal(controller.state, 'completed');
  assert.equal(client.installs, 2);
});

test('cancel is a no-op before the operation reports a request id', async () => {
  const client = createClient();
  const controller = new InstallationController(client);

  await controller.cancelInstall();
  assert.deepEqual(client.cancelled, []);
  assert.equal(controller.canCancel, false);
});
