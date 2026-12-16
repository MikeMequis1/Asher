/**
 * Availability-state tests: configuration never implies module presence or runtime execution.
 * Run: node --test scripts/feature-status-test.mjs
 */
import test from 'node:test';
import assert from 'node:assert/strict';
import {
  MODULE_FILES,
  activePatchFeatures,
  musicReplacerAvailability,
  canImportMusic,
  moduleState,
  presencePreviewVisual
} from '../src/renderer/feature-status.js';

const mods = (entries) => entries.map(([fileName, isEnabled]) => ({ fileName, isEnabled }));

test('moduleState distinguishes missing, disabled and enabled', () => {
  assert.equal(moduleState(mods([[MODULE_FILES.contentPatcher, true]]), MODULE_FILES.contentPatcher), 'enabled');
  assert.equal(moduleState(mods([[MODULE_FILES.contentPatcher, false]]), MODULE_FILES.contentPatcher), 'disabled');
  assert.equal(moduleState(mods([]), MODULE_FILES.contentPatcher), 'missing');
  assert.equal(moduleState(null, MODULE_FILES.contentPatcher), 'unknown');
  assert.equal(moduleState(undefined, MODULE_FILES.contentPatcher), 'unknown');
});

test('moduleState reports invalid and unavailable modules distinctly', () => {
  const list = [
    { fileName: MODULE_FILES.contentPatcher, isEnabled: false, state: 'invalid' },
    { fileName: MODULE_FILES.musicReplacer, isEnabled: false, state: 'unavailable' }
  ];
  assert.equal(moduleState(list, MODULE_FILES.contentPatcher), 'invalid');
  assert.equal(moduleState(list, MODULE_FILES.musicReplacer), 'unavailable');
  assert.equal(activePatchFeatures(list).any, false);
});

test('moduleState matches case-insensitively and ignores other mods', () => {
  const list = mods([['asher.patching.musicreplacER.dll', true], ['other.dll', false]]);
  assert.equal(moduleState(list, MODULE_FILES.musicReplacer), 'enabled');
});

test('activePatchFeatures requires enabled modules', () => {
  const list = mods([
    [MODULE_FILES.contentPatcher, true],
    [MODULE_FILES.musicReplacer, false],
    [MODULE_FILES.richPresence, true],
    [MODULE_FILES.switchLang, true],
    [MODULE_FILES.fullscreenSwitch, true]
  ]);
  assert.deepEqual(activePatchFeatures(list), {
    content: true,
    musicReplacer: false,
    richPresence: true,
    switchLang: true,
    fullscreenSwitch: true,
    any: true
  });
  assert.deepEqual(activePatchFeatures(null), {
    content: false,
    musicReplacer: false,
    richPresence: false,
    switchLang: false,
    fullscreenSwitch: false,
    any: false
  });
});

test('musicReplacerAvailability reports module, native and installation states separately', () => {
  assert.equal(musicReplacerAvailability(null), 'unknown');
  assert.equal(musicReplacerAvailability({ gameFolderPath: null }), 'no_installation');
  assert.equal(
    musicReplacerAvailability({ gameFolderPath: 'X:/game', moduleInstalled: false, nativePresent: false }),
    'module_missing'
  );
  assert.equal(
    musicReplacerAvailability({ gameFolderPath: 'X:/game', moduleInstalled: true, nativePresent: false }),
    'native_missing'
  );
  assert.equal(
    musicReplacerAvailability({ gameFolderPath: 'X:/game', moduleInstalled: true, nativePresent: true }),
    'available'
  );
  assert.equal(
    musicReplacerAvailability(
      { gameFolderPath: 'X:/game', moduleInstalled: false, nativePresent: false },
      'disabled'
    ),
    'module_disabled'
  );
  assert.equal(
    musicReplacerAvailability(
      { gameFolderPath: 'X:/game', moduleInstalled: false, nativePresent: false },
      'missing'
    ),
    'module_missing'
  );
  assert.equal(
    musicReplacerAvailability(
      { gameFolderPath: 'X:/game', moduleInstalled: false, nativePresent: false },
      'invalid'
    ),
    'module_invalid'
  );
  assert.equal(
    musicReplacerAvailability(
      { gameFolderPath: 'X:/game', moduleInstalled: false, nativePresent: false },
      'unavailable'
    ),
    'module_unavailable'
  );
});

test('canImportMusic requires module availability in addition to file and host state', () => {
  const base = { hasFile: true, busy: false, hostReady: true };
  assert.equal(canImportMusic({ ...base, availability: 'available' }), true);
  assert.equal(canImportMusic({ ...base, availability: 'module_missing' }), false);
  assert.equal(canImportMusic({ ...base, availability: 'native_missing' }), false);
  assert.equal(canImportMusic({ ...base, availability: 'no_installation' }), false);
  assert.equal(canImportMusic({ ...base, availability: 'unknown' }), false);
  assert.equal(canImportMusic({ ...base, availability: 'available', hasFile: false }), false);
  assert.equal(canImportMusic({ ...base, availability: 'available', busy: true }), false);
  assert.equal(canImportMusic({ ...base, availability: 'available', hostReady: false }), false);
});

test('presence preview is marked as demo when off or when the module cannot run', () => {
  assert.deepEqual(presencePreviewVisual({ enabled: false, moduleState: 'enabled' }), {
    demo: true,
    note: 'off'
  });
  assert.deepEqual(presencePreviewVisual({ enabled: true, moduleState: 'missing' }), {
    demo: true,
    note: 'module'
  });
  assert.deepEqual(presencePreviewVisual({ enabled: true, moduleState: 'disabled' }), {
    demo: true,
    note: 'module'
  });
  assert.deepEqual(presencePreviewVisual({ enabled: true, moduleState: 'invalid' }), {
    demo: true,
    note: 'module'
  });
  assert.deepEqual(presencePreviewVisual({ enabled: true, moduleState: 'enabled' }), {
    demo: false,
    note: null
  });
  // Unknown must not fabricate an unavailable state.
  assert.deepEqual(presencePreviewVisual({ enabled: true, moduleState: 'unknown' }), {
    demo: false,
    note: null
  });
});
