import test from 'node:test';
import assert from 'node:assert/strict';
import { EventEmitter } from 'node:events';
import { PassThrough } from 'node:stream';
import { JsonlClient } from '../src/main/jsonl-client.js';
import { HostManager, resolveHostDataDir } from '../src/main/host-manager.js';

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

test('request timeout rejects and removes pending request', async () => {
  const { client, writer } = createClient();

  await assert.rejects(
    client.request('slow', {}, { timeoutMs: 25 }),
    (err) => err.code === 'timeout'
  );

  const payload = JSON.parse(writer.captured.trim());
  const errors = [];
  client.on('protocol-error', (entry) => errors.push(entry));
  // A late response is an orphan, never an unhandled crash.
  const orphans = [];
  client.on('orphan-response', (entry) => orphans.push(entry));
  const reader = new PassThrough();
  client.attach(writer, reader);
  reader.write(
    JSON.stringify({ type: 'response', requestId: payload.requestId, success: true, result: {} }) + '\n'
  );
  assert.equal(orphans.length, 1);
});

test('malformed host output emits protocol-error instead of throwing', () => {
  const { client, reader } = createClient();
  const errors = [];
  client.on('protocol-error', (entry) => errors.push(entry));
  reader.write('{not-json}\n');
  assert.equal(errors.length, 1);
  assert.match(errors[0].message, /Malformed JSON/);
});

test('response without boolean success is rejected', async () => {
  const { client, writer, reader } = createClient();
  const pending = client.request('echo', {});
  const payload = JSON.parse(writer.captured.trim());
  reader.write(
    JSON.stringify({ type: 'response', requestId: payload.requestId, result: {} }) + '\n'
  );
  await assert.rejects(pending, /success must be a boolean/);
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

test('ready timeout reports error and stops a silent host', async () => {
  const child = createFakeChild();
  const manager = new HostManager({
    spawnProcess: () => child,
    resolveHost: () => 'fake-host',
    readyTimeoutMs: 20,
    shutdownTimeoutMs: 10,
    killTimeoutMs: 10
  });

  await assert.rejects(manager.start(), /ready timeout/);
  assert.equal(manager.status, 'error');
  await new Promise((resolve) => setTimeout(resolve, 30));
  assert.equal(child.killed, true);
});

test('resolveHostDataDir parses explicit isolated directory and rejects missing values', () => {
  assert.equal(resolveHostDataDir(['--data-dir', 'C:/tmp/asher-data']), 'C:/tmp/asher-data');
  assert.equal(resolveHostDataDir(['--data-dir=C:/tmp/asher-data']), 'C:/tmp/asher-data');
  assert.equal(resolveHostDataDir(['--jsonl']), null);
  assert.equal(resolveHostDataDir(['--data-dir']), '');
  assert.equal(resolveHostDataDir(['--data-dir', '--jsonl']), '');
  assert.equal(resolveHostDataDir(['--data-dir=']), '');
});

test('HostManager propagates data-dir on start, restart and recovery', async () => {
  const spawned = [];
  const children = [];
  const manager = new HostManager({
    dataDir: 'C:/tmp/asher-isolated',
    resolveHost: () => 'fake-host',
    readyTimeoutMs: 1000,
    shutdownTimeoutMs: 10,
    killTimeoutMs: 10,
    requestTimeoutMs: 100,
    spawnProcess: (_command, args) => {
      const child = createFakeChild();
      spawned.push(args);
      children.push(child);
      return child;
    }
  });

  const startReady = (child) => {
    child.stdout.write(JSON.stringify({ type: 'event', event: 'ready' }) + '\n');
  };

  const first = manager.start();
  startReady(children[0]);
  await first;
  assert.deepEqual(spawned[0], ['--jsonl', '--data-dir', 'C:/tmp/asher-isolated']);
  assert.deepEqual(manager.lastStartArgs, spawned[0]);

  await manager.stop();
  const restart = manager.start();
  startReady(children[1]);
  await restart;
  assert.deepEqual(spawned[1], ['--jsonl', '--data-dir', 'C:/tmp/asher-isolated']);

  // Unexpected exit puts the manager in terminated; a recovery start must keep the same args.
  children[1].emit('exit', 1, null);
  const recovery = manager.start();
  startReady(children[2]);
  await recovery;
  assert.deepEqual(spawned[2], ['--jsonl', '--data-dir', 'C:/tmp/asher-isolated']);
  await manager.stop();
});

test('HostManager without dataDir keeps the normal host arguments', async () => {
  const spawned = [];
  const child = createFakeChild();
  const manager = new HostManager({
    resolveHost: () => 'fake-host',
    readyTimeoutMs: 1000,
    shutdownTimeoutMs: 10,
    killTimeoutMs: 10,
    requestTimeoutMs: 100,
    spawnProcess: (_command, args) => {
      spawned.push(args);
      return child;
    }
  });
  const starting = manager.start();
  child.stdout.write(JSON.stringify({ type: 'event', event: 'ready' }) + '\n');
  await starting;
  assert.deepEqual(spawned[0], ['--jsonl']);
  await manager.stop();
});

test('stop kills a host that never answers shutdown', async () => {
  const child = createFakeChild();
  const manager = new HostManager({
    spawnProcess: () => child,
    resolveHost: () => 'fake-host',
    shutdownTimeoutMs: 20,
    killTimeoutMs: 20,
    requestTimeoutMs: 100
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
