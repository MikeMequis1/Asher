# Licensing and third-party compliance

This is the canonical policy and technical reference for licensing in Asher. It records what is
verified in the repository and build output; it is not legal advice and does not replace the
original license texts or any legal review.

## Project license: MIT

Asher's own source code and binaries are licensed under the MIT License:

- Root [`LICENSE`](../LICENSE) — Copyright (c) 2026 Marcelo Medeiros.
- The text matches the official MIT template (GitHub `mit` template) with no placeholders.
- Scope: original Asher source code, build scripts, documentation, Asher-owned assemblies and the
  Windows/Linux manager and runtime components authored by the project.
- The MIT notice must be preserved in copies or substantial portions of Asher code.
- Contributions are accepted under the project MIT license unless explicitly stated otherwise.
- **Third-party components remain under their own licenses.** The Asher MIT license does not replace,
  absorb, or relicense Lib.Harmony, MonoMod, Mono.Cecil, FAudio, Newtonsoft.Json,
  System.Reflection.MetadataLoadContext, the .NET Runtime, Electron/Chromium, or any test/build tool.
- The root `LICENSE` covers Asher's original work only; it does not grant any rights to
  *Dust: An Elysian Tail* or its proprietary files (see [Dust restrictions](#dust-an-elysian-tail-restrictions)).

The repository-level index of distributed third-party components is
[`THIRD-PARTY-NOTICES.md`](../THIRD-PARTY-NOTICES.md). The machine-readable source used by the
automated checks is [`licensing/third-party-inventory.json`](../licensing/third-party-inventory.json).

## Third-party inventory

All distributed components and the license texts that must accompany them:

| Component | Version | Origin | License (SPDX) | Copyright | Distributed / location | Full text | Obligations / status |
|---|---|---|---|---|---|---|---|
| Lib.Harmony | 2.4.2 | github.com/pardeike/Harmony | MIT | Copyright (c) 2017 Andreas Pardeike | Yes — Windows and Linux runtime `0Harmony.dll` | `licenses/third-party/harmony/LICENSE.txt` | Preserve copyright + MIT notice with copies. VERIFIED. |
| MonoMod.Core | 1.3.3.0 | github.com/MonoMod/MonoMod | MIT | Copyright (c) 2015 - 2020 0x0ade | Yes — embedded in `0Harmony.dll` | `licenses/third-party/monomod/LICENSE.txt` | Preserve copyright + MIT notice. No upstream NOTICE file. VERIFIED. |
| MonoMod.Utils | 25.0.11.0 | github.com/MonoMod/MonoMod | MIT | Copyright (c) 2015 - 2020 0x0ade | Yes — embedded in `0Harmony.dll` | `licenses/third-party/monomod/LICENSE.txt` | Same as above. VERIFIED. |
| MonoMod.Backports | 1.1.2.0 | github.com/MonoMod/MonoMod | MIT | Copyright (c) 2015 - 2020 0x0ade | Yes — embedded in `0Harmony.dll` | `licenses/third-party/monomod/LICENSE.txt` | Same as above. VERIFIED. |
| MonoMod.ILHelpers | 1.1.0.0 | github.com/MonoMod/MonoMod | MIT | Copyright (c) 2015 - 2020 0x0ade | Yes — embedded in `0Harmony.dll` | `licenses/third-party/monomod/LICENSE.txt` | Same as above. VERIFIED. |
| MonoMod.Iced | 1.21.0.0 | github.com/MonoMod/MonoMod | MIT | Copyright (c) 2015 - 2020 0x0ade | Yes — embedded in `0Harmony.dll` | `licenses/third-party/monomod/LICENSE.txt` | Same as above. VERIFIED. |
| Mono.Cecil | 0.11.6.0 | github.com/jbevain/cecil | MIT | Copyright (c) 2008 - 2015 Jb Evain; Copyright (c) 2008 - 2011 Novell, Inc. | Yes — embedded in `0Harmony.dll` | `licenses/third-party/mono-cecil/LICENSE.txt` | Preserve both copyright notices + MIT notice. VERIFIED. |
| FAudio | 26.12 | github.com/FNA-XNA/FAudio | Zlib | Copyright (c) 2011-2024 Ethan Lee, Luigi Auriemma, and the MonoGame Team | Yes - Windows only, `FAudio.dll` in `Asher/Mods/Asher.Patching.MusicReplacer/` and payload `DefaultMods/Asher.Patching.MusicReplacer/` | `licenses/third-party/faudio/LICENSE.txt`; `Patches/Asher.Patching.MusicReplacer/native/LICENSE`; notice `native/THIRD-PARTY-NOTICES.md` | Attribution, no misrepresentation of origin, mark altered source, keep notice intact. Source tag/commit/archive hash and unmodified-source build statement recorded; VERIFIED (not bit-reproduced). |
| Newtonsoft.Json | 13.0.4 | github.com/JamesNK/Newtonsoft.Json | MIT | Copyright (c) 2007 James Newton-King | Yes — manager Host `resources/asher-host/Newtonsoft.Json.dll` | `licenses/third-party/newtonsoft-json/LICENSE.md` | Preserve copyright + MIT notice. VERIFIED. |
| System.Reflection.MetadataLoadContext | 8.0.1 | github.com/dotnet/runtime | MIT | Copyright (c) .NET Foundation and Contributors | Yes — manager Host `resources/asher-host/System.Reflection.MetadataLoadContext.dll` | `licenses/third-party/system-reflection-metadataloadcontext/LICENSE.TXT` + `THIRD-PARTY-NOTICES.TXT` | Preserve MIT notice + accompanying notices. VERIFIED. |
| .NET Runtime | 8.0.34 | github.com/dotnet/runtime | MIT | Copyright (c) .NET Foundation and Contributors | Yes — self-contained Host runtime files under `resources/asher-host/` | `licenses/third-party/dotnet-runtime/LICENSE.TXT` + `THIRD-PARTY-NOTICES.TXT` | Preserve MIT notice + accompanying notices. VERIFIED. |
| Electron | 45.7.0 | github.com/electron/electron | MIT | Copyright (c) Electron contributors; Copyright (c) 2013-2020 GitHub Inc. | Yes - packaged Windows x64 manager shell and Linux manager shell, including Chromium 156.0.8078.129, Node.js 24.23.0 and non-proprietary FFmpeg; Windows Host/runtime/modules stay x86 | `licenses/third-party/electron/LICENSE.txt`; `licenses/third-party/ffmpeg/SOURCE-OFFER.txt` | Preserve Electron MIT notice, generated `LICENSE.electron.txt` (Electron), `LICENSES.chromium.html` (Chromium, Node.js, FFmpeg; content-checked by package verifier), and the FFmpeg source offer in package root. VERIFIED; supported stable line. |
| Elevate | 1.0.0.2894 | github.com/jpassing/elevate | MIT | Copyright (c) 2007 Johannes Passing | Yes - Windows package helper `resources/elevate.exe` (binary SHA-256 `9b1fbf0c...dc37`) injected by electron-builder for elevation/updater support | `licenses/third-party/elevate/LICENSE.txt` | Preserve copyright + MIT notice. Not present in Linux package. VERIFIED. |
| Material Symbols Outlined | variable-font (unversioned repository asset) | fonts.google.com/icons / github.com/google/material-design-icons | Apache-2.0 | Copyright Google LLC | Yes - `resources/app.asar` → `src/renderer/assets/material-symbols/MaterialSymbolsOutlined.woff2` (SHA-256 `26229995...27950`) | `licenses/third-party/material-symbols/LICENSE` | Include Apache-2.0 text/attribution. Internal name table: Material Symbols Outlined Regular, Version 2.783, axes FILL/GRAD/opsz/wght. Exact upstream commit/download date was not recovered; asset hash locks the distributed bytes. VERIFIED (partial provenance). |

FFmpeg note: Electron/Chromium/Node license texts generated by electron-builder are present in
package root `LICENSES.chromium.html` and content-checked for Chromium, Node.js and FFmpeg markers.
The Windows manager uses the official non-proprietary Electron 45.7.0 x64 FFmpeg asset
`ffmpeg-v45.7.0-win32-x64.zip` (asset SHA-256 `8f978142...a9ae67f`): `ffmpeg.dll` is PE32 x64,
1,675,776 bytes, SHA-256
`747984599af003ef90a65df370362ae70d98f314a2a15c19a389c59caefa167d`, built with
`proprietary_codecs = false`, `ffmpeg_branding = "Chromium"`, `is_component_ffmpeg = true` and
`is_official_build = true`. `prepare-ffmpeg.mjs` downloads/verifies this pinned asset and
`afterPack` replaces the default Electron `ffmpeg.dll`; Asher does not modify the binary.
FFmpeg is LGPL-2.1-or-later; `LICENSES.chromium.html` and the source bundle carry the
license/copyright notices. The exact corresponding source is distributed alongside the Windows
release as `Asher-2.2.0-ffmpeg-source.zip` (Electron tag v45.7.0, Chromium 156.0.8078.129,
`chromium/third_party/ffmpeg` revision `9db86ce5b5b454dfc96c435f9f0723012980c37f`, Electron FFmpeg
patches/build args and build instructions), and `licenses/third-party/ffmpeg/SOURCE-OFFER.txt`
records the written offer. Codec/patent considerations are separate from the LGPL license.

### Downloaded license texts and provenance

The canonical license files below were compared byte-for-byte with the official upstream sources
and are the only copies shipped in the packages. Redundant root download copies (`LICENSE.txt`,
`LICENSE (1).txt`, `LICENSE (2).txt`, `LICENSE (3).txt`) were removed after hash equivalence was
confirmed; package verification rejects their reintroduction at the package root.

| Canonical path | SHA-256 | Upstream verified |
|---|---|---|
| `licenses/third-party/harmony/LICENSE.txt` | `a5883d0c45eb7e176d3d1631220e7f96e958e37064773d40245ae6db560bbd6d` | Harmony `LICENSE` (master) |
| `licenses/third-party/monomod/LICENSE.txt` | `0b64833222e3c6a426ad29362d26334619fe02eaf2b89ea9c37805521896c920` | MonoMod `LICENSE` (master) |
| `licenses/third-party/mono-cecil/LICENSE.txt` | `13d58ecbed676511c0c4c4009bff107025e50007ff5e7901dc562700ec62509e` | Mono.Cecil `LICENSE.txt` (master) |
| `licenses/third-party/faudio/LICENSE.txt` | `18325126e220d6898c4a8d1e3896a7b8c0e10e15b9d08bc6630f403bf4981215` | FAudio tag `26.12` `LICENSE` and source archive `FAudio-26.12/LICENSE` |

Other canonical texts were copied unchanged from the exact package/artifact used:

- `licenses/third-party/newtonsoft-json/LICENSE.md` - NuGet `Newtonsoft.Json` 13.0.4.
- `licenses/third-party/system-reflection-metadataloadcontext/*` - NuGet
  `System.Reflection.MetadataLoadContext` 8.0.1.
- `licenses/third-party/dotnet-runtime/*` - NuGet
  `Microsoft.NETCore.App.Runtime.win-x86` 8.0.34 (same .NET Runtime license/notices for Linux RID).
- `licenses/third-party/electron/LICENSE.txt` - installed `electron@45.7.0`.
- `licenses/third-party/ffmpeg/SOURCE-OFFER.txt` - project written offer/source notice for the
  official non-proprietary Electron 45.7.0 x64 FFmpeg binary; source archive
  `Asher-2.2.0-ffmpeg-source.zip` is generated by `prepare-ffmpeg.mjs` and distributed with the
  Windows release.
- `licenses/third-party/elevate/LICENSE.txt` - MIT license text from the official
  `jpassing/elevate` repository, with `Copyright (c) 2007 Johannes Passing` from the official
  author page (`https://jpassing.com/2007/12/08/launch-elevated-processes-from-the-command-line/`)
  and binary metadata; covers the `resources/elevate.exe` helper.
- `licenses/third-party/material-symbols/LICENSE` - official Apache License 2.0 text from
  `https://www.apache.org/licenses/LICENSE-2.0.txt` (SHA-256
  `cfc7749b96f63bd31c3c42b5c471bf756814053e847c10f3eb003417bc523d30`), covering the vendored
  Material Symbols Outlined WOFF2 asset (`26229995...27950`).

Hashes are enforced by `Asher.Electron/scripts/licensing-verify.mjs`; changing a license text
requires an explicit inventory update and review.

### Development, test and build-only dependencies (not distributed)

These are not part of any Asher package or installed payload:

| Component | Version | License | Use |
|---|---|---|---|
| xunit | 2.9.2 | Apache-2.0 | Test projects only |
| xunit.runner.visualstudio | 2.8.2 | Apache-2.0 | Test runner only |
| Microsoft.NET.Test.Sdk | 17.13.0 | MIT | Test host only |
| electron-builder | 26.18.0 | MIT | Build/packaging tool |
| electron-updater | 6.8.9 | MIT | Declared dev dependency; not imported by Asher.Electron/src |
| Microsoft XNA Framework 4.0 | 4.0 | Microsoft redistributable terms (SPDX not asserted; UNKNOWN) | Windows build/runtime prerequisite from GAC; not redistributed; README documents installation; full XNA Game Studio 4.0 terms not retrieved |
| FNA | 20.12 | MS-PL | Linux build-only compile reference (official `FNA-2012.zip` source, SHA-256 `8228d59e...`) compiled by `build-managed.sh` or supplied via `FNA_DLL`; not distributed - runtime uses the game's FNA.dll. License texts: `licenses/build-tools/fna/*` (not packaged). |
| Anarchy.Toolkit.Automation.Build | 8.2.1 | Apache-2.0 | Windows API-reference build tool (`build/_build.csproj`) only; transitive DocFX 2.82.0/Fallout/Serilog/etc. are build-only and not packaged. |

Test-only packages are restored into NuGet caches, never copied into `Distribution/`, `dist/` or the
Linux payload. XNA assemblies are loaded from the machine's GAC on Windows; Linux builds use the
game's FNA assemblies (or the pinned FNA 20.12 build-only compile reference) and do not copy FNA or
XNA into the payload or packages. Linux package verification rejects `FNA.dll` and
`Microsoft.Xna.Framework*.dll` as unexpected build artifacts.

## Distribution

### Windows

- `Asher.Host/InstallPayload.targets` copies the runtime notice `Asher.Host/THIRD-PARTY-NOTICES.md`
  into `install-payload/` next to `0Harmony.dll`, and copies `FAudio.dll`, `LICENSE` and
  `THIRD-PARTY-NOTICES.md` into `install-payload/DefaultMods/Asher.Patching.MusicReplacer/`.
- `WindowsRuntimeDeployment` requires `THIRD-PARTY-NOTICES.md` in the runtime file set and copies
  the MusicReplacer support files into `<game>/Asher/Mods/Asher.Patching.MusicReplacer/`. A payload missing the
  notice fails deployment.
- `electron-builder` package root gets `LICENSE`, `THIRD-PARTY-NOTICES.md` and
  `licenses/third-party/**` via `build.extraFiles`; Electron/Chromium notices
  (`LICENSE.electron.txt`, `LICENSES.chromium.html`) are generated in the same root and
  content-checked (Electron plus Chromium, Node.js and FFmpeg markers in the Chromium notice file).
- Windows manager packaging targets **x64** (`electron-builder --win dir zip nsis --x64`); the
  self-contained `Asher.Host`, Launcher, runtime and patch modules remain **x86** (`win-x86`) and
  are placed under `resources/asher-host/`. Before packaging, `prepare-ffmpeg.mjs` downloads and
  verifies the pinned official Electron 45.7.0 non-proprietary `ffmpeg.dll` and builds
  `dist/Asher-<version>-ffmpeg-source.zip`; the `afterPack` hook replaces the default
  `ffmpeg.dll`. `verify-windows-package.mjs` checks the x64 non-proprietary DLL hash, the FFmpeg
  source bundle, and the package notices.
- `resources/elevate.exe`, copied by electron-builder's NSIS helper into unpacked/Distribution and
  the NSIS installer, is covered by `licenses/third-party/elevate/LICENSE.txt`; package verification
  checks its presence and SHA-256 in unpacked/Distribution (the ZIP target may omit the helper
  binary while retaining its license). The four redundant root download copies (`LICENSE.txt`,
  `LICENSE (1..3).txt`) were removed after hash equivalence; package verification rejects them at
  the package root.
- `Asher.Electron/scripts/payload-smoke-test.mjs` validates the staged payload notices and binaries
  (with a negative test). `Asher.Electron/scripts/verify-windows-package.mjs` validates the built
  Windows unpacked package/zip, NSIS installer, and `Distribution/` license layout, plus the
  generated `LEIA-ME.txt` and manager PE metadata. `npm run dist` runs it.

### Linux

- `Asher.Linux/build.sh` copies `Asher.Host/THIRD-PARTY-NOTICES.md` to `Asher.Linux/out/` next to
  `0Harmony.dll`.
- `Asher.Electron/scripts/stage-linux-payload.mjs` requires and stages `THIRD-PARTY-NOTICES.md`
  into `build/linux-host/install-payload/` and fails if the notice is missing or lacks the Harmony/
  MonoMod/Mono.Cecil MIT markers.
- `LinuxRuntimeDeployment` requires `THIRD-PARTY-NOTICES.md` in the managed runtime file set, so
  installation fails if the payload omits it. Uninstall uses the shared ownership manifest
  (`Asher/install-files.json`) and removes only unmodified Asher-owned files; user mods, configs,
  assets, logs and backups are preserved.
- The Linux manager package gets the same `LICENSE`, `THIRD-PARTY-NOTICES.md` and
  `licenses/third-party/**` root files via `build.extraFiles`, plus Electron/Chromium notices.
- `Asher.Electron/scripts/verify-linux-package.mjs` validates the tar.gz listing,
  `dist/linux-unpacked` and the AppImage contents (extracted via `--appimage-extract`): package root
  legal files, Electron notices (`LICENSE.electron.txt` plus `LICENSES.chromium.html`
  Chromium/Node.js/FFmpeg markers), `resources/asher-host/install-payload/THIRD-PARTY-NOTICES.md`
  and the exact complete module set from `Asher.Linux/expected-modules.txt`. AppImage is required
  (no skip option). The Linux build does not include the MusicReplacer module/FAudio, RichPresence or any
  FNA/XNA assembly; unexpected Windows-only modules/binaries fail verification.

### Installed game folder

- Windows: `<game>/Asher/THIRD-PARTY-NOTICES.md` and
  `<game>/Asher/Mods/Asher.Patching.MusicReplacer/{FAudio.dll,LICENSE,THIRD-PARTY-NOTICES.md}`.
- Linux: `<game>/Asher/THIRD-PARTY-NOTICES.md`.
- The original game executable is not modified by the Linux bootstrap; Windows launcher swap keeps
  the original as `DustAET.real.exe`. No Dust-owned files are bundled.

## SBOM (CycloneDX)

- Tool: `CycloneDX` .NET tool **6.3.2** (`.config/dotnet-tools.json`; requires .NET SDK 8+ and works
  with the repository's pinned 10.x SDK feature band).
- Format: CycloneDX **JSON 1.6**.
- Output: `artifacts/sbom/Asher.cdx.json` (gitignored build/CI artifact; not versioned).
- Generation policy: `Asher.Electron/scripts/generate-sbom.mjs` (`npm run sbom`) runs
  `dotnet tool restore` and `dotnet-CycloneDX` against `Asher.sln` with test projects excluded,
  then merges the components that the NuGet/project graph cannot see: embedded MonoMod/Mono.Cecil
  assemblies, Lib.Harmony metadata/license enrichment, native FAudio, self-contained .NET Runtime,
  Electron, Elevate, Electron-bundled Chromium/Node.js/FFmpeg, and dependency relations. The root
  component depends on top-level distributed components (Lib.Harmony, FAudio, Newtonsoft.Json,
  MetadataLoadContext, .NET Runtime, Electron, Elevate, Material Symbols); embedded
  MonoMod/Mono.Cecil entries are linked as dependencies of Lib.Harmony via `embeddedInComponent`,
  not as direct root dependencies. Bundled Chromium/Node.js/FFmpeg are linked as dependencies of
  Electron via `embeddedInComponent`. `Asher.Electron/scripts/validate-sbom.mjs`
  (`npm run sbom:verify`) checks format/spec version, root component, all distributed inventory
  components (including Electron bundled components), license identifiers, dependency references,
  and embedded-parent links.
- Limitations: the SBOM is a component inventory, not proof of legal compliance. The .NET tool
  resolves NuGet project/package assets; supplemental native/embedded/shell components come from
  `licensing/third-party-inventory.json` and must be kept current. MonoMod/Mono.Cecil are merged
  into `0Harmony.dll` and represented as dependency edges under Lib.Harmony with `asher:embedded-in`
  properties, not as separately installed packages. Electron-bundled Chromium, Node.js and FFmpeg
  are represented as embedded dependencies of Electron and their license texts live in the
  package-generated `LICENSES.chromium.html` (content-checked by package verification). Test-only/dev
  packages and the Linux build-only FNA 20.12 compile reference are excluded from the distribution
  SBOM because final package inspection confirms they are not distributed.

## Maintenance

1. **Add or update a dependency:** identify whether it is distributed at runtime, embedded, or
   development/test-only. Inspect every `.csproj`, `packages.config`, `package.json`,
   `package-lock.json`, native library and staging script.
2. **Identify its license:** read the package metadata and the actual upstream license text; do not
   guess an SPDX identifier. Save the unchanged text under `licenses/third-party/<component>/` and
   record source path/URL, SHA-256 and verification status in
   `licensing/third-party-inventory.json`.
3. **Update notices:** update root `THIRD-PARTY-NOTICES.md`, runtime/MusicReplacer notices when applicable,
   and this document. Ensure package staging copies the text with the binary.
4. **Review version updates:** re-check the license text/hash, binary hash (for native/embedded),
   copyright years, additional notices and obligations; update the SBOM and package checks.
5. **Validate:**
   ```bash
   node Asher.Electron/scripts/licensing-verify.mjs
   node --test Asher.Electron/scripts/licensing-test.mjs
   cd Asher.Electron
   npm run licenses:verify
   npm run licenses:test
   npm run sbom
   npm run sbom:verify
   # Linux-only compiler/FNA guard tests (run on Linux/WSL/CI):
   node --test scripts/linux-build-guards-test.mjs
   ```
   Windows package: `npm run build:host:debug` (or Release), `npm run smoke:payload`, and after
   packaging `node scripts/verify-windows-package.mjs` / `npm run dist`.
   Linux package: on a Linux host `npm run dist:linux` (which stages the complete payload from
   `Asher.Linux/expected-modules.txt` and runs `verify:linux` for tar.gz, unpacked dir and
   AppImage); the verification logic is also exercised with synthetic fixtures in
   `licensing-test.mjs` on Windows.
6. **Unknown licenses:** mark `spdx: "UNKNOWN"` / status `REVIEW_REQUIRED` in the inventory. CI fails
   for any *distributed* component without a verified SPDX id and canonical license text; unknown
   is never treated as permissive. Exclude it from distribution until reviewed, or obtain owner/legal
   approval and document the exception explicitly.

## Compatibility and risk summary

- **Distribution scope:** original Asher code is MIT-licensed. The Windows distribution uses an
  Electron 45.7.0 x64 manager with self-contained x86 Host/runtime/modules and contains no Dust
  executables, DLLs, assets, maps, audio or other proprietary game files. Linux packaging is
  experimental.
- **Technical verification:** all distributed components have a recorded version, origin, SPDX
  license or documented status, copyright, canonical license text with matching SHA-256 where a
  canonical text ships, and package/install notice placement checked by scripts/tests. The
  canonical inventory has 22 components (14 distributed, including Elevate and Electron; Chromium,
  Node.js and FFmpeg are recorded as Electron bundled components with version/notice metadata).
- **Attribution obligations:** MIT components require preserving copyright + permission notices;
  zlib/FAudio requires attribution, no misrepresentation of origin, marking altered source and an
  intact notice; Apache-2.0 Material Symbols requires the license/attribution text; Electron
  notices (`LICENSE.electron.txt`, `LICENSES.chromium.html`) cover Electron and bundled
  Chromium/Node.js/FFmpeg license texts.
- **Copyleft / source obligations:** FFmpeg inside Electron is LGPL-2.1-or-later (optional GPL parts
  are not enabled by default). The Windows manager uses Electron 45.7.0 x64 with the official
  non-proprietary FFmpeg build (`proprietary_codecs=false`, `ffmpeg_branding="Chromium"`).
  `LICENSES.chromium.html` carries the license/copyright notices; the exact corresponding source
  (Electron v45.7.0 + Chromium 156.0.8078.129 + `chromium/third_party/ffmpeg` revision
  `9db86ce5...` + Electron FFmpeg patches/build args) is packaged as
  `Asher-2.2.0-ffmpeg-source.zip` alongside the release and referenced by
  `licenses/third-party/ffmpeg/SOURCE-OFFER.txt`. Codec/patent considerations are separate from
  the LGPL license.
- **Operational notes:** keep the FFmpeg source archive with every Windows release (`prepare:ffmpeg`
  generates it); when Electron/FFmpeg is updated, update the pinned asset hashes, source tree
  digests, notices, inventory and SBOM together. FAudio's unmodified-source provenance is recorded
  in `Patches/Asher.Patching.MusicReplacer/native/README.md`; if future builds apply patches, mark the
  modified source per zlib condition 2. Material Symbols is covered by Apache-2.0 with internal
  Version 2.783 and a locked asset hash. Microsoft XNA Framework 4.0 is an external GAC
  prerequisite, not redistributed; Windows setup instructions are in the README files.
- **Independence and removal requests:** see the policy in [`README.md`](../README.md) and
  [`README.pt-BR.md`](../README.pt-BR.md). Asher is an unofficial independent project and is not
  affiliated with, sponsored by, or endorsed by the creators or rights holders of *Dust: An
  Elysian Tail*.

## Dust: An Elysian Tail restrictions

Asher's MIT license grants no authorization to redistribute, sublicense or distribute:

- Original Dust executables or modified copies thereof (beyond the user's own local launcher backup).
- Game assets, textures, models, audio banks, music, sounds, dialogue or data files.
- Proprietary content, save files or derived proprietary content.
- Trademarks, logos, names or visual identity belonging to third parties.

Asher is an unofficial community project and is not affiliated with, sponsored by or endorsed by the
creators or publishers of *Dust: An Elysian Tail*. Users must own a legitimate copy of the game;
Asher never redistributes game files. The project independence and legitimate removal-request policy
is stated in [`README.md`](../README.md) and [`README.pt-BR.md`](../README.pt-BR.md).
