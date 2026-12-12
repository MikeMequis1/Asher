/**
 * Protocol evidence: the host emits stable progress codes with the install/uninstall events.
 * Run: node scripts/progress-protocol-check.mjs
 */
import { spawn } from 'node:child_process';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const repoRoot = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..', '..');
const hostExe = path.join(repoRoot, 'Asher.Host', 'bin', 'x86', 'Debug', 'net8.0', 'Asher.Host.exe');
const dataDir = fs.mkdtempSync(path.join(os.tmpdir(), 'asher-progress-'));
const gameDir = fs.mkdtempSync(path.join(os.tmpdir(), 'asher-progress-game-'));
fs.writeFileSync(path.join(gameDir, 'DustAET.exe'), 'stub');

const child = spawn(hostExe, ['--jsonl', '--data-dir', dataDir], {
  stdio: ['pipe', 'pipe', 'inherit'],
  windowsHide: true
});

let buffer = '';
const events = [];
const waiters = new Map();
child.stdout.on('data', (chunk) => {
  buffer += chunk.toString('utf8');
  let index;
  while ((index = buffer.indexOf('\n')) >= 0) {
    const line = buffer.slice(0, index).trim();
    buffer = buffer.slice(index + 1);
    if (!line) continue;
    const message = JSON.parse(line);
    events.push(message);
    const done = waiters.get(message.requestId);
    if (done && message.type === 'response') {
      waiters.delete(message.requestId);
      done(message);
    }
  }
});

const send = (requestId, method, params) =>
  new Promise((resolve) => {
    waiters.set(requestId, resolve);
    child.stdin.write(JSON.stringify({ requestId, method, params }) + '\n');
  });

await new Promise((resolve) => {
  const timer = setInterval(() => {
    if (events.some((event) => event.type === 'event' && event.event === 'ready')) {
      clearInterval(timer);
      resolve();
    }
  }, 20);
});

const install = await send('install-1', 'install', {
  path: gameDir,
  version: 'test',
  isValid: true,
  source: 'protocol-check'
});
const installCodes = events
  .filter((event) => event.type === 'progress' && event.requestId === 'install-1')
  .map((event) => event.progress?.code);

const uninstall = await send('uninstall-1', 'uninstall', { gameFolderPath: gameDir });
const uninstallCodes = events
  .filter((event) => event.type === 'progress' && event.requestId === 'uninstall-1')
  .map((event) => event.progress?.code);

await send('shutdown', 'shutdown', null);
child.stdin.end();
await new Promise((resolve) => child.on('exit', resolve));

fs.rmSync(gameDir, { recursive: true, force: true });
fs.rmSync(dataDir, { recursive: true, force: true });

const codePattern = /^[a-z]+(\.[a-z]+)+$/;
const result = {
  installSuccess: install.success,
  installCodes,
  uninstallSuccess: uninstall.success,
  uninstallCodes,
  allCoded: [...installCodes, ...uninstallCodes].every(
    (code) => typeof code === 'string' && codePattern.test(code)
  )
};
console.log(JSON.stringify(result, null, 2));
if (!result.installSuccess || !result.uninstallSuccess || !result.allCoded) {
  process.exitCode = 1;
}
