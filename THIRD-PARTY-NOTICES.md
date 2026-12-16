# Third-party notices — Asher

Asher's own source code and binaries are licensed under the MIT License in the repository root
[`LICENSE`](LICENSE). That license does not replace, absorb or alter the licenses of third-party
components. The authoritative machine-readable inventory is
[`licensing/third-party-inventory.json`](licensing/third-party-inventory.json); the policy and
maintenance process are documented in [`docs/Licensing.md`](docs/Licensing.md).

This file is the repository-level index of distributed third-party components. The full canonical
license texts are kept unchanged under `licenses/third-party/`.

## Distributed components

| Component | Version | Origin | License | Copyright | Distribution | Full text | Notes |
|---|---|---|---|---|---|---|---|
| Lib.Harmony | 2.4.2 | https://github.com/pardeike/Harmony | MIT | Copyright (c) 2017 Andreas Pardeike | Yes — `0Harmony.dll` in the Windows and Linux runtime payload and installed `<game>/Asher/` | [`licenses/third-party/harmony/LICENSE.txt`](licenses/third-party/harmony/LICENSE.txt) | Vendored NuGet package at `packages/Lib.Harmony.2.4.2/`. |
| MonoMod.Core | 1.3.3.0 | https://github.com/MonoMod/MonoMod | MIT | Copyright (c) 2015 - 2020 0x0ade | Yes — embedded in `0Harmony.dll` (no standalone DLL) | [`licenses/third-party/monomod/LICENSE.txt`](licenses/third-party/monomod/LICENSE.txt) | Upstream has no separate NOTICE file. |
| MonoMod.Utils | 25.0.11.0 | https://github.com/MonoMod/MonoMod | MIT | Copyright (c) 2015 - 2020 0x0ade | Yes — embedded in `0Harmony.dll` | [`licenses/third-party/monomod/LICENSE.txt`](licenses/third-party/monomod/LICENSE.txt) | Version read from the Lib.Harmony 2.4.2 assembly references. |
| MonoMod.Backports | 1.1.2.0 | https://github.com/MonoMod/MonoMod | MIT | Copyright (c) 2015 - 2020 0x0ade | Yes — embedded in `0Harmony.dll` | [`licenses/third-party/monomod/LICENSE.txt`](licenses/third-party/monomod/LICENSE.txt) | Version read from the Lib.Harmony 2.4.2 assembly references. |
| MonoMod.ILHelpers | 1.1.0.0 | https://github.com/MonoMod/MonoMod | MIT | Copyright (c) 2015 - 2020 0x0ade | Yes — embedded in `0Harmony.dll` | [`licenses/third-party/monomod/LICENSE.txt`](licenses/third-party/monomod/LICENSE.txt) | Version read from the Lib.Harmony 2.4.2 assembly references. |
| MonoMod.Iced | 1.21.0.0 | https://github.com/MonoMod/MonoMod | MIT | Copyright (c) 2015 - 2020 0x0ade | Yes — embedded in `0Harmony.dll` | [`licenses/third-party/monomod/LICENSE.txt`](licenses/third-party/monomod/LICENSE.txt) | Version read from the Lib.Harmony 2.4.2 assembly references. |
| Mono.Cecil | 0.11.6.0 | https://github.com/jbevain/cecil | MIT | Copyright (c) 2008 - 2015 Jb Evain; Copyright (c) 2008 - 2011 Novell, Inc. | Yes — embedded in `0Harmony.dll` (no standalone DLL) | [`licenses/third-party/mono-cecil/LICENSE.txt`](licenses/third-party/mono-cecil/LICENSE.txt) | Version read from the Lib.Harmony 2.4.2 assembly references. |
| FAudio | 26.12 | https://github.com/FNA-XNA/FAudio | Zlib | Copyright (c) 2011-2024 Ethan Lee, Luigi Auriemma, and the MonoGame Team | Yes — Windows MusicReplacer module only: `FAudio.dll` in install payload `DefaultMods/Asher.Patching.MusicReplacer/` and installed `Asher/Mods/Asher.Patching.MusicReplacer/` | [`licenses/third-party/faudio/LICENSE.txt`](licenses/third-party/faudio/LICENSE.txt) and `Patches/Asher.Patching.MusicReplacer/native/LICENSE` | Module-specific attribution and build details: `Patches/Asher.Patching.MusicReplacer/native/THIRD-PARTY-NOTICES.md`. Built from tag 26.12 (commit `fc207d37...`; source archive SHA-256 `34686965...`) without local source patches; native imports are Windows system DLLs, not redistributed. |
| Newtonsoft.Json | 13.0.4 | https://github.com/JamesNK/Newtonsoft.Json | MIT | Copyright (c) 2007 James Newton-King | Yes — manager Host `resources/asher-host/Newtonsoft.Json.dll` | [`licenses/third-party/newtonsoft-json/LICENSE.md`](licenses/third-party/newtonsoft-json/LICENSE.md) | Direct NuGet dependency of `Asher.Core`; no runtime transitive NuGet packages on net8.0. |
| System.Reflection.MetadataLoadContext | 8.0.1 | https://github.com/dotnet/runtime | MIT | Copyright (c) .NET Foundation and Contributors | Yes — manager Host `resources/asher-host/System.Reflection.MetadataLoadContext.dll` | [`licenses/third-party/system-reflection-metadataloadcontext/LICENSE.TXT`](licenses/third-party/system-reflection-metadataloadcontext/LICENSE.TXT), [`THIRD-PARTY-NOTICES.TXT`](licenses/third-party/system-reflection-metadataloadcontext/THIRD-PARTY-NOTICES.TXT) | Direct NuGet dependency of `Asher.Services`. |
| .NET Runtime | 8.0.34 | https://github.com/dotnet/runtime | MIT | Copyright (c) .NET Foundation and Contributors | Yes — self-contained manager Host runtime files under `resources/asher-host/` (Windows and Linux) | [`licenses/third-party/dotnet-runtime/LICENSE.TXT`](licenses/third-party/dotnet-runtime/LICENSE.TXT), [`THIRD-PARTY-NOTICES.TXT`](licenses/third-party/dotnet-runtime/THIRD-PARTY-NOTICES.TXT) | runtimepack `Microsoft.NETCore.App.Runtime` 8.0.34. |
| Electron | 45.7.0 | https://github.com/electron/electron | MIT | Copyright (c) Electron contributors; Copyright (c) 2013-2020 GitHub Inc. | Yes - packaged Windows x64 manager shell and Linux manager shell, including `resources/app.asar`; Asher.Host/runtime/modules stay x86 on Windows | [`licenses/third-party/electron/LICENSE.txt`](licenses/third-party/electron/LICENSE.txt) and [`licenses/third-party/ffmpeg/SOURCE-OFFER.txt`](licenses/third-party/ffmpeg/SOURCE-OFFER.txt) | `electron-builder` also writes `LICENSE.electron.txt` (Electron MIT) and `LICENSES.chromium.html` (Chromium 156.0.8078.129, Node.js 24.23.0 and FFmpeg Electron 45.7.0 non-proprietary (Lavf57) license texts) into every packaged app root; package verification content-checks these files. See FFmpeg note below. |
| Elevate | 1.0.0.2894 | https://github.com/jpassing/elevate | MIT | Copyright (c) 2007 Johannes Passing | Yes - Windows package helper `resources/elevate.exe` (SHA-256 `9b1fbf0c11c520ae714af8aa9af12cfd48503eedecd7398d8992ee94d1b4dc37`) injected by electron-builder for elevation/updater support into unpacked/Distribution and NSIS; the ZIP target may omit the helper binary | [`licenses/third-party/elevate/LICENSE.txt`](licenses/third-party/elevate/LICENSE.txt) | Not present in the Linux package. The MIT license is present in every Windows package root `licenses/third-party/elevate/`. |
| Material Symbols Outlined | variable-font (unversioned repository asset) | https://fonts.google.com/icons | Apache-2.0 | Copyright Google LLC | Yes - packaged in `resources/app.asar` at `src/renderer/assets/material-symbols/MaterialSymbolsOutlined.woff2` (SHA-256 `2622999566e0218ba6a6a895a3da9f291fed39e2dda245887d31d82e15f27950`) | [`licenses/third-party/material-symbols/LICENSE`](licenses/third-party/material-symbols/LICENSE) | Apache License 2.0 text downloaded from apache.org; embedded name table identifies Material Symbols Outlined Regular, Version 2.783 (Copyright 2024 Google LLC), axes FILL/GRAD/opsz/wght. Exact upstream commit/download date was not recovered; the asset hash locks the distributed bytes. |

FFmpeg note: the packaged `ffmpeg.dll` is the official non-proprietary Electron 45.7.0 Windows x64
build from `ffmpeg-v45.7.0-win32-x64.zip` (asset SHA-256 `8f978142...a9ae67f`; DLL SHA-256
`747984599af003ef90a65df370362ae70d98f314a2a15c19a389c59caefa167d`, PE32 x64). It is built with
`proprietary_codecs = false`, `ffmpeg_branding = "Chromium"`, `is_component_ffmpeg = true` and
`is_official_build = true`; Asher does not modify it. FFmpeg is LGPL-2.1-or-later;
`LICENSES.chromium.html` contains the license/copyright notices. The exact corresponding source is
distributed with the Windows release as `Asher-2.2.0-ffmpeg-source.zip` (Electron tag v45.7.0,
Chromium 156.0.8078.129, `chromium/third_party/ffmpeg` revision `9db86ce5...`, Electron FFmpeg
patches, build instructions); see [`licenses/third-party/ffmpeg/SOURCE-OFFER.txt`](licenses/third-party/ffmpeg/SOURCE-OFFER.txt).
Codec/patent questions remain separate from the LGPL license.

## How notices travel with distribution

- **Windows manager package (zip/NSIS/Distribution):** package root contains `LICENSE`,
  `THIRD-PARTY-NOTICES.md`, `LICENSE.electron.txt`, `LICENSES.chromium.html` and
  `licenses/third-party/`. `LICENSES.chromium.html` contains the Chromium, Node.js and FFmpeg
  license texts bundled by Electron; package verification content-checks them.
  `licenses/third-party/ffmpeg/SOURCE-OFFER.txt` records the FFmpeg corresponding-source offer;
  the source archive `Asher-2.2.0-ffmpeg-source.zip` is distributed alongside the Windows release.
  `resources/elevate.exe` is covered by `licenses/third-party/elevate/LICENSE.txt`.
  `resources/asher-host/install-payload/` contains the runtime notice
  `THIRD-PARTY-NOTICES.md` and the MusicReplacer module's `FAudio.dll`, `LICENSE` and
  `THIRD-PARTY-NOTICES.md`.
- **Linux manager package (tar.gz/AppImage):** package root contains the same license and notice
  files; `resources/asher-host/install-payload/` contains `THIRD-PARTY-NOTICES.md`.
- **Installed game folder:** Windows copies `Asher.Host/THIRD-PARTY-NOTICES.md` to `<game>/Asher/`
  and the MusicReplacer support folder with its license and notice; Linux copies
  `THIRD-PARTY-NOTICES.md` to `<game>/Asher/`. The Linux build does not include the MusicReplacer module.

The runtime-specific notice is [`Asher.Host/THIRD-PARTY-NOTICES.md`](Asher.Host/THIRD-PARTY-NOTICES.md);
the MusicReplacer module notice is [`Patches/Asher.Patching.MusicReplacer/native/THIRD-PARTY-NOTICES.md`](Patches/Asher.Patching.MusicReplacer/native/THIRD-PARTY-NOTICES.md).

## Not distributed

Development and test dependencies (`xunit`, `xunit.runner.visualstudio`, `Microsoft.NET.Test.Sdk`,
`electron-builder`, `electron-updater`) and the external Microsoft XNA Framework 4.0 platform
prerequisite are not part of Asher's packages or installed payload. They are listed with versions and
licenses in [`docs/Licensing.md`](docs/Licensing.md#development-test-and-build-only-dependencies-not-distributed).
No `Microsoft.Xna.Framework*.dll`, XNA installer or `FNA.dll` is present in the Windows artifacts;
Windows builds reference the XNA 4.0 assemblies from the machine's GAC. `README.md` and
`README.pt-BR.md` document the external prerequisite and Microsoft's official download links; the
full XNA Game Studio 4.0 license terms were not retrieved, so no additional notice obligation is
asserted beyond the documented external dependency.

The Linux build also uses **FNA 20.12** as a build-only compile reference for XNA-typed modules
(`ContentPatcher`, `GraphicsDeprofiler`): pinned official `FNA-2012.zip` source, license Ms-PL
(`licenses/build-tools/fna/LICENSE`, `lzxdecoder.LICENSE`, `monoxna.LICENSE`). `FNA.dll` is compiled
only as a compiler reference (or supplied explicitly via `FNA_DLL`); it is never copied into the
install payload or packages. The game supplies FNA at Linux runtime.

## Dust: An Elysian Tail

Asher's MIT license grants no rights to *Dust: An Elysian Tail*, its executable, assets, music,
textures, saves, trademarks or other proprietary content. Asher is an unofficial community project
and does not redistribute those files. Project independence and the policy for legitimate removal
requests are stated in [`README.md`](README.md) and [`README.pt-BR.md`](README.pt-BR.md).
