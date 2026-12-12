# Opt-in modules (Patch Manager)

Content Patcher and Discord Rich Presence are **opt-in**: they ship inside the manager payload but
are not part of the default installed set. The Patch Manager installs them on request.

## States

| State | Meaning | UI action |
|---|---|---|
| Not installed | The DLL is not in `Asher/Mods/` or `Asher/Mods/disabled/` | **Install module** (when the payload copy is usable) |
| Installed, disabled | The DLL is in `Asher/Mods/disabled/` | Enable (toggle) |
| Installed, enabled | The DLL is in `Asher/Mods/` | Disable (toggle) |
| Unavailable | The payload does not contain the module | Explanatory text, no install |
| Invalid | The payload copy is not a readable assembly | Explanatory text and repair hint |
| Operational | Not reported by the Host | Never claimed by the UI |

## How install works

1. The renderer sends `installModule` with a **catalog id** (`content-patcher` or `rich-presence`).
   It never sends a file name, source path or destination path.
2. `AsherApplication.InstallModuleAsync` takes the shared `OperationGate`, so a module install cannot
   overlap with install/uninstall.
3. `PatchManagerService.InstallOptInModuleAsync` resolves the active installation, looks up the
   catalog entry and finds the DLL in the known payload folders (`InstallPayloadLocator`):
   host directory, `install-payload/`, then `<game>/Asher/DefaultMods`.
4. The source must exist and start with a PE header (`MZ`); otherwise the result is
   `payload_invalid`.
5. The DLL is copied to a temporary file next to the destination and moved into
   `Asher/Mods/disabled/`. The destination must stay inside the game folder.
6. An existing file in either mods folder is **never overwritten**; the call returns
   `already_installed`.
7. The renderer reloads `getMods` + `listOptInModules`, so the module appears in the normal mod list
   as disabled and the Available modules list drops it.

Result codes: `installed`, `already_installed`, `unknown_module`, `payload_missing`,
`payload_invalid`, `destination_invalid`, `copy_failed`, `no_active_installation`, `busy`.

## Lifecycle

| Operation | Behaviour |
|---|---|
| Install | Copies into `Mods/disabled`; never enables automatically |
| Enable / Disable | Existing `setModEnabled` moves the DLL between `Mods/` and `Mods/disabled/` |
| Update / repair of Asher | Only the standard mod lists are deployed; an installed opt-in module is left untouched, an absent one is not installed. Payload versions are **not** copied over existing files |
| Reinstall after uninstall | The module is gone with `Asher/Mods/` and must be installed again |
| Uninstall | `CleanRuntimeFiles` removes `Asher/*` except `Asher.Backup` and `AsherLogs`, including installed opt-in modules |
| Manually copied module | Detected like any other DLL; the manager will not overwrite it and will list it with whatever metadata it has |

There is no separate update channel for modules: updating a module means removing its DLL and
installing the version from a newer payload (or shipping a new Asher version).

## Availability vs installation vs operation

- **Available**: the payload contains a readable DLL.
- **Installed**: the DLL exists in the active installation.
- **Enabled**: the DLL is in `Mods/` and will load at the next game start.
- **Operational**: whether the module actually ran (Discord connected, patches applied) is not
  reported by the Host, so the UI never asserts it.

Rich Presence keeps its demo preview separate from publication: preview does not mean the module is
installed or connected to Discord.

## Known limitations

- Only the two catalogued modules can be installed this way.
- The payload copy is validated as a PE file, not against an expected version or hash.
- A missing or invalid payload file is not repaired automatically; reinstall Asher.
- Module settings (Content Patcher replacements, Rich Presence preferences) are preserved while a
  module is disabled, but uninstalling Asher removes `Asher/patches/` and the gameplay config along
  with the rest of `Asher/*`, except backup and logs.
