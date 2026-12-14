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
