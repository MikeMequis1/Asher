using System;
using System.Collections.Generic;

namespace Asher.Patching.ContentPatcher.V2
{
    /// <summary>Optional ownership check for assets that cannot be disposed while still in use.</summary>
    public interface IReplacementDisposalPolicy
    {
        bool CanDispose(object instance);
    }

    public sealed class AssetLoadContext
    {
        public AssetLoadContext(
            object contentManager,
            Type assetType,
            string filePath,
            IReadOnlyDictionary<string, object> metadata,
            Action<string> log,
            string target = null)
        {
            ContentManager = contentManager;
            AssetType = assetType;
            FilePath = filePath;
            Metadata = metadata;
            Log = log ?? (_ => { });
            Target = target ?? string.Empty;
        }

        public object ContentManager { get; }
        public Type AssetType { get; }
        public string FilePath { get; }
        public IReadOnlyDictionary<string, object> Metadata { get; }
        public Action<string> Log { get; }
        public string Target { get; }
    }

    /// <summary>
    /// Asset construction contract. Loaders own type-specific concerns (devices, metadata, file
    /// format) and never compile shaders or patch content themselves.
    /// </summary>
    public interface IAssetReplacementLoader
    {
        string TypeName { get; }

        /// <summary>
        /// Full name of the CLR asset type this loader produces. Declared explicitly so the registry
        /// can detect conflicting loaders before any asset is requested, without loading the XNA
        /// type in offline tests.
        /// </summary>
        string AssetTypeFullName { get; }

        bool CanLoad(Type assetType);
        bool TryLoad(AssetLoadContext context, out object value, out string error);
        bool OwnsInstance { get; }
        IReplacementDisposalPolicy DisposalPolicy { get; }
    }

    public interface IAssetLoaderRegistry
    {
        bool TryRegister(IAssetReplacementLoader loader, out string error);
        IAssetReplacementLoader ResolveByTypeName(string typeName);
        IAssetReplacementLoader Resolve(Type assetType);
        IReadOnlyList<string> RegisteredTypeNames { get; }

        /// <summary>
        /// Validates that every requested manifest type name resolves and that no two loaders claim
        /// the same CLR asset type. Intended to run once at Apply, before any asset is served.
        /// </summary>
        bool TryValidateTypeNames(IEnumerable<string> typeNames, out IReadOnlyList<string> errors);
    }

    /// <summary>
    /// Deterministic loader registry. Type names are unique; resolving a CLR type that matches more
    /// than one loader is reported as ambiguous instead of silently picking one.
    /// </summary>
    public sealed class AssetLoaderRegistry : IAssetLoaderRegistry
    {
        private readonly object _sync = new object();
        private readonly List<IAssetReplacementLoader> _loaders = new List<IAssetReplacementLoader>();

        public bool TryRegister(IAssetReplacementLoader loader, out string error)
        {
            error = string.Empty;
            if (loader == null)
            {
                error = "loader is null";
                return false;
            }
            if (string.IsNullOrWhiteSpace(loader.TypeName))
            {
                error = "loader type name is empty";
                return false;
            }
            if (string.IsNullOrWhiteSpace(loader.AssetTypeFullName))
            {
                error = "loader asset type is empty";
                return false;
            }

            lock (_sync)
            {
                foreach (var existing in _loaders)
                {
                    if (string.Equals(existing.TypeName, loader.TypeName, StringComparison.OrdinalIgnoreCase))
                    {
                        error = "loader already registered for type '" + loader.TypeName + "'";
                        return false;
                    }
                }

                _loaders.Add(loader);
                return true;
            }
        }

        public IAssetReplacementLoader ResolveByTypeName(string typeName)
        {
            if (string.IsNullOrWhiteSpace(typeName)) return null;
            lock (_sync)
            {
                foreach (var loader in _loaders)
                {
                    if (string.Equals(loader.TypeName, typeName, StringComparison.OrdinalIgnoreCase))
                        return loader;
                }
            }
            return null;
        }

        public IAssetReplacementLoader Resolve(Type assetType)
        {
            if (assetType == null) return null;
            lock (_sync)
            {
                IAssetReplacementLoader match = null;
                foreach (var loader in _loaders)
                {
                    if (!loader.CanLoad(assetType)) continue;
                    if (match != null) return null; // ambiguous
                    match = loader;
                }
                return match;
            }
        }

        public IReadOnlyList<string> RegisteredTypeNames
        {
            get
            {
                lock (_sync)
                {
                    var names = new List<string>(_loaders.Count);
                    foreach (var loader in _loaders) names.Add(loader.TypeName);
                    names.Sort(StringComparer.OrdinalIgnoreCase);
                    return names;
                }
            }
        }

        public bool TryValidateTypeNames(IEnumerable<string> typeNames, out IReadOnlyList<string> errors)
        {
            var found = new List<string>();
            errors = found;

            if (typeNames == null)
                return true;

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            lock (_sync)
            {
                foreach (var requested in typeNames)
                {
                    if (string.IsNullOrWhiteSpace(requested) || !seen.Add(requested))
                        continue;

                    var loader = ResolveByTypeName(requested);
                    if (loader == null)
                    {
                        found.Add("no loader registered for type '" + requested + "'");
                        continue;
                    }

                    var conflicts = new List<string>();
                    foreach (var other in _loaders)
                    {
                        if (ReferenceEquals(other, loader))
                            continue;
                        if (string.Equals(
                            other.AssetTypeFullName,
                            loader.AssetTypeFullName,
                            StringComparison.OrdinalIgnoreCase))
                        {
                            conflicts.Add(other.TypeName);
                        }
                    }

                    if (conflicts.Count > 0)
                    {
                        found.Add(
                            "ambiguous loaders for asset type '" + loader.AssetTypeFullName + "': '" +
                            loader.TypeName + "' and '" + string.Join("', '", conflicts) + "'");
                    }
                }
            }

            return found.Count == 0;
        }
    }
}
