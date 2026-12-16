/**
 * Pure presentation rules for the installations list. Kept free of DOM and translation state so
 * the same rules can be unit-tested without Electron.
 */

/** @typedef {{ distribution?: string, displayName?: string, path?: string, isActive?: boolean, availability?: string, asherInstalled?: boolean, asherState?: string }} InstallationLike */

/**
 * @param {string | undefined} distribution
 * @param {(key: string) => string} t
 */
function distributionLabel(distribution, t) {
  switch (String(distribution ?? '').toLowerCase()) {
    case 'steam':
      return t('settings.distribution.steam');
    case 'gog':
      return t('settings.distribution.gog');
    case 'humble':
      return t('settings.distribution.humble');
    default:
      return t('settings.distribution.other');
  }
}

/**
 * @param {InstallationLike} installation
 * @param {(key: string) => string} t
 */
export function installationTitle(installation, t) {
  const name = installation.displayName || installation.path || '';
  return `${name} (${distributionLabel(installation.distribution, t)})`;
}

/**
 * @param {InstallationLike} installation
 * @param {(key: string) => string} t
 */
export function installationBadges(installation, t) {
  let asherState = 'settings.installationsAsherNotInstalled';
  if (installation.asherInstalled) {
    asherState = 'settings.installationsAsherInstalled';
  } else if (installation.asherState === 'partial') {
    asherState = 'settings.installationsAsherPartial';
  }

  return [
    t(`settings.availability.${installation.availability}`),
    t(asherState),
    installation.isActive ? t('settings.installationsActive') : ''
  ].filter(Boolean);
}

/** Staging copies are only offered for GOG installations. */
export function supportsStaging(installation) {
  return String(installation?.distribution ?? '').toLowerCase() === 'gog';
}

/** A staging profile can be selected as launch source when its copy is launchable. */
export function canLaunchStaging(profile) {
  return Boolean(profile?.canLaunch);
}

/**
 * Returns the action identifiers allowed for the current state.
 * @param {InstallationLike} installation
 * @returns {Array<'openAsherFolder' | 'safeUninstall' | 'reinstall' | 'fullUninstall' | 'removeRegistration'>}
 */
export function installationActions(installation) {
  if (installation.availability === 'valid') {
    return installation.asherInstalled
      ? ['openAsherFolder', 'safeUninstall', 'fullUninstall']
      : ['reinstall', 'fullUninstall'];
  }

  if (installation.availability === 'incomplete') {
    return ['reinstall', 'removeRegistration'];
  }

  return ['removeRegistration'];
}
