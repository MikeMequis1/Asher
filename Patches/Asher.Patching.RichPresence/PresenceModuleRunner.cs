using System;
using System.Threading;

namespace Asher.Patching.RichPresence
{
    /// <summary>
    /// Owns the background loop, the last known-good config and the service lifecycle.
    /// Kept free of Harmony/game types so it can be tested with fakes.
    /// </summary>
    internal sealed class PresenceModuleRunner : IDisposable
    {
        private readonly Func<PresenceConfig, PresenceService> _serviceFactory;
        private readonly Func<PresenceConfigLoadResult> _loadConfig;
        private readonly Action<string> _log;
        private readonly TimeSpan _pollInterval;
        private readonly TimeSpan _configInterval;
        private readonly Func<DateTime> _utcNow;
        private readonly object _sync = new object();

        private PresenceService? _service;
        private Thread? _thread;
        private volatile bool _stopping;
        private PresenceConfig _lastConfig = PresenceConfig.Default;
        private string? _lastConfigError;
        private DateTime _lastConfigErrorAt;

        public PresenceModuleRunner(
            Func<PresenceConfig, PresenceService> serviceFactory,
            Func<PresenceConfigLoadResult> loadConfig,
            Action<string> log,
            TimeSpan? pollInterval = null,
            TimeSpan? configInterval = null,
            Func<DateTime>? utcNow = null)
        {
            _serviceFactory = serviceFactory;
            _loadConfig = loadConfig;
            _log = log;
            _pollInterval = pollInterval ?? TimeSpan.FromSeconds(1);
            _configInterval = configInterval ?? TimeSpan.FromSeconds(5);
            _utcNow = utcNow ?? (() => DateTime.UtcNow);
        }

        public bool IsRunning
        {
            get { lock (_sync) return _thread != null; }
        }

        public PresenceService? Service
        {
            get { lock (_sync) return _service; }
        }

        internal PresenceConfig LastConfig => _lastConfig;

        public void Start()
        {
            lock (_sync)
            {
                if (_thread != null)
                    return;

                var loaded = _loadConfig();
                if (loaded.Success)
                    _lastConfig = loaded.Config;
                else
                    LogConfigError(loaded.Error);

                _service = _serviceFactory(_lastConfig);
                if (!_lastConfig.Enabled)
                    _log("[RichPresence] Disabled in settings; waiting for enable");

                _stopping = false;
                _thread = new Thread(Run)
                {
                    IsBackground = true,
                    Name = "AsherRichPresence"
                };
                _thread.Start();
            }
        }

        public void Stop()
        {
            lock (_sync)
            {
                if (_thread == null)
                    return;

                _stopping = true;
                _service?.Stop();
                _service = null;

                var thread = _thread;
                _thread = null;
                if (thread != null && thread != Thread.CurrentThread)
                {
                    try { thread.Join(1000); } catch { }
                }
            }
        }

        private void Run()
        {
            var lastConfigRead = DateTime.MinValue;

            while (!_stopping)
            {
                try
                {
                    var now = _utcNow();
                    if (!_stopping && now - lastConfigRead >= _configInterval)
                    {
                        lastConfigRead = now;
                        var loaded = _loadConfig();
                        if (loaded.Success)
                        {
                            _lastConfig = loaded.Config;
                            _service?.UpdateConfig(
                                loaded.Config.Enabled,
                                loaded.Config.Language,
                                loaded.Config.ToOptions());
                        }
                        else
                        {
                            LogConfigError(loaded.Error);
                        }
                    }

                    _service?.Poll();
                }
                catch (Exception ex)
                {
                    _log("[RichPresence] Poll failed: " + ex.Message);
                }

                Thread.Sleep(_pollInterval);
            }
        }

        private void LogConfigError(string? error)
        {
            var now = _utcNow();
            if (string.Equals(error, _lastConfigError, StringComparison.Ordinal)
                && now - _lastConfigErrorAt < TimeSpan.FromSeconds(30))
            {
                return;
            }

            _lastConfigError = error;
            _lastConfigErrorAt = now;
            _log("[RichPresence] config read failed; keeping last valid config: " + error);
        }

        public void Dispose() => Stop();
    }
}
