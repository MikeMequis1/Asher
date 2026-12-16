import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { HostManager } from '../src/main/host-manager.js';

/**
 * Smoke tests must never read or write the real %APPDATA%/Asher settings. Each gets a
 * throwaway --data-dir removed when the process exits.
 * @param {ConstructorParameters<typeof HostManager>[0]} [options]
 */
export function createIsolatedHostManager(options = {}) {
  const dataDir = fs.mkdtempSync(path.join(os.tmpdir(), 'asher-smoke-'));
  process.on('exit', () => {
    try {
      fs.rmSync(dataDir, { recursive: true, force: true });
    } catch {
      // Best-effort cleanup of the disposable test directory.
    }
  });
  return new HostManager({ ...options, dataDir });
}
