---
name: asher-reverse-engineering
description: Use when investigating Dust An Elysian Tail or any shipped .NET/XNA game assembly to answer a modding question — ContentPatcher asset loading, Harmony patch targets, lifecycle/bootstrap order, assembly dependencies, or comparing game builds. Covers evidence discipline with REA managed tools plus ILSpy, canonical project documentation, and Vault correlation.
---

# Asher Reverse Engineering

Laboratory rules for answering Asher questions from shipped game artifacts. This skill governs
**discovery**; implementation stays in the normal Asher workflow, and documentation placement stays
with `asher-documentation`.

Core principle: **a claim is only as strong as the evidence tier behind it, and the tier is stated
every time.**

## Non-negotiable rules

- Never modify `DustAET.real.exe`, `DustAET.exe`, `.xnb` files, or anything inside the game folder.
  Analysis reads copies/bytes; it writes only to a scratch directory outside the repo and game.
- Static analysis does not execute the target. Do not launch the game "to see" during an
  investigation; runtime validation is a separate, approved step.
- Do not write a patch before the findings are documented (scratch note or canonical update) and the
  user approves the plan.
- Do not invent MCP tools, flags, or members. Confirm the tool exists and read its schema first.
- Do not assert versions, libraries, or behavior from memory. Dust facts come from evidence.

## Evidence tiers (label every statement)

| Tier | Label | Source | May justify |
|------|-------|--------|-------------|
| Direct assembly observation | **CONFIRMED** | REA `inspect_managed_*` (bytes, metadata, CIL, hashes) | Patch design on that exact build |
| Decompiler reconstruction | **INFERRED** | ILSpy C# output, or REA pseudocode | Understanding flow; needs a CONFIRMED anchor |
| Documented but not re-checked | **DOCUMENTED** | repo docs, Vault, prior reports | Planning only; re-verify before acting |
| Guess / untested idea | **UNKNOWN / HYPOTHESIS** | reasoning | Next experiment, never a patch |

Rules that follow from the table:

- ILSpy output is **never canonical**. Decompilers rename, inline, reorder, and fabricate
  `switch`/`goto` shapes; the IL and metadata are the fact.
- Metadata tokens and MVID are build-local. Never carry a token from one build to another.
- An empty REA collection is not proof of absence unless coverage is complete and `unresolved_*`
  rows were checked.
- A static call edge does not prove the call runs, or which overload virtual dispatch picks.

## Target knowledge (verify before relying)

Recorded facts live in the repository, not in this skill. Canonical references:

- `docs/content-patcher/CONTENTPATCHER-V2.md` - Content Patcher v2 contract: opt-in activation,
  loader registry, Texture2D/Song/Effect loaders, runtime evidence and compatibility matrix. Read
  this before v2 ContentPatcher work.
- `docs/content-patcher/CONTENTPATCHER-V1.md` - ContentPatcher v1 baseline: architecture,
  initialization, wrappers, cache, ownership, configuration, compatibility, tests, runtime evidence,
  diagnostics and limitations.
- `docs/Cross-Platform-Architecture.md` - platform contracts and Linux layout/build/packaging.
- `AGENTS.md` — project contract and component map.
- `Asher.Linux/README.md` — native bootstrap.

Re-verify documented facts against the current build before relying on them.

What the lab expects, and why it matters:

- Game managed assembly is `DustAET` (from `DustAET.real.exe`); Asher swaps the launcher on Windows
  and attaches on Linux. The managed layer is the analysis target for modding questions.
- Framework and graphics stack are documented as .NET Framework + XNA from the GAC. Local DLL
  discovery beside the executable proves nothing — XNA identity must be checked by assembly identity,
  including public key token.
- Harmony loads mod assemblies from `<game>/Asher/Mods` through `Asher.Runtime`
  (`Bootstrap/PatchModuleLoader.cs`, `Bootstrap/HarmonyTargetResolver.cs`). Read those files before
  proposing a patch target so the report names the real loader/lifecycle path.
- The SDK contracts are `Asher.SDK/Patching/IAsherPatchModule.cs`,
  `IAsherLifecycleModule.cs`, `IAsherPreInitModule.cs`. A patch that cannot be expressed through them
  is an architecture question, not a quick fix.
- ContentPatcher lives at `Patches/Asher.Patching.ContentPatcher/`. V1 state, verified root causes
  (static fields, generic-method limitation) and validated scope are in
  `docs/content-patcher/CONTENTPATCHER-V1.md`; v2 loaders (Texture2D/Song/Effect), tests, runtime
  evidence and compatibility matrix are in `docs/content-patcher/CONTENTPATCHER-V2.md`. Both v1 and
  v2 are runtime-validated for `Texture2D`; v2 Effect/Song have documented partial coverage. Read
  before re-deriving.
- Intercepting a `ContentManager` is instance substitution, not a method detour: the instance owns a
  loaded-asset cache and is `IDisposable`. Timing, double loads, and disposal are part of the design,
  not an afterthought.


## Tool division

| Question | Tool | Never |
|---|---|---|
| Identity, MVID, frameworks, metadata coverage | REA `inspect_managed_artifact` | Trusting file names or versions |
| Types, members, signatures, CIL hashes, call/field refs, #US strings | REA `inspect_managed_members` | Reading ILSpy output as CIL |
| P/Invoke, ModuleRef, native implementation flags | REA `inspect_managed_native_boundaries` | Claiming verified native exports |
| Component graph and extension points | REA `project_managed_application_graph` | Hand-drawing a graph not backed by Evidence |
| Build-to-build differences | REA `compare_managed_members` | Diffing decompiled C# text |
| Readable C#, structure, control-flow intuition | ILSpy `ilspycmd` | Citing it as observation |
| Attaching ILSpy output to the ledger | REA `import_managed_reconstruction` | Mixing it in as CONFIRMED |

REA is the canonical, execution-free parser. There is **no managed decompiler inside REA**; ILSpy is
the reconstruction oracle and its output enters REA only through `import_managed_reconstruction`, which
locks each method to artifact SHA-256, MVID, token, signature hash, and IL tuple hash.

Native engines (Ghidra/IDA/Hopper) are not the default route for this game. If a question actually
needs native code, say so and confirm the provider is available first; do not assume.

### Before first tool call

1. `search` for the tool name in the `rea` namespace; read the returned signature. In OpenCode Code
   Mode the call form is `tools.rea.<name>` (`tools["rea"].<name>`); `search` itself is global.
2. `binary_session({})` if availability is unknown or the session may be stale.
3. Use absolute paths to artifacts. Never let a tool guess a target from context.
4. After a summary result, page with `inspect_analysis_view`; read coverage and `unresolved_*` rows
   before treating an empty collection as absence.

### ILSpy, concrete

`ilspycmd` 11.2.0.10050 is installed as a global .NET tool (`ilspycmd` on PATH). Record the exact
version in every report; a different version is different inference.

```bash
# list types
ilspycmd -l c <assembly.dll>
# one type, all members
ilspycmd -t Dust.Game1 <assembly.dll>
# one method by token, IL only
ilspycmd -il -m 0x06000005 <assembly.dll>
# project-tree output for browsing (scratch dir, never the repo or game folder)
ilspycmd -p -o "%TEMP%\asher-decompile\<build-sha>" <assembly.dll>
```

Path rules:

- Decompile from a copy or directly from the read-only original; never write output beside it.
- `REA_ILSPY_CMD_PATH` only feeds REA diagnostics (`rea doctor`); REA never invokes the decompiler
  itself. On this host it is unset, and the `.cmd` shim is not directly executable by REA even when
  set, so doctor reports `config_drift` while the tool works from a shell. Record the version, use the
  absolute path, and do not change global configuration without approval.
- For imported reconstructions, copy the `decompiler` block from `import_managed_reconstruction` and
  supply the real name/version/family and the exact options used.

## Investigation workflow

A relevant investigation starts only with a technical question. "Understand the game" is not one.

1. **Question and success criterion** — one sentence, plus what evidence would answer it.
2. **Assemblies** — which managed files and resources are in scope; exclude the rest explicitly.
3. **Identity** — for each artifact: absolute path, size, SHA-256, MVID, assembly identity/version,
   build/flags. REA returns these; copy them verbatim into the report.
4. **Relevant types and members** — find them by exact name; note unmatched names instead of
   guessing. Example: `inspect_managed_members` with `type_names: ["Dust.Game1"]`,
   `detail: "summary"`, then page with `inspect_analysis_view` `kind: "managed-members"`.
5. **CIL and relations** — inspect bodies, call edges, field accesses, `#US` strings, and exception
   regions. State your anchors (tokens + hashes) so the claim is checkable.
6. **Reconstruction** — only when CIL alone is hard to read. Add `import_managed_reconstruction` and
   keep the inference label.
7. **Correlate with Asher** — locate the exact service, SDK contract, or mod project that would
   consume the finding. Name files and members, not "the backend".
8. **Hypotheses** — each with confidence (high/medium/low) and the evidence that would falsify it.
9. **Limitations and unknowns** — coverage gaps, partial metadata, unresolved rows, native boundaries,
   runtime-only behavior. Record them with `record_unknown` when they will matter later.
10. **Validation plan** — smallest experiment that separates the hypothesis from its alternative:
    build, deploy, log line, or a second artifact comparison. Real-game runs require approval.
11. **Hygiene** — export the evidence the report cites, `record_unknown` the open rows, and
    `close_binary` when the engine is no longer needed. A simulated or read-only investigation says
    so in the report and does not create a file it cannot verify.

Batch around a hypothesis instead of walking the whole assembly. Stop when the question is answered;
note the rest as unknowns.

## Findings and documentation

Do not add numbered investigation reports or a historical investigation trail to the repository. Keep
working notes in a scratch directory outside the repo (for example `%TEMP%\asher-re-work\`). When a
finding changes the project's current understanding, update the canonical document that owns it
(`docs/content-patcher/CONTENTPATCHER-V1.md` or `CONTENTPATCHER-V2.md` depending on the v1/v2 scope)
with the durable, verified facts only.

A scratch note should still be checkable:

```markdown
# <Question>

## Question and success criterion
## Scope (assemblies, resources, exclusions)
## Artifact identity
| Path | SHA-256 | MVID | Identity/version | Notes |
## Documented, not re-checked (source + date)
## Evidence (CONFIRMED)
## Types and methods involved
## Relations and execution flow
## Reconstruction (INFERRED)
## Hypotheses and confidence
## Limitations and UNKNOWN
## Implications for Asher
## Recommended next tests
```

Keep Evidence IDs (`ev_...`), tokens, hashes, and tool names so a reader can re-open the same REA
session and reach the same rows. Never commit scratch notes or transient logs.

## Vault (knowledge source, not workspace)

Vault: the local Obsidian vault that also backs the Digital Garden behind the website. It is curated
knowledge, not authority on behavior: current code and the assembly win on conflict.

Read-only by default. Never move, rename, delete, bulk-rewrite, or publish notes; never treat the Vault
as Asher's working directory; never copy repository documents into it; never create another Vault.

Retrieval is first and selective:

| Start here | For |
|---|---|
| `Knowledge/README.md`, `Knowledge/Knowledge-Index.md` | scope, conventions, quick-retrieval map |
| `Knowledge/Environment-Map.md` | where each thing lives |
| `Knowledge/Asher-Overview.md` | Asher technical overview + evidence table |
| `Knowledge/Asher-Validation.md` | evidence levels, install-vs-execution, how to validate |
| `Knowledge/Asher-ContentPatcher-Investigation.md` | ContentPatcher background/root cause; current state is in the repo canonical doc |
| `Asher/` (📖 Project Overview, 🧠 Architecture, 🚀 Runtime & Installation, 📊 Status & Roadmap) | published-facing Asher docs |

Then follow links to the repository; do not scan the whole Vault.

Rules for using what you find:

- Cite `[[Note Name]]` in the report and say whether the claim came from the note or from re-verified
  evidence.
- Preserve the Vault's state vocabulary (Documentado / Implementado / Commitado / Validado,
  Confirmado / Não confirmado / Contradito). It is not the same axis as this skill's
  CONFIRMED / INFERRED / UNKNOWN — translate explicitly when combining them.
- Dated notes (for example `Asher-Git-State`) are snapshots, not current state.
- Divergence between a note and current evidence: report it. Do not silently pick one or overwrite.
- The Vault has its own `.opencode/skills/knowledge-base` rules; follow them for retrieval and writing.
  Vault edits need the user's explicit authorization and stay small and targeted.

Placement: durable technical facts belong in the repository's canonical documentation; the Vault
holds synthesis and durable knowledge, not a mirror. The two sides are never synchronized
automatically. Do not create repository investigation reports just to record the process.

## Asher integration

- Discovery and implementation are separate deliverables. The report ends with a proposed patch and
  test plan; code lands only after approval, in the owning project.
- Preserve the installation layout, JSONL contracts, and launcher chain. A finding that suggests
  changing them is an architecture decision for the user, not an implementation detail.
- Before proposing a patch, check it against the SDK lifecycle actually available
  (`PreInit` / `Lifecycle` / `Patch`), and against the canonical ContentPatcher
  `CONTENTPATCHER-V1.md` / `CONTENTPATCHER-V2.md` limitations.
- Validation order: build the touched project (`-p:Platform=x86` for the .NET Framework side), run
  unit/smoke tests, then real-game validation only with approval. Logs:
  `<game>/Asher/AsherLogs/runtime_*.log`.

## Red flags

- "The decompiled code clearly shows…" — that is INFERRED; find the CIL anchor.
- "The field is an instance field" / "the method is non-virtual" — check the metadata flags; the
  canonical ContentPatcher doc records how expensive that assumption was.
- "There is no such type" after one empty query — check coverage and unmatched rows.
- Patching a generic method or a GAC-declared type because "Harmony supports it" — confirm against the
  recorded Harmony/MonoMod limitation first.
- "Works on my build" — tokens and hashes are build-local; say which build.
- Treating an asset key from docs or a prior report (for example `gfx/ui/main_menu`) as the target
  before it appears in `#US` or a `Load<T>` call operand — that is a hypothesis.
- Starting to edit code mid-investigation — finish the report first.
