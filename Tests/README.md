# Tests

Test code and test-only tooling live here, separate from production projects.

| Path | Contents |
|------|----------|
| `Unit/Asher.Services.Tests` | xUnit, net8.0. Services, ContentPatcher v1/v2 (Texture2D/Song/Effect loaders, manifests, containers), Staging, audio service, settings, session/rich presence. Links production sources directly for `internal` access. |
| `Unit/Asher.Runtime.Staging.Tests` | xUnit, net8.0. Staging runtime (`Asher.Runtime.Staging` sources linked in, no assembly reference). |
| `Unit/Asher.Patching.MusicReplacer.Tests` | xUnit, net472 x86. MusicReplacer module: SDK API, config/legacy parsing, Media Foundation formats, `CueVolumeMap`/`GainMath`, WAV reader. |
| `Unit/Asher.Patching.IntroSkipper.Tests` | xUnit, net472 x86. Intro Skipper module: safe state transition, reflection diagnostics, XNA `Color`/`GraphicsDevice.Clear(Color)` resolution. |
| `Tools/Asher.Host.TestClient` | Manual JSONL protocol client used to drive a real `Asher.Host` process. Not a test framework project. |

Run everything from the repository root:

```powershell
dotnet test Tests/Unit/Asher.Services.Tests/Asher.Services.Tests.csproj -c Debug
dotnet test Tests/Unit/Asher.Patching.MusicReplacer.Tests/Asher.Patching.MusicReplacer.Tests.csproj -c Debug
dotnet test Tests/Unit/Asher.Patching.IntroSkipper.Tests/Asher.Patching.IntroSkipper.Tests.csproj -c Debug
dotnet test Tests/Unit/Asher.Runtime.Staging.Tests/Asher.Runtime.Staging.Tests.csproj -c Debug
dotnet run --project Tests/Tools/Asher.Host.TestClient -p:Platform=x86
```

## What is intentionally not here

`Asher.Electron/scripts/*.mjs` (smoke tests, UI controller tests, build and packaging scripts) stay
in the Electron package. They are invoked by `npm run ...` from `Asher.Electron`, resolve
`node_modules` and the Electron sources relative to that package, and are shipped next to the
packaging scripts they belong to. Moving them would duplicate package configuration without making
anything clearer. Their commands are documented in `.opencode/skills/asher-testing/SKILL.md`.

## Historical documents

Stage reports, investigations and dated plans under `docs/` keep the paths that were valid when they
were written. They are evidence, not instructions; current commands are the ones above and in
`AGENTS.md`.
