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
      this.#installations = Array.isArray(result) ? result : [];
      this.#setState('idle');
    } catch (err) {
      this.#errorMessage = classifyError(err).message;
      this.#setState('error');
    }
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
