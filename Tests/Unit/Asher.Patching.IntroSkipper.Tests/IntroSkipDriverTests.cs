using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Asher.Patching.IntroSkipper;
using Asher.SDK.Patching;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Xunit;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace Asher.Patching.IntroSkipper.Tests
{
    internal sealed class FakeGraphicsDevice
    {
        public bool Cleared;
        public Color LastColor;

        public void Clear(Color color)
        {
            Cleared = true;
            LastColor = color;
        }
    }

    internal sealed class FakeGraphicsDeviceWithoutColorOverload
    {
        public bool Cleared;

        public void Clear(int value)
        {
            Cleared = true;
        }
    }

    internal sealed class FakeThrowingGraphicsDevice
    {
        public void Clear(Color color)
        {
            throw new InvalidOperationException("clear boom");
        }
    }

    internal sealed class FakeMenu
    {
        public int SkipCalls;
        public Action OnSkip;

        public void SkipToStartPage()
        {
            SkipCalls++;
            OnSkip?.Invoke();
        }
    }

    internal sealed class FakeMenuWithoutSkip
    {
    }

    internal sealed class FakeVideoPlayer
    {
        public int StopCalls;

        public void Stop()
        {
            StopCalls++;
        }
    }

    internal sealed class FakeGame1
    {
        public enum GameModes
        {
            Startup,
            MainMenu
        }

        public static object pcManager;
        public static bool initLoaded;
        public static FakeMenu menu;
        public static FakeVideoPlayer videoPlayer;
        public static GameModes gameMode;

        public FakeGraphicsDevice GraphicsDevice { get; } = new FakeGraphicsDevice();

        public static void Reset()
        {
            pcManager = new object();
            initLoaded = true;
            menu = new FakeMenu();
            videoPlayer = new FakeVideoPlayer();
            gameMode = GameModes.Startup;
        }

        private void DrawStartup()
        {
        }

        internal void Update(object gameTime)
        {
        }
    }

    internal sealed class FakeNoPcManager
    {
        public static bool initLoaded = true;
        public static FakeMenu menu = new FakeMenu();
    }

    internal sealed class FakeNoInitLoaded
    {
        public static object pcManager = new object();
        public static FakeMenu menu = new FakeMenu();
    }

    internal sealed class FakeNoMenu
    {
        public static object pcManager = new object();
        public static bool initLoaded = true;
    }

    internal sealed class FakeNoVideoPlayer
    {
        public static object pcManager = new object();
        public static bool initLoaded = true;
        public static FakeMenu menu = new FakeMenu();

        public FakeGraphicsDevice GraphicsDevice { get; } = new FakeGraphicsDevice();
    }

    internal sealed class FakeInvalidMenuGame
    {
        public static object pcManager = new object();
        public static bool initLoaded = true;
        public static FakeMenuWithoutSkip menu = new FakeMenuWithoutSkip();
        public static FakeVideoPlayer videoPlayer = new FakeVideoPlayer();

        public FakeGraphicsDevice GraphicsDevice { get; } = new FakeGraphicsDevice();
    }

    internal sealed class FakeBadDeviceGame
    {
        public FakeGraphicsDeviceWithoutColorOverload GraphicsDevice { get; } =
            new FakeGraphicsDeviceWithoutColorOverload();
    }

    internal sealed class FakeThrowingDeviceGame
    {
        public FakeThrowingGraphicsDevice GraphicsDevice { get; } = new FakeThrowingGraphicsDevice();
    }

    internal sealed class FakeNoUpdate
    {
        private void DrawStartup()
        {
        }
    }

    internal sealed class FakeNoDrawStartup
    {
        internal void Update(object gameTime)
        {
        }
    }

    public sealed class IntroSkipGraphicsTests
    {
        [Fact]
        public void ResolvesColorFromXnaFrameworkAssemblyNotGraphicsAssembly()
        {
            Assert.Null(typeof(GraphicsDevice).Assembly.GetType("Microsoft.Xna.Framework.Color"));

            var resolved = IntroSkipDriver.TryResolveXnaColorType(out var colorType);

            Assert.True(resolved);
            Assert.Equal(typeof(Color), colorType);
            Assert.Equal("Microsoft.Xna.Framework", colorType.Assembly.GetName().Name);
        }

        [Fact]
        public void ResolvesGraphicsDeviceClearColorOverload()
        {
            var resolved = IntroSkipDriver.TryResolveClearMethod(
                typeof(GraphicsDevice),
                typeof(Color),
                out var clearMethod);

            Assert.True(resolved);
            Assert.NotNull(clearMethod);
            Assert.Equal("Clear", clearMethod.Name);
            Assert.Equal(typeof(void), clearMethod.ReturnType);
            var parameter = Assert.Single(clearMethod.GetParameters());
            Assert.Equal(typeof(Color), parameter.ParameterType);
        }

        [Fact]
        public void MissingClearColorOverloadIsRejected()
        {
            var resolved = IntroSkipDriver.TryResolveClearMethod(
                typeof(GraphicsDevice),
                typeof(string),
                out var clearMethod);

            Assert.False(resolved);
            Assert.Null(clearMethod);
        }

        [Fact]
        public void ClearToBlackUsesBlackAndColorOverload()
        {
            var game = new FakeGame1();
            var warnings = new List<string>();
            var errors = new List<string>();

            var result = IntroSkipDriver.TryClearToBlack(game, warnings.Add, errors.Add);

            Assert.True(result);
            Assert.True(game.GraphicsDevice.Cleared);
            Assert.Equal(Color.Black, game.GraphicsDevice.LastColor);
            Assert.Empty(warnings);
            Assert.Empty(errors);
        }

        [Fact]
        public void ClearToBlackLogsErrorWhenGraphicsDeviceIsMissing()
        {
            var warnings = new List<string>();
            var errors = new List<string>();

            var result = IntroSkipDriver.TryClearToBlack(new object(), warnings.Add, errors.Add);

            Assert.False(result);
            Assert.Empty(warnings);
            var error = Assert.Single(errors);
            Assert.Contains("GraphicsDevice indisponível", error);
        }

        [Fact]
        public void ClearToBlackLogsErrorWhenClearColorOverloadIsMissing()
        {
            var game = new FakeBadDeviceGame();
            var warnings = new List<string>();
            var errors = new List<string>();

            var result = IntroSkipDriver.TryClearToBlack(game, warnings.Add, errors.Add);

            Assert.False(result);
            Assert.False(game.GraphicsDevice.Cleared);
            var error = Assert.Single(errors);
            Assert.Contains("Clear(Color)", error);
        }

        [Fact]
        public void ClearToBlackLogsErrorWhenClearThrows()
        {
            var game = new FakeThrowingDeviceGame();
            var warnings = new List<string>();
            var errors = new List<string>();

            var result = IntroSkipDriver.TryClearToBlack(game, warnings.Add, errors.Add);

            Assert.False(result);
            var error = Assert.Single(errors);
            Assert.Contains("clear boom", error);
        }
    }

    public sealed class IntroSkipDriverTests
    {
        private static IntroSkipDriver CreateDriver(
            Func<Type> gameTypeProvider,
            List<string> warnings,
            List<string> errors,
            List<string> infos)
        {
            return new IntroSkipDriver(gameTypeProvider, warnings.Add, errors.Add, infos.Add);
        }

        [Fact]
        public void WaitsWhilePcManagerIsNull()
        {
            FakeGame1.Reset();
            FakeGame1.pcManager = null;
            var warnings = new List<string>();
            var errors = new List<string>();
            var infos = new List<string>();
            var driver = CreateDriver(() => typeof(FakeGame1), warnings, errors, infos);

            driver.TryApplySkip(new FakeGame1());

            Assert.Equal(0, FakeGame1.menu.SkipCalls);
            Assert.Equal(0, FakeGame1.videoPlayer.StopCalls);
            Assert.Equal(FakeGame1.GameModes.Startup, FakeGame1.gameMode);
            Assert.Empty(warnings);
            Assert.Empty(errors);
            Assert.Empty(infos);
        }

        [Fact]
        public void WaitsWhileInitLoadedIsFalse()
        {
            FakeGame1.Reset();
            FakeGame1.initLoaded = false;
            var warnings = new List<string>();
            var errors = new List<string>();
            var infos = new List<string>();
            var driver = CreateDriver(() => typeof(FakeGame1), warnings, errors, infos);

            driver.TryApplySkip(new FakeGame1());

            Assert.Equal(0, FakeGame1.menu.SkipCalls);
            Assert.Equal(0, FakeGame1.videoPlayer.StopCalls);
            Assert.Empty(warnings);
            Assert.Empty(errors);
        }

        [Fact]
        public void WaitsWhileMenuIsNull()
        {
            FakeGame1.Reset();
            FakeGame1.menu = null;
            var warnings = new List<string>();
            var errors = new List<string>();
            var infos = new List<string>();
            var driver = CreateDriver(() => typeof(FakeGame1), warnings, errors, infos);

            driver.TryApplySkip(new FakeGame1());

            Assert.Equal(0, FakeGame1.videoPlayer.StopCalls);
            Assert.Empty(warnings);
            Assert.Empty(errors);
        }

        [Fact]
        public void SkipsOnceWhenAllStateIsReady()
        {
            FakeGame1.Reset();
            FakeGame1.menu.OnSkip = () => FakeGame1.gameMode = FakeGame1.GameModes.MainMenu;
            var warnings = new List<string>();
            var errors = new List<string>();
            var infos = new List<string>();
            var driver = CreateDriver(() => typeof(FakeGame1), warnings, errors, infos);
            var game = new FakeGame1();

            driver.TryApplySkip(game);
            driver.TryApplySkip(game);
            driver.TryApplySkip(game);

            Assert.Equal(1, FakeGame1.menu.SkipCalls);
            Assert.Equal(1, FakeGame1.videoPlayer.StopCalls);
            Assert.Equal(FakeGame1.GameModes.MainMenu, FakeGame1.gameMode);
            Assert.True(game.GraphicsDevice.Cleared);
            Assert.Equal(Color.Black, game.GraphicsDevice.LastColor);
            Assert.Empty(warnings);
            Assert.Empty(errors);
            Assert.Single(infos);
        }

        [Fact]
        public void MissingPcManagerFieldLogsOnceAndDisables()
        {
            FakeNoPcManager.menu = new FakeMenu();
            var warnings = new List<string>();
            var errors = new List<string>();
            var infos = new List<string>();
            var driver = CreateDriver(() => typeof(FakeNoPcManager), warnings, errors, infos);

            driver.TryApplySkip(new FakeNoPcManager());
            driver.TryApplySkip(new FakeNoPcManager());

            Assert.Equal(0, FakeNoPcManager.menu.SkipCalls);
            Assert.Single(warnings);
            Assert.Contains("pcManager", warnings[0]);
            Assert.Empty(errors);
        }

        [Fact]
        public void MissingInitLoadedFieldLogsAndDisables()
        {
            FakeNoInitLoaded.menu = new FakeMenu();
            FakeNoInitLoaded.pcManager = new object();
            var warnings = new List<string>();
            var errors = new List<string>();
            var infos = new List<string>();
            var driver = CreateDriver(() => typeof(FakeNoInitLoaded), warnings, errors, infos);

            driver.TryApplySkip(new FakeNoInitLoaded());

            Assert.Equal(0, FakeNoInitLoaded.menu.SkipCalls);
            var warning = Assert.Single(warnings);
            Assert.Contains("initLoaded", warning);
            Assert.Empty(errors);
        }

        [Fact]
        public void MissingMenuFieldLogsAndDisables()
        {
            FakeNoMenu.pcManager = new object();
            FakeNoMenu.initLoaded = true;
            var warnings = new List<string>();
            var errors = new List<string>();
            var infos = new List<string>();
            var driver = CreateDriver(() => typeof(FakeNoMenu), warnings, errors, infos);

            driver.TryApplySkip(new FakeNoMenu());

            var warning = Assert.Single(warnings);
            Assert.Contains("menu", warning);
            Assert.Empty(errors);
        }

        [Fact]
        public void MissingSkipMethodLogsAndDoesNotStopVideo()
        {
            FakeInvalidMenuGame.pcManager = new object();
            FakeInvalidMenuGame.initLoaded = true;
            FakeInvalidMenuGame.menu = new FakeMenuWithoutSkip();
            FakeInvalidMenuGame.videoPlayer = new FakeVideoPlayer();
            var warnings = new List<string>();
            var errors = new List<string>();
            var infos = new List<string>();
            var driver = CreateDriver(() => typeof(FakeInvalidMenuGame), warnings, errors, infos);

            driver.TryApplySkip(new FakeInvalidMenuGame());

            Assert.Equal(0, FakeInvalidMenuGame.videoPlayer.StopCalls);
            var warning = Assert.Single(warnings);
            Assert.Contains("SkipToStartPage", warning);
            Assert.Empty(errors);
        }

        [Fact]
        public void MissingVideoPlayerStillSkipsSafely()
        {
            FakeNoVideoPlayer.pcManager = new object();
            FakeNoVideoPlayer.initLoaded = true;
            FakeNoVideoPlayer.menu = new FakeMenu();
            var warnings = new List<string>();
            var errors = new List<string>();
            var infos = new List<string>();
            var driver = CreateDriver(() => typeof(FakeNoVideoPlayer), warnings, errors, infos);

            driver.TryApplySkip(new FakeNoVideoPlayer());

            Assert.Equal(1, FakeNoVideoPlayer.menu.SkipCalls);
            var warning = Assert.Single(warnings);
            Assert.Contains("videoPlayer", warning);
            Assert.Empty(errors);
        }

        [Fact]
        public void TransitionExceptionRestoresStartupAndDoesNotRetry()
        {
            FakeGame1.Reset();
            FakeGame1.menu.OnSkip = () =>
            {
                FakeGame1.gameMode = FakeGame1.GameModes.MainMenu;
                throw new InvalidOperationException("skip boom");
            };
            var warnings = new List<string>();
            var errors = new List<string>();
            var infos = new List<string>();
            var driver = CreateDriver(() => typeof(FakeGame1), warnings, errors, infos);
            var game = new FakeGame1();

            driver.TryApplySkip(game);
            driver.TryApplySkip(game);

            Assert.Equal(1, FakeGame1.menu.SkipCalls);
            Assert.Equal(FakeGame1.GameModes.Startup, FakeGame1.gameMode);
            var error = Assert.Single(errors);
            Assert.Contains("skip boom", error);
            Assert.Single(warnings);
            Assert.Contains("Startup", warnings[0]);
            Assert.Empty(infos);
        }

        [Fact]
        public void SuppressesStartupDrawAfterClearingBlack()
        {
            FakeGame1.Reset();
            var warnings = new List<string>();
            var errors = new List<string>();
            var infos = new List<string>();
            var driver = CreateDriver(() => typeof(FakeGame1), warnings, errors, infos);
            var game = new FakeGame1();

            var suppress = driver.TrySuppressStartupDraw(game);

            Assert.True(suppress);
            Assert.True(game.GraphicsDevice.Cleared);
            Assert.Equal(Color.Black, game.GraphicsDevice.LastColor);
            Assert.Empty(warnings);
            Assert.Empty(errors);
        }

        [Fact]
        public void RestoresOriginalStartupDrawWhenClearFails()
        {
            var warnings = new List<string>();
            var errors = new List<string>();
            var infos = new List<string>();
            var driver = CreateDriver(() => typeof(FakeGame1), warnings, errors, infos);

            var first = driver.TrySuppressStartupDraw(new FakeBadDeviceGame());
            var second = driver.TrySuppressStartupDraw(new FakeBadDeviceGame());

            Assert.False(first);
            Assert.False(second);
            Assert.Single(errors);
            Assert.Contains("Clear(Color)", errors[0]);
            var warning = Assert.Single(warnings);
            Assert.Contains("DrawStartup", warning);
        }

        [Fact]
        public void MissingGame1TypeDisablesStartupDrawSuppression()
        {
            var warnings = new List<string>();
            var errors = new List<string>();
            var infos = new List<string>();
            var driver = CreateDriver(() => null, warnings, errors, infos);

            driver.TryApplySkip(new object());
            var suppress = driver.TrySuppressStartupDraw(new FakeGame1());

            Assert.False(suppress);
        }

        [Fact]
        public void MissingGame1TypeDisablesWithoutThrowing()
        {
            var warnings = new List<string>();
            var errors = new List<string>();
            var infos = new List<string>();
            var driver = CreateDriver(() => null, warnings, errors, infos);

            driver.TryApplySkip(new object());
            driver.TryApplySkip(new object());

            Assert.Single(warnings);
            Assert.Contains("Dust.Game1", warnings[0]);
            Assert.Empty(errors);
        }
    }

    public sealed class IntroSkipperPatchTests
    {
        [Fact]
        public void ModuleImplementsPatchContract()
        {
            Assert.Contains(typeof(IAsherPatchModule), typeof(IntroSkipperPatch).GetInterfaces());
        }

        [Fact]
        public void ResolvesExpectedGame1Members()
        {
            var resolved = IntroSkipperPatch.TryResolveTargets(
                typeof(FakeGame1),
                out var drawStartup,
                out var update,
                out var diagnostic);

            Assert.True(resolved);
            Assert.NotNull(drawStartup);
            Assert.NotNull(update);
            Assert.Equal(typeof(void), drawStartup.ReturnType);
            Assert.Equal(typeof(void), update.ReturnType);
            Assert.Equal(string.Empty, diagnostic);
        }

        [Fact]
        public void MissingUpdateFailsSafely()
        {
            var resolved = IntroSkipperPatch.TryResolveTargets(
                typeof(FakeNoUpdate),
                out var drawStartup,
                out var update,
                out var diagnostic);

            Assert.False(resolved);
            Assert.NotNull(drawStartup);
            Assert.Null(update);
            Assert.Contains("Update", diagnostic);
        }

        [Fact]
        public void MissingDrawStartupFailsSafely()
        {
            var resolved = IntroSkipperPatch.TryResolveTargets(
                typeof(FakeNoDrawStartup),
                out var drawStartup,
                out var update,
                out var diagnostic);

            Assert.False(resolved);
            Assert.Null(drawStartup);
            Assert.NotNull(update);
            Assert.Contains("DrawStartup", diagnostic);
        }

        [Fact]
        public void NullGame1TypeFailsSafely()
        {
            var resolved = IntroSkipperPatch.TryResolveTargets(
                null,
                out _,
                out _,
                out var diagnostic);

            Assert.False(resolved);
            Assert.Contains("Dust.Game1", diagnostic);
        }

        [Fact]
        public void DrawStartupPrefixExistsAndAllowsOriginalDrawWithoutDriver()
        {
            var prefix = typeof(IntroSkipperPatch).GetMethod(
                "DrawStartupPrefix",
                BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);

            Assert.NotNull(prefix);
            Assert.Equal(typeof(bool), prefix!.ReturnType);
            Assert.True((bool)prefix.Invoke(null, new object[] { new FakeGame1() }));
        }
    }
}
