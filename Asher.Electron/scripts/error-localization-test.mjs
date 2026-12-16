import test from 'node:test';
import assert from 'node:assert/strict';
import { classifyError } from '../src/renderer/errors.js';
import { setLanguage } from '../src/renderer/localization.js';
import { ApplicationClient } from '../src/renderer/application-client.js';

test('structured launch errors localize in en-US, pt-BR and es-ES by code, not text', () => {
  const messages = new Set();
  for (const language of ['en-US', 'pt-BR', 'es-ES']) {
    setLanguage(language);
    const err = Object.assign(new Error('unrelated raw backend text'), {
      code: 'launcher_fatal',
      params: { stage: 'runtime', detail: 'boom' },
      details: 'boom'
    });
    const result = classifyError(err);
    assert.equal(result.kind, 'application');
    assert.equal(result.code, 'launcher_fatal');
    assert.equal(result.details, 'boom');
    assert.equal(result.params.stage, 'runtime');
    assert.match(result.message, /runtime/);
    assert.doesNotMatch(result.message, /unrelated raw backend text/);
    messages.add(result.message);
  }
  assert.equal(messages.size, 3);
});

test('host unavailability is classified by code without reading the message', () => {
  setLanguage('en-US');
  const result = classifyError(
    Object.assign(new Error('completely different text'), { code: 'host_unavailable' })
  );
  assert.equal(result.kind, 'host');
  assert.match(result.message, /Cannot connect/);
});

test('ApplicationClient.invoke preserves code, params and details on the recreated error', async () => {
  const api = {
    onOperationStarted: () => () => {},
    onProgress: () => () => {},
    invoke: async () => ({
      ok: false,
      error: {
        code: 'bootstrap_missing',
        message: 'raw backend',
        params: { path: '/game/Asher/bootstrap.so' },
        details: 'backend detail'
      }
    })
  };
  const client = new ApplicationClient(api);
  await assert.rejects(client.invoke('launchGame'), (err) => {
    assert.equal(err.code, 'bootstrap_missing');
    assert.equal(err.params.path, '/game/Asher/bootstrap.so');
    assert.equal(err.details, 'backend detail');
    return true;
  });
});
