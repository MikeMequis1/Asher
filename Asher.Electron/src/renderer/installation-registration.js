/**
 * Registration state of a validated folder, used by Setup to explain what "Continue" will do.
 * Pure and DOM-free so it can be unit-tested.
 */

/**
 * @param {string | undefined | null} value
 * @returns {string} comparable folder key
 */
export function normalizeFolderPath(value) {
  return String(value ?? '')
    .trim()
    .replace(/[\\/]+$/, '')
    .replace(/\\/g, '/')
    .toLowerCase();
}

/**
 * @param {string | undefined | null} folderPath validated folder
 * @param {Array<{path?: string, isActive?: boolean}> | null | undefined} installations
 * @returns {'active' | 'registered' | 'new' | 'unknown'}
 */
export function registrationState(folderPath, installations) {
  if (!Array.isArray(installations)) return 'unknown';

  const target = normalizeFolderPath(folderPath);
  if (!target) return 'new';

  const entry = installations.find(
    (installation) => normalizeFolderPath(installation?.path) === target
  );
  if (!entry) return 'new';
  return entry.isActive ? 'active' : 'registered';
}
