import test from 'node:test';
import assert from 'node:assert/strict';
import path from 'node:path';
import { isTrustedUpdateUrl, validateUpdateDownload } from '../src/main/update-policy.js';
import { resolveEmergencyTarget } from '../src/main/emergency-uninstall.js';
import {
  buildHiddenPowerShellWrapper,
  buildPathCleanupScript,
  buildReplaceAndRelaunchScript
} from '../src/main/post-quit-helper.js';
import {
  getDiagnosticLogPath,
  relocateDiagnosticLogger
} from '../src/main/diagnostic-logger.js';
import { __testOnly } from '../src/main/environment-preflight.js';
import fs from 'node:fs';
import os from 'node:os';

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
  const script = buildReplaceAndRelaunchScript('C:/new', 'C:/app', 'C:/app/Asher.exe', 'C:/temp/asher-update');
  const guard = script.indexOf('if ($LASTEXITCODE -ge 8)');
  assert.ok(guard >= 0);
  assert.ok(guard < script.indexOf('Remove-Item'));
  assert.ok(script.includes("Remove-Item -LiteralPath 'C:/temp/asher-update'"));
  assert.ok(script.indexOf("Remove-Item -LiteralPath 'C:/temp/asher-update'") < script.indexOf('Start-Process'));
});

test('post-quit path cleanup retries removal and escapes paths', () => {
  const script = buildPathCleanupScript(["C:/Users/Test/AppData/Roaming/asher-electron", "C:/tmp/it's-data"]);
  assert.ok(script.includes("Remove-Item -LiteralPath 'C:/Users/Test/AppData/Roaming/asher-electron' -Recurse -Force"));
  assert.ok(script.includes("'C:/tmp/it''s-data'"));
  assert.ok(script.includes('Start-Sleep -Milliseconds 300'));
  assert.ok(!script.includes('undefined'));
});

test('post-quit helper launches PowerShell hidden through wscript', () => {
  const wrapper = buildHiddenPowerShellWrapper('C:/Temp/asher-cleanup-1.ps1');
  assert.ok(wrapper.includes('CreateObject("WScript.Shell")'));
  assert.ok(wrapper.includes('-WindowStyle Hidden'));
  assert.ok(wrapper.includes('""C:/Temp/asher-cleanup-1.ps1""'));
  assert.ok(wrapper.includes(', 0, False'));
  assert.ok(!wrapper.includes('cmd.exe'));
  assert.ok(!wrapper.includes('start /b'));
});

test('diagnostic logger stops targeting a deleted game log directory', () => {
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'asher-diag-test-'));
  try {
    const pathBefore = getDiagnosticLogPath();
    const located = relocateDiagnosticLogger(dir);
    assert.ok(located && located.startsWith(path.resolve(dir)));
    assert.equal(relocateDiagnosticLogger(''), null);
    assert.equal(getDiagnosticLogPath(), null);
    // Restore the in-memory logger state for other tests in this process.
    relocateDiagnosticLogger(pathBefore ? path.dirname(pathBefore) : '');
  } finally {
    fs.rmSync(dir, { recursive: true, force: true });
  }
});
