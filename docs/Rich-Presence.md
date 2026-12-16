# Discord Rich Presence

Status: implemented and validated in the isolated GOG staging. Windows-only adapter; the session
provider stays independent of Discord. The live merge with an auto-detected `DustAET.exe` remains
unproven; see the approval note below.

## Installation

The module deploys as a regular default mod with the Windows runtime payload. It appears in the
**Patch Manager** list under the **Configurable** tag (at the top of the list) and can be enabled or
disabled with the normal toggle. Its settings live in **Patch Configuration -> Rich Presence** only
while the module is enabled. Session State is hidden and follows Rich Presence automatically.

## Architecture

```
Dust game
  -> SessionStateProvider   (separate module: Asher.Patching.SessionState)
  -> SessionStateHub        (shared SDK contract in Asher.SDK.Session)
  -> PresenceComposer        (pure: snapshot + options -> presence activity)
  -> PresenceService         (poll, dedupe, throttle, reconnect, frozen session start)
  -> DiscordIpcTransport     (named pipe, handshake/error parsing, Windows-only)

PresenceModuleRunner         (thread, 5s config reload, last known-good config)
```

- Module: `Patches/Asher.Patching.RichPresence` (`Asher.Patching.RichPresence.dll`).
- Session State remains a separate module so it can also ship on Linux without Discord; the two
  projects communicate only through `Asher.SDK.Session`. See `docs/Session-State-Provider.md`
  (*Separation from Rich Presence*) for the decision and the Patch Manager dependency behavior.
- No Discord dependency in `Asher.SDK` or the session provider.
- Public Dust application id: `496580906916511764`.
- IPC: `discord-ipc-0..9`, handshake `{"v":1,"client_id":"496580906916511764"}`, then
  `SET_ACTIVITY` with `{"pid": <game pid>, "activity": {...}}`.
- The first Discord line is always the current activity (`Exploring`, `In a menu`, ...).
  The second line is the user-configured data.
- `PresenceSendResult` distinguishes a published activity, a Discord rejection, a transport
  failure and a disconnected transport. A rejection is not counted as sent.

## Investigation

| Question | Finding |
|---|---|
| Handshake / `client_id` | Opcode 0 with the public Dust application id; Discord answers `READY` and accepts `SET_ACTIVITY` without OAuth. |
| `client_id`, PID and displayed app | The application id selects the displayed game/icon; the PID identifies the game process. The response names `Dust: An Elysian Tail` and `application_id=496580906916511764`. |
| Public Dust application id | Compatible; confirmed in runtime. The id is present in `https://discord.com/api/v9/applications/detectable` (`dustaet.exe`, `icon_hash`, `cover_image_hash`). |
| Assets already registered | The detectable application exposes icon/cover hashes, but Rich Presence asset keys are not publicly enumerable. v1 does not send `assets`; Discord shows the application icon automatically. Custom images would require a dedicated Discord application with uploaded assets. |
| Discord Game Detection | Not disabled. Discord's local activity store suppresses the auto-detected `PLAYING` entry when an RPC activity with the same `application_id` (or name) already exists. The rendered activity is the RPC one, so it enriches/replaces the detected activity instead of adding a second one. |

### Runtime evidence

- Isolated GOG staging (`%TEMP%\asher-d1-staging\GOGGameIsolated`), Discord open.
- The user confirmed **one** Dust activity.
- States observed: main menu, gameplay, pause menu, world map, inventory, dialogue.
- Configurable second line observed: `Abadis Forest • Nível 24 • 18,5% • 2.040 ouro • 6 missões`.
- Missing/zero values are omitted; no artificial zeros (level 0, progress 0, gold 0, quests 0).
- Live config re-read: changing `gameplay.json` with the game open applied in about 5 seconds.
- Timer off: the `SET_ACTIVITY` frame has no `timestamps`; timer on: the same frozen start returns.
- Discord close/reopen: pipe failure and `Discord client not available`, then reconnect and send.
- Normal exit: `Module stopped` and the session hooks are removed.

### Limitation requiring approval

The staging executable is renamed (`DustAETGOGStaging.exe`), so Discord does **not** auto-detect it.
The live run proves a single RPC activity for the public Dust application, not the merge with the
auto-detected `dustaet.exe` process. The merge is proven by Discord's client logic (same
`application_id` suppresses the detected entry), not by a live run of the real executable.

A live merge proof would require running the real GOG/Steam installation (real saves and settings)
or a save-isolated copy named `DustAET.exe`, which would write to `SavedGames\DustAET`. That was out
of scope for this phase. Approve it explicitly if the live merge proof is required.

## Settings

New card **Discord Rich Presence** in Settings, after **Game mods**.

- Master toggle.
- Preview with sample data, explicitly marked as sample data.
- `Preview mode`: exploring, main menu, menu, inventory, dialogue, world map.
- Presets: minimal, standard, detailed, custom.
- Second-line fields: region, level, progress, gold, quests.
- Save time is visible but disabled in v1 until its semantics and loaded-save detection are resolved.
- Elapsed timer toggle; the timer always counts from the frozen session start.
- Preview shows the 128-character Discord limit and truncation.
- Restore defaults action.
- Privacy hint: selected data is visible to friends on Discord.

Defaults: standard preset, region and level enabled, timer enabled, progress/gold/quests disabled.
HP and exact XP are never published.

## Persistence

- New global fields in `AsherSettings` / `ApplicationSettingsDto`:
  `RichPresencePreset`, `RichPresenceShowRegion`, `RichPresenceShowLevel`,
  `RichPresenceShowProgress`, `RichPresenceShowGold`, `RichPresenceShowQuests`,
  `RichPresenceShowTimer`.
- `GameplayConfigWriter` mirrors them to the active installation's
  `Asher/Mods/config/gameplay.json` on gameplay settings save (all Asher-installed registrations),
  activation and launch (launched folder/staging copy).
- The settings model keeps one global value; no per-installation copies and no changes to other
  installations.
- The module reads the file at startup and re-reads it every 5 seconds, so changes apply during the
  session. The preset is a UI hint; the module consumes the resolved flags.
- A missing file means valid defaults. A transient read/parse error does not replace the last
  known-good configuration; the runner keeps it and logs the failure at most every 30 seconds.
- The master toggle can be enabled during a session: the runner starts even when the presence is
  disabled and the 5-second reload enables the service.

## Hardening (D.7)

- IPC: handshake validates `READY`/error; `SET_ACTIVITY` error frames are parsed and returned as
  `Rejected`, not as a successful publish. Rejections keep the connection and retry; transport
  failures disconnect. Unrelated dispatch events are skipped while waiting for the command
  response.
- Observability: connection/handshake failures and send failures are throttled; the per-frame
  debug logging was removed.
- Persistence: `PresenceConfigLoadResult` reports success/failure; the runner keeps the last valid
  config on transient errors.
- Dynamic activation: no restart is required to enable Rich Presence after launch, provided the
  module started (Windows).
- Region: only `RegionDisplayName` is published. The main menu/startup/quit do not show a region;
  gameplay/menu/world map use a localized “Dust world” fallback when the display name is missing,
  so internal identifiers such as `glade` are not exposed.

## Tests

- `dotnet test`: 270 passed (D.7), including simulated named-pipe IPC responses, config error
  scenarios and runner lifecycle/dynamic activation.
- `npm run test:ui`: 14 passed.
- D.7 re-ran `smoke:shell` and `smoke:payload`: PASS. `smoke`/`smoke:setup` were not re-run then
  because `smoke:setup` used to write the real `settings.json` and active `gameplay.json`; since
  Stage 76 all headless smoke scripts spawn the Host with a disposable `--data-dir`.
- `dotnet build Asher.sln -c Debug -p:Platform=x86`: 0 errors; the pre-existing `CS8604` warning
  remains.

## Known limitations

- Windows-only adapter.
- No custom images or buttons in v1; the public Dust application cannot receive uploaded assets.
- No party/secrets; single-player.
- The timer represents the process session, not the save play time.
- The live merge with an auto-detected `dustaet.exe` is not tested; see the approval note above.
- IPC error parsing is covered by a simulated named-pipe server and a test serializer shim, not by
  a live Discord rejection. The production serializer was validated indirectly by the runtime
  config reader and by the simple response contract.
- A rejected activity retries on the normal poll cadence; there is no long rejection backoff.
