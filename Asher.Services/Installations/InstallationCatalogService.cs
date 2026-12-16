using Asher.Core;
using Asher.Core.Installations;
using Asher.Core.Models;
using Asher.Core.Platform;
using Asher.Services.Application;
using Asher.Services.Interfaces;

namespace Asher.Services.Installations
{
    /// <summary>
    /// Catalog of registered installations. Detection is read-only; adds/removals/activation are
    /// explicit mutations that persist through <see cref="ISettingsService"/>.
    /// </summary>
    public sealed class InstallationCatalogService : IInstallationCatalogService
    {
        private readonly ISettingsService _settings;
        private readonly IGameFolderService _gameFolders;
        private readonly IGameInstallationService _installations;
        private readonly IPlatformInfo _platform;
        private readonly OperationGate _gate;

        public InstallationCatalogService(
            ISettingsService settings,
            IGameFolderService gameFolders,
            IGameInstallationService installations,
            IPlatformInfo platform,
            OperationGate gate)
        {
            _settings = settings;
            _gameFolders = gameFolders;
            _installations = installations;
            _platform = platform;
            _gate = gate;
        }

        public bool IsBusy => _gate.IsBusy;

        public bool HasAnyInstalledInstallation() =>
            GetInstallations().Any(installation => installation.AsherInstalled);

        public bool HasAnyUsableInstallation() =>
            GetInstallations().Any(installation =>
                installation.Availability == GameInstallationAvailability.Valid);

        public IReadOnlyList<GameInstallationInfo> GetInstallations()
        {
            var settings = _settings.Load();
            var changed = Reconcile(settings);
            var activeRecovered = RecoverInvalidActive(settings);
            if (changed || activeRecovered)
                PersistReconciledState();

            return settings.Installations.Select(installation => CreateInfo(settings, installation)).ToList();
        }

        private void PersistReconciledState()
        {
            // Reads do not wait for mutations, but a read-triggered reconciliation must not save a
            // stale snapshot over a concurrent mutation. When the gate is busy the next read
            // reconciles again; when acquired, reload and merge before saving.
            if (!_gate.TryEnter())
                return;
            try
            {
                var latest = _settings.Load();
                var changed = Reconcile(latest);
                var activeRecovered = RecoverInvalidActive(latest);
                if (changed || activeRecovered)
                    _settings.Save(latest, writeGameplayConfig: activeRecovered);
            }
            finally
            {
                _gate.Exit();
            }
        }

        public IReadOnlyList<GameInstallationInfo> ScanInstallations()
        {
            if (!_gate.TryEnter())
                return GetInstallations();
            try
            {
                var settings = _settings.Load();
                var changed = false;

                foreach (var folder in _gameFolders.DetectGameFolders())
                {
                    if (!folder.IsValid || InstallationCatalog.FindByPath(settings, folder.Path) != null)
                        continue;

                    // Rescan only discovers installations that already have Asher. Vanilla folders are
                    // registered explicitly through the "Install Asher in..." action or the wizard.
                    if (_installations.GetInstallState(folder.Path).State != InstallationState.Installed)
                        continue;

                    var installation = InstallationInspector.Create(folder.Path, folder.Source, _platform);
                    if (!string.IsNullOrWhiteSpace(folder.Version))
                        installation.Version = folder.Version;

                    settings.Installations.Add(installation);
                    changed = true;
                }

                InstallationCatalog.Normalize(settings);
                var stateChanged = Reconcile(settings);
                var activeRecovered = RecoverInvalidActive(settings);
                if (changed || stateChanged || activeRecovered)
                    _settings.Save(settings, writeGameplayConfig: activeRecovered);

                return settings.Installations.Select(installation => CreateInfo(settings, installation)).ToList();
            }
            finally
            {
                _gate.Exit();
            }
        }

        public GameInstallationInfo? GetActiveInstallation() =>
            GetInstallations().FirstOrDefault(installation => installation.IsActive);

        public OperationResult AddInstallation(string folderPath)
        {
            if (!_gate.TryEnter())
                return OperationResult.Failed("Another installation operation is already running.");

            try
            {
                if (string.IsNullOrWhiteSpace(folderPath))
                    return OperationResult.Failed("A game folder path is required.");

                var settings = _settings.Load();
                var existing = InstallationCatalog.FindByPath(settings, folderPath);
                var availability = InstallationInspector.GetAvailability(folderPath, _platform);
                var unusable = availability is GameInstallationAvailability.Unavailable or GameInstallationAvailability.Invalid
                               || (existing == null && availability != GameInstallationAvailability.Valid);
                if (unusable)
                    return OperationResult.Failed(DescribeAvailability(availability));

                if (existing != null)
                {
                    Activate(settings, existing);
                    InstallationCatalog.Normalize(settings);
                    _settings.Save(settings);
                    return OperationResult.Succeeded();
                }

                var hadActive = !string.IsNullOrWhiteSpace(settings.ActiveInstallationId);
                var installation = InstallationInspector.Create(folderPath, "Manual", _platform);
                settings.Installations.Add(installation);
                if (!hadActive)
                    Activate(settings, installation);
                InstallationCatalog.Normalize(settings);
                _settings.Save(settings);
                return OperationResult.Succeeded();
            }
            finally
            {
                _gate.Exit();
            }
        }

        public OperationResult RemoveInstallation(string installationId)
        {
            if (!_gate.TryEnter())
                return OperationResult.Failed("Another installation operation is already running.");

            try
            {
                var settings = _settings.Load();
                var installation = settings.Installations.FirstOrDefault(i => i.Id == installationId);
                if (installation == null)
                    return OperationResult.Failed("Installation not found.");

                settings.Installations.Remove(installation);
                if (settings.ActiveInstallationId == installationId)
                {
                    var next = settings.Installations.FirstOrDefault(i => _installations.IsInstalled(i.Path))
                               ?? settings.Installations.FirstOrDefault(i =>
                                   InstallationInspector.GetAvailability(i.Path, _platform) == GameInstallationAvailability.Valid);
                    if (next != null)
                        Activate(settings, next);
                    else
                        ClearActive(settings);
                }

                InstallationCatalog.Normalize(settings);
                _settings.Save(settings);
                return OperationResult.Succeeded();
            }
            finally
            {
                _gate.Exit();
            }
        }

        public OperationResult RemoveInstallationForCleanup(string installationId, out bool catalogEmpty)
        {
            var settings = _settings.Load();
            var installation = settings.Installations.FirstOrDefault(i => i.Id == installationId);
            if (installation != null)
            {
                settings.Installations.Remove(installation);
                var comparer = InstallationCatalog.GetComparer(_platform.Kind);
                settings.StagingProfiles?.RemoveAll(
                    p => string.Equals(p.SourceInstallationId, installationId, StringComparison.Ordinal)
                         || InstallationCatalog.PathsEqual(p.SourcePath, installation.Path, comparer));
                if (settings.ActiveInstallationId == installationId)
                {
                    var next = settings.Installations.FirstOrDefault(i => _installations.IsInstalled(i.Path))
                               ?? settings.Installations.FirstOrDefault(i =>
                                   InstallationInspector.GetAvailability(i.Path, _platform) == GameInstallationAvailability.Valid);
                    if (next != null)
                        Activate(settings, next);
                    else
                        ClearActive(settings);
                }

                InstallationCatalog.Normalize(settings);
            }

            settings.PendingUninstalls?.RemoveAll(
                p => string.Equals(p.InstallationId, installationId, StringComparison.Ordinal));
            catalogEmpty = settings.Installations.Count == 0;
            if (!catalogEmpty)
                _settings.Save(settings, writeGameplayConfig: false);
            return OperationResult.Succeeded();
        }

        public OperationResult SetActiveInstallation(string installationId)
        {
            if (!_gate.TryEnter())
                return OperationResult.Failed("Cannot change the active installation while an operation is running.");

            try
            {
                var settings = _settings.Load();
                var installation = settings.Installations.FirstOrDefault(i => i.Id == installationId);
                if (installation == null)
                    return OperationResult.Failed("Installation not found.");

                var availability = InstallationInspector.GetAvailability(installation.Path, _platform);
                if (availability is GameInstallationAvailability.Unavailable or GameInstallationAvailability.Invalid)
                    return OperationResult.Failed(DescribeAvailability(availability));

                Activate(settings, installation);
                InstallationCatalog.Normalize(settings);
                _settings.Save(settings);
                return OperationResult.Succeeded();
            }
            finally
            {
                _gate.Exit();
            }
        }

        public OperationResult MarkInstalled(string folderPath, string gameVersion)
        {
            var settings = _settings.Load();
            InstallationCatalog.MarkInstalled(settings, folderPath, gameVersion, _platform);
            _settings.Save(settings);
            return OperationResult.Succeeded();
        }

        public OperationResult MarkUninstalled(string folderPath)
        {
            var settings = _settings.Load();
            InstallationCatalog.MarkUninstalled(settings, folderPath);
            _settings.Save(settings);
            return OperationResult.Succeeded();
        }

        private void Activate(AsherSettings settings, GameInstallation installation)
        {
            settings.ActiveInstallationId = installation.Id;
            settings.GameFolderPath = installation.Path;

            var state = _installations.GetInstallState(installation.Path);
            settings.IsInstalled = state.State == InstallationState.Installed;
            settings.GameVersion = installation.Version;
            if (settings.IsInstalled && settings.InstallationDate == null)
                settings.InstallationDate = DateTime.Now;
        }

        private static void ClearActive(AsherSettings settings)
        {
            settings.ActiveInstallationId = string.Empty;
            settings.GameFolderPath = string.Empty;
            settings.IsInstalled = false;
            settings.GameVersion = string.Empty;
            settings.InstallationDate = null;
        }

        private GameInstallationInfo CreateInfo(AsherSettings settings, GameInstallation installation)
        {
            var availability = InstallationInspector.GetAvailability(installation.Path, _platform);
            var state = availability == GameInstallationAvailability.Unavailable
                ? new InstallStateInfo()
                : _installations.GetInstallState(installation.Path);

            return new GameInstallationInfo
            {
                Installation = installation,
                IsActive = installation.Id == settings.ActiveInstallationId,
                Availability = availability,
                AsherInstalled = state.State == InstallationState.Installed,
                CanUninstall = state.CanUninstall,
                CanRestore = state.CanRestore
            };
        }

        /// <summary>
        /// Updates the persisted per-installation Asher state from disk. Persists only when a
        /// value actually changed, so reconciliation cannot oscillate or lose other state.
        /// </summary>
        private bool Reconcile(AsherSettings settings)
        {
            var changed = false;

            foreach (var installation in settings.Installations)
            {
                var state = _installations.GetInstallState(installation.Path);
                var text = state.State switch
                {
                    InstallationState.Installed => "installed",
                    InstallationState.Partial => "partial",
                    _ => "notInstalled"
                };

                var version = InstallationInspector.DetectAsherVersion(installation.Path);

                if (!string.Equals(installation.AsherState, text, StringComparison.Ordinal))
                {
                    installation.AsherState = text;
                    changed = true;
                }

                if (!string.Equals(installation.AsherVersion, version, StringComparison.Ordinal))
                {
                    installation.AsherVersion = version;
                    changed = true;
                }
            }

            return changed;
        }

        /// <summary>
        /// If the persisted active entry is no longer a valid game folder (missing, incomplete or
        /// invalid) and another registration is valid, select the first valid registration in
        /// catalog order. Incomplete/invalid entries are never selected automatically; when no
        /// valid fallback exists the previous selection is left untouched.
        /// </summary>
        private bool RecoverInvalidActive(AsherSettings settings)
        {
            if (settings.Installations.Count == 0)
                return false;

            var active = settings.Installations.FirstOrDefault(i => i.Id == settings.ActiveInstallationId);
            if (active != null
                && InstallationInspector.GetAvailability(active.Path, _platform) == GameInstallationAvailability.Valid)
            {
                return false;
            }

            var validCandidates = settings.Installations
                .Where(i => !string.Equals(i.Id, active?.Id, StringComparison.Ordinal)
                            && InstallationInspector.GetAvailability(i.Path, _platform) == GameInstallationAvailability.Valid)
                .ToList();
            var fallback = validCandidates.FirstOrDefault(i => _installations.IsInstalled(i.Path))
                           ?? validCandidates.FirstOrDefault();
            if (fallback == null)
                return false;

            Activate(settings, fallback);
            return true;
        }

        private static string DescribeAvailability(GameInstallationAvailability availability) =>
            availability switch
            {
                GameInstallationAvailability.Unavailable => "The folder no longer exists.",
                GameInstallationAvailability.Incomplete => "The folder is missing the game executable.",
                GameInstallationAvailability.Invalid => "The folder does not contain a Dust installation.",
                _ => "The installation is not usable."
            };
    }
}

