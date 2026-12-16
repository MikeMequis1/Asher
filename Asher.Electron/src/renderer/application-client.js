/** @typedef {Window['asher']} AsherApi */

/**
 * Thin renderer client over the preload bridge.
 */
export class ApplicationClient {
  /** @param {AsherApi | undefined} api */
  constructor(api) {
    if (!api) {
      throw new Error('Asher preload bridge is not available.');
    }

    this.api = api;
    this.#operationStartedUnsubscribe = this.api.onOperationStarted((payload) => {
      for (const handler of this.#operationStartedHandlers) {
        handler(payload);
      }
    });
    this.#progressUnsubscribe = this.api.onProgress((payload) => {
      for (const handler of this.#progressHandlers) {
        handler(payload);
      }
    });
  }

  /** @type {Set<(payload: { method: string, requestId: string }) => void>} */
  #operationStartedHandlers = new Set();
  /** @type {Set<(payload: { method: string, requestId: string, progress: object }) => void>} */
  #progressHandlers = new Set();
  /** @type {(() => void) | null} */
  #operationStartedUnsubscribe = null;
  /** @type {(() => void) | null} */
  #progressUnsubscribe = null;

  /**
   * Progress and operation events are broadcast to every controller; a single handler slot would
   * let the last controller (uninstall) swallow install events.
   * @param {(payload: { method: string, requestId: string }) => void} handler
   * @returns {() => void} unsubscribe
   */
  onOperationStarted(handler) {
    this.#operationStartedHandlers.add(handler);
    return () => this.#operationStartedHandlers.delete(handler);
  }

  /**
   * @param {(payload: { method: string, requestId: string, progress: object }) => void} handler
   * @returns {() => void} unsubscribe
   */
  onProgress(handler) {
    this.#progressHandlers.add(handler);
    return () => this.#progressHandlers.delete(handler);
  }

  getHostStatus() {
    return this.api.getHostStatus();
  }

  /**
   * Platform descriptor from the backend (Windows/Linux capability flags).
   * @returns {Promise<import('./platform.js').PlatformInfo | null>}
   */
  async getPlatformInfo() {
    try {
      const { result } = await this.invoke('getPlatformInfo');
      return result ?? null;
    } catch {
      return null;
    }
  }

  /**
   * Explicit install-state/capabilities from the backend.
   * @param {string | null | undefined} gameFolderPath
   * @returns {Promise<import('./application-state.js').InstallState | null>}
   */
  async getInstallState(gameFolderPath) {
    try {
      const { result } = await this.invoke('getInstallState', {
        gameFolderPath: gameFolderPath ?? undefined
      });
      return result ?? null;
    } catch {
      return null;
    }
  }

  getLogPath() {
    return this.api.getLogPath();
  }

  relocateLogs() {
    if (!this.api.relocateLogs) {
      return Promise.resolve(null);
    }

    return this.api.relocateLogs();
  }

  /**
   * @param {'info' | 'warn' | 'error'} level
   * @param {string} source
   * @param {string} message
   * @param {unknown} [data]
   */
  log(level, source, message, data) {
    if (this.api.log) {
      return this.api.log(level, source, message, data);
    }
    return Promise.resolve();
  }

  startHost() {
    return this.api.startHost();
  }

  onHostStatusChanged(callback) {
    return this.api.onHostStatusChanged(callback);
  }

  pickFolder() {
    return this.api.pickFolder();
  }

  pickFile() {
    if (!this.api.pickFile) {
      return Promise.resolve(null);
    }

    return this.api.pickFile();
  }

  pickAudioFile() {
    if (!this.api.pickAudioFile) {
      return Promise.resolve(null);
    }

    return this.api.pickAudioFile();
  }

  getAppVersion() {
    if (!this.api.getAppVersion) {
      return Promise.resolve('0.1.0');
    }

    return this.api.getAppVersion();
  }

  /**
   * First-run environment preflight (Linux: required system libraries; Windows: no-op).
   * @returns {Promise<import('./environment-preflight.js').PreflightResult>}
   */
  runPreflight() {
    if (!this.api.runPreflight) {
      return Promise.resolve({ platform: 'unknown', requiresComponents: false, missing: [], canAutoInstall: false, packageManager: null });
    }
    return this.api.runPreflight();
  }

  /**
   * Install the missing components listed by the preflight (user-approved).
   * @param {import('./environment-preflight.js').MissingComponent[]} components
   * @returns {Promise<{ ok: boolean, message: string, details?: string }>}
   */
  installComponents(components) {
    if (!this.api.installComponents) {
      return Promise.resolve({ ok: false, message: 'Automatic installation is unavailable.' });
    }
    return this.api.installComponents(components);
  }

  /**
   * @param {(progress: { message: string, details?: string }) => void} callback
   */
  onPreflightProgress(callback) {
    if (!this.api.onPreflightProgress) {
      return () => {};
    }
    return this.api.onPreflightProgress(callback);
  }

  minimizeWindow() {
    if (!this.api.minimizeWindow) {
      return Promise.resolve();
    }

    return this.api.minimizeWindow();
  }

  quitApp() {
    if (!this.api.quitApp) {
      return Promise.resolve();
    }

    return this.api.quitApp();
  }

  scheduleCompleteCleanup() {
    if (!this.api.scheduleCompleteCleanup) {
      return Promise.resolve({ ok: false });
    }

    return this.api.scheduleCompleteCleanup();
  }

  /**
   * @param {string} gameFolderPath
   * @returns {Promise<{ ok: boolean, reason?: string, message?: string }>}
   */
  runEmergencyUninstall(gameFolderPath) {
    if (!this.api.runEmergencyUninstall) {
      return Promise.resolve({ ok: false, reason: 'error', message: 'Emergency uninstall is unavailable.' });
    }

    return this.api.runEmergencyUninstall(gameFolderPath);
  }

  checkForUpdates(options) {
    if (!this.api.checkForUpdates) {
      return Promise.resolve({ status: 'unavailable' });
    }
    return this.api.checkForUpdates(options);
  }

  downloadAndApplyUpdate(params) {
    if (!this.api.downloadAndApplyUpdate) {
      return Promise.resolve({ status: 'error', message: 'Updater unavailable.' });
    }
    return this.api.downloadAndApplyUpdate(params);
  }

  openReleasePage(url) {
    if (!this.api.openReleasePage) {
      return Promise.resolve({ ok: false });
    }
    return this.api.openReleasePage(url);
  }

  onUpdaterStatus(callback) {
    if (!this.api.onUpdaterStatus) {
      return () => {};
    }
    return this.api.onUpdaterStatus(callback);
  }

  /**
   * @param {string} method
   * @param {object} [params]
   * @param {{ trackProgress?: boolean, allowFailure?: boolean }} [options]
   */
  async invoke(method, params, options) {
    const response = await this.api.invoke(method, params, options);
    if (response && response.ok === false) {
      const error = new Error(response.error?.message || 'Request failed');
      if (response.error?.code) {
        error.code = response.error.code;
      }
      if (response.error?.params) {
        error.params = response.error.params;
      }
      if (response.error?.details) {
        error.details = response.error.details;
      }
      throw error;
    }
    if (response && Object.prototype.hasOwnProperty.call(response, 'ok')) {
      return { requestId: response.requestId ?? null, result: response.result };
    }
    return response;
  }

  /**
   * @param {string} targetRequestId
   */
  cancel(targetRequestId) {
    return this.invoke('cancel', { targetRequestId }, { allowFailure: true });
  }
}
