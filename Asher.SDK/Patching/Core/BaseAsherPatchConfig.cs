using Asher.SDK.Logging;
using Asher.SDK.Patching;
using System;
using System.Reflection;

namespace Asher.SDK.Patching.Core
{
    /// <summary>
    /// Base class for PreInit modules that configure a patch through reflection.
    /// </summary>
    /// <typeparam name="TPatch">
    /// Patch type. It must expose a public static <c>Enabled</c> property of type <see cref="bool"/>.
    /// </typeparam>
    /// <remarks>
    /// Configuration sets the static <c>Enabled</c> property of <typeparamref name="TPatch"/> to the result of
    /// <see cref="ShouldEnable"/> and calls <see cref="OnEnabled"/> or <see cref="OnDisabled"/>.
    /// If the property does not exist, the error is logged and no change is made.
    /// </remarks>
    public abstract class BaseAsherPatchConfig<TPatch> : IAsherPreInitModule where TPatch : class
    {
        /// <summary>
        /// Patch name. Defaults to the <see cref="AsherModAttribute.DisplayName"/> of the patch type's assembly.
        /// </summary>
        protected virtual string PatchName => AsherModMetadata.GetDisplayName(typeof(TPatch));

        /// <summary>
        /// Prefix used in log messages, formed from the patch name without spaces in brackets.
        /// </summary>
        protected virtual string LogTag => $"[{PatchName.Replace(" ", "")}]";

        /// <summary>
        /// PreInit module name shown in the load log, in the form <c>{PatchName} Config</c>.
        /// </summary>
        public string Name => $"{PatchName} Config";

        /// <summary>
        /// Determines the value assigned to the patch's <c>Enabled</c> property.
        /// The default implementation returns <see langword="true"/>.
        /// </summary>
        /// <returns><see langword="true"/> to enable the patch; <see langword="false"/> to disable it.</returns>
        protected virtual bool ShouldEnable()
        {
            // Por padrão, sempre habilita
            return true;
        }

        /// <summary>
        /// Message written when the patch is enabled.
        /// </summary>
        protected virtual string EnabledMessage => $"{PatchName} será habilitado";

        /// <summary>
        /// Message written when the patch is disabled.
        /// </summary>
        protected virtual string DisabledMessage => $"{PatchName} está desabilitado";

        /// <summary>
        /// Runs configuration: reads <see cref="ShouldEnable"/>, finds the public static <c>Enabled</c> property
        /// of <typeparamref name="TPatch"/> and assigns the result. Then calls <see cref="OnEnabled"/> or
        /// <see cref="OnDisabled"/> according to the result.
        /// </summary>
        /// <remarks>
        /// Exceptions during configuration are logged and not rethrown.
        /// </remarks>
        public void Execute()
        {
            try
            {
                bool shouldEnable = ShouldEnable();

                // Usa reflection para definir a propriedade Enabled estática
                var enabledProperty = typeof(TPatch).GetProperty("Enabled",
                    BindingFlags.Public | BindingFlags.Static);

                if (enabledProperty == null)
                {
                    AsherLog.Error($"{LogTag} Propriedade 'Enabled' não encontrada em {typeof(TPatch).Name}");
                    return;
                }

                enabledProperty.SetValue(null, shouldEnable);

                // Log apropriado
                if (shouldEnable)
                {
                    AsherLog.Info($"{LogTag} {EnabledMessage}");
                    OnEnabled();
                }
                else
                {
                    AsherLog.Info($"{LogTag} {DisabledMessage}");
                    OnDisabled();
                }
            }
            catch (Exception ex)
            {
                AsherLog.Error($"{LogTag} Erro ao configurar patch: {ex.Message}");
            }
        }

        /// <summary>
        /// Called after the patch is enabled and <c>Enabled</c> is set to <see langword="true"/>.
        /// </summary>
        protected virtual void OnEnabled() { }

        /// <summary>
        /// Called after the patch is disabled and <c>Enabled</c> is set to <see langword="false"/>.
        /// </summary>
        protected virtual void OnDisabled() { }
    }
}