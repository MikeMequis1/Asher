/**
 * Display labels for audio cues. Cue ids stay untouched (the game requests them by name); only the
 * visible text in the manager changes.
 */

const AUDIO_CUE_LABELS = Object.freeze({
  forest: 'Abadis Forest',
  glade: 'The Glade',
  worldmap: 'World Map'
});

/**
 * @param {string} cue
 * @returns {string | null} display label, or null when the cue keeps its raw identifier
 */
export function audioCueLabel(cue) {
  if (typeof cue !== 'string') return null;
  return AUDIO_CUE_LABELS[cue] ?? null;
}
