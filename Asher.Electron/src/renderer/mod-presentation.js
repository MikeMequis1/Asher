/**
 * Presentation-only metadata for the shipped Asher modules. The Host only exposes file names
 * (name/description are empty for patch DLLs), so the manager maps known modules to readable,
 * localized labels. Unknown modules keep whatever the Host returns.
 */

const MODULES = {
  'Asher.Patching.MusicReplacer': { name: 'mods.musicReplacer.name', description: 'mods.musicReplacer.desc' },
  'Asher.Patching.ContentPatcher': { name: 'mods.content.name', description: 'mods.content.desc' },
  'Asher.Patching.DebugEnabler': { name: 'mods.debug.name', description: 'mods.debug.desc' },
  'Asher.Patching.DisableAirSeek': { name: 'mods.airSeek.name', description: 'mods.airSeek.desc' },
  'Asher.Patching.DisableDropDespawn': {
    name: 'mods.dropDespawn.name',
    description: 'mods.dropDespawn.desc'
  },
  'Asher.Patching.FullscreenSwitch': {
    name: 'mods.fullscreen.name',
    description: 'mods.fullscreen.desc'
  },
  'Asher.Patching.GraphicsDeprofiler': {
    name: 'mods.graphics.name',
    description: 'mods.graphics.desc'
  },
  'Asher.Patching.IntroSkipper': { name: 'mods.intro.name', description: 'mods.intro.desc' },
  'Asher.Patching.MuteVoiceActing': {
    name: 'mods.muteVoice.name',
    description: 'mods.muteVoice.desc'
  },
  'Asher.Patching.OverheatDisabler': {
    name: 'mods.overheat.name',
    description: 'mods.overheat.desc'
  },
  'Asher.Patching.PrevStateFix': { name: 'mods.prevState.name', description: 'mods.prevState.desc' },
  'Asher.Patching.RichPresence': {
    name: 'mods.richPresence.name',
    description: 'mods.richPresence.desc'
  },
  'Asher.Patching.SessionState': {
    name: 'mods.sessionState.name',
    description: 'mods.sessionState.desc'
  },
  'Asher.Patching.SwitchLang': { name: 'mods.switchLang.name', description: 'mods.switchLang.desc' }
};

const FALLBACK_NAME = 'mods.unknown.name';
const FALLBACK_DESC = 'mods.unknown.desc';

const ORIGINAL_NAMES = Object.freeze({
  'asher.patching.musicreplacer': 'Music Replacer',
  'asher.patching.contentpatcher': 'Content Patcher',
  'asher.patching.debugenabler': 'Debug Menu',
  'asher.patching.disableairseek': 'Disable Air Seek',
  'asher.patching.disabledropdespawn': 'Disable Drop Despawn',
  'asher.patching.fullscreenswitch': 'Fullscreen Shortcut',
  'asher.patching.graphicsdeprofiler': 'Graphics Deprofiler',
  'asher.patching.introskipper': 'Intro Skipper',
  'asher.patching.mutevoiceacting': 'Mute Voice Acting',
  'asher.patching.overheatdisabler': 'Overheat Disabler',
  'asher.patching.prevstatefix': 'State Fix',
  'asher.patching.richpresence': 'Discord Rich Presence',
  'asher.patching.sessionstate': 'Session State',
  'asher.patching.switchlang': 'Language Switcher'
});

/**
 * Modules that own a screen in the manager (resource/feature modules) instead of changing
 * gameplay rules.
 */
const FEATURE_MODULES = new Set([
  'asher.patching.musicreplacer',
  'asher.patching.contentpatcher',
  'asher.patching.richpresence',
  'asher.patching.sessionstate',
  'asher.patching.switchlang',
  'asher.patching.fullscreenswitch'
]);

const NORMALIZED = new Map(
  Object.entries(MODULES).map(([key, value]) => [key.toLowerCase(), value])
);

/**
 * @param {{fileName?: string, name?: string, description?: string}} mod
 * @param {(key: string) => string} t
 * @returns {{name: string, description: string}}
 */
export function resolveModPresentation(mod, t) {
  const base = String(mod?.fileName ?? '').replace(/\.dll$/i, '');
  const key = base.toLowerCase();
  const entry = NORMALIZED.get(key);
  if (!entry) {
    return {
      name: mod?.name || t(FALLBACK_NAME),
      description: mod?.description || mod?.fileName || t(FALLBACK_DESC),
      originalName: null
    };
  }
  return {
    name: t(entry.name),
    description: t(entry.description),
    originalName: ORIGINAL_NAMES[key] ?? null
  };
}

/**
 * Localized name plus the original (English) patch name in parentheses when they differ.
 * @param {{ fileName?: string, name?: string, description?: string }} mod
 * @param {(key: string) => string} t
 */
export function formatModDisplayName(mod, t) {
  const presentation = resolveModPresentation(mod, t);
  const original = presentation.originalName;
  if (!original || original === presentation.name) {
    return presentation.name;
  }
  return `${presentation.name} (${original})`;
}

/** @returns {string[]} file base names known to the presentation table */
export function knownModules() {
  return Object.keys(MODULES);
}

/**
 * @param {{fileName?: string}} mod
 * @returns {string} localization key for the module category chip
 */
export function resolveModCategory(mod) {
  const base = String(mod?.fileName ?? '')
    .replace(/\.dll$/i, '')
    .toLowerCase();
  return FEATURE_MODULES.has(base) ? 'mods.category.feature' : 'mods.category.patch';
}

/**
 * Configurable modules first, preserving the Host order inside each group so the top of the
 * Patch Manager list is predictable.
 * @template {{fileName?: string}} T
 * @param {T[]} mods
 * @returns {T[]}
 */
export function sortModsForDisplay(mods) {
  const list = Array.isArray(mods) ? mods : [];
  const configurable = [];
  const patches = [];
  for (const mod of list) {
    if (resolveModCategory(mod) === 'mods.category.feature') configurable.push(mod);
    else patches.push(mod);
  }
  return [...configurable, ...patches];
}
