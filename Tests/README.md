# Tests

Test code and test-only tooling live here, separate from production projects.

| Path | Contents |
|------|----------|
| `Unit/Asher.Services.Tests` | xUnit, net8.0. Services, ContentPatcher, Staging, audio service, settings. Links production sources directly for `internal` access. |
| `Unit/Asher.Runtime.Staging.Tests` | xUnit, net8.0. Staging runtime (`Asher.Runtime.Staging` sources linked in, no assembly reference). |
| `Unit/Asher.Patching.Audio.Tests` | xUnit, net472 x86. Audio module: SDK API, config parsing, `CueVolumeMap`/`GainMath`, WAV reader. |
| `Unit/Asher.ContentPatcher.EffectPoc.Tests` | xUnit, net8.0. Effect PoC core. Run by `.github/workflows/poc-tests.yml`. |
| `Unit/Asher.ContentPatcher.SongPoc.Tests` | xUnit, net8.0. Song PoC core. Run by `.github/workflows/poc-tests.yml`. |
| `Tools/Asher.Host.TestClient` | Manual JSONL protocol client used to drive a real `Asher.Host` process. Not a test framework project. |

Run everything from the repository root:

```powershell
dotnet test Tests/Unit/Asher.Services.Tests/Asher.Services.Tests.csproj -c Debug
dotnet test Tests/Unit/Asher.Patching.Audio.Tests/Asher.Patching.Audio.Tests.csproj -c Debug
dotnet test Tests/Unit/Asher.Runtime.Staging.Tests/Asher.Runtime.Staging.Tests.csproj -c Debug
dotnet test Tests/Unit/Asher.ContentPatcher.EffectPoc.Tests/Asher.ContentPatcher.EffectPoc.Tests.csproj -c Release
dotnet test Tests/Unit/Asher.ContentPatcher.SongPoc.Tests/Asher.ContentPatcher.SongPoc.Tests.csproj -c Release
dotnet run --project Tests/Tools/Asher.Host.TestClient -p:Platform=x86
```

## What is intentionally not here

`Asher.Electron/scripts/*.mjs` (smoke tests, UI controller tests, build and packaging scripts) stay
in the Electron package. They are invoked by `npm run …` from `Asher.Electron`, resolve
`node_modules` and the Electron sources relative to that package, and are shipped next to the
packaging scripts they belong to. Moving them would duplicate package configuration without making
anything clearer. Their commands are documented in `.opencode/skills/asher-testing/SKILL.md`.

PoC harnesses (`Patches/Asher.Patching.ContentPatcher.*Poc*`) stay under `Patches/` because they are
XNA-bound prototypes that are never part of the shipped payload; only their test projects moved.

## Historical documents

Stage reports, investigations and dated plans under `docs/` keep the paths that were valid when they
were written. They are evidence, not instructions; current commands are the ones above and in
`AGENTS.md`.
