import { app, BrowserWindow, dialog, ipcMain, Menu, shell } from 'electron';
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import {
  getDiagnosticLogPath,
  initDiagnosticLogger,
  relocateDiagnosticLogger,
  writeDiagnosticLog
} from './diagnostic-logger.js';
import { HostManager, resolveHostDataDir } from './host-manager.js';
import {
  checkForUpdates,
  downloadAndApplyUpdate,
  initAutoUpdater,
  openReleasePage
} from './auto-updater.js';
import { installMissingComponents, runEnvironmentPreflight } from './environment-preflight.js';
import { resolveEmergencyTarget } from './emergency-uninstall.js';
import { schedulePathCleanup } from './post-quit-helper.js';

const EMERGENCY_UNINSTALL_CMD = 'Uninstall-Asher.cmd';

const __dirname = path.dirname(fileURLToPath(import.meta.url));

/** @type {BrowserWindow | null} */
let mainWindow = null;
const hostDataDir = resolveHostDataDir(process.argv.slice(1));
const hostManager = new HostManager({ dataDir: hostDataDir });

// An explicit --data-dir is an isolation boundary for the whole manager, including Electron's
// Chromium userData/cache/log directory.
if (hostDataDir && fs.existsSync(hostDataDir)) {
  const isolatedUserData = path.join(path.resolve(hostDataDir), 'electron-user-data');
  fs.mkdirSync(isolatedUserData, { recursive: true });
  app.setPath('userData', isolatedUserData);
}

function broadcast(channel, payload) {
  if (mainWindow && !mainWindow.isDestroyed()) {
    mainWindow.webContents.send(channel, payload);
    return true;
  }

  writeDiagnosticLog('warn', 'main', `broadcast skipped: ${channel}`);
  return false;
}

function broadcastHostStatus() {
  broadcast('host:status-changed', {
    status: hostManager.status,
    message: hostManager.statusMessage
  });
}

const LOG_RELOCATE_METHODS = new Set([
  'saveSettings',
  'markInstalled',
  'markUninstalled',
  'addInstallation',
  'removeInstallation',
  'setActiveInstallation',
  'uninstall'
]);

async function relocateLogsFromHost() {
  const client = hostManager.client;
  if (!client || hostManager.status !== 'ready') {
    return getDiagnosticLogPath();
  }

  try {
    const result = await client.request('getManagerLogDirectory');
    const logsDirectory = typeof result?.logsDirectory === 'string'
      ? result.logsDirectory.trim()
      : '';
    return relocateDiagnosticLogger(logsDirectory);
  } catch (err) {
    writeDiagnosticLog('warn', 'main', 'manager log directory unavailable', {
      error: err instanceof Error ? err.message : String(err)
    });
    return getDiagnosticLogPath();
  }
}

function createWindow() {
  const preloadPath = path.join(__dirname, '..', 'preload', 'preload.cjs');

  mainWindow = new BrowserWindow({
    width: 720,
    height: 640,
    minWidth: 1000,
    minHeight: 700,
    autoHideMenuBar: true,
    show: false,
    backgroundColor: '#0d1117',
    webPreferences: {
      preload: preloadPath,
      contextIsolation: true,
      nodeIntegration: false,
      sandbox: true
    }
  });

  mainWindow.webContents.on('did-finish-load', () => {
    broadcastHostStatus();
  });

  mainWindow.webContents.on('did-fail-load', (_event, errorCode, errorDescription, validatedURL) => {
    writeDiagnosticLog('error', 'main', 'renderer failed to load', {
      errorCode,
      errorDescription,
      validatedURL
    });
  });

  mainWindow.webContents.on('preload-error', (_event, preloadPathValue, error) => {
    writeDiagnosticLog('error', 'main', 'preload error', {
      preloadPath: preloadPathValue,
      error: error?.message ?? String(error)
    });
  });

  const indexPath = path.join(__dirname, '..', 'renderer', 'index.html');
  mainWindow.loadFile(indexPath);

  mainWindow.once('ready-to-show', () => {
    if (mainWindow && !mainWindow.isDestroyed()) {
      mainWindow.show();
    }
  });
}

hostManager.on('status-changed', () => {
  broadcastHostStatus();
});

ipcMain.handle('asher:get-log-path', () => getDiagnosticLogPath());

ipcMain.handle('app:get-version', () => app.getVersion());

ipcMain.handle('preflight:check', () => runEnvironmentPreflight());

ipcMain.handle('preflight:install', async (_event, components) => {
  const result = await installMissingComponents(components, (progress) => {
    broadcast('preflight:progress', progress);
  });
  return result;
});

ipcMain.handle('updater:check', (_event, options) => checkForUpdates(options ?? {}));

ipcMain.handle('updater:download-and-apply', (_event, params) => downloadAndApplyUpdate(params ?? {}));

ipcMain.handle('updater:open-release', (_event, url) => openReleasePage(url));

ipcMain.handle('window:minimize', () => {
  if (mainWindow && !mainWindow.isDestroyed()) {
    mainWindow.minimize();
  }
});

ipcMain.handle('app:quit', () => {
  app.quit();
});

let completeCleanupScheduled = false;
ipcMain.handle('app:schedule-complete-cleanup', () => {
  if (completeCleanupScheduled) {
    return { ok: true, scheduled: true };
  }
  completeCleanupScheduled = true;
  const userData = app.getPath('userData');
  const script = schedulePathCleanup([userData], { label: 'asher-complete-cleanup' });
  writeDiagnosticLog('info', 'uninstall', 'scheduled Electron user data cleanup', {
    userData,
    script: Boolean(script)
  });
  return { ok: Boolean(script), userData };
});

/**
 * Launch the game-folder emergency uninstall helper (Uninstall-Asher.cmd).
 * @param {unknown} _event
 * @param {unknown} gameFolderPath
 */
ipcMain.handle('app:run-emergency-uninstall', async (_event, gameFolderPath) => {
  if (process.platform !== 'win32') {
    writeDiagnosticLog('info', 'uninstall', 'emergency helper unsupported on this platform', {
      platform: process.platform
    });
    return {
      ok: false,
      reason: 'unsupported',
      message: 'Emergency uninstall is only available on Windows.'
    };
  }

  const client = hostManager.client;
  if (!client || hostManager.status !== 'ready') {
    return { ok: false, reason: 'unavailable', message: 'Asher.Host is not ready.' };
  }

  let activeFolder = '';
  try {
    const resolved = await client.request('resolveGameFolderPath');
    activeFolder = typeof resolved?.path === 'string' ? resolved.path : '';
  } catch (err) {
    return {
      ok: false,
      reason: 'error',
      message: err instanceof Error ? err.message : String(err)
    };
  }

  const target = resolveEmergencyTarget(activeFolder);
  if (!target.ok) {
    return { ok: false, reason: target.reason, message: target.message };
  }

  const cmdPath = target.cmdPath;
  if (!fs.existsSync(cmdPath)) {
    writeDiagnosticLog('warn', 'uninstall', 'emergency helper missing', { cmdPath });
    return { ok: false, reason: 'missing', message: `${EMERGENCY_UNINSTALL_CMD} was not found.` };
  }

  try {
    // Stop file logging before the external helper deletes the game AsherLogs folder.
    relocateDiagnosticLogger('');
    // ShellExecute via shell.openPath keeps the console helper alive after this app quits;
    // detached child_process children stay in Electron's Windows job and are terminated.
    const openError = await shell.openPath(cmdPath);
    if (openError) {
      writeDiagnosticLog('error', 'uninstall', 'emergency helper open failed', { cmdPath, openError });
      return { ok: false, reason: 'error', message: openError };
    }

    writeDiagnosticLog('info', 'uninstall', 'emergency helper launched', { cmdPath });
    return { ok: true };
  } catch (err) {
    const message = err instanceof Error ? err.message : String(err);
    writeDiagnosticLog('error', 'uninstall', 'emergency helper launch failed', { cmdPath, message });
    return { ok: false, reason: 'error', message };
  }
});

ipcMain.handle('asher:relocate-logs', () => relocateLogsFromHost());

ipcMain.handle('asher:log', (_event, { level, source, message, data }) => {
  const normalizedLevel = level === 'error' || level === 'warn' ? level : 'info';
  writeDiagnosticLog(normalizedLevel, source ?? 'renderer', message, data);
});

ipcMain.handle('host:get-status', () => ({
  status: hostManager.status,
  message: hostManager.statusMessage,
  hostPath: hostManager.hostPath
}));

ipcMain.handle('host:start', async () => {
  if (hostManager.status === 'ready') {
    await relocateLogsFromHost();
    return { status: hostManager.status, message: hostManager.statusMessage };
  }

  try {
    await hostManager.start();
    await relocateLogsFromHost();
    return { status: hostManager.status, message: hostManager.statusMessage };
  } catch (err) {
    const message = err instanceof Error ? err.message : 'Failed to start host';
    writeDiagnosticLog('error', 'host', 'start failed', { message });
    return { status: hostManager.status, message };
  }
});

ipcMain.handle('installation:open-folder', async (_event, installationId) => {
  const client = hostManager.client;
  if (!client || hostManager.status !== 'ready') {
    return { success: false, errorMessage: 'Asher.Host is not ready.' };
  }
  if (typeof installationId !== 'string' || installationId.trim().length === 0) {
    return { success: false, errorMessage: 'An installation id is required.' };
  }
  try {
    const installations = await client.request('listInstallations');
    const installation = Array.isArray(installations)
      ? installations.find((entry) => entry?.id === installationId)
      : null;
    if (!installation?.asherInstalled) {
      return { success: false, errorMessage: 'Asher is not installed in this installation.' };
    }
    const asherFolder = path.join(installation.path, 'Asher');
    if (!fs.existsSync(asherFolder)) {
      return { success: false, errorMessage: 'The Asher folder does not exist.' };
    }
    const openError = await shell.openPath(asherFolder);
    return openError
      ? { success: false, errorMessage: openError }
      : { success: true, path: asherFolder };
  } catch (err) {
    return { success: false, errorMessage: String(err?.message ?? err) };
  }
});

ipcMain.handle('staging:open-folder', async (_event, stagingId) => {
  const client = hostManager.client;
  if (!client || hostManager.status !== 'ready') {
    return { success: false, errorMessage: 'Asher.Host is not ready.' };
  }
  if (typeof stagingId !== 'string' || stagingId.trim().length === 0) {
    return { success: false, errorMessage: 'A staging profile id is required.' };
  }
  try {
    const resolved = await client.request('resolveStagingFolder', { stagingId });
    if (!resolved?.success) {
      return { success: false, errorMessage: resolved?.errorMessage ?? 'Staging folder is not available.' };
    }
    const openError = await shell.openPath(resolved.path);
    return openError
      ? { success: false, errorMessage: openError }
      : { success: true, path: resolved.path };
  } catch (err) {
    return { success: false, errorMessage: String(err?.message ?? err) };
  }
});

ipcMain.handle('dialog:pick-folder', async () => {
  const result = await dialog.showOpenDialog(mainWindow ?? undefined, {
    title: 'Select Dust: An Elysian Tail installation folder',
    properties: ['openDirectory']
  });

  if (result.canceled || result.filePaths.length === 0) {
    return null;
  }

  return result.filePaths[0];
});

ipcMain.handle('dialog:pick-file', async () => {
  const result = await dialog.showOpenDialog(mainWindow ?? undefined, {
    title: 'Select a replacement asset',
    properties: ['openFile'],
    filters: [
      { name: 'Images', extensions: ['png', 'jpg', 'jpeg', 'bmp'] },
      { name: 'All files', extensions: ['*'] }
    ]
  });

  if (result.canceled || result.filePaths.length === 0) {
    return null;
  }

  return result.filePaths[0];
});

ipcMain.handle('dialog:pick-audio-file', async () => {
  const result = await dialog.showOpenDialog(mainWindow ?? undefined, {
    title: 'Select an audio file',
    properties: ['openFile'],
    filters: [
      { name: 'Supported audio', extensions: ['wav', 'mp3', 'm4a', 'aac'] },
      { name: 'All files', extensions: ['*'] }
    ]
  });

  if (result.canceled || result.filePaths.length === 0) {
    return null;
  }

  return result.filePaths[0];
});

ipcMain.handle('asher:invoke', async (_event, { method, params, trackProgress, allowFailure }) => {
  const client = hostManager.client;
  if (!client || hostManager.status !== 'ready') {
    const message = 'Host is not available. Wait for connection or restart the application.';
    writeDiagnosticLog('error', 'ipc', `${method} blocked`, { hostStatus: hostManager.status });
    return { ok: false, error: { code: 'host_unavailable', message, params: null, details: null } };
  }

  /** @type {string | null} */
  let requestId = null;

  try {
    const result = await client.request(method, params, {
      allowFailure: allowFailure ?? false,
      onStarted: (id) => {
        requestId = id;
        broadcast('asher:operation-started', { method, requestId: id });
      },
      onProgress: trackProgress
        ? (progress) => {
            broadcast('asher:progress', { method, requestId, progress });
          }
        : undefined
    });

    if (LOG_RELOCATE_METHODS.has(method)) {
      await relocateLogsFromHost();
    }

    return { ok: true, requestId, result };
  } catch (err) {
    const message = err instanceof Error ? err.message : String(err);
    const code = err instanceof Error && err.code ? err.code : 'application_error';
    const params = err && typeof err === 'object' && err.params ? err.params : null;
    const details = err && typeof err === 'object' && err.details ? err.details : null;
    writeDiagnosticLog('error', 'ipc', `${method} failed`, { requestId, code, error: message });
    // Electron's IPC serialization drops custom Error fields; return a tagged payload so the
    // preload can recreate the error with its code and the renderer can show the real message.
    return { ok: false, error: { code, message, params, details } };
  }
});

app.whenReady().then(() => {
  Menu.setApplicationMenu(null);
  initDiagnosticLogger();
  createWindow();
  initAutoUpdater(broadcast);

  app.on('activate', () => {
    if (BrowserWindow.getAllWindows().length === 0) {
      createWindow();
    }
  });
});

app.on('window-all-closed', () => {
  if (process.platform !== 'darwin') {
    app.quit();
  }
});

app.on('before-quit', async (event) => {
  if (hostManager.status === 'stopped' || hostManager.status === 'terminated') {
    return;
  }

  event.preventDefault();
  await hostManager.stop();
  app.exit(0);
});

