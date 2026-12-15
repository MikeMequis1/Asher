using Asher.Core;
using Asher.Services.Interfaces;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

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
            {
                File.Copy(originalExePath, backupExePath, overwrite: false);
            }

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
            {
                configHash = Sha256(backupConfigPath);
            }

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
            {
                throw new FileNotFoundException(
                    "Nenhum backup restaurável encontrado em Asher.Backup ou DustAET.real.exe");
            }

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
            {
                // Legacy backups did not record config presence; the file currently in place was
                // written by the launcher, so remove it to avoid leaving launcher binding config.
                File.Delete(restoredConfigPath);
            }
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

            File.WriteAllText(ps1Path, BuildEmergencyUninstallPowerShell(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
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

        private static string BuildEmergencyUninstallPowerShell()
        {
            // Scripts live in <game>\ (next to DustAET.exe), not inside Asher\.
            return """
$ErrorActionPreference = 'Stop'
$gameDir = $PSScriptRoot
$asherDir = Join-Path $gameDir 'Asher'
$gameExe = Join-Path $gameDir 'DustAET.exe'
$realExe = Join-Path $gameDir 'DustAET.real.exe'
$backupExe = Join-Path $asherDir 'Asher.Backup\DustAET.exe'
$helperPs1 = Join-Path $gameDir 'Uninstall-Asher.ps1'
$helperCmd = Join-Path $gameDir 'Uninstall-Asher.cmd'

Write-Host 'Asher emergency uninstall'
Write-Host "Game folder: $gameDir"
$confirm = Read-Host 'Remove Asher and restore the original DustAET.exe? (Y/N)'
if ($confirm -notmatch '^[Yy]') { Write-Host 'Cancelled.'; exit 1 }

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

# Remove only runtime files installed by Asher (verified against the ownership manifest when
# present). User mods, patches, configs, assets, unknown files, backups and logs are preserved.
$manifestPath = Join-Path $asherDir 'install-files.json'
if (Test-Path -LiteralPath $manifestPath) {
  try {
    $manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
    foreach ($prop in $manifest.Files.PSObject.Properties) {
      $relative = ([string]$prop.Name).Replace('/', '\')
      $candidate = Join-Path $asherDir $relative
      if (Test-Path -LiteralPath $candidate -PathType Leaf) {
        $actual = (Get-FileHash -LiteralPath $candidate -Algorithm SHA256).Hash.ToLowerInvariant()
        if ($actual -eq ([string]$prop.Value).ToLowerInvariant()) {
          Remove-Item -LiteralPath $candidate -Force -ErrorAction SilentlyContinue
        }
      }
    }
  } catch {}
  Remove-Item -LiteralPath $manifestPath -Force -ErrorAction SilentlyContinue
} else {
  foreach ($name in @('Asher.Runtime.dll','Asher.Runtime.Staging.dll','Asher.SDK.dll','0Harmony.dll','THIRD-PARTY-NOTICES.md','LEIA-ME.txt','install.json')) {
    $candidate = Join-Path $asherDir $name
    if (Test-Path -LiteralPath $candidate -PathType Leaf) {
      Remove-Item -LiteralPath $candidate -Force -ErrorAction SilentlyContinue
    }
  }
}

if (Test-Path -LiteralPath $asherDir) {
  Get-ChildItem -LiteralPath $asherDir -Directory -Recurse -ErrorAction SilentlyContinue |
    Sort-Object FullName -Descending |
    ForEach-Object {
      if ($_.Name -notin @('Asher.Backup','AsherLogs') -and -not (Get-ChildItem -LiteralPath $_.FullName -Force -ErrorAction SilentlyContinue)) {
        Remove-Item -LiteralPath $_.FullName -Force -ErrorAction SilentlyContinue
      }
    }
}

# After this window closes, delete Uninstall-Asher.cmd / .ps1 (locked while we run).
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
  '  Start-Sleep -Milliseconds 400'
  '}'
  "Remove-Item -LiteralPath '$cleanupEsc' -Force -ErrorAction SilentlyContinue"
) | Set-Content -LiteralPath $cleanup -Encoding ASCII

Start-Process -FilePath powershell.exe -ArgumentList @(
  '-NoProfile','-ExecutionPolicy','Bypass','-WindowStyle','Hidden','-File', $cleanup
) -WindowStyle Hidden | Out-Null

Write-Host 'Asher runtime files removed and original DustAET.exe restored. User data, backups and logs were preserved.'
Write-Host 'This uninstall helper will delete itself after you close this window.'
Read-Host 'Press Enter to close'
exit 0
""";
        }
    }
}
