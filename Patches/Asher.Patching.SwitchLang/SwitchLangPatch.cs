using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Web.Script.Serialization;
using Asher.SDK.Logging;
using Asher.SDK.Patching.Core;
using HarmonyLib;

namespace Asher.Patching.SwitchLang
{
    /// <summary>
    /// Forces the game culture selected in the Asher interface. Runs before the game is patched
    /// (PreInit) because Game1.SetResources executes inside Game1.Initialize and reads the system
    /// culture. With the option disabled, or no culture selected, the default behaviour is kept.
    /// </summary>
    public sealed class SwitchLangPatch : BaseAsherPreInitModule
    {
        private const string StringTypesPrefix = "Dust.Strings";
        private const string ConfigFileName = "gameplay.json";

        public override void Execute()
        {
            try
            {
                var config = LoadConfig();

                if (!config.LanguageEnabled)
                {
                    AsherLog.Info("[SwitchLang] Desabilitado na interface; cultura do sistema preservada");
                    return;
                }

                var language = (config.Language ?? string.Empty).Trim();
                if (language.Length == 0 || language.ToLowerInvariant().Contains("system"))
                {
                    AsherLog.Info("[SwitchLang] Nenhum idioma configurado; cultura do sistema preservada");
                    return;
                }

                CultureInfo culture;
                try
                {
                    culture = CultureInfo.GetCultureInfo(language);
                }
                catch (CultureNotFoundException)
                {
                    AsherLog.Warning($"[SwitchLang] Cultura '{language}' nao encontrada; nada foi alterado");
                    return;
                }

                // DefaultThread covers threads created after PreInit; Current covers the game's
                // main thread, where the game's resources and strings are initialized.
                CultureInfo.DefaultThreadCurrentCulture = culture;
                CultureInfo.DefaultThreadCurrentUICulture = culture;
                CultureInfo.CurrentCulture = culture;
                CultureInfo.CurrentUICulture = culture;

                var gameAssembly = GetGameAssembly();
                var setResourcesMethod = gameAssembly
                    ?.GetType("Dust.Game1")
                    ?.GetMethod("SetResources", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);

                if (setResourcesMethod == null)
                {
                    AsherLog.Warning("[SwitchLang] Nao foi possivel encontrar Game1.SetResources");
                    return;
                }

                var harmony = new Harmony("com.asher.switchlang");
                harmony.Patch(setResourcesMethod,
                    prefix: new HarmonyMethod(typeof(SwitchLangPatch), nameof(SkipSetResources)));

                var cultures = ApplyToGameStrings(gameAssembly, culture);

                AsherLog.Info($"[SwitchLang] Cultura '{culture.Name}' aplicada ({cultures} classes de strings)");
            }
            catch (Exception ex)
            {
                AsherLog.Error($"[SwitchLang] Erro ao aplicar patch: {ex.Message}");
            }
        }

        /// <summary>
        /// SetResources would overwrite the culture selected here, so the original is skipped.
        /// </summary>
        private static bool SkipSetResources()
        {
            return false;
        }

        private static int ApplyToGameStrings(Assembly gameAssembly, CultureInfo culture)
        {
            var applied = 0;

            foreach (var type in gameAssembly.GetTypes())
            {
                if (type.FullName == null ||
                    !type.FullName.StartsWith(StringTypesPrefix, StringComparison.Ordinal))
                {
                    continue;
                }

                var cultureProperty = type.GetProperty(
                    "Culture",
                    BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);

                if (cultureProperty == null || !cultureProperty.CanWrite)
                    continue;

                cultureProperty.SetValue(null, culture, null);
                applied++;
            }

            return applied;
        }

        private static Config LoadConfig()
        {
            var path = Path.Combine(
                Asher.SDK.AsherEnvironment.GamePath,
                "Asher", "Mods", "config", ConfigFileName);

            if (!File.Exists(path))
                return new Config();

            try
            {
                var serializer = new JavaScriptSerializer();
                return serializer.Deserialize<Config>(File.ReadAllText(path)) ?? new Config();
            }
            catch (Exception ex)
            {
                AsherLog.Warning($"[SwitchLang] Configuracao invalida em {path}: {ex.Message}");
                return new Config();
            }
        }

        private static Assembly GetGameAssembly()
        {
            return AppDomain.CurrentDomain
                .GetAssemblies()
                .FirstOrDefault(a => a.GetName().Name == "DustAET");
        }

        private sealed class Config
        {
            public bool LanguageEnabled { get; set; }
            public string Language { get; set; }
        }
    }
}
