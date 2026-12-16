import { classifyError } from './errors.js';

/** @typedef {'loading' | 'loaded' | 'empty' | 'error'} PatcherLoadState */
/** @typedef {import('./application-client.js').ApplicationClient} ApplicationClient */

/**
 * @typedef {object} ContentReplacement
 * @property {string} target
 * @property {string} fromFile
 * @property {boolean} isEnabled
 */

/**
 * @typedef {{ scope: 'full' | 'chrome', target?: string | null }} PatcherNotifyOptions
 */

/**
 * Content Patcher — manages asset replacements via IAsherApplication JSONL methods.
 */
export class ContentPatcherController {
  /** @type {PatcherLoadState} */
  #loadState = 'loading';
  /** @type {ContentReplacement[]} */
  #replacements = [];
  /** @type {string | null} */
  #errorMessage = null;
  /** @type {string | null} */
  #busyTarget = null;
  /** @type {string | null} */
  #actionError = null;
  /** @type {boolean} */
  #adding = false;
  /** @type {PatcherNotifyOptions} */
  #lastNotify = { scope: 'full' };
  /** @type {{ v1ManifestPresent?: boolean, v2ManifestPresent?: boolean, v2Active?: boolean, message?: string } | null} */
  #serverState = null;

  /** @param {ApplicationClient} client */
  constructor(client) {
    this.client = client;
    this.onChange = null;
  }

  get loadState() {
    return this.#loadState;
  }

  get replacements() {
    return this.#replacements;
  }

  get errorMessage() {
    return this.#errorMessage;
  }

  get busyTarget() {
    return this.#busyTarget;
  }

  get actionError() {
    return this.#actionError;
  }

  get adding() {
    return this.#adding;
  }

  get lastNotify() {
    return this.#lastNotify;
  }

  get activeCount() {
    return this.#replacements.filter((replacement) => replacement.isEnabled).length;
  }

  get totalCount() {
    return this.#replacements.length;
  }

  get serverState() {
    return this.#serverState;
  }

  get v2Blocked() {
    return Boolean(this.#serverState?.v2Active);
  }

  /**
   * @param {PatcherNotifyOptions} [options]
   */
  #notify(options = { scope: 'chrome' }) {
    this.#lastNotify = {
      scope: options.scope,
      target: options.target ?? null
    };
    this.onChange?.();
  }

  /**
   * @param {PatcherLoadState} state
   */
  #setLoadState(state) {
    this.#loadState = state;
    this.#notify({ scope: 'full' });
  }

  async loadReplacements() {
    this.#errorMessage = null;
    this.#actionError = null;
    this.#setLoadState('loading');

    try {
      const { result: state } = await this.client.invoke('getContentPatcherState');
      this.#serverState = state ?? null;
      if (this.v2Blocked) {
        this.#replacements = [];
        this.#setLoadState('empty');
        return;
      }
      const { result } = await this.client.invoke('getContentReplacements');
      const replacements = Array.isArray(result) ? result : [];

      this.#replacements = replacements.map((replacement) => ({
        target: replacement.target ?? '',
        fromFile: replacement.fromFile ?? '',
        isEnabled: Boolean(replacement.isEnabled)
      }));

      this.#setLoadState(this.#replacements.length === 0 ? 'empty' : 'loaded');
    } catch (err) {
      this.#errorMessage = classifyError(err).message;
      this.#replacements = [];
      this.#serverState = null;
      this.#setLoadState('error');
    }
  }

  /**
   * @param {string} target
   * @param {string} sourceFilePath
   * @returns {Promise<boolean>}
   */
  async addReplacement(target, sourceFilePath) {
    if (this.v2Blocked) {
      return false;
    }
    this.#actionError = null;
    this.#adding = true;
    this.#notify({ scope: 'chrome' });

    try {
      const { result } = await this.client.invoke('addContentReplacement', {
        target,
        sourceFilePath
      });

      if (!result?.success) {
        this.#actionError = result?.errorMessage ?? 'Failed to add the replacement.';
        return false;
      }

      await this.loadReplacements();
      return true;
    } catch (err) {
      this.#actionError = classifyError(err).message;
      return false;
    } finally {
      this.#adding = false;
      this.#notify({ scope: 'chrome' });
    }
  }

  /**
   * @param {string} target
   * @returns {Promise<boolean>}
   */
  async removeReplacement(target) {
    if (this.v2Blocked) {
      return false;
    }
    this.#actionError = null;
    this.#busyTarget = target;
    this.#notify({ scope: 'chrome', target });

    try {
      const { result } = await this.client.invoke('removeContentReplacement', { target });

      if (!result?.success) {
        this.#actionError = result?.errorMessage ?? 'Failed to remove the replacement.';
        return false;
      }

      await this.loadReplacements();
      return true;
    } catch (err) {
      this.#actionError = classifyError(err).message;
      return false;
    } finally {
      this.#busyTarget = null;
      this.#notify({ scope: 'chrome', target });
    }
  }

  /**
   * @param {string} originalTarget
   * @param {string} target
   * @param {string | null} sourceFilePath
   * @param {boolean} enabled
   * @returns {Promise<boolean>}
   */
  async updateReplacement(originalTarget, target, sourceFilePath, enabled) {
    if (this.v2Blocked) {
      return false;
    }
    this.#actionError = null;
    this.#busyTarget = originalTarget;
    this.#notify({ scope: 'chrome', target: originalTarget });

    try {
      const { result } = await this.client.invoke('updateContentReplacement', {
        originalTarget,
        target,
        sourceFilePath: sourceFilePath || undefined,
        enabled
      });

      if (!result?.success) {
        this.#actionError = result?.errorMessage ?? 'Failed to update the replacement.';
        return false;
      }

      await this.loadReplacements();
      return true;
    } catch (err) {
      this.#actionError = classifyError(err).message;
      return false;
    } finally {
      this.#busyTarget = null;
      this.#notify({ scope: 'chrome', target: originalTarget });
    }
  }

  /**
   * @param {string} target
   * @param {boolean} enabled
   * @returns {Promise<boolean>}
   */
  async setReplacementEnabled(target, enabled) {
    if (this.v2Blocked) {
      return false;
    }
    const replacement = this.#replacements.find((item) => item.target === target);
    if (!replacement || this.#busyTarget) {
      return false;
    }

    const previous = replacement.isEnabled;
    this.#actionError = null;
    this.#busyTarget = target;
    replacement.isEnabled = enabled;
    this.#notify({ scope: 'chrome', target });

    try {
      const { result } = await this.client.invoke('setContentReplacementEnabled', {
        target,
        enabled
      });

      if (!result?.success) {
        replacement.isEnabled = previous;
        this.#actionError = result?.errorMessage ?? 'Failed to update the replacement.';
        return false;
      }

      return true;
    } catch (err) {
      replacement.isEnabled = previous;
      this.#actionError = classifyError(err).message;
      return false;
    } finally {
      this.#busyTarget = null;
      this.#notify({ scope: 'chrome', target });
    }
  }

  clearActionError() {
    if (!this.#actionError) {
      return;
    }

    this.#actionError = null;
    this.#notify({ scope: 'chrome' });
  }

  /** Drops cached replacements after the active installation changes or is uninstalled. */
  reset() {
    this.#loadState = 'loading';
    this.#replacements = [];
    this.#errorMessage = null;
    this.#busyTarget = null;
    this.#actionError = null;
    this.#adding = false;
    this.#serverState = null;
    this.#notify({ scope: 'full' });
  }
}
