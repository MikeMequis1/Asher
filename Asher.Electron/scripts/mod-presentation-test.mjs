/**
 * Presentation mapping tests: known modules get readable labels, unknown ones keep Host data.
 * Run: node --test scripts/mod-presentation-test.mjs
 */
import test from 'node:test';
import assert from 'node:assert/strict';
import {
  formatModDisplayName,
  knownModules,
  resolveModCategory,
  resolveModPresentation,
  sortModsForDisplay
} from '../src/renderer/mod-presentation.js';

const t = (key) => `t:${key}`;

test('known module resolves localized name and description', () => {
  const presentation = resolveModPresentation(
    { fileName: 'Asher.Patching.MusicReplacer.dll', name: '', description: '' },
    t
  );
  assert.equal(presentation.name, 't:mods.musicReplacer.name');
  assert.equal(presentation.description, 't:mods.musicReplacer.desc');
});

test('localized display name includes the original English patch name in parentheses', () => {
  const t = (key) => (key === 'mods.prevState.name' ? 'Correção de Estado' : `t:${key}`);
  assert.equal(
    formatModDisplayName({ fileName: 'Asher.Patching.PrevStateFix.dll' }, t),
    'Correção de Estado (State Fix)'
  );
  const english = (key) => (key === 'mods.prevState.name' ? 'State Fix' : `t:${key}`);
  assert.equal(
    formatModDisplayName({ fileName: 'Asher.Patching.PrevStateFix.dll' }, english),
    'State Fix'
  );
});

test('MusicReplacer shows localized name plus original English name', () => {
  const pt = (key) => (key === 'mods.musicReplacer.name' ? 'Gerenciador de Músicas' : `t:${key}`);
  assert.equal(
    formatModDisplayName({ fileName: 'Asher.Patching.MusicReplacer.dll' }, pt),
    'Gerenciador de Músicas (Music Replacer)'
  );
  const en = (key) => (key === 'mods.musicReplacer.name' ? 'Music Replacer' : `t:${key}`);
  assert.equal(
    formatModDisplayName({ fileName: 'Asher.Patching.MusicReplacer.dll' }, en),
    'Music Replacer'
  );
});

test('matching is case-insensitive and accepts names without .dll', () => {
  const presentation = resolveModPresentation(
    { fileName: 'asher.patching.contentpatcher' },
    t
  );
  assert.equal(presentation.name, 't:mods.content.name');
});

test('unknown module keeps Host-provided metadata', () => {
  const presentation = resolveModPresentation(
    { fileName: 'Custom.Mod.dll', name: 'Custom Mod', description: 'Does things' },
    t
  );
  assert.equal(presentation.name, 'Custom Mod');
  assert.equal(presentation.description, 'Does things');
});

test('unknown module without metadata falls back to localized placeholders', () => {
  const presentation = resolveModPresentation({ fileName: 'Custom.Mod.dll' }, t);
  assert.equal(presentation.name, 't:mods.unknown.name');
  assert.equal(presentation.description, 'Custom.Mod.dll');
});

test('modules are categorised as feature modules or gameplay patches', () => {
  assert.equal(
    resolveModCategory({ fileName: 'Asher.Patching.MusicReplacer.dll' }),
    'mods.category.feature'
  );
  assert.equal(
    resolveModCategory({ fileName: 'asher.patching.sessionstate' }),
    'mods.category.feature'
  );
  assert.equal(
    resolveModCategory({ fileName: 'Asher.Patching.SwitchLang.dll' }),
    'mods.category.feature'
  );
  assert.equal(
    resolveModCategory({ fileName: 'Asher.Patching.IntroSkipper.dll' }),
    'mods.category.patch'
  );
  assert.equal(resolveModCategory({}), 'mods.category.patch');
});

test('configurable modules are listed before gameplay patches and keep their order', () => {
  const input = [
    { fileName: 'Asher.Patching.IntroSkipper.dll' },
    { fileName: 'Asher.Patching.MusicReplacer.dll' },
    { fileName: 'Asher.Patching.SwitchLang.dll' },
    { fileName: 'Asher.Patching.PrevStateFix.dll' },
    { fileName: 'Asher.Patching.ContentPatcher.dll' }
  ];
  assert.deepEqual(
    sortModsForDisplay(input).map((mod) => mod.fileName),
    [
      'Asher.Patching.MusicReplacer.dll',
      'Asher.Patching.SwitchLang.dll',
      'Asher.Patching.ContentPatcher.dll',
      'Asher.Patching.IntroSkipper.dll',
      'Asher.Patching.PrevStateFix.dll'
    ]
  );
});

test('every shipped module has an entry', () => {
  const expected = [
    'Asher.Patching.MusicReplacer',
    'Asher.Patching.ContentPatcher',
    'Asher.Patching.DebugEnabler',
    'Asher.Patching.DisableAirSeek',
    'Asher.Patching.DisableDropDespawn',
    'Asher.Patching.FullscreenSwitch',
    'Asher.Patching.GraphicsDeprofiler',
    'Asher.Patching.IntroSkipper',
    'Asher.Patching.MuteVoiceActing',
    'Asher.Patching.OverheatDisabler',
    'Asher.Patching.PrevStateFix',
    'Asher.Patching.RichPresence',
    'Asher.Patching.SessionState',
    'Asher.Patching.SwitchLang'
  ];
  assert.deepEqual(knownModules().sort(), expected.sort());
});
