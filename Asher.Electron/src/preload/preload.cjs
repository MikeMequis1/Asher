const { contextBridge, ipcRenderer } = require('electron');

contextBridge.exposeInMainWorld('asher', {
  getLogPath: () => ipcRenderer.invoke('asher:get-log-path'),
  log: (level, source, message, data) =>
    ipcRenderer.invoke('asher:log', { level, source, message, data }),
  getHostStatus: () => ipcRenderer.invoke('host:get-status'),
  startHost: () => ipcRenderer.invoke('host:start'),
  invoke: (method, params, options) =>
    ipcRenderer.invoke('asher:invoke', {
      method,
      params,
      trackProgress: options?.trackProgress ?? false,
      allowFailure: options?.allowFailure ?? false
    }),
  onOperationStarted: (callback) => {
    const listener = (_event, data) => callback(data);
    ipcRenderer.on('asher:operation-started', listener);
    return () => ipcRenderer.removeListener('asher:operation-started', listener);
  },
  onHostStatusChanged: (callback) => {
    const listener = (_event, status) => callback(status);
    ipcRenderer.on('host:status-changed', listener);
    return () => ipcRenderer.removeListener('host:status-changed', listener);
  },
  onProgress: (callback) => {
    const listener = (_event, data) => callback(data);
    ipcRenderer.on('asher:progress', listener);
    return () => ipcRenderer.removeListener('asher:progress', listener);
  },
  openStagingFolder: (stagingId) => ipcRenderer.invoke('staging:open-folder', stagingId),
  openInstallationFolder: (installationId) =>
    ipcRenderer.invoke('installation:open-folder', installationId),
  pickFolder: () => ipcRenderer.invoke('dialog:pick-folder'),
  pickFile: () => ipcRenderer.invoke('dialog:pick-file'),
  pickAudioFile: () => ipcRenderer.invoke('dialog:pick-audio-file'),
  relocateLogs: () => ipcRenderer.invoke('asher:relocate-logs'),
  getAppVersion: () => ipcRenderer.invoke('app:get-version'),
  checkForUpdates: (options) => ipcRenderer.invoke('updater:check', options),
  downloadAndApplyUpdate: (params) => ipcRenderer.invoke('updater:download-and-apply', params),
  runPreflight: () => ipcRenderer.invoke('preflight:check'),
  installComponents: (components) => ipcRenderer.invoke('preflight:install', components),
  onPreflightProgress: (callback) => {
    const listener = (_event, data) => callback(data);
    ipcRenderer.on('preflight:progress', listener);
    return () => ipcRenderer.removeListener('preflight:progress', listener);
  },
  openReleasePage: (url) => ipcRenderer.invoke('updater:open-release', url),
  onUpdaterStatus: (callback) => {
    const listener = (_event, data) => callback(data);
    ipcRenderer.on('updater:status', listener);
    return () => ipcRenderer.removeListener('updater:status', listener);
  },
  minimizeWindow: () => ipcRenderer.invoke('window:minimize'),
  quitApp: () => ipcRenderer.invoke('app:quit'),
  scheduleCompleteCleanup: () => ipcRenderer.invoke('app:schedule-complete-cleanup'),
  runEmergencyUninstall: (gameFolderPath) =>
    ipcRenderer.invoke('app:run-emergency-uninstall', gameFolderPath)
});

