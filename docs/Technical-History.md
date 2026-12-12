# Technical history and decisions

This page preserves **why** the current audio and content systems look the way they do. It is a
synthesis of earlier investigations, not a changelog and not a second reference manual: the
canonical descriptions remain in [Audio Replacement](Audio-Replacement.md) and the
[Content Patcher](content-patcher/CONTENTPATCHER-V1.md) documents.

It records what was tried, what was kept, what was discarded and what is still unproven, so a future
maintainer does not have to re-derive it from scratch.

---

## Audio Replacement

### Goal

Replace Dust's music cues with the user's own audio without editing the game, with clean fallback to
the original music, per-cue gain and a manager workflow.

### First approach: reconstruct the XACT music bank

Dust plays music through **XACT**: `Dust.Audio.Music.Play(string cue)` resolves a cue name to a
sound/track/wave inside `content/sfx/music_sounds.xsb` and the wave bank (`music_wavs.xwb`). The first
investigation therefore asked whether Asher could own the bank:

1. **Decode the XSB graph.** The cue table, cue→sound→track edges and the `PLAYWAVE` event were read
   from the shipped bank. The result was a verified graph of 20 cues, 20 sounds and 20 waves, with cue
   names and per-sound attenuation bytes taken from the same records.
2. **Re-pack the bank in an Asher-defined format.** A bank-specific importer wrote `asher.xsb2`
   (logical bank) and `music.xwb2` (wave bank) that preserved the ADPCM payload byte-for-byte, with
   independent readers/writers and explicit negative tests. This proved the bank could be represented
   without XACT and without game offsets.
3. **Prototype playback.** The imported ADPCM was decoded to PCM and played through XNA
   `SoundEffect`, then through **FAudio** streaming, with the real `Music.Play(string)` and
   `Sound.SetMusicVolume(float)` intercepted in a disposable game copy on a Windows 7 SP1 x86 VM.

The prototypes established three things that survived into production: the cue→wave mapping, the
per-cue attenuation values, and the takeover/fail-open behavior.

### Why `.xwb2` is not shipped or read at runtime

`asher.xsb2` and `music.xwb2` were **investigation formats**, not a distribution format:

- carrying the wave bank would ship game audio, which the project does not do;
- the feature's product requirement is to replace cues with the user's music, not to re-author or
  redistribute the soundtrack;
- generic XACT import is out of scope, and the importer was intentionally specific to the Dust bank.

The [Audio Replacement](Audio-Replacement.md) document describes the final runtime: a configured cue is
served from a **user WAV file**, streamed by FAudio; everything else stays on the original XACT path.
What remains from the bank investigation is the 20-entry cue table (names and wave ids) and the
attenuation table used to keep the original mix level.

### Final architecture (implemented)

| Layer | Component | Responsibility |
|---|---|---|
| Public API | `Asher.SDK.Audio.Music.Replace(cue, relativeAssetPath)` | Register a cue→asset mapping from a mod |
| Patch module | `Patches/Asher.Patching.Audio` | Module entry point and support-folder resolution |
| Hook | `HarmonyMusicHook` | Prefix on `Music.Play(string)` and `Sound.SetMusicVolume(float)` |
| Resolution | `AudioConfig`, `AudioCueResolver` | `audio.json` + SDK registrations; enabled state and per-cue gain |
| Mixing | `CueVolumeMap`, `GainMath` | Original cue attenuation and dB conversion |
| Playback | `AudioRuntime`, `AudioLifecycleController`, `AudioStreamController`, `PlaybackInstance` | Suppression, fail-open, transactional preparation, shutdown |
| Streaming | `AudioStreamProducer`, `PcmBufferQueue`, `WavPcmReader`, `FAudioBackend` | PCM16 WAV read on a producer thread, FAudio source voice, bounded buffer pool |

The original XACT implementation remains responsible for unconfigured cues, `silent`, `null` and any
preparation failure.

### Alternatives evaluated

| Alternative | Result |
|---|---|
| Replace/repackage the XACT wave bank at install time | Rejected: would distribute game audio and modify game data |
| XNA `SoundEffect` with a full decoded buffer | Rejected as production path: one large track needs ~184 MB and is not streamed |
| FAudio streaming of user WAV assets | **Chosen**: ~173 KB PCM queue, zero underruns in validation, app-local DLL |
| Generic XACT bank import | Not implemented: bank-specific layouts, no product requirement |
| ADPCM decode at runtime | Not needed once assets are PCM16 WAV; decoder stayed in the investigation |

### Known leftovers

The module briefly carried `Xwb2Exception`, `Xsb2Exception` and `AdpcmException` from the abandoned
bank path. They were unreferenced, had no runtime effect, and were removed in the opt-in module
cleanup; this note keeps the history because the file no longer exists in the source tree.

### Validation status

- Bank mapping and attenuation: all 20 cues re-read from the shipped bank.
- Automated tests: attenuation table, gain conversion/limits, config parsing, WAV validation, module
  path resolution.
- In-game and auditory: `forest` only, at several gain values, including shutdown with an active
  stream, map transition and save/load.
- The other 19 cues are mapped and covered by shared code, but were not heard in their maps.

### Timeline

| Stage | Milestone |
|---|---|
| 1 | Read the XSB graph; cue names, wave ids and attenuation bytes |
| 2 | Import into the Asher `.xsb2`/`.xwb2` investigation formats; byte-identical ADPCM payloads |
| 3 | Decode + XNA prototype; full-buffer memory cost measured |
| 4 | FAudio streaming feasibility (bounded memory, zero underruns) |
| 5 | In-game takeover, `null`/silent semantics, volume hook hardening |
| 6 | Production switch to user PCM16 WAV + `audio.json`; first listened replacement (`forest`) |
| 7 | Per-cue gain, Audio Manager UI, distribution and notices |

---

## Content Patcher

### Goal

Serve user-supplied assets in place of packed content without editing `.xnb` files, with a precise
fallback to the original asset.

### Architecture investigated

The game keeps 13 static `ContentManager` fields on `Dust.Game1` plus `Game.Content`. Intercepting
every manager created inside the constructor was chosen over patching `Game.get_Content`, because the
fields are created and assigned inside `Game1..ctor` and are not touched afterwards. The module
installs a postfix on the parameterless constructor, wraps the managers and delegates serving to a
per-manager `ReplacementSession` (cache, ownership, logging).

Asset requests flow through `PatchedContentManager.Load<T>`: registry match → per-session cache →
build the replacement (`Texture2D` for v1) → track ownership → return. Any miss, type conflict or
failure falls back to `base.Load<T>`.

### v1 contract

`Asher/patches/content.json` (`Format`, `Changes[]` with `Action`, `Target`, `FromFile`, `Enabled`)
plus `assets/`. Targets are asset paths without extension; entries are matched by name, with a
traversal guard on `FromFile`. The manager edits the same file and does not modify the game.

### v2 scope

`content-v2.json` is opt-in and adds `Song` and `Effect` loaders. Validation is per asset and
partial: `shaders/filter` and `shaders/mask` were exercised in the runtime; `shaders/bloom` was
delivered but not observed in use; `shaders/refract` and the remaining assets are not runtime-validated.
`SpriteFont`, `Video` and the `data/` formats are not implemented. FNA/Linux would need a separate
adapter, because the XNA private-field behavior is not shared.

### Decisions that matter

- **Per-type validation.** Each asset kind needs its own loader and runtime evidence; being able to
  replace a texture does not imply a song or shader works.
- **Per-manager cache and ownership.** Replacements are disposable and are released on `Unload`;
  sharing state across managers would break disposal order.
- **Opt-in module.** The module is not part of the default installed set (see the deployment note
  below), so a fresh installation reports "module not installed" until the DLL is present.
- **No hot reload.** The manifest is read when the game starts.

### Deployment note (current, verified)

The DLL is staged into the manager payload by `Asher.Host/InstallPayload.targets` (which copies each
`Asher.Patching.*` DLL that exists under `Patches/.../bin`), but it is **not** in
`DefaultModFiles`. The Patch Manager now installs it explicitly from the payload into
`Mods/disabled` (see [Opt-in modules](Patch-Manager-Opt-In-Modules.md)); the user still enables it
manually. This keeps the default set unchanged: a fresh installation does not deploy Content
Patcher, and the in-app hints that point to the Patch Manager are accurate as of this implementation.

### Known limitations

- Only `Texture2D` is production-validated; v1 covers the asset kinds listed in the canonical doc.
- No cache-hit measurement, no memory/timing data, and `Game.Content` replacement was not exercised in
  a real session.
- The 13 manager fields are XNA-specific; FNA/Linux needs its own investigation.

---

## Cross-cutting decisions

| Decision | Reason |
|---|---|
| No game assets (banks, WAVs, textures, assemblies) in the repository or payload | Copyright and licensing; only interoperability metadata is embedded |
| Investigate, then ship the smallest runtime | Bank readers and the ADPCM decoder were useful to learn the format, but the product only needs cue mapping + user WAVs |
| Fail open, never duplicate audio | A broken module must not silence the game; the original path stays authoritative |
| Opt-in feature modules | Content Patcher and Rich Presence have compatibility/risk profiles that do not belong in a default install |
| Separate Configured / Installed / Enabled / Available | Prevents the UI from claiming a feature runs when only its configuration exists |
