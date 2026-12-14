import { spawn } from 'node:child_process';
import { EventEmitter } from 'node:events';
import { writeDiagnosticLog } from './diagnostic-logger.js';
import { JsonlClient } from './jsonl-client.js';
import { resolveHostPath } from './resolve-host-path.js';

/** @typedef {'stopped' | 'starting' | 'ready' | 'error' | 'terminated'} HostStatus */

const READY_TIMEOUT_MS = 30_000;

export class HostManager extends EventEmitter {
  /** @type {HostStatus} */
  #status = 'stopped';
  /** @type {string | null} */
  #statusMessage = null;
  /** @type {import('node:child_process').ChildProcess | null} */
  #process = null;
  /** @type {JsonlClient | null} */
  #client = null;
  #hostPath = null;
  /** @type {Promise<void> | null} */
  #startPromise = null;
  #spawn = spawn;
  #resolveHost = resolveHostPath;
  #readyTimeoutMs = READY_TIMEOUT_MS;
  #shutdownTimeoutMs = 2000;
  #killTimeoutMs = 5000;

  constructor(options = {}) {
    super();
    this.#spawn = options.spawnProcess ?? spawn;
    this.#resolveHost = options.resolveHost ?? resolveHostPath;
    this.#readyTimeoutMs = options.readyTimeoutMs ?? READY_TIMEOUT_MS;
    this.#shutdownTimeoutMs = options.shutdownTimeoutMs ?? 2000;
    this.#killTimeoutMs = options.killTimeoutMs ?? 5000;
  }

  get status() {
    return this.#status;
  }

  get statusMessage() {
    return this.#statusMessage;
  }

  get client() {
    return this.#client;
  }

  get hostPath() {
    return this.#hostPath;
  }

  #setStatus(status, message = null) {
    this.#status = status;
    this.#statusMessage = message;
    writeDiagnosticLog('info', 'host', `status ${status}`, message ? { message } : undefined);
    this.emit('status-changed', { status, message });
  }

  async start() {
    if (this.#status === 'ready') {
      return;
    }

    if (this.#startPromise) {
      return this.#startPromise;
    }

    this.#startPromise = this.#startInternal();

    try {
      await this.#startPromise;
    } catch (err) {
      this.#startPromise = null;
      throw err;
    }
  }

  #startInternal() {
    this.#setStatus('starting', 'Launching Asher.Host...');

    try {
      this.#hostPath = this.#resolveHost();
    } catch (err) {
      this.#setStatus('error', err.message);
      return Promise.reject(err);
    }

    return new Promise((resolve, reject) => {
      let settled = false;
      const resolveOnce = () => {
        if (!settled) {
          settled = true;
          resolve();
        }
      };
      const rejectOnce = (err) => {
        if (!settled) {
          settled = true;
          reject(err);
        }
      };

      const child = this.#spawn(this.#hostPath, ['--jsonl'], {
        stdio: ['pipe', 'pipe', 'pipe'],
        windowsHide: true
      });

      this.#process = child;

      const client = new JsonlClient();
      this.#client = client;

      child.stderr.on('data', (chunk) => {
        const text = chunk.toString('utf8').trim();
        if (text) {
          writeDiagnosticLog('warn', 'host', text);
        }
      });

      client.attach(child.stdin, child.stdout);

      const readyTimeout = setTimeout(() => {
        this.#startPromise = null;
        this.#setStatus('error', 'Host did not emit ready event within timeout');
        this.stop({ force: true });
        rejectOnce(new Error('Host ready timeout'));
      }, this.#readyTimeoutMs);

      client.once('ready', () => {
        clearTimeout(readyTimeout);
        this.#setStatus('ready', 'Connected to Asher.Host');
        resolveOnce();
      });

      client.once('closed', () => {
        if (this.#status !== 'stopped') {
          this.#setStatus('terminated', 'Host process exited unexpectedly');
        }
      });

      child.on('error', (err) => {
        clearTimeout(readyTimeout);
        this.#startPromise = null;
        this.#setStatus('error', `Failed to start host: ${err.message}`);
        rejectOnce(err);
      });

      child.on('exit', (code, signal) => {
        clearTimeout(readyTimeout);
        this.#startPromise = null;
        const detail = signal ? `signal ${signal}` : `exit code ${code}`;
        rejectOnce(new Error(`Host exited before ready (${detail})`));
        if (this.#status !== 'stopped') {
          writeDiagnosticLog('warn', 'host', 'process exited', { detail, status: this.#status });
          this.#setStatus('terminated', `Host process ended (${detail})`);
        }
        this.#process = null;
        this.#client = null;
      });
    });
  }

  /**
   * @param {{ force?: boolean }} [options]
   */
  async stop(options = {}) {
    const { force = false } = options;

    if (!this.#process) {
      this.#setStatus('stopped');
      return;
    }

    if (!force && this.#client?.isReady) {
      let timeout;
      try {
        await Promise.race([
          this.#client.shutdown().catch(() => {}),
          new Promise((resolve) => {
            timeout = setTimeout(resolve, this.#shutdownTimeoutMs);
          })
        ]);
      } finally {
        clearTimeout(timeout);
      }
    }

    if (this.#process.stdin && !this.#process.stdin.destroyed) {
      this.#process.stdin.end();
    }

    await new Promise((resolve) => {
      const proc = this.#process;
      if (!proc) {
        resolve();
        return;
      }

      const killTimer = setTimeout(() => {
        if (!proc.killed) {
          proc.kill();
        }
      }, this.#killTimeoutMs);

      proc.once('exit', () => {
        clearTimeout(killTimer);
        resolve();
      });
    });

    this.#process = null;
    this.#client = null;
    this.#startPromise = null;
    this.#setStatus('stopped');
  }
}
