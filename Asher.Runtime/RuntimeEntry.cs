using Asher.Runtime.Bootstrap;
using Asher.Runtime.Core;
using Asher.Runtime.Logging;
using Asher.SDK;
using Asher.SDK.Logging;
using System;

namespace Asher.Runtime
{
    public static class RuntimeEntry
    {
        private static RuntimeController? _controller;
        private static readonly object _lockObj = new();
        private static bool _isInitialized = false;

        public static bool IsInitialized => _isInitialized;

        public static void Init(RuntimeContext context)
        {
            if (context == null)
                throw new ArgumentNullException(nameof(context));

            AsherEnvironment.GamePath = context.GamePath;
            AsherLog.Logger = new RuntimeLoggerAdapter();
            RuntimeLogger.Info("Asher SDK Logger conectado ao Runtime.");

            lock (_lockObj)
            {
                if (_controller != null)
                {
                    RuntimeLogger.Warning("Runtime already initialized, ignoring duplicate Init call");
                    return;
                }

                try
                {
                    _controller = new RuntimeController();
                    _controller.Init(context);
                    _isInitialized = true;
                }
                catch (Exception ex)
                {
                    RuntimeLogger.Fatal(ex);
                    _controller = null;
                    _isInitialized = false;
                    throw;
                }
            }
        }

        public static void Shutdown()
        {
            lock (_lockObj)
            {
                if (_controller != null)
                {
                    RuntimeLogger.Info("Shutting down runtime");
                    _controller.Shutdown();
                    _controller = null;
                    _isInitialized = false;
                    PatchModuleLoader.ResetForShutdown();
                    LifecycleModuleLoader.ResetForShutdown();
                    HarmonyLifecycleBootstrap.ResetForShutdown();
                    RuntimeLogger.Shutdown();
                }
            }
        }
    }
}