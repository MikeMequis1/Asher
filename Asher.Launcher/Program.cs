using Asher.Runtime;
using Asher.Runtime.Bootstrap;
using Asher.Runtime.Core;
using Asher.Runtime.Staging;
using Asher.SDK.Logging;
using System.Reflection;
using System.Text;
using System.Windows.Forms;

namespace Asher.Launcher
{
    /// <summary>
    /// Ponto de entrada do Asher Launcher.
    /// Este executável substitui o DustAET.exe original e carrega o runtime + mods antes de iniciar o jogo.
    /// </summary>
    internal static class Program
    {
        private const string AsherFolderName = "Asher";
        private const string ModsFolderName = "Mods";
        private const string LogsFolderName = "AsherLogs";
        private const string OriginalGameExe = "DustAET.real.exe";

        static void Main(string[] args)
        {
            var baseDir = AppDomain.CurrentDomain.BaseDirectory;
            var asherDir = Path.Combine(baseDir, AsherFolderName);

            AppDomain.CurrentDomain.AssemblyResolve += (sender, resolveArgs) =>
                ResolveAsherAssembly(asherDir, resolveArgs);

            try
            {
                ValidateInstallation(baseDir);

                // Staging is an explicit opt-in (Asher/staging.cfg). When disabled this call
                // returns false before touching any path, so the normal flow is unchanged.
                StagingLaunchResult stagingResult;
                if (Asher.Runtime.Staging.StagingLauncher.TryRun(baseDir, args, new StagingGameEntryPoint(), out stagingResult))
                {
                    ReportStagingResult(stagingResult, args);
                    return;
                }

                // Caminhos da estrutura Asher/
                var modsPath = Path.Combine(asherDir, ModsFolderName);
                var logsPath = Path.Combine(asherDir, LogsFolderName);
                var gameExe = Path.Combine(baseDir, OriginalGameExe);

                // 1 - Inicializar Runtime
                AsherLog.Info($"Launcher started | game={baseDir}");

                var context = new RuntimeContext(
                    gamePath: baseDir,
                    modsPath: modsPath,
                    profileName: "default",
                    logPath: logsPath
                );

                RuntimeEntry.Init(context);

                // 2 - Carregar assembly do jogo original
                var gameAssembly = Assembly.LoadFrom(gameExe);

                // 3 - Carregar Mods
                AssemblyLoader.LoadAssembliesFrom(modsPath);

                // 4 - Executar PreInit de todos os módulos
                PreInitBootstrap.ExecutePreInitModules();

                // 5 - Aplicar patches (Harmony)
                GameTitleBootstrap.Apply(gameAssembly);
                PatchModuleLoader.Load();

                // 6 - Executar Dust.Program.Main
                var programType = gameAssembly.GetType("Dust.Program");
                if (programType == null)
                    throw new InvalidOperationException("Tipo 'Dust.Program' não encontrado no assembly do jogo.");

                var mainMethod = programType.GetMethod("Main",
                    BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic
                );
                if (mainMethod == null)
                    throw new InvalidOperationException("Método 'Dust.Program.Main' não encontrado.");

                // Identity for the Taskbar: the game runs in this process, so Windows would use the
                // launcher's icon and AppUserModelID. Apply the real game's identity before the
                // first game window exists.
                TaskbarIcon.Apply(gameExe);

                AsherLog.Info("Starting game");
                mainMethod.Invoke(null, new object[] { args });
            }
            catch (Exception ex)
            {
                HandleFatalError(ex);
            }
        }

        /// <summary>
        /// Reports a staging preparation result. The experimental flow never starts the game, so
        /// the message says that explicitly.
        /// </summary>
        private static void ReportStagingResult(StagingLaunchResult result, string[] args)
        {
            var prepared = result.Status == StagingLaunchStatus.Prepared
                           || result.Status == StagingLaunchStatus.Completed;
            var run = result.Run;
            var builder = new StringBuilder();
            builder.AppendLine("Asher Staging Runtime (experimental)");
            builder.AppendLine();
            builder.AppendLine("Resultado: " + result.Status);
            builder.AppendLine(result.Message);

            if (run != null && run.Layout != null)
            {
                builder.AppendLine();
                builder.AppendLine("Sessão: " + run.Layout.SessionId);
                builder.AppendLine("Working copy: " + run.Layout.GameCopyPath);
                builder.AppendLine("Saves de staging: " + run.Layout.SavesPath);
                builder.AppendLine("Manifesto: " + run.Layout.ManifestPath);
            }

            if (result.Status == StagingLaunchStatus.Prepared)
            {
                builder.AppendLine();
                builder.AppendLine("A execução do jogo NÃO está habilitada nesta versão experimental.");
            }

            var message = builder.ToString();
            try
            {
                Console.Error.WriteLine(message);
            }
            catch
            {
            }

            var noUi = !result.ShowUi
                       || Environment.GetEnvironmentVariable("ASHER_STAGING_NO_UI") == "1"
                       || Array.IndexOf(args ?? new string[0], "--staging-no-ui") >= 0;
            if (noUi || !Environment.UserInteractive)
            {
                return;
            }

            try
            {
                MessageBox.Show(
                    message,
                    "Asher Staging Runtime",
                    MessageBoxButtons.OK,
                    prepared ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
            }
            catch
            {
                // Last-resort path already wrote to stderr.
            }
        }

        /// <summary>
        /// Valida se a instalação do Asher está correta
        /// </summary>
        private static void ValidateInstallation(string baseDir)
        {
            var gameExe = Path.Combine(baseDir, OriginalGameExe);
            if (!File.Exists(gameExe))
            {
                throw new FileNotFoundException(
                    $"Executável original do jogo não encontrado: {OriginalGameExe}\n" +
                    "A instalação do Asher pode estar corrompida. Execute o instalador novamente."
                );
            }

            var asherDir = Path.Combine(baseDir, AsherFolderName);
            if (!Directory.Exists(asherDir))
            {
                throw new DirectoryNotFoundException(
                    $"Pasta Asher não encontrada: {asherDir}\n" +
                    "A instalação do Asher pode estar corrompida. Execute o instalador novamente."
                );
            }

            // Verifica arquivos essenciais do runtime
            var requiredFiles = new[]
            {
                Path.Combine(asherDir, "Asher.Runtime.dll"),
                Path.Combine(asherDir, "Asher.SDK.dll"),
                Path.Combine(asherDir, "0Harmony.dll")
            };

            foreach (var file in requiredFiles)
            {
                if (!File.Exists(file))
                {
                    throw new FileNotFoundException(
                        $"Arquivo essencial não encontrado: {Path.GetFileName(file)}\n" +
                        "A instalação do Asher pode estar corrompida. Execute o instalador novamente."
                    );
                }
            }
        }

        /// <summary>
        /// Resolve assemblies da pasta Asher/ quando o CLR não consegue encontrá-los
        /// </summary>
        private static Assembly ResolveAsherAssembly(string asherDir, ResolveEventArgs args)
        {
            try
            {
                // Extrai o nome simples do assembly (sem versão, cultura, etc)
                var assemblyName = new AssemblyName(args.Name).Name;

                // Procura na pasta Asher/
                var assemblyPath = Path.Combine(asherDir, assemblyName + ".dll");

                if (File.Exists(assemblyPath))
                {
                    return Assembly.LoadFrom(assemblyPath);
                }

                // Procura na pasta Mods/
                var modsPath = Path.Combine(asherDir, ModsFolderName);
                var modAssemblyPath = Path.Combine(modsPath, assemblyName + ".dll");

                if (File.Exists(modAssemblyPath))
                {
                    return Assembly.LoadFrom(modAssemblyPath);
                }
            }
            catch (Exception ex)
            {
                AsherLog.Warning($"Erro ao resolver assembly '{args.Name}': {ex.Message}");
            }

            return null;
        }

        /// <summary>
        /// Trata erros fatais que impedem a execução
        /// </summary>
        private static void HandleFatalError(Exception ex)
        {
            var baseDir = AppDomain.CurrentDomain.BaseDirectory;

            try
            {
                AsherLog.Error("ERRO FATAL no Asher Launcher:");
                AsherLog.Error($"Tipo: {ex.GetType().Name}");
                AsherLog.Error($"Mensagem: {ex.Message}");
                AsherLog.Error($"Stack Trace:\n{ex.StackTrace}");

                if (ex.InnerException != null)
                    AsherLog.Error($"Inner Exception: {ex.InnerException.Message}");
            }
            catch
            {
                // Logger may not be initialized yet.
            }

            var logPath = WriteEmergencyLog(baseDir, ex);
            var message = BuildFatalErrorMessage(baseDir, ex, logPath);

            try
            {
                MessageBox.Show(
                    message,
                    "Asher Launcher - Erro Fatal",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
            catch
            {
                // Last-resort fallback when UI is unavailable.
                try
                {
                    if (Environment.UserInteractive)
                    {
                        Console.Error.WriteLine(message);
                        Console.ReadKey();
                    }
                }
                catch
                {
                    // Ignore secondary failures.
                }
            }

            Environment.Exit(1);
        }

        private static string BuildFatalErrorMessage(string baseDir, Exception ex, string logPath)
        {
            var message = new StringBuilder();
            message.AppendLine("O Asher não pôde iniciar o jogo.");
            message.AppendLine();
            message.AppendLine($"{ex.GetType().Name}: {ex.Message}");

            if (ex.InnerException != null)
                message.AppendLine($"Detalhe: {ex.InnerException.Message}");

            if (!File.Exists(Path.Combine(baseDir, OriginalGameExe)))
            {
                message.AppendLine();
                message.AppendLine("Este executável deve rodar na pasta do jogo como DustAET.exe.");
                message.AppendLine("Não execute Asher.Launcher.exe diretamente da pasta Distribution.");
                message.AppendLine("Use o gerenciador Asher (Electron) ou inicie o jogo pelo Steam/GOG.");
            }

            if (!string.IsNullOrEmpty(logPath))
            {
                message.AppendLine();
                message.AppendLine($"Log salvo em: {logPath}");
            }
            else
            {
                message.AppendLine();
                message.AppendLine("Verifique os logs em Asher\\AsherLogs\\ se existirem.");
            }

            return message.ToString();
        }

        private static string WriteEmergencyLog(string baseDir, Exception ex)
        {
            try
            {
                var logDir = Path.Combine(baseDir, AsherFolderName, LogsFolderName);
                if (!Directory.Exists(logDir))
                    Directory.CreateDirectory(logDir);

                var logPath = Path.Combine(logDir, $"launcher_fatal_{DateTime.Now:yyyyMMdd_HHmmss}.log");
                var content = new StringBuilder();
                content.AppendLine($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] ERRO FATAL");
                content.AppendLine($"Diretório: {baseDir}");
                content.AppendLine(ex.ToString());
                File.WriteAllText(logPath, content.ToString());
                return logPath;
            }
            catch
            {
                return string.Empty;
            }
        }
    }
}