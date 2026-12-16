import path from 'node:path';

export function resolveEmergencyTarget(activeFolderPath) {
  const folder = typeof activeFolderPath === 'string' ? activeFolderPath.trim() : '';
  if (!folder || !path.isAbsolute(folder)) {
    return {
      ok: false,
      reason: 'missing',
      message: 'No active game folder is available.'
    };
  }

  const normalized = path.resolve(folder);
  return {
    ok: true,
    folder: normalized,
    cmdPath: path.join(normalized, 'Uninstall-Asher.cmd')
  };
}
