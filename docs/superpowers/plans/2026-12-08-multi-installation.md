# Multi-Installation Management Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Register several Dust installations, persist and select one active installation, and make every Asher operation use only that installation.

**Architecture:** Extend the existing `AsherSettings` file with an installation catalog and active id; add a pure Core catalog, an installation inspector, a Services catalog service guarded by a single operation slot, and JSONL/Electron surfaces. Existing path-scoped install/uninstall/launch code keeps receiving explicit paths.

**Tech Stack:** C# net8.0 (`Asher.Core`, `Asher.Services`, `Asher.Host`), xUnit, Newtonsoft.Json, Electron renderer (plain ESM).

**Spec:** `docs/superpowers/specs/2026-12-08-multi-installation-design.md`

## Global Constraints

- No commit, push, merge or publish in this session.
- No real game folder or executable may be modified by tests; temp directories only.
- Keep installation layout, launcher chain, JSONL message shapes and existing DTOs backward compatible.
- Business logic in C# services; renderer only invokes JSONL.
- UI strings in en-US, pt-BR and es-ES.
- All diagnostics go to stderr on the Host side.
- Preserve the legacy single-install flow.

## Review Focus

- A registered path that disappears must remain registered and show as unavailable, never be deleted.
- A user with an existing `settings.json` and no `Installations` array must keep working with the same active folder after upgrade.
- Activating a folder that has no Asher install must lead to the setup/install flow for that folder, not silently keep the old one.
- Launching with an active installation that is not Asher-installed must fail instead of launching a different detected installation.
- Restoring one installation must never read the backup of another.

---

### Task 1: Core model, inspector, catalog and settings migration

**Files:**
- Create: `Asher.Core/Models/GameInstallation.cs`
- Create: `Asher.Core/Models/GameInstallationInfo.cs`
- Create: `Asher.Core/Models/GameInstallationAvailability.cs`
- Create: `Asher.Core/Installations/InstallationInspector.cs`
- Create: `Asher.Core/Installations/InstallationCatalog.cs`
- Modify: `Asher.Core/AsherSettings.cs`
- Test: `Asher.Services.Tests/InstallationCatalogTests.cs`
- Test: `Asher.Services.Tests/InstallationInspectorTests.cs`
- Test: `Asher.Services.Tests/AsherSettingsTests.cs`

**Interfaces:**
- Produces:
  - `GameInstallation { string Id; string DisplayName; string Path; string Distribution; string Version; DateTime? AddedAtUtc; }`
  - `enum GameInstallationAvailability { Valid, Incomplete, Unavailable, Invalid }`
  - `GameInstallationInfo { GameInstallation Installation; bool IsActive; GameInstallationAvailability Availability; bool AsherInstalled; bool CanUninstall; bool CanRestore; }`
  - `InstallationInspector.GetAvailability(string folderPath, IPlatformInfo platform) -> GameInstallationAvailability`
  - `InstallationInspector.DetectDistribution(string folderPath, string sourceHint) -> string`
  - `InstallationInspector.Create(string folderPath, string sourceHint, IPlatformInfo platform) -> GameInstallation`
  - `InstallationCatalog.Normalize(AsherSettings settings, StringComparer? comparer = null) -> void`
  - `InstallationCatalog.MarkInstalled(AsherSettings settings, string path, string version, IPlatformInfo platform) -> GameInstallation`
  - `InstallationCatalog.MarkUninstalled(AsherSettings settings, string path) -> void`
  - `InstallationCatalog.FindActive(AsherSettings settings) -> GameInstallation?`
  - `AsherSettings.Installations : List<GameInstallation>`, `ActiveInstallationId : string`

- [ ] **Step 1: Write failing tests**

`InstallationCatalogTests`:

```csharp
[Fact] public void Legacy_path_is_migrated_to_an_installation()
[Fact] public void Normalize_does_not_duplicate_the_same_path()
[Fact] public void Normalize_recovers_a_missing_active_id()
[Fact] public void MarkUninstalled_keeps_the_registration()
[Fact] public void Unavailable_entry_is_not_removed()
```

`InstallationInspectorTests` (temp dirs):

```csharp
[Fact] public void Exe_folder_is_valid()
[Fact] public void Real_exe_without_game_exe_is_incomplete()
[Fact] public void Missing_folder_is_unavailable()
[Fact] public void Empty_folder_is_invalid()
[Fact] public void Steam_markers_are_detected()
[Fact] public void Gog_markers_are_detected()
```

`AsherSettingsTests`:

```csharp
[Fact] public void Installations_and_active_id_round_trip_through_json()
```

- [ ] **Step 2: Run tests and verify they fail**

Run: `dotnet test Asher.Services.Tests/Asher.Services.Tests.csproj -c Debug --filter "FullyQualifiedName~InstallationCatalogTests|FullyQualifiedName~InstallationInspectorTests|FullyQualifiedName~AsherSettingsTests"`
Expected: compile errors for the new types / missing members.

- [ ] **Step 3: Implement the model, inspector, catalog and settings migration**

Rules:
- Path comparison: `OrdinalIgnoreCase` on Windows, `Ordinal` otherwise; injectable comparer for tests.
- `Normalize`: drop empty paths, dedupe by canonical path keeping the first, recover active when missing, mirror `GameFolderPath` from the active entry when one exists.
- `AsherSettings.Load()` calls `InstallationCatalog.Normalize(this)` before returning; `Save()` normalizes again.
- `MarkAsInstalled`/`MarkAsUninstalled` on `AsherSettings` delegate to the catalog (keep public API).
- `InstallationInspector` uses `AsherPaths` names and platform; distribution markers: `steam_api.dll` or `SteamWrapped.dll` → `Steam`; `goggame-*.info` → `GOG`; otherwise the source hint when it is `Steam`/`GOG`/`Humble`; else `Unknown`.
- Version from `FileVersionInfo.FileVersion`, empty on failure.

- [ ] **Step 4: Run the tests and verify they pass**

Run the Step 2 command. Expected: PASS.

---

### Task 2: Multi-candidate discovery and validated folder list

**Files:**
- Modify: `Asher.Services/Platform/WindowsGameFolderDiscovery.cs`
- Modify: `Asher.Services/Platform/LinuxGameFolderDiscovery.cs`
- Modify: `Asher.Services/Interfaces/IGameFolderService.cs`
- Modify: `Asher.Services/Implementations/GameFolderService.cs`
- Test: `Asher.Services.Tests/GameFolderServiceTests.cs`
- Test: `Asher.Services.Tests/LinuxGameFolderDiscoveryTests.cs`

**Interfaces:**
- Produces: `IGameFolderService.DetectGameFolders() -> IReadOnlyList<GameFolderInfo>` (distinct existing paths, first is the same as `DetectGameFolder`).
- `EnumerateGameFolderCandidates()` keeps its signature but now yields every existing match per source.

- [ ] **Step 1: Write failing tests**

`GameFolderServiceTests` with a fake `IGameFolderDiscovery`:

```csharp
[Fact] public void DetectGameFolders_returns_distinct_existing_paths()
[Fact] public void DetectGameFolders_marks_invalid_folder_but_keeps_it()
[Fact] public void DetectGameFolder_returns_first_valid_candidate()
```

Extend Linux tests:

```csharp
[Fact] public void Enumerates_all_steam_libraries()
```

- [ ] **Step 2: Run tests and verify they fail**

Run: `dotnet test ... --filter "FullyQualifiedName~GameFolderServiceTests|FullyQualifiedName~LinuxGameFolderDiscoveryTests"`
Expected: `DetectGameFolders` missing / only one library returned.

- [ ] **Step 3: Implement enumeration**

- Windows: enumerate all Steam default + library paths, all GOG/Humble locations × `DustFolderNames`, all Asher-installed Steam folders, all bounded-search matches; yield only existing directories.
- Linux: same pattern for all Steam roots/libraries, Heroic install paths, Lutris directories, Home roots.
- `GameFolderService.DetectGameFolders`: map candidates with `GetInfo`, use `InstallationCatalog.NormalizePath`, dedupe, keep existing folders; `DetectGameFolder` returns the first valid entry or an empty info.

- [ ] **Step 4: Run the tests and verify they pass**

Run the Step 2 command. Expected: PASS.

---

### Task 3: Catalog service and operation gate

**Files:**
- Create: `Asher.Services/Installations/OperationGate.cs`
- Create: `Asher.Services/Interfaces/IInstallationCatalogService.cs`
- Create: `Asher.Services/Installations/InstallationCatalogService.cs`
- Test: `Asher.Services.Tests/InstallationCatalogServiceTests.cs`
- Test: `Asher.Services.Tests/OperationGateTests.cs`

**Interfaces:**
- Produces:
  - `OperationGate.TryEnter() -> bool`, `Exit()`, `IsBusy`
  - `IInstallationCatalogService.GetInstallations()`, `ScanInstallations()`, `AddInstallation(string)`, `RemoveInstallation(string id)`, `SetActiveInstallation(string id)`, `GetActiveInstallation()` returning `GameInstallationInfo?`, and mutations returning `OperationResult`.
  - `InstallationCatalogService(ISettingsService, IGameFolderService, IGameInstallationService, IPlatformInfo, OperationGate)`
  - `SyncLegacyPath(AsherSettings settings, string path)` used by settings save.
  - `MarkInstalled(string path, string version)` and `MarkUninstalled(string path)`.

- [ ] **Step 1: Write failing tests**

Use an in-memory `ISettingsService` and a fake discovery:

```csharp
[Fact] public void Scan_adds_steam_and_gog_installations()
[Fact] public void Scan_skips_duplicate_paths()
[Fact] public void Scan_keeps_a_missing_registered_installation()
[Fact] public void Add_manual_invalid_folder_fails()
[Fact] public void Remove_active_selects_the_next_installation()
[Fact] public void SetActive_is_rejected_while_the_gate_is_busy()
[Fact] public void SetActive_updates_the_legacy_path()
```

- [ ] **Step 2: Run tests and verify they fail**

Expected: missing service types.

- [ ] **Step 3: Implement**

Rules:
- Scan: `GetSettings` → `DetectGameFolders` → add only `IsValid` entries whose normalized path is absent → `Save` once.
- Add: classify; `Unavailable`/`Invalid` fail with a message; duplicate fails with a message.
- Remove: fail while gate busy; keep at least the other entries; reselect active to the first remaining entry.
- SetActive: fail while gate busy; fail for `Unavailable`/`Invalid`; set `ActiveInstallationId`, mirror `GameFolderPath`, `IsInstalled`, `GameVersion`, `InstallationDate`.
- MarkInstalled: add if missing, activate, set installed fields, save.
- MarkUninstalled: clear installed fields for that path only; keep the entry.
- `GetInstallations` derives availability/`AsherInstalled`/`CanUninstall`/`CanRestore` without saving.

- [ ] **Step 4: Run tests and verify they pass**

---

### Task 4: Application, launch and JSONL wiring

**Files:**
- Modify: `Asher.Services/Implementations/GameLaunchService.cs`
- Modify: `Asher.Services/Hosting/ApplicationServices.cs`
- Modify: `Asher.Services/Application/IAsherApplication.cs`
- Modify: `Asher.Services/Application/AsherApplication.cs`
- Modify: `Asher.Services/Application/ApplicationContractMapper.cs`
- Create: `Asher.Services/Application/Contracts/GameInstallationDto.cs`
- Modify: `Asher.Host/Jsonl/JsonlProtocol.cs`
- Modify: `Asher.Host/Jsonl/JsonlHostSession.cs`
- Test: `Asher.Services.Tests/GameLaunchServiceTests.cs`

**Interfaces:**
- Produces:
  - `IAsherApplication.GetInstallations()`, `ScanInstallations()`, `AddInstallation(string)`, `RemoveInstallation(string)`, `SetActiveInstallation(string)`.
  - `GameInstallationDto { Id, DisplayName, Path, Distribution, Version, AddedAtUtc, IsActive, Availability, AsherInstalled }`.
  - JSONL methods `listInstallations`, `scanInstallations`, `addInstallation`, `removeInstallation`, `setActiveInstallation`.

- [ ] **Step 1: Write failing test**

```csharp
[Fact] public void Resolve_uses_the_active_installation()
[Fact] public void Resolve_does_not_fall_back_when_the_active_is_not_installed()
```

- [ ] **Step 2: Run and verify failure**

- [ ] **Step 3: Implement**

- `ApplicationServices` creates `OperationGate`, `InstallationCatalogService`, then `GameLaunchService(catalog, installation, processLauncher)`; keeps `GameFolderService` for detection.
- `GameLaunchService`: if the catalog has an active entry, return its path only when `IsInstalled`; otherwise `null`. Only with no active entry, keep the legacy settings/discovery fallback.
- `AsherApplication`: application mode, log dir and default install-state path use the active installation; install/uninstall enter the gate; uninstall success marks that path uninstalled; save-settings syncs a changed legacy path.
- JSONL: validate params, return the new DTOs, map mutation failures to `application_error`.
- Keep `markUninstalled` accepting an optional `gameFolderPath`.

- [ ] **Step 4: Run tests and build**

Run: `dotnet test Asher.Services.Tests/Asher.Services.Tests.csproj -c Debug` and `dotnet build Asher.Host/Asher.Host.csproj -c Debug`.
Expected: PASS/build OK.

---

### Task 5: Electron installations UI

**Files:**
- Create: `Asher.Electron/src/renderer/installations-controller.js`
- Modify: `Asher.Electron/src/renderer/index.html`
- Modify: `Asher.Electron/src/renderer/app.js`
- Modify: `Asher.Electron/src/renderer/application-state.js`
- Modify: `Asher.Electron/src/renderer/localization.js`
- Modify: `Asher.Electron/src/renderer/styles.css`
- Modify: `Asher.Electron/src/renderer/settings-controller.js`
- Modify: `Asher.Electron/src/renderer/uninstallation-controller.js`

**Interfaces:**
- Consumes: JSONL methods from Task 4.
- Produces: `InstallationsController` with `load()`, `scan()`, `add(path)`, `remove(id)`, `activate(id)`, and observable `installations`, `state`, `errorMessage`.

- [ ] **Step 1: Implement the controller**

`load` invokes `listInstallations`; `scan` invokes `scanInstallations`; `add` invokes `addInstallation`; `remove`/`activate` invoke their methods, then `load` and report failure messages.

- [ ] **Step 2: Implement the Settings card and Home indicator**

- Replace the single path row in the Game card with an installations list:
  radio (active), display name, distribution/version badges, path, availability, remove button.
- Buttons: Rescan, Add folder.
- Home: show the active installation name/path; hide when none.
- Remove `settings-game-path`, `settings-browse`, `settings-path-status` references and the now-unused `browsePath`/`validatePath`/`pathState` from the settings controller.
- Add localization keys in all three languages.

- [ ] **Step 3: Refresh shared state after mutations**

After activate: `shell.refreshApplicationState()`; if `shell.needsInstallation`, navigate to Setup; otherwise stay and re-render. After remove: refresh state and re-render. After scan/add: reload the list.

- [ ] **Step 4: Verify**

Run: `node --check Asher.Electron/src/renderer/app.js` (and each changed `.js`), then `npm run smoke:shell` from `Asher.Electron` if the Host is built.
Expected: no syntax errors; smoke passes.

---

### Task 6: Isolation and failure tests

**Files:**
- Test: `Asher.Services.Tests/InstallationIsolationTests.cs`

- [ ] **Step 1: Write failing tests**

```csharp
[Fact] public void Restore_uses_the_backup_of_the_same_installation()
[Fact] public void Restore_of_one_installation_does_not_touch_the_other()
[Fact] public void Backups_and_markers_are_independent()
[Fact] public void Uninstall_without_backup_fails_and_leaves_the_other_installation_intact()
```

Use two temp game folders with distinct backup file contents and the Windows layout/runtime pieces.

- [ ] **Step 2: Run and verify failure/behavior gaps**

- [ ] **Step 3: Fix any path leak found**

Operations must use only the path passed to them; if a global path is found, remove it from the operation.

- [ ] **Step 4: Run the full test project**

Run: `dotnet test Asher.Services.Tests/Asher.Services.Tests.csproj -c Debug`.
Expected: PASS.

---

### Task 7: Documentation and final validation

**Files:**
- Create: `docs/Multi-Installation.md`
- Modify: `AGENTS.md` (canonical locations row)
- Modify: `docs/Cross-Platform-Architecture.md` (service table / discovery behavior)
- Modify: `.opencode/skills/asher-jsonl-protocol` method list if present
- Modify: `.opencode/skills/asher-electron` only if it documents the settings screen

- [ ] **Step 1: Document model, persistence, detection, selection and isolation**
- [ ] **Step 2: Update the canonical docs without duplicating facts**
- [ ] **Step 3: Run**

```
dotnet test Asher.Services.Tests/Asher.Services.Tests.csproj -c Debug
dotnet build Asher.Host/Asher.Host.csproj -c Debug
```

Then run the Host smoke suite entry (`Asher.Electron`: `npm run smoke`) only if the build prerequisites exist.

- [ ] **Step 4: Report results, limitations and next steps; no commit.**
