/**
 * Linux preflight rules, tested without faking process.platform or touching the host system.
 * Run: node --test scripts/environment-preflight-test.mjs
 *
 * Operational validation on a real Linux desktop is still pending; these tests cover the
 * decision logic that the shell depends on.
 */
import test from 'node:test';
import assert from 'node:assert/strict';
import {
  buildPreflightResult,
  evaluateLinuxRequirements
} from '../src/main/environment-preflight.js';

const requirements = [
  { id: 'nss', label: 'NSS', reason: 'Chromium', packages: ['libnss3'], sonames: ['libnss3.so'] },
  { id: 'asound', label: 'ALSA', reason: 'FNA audio', packages: ['libasound2', 'libasound2t64'], sonames: ['libasound.so.2'] },
  { id: 'x11', label: 'X11', reason: 'window', packages: ['libx11-6'], sonames: ['libX11.so.6'] }
];

const allPresent = () => true;
const onlyNss = (soname) => soname === 'libnss3.so';

test('nothing is reported when every library is present', () => {
  const missing = evaluateLinuxRequirements({ requirements, isPresent: allPresent });
  assert.deepEqual(missing, []);
  const result = buildPreflightResult('linux', missing, null);
  assert.equal(result.requiresComponents, false);
  assert.equal(result.canAutoInstall, false);
  assert.equal(result.packageManager, null);
});

test('missing libraries are reported with reasons and packages', () => {
  const missing = evaluateLinuxRequirements({ requirements, isPresent: onlyNss });
  assert.deepEqual(missing.map((entry) => entry.id), ['asound', 'x11']);
  assert.equal(missing[0].reason, 'FNA audio');
  assert.deepEqual(missing[0].packages, ['libasound2', 'libasound2t64']);
});

test('a forced id is reported even when the library exists', () => {
  const missing = evaluateLinuxRequirements({
    requirements,
    isPresent: allPresent,
    forced: new Set(['nss'])
  });
  assert.deepEqual(missing.map((entry) => entry.id), ['nss']);
});

test('package resolution narrows to the local index but never returns an empty list', () => {
  const narrowed = evaluateLinuxRequirements({
    requirements,
    isPresent: onlyNss,
    knownPackages: new Set(['libasound2', 'libx11-6'])
  });
  assert.deepEqual(narrowed[0].packages, ['libasound2']);

  const unknownIndex = evaluateLinuxRequirements({
    requirements,
    isPresent: onlyNss,
    knownPackages: new Set()
  });
  assert.deepEqual(unknownIndex[0].packages, ['libasound2', 'libasound2t64']);
});

test('automatic install requires an elevation path', () => {
  const missing = evaluateLinuxRequirements({ requirements, isPresent: onlyNss });
  const manual = buildPreflightResult('linux', missing, null);
  assert.equal(manual.requiresComponents, true);
  assert.equal(manual.canAutoInstall, false);
  assert.equal(manual.packageManager, 'apt');

  const automatic = buildPreflightResult('linux', missing, { command: 'sudo', args: ['-n'] });
  assert.equal(automatic.canAutoInstall, true);
});

test('non-Linux platforms report no component requirements', () => {
  const result = buildPreflightResult('win32', [], null);
  assert.equal(result.requiresComponents, false);
  assert.equal(result.missing.length, 0);
  assert.equal(result.platform, 'win32');
});
