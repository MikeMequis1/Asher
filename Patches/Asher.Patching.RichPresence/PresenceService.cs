using Asher.SDK.Session;
using System;

namespace Asher.Patching.RichPresence
{
    /// <summary>
    /// Polls the session hub, composes a normalized presence and sends only changed values.
    /// Runs on the module's background thread; never on the game's Update thread.
    /// </summary>
    public sealed class PresenceService : IDisposable
    {
        private readonly Func<SessionSnapshot?> _snapshotProvider;
        private readonly IPresenceTransport _transport;
        private readonly PresenceComposer _composer;
        private readonly Func<DateTimeOffset> _clock;
        private readonly TimeSpan _minimumInterval;
        private readonly Action<string>? _log;

        private string _language;
        private PresenceOptions _options;
        private bool _enabled;
        private string? _lastKey;
        private DateTimeOffset? _lastStart;
        private DateTimeOffset? _sessionStart;
        private DateTimeOffset _lastSentAt;
        private string? _lastSendError;
        private DateTimeOffset _lastSendErrorAt;

        public PresenceService(
            Func<SessionSnapshot?> snapshotProvider,
            IPresenceTransport transport,
            PresenceComposer composer,
            string? language,
            TimeSpan? minimumInterval = null,
            Action<string>? log = null,
            Func<DateTimeOffset>? clock = null,
            bool enabled = true,
            PresenceOptions? options = null)
        {
            _snapshotProvider = snapshotProvider;
            _transport = transport;
            _composer = composer;
            _language = language ?? "en-US";
            _options = options ?? PresenceOptions.Standard;
            _minimumInterval = minimumInterval ?? TimeSpan.FromSeconds(1);
            _log = log;
            _clock = clock ?? (() => DateTimeOffset.UtcNow);
            _enabled = enabled;
        }

        public bool Enabled
        {
            get => _enabled;
            set
            {
                _enabled = value;
                if (!value)
                    ResetConnection();
            }
        }

        public bool IsConnected => _transport.IsConnected;

        /// <summary>One update attempt. Returns true only when a new presence was sent.</summary>
        public bool Poll()
        {
            if (!_enabled)
                return false;

            SessionSnapshot? snapshot;
            try
            {
                snapshot = _snapshotProvider();
            }
            catch (Exception ex)
            {
                Log("snapshot read failed: " + ex.Message);
                return false;
            }

            var now = _clock();
            var sessionStart = ResolveSessionStart(snapshot, now);
            var activity = _composer.Compose(snapshot, _language, now, sessionStart, _options);
            if (activity == null)
                return false;

            if (_transport.IsConnected
                && string.Equals(activity.Key, _lastKey, StringComparison.Ordinal)
                && !StartChanged(activity))
            {
                return false;
            }

            if (_lastKey != null && now - _lastSentAt < _minimumInterval)
                return false;

            if (!_transport.IsConnected && !_transport.Connect())
                return false;

            var result = _transport.Send(activity);
            if (!result.Success)
            {
                if (result.Status == PresenceSendStatus.Rejected)
                {
                    LogSendError("send rejected: " + result.Error, now);
                }
                else
                {
                    LogSendError("send failed: " + result.Error, now);
                    _transport.Disconnect();
                }

                return false;
            }

            _lastKey = activity.Key;
            _lastStart = activity.StartTimestamp;
            _lastSentAt = now;
            _lastSendError = null;
            Log("sent: " + activity.Details + (string.IsNullOrEmpty(activity.State) ? string.Empty : " | " + activity.State));
            return true;
        }

        /// <summary>Applies a config change without dropping the frozen session start.</summary>
        public void UpdateConfig(bool enabled, string? language, PresenceOptions? options)
        {
            _language = string.IsNullOrWhiteSpace(language) ? "en-US" : language!;
            _options = options ?? PresenceOptions.Standard;
            if (_enabled != enabled)
                Enabled = enabled;
        }

        public void Stop()
        {
            _enabled = false;
            ResetConnection();
        }

        public void Dispose() => Stop();

        private void ResetConnection()
        {
            _lastKey = null;
            _lastStart = null;
            try
            {
                if (_transport.IsConnected)
                    _transport.Disconnect();
            }
            catch (Exception ex)
            {
                Log("disconnect failed: " + ex.Message);
            }
        }

        private void Log(string message) => _log?.Invoke("[RichPresence] " + message);

        private void LogSendError(string message, DateTimeOffset now)
        {
            if (string.Equals(message, _lastSendError, StringComparison.Ordinal)
                && now - _lastSendErrorAt < TimeSpan.FromSeconds(30))
            {
                return;
            }

            _lastSendError = message;
            _lastSendErrorAt = now;
            Log(message);
        }

        /// <summary>
        /// Uses SessionDuration to seed the first start, then freezes it for the process so the
        /// Discord timer survives the provider resetting the session at the main menu.
        /// </summary>
        private DateTimeOffset? ResolveSessionStart(SessionSnapshot? snapshot, DateTimeOffset now)
        {
            if (_sessionStart.HasValue)
                return _sessionStart.Value;

            if (snapshot == null || !snapshot.IsAvailable)
                return null;

            _sessionStart = snapshot.SessionDuration is { } duration && duration > TimeSpan.Zero
                ? now - duration
                : now;
            return _sessionStart.Value;
        }

        private bool StartChanged(PresenceActivity activity)
        {
            if (!activity.StartTimestamp.HasValue)
                return _lastStart.HasValue;

            if (!_lastStart.HasValue)
                return true;

            return Math.Abs((activity.StartTimestamp.Value - _lastStart.Value).TotalSeconds) >= 5;
        }
    }
}
