import assert from 'node:assert/strict';
import crypto from 'node:crypto';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import test from 'node:test';
import zlib from 'node:zlib';
import { treeDigestFromTarGz } from './tar-tree-digest.mjs';

function tarHeader(name, size, type) {
  const header = Buffer.alloc(512, 0);
  header.write(name, 0, Math.min(Buffer.byteLength(name, 'utf8'), 100), 'utf8');
  header.write('0000644\0', 100, 8, 'ascii');
  header.write('0000000\0', 108, 8, 'ascii');
  header.write('0000000\0', 116, 8, 'ascii');
  header.write(`${size.toString(8).padStart(11, '0')}\0`, 124, 12, 'ascii');
  header.write('00000000000\0', 136, 12, 'ascii');
  header.write('        ', 148, 8, 'ascii');
  header.write(type, 156, 1, 'ascii');
  header.write('ustar\0', 257, 6, 'ascii');
  header.write('00', 263, 2, 'ascii');
  let sum = 0;
  for (const byte of header) sum += byte;
  header.write(`${sum.toString(8).padStart(6, '0')}\0 `, 148, 8, 'ascii');
  return header;
}

function dataBlocks(content) {
  const data = Buffer.from(content, 'utf8');
  const padded = Buffer.alloc(Math.ceil(data.length / 512) * 512, 0);
  data.copy(padded);
  return padded;
}

function createTarGz(entries) {
  const chunks = [];
  for (const entry of entries) {
    const data = entry.type === '5' ? Buffer.alloc(0) : Buffer.from(entry.content, 'utf8');
    chunks.push(tarHeader(entry.name, data.length, entry.type ?? '0'));
    if (data.length > 0) chunks.push(dataBlocks(entry.content));
  }
  chunks.push(Buffer.alloc(1024, 0));
  return zlib.gzipSync(Buffer.concat(chunks));
}

function expectedDigest(files) {
  const hash = crypto.createHash('sha256');
  for (const file of files) {
    const bytes = Buffer.from(file.content, 'utf8');
    const fileHash = crypto.createHash('sha256').update(bytes).digest('hex');
    hash.update(`${file.path}\0${bytes.length}\0${fileHash}\n`);
  }
  return hash.digest('hex');
}

test('tree digest strips a single top-level directory and decodes UTF-8 names', () => {
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'asher-tar-digest-'));
  try {
    const archive = path.join(dir, 'fixture.tar.gz');
    fs.writeFileSync(
      archive,
      createTarGz([
        { name: 'electron-test/', type: '5' },
        { name: 'electron-test/README.md', content: 'readme\n' },
        { name: 'electron-test/spec/preload-æø åü.js', content: 'console.log("ok");\n' }
      ])
    );
    const result = treeDigestFromTarGz(archive);
    assert.equal(result.count, 2);
    assert.equal(
      result.digest,
      expectedDigest([
        { path: 'README.md', content: 'readme\n' },
        { path: 'spec/preload-æø åü.js', content: 'console.log("ok");\n' }
      ])
    );
  } finally {
    fs.rmSync(dir, { recursive: true, force: true });
  }
});

test('tree digest keeps paths when the archive has multiple top-level entries', () => {
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'asher-tar-digest-'));
  try {
    const archive = path.join(dir, 'fixture.tar.gz');
    fs.writeFileSync(
      archive,
      createTarGz([
        { name: 'a.txt', content: 'a' },
        { name: 'dir/b.txt', content: 'b' }
      ])
    );
    const result = treeDigestFromTarGz(archive);
    assert.equal(result.count, 2);
    assert.equal(
      result.digest,
      expectedDigest([
        { path: 'a.txt', content: 'a' },
        { path: 'dir/b.txt', content: 'b' }
      ])
    );
  } finally {
    fs.rmSync(dir, { recursive: true, force: true });
  }
});
