import { classifyError } from './errors.js';
import { logDiagnostic } from './diagnostic-log.js';

/** @typedef {'idle' | 'confirming' | 'starting' | 'uninstalling' | 'cancelling' | 'completed' | 'failed' | 'cancelled'} UninstallState */

/** @typedef {import('./application-client.js').ApplicationClient} ApplicationClient */

/**
 * @typedef {object} UninstallProgress
 * @property {number} percentage
 * @property {string} message
 * @property {string} details
 */

/**
 * Asher uninstallation flow via IAsherApplication uninstall + cancel JSONL methods.
 */
export class UninstallationController {
  /** @type {UninstallState} */
  #state = 'idle';
  /** @type {string | null} */
  #requestId = null;
  /** @type {UninstallProgress | null} */
  #progress = null;
  /** @type {object | null} */
  #result = null;
  /** @type {string | null} */
  #errorMessage = null;
  /** @type {string | null} */
  #errorDetails = null;

  /** @param {ApplicationClient} client */
  constructor(client) {
    this.client = client;
    this.onChange = null;

    client.onOperationStarted(({ method, requestId }) => {
      if ((method === 'uninstall' || method === 'retryCompleteUninstall') && this.#state === 'starting') {
        this.#requestId = requestId;
        this.#setState('uninstalling');
      }
    });

    client.onProgress(({ method, requestId, progress }) => {
      if ((method !== 'uninstall' && method !== 'retryCompleteUninstall')
        || requestId !== this.#requestId) {
        return;
      }

      this.#progress = {
        percentage: progress?.percentage ?? 0,
        code: progress?.code ?? '',
        params: progress?.params ?? {},
        message: progress?.message ?? '',
        details: progress?.details ?? ''
      };
      this.#notify();
    });
  }

  get state() {
    return this.#state;
  }

  get progress() {
    return this.#progress;
  }

  get result() {
    return this.#result;
  }

  get errorMessage() {
    return this.#errorMessage;
  }

  get errorDetails() {
    return this.#errorDetails;
  }

  get canCancel() {
    return this.#state === 'uninstalling' && Boolean(this.#requestId);
  }

  #notify() {
    this.onChange?.();
  }

  #setState(state) {
    this.#state = state;
    this.#notify();
  }

  reset() {
    this.#state = 'idle';
    this.#requestId = null;
    this.#progress = null;
    this.#result = null;
    this.#errorMessage = null;
    this.#errorDetails = null;
    this.#notify();
  }

  requestConfirmation() {
    this.#errorMessage = null;
    this.#errorDetails = null;
    this.#setState('confirming');
  }

  cancelConfirmation() {
    this.#setState('idle');
  }

  /**
   * @param {string | null | undefined} gameFolderPath
   * @param {boolean} canUninstall
   * @param {{ complete?: boolean, installationId?: string | null, operationId?: string | null }} [options]
   * @returns {Promise<'completed' | 'failed' | 'cancelled'>}
   */
  async startUninstall(gameFolderPath, canUninstall, options = {}) {
    const complete = options.complete === true;
    const operationId = options.operationId?.trim() || null;
    const installationId = options.installationId?.trim() || null;
    if (!operationId && !gameFolderPath?.trim()) {
      this.#errorMessage = 'No game folder is configured for uninstallation.';
      this.#errorDetails = null;
      this.#setState('failed');
      return 'failed';
    }

    if (!operationId && !canUninstall && !complete) {
      this.#errorMessage =
        'Asher cannot be uninstalled. It may not be installed, or it is not in a removable state.';
      this.#errorDetails = null;
      this.#setState('failed');
      return 'failed';
    }

    this.#requestId = null;
    this.#progress = null;
    this.#result = null;
    this.#errorMessage = null;
    this.#errorDetails = null;
    this.#setState('starting');

    try {
      const method = operationId ? 'retryCompleteUninstall' : 'uninstall';
      const params = operationId
        ? { operationId }
        : complete
          ? (installationId
            ? { gameFolderPath, complete: true, installationId }
            : { gameFolderPath, complete: true })
          : { gameFolderPath };

      logDiagnostic('info', 'uninstall', 'startUninstall invoking host', {
        method,
        gameFolderPath,
        installationId,
        operationId,
        complete
      });

      const { result } = await this.client.invoke(
        method,
        params,
        { trackProgress: true, allowFailure: true }
      );

      logDiagnostic('info', 'uninstall', 'startUninstall host response', {
        success: result?.success,
        message: result?.message ?? result?.result?.message,
        details: result?.details ?? result?.result?.details,
        operationId: result?.operationId ?? result?.result?.operationId
      });

      if (result?.error?.code === 'cancelled') {
        this.#errorMessage = result.error?.message ?? 'Uninstallation was cancelled.';
        this.#errorDetails = null;
        this.#setState('cancelled');
        return 'cancelled';
      }

      const uninstallResult = result?.success === false ? result.result ?? result : result;

      if (!uninstallResult?.success) {
        this.#result = uninstallResult;
        this.#errorMessage =
          uninstallResult?.errorMessage ??
          uninstallResult?.message ??
          result?.error?.message ??
          'Uninstallation failed.';
        this.#errorDetails = uninstallResult?.details || null;
        this.#setState('failed');
        return 'failed';
      }

      this.#result = uninstallResult;

      const verifiedPath = gameFolderPath?.trim() || uninstallResult?.gameFolderPath || '';
      const { result: installed } = verifiedPath
        ? await this.client.invoke('isGameInstalled', { gameFolderPath: verifiedPath })
        : { result: { installed: false } };
      logDiagnostic('info', 'uninstall', 'startUninstall post-verify', {
        installed: installed?.installed,
        markers: installed?.markers
      });
      if (installed?.installed) {
        this.#errorMessage =
          'Uninstallation finished but Asher is still detected on disk. Try again.';
        this.#errorDetails = uninstallResult?.details || uninstallResult?.message || null;
        this.#setState('failed');
        return 'failed';
      }

      // The host marks the installation as no longer managed as part of uninstall.
      this.#setState('completed');
      return 'completed';
    } catch (err) {
      const { kind, message } = classifyError(err);
      this.#errorMessage =
        kind === 'host'
          ? message
          : err instanceof Error && err.code === 'cancelled'
            ? 'Uninstallation was cancelled.'
            : message;
      this.#errorDetails = null;
      this.#setState(err instanceof Error && err.code === 'cancelled' ? 'cancelled' : 'failed');
      return err instanceof Error && err.code === 'cancelled' ? 'cancelled' : 'failed';
    } finally {
      this.#requestId = null;
    }
  }

  async cancelUninstall() {
    if (!this.canCancel || !this.#requestId) {
      return;
    }

    this.#setState('cancelling');

    try {
      await this.client.cancel(this.#requestId);
    } catch (err) {
      this.#errorMessage = classifyError(err).message;
      this.#errorDetails = null;
      this.#setState('failed');
    }
  }
}
