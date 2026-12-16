import { spawn } from 'node:child_process';
import { EventEmitter } from 'node:events';
import { writeDiagnosticLog } from './diagnostic-logger.js';
import { JsonlClient } from './jsonl-client.js';
import { resolveHostPath } from './resolve-host-path.js';

/** @typedef {'stopped' | 'starting' | 'ready' | 'error' | 'terminated'} HostStatus */

const READY_TIMEOUT_MS = 30_000;

/**
 * Extract an explicit host data directory from application arguments. Returns null when absent,
 * or an empty string when the switch is present without a usable value (the Host rejects it).
 * @param {string[]} argv
 * @returns {string | null}
 */
export function resolveHostDataDir(argv = process.argv.slice(1)) {
  let result = null;
  for (let i = 0; i < argv.length; i += 1) {
    const arg = String(argv[i] ?? '');
    if (arg === '--data-dir') {
      const value = argv[i + 1];
      if (typeof value !== 'string' || value.length === 0 || value.startsWith('--')) {
        return '';
      }
      result = value;
      i += 1;
      continue;
    }
    if (arg.startsWith('--data-dir=')) {
      const value = arg.slice('--data-dir='.length);
      if (!value) return '';
      result = value;
    }
  }
  return result;
}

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
  #requestTimeoutMs = 120_000;
  #readyTimedOut = false;
  #stopping = false;
  /** @type {string | null} */
  #dataDir = null;
  /** @type {string[]} */
  #lastStartArgs = [];

  constructor(options = {}) {
    super();
    this.#spawn = options.spawnProcess ?? spawn;
    this.#resolveHost = options.resolveHost ?? resolveHostPath;
    this.#readyTimeoutMs = options.readyTimeoutMs ?? READY_TIMEOUT_MS;
    this.#shutdownTimeoutMs = options.shutdownTimeoutMs ?? 2000;
    this.#killTimeoutMs = options.killTimeoutMs ?? 5000;
    this.#requestTimeoutMs = options.requestTimeoutMs ?? 120_000;
    this.#dataDir = options.dataDir === undefined || options.dataDir === null
      ? null
      : String(options.dataDir);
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

  get dataDir() {
    return this.#dataDir;
  }

  get lastStartArgs() {
    return [...this.#lastStartArgs];
  }

  #hostArgs() {
    const args = ['--jsonl'];
    if (this.#dataDir !== null) {
      args.push('--data-dir', this.#dataDir);
    }
    return args;
  }

  #setStatus(status, message = null) {
    if (this.#readyTimedOut && (status === 'stopped' || status === 'terminated')) {
      return;
    }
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
    this.#readyTimedOut = false;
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

      this.#lastStartArgs = this.#hostArgs();
      writeDiagnosticLog('info', 'host', 'launching host process', {
        hostPath: this.#hostPath,
        args: this.#lastStartArgs,
        isolated: this.#dataDir !== null
      });
      const child = this.#spawn(this.#hostPath, this.#lastStartArgs, {
        stdio: ['pipe', 'pipe', 'pipe'],
        windowsHide: true
      });

      this.#process = child;
      let stderrTail = '';
      let becameReady = false;

      const client = new JsonlClient({ defaultTimeoutMs: this.#requestTimeoutMs });
      this.#client = client;

      client.on('protocol-error', (payload) => {
        writeDiagnosticLog('error', 'host', 'protocol error', {
          message: payload?.message ?? 'unknown protocol error',
          line: typeof payload?.line === 'string' ? payload.line.slice(0, 500) : undefined
        });
      });
      client.on('orphan-response', (message) => {
        writeDiagnosticLog('warn', 'host', 'orphan response ignored', {
          requestId: message?.requestId ?? null,
          success: message?.success
        });
      });

      child.stderr.on('data', (chunk) => {
        const text = chunk.toString('utf8').trim();
        if (text) {
          stderrTail = `${stderrTail}\n${text}`.trim().slice(-1000);
          writeDiagnosticLog('warn', 'host', text);
        }
      });

      client.attach(child.stdin, child.stdout);

      const readyTimeout = setTimeout(() => {
        this.#startPromise = null;
        this.#readyTimedOut = true;
        this.#setStatus('error', 'Host did not emit ready event within timeout');
        void this.stop({ force: true }).finally(() => {
          this.#readyTimedOut = false;
        });
        rejectOnce(new Error('Host ready timeout'));
      }, this.#readyTimeoutMs);

      client.once('ready', () => {
        clearTimeout(readyTimeout);
        if (this.#readyTimedOut) {
          return;
        }
        becameReady = true;
        this.#setStatus('ready', 'Connected to Asher.Host');
        resolveOnce();
      });

      client.once('closed', () => {
        if (!this.#stopping && this.#status !== 'stopped') {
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
        const detailWithStderr = stderrTail ? `${detail}: ${stderrTail}` : detail;
        const failedDuringStart = !becameReady;
        rejectOnce(new Error(`Host exited before ready (${detailWithStderr})`));
        if (!this.#stopping && this.#status !== 'stopped') {
          writeDiagnosticLog('warn', 'host', 'process exited', { detail, status: this.#status });
          this.#setStatus(
            failedDuringStart ? 'error' : 'terminated',
            failedDuringStart
              ? `Host failed to start (${detailWithStderr})`
              : `Host process ended (${detailWithStderr})`
          );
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

    this.#stopping = true;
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
    this.#stopping = false;
    this.#setStatus('stopped');
  }
}
