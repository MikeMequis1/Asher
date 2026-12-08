using Asher.SDK.Logging;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;
using System;
using System.IO;
using System.Reflection;
using System.Threading;

namespace Asher.Patching.ContentPatcher
{
    /// <summary>
    /// Builds replacement assets. Only <c>Texture2D</c> is supported for now; other asset
    /// types fall back to the original content (a warning is logged).
    /// </summary>
    internal static class ContentAssetLoader
    {
        private const string Texture2DTypeName = "Microsoft.Xna.Framework.Graphics.Texture2D";

        private static int _deviceResolvedLogged;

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

            try
            {
                using var stream = File.OpenRead(filePath);
                return fromStreamMethod.Invoke(null, new[] { graphicsDevice, (object)stream });
            }
            catch (TargetInvocationException ex)
            {
                AsherLog.Warning(
                    $"[ContentPatcher] Failed to decode replacement texture '{filePath}': " +
                    $"{ex.InnerException?.Message ?? ex.Message}");
                return null;
            }
            catch (Exception ex) when (
                ex is IOException ||
                ex is UnauthorizedAccessException ||
                ex is NotSupportedException ||
                ex is ArgumentException)
            {
                AsherLog.Warning(
                    $"[ContentPatcher] Failed to open replacement texture '{filePath}': {ex.Message}");
                return null;
            }
        }

        private static object? GetGraphicsDevice(object contentManager)
        {
            var serviceProvider = (contentManager as ContentManager)?.ServiceProvider;
            if (serviceProvider == null)
            {
                AsherLog.Warning(
                    "[ContentPatcher] GraphicsDevice unavailable: ContentManager service provider not found");
                return null;
            }

            var service = serviceProvider.GetService(typeof(IGraphicsDeviceService));
            if (service == null)
            {
                AsherLog.Warning(
                    "[ContentPatcher] GraphicsDevice unavailable: IGraphicsDeviceService is not registered");
                return null;
            }

            if (service is not IGraphicsDeviceService deviceService)
            {
                AsherLog.Warning(
                    $"[ContentPatcher] GraphicsDevice unavailable: service '{service.GetType().FullName}' " +
                    "does not implement IGraphicsDeviceService");
                return null;
            }

            var device = deviceService.GraphicsDevice;
            if (device == null)
            {
                AsherLog.Warning(
                    "[ContentPatcher] GraphicsDevice unavailable: IGraphicsDeviceService.GraphicsDevice is null");
                return null;
            }

            LogDeviceResolvedOnce(device);
            return device;
        }

        private static void LogDeviceResolvedOnce(object device)
        {
            if (Interlocked.Exchange(ref _deviceResolvedLogged, 1) != 0)
                return;

            AsherLog.Info(
                $"[ContentPatcher] GraphicsDevice resolved via IGraphicsDeviceService: " +
                $"'{device.GetType().FullName}'");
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
