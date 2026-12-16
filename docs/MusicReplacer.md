# MusicReplacer

**Status:** Windows only. The module replaces configured Dust music cues with WAV, MP3, M4A/AAC or
ADTS AAC assets while the game keeps running. Unconfigured cues, `silent`, unknown cues and every
failure path stay on the original XACT implementation.

**Validated in a running game on:** Windows x86, GOG build. Earlier runtime/auditory validation
covered `forest` with WAV only (0 / -6 / -12 / +6 dB). The final integrated build was validated
instrumentally in-game on a disposable staging copy from a read-only GOG source: menu cue `beauty`
at `+6 dB` with WAV PCM16, WAV via Media Foundation (float32), MP3, M4A/AAC and ADTS AAC. Each run
logged `custom_active` for the selected validation asset, `userGainDb=6.0 userGain=1.9953
cueGain=0.380`, the activation voice volume, a live game process and no decoder/COM/playback error
patterns. That run did not capture or listen to the audio output; see *Validation scope*. Earlier
runtime work also ran on Windows 7 SP1 x86; the per-cue and in-game evidence for the other 19 cues
is static/automated only.

## Components

| Layer | Component |
|---|---|
| Public API | `Asher.SDK.Audio.MusicReplacer.Replace(cue, relativeAssetPath)` |
| Legacy API alias | `Asher.SDK.Audio.Music.Replace` (`[Obsolete]`, forwards to the same registry) |
| Patch module | `Patches/Asher.Patching.MusicReplacer` (`Asher.Patching.MusicReplacer.dll`) |
| Playback | FAudio 26.12 x86, PCM16 source voice, fixed 250 ms - 4 buffer pool |
| Decoding | Strict PCM16 WAV reader; Windows Media Foundation `IMFSourceReader` for MP3, M4A/AAC, ADTS AAC and non-PCM16 WAV variants. `MfPcmReader.Open` probes metadata, then the streaming reader is created lazily on the producer thread because the COM interface is apartment-bound. |
| Config | `Asher/Mods/Asher.Patching.MusicReplacer/music-replacer.json` |
| Log | `Asher/AsherLogs/music-replacer.log` |

The module is loaded by the normal Asher runtime from `Asher/Mods/`. It needs:

```
Asher/Mods/
  Asher.Patching.MusicReplacer.dll
  Asher.Patching.MusicReplacer/
    FAudio.dll
    LICENSE
    THIRD-PARTY-NOTICES.md
    music-replacer.json     (optional; absent = no replacements)
    Assets/<assets>
    <assets>
```

The install payload ships `Asher.Patching.MusicReplacer.dll` and the support folder with
`FAudio.dll`, `LICENSE` and `THIRD-PARTY-NOTICES.md`. Users add `music-replacer.json` and their
assets. The deployment copies only the explicitly listed support files; it never overwrites a user
`music-replacer.json`.

### Legacy layout migration

Installations from the previous `Asher.Patching.Audio` module are upgraded non-destructively by the
Windows deployment:

- If the new support folder does not exist, the legacy `Asher/Mods/Asher.Patching.Audio/` folder is
  moved to `Asher.Patching.MusicReplacer/` and `audio.json` is renamed to `music-replacer.json`.
- If the new folder already exists, a missing new config is moved from the legacy folder and missing
  legacy `Assets/` files are copied without overwriting existing files.
- The legacy `Asher.Patching.Audio.dll` is removed from `Mods/` and `Mods/disabled/` after the new
  module is deployed, preventing two modules from patching the same method.
- If the new config is still missing at runtime, the module falls back to reading
  `Asher.Patching.Audio/audio.json` relative to its sibling support folder. The legacy file is not
  modified by that read path.

Host JSONL method names were renamed to `getMusicReplacerState`, `importMusicReplacement`,
`removeMusicReplacement`, `setMusicReplacementGain` and `inspectMusicFile`. The Host also accepts the
previous `getAudioManagerState`, `importAudioReplacement`, `removeAudioReplacement`,
`setAudioReplacementGain` and `inspectAudioFile` aliases.

### Third-party dependencies

| Component | Version | Origin | License | Distributed? | Notes |
|---|---|---|---|---|---|
| FAudio | 26.12 (`fc207d3`) | github.com/FNA-XNA/FAudio | zlib | `FAudio.dll` in the module support folder, with `LICENSE` + `THIRD-PARTY-NOTICES.md` | Audio output backend. `native/README.md` has the build recipe and hash. |
| Windows Media Foundation | OS component | Microsoft Windows | Windows system component | No | Decodes MP3, AAC/M4A, ADTS AAC and non-PCM16 WAV variants. No new redistributed binary. |
| Lib.Harmony (`0Harmony.dll`) | 2.4.2 | github.com/pardeike/Harmony | MIT | Yes, by the Asher runtime into `<game>/Asher/0Harmony.dll` | Used for the `Music.Play`/`SetMusicVolume` hooks. |
| MonoMod.Core / Mono.Cecil | embedded in Harmony 2.4.2 | github.com/MonoMod, github.com/jbevain/cecil | MIT | Only embedded inside `0Harmony.dll` | Not referenced directly by Asher code. |
| .NET Framework | 4.7.2 | Microsoft | Microsoft redistributable terms | No (platform prerequisite) | Module target framework. |
| `System.Web.Extensions` (`JavaScriptSerializer`) | Framework assembly | Microsoft | Framework terms | No (part of .NET Framework) | Used to parse `music-replacer.json`. |

**Not a dependency:** `FSound` / `FMOD` is not referenced anywhere in the source, build, payload or
configuration. The audio backend is FAudio.

Canonical license texts and the product-wide inventory are in `licenses/third-party/`,
`THIRD-PARTY-NOTICES.md` and `docs/Licensing.md`; the paths below remain the module-local copies
that travel with the support folder.

## Build and target

The game-side module targets **.NET Framework 4.7.2 / CLR 4, x86**, matching the current Asher
runtime. The official build entry is `Asher.Electron/scripts/build-host.mjs` (`npm run build:host`),
which builds the module before the Host stages the payload.

## Supported formats

| Format | Extensions | Decoder | Notes |
|---|---|---|---|
| WAV PCM16 | `.wav` | Strict streaming reader | Mono/stereo, 8-192 kHz; existing fast path. |
| WAV variants | `.wav` | Media Foundation | 8/24/32-bit PCM, IEEE float, MS/IMA ADPCM, A-law, mu-law, GSM 6.10; mono/stereo. |
| MP3 | `.mp3` | Media Foundation | MPEG-1/2/2.5 Layer III. |
| AAC in M4A | `.m4a` | Media Foundation | AAC-LC/HE-AAC; only `mp4a` codec accepted. |
| AAC ADTS | `.aac` | Media Foundation | Raw ADTS frames; mono/stereo. |

Not supported in this release: OGG Vorbis, Opus, FLAC, ALAC, WMA, XMA and generic XACT import.
Those extensions are rejected by the Host and runtime with an explanatory error. On Windows N
editions, Media Foundation codecs require the Media Feature Pack; PCM16 WAV still works because it
uses the strict reader. Media Foundation decoding is Windows-only.

## Configuration

```json
{
  "version": 1,
  "replacements": [
    { "cue": "forest", "asset": "Assets/my-forest-theme.mp3", "enabled": true, "gainDb": 0 }
  ]
}
```

- `cue` is the Dust cue identifier (`forest`, `glade`, `cave`, ...), not an area name.
- `asset` is relative to `Asher/Mods/Asher.Patching.MusicReplacer/`. Absolute paths and `..`
  traversal are rejected.
- `enabled: false` leaves the original cue active.
- `gainDb` is an optional per-cue gain in decibels, range -24 to +12, step 0.5. Missing means `0`.
  `0 dB` is unity and keeps the historical mix exactly (format version stays `1`).
- A missing asset, unsupported/corrupt asset, duplicate cue, malformed JSON or out-of-range `gainDb`
  is logged and skipped; the original cue keeps playing.
- No hot reload. Restart the game after editing the config or assets.
- Invalid configuration never removes the original audio path.

## Public API

```csharp
using Asher.SDK.Audio;

MusicReplacer.Replace("forest", "Audio/my-forest-theme.mp3");
```

The path is resolved relative to the **calling mod assembly**. Registration stores the absolute
asset path only; it does not touch FAudio, Media Foundation, threads or the game. The module merges
API registrations with `music-replacer.json` using these explicit precedence rules:

- **Asset:** a usable SDK registration wins the asset slot for the same cue. A later SDK
  `Replace` for the same cue replaces the previous SDK asset (the SDK registry keeps one entry per
  cue). If the SDK asset is missing/invalid, the resolver logs it and falls back to a usable
  declarative asset.
- **Gain:** the declarative `gainDb` for that cue applies regardless of whether the asset came from
  the SDK or the config. An SDK-only cue uses `0 dB`. The source conflict is logged once per cue as
  `event=resolve result=precedence` with both assets and the selected `gainDb`.
- Duplicate declarative cues, traversal paths and out-of-range `gainDb` entries are rejected and
  logged individually; they never override a valid entry silently.

Invalid arguments throw `ArgumentException`, `InvalidOperationException` or
`FileNotFoundException` with a readable message. Existing mods calling `Music.Replace` continue to
work through the obsolete alias.

## Music Replacer UI

The display/original name is **Music Replacer**. In Portuguese the localized name is
**Gerenciador de Músicas**, shown as **Gerenciador de Músicas (Music Replacer)** in the Patch Manager;
the Spanish UI uses **Gestor de Músicas**. On a fresh installation the module is installed disabled and
must be enabled from the Patch Manager before its tab is available.

Open **Patch Configuration** and choose the **Music Replacer** tab. The screen shows the active
installation, module and FAudio state, `music-replacer.json` validity, counts, and the 20 shipped cues
with their wave IDs.

To add or replace a cue:

1. Select the cue (for example `forest`).
2. Choose **Browse** and select a WAV, MP3, M4A or AAC file. The Host validates the file and shows
   duration, sample rate and channels.
3. Choose **Import**. The Host copies the asset into
   `Asher/Mods/Asher.Patching.MusicReplacer/Assets/`, updates `music-replacer.json` atomically and
   refreshes the list.
4. To remove only the association, choose **Remove**. The asset file is preserved.
5. Each configured cue has a **Volume** slider (-24 to +12 dB, 0.5 dB steps) with the current value
   and a **Reset** button. The Host persists `gainDb` immediately; no Asher restart is needed.
6. The screen reads the configuration again when reopened; changes apply on the next game start.

The first version has **no audio preview** and no hot reload. Imported assets are never deleted by
removing an association. Uninstalling Asher removes `music-replacer.json` and `Assets/` from that
installation. An invalid `music-replacer.json` is shown as invalid and is not overwritten; fix it
manually before editing through the UI.

## Volume and lifecycle

- Category volume follows `Sound.SetMusicVolume`, including pause/menu attenuation and fades.
- The replacement inherits the **original cue attenuation** from the shipped bank (`volumeRaw`,
  FAudio `read_volbyte`). For `forest`, that is -15.6 dB, so a full-scale asset does not blast over
  the mix. No limiter or arbitrary gain is added.
- Per-cue `gainDb` converts once with `userGain = 10^(gainDb/20)` (`-12 dB = 0.2512`,
  `-6 dB = 0.5012`, `0 dB = 1.0000`, `+6 dB = 1.9953`, `+12 dB = 3.9811`). The runtime category
  gain stays bounded to unity (`gameGain = clamp(volumeOverride * gameVolume, 0, 1)`), then the
  voice amplitude is `voice = clamp(cueGain * userGain * gameGain, 0, 16_777_216)`.
  `0 dB` is exact unity; negative values attenuate; positive per-cue values are applied without an
  artificial `1.0` ceiling even while category volume is at unity.
- **Backend limit and positive-gain policy:** FAudio 26.12 `FAudioVoice_SetVolume` accepts amplitude
  ratios in `[-FAUDIO_MAX_VOLUME_LEVEL, FAUDIO_MAX_VOLUME_LEVEL]` with
  `FAUDIO_MAX_VOLUME_LEVEL = 16_777_216.0`; the module normalizes NaN/negative input to `0` and
  values above that limit to the limit. FAudio mixes in float. No limiter, normalizer or per-sample
  PCM attenuation is added: total gain above `1.0` is intentional and a full-scale asset with such
  gain can clip at the output/device. Headroom from the shipped cue table: `forest` is about
  `-15.55 dB` (0.167, +12 dB -> 0.665), `beauty` `-14.41 dB` (0.190, +12 dB -> 0.758),
  `hyperdub` `-6.98 dB` (0.448, +12 dB -> 1.782), and `villagecave` / `villageforest` /
  `villagelava` `-11.94 dB` (0.253, +12 dB -> 1.007). Lower `gainDb` to keep peaks below unity.
- The Media Foundation streaming reader is opened lazily on the decoder producer thread; the
  `Open` call only probes format metadata and validates the file. This avoids COM apartment
  cross-thread failures while keeping failure detection before activation.
- The runtime stops the custom stream on `silent`, unknown/unconfigured cues, `null`, failure and
  process exit; the original path handles those requests.
- A `null` less than 250 ms after a custom activation (the save-load `Play(map)` -> `Play(null)` ->
  `Play(saved)` pattern) keeps the stream and makes the next same-cue request idempotent.
- Fail-open stops the old custom stream before letting the original play; original + custom never
  overlap. Once a stream has been activated, the original XACT cue is already disposed; a later
  playback failure leaves silence until the next game request. Preparation failure preserves the
  original.
- Compressed/MF streams decode on the existing producer thread into the same fixed PCM16 buffer pool.
  Loop wraps by reopening the Media Foundation reader; decoded formats are not sample-exact at the
  loop boundary because of codec padding/seek behavior.
- Shutdown is idempotent and also runs from `ProcessExit`; the producer thread joins, the monitor
  stops, the FAudio voice is destroyed and buffers are freed.

## Embedded Dust data

| Data | Where | Origin | Kind |
|---|---|---|---|
| 20 cue names + wave IDs | `Asher.Services/Implementations/MusicReplacerService.cs` (`Catalog`), MusicReplacer list | Cue/sound/track records of `content/sfx/music_sounds.xsb` (structural parse) | Identifiers required by `Dust.Audio.Music.Play(string)` |
| Per-cue attenuation byte (67..120) | `Patches/Asher.Patching.MusicReplacer/CueVolumeMap.cs` | Same records (`volumeRaw`), one byte per sound | Numeric mixing parameter |
| dB->amplitude constants `3969 / 28240 / 8715 / 2000` | `CueVolumeMap.VolumeRawToAmplitude` | FAudio `read_volbyte` (zlib) | Third-party formula, not game data |

No game source code, decompiled method body, XSB/XWB, WAV, texture, game assembly or save is stored
in the repository or the payload. The 20 cue/sound/wave records and attenuation bytes are
interoperability data; whether such data is protected expression in a given jurisdiction is a legal
question, not a technical one.

## Validation scope

| Level | Scope |
|---|---|
| Static (bank re-read) | All 20 cues: cue -> sound -> track -> wave and `volumeRaw` re-read from `music_sounds.xsb`; 20/20 match. |
| Automated (xUnit) | All 20 attenuation entries, `GainMath` conversion/limits, `gainDb` parsing/validation/persistence, legacy config migration/fallback, Host metadata validation, real Media Foundation decode for MP3, M4A/AAC, ADTS AAC, float/24-bit/MS ADPCM/IMA ADPCM/A-law/mu-law/u8 WAV, loop/EOF behavior and corrupt/unsupported rejection. Resolver tests cover SDK-only, config-only, SDK+config precedence with preserved positive/negative gain, missing declarative entry, and invalid SDK fallback. Integrated playback tests run `PcmSourceFactory → decoder → PlaybackInstance → voice backend` for WAV PCM16, WAV MF float, MP3, M4A/AAC and ADTS AAC at -12/-6/0/+6/+12 dB, asserting PCM length/format, unchanged decoded PCM across gains, base/effective volume multiplication, and >1 positive gain forwarding (`hyperdub +12 dB` ≈ 1.782) without clamping. Native FAudio 26.12 readback tests cover 3.981 > unity, NaN/negative -> 0 and the 16,777,216 limit, and verify `PlaybackInstance` → real `FAudioBackend` → `FAudioVoice_GetVolume` for all five format families. |
| In-game (real execution) | Earlier: `forest` WAV only. Final 2.2.0 Windows Release package (2026-12-16; build/payload/staging module SHA-256 `704cd249e8aaf214ea08a3f7e5d7fd7864ea6a1478f086e8aa361aa9b1e4724b`, FAudio `739e1f6c584e52f92bba33b79b256555b05aaf0298f46c2c093dfe49f62e0640`, packaged Release Host staging from read-only GOG source, fresh staging copy validated intact before fixtures): `beauty` +6 dB with WAV PCM16, WAV via Media Foundation (float32), MP3, M4A/AAC and ADTS AAC; each logged `custom_active` for its validation asset, `userGainDb=6.0`, `userGain=1.9953`, `cueGain=0.380`, activation volume applied, a live game process and no decoder/COM/playback error patterns. The run did not capture game-volume fade lines or audio output. |
| Auditory | Earlier: `forest` WAV only, by the tester (0 / -6 / -12 / +6 dB). Current revision: **no new auditory validation**; in-game evidence is instrumental log evidence only. |

**Only `beauty` at +6 dB has current in-game instrumental evidence for WAV PCM16, WAV via Media
Foundation (float32), MP3, M4A/AAC and ADTS AAC, and that run was not auditory.** The other 19 cues
lack in-game playback evidence; no compressed/non-PCM16 format has auditory validation. Do not
describe instrumental log evidence as auditory validation.

Pending individual in-game/auditory validation (reach the area naturally; do not alter saves or use
debug jumps to force a cue), excluding `beauty` whose current evidence is instrumental only:

`glade`, `boss1`, `cave`, `snow`, `villageforest`, `challenge`, `villagecave`, `boss2`, `boss3`,
`mansionchase`, `grave`, `lava`, `villagelava`, `souls`, `gaius`, `deathcrawl`, `hyperdub`,
`worldmap`.

## FAudio distribution

`native/FAudio.dll` is FAudio **26.12**, tag `26.12`, commit
`fc207d37223bc93d8e00e0db6f679b289d08e8e3`, zlib license, x86, static CRT (`/MT`), Win32/WASAPI.
SHA-256: `739e1f6c584e52f92bba33b79b256555b05aaf0298f46c2c093dfe49f62e0640` (279,040 bytes).
The module loads it from its support folder by absolute path, never from `PATH`. The full build
recipe and dependency check are in `native/README.md`; attribution and binary/build details are in
`native/THIRD-PARTY-NOTICES.md`.

## Update policy

Install/update **SDK + Asher.Patching.MusicReplacer + FAudio** together through the Asher deployment
path. The module references `Asher.SDK.Audio.MusicReplacer`; copying only the module into an
installation with an old SDK is not supported. Manual module-only upgrades must be avoided.

## Tests

Repository tests live in `Tests/Unit/Asher.Patching.MusicReplacer.Tests` (net472 x86) and cover the
SDK API and legacy alias, config/legacy fallback, WAV chunk/loop/EOF/truncation, Media Foundation
format decoding and looping with lazy producer-thread readers, cue attenuation, gain math and
positive-gain backend readback, SDK/config resolver precedence, the integrated decoder-to-voice
gain matrix, module path resolution and source disposal on contract failures. Host-side
metadata/migration/gain tests live in `Tests/Unit/Asher.Services.Tests`. Run:

```bash
dotnet test Tests/Unit/Asher.Patching.MusicReplacer.Tests/Asher.Patching.MusicReplacer.Tests.csproj -c Debug
dotnet test Tests/Unit/Asher.Services.Tests/Asher.Services.Tests.csproj -c Debug
```

## Limitations

- Windows only; no Linux/FNA path, no other platform is validated.
- Supported formats are WAV (PCM16 plus Media Foundation-supported WAV variants), MP3, M4A/AAC and
  ADTS AAC; OGG/Opus/FLAC/ALAC/WMA/XMA and generic XACT import are not supported.
- Windows N editions need the Media Feature Pack for Media Foundation formats; PCM16 WAV remains
  available.
- Compressed formats and non-PCM16 WAV loop by reopening the decoder; looping is not sample-exact.
- Amplitudes above unity are allowed by FAudio up to `FAUDIO_MAX_VOLUME_LEVEL`; the custom stream
  has no limiter, so a full-scale source with positive total gain can clip. Check `gainDb` and the
  per-cue headroom table above; no hidden normalization changes the requested mix.
- Media Foundation output is converted to PCM16 before FAudio; decoded PCM is identical across
  `gainDb` values because gain is applied only at the voice volume stage, not in the decoder or
  submitted PCM buffer.
- No hot reload, mixer UI, DSP, 3D audio or universal XWB replacement.
- Cue attenuation table covers the 20 shipped music cues; an unknown cue gets unity gain.
- The custom stream bypasses XACT's category DSP chain. A small level difference remains even with
  the original cue attenuation and is documented rather than hidden with a limiter.
- `Music.Play(null)` inside a natural fade-out was confirmed from the decompiled game but not
  captured in a final natural fade session.
