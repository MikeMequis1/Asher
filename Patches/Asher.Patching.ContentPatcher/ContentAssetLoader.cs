using Asher.SDK.Logging;
using System;
using System.IO;
using System.Reflection;

namespace Asher.Patching.ContentPatcher
{
    /// <summary>
    /// Builds replacement assets. Only <c>Texture2D</c> is supported for now; other asset
    /// types fall back to the original content (a warning is logged).
    /// </summary>
    internal static class ContentAssetLoader
    {
        private const string Texture2DTypeName = "Microsoft.Xna.Framework.Graphics.Texture2D";

        public static object? TryLoadReplacement(object contentManager, Type assetType, string filePath)
        {
            if (assetType == null)
                return null;

            if (assetType.FullName == Texture2DTypeName)
                return LoadTexture(contentManager, filePath);

            AsherLog.Warning($"[ContentPatcher] Unsupported replacement type '{assetType.Name}' for {filePath}");
            return null;
        }

        private static object? LoadTexture(object contentManager, string filePath)
        {
            var graphicsDevice = GetGraphicsDevice(contentManager);
            if (graphicsDevice == null)
            {
                AsherLog.Warning("[ContentPatcher] GraphicsDevice unavailable for texture replacement");
                return null;
            }

            var textureType = graphicsDevice.GetType().Assembly.GetType(Texture2DTypeName)
                ?? FindLoadedType(Texture2DTypeName);

            var fromStreamMethod = textureType?.GetMethod(
                "FromStream",
                BindingFlags.Static | BindingFlags.Public,
                null,
                new[] { graphicsDevice.GetType(), typeof(Stream) },
                null);

            if (fromStreamMethod == null)
            {
                AsherLog.Warning("[ContentPatcher] Texture2D.FromStream not found");
                return null;
            }

            using var stream = File.OpenRead(filePath);
            return fromStreamMethod.Invoke(null, new[] { graphicsDevice, (object)stream });
        }

        private static object? GetGraphicsDevice(object contentManager)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            var managerType = contentManager.GetType();

            foreach (var propertyName in new[] { "GraphicsDevice", "graphicsDevice" })
            {
                var property = managerType.GetProperty(propertyName, flags);
                var device = property?.GetValue(contentManager);
                if (device != null)
                    return device;
            }

            foreach (var fieldName in new[] { "serviceProvider", "_serviceProvider" })
            {
                var serviceProviderField = managerType.GetField(fieldName, flags);
                if (serviceProviderField?.GetValue(contentManager) is IServiceProvider serviceProvider)
                {
                    var graphicsDeviceType = FindLoadedType("Microsoft.Xna.Framework.Graphics.GraphicsDevice");
                    if (graphicsDeviceType != null && serviceProvider.GetService(graphicsDeviceType) is object device)
                        return device;
                }
            }

            return null;
        }

        private static Type? FindLoadedType(string typeName)
        {
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                try
                {
                    var type = assembly.GetType(typeName, false);
                    if (type != null)
                        return type;
                }
                catch
                {
                    // Ignore broken assembly lookups.
                }
            }

            return null;
        }
    }
}
