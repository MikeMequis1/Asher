# Multi-Installation Management

Asher can keep several Dust: An Elysian Tail installations registered and uses exactly one
active installation for launch, patches, Content Patcher and gameplay configuration.

## Model

`Asher.Core.Models.GameInstallation` is persisted in `settings.json`:

| Field | Meaning |
|-------|---------|
| `Id` | Stable identifier (GUID, or a deterministic `legacy-*` id created by migration) |
| `DisplayName` | Folder name shown in the UI |
| `Path` | Absolute, normalized folder path |
| `Distribution` | `Steam`, `GOG`, `Humble` or `Unknown` |
| `Version` | Executable file version when readable |
| `AsherState` | Reconciled per-installation Asher state: `installed`, `partial`, `notInstalled` |
| `AsherVersion` | Installed `Asher.Runtime.dll` file version, when readable |
| `AddedAtUtc` | Registration time |

Availability is derived from disk on every read, never stored:

| State | Condition |
|-------|-----------|
| `Valid` | Folder exists and contains the game executable |
| `Incomplete` | Folder exists with an Asher marker but no game executable |
| `Unavailable` | Registered folder no longer exists |
| `Invalid` | Folder exists but does not look like a Dust installation |

`AsherSettings.Installations` holds the list and `ActiveInstallationId` the selection. The legacy
`GameFolderPath` remains and mirrors the active installation for compatibility. `Load()` runs
`InstallationCatalog.Normalize`, which migrates an old single path into a catalog entry, drops empty
and duplicate paths, generates missing ids and recovers a missing active id without deleting
unavailable entries.

`AsherState`/`AsherVersion` are persisted per entry and reconciled from disk by
`InstallationCatalogService` whenever installations are read, scanned or marked installed/uninstalled.
`installed` requires the executable marker and managed runtime; `partial` covers marker/runtime
residue; `notInstalled` covers vanilla and unavailable folders. Reconciliation only writes when a
value changed, and an unavailable folder never stays `installed` merely because it was persisted
that way. The global `IsInstalled` field remains a legacy mirror of the active installation.

## Detection

`IGameFolderDiscovery` enumerates every match per source: Steam (fixed roots and
`libraryfolders.vdf` libraries), GOG (`GOG Games` and `Games\GOGGames` roots), Humble, already
Asher-installed folders and the bounded search. Store folder names include the hyphenated
`Dust - An Elysian Tail` used by GOG installs. `GameFolderService.DetectGameFolders` normalizes and
deduplicates paths, keeping invalid folders so the UI can report them. `InstallationInspector`
classifies availability and detects the distribution from `steam_api.dll` / `SteamWrapped.dll`
(Steam), `goggame-*.info` (GOG) and Humble Bundle folder names.

A rescan adds newly found **Asher-installed** installations and updates nothing else; vanilla folders
are registered explicitly through "Install Asher in..." or the setup wizard. A registered path stays
listed even when Asher is not installed there; a missing path stays registered as `Unavailable`
until its registration is removed.

Safe uninstall (`UninstallAsync`) removes Asher from that folder, restores the original executable
and marks the entry `AsherState=notInstalled`, but keeps the registration, distribution, path and
metadata. Full removal (`removeInstallation`) deletes only that catalog entry; the game folder,
saves, backups and logs are never touched. The next usable entry becomes active, or the selection
is cleared when none remains.

The setup wizard registers the chosen folder through `addInstallation` (which also selects an
existing registration), not through `saveSettings`. The legacy `saveSettings.gameFolderPath` field
is a compatibility mirror only and never changes the active installation.

## Selection and execution

`InstallationCatalogService` owns list/scan/add/remove/activate and persists through the existing
settings file. `GameLaunchService` resolves the active installation and refuses to launch when that
installation does not have Asher installed; it does not silently fall back to another detected
installation. With no catalog entry (legacy file that has not been saved yet), the previous
single-installation resolution is preserved.

The UI lives in Settings ("Game installations" card) and shows the active installation on Home.
Each item shows `name (distribution)`, availability, Asher state, path and the active marker; the
executable and Asher versions are intentionally not shown. Available actions follow the real state:

| State | Actions |
|---|---|
| Valid + Asher installed | Safe uninstall |
| Valid + Asher not installed | Reinstall Asher, Uninstall completely (registration only) |
| Incomplete | Reinstall Asher, Remove registration |
| Invalid / unavailable | Remove registration |

Home also offers a "New installation" card that opens the folder picker and the setup flow for a
different game folder. The Settings action is labeled "Install Asher in...": it validates the
folder, reuses an existing registration instead of duplicating it, and continues to setup when the
folder is not managed yet. New JSONL methods: `listInstallations`, `scanInstallations`,
`addInstallation`, `removeInstallation`, `setActiveInstallation`, `validateFullscreenShortcut`.
`markUninstalled` accepts an optional `gameFolderPath`.

Application mode and navigation distinguish two facts:

- **A valid installation is registered:** keeps the manager UI and Settings available, even when
  Asher is not installed in it (for example after a safe uninstall).
- **Asher installed on the active installation:** enables launch and uninstall; a vanilla active
  installation shows a per-installation "Install Asher" action instead of restarting the first-run
  wizard.

The first-run wizard is shown only when no valid installation is registered. Selecting a vanilla
installation while another has Asher stays in the manager; removing the last registration returns to
the wizard.

## Isolation

Backups, temporary preparation files, the renamed executable, runtime files, logs, Content Patcher
assets and gameplay config are all stored under each installation's own folder. Every mutating
operation receives an explicit path captured at request start; no operation re-reads the active path
mid-way.

`OperationGate` is a single slot shared by install/uninstall and the catalog service:

- only one install/uninstall can run at a time;
- add/remove/activate are refused while an install/uninstall holds the slot;
- removing the active registration selects the next usable registration, or clears the selection
  when none remains;
- a safe uninstall keeps the active selection and the registration as `notInstalled`;
- the UI lists every registered installation, including ones without Asher, and identifies the
  active one independently of its Asher state.

## Staging profiles

Staging copies are derived from GOG installations and stored separately from the installation
catalog. Each profile has its own id, user-facing name, working copy and saves. Several profiles can
exist for the same installation; the newest creation becomes the active profile, and removing the
active profile promotes the newest remaining one.

`AsherSettings.StagingRootPath` is the default folder for new profiles (empty = app-data
`Staging`). A profile remembers the absolute root it was created in, so changing the default never
moves existing copies. Create/rebuild/remove run through the same staging service and continue to
require explicit confirmation and save preservation. The UI lists every profile per installation
and shows a spinner while a staging operation is running.

### Staging decision (2.2.0)

**Decision: keep.** Persistent staging profiles solve a problem GOG detection does not: they provide
a disposable working copy of a GOG installation with its own `saves/` directory, source/hash
fingerprint and integrity validation, while leaving the original installation untouched. Staging is
therefore an isolated validation/execution copy, not another installation registration. Removing a
profile is guarded by explicit confirmation, `preserveSaves=true`, an active-session check and path
containment; saves are exported under the staging root before the copy is deleted. Backup/restore
and install/uninstall remain in `GameInstallationService`; Staging does not weaken or replace them.
The staging service has its own operation lock (not the catalog's `OperationGate`), so staging
operations cannot race the active catalog selection, while the Host smoke fixtures use `--data-dir`
only to isolate test state from the user's real `%APPDATA%` settings.

The separate `Asher.Runtime.Staging` launcher hook (`staging.cfg` + `allow_runtime_launch`) is
development/validation-only and remains explicitly gated off by default. It is not required for the
product staging UI and must not be enabled on real installations. The GOG requirement remains a
compatibility limit of this version; supporting another store requires its own isolation proof
(Steam cloud/account state is not isolated by a local save copy).

## Configuration scope

| Setting | Scope | Persistence | Consumer |
|---|---|---|---|
| `Language`, `Theme`, `FirstRun`, update/auto-launch flags | Global user preference | `settings.json` | Electron; Host settings |
| `GameLanguage`, `GameLanguageEnabled`, `FullscreenShortcut*` | Global user preference, mirrored per active installation | `settings.json` → `<game>/Asher/Mods/config/gameplay.json` | Language Switcher / Fullscreen Switch mods |
| `Installations`, `ActiveInstallationId` | Catalog | `settings.json` | Catalog service, launch, services |
| `StagingRootPath`, `StagingProfiles` | Global default + derived copies | `settings.json` | Staging service |
| `GameFolderPath`, `IsInstalled`, `InstallationDate`, `GameVersion` | Legacy mirror of the active installation | `settings.json` | Compatibility only; `saveSettings.gameFolderPath` never selects |
| `content.json` + `assets/` | Per installation | `<game>/Asher/patches/` | ContentPatcher v1 runtime |
| `content-v2.json` + `assets/` (opt-in) | Per installation | `<game>/Asher/patches/`; manual-file, not edited by manager | ContentPatcher v2 runtime (Texture2D/Song/Effect) |
| ContentPatcher entries | Per installation | `content.json` `Changes[]`; edit via `updateContentReplacement` | ContentPatcher runtime |
| Mod files and `disabled/` | Per installation | `<game>/Asher/Mods/` | Runtime mod loader |
| Logs, backup, install markers, runtime DLLs | Per installation | `<game>/Asher/`, `<game>/DustAET.real.exe` | Runtime, launcher, recovery |

There is no per-installation override for user preferences. Switching installations does not copy
or rewrite another installation's gameplay config: writes are guarded by
`AsherPaths.IsAsherInstalledIn` and only target the active installation's path.

## Tests

`Asher.Services.Tests` covers migration, deduplication, multi detection (Steam + GOG), manual add,
invalid and missing paths, active recovery and selection, persistence round-trip, operation-gate
contention, and per-installation backup/restore isolation using temporary directories.

## Limitations

- A second hard-linked path to the same executable is not detected as the same installation;
  directory symlinks/junctions are resolved best-effort.
- Availability is read from disk and may change while the manager is open; the UI refreshes on
  rescan and state changes.
- Installing and uninstalling still require real-game validation outside automated tests.
