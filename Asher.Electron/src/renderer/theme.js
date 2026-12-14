/** @typedef {'Light' | 'Dark'} AppTheme */

/**
 * @param {string | null | undefined} theme
 * @returns {AppTheme}
 */
export function normalizeTheme(theme) {
  return theme === 'Dark' ? 'Dark' : 'Light';
}

/**
 * @param {AppTheme} theme
 */
export function applyTheme(theme) {
  document.documentElement.dataset.theme = theme.toLowerCase();
}

/**
 * Apply theme from persisted settings.
 * @param {object | null | undefined} settings
 */
export function applyThemeFromSettings(settings) {
  applyTheme(normalizeTheme(settings?.theme));
}
