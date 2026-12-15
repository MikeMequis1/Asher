# ContentPatcher v2 — Design Specification

Status: **Phases 1–3 Part A and Phase 5 container packaging implemented. Runtime validation covers
`Texture2D` (`gfx/ui/main_menu`, `gfx/ui/1x1`), `Effect` (`shaders/filter`, `shaders/mask`) and one
`Song` (`voice/Narration/narration_000`). `shaders/bloom` is created and delivered but its visual use
was not observed; `shaders/refract` and the remaining assets are not runtime-validated.** See §12 for
evidence and §13 for the guarantee levels — including why delivery is not rendering. Manifest/parser,
path policy, loader registry, Texture2D/Song/Effect loaders, the v2 session and the opt-in Apply
path exist. Effect replacements use an XNA-wrapped `.fxo` container, accepted by the real XNA 4
`Effect` constructor in the harness and by the game at runtime. v1 stays the default and is
unchanged.

Asset-coverage investigation (2026-12-11): the full set of asset families used by the shipped game
is recorded in §9 and §9.1, with per-type state in the compatibility matrix (§14). No loader was
added beyond Texture2D/Song/Effect; `SpriteFont` and `Video` have an identified extension point but
no implementation, and the `data/` formats are only reachable through per-loader Harmony patches.

Effect integration audit (2026-12-10): **resolved for the harness path**. The legacy toolchain is
still absent (no Visual Studio 2010, no XNA Game Studio 4.0 Refresh toolset, no DirectX SDK June
2010), but the installed Windows SDK `fxc` with `/T fx_2_0` produces the D3D9 payload; the packager
adds the 16-byte XNA envelope. Raw `fxc` output is still rejected by XNA and by the v2 loader.

Consolidation status: the earlier standalone Song/Effect prototypes and tests have been folded into
the production v2 loaders (`SongReplacementLoader`, `EffectReplacementLoader`) and
`Tests/Unit/Asher.Services.Tests/ContentPatcherV2/`. No prototype projects remain in the tree.

Related: `CONTENTPATCHER-V1.md` (current, runtime-validated for `Texture2D`).

## 0. Implementation status

### Phase 1 — foundation (implemented)

| Component | File |
|---|---|
| Manifest models (`manifestVersion`, `mod`, `format`, `changes.type`, `metadata`) | `Patches/Asher.Patching.ContentPatcher/V2/AssetManifestModels.cs` |
| Parser with per-entry diagnostics and v1 defaults | `.../V2/AssetManifestParser.cs` |
| Path/target policy (structural containment, relative paths, traversal, invalid segments) | `.../V2/AssetPathPolicy.cs` |
| `IAssetReplacementLoader`, `AssetLoadContext`, `IReplacementDisposalPolicy`, `AssetLoaderRegistry` | `.../V2/AssetReplacementLoader.cs` |
| Tests (13) | `Tests/Unit/Asher.Services.Tests/ContentPatcherV2/` |

Decisions taken in this phase: containment is checked by walking the canonical parent chain (not a
textual prefix); `manifestVersion` 1–2 is accepted (missing = 1); `type` defaults to `Texture2D`;
invalid entries are rejected individually with codes (`target_invalid`, `file_invalid`, `file_missing`,
`action_unsupported`, `type_unknown`, `duplicate_target`, `entry_disabled`, `manifest_invalid`,
`manifest_version_unsupported`); duplicate targets keep the last enabled entry; ambiguous CLR-type
resolution returns null instead of guessing.

### Phase 2 — loaders and opt-in Apply path (implemented, offline-tested)

| Component | File |
|---|---|
| Opt-in activation (`content-v2.json`, fail-closed) | `.../V2/ContentPatcherV2Runtime.cs` |
| v2 manager + session (cache/ownership/disposal policy) | `.../V2/V2PatchedContentManager.cs`, `.../V2/V2ReplacementSession.cs` |
| Texture2D loader over the v1 decoder | `.../V2/Texture2DReplacementLoader.cs` |
| Song loader, audio signature, disposal policy | `.../V2/SongReplacementLoader.cs`, `.../V2/SongAudioSignature.cs`, `.../V2/SongAssetContracts.cs` |
| XNA Song factory / MediaPlayer view | `.../V2/XnaSongAssetFactory.cs`, `.../V2/XnaSongPlayback.cs` |
| Serializer-independent metadata | `.../V2/AssetMetadata.cs` |
| Tests (24 new; `Asher.Services.Tests` now 335) | `Tests/Unit/Asher.Services.Tests/ContentPatcherV2/` |

Decisions taken in this phase:

- **Activation** is the presence of `<game>/Asher/patches/content-v2.json`. When present, v2 is
  exclusive; `content.json` is not read and the two manifests are never merged. When absent, v1 runs
  unchanged. Selecting v2 happens before any Harmony hook is installed.
- **Manager behavior:** when `content-v2.json` exists, `ContentPatcherService` reports the v2 state
  (`getContentPatcherState`), returns no v1 replacements and refuses all v1 add/update/remove/toggle
  operations. The manager UI disables the v1 editor and shows a localized warning instead of editing
  the v2 file. Both manifests are preserved byte-for-byte; v2 Song/Effect/loaders remain manual-file
  supported with no manager UI.
- **Fail-closed**: an unreadable manifest, unsupported `manifestVersion`, fatal parse error, loader
  registration failure, an ambiguity detected by the registry, or a manifest with zero usable entries
  leaves v2 inactive and installs **no hooks**. It never falls back to the v1 manifest. Per-entry
  errors (`target_invalid`, `file_invalid`, `file_missing`, `action_unsupported`, `type_unknown`) drop
  only that entry; valid entries still apply.
- The Phase 1 contract gained `AssetTypeFullName` and
  `AssetLoaderRegistry.TryValidateTypeNames(...)`: the registry now rejects two loaders claiming the
  same CLR asset type and names them in the diagnostic **before** any asset is loaded. This is the
  documented reason for the interface change; registration also rejects an empty asset type name.
- **Texture2D** keeps the proven v1 path: the loader delegates to
  `ContentAssetLoader.TryLoadReplacement` (same `Texture2D.FromStream` reflection and
  `IGraphicsDeviceService` resolution). Decoding, fallback and logging are unchanged; ownership stays
  in the session, so nothing is disposed twice.
- **Song** is a loader, not a subsystem: header check (WMA/ASF or MP3/ID3), duration from
  `metadata.durationMilliseconds` (default 62000 ms, must be `> 0`), internal
  `Song(string,string,int)` constructor via reflection, never `Song.FromUri`. A disposal policy
  refuses disposal while `MediaPlayer` is playing that Song; deferred replacements are retried on the
  next `Unload`.
- **Metadata normalization**: `AssetMetadata` converts every value to `string`, `bool`, `long`,
  `double`, `List<object>` or a string-keyed dictionary. `System.Text.Json.JsonElement` (net8 test
  shim only) is reduced by reflection, so the net472 assembly has no System.Text.Json dependency and
  loaders never see serializer types. Verified against both a primitive dictionary and JsonElement
  input.
- **Ownership**: one `IDisposable` is tracked once by reference identity, its policy is stored beside
  it, and `Unload` clears the cache before disposing. A policy that throws is treated as "not safe to
  dispose" and the object is deferred.

Limitations of the current implementation:

- Runtime execution is partial but real: the v2 manager wrapper, the Harmony wiring, `Texture2D`,
  two `Effect` targets and one `Song` ran inside Dust (§12). What remains unproven is *utilization* of
  specific assets, not the integration itself.
- A Song still playing when the manager is unloaded stays alive until process exit; there is no
  force-dispose hook in v2. The playback-aware policy has
  never been exercised in runtime: the manager that served the narration `Song` was not unloaded in the
  observed window (§12, "Song — playback and lifecycle").
- No hot reload: configuration is read once at Apply; a change needs a game restart.
- Effect container packaging and the loader are covered by Phase 3/5; Dust runtime validation exists for
  `shaders/filter` and `shaders/mask`, delivery only for `shaders/bloom`, and nothing for
  `shaders/refract` (§12).
- `metadata` is validated per loader, not centrally; unknown keys are ignored.

Validation run at Phase 2 close (2026-12-10, no game executed):

| Suite | Result |
|---|---|
| `Asher.Services.Tests` (v1 + v2, 24 new) | 335/335 |
| Runtime Staging | 62/62 |
| `Asher.Patching.ContentPatcher` build (net472/x86) | 0 errors |
| `Asher.sln` build (x86) | 0 errors |

### Phase 3 - Effect loader (implemented; container validated in harness)

| Component | File |
|---|---|
| Effect loader (XNA-wrapped `.fxo`, contract validation) | `.../V2/EffectReplacementLoader.cs` |
| Target contracts + compiled metadata validation | `.../V2/EffectAssetContracts.cs` |
| Production factory / metadata | `.../V2/XnaEffectAssetFactory.cs`, `.../V2/XnaEffectMetadata.cs` |
| Tests (19 new; `Asher.Services.Tests` now 354) | `Tests/Unit/Asher.Services.Tests/ContentPatcherV2/` |

Decisions taken in this phase:

- The loader consumes only **XNA-wrapped** `.fxo` containers. Raw `.fxo` from `fxc`, `.fx`,
  `.xnb`, missing files, empty files and invalid bytes are rejected with a clear error; no HLSL is
  compiled, converted or interpreted.
- The target contract is the validated Dust Effect contract (`shaders/filter` requires `burn`,
  `saturation`, `r`, `g`, `b`, `brite`; `refract`, `bloom` and `mask` keep their validated
  parameter sets).
  `AssetLoadContext` gained an additive `Target` value so the loader can resolve the contract; the
  session passes `entry.Target`.
- Manifest `metadata` is not interpreted for Effect. The relevant metadata is the compiled Effect's
  parameter/technique/pass set, read after construction and validated by the loader; a missing
  parameter, zero techniques or zero passes falls back to the original asset.
- Production construction is `new Effect(GraphicsDevice, bytes)` (validated against real XNA), with
  the device resolved through the content manager's `IGraphicsDeviceService`. The loader has no
  toolchain dependency.
- Cache, ownership and disposal use `V2ReplacementSession` unchanged. The returned Effect is owned and
  disposed on `Unload`; an invalid handle is disposed before fallback, so nothing leaks.
- The loader is registered after Texture2D and Song in `ContentPatcherV2Runtime.CreateDefaultRegistry`;
  duplicate registration and CLR-type ambiguity are rejected by the registry at Apply time.

Validation run (2026-12-10, no game executed):

| Suite | Result |
|---|---|
| `Asher.Services.Tests` (v1 + v2, 19 new) | 354/354 |
| Runtime Staging | 62/62 |
| `Asher.Patching.ContentPatcher` build (net472/x86) | 0 errors |
| `Asher.sln` build (x86) | 0 errors |

### Phase 5 - Effect container packaging and harness integration (implemented)

| Component | File |
|---|---|
| XNA container packager/validator (pure bytes, no XNA/fxc dependency) | `.../V2/EffectContainer.cs` |
| Effect loader consuming only the container | `.../V2/EffectReplacementLoader.cs` |
| Standalone packager tool | `Tools/Asher.ContentPatcher.EffectPackager/` |

Container format (16-byte envelope followed by the untouched D3D9 FXO):

```
CF 0B F0 BC                  magic1 (0xBCF00BCF, little-endian)
10 00 00 00                  headerSize = 16
00 00 00 00 00 00 00 00      reserved (must be zero)
01 09 FF FE ...              raw FXO payload (preserved byte for byte)
```

Rules implemented by `XnaEffectContainer`:

- raw input must be at least 8 bytes, a multiple of 4, and start with `01 09 FF FE`;
- empty, truncated, unaligned and non-FXO input is rejected;
- an input already starting with `0xBCF00BCF` is rejected, so double packaging is impossible;
- `TryValidate`/`TryUnwrap` verify magic, `headerSize == 16`, zero reserved bytes, payload presence
  and payload signature;
- the payload is copied verbatim; no shader compilation, `.fx`/`.xnb`/DXBC handling, or format
  generalization.

Build and packaging flow:

```
fxc.exe /nologo /T fx_2_0 /Fo effect.fxo effect.fx
dotnet run --project Tools/Asher.ContentPatcher.EffectPackager/Asher.ContentPatcher.EffectPackager.csproj -- pack effect.fxo effect-wrapped.fxo
dotnet run --project Tools/Asher.ContentPatcher.EffectPackager/Asher.ContentPatcher.EffectPackager.csproj -- inspect effect-wrapped.fxo
```

`pack` refuses to overwrite an existing output, never modifies the input, and exits non-zero on
invalid input or I/O errors. Exit codes: `0` success, `1` usage, `2` invalid input/container,
`3` output already exists, `4` I/O error. `inspect` validates an existing container and prints
payload facts. The tool does not invoke `fxc` or depend on Visual Studio/XNA Content
Pipeline/DirectX SDK. The ContentPatcher v2 Effect manifest entry still points at a `.fxo`; that file
must contain the envelope, not the raw FXO. `EffectPackager` is a development-only utility (not
included in `Asher/` or the manager payload) and shares `EffectContainer.cs` with the v2 loader.

XNA harness results (2026-12-10, no Dust):

| Check | Result |
|---|---|
| `fxc` | Windows SDK 10.0.26100.9457, `/T fx_2_0` |
| Raw FXO | 1,676 bytes, SHA-256 `861c7d51…49c40f0` - **rejected** by `new Effect` |
| Packed container | 1,692 bytes, SHA-256 `85a99421…cd124a` - **accepted** |
| HiDef | original and replacement parameters `burn,saturation,r,g,b,brite`; 1 technique / 1 pass; contract PASS |
| Reach | replacement accepted (1 technique / 1 pass, contract PASS); original `filter.xnb` is HiDef so the comparison cannot run on Reach |

The harness itself still has no runtime path into Dust; acceptance there proves construction and
metadata. The v2 loader path was exercised separately in the real game — see §12 — which proves the
container is accepted and the substituted Effect is rendered, but not that the shader looks the
same as the original.

Offline coverage added in this phase: 10 tests (container header/payload, invalid/truncated/unaligned
input, double packaging, bad magic/headerSize/reserved/payload, raw rejection by the loader, invalid
container rejection). `Asher.Services.Tests` total: 364/364.

## 1. Why v2

v1 replaces `Texture2D` only. `ContentAssetLoader.TryLoadReplacement` is a static switch on the
requested type and falls back for everything else. Adding Song/Effect inside that switch would put
type-specific construction, metadata and disposal rules into the manager wrapper. v2 keeps the
working v1 flow (ContentManager subclass + per-manager session) and moves asset construction behind
a loader contract selected by declared type.

## 2. Manifest (v2) and v1 compatibility

Activation file: `<game>/Asher/patches/content-v2.json`. When present, v2 is used exclusively; when
absent, v1 reads `<game>/Asher/patches/content.json` exactly as today. The two manifests are never
merged.

```json
{
  "manifestVersion": 2,
  "mod": { "id": "asher.example", "name": "Example", "version": "1.0.0" },
  "format": "2.0.0",
  "changes": [
    {
      "action": "Load",
      "target": "gfx/ui/main_menu",
      "type": "Texture2D",
      "fromFile": "assets/main_menu.png",
      "enabled": true
    },
    {
      "action": "Load",
      "target": "voice/Narration/narration_000",
      "type": "Song",
      "fromFile": "assets/narration_000.wma",
      "enabled": true,
      "metadata": { "durationMilliseconds": 62000 }
    },
    {
      "action": "Load",
      "target": "shaders/filter",
      "type": "Effect",
      "fromFile": "assets/filter.fxo",
      "enabled": true
    }
  ]
}
```

Rules:

- `manifestVersion` absent → `1`; `type` absent → `Texture2D`; `format` kept for compatibility.
  A v1 file parses unchanged and produces the same replacement map as today.
- `mod` is optional metadata for diagnostics/UI; it does not affect loading in v2.0.
- `action` supports `Load` only (v1 behavior). Other actions are rejected per entry with a warning.
- `type` is matched case-insensitively against registered loader type names; unknown types are
  rejected per entry (warning), not fatal.
- `fromFile` stays relative to `Asher/patches/` and is canonicalized; escaping the patches folder is
  rejected before any I/O.
- `metadata` is loader-owned. Its schema is validated by the loader (e.g. Song requires
  `durationMilliseconds > 0`; Texture2D ignores it).
- Duplicate normalized targets: last enabled entry wins (v1 dictionary semantics), warning logged.
- Invalid entries never abort the whole manifest; valid entries still load and failures fall back.

## 3. Loader contract

```csharp
interface IAssetReplacementLoader
{
    string TypeName { get; }                        // "Texture2D", "Song", "Effect"
    string AssetTypeFullName { get; }               // CLR type produced, for pre-load validation
    bool CanLoad(Type assetType);                   // exact type check, no inheritance tricks
    bool TryLoad(AssetLoadContext context,          // manager, asset type, file path, metadata, log
                 out object value, out string error);
    bool OwnsInstance { get; }                      // session disposes the value on Unload
    IReplacementDisposalPolicy DisposalPolicy { get; } // null for unconditional disposal
}
```

- The registry maps `TypeName` → loader and validates every requested manifest type at Apply time
  (`TryValidateTypeNames`), including conflicts between loaders that declare the same
  `AssetTypeFullName`. Selection later uses the requested `Load<T>` type; a mismatch falls back.
- `PatchedContentManager.Load<T>` becomes: registry lookup by target → entry type → loader for `T`
  (mismatch falls back and logs once) → `TryLoad` → serve/cache; any failure falls back to
  `base.Load<T>`.
- Cache key remains `assetName` (v1). Requesting the same asset as a different type keeps v1's
  explicit `ContentLoadException` type-conflict behavior.
- Ownership: only loaders that create new instances set `OwnsInstance=true` (Texture2D, Song,
  Effect). On `Unload`, the session disposes owned values once, then calls `base.Unload()`; failures
  are logged and do not skip `base.Unload()`.
- Loaders never touch the game's XNB path; original content is always `base.Load<T>`.

### Loader notes from the audits

| Type | Construction | Metadata | Disposal |
|---|---|---|---|
| Texture2D | `Texture2D.FromStream(GraphicsDevice, stream)` via reflection (v1 code) | none | owned, dispose on Unload |
| Song | internal `Song(string name, string filename, int durationMs)` via reflection; `Song.FromUri` rejected (spaces/zero duration) | `durationMilliseconds` from manifest | owned; disposal deferred while `MediaPlayer` still references it |
| Effect | `new Effect(GraphicsDevice, byte[] fxo)` via `IGraphicsDeviceService` | compiled Effect metadata (parameters/techniques/passes) validated against the target contract; manifest `metadata` ignored | owned, dispose on Unload |

## 4. Lifecycle

1. **Apply** (PreInit/Harmony): v2 activates only when `content-v2.json` exists. Load manifest,
   validate paths/types against registered loaders, validate the registry, build the target map.
   Invalid entries are dropped with diagnostics; fatal manifest/registration errors install no hooks.
2. **Wrap** (`Dust.Game1..ctor` postfix): wrap the 13 static `ContentManager` fields and
   `Game.Content` with the v2 manager (v1 uses its own manager when no v2 manifest exists).
3. **Load** (lazy, per asset): loader executes only when the game requests a matching target.
4. **Serve**: cache per manager; log `served`/`served cached`.
5. **Fallback**: any loader/validation failure logs once and returns original content.
6. **Unload**: dispose owned replacements (respecting disposal policies), clear cache, then
   `base.Unload()`.
7. **Reload/disable**: not supported in v2.0. Configuration is read once at Apply; changing it
   requires a game restart. This matches v1 and avoids lifetime races. Hot reload is an open
   question, not a requirement.

## 5. Compatibility and scope

- v1 `Texture2D` behavior, manifest fields, path rules, logging and tests must not change.
- v2 is additive and opt-in: a `content-v2.json` manifest activates the v2 path; without it, v1 is
  the default. No flag or configuration outside that file is required.
- Initial type scope: **Texture2D (required) → Song (second) → Effect (last)**.
- Effect architecture is not blocked by ContentPatcher: the loader consumes an XNA-wrapped `.fxo`
  container and the packager is implemented. The Windows SDK `fxc` produces the D3D9 payload; no
  VS2010/XNA Game Studio/DirectX SDK is required for this path. Raw `fxc` output is rejected by XNA
  and by the v2 loader; the packager must be used.
- Song does not need a new subsystem for architecture reasons; it needs loader metadata and a
  playback-aware disposal policy, implemented by `SongReplacementLoader` and covered in
  `Asher.Services.Tests`.
- FNA/Linux remains out of scope (different content pipeline).

## 6. Implementation stages

Each stage is independently testable; no stage requires running Dust until stage 6.

| # | Stage | Deliverable | Status |
|---|---|---|---|
| 1 | Manifest v2 parser + model | `type`, `metadata`, `manifestVersion`, v1 defaults | **Done** (Phase 1) |
| 2 | Loader registry + contract | `IAssetReplacementLoader`, registry, type selection, pre-load validation | **Done** (Phase 1/2) |
| 3 | Port Texture2D loader | v1 behavior preserved behind loader | **Done offline** (Phase 2) |
| 4 | Song loader | Song loader + metadata + disposal policy | **Done**; `voice/Narration/narration_000` was created, delivered and **played** in the Dust runtime (§12). Playback-aware disposal remains unexercised |
| 5 | Effect loader | Effect loader over XNA-wrapped FXO bytes | **Done**; packager + harness accepted; `shaders/filter` and `shaders/mask` validated in Dust runtime. `shaders/bloom` delivered without observed use; `shaders/refract` not validated (§12) |
| 6 | Runtime readiness | staging session, kill switch, logs | **Partially exercised**: the minimal launcher path ran Dust with `content-v2.json` on a Win7 guest (§12). Staging session itself remains unstarted and needs explicit authorization |

Validation levels: **A offline** (parser, contracts, path rules, loader selection, fallback,
lifecycle with doubles), **B harness** (XNA-simulated replacement, cache, disposal, ContentPatcher ↔
loader integration), **C runtime** (isolated staging; requires a separate authorization).

## 7. Risks / open questions

- Hot reload of the manifest (startup-only) — deferred.
- Multiple mods/manifests and priority/merging (`mod.id` alone does not define it) — deferred.
- Song metadata: duration is manifest-supplied because `Song` from the internal constructor does not
  probe the file; MP3 playback is still unverified.
- Song deferred disposal: a Song still active when the manager unloads is retained until process
  exit. The policy is covered offline; in the only runtime run that played a replaced Song, the manager
  holding it was never unloaded, so runtime disposal stayed unobserved (§12).
- Effect toolchain: the installed Windows SDK `fxc` with `/T fx_2_0` is deprecated; future SDKs may
  remove it. The packager and container format are stable for this runtime, but the raw effect must be
  regenerated/kept as an artifact. Dust runtime validation covers `shaders/filter` and `shaders/mask`
  (§12); `bloom` is delivery-only and `refract` is unvalidated in the game.
- The earlier XNA harness supported Reach and HiDef profiles; the original `filter.xnb` is HiDef, so
  the original-vs-replacement comparison ran only on HiDef. Reach proved replacement construction.
  The harness source was retired when the Effect/Song loaders were consolidated into v2.
- MediaPlayer global state: the playback-aware policy has offline coverage only; runtime behaviour needs
  a manager `Unload` while a replaced Song is playing (§12).
- Asset cache is per manager (13 managers + `Game.Content`). Runtime runs exercised wrap and serve
  (`cache=1 owned=1`) and disposal on `Unload` for `Texture2D`; cross-manager sharing and leak behaviour
  with several replacements loaded at once is still unmeasured.
- Offline tests exercise the loaders, session, parser and registry; the runtime path exercises the
  Harmony hook and the real manager wrappers, but not every asset type in every scene.

## 8. Explicit non-goals for v2.0

- No new asset types beyond Texture2D/Song/Effect.
- No editing of `.xnb` files or of the game installation.
- No automatic config reload, no mod dependency graph, no asset hot-swap.

## 9. Dust asset inventory (static, 2026-12-10)

Source: GOG `DustAET.real.exe` (SHA-256
`c4ae519b7ea331ca69d25a967aa95809c2c49d87683b161ec263aa1ea930c70c`), decompiled read-only.
The 13 static `ContentManager` fields plus `Game.Content` were confirmed. There are **61**
`ContentManager.Load<T>` call sites:

| Type | Sites | Examples (logical names) | v2 loader | Harness | Dust runtime |
|---|---:|---|---|---|---|
| `Texture2D` | 42 | `gfx/ui/main_menu`, `gfx/ui/loadTex`, `gfx/portraits/portrait_XX`, `gfx/backgrounds/mapTexture_N`, `gfx/chars/sprites_01_N` | Yes | Yes (v1/v2) | `gfx/ui/main_menu` and `gfx/ui/1x1` visually confirmed; `gfx/ui/nav_elements` delivered but not visible in the menu tested |
| `Song` | 4 | `voice/endcredits`, `voice/Narration/narration_N`, `voice/<script>/<id>` | Yes | Yes | `voice/Narration/narration_000` created, delivered and played; disposal unobserved |
| `Effect` | 4 | `shaders/filter`, `shaders/refract`, `shaders/bloom`, `shaders/mask` | Yes | `filter` only | `filter` and `mask` influence confirmed; `bloom` delivered, no visible use; `refract` none |
| `SpriteFont` | 5 | `Fonts/Arial`, `BigFont`, `SmallFont`, `SmallFontNoKern`, `dust_glyphs` | Feasible (§14) | No | No |
| `Video` | 6 | `video/splash`, `chapter`, `cutscene_N`, `bg_N`, `worldmap_video_N` | Feasible (§14) | No | No |

- `SoundEffect`, `TextureCube`, `Texture3D` and `Model` have **no** `ContentManager.Load<T>`
  call sites. Audio is XACT (`AudioEngine`/`WaveBank`/`SoundBank` under `Content/sfx`), not an XNA
  content asset.
- **Music is XACT, not `Song`.** `content/sfx/music_sounds.xsb` holds the music cues (`forest`,
  `glade`, `boss1`, `beauty`, `snow`, `cave`, `villageforest`, …) and plays samples from
  `music_wavs.xwb`. The only `Song` assets in the game are `voice/endcredits` and
  `voice/Narration/*`. A region soundtrack therefore **cannot** be replaced through the v2 Song
  loader or a `content-v2.json` entry; replacing it requires swapping XACT banks, which is outside
  ContentPatcher's scope.
- `DustContent` loads the initial character sheets through `Character.LoadDustTextures`; the other
  12 managers cover title, inventory, maps, backdrop, destruction, large assets, enemies and
  portraits. `NavManager` and global UI/fonts/effects use `Game.Content`.
- Dynamic names (portraits, narration, map textures, cutscenes, backdrops) are composed at runtime;
  replacements must target the normalized logical name, not a class/field name.

Roadmap implications: Texture2D is the highest-value and already validated path. Effect is validated
for `shaders/filter` in the Dust runtime (§12); the other Effect targets and Song still have only
loader/harness coverage. `SpriteFont` would need an `.xnb` font parser
(glyphs, cropping and kerning tables) plus reflection; `Video` would need manifest-supplied metadata
and media ownership/lifecycle work. Neither is justified for v2.0 without demand.
`SoundEffect`/3D/Model should not be implemented because the game does not load them through
ContentManager.

### 9.1 Assets loaded outside `ContentManager`

The inventory above counts `ContentManager.Load<T>` call sites only. The game also reads files
directly from `data/`, bypassing the content pipeline. The v2 session wraps `ContentManager` only, so
these families cannot be targeted by `content-v2.json` today.

| Family | Files | Loader | Mechanism | Interceptable | State |
|---|---:|---|---|---|---|
| Character animations + sprite bounds | 87 `.anm` | `Dust.CharClasses.CharDef..ctor(string, CharacterType)` | `File.Open("data/chars/<name>.anm")` + `BinaryReader` | Harmony prefix + `.anm` parser | Feasible, not implemented |
| Dialogue scripts | 46 `.dsc` | `Dust.HUD.DialogueScript` constructor | `File.Open("data/dialogue/<name>.dsc")` + `BinaryReader` | Harmony + `.dsc` parser | Feasible, not implemented |
| Map geometry | 226 `.map` | `Dust.MapClasses.Map` | `File.Open("data/maps/<name>.map")` + `BinaryReader` | Harmony + `.map` parser | Feasible, high risk |
| Backdrop/layout definitions | 26 `.dst` | `Dust.MapClasses.Map` | `StreamReader("data/mapdefs/mapTexture_N.dst")` | Harmony + text parser | Feasible, not implemented |
| Navigation meshes | 13 `.nav` | `Dust.NavClasses.NavManager` | `File.Open("data/navs/<name>.nav")` + `BinaryReader` | Harmony + `.nav` parser | Feasible, not implemented |
| Localized text | 0 shipped | `Dust.GetText` | `StreamReader("data/text/<lang>/<file>.txt")` | none needed | Unsupported (dead path) |

Facts that constrain any future implementation:

- Paths are built by string concatenation and opened relative to the process working directory. There
  is no central resolver to hook, so every family needs its own patch target and its own format
  parser or stream-injection strategy.
- `Dust.GetText` exists and is constructed by `Game1`, but no method in the assembly calls
  `PopulateDictionary`, `PopulateList` or `PopulateString`, and the shipped build contains no `.txt`
  files. It is not a live asset family and must not be treated as a supported type.
- `.anm`, `.dsc`, `.map`, `.dst` and `.nav` names are composed at runtime. A future manifest would
  have to match the composed name, not a class or field name.
- The 2026-12-11 `DustAET.real.exe` SHA-256 is
  `2a06ecbc08078eeb3fc6593b6ede39f76e1275988aca0bcd2b8314e8c9027e23` (1,601,024 bytes, x86). The
  earlier §9 inventory cites the GOG build `c4ae519b…c70c`; counts are build-specific.

Evidence: direct file counts from the Steam installation; loader construction and `File.Open` /
`StreamReader` use from ILSpy 11.2.0.10050 output (INFERRED); XNA constructors from REA metadata
(CONFIRMED, see §14).

### 9.2 XACT banks — documented dependency, not a ContentPatcher type

`Dust.Audio.Sound`, `Dust.Audio.Music`, `Dust.Audio.VoiceManager` and `Dust.Audio.WeatherAudio`
construct XNA **XACT** objects from `Content/sfx/`: `AudioEngine` (`sfx_project.xgs`), `WaveBank`
(`*.xwb`) and `SoundBank` (`*.xsb`) — 24 `.xwb`, 21 `.xsb`, 1 `.xgs` in the shipped build. The music
soundtrack is XACT cues, not `Song`.

XACT banks are not loaded through `ContentManager`, so the v2 loader registry cannot serve them and no
XACT loader exists or is planned here. Replacing banks belongs to a separate runtime concern and is
outside Content Patcher v2. The dependency is recorded only so a modder does not expect music cues to
be replaceable through `content-v2.json`.

## 10. Runtime observability

The v2 Effect path logs: load start, target/file, XNA container accepted/rejected, creation
success/failure (only after `new Effect` returns), parameter names, technique names and pass counts,
contract rejection, cache/serve status, fallback cause, and `Unload` start/completion including
disposed/deferred/failed counts. `Unload` is idempotent and preserves the Song playback-aware policy.

Every wrapped manager carries a stable identity for the process lifetime, logged as
`managerId=CM-NNNN` plus its `RootDirectory` at wrap time and on every request/serve/unload line:

```
[ContentPatcherV2] Manager wrapped managerId=CM-0007 root='Content'
[ContentPatcherV2] Served 'gfx/ui/main_menu|...Texture2D' from 'main_menu.png' (new, ...) managerId=CM-0003
[ContentPatcherV2] Unload start: cache=1 owned=1 deferred=0 managerId=CM-0003
[ContentPatcherV2] Disposed replacement 'Texture2D' managerId=CM-0003
[ContentPatcherV2] Unload complete: disposed=1 failed=0 deferred=0 cache=0 managerId=CM-0003
```

Identity comes from a process-wide counter, never from the root directory: the 13 static managers and
`Game.Content` all report `root='Content'`, so the root alone cannot distinguish them. The id is a
string on the wrapper — no registry, no strong references.
No `ProcessExit` disposal is registered: `RuntimeEntry.Shutdown` does not enumerate managers and no
safe global unload exists; this remains a documented limitation.

## 11. Runtime validation and isolation status

- **Effect container:** XNA-wrapped `.fxo` (16-byte envelope) is required; raw `fxc /T fx_2_0`
  output is rejected. The packager is `Tools/Asher.ContentPatcher.EffectPackager`; the real XNA
  harness accepted the packed `filter` artifact in HiDef and Reach.
- **Toolchain:** Windows SDK `fxc` 10.0.26100 with `/T fx_2_0`; a legacy VM is not required for this
  path. The target is deprecated and the generated artifact must be preserved.
- **Inventory:** static GOG inventory is in section 9. Runtime status per type is in §12: `Texture2D`
  (`gfx/ui/main_menu`, `gfx/ui/1x1`) and `Effect` (`shaders/filter`, `shaders/mask`) have visual
  confirmation, one `Song` (`voice/Narration/narration_000`) was played, `shaders/bloom` was delivered
  without observable use, and `shaders/refract` was not attempted. `SpriteFont`/`Video` have no loader;
  `SoundEffect`/3D/Model are not loaded through ContentManager.
- **Isolation:** the planned architecture is a dedicated local standard user (`<test-account>`) plus
  targeted NTFS ACLs and a physical disposable copy at `<test profile>\AsherEffectTest\game`.
  The current host ACLs are permissive (`Authenticated Users:(M)` on the data drive and several
  personal directories), so **provisioning is not ready**: ACL hardening, backup/restore verification,
  copy hashes and effective-access tests are still required.
- **Execution gate:** `allow_runtime_launch` remains absent/false. Authorization is split into
  separate stages: create user, apply ACLs, create copy, validate permissions, then execute Dust.
  No stage authorizes the next automatically. The full plan is in `RUNTIME-ISOLATION.md`.

## 12. Runtime Validation — Windows / XNA

Validation performed 2026-12-11. It exercises the **minimal launcher path**, not the Electron
manager and not the staging session.

### Environment

- Windows 7 SP1 x86, build 6.1.7601.
- .NET Framework 4.7.2 (`Release` = 461814).
- XNA Framework 4.0 present in the GAC (`Microsoft.Xna.Framework{,.Game,.Graphics,.Xact}`).
- Dust GOG clientless, isolated copy at `<test game folder>` (original install untouched;
  `DustAET.exe` renamed to `DustAET.real.exe`, `Asher.Launcher.exe` installed as `DustAET.exe`,
  payload under `Asher\` and `Asher\Mods\`).
- ContentPatcher v2 activated by `<game>/Asher/patches/content-v2.json`; no other configuration.

### Results

| Tipo | Asset | Resultado |
|---|---|---|
| Texture2D | `gfx/ui/main_menu` | **PASS** — substituição visual confirmada |
| Texture2D | `gfx/ui/1x1` | **PASS** — fundo/UI magenta no menu |
| Texture2D | `gfx/ui/nav_elements` | **ENTREGUE**, sem alteração visível no menu testado |
| Effect | `shaders/filter` | **PASS** — Effect criado, contrato validado e servido |
| Effect | `shaders/filter` invertido | **PASS** — influência visual confirmada |
| Effect | `shaders/filter` pass-through | **PASS** — resultado visual equivalente ao original |
| Effect | `shaders/mask` | **PASS** — criado (`MaskTexture`, `Mask:1`) e aplicado na transição de tela |
| Effect | `shaders/bloom` | **ENTREGUE**, sem utilização visual observada (ver abaixo) |
| Effect | `shaders/refract` | não testado |
| Song | `voice/Narration/narration_000` | **PASS (parcial)** — criado, entregue e reproduzido; descarte não observado |

Representative log lines (ContentPatcher v2 runtime log):

```
[PreInit] Módulo executado com sucesso: Content Patcher Config
[PatchModuleLoader] Aplicando módulo: Content Patcher
[ContentPatcherV2] Activated with 1 replacement(s) from '...\Asher\patches\content-v2.json'
[ContentPatcher] Hook installed: Dust.Game1..ctor (token 0x060013DC)
[ContentPatcher] Game1 content managers: found=13 wrapped=13 already=0 failed=0
[ContentPatcherV2] Served 'gfx/ui/main_menu|...Graphics.Texture2D' from 'main_menu.png' (new, cache=1 owned=1 deferred=0)
```

```
[ContentPatcherV2] Requested 'shaders/filter|...Graphics.Effect'
[ContentPatcherV2] Effect container accepted target='shaders/filter' bytes=1692
[ContentPatcherV2] Effect created target='shaders/filter' parameters='burn,saturation,r,g,b,brite' techniques='Filter:1'
[ContentPatcherV2] Served 'shaders/filter|...Graphics.Effect' from 'filter-wrapped.fxo' (new, cache=1 owned=1 deferred=0)
```

```
[ContentPatcherV2] Effect created target='shaders/mask' parameters='MaskTexture' techniques='Mask:1'
[ContentPatcherV2] Served 'shaders/mask|...Graphics.Effect' from 'mask-wrapped.fxo' (new, cache=1 owned=1 deferred=0)
```

```
[ContentPatcherV2] Requested 'voice/Narration/narration_000|...Media.Song'
[ContentPatcherV2] Served 'voice/Narration/narration_000|...Media.Song' from 'narration_000.wma' (new, cache=1 owned=1 deferred=0)
```

### `bloom` — delivery without observable use

`bloom` is **not** dead content and it is **not** a contract failure. Static inspection of
`DustAET.real.exe` (GOG build, SHA-256 `c4ae519b…c70c`) shows:

- `Dust.Game1.LoadInitContent` loads all four shaders (`filter`, `refract`, `bloom`, `mask`) into
  `filterEffect`, `refractEffect`, `bloomEffect`, `maskEffect` — unconditionally, at boot.
- `Dust.Game1.DrawGame(GameTime, float)` uses `bloomEffect` and `bloomTarget` inside a block guarded by
  a per-frame float argument (`arg2 < 1.0` branches away) and by `longSkipFrame == 1` (otherwise the
  block is skipped). `maskEffect` is applied right after `SpriteBatch.Begin` with no such guard in the
  inspected window; `filterEffect` is guarded by a `settings` property.

So a conditional usage path exists. The inverted replacement was created and delivered, and produced no
visible change in the scenes tested. **Which guard was unsatisfied was not observed** — the runtime never
reports that information, and inferring it would be a guess. This is the canonical example of §13's
level 3 vs level 4: delivery is not rendering.

### Song — playback and lifecycle

`voice/Narration/narration_000` was replaced by a copy of the game's own `endcredits.wma`, which makes
the substitution audible. Playback was confirmed by ear in the opening cutscene — the credits music
played where the narrator's voice belongs. That is level 4 evidence for `Song`.

Lifecycle stayed unproven: after the `Served` line, no `Unload start:` with `cache=1` appears in the
session, and the only later unload reports `cache=0` (a different manager). The playback-aware policy was
therefore never evaluated in runtime. `durationMilliseconds = 180000` in that test was an approximation,
not a measurement of the file — the loader does not probe duration.

The control-positive run produced no `ERROR`, no `WARN` and no fallback to the original asset.
Replacing the manifest's `fromFile` with a deliberately inverted shader changed the rendered image,
which proves the substitute sits in the draw path rather than only in the content cache; a
pass-through variant restored the original look, which proves the sampler/UV usage is equivalent.

### Host execution (Windows)

The same launcher path runs on the Windows host, using an isolated staged working copy instead of
the VM:

- Windows x64, .NET Framework 4.8, XNA 4.0 in the GAC, no extra configuration.
- Copy produced by the Staging feature (`<staging root>\<installation>\<session>\game`), 897 files,
  no reparse points, its own empty `saves` directory.
- Logged sequence: `Activated with 1 replacement(s)` → `Hook installed: Dust.Game1..ctor` →
  `Game1 content managers: found=13 wrapped=13` → `Manager wrapped managerId=CM-0001 … CM-0014` →
  `Served 'gfx/ui/main_menu|Texture2D' … managerId=CM-0003` → `Unload start: cache=1 … managerId=CM-0003`
  → `Disposed replacement 'Texture2D' managerId=CM-0003` → second `Unload` on the same manager reports
  `disposed=0`.
- No save directory was created and the original installation was not touched.

This confirms the runtime path is not VM-specific. It does **not** imply host and VM behave identically
for every asset.

### Explicit limitations

- What is proven: the **Effect replacement infrastructure works in the real Dust runtime** — the
  container is accepted, `new Effect` succeeds, the target contract is validated, and the game
  renders with the substituted object.
- **Visual equivalence of the original shader is not proven.** The inverted probe produced a dark,
  blurred image instead of an inversion, which isolates the difference to colour math (weights and
  semantics of `brite`/`saturation`/`burn`, tint scale), not to sampling.
- The semantics of the original parameters (`burn`, `saturation`, `brite`, `r`, `g`, `b`) still
  require specific investigation if visual fidelity becomes a requirement. `EffectTargetContract`
  validates names, techniques and passes — it does not express parameter semantics.
- `shaders/bloom` was delivered but produced no observable change; a conditional usage path exists in
  IL, and the unsatisfied guard was not identified. `shaders/refract` was not attempted.
- Equivalence for `Effect` and `Song` means "the game used our object", never "it looks or sounds like
  the original".
- The playback-aware `Song` disposal policy was not exercised in runtime: the serving manager was not
  unloaded while a replaced Song was in use.
- Validation used the GOG clientless build. It does not prove compatibility with other builds or
  distributions of the game.
- The manager (Electron 35) and `Asher.Host` (net8.0) do not run on Windows 7; only the net472
  launcher path was exercised.

## 13. Guarantee levels

Five levels describe what happens to a replacement. They are **not** a sequence an asset must pass to be
accepted: levels 4 and 5 depend on execution conditions and on events the game owns.

| Level | Meaning | Who is responsible | Typical evidence |
|---|---|---|---|
| 1. Manifest accepted | configuration, path and declared type accepted | Asher | `Manifest target='…' type='…'` |
| 2. Structural compatibility | asset built and the type contract satisfied | Asher | `Effect created … parameters=…`, container accepted |
| 3. Delivery | substitute object returned to the `ContentManager` | Asher | `Served '…' from '…'` |
| 4. Utilization | the game actually uses the object in a scene | **game behaviour** | visual or audible change |
| 5. Lifecycle | ownership, cache and disposal respected | Asher, **subject to the game's unload events** | `Disposed replacement`, `Deferred dispose`, `Unload complete` |

What this means in practice:

- **`Served` means delivery to the `ContentManager`, and nothing more.** It does not mean the object was
  rendered, played or otherwise used. `bloom` is the reference case: delivered, never observed in use.
- **Absence of utilization is not, by itself, an incompatibility of the mod.** The asset can be valid and
  still not be reached by the scene being played.
- **Structural failure must fall back with a diagnostic.** Level 1–2 failures log a reason and serve the
  original asset; they are errors of the replacement.
- **Lifecycle is administered by Asher, but only when the game unloads.** No `Unload`, no disposal event.
  A delayed disposal (`Deferred dispose`) is a deliberate outcome to protect a resource still in use, not
  a failure.
- **Structural compatibility is not visual or audible equivalence.** The contract checks names,
  techniques and passes; it never checks colour math, sampling or audio content.

### Decisions taken from the runtime work

1. The Effect contract does **not** require proof of rendering. Requiring it would demand graphics
   instrumentation and would fail assets whose use depends on game state.
2. Modders are not asked to investigate the game's internal conditions (which scene loads what, which
   guard gates a pass). That knowledge belongs to Asher's diagnostics and to compatibility notes.
3. No manifest field exists — or will be required — for declaring utilization. The manifest describes
   intent and assets, not runtime outcomes.
4. The Song playback-aware policy stays as implemented: keep the resource alive while `MediaPlayer` still
   references it, retry on the next `Unload`.
5. Manager identity in `Unload` logs was implemented after that observation: every wrapped manager logs
   `managerId=CM-NNNN` (§10), so unload lines can be attributed. Song disposal still depends on the game
   unloading the serving manager.
6. `bloom` (delivery ≠ use) and the narration `Song` (offline policy ≠ runtime disposal) are the two
   documented examples of these distinctions.

Guarantees per asset type:

| Type | 1 | 2 | 3 | 4 | 5 |
|---|---|---|---|---|---|
| Texture2D | yes | decode + type | yes | depends on the screen | dispose on `Unload` |
| Effect | yes | container + contract | yes | **conditional in the game** | dispose on `Unload` |
| Song | yes | header + duration | yes | depends on dialogue | playback-aware policy |

### Readiness

The three loaders have runtime evidence of real integration (delivered and, for the validated targets,
used). No known defect blocks a modder: failures are reported as fallbacks with reasons, and the
limitations above are about *coverage of specific assets*, not about the framework. The infrastructure is
**ready with limitations**, and those limitations are the ones listed in §12 and §7.

## 14. Compatibility matrix (Content Patcher v2)

States used in this table (they describe the *asset type*, not an individual file):

| State | Meaning |
|---|---|
| Supported | Replacement implemented and validated. |
| Partial | Implemented, with known coverage or lifecycle limitations. |
| Feasible | Extension point identified, implementation pending. |
| Investigating | Evidence insufficient. |
| Unsupported | Technical limitation demonstrated. |

| Asset type | State | Evidence | Main limitation / reason |
|---|---|---|---|
| `Texture2D` (UI, HUD, sprites, atlases, backgrounds, portraits) | **Supported** | v1 runtime evidence (V1 §12); v2 `gfx/ui/main_menu` and `gfx/ui/1x1` visually confirmed; loader/fallback/ownership tests | Visual equivalence is the modder's responsibility; only assets the game requests by that logical name are reachable |
| `Effect` (shaders) | **Partial** | Container + contract validated; `shaders/filter` and `shaders/mask` rendered in Dust; `filter` inverted and pass-through probes | `shaders/bloom` delivered without observed use; `shaders/refract` not attempted; parameter semantics (`burn`, `saturation`, `brite`) not validated |
| `Song` (voice, end credits) | **Partial** | `voice/Narration/narration_000` created, delivered and audibly played | Playback-aware disposal never exercised in runtime; duration comes from manifest metadata; music is XACT, not `Song` |
| `SpriteFont` | **Feasible** | 5 `Load<SpriteFont>` sites (`Fonts/Arial`, `BigFont`, `SmallFont`, `SmallFontNoKern`, `dust_glyphs`). `SpriteFont` exposes only an internal 8-parameter constructor `(Texture2D, List<Rectangle>, List<Rectangle>, List<char>, int, float, List<Vector3>, char?)` | Requires an `.xnb` SpriteFont parser (texture + glyph/cropping/kerning tables) or a custom font format, plus reflection; not implemented |
| `Video` (splash, chapters, cutscenes, backdrops, world map) | **Feasible** | 6 `Load<Video>` sites; `Video` exposes only an internal 7-parameter constructor `(GraphicsDevice, string, int, int, int, float, VideoSoundtrackType)`; playback is by file name through `VideoPlayer` | Needs manifest metadata (duration, width, height, FPS, soundtrack type) like Song; ownership/lifecycle unproven; not implemented |
| `SoundEffect`, `TextureCube`, `Texture3D`, `Model` | **Unsupported** | No `ContentManager.Load<T>` call sites in the shipped assembly | The game does not use them as content assets; nothing to replace |
| XACT banks (`.xgs`, `.xsb`, `.xwb`) | **Unsupported** | Loaded by `AudioEngine`/`SoundBank`/`WaveBank`, not `ContentManager` (§9.2) | Outside ContentPatcher; separate runtime concern |
| `data/chars/*.anm` | **Feasible** | 87 files; `CharDef..ctor` opens the file directly (§9.1) | Needs a Harmony prefix and an `.anm` parser; no shared file resolver |
| `data/dialogue/*.dsc` | **Feasible** | 46 files; `DialogueScript` opens the file directly | Needs a Harmony prefix and a `.dsc` parser |
| `data/maps/*.map` | **Feasible** | 226 files; `Map` opens the file directly | Large binary format; highest regression risk of the `data/` families |
| `data/mapdefs/*.dst` | **Feasible** | 26 files; `Map` opens the file with `StreamReader` | Text format, still requires a Harmony prefix |
| `data/navs/*.nav` | **Feasible** | 13 files; `NavManager` opens the file directly | Binary format; path errors break navigation |
| Localized text `.txt` | **Unsupported** | `GetText` is constructed but never called and no `.txt` ships | Dead path in this build; no asset to replace |
| Save data | **Unsupported** | Written through XNA `Storage`, not content | Out of scope by design |

Notes:

- **Feasible is not supported.** It states that a technical extension point exists; no code, manifest
  field or test exists for those types. Do not document them to modders as available.
- The `SpriteFont`/`Video` constructor facts are metadata observations (REA) on the shipped XNA 4 GAC
  assemblies; the internal access is the reason a loader needs reflection.
- The `data/` families cannot be reached by wrapping `ContentManager`; each would be an independent
  feature with its own parser, not a registration in the v2 loader registry.
- Validation at the time of this matrix (2026-12-11): ContentPatcher-named tests **85/85**
  (`dotnet test Asher.Services.Tests --filter ContentPatcher`), full `Asher.Services.Tests` 346/346 on
  this commit (the working tree also carries 32 unrelated Staging tests, 378/378), and the earlier
  standalone prototype suites were folded into `Asher.Services.Tests`; `Asher.Patching.ContentPatcher`
  x86 build 0 errors (14 CS8632 nullable warnings).
  This investigation changed documentation only; no new loader or test was added.



