using System;
using System.Collections.Generic;

namespace Asher.ContentPatcher.EffectPoc
{
    public interface IEffectHandle : IDisposable
    {
        object Value { get; }
        IEffectMetadata Metadata { get; }
    }

    public interface IEffectFactory
    {
        IEffectHandle Create(byte[] bytes);
    }

    public enum EffectServeStatus
    {
        ServedNew,
        ServedCached,
        Invalid,
        Failed
    }

    public sealed class EffectServeResult
    {
        private EffectServeResult(EffectServeStatus status, string? error)
        {
            Status = status;
            Error = error;
        }

        public EffectServeStatus Status { get; }
        public string? Error { get; }
        public bool Served => Status == EffectServeStatus.ServedNew
                              || Status == EffectServeStatus.ServedCached;

        public static EffectServeResult ServedNew() => new EffectServeResult(EffectServeStatus.ServedNew, null);
        public static EffectServeResult ServedCached() => new EffectServeResult(EffectServeStatus.ServedCached, null);
        public static EffectServeResult Invalid(string? error) => new EffectServeResult(EffectServeStatus.Invalid, error);
        public static EffectServeResult Failed(string? error) => new EffectServeResult(EffectServeStatus.Failed, error);
    }

    /// <summary>
    /// Per-manager Effect cache and ownership. A cache hit returns the same reference; a failed or
    /// invalid replacement is never cached, so the caller can fall back to the original content.
    /// </summary>
    public sealed class EffectReplacementSession : IDisposable
    {
        private readonly Dictionary<string, IEffectHandle> _cache =
            new Dictionary<string, IEffectHandle>(StringComparer.OrdinalIgnoreCase);
        private readonly object _sync = new object();

        public int Count
        {
            get { lock (_sync) return _cache.Count; }
        }

        public EffectServeResult TryServe(
            EffectReplacementPlan? plan,
            Func<byte[]>? readBytes,
            IEffectFactory? factory,
            out object? value)
        {
            value = null;

            if (plan == null || !plan.Enabled)
                return EffectServeResult.Failed("replacement is disabled");

            if (plan.Type != ReplacementType.Effect)
                return EffectServeResult.Failed("not an Effect replacement");

            if (plan.Contract == null)
                return EffectServeResult.Failed("effect contract is missing");

            if (readBytes == null || factory == null)
                return EffectServeResult.Failed("loader or factory is missing");

            lock (_sync)
            {
                if (_cache.TryGetValue(plan.Target, out var cached))
                {
                    value = cached.Value;
                    return EffectServeResult.ServedCached();
                }

                byte[] bytes;
                try
                {
                    bytes = readBytes();
                }
                catch (Exception ex)
                {
                    return EffectServeResult.Failed("replacement read failed: " + ex.Message);
                }

                if (bytes == null || bytes.Length == 0)
                    return EffectServeResult.Failed("replacement is empty");

                IEffectHandle? handle = null;
                try
                {
                    handle = factory.Create(bytes);
                }
                catch (Exception ex)
                {
                    return EffectServeResult.Failed("effect load failed: " + ex.Message);
                }

                if (handle == null)
                    return EffectServeResult.Failed("effect factory returned null");

                var validation = EffectContractValidator.Validate(plan.Contract, handle.Metadata);
                if (!validation.IsValid)
                {
                    try { handle.Dispose(); } catch { }
                    return EffectServeResult.Invalid(validation.Error);
                }

                _cache[plan.Target] = handle;
                value = handle.Value;
                return EffectServeResult.ServedNew();
            }
        }

        public void Unload(Action<Exception>? onDisposeError = null)
        {
            lock (_sync)
            {
                foreach (var handle in _cache.Values)
                {
                    try
                    {
                        handle.Dispose();
                    }
                    catch (Exception ex)
                    {
                        onDisposeError?.Invoke(ex);
                    }
                }

                _cache.Clear();
            }
        }

        public void Dispose() => Unload();
    }
}
