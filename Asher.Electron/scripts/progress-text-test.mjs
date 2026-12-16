/**
 * Progress wording tests: codes are translated, unknown codes fall back safely.
 * Run: node --test scripts/progress-text-test.mjs
 */
import test from 'node:test';
import assert from 'node:assert/strict';
import { progressText } from '../src/renderer/progress-text.js';
import { setLanguage, t } from '../src/renderer/localization.js';

test('a known code is translated with its parameters', () => {
  setLanguage('en-US');
  const text = progressText(t, { code: 'install.mods.copied', params: { count: '9' } }, 'install.inProgress');
  assert.equal(text, 'Default mods installed (9)');
});

test('all three languages resolve the installation codes', () => {
  const expected = {
    'en-US': 'Creating a backup of the original files...',
    'pt-BR': 'Criando backup dos arquivos originais...',
    'es-ES': 'Creando una copia de seguridad de los archivos originales...'
  };
  for (const [language, message] of Object.entries(expected)) {
    setLanguage(language);
    assert.equal(progressText(t, { code: 'install.backup.creating' }, 'install.inProgress'), message);
  }
  setLanguage('en-US');
});

test('an unknown code falls back to the host message', () => {
  assert.equal(
    progressText(t, { code: 'install.future.step', message: 'Legacy step' }, 'install.inProgress'),
    'Legacy step'
  );
});

test('an unknown code without a message falls back to the generic label', () => {
  assert.equal(progressText(t, { code: 'nope.nope' }, 'install.inProgress'), 'Installing...');
  assert.equal(progressText(t, null, 'install.inProgress'), 'Installing...');
});

test('missing parameters leave the placeholder visible instead of crashing', () => {
  const text = progressText(t, { code: 'install.mods.copied' }, 'install.inProgress');
  assert.equal(text, 'Default mods installed ({count})');
});
