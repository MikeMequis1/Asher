using System;
using System.Linq;
using System.Reflection;

namespace Asher.Patching.IntroSkipper
{
    /// <summary>
    /// Safe startup-to-menu transition and diagnostic helpers. The original DrawStartup
    /// is never suppressed, so a missing member or reflection failure falls back to the
    /// game's own startup flow instead of leaving an unrendered window.
    /// </summary>
    internal sealed class IntroSkipDriver
    {
        private readonly Func<Type> _getGame1Type;
        private readonly Action<string> _warning;
        private readonly Action<string> _error;
        private readonly Action<string> _info;
        private bool _skipApplied;
        private bool _disabled;
        private bool _startupDrawSuppressionDisabled;

        public IntroSkipDriver(
            Func<Type> getGame1Type,
            Action<string> warning,
            Action<string> error,
            Action<string> info)
        {
            _getGame1Type = getGame1Type;
            _warning = warning;
            _error = error;
            _info = info;
        }

        /// <summary>
        /// Suppresses the original startup draw only after a black clear succeeds, so a failed
        /// clear falls back to the game's own DrawStartup instead of exposing XNA's default blue
        /// backbuffer. Returns true when the original DrawStartup should be skipped.
        /// </summary>
        public bool TrySuppressStartupDraw(object gameInstance)
        {
            if (_disabled || _startupDrawSuppressionDisabled)
                return false;

            if (TryClearToBlack(gameInstance, _warning, _error))
                return true;

            _startupDrawSuppressionDisabled = true;
            _warning?.Invoke("[IntroSkipper] DrawStartup original restaurado ap�s falha ao limpar a tela preta");
            return false;
        }

        public void TryApplySkip(object gameInstance)
        {
            if (_skipApplied || _disabled)
                return;

            var game1Type = _getGame1Type();
            if (game1Type == null)
            {
                DisableWarning("[IntroSkipper] Dust.Game1 não encontrado; skip desabilitado");
                return;
            }

            try
            {
                var pcManagerField = GetStaticField(game1Type, "pcManager");
                if (pcManagerField == null)
                {
                    DisableWarning("[IntroSkipper] Campo Game1.pcManager não encontrado; skip desabilitado");
                    return;
                }

                if (pcManagerField.GetValue(null) == null)
                    return;

                var initLoadedField = GetStaticField(game1Type, "initLoaded");
                if (initLoadedField == null)
                {
                    DisableWarning("[IntroSkipper] Campo Game1.initLoaded não encontrado; skip desabilitado");
                    return;
                }

                if (!(initLoadedField.GetValue(null) is bool initLoaded))
                {
                    DisableWarning("[IntroSkipper] Campo Game1.initLoaded inválido; skip desabilitado");
                    return;
                }

                if (!initLoaded)
                    return;

                var menuField = GetStaticField(game1Type, "menu");
                if (menuField == null)
                {
                    DisableWarning("[IntroSkipper] Campo Game1.menu não encontrado; skip desabilitado");
                    return;
                }

                var menu = menuField.GetValue(null);
                if (menu == null)
                    return;

                var skipMethod = menu.GetType().GetMethod(
                    "SkipToStartPage",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                    null,
                    Type.EmptyTypes,
                    null);

                if (skipMethod == null || skipMethod.ReturnType != typeof(void))
                {
                    DisableWarning("[IntroSkipper] Menu.SkipToStartPage() não encontrado; skip desabilitado");
                    return;
                }

                StopStartupVideo(game1Type);
                TryClearToBlack(gameInstance, _warning, _error);

                try
                {
                    skipMethod.Invoke(menu, null);
                    _skipApplied = true;
                    _info?.Invoke("[IntroSkipper] Skip da introdução aplicado");
                }
                catch (Exception ex)
                {
                    _disabled = true;
                    var actual = ex is TargetInvocationException tie && tie.InnerException != null
                        ? tie.InnerException
                        : ex;
                    _error?.Invoke($"[IntroSkipper] Erro ao executar Menu.SkipToStartPage: {actual.Message}");
                    TryRestoreStartupMode(game1Type);
                }
            }
            catch (Exception ex)
            {
                DisableError($"[IntroSkipper] Erro ao aplicar skip: {ex.Message}");
            }
        }

        private void DisableWarning(string message)
        {
            if (_disabled)
                return;

            _disabled = true;
            _warning?.Invoke(message);
        }

        private void DisableError(string message)
        {
            if (_disabled)
                return;

            _disabled = true;
            _error?.Invoke(message);
        }

        private void StopStartupVideo(Type game1Type)
        {
            try
            {
                var videoPlayerField = GetStaticField(game1Type, "videoPlayer");
                if (videoPlayerField == null)
                {
                    _warning?.Invoke("[IntroSkipper] Campo Game1.videoPlayer não encontrado; vídeo não será interrompido");
                    return;
                }

                var videoPlayer = videoPlayerField.GetValue(null);
                if (videoPlayer == null)
                    return;

                var stopMethod = videoPlayer.GetType().GetMethod(
                    "Stop",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                    null,
                    Type.EmptyTypes,
                    null);

                if (stopMethod == null)
                {
                    _warning?.Invoke("[IntroSkipper] VideoPlayer.Stop() não encontrado; vídeo não será interrompido");
                    return;
                }

                stopMethod.Invoke(videoPlayer, null);
            }
            catch (Exception ex)
            {
                var actual = ex is TargetInvocationException tie && tie.InnerException != null
                    ? tie.InnerException
                    : ex;
                _warning?.Invoke($"[IntroSkipper] Falha ao interromper o vídeo de abertura: {actual.Message}");
            }
        }

        private void TryRestoreStartupMode(Type game1Type)
        {
            try
            {
                var gameModesType = game1Type.GetNestedType(
                    "GameModes",
                    BindingFlags.Public | BindingFlags.NonPublic);
                var gameModeField = GetStaticField(game1Type, "gameMode");

                if (gameModesType == null || gameModeField == null || !gameModesType.IsEnum)
                {
                    _warning?.Invoke("[IntroSkipper] Não foi possível restaurar Game1.gameMode para Startup");
                    return;
                }

                var startup = Enum.Parse(gameModesType, "Startup");
                gameModeField.SetValue(null, startup);
                _warning?.Invoke("[IntroSkipper] gameMode restaurado para Startup após falha na transição");
            }
            catch (Exception ex)
            {
                _warning?.Invoke($"[IntroSkipper] Falha ao restaurar gameMode para Startup: {ex.Message}");
            }
        }

        internal static bool TryResolveXnaColorType(out Type colorType)
        {
            colorType = AppDomain.CurrentDomain
                .GetAssemblies()
                .FirstOrDefault(a => string.Equals(
                    a.GetName().Name,
                    "Microsoft.Xna.Framework",
                    StringComparison.OrdinalIgnoreCase))
                ?.GetType("Microsoft.Xna.Framework.Color", false);

            if (colorType == null)
            {
                colorType = Type.GetType(
                    "Microsoft.Xna.Framework.Color, Microsoft.Xna.Framework",
                    false);
            }

            return colorType != null
                && colorType.IsValueType
                && string.Equals(colorType.FullName, "Microsoft.Xna.Framework.Color", StringComparison.Ordinal);
        }

        internal static bool TryResolveClearMethod(
            Type graphicsDeviceType,
            Type colorType,
            out MethodInfo clearMethod)
        {
            clearMethod = null;
            if (graphicsDeviceType == null || colorType == null)
                return false;

            clearMethod = graphicsDeviceType.GetMethod(
                "Clear",
                BindingFlags.Instance | BindingFlags.Public,
                null,
                new[] { colorType },
                null);

            return clearMethod != null && clearMethod.ReturnType == typeof(void);
        }

        internal static bool TryClearToBlack(
            object gameInstance,
            Action<string> warning,
            Action<string> error)
        {
            try
            {
                if (gameInstance == null)
                {
                    error?.Invoke("[IntroSkipper] ClearToBlack: instância do jogo nula");
                    return false;
                }

                var graphicsDeviceProperty = FindProperty(gameInstance.GetType(), "GraphicsDevice");
                var graphicsDevice = graphicsDeviceProperty?.GetValue(gameInstance, null);
                if (graphicsDevice == null)
                {
                    error?.Invoke("[IntroSkipper] ClearToBlack: GraphicsDevice indisponível");
                    return false;
                }

                if (!TryResolveXnaColorType(out var colorType))
                {
                    error?.Invoke("[IntroSkipper] ClearToBlack: Microsoft.Xna.Framework.Color não encontrado no assembly Microsoft.Xna.Framework");
                    return false;
                }

                var black = colorType
                    .GetProperty("Black", BindingFlags.Static | BindingFlags.Public)
                    ?.GetValue(null);
                if (black == null)
                {
                    error?.Invoke("[IntroSkipper] ClearToBlack: Color.Black indisponível");
                    return false;
                }

                if (!TryResolveClearMethod(graphicsDevice.GetType(), colorType, out var clearMethod))
                {
                    error?.Invoke("[IntroSkipper] ClearToBlack: sobrecarga GraphicsDevice.Clear(Color) não encontrada");
                    return false;
                }

                clearMethod.Invoke(graphicsDevice, new[] { black });
                return true;
            }
            catch (Exception ex)
            {
                var actual = ex is TargetInvocationException tie && tie.InnerException != null
                    ? tie.InnerException
                    : ex;
                error?.Invoke($"[IntroSkipper] ClearToBlack falhou: {actual.Message}");
                return false;
            }
        }

        private static PropertyInfo FindProperty(Type type, string name)
        {
            for (var current = type; current != null; current = current.BaseType)
            {
                var property = current.GetProperty(
                    name,
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                if (property != null)
                    return property;
            }

            return null;
        }

        private static FieldInfo GetStaticField(Type type, string name) =>
            type.GetField(name, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
    }
}
