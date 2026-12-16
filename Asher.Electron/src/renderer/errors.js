import { t } from './localization.js';

/** Stable backend error codes mapped to localized message keys (no message text matching). */
const CODE_KEYS = {
  host_unavailable: 'error.hostUnavailable',
  application_error: 'error.application',
  cancelled: 'error.cancelled',
  operation_in_progress: 'error.code.operation_in_progress',
  game_not_configured: 'error.code.game_not_configured',
  game_executable_missing: 'error.code.game_executable_missing',
  launch_failed: 'error.code.launch_failed',
  launcher_fatal: 'error.code.launcher_fatal',
  launcher_missing_file: 'error.code.launcher_missing_file',
  launcher_timeout: 'error.code.launcher_timeout',
  bootstrap_missing: 'error.code.bootstrap_missing',
  runtime_incomplete: 'error.code.runtime_incomplete',
  staging_launch_unavailable: 'error.code.staging_launch_unavailable',
  install_failed: 'error.code.install_failed',
  restore_failed: 'error.code.restore_failed',
  cleanup_failed: 'error.code.cleanup_failed'
};

/**
 * @param {unknown} err
 * @returns {{ kind: 'host' | 'application' | 'communication' | 'validation', code?: string, params?: Record<string, string>, details?: string | null, message: string }}
 */
export function classifyError(err) {
  const message = err instanceof Error ? err.message : String(err);
  const code = err && typeof err === 'object' && typeof err.code === 'string' ? err.code : undefined;
  const params =
    err && typeof err === 'object' && err.params && typeof err.params === 'object'
      ? err.params
      : {};
  const details =
    err && typeof err === 'object' && typeof err.details === 'string' ? err.details : null;

  if (code === 'host_unavailable') {
    return {
      kind: 'host',
      code,
      params,
      details,
      message: t('error.hostUnavailable')
    };
  }

  if (code && CODE_KEYS[code]) {
    return {
      kind: 'application',
      code,
      params,
      details,
      message: t(CODE_KEYS[code], params)
    };
  }

  if (code) {
    return {
      kind: 'application',
      code,
      params,
      details,
      message: message || t('error.application')
    };
  }

  return {
    kind: 'communication',
    params,
    details,
    message: t('error.communication')
  };
}
