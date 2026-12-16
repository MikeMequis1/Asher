import { classifyError } from './errors.js';

/** @typedef {import('./application-client.js').ApplicationClient} ApplicationClient */
/** @typedef {'idle' | 'loading' | 'busy' | 'error'} InstallationsState */

/**
 * Registered Dust installations: list, scan, manual add, remove and active selection.
 */
export class InstallationsController {
  /** @type {InstallationsState} */
  #state = 'idle';
  /** @type {object[]} */
  #installations = [];
  /** @type {object[]} */
  #pendingUninstalls = [];
  /** @type {string | null} */
  #errorMessage = null;

  /** @param {ApplicationClient} client */
  constructor(client) {
    this.client = client;
    this.onChange = null;
  }

  get state() {
    return this.#state;
  }

  get installations() {
    return this.#installations;
  }

  get pendingUninstalls() {
    return this.#pendingUninstalls;
  }

  get errorMessage() {
    return this.#errorMessage;
  }

  get isBusy() {
    return this.#state === 'busy';
  }

  get activeInstallation() {
    return this.#installations.find((installation) => installation.isActive) ?? null;
  }

  #notify() {
    this.onChange?.();
  }

  #setState(state) {
    this.#state = state;
    this.#notify();
  }

  async load() {
    this.#errorMessage = null;
    this.#setState('loading');

    try {
      const { result } = await this.client.invoke('listInstallations');
      const list = Array.isArray(result) ? result : [];
      const profiles = await this.#loadStagingProfiles();
      const pendingUninstalls = await this.#loadPendingUninstalls();
      this.#pendingUninstalls = pendingUninstalls;
      for (const installation of list) {
        installation.stagings = profiles.filter(
          (profile) => profile?.sourceInstallationId === installation.id
        );
        installation.pendingUninstall = pendingUninstalls.find(
          (pending) => pending?.installationId === installation.id && pending?.canRetry
        ) ?? null;
        installation.stagingEligibility = null;
        if (String(installation.distribution ?? '').toLowerCase() === 'gog') {
          try {
            const { result } = await this.client.invoke('canCreateStaging', {
              installationId: installation.id
            });
            installation.stagingEligibility = result ?? null;
          } catch {
            installation.stagingEligibility = null;
          }
        }
      }
      this.#installations = list;
      this.#setState('idle');
    } catch (err) {
      this.#errorMessage = classifyError(err).message;
      this.#setState('error');
    }
  }

  async #loadStagingProfiles() {
    try {
      const { result } = await this.client.invoke('listStagingProfiles');
      return Array.isArray(result) ? result : [];
    } catch {
      return [];
    }
  }

  async #loadPendingUninstalls() {
    try {
      const { result } = await this.client.invoke('listPendingUninstalls');
      return Array.isArray(result) ? result : [];
    } catch {
      return [];
    }
  }

  /**
   * @param {string} installationId
   * @param {string} [stagingRoot]
   * @param {string} [name]
   */
  async createStaging(installationId, stagingRoot, name) {
    return this.#run(
      () => this.client.invoke(
        'createStaging',
        { installationId, stagingRoot, name },
        { allowFailure: true }
      ),
      (profile) => {
        if (profile?.status === 'failed') {
          this.#errorMessage = profile.lastError || 'Staging creation failed.';
        }
      }
    );
  }

  /** @param {string} stagingId */
  async validateStaging(stagingId, full = true) {
    return this.#run(
      () => this.client.invoke('validateStaging', { stagingId, full }, { allowFailure: true }),
      () => {}
    );
  }

  /** @param {string} installationId */
  async openAsherFolder(installationId) {
    try {
      return await window.asher.openInstallationFolder(installationId);
    } catch (err) {
      return { success: false, errorMessage: String(err?.message ?? err) };
    }
  }

  /** @param {string} stagingId */
  async openStagingFolder(stagingId) {
    try {
      return await window.asher.openStagingFolder(stagingId);
    } catch (err) {
      return { success: false, errorMessage: String(err?.message ?? err) };
    }
  }

  /** @param {string} stagingId */
  async refreshStaging(stagingId) {
    return this.#run(
      () => this.client.invoke('refreshStaging', { stagingId }, { allowFailure: true }),
      () => {}
    );
  }

  /** @param {string} stagingId */
  async removeStaging(stagingId) {
    return this.#run(
      () => this.client.invoke('removeStaging', { stagingId, confirmed: true, preserveSaves: true }, { allowFailure: true }),
      () => {}
    );
  }

  /**
   * @param {string} stagingId
   */
  async rebuildStaging(stagingId) {
    return this.#run(
      () => this.client.invoke('rebuildStaging', { stagingId }, { allowFailure: true }),
      () => {}
    );
  }

  async scan() {
    return this.#run(() => this.client.invoke('scanInstallations'), (result) => {
      this.#installations = Array.isArray(result) ? result : this.#installations;
    });
  }

  /**
   * @param {string} folderPath
   */
  async add(folderPath) {
    const trimmed = folderPath?.trim() ?? '';
    if (!trimmed) {
      this.#errorMessage = 'A game folder path is required.';
      this.#setState('error');
      return false;
    }

    return this.#run(
      () => this.client.invoke('addInstallation', { folderPath: trimmed }, { allowFailure: true }),
      () => {}
    );
  }

  /**
   * @param {string} installationId
   */
  async remove(installationId) {
    return this.#run(
      () => this.client.invoke('removeInstallation', { installationId }, { allowFailure: true }),
      () => {}
    );
  }

  /**
   * @param {string} installationId
   */
  async activate(installationId) {
    return this.#run(
      () => this.client.invoke('setActiveInstallation', { installationId }, { allowFailure: true }),
      () => {}
    );
  }

  /**
   * @param {() => Promise<{ result?: any, error?: { message?: string } }>} action
   * @param {(result: any) => void} applyResult
   */
  async #run(action, applyResult) {
    if (this.#state === 'busy') {
      return false;
    }

    this.#errorMessage = null;
    this.#setState('busy');

    try {
      const response = await action();
      const payload = response?.result;
      if (payload?.error) {
        this.#errorMessage = payload.error.message ?? 'Installation operation failed.';
        this.#setState('error');
        return false;
      }

      applyResult(payload);
      // A handler can flag a failed operation without an error envelope (staging returns the
      // failed profile). load() clears the message, so preserve it across the refresh.
      const actionError = this.#errorMessage;
      await this.load();
      if (actionError) {
        this.#errorMessage = actionError;
        this.#setState('error');
        return false;
      }
      return this.#state !== 'error';
    } catch (err) {
      this.#errorMessage = classifyError(err).message;
      this.#setState('error');
      return false;
    }
  }
}



