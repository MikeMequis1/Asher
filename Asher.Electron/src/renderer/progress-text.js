/**
 * Progress wording rules: the host sends a stable code plus values, the renderer owns the text.
 * Pure so the fallback behavior can be unit-tested without Electron.
 */

/**
 * @param {(key: string, params?: Record<string, string>) => string} translate
 * @param {{code?: string, params?: Record<string, string>, message?: string} | null | undefined} progress
 * @param {string} fallbackKey
 * @returns {string}
 */
export function progressText(translate, progress, fallbackKey) {
  const code = progress?.code ?? '';
  if (code) {
    const key = `progress.${code}`;
    const text = translate(key, progress?.params ?? {});
    // A missing key comes back unchanged; then the host message is the safest fallback.
    if (text !== key) {
      return text;
    }
  }
  return progress?.message || translate(fallbackKey);
}
