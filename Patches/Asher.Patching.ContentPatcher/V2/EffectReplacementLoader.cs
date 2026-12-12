using System;
using System.Collections.Generic;
using System.IO;

namespace Asher.Patching.ContentPatcher.V2
{
    /// <summary>
    /// Effect loader. It consumes only XNA-wrapped <c>.fxo</c> containers (16-byte envelope plus a
    /// D3D9 FXO); it never compiles <c>.fx</c> sources, converts shaders or inspects HLSL. Raw FXO
    /// from fxc is rejected because XNA cannot construct an Effect from it. The injected factory
    /// builds the XNA Effect and exposes its compiled parameter metadata, which is validated
    /// against the Dust target contract.
    /// </summary>
    public sealed class EffectReplacementLoader : IAssetReplacementLoader
    {
        public const string XnaTypeFullName = "Microsoft.Xna.Framework.Graphics.Effect";
        public const string EffectExtension = ".fxo";

        private readonly IEffectAssetFactory _factory;

        public EffectReplacementLoader(IEffectAssetFactory factory)
        {
            _factory = factory ?? throw new ArgumentNullException(nameof(factory));
        }

        public string TypeName => "Effect";
        public string AssetTypeFullName => XnaTypeFullName;
        public bool OwnsInstance => true;
        public IReplacementDisposalPolicy DisposalPolicy => null;

        public bool CanLoad(Type assetType) =>
            assetType != null &&
            string.Equals(assetType.FullName, XnaTypeFullName, StringComparison.Ordinal);

        public bool TryLoad(AssetLoadContext context, out object value, out string error)
        {
            value = null;
            error = string.Empty;

            if (context == null)
            {
                error = "load context is missing";
                return false;
            }

            if (!CanLoad(context.AssetType))
            {
                error = "requested type '" + (context.AssetType != null ? context.AssetType.Name : "null") +
                        "' is not Effect";
                return false;
            }

            var fileLabel = Path.GetFileName(context.FilePath);
            context.Log("[ContentPatcherV2] Effect load start target='" + context.Target +
                        "' file='" + fileLabel + "'");

            var contract = EffectTargetContract.For(context.Target);
            if (contract == null)
            {
                error = "unsupported Effect target '" + context.Target + "'";
                context.Log("[ContentPatcherV2] Effect rejected target='" + context.Target +
                            "' reason='" + error + "'");
                return false;
            }

            var extension = Path.GetExtension(context.FilePath);
            if (!string.Equals(extension, EffectExtension, StringComparison.OrdinalIgnoreCase))
            {
                error = "Effect replacement must be a compiled .fxo file";
                context.Log("[ContentPatcherV2] Effect rejected target='" + context.Target +
                            "' reason='" + error + "'");
                return false;
            }

            if (!File.Exists(context.FilePath))
            {
                error = "file not found: " + context.FilePath;
                context.Log("[ContentPatcherV2] Effect rejected target='" + context.Target +
                            "' reason='file not found'");
                return false;
            }

            long length;
            try
            {
                length = new FileInfo(context.FilePath).Length;
            }
            catch (Exception ex)
            {
                error = "cannot inspect Effect file: " + ex.Message;
                context.Log("[ContentPatcherV2] Effect rejected target='" + context.Target +
                            "' reason='" + error + "'");
                return false;
            }

            if (length == 0)
            {
                error = "Effect replacement is empty";
                context.Log("[ContentPatcherV2] Effect rejected target='" + context.Target +
                            "' reason='" + error + "'");
                return false;
            }

            byte[] bytes;
            try
            {
                bytes = File.ReadAllBytes(context.FilePath);
            }
            catch (Exception ex)
            {
                error = "cannot read Effect file: " + ex.Message;
                context.Log("[ContentPatcherV2] Effect rejected target='" + context.Target +
                            "' reason='" + error + "'");
                return false;
            }

            if (bytes.Length == 0)
            {
                error = "Effect replacement is empty";
                context.Log("[ContentPatcherV2] Effect rejected target='" + context.Target +
                            "' reason='" + error + "'");
                return false;
            }

            if (!XnaEffectContainer.TryValidate(bytes, out var containerError))
            {
                error = "Effect replacement is not a valid XNA .fxo container: " + containerError;
                context.Log("[ContentPatcherV2] Effect container rejected target='" + context.Target +
                            "' reason='" + containerError + "'");
                return false;
            }

            context.Log("[ContentPatcherV2] Effect container accepted target='" + context.Target +
                        "' bytes=" + bytes.Length);

            IEffectAssetHandle handle;
            try
            {
                handle = _factory.Create(context.ContentManager, bytes);
            }
            catch (Exception ex)
            {
                error = "effect load failed: " + ex.Message;
                context.Log("[ContentPatcherV2] Effect creation failed target='" + context.Target +
                            "' reason='" + ex.Message + "'");
                return false;
            }

            if (handle == null)
            {
                error = "effect factory returned null";
                context.Log("[ContentPatcherV2] Effect creation failed target='" + context.Target +
                            "' reason='factory returned null'");
                return false;
            }

            context.Log("[ContentPatcherV2] Effect created target='" + context.Target +
                        "' parameters='" + FormatParameters(handle.Metadata) +
                        "' techniques='" + FormatTechniques(handle.Metadata) + "'");

            var validation = EffectContractValidator.Validate(contract, handle.Metadata);
            if (!validation.IsValid)
            {
                try { handle.Dispose(); } catch { }
                error = validation.Error;
                context.Log("[ContentPatcherV2] Effect contract rejected target='" + context.Target +
                            "' reason='" + error + "'");
                return false;
            }

            if (handle.Value == null)
            {
                try { handle.Dispose(); } catch { }
                error = "effect factory returned an empty Effect";
                context.Log("[ContentPatcherV2] Effect contract rejected target='" + context.Target +
                            "' reason='" + error + "'");
                return false;
            }

            value = handle.Value;
            return true;
        }

        private static string FormatParameters(IEffectMetadata metadata)
        {
            if (metadata == null || metadata.ParameterNames == null || metadata.ParameterNames.Count == 0)
                return "<none>";

            var names = new List<string>(metadata.ParameterNames);
            return string.Join(",", names);
        }

        private static string FormatTechniques(IEffectMetadata metadata)
        {
            if (metadata == null || metadata.TechniqueNames == null || metadata.TechniqueNames.Count == 0)
                return "<none>";

            var parts = new List<string>(metadata.TechniqueNames.Count);
            for (var i = 0; i < metadata.TechniqueNames.Count; i++)
            {
                var passes = metadata.TechniquePassCounts != null && i < metadata.TechniquePassCounts.Count
                    ? metadata.TechniquePassCounts[i]
                    : 0;
                parts.Add(metadata.TechniqueNames[i] + ":" + passes);
            }

            return string.Join(",", parts);
        }
    }
}
