# ContentPatcher v1

Canonical technical reference for the Asher ContentPatcher. Current state, decisions and
limitations. Historical investigation records live in `docs/investigations/` (index:
`docs/investigations/README.md`).

Status snapshot: **implemented and runtime-validated on Windows/XNA for `Texture2D` replacement**
(Investigations 007 and 022). Not validated on Linux/FNA. Other asset types are not supported.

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

Evidence: Investigations 001, 010, 018, 022. Runtime log confirms `found=13 wrapped=13` and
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

`Enabled` is per entry, **not** a module toggle. Disabling entries empties the registry but keeps the
module/hooks active. There is no supported global module switch yet; removing the DLL is the only
disable path.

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

- 007: instrumented build served `gfx/ui/main_menu`, visual replacement.
- 016/018: instrumented build exposed Unload (`cache=1 owned=1`), rebuilt after Quit, clean exit.
- 022 (pre-merge binary `f2ac3aa4…de33`): S1–S4 PASS — load, hooks, 13/13, `Game.Content`,
  device, Requested/Served, visual, Unload, reconstruction, normal exit. DLL restored afterwards.
- After merging `origin/develop` (SDK/build tooling updates), the rebuilt artifact is
  `2f507d3a…e2f1` (same 27.136 bytes, MVID `b02d6c41…dd07`). It compiles and passes the 101 tests,
  but **has not been runtime-smoked**; runtime evidence above applies to the pre-merge binary.

## 13. Known limitations

1. Natural cache hit in runtime not observed; only automated probe.
2. Replacement through `Game.Content` not exercised.
3. No memory/timing measurements.
4. Negative control not repeated on the final binary.
5. `Texture2D` only; `SoundEffect`, `Song`, `SpriteFont` etc. unsupported.
6. FNA/Linux and Core/Adapter split out of scope.
7. The post-merge artifact (`2f507d3a…`) has not been runtime-smoked; runtime PASS belongs to
   `f2ac3aa4…`.

## 14. Decisions for future work

- Do not add a module toggle without a defined config contract; current `content.json.Enabled` is
  per entry.
- Keep replacement caching per manager; do not share cache across managers.
- Preserve `Unload` ordering and `base.Unload()` in `finally`.
- For FNA, build a separate adapter/binary against FNA; do not assume XNA private-field behavior.
- Extend asset types only with explicit research + runtime validation per type.

## References

Canonical investigations: 001 (premises), 009/011 (lifecycle), 010 (ownership), 012–014 (cache and
hardening), 018 (instrumented runtime), 020 (instrumentation removal), 021 (final audit), 022
(final smoke). Full index: `docs/investigations/README.md`.
