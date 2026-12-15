# Audio Replacement

**Status:** first production version, Windows only.
**Validated in a running game on:** Windows x86, GOG build (Stage 35–36: `forest` only; see
*Validation scope*). Earlier runtime work also ran on Windows 7 SP1 x86; the per-cue and in-game
evidence for the other 19 cues is static/automated only.

The audio module replaces configured Dust music cues with PCM16 WAV assets while the game keeps
running. Unconfigured cues, `silent`, unknown cues and every failure path stay on the original XACT
implementation.

## Components

| Layer | Component |
|---|---|
| Public API | `Asher.SDK.Audio.Music.Replace(cue, relativeAssetPath)` |
| Patch module | `Patches/Asher.Patching.Audio` (`Asher.Patching.Audio.dll`) |
| Playback | FAudio 26.12 x86, PCM16 source voice, fixed 250 ms × 4 buffer pool |
| Assets | PCM16 WAV, mono/stereo, 8–192 kHz; full track streamed from disk |
| Config | `Asher/Mods/Asher.Patching.Audio/audio.json` |
| Log | `Asher/AsherLogs/audio.log` |

The module is loaded by the normal Asher runtime from `Asher/Mods/`. It needs:

```
Asher/Mods/
  Asher.Patching.Audio.dll
  Asher.Patching.Audio/
    FAudio.dll
    LICENSE
    THIRD-PARTY-NOTICES.md
    audio.json              (optional; absent = no replacements)
    <assets>.wav
```

The install payload ships `Asher.Patching.Audio.dll` and the support folder with `FAudio.dll`,
`LICENSE` and `THIRD-PARTY-NOTICES.md`. Users add `audio.json` and their assets. The deployment
copies only the explicitly listed support files; it never overwrites a user `audio.json`.

### Third-party dependencies

| Component | Version | Origin | License | Distributed? | Notes |
|---|---|---|---|---|---|
| FAudio | 26.12 (`fc207d3`) | github.com/FNA-XNA/FAudio | zlib | `FAudio.dll` in the module support folder, with `LICENSE` + `THIRD-PARTY-NOTICES.md` | Only audio backend. `native/README.md` has the build recipe and hash. |
| Lib.Harmony (`0Harmony.dll`) | 2.4.2 | github.com/pardeike/Harmony | MIT | Yes, by the Asher runtime into `<game>/Asher/0Harmony.dll` (source copy in `packages/Lib.Harmony.2.4.2/`, license at `packages/Lib.Harmony.2.4.2/LICENSE`) | Used for the `Music.Play`/`SetMusicVolume` hooks. |
| MonoMod.Core / Mono.Cecil | embedded in Harmony 2.4.2 | github.com/MonoMod, github.com/jbevain/cecil | MIT | Only embedded inside `0Harmony.dll`; no separate file | Not referenced directly by Asher code. |
| .NET Framework | 4.7.2 | Microsoft | Microsoft redistributable terms | No (platform prerequisite) | Module target framework. |
| `System.Web.Extensions` (`JavaScriptSerializer`) | Framework assembly | Microsoft | Framework terms | No (part of .NET Framework) | Used to parse `audio.json`. |

**Not a dependency:** `FSound` / `FMOD` is not referenced anywhere in the source, build, payload or
audio configuration. Earlier notes that mention FSound are historical investigation context only;
the audio backend is FAudio.

Canonical license texts and the product-wide inventory are in `licenses/third-party/`,
`THIRD-PARTY-NOTICES.md` and `docs/Licensing.md`; the paths below remain the module-local copies
that travel with the audio support folder.

Open gap closed in Stage 38: the distribution now copies `THIRD-PARTY-NOTICES.md` next to `0Harmony.dll`
(payload root and the installed `<game>/Asher/` folder). That file covers Lib.Harmony 2.4.2, the
MonoMod components and Mono.Cecil merged into it, all MIT. `payload-smoke-test.mjs` fails when a
distributed binary has no matching notice, and runs a negative self-test that proves the check works.
FAudio keeps its own `LICENSE` and `THIRD-PARTY-NOTICES.md` in the module folder; the two documents
do not duplicate each other.

## Build and target

The game-side module targets **.NET Framework 4.7.2 / CLR 4, x86**, matching the current Asher
runtime. It does not target .NET Framework 4.0 literally. The official build entry is
`Asher.Electron/scripts/build-host.mjs` (`npm run build:host`), which builds the audio project
before the Host stages the payload. `Asher.sln` is not the canonical build entry for this module and
is not modified by this feature.

## Configuration

```json
{
  "version": 1,
  "replacements": [
    { "cue": "forest", "asset": "my-forest-theme.wav", "enabled": true, "gainDb": 0 }
  ]
}
```

- `cue` is the Dust cue identifier (`forest`, `glade`, `cave`, ...), not an area name.
- `asset` is relative to `Asher/Mods/Asher.Patching.Audio/`. Absolute paths and `..` traversal are
  rejected.
- `enabled: false` leaves the original cue active.
- `gainDb` is an optional per-cue gain in decibels, range −24 … +12, step 0.5. Missing means `0`.
  `0 dB` is unity and keeps the historical mix exactly (format version stays `1`).
- A missing asset, invalid WAV, duplicate cue, malformed JSON or out-of-range `gainDb` is logged and
  skipped; the original cue keeps playing.
- No hot reload. Restart the game after editing the config or assets.
- Invalid configuration never removes the original audio path.

## Public API

```csharp
using Asher.SDK.Audio;

Music.Replace("forest", "Audio/my-forest-theme.wav");
```

The path is resolved relative to the **calling mod assembly**. Registration stores the absolute
asset path only; it does not touch FAudio, threads or the game. The audio module merges API
registrations with `audio.json`; API registrations win for the same cue. Invalid arguments throw
`ArgumentException`, `InvalidOperationException` or `FileNotFoundException` with a readable message.

Registration can happen in a patch module's `Apply`; the audio module reads the registry on each cue
request. The first version has no unregister/update event beyond re-registering the same cue.

## Audio Manager UI

Open **Audio Manager** in the Asher sidebar. The screen shows the active installation, module and
FAudio state, `audio.json` validity, counts, and the 20 shipped cues with their wave IDs.

To add or replace a cue:

1. Select the cue (for example `forest`).
2. Choose **Browse...** and select a PCM16 WAV. The Host validates the WAV before accepting it and
   shows duration, sample rate and channels.
3. Choose **Import and associate**. The Host copies the asset into
   `Asher/Mods/Asher.Patching.Audio/Assets/`, updates `audio.json` atomically and refreshes the list.
4. To remove only the association, choose **Remove association**. The asset file is preserved.
5. Each configured cue has a **Gain** slider (−24 … +12 dB, 0.5 dB steps) with the current value and a
   **Reset to 0 dB** button. The Host persists `gainDb` immediately; no Asher restart is needed.
6. The screen reads the configuration again when reopened; changes apply on the next game start.

Only PCM16 WAV is accepted. OGG, MP3 and FLAC are rejected with an explanatory error. The first
version has **no audio preview** and no hot reload. Imported assets are never deleted by removing an
association. An invalid `audio.json` is shown as invalid and is not overwritten; fix it manually
before editing through the UI.

## Volume and lifecycle

- Category volume follows `Sound.SetMusicVolume`, including pause/menu attenuation and fades.
- The replacement inherits the **original cue attenuation** from the shipped bank (`volumeRaw`,
  FAudio `read_volbyte`). For `forest`, that is −15.6 dB, so a full-scale WAV does not blast over
  the mix. No limiter or arbitrary gain is added.
- Per-cue `gainDb` is converted once (`10^(gainDb/20)`) and multiplies that cue attenuation:
  `voice = cueGain × volumeOverride × gameVolume × userGain`, with `userGain = 1` at `0 dB`. The
  multiplication happens once, at voice creation/volume application; there is no second path and no
  gain carried between cues. Positive gain above the voice ceiling is clamped by FAudio's
  `FAudioVoice_SetVolume` (0…1), so no overflow or undefined behaviour.
- The runtime stops the custom stream on `silent`, unknown/unconfigured cues, `null`, failure, and
  process exit; the original path handles those requests.
- A `null` less than 250 ms after a custom activation (the save-load `Play(map)` → `Play(null)` →
  `Play(saved)` pattern) keeps the stream and makes the next same-cue request idempotent.
- Fail-open stops the old custom stream before letting the original play; original + custom never
  overlap. Once a stream has been activated, the original XACT cue is already disposed; a later
  playback failure leaves silence until the next game request. Preparation failure preserves the
  original.
- Shutdown is idempotent and also runs from `ProcessExit`; the producer thread joins, the monitor
  stops, the FAudio voice is destroyed and buffers are freed.

## Embedded Dust data

| Data | Where | Origin | Kind |
|---|---|---|---|
| 20 cue names + wave IDs | `Asher.Services/Implementations/AudioReplacementService.cs` (`Catalog`), Audio Manager list | Cue/sound/track records of `content/sfx/music_sounds.xsb` (structural parse, Stage 25) | Identifiers required by `Dust.Audio.Music.Play(string)` |
| Per-cue attenuation byte (67…120) | `Patches/Asher.Patching.Audio/CueVolumeMap.cs` | Same records (`volumeRaw`), one byte per sound | Numeric mixing parameter |
| dB→amplitude constants `3969 / 28240 / 8715 / 2000` | `CueVolumeMap.VolumeRawToAmplitude` | FAudio `read_volbyte` (zlib) | Third-party formula, not game data |

- No game source code, decompiled method body, XSB/XWB, WAV, texture, game assembly or save is
  stored in the repository or the payload.
- Stage 37 re-derived the table independently from the installed bank: 20/20 raw values and 20/20
  wave IDs match the code.
- These values are interoperability data (they keep the replacement at the original mix level and
  use the exact API identifiers). Whether such data is protected expression in a given jurisdiction
  is a legal question, not a technical one; see the Stage 37 risk matrix.

## Validation scope

| Level | Scope |
|---|---|
| Static (bank re-read) | All 20 cues: cue → sound → track → wave and `volumeRaw` re-read from `music_sounds.xsb`; 20/20 match. |
| Automated (xUnit) | All 20 attenuation entries, `GainMath` conversion/limits, `gainDb` parsing/validation/persistence, config compatibility. |
| In-game (real execution) | `forest` only: replacement stream, original suppression, 0 / −6 / −12 / +6 dB, shutdown with active stream, map transition, save/load, `silent`. |
| Auditory | `forest` only, by the tester, at 0 / −6 / −12 / +6 dB. |

**The other 19 cues are not validated in-game or auditorily.** Their attenuation bytes and wave IDs
come from the same verified records, and they share the same runtime path, but that path has never
been exercised for them on a running game. Do not describe them as "validated in game".

Pending individual in-game validation (reach the area naturally; do not alter saves or use debug
jumps to force a cue):

`glade`, `boss1`, `beauty`, `cave`, `snow`, `villageforest`, `challenge`, `villagecave`, `boss2`,
`boss3`, `mansionchase`, `grave`, `lava`, `villagelava`, `souls`, `gaius`, `deathcrawl`, `hyperdub`,
`worldmap`.

What is already proven for those 19, without playing further:

- cue → sound → track → wave mapping (20/20, re-read from `music_sounds.xsb`);
- per-cue attenuation byte and dB conversion (20/20 match `CueVolumeMap`);
- the catalog, config parsing, asset resolution, `gainDb` handling and gain math are shared code
  covered by xUnit;
- the interception path itself is the same one `forest` exercised end to end (single
  `HarmonyMusicHook` on `Dust.Audio.Music.Play(string)`).

None of that substitutes for hearing the replacement in the corresponding map.

## FAudio distribution

`native/FAudio.dll` is FAudio **26.12**, tag `26.12`, commit
`fc207d37223bc93d8e00e0db6f679b289d08e8e3`, zlib license, x86, static CRT (`/MT`), Win32/WASAPI.
SHA-256: `739e1f6c584e52f92bba33b79b256555b05aaf0298f46c2c093dfe49f62e0640` (279,040 bytes).
The module loads it from its support folder by absolute path, never from `PATH`. The full build
recipe and dependency check are in the Stage 31 report; see `native/README.md`. The full zlib text
is in `native/LICENSE`; attribution and binary/build details are in `native/THIRD-PARTY-NOTICES.md`.

## Update policy

Install/update **SDK + Asher.Patching.Audio + FAudio** together through the Asher deployment path.
The audio module references `Asher.SDK.Audio.Music`; copying only the module into an installation
with an old SDK is not supported. The official installer deploys the runtime files, default mods and
the audio support folder as one payload. Manual module-only upgrades must be avoided.

## Tests

Repository tests live in `Tests/Unit/Asher.Patching.Audio.Tests` (net472 x86) and cover the SDK API, config
validation, WAV chunk/loop/EOF/truncation, cue attenuation, module path resolution and source
disposal on construction failure. Run:

```bash
dotnet test Tests/Unit/Asher.Patching.Audio.Tests/Asher.Patching.Audio.Tests.csproj -c Debug
```


## Limitations

- Windows only; no Linux/FNA path, no other platform is validated.
- WAV PCM16 only; no OGG/MP3/XMA/WMA or generic XACT import.
- No hot reload, mixer UI, DSP, 3D audio or universal XWB replacement.
- Cue attenuation table covers the 20 shipped music cues; an unknown cue gets unity gain.
- The custom stream bypasses XACT's category DSP chain. A small level difference remains even with
  the original cue attenuation and is documented rather than hidden with a limiter.
- `Music.Play(null)` inside a natural fade-out was confirmed from the decompiled game but not
  captured in a final natural fade session.
