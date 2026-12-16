import assert from 'node:assert/strict';
import test from 'node:test';
import {
  canLaunchStaging,
  installationActions,
  installationBadges,
  installationTitle,
  supportsStaging
} from '../src/renderer/installation-presentation.js';

const t = (key) => key;

test('title uses the folder name and distribution', () => {
  assert.equal(
    installationTitle({ displayName: 'Dust An Elysian Tail', distribution: 'Steam' }, t),
    'Dust An Elysian Tail (settings.distribution.steam)'
  );
  assert.equal(
    installationTitle({ displayName: 'Dust - An Elysian Tail', distribution: 'GOG' }, t),
    'Dust - An Elysian Tail (settings.distribution.gog)'
  );
  assert.equal(
    installationTitle({ displayName: 'Dust', distribution: 'Humble' }, t),
    'Dust (settings.distribution.humble)'
  );
  assert.equal(
    installationTitle({ displayName: 'Dust', distribution: 'Unknown' }, t),
    'Dust (settings.distribution.other)'
  );
});

test('badges show state and active marker without executable or Asher versions', () => {
  const badges = installationBadges(
    {
      availability: 'valid',
      asherInstalled: true,
      asherState: 'installed',
      isActive: true,
      version: '1.0.0.0',
      asherVersion: '9.9.9'
    },
    t
  );

  assert.deepEqual(badges, [
    'settings.availability.valid',
    'settings.installationsAsherInstalled',
    'settings.installationsActive'
  ]);
  assert.ok(!badges.some((badge) => badge.includes('1.0.0.0') || badge.includes('9.9.9')));
});

test('not installed and partial states are explicit', () => {
  assert.deepEqual(
    installationBadges({ availability: 'valid', asherInstalled: false, asherState: 'notInstalled' }, t),
    ['settings.availability.valid', 'settings.installationsAsherNotInstalled']
  );
  assert.deepEqual(
    installationBadges({ availability: 'incomplete', asherInstalled: false, asherState: 'partial' }, t),
    ['settings.availability.incomplete', 'settings.installationsAsherPartial']
  );
});

test('staging is hidden for Steam and offered for GOG', () => {
  assert.equal(supportsStaging({ distribution: 'Steam' }), false);
  assert.equal(supportsStaging({ distribution: 'GOG' }), true);
  assert.equal(supportsStaging({}), false);
});

test('staging launch selection requires a launchable copy', () => {
  assert.equal(canLaunchStaging({ canLaunch: true }), true);
  assert.equal(canLaunchStaging({ canLaunch: false }), false);
  assert.equal(canLaunchStaging(null), false);
});

test('actions follow the installation state', () => {
  assert.deepEqual(
    installationActions({ availability: 'valid', asherInstalled: true }),
    ['openAsherFolder', 'safeUninstall', 'fullUninstall']
  );
  assert.deepEqual(
    installationActions({ availability: 'valid', asherInstalled: false }),
    ['reinstall', 'fullUninstall']
  );
  assert.deepEqual(
    installationActions({ availability: 'incomplete', asherInstalled: false }),
    ['reinstall', 'removeRegistration']
  );
  assert.deepEqual(
    installationActions({ availability: 'invalid', asherInstalled: false }),
    ['removeRegistration']
  );
  assert.deepEqual(
    installationActions({ availability: 'unavailable', asherInstalled: false }),
    ['removeRegistration']
  );
});
