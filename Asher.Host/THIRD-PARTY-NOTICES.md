# Third-party notices — Asher runtime

Asher installs these files into `<game>/Asher/`. Keep them with the binaries when you copy or
redistribute the folder.

Asher's own code is MIT-licensed (root `LICENSE`); third-party components remain under their own
licenses and Asher's MIT license does not replace or absorb them. The repository-level index is
root `THIRD-PARTY-NOTICES.md`; canonical full texts are under `licenses/third-party/`, and the
policy is in `docs/Licensing.md`.

| File in `Asher/` | Component | Version | License | Origin |
|---|---|---|---|---|
| `0Harmony.dll` | Lib.Harmony | 2.4.2 (NuGet, commit `a264a1bf1ce689e4589e8dcc54b1e2818602a90a`) | MIT | github.com/pardeike/Harmony |
| (embedded in `0Harmony.dll`) | MonoMod.Core | 1.3.3.0 | MIT | github.com/MonoMod/MonoMod |
| (embedded) | MonoMod.Utils | 25.0.11.0 | MIT | github.com/MonoMod/MonoMod |
| (embedded) | MonoMod.Backports | 1.1.2.0 | MIT | github.com/MonoMod/MonoMod |
| (embedded) | MonoMod.ILHelpers | 1.1.0.0 | MIT | github.com/MonoMod/MonoMod |
| (embedded) | MonoMod.Iced | 1.21.0.0 | MIT | github.com/MonoMod/MonoMod |
| (embedded) | Mono.Cecil | 0.11.6.0 | MIT | github.com/jbevain/cecil |

MonoMod and Mono.Cecil are merged into `0Harmony.dll`; Asher does not ship or load them as separate
files. Versions are the assembly references recorded in the Lib.Harmony 2.4.2 binary.

The MusicReplacer module ships a different third-party binary with its own document:

| File in `Mods/Asher.Patching.MusicReplacer/` | Component | License | Document |
|---|---|---|---|
| `FAudio.dll` | FAudio 26.12 | zlib | `LICENSE` and `THIRD-PARTY-NOTICES.md` in the same folder |

FAudio's notices are not duplicated here on purpose; the module folder is the single source for them.

## MIT License

Applies to Lib.Harmony, MonoMod and Mono.Cecil.

Copyright notices:

- Lib.Harmony: Copyright (c) 2017 Andreas Pardeike
- MonoMod: Copyright (c) 2015 - 2020 0x0ade
- Mono.Cecil: Copyright (c) 2008 - 2015 Jb Evain; Copyright (c) 2008 - 2011 Novell, Inc.

Permission is hereby granted, free of charge, to any person obtaining a copy of this software and
associated documentation files (the "Software"), to deal in the Software without restriction,
including without limitation the rights to use, copy, modify, merge, publish, distribute,
sublicense, and/or sell copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all copies or substantial
portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT
NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND
NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES
OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN
CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
