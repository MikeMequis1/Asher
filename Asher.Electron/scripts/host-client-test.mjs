import test from 'node:test';
import assert from 'node:assert/strict';
import { EventEmitter } from 'node:events';
import { PassThrough } from 'node:stream';
import { JsonlClient } from '../src/main/jsonl-client.js';
import { HostManager } from '../src/main/host-manager.js';

function createClient() {
  const writer = new EventEmitter();
  writer.captured = '';
  writer.write = (chunk) => {
    writer.captured += String(chunk);
    return true;
  };
  const reader = new PassThrough();
  const client = new JsonlClient();
  client.attach(writer, reader);
  reader.write(JSON.stringify({ type: 'event', event: 'ready' }) + '\n');
  return { client, writer, reader };
}

test('UTF-8 multibyte data split across stdout chunks is decoded intact', async () => {
  const { client, writer, reader } = createClient();
  const pending = client.request('echo', {});
  const payload = JSON.parse(writer.captured.trim());
  const line =
    JSON.stringify({
      type: 'response',
      requestId: payload.requestId,
      success: true,
      result: { path: 'C:/Jogos/Ação/Dust' }
    }) + '\n';
  const bytes = Buffer.from(line, 'utf8');
  const index = bytes.indexOf(Buffer.from('ç', 'utf8'));

  reader.write(bytes.subarray(0, index + 1));
  reader.write(bytes.subarray(index + 1));

  const result = await Promise.race([
    pending,
    new Promise((_, reject) => setTimeout(() => reject(new Error('timed out')), 200))
  ]);
  assert.equal(result.path, 'C:/Jogos/Ação/Dust');
});

test('writer error rejects pending requests instead of crashing', async () => {
  const writer = new EventEmitter();
  writer.write = () => {
    queueMicrotask(() => writer.emit('error', new Error('EPIPE')));
    return true;
  };
  const reader = new PassThrough();
  const client = new JsonlClient();
  client.attach(writer, reader);
  reader.write(JSON.stringify({ type: 'event', event: 'ready' }) + '\n');

  await assert.rejects(client.request('echo', {}), /EPIPE/);
});

function createFakeChild() {
  const child = new EventEmitter();
  child.stdin = new PassThrough();
  child.stdout = new PassThrough();
  child.stderr = new PassThrough();
  child.killed = false;
  child.kill = () => {
    child.killed = true;
    child.emit('exit', null, 'SIGTERM');
  };
  return child;
}

test('start rejects when host exits before ready', async () => {
  const child = createFakeChild();
  const manager = new HostManager({
    spawnProcess: () => child,
    resolveHost: () => 'fake-host',
    readyTimeoutMs: 1000
  });

  const starting = manager.start();
  queueMicrotask(() => child.emit('exit', 1, null));

  await assert.rejects(
    Promise.race([
      starting,
      new Promise((_, reject) => setTimeout(() => reject(new Error('start hung')), 200))
    ]),
    /exited|exit code/i
  );
});

test('stop kills a host that never answers shutdown', async () => {
  const child = createFakeChild();
  const manager = new HostManager({
    spawnProcess: () => child,
    resolveHost: () => 'fake-host',
    shutdownTimeoutMs: 20,
    killTimeoutMs: 20
  });

  const starting = manager.start();
  child.stdout.write(JSON.stringify({ type: 'event', event: 'ready' }) + '\n');
  await starting;

  await Promise.race([
    manager.stop(),
    new Promise((_, reject) => setTimeout(() => reject(new Error('stop hung')), 300))
  ]);

  assert.equal(child.killed, true);
});
