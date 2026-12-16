# Asher API reference build

Builds the public API reference for `Asher.SDK` with DocFX, using the Anarchy Toolkit.

## Prerequisites

- Windows
- .NET 10 SDK, selected by the root `global.json`
- .NET Framework 4.7.2 targeting pack
- access to NuGet (the build restores `Anarchy.Toolkit.Automation.Build` `8.2.1`)

## Command

From the repository root:

```powershell
dotnet run --project build/_build.csproj -- GenerateApiReference
```

The command compiles only `Asher.SDK` in `Release`/`x86`, resolves its references, generates the DocFX site, removes
source maps and DocFX's build manifest, and writes the Asher manifest.

## Output

```text
docs/api/site/
  index.html
  api/*.html
  public/*
  manifest.json
```

`docs/api/site/` and `docs/api/api/` are generated and ignored by Git. The source configuration stays in
`docs/api/`.

## Manifest

`docs/api/site/manifest.json` records:

- product and product version (`Asher.Electron/package.json`, currently `2.2.0`);
- source commit (the base commit) and branch;
- `sourceTreeDirty`, indicating whether the worktree has uncommitted changes;
- `sourceDiffHash`, present only when dirty: SHA-256 over `git diff --binary HEAD` plus every
  untracked non-ignored file, using length-prefixed framing (8-byte little-endian lengths) for
  paths and contents, with relative paths in ordinal order;
- generation time in UTC;
- toolkit and DocFX versions;
- documented projects and assembly versions;
- a SHA-256 `artifactHash` over the site files, excluding the manifest itself.

`sourceCommit` alone is the base commit; `sourceTreeDirty` and `sourceDiffHash` identify the
uncommitted delta that was actually used. Ignored/generated files are not part of `sourceDiffHash`.
The delta hash uses `tracked\0`, a length-prefixed `git diff --binary HEAD` blob, `untracked\0`,
an 8-byte file count, then each path and content as length-prefixed blobs. This keeps arbitrary
binary content unambiguous.
`artifactHash` is deterministic for the same content; `generatedAtUtc` is intentionally excluded from the hash.

## CI

`.github/workflows/ci.yml` is the main quality gate; its independent jobs run .NET tests and
solution builds, Node renderer/main tests, licensing and SBOM checks, and Windows/Linux package
builds.

`.github/workflows/docs-api.yml` is independent of that workflow. It builds and validates the
reference on Windows Server 2022 for pull requests, pushes to `develop`, manual dispatches and
published releases. It installs .NET 10, resolves the SDK through the root `global.json`, verifies
the .NET Framework 4.7.2 targeting pack, builds the host, runs `GenerateApiReference`, validates
the artifact and uploads `docs/api/site/` as `asher-api-docs-<sha>-<run_attempt>` with 14-day
retention.

The build job requires no secrets and has read-only repository contents. On pushes to `develop`,
or on a manual `workflow_dispatch` from `develop` with `publish=true`, the separate
`publish-api-reference` job (using environment `asher-publish` and the configured publishing app)
publishes the validated artifact to Mike's Stash under `docs/asher-api/` by creating or reusing an
automation PR; it never auto-merges. The artifact manifest, hash verification and destination
contract are unchanged.

## Limitations

- The build requires Windows because `Asher.SDK` targets .NET Framework 4.7.2 and x86.
- Only `Asher.SDK` is documented in this version.
- The generator command itself does not publish or open a pull request; publishing is performed by
  the workflow's publish job on `develop` or an explicit manual dispatch from `develop`.
- The normal Asher npm build and packaging scripts are unchanged.
