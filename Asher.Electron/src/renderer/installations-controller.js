import { classifyError } from './errors.js';

/** @typedef {import('./application-client.js').ApplicationClient} ApplicationClient */
/** @typedef {'idle' | 'loading' | 'busy' | 'error'} InstallationsState */

/**
 * Registered Dust installations: list, scan, manual add, remove and active selection.
 */
function stagingFixtures() {
  const states = ['ready', 'outdated', 'incomplete', 'corrupted', 'failed', 'running', 'creating'];
  const fixtures = [
    {
      id: 'fixture-not-created',
      displayName: 'Dust GOG (no staging)',
      path: 'C:\\\\Fixtures\\\\Dust GOG (no staging)',
      distribution: 'GOG',
      availability: 'valid',
      asherInstalled: true,
      isActive: false,
      staging: null
    },
    {
      id: 'fixture-steam',
      displayName: 'Dust Steam',
      path: 'C:\\\\Fixtures\\\\Dust Steam',
      distribution: 'Steam',
      availability: 'valid',
      asherInstalled: true,
      isActive: false,
      staging: null
    }
  ];

  for (const state of states) {
    fixtures.push({
      id: 'fixture-' + state,
      displayName: 'Dust GOG (' + state + ')',
      path: 'C:\\\\Fixtures\\\\Dust GOG (' + state + ')',
      distribution: 'GOG',
      availability: 'valid',
      asherInstalled: true,
      isActive: false,
      staging: {
        id: 'fixture-stg-' + state,
        sourceInstallationId: 'fixture-' + state,
        status: state,
        fileCount: 897,
        byteCount: 1445189652,
        executionEnabled: false,
        canLaunch: false,
        lastError: state === 'failed' ? 'Simulated copy failure.' : ''
      }
    });
  }

  return fixtures;
}

export class InstallationsController {
  /** @type {InstallationsState} */
  #state = 'idle';
  /** @type {object[]} */
  #installations = [];
  /** @type {string | null} */
  #errorMessage = null;
  #fixtures = false;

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

    if (typeof window !== 'undefined' && new URLSearchParams(window.location.search).has('stagingFixtures')) {
      this.#fixtures = true;
      this.#installations = stagingFixtures();
      this.#setState('idle');
      return;
    }

    try {
      const { result } = await this.client.invoke('listInstallations');
      const list = Array.isArray(result) ? result : [];
      const profiles = await this.#loadStagingProfiles();
      for (const installation of list) {
        installation.staging = profiles.find(
          (profile) => profile?.sourceInstallationId === installation.id
        ) ?? null;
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

  /**
   * @param {string} installationId
   * @param {string} [stagingRoot]
   */
  async createStaging(installationId, stagingRoot) {
    if (this.#fixtures) return false;
    return this.#run(
      () => this.client.invoke('createStaging', { installationId, stagingRoot }, { allowFailure: true }),
      () => {}
    );
  }

  /** @param {string} stagingId */
  async validateStaging(stagingId, full = true) {
    if (this.#fixtures) return false;
    return this.#run(
      () => this.client.invoke('validateStaging', { stagingId, full }, { allowFailure: true }),
      () => {}
    );
  }

  /** @param {string} stagingId */
  async openStagingFolder(stagingId) {
    if (this.#fixtures) return { success: false, errorMessage: 'fixture mode' };
    try {
      return await window.asher.openStagingFolder(stagingId);
    } catch (err) {
      return { success: false, errorMessage: String(err?.message ?? err) };
    }
  }

  /** @param {string} stagingId */
  async refreshStaging(stagingId) {
    if (this.#fixtures) return false;
    return this.#run(
      () => this.client.invoke('refreshStaging', { stagingId }, { allowFailure: true }),
      () => {}
    );
  }

  /** @param {string} stagingId */
  async removeStaging(stagingId) {
    if (this.#fixtures) return false;
    return this.#run(
      () => this.client.invoke('removeStaging', { stagingId, confirmed: true, preserveSaves: true }, { allowFailure: true }),
      () => {}
    );
  }

  /**
   * @param {string} stagingId
   */
  async rebuildStaging(stagingId) {
    if (this.#fixtures) return false;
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
      await this.load();
      return this.#state !== 'error';
    } catch (err) {
      this.#errorMessage = classifyError(err).message;
      this.#setState('error');
      return false;
    }
  }
}



