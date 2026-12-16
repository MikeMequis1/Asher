/**
 * Generated LEIA-ME.txt contract tests.
 * Run: node --test scripts/leia-me-test.mjs
 */
import assert from 'node:assert/strict';
import test from 'node:test';
import { buildLeiaMe, loadDefaultModInventory } from './write-leia-me.mjs';

test('default inventory reflects enabled, disabled and hidden modules from source', () => {
  const inventory = loadDefaultModInventory();
  const enabledNames = inventory.enabled.map((mod) => mod.name);
  const disabledNames = inventory.disabled.map((mod) => mod.name);
  const hiddenNames = inventory.hidden.map((mod) => mod.name);

  assert.deepEqual(enabledNames, ['Rich Presence', 'Language Switcher', 'Fullscreen Switch']);
  assert.ok(disabledNames.includes('Music Replacer'));
  assert.ok(disabledNames.includes('Content Patcher'));
  assert.ok(disabledNames.includes('Intro Skipper'));
  assert.ok(disabledNames.includes('Disable Aerial Dust Storm Seeking'));
  assert.ok(disabledNames.includes('Disable Drop Despawn'));
  assert.equal(disabledNames.length, 10);
  assert.deepEqual(hiddenNames, ['Session State']);
  assert.ok(!enabledNames.includes('Session State'));
  assert.ok(!disabledNames.includes('Session State'));
  assert.ok(![...enabledNames, ...disabledNames, ...hiddenNames].some((name) => /Audio/i.test(name)));
});

test('generated LEIA-ME lists real default state, hidden dependency and legal/version information', () => {
  const text = buildLeiaMe('2.2.0');
  assert.match(text, /Versao: 2\.2\.0/);
  assert.match(text, /MODS HABILITADOS POR PADRAO/);
  assert.match(text, /Rich Presence \(Asher\.Patching\.RichPresence\)/);
  assert.match(text, /Language Switcher \(Asher\.Patching\.SwitchLang\)/);
  assert.match(text, /Fullscreen Switch \(Asher\.Patching\.FullscreenSwitch\)/);
  assert.match(text, /DEPENDENCIA INTERNA/);
  assert.match(text, /Session State: instalado e habilitado automaticamente como dependencia de Rich Presence/);
  assert.doesNotMatch(text, /^- Session State/m);
  assert.match(text, /MODS DESABILITADOS POR PADRAO/);
  assert.match(text, /Asher\/Mods\/disabled/);
  assert.match(text, /Music Replacer \(Asher\.Patching\.MusicReplacer\)/);
  assert.match(text, /Content Patcher \(Asher\.Patching\.ContentPatcher\)/);
  assert.match(text, /MIT/);
  assert.match(text, /THIRD-PARTY-NOTICES\.md/);
  assert.match(text, /LICENSE\.electron\.txt/);
  assert.match(text, /Asher-2\.2\.0-ffmpeg-source\.zip/);
  assert.doesNotMatch(text, /Asher\.Patching\.Audio/);
  assert.doesNotMatch(text, /Asher\/lang\.txt/);
});
