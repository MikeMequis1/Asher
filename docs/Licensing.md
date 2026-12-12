# Licensing and provenance

This page records the licensing situation of the repository. It is not legal advice, and it does not
change any license.

## Project license: not chosen

There is **no root `LICENSE`** for Asher. Until the owner picks one, the default legal position is
that all rights are reserved: third parties have no permission to copy, modify or redistribute the
Asher source or binaries beyond what copyright law allows.

- Publishing the source or a binary does not grant reuse rights by itself.
- Contributions have no agreed inbound license yet.
- Choosing a license (for example MIT, Apache-2.0 or a custom one) is an owner decision and is
  intentionally **not** made here.

The absence of a project license is unrelated to the dependencies: their licenses are obligations
Asher already satisfies (see below).

## Third-party licenses

Third-party obligations are documented next to the binaries that carry them:

| Document | Covers | Distributed to |
|---|---|---|
| `Asher.Host/THIRD-PARTY-NOTICES.md` | Lib.Harmony 2.4.2 and the MonoMod/Mono.Cecil code merged into `0Harmony.dll` (MIT) | `<game>/Asher/` and the install payload root |
| `Patches/Asher.Patching.Audio/native/LICENSE` + `native/THIRD-PARTY-NOTICES.md` | FAudio 26.12 (zlib) | `<game>/Asher/Mods/Asher.Patching.Audio/` and the payload |
| `packages/Lib.Harmony.2.4.2/LICENSE` | Lib.Harmony source package (MIT, upstream text) | repository only (build dependency) |

`payload-smoke-test.mjs` fails when a distributed binary has no matching notice and runs a negative
self-test that proves the check works, so these files cannot silently disappear from the payload.

The Linux packaging flow does not yet carry the runtime notice; the exact change is listed in
`docs/Cross-Platform-Architecture.md` ("Linux third-party notices").

## Affiliation

Asher is an unofficial community project. It is not affiliated with, sponsored by, or endorsed by the
creators or publishers of *Dust: An Elysian Tail*. The game is required to use the mods but is never
redistributed by this repository: no game audio, banks, textures, assemblies or saves are committed or
packaged.

## Owner decisions still open

1. Choose the project license (root `LICENSE`).
2. Decide whether to publish binaries, source, or both, and under which terms.
3. Confirm the third-party notice wording with the person publishing the build.
4. Decide whether the deferred Linux packaging resumes; if so, apply the notice change first.
