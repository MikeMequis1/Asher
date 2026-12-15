/**
 * Negative/guard tests for the Linux managed build compiler and FNA reference resolution.
 * Run on Linux (WSL/CI): node --test scripts/linux-build-guards-test.mjs
 */
import assert from 'node:assert/strict';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import test from 'node:test';
import { spawnSync } from 'node:child_process';
import { repoRoot } from './licensing-lib.mjs';

const isLinux = process.platform === 'linux';
const buildManaged = path.join(repoRoot, 'Asher.Linux', 'build-managed.sh');

function runBuildManaged(envOverride, setup) {
  const out = fs.mkdtempSync(path.join(os.tmpdir(), 'asher-linux-guard-'));
  if (setup) setup(out);
  const env = { ...process.env, ASHER_LINUX_OUT: out, ...envOverride };
  const result = spawnSync('/bin/bash', [buildManaged], {
    cwd: repoRoot,
    encoding: 'utf8',
    env
  });
  fs.rmSync(out, { recursive: true, force: true });
  return { result, output: `${result.stdout ?? ''}\n${result.stderr ?? ''}` };
}

test('missing explicit FNA_DLL fails clearly', { skip: !isLinux }, () => {
  const { result, output } = runBuildManaged({
    FNA_DLL: path.join(os.tmpdir(), 'definitely-missing-FNA.dll')
  });
  assert.notEqual(result.status, 0);
  assert.match(output, /FNA_DLL is set .* missing or unreadable/);
});

test('invalid FNA source archive checksum fails without compiling it', { skip: !isLinux }, () => {
  const { result, output } = runBuildManaged(
    { FNA_DLL: '' },
    (out) => {
      const reference = path.join(out, 'reference');
      fs.mkdirSync(reference, { recursive: true });
      fs.writeFileSync(path.join(reference, 'FNA-2012.zip'), 'not the official archive');
    }
  );
  assert.notEqual(result.status, 0);
  assert.match(output, /SHA-256 mismatch/);
});

test('missing dotnet SDK / compiler fails clearly', { skip: !isLinux }, () => {
  const binDir = fs.mkdtempSync(path.join(os.tmpdir(), 'asher-no-dotnet-'));
  try {
    for (const tool of ['dirname', 'sed', 'grep']) {
      const source = fs.existsSync(`/usr/bin/${tool}`) ? `/usr/bin/${tool}` : `/bin/${tool}`;
      fs.symlinkSync(source, path.join(binDir, tool));
    }
    const { result, output } = runBuildManaged({ CSC: '', PATH: binDir });
    assert.notEqual(result.status, 0);
    assert.match(output, /dotnet not found on PATH/);
  } finally {
    fs.rmSync(binDir, { recursive: true, force: true });
  }
});

test('missing Roslyn reference assemblies fail clearly', { skip: !isLinux }, () => {
  const emptyRefs = fs.mkdtempSync(path.join(os.tmpdir(), 'asher-empty-refs-'));
  try {
    const { result, output } = runBuildManaged({
      CSC: '',
      MONO_REFERENCE_DIR: emptyRefs
    });
    assert.notEqual(result.status, 0);
    assert.match(output, /missing \.NET Framework 4\.7\.2 reference assembly/);
  } finally {
    fs.rmSync(emptyRefs, { recursive: true, force: true });
  }
});
