/**
 * Pure helpers that turn Host data into explicit feature availability.
 *
 * Configuration, installation and enablement are different dimensions: a saved preference never
 * proves the module is installed or that the runtime will execute it.
 */

export const MODULE_FILES = {
  richPresence: 'Asher.Patching.RichPresence.dll',
  contentPatcher: 'Asher.Patching.ContentPatcher.dll',
  audio: 'Asher.Patching.Audio.dll'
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
  return match.isEnabled ? 'enabled' : 'disabled';
}

/**
 * @param {{moduleInstalled?: boolean, nativePresent?: boolean, gameFolderPath?: string | null} | null | undefined} state
 * @returns {'available' | 'module_missing' | 'native_missing' | 'no_installation' | 'unknown'}
 */
export function audioAvailability(state, moduleModState = null) {
  if (!state) return 'unknown';
  if (!state.gameFolderPath) return 'no_installation';
  if (!state.moduleInstalled) {
    return moduleModState === 'disabled' ? 'module_disabled' : 'module_missing';
  }
  if (!state.nativePresent) return 'native_missing';
  return 'available';
}

/**
 * Importing a WAV needs the module and FAudio; gain and removal only touch audio.json.
 * @param {{availability: string, hasFile: boolean, busy: boolean, hostReady: boolean}} input
 */
export function canImportAudio({ availability, hasFile, busy, hostReady }) {
  return hostReady && !busy && hasFile && availability === 'available';
}

/**
 * Preview must never look like published Discord activity when the feature is off or unavailable.
 * @param {{enabled: boolean, moduleState: string}} input
 * @returns {{demo: boolean, note: 'off' | 'module' | null}}
 */
export function presencePreviewVisual({ enabled, moduleState }) {
  if (!enabled) return { demo: true, note: 'off' };
  if (moduleState === 'missing' || moduleState === 'disabled') return { demo: true, note: 'module' };
  return { demo: false, note: null };
}
