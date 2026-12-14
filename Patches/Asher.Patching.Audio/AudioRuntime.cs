using Asher.SDK;
using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;

namespace Asher.Patching.Audio
{
    public enum AudioState { Uninitialized, Idle, Preparing, Playing, Stopping, Disposed, Faulted }

    /// <summary>
    /// Process-wide audio runtime. Intercepts only configured cues; everything else follows the
    /// original XACT path. It never loads a full track into memory.
    /// </summary>
    public sealed class AudioRuntime
    {
        public static readonly AudioRuntime Instance = new AudioRuntime();
        private const double VolumeTolerance = 0.002;

        private readonly object _sync = new object();
        private AudioConfig _config;
        private AudioLifecycleController _lifecycle;
        private AudioState _state = AudioState.Uninitialized;
        private bool _initialized;
        private bool _enabled;
        private bool _faulted;
        private string _activeCue;
        private double _lastVolume = 1.0;
        private double _lastAppliedVolume = -1;
        private double _lastLoggedVolume = -1;
        private long _lastVolumeLogTicks;
        private long _activeStartedTicks;
        private float _volumeOverride = 1.0f;
        private long _lastUnconfiguredLogTicks;
        private string _lastUnconfiguredCue;

        private Type _musicType;
        private Type _soundType;
        private MethodInfo _playMethod;
        private MethodInfo _fadeOutMethod;
        private MethodInfo _setMusicVolumeMethod;
        private FieldInfo _musicStringField;
        private FieldInfo _musicCueField;
        private FieldInfo _volumeOverrideField;

        public AudioState State { get { return _state; } }
        public string ActiveCue { get { return _activeCue; } }
        public MethodInfo PlayMethod { get { return _playMethod; } }
        public MethodInfo VolumeMethod { get { return _setMusicVolumeMethod; } }
        public AudioConfig Config { get { return _config; } }

        public void Initialize(string moduleDirectory)
        {
            lock (_sync)
            {
                if (_initialized) return;
                _initialized = true;
                string gameRoot = AsherEnvironment.GamePath.TrimEnd('\\', '/');
                AudioLog.Init(Path.Combine(gameRoot, "Asher", "AsherLogs", "audio.log"));
                AudioLog.Write("init", null, "start", "module=" + moduleDirectory);

                _musicType = FindType("Dust.Audio.Music");
                _soundType = FindType("Dust.Audio.Sound");
                CacheMembers();
                if (_musicType == null || _playMethod == null)
                {
                    _faulted = true;
                    _state = AudioState.Faulted;
                    AudioLog.Write("init", null, "failed", "Dust.Audio.Music.Play(string) not found");
                    return;
                }

                try
                {
                    _config = AudioConfig.Load(moduleDirectory);
                    _lifecycle = new AudioLifecycleController(_config);
                    _lifecycle.Initialize();
                    _enabled = true;
                    _state = AudioState.Idle;
                    AppDomain.CurrentDomain.ProcessExit += delegate { Shutdown("process_exit"); };
                    AudioLog.Write("init", null, "ready",
                        "replacements=" + string.Join(",", new System.Collections.Generic.List<string>(_lifecycle.Cues.Cues).ToArray()));
                }
                catch (Exception ex)
                {
                    _faulted = true;
                    _state = AudioState.Faulted;
                    AudioLog.Write("init", null, "failed", Describe(ex));
                }
            }
        }

        public bool ShouldSuppressOriginal(string requested, out string reason)
        {
            reason = "not_handled";
            lock (_sync)
            {
                if (!_initialized || _faulted || !_enabled || _lifecycle == null)
                {
                    reason = _faulted ? "runtime_faulted" : "runtime_inactive";
                    return false;
                }

                if (requested == null)
                {
                    if (_activeCue != null)
                    {
                        long now = Stopwatch.GetTimestamp();
                        bool recent = _activeStartedTicks != 0 &&
                            (now - _activeStartedTicks) < Stopwatch.Frequency / 4;
                        if (recent)
                        {
                            reason = "null_recent_skip";
                            AudioLog.Write("play", null, "original", reason + " active=" + _activeCue);
                            return false;
                        }
                        StopCustom("null");
                    }
                    reason = "null_stop";
                    AudioLog.Write("play", null, "original", reason);
                    return false;
                }

                if (requested == "silent")
                {
                    if (_activeCue != null) StopCustom("silent");
                    reason = "silent_stop";
                    AudioLog.Write("play", requested, "original", reason);
                    return false;
                }

                if (_activeCue == requested && _lifecycle.HasActive)
                {
                    reason = "already_active";
                    SetMusicString(requested);
                    AudioLog.Write("play", requested, "suppressed", reason);
                    return true;
                }

                string assetPath;
                double userGainDb;
                if (!_lifecycle.Cues.TryResolve(requested, out assetPath, out userGainDb))
                {
                    if (_activeCue != null) StopCustom("unmapped:" + requested);
                    reason = "not_configured";
                    long now = Stopwatch.GetTimestamp();
                    if (_lastUnconfiguredCue != requested || (now - _lastUnconfiguredLogTicks) > Stopwatch.Frequency / 2)
                    {
                        _lastUnconfiguredCue = requested;
                        _lastUnconfiguredLogTicks = now;
                        AudioLog.Write("play", requested, "original", reason);
                    }
                    return false;
                }

                _state = AudioState.Preparing;
                PlaybackInstance prepared = null;
                double userGain = GainMath.FromDb(userGainDb);
                try
                {
                    prepared = _lifecycle.Prepare(requested, assetPath, (float)(CueVolumeMap.GainFor(requested) * userGain));
                }
                catch (Exception ex)
                {
                    if (_activeCue != null) StopCustom("fail_open:" + requested);
                    _state = _activeCue != null ? AudioState.Playing : AudioState.Idle;
                    reason = "prepare_failed";
                    AudioLog.Write("prepare", requested, "original", Describe(ex));
                    return false;
                }

                try
                {
                    _lifecycle.Activate(prepared);
                }
                catch (Exception ex)
                {
                    if (_activeCue != null) StopCustom("fail_open:" + requested);
                    try { prepared.Dispose(); } catch { }
                    _state = _activeCue != null ? AudioState.Playing : AudioState.Idle;
                    reason = "activate_failed";
                    AudioLog.Write("activate", requested, "original", Describe(ex));
                    return false;
                }

                DisposeOriginalCue();
                SetMusicString(requested);
                CallFadeOut(0f);
                _activeCue = requested;
                _activeStartedTicks = Stopwatch.GetTimestamp();
                _state = AudioState.Playing;
                ApplyVolume(_lastVolume, "activation");
                reason = "custom_active";
                AudioLog.Write("play", requested, "suppressed",
                    reason + " asset=" + Path.GetFileName(assetPath) +
                    " cueGain=" + prepared.BaseVolume.ToString("F3", CultureInfo.InvariantCulture) +
                    " userGainDb=" + userGainDb.ToString("F1", CultureInfo.InvariantCulture) +
                    " userGain=" + userGain.ToString("F4", CultureInfo.InvariantCulture));
                return true;
            }
        }

        public bool HandleSetMusicVolume(float value)
        {
            lock (_sync)
            {
                _lastVolume = value;
                if (_faulted || _lifecycle == null || !_lifecycle.HasActive || _activeCue == null)
                    return false;
                double effective = EffectiveVolume(value);
                if (Math.Abs(effective - _lastAppliedVolume) <= VolumeTolerance)
                    return true;
                try
                {
                    _lifecycle.SetVolume((float)effective);
                    _lastAppliedVolume = effective;
                    long now = Stopwatch.GetTimestamp();
                    if (Math.Abs(effective - _lastLoggedVolume) > 0.05 ||
                        (now - _lastVolumeLogTicks) > Stopwatch.Frequency / 5)
                    {
                        _lastLoggedVolume = effective;
                        _lastVolumeLogTicks = now;
                        AudioLog.Write("volume", _activeCue, "applied",
                            "game=" + value.ToString("F3", CultureInfo.InvariantCulture) +
                            " override=" + _volumeOverride.ToString("F2", CultureInfo.InvariantCulture) +
                            " cueGain=" + (_lifecycle.Current != null
                                ? _lifecycle.Current.BaseVolume.ToString("F3", CultureInfo.InvariantCulture)
                                : "?"));
                    }
                    return true;
                }
                catch (Exception ex)
                {
                    AudioLog.Write("volume", _activeCue, "failed", Describe(ex));
                    try { StopCustom("volume_failure"); } catch { }
                    return false;
                }
            }
        }

        public void ReportHookFailure(string hook, Exception ex)
        {
            lock (_sync)
            {
                AudioLog.Write("hook_failure", null, "original", hook + ": " + Describe(ex));
                try { if (_activeCue != null) StopCustom("hook_failure:" + hook); } catch { }
            }
        }

        public void Shutdown(string reason)
        {
            lock (_sync)
            {
                if (_state == AudioState.Disposed) return;
                AudioLog.Write("shutdown", null, "begin", reason);
                if (_activeCue != null) StopCustom("shutdown:" + reason);
                if (_lifecycle != null)
                {
                    try { _lifecycle.Dispose(); } catch (Exception ex) { AudioLog.Write("shutdown", null, "dispose_failed", Describe(ex)); }
                    _lifecycle = null;
                }
                _state = AudioState.Disposed;
                AudioLog.Write("shutdown", null, "done", reason);
            }
        }

        private void StopCustom(string reason)
        {
            if (_activeCue == null) return;
            _state = AudioState.Stopping;
            string cue = _activeCue;
            PlaybackInstance instance = _lifecycle == null ? null : _lifecycle.Current;
            try { _lifecycle.Stop(); }
            catch (Exception ex) { AudioLog.Write("stop", cue, "error", Describe(ex)); }
            _activeCue = null;
            _activeStartedTicks = 0;
            _lastAppliedVolume = -1;
            _lastLoggedVolume = -1;
            _state = AudioState.Idle;
            if (instance != null)
            {
                AudioLog.Write("instance", cue, "stopped",
                    "producer=" + (instance.ProducerAlive ? "alive" : "stopped") +
                    " monitor=" + (instance.MonitorAlive ? "alive" : "stopped") +
                    " voiceDestroyed=" + instance.VoiceDestroyed +
                    " underruns=" + instance.Underruns);
            }
            AudioLog.Write("stop", cue, "custom_stopped", reason);
        }

        private void ApplyVolume(double gameVolume, string reason)
        {
            if (_lifecycle == null || !_lifecycle.HasActive) return;
            double effective = EffectiveVolume(gameVolume);
            try
            {
                _lifecycle.SetVolume((float)effective);
                _lastAppliedVolume = effective;
                _lastLoggedVolume = effective;
                AudioLog.Write("volume", _activeCue, "applied", reason);
            }
            catch (Exception ex)
            {
                AudioLog.Write("volume", _activeCue, "failed", Describe(ex));
                try { StopCustom("activation_volume_failure"); } catch { }
            }
        }

        private double EffectiveVolume(double gameVolume)
        {
            double value = gameVolume * _volumeOverride;
            if (value < 0) return 0;
            if (value > 1) return 1;
            return value;
        }

        private void CacheMembers()
        {
            if (_musicType != null)
            {
                _playMethod = _musicType.GetMethod("Play", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic,
                    null, new[] { typeof(string) }, null);
                _musicStringField = _musicType.GetField("musicString", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                _musicCueField = _musicType.GetField("musicCue", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            }
            if (_soundType != null)
            {
                _fadeOutMethod = _soundType.GetMethod("FadeMusicOut", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic,
                    null, new[] { typeof(float) }, null);
                _setMusicVolumeMethod = _soundType.GetMethod("SetMusicVolume", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic,
                    null, new[] { typeof(float) }, null);
                _volumeOverrideField = _soundType.GetField("volumeOverride", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                if (_volumeOverrideField != null)
                {
                    object value = _volumeOverrideField.GetValue(null);
                    if (value is float) _volumeOverride = (float)value;
                }
            }
        }

        private void DisposeOriginalCue()
        {
            if (_musicCueField == null) return;
            object cue = null;
            try { cue = _musicCueField.GetValue(null); } catch { }
            try { _musicCueField.SetValue(null, null); } catch { }
            if (cue == null) return;
            try
            {
                MethodInfo dispose = cue.GetType().GetMethod("Dispose", Type.EmptyTypes);
                if (dispose != null) dispose.Invoke(cue, null);
                AudioLog.Write("original_cue", null, "disposed", "takeover");
            }
            catch (Exception ex)
            {
                AudioLog.Write("original_cue", null, "dispose_failed", Describe(ex));
            }
        }

        private void SetMusicString(string name)
        {
            if (_musicStringField == null) return;
            try { _musicStringField.SetValue(null, name); } catch { }
        }

        private void CallFadeOut(float seconds)
        {
            if (_fadeOutMethod == null) return;
            try { _fadeOutMethod.Invoke(null, new object[] { seconds }); } catch { }
        }

        private static Type FindType(string fullName)
        {
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                try
                {
                    Type type = assembly.GetType(fullName, false);
                    if (type != null) return type;
                }
                catch { }
            }
            return null;
        }

        private static string Describe(Exception ex)
        {
            Exception inner = ex is TargetInvocationException && ex.InnerException != null ? ex.InnerException : ex;
            return inner.GetType().Name + ": " + inner.Message;
        }
    }
}
