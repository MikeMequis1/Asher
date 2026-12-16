/**
 * Headless controller test for the MusicReplacer renderer controller.
 * Run: node --test scripts/music-replacer-test.mjs
 */
import test from 'node:test';
import assert from 'node:assert/strict';
import { ContentPatcherController } from '../src/renderer/content-patcher.js';
import { MusicReplacerController } from '../src/renderer/music-replacer.js';

function createClient() {
  const state = {
    gameFolderPath: 'X:/game',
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
      if (method === 'getMusicReplacerState') return { result: state };
      if (method === 'inspectMusicFile') {
        return { result: { success: true, fileName: 'track.wav', durationSeconds: 1, sampleRate: 44100, channels: 2 } };
      }
      if (method === 'importMusicReplacement') {
        return { result: { success: true, state: { ...state, cues: [{ ...state.cues[0], configured: true, valid: true }] } } };
      }
      if (method === 'removeMusicReplacement') {
        return { result: { success: true, state } };
      }
      if (method === 'setMusicReplacementGain') {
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

test('MusicReplacerController loads, inspects, imports and removes', async () => {
  const client = createClient();
  const controller = new MusicReplacerController(client);
  await controller.load();
  assert.equal(controller.loadState, 'loaded');
  assert.equal(controller.selectedCue, 'forest');
  assert.equal(controller.state.cues[0].configured, false);

  await controller.inspectFile('X:/tmp/track.wav');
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
    'getMusicReplacerState',
    'inspectMusicFile',
    'importMusicReplacement',
    'setMusicReplacementGain',
    'removeMusicReplacement'
  ]);

  controller.reset();
  assert.equal(controller.loadState, 'loading');
  assert.equal(controller.state, null);
  assert.equal(controller.selectedCue, null);
  assert.equal(controller.selectedFile, null);
  assert.equal(controller.fileInfo, null);
  assert.equal(controller.busyCue, null);
  assert.equal(controller.actionError, null);
});

test('ContentPatcherController reset drops cached replacements', async () => {
  const client = {
    async invoke(method) {
      if (method === 'getContentPatcherState') return { result: { v1ManifestPresent: true } };
      if (method === 'getContentReplacements') {
        return { result: [{ target: 'gfx/bg', fromFile: 'assets/bg.png', isEnabled: true }] };
      }
      throw new Error('unexpected method ' + method);
    }
  };
  const controller = new ContentPatcherController(client);
  await controller.loadReplacements();
  assert.equal(controller.loadState, 'loaded');
  assert.equal(controller.replacements.length, 1);

  controller.reset();
  assert.equal(controller.loadState, 'loading');
  assert.deepEqual(controller.replacements, []);
  assert.equal(controller.activeCount, 0);
  assert.equal(controller.totalCount, 0);
  assert.equal(controller.serverState, null);
  assert.equal(controller.v2Blocked, false);
});
