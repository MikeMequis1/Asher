# Content Patcher — Debugging Record

Investigation log for the `Asher.Patching.ContentPatcher` runtime mod (branch
`content-patcher-electron`). Records each approach tried, the exact error observed, and the
conclusion or fix. Keep this as an experiment record; the shipped design is what survives at the end.

> Source of truth for the current implementation is the code. This file documents attempts and
> why alternatives were rejected. Current status, architecture and limitations:
> [`docs/content-patcher/CONTENTPATCHER-V1.md`](content-patcher/CONTENTPATCHER-V1.md).

## Goal

Replace game assets (starting with `Texture2D`) at runtime from
`<game>/Asher/patches/content.json` + `assets/`, without editing `.xnb` files on disk.

## Environment facts (verified)

- Game: **Dust: An Elysian Tail**, Steam build.
- Executable swap model: `DustAET.exe` (11 KB Asher launcher) + `DustAET.real.exe` (1.6 MB game).
- Game runs on **.NET Framework 4.7.2**, **XNA 4.0** from the **GAC**
  (`Microsoft.Xna.Framework, Version=4.0.0.0, PublicKeyToken=842cf8be1de50553`). No local XNA DLLs
  next to the executable.
- Mods are loaded by `Asher.Launcher` -> `Asher.Runtime` -> `PatchModuleLoader` (Harmony 2.4.2 /
  MonoMod). Mod assemblies are read from `<game>/Asher/Mods`.
- Reflection over `DustAET.real.exe` (MetadataLoadContext) shows:
  - `Microsoft.Xna.Framework.Content.ContentManager`: `virtual T Load<T>(String)`,
    `T ReadAsset<T>(String,Action<T>)`. No `LoadAsset`. `Load<T>` is virtual with a real body.
  - **No `ContentManager` subclass** in the game assembly.
  - `Dust.Game1` declares 13 fields of type `ContentManager`
    (`DustContent`, `TitleContent`, `MapContent0..3`, `MapBackdropContent`, `DestructionContent`,
    `LargeContent`, `EnemyContent`, `InventoryContent`, `PortraitContent0/1`).
  - These fields are **static** (`GetFields` without `BindingFlags.Static` returns 0 at runtime;
    with `Static` they appear). This was a major misdiagnosis source.
  - `Dust.Game1` has `Initialize()`, `LoadContent()`, `LoadInitContent()`, `Update(GameTime)`,
    `Draw(GameTime)`; and it overrides/exposes `Content`.

## Attempt 1 — Hook `ContentManager.Load<T>` closed instantiations (original port)

- What: resolve `ContentManager` via `Assembly.LoadFrom`/`Assembly.Load`, enumerate asset types
  (`Texture2D`, `SpriteFont`, `Effect`, `SoundEffect`, `Song`), and `harmony.Patch` each
  `Load<T>.MakeGenericMethod(assetType)` with a non-generic prefix using `ref object __result`.
- Observed: `Could not hook Load<Texture2D>: System.NotImplementedException` (all types).
  Stack points at `Harmony.Patch` inside our code.
- Note: earlier attempt resolved the type with a **wrong assembly identity** (no PublicKeyToken),
  which alone can cause type-identity mismatches.

## Attempt 2 — Verify type identity / body

- Added logging: `ContentManager from 'Microsoft.Xna.Framework, Version=4.0.0.0, ...
  PublicKeyToken=842cf8be1de50553'; target Load<T>(String); virtual=True body=yes`.
- Result: identity **correct**, body present, still `NotImplementedException`.
- Conclusion: not an NGEN/identity problem at the resolution step.

## Attempt 3 — Open-generic patch + generic prefix (`LoadPrefix<T>`)

- What: patch the **open generic** definition once with a **generic** prefix; fall back to closed
  instantiations with `prefixDefinition.MakeGenericMethod(assetType)`.
- Observed (open generic):
  `System.NotSupportedException` in
  `MonoMod.Utils.MMReflectionImporter.ImportGenericParameter(Type, IGenericParameterProvider)`
  during `HarmonyLib.MethodPatcherTools.CreateDynamicMethod` -> `PatchFunctions.UpdateWrapper`.
- Observed (closed): still `NotImplementedException` at `UpdateWrapper`.

### Root cause (confirmed)

Harmony / MonoMod **cannot patch generic methods whose generic parameter comes from a GAC XNA
assembly**: Cecil's `ImportGenericParameter` does not support that assembly, and the closed-instance
wrapper also fails. This is a hard limitation, not a code error, and it is why all four historical
`more-patches` attempts failed. `HarmonyMethod.genericTypeArguments` (HarmonyX API) does not exist
in Lib.Harmony 2.4.2.

## Attempt 4 — Subclass instead of patching (current design)

Idea: do not patch the generic method at all. Subclass it.

- `PatchedContentManager : ContentManager` overrides `T Load<T>(string)` (ordinary C# override).
  It consults the registry and falls back to `base.Load<T>`.
- A Harmony **postfix on non-generic methods** swaps the game's ContentManager instances for
  `PatchedContentManager`.

Sub-step 4a — patch `Dust.Game1..ctor` postfix, wrap all `ContentManager` fields.
- Observed: `Wrapped 0 ContentManager field(s)`.
- First cause: at `.ctor` time the fields are still `null` (assigned later).

Sub-step 4b — also hook `Initialize`, `LoadInitContent`, `LoadContent` postfixes.
- Observed: still no wrap; `LoadContent prefix: 0/0 ContentManager fields set`.
- Cause: `GetFields(Instance|...)` returned **0** fields. The fields are **static**.

Sub-step 4c — hook `Microsoft.Xna.Framework.Game.get_Content` (declared on `Game`).
- `Dust.Game1` has no own `get_Content` override, so Harmony refuses the inherited one and points to
  the declared `Game::get_Content()`. Patched that instead. (Not sufficient alone: main-menu asset is
  served by one of the 13 field managers.)

Sub-step 4d — match fields by full type name instead of CLR `IsAssignableFrom`.
- Still `0/0`.

Sub-step 4e — full field dump at runtime.
- `__instance type='Dust.Game1' assembly='DustAET' fieldCount=0`.
- Metadata says 13 fields exist -> because the scan used `BindingFlags.Instance` only.

### Fix (applied)

Add `BindingFlags.Static` to every `GetFields(...)` call. The 13 content managers are **static
fields on `Dust.Game1`**. With the static flag they are visible and can be wrapped.

## Other findings / corrections

- `Candidate methods: Unload(); Load<T>(String); ReadAsset<T>(String, Action<T>)` confirmed XNA's
  real surface; there is no non-generic load method.
- `DustContent` etc. are **field names**, not a `ContentManager` subclass.
- Asher's `AssemblyLoader` log shows the runtime assembly is `DustAET` (from `DustAET.real.exe`);
  reflection on the live instance is the only reliable source of truth (metadata-only probes using
  `MetadataLoadContext` need the XNA DLLs copied out of the GAC into the resolver path).
- `ContentManager` private fields usable for cloning an instance: `serviceProvider` and
  `rootDirectory`; public ctor `ContentManager(IServiceProvider, string)`.

## Validation commands used

- Build mod: `dotnet build Patches/Asher.Patching.ContentPatcher/Asher.Patching.ContentPatcher.csproj -c Debug -p:Platform=x86`
- Deploy for testing: copy `bin/x86/Debug/Asher.Patching.ContentPatcher.dll` to
  `<game>/Asher/Mods/` (full reinstall is only needed for a clean `DefaultMods` deploy).
- Game logs: `<game>/Asher/AsherLogs/runtime_*.log` (`[ContentPatcher]` lines).
- Metadata probes: temporary `MetadataLoadContext` tool with GAC XNA DLLs in the resolver.

## Correção pós-Investigação 001 (2026-12-08)

Reanálise do mesmo assembly com REA (`inspect_managed_artifact` / `inspect_managed_members`) mudou
duas conclusões deste registro. Evidência: SHA-256 `2a06ecbc…7e23`, MVID
`1349f755-b660-4de1-a1ac-6de51e79b6b3`; detalhes em
`docs/investigations/001-contentpatcher-premise-validation.md`.

- Os 13 campos `ContentManager` são `static` (flags 17/22) e **não** têm `InitOnly`.
- Eles são criados e atribuídos **dentro de `Dust.Game1..ctor`** (13 `stsfld`, IL 101–473), e nenhum
  outro método escreve neles. A hipótese de "atribuição tardia em `SetResources`/`Initialize`/
  `LoadContent`" está superada; o postfix do construtor já vê os campos preenchidos.
- O `Wrapped 0` do Attempt 4a vinha dos `BindingFlags.Instance` sem `Static` (como o 4e concluiu), não
  de campos nulos no construtor.
- `SetResources` é `public static` e apenas ajusta cultures de resources; não toca nos
  `ContentManager`. O hook nele nunca foi instalado (busca `Instance`) e foi removido na Investigação
  002.
- Os getters `Get*Content` são `static`; o laço que os patcheava era código morto e foi removido. Os
  campos envolvidos no construtor cobrem esses getters.
- Divergência em aberto: o `TargetFrameworkAttribute` do assembly diz `.NETFramework,Version=v4.0,
  Profile=Client`; a versão efetiva do runtime do processo não foi medida.

## Known limitations (current)

- Only `Texture2D` is actually replaced; other asset types log a warning and fall back.
- Real main-menu replacement not yet confirmed after the static-field fix — verify next launch.

## Next steps

1. Confirm `Wrapped 13/13` after the static-field fix, then verify the main-menu texture swaps.
2. If a specific field manager is still bypassed, also wrap results of any getter that returns a
   `ContentManager`.
3. Keep `Game.get_Content` wrapped as a safety net for `Game.Content`-based loads.
4. Once confirmed, remove diagnostic logging and the temporary field dump.
