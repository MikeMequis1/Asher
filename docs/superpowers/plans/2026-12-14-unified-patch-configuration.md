# Unified Patch Configuration Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Replace the separate Content Patcher and Audio Manager screens with one feature-gated “Configuração de patches” screen, move Rich Presence into it, unify Audio editing into one card with a combo box, and make Home cards responsive with a blue/amber palette.

**Architecture:** Renderer-only changes. Feature visibility comes from the existing `moduleState()` data (`getMods`); no Host/JSONL changes. A new `patchConfig` screen hosts three feature-gated tab panels. Existing controllers and element IDs are reused; Settings loses Rich Presence and keeps its reset scoped to Settings-owned fields.

**Tech Stack:** Electron 35 renderer, plain ESM JavaScript, HTML, CSS, Node test runner, existing i18n/DOM audits.

**Spec:** `docs/superpowers/specs/2026-12-14-unified-patch-configuration-design.md`

## Global Constraints

- No Host, JSONL, service, SDK, installation-layout or ContentPatcher/Audio file-format changes.
- Keep renderer business logic out of `app.js` when it is reusable; use `feature-status.js` for feature gating.
- New UI text must exist in `en-US`, `pt-BR` and `es-ES`.
- Preserve keyboard focus, ARIA labels, reduced-motion behavior and existing element IDs where practical.
- Palette: blue base plus yellow/orange accents; light and dark themes both covered.
- Run `npm run test:ui` after renderer changes; final validation includes `npm run dist` and the packaged UI.

## Review Focus

- **Feature appears with the wrong module state:** missing/disabled modules must not expose the unified Home card or nav item; enabled Rich Presence alone must expose it.
- **Settings reset changes hidden preferences:** Settings → Reset must not reset Rich Presence fields after the move.
- **Audio cue lost during filtering/refresh:** selecting/filtering the combo box must keep the selected cue stable and keep import/remove/gain targets correct.
- **Narrow/very wide window:** cards must reflow without clipping, horizontal scroll or huge empty gutters.
- **Direct navigation to removed screens:** stale `contentPatcher`/`audio` navigation must land on Home or the unified screen without a blank page.

---

### Task 1: Feature gating helper

**Files:**
- Modify: `Asher.Electron/src/renderer/feature-status.js`
- Test: `Asher.Electron/scripts/feature-status-test.mjs`

**Interfaces:**
- Consumes: existing `MODULE_FILES` and `moduleState(mods, fileName)`.
- Produces: `activePatchFeatures(mods): { content: boolean, audio: boolean, richPresence: boolean, any: boolean }`.

- [ ] **Step 1: Write the failing test**

Add to `feature-status-test.mjs`:

```js
import { activePatchFeatures } from '../src/renderer/feature-status.js';

test('active patch features require enabled modules', () => {
  const mods = [
    { fileName: 'Asher.Patching.ContentPatcher.dll', isEnabled: true },
    { fileName: 'Asher.Patching.Audio.dll', isEnabled: false }
  ];
  assert.deepEqual(activePatchFeatures(mods), {
    content: true,
    audio: false,
    richPresence: false,
    any: true
  });
  assert.deepEqual(activePatchFeatures(null), {
    content: false, audio: false, richPresence: false, any: false
  });
});
```

- [ ] **Step 2: Run test to verify it fails**

Run: `node --test scripts/feature-status-test.mjs`
Expected: FAIL because `activePatchFeatures` is not exported.

- [ ] **Step 3: Implement `activePatchFeatures` in `feature-status.js`**

Use `moduleState` for each of the three `MODULE_FILES`; each boolean is `=== 'enabled'`; `any` is the OR.

- [ ] **Step 4: Run test to verify it passes**

Run: `node --test scripts/feature-status-test.mjs`
Expected: PASS.

- [ ] **Step 5: Commit**

```bash
git add Asher.Electron/src/renderer/feature-status.js Asher.Electron/scripts/feature-status-test.mjs
git commit -m "feat(ui): gate patch configuration by active modules"
```

---

### Task 2: Home card and sidebar visibility

**Files:**
- Modify: `Asher.Electron/src/renderer/index.html` (Home action grid)
- Modify: `Asher.Electron/src/renderer/app.js` (imports, card refs, `renderHome`, `renderHomeCardStatuses`, `renderSidebar`)
- Modify: `Asher.Electron/src/renderer/localization.js`
- Test: `Asher.Electron/scripts/application-shell-refresh-test.mjs` or a new `home-visibility-test.mjs` only if DOM-free helper is added.

**Interfaces:**
- Consumes: `activePatchFeatures()` from Task 1.
- Produces: `home-card-patch-config` element and `hasPatchFeatures()` helper in `app.js`.

- [ ] **Step 1: Replace Home cards**

In `index.html`, remove `home-card-content` and `home-card-audio`; insert one `home-card-patch-config` action card (`data-icon="tune"`) with title/description/status IDs.

- [ ] **Step 2: Gate Home and sidebar**

In `app.js`:
- Import `activePatchFeatures`.
- Add `hasPatchFeatures()` using `currentModuleState` for the three feature modules (or call `activePatchFeatures(featureMods)`).
- `renderHome`: hide `homeCardPatchConfig` when `!hasPatchFeatures()`.
- `renderSidebar`: replace `contentPatcher` and `audio` nav entries with one `patchConfig` entry; omit it entirely when `!hasPatchFeatures()`.
- Remove old `homeCardContent`/`homeCardAudio` refs and click bindings.
- Card status uses content/audio/Rich Presence counts or module labels; keep text explicit.

- [ ] **Step 3: Localization**

Add/replace keys in all three languages:
`nav.patchConfig`, `app.subtitle.patchConfig`, `home.card.patchConfig`, `home.card.patchConfigDesc`, `home.card.patchConfigStatus`.
Remove/retire `home.card.content`, `home.card.audio`, `nav.contentPatcher`, `nav.audio` only when no longer referenced.

- [ ] **Step 4: Verify audits**

Run: `npm run test:ui`
Expected: i18n audit reports 0 missing; DOM audit reports 0 missing; tests pass.

- [ ] **Step 5: Commit**

```bash
git add Asher.Electron/src/renderer/index.html Asher.Electron/src/renderer/app.js Asher.Electron/src/renderer/localization.js
git commit -m "feat(ui): replace feature cards with unified patch configuration card"
```

---

### Task 3: Unified screen and navigation model

**Files:**
- Modify: `Asher.Electron/src/renderer/index.html`
- Modify: `Asher.Electron/src/renderer/app.js`
- Modify: `Asher.Electron/src/renderer/application-shell.js`
- Modify: `Asher.Electron/src/renderer/localization.js`

**Interfaces:**
- Consumes: Task 1 feature booleans; existing `contentPatcher`, `audioManager`, `settings` controllers.
- Produces: `AppScreen` includes `patchConfig`; `patchConfigTab` state is one of `content | audio | presence`; `renderPatchConfig()` renders all active tabs.

- [ ] **Step 1: Markup**

Replace `content-patcher-view` and `audio-view` sections with one `patch-config-view` section. Inside:
- heading `Configuração de patches`;
- tab strip `role="tablist"` with buttons `data-patch-tab="content|audio|presence"`;
- three panels `data-patch-panel` preserving existing Content and Audio markup and moving the Rich Presence card from Settings into the presence panel.
- Keep existing IDs for inputs/buttons/dialogs.

- [ ] **Step 2: Screen/navigation**

In `application-shell.js`: change `AppScreen` union to include `patchConfig`, remove `contentPatcher`/`audio`; guard `patchConfig` like `manager` (`canShowManager`).
In `app.js`: map `patchConfig` view in `renderShellPhase`; remove old view refs; remove old screen branches in `onEnterScreen`; add `onEnterScreen('patchConfig')` to load feature mods, content replacements, audio state and settings.
Handle stale `contentPatcher`/`audio` calls by normalizing to `patchConfig` in `navigateTo`.

- [ ] **Step 3: Tab rendering**

Add `renderPatchConfig()` which:
- hides tabs whose feature boolean is false;
- chooses last valid `patchConfigTab` or first active tab;
- toggles `aria-selected`, `hidden` on panels;
- calls `renderContentPatcher`, `renderAudioManager`, `renderSettingsPresence` for active tabs.
Update render guards from `shell.screen === 'contentPatcher'`/`'audio'` to `shell.screen === 'patchConfig'` plus active tab.

- [ ] **Step 4: Verify**

Run: `npm run test:ui`
Expected: pass; audits 0 missing.

- [ ] **Step 5: Commit**

```bash
git add Asher.Electron/src/renderer/index.html Asher.Electron/src/renderer/app.js Asher.Electron/src/renderer/application-shell.js Asher.Electron/src/renderer/localization.js
git commit -m "feat(ui): add unified patch configuration screen"
```

---

### Task 4: Move Rich Presence and split reset scope

**Files:**
- Modify: `Asher.Electron/src/renderer/app.js`
- Modify: `Asher.Electron/src/renderer/settings-controller.js`
- Test: `Asher.Electron/scripts/settings-controller-test.mjs` (new)

**Interfaces:**
- Consumes: Task 3 presence panel and `renderPatchConfig`.
- Produces: `PREFERENCE_DEFAULTS` no longer includes any `richPresence*` key; `renderSettingsPresence()` handles presence state/preview inside the unified screen.

- [ ] **Step 1: Failing test**

Create `settings-controller-test.mjs`: instantiate `SettingsController` with a stub client; preload draft via `loadFromHost` using `{ richPresenceEnabled: true, richPresencePreset: 'detailed', theme: 'Dark', language: 'pt-BR' }`; call `resetDraft()`; assert Rich Presence fields are unchanged while theme/language return to defaults.

- [ ] **Step 2: Run to verify fail**

Run: `node --test scripts/settings-controller-test.mjs`
Expected: FAIL because Rich Presence fields reset.

- [ ] **Step 3: Implement reset split + presence render**

Remove `richPresence*` from `PREFERENCE_DEFAULTS`. Extract presence-related render code from `renderSettings` into `renderSettingsPresence()`; call it from `renderPatchConfig` when the presence tab is active. Keep the existing `settings-presence-reset` handler unchanged; it remains the only reset for Rich Presence.

- [ ] **Step 4: Run tests**

Run: `node --test scripts/settings-controller-test.mjs && npm run test:ui`
Expected: PASS, audits pass.

- [ ] **Step 5: Commit**

```bash
git add Asher.Electron/src/renderer/app.js Asher.Electron/src/renderer/settings-controller.js Asher.Electron/scripts/settings-controller-test.mjs
git commit -m "feat(ui): move rich presence settings and scope reset defaults"
```

---

### Task 5: Audio single card with combo box

**Files:**
- Modify: `Asher.Electron/src/renderer/index.html`
- Modify: `Asher.Electron/src/renderer/app.js`
- Test: `Asher.Electron/scripts/audio-manager-test.mjs` (extend if controller state changes; otherwise document no controller change)

**Interfaces:**
- Consumes: `audioManager` (`state.cues`, `selectedCue`, `selectCue`, `inspectFile`, `importSelected`, `remove`, `setGain`) and Task 3 audio panel.
- Produces: `#audio-cue-select` combo box; `renderAudioManager()` rebuilds options and keeps selection valid.

- [ ] **Step 1: Markup**

In the audio panel, remove the cue list and separate editor card. Keep one card containing:
- compact status row with existing overview fields and warnings/errors;
- `<input id="audio-search">` filter;
- `<select id="audio-cue-select">` combo box;
- selected cue/file info, browse/import/remove buttons, gain slider.

- [ ] **Step 2: Render**

In `renderAudioManager()`: filter cues by search; rebuild select options with cue label, wave and configured status; keep `audioManager.selectedCue` selected, falling back to first filtered cue; render existing details/gain/action state.

- [ ] **Step 3: Events**

Replace cue-list click/change handlers with `audio-cue-select` change → `audioManager.selectCue(value)`; keep search input re-render; move gain reset handler to the new card; keep browse/import/remove handlers.

- [ ] **Step 4: Verify**

Run: `node --test scripts/audio-manager-test.mjs && npm run test:ui`
Expected: PASS; DOM audit 0 missing IDs.

- [ ] **Step 5: Commit**

```bash
git add Asher.Electron/src/renderer/index.html Asher.Electron/src/renderer/app.js
git commit -m "feat(ui): unify audio editing into one card with cue combo box"
```

---

### Task 6: Responsive cards and blue/amber palette

**Files:**
- Modify: `Asher.Electron/src/renderer/styles.css`
- Modify: `Asher.Electron/src/renderer/app.js` only if new classes/data attributes are required.

**Interfaces:**
- Consumes: Home/nav classes from Tasks 2–5.
- Produces: responsive `.main-area`, auto-fit `.action-grid`, equal-height cards, blue/amber tokens and feature accents.

- [ ] **Step 1: Layout**

Set `.main-area` to fill the window (`width: 100%`, no 900px cap; responsive padding), and `.action-grid` to `repeat(auto-fit, minmax(min(100%, 260px), 1fr))`. Give cards `height: 100%` and pin status with `margin-top: auto`. Keep the 640px single-column fallback. Apply auto-fit to other card/section grids where it improves distribution.

- [ ] **Step 2: Palette**

Add light/dark tokens for `--accent-warm`, `--accent-orange`, `--accent-soft`, `--warm-soft`, and feature accents. Apply:
- patch configuration card: blue-to-amber accent;
- Content tab/card: blue;
- Audio: amber/orange;
- Rich Presence: blue with amber accent;
- Settings: blue;
- Launch: orange.
Use tinted backgrounds/borders/icon colors, not color alone for status.

- [ ] **Step 3: Verify**

Run: `npm run test:ui`
Expected: audits pass; no CSS selector referenced by DOM audit missing.

- [ ] **Step 4: Manual visual check**

Run `npm start` (or the packaged app). Check Home, Configuração de patches tabs, Audio card and Settings at 100%, maximized and fullscreen; no horizontal scroll, cards reflow, focus visible in both themes.

- [ ] **Step 5: Commit**

```bash
git add Asher.Electron/src/renderer/styles.css
git commit -m "feat(ui): add responsive cards and blue amber palette"
```

---

### Task 7: Final validation and package

**Files:**
- No source files expected; update docs if behavior/limits changed.

- [ ] **Step 1: Full renderer tests**

Run: `npm run test:ui && npm run test:main && node scripts/preflight-smoke-test.mjs`
Expected: all pass.

- [ ] **Step 2: Host smoke**

Run: `npm run smoke`
Expected: all checks pass.

- [ ] **Step 3: Package**

Run: `npm run dist`
Expected: NSIS, zip, unpacked and `Distribution/` produced; payload smoke passes.

- [ ] **Step 4: Packaged UI verification**

Launch `Distribution/Asher.exe`; verify Home card visibility with modules enabled/disabled, unified tabs, Audio combo selection/edit, Rich Presence move, responsive cards at fullscreen.
Record any limitation in the final report.

- [ ] **Step 5: Commit docs if updated**

```bash
git add docs
git commit -m "docs: record unified patch configuration UI"
```
