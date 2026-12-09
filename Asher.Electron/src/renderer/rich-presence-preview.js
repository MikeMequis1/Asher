/**
 * Pure Rich Presence preview helpers. The in-game composer is the source of truth;
 * this mirrors its visible rules for the settings preview.
 */

export const PRESENCE_LIMIT = 128;

export const PRESENCE_PRESETS = {
  minimal: { region: false, level: false, progress: false, gold: false, quests: false },
  standard: { region: true, level: true, progress: false, gold: false, quests: false },
  detailed: { region: true, level: true, progress: true, gold: true, quests: false },
  custom: null
};

export const PRESENCE_DEFAULT_SETTINGS = {
  richPresencePreset: 'standard',
  richPresenceShowRegion: true,
  richPresenceShowLevel: true,
  richPresenceShowProgress: false,
  richPresenceShowGold: false,
  richPresenceShowQuests: false,
  richPresenceShowTimer: true
};

export const PRESENCE_MODES = ['game', 'mainMenu', 'menu', 'inventory', 'dialogue', 'worldMap'];

export const PRESENCE_SAMPLE = {
  region: 'Abadis Forest',
  level: 24,
  completion: 62.5,
  gold: 2318,
  quests: 6,
  elapsed: '12:34'
};

const defaultTranslate = (key) => key;

export function presetFlags(preset) {
  return { ...(PRESENCE_PRESETS[preset] ?? PRESENCE_PRESETS.standard) };
}

export function resolvePresenceOptions(settings = {}) {
  const preset = PRESENCE_PRESETS[settings.richPresencePreset];
  const flags = preset ?? {
    region: settings.richPresenceShowRegion !== false,
    level: settings.richPresenceShowLevel !== false,
    progress: Boolean(settings.richPresenceShowProgress),
    gold: Boolean(settings.richPresenceShowGold),
    quests: Boolean(settings.richPresenceShowQuests)
  };

  return { ...flags, timer: settings.richPresenceShowTimer !== false };
}

function formatNumber(value, language, options) {
  try {
    return new Intl.NumberFormat(language, options).format(value);
  } catch {
    return String(value);
  }
}

/**
 * @param {{ mode?: string, options?: object, t?: (key: string, params?: Record<string, string>) => string, language?: string, sample?: object }} [input]
 */
export function composePresencePreview(input = {}) {
  const {
    mode = 'game',
    options = resolvePresenceOptions({}),
    t = defaultTranslate,
    language = 'en-US',
    sample = PRESENCE_SAMPLE
  } = input;

  const details = t(`presence.mode.${mode}`);
  const parts = [];

  if (options.region && sample.region) {
    parts.push(sample.region);
  }
  if (options.level && sample.level > 0) {
    parts.push(t('presence.level', { level: formatNumber(sample.level, language, { maximumFractionDigits: 0 }) }));
  }
  if (options.progress && sample.completion > 0) {
    parts.push(t('presence.progress', { value: formatNumber(sample.completion, language, { maximumFractionDigits: 1 }) }));
  }
  if (options.gold && sample.gold > 0) {
    parts.push(t('presence.gold', { value: formatNumber(sample.gold, language, { maximumFractionDigits: 0 }) }));
  }
  if (options.quests && sample.quests > 0) {
    parts.push(t('presence.quests', { count: formatNumber(sample.quests, language, { maximumFractionDigits: 0 }) }));
  }

  const rawState = parts.join(' • ');
  const overLimit = rawState.length > PRESENCE_LIMIT;

  return {
    details,
    state: overLimit ? rawState.slice(0, PRESENCE_LIMIT) : rawState,
    rawState,
    detailsLength: details.length,
    stateLength: rawState.length,
    limit: PRESENCE_LIMIT,
    overLimit,
    timer: options.timer ? sample.elapsed : null
  };
}
