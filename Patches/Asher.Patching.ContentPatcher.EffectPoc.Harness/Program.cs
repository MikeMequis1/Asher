using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using Asher.ContentPatcher.EffectPoc;
using Microsoft.Xna.Framework.Graphics;

namespace Asher.Patching.ContentPatcher.EffectPoc.Harness
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            var effectPath = GetArg(args, "--effect")
                             ?? Path.Combine(Path.GetTempPath(), "filter_poc.fxo");
            var originalPath = GetArg(args, "--original");
            var target = GetArg(args, "--target") ?? "shaders/filter";
            var profile = ParseProfile(GetArg(args, "--profile"));
            if (profile == null)
            {
                Console.WriteLine("profile=invalid");
                return 1;
            }

            var contract = EffectTargetContract.For(target);
            if (contract == null)
            {
                Console.WriteLine("target_contract=missing");
                return 1;
            }

            if (!File.Exists(effectPath))
            {
                Console.WriteLine("effect_missing=" + effectPath);
                return 1;
            }

            try
            {
                using var form = CreateHiddenForm();
                form.Show();
                Application.DoEvents();

                using var device = CreateDevice(form, profile.Value);
                Console.WriteLine("device=ok profile=" + device.GraphicsProfile);

                if (!string.IsNullOrWhiteSpace(originalPath) && File.Exists(originalPath))
                    CheckOriginal(device, originalPath!, contract);

                var bytes = File.ReadAllBytes(effectPath);
                try
                {
                    using var effect = new Effect(device, bytes);
                    var metadata = HarnessEffectMetadata.From(effect);
                    PrintMetadata("replacement", metadata);
                    var validation = EffectContractValidator.Validate(contract, metadata);
                    Console.WriteLine(
                        "replacement_contract=" + validation.IsValid +
                        (validation.Error != null ? " (" + validation.Error + ")" : string.Empty));

                    CheckInvalidBytes(device);
                    return validation.IsValid ? 0 : 1;
                }
                catch (Exception ex)
                {
                    Console.WriteLine(
                        "replacement_load=rejected (" + ex.GetType().Name + ": " + ex.Message + ")");
                    CheckInvalidBytes(device);
                    return 1;
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("harness_failed=" + ex);
                return 2;
            }
        }

        private static string? GetArg(string[] args, string name)
        {
            for (var i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase))
                    return args[i + 1];
            }

            return null;
        }

        private static Form CreateHiddenForm() => new Form
        {
            Text = "Asher Effect PoC Harness",
            FormBorderStyle = FormBorderStyle.None,
            ShowInTaskbar = false,
            StartPosition = FormStartPosition.Manual,
            Location = new Point(-32000, -32000),
            Size = new Size(1, 1)
        };

        private static GraphicsProfile? ParseProfile(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return GraphicsProfile.HiDef;

            if (string.Equals(value, "reach", StringComparison.OrdinalIgnoreCase))
                return GraphicsProfile.Reach;

            if (string.Equals(value, "hidef", StringComparison.OrdinalIgnoreCase))
                return GraphicsProfile.HiDef;

            return null;
        }

        private static GraphicsDevice CreateDevice(Form form, GraphicsProfile profile)
        {
            var parameters = new PresentationParameters
            {
                BackBufferFormat = SurfaceFormat.Color,
                BackBufferWidth = 1,
                BackBufferHeight = 1,
                DepthStencilFormat = DepthFormat.None,
                DeviceWindowHandle = form.Handle,
                IsFullScreen = false,
                MultiSampleCount = 0,
                PresentationInterval = PresentInterval.Immediate,
                RenderTargetUsage = RenderTargetUsage.DiscardContents
            };

            return new GraphicsDevice(GraphicsAdapter.DefaultAdapter, profile, parameters);
        }

        private static void CheckOriginal(
            GraphicsDevice device,
            string xnbPath,
            EffectTargetContract contract)
        {
            var root = Path.Combine(
                Path.GetTempPath(),
                "asher-effect-poc-original-" + Guid.NewGuid().ToString("N"));

            try
            {
                var shaderDir = Path.Combine(root, "Content", "shaders");
                Directory.CreateDirectory(shaderDir);
                File.Copy(xnbPath, Path.Combine(shaderDir, "filter.xnb"), true);

                var services = new DeviceServices(device);
                using var manager = new Microsoft.Xna.Framework.Content.ContentManager(
                    services,
                    Path.Combine(root, "Content"));

                var original = manager.Load<Effect>("shaders/filter");
                var metadata = HarnessEffectMetadata.From(original);
                PrintMetadata("original", metadata);
                var validation = EffectContractValidator.Validate(contract, metadata);
                Console.WriteLine(
                    "original_contract=" + validation.IsValid +
                    (validation.Error != null ? " (" + validation.Error + ")" : string.Empty));
            }
            finally
            {
                try { Directory.Delete(root, true); } catch { }
            }
        }

        private static void CheckInvalidBytes(GraphicsDevice device)
        {
            try
            {
                using var invalid = new Effect(device, new byte[] { 1, 2, 3, 4 });
                Console.WriteLine("invalid_bytes=accepted");
            }
            catch (Exception ex)
            {
                Console.WriteLine("invalid_bytes=rejected (" + ex.GetType().Name + ")");
            }
        }

        private static void PrintMetadata(string label, IEffectMetadata metadata)
        {
            Console.WriteLine(label + "_parameters=" + string.Join(",", metadata.ParameterNames));
            Console.WriteLine(
                label + "_techniques=" + metadata.TechniqueCount +
                " passes=" + metadata.CurrentTechniquePassCount);
        }

        private sealed class DeviceServices : IServiceProvider, IGraphicsDeviceService
        {
            public DeviceServices(GraphicsDevice device)
            {
                GraphicsDevice = device;
            }

            public GraphicsDevice GraphicsDevice { get; }

            public event EventHandler<EventArgs>? DeviceCreated { add { } remove { } }
            public event EventHandler<EventArgs>? DeviceDisposing { add { } remove { } }
            public event EventHandler<EventArgs>? DeviceResetting { add { } remove { } }
            public event EventHandler<EventArgs>? DeviceReset { add { } remove { } }

            public object? GetService(Type serviceType) =>
                serviceType == typeof(IGraphicsDeviceService) || serviceType == typeof(GraphicsDevice)
                    ? this
                    : null;
        }
    }
}

