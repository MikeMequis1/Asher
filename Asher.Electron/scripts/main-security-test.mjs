import test from 'node:test';
import assert from 'node:assert/strict';
import path from 'node:path';
import { isTrustedUpdateUrl, validateUpdateDownload } from '../src/main/update-policy.js';
import { resolveEmergencyTarget } from '../src/main/emergency-uninstall.js';
import { buildReplaceAndRelaunchScript } from '../src/main/post-quit-helper.js';
import { __testOnly } from '../src/main/environment-preflight.js';

const APPROVED = 'https://github.com/MikeMequis/Asher/releases/download/v2.2.0/Asher-2.2.0-win-x64.zip';

test('update policy accepts only the approved GitHub release asset URL', () => {
  assert.equal(isTrustedUpdateUrl(APPROVED), true);
  assert.equal(isTrustedUpdateUrl('https://attacker.example/update.zip'), false);
  assert.equal(isTrustedUpdateUrl('https://github.com/other/repo/releases/download/v1/a.zip'), false);
  assert.equal(isTrustedUpdateUrl('https://github.com/MikeMequis/Asher/releases/download/v1/a.exe'), false);
  assert.equal(isTrustedUpdateUrl('http://github.com/MikeMequis/Asher/releases/download/v1/a.zip'), false);
});

test('download request must match the URL approved by checkForUpdates', () => {
  assert.equal(validateUpdateDownload(APPROVED, APPROVED).ok, true);
  assert.equal(validateUpdateDownload('https://attacker.example/update.zip', APPROVED).ok, false);
  assert.equal(validateUpdateDownload(APPROVED, null).ok, false);
});

test('preflight resolves requested components from the canonical allowlist only', () => {
  const valid = __testOnly.resolveRequestedComponents([{ id: 'nss', packages: ['evil-package'] }]);
  assert.equal(valid.ok, true);
  assert.deepEqual(valid.packages, ['libnss3']);

  assert.equal(__testOnly.resolveRequestedComponents([{ id: 'unknown' }]).ok, false);
  assert.equal(__testOnly.resolveRequestedComponents([{ packages: ['evil-package'] }]).ok, false);
  assert.equal(__testOnly.resolveRequestedComponents([{ id: 'nss', packages: ['-oDebug'] }]).ok, true);
});

test('buildAptInstall rejects option-like package names', () => {
  assert.throws(() => __testOnly.buildAptInstall([{ packages: ['-oDebug'] }]));
  assert.throws(() => __testOnly.buildAptInstall([{ packages: ['libnss3; rm -rf /'] }]));
});

test('emergency uninstall ignores renderer path and requires the active absolute folder', () => {
  const active = path.resolve('C:/Games/Dust');
  const result = resolveEmergencyTarget(active, 'C:/untrusted');
  assert.equal(result.ok, true);
  assert.equal(result.folder, active);
  assert.equal(result.cmdPath, path.join(active, 'Uninstall-Asher.cmd'));

  assert.equal(resolveEmergencyTarget('', active).ok, false);
  assert.equal(resolveEmergencyTarget('relative/folder', active).ok, false);
});

test('post-quit update script aborts before cleanup and relaunch when robocopy fails', () => {
  const script = buildReplaceAndRelaunchScript('C:/new', 'C:/app', 'C:/app/Asher.exe');
  const guard = script.indexOf('if ($LASTEXITCODE -ge 8)');
  assert.ok(guard >= 0);
  assert.ok(guard < script.indexOf('Remove-Item'));
  assert.ok(guard < script.indexOf('Start-Process'));
});
