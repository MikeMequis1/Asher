import { classifyError } from './errors.js';

/** @typedef {import('./application-client.js').ApplicationClient} ApplicationClient */
/** @typedef {'loading' | 'loaded' | 'error'} AudioLoadState */

/**
 * Audio Manager controller. The Host owns all disk access and validation; this controller only
 * renders state and sends explicit user actions.
 */
export class AudioManagerController {
  /** @type {AudioLoadState} */
  #loadState = 'loading';
  /** @type {any | null} */
  #state = null;
  /** @type {string | null} */
  #error = null;
  /** @type {string | null} */
  #actionError = null;
  /** @type {string | null} */
  #selectedCue = null;
  /** @type {string | null} */
  #selectedFile = null;
  /** @type {any | null} */
  #fileInfo = null;
  /** @type {string | null} */
  #busyCue = null;

  /** @param {ApplicationClient} client */
  constructor(client) {
    this.client = client;
    this.onChange = null;
  }

  get loadState() { return this.#loadState; }
  get state() { return this.#state; }
  get error() { return this.#error; }
  get actionError() { return this.#actionError; }
  get selectedCue() { return this.#selectedCue; }
  get selectedFile() { return this.#selectedFile; }
  get fileInfo() { return this.#fileInfo; }
  get busyCue() { return this.#busyCue; }

  async load() {
    this.#loadState = 'loading';
    this.#error = null;
    this.#actionError = null;
    this.onChange?.();
    try {
      const { result } = await this.client.invoke('getAudioManagerState');
      this.#state = result ?? null;
      this.#loadState = 'loaded';
      if (this.#selectedCue == null && this.#state?.cues?.length) {
        this.#selectedCue = this.#state.cues[0].cue;
      }
    } catch (err) {
      this.#state = null;
      this.#error = classifyError(err).message;
      this.#loadState = 'error';
    }
    this.onChange?.();
  }

  selectCue(cue) {
    this.#selectedCue = cue;
    this.#selectedFile = null;
    this.#fileInfo = null;
    this.#actionError = null;
    this.onChange?.();
  }

  async inspectFile(filePath) {
    this.#selectedFile = filePath;
    this.#fileInfo = null;
    this.#actionError = null;
    this.onChange?.();
    if (!filePath) return;
    try {
      const { result } = await this.client.invoke('inspectAudioFile', { sourceFilePath: filePath });
      this.#fileInfo = result ?? null;
      if (!this.#fileInfo?.success) {
        this.#actionError = this.#fileInfo?.errorMessage ?? 'Unsupported audio file.';
      }
    } catch (err) {
      this.#actionError = classifyError(err).message;
    }
    this.onChange?.();
  }

  async importSelected() {
    if (!this.#selectedCue || !this.#selectedFile || !this.#fileInfo?.success) return false;
    this.#actionError = null;
    this.#busyCue = this.#selectedCue;
    this.onChange?.();
    try {
      const { result } = await this.client.invoke('importAudioReplacement', {
        cue: this.#selectedCue,
        sourceFilePath: this.#selectedFile
      });
      if (!result?.success) {
        this.#actionError = result?.errorMessage ?? 'Failed to import the music.';
        return false;
      }
      this.#state = result.state ?? this.#state;
      this.#selectedFile = null;
      this.#fileInfo = null;
      return true;
    } catch (err) {
      this.#actionError = classifyError(err).message;
      return false;
    } finally {
      this.#busyCue = null;
      this.onChange?.();
    }
  }

  async remove(cue) {
    this.#actionError = null;
    this.#busyCue = cue;
    this.onChange?.();
    try {
      const { result } = await this.client.invoke('removeAudioReplacement', { cue });
      if (!result?.success) {
        this.#actionError = result?.errorMessage ?? 'Failed to remove the association.';
        return false;
      }
      this.#state = result.state ?? this.#state;
      return true;
    } catch (err) {
      this.#actionError = classifyError(err).message;
      return false;
    } finally {
      this.#busyCue = null;
      this.onChange?.();
    }
  }

  async setGain(cue, gainDb) {
    this.#actionError = null;
    this.#busyCue = cue;
    this.onChange?.();
    try {
      const { result } = await this.client.invoke('setAudioReplacementGain', { cue, gainDb });
      if (!result?.success) {
        this.#actionError = result?.errorMessage ?? 'Failed to save the gain.';
        return false;
      }
      this.#state = result.state ?? this.#state;
      return true;
    } catch (err) {
      this.#actionError = classifyError(err).message;
      return false;
    } finally {
      this.#busyCue = null;
      this.onChange?.();
    }
  }
}
