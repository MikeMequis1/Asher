# Investigations index

Canonical current-state documentation: [`docs/content-patcher/CONTENTPATCHER-V1.md`](../content-patcher/CONTENTPATCHER-V1.md).

These files are **historical evidence records** for ContentPatcher v1. They are preserved
unchanged for traceability; where they repeat context, the canonical document is the entry point.
Each record states its own scope and decision.

| # | Record | Contribution |
|---|---|---|
| 001 | `001-contentpatcher-premise-validation.md` | Confirmed static fields/non-initonly and PreInit→Apply order |
| 002 | `002-contentpatcher-runtime-preparation.md` | Corrected hooks, diagnostics, build/test baseline |
| 003 | `003-contentpatcher-pre-runtime-review.md` | Pre-runtime review; fallback gaps and asset choice |
| 004 | `004-contentpatcher-fallback-hardening.md` | Hardened path/device/asset failure handling |
| 005 | `005-contentpatcher-runtime-positive.md` | First runtime attempt; device resolution failure |
| 006 | `006-contentpatcher-graphics-device-resolution.md` | `IGraphicsDeviceService` fix |
| 007 | `007-contentpatcher-runtime-positive-after-device-fix.md` | First PASS: served texture + visual |
| 008 | `008-contentpatcher-runtime-negative-control.md` | Negative control inconclusive; per-entry `Enabled` semantics; audio crash separate |
| 009 | `009-contentpatcher-manager-lifecycle-and-fna-compatibility.md` | Lifecycle/cache analysis; XNA vs FNA differences |
| 010 | `010-contentpatcher-manager-lifecycle-implementation.md` | Public APIs, single `Game.Content`, ownership |
| 011 | `011-game-content-disposal-lifecycle.md` | `Game.Content` disposal analysis + addendum (`DeviceDisposing` → `Unload`) |
| 012 | `012-contentpatcher-replacement-cache.md` | Per-manager replacement cache |
| 013 | `013-contentpatcher-replacement-cache-review.md` | Review findings F1/F2/F6 |
| 014 | `014-contentpatcher-replacement-cache-hardening.md` | Unload guarantees, key documentation, tests |
| 015 | `015-contentpatcher-runtime-preflight.md` | Runtime protocol P1–P6 and observability limits |
| 016 | `016-contentpatcher-runtime-instrumentation.md` | Temporary instrumentation + session probe |
| 017 | `017-contentpatcher-instrumentation-review.md` | Independent review; GO WITH CONDITIONS |
| 018 | `018-contentpatcher-runtime-validation.md` | Instrumented runtime: S1–P6 evidence, Game.Content Unload |
| 019 | `019-contentpatcher-post-runtime-analysis.md` | Post-runtime analysis; instrumentation inventory |
| 020 | `020-contentpatcher-instrumentation-removal.md` | Instrumentation removed; 101 tests |
| 021 | `021-contentpatcher-v1-final-audit.md` | Final static audit; final artifact identity |
| 022 | `022-contentpatcher-v1-final-runtime-smoke.md` | Final binary runtime smoke S1–S4 PASS |
| 023 | `023-contentpatcher-v1-repository-consolidation.md` | Repository integration, docs consolidation, commit record |
| 024 | `024-contentpatcher-v1-post-merge-runtime-smoke.md` | Post-merge HEAD runtime smoke S1–S4 PASS |

Status: v1 runtime-validated on Windows/XNA for `Texture2D` (`gfx/ui/main_menu`) at pre-merge
`f2ac3aa4…` and at consolidated HEAD `b1dfc2b` (`2f507d3a…`, Investigation 024). Known gaps:
natural cache hit, replacements via `Game.Content`, memory/timing metrics, negative control on the
post-merge binary, FNA/Linux/Core-Adapter, other asset types.
