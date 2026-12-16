import crypto from 'node:crypto';
import fs from 'node:fs';
import zlib from 'node:zlib';

function readTarString(buffer, start, length) {
  const slice = buffer.subarray(start, start + length);
  const end = slice.indexOf(0);
  return slice.subarray(0, end === -1 ? slice.length : end).toString('utf8');
}

function readTarNumber(header, offset, length) {
  const bytes = header.subarray(offset, offset + length);
  if (bytes[0] & 0x80) {
    let value = BigInt(bytes[0] & 0x7f);
    for (let i = 1; i < bytes.length; i += 1) value = (value << 8n) | BigInt(bytes[i]);
    return Number(value);
  }
  const text = bytes.toString('ascii').replace(/\0.*$/, '').trim();
  if (text.length === 0) return 0;
  const value = Number.parseInt(text, 8);
  if (!Number.isFinite(value)) throw new Error(`invalid tar number: ${JSON.stringify(text)}`);
  return value;
}

function parsePaxHeaders(content) {
  const headers = {};
  let offset = 0;
  while (offset < content.length) {
    const space = content.indexOf(0x20, offset);
    if (space === -1) throw new Error('invalid PAX header: missing length separator');
    const length = Number.parseInt(content.subarray(offset, space).toString('ascii'), 10);
    if (!Number.isInteger(length) || length <= 0 || offset + length > content.length) {
      throw new Error('invalid PAX header length');
    }
    const record = content.subarray(space + 1, offset + length);
    const equals = record.indexOf(0x3d);
    if (equals === -1) throw new Error('invalid PAX header: missing value separator');
    const key = record.subarray(0, equals).toString('utf8');
    let value = record.subarray(equals + 1);
    if (value.length > 0 && value[value.length - 1] === 0x0a) {
      value = value.subarray(0, value.length - 1);
    }
    headers[key] = value.toString('utf8');
    offset += length;
  }
  return headers;
}

function normalizeArchivePath(name) {
  let normalized = name.replace(/\\/g, '/').replace(/^\.\//, '');
  while (normalized.startsWith('/')) normalized = normalized.slice(1);
  while (normalized.endsWith('/')) normalized = normalized.slice(0, -1);
  return normalized;
}

function compareTreePaths(a, b) {
  const aParts = a.split('/');
  const bParts = b.split('/');
  const length = Math.min(aParts.length, bParts.length);
  for (let i = 0; i < length; i += 1) {
    if (aParts[i] !== bParts[i]) return aParts[i] < bParts[i] ? -1 : 1;
  }
  return aParts.length - bParts.length;
}

/**
 * Computes the same file-tree digest as treeDigest() without extracting the archive.
 * Paths are decoded as UTF-8 directly from tar headers, so results do not depend on
 * the host tar implementation or Windows code page.
 */
export function treeDigestFromTarGz(archivePath) {
  const tar = zlib.gunzipSync(fs.readFileSync(archivePath));
  const files = new Map();
  let offset = 0;
  let globalPax = {};
  let nextPax = null;
  let nextLongName = null;

  while (offset + 512 <= tar.length) {
    const header = tar.subarray(offset, offset + 512);
    if (header.every((byte) => byte === 0)) break;

    const rawName = readTarString(header, 0, 100);
    const size = readTarNumber(header, 124, 12);
    const type = String.fromCharCode(header[156]);
    const contentStart = offset + 512;
    const contentEnd = contentStart + size;
    if (contentEnd > tar.length) throw new Error('truncated tar archive entry');
    const content = tar.subarray(contentStart, contentEnd);
    const nextOffset = contentStart + Math.ceil(size / 512) * 512;

    if (type === 'x') {
      nextPax = parsePaxHeaders(content);
      offset = nextOffset;
      continue;
    }
    if (type === 'g') {
      globalPax = { ...globalPax, ...parsePaxHeaders(content) };
      offset = nextOffset;
      continue;
    }
    if (type === 'L') {
      nextLongName = readTarString(content, 0, content.length);
      offset = nextOffset;
      continue;
    }
    if (type === 'K') {
      offset = nextOffset;
      continue;
    }

    let entryName;
    if (nextPax?.path) entryName = nextPax.path;
    else if (globalPax.path) entryName = globalPax.path;
    else if (nextLongName) entryName = nextLongName;
    else {
      const prefix = readTarString(header, 345, 155);
      entryName = prefix ? `${prefix}/${rawName}` : rawName;
    }
    nextPax = null;
    nextLongName = null;

    const isFile = type === '0' || type === '\0' || type === '7';
    if (isFile) {
      let relative = normalizeArchivePath(entryName);
      if (relative) {
        files.set(relative, {
          size,
          sha256: crypto.createHash('sha256').update(content).digest('hex')
        });
      }
    }
    offset = nextOffset;
  }

  const paths = [...files.keys()];
  let stripPrefix = null;
  if (paths.length > 0) {
    const topLevel = paths[0].split('/')[0];
    if (paths.every((entry) => entry.startsWith(`${topLevel}/`))) {
      stripPrefix = `${topLevel}/`;
    }
  }

  const relativeFiles = paths.map((entry) => ({
    relative: stripPrefix ? entry.slice(stripPrefix.length) : entry,
    ...files.get(entry)
  }));
  relativeFiles.sort((a, b) => compareTreePaths(a.relative, b.relative));

  const hash = crypto.createHash('sha256');
  for (const file of relativeFiles) {
    hash.update(`${file.relative}\0${file.size}\0${file.sha256}\n`);
  }
  return { count: relativeFiles.length, digest: hash.digest('hex') };
}
