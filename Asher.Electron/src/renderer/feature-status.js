/**
 * Pure helpers that turn Host data into explicit feature availability.
 *
 * Configuration, installation and enablement are different dimensions: a saved preference never
 * proves the module is installed or that the runtime will execute it.
 */

export const MODULE_FILES = {
  richPresence: 'Asher.Patching.RichPresence.dll',
  contentPatcher: 'Asher.Patching.ContentPatcher.dll',
  musicReplacer: 'Asher.Patching.MusicReplacer.dll',
  switchLang: 'Asher.Patching.SwitchLang.dll',
  fullscreenSwitch: 'Asher.Patching.FullscreenSwitch.dll'
};

/**
 * @param {Array<{fileName?: string, isEnabled?: boolean}> | null | undefined} mods
 * @param {string} fileName
 * @returns {'enabled' | 'disabled' | 'missing' | 'unknown'}
 */
export function moduleState(mods, fileName) {
  if (!Array.isArray(mods)) return 'unknown';
  const match = mods.find(
    (mod) => String(mod?.fileName ?? '').toLowerCase() === fileName.toLowerCase()
  );
  if (!match) return 'missing';
  if (match.state === 'invalid' || match.state === 'unavailable') return match.state;
  return match.isEnabled ? 'enabled' : 'disabled';
}

/**
 * Feature tabs are only reachable when their module is installed and enabled.
 * @param {Array<{fileName?: string, isEnabled?: boolean}> | null | undefined} mods
 * @returns {{ content: boolean, musicReplacer: boolean, richPresence: boolean, switchLang: boolean, fullscreenSwitch: boolean, any: boolean }}
 */
export function activePatchFeatures(mods) {
  const content = moduleState(mods, MODULE_FILES.contentPatcher) === 'enabled';
  const musicReplacer = moduleState(mods, MODULE_FILES.musicReplacer) === 'enabled';
  const richPresence = moduleState(mods, MODULE_FILES.richPresence) === 'enabled';
  const switchLang = moduleState(mods, MODULE_FILES.switchLang) === 'enabled';
  const fullscreenSwitch = moduleState(mods, MODULE_FILES.fullscreenSwitch) === 'enabled';
  return {
    content,
    musicReplacer,
    richPresence,
    switchLang,
    fullscreenSwitch,
    any: content || musicReplacer || richPresence || switchLang || fullscreenSwitch
  };
}

/**
 * @param {{moduleInstalled?: boolean, nativePresent?: boolean, gameFolderPath?: string | null} | null | undefined} state
 * @returns {'available' | 'module_missing' | 'module_disabled' | 'module_invalid' | 'module_unavailable' | 'native_missing' | 'no_installation' | 'unknown'}
 */
export function musicReplacerAvailability(state, moduleModState = null) {
  if (!state) return 'unknown';
  if (!state.gameFolderPath) return 'no_installation';
  if (!state.moduleInstalled) {
    if (moduleModState === 'disabled') return 'module_disabled';
    if (moduleModState === 'invalid') return 'module_invalid';
    if (moduleModState === 'unavailable') return 'module_unavailable';
    return 'module_missing';
  }
  if (!state.nativePresent) return 'native_missing';
  return 'available';
}

/**
 * Importing audio needs the module and FAudio; gain and removal only touch music-replacer.json.
 * @param {{availability: string, hasFile: boolean, busy: boolean, hostReady: boolean}} input
 */
export function canImportMusic({ availability, hasFile, busy, hostReady }) {
  return hostReady && !busy && hasFile && availability === 'available';
}

/**
 * Preview must never look like published Discord activity when the feature is off or unavailable.
 * @param {{enabled: boolean, moduleState: string}} input
 * @returns {{demo: boolean, note: 'off' | 'module' | null}}
 */
export function presencePreviewVisual({ enabled, moduleState }) {
  if (!enabled) return { demo: true, note: 'off' };
  if (moduleState !== 'enabled' && moduleState !== 'unknown') return { demo: true, note: 'module' };
  return { demo: false, note: null };
}
