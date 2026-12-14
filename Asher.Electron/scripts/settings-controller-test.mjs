import test from 'node:test';
import assert from 'node:assert/strict';
import { SettingsController } from '../src/renderer/settings-controller.js';

function clientWith(settings) {
  return {
    async invoke(method) {
      if (method === 'getSettings') return { result: settings };
      if (method === 'saveSettings') return { result: { saved: true } };
      return { result: null };
    }
  };
}

test('reset to defaults leaves Rich Presence preferences untouched', async () => {
  const controller = new SettingsController(
    clientWith({
      theme: 'Dark',
      language: 'pt-BR',
      richPresenceEnabled: false,
      richPresencePreset: 'detailed',
      richPresenceShowGold: true
    })
  );

  await controller.loadFromHost();
  controller.resetDraft();

  assert.equal(controller.draft.theme, 'Light');
  assert.equal(controller.draft.language, 'en-US');
  assert.equal(controller.draft.richPresenceEnabled, false);
  assert.equal(controller.draft.richPresencePreset, 'detailed');
  assert.equal(controller.draft.richPresenceShowGold, true);
});

test('reset to defaults leaves Fullscreen Switch and Language preferences untouched', async () => {
  const controller = new SettingsController(
    clientWith({
      fullscreenShortcut: 'F11',
      fullscreenShortcutEnabled: false,
      gameLanguage: 'ja',
      gameLanguageEnabled: false
    })
  );

  await controller.loadFromHost();
  controller.resetDraft();

  assert.equal(controller.draft.fullscreenShortcut, 'F11');
  assert.equal(controller.draft.fullscreenShortcutEnabled, false);
  assert.equal(controller.draft.gameLanguage, 'ja');
  assert.equal(controller.draft.gameLanguageEnabled, false);
});

test('save always enables patch preferences and trims the staging root', async () => {
  let saved = null;
  const controller = new SettingsController({
    async invoke(method, params) {
      if (method === 'getSettings') return { result: { richPresenceEnabled: true } };
      if (method === 'saveSettings') {
        saved = params;
        return { result: { saved: true } };
      }
      return { result: null };
    }
  });

  await controller.loadFromHost();
  controller.updateDraft({
    gameLanguageEnabled: false,
    richPresenceEnabled: false,
    fullscreenShortcutEnabled: false,
    stagingRootPath: '  D:\\Staging  '
  });
  assert.equal(await controller.save(), true);
  assert.equal(saved.gameLanguageEnabled, true);
  assert.equal(saved.richPresenceEnabled, true);
  assert.equal(saved.fullscreenShortcutEnabled, true);
  assert.equal(saved.stagingRootPath, 'D:\\Staging');
});
