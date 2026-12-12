/**
 * Headless controller test for the Audio Manager renderer controller.
 * Run: node --test scripts/audio-manager-test.mjs
 */
import test from 'node:test';
import assert from 'node:assert/strict';
import { AudioManagerController } from '../src/renderer/audio-manager.js';

function createClient() {
  const state = {
    gameFolderPath: 'C:/game',
    moduleInstalled: true,
    nativePresent: true,
    configValid: true,
    configurationState: 'valid',
    cues: [{ cue: 'forest', wave: 0, configured: false, valid: false }]
  };
  return {
    calls: [],
    async invoke(method, params) {
      this.calls.push({ method, params });
      if (method === 'getAudioManagerState') return { result: state };
      if (method === 'inspectAudioFile') {
        return { result: { success: true, fileName: 'track.wav', durationSeconds: 1, sampleRate: 44100, channels: 2 } };
      }
      if (method === 'importAudioReplacement') {
        return { result: { success: true, state: { ...state, cues: [{ ...state.cues[0], configured: true, valid: true }] } } };
      }
      if (method === 'removeAudioReplacement') {
        return { result: { success: true, state } };
      }
      if (method === 'setAudioReplacementGain') {
        return {
          result: {
            success: true,
            state: { ...state, cues: [{ ...state.cues[0], configured: true, valid: true, gainDb: params.gainDb }] }
          }
        };
      }
      throw new Error('unexpected method ' + method);
    }
  };
}

test('AudioManagerController loads, inspects, imports and removes', async () => {
  const client = createClient();
  const controller = new AudioManagerController(client);
  await controller.load();
  assert.equal(controller.loadState, 'loaded');
  assert.equal(controller.selectedCue, 'forest');
  assert.equal(controller.state.cues[0].configured, false);

  await controller.inspectFile('C:/tmp/track.wav');
  assert.equal(controller.fileInfo.success, true);
  assert.equal(controller.actionError, null);
  assert.equal(await controller.importSelected(), true);
  assert.equal(controller.state.cues[0].configured, true);

  assert.equal(await controller.setGain('forest', -6), true);
  assert.equal(controller.state.cues[0].gainDb, -6);
  assert.equal(controller.busyCue, null);

  assert.equal(await controller.remove('forest'), true);
  const methods = client.calls.map((call) => call.method);
  assert.deepEqual(methods, [
    'getAudioManagerState',
    'inspectAudioFile',
    'importAudioReplacement',
    'setAudioReplacementGain',
    'removeAudioReplacement'
  ]);
});
