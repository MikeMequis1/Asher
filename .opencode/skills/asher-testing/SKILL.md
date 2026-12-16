---
name: asher-testing
description: Use when building, testing, validating, packaging, or verifying a change in Asher - C# builds, xUnit tests, headless smoke tests, JSONL test client, dev run, Windows/Linux packaging, or deciding whether real Dust execution is required.
---

# Asher Testing and Validation

Validation strategy for Asher. Command inventory and per-script purpose; for install/packaging
narrative see `README.md` and `docs/Cross-Platform-Architecture.md`.

## Choose scope by change

1. **Smallest scope first** - build the changed C# project, then run the relevant smoke/unit test.
2. **Broader when needed** - `npm run smoke` for cross-cutting changes; `npm start` for UI;
   `npm run test:ui` and `npm run test:main` for renderer/main tests.
3. **Real-game validation** - required for install, uninstall, launch, or runtime-patching changes.
   Must run on a machine with Dust: An Elysian Tail installed. Use only disposable, isolated
   installations/copies (never real saves or an active user install).
4. **Packaged validation** - run `npm run dist`, launch `Distribution/Asher.exe`, install into a game
   folder, confirm Finish stays in Distribution and `Uninstall-Asher.cmd` exists beside `DustAET.exe`.

Do not claim success without running the validation the change actually requires. Smoke tests use
temp paths (`--data-dir`) and isolated directories - they do not prove install/launch correctness.

## Build

```bash
# C# backend (from repo root)
dotnet build Asher.Host/Asher.Host.csproj -c Debug -p:Platform=x86

# Solution (Debug/Release, x86)
dotnet build Asher.sln -c Debug -p:Platform=x86

# All host deps including patching projects
cd Asher.Electron && npm run build:host:debug
```

Linux builds Host-side projects AnyCPU/x64.

## .NET unit tests (xUnit)

```bash
dotnet test Tests/Unit/Asher.Services.Tests/Asher.Services.Tests.csproj -c Debug
dotnet test Tests/Unit/Asher.Runtime.Staging.Tests/Asher.Runtime.Staging.Tests.csproj -c Debug
dotnet test Tests/Unit/Asher.Patching.MusicReplacer.Tests/Asher.Patching.MusicReplacer.Tests.csproj -c Debug
```

`Asher.Services.Tests` covers services, ContentPatcher v1/v2 (Texture2D/Song/Effect loaders,
manifest, path policy, containers, session/ownership), Staging profiles/runtime, audio service,
session/rich presence, settings and platform contracts. `Asher.Runtime.Staging.Tests` covers the
staging runtime (links sources, no XNA reference). `Asher.Patching.MusicReplacer.Tests` is net472/x86.

## Effect container tool (development-only)

```bash
dotnet run --project Tools/Asher.ContentPatcher.EffectPackager/Asher.ContentPatcher.EffectPackager.csproj -- pack effect.fxo effect-wrapped.fxo
dotnet run --project Tools/Asher.ContentPatcher.EffectPackager/Asher.ContentPatcher.EffectPackager.csproj -- inspect effect-wrapped.fxo
```

The packager adds the 16-byte XNA envelope required by the v2 Effect loader. It is not part of the
shipped payload.

## JSONL protocol validation

```bash
dotnet run --project Tests/Tools/Asher.Host.TestClient -p:Platform=x86
```

## Smoke tests (headless, no GUI)

```bash
cd Asher.Electron
npm run smoke            # Full suite
npm run smoke:setup      # Game folder detect/validate/save
npm run smoke:manager    # getMods + setModEnabled failure path
npm run smoke:content-patcher  # Content Patcher state + v1 failure paths
npm run smoke:shell      # Application shell lifecycle
npm run smoke:install    # Install with invalid path (safe)
npm run smoke:uninstall  # Uninstall with invalid path (safe)
npm run smoke:complete-uninstall # Disposable install -> use/persist -> complete uninstall -> restart -> clean reinstall
npm run smoke:emergency-cleanup  # Disposable generated Uninstall-Asher.cmd complete cleanup
npm run smoke:emergency-scope    # Emergency helper isolation with two installations / removed record / moved helper
npm run smoke:multi-install      # Multi-installation uninstall failure, persisted retry by operation id, last cleanup/reinstall
npm run smoke:ui-multi-failure   # Real Electron UI two-installation failure + retry target identity
npm run smoke:ui-staging         # Real Electron UI staging create/list/remove/persistence/failure isolation
npm run smoke:ui-navigation      # Real Electron UI navigation, persistence, uninstall and restart (isolated)
npm run smoke:launch     # Launch preconditions + failure path
npm run smoke:payload    # Verify install-payload contents
npm run smoke:platform   # Platform capabilities + install-state contract
npm run smoke:preflight  # Environment preflight contract
```

Renderer/main logic tests (no Electron window):

```bash
cd Asher.Electron
npm run test:ui          # Localization/DOM hygiene + controller/presentation tests
npm run test:main        # Host client, main security, error localization
```

## Dev run

```bash
cd Asher.Electron && npm start
```

## Windows packaging

```bash
cd Asher.Electron
npm run dist       # clean + build:host x86 Release + prepare:ffmpeg + electron-builder dir/zip/nsis x64 + latest.yml + sync Distribution/
npm run publish    # same as dist, publishes GitHub Release - requires private/GH_TOKEN
```

Outputs: `dist/win-unpacked/` (Electron x64 manager with x86 Host payload), `dist/Asher-Setup-<version>.exe`
(NSIS x64), `dist/Asher-<version>-win-x64.zip` (x64 contents), `dist/Asher-<version>-ffmpeg-source.zip`,
`dist/latest.yml`, and repo-root `Distribution/` (synced unpacked app).

## Linux packaging (run on Linux)

Prerequisites: .NET SDK 8, Node.js + npm, `gcc`, a Roslyn C# 9 compiler (`csc`/`CSC`); Electron needs
NSS/NSPR/ALSA system libraries at runtime. Full list: `docs/Cross-Platform-Architecture.md` *
Linux dependencies*.

```bash
cd Asher.Electron
npm run build:host:linux        # dotnet publish Asher.Host linux-x64 -> build/linux-host
npm run stage:linux-payload -- --source ../Asher.Linux/out --dest build/linux-host/install-payload
npx electron-builder --linux AppImage tar.gz --x64
npm run verify:linux
npm run dist:linux              # one-shot: publish + Asher.Linux + stage + package + verify
npm run publish:linux           # additionally uploads release assets/metadata
```

Outputs: `dist/Asher-<version>-linux-x86_64.AppImage`, `Asher-<version>-linux-x64.tar.gz`,
`latest-linux.yml`, `linux-unpacked/` (manager binary `Asher`). AppImage requires Linux tooling;
`tar.gz` and `--dir` can be produced cross-platform. `build/` and `dist/` are gitignored.

## Known limitations

- Smoke tests use temp paths, not real game folders.
- Manager deploy/relaunch was removed - UI is Distribution-only; the game folder gets an emergency
  uninstall script instead.
- `npm run dist` may fail on Windows without symlink privilege when electron-builder caches
  `winCodeSign` (Developer Mode or elevated terminal).
- Patching/runtime builds need XNA 4.0 GAC assemblies - see `README.md` *Addendum - XNA Framework*.
- No DOM/E2E tests: UI controller tests and smoke tests exercise JavaScript logic and JSONL/Host
  integration, not a real Electron window.
