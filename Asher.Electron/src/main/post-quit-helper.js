import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { writeDiagnosticLog } from './diagnostic-logger.js';

/**
 * Escape a single-quoted PowerShell string literal.
 * @param {string} value
 */
function escapePsSingleQuoted(value) {
  return value.replace(/'/g, "''");
}

/**
 * Build a hidden WScript launcher for the generated PowerShell script.
 * shell.openPath on .cmd/ps1 opens a visible console or editor; .vbs runs wscript
 * without a window and keeps the helper outside Electron's Windows job object.
 * @param {string} scriptPath
 */
export function buildHiddenPowerShellWrapper(scriptPath) {
  const escapedPath = scriptPath.replace(/"/g, '""');
  return [
    'Set shell = CreateObject("WScript.Shell")',
    `shell.Run "powershell.exe -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File ""${escapedPath}""", 0, False`
  ].join('\r\n') + '\r\n';
}

/**
 * Run a hidden PowerShell script after this process exits.
 * @param {string} scriptBody PowerShell statements (after wait loop)
 * @param {{ label?: string }} [options]
 */
function spawnHiddenPostQuitPowerShell(scriptBody, options = {}) {
  const label = options.label ?? 'asher-post-quit';
  const scriptPath = path.join(os.tmpdir(), `${label}-${process.pid}-${Date.now()}.ps1`);
  const wrapperPath = scriptPath.replace(/\.ps1$/i, '.vbs');
  const pid = process.pid;

  const fullScript = [
    `$ErrorActionPreference = 'SilentlyContinue'`,
    `while (Get-Process -Id ${pid} -ErrorAction SilentlyContinue) { Start-Sleep -Milliseconds 400 }`,
    scriptBody,
    `for ($i = 0; $i -lt 10; $i++) {`,
    `  Remove-Item -LiteralPath '${escapePsSingleQuoted(wrapperPath)}' -Force -ErrorAction SilentlyContinue`,
    `  if (-not (Test-Path -LiteralPath '${escapePsSingleQuoted(wrapperPath)}')) { break }`,
    `  Start-Sleep -Milliseconds 200`,
    `}`,
    `Remove-Item -LiteralPath '${escapePsSingleQuoted(scriptPath)}' -Force -ErrorAction SilentlyContinue`
  ].join('\r\n');

  fs.writeFileSync(scriptPath, fullScript, 'utf8');
  // WSH reads UTF-16LE with BOM, preserving non-ASCII temp/user paths.
  const wrapper = buildHiddenPowerShellWrapper(scriptPath);
  fs.writeFileSync(
    wrapperPath,
    Buffer.concat([Buffer.from([0xff, 0xfe]), Buffer.from(wrapper, 'utf16le')])
  );

  void import('electron')
    .then(({ shell }) => shell.openPath(wrapperPath))
    .then((error) => {
      if (error) {
        writeDiagnosticLog('error', 'post-quit', 'failed to launch PowerShell helper', {
          scriptPath,
          wrapperPath,
          error
        });
      }
    })
    .catch((err) => {
      writeDiagnosticLog('error', 'post-quit', 'failed to schedule PowerShell helper', {
        scriptPath,
        wrapperPath,
        error: err instanceof Error ? err.message : String(err)
      });
    });

  writeDiagnosticLog('info', 'post-quit', 'scheduled hidden PowerShell helper', {
    scriptPath,
    wrapperPath,
    label
  });
  return scriptPath;
}

/**
 * After quit: replace dest with source folder contents, then relaunch (Distribution updates).
 * @param {string} sourceDir unpacked update payload
 * @param {string} destDir app install folder
 * @param {string} appExePath
 * @param {string | null} [temporaryRoot] update temp directory to remove after copy
 */
export function buildReplaceAndRelaunchScript(sourceDir, destDir, appExePath, temporaryRoot = null) {
  const src = escapePsSingleQuoted(sourceDir);
  const dest = escapePsSingleQuoted(destDir);
  const exe = escapePsSingleQuoted(appExePath);
  const cwd = escapePsSingleQuoted(path.dirname(appExePath));
  const lines = [
    `New-Item -ItemType Directory -Force -Path '${dest}' | Out-Null`,
    `robocopy '${src}' '${dest}' /E /R:2 /W:1 /NFL /NDL /NJH /NJS /nc /ns /np | Out-Null`,
    `if ($LASTEXITCODE -ge 8) { exit 1 }`,
    `Remove-Item -LiteralPath '${src}' -Recurse -Force -ErrorAction SilentlyContinue`,
    `Start-Process -FilePath '${exe}' -WorkingDirectory '${cwd}'`
  ];
  if (temporaryRoot) {
    lines.splice(
      lines.length - 1,
      0,
      `Remove-Item -LiteralPath '${escapePsSingleQuoted(temporaryRoot)}' -Recurse -Force -ErrorAction SilentlyContinue`
    );
  }
  return lines.join('\r\n');
}

export function scheduleReplaceAndRelaunch(sourceDir, destDir, appExePath, temporaryRoot = null) {
  spawnHiddenPostQuitPowerShell(
    buildReplaceAndRelaunchScript(sourceDir, destDir, appExePath, temporaryRoot),
    { label: 'asher-update-apply' }
  );
}

/**
 * Remove Asher-owned directories after this process exits (for example Electron userData).
 * Retries briefly so handles released during shutdown are gone before deletion.
 * @param {string[]} paths
 */
export function buildPathCleanupScript(paths) {
  const lines = [];
  for (const target of paths) {
    if (typeof target !== 'string' || target.trim().length === 0) continue;
    const escaped = escapePsSingleQuoted(target.trim());
    lines.push(
      `for ($i = 0; $i -lt 10; $i++) {`,
      `  if (-not (Test-Path -LiteralPath '${escaped}')) { break }`,
      `  Remove-Item -LiteralPath '${escaped}' -Recurse -Force -ErrorAction SilentlyContinue`,
      `  if (-not (Test-Path -LiteralPath '${escaped}')) { break }`,
      `  Start-Sleep -Milliseconds 300`,
      `}`
    );
  }
  return lines.join('\r\n');
}

export function schedulePathCleanup(paths, options = {}) {
  const script = buildPathCleanupScript(paths);
  if (!script) return null;
  return spawnHiddenPostQuitPowerShell(script, {
    label: options.label ?? 'asher-complete-cleanup'
  });
}
