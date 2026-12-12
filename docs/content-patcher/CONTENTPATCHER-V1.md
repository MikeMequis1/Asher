# ContentPatcher v1

Canonical technical reference for the Asher ContentPatcher: current state, architecture, decisions
and limitations.

Status snapshot: **implemented and runtime-validated on Windows/XNA for `Texture2D` replacement**,
including the consolidated post-merge HEAD `b1dfc2b`. Not
validated on Linux/FNA. Other asset types are not supported.

**v2 status (2026-12-11):** v1 remains Texture2D-only and is unchanged; Song and Effect stay outside
the v1 path. The v2 contract, loader set (Texture2D/Song/Effect), asset inventory and compatibility
matrix are in `docs/content-patcher/CONTENTPATCHER-V2.md`. v2 is opt-in through
`<game>/Asher/patches/content-v2.json`; without that file v1 runs exactly as described here.

## 1. Purpose

Replace game content at runtime from `<game>/Asher/patches/content.json` + `assets/`, without
editing `.xnb` files. v1 supports `Texture2D` only; every other type falls back to the original.

## 2. Architecture

| Component | Responsibility |
|---|---|
| `ContentPatcherPatch` | Harmony module entry: ctor postfix, 13-field wrapping, `Game.Content` assignment |
| `PatchedContentManager` | `ContentManager` subclass; delegates serving/cache/ownership to a session |
| `ReplacementSession` | Per-manager cache, ownership and logging state |
| `ReplacementCache` | Per-session asset cache (`OrdinalIgnoreCase`, no type in key) |
| `ReplacementOwnership` | Tracks disposable replacements, disposes once by reference |
| `ContentPatchRegistry` | Loads the manifest, matches asset names, resolves file paths |
| `RuntimeContentPatchLoader` | net472 `content.json` parser, normalization, traversal guard |
| `ContentAssetLoader` | Resolves `GraphicsDevice`, builds `Texture2D` via `FromStream` |

All UI/JSONL/services wiring is unchanged and lives outside the mod.

## 3. Initialization and Harmony

1. `PatchModuleLoader` discovers `IAsherPatchModule` and calls `Apply`.
2. `ContentPatcherConfig` (PreInit) enables the module before patches apply.
3. `Apply` loads the manifest, resolves `Dust.Game1` and installs a **postfix on the parameterless
   constructor** only. No `Game.get_Content` hook.
4. Postfix:
   - wraps the 13 static `ContentManager` fields when non-null;
   - wraps `Game.Content` once (typed assignment), skipping if already wrapped or `RootDirectory`
     is empty.

Evidence: shipped-assembly inspection and runtime logs confirm `found=13 wrapped=13` and
`Game.Content wrapped (root='Content')`.

## 4. Request flow

`PatchedContentManager.Load<T>`:

1. Registry matches the asset (normalizes `Content/`, `.xnb`, separators).
2. `ReplacementSession.TryServe` checks the per-session cache.
3. Cache hit with matching type returns the **same reference** (no new construction).
4. Type conflict: error + `ContentLoadException` (mirrors XNA), entry untouched.
5. Miss: build replacement; only after `replacement is T`: track ownership, insert cache, return.
6. Any failure/no entry: `base.Load<T>` (original content).

`Assets` without a replacement never touch cache/ownership.

## 5. GraphicsDevice

Resolved from the manager's public `ContentManager.ServiceProvider`:
`IGraphicsDeviceService.GraphicsDevice`. The direct `GraphicsDevice` lookup was wrong in XNA and was
removed. Failures are logged per cause (provider/service/device) and fall back to original content.

## 6. Cache and identity

- Per `PatchedContentManager` (the 13 fields each have their own; `Game.Content` has one).
- `Dictionary<string, object>` with `StringComparer.OrdinalIgnoreCase`; key excludes the type.
- Key normalization: separators only (`\` → `/`). The registry normalizes more; equivalent spellings
  are not guaranteed to share a cache entry. Dust asset names observed are flat.
- Case/separator variants of the same name share the entry.
- Insertion only after successful construction and type validation.
- Cache hit returns the stored reference; no factory call, no extra ownership.
- `Unload` clears cache and dedupe state; a later load rebuilds a new instance.

## 7. Ownership and lifecycle

- `ReplacementOwnership` uses `ReferenceEquals`/`RuntimeHelpers.GetHashCode`, dedupes and disposes
  each object at most once.
- `Unload` order: clear cache → dispose owned replacements → `base.Unload()`.
- Cache and ownership steps are attempted independently; `base.Unload()` is in `finally`.
- Individual disposal failures are logged and do not stop others; infrastructure exceptions are
  logged and rethrown.
- `Game.Content` is assigned once. XNA calls `content.Unload()` at `DeviceDisposing` (shutdown), so
  the wrapper is unloaded, not disposed. Replacements loaded through `Game.Content` have not been
  exercised at runtime.

## 8. Errors and fallback

Handled and logged: missing config/file, path traversal, unsupported types, decode/file errors,
device unavailable, type conflict. Unsupported `T` or failed construction falls back to
`base.Load<T>`. Type conflict on a cached asset throws `ContentLoadException` rather than building a
second object.

## 9. Configuration

```
<game>/Asher/patches/content.json
<game>/Asher/patches/assets/<files>
```

```json
{
  "Format": "1.0.0",
  "Changes": [
    {
      "Action": "Load",
      "Target": "gfx/ui/main_menu",
      "FromFile": "assets/gfx_ui_main_menu.png",
      "Enabled": true
    }
  ]
}
```

`Enabled` is per entry. The **module** itself is enabled or disabled by the Patch Manager, which
moves the DLL between `Mods/` and `Mods/disabled/`; disabling entries empties the registry but keeps
the module/hooks active for the rest of the session.

### Installation

The module is **opt-in** and is not part of a standard installation. Install it from the Patch
Manager's *Available modules* list; the DLL is copied to `Asher/Mods/disabled/` and then enabled with
the module toggle. The manager never overwrites an existing DLL. Full lifecycle:
[Opt-in modules](../Patch-Manager-Opt-In-Modules.md).

### Manager editing

The manager exposes `updateContentReplacement` (`originalTarget`, `target`, optional
`sourceFilePath`, `enabled`). It updates the existing entry in place and rejects a target already
used by another entry. `Action` remains `Load` (the only supported action).

- A source file already under `assets/` is referenced directly as `assets/<name>`; it is never
  copied onto itself.
- A source outside `assets/` is copied to a target-based name; a different name is chosen when the
  destination is referenced by another entry.
- Replacing a source deletes the previous asset only when no entry references it any more.
- Removing an entry removes its asset only when it is no longer shared.

## 10. Compatibility

- net472, x86; Harmony 2.4.2; XNA 4.0 GAC (`842cf8be1de50553`) — `Microsoft.Xna.Framework`,
  `.Game`, `.Graphics`.
- Uses only public XNA APIs for provider/root/device; no dependency on private fields.
- FNA/Linux not implemented. Known divergences: FNA `Game.Dispose` disposes `Content`;
  `ContentManager.ServiceProvider` is a property; build script would need `FNA.dll`.
- `System.Web.Script.Serialization` is used for the net472 manifest parser.

## 11. Tests

101 automated tests (`Asher.Services.Tests`, net8) cover cache hit/identity, case-insensitivity,
insertion-after-success, ownership dedupe, Unload/reload, type conflict, isolation and failure
handling. The probe exercises `ReplacementSession` (production logic), **not** XNA.
Build: 0 errors; CS8632 nullable warnings are known.

## 12. Runtime evidence

- Runtime validation (instrumented build): served `gfx/ui/main_menu` with visual replacement;
  exposed `Unload` (`cache=1 owned=1`), rebuilt after Quit, clean exit.
- Pre-merge binary `f2ac3aa4…de33`: S1–S4 PASS — load, hooks, 13/13, `Game.Content`, device,
  Requested/Served, visual, Unload, reconstruction, normal exit. DLL restored afterwards.
- Post-merge HEAD `b1dfc2b`: S1–S4 PASS with the rebuilt binary — see below.

### 12.1 Validation of the consolidated HEAD

2026-12-08, runtime validation decision GO.

- HEAD: `b1dfc2bee8409bcda426e3407fa21e3d802d1157`
- Binary: SHA-256 `2f507d3a0890c3b604139e150b4a9f6e544f969bd23453b9ec7f49f1226fe2f1`,
  27.136 bytes, MVID `b02d6c41-5769-413a-bcdb-0295f158dd07`, net472/x86.
- Game build exercised: `DustAET.real.exe` SHA-256 `2a06ecbc…7e23`, MVID `1349f755…b6b3`.

Sessions `runtime_20261208_153658.log` (functional sequence) and
`runtime_20261208_160234.log` (visual evidence) confirmed:

- module load and `Dust.Game1..ctor` hook;
- 13/13 ContentManagers, `Game.Content wrapped (root='Content')`;
- `GraphicsDevice` via `IGraphicsDeviceService`;
- `gfx/ui/main_menu` `Requested`/`Served` and visible replacement;
- `Unload: cache=1 owned=1`;
- a new `Requested`/`Served` after Quit, with the replacement visible again;
- normal exit, no ContentPatcher errors.

Restoration verified: DLL `94578267…baa19` (23.040 bytes), manifest `679eef86…c87e`, PNG
`5db30aac…66bdf`.

### 12.2 Validation of the current source build (2026-12-09)

A 2048×2048 PNG fixture (`C1-2048`, SHA-256 `3A743B4B…DC58`) replaced
`gfx/ui/main_menu` through `addContentReplacement` on the Steam installation.

- Installed legacy DLL (restored after the test): SHA-256 `94578267…BAA19`, 23.040 bytes.
  Logs show `Hook installed: Microsoft.Xna.Framework.Game.get_Content`; this binary predates the
  `ReplacementSession` refactor.
- Current source/payload DLL: SHA-256 `D5CEA793…EB684`, 27.136 bytes. Logs show only the
  `Dust.Game1..ctor` hook and `Game.Content wrapped (root='Content')`, matching the current
  architecture above.
- Both binaries served the fixture; the title screen showed the magenta/cyan checker and green
  diagonals. Source checker cells (256 px) measured ~256 px on screen, so the texture is drawn at
  native 2048 resolution; the 1280×720 viewport crops it and the game's title reflection mirrors
  part of it. No black screen, corruption, missing texture or ContentPatcher error.
- Logs: `Loaded 1 replacement(s)`, `found=13 wrapped=13`, `Requested`, `Served`, clean exit.
  `Unload: cache=0 owned=0` was observed for the manager unloaded at shutdown; a natural cache hit
  was not observed (same limitation as 13.1).
- Divergence: this document previously recorded a post-merge binary hash
  `2f507d3a…fe2f1`; the current Debug payload build is `D5CEA793…EB684`. Hashes are build-local.
- Bug found and fixed: adding a replacement for a target whose entry already pointed at the same
  generated asset deleted the freshly copied file (`RemoveOrphanedAsset` ran on the new path).
  `ContentPatcherService` now updates the entry first and only removes a genuinely different old
  asset.

## 13. Known limitations

1. Natural cache hit in runtime not observed; only the automated probe covers it.
2. Replacement through `Game.Content` not exercised.
3. No memory/timing measurements.
4. Negative control not repeated in the post-merge validation.
5. FNA/Linux out of scope.
6. Core/Adapter split out of scope.
7. `SoundEffect`, `Song`, `SpriteFont` and other asset types are not validated.
8. Runtime validation covers only the `Texture2D` / `gfx/ui/main_menu` path.

## 14. Decisions for future work

- Do not add a module toggle without a defined config contract; current `content.json.Enabled` is
  per entry.
- Keep replacement caching per manager; do not share cache across managers.
- Preserve `Unload` ordering and `base.Unload()` in `finally`.
- For FNA, build a separate adapter/binary against FNA; do not assume XNA private-field behavior.
- Extend asset types only with explicit research + runtime validation per type.

## 15. Game integration facts

- `Dust.Game1` declares 13 static `ContentManager` fields: `DustContent`, `InventoryContent`,
  `TitleContent`, `MapContent0..3`, `MapBackdropContent`, `DestructionContent`, `LargeContent`,
  `EnemyContent`, `PortraitContent0`, `PortraitContent1`.
- They are created and assigned inside `Dust.Game1..ctor` (metadata token `0x060001ba`); no other
  method writes them. The postfix wraps them immediately after construction, before XNA `Run`.
- XNA creates `Game.Content` with `RootDirectory` empty; Dust sets it to `"Content"` in `Game1..ctor`.
  v1 wraps `Game.Content` once at the same postfix, after that configuration.
- Harmony/MonoMod cannot wrap `ContentManager.Load<T>` here: its generic parameter comes from the
  GAC XNA assembly (Cecil import limitation). v1 avoids that by subclassing `ContentManager` and by
  not hooking `Game.get_Content`.
- Game assembly metadata reports `.NETFramework,Version=v4.0,Profile=Client`; the mod itself builds
  for net472. XNA references are `Microsoft.Xna.Framework`, `.Game`, `.Graphics` 4.0.0.0,
  `PublicKeyToken=842cf8be1de50553`.
- `content.json.Enabled` disables an entry, not the module. No global module toggle exists.

## 16. Diagnostics

Runtime logs: `<game>/Asher/AsherLogs/runtime_*.log`. Useful ContentPatcher lines:

| Line | Meaning |
|---|---|
| `Hook installed: Dust.Game1..ctor (token 0x060001BA)` | ctor postfix installed |
| `Ctor postfix executed` / `found=13 wrapped=13` | wrappers applied |
| `Game.Content wrapped (root='Content')` | `Game.Content` replaced once |
| `Requested 'asset\|Type'` | registry matched the asset |
| `Served '…'` / `Served '…' (cached)` | replacement built / returned from cache |
| `Unload: cache=X owned=Y` | cache/ownership counts before cleanup |
| `IGraphicsDeviceService is not registered` / `GraphicsDevice is null` | device unavailable → original content |
| `Replacement not usable … falling back to original` | unsupported type or failed construction |
| `Cached replacement … cannot be loaded as …` | type conflict (`ContentLoadException`) |

Common failure causes: missing file/path escape (falls back with warning), no replacement entry
(original content path), GraphicsDevice unavailable, corrupt image, or type conflict.

## References

Code: `Patches/Asher.Patching.ContentPatcher/` (`ContentPatcherPatch`, `PatchedContentManager`,
`ReplacementSession`, `ReplacementCache`, `ReplacementOwnership`, `ContentPatchRegistry`,
`ContentAssetLoader`), tests in `Tests/Unit/Asher.Services.Tests/`. The v2 contract is
`docs/content-patcher/CONTENTPATCHER-V2.md`; Song/Effect PoCs live under
`Patches/Asher.Patching.ContentPatcher.{SongPoc,EffectPoc}*` and are not part of the payload.

How the design was reached, the decisions behind the 13-manager wrapping and the module deployment
gap are recorded in [Technical history and decisions](../Technical-History.md#content-patcher).

