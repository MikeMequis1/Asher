import { classifyError } from './errors.js';
import { logDiagnostic } from './diagnostic-log.js';

/** @typedef {'idle' | 'validating' | 'valid' | 'invalid' | 'saving' | 'error'} SetupState */
/** @typedef {import('./application-client.js').ApplicationClient} ApplicationClient */

/**
 * Game setup operations — folder detect, validate, and persist.
 */
export class GameSetupController {
  /** @type {SetupState} */
  #state = 'idle';
  /** @type {object | null} */
  #validatedFolder = null;
  /** @type {string | null} */
  #errorMessage = null;
  /** @type {'notFound' | 'noExecutable' | 'notValid' | 'registerFailed' | null} */
  #errorCode = null;

  /** @param {ApplicationClient} client */
  constructor(client) {
    this.client = client;
    this.onChange = null;
  }

  get state() {
    return this.#state;
  }

  get validatedFolder() {
    return this.#validatedFolder;
  }

  get errorMessage() {
    return this.#errorMessage;
  }

  /** Machine-readable reason for the renderer to localize. */
  get errorCode() {
    return this.#errorCode;
  }

  #setState(state) {
    this.#state = state;
    this.onChange?.();
  }

  #setError(message, code = null) {
    this.#errorMessage = message;
    this.#errorCode = code;
    this.#setState('error');
  }

  #clearError() {
    this.#errorMessage = null;
    this.#errorCode = null;
  }

  reset() {
    this.#validatedFolder = null;
    this.#clearError();
    this.#setState('idle');
  }

  async autoDetect() {
    this.#clearError();
    this.#setState('validating');

    try {
      const { result } = await this.client.invoke('detectGameFolder');
      if (!result?.path) {
        // Detection found nothing: say so instead of silently returning to idle.
        this.#validatedFolder = null;
        this.#errorMessage = null;
        this.#errorCode = 'notFound';
        this.#setState('invalid');
        return;
      }
      this.#applyValidationResult(result);
    } catch (err) {
      this.#setError(classifyError(err).message);
    }
  }

  /**
   * @param {string} folderPath
   */
  async validatePath(folderPath) {
    const trimmed = folderPath?.trim() ?? '';
    if (!trimmed) {
      this.#validatedFolder = null;
      this.#clearError();
      this.#setState('idle');
      return;
    }

    this.#clearError();
    this.#setState('validating');

    try {
      const { result } = await this.client.invoke('getGameFolderInfo', { folderPath: trimmed });
      this.#applyValidationResult(result);
    } catch (err) {
      this.#setError(classifyError(err).message);
    }
  }

  /**
   * @returns {Promise<boolean>}
   */
  async saveConfiguration() {
    if (!this.#validatedFolder?.isValid) {
      this.#errorMessage = null;
      this.#errorCode = 'notValid';
      this.#setState('invalid');
      return false;
    }

    this.#clearError();
    this.#setState('saving');

    try {
      const { result } = await this.client.invoke(
        'addInstallation',
        { folderPath: this.#validatedFolder.path },
        { allowFailure: true }
      );

      logDiagnostic('info', 'setup', 'saveConfiguration addInstallation', {
        path: this.#validatedFolder.path,
        error: result?.error?.message ?? null
      });

      if (result?.error) {
        this.#errorMessage = result.error.message ?? null;
        this.#errorCode = 'registerFailed';
        this.#setState('error');
        return false;
      }

      const { result: installations } = await this.client.invoke('listInstallations');
      const normalize = (value) => String(value ?? '').replace(/[\\/]+$/, '');
      const target = normalize(this.#validatedFolder.path);
      const entry = Array.isArray(installations)
        ? installations.find((installation) => normalize(installation.path) === target)
        : null;

      if (entry && !entry.isActive) {
        const { result: activation } = await this.client.invoke(
          'setActiveInstallation',
          { installationId: entry.id },
          { allowFailure: true }
        );
        if (activation?.error) {
          this.#errorMessage = activation.error.message ?? null;
          this.#errorCode = 'registerFailed';
          this.#setState('error');
          return false;
        }
      }

      this.#setState('idle');
      return true;
    } catch (err) {
      this.#setError(classifyError(err).message);
      return false;
    }
  }

  /**
   * @param {object | null | undefined} folder
   */
  #applyValidationResult(folder) {
    this.#validatedFolder = folder ?? null;

    if (!folder?.path) {
      this.#setState('idle');
      return;
    }

    if (folder.isValid) {
      this.#errorCode = null;
      this.#setState('valid');
      return;
    }

    this.#errorMessage = null;
    this.#errorCode = 'noExecutable';
    this.#setState('invalid');
  }
}
