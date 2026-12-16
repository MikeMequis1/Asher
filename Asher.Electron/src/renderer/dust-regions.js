/**
 * Display labels for audio cues. Cue ids stay untouched; only the visible text changes.
 *
 * Map cues use the game's own region display names (Dust.Strings.Strings_Regions) for the maps
 * they play in (Map.SetMusic / Map.CheckRegionName). Cues that are not map themes (boss battles,
 * story scenes, final boss, escape, secret) use the theme names declared in Dust.Audio.Music.
 */

const AUDIO_CUE_LABELS = Object.freeze({
  forest: 'Abadis Forest',
  glade: 'The Glade',
  cave: 'Cirromon Caverns',
  snow: 'Blackmoor Mountains',
  lava: 'Everdawn Basin',
  grave: 'The Sorrowing Meadow',
  villageforest: 'Aurora Village',
  villagecave: 'Mudpot',
  villagelava: 'Moonblood Camp',
  challenge: 'Cirelian Trial',
  mansionchase: 'Bardel Mansion',
  worldmap: 'World Map',
  boss1: 'Boss Battle',
  boss2: 'Boss Battle',
  boss3: 'Boss Battle',
  beauty: 'Main Menu',
  souls: 'Zeplich Village',
  gaius: 'General Gaius',
  deathcrawl: 'Volcano Escape',
  hyperdub: 'HyperDuck'
});

function mapPresence(area) {
  return Object.freeze({ key: 'musicReplacer.presence.map', params: Object.freeze({ area }) });
}

function mapStoryPresence(area) {
  return Object.freeze({ key: 'musicReplacer.presence.mapStory', params: Object.freeze({ area }) });
}

const AUDIO_CUE_PRESENCE = Object.freeze({
  forest: mapPresence('Abadis Forest'),
  glade: mapPresence('The Glade'),
  cave: mapPresence('Cirromon Caverns'),
  snow: mapPresence('Blackmoor Mountains'),
  lava: mapPresence('Everdawn Basin'),
  grave: mapPresence('The Sorrowing Meadow'),
  villageforest: mapPresence('Aurora Village'),
  villagecave: mapPresence('Mudpot'),
  villagelava: mapPresence('Moonblood Camp'),
  challenge: mapPresence('Cirelian Trial'),
  mansionchase: mapPresence('Bardel Mansion'),
  worldmap: mapPresence('World Map'),
  boss1: Object.freeze({ key: 'musicReplacer.presence.boss1' }),
  boss2: Object.freeze({ key: 'musicReplacer.presence.boss2' }),
  boss3: Object.freeze({ key: 'musicReplacer.presence.boss3' }),
  beauty: Object.freeze({ key: 'musicReplacer.presence.menu' }),
  souls: mapStoryPresence('Zeplich Village'),
  gaius: Object.freeze({ key: 'musicReplacer.presence.finalBoss', params: Object.freeze({ name: 'General Gaius' }) }),
  deathcrawl: Object.freeze({ key: 'musicReplacer.presence.escape' }),
  hyperdub: Object.freeze({ key: 'musicReplacer.presence.secret' })
});

/**
 * @param {string} cue
 * @returns {{ key: string, params?: Record<string, string> } | null} presence descriptor
 */
export function audioCuePresence(cue) {
  if (typeof cue !== 'string') return null;
  return AUDIO_CUE_PRESENCE[cue] ?? null;
}

/**
 * @param {string} cue
 * @returns {string | null} display label, or null when the cue has no map name
 */
export function audioCueLabel(cue) {
  if (typeof cue !== 'string') return null;
  return AUDIO_CUE_LABELS[cue] ?? null;
}
