using Asher.Core;
using Asher.Core.Models;
using Asher.Core.Platform;
using Asher.Services.Installations;
using Asher.Services.Interfaces;
using Asher.Services.Platform;

namespace Asher.Services.Implementations
{
    /// <summary>
    /// Platform-independent install/uninstall orchestration: validation, progress reporting,
    /// folder structure, payload discovery and verification. All OS-specific work is delegated
    /// to <see cref="IGameExecutableLayout"/> and <see cref="IRuntimeDeployment"/>, so no
    /// separate Linux installer is needed.
    /// </summary>
    public class GameInstallationService : IGameInstallationService
    {
        private static string OriginalExeName => AsherPaths.GameExecutableName;
        private static string BackupExeName => AsherPaths.RealGameExecutableName;

        private readonly IGameExecutableLayout _layout;
        private readonly IRuntimeDeployment _deployment;
        private readonly IPlatformInfo _platform;

        public GameInstallationService(
            IGameExecutableLayout layout,
            IRuntimeDeployment deployment,
            IPlatformInfo platform)
        {
            _layout = layout;
            _deployment = deployment;
            _platform = platform;
        }

        public async Task<InstallationResult> InstallAsync(
            GameFolderInfo gameInfo,
            IProgress<InstallationProgress> progress,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (gameInfo == null || !gameInfo.IsValid)
            {
                return new InstallationResult
                {
                    Success = false,
                    Message = "Informações do jogo inválidas"
                };
            }

            try
            {
                var gamePath = gameInfo.Path;
                var originalExePath = Path.Combine(gamePath, OriginalExeName);

                if (IsInstalled(gamePath) || _layout.IsInstalled(gamePath))
                {
                    var details = DescribeInstallMarkers(gamePath);
                    return new InstallationResult
                    {
                        Success = false,
                        Message = "O Asher já está instalado ou possui instalação parcial neste jogo. Desinstale-o antes de instalar novamente.",
                        Details = details
                    };
                }

                // Cancellation is honoured only before the executable swap: stopping after that
                // would leave the game without its launcher and make a retry unusable.
                cancellationToken.ThrowIfCancellationRequested();

                progress?.Report(new InstallationProgress
                {
                    Percentage = 10,
                    Code = "install.backup.creating",
                    Message = "Criando backup dos arquivos originais...",
                    Details = "Preparando backup de segurança"
                });
                cancellationToken.ThrowIfCancellationRequested();
                await Task.Run(() => AsherPaths.MigrateLegacyLayout(gamePath));

                await Task.Run(() => _layout.CreateBackup(gamePath, originalExePath));
                cancellationToken.ThrowIfCancellationRequested();

                progress?.Report(new InstallationProgress
                {
                    Percentage = 20,
                    Code = "install.backup.created",
                    Message = "Backup criado com sucesso",
                    Details = $"Backup salvo em {AsherPaths.BackupFolderName}/"
                });

                progress?.Report(new InstallationProgress
                {
                    Percentage = 25,
                    Code = "install.folders.creating",
                    Message = "Criando estrutura de pastas...",
                    Details = "Configurando diretórios do Asher"
                });

                cancellationToken.ThrowIfCancellationRequested();
                await Task.Run(() => CreateFolderStructure(gamePath));
                await Task.Run(() => WriteReadme(gamePath));

                cancellationToken.ThrowIfCancellationRequested();

                progress?.Report(new InstallationProgress
                {
                    Percentage = 30,
                    Code = "install.folders.created",
                    Message = "Estrutura de pastas criada",
                    Details = "Pastas Asher/, Mods/ e AsherLogs/ criadas"
                });

                await Task.Run(() => _layout.InstallRecoveryHelper(gamePath));

                progress?.Report(new InstallationProgress
                {
                    Percentage = 35,
                    Code = "install.runtime.copying",
                    Message = "Copiando arquivos do runtime...",
                    Details = "Instalando Asher.Runtime.dll, Asher.SDK.dll, 0Harmony.dll"
                });

                var installSourceFolder = await Task.Run(() => ResolveInstallSourceFolder(gamePath));
                cancellationToken.ThrowIfCancellationRequested();
                await Task.Run(() => _deployment.DeployRuntimeFiles(gamePath, installSourceFolder));
                cancellationToken.ThrowIfCancellationRequested();

                progress?.Report(new InstallationProgress
                {
                    Percentage = 50,
                    Code = "install.runtime.copied",
                    Message = "Runtime instalado",
                    Details = "Arquivos core do Asher copiados"
                });

                progress?.Report(new InstallationProgress
                {
                    Percentage = 55,
                    Code = "install.mods.copying",
                    Message = "Instalando mods padrão...",
                    Details = "Copiando DebugEnabler, IntroSkipper, GraphicsDeprofiler"
                });

                cancellationToken.ThrowIfCancellationRequested();
                var modsCopied = await Task.Run(
                    () => _deployment.DeployDefaultMods(gamePath, GetDefaultModsSourceCandidates(gamePath)));

                cancellationToken.ThrowIfCancellationRequested();

                progress?.Report(new InstallationProgress
                {
                    Percentage = 65,
                    Code = modsCopied > 0 ? "install.mods.copied" : "install.mods.none",
                    Params = modsCopied > 0
                        ? new Dictionary<string, string> { ["count"] = modsCopied.ToString() }
                        : new Dictionary<string, string>(),
                    Message = modsCopied > 0 ? "Mods padrão instalados" : "Nenhum mod padrão no payload",
                    Details = modsCopied > 0
                        ? $"{modsCopied} mod(s) copiado(s) para Asher/Mods/"
                        : "Payload sem DefaultMods — patches não carregarão até mods serem adicionados"
                });

                cancellationToken.ThrowIfCancellationRequested(); // point of no return follows
                if (_platform.UsesLauncherSwap)
                {
                    var launcherSource = Path.Combine(installSourceFolder, AsherPaths.LauncherExecutableName);
                    if (!File.Exists(launcherSource))
                        throw new FileNotFoundException($"Asher Launcher não encontrado: {launcherSource}", launcherSource);

                    progress?.Report(new InstallationProgress
                    {
                        Percentage = 70,
                        Code = "install.executables.configuring",
                    Message = "Configurando executáveis...",
                        Details = $"Renomeando {OriginalExeName} → {BackupExeName}"
                    });

                    await Task.Run(() => _layout.RenameOriginalExecutable(gamePath));
                    try
                    {
                        progress?.Report(new InstallationProgress
                        {
                            Percentage = 75,
                            Code = "install.executables.preserved",
                        Message = "Executável original preservado",
                            Details = $"{BackupExeName} criado"
                        });

                        progress?.Report(new InstallationProgress
                        {
                            Percentage = 80,
                            Code = "install.launcher.installing",
                        Message = "Instalando Asher Launcher...",
                            Details = $"Copiando {AsherPaths.LauncherExecutableName} → {OriginalExeName}"
                        });

                        await Task.Run(() => _layout.InstallLauncher(gamePath, launcherSource));
                    }
                    catch
                    {
                        await Task.Run(() => _layout.RestoreOriginalExecutable(gamePath));
                        throw;
                    }

                    progress?.Report(new InstallationProgress
                    {
                        Percentage = 90,
                        Code = "install.launcher.installed",
                    Message = "Launcher instalado",
                        Details = $"Novo {OriginalExeName} configurado"
                    });
                }
                else
                {
                    // Linux: no executable swap — DustAET stays native and Asher attaches via LD_PRELOAD.
                    progress?.Report(new InstallationProgress
                    {
                        Percentage = 90,
                        Code = "install.bootstrap.prepared",
                    Message = "Bootstrap do runtime preparado",
                        Details = $"{_platform.BootstrapLibraryName} configurado para {OriginalExeName}"
                    });
                }

                progress?.Report(new InstallationProgress
                {
                    Percentage = 95,
                    Code = "install.verifying",
                    Message = "Verificando instalação...",
                    Details = "Validando arquivos instalados"
                });

                await Task.Run(() => VerifyInstallation(gamePath));

                progress?.Report(new InstallationProgress
                {
                    Percentage = 100,
                    Code = "install.completed",
                    Message = "Instalação concluída!",
                    Details = "O Asher está pronto para uso"
                });

                return new InstallationResult
                {
                    Success = true,
                    Message = modsCopied > 0
                        ? "Instalação concluída com sucesso!"
                        : "Instalação concluída, mas nenhum mod padrão foi copiado. Reinstale após incluir DefaultMods no payload.",
                    GameFolderPath = gamePath
                };
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                return new InstallationResult
                {
                    Success = false,
                    Message = $"Erro durante a instalação: {ex.Message}",
                    Error = ex
                };
            }
        }

        public async Task<InstallationResult> UninstallAsync(
            string gameFolderPath,
            IProgress<InstallationProgress> progress,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                var installState = GetInstallState(gameFolderPath);

                if (!installState.CanUninstall)
                {
                    return new InstallationResult
                    {
                        Success = false,
                        Message = "O Asher não está instalado neste jogo"
                    };
                }

                if (_platform.UsesLauncherSwap && !_layout.HasRestorableBackup(gameFolderPath))
                {
                    return new InstallationResult
                    {
                        Success = false,
                        Message = "Nenhum backup restaurável foi encontrado em Asher/Asher.Backup"
                    };
                }

                cancellationToken.ThrowIfCancellationRequested(); // point of no return follows
                if (_platform.UsesLauncherSwap)
                {
                    progress?.Report(new InstallationProgress
                    {
                        Percentage = 10,
                        Code = "uninstall.launcher.removing",
                    Message = "Removendo Asher Launcher...",
                        Details = "Preparando restauração do executável original"
                    });

                    await Task.Run(() => _layout.RemoveLauncherFiles(gameFolderPath));

                    progress?.Report(new InstallationProgress
                    {
                        Percentage = 35,
                        Code = "uninstall.executable.restoring",
                    Message = "Restaurando executável original...",
                        Details = $"Restaurando {OriginalExeName} a partir do backup"
                    });

                    await Task.Run(() => _layout.RestoreOriginalExecutable(gameFolderPath));
                }
                else
                {
                    progress?.Report(new InstallationProgress
                    {
                        Percentage = 10,
                        Code = "uninstall.files.removing",
                    Message = "Removendo arquivos do Asher...",
                        Details = "O executável original do jogo não é modificado"
                    });

                    await Task.Run(() => _layout.RemoveLauncherFiles(gameFolderPath));
                }

                progress?.Report(new InstallationProgress
                {
                    Percentage = 65,
                    Code = "uninstall.runtime.removing",
                    Message = "Removendo arquivos do runtime...",
                    Details = "Limpando mods, logs e DLLs do Asher"
                });

                await Task.Run(() => _deployment.CleanRuntimeFiles(gameFolderPath));
                await Task.Run(() => _layout.RemoveRecoveryHelper(gameFolderPath));

                progress?.Report(new InstallationProgress
                {
                    Percentage = 90,
                    Code = "uninstall.verifying",
                    Message = "Verificando remoção...",
                    Details = "Confirmando que os marcadores de instalação foram removidos"
                });

                await Task.Run(() => EnsureInstallMarkersRemoved(gameFolderPath));

                var stillInstalled = IsInstalled(gameFolderPath);

                if (stillInstalled)
                {
                    return new InstallationResult
                    {
                        Success = false,
                        Message = "A desinstalação não removeu todos os marcadores. O Asher ainda parece instalado.",
                        Details = DescribeInstallMarkers(gameFolderPath)
                    };
                }

                progress?.Report(new InstallationProgress
                {
                    Percentage = 100,
                    Code = "uninstall.restored",
                    Message = "Restauração concluída",
                    Details = "O jogo foi restaurado ao estado original"
                });

                return new InstallationResult
                {
                    Success = true,
                    Message = "Asher removido e jogo restaurado com sucesso",
                    GameFolderPath = gameFolderPath
                };
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                return new InstallationResult
                {
                    Success = false,
                    Message = $"Erro durante a desinstalação: {ex.Message}",
                    Error = ex
                };
            }
        }

        public async Task<InstallationResult> UninstallCompletelyAsync(
            string gameFolderPath,
            IProgress<InstallationProgress> progress,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                if (string.IsNullOrWhiteSpace(gameFolderPath) || !Directory.Exists(gameFolderPath))
                {
                    return new InstallationResult
                    {
                        Success = true,
                        Message = "The game folder does not exist; nothing to remove.",
                        Details = "No game files were changed.",
                        GameFolderPath = gameFolderPath ?? string.Empty
                    };
                }

                var installState = GetInstallState(gameFolderPath);
                var markerPresent = _layout.IsInstalled(gameFolderPath);
                var partialResidue = installState.State == InstallationState.Partial
                                     && !markerPresent;
                if (installState.State != InstallationState.NotInstalled
                    && !installState.CanUninstall
                    && !partialResidue)
                {
                    return new InstallationResult
                    {
                        Success = false,
                        Message = "Asher cannot be safely removed from this game folder.",
                        Details = DescribeInstallMarkers(gameFolderPath),
                        GameFolderPath = gameFolderPath
                    };
                }

                cancellationToken.ThrowIfCancellationRequested();

                var shouldRestoreWindowsExecutable = _platform.UsesLauncherSwap
                    && (markerPresent
                        || (installState.State != InstallationState.NotInstalled
                            && _layout.HasRestorableBackup(gameFolderPath)));
                if (shouldRestoreWindowsExecutable)
                {
                    progress?.Report(new InstallationProgress
                    {
                        Percentage = 10,
                        Code = "uninstall.launcher.removing",
                        Message = "Removing the Asher launcher...",
                        Details = "Preparing to restore the original executable"
                    });

                    await Task.Run(() => _layout.RemoveLauncherFiles(gameFolderPath));

                    progress?.Report(new InstallationProgress
                    {
                        Percentage = 35,
                        Code = "uninstall.executable.restoring",
                        Message = "Restoring the original executable...",
                        Details = $"Restoring {OriginalExeName} from backup"
                    });

                    await Task.Run(() => _layout.RestoreOriginalExecutable(gameFolderPath));
                }
                else if (!_platform.UsesLauncherSwap)
                {
                    progress?.Report(new InstallationProgress
                    {
                        Percentage = 10,
                        Code = "uninstall.files.removing",
                        Message = "Removing Asher files...",
                        Details = "The original game executable is not modified"
                    });

                    await Task.Run(() => _layout.RemoveLauncherFiles(gameFolderPath));
                }
                // Windows residual folders (including a retry after a locked-file failure) leave
                // the game executable untouched because no launcher swap is present to revert.

                progress?.Report(new InstallationProgress
                {
                    Percentage = 65,
                    Code = "uninstall.runtime.removing",
                    Message = "Removing the Asher folder...",
                    Details = "Removing runtime, mods, patches, configuration, backups and logs"
                });

                var removal = await Task.Run(() => RemoveCompleteInstallationData(gameFolderPath));
                await Task.Run(() => EnsureInstallMarkersRemoved(gameFolderPath));

                var leftovers = FindCompleteUninstallLeftovers(gameFolderPath);
                if (!removal.Success || leftovers.Count > 0)
                {
                    var failures = removal.FailedPaths
                        .Concat(leftovers)
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .ToList();
                    var details = removal.DescribeRemoved()
                                  + Environment.NewLine
                                  + "Leftovers: " + string.Join("; ", failures);
                    return new InstallationResult
                    {
                        Success = false,
                        Message = "Complete uninstallation could not remove every Asher file.",
                        Details = details,
                        GameFolderPath = gameFolderPath,
                        Error = new IOException(details)
                    };
                }

                progress?.Report(new InstallationProgress
                {
                    Percentage = 100,
                    Code = "uninstall.restored",
                    Message = "Restore complete",
                    Details = "The game was restored and every Asher installation artifact was removed"
                });

                return new InstallationResult
                {
                    Success = true,
                    Message = "Asher and all installation data were removed successfully.",
                    Details = removal.DescribeRemoved(),
                    GameFolderPath = gameFolderPath
                };
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                return new InstallationResult
                {
                    Success = false,
                    Message = "Error during complete uninstallation: " + ex.Message,
                    Details = ex.Message,
                    GameFolderPath = gameFolderPath,
                    Error = ex
                };
            }
        }

        private static ApplicationDataCleanupReport RemoveCompleteInstallationData(string gameFolderPath)
        {
            var report = new ApplicationDataCleanupReport();
            var directories = new[]
            {
                AsherPaths.GetRuntimeFolderPath(gameFolderPath),
                Path.Combine(gameFolderPath, AsherPaths.ManagerFolderName),
                Path.Combine(gameFolderPath, AsherPaths.BackupFolderName),
                Path.Combine(gameFolderPath, AsherPaths.PatchesFolderName)
            };

            foreach (var directory in directories)
            {
                if (Directory.Exists(directory))
                    ApplicationDataCleanup.DeleteDirectoryForCleanup(directory, report);
            }

            foreach (var file in new[]
                     {
                         AsherPaths.GetEmergencyUninstallCmdPath(gameFolderPath),
                         AsherPaths.GetEmergencyUninstallPowerShellPath(gameFolderPath)
                     })
            {
                if (File.Exists(file))
                    ApplicationDataCleanup.DeleteFileForCleanup(file, report);
            }

            return report;
        }

        private List<string> FindCompleteUninstallLeftovers(string gameFolderPath)
        {
            var leftovers = new List<string>();
            var runtimeFolder = AsherPaths.GetRuntimeFolderPath(gameFolderPath);
            if (Directory.Exists(runtimeFolder))
                leftovers.Add(runtimeFolder);

            foreach (var legacy in new[]
                     {
                         Path.Combine(gameFolderPath, AsherPaths.ManagerFolderName),
                         Path.Combine(gameFolderPath, AsherPaths.BackupFolderName),
                         Path.Combine(gameFolderPath, AsherPaths.PatchesFolderName)
                     })
            {
                if (Directory.Exists(legacy))
                    leftovers.Add(legacy);
            }

            foreach (var helper in new[]
                     {
                         AsherPaths.GetEmergencyUninstallCmdPath(gameFolderPath),
                         AsherPaths.GetEmergencyUninstallPowerShellPath(gameFolderPath)
                     })
            {
                if (File.Exists(helper))
                    leftovers.Add(helper);
            }

            if (_layout.IsInstalled(gameFolderPath))
                leftovers.Add(Path.Combine(gameFolderPath, BackupExeName));
            if (_deployment.HasManagedRuntime(gameFolderPath))
                leftovers.Add("managed runtime files remain");

            return leftovers;
        }

        public bool HasRestorableBackup(string gameFolderPath) =>
            _layout.HasRestorableBackup(gameFolderPath);

        public bool IsInstalled(string gameFolderPath)
        {
            if (string.IsNullOrWhiteSpace(gameFolderPath))
                return false;

            return GetInstallState(gameFolderPath).State == InstallationState.Installed;
        }

        public string DescribeInstallState(string gameFolderPath) =>
            DescribeInstallMarkers(gameFolderPath);

        public InstallStateInfo GetInstallState(string gameFolderPath)
        {
            if (string.IsNullOrWhiteSpace(gameFolderPath) || !Directory.Exists(gameFolderPath))
            {
                return new InstallStateInfo
                {
                    State = InstallationState.NotInstalled,
                    CanUninstall = false,
                    CanRestore = false,
                    Marker = string.Empty
                };
            }

            var markerPresent = _layout.IsInstalled(gameFolderPath);
            var runtimePresent = _deployment.HasManagedRuntime(gameFolderPath);
            var runtimeInstalled = _deployment.IsRuntimeInstalled(gameFolderPath);
            var restorable = _layout.HasRestorableBackup(gameFolderPath);

            var state = markerPresent && runtimeInstalled
                ? InstallationState.Installed
                : markerPresent || runtimePresent
                    ? InstallationState.Partial
                    : InstallationState.NotInstalled;

            return new InstallStateInfo
            {
                State = state,
                CanUninstall = state != InstallationState.NotInstalled
                               && (!_platform.UsesLauncherSwap || restorable),
                CanRestore = _platform.UsesLauncherSwap && restorable,
                Marker = DescribeMarker(gameFolderPath, markerPresent, runtimePresent)
            };
        }

        private string DescribeMarker(string gameFolderPath, bool markerPresent, bool runtimePresent)
        {
            if (markerPresent)
                return _platform.UsesLauncherSwap
                    ? _platform.RealGameExecutableName
                    : _platform.BootstrapLibraryName;

            if (runtimePresent)
            {
                var asherFolder = AsherPaths.GetRuntimeFolderPath(gameFolderPath);
                foreach (var fileName in _deployment.RequiredRuntimeFiles)
                {
                    if (File.Exists(Path.Combine(asherFolder, fileName)))
                        return fileName;
                }
            }

            return string.Empty;
        }

        private string DescribeInstallMarkers(string gameFolderPath)
        {
            var markers = new List<string>();

            if (_platform.UsesLauncherSwap)
            {
                var realExePath = Path.Combine(gameFolderPath, BackupExeName);
                if (File.Exists(realExePath))
                    markers.Add(BackupExeName);
            }
            else if (!string.IsNullOrEmpty(_platform.BootstrapLibraryName))
            {
                if (File.Exists(AsherPaths.GetBootstrapLibraryPath(gameFolderPath, _platform)))
                    markers.Add(_platform.BootstrapLibraryName);
            }

            var asherFolder = Path.Combine(gameFolderPath, AsherPaths.RuntimeFolderName);
            if (Directory.Exists(asherFolder))
            {
                if (HasActiveRuntime(gameFolderPath))
                    markers.Add($"pasta {AsherPaths.RuntimeFolderName}/ (runtime ativo)");
                else
                    markers.Add($"pasta {AsherPaths.RuntimeFolderName}/ (resíduo — não bloqueia reinstalação)");
            }

            if (markers.Count == 0)
                return "Nenhum marcador de instalação ativo encontrado.";

            return $"Marcadores encontrados: {string.Join(", ", markers)}";
        }

        private bool HasActiveRuntime(string gameFolderPath) =>
            _deployment.HasActiveRuntime(gameFolderPath);

        #region Private Methods

        private static void CreateFolderStructure(string gamePath)
        {
            Directory.CreateDirectory(AsherPaths.GetRuntimeFolderPath(gamePath));
            Directory.CreateDirectory(AsherPaths.GetModsFolderPath(gamePath));
            Directory.CreateDirectory(AsherPaths.GetLogsFolderPath(gamePath));
        }

        private void WriteReadme(string gamePath)
        {
            var asherFolder = AsherPaths.GetRuntimeFolderPath(gamePath);
            var content = _platform.UsesLauncherSwap ? WindowsReadme : LinuxReadme;
            var readmePath = Path.Combine(asherFolder, "LEIA-ME.txt");
            File.WriteAllText(readmePath, content);
            RuntimeDeploymentBase.RecordInstalledFile(gamePath, readmePath);
        }

        private const string WindowsReadme = """
ASHER - MOD MANAGER PARA DUST: AN ELYSIAN TAIL
================================================

Arquivo gerado automaticamente na instalacao.

COMO DESINSTALAR
- Pelo gerenciador: Configuracoes > Remocao > Desinstalacao segura.
- Sem o gerenciador: execute Uninstall-Asher.cmd na pasta do jogo.

ESTRUTURA INSTALADA
DustAET.exe        Asher Launcher
DustAET.real.exe   executavel original (backup)
Asher.Backup/      backup do executavel original
Asher/             runtime, mods e logs

LOGS
Asher/AsherLogs/
""";

        private const string LinuxReadme = """
ASHER - MOD MANAGER PARA DUST: AN ELYSIAN TAIL
================================================

Arquivo gerado automaticamente na instalacao.

COMO DESINSTALAR
- Pelo gerenciador: Configuracoes > Remocao > Desinstalacao segura.
- O jogo (DustAET) nao e modificado; remover Asher/ restaura o estado original.

ESTRUTURA INSTALADA
DustAET            inalterado
Asher/
  libasher_bootstrap.so
  Asher.Runtime.dll / Asher.SDK.dll / 0Harmony.dll
  Mods/            mods ativos
  AsherLogs/       logs do runtime
  install.json     manifesto da instalacao

LOGS
Asher/AsherLogs/
""";

        private void VerifyInstallation(string gamePath)
        {
            _layout.VerifyInstalled(gamePath);

            var asherFolder = AsherPaths.GetRuntimeFolderPath(gamePath);
            if (!Directory.Exists(asherFolder))
                throw new InvalidOperationException("Pasta Asher não foi criada");

            foreach (var fileName in _deployment.RequiredRuntimeFiles)
            {
                var filePath = Path.Combine(asherFolder, fileName);
                if (!File.Exists(filePath))
                    throw new InvalidOperationException($"Arquivo do runtime não encontrado: {fileName}");
            }

            if (!_deployment.IsRuntimeInstalled(gamePath))
                throw new InvalidOperationException("O runtime do Asher não foi implantado completamente");
        }

        /// <summary>
        /// Removes leftover install markers so a subsequent install is not blocked.
        /// Keeps Asher.Backup for safety.
        /// </summary>
        private void EnsureInstallMarkersRemoved(string gameFolderPath)
        {
            _layout.RemoveInstalledMarker(gameFolderPath);
        }

        private string ResolveInstallSourceFolder(string gamePath)
        {
            foreach (var candidate in GetInstallSourceCandidates(gamePath))
            {
                if (HasRequiredRuntimeFiles(candidate))
                    return candidate;
            }

            throw new FileNotFoundException(
                "Arquivos de instalação do Asher não encontrados. " +
                "Reinstale a partir do Asher Host (Electron) ou verifique install-payload/ ao lado de Asher.Host.exe.");
        }

        private IEnumerable<string> GetInstallSourceCandidates(string gamePath) =>
            InstallPayloadLocator.GetRuntimeSourceCandidates(gamePath);

        private IEnumerable<string> GetDefaultModsSourceCandidates(string gamePath) =>
            InstallPayloadLocator.GetDefaultModsCandidates(gamePath, _deployment);

        private bool HasRequiredRuntimeFiles(string folder) =>
            _deployment.RequiredRuntimeFiles.All(fileName => File.Exists(Path.Combine(folder, fileName)));

        #endregion
    }
}
