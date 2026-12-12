/**
 * Setup registration-state rules: what "Continue" will do with the validated folder.
 * Run: node --test scripts/installation-registration-test.mjs
 */
import test from 'node:test';
import assert from 'node:assert/strict';
import {
  normalizeFolderPath,
  registrationState
} from '../src/renderer/installation-registration.js';

const installations = [
  { path: 'C:\\Games\\Dust', isActive: true },
  { path: 'D:\\Steam\\Dust/', isActive: false }
];

test('paths compare regardless of trailing separators, slash style and case', () => {
  assert.equal(normalizeFolderPath('C:\\Games\\Dust\\'), 'c:/games/dust');
  assert.equal(normalizeFolderPath('C:/Games/Dust'), 'c:/games/dust');
  assert.equal(normalizeFolderPath(''), '');
  assert.equal(normalizeFolderPath(null), '');
});

test('an already active folder is reported as active', () => {
  assert.equal(registrationState('C:\\Games\\Dust\\', installations), 'active');
});

test('a registered but inactive folder is reported as registered', () => {
  assert.equal(registrationState('d:/steam/dust', installations), 'registered');
});

test('an unknown folder is new', () => {
  assert.equal(registrationState('E:\\Dust', installations), 'new');
  assert.equal(registrationState('', installations), 'new');
});

test('missing installation data stays unknown instead of guessing', () => {
  assert.equal(registrationState('C:\\Games\\Dust', null), 'unknown');
  assert.equal(registrationState('C:\\Games\\Dust', undefined), 'unknown');
});
