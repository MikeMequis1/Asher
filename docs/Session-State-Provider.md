# Session State Provider

Independent in-process module that reads the current Dust session, normalizes it and publishes
immutable snapshots through the public SDK hub (`Asher.SDK.Session`). It does not integrate with
Discord or any external service. Rich Presence is the current Windows consumer; Session State is
also part of the Linux payload, where Rich Presence is intentionally absent.

## Separation from Rich Presence (2.2.0 decision)

**Decision: keep separate modules.**

- `Asher.Patching.SessionState` owns game reading, reflection binding, normalization, session
  timing and snapshot publication. `Asher.Patching.RichPresence` owns Discord IPC, presence text
  composition, polling, deduplication and reconnection.
- Their only shared contract is `Asher.SDK.Session` (`SessionSnapshot`, `SessionStateHub`,
  `ISessionStateSource`). Neither patch project references the other; the dependency points from
  the presentation consumer to the SDK contract, not from one module implementation to the other.
- Session State has an independent lifecycle and payload role: it is shipped on Linux (where
  Windows-only Rich Presence is excluded) and can be used by future consumers without Discord
  dependencies. Merging would either remove it from Linux or add Windows/Discord concerns to it.
- The Patch Manager hides Session State and keeps it synchronized with Rich Presence through
  `PatchManagerService.SyncDependencyState`: disabling Rich Presence moves Session State to
  `Asher/Mods/disabled`, so the user-facing Rich Presence toggle remains coherent while the
  collection module stays independently addressable by the loader.
- Evaluation of alternatives: unifying would save one assembly/project and one Harmony Dispose
  hook, but would increase coupling, duplicate/force Windows gating for the provider, change the
  Windows/Linux payload inventories, and complicate the module loader dependency model. The small
  runtime bookkeeping is justified by the reusable SDK boundary. No fusion was performed.

## Architecture

| Component | Responsibility |
|---|---|
| `Asher.Patching.SessionState.SessionStatePatch` | Harmony entry point; installs/removes the Update/Dispose hooks and registers the provider |
| `SessionMemberBinder` | Resolves `Dust.Game1` members by name/signature; records missing required/optional members |
| `ReflectionSessionStateReader` | Reads one raw state from the game thread; isolates each optional member |
| `SessionStateProvider` | Sampling throttle, session timing, normalization and snapshot publication |
| `Asher.SDK.Session.SessionSnapshot` | Immutable, game-independent contract |
| `Asher.SDK.Session.SessionStateHub` | Process-wide registration/lookup for consumers |
| `Asher.SDK.Session.ISessionStateSource` | Provider contract used by the hub |

The module is a normal `IAsherPatchModule` loaded from `Asher/Mods` and shipped in `DefaultMods`.
No game object is retained after a sample: only `FieldInfo`/`MethodInfo` metadata is cached.
Existing installations created before this module was added keep their current `Asher/Mods` contents;
they receive it on reinstall or by adding the DLL manually.

## Hook

Postfix on `Dust.Game1.Update(GameTime)` (resolved by name and signature, never by metadata token).
It runs on the game thread after the game update, so the sampled values belong to the completed
frame. A `Game.Dispose` postfix is installed when resolvable to stop sampling and unregister the
provider. Failures are caught and logged; they never propagate into the game loop.

Sampling is throttled to 250 ms. The last immutable snapshot remains readable between samples; the
hook itself only checks a timestamp per frame.

## Member resolution

Required: `Dust.Game1`, `Dust.Game1.Update(GameTime)`, `Dust.Game1.gameMode` (enum).

Optional, read when present:

| Group | Members |
|---|---|
| Location | `Game1.map.path`, `map.regionName`, `Game1.events.regionDisplayName` |
| Character | `Game1.character[0].HP`, `.MaxHP`, `.LifeBarPercent` |
| Progression | `Stats.LEVEL`, `XP`, `nextLevelXP`, `skillPoints`, `Gold`, `Completion`, `gameClock` |
| Life | `Stats.playerLifeState` |
| UI | `HUD.isPaused`, `HUD.inventoryState`, `HUD.dialogueState`, `Menu.menuMode` |
| Events/quests | `EventManager.currentEvent`, `curSideEvent`, `anyEvent`, `QuestManager.activeQuest.Count`, `completedQuest.Count` |

Missing optional members produce null fields and one warning listing them. Missing required members
prevent the hook and log an error. `Map.CheckMapName` is not used because it mutates event state.

Steam/GOG: the provider uses no `Dust.Steam` API, no `Program.CheckSteam`, no metadata tokens and no
distribution branch. The earlier member comparison showed the same names/signatures on both builds;
the provider is expected to work on both. Runtime validation on a real game is still required (this
phase did not execute the game).

## Normalized model

`SessionSnapshot` exposes nullable values so unknown is distinct from zero:

- `IsAvailable`, `GameMode` (`SessionGameMode`), `IsInGameplay`, `IsPaused`, `IsInMenu`,
  `IsInventoryOpen`, `IsInDialogue`
- `MapPath`, `RegionName`, `RegionDisplayName`
- `CurrentHealth`, `MaximumHealth`, `HealthPercentage`
- `Level`, `Experience`, `ExperienceToNextLevel`, `SkillPoints`, `Gold`, `CompletionPercentage`
- `PlayerLifeState`, `CurrentEvent`, `CurrentSideEvent`, `HasActiveEvent`
- `ActiveQuestCount`, `CompletedQuestCount`
- `SessionDuration`, `GameplayDuration`, `SavePlayTime`

`GameMode` mapping is centralized in `SessionModeMapper` with named constants matching the
observed `Dust.Game1.gameMode` enum ordinals: 0 MainMenu, 1 Game, 2 Menu, 3 WorldMap, 4 Quit,
5 UpSell, 6 Startup, 7 CreditsScroll; anything else maps to `Unknown`. The game assembly is loaded
at runtime, so the mapper keeps explicit named values (no compile-time dependency on a Dust enum)
and must be re-checked if another game build changes the enum.

`IsInGameplay` requires `Game` mode, not paused, inventory/menu/dialogue inactive and player life
state 0 (when known). Unknown optional values do not block gameplay classification.

## Session timing

- `SessionDuration`: wall-clock time since the current play session started (first `Game` mode after
  MainMenu/Startup/Credits/Quit). It continues through pause, menus, world map and map changes.
- `GameplayDuration`: accumulated only while `IsInGameplay` is true. Menus/loading/pause are not
  counted.
- `SavePlayTime`: `Stats.gameClock`, the save's accumulated play time. It is deliberately separate
  from both session counters.

Returning to MainMenu/Startup/Credits/Quit ends the session. Loading another save therefore starts a
new session; map changes and pauses do not.

## Consumer API

```csharp
if (SessionStateHub.TryGetSnapshot(out var snapshot) && snapshot.IsAvailable)
{
    // snapshot.GameMode, RegionDisplayName, Level, SessionDuration, ...
}
```

Snapshots are immutable and published with a volatile write; consumers can read from any thread.
`SessionStateHub.Unregister` clears the source and the cached snapshot when the provider stops.

## Performance

- One timestamp check per game frame.
- One raw state object + one snapshot allocation per 250 ms sample.
- Reflection values are boxed per sample; metadata is cached. No background threads.
- Optional member read failures are isolated and do not abort the snapshot.

## Tests

`Asher.Services.Tests` links the framework-agnostic provider/SDK sources and covers mode mapping,
full/partial snapshots, null game/map/character/HUD/stats, menu/pause/map transitions, session
start/end, save-time separation, throttling, stop/hub behavior, binder success/failure and fake
member reads. Real-game runtime validation remains outstanding.

## Static validation against the real assemblies

The binder was invoked through reflection against the real Steam and GOG assemblies without
executing the game:

- Steam `DustAET.real.exe` (`2A06ECBC…C9027E23`, MVID `1349f755…b6b3`): `IsUsable=true`,
  no missing required or optional members.
- GOG `DustAET.exe` (`C4AE519B…930C70C`, MVID `1bcf2078…42ff`): `IsUsable=true`,
  no missing required or optional members.

This found and fixed an overload ambiguity in `Dispose` resolution (`Dispose()` vs `Dispose(bool)`).
The runtime hook itself is still not executed in this phase.

Build identity is build-local; the validated provider DLL in Phase D.1 is SHA-256
`8B010AF9…D0668`, 33.280 bytes, MVID `ee9c30f9-cf46-448e-ba2c-fff235affeed`. Earlier
`DA415720…BEA6F` was the pre-fix build.

Runtime execution is still pending. XNA PC storage resolves saves under
`Environment.SpecialFolder.Personal\SavedGames\<entry-executable-name>\Save Files\Player1`
(installed XNA Storage assembly). A staging copy with the same executable name shares that
directory with the real install; use a separate Windows user/profile (or an approved VM) before
executing the game.

## Staging isolation status (2026-12-09)

- `%TEMP%\asher-d1-staging\SteamGameIsolated` uses `DustAETStaging.exe`; the renamed entry
  assembly resolves to `SavedGames\DustAETStaging`, not the real `DustAET` saves. The proof used
  the installed XNA Storage `GetGameTitle()` with renamed test executables.
- `%TEMP%\asher-d1-staging\GOGGameIsolated` uses `DustAETGOGStaging.exe` and the GOG assembly
  (`Game1.isSteam=false`, no Steam API imports). It is the safe runtime candidate because it
  avoids the Steam account entirely.
- The Steam staging still shares the real Steam account/app id; Steam achievements, stats and
  cloud state are not isolated. Do not run Steam staging without a separate Steam account/profile
  or a VM. Local save isolation alone is not sufficient.
- Probe rebuilt in staging only: SHA-256 `BDB38E63…BA21`, 9.216 bytes. It logs first sample,
  composite state changes (pause/menu/inventory/dialogue/gameplay), periodic summaries, save-time
  changes, region, HP/level and failures. It is absent from the production payload and real
  installs.

