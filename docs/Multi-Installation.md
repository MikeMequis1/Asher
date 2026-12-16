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

Safe uninstall (`UninstallAsync`, `complete: false`) removes Asher runtime/default mods, Content
Patcher manifests/assets and Music Replacer config/assets from that folder, restores the original
executable and marks the entry `AsherState=notInstalled`, but keeps the registration, distribution,
path, metadata, user mods, gameplay config, backups, logs and staging profiles.

Complete uninstall (`UninstallAsync` with `complete: true`, or the UI action "Uninstall completely")
is a persisted transactional operation targeting an immutable `installationId` + folder path:

1. it captures the target and creates a persisted `PendingCompleteUninstall` operation
   (`uninstalling`) before any destructive work;
2. it restores the original executable/config and removes the game-folder artifacts (`<game>/Asher`,
   legacy `Asher.App` / `Asher.Backup` / root `patches`, and `Uninstall-Asher.cmd` / `.ps1`);
3. it removes only staging profile directories whose `SourceInstallationId` (or source path) belongs
   to the target installation, including profiles created under custom staging roots;
4. only when no other installation registration remains, it runs the conservative global cleanup of
   settings/catalog, local staging data and Electron `userData`; Electron's `userData` directory is
   scheduled for deletion after the manager exits;
5. only after every mandatory step succeeded it removes the catalog entry, the target's staging
   profile metadata and the pending operation.

If any step fails (locked staging file, locked settings/local data, restore failure):
the registration, active selection, staging metadata and pending operation are preserved; the
operation becomes `cleanup_failed` with the failed stage, removed items, remaining items and error;
the UI opens the failure details and keeps a "Retry complete uninstall" action on the installation.
`retryCompleteUninstall({ operationId })` resumes the exact captured target and installation id even
if another installation became active in the meantime; a retry is never redirected to the active
installation. An operation left in `uninstalling` after an unexpected exit is normalized to
`cleanup_failed` (`interrupted`) on the next `listPendingUninstalls`/UI load when the gate is free.

The conventional registration removal (`removeInstallation`) is intentionally different: it
deletes only the catalog entry and preserves the game folder, staging profile metadata and
directories; removing the target's staging data is a complete-uninstall responsibility. The next
usable entry becomes active after removal, or the selection is cleared when none remains.

On Windows the standalone `Uninstall-Asher.cmd` helper is scoped to the installation that generated
it: it embeds the canonical game folder and a deterministic installation key, refuses to run from a
different folder, validates every target with path-containment/safety checks, restores the game and
removes only that folder's Asher artifacts and its own staging profile roots. It reads all
available catalog copies and removes shared settings/catalog/staging/Electron data only when the
catalog is readable, consistent and proves this is the only managed installation and all scoped
cleanup succeeded; otherwise it preserves shared data conservatively (including when the target's
record was already removed or the catalog is inconsistent). It stops Asher manager/host/launcher
processes first - including the dev `electron.exe` manager - so an open manager cannot keep
`asher-electron` locked or recreate `AsherLogs`, preserves game saves, and reports any file it could
not remove instead of succeeding silently.

The global cleanup policy (`ApplicationDataCleanup.CleanAll`) is conservative: staging profile
cleanup runs first, then shared local/staging data is deleted, and settings/catalog files are deleted
last. A failure in any earlier mandatory step aborts before deleting settings/catalog, leaving the
references needed for retry. Unrelated files in shared roots are preserved.

The setup wizard registers the chosen folder through `addInstallation` (which also selects an
existing registration), not through `saveSettings`. The legacy `saveSettings.gameFolderPath` field
is a compatibility mirror only and never changes the active installation.

## Selection and execution

`InstallationCatalogService` owns list/scan/add/remove/activate and persists through the existing
settings file. On every read it reconciles persisted Asher state from disk and applies the active
fallback policy: an active entry is valid only when its folder exists **and** the expected game
executable is present (`GameInstallationAvailability.Valid`). If the active folder is missing,
incomplete or invalid and another registered entry is valid, the first valid entry with Asher
installed is selected, otherwise the first valid entry in catalog order. Incomplete/invalid
directories are never auto-selected; if no valid fallback exists the previous selection is kept and
the UI reports it as unavailable/incomplete. The legacy `GameFolderPath` mirror is never trusted over
the validated catalog, and `GameFolderService.DetectGameFolder` ignores an existing-but-invalid
legacy path.

`GameLaunchService` resolves the active installation and refuses to launch when that installation
does not have Asher installed; it does not silently fall back to another detected installation.
With no catalog entry (legacy file that has not been saved yet), the previous single-installation
resolution is preserved. `launchGame` always starts the active original installation; staging launch
is explicit through `launchStaging(stagingId)` from a staging listing.

The UI lives in Settings ("Game installations" card) and shows the active installation on Home.
Each item shows `name (distribution)`, availability, Asher state, path and the active marker; the
executable and Asher versions are intentionally not shown. Available actions follow the real state:

| State | Actions |
|---|---|
| Valid + Asher installed | Safe uninstall, Uninstall completely |
| Valid + Asher not installed | Reinstall Asher, Uninstall completely |
| Incomplete | Reinstall Asher, Remove registration |
| Invalid / unavailable | Remove registration |

Home also offers a "New installation" card that opens the folder picker and the setup flow for a
different game folder. The Settings action is labeled "Install Asher in...": it validates the
folder, reuses an existing registration instead of duplicating it, and continues to setup when the
folder is not managed yet. JSONL methods include `listInstallations`, `scanInstallations`,
`addInstallation`, `removeInstallation`, `setActiveInstallation`, `validateFullscreenShortcut`,
`listPendingUninstalls` and `retryCompleteUninstall`; `uninstall` accepts optional
`installationId` for complete mode and `markUninstalled` accepts an optional `gameFolderPath`.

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

`OperationGate` is the single serialization mechanism for mutations that touch `AsherSettings` or
the installation/runtime state. There is no second independent staging lock; `StagingService`
receives the same `OperationGate` instance from the composition root. Lock order is simply "gate
first, disk/settings work inside the gate, release last"; operations never acquire another lock
while holding it.

- `install`/`uninstall`, `launchGame`/`launchStaging`, `saveSettings`, `markInstalled` and
  `markUninstalled` hold the slot for the whole operation;
- staging `create`, `rebuild`, `remove`, `validate` and `refresh` hold the same slot because they
  read/modify/save `AsherSettings.StagingProfiles`; a second mutation while busy is refused with an
  "already running" result instead of racing or losing updates;
- catalog `addInstallation`, `removeInstallation` and `setActiveInstallation` acquire the slot for
  their load-modify-save cycle;
- read-only operations (`listInstallations`, `listStagingProfiles`, `canCreateStaging`,
  `resolveStagingFolder`, `resolveLaunch`) do not take an exclusive lock;
- removing the active registration selects the next usable registration, or clears the selection
  when none remains; complete uninstall removes the registration only after all mandatory cleanup
  succeeds and preserves the original target for retries;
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

### Staging creation (fresh install)

Staging creation does not clone the old `Asher/` folder from the GOG installation. The working-copy
builder copies only the vanilla game files, excludes old Asher runtime/mods, launcher and recovery
helpers, restores the original executable (from `DustAET.real.exe` when the source is already
Asher-installed) and preserves the original executable config backup. `StagingService` then performs
a fresh install with `GameInstallationService` from the Host's current `install-payload`, so the copy
gets the current build's launcher, runtime and default mods (including local IntroSkipper changes).
The source-change fingerprint (v3) ignores the old Asher install; full working-copy validation hashes
the fresh working copy in one parallel pass after install and ignores runtime-generated files.

### Launching staging

Home has no staging selector: its Launch Game action always uses the active original installation.
Staging execution is available only from each profile in the Settings staging list via **Run
staging**. The UI calls `launchStaging(stagingId)` explicitly and does not change the active
installation or persist a launch source. `listStagingProfiles` reports `canLaunch=true` for `ready`
and `outdated` copies (runtime integrity validation still runs through
`validateStaging`/`refreshStaging`).

`launchStaging` launches that profile's working copy executable with working directory set to the
copy and `ASHER_STAGING_SAVES_ROOT` pointing at the profile's `saves` folder; the Windows launcher
installs `XnaStorageRedirector` before loading the game, so writes to XNA storage stay inside the
profile. Staging launch does not require Asher to still be installed in the original folder. The
gameplay config is written to whichever folder is launched, and runtime-managed paths (logs, mod
config/cache, backups, uninstallers) are excluded from full working-copy validation.

### Staging decision (2.2.0)

**Decision: keep.** Persistent staging profiles solve a problem GOG detection does not: they provide
a disposable working copy of a GOG installation with its own `saves/` directory, source/hash
fingerprint and integrity validation, while leaving the original installation untouched. Staging is
therefore an isolated validation/execution copy, not another installation registration. Removing a
profile is guarded by explicit confirmation, `preserveSaves=true`, an active-session check and path
containment; saves are exported under the staging root before the copy is deleted. Backup/restore
and install/uninstall remain in `GameInstallationService`; Staging does not weaken or replace them.
Staging mutations use the same shared `OperationGate` as install/uninstall, catalog changes and
`saveSettings`, so they cannot race those mutations or overwrite pending settings updates; the Host
smoke fixtures use `--data-dir` only to isolate test state from the user's real `%APPDATA%`
settings.

The separate `Asher.Runtime.Staging` launcher hook (`staging.cfg` + `allow_runtime_launch`) is
development/validation-only and remains explicitly gated off by default. It is not used by the
product staging launch path and must not be enabled on real installations. The GOG requirement remains a
compatibility limit of this version; supporting another store requires its own isolation proof
(Steam cloud/account state is not isolated by a local save copy).

## Configuration scope

| Setting | Scope | Persistence | Consumer |
|---|---|---|---|
| `Language`, `Theme`, `FirstRun`, update/auto-launch flags | Global user preference | `settings.json` | Electron; Host settings |
| `GameLanguage`, `GameLanguageEnabled`, `FullscreenShortcut*`, Rich Presence gameplay flags | Global user preference, mirrored to every Asher-installed registration | `settings.json` → `<game>/Asher/Mods/config/gameplay.json` | Language Switcher / Fullscreen Switch / Rich Presence mods |
| `Installations`, `ActiveInstallationId` | Catalog | `settings.json` | Catalog service, launch, services |
| `StagingRootPath`, `StagingProfiles` | Global default + derived copies | `settings.json` | Staging service |
| `GameFolderPath`, `IsInstalled`, `InstallationDate`, `GameVersion` | Legacy mirror of the active installation | `settings.json` | Compatibility only; `saveSettings.gameFolderPath` never selects |
| `content.json` + `assets/` | Per installation | `<game>/Asher/patches/` | ContentPatcher v1 runtime |
| `content-v2.json` + `assets/` (opt-in) | Per installation | `<game>/Asher/patches/`; manual-file, not edited by manager | ContentPatcher v2 runtime (Texture2D/Song/Effect) |
| ContentPatcher entries | Per installation | `content.json` `Changes[]`; edit via `updateContentReplacement` | ContentPatcher runtime |
| Mod files and `disabled/` | Per installation | `<game>/Asher/Mods/` | Runtime mod loader |
| Logs, backup, install markers, runtime DLLs | Per installation | `<game>/Asher/`, `<game>/DustAET.real.exe` | Runtime, launcher, recovery |

There is no per-installation override for user preferences. Global gameplay preferences are the
single source of truth and are written only from `settings.json` to each registered installation
whose Asher runtime is actually installed (`AsherPaths.IsAsherInstalledIn`, never vanilla/missing
folders and never staging copies except on explicit staging launch). Sync points are: a settings
save that changes gameplay fields (all installed registrations), activation/active fallback
(writes all installed registrations during the activation save), `markInstalled` (all installed
registrations), and launching a game/staging (the launched folder gets the current values).
Installation-specific files such as `content.json`, assets, user mods and gameplay copies are never
read back from one installation to populate another; only the manager-owned `gameplay.json` mirror
is synced from global preferences. Switching or removing installations preserves the other
registrations' files.

## Tests

`Asher.Services.Tests` covers migration, deduplication, multi detection (Steam + GOG), manual add,
invalid and missing paths, active fallback/recovery, persistence round-trip, operation-gate
contention/serialization for staging mutations and `saveSettings`, conservative cleanup failure
retention/retry, global gameplay mirror sync across installations, emergency-helper embedding/safety
checks, and per-installation backup/restore isolation using temporary directories.

Disposable end-to-end scripts cover the destructive scenarios without real game installations:

- `npm run smoke:complete-uninstall` — single install -> complete uninstall -> restart -> clean
  reinstall.
- `npm run smoke:emergency-cleanup` — generated helper single-installation cleanup.
- `npm run smoke:emergency-scope` — helper with two installations, record removed, and invalid/moved
  helper path.
- `npm run smoke:multi-install` — two installations, gameplay mirror sync, safe/conventional
  uninstall isolation, staging cleanup failure -> persisted retry by operation id after active
  switch, last-install global cleanup and reinstall.
- `npm run smoke:ui-multi-failure` — real Electron UI two-installation complete-uninstall failure,
  target/stage details, persisted pending retry, active switch and successful retry.
- `npm run smoke:ui-staging` — real Electron UI destructive staging management with two disposable
  GOG installations: create, identify, restart persistence, locked-file removal failure, successful
  retry/removal, cross-installation isolation and empty-state persistence after restart.

## Limitations

- A second hard-linked path to the same executable is not detected as the same installation;
  directory symlinks/junctions are resolved best-effort.
- Availability is read from disk and may change while the manager is open; the UI refreshes on
  rescan and state changes.
- Destructive validation on a real Dust installation still requires a safe disposable copy/staging
  environment; automated tests and disposable staging copies do not authorize running destructive
  uninstall flows against a user's real installation.
- A failed directory delete can partially remove unlocked files inside a locked staging profile
  directory; the directory/metadata and the pending operation remain for retry.
- Emergency helpers are Windows-only. If the catalog is missing/corrupt or the target record was
  already removed, the helper intentionally cannot identify that installation's staging profiles
  and preserves shared settings/catalog/staging data rather than guessing.
