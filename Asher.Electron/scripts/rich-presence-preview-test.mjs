import assert from 'node:assert/strict';
import test from 'node:test';
import {
  PRESENCE_DEFAULT_SETTINGS,
  PRESENCE_LIMIT,
  PRESENCE_MODES,
  PRESENCE_PRESETS,
  composePresencePreview,
  presetFlags,
  resolvePresenceOptions
} from '../src/renderer/rich-presence-preview.js';

const translations = {
  'presence.mode.game': 'Exploring Dust',
  'presence.mode.mainMenu': 'In the main menu',
  'presence.mode.menu': 'In a menu',
  'presence.mode.inventory': 'Managing inventory',
  'presence.mode.dialogue': 'In conversation',
  'presence.mode.worldMap': 'Viewing the world map',
  'presence.level': 'Level {level}',
  'presence.progress': '{value}%',
  'presence.gold': '{value} gold',
  'presence.quests': '{count} quests'
};

const ptTranslations = {
  ...translations,
  'presence.mode.game': 'Explorando Dust',
  'presence.level': 'Nível {level}',
  'presence.gold': '{value} ouro',
  'presence.quests': '{count} missões'
};

function translate(table) {
  return (key, params = {}) => {
    let text = table[key] ?? key;
    for (const [name, value] of Object.entries(params)) {
      text = text.replaceAll(`{${name}}`, value);
    }
    return text;
  };
}

test('preset flags cover the four presets', () => {
  assert.deepEqual(presetFlags('minimal'), PRESENCE_PRESETS.minimal);
  assert.deepEqual(presetFlags('standard'), PRESENCE_PRESETS.standard);
  assert.deepEqual(presetFlags('detailed'), PRESENCE_PRESETS.detailed);
  assert.deepEqual(presetFlags('unknown'), PRESENCE_PRESETS.standard);
});

test('options resolve the preset and the timer toggle', () => {
  assert.deepEqual(resolvePresenceOptions({ richPresencePreset: 'standard' }), {
    region: true,
    level: true,
    progress: false,
    gold: false,
    quests: false,
    timer: true
  });

  assert.deepEqual(resolvePresenceOptions({ richPresencePreset: 'detailed', richPresenceShowTimer: false }), {
    region: true,
    level: true,
    progress: true,
    gold: true,
    quests: false,
    timer: false
  });
});

test('custom options use the individual flags', () => {
  assert.deepEqual(
    resolvePresenceOptions({
      richPresencePreset: 'custom',
      richPresenceShowRegion: false,
      richPresenceShowLevel: true,
      richPresenceShowProgress: false,
      richPresenceShowGold: true,
      richPresenceShowQuests: true,
      richPresenceShowTimer: true
    }),
    { region: false, level: true, progress: false, gold: true, quests: true, timer: true }
  );
});

test('standard preview shows region, level and timer', () => {
  const preview = composePresencePreview({
    mode: 'game',
    options: resolvePresenceOptions({ richPresencePreset: 'standard' }),
    t: translate(translations),
    language: 'en-US'
  });

  assert.equal(preview.details, 'Exploring Dust');
  assert.equal(preview.state, 'Abadis Forest • Level 24');
  assert.equal(preview.timer, '12:34');
  assert.equal(preview.overLimit, false);
});

test('detailed preview localizes progress and gold', () => {
  const preview = composePresencePreview({
    mode: 'game',
    options: resolvePresenceOptions({ richPresencePreset: 'detailed' }),
    t: translate(ptTranslations),
    language: 'pt-BR'
  });

  assert.equal(preview.details, 'Explorando Dust');
  assert.equal(preview.state, 'Abadis Forest • Nível 24 • 62,5% • 2.318 ouro');
});

test('minimal preview hides the second line and timer can be disabled', () => {
  const preview = composePresencePreview({
    mode: 'game',
    options: { ...resolvePresenceOptions({ richPresencePreset: 'minimal' }), timer: false },
    t: translate(translations),
    language: 'en-US'
  });

  assert.equal(preview.state, '');
  assert.equal(preview.timer, null);
});

test('custom preview follows each flag', () => {
  const preview = composePresencePreview({
    mode: 'game',
    options: resolvePresenceOptions({
      richPresencePreset: 'custom',
      richPresenceShowRegion: false,
      richPresenceShowLevel: true,
      richPresenceShowProgress: false,
      richPresenceShowGold: true,
      richPresenceShowQuests: true
    }),
    t: translate(translations),
    language: 'en-US'
  });

  assert.equal(preview.state, 'Level 24 • 2,318 gold • 6 quests');
});

test('missing and zero values are omitted', () => {
  const preview = composePresencePreview({
    mode: 'mainMenu',
    options: resolvePresenceOptions({ richPresencePreset: 'detailed' }),
    t: translate(translations),
    language: 'en-US',
    sample: { region: '', level: 0, completion: 0, gold: 0, quests: 0, elapsed: '00:00' }
  });

  assert.equal(preview.state, '');
});

test('second line is truncated at the Discord limit', () => {
  const preview = composePresencePreview({
    mode: 'game',
    options: resolvePresenceOptions({ richPresencePreset: 'standard' }),
    t: translate(translations),
    language: 'en-US',
    sample: { region: 'R'.repeat(200), level: 24, completion: 0, gold: 0, quests: 0, elapsed: '12:34' }
  });

  assert.equal(preview.overLimit, true);
  assert.equal(preview.state.length, PRESENCE_LIMIT);
  assert.equal(preview.limit, PRESENCE_LIMIT);
});

test('modes and defaults match the settings card', () => {
  assert.deepEqual(PRESENCE_MODES, ['game', 'mainMenu', 'menu', 'inventory', 'dialogue', 'worldMap']);
  assert.equal(PRESENCE_DEFAULT_SETTINGS.richPresencePreset, 'standard');
  assert.equal(PRESENCE_DEFAULT_SETTINGS.richPresenceShowRegion, true);
  assert.equal(PRESENCE_DEFAULT_SETTINGS.richPresenceShowLevel, true);
  assert.equal(PRESENCE_DEFAULT_SETTINGS.richPresenceShowProgress, false);
  assert.equal(PRESENCE_DEFAULT_SETTINGS.richPresenceShowGold, false);
  assert.equal(PRESENCE_DEFAULT_SETTINGS.richPresenceShowQuests, false);
  assert.equal(PRESENCE_DEFAULT_SETTINGS.richPresenceShowTimer, true);
});
