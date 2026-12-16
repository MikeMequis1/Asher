# Fullscreen Shortcut

The Patch Configuration screen (Fullscreen tab) records the Fullscreen Switch chord through the
same policy used by the Host, so the value shown is the value written to `gameplay.json` and read
by the mod. Fullscreen Switch and Language Switcher are normal listed patches with their own Patch
Configuration tabs; enabling/disabling them happens in the Patch Manager list, not through an
extra checkbox in the shortcut settings.

## Editing

- Double-click the shortcut field to enter edit mode.
- The field shows "Press the key combination..." and captures the next non-modifier key.
- `Ctrl`, `Alt`, `Shift` and the Windows key are captured as modifiers.
- Confirm persists through `saveSettings`; Cancel (or `Escape`) restores the previous value.
- Modifier-only input is rejected and the previous shortcut stays active.

## Validation policy

`Asher.Core/Shortcuts/ShortcutPolicy.cs` is the single source of truth. It normalizes token order
to `Ctrl+Alt+Shift+Key` and rejects:

| Code | Meaning |
|---|---|
| `empty` | No key was pressed. |
| `modifier_only` | Only modifiers were pressed. |
| `multiple_keys` | More than one non-modifier key. |
| `unsupported_key` | Key not supported by the XNA/FNA keyboard enum. |
| `win_key` | Any combination containing the Windows key. |
| `reserved` | Windows/Asher-reserved chord. |
| `conflict` | Equal to another registered Asher shortcut. |

Reserved chords include `Alt+F4`, `Ctrl+Alt+Delete`, `Alt+Tab`, `Ctrl+Escape`, `Alt+Escape`,
`Ctrl+Shift+Escape`, `Alt+Space`, `Alt+PrintScreen`, `PrintScreen` and `Escape`. All `Win` chords
are rejected because the mod only parses `Ctrl`/`Alt`/`Shift` and Windows reserves them.

Valid examples: `Alt+Enter`, `Ctrl+Shift+F`, `F11`, `Ctrl+1`.

## Persistence and runtime

- `saveSettings` re-validates and stores the canonical form in `settings.json`.
- `GameplayConfigWriter` mirrors it to `<game>/Asher/Mods/config/gameplay.json` for every registered
  installation with Asher installed (and to the launched folder/staging copy on launch).
- `Asher.Patching.FullscreenSwitch` parses the same tokens and polls the keyboard once per
  `Game.Tick`; changing the setting is not visual-only.
- Windows may intercept `Alt+F4`, `Alt+Tab` or `Ctrl+Alt+Delete` before the renderer sees them.
  Those chords are rejected when captured, but the operating system can still act first.

Runtime validation is still pending. Use an isolated staging copy whose launcher name changes the
XNA save title (`DustAETStaging.exe` / `DustAETGOGStaging.exe`) and, for Steam, a separate Steam
account/profile so achievements and cloud state are not shared.

The JSONL method `validateFullscreenShortcut` exposes the policy to the UI; it returns
`{ valid, normalized, code, reason }` and does not persist anything.
