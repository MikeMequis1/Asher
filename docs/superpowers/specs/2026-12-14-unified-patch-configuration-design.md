# Unified Patch Configuration Design

## Intent

Consolidate Content Patcher, Audio Patcher and Rich Presence into one manager screen, reduce feature clutter
until the corresponding modules are installed and enabled, and make the Home cards and color system work
well in large/fullscreen windows.

## Why

The current Home exposes Content Patcher and Audio Manager even when their modules are missing or disabled.
Those features have separate screens, while Rich Presence is buried inside Settings. The fixed 900px content
width and always-two-column card grid leave unused space in large/fullscreen windows. The current palette is
almost entirely blue/gray.

## Goals

- One screen named **Configuração de patches** with three sections/tabs: Content, Audio, Rich Presence.
- One Home card named **Configuração de patches**, replacing the Content and Audio cards.
- Hide the unified card and sidebar item until at least one of the three modules is installed and enabled in
  the active installation.
- Move Rich Presence editing out of Settings into the unified screen.
- Audio editing becomes one card: cue selector (`<select>` combo box), file picker, gain, import/remove.
- Cards fill and reflow in large/fullscreen windows; no fixed two-column ceiling.
- Palette based on blue plus yellow/orange, with distinguishable per-feature accents.

## Non-goals

- No Host, JSONL, service or installation-layout changes.
- No changes to Content Patcher replacement semantics or the edit dialog.
- No changes to the Audio Patcher file format/validation.
- No new settings fields.
- No removal of the Patch Manager module install/enable controls.

## Approaches considered

1. **Two cards, one screen (A)** — keep Content/Audio Home cards, both open the same unified screen on the
   matching tab. Preserves shortcuts but duplicates entry points and leaves the card set tied to old labels.
2. **One unified card (B, chosen)** — replace Content/Audio cards with one “Configuração de patches” card and
   one sidebar item. A single feature-gated entry point; sections inside are feature-gated.
3. **Keep separate screens (not chosen)** — least code, but contradicts the requested consolidation and keeps
   Rich Presence in Settings.

## Decisions

- **Visibility source:** existing `featureMods` and `moduleState()` from `getMods`; no new backend state.
  The unified card/nav item is visible when any of `Asher.Patching.ContentPatcher`, `Asher.Patching.Audio`
  or `Asher.Patching.RichPresence` is `enabled`. Missing/disabled features are hidden inside the unified
  screen; if none are enabled the screen is not reachable from navigation.
- **Screen model:** replace `contentPatcher` and `audio` screens with `patchConfig`. The Home card opens it.
  Existing direct navigation to old screen ids falls back to Home/Patch Manager as appropriate.
- **Tabs/sections:** a small tab strip inside the screen (`Conteúdo`, `Áudio`, `Rich Presence`), showing only
  active features. Content keeps its current add form/list/edit dialog. Audio replaces the cue list plus
  separate editor card with one card containing a combo box and editing controls. Rich Presence moves the
  existing Settings card markup/handlers into its tab.
- **Settings reset scope:** moving Rich Presence out of Settings also moves its reset semantics. Settings →
  “Reset to Defaults” resets only Settings-owned fields (language, theme, game language, fullscreen shortcut);
  it must not silently reset Rich Presence fields. The existing Rich Presence “Restore defaults” action stays
  inside the Rich Presence tab and owns those fields.
- **Audio status:** the separate audio overview card is folded into the single audio card. A compact status
  row shows installation/module/config state and configured/valid/problem counts; paths, config errors and
  module/native warnings stay inside the same card (paths can live in a small details block). No separate
  editor card remains.
- **Responsive layout:** `.main-area` no longer caps at 900px; it fills the window with responsive horizontal
  padding. Home cards use `repeat(auto-fit, minmax(min(100%, 260px), 1fr))`, equal-height cards, status pinned
  near the bottom. Other card grids use the same auto-fit pattern where useful.
- **Palette:** base remains blue; add warm amber/orange tokens for accents, focus/hover highlights and feature
  identity. Content = blue, Audio = amber/orange, Rich Presence = blue-to-amber gradient accents, Settings =
  blue, Launch = orange. Dark theme mirrors the same accents with darker surfaces.
- **Existing IDs/handlers:** keep existing element IDs and controller methods where possible to minimize risk;
  move markup and update `screen` mapping/render guards.

## Constraints

- Electron renderer only (`index.html`, `application-shell.js`, `app.js`, `styles.css`, localization).
- Renderer business rules stay presentation-only; state comes from Host.
- Existing i18n audit and DOM audit must pass; new keys need en/pt-BR/es-ES.
- Preserve keyboard focus, accessibility labels, and reduced-motion behavior.

## Left to the builder

- Exact tab markup/ARIA pattern and the visual treatment of the unified card.
- Whether the Audio combo box shows configured-state suffixes and whether a filter is added; native select
  type-ahead is acceptable.
- Exact blue/amber token values and hover/focus contrast adjustments.
- Whether opening the unified screen defaults to the first enabled tab or remembers the last tab.
