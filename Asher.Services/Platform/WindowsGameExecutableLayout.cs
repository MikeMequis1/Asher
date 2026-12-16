using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Asher.Core;
using Asher.Core.Installations;
using Asher.Services.Interfaces;

namespace Asher.Services.Platform
{
    /// <summary>
    /// Windows launcher-swap layout: the game executable is replaced by Asher.Launcher.exe
    /// and the original is preserved as DustAET.real.exe. Moved verbatim from
    /// GameInstallationService so behavior is unchanged.
    /// </summary>
    public sealed class WindowsGameExecutableLayout : IGameExecutableLayout
    {
        private const string OriginalExeName = "DustAET.exe";
        private const string BackupExeName = "DustAET.real.exe";
        private const string LauncherExeName = "Asher.Launcher.exe";
        private const string BackupManifestFileName = "backup_manifest.json";

        public bool IsInstalled(string gameFolderPath)
        {
            if (string.IsNullOrWhiteSpace(gameFolderPath))
                return false;

            return File.Exists(Path.Combine(gameFolderPath, BackupExeName));
        }

        public bool HasRestorableBackup(string gameFolderPath)
        {
            if (string.IsNullOrWhiteSpace(gameFolderPath))
                return false;

            var backupCopyPath = Path.Combine(
                AsherPaths.GetBackupFolderPath(gameFolderPath),
                OriginalExeName);

            if (File.Exists(backupCopyPath))
                return true;

            return File.Exists(Path.Combine(gameFolderPath, BackupExeName));
        }

        public void CreateBackup(string gameFolderPath, string originalExePath)
        {
            var backupFolder = AsherPaths.GetBackupFolderPath(gameFolderPath);

            if (!Directory.Exists(backupFolder))
                Directory.CreateDirectory(backupFolder);

            var backupExePath = Path.Combine(backupFolder, OriginalExeName);
            var originalExeHash = Sha256(originalExePath);
            if (File.Exists(backupExePath))
            {
                var existingHash = Sha256(backupExePath);
                if (!string.Equals(existingHash, originalExeHash, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException(
                        "Existing DustAET.exe backup differs from the current executable; refusing to overwrite a valid backup.");
                }
            }
            else
                File.Copy(originalExePath, backupExePath, overwrite: false);

            var originalConfigPath = Path.Combine(gameFolderPath, OriginalExeName + ".config");
            var backupConfigPath = Path.Combine(backupFolder, OriginalExeName + ".config");
            string? configHash = null;
            if (File.Exists(originalConfigPath))
            {
                var originalConfigHash = Sha256(originalConfigPath);
                if (File.Exists(backupConfigPath))
                {
                    var existingConfigHash = Sha256(backupConfigPath);
                    if (!string.Equals(existingConfigHash, originalConfigHash, StringComparison.OrdinalIgnoreCase))
                    {
                        throw new InvalidOperationException(
                            "Existing DustAET.exe.config backup differs from the current config; refusing to overwrite a valid backup.");
                    }
                    configHash = originalConfigHash;
                }
                else
                {
                    File.Copy(originalConfigPath, backupConfigPath, overwrite: false);
                    configHash = originalConfigHash;
                }
            }
            else if (File.Exists(backupConfigPath))
                configHash = Sha256(backupConfigPath);

            var configPresent = File.Exists(backupConfigPath);
            var metadataPath = Path.Combine(backupFolder, "backup_info.txt");
            File.WriteAllText(metadataPath,
                $"Backup criado em: {DateTime.Now:yyyy-MM-dd HH:mm:ss}\n" +
                $"Versão do jogo: {FileVersionInfo.GetVersionInfo(originalExePath).FileVersion}\n" +
                $"Arquivo original: {OriginalExeName}\n" +
                $"Config original presente: {configPresent}");
            WriteBackupManifest(backupFolder, originalExeHash, configPresent, configHash);
        }

        private static void WriteBackupManifest(
            string backupFolder,
            string exeHash,
            bool configPresent,
            string? configHash)
        {
            var manifest = new BackupManifest
            {
                SchemaVersion = 1,
                ExeSha256 = exeHash,
                ConfigPresent = configPresent,
                ConfigSha256 = configHash
            };
            File.WriteAllText(
                Path.Combine(backupFolder, BackupManifestFileName),
                JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true }));
        }

        private static BackupManifest? TryReadBackupManifest(string backupFolder)
        {
            var path = Path.Combine(backupFolder, BackupManifestFileName);
            if (!File.Exists(path))
                return null;
            try
            {
                return JsonSerializer.Deserialize<BackupManifest>(File.ReadAllText(path));
            }
            catch
            {
                return null;
            }
        }

        private static string Sha256(string path)
        {
            using var stream = File.OpenRead(path);
            return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
        }

        private sealed class BackupManifest
        {
            public int SchemaVersion { get; set; }
            public string? ExeSha256 { get; set; }
            public bool ConfigPresent { get; set; }
            public string? ConfigSha256 { get; set; }
        }

        public void RenameOriginalExecutable(string gameFolderPath)
        {
            var originalExePath = Path.Combine(gameFolderPath, OriginalExeName);
            var backupExePath = Path.Combine(gameFolderPath, BackupExeName);

            if (File.Exists(backupExePath))
                File.Delete(backupExePath);

            File.Move(originalExePath, backupExePath);
        }

        public void InstallLauncher(string gameFolderPath, string launcherSourcePath)
        {
            var launcherDest = Path.Combine(gameFolderPath, OriginalExeName);

            if (!File.Exists(launcherSourcePath))
                throw new FileNotFoundException($"Asher Launcher não encontrado: {launcherSourcePath}");

            File.Copy(launcherSourcePath, launcherDest, overwrite: true);

            var launcherConfigSource = launcherSourcePath + ".config";
            if (File.Exists(launcherConfigSource))
                File.Copy(launcherConfigSource, launcherDest + ".config", overwrite: true);
        }

        public void RestoreOriginalExecutable(string gameFolderPath)
        {
            var restoredExePath = Path.Combine(gameFolderPath, OriginalExeName);
            var backupFolder = AsherPaths.GetBackupFolderPath(gameFolderPath);
            var backupCopyPath = Path.Combine(backupFolder, OriginalExeName);
            var renamedOriginalPath = Path.Combine(gameFolderPath, BackupExeName);
            var manifest = TryReadBackupManifest(backupFolder);

            if (File.Exists(backupCopyPath))
            {
                if (!string.IsNullOrWhiteSpace(manifest?.ExeSha256)
                    && !string.Equals(Sha256(backupCopyPath), manifest.ExeSha256, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException("Backup DustAET.exe hash does not match the recorded original hash.");
                }
                File.Copy(backupCopyPath, restoredExePath, overwrite: true);
            }
            else if (File.Exists(renamedOriginalPath))
            {
                if (File.Exists(restoredExePath))
                    File.Delete(restoredExePath);

                File.Move(renamedOriginalPath, restoredExePath);
            }
            else
                throw new FileNotFoundException(
                    "Nenhum backup restaurável encontrado em Asher.Backup ou DustAET.real.exe");

            if (File.Exists(renamedOriginalPath))
                File.Delete(renamedOriginalPath);

            var restoredConfigPath = restoredExePath + ".config";
            var backupConfigPath = Path.Combine(backupFolder, OriginalExeName + ".config");
            if (File.Exists(backupConfigPath))
            {
                if (!string.IsNullOrWhiteSpace(manifest?.ConfigSha256)
                    && !string.Equals(Sha256(backupConfigPath), manifest.ConfigSha256, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException("Backup DustAET.exe.config hash does not match the recorded original hash.");
                }
                File.Copy(backupConfigPath, restoredConfigPath, overwrite: true);
            }
            else if (manifest != null && !manifest.ConfigPresent)
            {
                if (File.Exists(restoredConfigPath))
                    File.Delete(restoredConfigPath);
            }
            else if (File.Exists(restoredConfigPath))
                // Legacy backups did not record config presence; the file currently in place was
                // written by the launcher, so remove it to avoid leaving launcher binding config.
                File.Delete(restoredConfigPath);
        }

        public void RemoveLauncherFiles(string gameFolderPath)
        {
            var launcherPath = Path.Combine(gameFolderPath, OriginalExeName);
            if (File.Exists(launcherPath))
                File.Delete(launcherPath);
            // DustAET.exe.config is restored or removed by RestoreOriginalExecutable after backup metadata is read.
        }

        public void RemoveInstalledMarker(string gameFolderPath)
        {
            TryForceDelete(Path.Combine(gameFolderPath, BackupExeName));
        }

        public void VerifyInstalled(string gameFolderPath)
        {
            var launcherPath = Path.Combine(gameFolderPath, OriginalExeName);
            if (!File.Exists(launcherPath))
                throw new InvalidOperationException("Launcher não foi instalado corretamente");

            var backupExePath = Path.Combine(gameFolderPath, BackupExeName);
            if (!File.Exists(backupExePath))
                throw new InvalidOperationException("Executável original não foi renomeado");
        }

        public void InstallRecoveryHelper(string gameFolderPath)
        {
            Directory.CreateDirectory(gameFolderPath);

            var ps1Path = AsherPaths.GetEmergencyUninstallPowerShellPath(gameFolderPath);
            var cmdPath = AsherPaths.GetEmergencyUninstallCmdPath(gameFolderPath);

            File.WriteAllText(ps1Path, BuildEmergencyUninstallPowerShell(gameFolderPath), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            File.WriteAllText(cmdPath, BuildEmergencyUninstallCmd(), Encoding.ASCII);

            // Remove helpers left inside Asher\ from older installs.
            var asherFolder = AsherPaths.GetRuntimeFolderPath(gameFolderPath);
            TryDeleteFile(Path.Combine(asherFolder, AsherPaths.EmergencyUninstallPowerShellName));
            TryDeleteFile(Path.Combine(asherFolder, AsherPaths.EmergencyUninstallScriptName));
        }

        public void RemoveRecoveryHelper(string gameFolderPath)
        {
            TryDeleteFile(AsherPaths.GetEmergencyUninstallCmdPath(gameFolderPath));
            TryDeleteFile(AsherPaths.GetEmergencyUninstallPowerShellPath(gameFolderPath));
        }

        private static void TryDeleteFile(string path)
        {
            try
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
            catch
            {
                // Best effort.
            }
        }

        private static void TryForceDelete(string path)
        {
            if (!File.Exists(path))
                return;

            try
            {
                var attributes = File.GetAttributes(path);
                if ((attributes & FileAttributes.ReadOnly) != 0)
                    File.SetAttributes(path, attributes & ~FileAttributes.ReadOnly);

                File.Delete(path);
            }
            catch
            {
                // Caller verifies markers via IsInstalled after cleanup.
            }
        }

        private static string BuildEmergencyUninstallCmd() =>
            "@echo off\r\n" +
            "setlocal\r\n" +
            "cd /d \"%~dp0\"\r\n" +
            "echo Asher emergency uninstall\r\n" +
            "echo This restores DustAET.exe, removes the Asher folder, then deletes this helper.\r\n" +
            "echo.\r\n" +
            "powershell.exe -NoProfile -ExecutionPolicy Bypass -File \"%~dp0" +
            AsherPaths.EmergencyUninstallPowerShellName +
            "\"\r\n" +
            "exit /b %ERRORLEVEL%\r\n";

        private static string BuildEmergencyUninstallPowerShell(string gameFolderPath)
        {
            var gameDir = InstallationCatalog.NormalizePath(Path.GetFullPath(gameFolderPath));
            var installationKey = InstallationCatalog.CreatePathId(gameDir);
            var embeddedHostSettingsDir = AsherPaths.GetAppBaseDirectory().Replace("'", "''");
            // Scripts live in <game>\ (next to DustAET.exe), not inside Asher\.
            return """
$ErrorActionPreference = 'Stop'
$gameDir = [IO.Path]::GetFullPath($PSScriptRoot).TrimEnd('\','/')
$expectedGameDir = '__GAME_DIR__'
$installationKey = '__INSTALLATION_KEY__'
$asherDir = Join-Path $gameDir 'Asher'
$gameExe = Join-Path $gameDir 'DustAET.exe'
$realExe = Join-Path $gameDir 'DustAET.real.exe'
$backupExe = Join-Path $asherDir 'Asher.Backup\DustAET.exe'
$helperPs1 = Join-Path $gameDir 'Uninstall-Asher.ps1'
$helperCmd = Join-Path $gameDir 'Uninstall-Asher.cmd'

if (-not [String]::Equals($gameDir.TrimEnd('\','/'), $expectedGameDir.TrimEnd('\','/'), [StringComparison]::OrdinalIgnoreCase)) {
  Write-Host "ERROR: this helper belongs to a different installation ($expectedGameDir). No files were removed."
  Read-Host 'Press Enter to close'
  exit 1
}

function Normalize-FullPath([string]$Path) {
  try {
    if ([string]::IsNullOrWhiteSpace($Path)) { return $null }
    if (-not [IO.Path]::IsPathRooted($Path)) { return $null }
    return [IO.Path]::GetFullPath($Path).TrimEnd('\','/')
  } catch { return $null }
}

function Test-BaseSafePath([string]$Full) {
  if ([string]::IsNullOrWhiteSpace($Full)) { return $false }
  $root = [IO.Path]::GetPathRoot($Full)
  if ([string]::IsNullOrWhiteSpace($root)) { return $false }
  $rootTrim = $root.TrimEnd('\','/')
  if ($Full.Length -le $rootTrim.Length) { return $false }
  $userProfile = [Environment]::GetFolderPath('UserProfile')
  foreach ($protected in @($userProfile, $env:APPDATA, $env:LOCALAPPDATA, $env:TEMP, $env:TMP)) {
    $pf = Normalize-FullPath $protected
    if ($pf -and [String]::Equals($Full, $pf, [StringComparison]::OrdinalIgnoreCase)) { return $false }
  }
  return $true
}

function Test-GameScopedPath([string]$Path) {
  $full = Normalize-FullPath $Path
  if (-not $full -or -not (Test-BaseSafePath $full)) { return $false }
  $prefix = $gameDir.TrimEnd('\','/') + [IO.Path]::DirectorySeparatorChar
  return $full.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)
}

function Test-ExternalSafePath([string]$Path) {
  $full = Normalize-FullPath $Path
  if (-not $full -or -not (Test-BaseSafePath $full)) { return $false }
  if ([String]::Equals($full, $gameDir, [StringComparison]::OrdinalIgnoreCase)) { return $false }
  if ($gameDir.StartsWith($full + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) { return $false }
  $configDir = Normalize-FullPath (Join-Path $env:APPDATA 'Asher')
  $localDataDir = Normalize-FullPath (Join-Path $env:LOCALAPPDATA 'Asher')
  if ($configDir -and [String]::Equals($full, $configDir, [StringComparison]::OrdinalIgnoreCase)) { return $false }
  if ($localDataDir -and [String]::Equals($full, $localDataDir, [StringComparison]::OrdinalIgnoreCase)) { return $false }
  return $true
}

function Test-GlobalSafePath([string]$Path) {
  $full = Normalize-FullPath $Path
  if (-not $full -or -not (Test-BaseSafePath $full)) { return $false }
  if ([String]::Equals($full, $gameDir, [StringComparison]::OrdinalIgnoreCase)) { return $false }
  if ($gameDir.StartsWith($full + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) { return $false }
  return $true
}

function Remove-WithRetry([string]$Path) {
  if (-not (Test-Path -LiteralPath $Path)) { return $true }
  for ($i = 0; $i -lt 15; $i++) {
    try {
      Get-ChildItem -LiteralPath $Path -Recurse -Force -ErrorAction SilentlyContinue | ForEach-Object {
        try {
          $item = Get-Item -LiteralPath $_.FullName -Force -ErrorAction SilentlyContinue
          if ($item -and ($item.Attributes -band [IO.FileAttributes]::ReadOnly)) {
            $item.Attributes = $item.Attributes -bxor [IO.FileAttributes]::ReadOnly
          }
        } catch {}
      }
    } catch {}
    Remove-Item -LiteralPath $Path -Recurse -Force -ErrorAction SilentlyContinue
    if (-not (Test-Path -LiteralPath $Path)) { return $true }
    Start-Sleep -Milliseconds 300
  }
  return (-not (Test-Path -LiteralPath $Path))
}

function Schedule-HelperCleanup {
  $waitPid = $PID
  $cmdEsc = $helperCmd.Replace("'", "''")
  $ps1Esc = $helperPs1.Replace("'", "''")
  $cleanup = Join-Path $env:TEMP ("asher-helper-self-delete-{0}.ps1" -f [guid]::NewGuid().ToString('N'))
  $cleanupEsc = $cleanup.Replace("'", "''")
  @(
    '$ErrorActionPreference = ''SilentlyContinue'''
    "while (Get-Process -Id $waitPid -ErrorAction SilentlyContinue) { Start-Sleep -Milliseconds 400 }"
    'Start-Sleep -Milliseconds 600'
    "for (`$i = 0; `$i -lt 15; `$i++) {"
    "  if (-not (Test-Path -LiteralPath '$cmdEsc') -and -not (Test-Path -LiteralPath '$ps1Esc')) { break }"
    "  Remove-Item -LiteralPath '$cmdEsc' -Force -ErrorAction SilentlyContinue"
    "  Remove-Item -LiteralPath '$ps1Esc' -Force -ErrorAction SilentlyContinue"
    "  if (-not (Test-Path -LiteralPath '$cmdEsc') -and -not (Test-Path -LiteralPath '$ps1Esc')) { break }"
    '  Start-Sleep -Milliseconds 400'
    '}'
    "Remove-Item -LiteralPath '$cleanupEsc' -Force -ErrorAction SilentlyContinue"
  ) | Set-Content -LiteralPath $cleanup -Encoding ASCII

  Start-Process -FilePath powershell.exe -ArgumentList @(
    '-NoProfile','-ExecutionPolicy','Bypass','-WindowStyle','Hidden','-File', $cleanup
  ) -WindowStyle Hidden | Out-Null
}

Write-Host 'Asher complete uninstall'
Write-Host "Game folder: $gameDir"
Write-Host "Installation key: $installationKey"

if (-not (Test-Path -LiteralPath $asherDir) -and -not (Test-Path -LiteralPath $realExe) -and -not (Test-Path -LiteralPath $backupExe)) {
  Write-Host 'ERROR: Asher does not appear to be installed here.'
  Read-Host 'Press Enter to close'
  exit 1
}

if (-not (Test-Path -LiteralPath $backupExe) -and -not (Test-Path -LiteralPath $realExe)) {
  Write-Host 'ERROR: No restorable backup found (Asher\Asher.Backup\DustAET.exe or DustAET.real.exe).'
  Read-Host 'Press Enter to close'
  exit 1
}

$hostSettingsDir = $env:ASHER_HOST_SETTINGS_DIR
if (-not $hostSettingsDir) { $hostSettingsDir = '__EMBEDDED_HOST_SETTINGS_DIR__' }
$settingsCandidates = @(
  (Join-Path $env:APPDATA 'Asher\settings.json'),
  (Join-Path $hostSettingsDir 'settings.json')
)

$catalogRecords = @()
$catalogCorrupt = $false
$catalogSeen = 0
foreach ($settingsPath in $settingsCandidates) {
  if (-not (Test-Path -LiteralPath $settingsPath)) { continue }
  $catalogSeen++
  try {
    $json = Get-Content -LiteralPath $settingsPath -Raw | ConvertFrom-Json
    $installations = @($json.Installations)
    $matched = $null
    foreach ($installation in $installations) {
      if ($null -eq $installation) { continue }
      $path = Normalize-FullPath ([string]$installation.Path)
      if ($path -and [String]::Equals($path, $gameDir, [StringComparison]::OrdinalIgnoreCase)) {
        $matched = $installation
      }
    }
    $other = $false
    foreach ($installation in $installations) {
      if ($null -eq $installation) { continue }
      $path = Normalize-FullPath ([string]$installation.Path)
      if (-not $path -or -not [String]::Equals($path, $gameDir, [StringComparison]::OrdinalIgnoreCase)) {
        $other = $true
      }
    }
    $legacyPath = Normalize-FullPath ([string]$json.GameFolderPath)
    if ($legacyPath -and -not [String]::Equals($legacyPath, $gameDir, [StringComparison]::OrdinalIgnoreCase)) {
      $other = $true
    }
    $ownProfiles = @()
    foreach ($profile in @($json.StagingProfiles)) {
      if ($null -eq $profile) { continue }
      $profileSource = Normalize-FullPath ([string]$profile.SourcePath)
      $profileInstallation = [string]$profile.SourceInstallationId
      $isOwn = $false
      if ($matched -and $profileInstallation -and [String]::Equals($profileInstallation, [string]$matched.Id, [StringComparison]::OrdinalIgnoreCase)) {
        $isOwn = $true
      }
      if ($profileSource -and [String]::Equals($profileSource, $gameDir, [StringComparison]::OrdinalIgnoreCase)) {
        $isOwn = $true
      }
      if ($isOwn) { $ownProfiles += $profile } else { $other = $true }
    }
    $catalogRecords += [pscustomobject]@{ Matched = $matched; Other = $other; OwnProfiles = $ownProfiles }
  } catch {
    $catalogCorrupt = $true
  }
}

$canProveSole = (-not $catalogCorrupt) -and ($catalogSeen -gt 0)
$ownStagingRoots = @()
$matchedInstallationId = ''
foreach ($record in $catalogRecords) {
  if ($null -eq $record.Matched) { $canProveSole = $false } else { $matchedInstallationId = [string]$record.Matched.Id }
  if ($record.Other) { $canProveSole = $false }
  foreach ($profile in @($record.OwnProfiles)) {
    if ($profile -and $profile.RootPath) { $ownStagingRoots += [string]$profile.RootPath }
  }
}
$ownStagingRoots = @($ownStagingRoots | Select-Object -Unique)

$confirm = Read-Host 'Remove Asher completely from this game? This is scoped to this installation; shared data is removed only when this is proven to be the only managed installation and cleanup succeeds. (Y/N)'
if ($confirm -notmatch '^[Yy]') { Write-Host 'Cancelled.'; exit 1 }

foreach ($name in @('Asher.Host')) {
  Get-Process -Name $name -ErrorAction SilentlyContinue | ForEach-Object {
    try {
      Write-Host "Stopping Asher process: $($_.ProcessName) (PID $($_.Id))"
      $_.Kill()
      $_.WaitForExit(5000) | Out-Null
    } catch {}
  }
}

# Game-side launcher processes are stopped only when they belong to this installation folder.
$gameProcesses = @(Get-CimInstance Win32_Process -ErrorAction SilentlyContinue | Where-Object {
  $procName = [string]$_.Name
  $exe = [string]$_.ExecutablePath
  $cmdLine = [string]$_.CommandLine
  ($procName -match '(?i)^(Asher\.Launcher|Asher)(\.exe)?$') -and
  (($exe -and $exe.StartsWith($gameDir + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) -or
   ($cmdLine -and $cmdLine.IndexOf($gameDir, [StringComparison]::OrdinalIgnoreCase) -ge 0))
})
foreach ($entry in $gameProcesses) {
  $proc = Get-Process -Id ([int]$entry.ProcessId) -ErrorAction SilentlyContinue
  if (-not $proc) { continue }
  try {
    Write-Host "Stopping Asher process: $($proc.ProcessName) (PID $($proc.Id))"
    $proc.Kill()
    $proc.WaitForExit(5000) | Out-Null
  } catch {}
}

# Dev builds run as electron.exe inside Asher.Electron; kill only this manager's tree.
$electronProcs = @(Get-CimInstance Win32_Process -Filter "Name = 'electron.exe'" -ErrorAction SilentlyContinue | Where-Object {
  $exe = [string]$_.ExecutablePath
  $cmdLine = [string]$_.CommandLine
  ($exe -match '(?i)\\Asher\.Electron\\') -or
  ($cmdLine -match '(?i)Asher\.Electron') -or
  ($cmdLine -match '(?i)asher-electron')
})
foreach ($entry in $electronProcs) {
  $proc = Get-Process -Id ([int]$entry.ProcessId) -ErrorAction SilentlyContinue
  if (-not $proc) { continue }
  try {
    Write-Host "Stopping Asher manager process: $($proc.ProcessName) (PID $($proc.Id))"
    $proc.Kill()
    $proc.WaitForExit(5000) | Out-Null
  } catch {}
}

if (Test-Path -LiteralPath $gameExe) { Remove-Item -LiteralPath $gameExe -Force }
$configPath = $gameExe + '.config'

if (Test-Path -LiteralPath $backupExe) {
  Copy-Item -LiteralPath $backupExe -Destination $gameExe -Force
} else {
  Move-Item -LiteralPath $realExe -Destination $gameExe -Force
}

if (Test-Path -LiteralPath $realExe) { Remove-Item -LiteralPath $realExe -Force }

$backupConfig = Join-Path $asherDir 'Asher.Backup\DustAET.exe.config'
if (Test-Path -LiteralPath $backupConfig) {
  Copy-Item -LiteralPath $backupConfig -Destination $configPath -Force
} elseif (Test-Path -LiteralPath $configPath) {
  Remove-Item -LiteralPath $configPath -Force
}

$removed = @()
$failed = @()
$targets = @(
  $asherDir,
  (Join-Path $gameDir 'Asher.App'),
  (Join-Path $gameDir 'Asher.Backup'),
  (Join-Path $gameDir 'patches')
)

foreach ($target in ($targets | Select-Object -Unique)) {
  if (-not (Test-Path -LiteralPath $target)) { continue }
  if (-not (Test-GameScopedPath $target)) { $failed += "$target (refused path outside installation)"; continue }
  if (Remove-WithRetry $target) { $removed += $target } else { $failed += $target }
}

foreach ($stagingRoot in $ownStagingRoots) {
  if (-not (Test-Path -LiteralPath $stagingRoot)) { continue }
  $fullStagingRoot = Normalize-FullPath $stagingRoot
  if (-not $fullStagingRoot -or -not (Test-ExternalSafePath $fullStagingRoot)) {
    $failed += "$stagingRoot (refused unsafe staging path)"
    continue
  }
  if (Remove-WithRetry $fullStagingRoot) {
    $removed += $fullStagingRoot
    $parent = Split-Path -Parent $fullStagingRoot
    if ($parent -and $matchedInstallationId -and [String]::Equals((Split-Path -Leaf $parent), $matchedInstallationId, [StringComparison]::OrdinalIgnoreCase)) {
      if ((Test-Path -LiteralPath $parent) -and (Test-ExternalSafePath $parent) -and -not (Get-ChildItem -LiteralPath $parent -Force -ErrorAction SilentlyContinue | Select-Object -First 1)) {
        try { Remove-Item -LiteralPath $parent -Force -ErrorAction SilentlyContinue } catch {}
      }
    }
  } else {
    $failed += $fullStagingRoot
  }
}

$sharedRemoved = $false
$sharedPreserved = $false
if ($failed.Count -eq 0 -and $canProveSole) {
  $globalTargets = @(
    (Join-Path $env:LOCALAPPDATA 'Asher'),
    (Join-Path $env:APPDATA 'asher-electron'),
    (Join-Path $env:APPDATA 'Asher')
  )
  if ($env:ASHER_ELECTRON_USER_DATA_DIR) { $globalTargets += $env:ASHER_ELECTRON_USER_DATA_DIR }
  foreach ($target in ($globalTargets | Select-Object -Unique)) {
    if (-not (Test-Path -LiteralPath $target)) { continue }
    if (-not (Test-GlobalSafePath $target)) { $failed += "$target (refused unsafe shared path)"; continue }
    if (Remove-WithRetry $target) { $removed += $target; $sharedRemoved = $true } else { $failed += $target }
  }
  if ($failed.Count -eq 0 -and $hostSettingsDir -and (Test-Path -LiteralPath $hostSettingsDir)) {
    Get-ChildItem -LiteralPath $hostSettingsDir -Filter 'settings.json*' -File -ErrorAction SilentlyContinue | ForEach-Object {
      if (Remove-WithRetry $_.FullName) { $removed += $_.FullName; $sharedRemoved = $true } else { $failed += $_.FullName }
    }
  }
} else {
  if ($canProveSole) {
    Write-Host 'Shared Asher data was preserved because installation cleanup did not complete.'
  } else {
    Write-Host 'Shared Asher settings, catalog and staging data were preserved (other installations exist or the catalog could not be verified).'
  }
  $sharedPreserved = $true
}

if (Test-Path -LiteralPath $asherDir) { $failed += $asherDir }
if (-not (Test-Path -LiteralPath $gameExe)) { $failed += "missing restored executable: $gameExe" }

Schedule-HelperCleanup

if ($failed.Count -gt 0) {
  Write-Host 'ERROR: complete uninstall left files behind:'
  $failed | ForEach-Object { Write-Host "  $_" }
  Write-Host 'Close the game or any other program using these files, then run Uninstall-Asher.cmd again.'
  Read-Host 'Press Enter to close'
  exit 1
}

Write-Host 'Removed:'
$removed | ForEach-Object { Write-Host "  $_" }
if ($sharedPreserved -and -not $sharedRemoved) {
  Write-Host 'Asher was removed from this game. Shared data was preserved. Game saves were preserved.'
} else {
  Write-Host 'Asher and its persistent data were removed. Game saves were preserved.'
}
Write-Host 'This uninstall helper will delete itself after you close this window.'
Read-Host 'Press Enter to close'
exit 0
"""
                .Replace("__GAME_DIR__", gameDir.Replace("'", "''"))
                .Replace("__INSTALLATION_KEY__", installationKey)
                .Replace("__EMBEDDED_HOST_SETTINGS_DIR__", embeddedHostSettingsDir);
        }
    }
}
