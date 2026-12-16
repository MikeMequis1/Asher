using System.Text.Json;
using System.Text.Json.Serialization;

namespace Asher.Host.Jsonl
{
    internal static class JsonlProtocol
    {
        public static readonly JsonSerializerOptions SerializerOptions = new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
        };

        public static class ErrorCodes
        {
            public const string InvalidRequest = "invalid_request";
            public const string UnknownMethod = "unknown_method";
            public const string ApplicationError = "application_error";
            public const string Cancelled = "cancelled";
            public const string NotFound = "not_found";
            public const string InternalError = "internal_error";
        }

        public static class Methods
        {
            public const string GetSettings = "getSettings";
            public const string GetManagerLogDirectory = "getManagerLogDirectory";
            public const string SaveSettings = "saveSettings";
            public const string ValidateFullscreenShortcut = "validateFullscreenShortcut";
            public const string GetApplicationMode = "getApplicationMode";
            public const string GetPlatformInfo = "getPlatformInfo";
            public const string DetectGameFolder = "detectGameFolder";
            public const string GetGameFolderInfo = "getGameFolderInfo";
            public const string GetInstallations = "listInstallations";
            public const string ScanInstallations = "scanInstallations";
            public const string AddInstallation = "addInstallation";
            public const string RemoveInstallation = "removeInstallation";
            public const string SetActiveInstallation = "setActiveInstallation";
            public const string ResolveGameFolderPath = "resolveGameFolderPath";
            public const string IsGameInstalled = "isGameInstalled";
            public const string HasRestorableBackup = "hasRestorableBackup";
            public const string GetInstallState = "getInstallState";
            public const string GetStagingProfiles = "listStagingProfiles";
            public const string CanCreateStaging = "canCreateStaging";
            public const string CreateStaging = "createStaging";
            public const string ValidateStaging = "validateStaging";
            public const string RebuildStaging = "rebuildStaging";
            public const string RefreshStaging = "refreshStaging";
            public const string RemoveStaging = "removeStaging";
            public const string LaunchStaging = "launchStaging";
            public const string ResolveStagingFolder = "resolveStagingFolder";
            public const string GetMods = "getMods";
            public const string SetModEnabled = "setModEnabled";
            public const string GetContentPatcherState = "getContentPatcherState";
            public const string GetContentReplacements = "getContentReplacements";
            public const string AddContentReplacement = "addContentReplacement";
            public const string UpdateContentReplacement = "updateContentReplacement";
            public const string RemoveContentReplacement = "removeContentReplacement";
            public const string SetContentReplacementEnabled = "setContentReplacementEnabled";
            public const string GetMusicReplacerState = "getMusicReplacerState";
            public const string ImportMusicReplacement = "importMusicReplacement";
            public const string RemoveMusicReplacement = "removeMusicReplacement";
            public const string SetMusicReplacementGain = "setMusicReplacementGain";
            public const string InspectMusicFile = "inspectMusicFile";
            // Legacy method names remain accepted during upgrades.
            public const string LegacyGetAudioManagerState = "getAudioManagerState";
            public const string LegacyImportAudioReplacement = "importAudioReplacement";
            public const string LegacyRemoveAudioReplacement = "removeAudioReplacement";
            public const string LegacySetAudioReplacementGain = "setAudioReplacementGain";
            public const string LegacyInspectAudioFile = "inspectAudioFile";
            public const string Install = "install";
            public const string Uninstall = "uninstall";
            public const string ListPendingUninstalls = "listPendingUninstalls";
            public const string RetryCompleteUninstall = "retryCompleteUninstall";
            public const string LaunchGame = "launchGame";
            public const string MarkInstalled = "markInstalled";
            public const string MarkUninstalled = "markUninstalled";
            public const string Cancel = "cancel";
            public const string Shutdown = "shutdown";
        }
    }
}


