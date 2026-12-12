# Multi-Installation Management — Design

**Status:** approved (UI placement: Settings card + Home indicator)
**Date:** 2026-12-08

## Intent

Let one Asher manager keep several Dust: An Elysian Tail installations (Steam, GOG, manual)
registered at once, choose one active installation, and guarantee that install, uninstall,
launch, patches, Content Patcher and gameplay config only touch that installation.

## Goals

- Discover every valid installation, not just the first.
- Persist registrations and the active selection separately.
- Migrate the legacy single `GameFolderPath` without losing settings.
- Keep unavailable installations registered; never delete them automatically.
- Reject duplicate paths and duplicate executable targets.
- Capture the target path at the start of every mutating operation.
- Block active-selection changes while an install/uninstall is running.

## Non-goals

- Renaming/editing installation metadata beyond what detection provides.
- Running multiple Asher installations concurrently.
- Detecting which installation is currently running.
- Rich Presence or any game-state integration.

## Existing constraints

- Business logic stays in C# services; the renderer only calls JSONL.
- Installation layout, launcher chain and runtime contracts are unchanged.
- `Asher/` backups, runtime and configs are already per game folder, so isolation is
  preserved by always passing an explicit path.
- The Host processes JSONL lines sequentially today; the operation gate is defense in depth.

## Approaches considered

1. **Separate `installations.json` + rewrite every consumer** — rejected: duplicates the
   existing settings persistence and creates a second configuration file to migrate.
2. **Extend `AsherSettings` + catalog service (chosen)** — one persisted file, one migration
   point, small surface for the UI, no new storage mechanism.
3. **Keep one path, add a switcher that rewrites `GameFolderPath`** — rejected: no stable
   identity, loses unavailable registrations, and makes concurrent operations unsafe.

For the UI, a dedicated sidebar screen was rejected in favour of a Settings card plus a Home
indicator: fewer navigation surfaces, reuse of existing card/list styles.

## Design

### Model

`Asher.Core/Models/GameInstallation.cs`

- `Id` (GUID string, stable across moves)
- `DisplayName` (folder name)
- `Path` (absolute)
- `Distribution` (`Steam` | `GOG` | `Humble` | `Unknown`)
- `Version` (file version when readable)
- `AddedAtUtc`

Availability is derived, never persisted:

- `Valid` — folder exists and the game executable exists.
- `Incomplete` — folder exists, Asher marker present but game executable missing.
- `Unavailable` — folder missing.
- `Invalid` — folder exists without game executable or Asher marker.

### Persistence

`AsherSettings` gains `List<GameInstallation> Installations` and `ActiveInstallationId`.
`GameFolderPath` stays and is mirrored to the active path for compatibility.

`InstallationCatalog` (Core, pure/static) owns:

- path normalization and platform-aware comparison,
- legacy migration when the list is empty,
- deduplication,
- active recovery when the id is missing.

Migration runs on `AsherSettings.Load()` in memory; the first save persists it.

### Detection

- `IGameFolderDiscovery` now yields every match per source.
- `GameFolderService.DetectGameFolders()` maps candidates to `GameFolderInfo`, deduplicates
  and keeps existing folders (valid or not) so the UI can report invalid paths.
- `InstallationInspector` (Services) classifies availability, distribution and version.
  Markers: `steam_api.dll`/`SteamWrapped.dll` → Steam; `goggame-*.info` → GOG.
- Scan adds newly found valid installations; it never removes missing ones.

### Selection and execution

- `InstallationCatalogService`: list, scan, add manually, remove, set active.
- `GameLaunchService.ResolveGameFolderPath()` returns the active installation only when Asher
  is installed there. When an active installation exists, it does not silently fall back to
  discovered installations.
- Application mode and manager log directory read the active installation.
- Install/uninstall keep taking an explicit path captured at request start.
- `OperationGate` (single slot) is shared by install/uninstall and catalog mutations.
- Removing or uninstalling the active installation selects the next remaining installation,
  or leaves no active entry; the registration is kept.
- `MarkUninstalled` accepts the path of the installation that was uninstalled.

### JSONL and UI

New methods: `listInstallations`, `scanInstallations`, `addInstallation`,
`removeInstallation`, `setActiveInstallation`. DTO fields: id, displayName, path,
distribution, version, addedAtUtc, isActive, availability, asherInstalled.

Settings screen: installations card with active radio, badges, path, rescan, add folder and
remove. Home shows the active installation. Three languages (en-US, pt-BR, es-ES).

## Testing

Temp directories only. Cover: no/one/many installations, Steam+GOG, manual add, duplicate,
invalid, moved/missing, migration, persistence round-trip, active recovery, backup isolation,
restore target, gate during activation, failure paths.

## Risks

- Reading availability during a running game is read-only and race-free enough for display.
- Junction/symlink aliases are normalized best-effort; a hard-linked second path is not
  detected as the same executable.
- Existing users keep their settings; the legacy `GameFolderPath` remains authoritative only
  until the first migrated catalog save.
