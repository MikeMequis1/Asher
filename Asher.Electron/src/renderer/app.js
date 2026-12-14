import { ApplicationClient } from './application-client.js';
import { ApplicationShell } from './application-shell.js';
import { bindActionBanner, showActionBanner } from './action-banner.js';
import { logDiagnostic, refreshDiagnosticLogFooter } from './diagnostic-log.js';
import { GameSetupController } from './game-setup.js';
import { InstallationController } from './installation-controller.js';
import { InstallationsController } from './installations-controller.js';
import {
  installationActions,
  installationBadges,
  installationTitle
} from './installation-presentation.js';
import { LaunchGameController } from './launch-game.js';
import {
  applyLanguageFromSettings,
  getLanguageOptions,
  onLanguageChange,
  t
} from './localization.js';
import { ModManagerController } from './mod-manager.js';
import {
  formatModDisplayName,
  resolveModCategory,
  resolveModPresentation
} from './mod-presentation.js';
import { registrationState } from './installation-registration.js';
import { ContentPatcherController } from './content-patcher.js';
import { AudioManagerController } from './audio-manager.js';
import { supportsRecoveryHelper } from './platform.js';
import {
  PRESENCE_DEFAULT_SETTINGS,
  composePresencePreview,
  presetFlags,
  resolvePresenceOptions
} from './rich-presence-preview.js';
import { SettingsController } from './settings-controller.js';
import { progressText } from './progress-text.js';
import { audioCueLabel, audioCuePresence } from './dust-regions.js';
import {
  MODULE_FILES,
  activePatchFeatures,
  audioAvailability,
  canImportAudio,
  moduleState,
  presencePreviewVisual
} from './feature-status.js';
import { applyTheme, applyThemeFromSettings } from './theme.js';
import { UninstallationController } from './uninstallation-controller.js';
import { applyDataIcons, iconHtml, NAV_ICONS } from './icons.js';

if (!window.asher) {
  logDiagnostic('error', 'renderer', 'window.asher preload bridge is missing');
}

window.addEventListener('error', (event) => {
  logDiagnostic('error', 'renderer', 'window error', {
    message: event.message,
    filename: event.filename,
    lineno: event.lineno,
    colno: event.colno
  });
});

window.addEventListener('unhandledrejection', (event) => {
  logDiagnostic('error', 'renderer', 'unhandled rejection', {
    reason: event.reason instanceof Error ? event.reason.message : String(event.reason)
  });
});

const client = new ApplicationClient(window.asher);
const shell = new ApplicationShell(client);
const setup = new GameSetupController(client);
const installation = new InstallationController(client);
const installations = new InstallationsController(client);
const uninstallation = new UninstallationController(client);
const manager = new ModManagerController(client);
const contentPatcher = new ContentPatcherController(client);
const audioManager = new AudioManagerController(client);
const launchGame = new LaunchGameController(client);

/** Latest getMods snapshot for availability rendering on non-manager screens. */
let featureMods = null;

async function loadFeatureMods() {
  try {
    const { result } = await client.invoke('getMods');
    featureMods = Array.isArray(result) ? result : [];
  } catch {
    featureMods = null;
  }
  renderSidebar();
}

async function refreshFeatureModules() {
  await loadFeatureMods();
  renderHome();
  renderPatchConfig();
}

function renderModuleStatus(element, moduleLabelKey, state, hintKey) {
  if (!element) return;
  element.hidden = false;
  element.classList.toggle('warning-note', state === 'missing' || state === 'disabled');
  const line = t('moduleStatus.line', {
    module: t(moduleLabelKey),
    status: t(`moduleStatus.${state}`)
  });
  element.textContent = hintKey ? `${line} ${t(hintKey)}` : line;
}

function currentModuleState(fileName) {
  return moduleState(featureMods, fileName);
}

function activeFeatures() {
  return activePatchFeatures(featureMods);
}

const PATCH_TAB_ORDER = ['content', 'audio', 'presence'];
let patchConfigTab = null;

function availablePatchTabs() {
  return activeFeatures().any ? [...PATCH_TAB_ORDER] : [];
}

const settings = new SettingsController(client);

const appShell = document.querySelector('.app-shell');
const sidebar = document.getElementById('sidebar');
const sidebarNav = document.getElementById('sidebar-nav');
const sidebarToggle = document.getElementById('sidebar-toggle');

const pageSubtitle = document.getElementById('page-subtitle');
const hostChip = document.getElementById('host-chip');
const statusMessage = document.getElementById('status-message');
const actionBanner = document.getElementById('notification-host');
bindActionBanner(actionBanner);

const shellLoading = document.getElementById('shell-loading');
const shellLoadingTitle = document.getElementById('shell-loading-title');
const shellLoadingMessage = document.getElementById('shell-loading-message');
const hostErrorPanel = document.getElementById('host-error-panel');
const hostErrorDetail = document.getElementById('host-error-detail');
const retryHostButton = document.getElementById('retry-host');
const appContent = document.getElementById('app-content');

const preflightPanel = document.getElementById('preflight-panel');
const preflightList = document.getElementById('preflight-list');
const preflightProgress = document.getElementById('preflight-progress');
const preflightError = document.getElementById('preflight-error');
const preflightInstallButton = document.getElementById('preflight-install');
const preflightContinueButton = document.getElementById('preflight-continue');
const preflightRetryButton = document.getElementById('preflight-retry');

const welcomeView = document.getElementById('welcome-view');
const welcomeBeginButton = document.getElementById('welcome-begin');

const homeView = document.getElementById('home-view');
const homeLaunchError = document.getElementById('home-launch-error');
const homeActiveInstallation = document.getElementById('home-active-installation');
const homeActiveWarning = document.getElementById('home-active-warning');
const homeActiveWarningText = document.getElementById('home-active-warning-text');
const homeInstallRow = document.getElementById('home-install-row');
const homeInstallActive = document.getElementById('home-install-active');
const homeCardManager = document.getElementById('home-card-manager');
const homeCardPatchConfig = document.getElementById('home-card-patch-config');
const homeCardSettings = document.getElementById('home-card-settings');
const homeCardManagerStatus = document.getElementById('home-card-manager-status');
const homeCardPatchConfigStatus = document.getElementById('home-card-patch-config-status');
const homeCardSettingsStatus = document.getElementById('home-card-settings-status');
const homeCardNewInstallation = document.getElementById('home-card-new-installation');
const homeCardLaunch = document.getElementById('home-card-launch');

const installView = document.getElementById('install-view');
const installIdle = document.getElementById('install-idle');
const beginInstallButton = document.getElementById('begin-install');
const installActive = document.getElementById('install-active');
const installStatus = document.getElementById('install-status');
const installProgress = document.getElementById('install-progress');
const installProgressRing = document.getElementById('install-progress-ring');
const installProgressPct = document.getElementById('install-progress-pct');
const installDetails = document.getElementById('install-details');
const cancelInstallButton = document.getElementById('cancel-install');
const installCompleted = document.getElementById('install-completed');
const installSuccessMessage = document.getElementById('install-success-message');
const installContinueButton = document.getElementById('install-continue');
const installAutoLaunch = document.getElementById('install-auto-launch');
const installFailed = document.getElementById('install-failed');
const installFailureMessage = document.getElementById('install-failure-message');
const installErrorDetails = document.getElementById('install-error-details');
const installErrorDetailsBody = document.getElementById('install-error-details-body');
const retryInstallButton = document.getElementById('retry-install');
const installBackSetupButton = document.getElementById('install-back-setup');
const installCancelled = document.getElementById('install-cancelled');
const installCancelledMessage = document.getElementById('install-cancelled-message');
const retryInstallCancelledButton = document.getElementById('retry-install-cancelled');
const installBackSetupCancelledButton = document.getElementById('install-back-setup-cancelled');

const uninstallView = document.getElementById('uninstall-view');
const uninstallConfirm = document.getElementById('uninstall-confirm');
const confirmUninstallButton = document.getElementById('confirm-uninstall');
const cancelUninstallConfirmButton = document.getElementById('cancel-uninstall-confirm');
const uninstallActive = document.getElementById('uninstall-active');
const uninstallStatus = document.getElementById('uninstall-status');
const uninstallProgress = document.getElementById('uninstall-progress');
const uninstallProgressRing = document.getElementById('uninstall-progress-ring');
const uninstallProgressPct = document.getElementById('uninstall-progress-pct');
const uninstallDetails = document.getElementById('uninstall-details');
const cancelUninstallButton = document.getElementById('cancel-uninstall');
const uninstallCompleted = document.getElementById('uninstall-completed');
const uninstallSuccessMessage = document.getElementById('uninstall-success-message');
const uninstallContinueButton = document.getElementById('uninstall-continue');
const uninstallFailed = document.getElementById('uninstall-failed');
const uninstallFailureMessage = document.getElementById('uninstall-failure-message');
const uninstallErrorDetails = document.getElementById('uninstall-error-details');
const uninstallErrorDetailsBody = document.getElementById('uninstall-error-details-body');
const retryUninstallButton = document.getElementById('retry-uninstall');
const uninstallBackManagerButton = document.getElementById('uninstall-back-manager');
const uninstallCancelled = document.getElementById('uninstall-cancelled');
const uninstallCancelledMessage = document.getElementById('uninstall-cancelled-message');
const retryUninstallCancelledButton = document.getElementById('retry-uninstall-cancelled');
const uninstallBackManagerCancelledButton = document.getElementById('uninstall-back-manager-cancelled');

const setupView = document.getElementById('setup-view');
const setupContextError = document.getElementById('setup-context-error');
const autoDetectButton = document.getElementById('auto-detect');
const browseButton = document.getElementById('browse-folder');
const folderPathInput = document.getElementById('folder-path');
const saveButton = document.getElementById('save-config');
const setupStatus = document.getElementById('setup-status');
const setupError = document.getElementById('setup-error');
const setupRegistration = document.getElementById('setup-registration');

const managerView = document.getElementById('manager-view');
const refreshModsButton = document.getElementById('refresh-mods');
const managerLoading = document.getElementById('manager-loading');
const managerEmpty = document.getElementById('manager-empty');
const managerError = document.getElementById('manager-error');
const managerToggleError = document.getElementById('manager-toggle-error');
const modList = document.getElementById('mod-list');
const optInModulesSection = document.getElementById('optin-modules');
const optInModuleList = document.getElementById('optin-module-list');
const optInModuleError = document.getElementById('optin-module-error');
const managerStats = document.getElementById('manager-stats');
const activeCountEl = document.getElementById('active-count');
const totalCountEl = document.getElementById('total-count');

const patchConfigView = document.getElementById('patch-config-view');
const patchTabs = Array.from(document.querySelectorAll('[data-patch-tab]'));
const patchPanels = Array.from(document.querySelectorAll('[data-patch-panel]'));
const refreshPatchConfigButton = document.getElementById('refresh-patch-config');
const contentTargetInput = document.getElementById('content-target-input');
const contentSourceInput = document.getElementById('content-source-input');
const contentBrowseButton = document.getElementById('content-browse');
const contentAddButton = document.getElementById('content-add');
const contentAddError = document.getElementById('content-add-error');
const replacementLoading = document.getElementById('replacement-loading');
const replacementEmpty = document.getElementById('replacement-empty');
const replacementError = document.getElementById('replacement-error');
const replacementActionError = document.getElementById('replacement-action-error');
const replacementList = document.getElementById('replacement-list');
const replacementStats = document.getElementById('replacement-stats');
const replacementActiveCountEl = document.getElementById('replacement-active-count');
const replacementTotalCountEl = document.getElementById('replacement-total-count');

const audioInstallationEl = document.getElementById('audio-installation');
const audioModuleStateEl = document.getElementById('audio-module-state');
const audioConfigStateEl = document.getElementById('audio-config-state');
const audioConfiguredCountEl = document.getElementById('audio-configured-count');
const audioValidCountEl = document.getElementById('audio-valid-count');
const audioProblemCountEl = document.getElementById('audio-problem-count');
const audioAssetsPathEl = document.getElementById('audio-assets-path');
const audioConfigPathEl = document.getElementById('audio-config-path');
const audioConfigErrorEl = document.getElementById('audio-config-error');
const audioSearchInput = document.getElementById('audio-search');
const audioCueSelect = document.getElementById('audio-cue-select');
const audioGainSlider = document.getElementById('audio-gain-slider');
const audioGainValue = document.getElementById('audio-gain-value');
const audioGainReset = document.getElementById('audio-gain-reset');
const audioLoading = document.getElementById('audio-loading');
const audioError = document.getElementById('audio-error');
const audioSelectedCueEl = document.getElementById('audio-selected-cue');
const audioFileInput = document.getElementById('audio-file-input');
const audioBrowseButton = document.getElementById('audio-browse');
const audioFileInfo = document.getElementById('audio-file-info');
const audioActionError = document.getElementById('audio-action-error');
const audioImportButton = document.getElementById('audio-import');
const audioRemoveButton = document.getElementById('audio-remove');
const audioModuleStatus = document.getElementById('audio-module-status');
const contentModuleStatus = document.getElementById('content-module-status');

// Must match AudioReplacementService / GainMath limits in the C# backend.
const AUDIO_GAIN_MIN_DB = -24;
const AUDIO_GAIN_MAX_DB = 12;
const AUDIO_GAIN_STEP_DB = 0.5;

const replacementEditDialog = document.getElementById('replacement-edit-dialog');
const editTargetInput = document.getElementById('edit-target-input');
const editCurrentFile = document.getElementById('edit-current-file');
const editSourceInput = document.getElementById('edit-source-input');
const editSourceBrowse = document.getElementById('edit-source-browse');
const editEnabled = document.getElementById('edit-enabled');
const editAction = document.getElementById('edit-action');
const editError = document.getElementById('edit-error');
const editCancel = document.getElementById('edit-cancel');
const editSave = document.getElementById('edit-save');

/** @type {string | null} */
let editingReplacementTarget = null;

const settingsView = document.getElementById('settings-view');
const settingsError = document.getElementById('settings-error');
const installationList = document.getElementById('installation-list');
const installationEmpty = document.getElementById('installation-empty');
const installationError = document.getElementById('installation-error');
const installationsScanButton = document.getElementById('installations-scan');
const installationsAddButton = document.getElementById('installations-add');
const settingsLanguage = document.getElementById('settings-language');
const settingsTheme = document.getElementById('settings-theme');
const settingsHostStatus = document.getElementById('settings-host-status');
const settingsUninstallCard = document.getElementById('settings-uninstall-card');
const settingsTotalExclusionButton = document.getElementById('settings-total-exclusion');
const settingsResetButton = document.getElementById('settings-reset');
const settingsAppVersion = document.getElementById('settings-app-version');
const settingsCheckUpdatesButton = document.getElementById('settings-check-updates');
const settingsApplyUpdateButton = document.getElementById('settings-apply-update');
const settingsOpenReleaseButton = document.getElementById('settings-open-release');
const settingsUpdateStatus = document.getElementById('settings-update-status');
const settingsGameLanguageEnabled = document.getElementById('settings-game-language-enabled');
const settingsGameLanguage = document.getElementById('settings-game-language');
const settingsFullscreenShortcutEnabled = document.getElementById('settings-fullscreen-shortcut-enabled');
const settingsFullscreenShortcut = document.getElementById('settings-fullscreen-shortcut');
const settingsRichPresenceEnabled = document.getElementById('settings-rich-presence-enabled');
const settingsPresencePreviewMode = document.getElementById('settings-presence-preview-mode');
const settingsPresencePreviewDetails = document.getElementById('presence-preview-details');
const settingsPresencePreviewState = document.getElementById('presence-preview-state');
const settingsPresencePreviewTimer = document.getElementById('presence-preview-timer');
const settingsPresencePreviewCounter = document.getElementById('presence-preview-counter');
const presenceModuleStatus = document.getElementById('presence-module-status');
const presencePreviewDemoBadge = document.getElementById('presence-preview-demo-badge');
const presencePreviewNote = document.getElementById('presence-preview-note');
const presencePreviewPanel = document.getElementById('presence-preview');
const settingsPresencePresetRadios = Array.from(
  document.querySelectorAll('input[name="presence-preset"]')
);
const settingsPresenceRegion = document.getElementById('settings-presence-region');
const settingsPresenceLevel = document.getElementById('settings-presence-level');
const settingsPresenceProgress = document.getElementById('settings-presence-progress');
const settingsPresenceGold = document.getElementById('settings-presence-gold');
const settingsPresenceQuests = document.getElementById('settings-presence-quests');
const settingsPresenceSaveTime = document.getElementById('settings-presence-save-time');
const settingsPresenceTimer = document.getElementById('settings-presence-timer');
const settingsPresenceReset = document.getElementById('settings-presence-reset');
const settingsShortcutStatus = document.getElementById('settings-shortcut-status');
const settingsShortcutActions = document.getElementById('settings-shortcut-actions');
const settingsShortcutConfirm = document.getElementById('settings-shortcut-confirm');
const settingsShortcutCancel = document.getElementById('settings-shortcut-cancel');

let shortcutEditing = false;
let shortcutCandidate = null;
let shortcutPreviousValue = '';
let shortcutValidationToken = 0;

/** @type {{ status?: string, version?: string, downloadUrl?: string, releaseUrl?: string, canApplyInPlace?: boolean, message?: string } | null} */
let latestUpdateInfo = null;

shell.onChange = renderShell;
setup.onChange = renderSetup;
installation.onChange = renderInstall;
uninstallation.onChange = renderUninstall;
manager.onChange = renderManager;
contentPatcher.onChange = renderPatchConfig;
audioManager.onChange = renderPatchConfig;
launchGame.onChange = renderHome;
settings.onChange = () => {
  renderSettings();
  renderPatchConfig();
};
installations.onChange = renderSettings;

onLanguageChange(() => {
  applyLocalizedText();
  renderShell();
  updatePresencePreview();
});

function applyLocalizedText() {
  document.querySelectorAll('[data-i18n]').forEach((el) => {
    const key = el.getAttribute('data-i18n');
    if (key) {
      el.textContent = t(key);
    }
  });

  document.querySelectorAll('[data-i18n-placeholder]').forEach((el) => {
    const key = el.getAttribute('data-i18n-placeholder');
    if (key) {
      el.setAttribute('placeholder', t(key));
    }
  });

  document.querySelectorAll('[data-i18n-aria]').forEach((el) => {
    const key = el.getAttribute('data-i18n-aria');
    if (key) {
      el.setAttribute('aria-label', t(key));
    }
  });

  document.querySelectorAll('[data-i18n-title]').forEach((el) => {
    const key = el.getAttribute('data-i18n-title');
    if (key) {
      el.setAttribute('title', t(key));
    }
  });

  populateLanguageSelect();
  updateWindowTitle();
}

function updateWindowTitle() {
  if (!shell.isApplicationReady) {
    document.title = t('app.title');
    return;
  }

  document.title = shell.isManagerMode ? t('app.title.manager') : t('app.title.install');
}

/**
 * Localized progress line. The host sends a stable code; the renderer owns the wording.
 * Unknown codes fall back to the host message, then to the generic label.
 * @param {{code?: string, params?: Record<string, string>, message?: string} | null | undefined} progress
 * @param {string} fallbackKey
 */
function progressLine(progress, fallbackKey) {
  return progressText(t, progress, fallbackKey);
}

/** @param {SVGPathElement | null} ring @param {HTMLElement | null} label @param {number} percentage */
function setProgressRing(ring, label, percentage) {
  const clamped = Math.max(0, Math.min(100, Number(percentage) || 0));
  if (ring) {
    ring.setAttribute('stroke-dasharray', `${clamped}, 100`);
  }
  if (label) {
    label.textContent = `${Math.round(clamped)}%`;
  }
}

function populateLanguageSelect() {
  const selected = settingsLanguage.value || settings.draft?.language || 'en-US';
  settingsLanguage.innerHTML = '';
  for (const option of getLanguageOptions()) {
    const el = document.createElement('option');
    el.value = option.value;
    el.textContent = option.label;
    settingsLanguage.appendChild(el);
  }
  settingsLanguage.value = selected;
}

function getInstallWizardStep() {
  if (shell.screen === 'install') {
    if (installation.state === 'completed') {
      return 'complete';
    }
    return 'installing';
  }

  if (shell.screen === 'setup') {
    return 'gameDetection';
  }

  return 'welcome';
}

function renderSidebar() {
  const showNav = shell.isApplicationReady;
  sidebarNav.hidden = !showNav;
  appShell.classList.toggle('sidebar-collapsed', shell.sidebarCollapsed);

  if (!showNav) {
    sidebarNav.innerHTML = '';
    return;
  }

  const features = activeFeatures();
  const items = shell.isManagerMode
    ? [
        { id: 'home', label: t('nav.home'), icon: NAV_ICONS.home, screen: 'home', enabled: shell.canShowHome },
        {
          id: 'manager',
          label: t('nav.patchManager'),
          icon: NAV_ICONS.manager,
          screen: 'manager',
          enabled: shell.canShowManager
        },
        ...(features.any
          ? [
              {
                id: 'patchConfig',
                label: t('nav.patchConfig'),
                icon: NAV_ICONS.contentPatcher,
                screen: 'patchConfig',
                enabled: shell.canShowManager
              }
            ]
          : []),
        { id: 'settings', label: t('nav.settings'), icon: NAV_ICONS.settings, screen: 'settings', enabled: true }
      ]
    : [
        { id: 'welcome', label: t('nav.welcome'), icon: NAV_ICONS.welcome, screen: 'welcome', step: 'welcome' },
        {
          id: 'gameDetection',
          label: t('nav.gameDetection'),
          icon: NAV_ICONS.gameDetection,
          screen: 'setup',
          step: 'gameDetection'
        },
        {
          id: 'installing',
          label: t('nav.installing'),
          icon: NAV_ICONS.installing,
          screen: 'install',
          step: 'installing'
        },
        {
          id: 'complete',
          label: t('nav.complete'),
          icon: NAV_ICONS.complete,
          screen: 'install',
          step: 'complete'
        }
      ];

  const currentStep = getInstallWizardStep();
  const reached = {
    welcome: true,
    gameDetection: ['gameDetection', 'installing', 'complete'].includes(currentStep),
    installing: ['installing', 'complete'].includes(currentStep),
    complete: currentStep === 'complete'
  };

  sidebarNav.innerHTML = '';

  for (const item of items) {
    const button = document.createElement('button');
    button.type = 'button';
    button.className = 'sidebar-nav-item';
    button.dataset.screen = item.screen;

    const isActive = shell.isManagerMode
      ? shell.screen === item.screen
      : item.step === currentStep;

    const isEnabled = shell.isManagerMode
      ? item.enabled !== false
      : Boolean(item.step && reached[item.step]);

    button.classList.toggle('active', isActive);
    button.disabled = !isEnabled;
    // The label span is hidden while the sidebar is collapsed, so keep the name on the button.
    button.setAttribute('aria-label', item.label);
    if (isActive) {
      button.setAttribute('aria-current', 'page');
    }
    button.innerHTML = `${iconHtml(item.icon, 'sidebar-nav-icon')}<span class="sidebar-nav-label">${item.label}</span>`;

    button.addEventListener('click', () => {
      shell.navigateTo(/** @type {import('./application-shell.js').AppScreen} */ (item.screen));
    });

    sidebarNav.appendChild(button);
  }
}

async function runInstall() {
  logDiagnostic('info', 'install', 'runInstall start', {
    screen: shell.screen,
    installState: installation.state,
    shellMode: shell.applicationState?.mode
  });

  await shell.refreshApplicationState();

  const appState = shell.applicationState;
  const folder = appState?.folder ?? null;
  const savedPath =
    appState?.settings?.gameFolderPath?.trim() ||
    folder?.path ||
    '';

  if (!savedPath) {
    logDiagnostic('warn', 'install', 'runInstall aborted — no game path');
    return;
  }

  logDiagnostic('info', 'install', 'runInstall preflight', {
    path: savedPath,
    folderValid: folder?.isValid,
    hostReportsInstalled: appState?.mode === 'manager',
    shellMode: appState?.mode,
    settingsIsInstalled: appState?.settings?.isInstalled
  });

  if (!folder?.isValid) {
    // Never leave the install screen idle and silent: explain and send the user back to Setup.
    logDiagnostic('warn', 'install', 'runInstall aborted — invalid folder from host');
    showActionBanner('error', t('install.invalidFolder'));
    await shell.navigateTo('setup');
    return;
  }

  const outcome = await installation.startInstall(folder);
  await shell.handleInstallComplete(outcome);

  logDiagnostic('info', 'install', 'runInstall finished', { outcome });

  if (outcome === 'completed') {
    showActionBanner('success', t('action.installSuccess'));
  } else if (outcome === 'failed') {
    showActionBanner('error', t('action.installFailed'), {
      details: installation.errorDetails || installation.errorMessage
    });
  }
}

async function runUninstall() {
  logDiagnostic('info', 'uninstall', 'runUninstall start', {
    screen: shell.screen,
    uninstallState: uninstallation.state,
    shellMode: shell.applicationState?.mode
  });

  await shell.refreshApplicationState();

  const appState = shell.applicationState;
  const gameFolderPath = appState?.folder?.path ?? appState?.settings?.gameFolderPath ?? '';

  logDiagnostic('info', 'uninstall', 'runUninstall preflight', {
    path: gameFolderPath,
    canUninstall: appState?.canUninstall,
    hostReportsInstalled: appState?.mode === 'manager',
    settingsIsInstalled: appState?.settings?.isInstalled
  });

  const outcome = await uninstallation.startUninstall(
    gameFolderPath,
    appState?.canUninstall ?? false
  );
  await shell.handleUninstallComplete(outcome);

  logDiagnostic('info', 'uninstall', 'runUninstall finished', { outcome });
  await refreshDiagnosticLogFooter(client);

  if (outcome === 'completed') {
    showActionBanner('success', t('action.uninstallSuccess'));
  } else if (outcome === 'failed') {
    showActionBanner('error', t('action.uninstallFailed'), {
      details: uninstallation.errorDetails || uninstallation.errorMessage
    });
  }
}

shell.onEnterScreen = async (screen) => {
  if (screen === 'home') {
    // Card states need the same availability data the feature screens use.
    await loadFeatureMods();
    if (shell.isHostReady && shell.canShowManager) {
      await contentPatcher.loadReplacements();
      await audioManager.load();
    }
    renderHome();
    return;
  }

  if (screen === 'manager') {
    await manager.loadMods();
    if (!shell.canShowManager) {
      await shell.handleConfigurationLost(t('setup.configurationLost'));
    }
    return;
  }

  if (screen === 'patchConfig') {
    await loadFeatureMods();
    if (!activeFeatures().any) {
      await shell.navigateTo('home');
      return;
    }
    await contentPatcher.loadReplacements();
    await audioManager.load();
    await settings.loadFromHost({ keepStatus: settings.state === 'saved' });
    syncSettingsForm();
    renderPatchConfig();
    if (!shell.canShowManager) {
      await shell.handleConfigurationLost(t('setup.configurationLost'));
    }
    return;
  }

  if (screen === 'settings') {
    await loadFeatureMods();
    await settings.loadFromHost({ keepStatus: settings.state === 'saved' });
    await installations.load();
    syncSettingsForm();
    applyThemeFromSettings(settings.draft);
    await loadSettingsAppVersion();
    await refreshDiagnosticLogFooter(client);
    return;
  }

  if (screen === 'setup') {
    await prepareGameDetectionScreen();
    return;
  }

  if (screen === 'install' && installation.state === 'idle') {
    await runInstall();
    return;
  }

  if (screen === 'uninstall' && uninstallation.state === 'idle') {
    uninstallation.requestConfirmation();
  }
};

async function prepareGameDetectionScreen() {
  const existingPath =
    setup.validatedFolder?.path ||
    shell.applicationState?.folder?.path ||
    shell.applicationState?.settings?.gameFolderPath ||
    '';

  if (existingPath) {
    folderPathInput.value = existingPath;
    if (setup.state === 'idle' || setup.state === 'invalid' || setup.state === 'error') {
      await setup.validatePath(existingPath);
    }
    return;
  }

  if (setup.state === 'idle' && !folderPathInput.value.trim()) {
    await setup.autoDetect();
  }
}

function renderShell() {
  applyAppearanceFromShell();
  applyLocalizedText();
  renderHostStatus();
  renderShellPhase();
  renderSidebar();
  renderHome();
  renderSetup();
  renderInstall();
  renderUninstall();
  renderManager(true);
  renderPatchConfig();
  renderSettings();
}

/** @type {string | null} */
let lastAppliedAppearanceKey = null;

function applyAppearanceFromShell() {
  const settings = shell.applicationState?.settings;
  if (!settings || shell.phase !== 'ready') {
    return;
  }

  const key = `${normalizeAppearanceValue(settings.theme)}|${normalizeAppearanceValue(settings.language)}`;
  if (key === lastAppliedAppearanceKey) {
    return;
  }

  lastAppliedAppearanceKey = key;
  applyLanguageFromSettings(settings);
  applyThemeFromSettings(settings);
}

function normalizeAppearanceValue(value) {
  return String(value ?? '').trim().toLowerCase();
}

/** @type {boolean} */
let preflightInstalling = false;

function renderPreflight() {
  const result = shell.preflight;
  if (!result) {
    return;
  }

  preflightList.innerHTML = '';
  for (const component of result.missing) {
    const item = document.createElement('li');
    item.className = 'preflight-item';

    const title = document.createElement('div');
    title.className = 'preflight-item-title';
    title.textContent = component.label;

    const reason = document.createElement('div');
    reason.className = 'preflight-item-reason';
    reason.textContent = component.reason;

    const packages = document.createElement('code');
    packages.className = 'preflight-item-packages';
    packages.textContent = component.packages.join(', ');

    item.append(title, reason, packages);
    preflightList.appendChild(item);
  }

  const canAutoInstall = result.canAutoInstall && !preflightInstalling;

  preflightInstallButton.hidden = !canAutoInstall;
  preflightInstallButton.disabled = preflightInstalling;
  preflightContinueButton.hidden = !result.canAutoInstall;
  preflightContinueButton.disabled = preflightInstalling;
  preflightRetryButton.hidden = result.canAutoInstall;
  preflightRetryButton.disabled = preflightInstalling;
  preflightProgress.hidden = !preflightInstalling;

  if (!result.canAutoInstall) {
    preflightError.hidden = false;
    preflightError.textContent = t('preflight.manual');
  }
}

async function runPreflightInstall() {
  const result = shell.preflight;
  if (!result?.missing?.length) {
    return;
  }

  preflightInstalling = true;
  preflightError.hidden = true;
  preflightProgress.hidden = false;
  preflightProgress.textContent = t('preflight.installing');
  renderPreflight();

  const outcome = await client.installComponents(result.missing);

  preflightInstalling = false;

  if (!outcome?.ok) {
    preflightError.hidden = false;
    preflightError.textContent =
      (outcome?.message || t('preflight.installFailed')) +
      (outcome?.details ? `\n${outcome.details}` : '');
    renderPreflight();
    return;
  }

  await shell.retryPreflight();
  renderShell();
}

function renderHostStatus() {
  const { status } = shell.hostStatus;
  const isReady = status === 'ready';

  hostChip.classList.toggle('host-chip-hidden', isReady);
  const labels = {
    starting: t('host.starting'),
    error: t('host.error'),
    terminated: t('host.terminated'),
    stopped: t('host.stopped')
  };
  // The chip stays in the app language; the technical reason lives on the host-error panel.
  statusMessage.textContent = isReady ? '' : labels[status] ?? t('host.notConnected');
}

function renderShellPhase() {
  const { phase } = shell;

  shellLoading.hidden = phase === 'ready' || phase === 'host-error' || phase === 'preflight';
  hostErrorPanel.hidden = phase !== 'host-error';
  preflightPanel.hidden = phase !== 'preflight';
  appContent.hidden = phase !== 'ready';

  if (phase === 'booting' || phase === 'connecting') {
    shellLoadingTitle.textContent = t('shell.starting');
    shellLoadingMessage.textContent = t('shell.connecting');
    pageSubtitle.textContent = t('app.subtitle.connecting');
  } else if (phase === 'loading-app') {
    shellLoadingTitle.textContent = t('shell.loading');
    shellLoadingMessage.textContent = t('shell.loadingConfig');
    pageSubtitle.textContent = t('app.subtitle.loading');
  } else if (phase === 'preflight') {
    pageSubtitle.textContent = t('preflight.subtitle');
    renderPreflight();
  } else if (phase === 'host-error') {
    // Headline is static and localized in the markup; only the raw reason is dynamic.
    const technical = shell.errorMessage && shell.errorMessage !== t('shell.hostError')
      ? shell.errorMessage
      : '';
    hostErrorDetail.hidden = !technical;
    hostErrorDetail.textContent = technical;
    pageSubtitle.textContent = t('app.subtitle.disconnected');
  } else if (phase === 'ready') {
    const subtitles = {
      welcome: 'app.subtitle.welcome',
      install: 'app.subtitle.install',
      uninstall: 'app.subtitle.uninstall',
      home: 'app.subtitle.home',
      manager: 'app.subtitle.manager',
      patchConfig: 'app.subtitle.patchConfig',
      settings: 'app.subtitle.settings',
      setup: 'app.subtitle.setup'
    };
    pageSubtitle.textContent = t(subtitles[shell.screen] ?? 'app.subtitle.setup');
    updateWindowTitle();
  }

  welcomeView.hidden = true;
  homeView.hidden = true;
  setupView.hidden = true;
  managerView.hidden = true;
  patchConfigView.hidden = true;
  settingsView.hidden = true;
  installView.hidden = true;
  uninstallView.hidden = true;

  if (phase !== 'ready') {
    return;
  }

  if (shell.screen === 'welcome') {
    welcomeView.hidden = false;
    return;
  }

  if (shell.screen === 'home') {
    homeView.hidden = false;
    return;
  }

  if (shell.screen === 'install') {
    installView.hidden = false;
    return;
  }

  if (shell.screen === 'uninstall') {
    uninstallView.hidden = false;
    return;
  }

  if (shell.screen === 'manager') {
    managerView.hidden = false;
    return;
  }

  if (shell.screen === 'patchConfig') {
    patchConfigView.hidden = false;
    return;
  }

  if (shell.screen === 'settings') {
    settingsView.hidden = false;
    return;
  }

  setupView.hidden = false;
}

function renderHome() {
  if (!shell.isApplicationReady || shell.screen !== 'home') {
    return;
  }

  const active = shell.applicationState?.activeInstallation ?? null;
  homeActiveInstallation.hidden = !active;
  homeActiveInstallation.textContent = active
    ? t('home.activeInstallation', {
        name: active.displayName || active.path,
        path: active.path
      })
    : '';

  const activeMissing = Boolean(active && active.availability !== 'valid');
  const activeNeedsInstall =
    Boolean(active) && active.availability === 'valid' && !active.asherInstalled;

  homeActiveWarning.hidden = !activeMissing && !activeNeedsInstall;
  homeActiveWarningText.textContent = activeMissing
    ? t('home.activeUnavailable')
    : activeNeedsInstall
      ? t('home.activeNeedsInstall')
      : '';
  homeInstallRow.hidden = !activeNeedsInstall;
  homeInstallActive.disabled = !shell.canShowManager;

  const features = activeFeatures();
  homeCardPatchConfig.hidden = !features.any;
  homeCardPatchConfig.disabled = !features.any;

  homeCardLaunch.hidden = !shell.canLaunchGame;
  homeCardLaunch.disabled = !shell.canLaunchGame || launchGame.launching;

  homeLaunchError.hidden = !launchGame.errorMessage;
  homeLaunchError.textContent = launchGame.errorMessage ?? '';

  renderHomeCardStatuses(active);
}

/**
 * Summarizes each feature on its Home card without repeating the detail screens.
 * Unknown stays unknown: no fabricated availability.
 * @param {{displayName?: string, path?: string} | null} active
 */
function renderHomeCardStatuses(active) {
  const mods = Array.isArray(featureMods) ? featureMods : null;
  const enabledCount = mods ? mods.filter((mod) => mod.isEnabled).length : null;
  setCardStatus(
    homeCardManagerStatus,
    mods
      ? t('home.card.managerStatus', { enabled: String(enabledCount), total: String(mods.length) })
      : null
  );

  const features = activeFeatures();
  const parts = [];
  if (features.content) {
    parts.push(
      t('home.card.patchConfigContent', {
        active: String(contentPatcher.activeCount),
        total: String(contentPatcher.totalCount)
      })
    );
  }
  if (features.audio) {
    parts.push(
      t('home.card.patchConfigAudio', {
        configured: String(audioManager.state?.configuredCount ?? 0)
      })
    );
  }
  if (features.richPresence) {
    parts.push(t('home.card.patchConfigPresence'));
  }
  setCardStatus(homeCardPatchConfigStatus, parts.join(' · ') || null);

  setCardStatus(
    homeCardSettingsStatus,
    active ? t('home.card.settingsStatus', { name: active.displayName || active.path }) : null
  );
}

/**
 * @param {HTMLElement | null} element
 * @param {string | null} text
 * @param {boolean} [warning] the module cannot run; the text already says why
 */
function setCardStatus(element, text, warning = false) {
  if (!element) return;
  element.textContent = text ?? '';
  element.hidden = !text;
  element.classList.toggle('is-warning', Boolean(warning) && Boolean(text));
}

function renderInstall() {
  if (!shell.isApplicationReady || shell.screen !== 'install') {
    return;
  }

  const state = installation.state;

  installIdle.hidden = state !== 'idle';
  installActive.hidden = !['starting', 'installing', 'cancelling'].includes(state);
  installCompleted.hidden = state !== 'completed';
  installFailed.hidden = state !== 'failed';
  installCancelled.hidden = state !== 'cancelled';

  if (['starting', 'installing', 'cancelling'].includes(state)) {
    const progress = installation.progress;
    const percentage = progress?.percentage ?? 0;
    installStatus.textContent =
      state === 'cancelling'
        ? t('install.cancelling')
        : progressLine(progress, 'install.inProgress');
    installProgress.value = percentage;
    installProgress.indeterminate = state === 'starting' && !progress;
    setProgressRing(installProgressRing, installProgressPct, percentage);
    // Codes carry the user-facing text; raw details are diagnostic only.
    installDetails.hidden = !progress?.details || Boolean(progress?.code);
    installDetails.textContent = installDetails.hidden ? '' : progress?.details ?? '';
    cancelInstallButton.hidden = !installation.canCancel;
    cancelInstallButton.disabled = state === 'cancelling';
  }

  if (state === 'completed') {
    installSuccessMessage.textContent = t('install.success');
  }

  if (state === 'failed') {
    // Headline stays in the app language; the service reason lives in the technical details.
    installFailureMessage.textContent = t('install.failed');
    const detailText =
      installation.errorDetails ||
      installation.errorMessage ||
      installation.result?.details ||
      installation.result?.errorMessage ||
      '';
    const showDetails = Boolean(detailText);
    installErrorDetails.hidden = !showDetails;
    installErrorDetailsBody.textContent = detailText;
  }

  if (state === 'cancelled') {
    installCancelledMessage.textContent = t('install.cancelled');
  }
}

function renderUninstall() {
  if (!shell.isApplicationReady || shell.screen !== 'uninstall') {
    return;
  }

  const state = uninstallation.state;

  uninstallConfirm.hidden = state !== 'confirming';
  uninstallActive.hidden = !['starting', 'uninstalling', 'cancelling'].includes(state);
  uninstallCompleted.hidden = state !== 'completed';
  uninstallFailed.hidden = state !== 'failed';
  uninstallCancelled.hidden = state !== 'cancelled';

  if (['starting', 'uninstalling', 'cancelling'].includes(state)) {
    const progress = uninstallation.progress;
    const percentage = progress?.percentage ?? 0;
    uninstallStatus.textContent =
      state === 'cancelling'
        ? t('uninstall.cancelling')
        : progressLine(progress, 'uninstall.inProgress');
    uninstallProgress.value = percentage;
    uninstallProgress.indeterminate = state === 'starting' && !progress;
    setProgressRing(uninstallProgressRing, uninstallProgressPct, percentage);
    // Codes carry the user-facing text; raw details are diagnostic only.
    uninstallDetails.hidden = !progress?.details || Boolean(progress?.code);
    uninstallDetails.textContent = uninstallDetails.hidden ? '' : progress?.details ?? '';
    cancelUninstallButton.hidden = !uninstallation.canCancel;
    cancelUninstallButton.disabled = state === 'cancelling';
  }

  if (state === 'completed') {
    uninstallSuccessMessage.textContent = t('uninstall.success');
  }

  if (state === 'failed') {
    // Headline stays in the app language; the service reason lives in the technical details.
    uninstallFailureMessage.textContent = t('uninstall.failed');
    const detailText =
      uninstallation.errorDetails ||
      uninstallation.errorMessage ||
      uninstallation.result?.details ||
      uninstallation.result?.errorMessage ||
      '';
    const showDetails = Boolean(detailText);
    uninstallErrorDetails.hidden = !showDetails;
    uninstallErrorDetailsBody.textContent = detailText;
  }

  if (state === 'cancelled') {
    uninstallCancelledMessage.textContent = t('uninstall.cancelled');
  }
}

function canInteractWithSetup() {
  return shell.isApplicationReady && !['validating', 'saving'].includes(setup.state);
}

function renderSetup() {
  if (!shell.isApplicationReady || shell.screen !== 'setup') {
    return;
  }

  setupContextError.hidden = !shell.errorMessage || setupView.hidden;
  setupContextError.textContent = shell.errorMessage ?? '';

  autoDetectButton.disabled = !canInteractWithSetup();
  browseButton.disabled = !canInteractWithSetup();
  saveButton.disabled = !canInteractWithSetup() || setup.state !== 'valid';

  setupStatus.hidden = true;
  setupError.hidden = true;
  setupStatus.textContent = '';
  setupError.textContent = '';
  setupRegistration.hidden = true;
  setupRegistration.textContent = '';

  if (setup.validatedFolder?.path) {
    folderPathInput.value = setup.validatedFolder.path;
  }

  switch (setup.state) {
    case 'validating':
      setupStatus.hidden = false;
      setupStatus.className = 'setup-status status-validating';
      setupStatus.textContent = t('setup.validating');
      break;
    case 'valid':
      setupStatus.hidden = false;
      setupStatus.className = 'setup-status status-valid';
      setupStatus.textContent = t('setup.valid', {
        version: setup.validatedFolder?.version || 'unknown',
        source: setup.validatedFolder?.source || 'unknown source'
      });
      renderSetupRegistration();
      break;
    case 'invalid':
      setupError.hidden = false;
      setupError.textContent = setupErrorMessage();
      break;
    case 'saving':
      setupStatus.hidden = false;
      setupStatus.className = 'setup-status status-validating';
      setupStatus.textContent = t('setup.saving');
      break;
    case 'error':
      setupError.hidden = false;
      setupError.textContent = setupErrorMessage();
      break;
    default:
      break;
  }
}

/** Localized setup failure: the controller reports a code, the renderer owns the text. */
function setupErrorMessage() {
  const code = setup.errorCode;
  if (code === 'notFound') return t('setup.notFound');
  if (code === 'noExecutable') return t('setup.invalidExe');
  if (code === 'notValid') return t('setup.notValid');
  if (code === 'registerFailed') {
    return setup.errorMessage || t('setup.registerFailed');
  }
  return setup.errorMessage ?? t('setup.invalid');
}

/**
 * Explains what Continue does with the validated folder: it registers and activates it.
 * Detection, registration and activation are three different things and the label says which.
 */
function renderSetupRegistration() {
  const state = registrationState(
    setup.validatedFolder?.path,
    shell.applicationState?.installations
  );
  if (state === 'unknown') {
    return;
  }
  setupRegistration.hidden = false;
  setupRegistration.textContent = t(`setup.registration.${state}`);
}

/** @type {boolean} */
let suppressModToggleChange = false;

function renderManager(forceFull = false) {
  if (!shell.isApplicationReady || shell.screen !== 'manager') {
    return;
  }

  const hint = forceFull ? { scope: 'full', fileName: null } : manager.lastNotify;

  renderManagerChrome();

  if (manager.loadState !== 'loaded') {
    modList.innerHTML = '';
    return;
  }

  const needsFullList =
    hint.scope === 'full' || modList.children.length !== manager.mods.length;

  if (needsFullList) {
    renderModList();
    return;
  }

  if (hint.fileName) {
    updateModRow(hint.fileName);
  }
}

function renderManagerChrome() {
  refreshModsButton.disabled =
    !shell.isHostReady ||
    manager.togglingFileName !== null ||
    manager.installingModuleId !== null ||
    manager.loadState === 'loading';

  managerLoading.hidden = manager.loadState !== 'loading';
  managerEmpty.hidden = manager.loadState !== 'empty';
  managerError.hidden = manager.loadState !== 'error';
  modList.hidden = manager.loadState !== 'loaded';
  managerStats.hidden = manager.loadState !== 'loaded' && manager.loadState !== 'empty';

  managerError.textContent = manager.errorMessage ?? '';
  managerToggleError.hidden = !manager.toggleError;
  managerToggleError.textContent = manager.toggleError ?? '';

  renderOptInModules();

  activeCountEl.textContent = String(manager.activeCount);
  totalCountEl.textContent = String(manager.totalCount);
}

/** @type {boolean} */
let suppressReplacementToggleChange = false;

function renderPatchConfig() {
  if (!shell.isApplicationReady || shell.screen !== 'patchConfig') {
    return;
  }

  const tabs = availablePatchTabs();
  if (tabs.length === 0) {
    void shell.navigateTo('home');
    return;
  }

  if (!patchConfigTab || !tabs.includes(patchConfigTab)) {
    patchConfigTab = tabs[0];
  }

  for (const button of patchTabs) {
    const tab = button.dataset.patchTab;
    const available = tabs.includes(tab);
    button.hidden = !available;
    const selected = available && tab === patchConfigTab;
    button.setAttribute('aria-selected', String(selected));
    button.tabIndex = selected ? 0 : -1;
  }

  for (const panel of patchPanels) {
    panel.hidden = panel.dataset.patchPanel !== patchConfigTab;
  }

  refreshPatchConfigButton.disabled =
    !shell.isHostReady ||
    contentPatcher.adding ||
    contentPatcher.busyTarget !== null ||
    audioManager.busyCue !== null ||
    contentPatcher.loadState === 'loading' ||
    audioManager.loadState === 'loading';

  if (patchConfigTab === 'content') {
    renderContentPatcher(true);
  } else if (patchConfigTab === 'audio') {
    renderAudioManager();
  } else if (patchConfigTab === 'presence') {
    renderSettingsPresence();
  }
}

function renderContentPatcher(forceFull = false) {
  if (
    !shell.isApplicationReady ||
    shell.screen !== 'patchConfig' ||
    patchConfigTab !== 'content'
  ) {
    return;
  }

  const hint = forceFull ? { scope: 'full', target: null } : contentPatcher.lastNotify;

  renderContentPatcherChrome();

  if (contentPatcher.loadState !== 'loaded') {
    replacementList.innerHTML = '';
    return;
  }

  const needsFullList =
    hint.scope === 'full' ||
    replacementList.children.length !== contentPatcher.replacements.length;

  if (needsFullList) {
    renderReplacementList();
    return;
  }

  if (hint.target) {
    updateReplacementRow(hint.target);
  }
}

function renderContentPatcherChrome() {
  const contentState = currentModuleState(MODULE_FILES.contentPatcher);
  renderModuleStatus(
    contentModuleStatus,
    'moduleStatus.contentPatcher',
    contentState,
    contentState === 'missing'
      ? 'contentPatcher.moduleMissingHint'
      : contentState === 'disabled'
        ? 'contentPatcher.moduleDisabledHint'
        : null
  );

  replacementLoading.hidden = contentPatcher.loadState !== 'loading';
  replacementEmpty.hidden = contentPatcher.loadState !== 'empty';
  replacementError.hidden = contentPatcher.loadState !== 'error';
  replacementList.hidden = contentPatcher.loadState !== 'loaded';
  replacementStats.hidden =
    contentPatcher.loadState !== 'loaded' && contentPatcher.loadState !== 'empty';

  replacementError.textContent = contentPatcher.errorMessage ?? '';
  replacementActionError.hidden = !contentPatcher.actionError;
  replacementActionError.textContent = contentPatcher.actionError ?? '';
  contentAddError.hidden = !contentPatcher.actionError;
  contentAddError.textContent = contentPatcher.actionError ?? '';

  replacementActiveCountEl.textContent = String(contentPatcher.activeCount);
  replacementTotalCountEl.textContent = String(contentPatcher.totalCount);

  updateContentAddButtonState();
}

function updateContentAddButtonState() {
  const hasInputs =
    Boolean(contentTargetInput.value.trim()) && Boolean(contentSourceInput.value.trim());
  contentAddButton.disabled = !hasInputs || contentPatcher.adding || !shell.isHostReady;
}

/**
 * @param {{ target: string, fromFile: string, isEnabled: boolean }} replacement
 * @returns {HTMLLIElement}
 */
function createReplacementItem(replacement) {
  const item = document.createElement('li');
  item.className = 'mod-item';
  item.dataset.target = replacement.target;

  const info = document.createElement('div');
  info.className = 'mod-info';

  const title = document.createElement('div');
  title.className = 'mod-name';
  title.textContent = replacement.target;

  const description = document.createElement('div');
  description.className = 'mod-description';
  description.textContent = replacement.fromFile || '';

  info.append(title, description);

  const actions = document.createElement('div');
  actions.className = 'replacement-actions';

  const toggleLabel = document.createElement('label');
  toggleLabel.className = 'toggle-switch';

  const checkbox = document.createElement('input');
  checkbox.type = 'checkbox';
  checkbox.checked = replacement.isEnabled;
  checkbox.setAttribute('role', 'switch');
  checkbox.setAttribute('aria-label', replacementStatusLabel(replacement));

  const track = document.createElement('span');
  track.className = 'toggle-switch-track';
  track.setAttribute('aria-hidden', 'true');

  const thumb = document.createElement('span');
  thumb.className = 'toggle-switch-thumb';
  track.appendChild(thumb);
  toggleLabel.append(checkbox, track);

  const removeButton = document.createElement('button');
  removeButton.type = 'button';
  removeButton.className = 'danger';
  removeButton.dataset.action = 'remove';
  removeButton.textContent = t('contentPatcher.remove');

  const editButton = document.createElement('button');
  editButton.type = 'button';
  editButton.className = 'secondary';
  editButton.dataset.action = 'edit';
  editButton.textContent = t('contentPatcher.edit');

  actions.append(toggleLabel, editButton, removeButton);
  item.append(info, actions);

  return item;
}

/**
 * @param {{ target: string, isEnabled: boolean }} replacement
 */
function replacementStatusLabel(replacement) {
  const isUpdating = contentPatcher.busyTarget === replacement.target;
  if (isUpdating) {
    return t('contentPatcher.updating');
  }

  return replacement.isEnabled ? t('contentPatcher.enabled') : t('contentPatcher.disabled');
}

function renderReplacementList() {
  replacementList.innerHTML = '';

  for (const replacement of contentPatcher.replacements) {
    const item = createReplacementItem(replacement);
    updateReplacementRow(replacement.target, item);
    replacementList.appendChild(item);
  }
}

/**
 * @param {string} target
 * @param {HTMLLIElement} [item]
 */
function updateReplacementRow(target, item = null) {
  const replacement = contentPatcher.replacements.find((entry) => entry.target === target);
  if (!replacement) {
    return;
  }

  const row =
    item ?? replacementList.querySelector(`.mod-item[data-target="${CSS.escape(target)}"]`);
  if (!(row instanceof HTMLLIElement)) {
    renderReplacementList();
    return;
  }

  const checkbox = row.querySelector('input[type="checkbox"]');
  const toggleLabel = row.querySelector('.toggle-switch');
  const removeButton = row.querySelector('button[data-action="remove"]');
  const editButton = row.querySelector('button[data-action="edit"]');
  if (!(checkbox instanceof HTMLInputElement) || !(toggleLabel instanceof HTMLLabelElement)) {
    return;
  }

  const isUpdating = contentPatcher.busyTarget === target;

  if (!isUpdating && checkbox.checked !== replacement.isEnabled) {
    suppressReplacementToggleChange = true;
    checkbox.checked = replacement.isEnabled;
    suppressReplacementToggleChange = false;
  }

  checkbox.disabled = isUpdating;
  checkbox.setAttribute('aria-label', replacementStatusLabel(replacement));
  toggleLabel.classList.toggle('toggle-switch-loading', isUpdating);

  if (removeButton instanceof HTMLButtonElement) {
    removeButton.disabled = isUpdating;
  }

  if (editButton instanceof HTMLButtonElement) {
    editButton.disabled = isUpdating;
  }
}

async function addContentReplacement() {
  const target = contentTargetInput.value.trim();
  const sourceFilePath = contentSourceInput.value.trim();

  if (!target || !sourceFilePath) {
    showActionBanner('error', t('contentPatcher.targetRequired'));
    return;
  }

  contentPatcher.clearActionError();
  const added = await contentPatcher.addReplacement(target, sourceFilePath);

  if (!added) {
    showActionBanner('error', contentPatcher.actionError || t('contentPatcher.addFailed'));
    return;
  }

  contentTargetInput.value = '';
  contentSourceInput.value = '';
  updateContentAddButtonState();
  showActionBanner('success', t('contentPatcher.addSuccess'));
}

/**
 * @param {{ fileName: string, name: string, description: string, isEnabled: boolean }} mod
 * @returns {HTMLLIElement}
 */
function createModItem(mod) {
  const item = document.createElement('li');
  item.className = 'mod-item';
  item.dataset.fileName = mod.fileName;

  const info = document.createElement('div');
  info.className = 'mod-info';

  const title = document.createElement('div');
  title.className = 'mod-name';
  const presentation = resolveModPresentation(mod, t);
  const dependency = isDependencyMod(mod);
  title.append(formatModDisplayName(mod, t));
  // Only feature/dependency modules get a chip: gameplay patches are the norm, so labelling
  // every one would add noise without telling the user anything.
  const category = resolveModCategory(mod);
  if (dependency) {
    const chip = document.createElement('span');
    chip.className = 'mod-category is-dependency';
    chip.textContent = t('manager.dependencyBadge');
    title.append(chip);
  } else if (category === 'mods.category.feature') {
    const chip = document.createElement('span');
    chip.className = 'mod-category';
    chip.textContent = t(category);
    title.append(chip);
  }

  const description = document.createElement('div');
  description.className = 'mod-description';
  description.textContent = presentation.description;

  info.append(title, description);

  const toggleLabel = document.createElement('label');
  toggleLabel.className = 'toggle-switch';

  const checkbox = document.createElement('input');
  checkbox.type = 'checkbox';
  checkbox.checked = mod.isEnabled;
  checkbox.disabled = dependency;
  checkbox.setAttribute('role', 'switch');
  checkbox.setAttribute('aria-label', modStatusLabel(mod));
  if (dependency) checkbox.title = t('manager.dependencyHint');

  const track = document.createElement('span');
  track.className = 'toggle-switch-track';
  track.setAttribute('aria-hidden', 'true');

  const thumb = document.createElement('span');
  thumb.className = 'toggle-switch-thumb';
  track.appendChild(thumb);

  toggleLabel.append(checkbox, track);
  item.append(info, toggleLabel);

  return item;
}

/**
 * @param {{ fileName: string, name: string, description: string, isEnabled: boolean }} mod
 */
function modStatusLabel(mod) {
  if (isDependencyMod(mod)) {
    return t('manager.dependencyHint');
  }

  const isUpdating = manager.togglingFileName === mod.fileName;
  if (isUpdating) {
    return t('manager.updating');
  }

  return mod.isEnabled ? t('manager.enabled') : t('manager.disabled');
}

function richPresenceEnabled() {
  return manager.mods.some(
    (mod) =>
      mod.fileName.toLowerCase() === MODULE_FILES.richPresence.toLowerCase() && mod.isEnabled
  );
}

function isDependencyMod(mod) {
  return (
    mod.fileName.toLowerCase() === MODULE_FILES.sessionState.toLowerCase() &&
    richPresenceEnabled()
  );
}

function renderModList() {
  modList.innerHTML = '';

  for (const mod of manager.mods) {
    const item = createModItem(mod);
    updateModRow(mod.fileName, item);
    modList.appendChild(item);
  }
}

/**
 * Modules shipped in the payload but not installed yet. Installing copies the DLL as disabled; the
 * normal mod list then owns enabling/disabling.
 */
function renderOptInModules() {
  if (!optInModulesSection || !optInModuleList) {
    return;
  }

  const visible = manager.loadState === 'loaded' || manager.loadState === 'empty';
  const pending = visible ? manager.optInModules.filter((module) => !module.installed) : [];

  optInModulesSection.hidden = pending.length === 0;
  optInModuleList.innerHTML = '';

  const error = manager.moduleError;
  optInModuleError.hidden = !error;
  optInModuleError.textContent = error ? optInErrorMessage(error) : '';

  if (pending.length === 0) {
    return;
  }

  for (const module of pending) {
    optInModuleList.appendChild(createOptInModuleItem(module));
  }
}

/** @param {{ code: string, message: string }} error */
function optInErrorMessage(error) {
  const key = `manager.optIn.error.${error.code}`;
  const text = t(key);
  return text !== key ? text : error.message || t('manager.optIn.error.generic');
}

/** @param {{ id: string, fileName: string, availability: string, installed: boolean, enabled: boolean }} module */
function createOptInModuleItem(module) {
  const item = document.createElement('li');
  item.className = 'mod-item';
  item.dataset.moduleId = module.id;

  const info = document.createElement('div');
  info.className = 'mod-info';

  const title = document.createElement('div');
  title.className = 'mod-name';
  const presentation = resolveModPresentation({ fileName: module.fileName }, t);
  const chip = document.createElement('span');
  chip.className = 'mod-category';
  chip.textContent = t('manager.optIn.badge');
  title.append(presentation.name, chip);

  const description = document.createElement('div');
  description.className = 'mod-description';
  description.textContent = presentation.description;

  const state = document.createElement('div');
  state.className = 'mod-description';
  state.textContent =
    module.availability === 'missing'
      ? t('manager.optIn.state.missing')
      : module.availability === 'invalid'
        ? t('manager.optIn.state.invalid')
        : t('manager.optIn.state.notInstalled');

  info.append(title, description, state);
  item.appendChild(info);

  if (module.availability === 'available') {
    const button = document.createElement('button');
    button.type = 'button';
    button.className = 'secondary';
    button.dataset.action = 'install-module';
    const busy = manager.installingModuleId !== null;
    button.disabled = busy;
    button.textContent =
      manager.installingModuleId === module.id
        ? t('manager.optIn.installing')
        : t('manager.optIn.install');
    item.appendChild(button);
  }

  return item;
}

/**
 * @param {string} fileName
 * @param {HTMLLIElement} [item]
 */
function updateModRow(fileName, item = null) {
  const mod = manager.mods.find((entry) => entry.fileName === fileName);
  if (!mod) {
    return;
  }

  const row =
    item ?? modList.querySelector(`.mod-item[data-file-name="${CSS.escape(fileName)}"]`);
  if (!(row instanceof HTMLLIElement)) {
    renderModList();
    return;
  }

  const checkbox = row.querySelector('input[type="checkbox"]');
  const toggleLabel = row.querySelector('.toggle-switch');
  if (!(checkbox instanceof HTMLInputElement) || !(toggleLabel instanceof HTMLLabelElement)) {
    return;
  }

  const isUpdating = manager.togglingFileName === fileName;
  const dependency = isDependencyMod(mod);

  if (!isUpdating && checkbox.checked !== mod.isEnabled) {
    suppressModToggleChange = true;
    checkbox.checked = mod.isEnabled;
    suppressModToggleChange = false;
  }

  checkbox.disabled = isUpdating || dependency;
  checkbox.title = dependency ? t('manager.dependencyHint') : '';
  checkbox.setAttribute('aria-label', modStatusLabel(mod));
  toggleLabel.classList.toggle('toggle-switch-loading', isUpdating);
}

function syncSettingsForm() {
  const draft = settings.draft;
  settingsLanguage.value = draft.language ?? 'en-US';
  settingsTheme.value = draft.theme ?? 'Light';
  settingsGameLanguageEnabled.checked = Boolean(draft.gameLanguageEnabled);
  settingsGameLanguage.value = draft.gameLanguage ?? '';
  settingsFullscreenShortcutEnabled.checked = draft.fullscreenShortcutEnabled !== false;
  settingsGameLanguage.disabled = !settingsGameLanguageEnabled.checked;
  settingsFullscreenShortcut.disabled = !settingsFullscreenShortcutEnabled.checked;
  settingsRichPresenceEnabled.checked = draft.richPresenceEnabled !== false;

  const presenceOptions = resolvePresenceOptions(draft);
  const presencePreset = draft.richPresencePreset ?? 'standard';
  settingsPresencePresetRadios.forEach((radio) => {
    radio.checked = radio.value === presencePreset;
  });
  settingsPresenceRegion.checked = presenceOptions.region;
  settingsPresenceLevel.checked = presenceOptions.level;
  settingsPresenceProgress.checked = presenceOptions.progress;
  settingsPresenceGold.checked = presenceOptions.gold;
  settingsPresenceQuests.checked = presenceOptions.quests;
  settingsPresenceTimer.checked = presenceOptions.timer;
  syncPresenceControlState();
  updatePresencePreview();

  if (!shortcutEditing) {
    settingsFullscreenShortcut.value = formatShortcutDisplay(draft.fullscreenShortcut || 'Alt+Enter');
  }
  settingsUninstallCard.hidden = !shell.canUninstall;
  applyThemeFromSettings(draft);
}

function syncPresenceControlState() {
  const busy = settings.state === 'saving' || settings.state === 'loading';
  const enabled = settings.draft.richPresenceEnabled !== false;
  const custom = (settings.draft.richPresencePreset ?? 'standard') === 'custom';

  settingsRichPresenceEnabled.disabled = busy;
  settingsPresencePresetRadios.forEach((radio) => {
    radio.disabled = busy || !enabled;
  });
  [settingsPresenceRegion, settingsPresenceLevel, settingsPresenceProgress, settingsPresenceGold, settingsPresenceQuests].forEach((input) => {
    input.disabled = busy || !enabled || !custom;
  });
  settingsPresenceTimer.disabled = busy || !enabled;
  settingsPresenceReset.disabled = busy;
  settingsPresenceSaveTime.disabled = true;
  settingsPresencePreviewMode.disabled = !enabled;

  const richPresenceState = currentModuleState(MODULE_FILES.richPresence);
  renderModuleStatus(
    presenceModuleStatus,
    'moduleStatus.richPresence',
    richPresenceState,
    richPresenceState === 'missing'
      ? 'settings.richPresenceModuleMissingHint'
      : richPresenceState === 'disabled'
        ? 'settings.richPresenceModuleDisabledHint'
        : null
  );
}

function updatePresencePreview() {
  const draft = settings.draft;
  const preview = composePresencePreview({
    mode: settingsPresencePreviewMode.value || 'game',
    options: resolvePresenceOptions(draft),
    t,
    language: draft.language ?? 'en-US'
  });

  settingsPresencePreviewDetails.textContent = preview.details;
  settingsPresencePreviewState.textContent = preview.state;
  settingsPresencePreviewTimer.hidden = !preview.timer;
  settingsPresencePreviewTimer.textContent = preview.timer
    ? t('settings.richPresenceElapsed', { time: preview.timer })
    : '';
  settingsPresencePreviewCounter.classList.toggle('over-limit', preview.overLimit);
  settingsPresencePreviewCounter.textContent = preview.overLimit
    ? t('settings.richPresenceTruncated', { used: preview.stateLength, limit: preview.limit })
    : t('settings.richPresenceCounter', { used: preview.stateLength, limit: preview.limit });

  const enabled = settings.draft.richPresenceEnabled !== false;
  const visual = presencePreviewVisual({
    enabled,
    moduleState: currentModuleState(MODULE_FILES.richPresence)
  });
  presencePreviewPanel.classList.toggle('is-demo', visual.demo);
  presencePreviewDemoBadge.hidden = !visual.demo;
  presencePreviewNote.hidden = !visual.note;
  presencePreviewNote.textContent =
    visual.note === 'off'
      ? t('settings.richPresencePreviewOff')
      : visual.note === 'module'
        ? t('settings.richPresencePreviewUnavailable')
        : '';
}

function renderAudioManager() {
  if (
    !shell.isApplicationReady ||
    shell.screen !== 'patchConfig' ||
    patchConfigTab !== 'audio'
  ) {
    return;
  }

  const state = audioManager.state;
  audioLoading.hidden = audioManager.loadState !== 'loading';
  audioError.hidden = audioManager.loadState !== 'error';
  audioError.textContent = audioManager.error ?? '';

  const moduleLabel = !state
    ? '-'
    : currentModuleState(MODULE_FILES.audio) === 'disabled'
      ? t('audio.state.moduleDisabled')
      : !state.moduleInstalled
        ? t('audio.state.moduleMissing')
        : !state.nativePresent
          ? t('audio.state.nativeMissing')
          : t('audio.state.moduleInstalled');
  const configLabel = !state
    ? '-'
    : !state.gameFolderPath
      ? t('audio.noInstallation')
      : !state.configExists
        ? t('audio.state.noConfig')
        : state.configValid
          ? t('audio.state.valid')
          : t('audio.state.invalid');

  audioInstallationEl.textContent = state?.gameFolderPath ?? t('audio.noInstallation');
  audioModuleStateEl.textContent = moduleLabel;
  audioConfigStateEl.textContent = configLabel;
  audioConfiguredCountEl.textContent = String(state?.configuredCount ?? 0);
  audioValidCountEl.textContent = String(state?.validCount ?? 0);
  audioProblemCountEl.textContent = String(state?.problemCount ?? 0);
  audioAssetsPathEl.textContent = state?.assetsDirectory ?? '-';
  audioConfigPathEl.textContent = state?.configPath ?? '-';
  audioConfigErrorEl.hidden = !state?.configError;
  audioConfigErrorEl.textContent = state?.configError ?? '';

  const audioModState = currentModuleState(MODULE_FILES.audio);
  const availability = audioAvailability(state, audioModState);
  const audioUnavailable =
    availability === 'module_missing' ||
    availability === 'module_disabled' ||
    availability === 'native_missing';
  audioModuleStatus.hidden = !audioUnavailable;
  audioModuleStatus.classList.toggle('warning-note', audioUnavailable);
  audioModuleStatus.textContent =
    availability === 'module_missing'
      ? t('audio.moduleMissingHint')
      : availability === 'module_disabled'
        ? t('audio.moduleDisabledHint')
        : availability === 'native_missing'
          ? t('audio.nativeMissingHint')
          : '';

  const query = audioSearchInput.value.trim().toLowerCase();
  const allCues = state?.cues ?? [];
  const selected = allCues.find((cue) => cue.cue === audioManager.selectedCue) ?? null;
  let cues = allCues.filter(
    (cue) =>
      !query ||
      cue.cue.toLowerCase().includes(query) ||
      (audioCueLabel(cue.cue)?.toLowerCase().includes(query) ?? false)
  );
  if (selected && !cues.some((cue) => cue.cue === selected.cue)) {
    cues = [selected, ...cues];
  }

  audioCueSelect.innerHTML = '';
  for (const cue of cues) {
    const label = audioCueLabel(cue.cue);
    const status = cue.configured
      ? cue.valid
        ? t('audio.valid')
        : t('audio.invalidAsset')
      : t('audio.notConfigured');
    const option = document.createElement('option');
    option.value = cue.cue;
    option.textContent = `${label ? `${label} (${cue.cue})` : cue.cue} · wave ${cue.wave} · ${status}`;
    audioCueSelect.appendChild(option);
  }
  audioCueSelect.disabled = cues.length === 0 || audioManager.loadState !== 'loaded';
  audioCueSelect.value = selected?.cue ?? cues[0]?.cue ?? '';

  const presence = selected ? audioCuePresence(selected.cue) : null;
  audioSelectedCueEl.textContent = selected
    ? `${audioCueLabel(selected.cue) ?? selected.cue} · wave ${selected.wave}${
        presence ? ` · ${t(presence.key, presence.params)}` : ''
      }`
    : t('audio.selectCue');
  audioFileInput.value = audioManager.selectedFile ?? '';
  audioFileInfo.hidden = !audioManager.fileInfo && !selected?.configured;
  if (audioManager.fileInfo?.success) {
    const info = audioManager.fileInfo;
    audioFileInfo.textContent = t('audio.fileInfo', {
      file: info.fileName,
      duration: info.durationSeconds,
      rate: info.sampleRate,
      channels: info.channels
    });
  } else if (selected?.configured) {
    audioFileInfo.textContent = selected.valid
      ? t('audio.currentFile', {
          file: selected.fileName,
          duration: selected.durationSeconds,
          rate: selected.sampleRate,
          channels: selected.channels
        })
      : selected.error ?? t('audio.invalidAsset');
  } else {
    audioFileInfo.textContent = '';
  }

  const busy = audioManager.busyCue !== null;
  const gainDb = selected?.gainDb ?? 0;
  audioGainSlider.min = String(AUDIO_GAIN_MIN_DB);
  audioGainSlider.max = String(AUDIO_GAIN_MAX_DB);
  audioGainSlider.step = String(AUDIO_GAIN_STEP_DB);
  audioGainSlider.value = String(gainDb);
  audioGainSlider.disabled = busy || !selected?.configured;
  audioGainValue.textContent = formatGainDb(gainDb);
  audioGainReset.disabled = busy || !selected?.configured || Number(gainDb) === 0;

  audioActionError.hidden = !audioManager.actionError;
  audioActionError.textContent = audioManager.actionError ?? '';
  audioImportButton.disabled = !canImportAudio({
    availability,
    hasFile: Boolean(audioManager.fileInfo?.success && audioManager.selectedCue),
    busy,
    hostReady: shell.isHostReady
  });
  audioRemoveButton.disabled = !shell.isHostReady || busy || !selected?.configured;
}

function formatGainDb(gainDb) {
  const rounded = Math.round(gainDb * 10) / 10;
  return `${rounded > 0 ? '+' : ''}${rounded.toFixed(1)} dB`;
}
function renderSettingsPresence() {
  if (
    !shell.isApplicationReady ||
    shell.screen !== 'patchConfig' ||
    patchConfigTab !== 'presence'
  ) {
    return;
  }

  syncPresenceControlState();
  updatePresencePreview();
}

function renderSettings() {
  if (!shell.isApplicationReady || shell.screen !== 'settings') {
    return;
  }

  settingsResetButton.disabled = settings.state === 'saving' || settings.state === 'loading';
  settingsLanguage.disabled = settings.state === 'saving' || settings.state === 'loading';
  settingsTheme.disabled = settings.state === 'saving' || settings.state === 'loading';
  const settingsBusy = settings.state === 'saving' || settings.state === 'loading';
  settingsGameLanguageEnabled.disabled = settingsBusy;
  settingsFullscreenShortcutEnabled.disabled = settingsBusy;
  settingsRichPresenceEnabled.disabled = settingsBusy;
  settingsGameLanguage.disabled = settingsBusy || !settingsGameLanguageEnabled.checked;
  settingsFullscreenShortcut.disabled = settingsBusy || !settingsFullscreenShortcutEnabled.checked;
  if (settingsShortcutConfirm) {
    settingsShortcutConfirm.disabled = settingsBusy || !shortcutCandidate;
  }
  if (settingsShortcutCancel) {
    settingsShortcutCancel.disabled = settingsBusy;
  }
  settingsUninstallCard.hidden = !shell.canUninstall;
  syncPresenceControlState();
  updatePresencePreview();

  // "Total exclusion" launches the Windows-only Uninstall-Asher.cmd helper.
  const totalExclusionOption = settingsTotalExclusionButton?.closest('.settings-removal-option');
  if (totalExclusionOption) {
    totalExclusionOption.hidden = !supportsRecoveryHelper(shell.platform);
  }

  settingsError.hidden = settings.state !== 'error';
  settingsError.textContent = settings.errorMessage ?? '';

  renderInstallations();

  if (settingsHostStatus) {
    const { status, message } = shell.hostStatus;
    settingsHostStatus.textContent =
      status === 'ready' ? message ?? t('host.connected') : message ?? t('host.notConnected');
  }
}

function renderInstallations() {
  installationsScanButton.disabled = !shell.isHostReady || installations.isBusy || settings.state === 'loading';
  installationsAddButton.disabled = !shell.isHostReady || installations.isBusy;

  installationError.hidden = !installations.errorMessage;
  installationError.textContent = installations.errorMessage ?? '';
  installationEmpty.hidden = installations.installations.length > 0;
  installationList.innerHTML = '';

  for (const installation of installations.installations) {
    installationList.appendChild(createInstallationItem(installation));
  }
}

function createInstallationItem(installation) {
  const item = document.createElement('li');
  item.className = 'installation-item';
  item.classList.toggle('is-active', Boolean(installation.isActive));
  item.dataset.installationId = installation.id;

  const radio = document.createElement('input');
  radio.type = 'radio';
  radio.name = 'active-installation';
  radio.className = 'installation-radio';
  radio.checked = Boolean(installation.isActive);
  radio.disabled =
    installations.isBusy ||
    installation.availability === 'invalid' ||
    installation.availability === 'unavailable';
  radio.setAttribute('aria-label', t('settings.installationsActivate', {
    name: installation.displayName || installation.path
  }));

  const main = document.createElement('div');
  main.className = 'installation-main';

  const title = document.createElement('div');
  title.className = 'installation-name';
  title.textContent = installationTitle(installation, t);

  const badges = document.createElement('div');
  badges.className = 'installation-badges';
  for (const value of installationBadges(installation, t)) {
    const badge = document.createElement('span');
    badge.className = 'installation-badge';
    badge.textContent = value;
    badges.appendChild(badge);
  }

  const path = document.createElement('div');
  path.className = 'installation-path';
  path.textContent = installation.path;

  main.append(title, badges, path);

  const actions = document.createElement('div');
  actions.className = 'installation-actions';

  for (const action of installationActions(installation)) {
    const definition = INSTALLATION_ACTION_DEFINITIONS[action];
    actions.appendChild(
      createInstallationAction(definition.labelKey, definition.className, () =>
        definition.run(installation)
      )
    );
  }

  item.append(radio, main, actions);
  item.append(createStagingSection(installation));
  return item;
}

function createStagingSection(installation) {
  const profile = installation.staging ?? null;
  const distribution = String(installation.distribution ?? '').toLowerCase();
  const section = document.createElement('div');
  section.className = 'installation-staging';

  const heading = document.createElement('div');
  heading.className = 'installation-staging-title';
  heading.textContent = t('settings.staging.title');

  const statusKey = profile?.status || 'notCreated';
  const status = document.createElement('div');
  status.className = 'installation-staging-status';
  status.dataset.status = statusKey;
  status.textContent = t(`settings.staging.status.${statusKey}`);

  const actions = document.createElement('div');
  actions.className = 'installation-staging-actions';

  if (!profile) {
    if (distribution === 'gog' && installation.availability === 'valid') {
      actions.appendChild(
        createStagingAction('settings.staging.create', 'secondary', () =>
          installations.createStaging(installation.id)
        )
      );
    } else {
      const hint = document.createElement('span');
      hint.className = 'field-hint';
      hint.textContent = t('settings.staging.gogOnly');
      actions.appendChild(hint);
    }
  } else {
    actions.appendChild(
      createStagingAction('settings.staging.validate', 'secondary', () =>
        installations.validateStaging(profile.id)
      )
    );
    actions.appendChild(
      createStagingAction('settings.staging.refresh', 'secondary', () =>
        installations.refreshStaging(profile.id)
      )
    );

    actions.appendChild(
      createStagingAction('settings.staging.openFolder', 'secondary', async () => {
        const opened = await installations.openStagingFolder(profile.id);
        if (!opened?.success) {
          showActionBanner('error', opened?.errorMessage || t('settings.staging.openFailed'));
        }
      })
    );

    if (['outdated', 'incomplete', 'corrupted', 'failed'].includes(profile.status)) {
      actions.appendChild(
        createStagingAction('settings.staging.rebuild', 'secondary', async () => {
          const name = installation.displayName || installation.path;
          if (!window.confirm(t('settings.staging.rebuildConfirm', { name }))) return;
          const rebuilt = await installations.rebuildStaging(profile.id);
          if (!rebuilt) {
            showActionBanner('error', installations.errorMessage || t('settings.staging.rebuildFailed'));
          }
        })
      );
    }

    const remove = createStagingAction('settings.staging.remove', 'danger', async () => {
      const name = installation.displayName || installation.path;
      if (!window.confirm(t('settings.staging.removeConfirm', { name }))) return;
      const removed = await installations.removeStaging(profile.id);
      if (!removed) {
        showActionBanner('error', installations.errorMessage || t('settings.staging.removeFailed'));
      }
    });
    remove.disabled = profile.status === 'running';
    actions.appendChild(remove);

    const run = document.createElement('button');
    run.type = 'button';
    run.className = 'secondary';
    run.textContent = t('settings.staging.execute');
    run.disabled = true;
    run.title = t('settings.staging.executeDisabled');
    actions.appendChild(run);

    if (profile.lastError) {
      const error = document.createElement('div');
      error.className = 'installation-staging-error';
      error.textContent = profile.lastError;
      section.appendChild(error);
    }
  }

  section.append(heading, status, actions);
  return section;
}

function createStagingAction(labelKey, className, handler) {
  const button = document.createElement('button');
  button.type = 'button';
  button.className = className;
  button.textContent = t(labelKey);
  button.disabled = installations.isBusy;
  button.addEventListener('click', handler);
  return button;
}

const INSTALLATION_ACTION_DEFINITIONS = {
  safeUninstall: {
    labelKey: 'settings.installationsSafeUninstall',
    className: 'danger',
    run: safeUninstallInstallation
  },
  reinstall: {
    labelKey: 'settings.installationsReinstall',
    className: 'secondary',
    run: reinstallAsher
  },
  fullUninstall: {
    labelKey: 'settings.installationsFullUninstall',
    className: 'danger',
    run: removeInstallation
  },
  removeRegistration: {
    labelKey: 'settings.installationsRemoveRegistration',
    className: 'danger',
    run: removeInstallation
  }
};

function createInstallationAction(labelKey, className, handler) {
  const button = document.createElement('button');
  button.type = 'button';
  button.className = className;
  button.textContent = t(labelKey);
  button.disabled = installations.isBusy;
  button.addEventListener('click', handler);
  return button;
}

async function safeUninstallInstallation(installation) {
  if (!installation.isActive) {
    const activated = await installations.activate(installation.id);
    if (!activated) {
      showActionBanner('error', installations.errorMessage || t('settings.installationsActivateFailed'));
      return;
    }

    await shell.refreshApplicationState();
    await refreshFeatureModules();
  }

  await shell.navigateTo('uninstall');
}

async function reinstallAsher(installation) {
  if (!installation.isActive) {
    const activated = await installations.activate(installation.id);
    if (!activated) {
      showActionBanner('error', installations.errorMessage || t('settings.installationsActivateFailed'));
      return;
    }

    await shell.refreshApplicationState();
    await refreshFeatureModules();
  }

  setup.reset();
  await shell.navigateTo('setup');
}

async function removeInstallation(installation) {
  const name = installation.displayName || installation.path;
  if (!window.confirm(t('settings.installationsFullUninstallConfirm', { name }))) {
    return;
  }

  const removed = await installations.remove(installation.id);
  if (!removed) {
    showActionBanner('error', installations.errorMessage || t('settings.installationsRemoveFailed'));
    return;
  }

  await shell.refreshApplicationState();
  await refreshFeatureModules();
  await refreshSettingsDraft();

  if (!shell.canShowManager) {
    await shell.navigateTo('welcome');
    return;
  }

  if (shell.needsInstallation) {
    await shell.navigateTo('setup');
    return;
  }

  renderSettings();
  showActionBanner('info', t('settings.installationsFullUninstallDone', { name }));
}

async function refreshSettingsDraft() {
  await settings.loadFromHost({ keepStatus: true });
  syncSettingsForm();
}

async function loadSettingsAppVersion() {
  if (!settingsAppVersion) {
    return;
  }

  try {
    const version = await client.getAppVersion();
    settingsAppVersion.textContent = version ? t('settings.version', { version }) : '';
  } catch {
    settingsAppVersion.textContent = '';
  }
}

/**
 * @param {{ showToast?: boolean, toastKind?: 'success' | 'info', successMessage?: string }} [options]
 * @returns {Promise<boolean>}
 */
async function persistSettings(options = {}) {
  const { showToast = true, toastKind = 'success', successMessage } = options;

  if (settings.state === 'loading' || settings.state === 'saving') {
    return false;
  }

  const saved = await settings.save();
  if (!saved) {
    if (settings.errorMessage) {
      showActionBanner('error', settings.errorMessage);
    }
    renderSettings();
    return false;
  }

  applyLanguageFromSettings(settings.draft);
  applyThemeFromSettings(settings.draft);
  lastAppliedAppearanceKey = null;
  await shell.refreshApplicationState();
  await refreshDiagnosticLogFooter(client);
  renderSettings();

  if (showToast) {
    showActionBanner(toastKind, successMessage ?? t('settings.saved'));
  }

  return true;
}

welcomeBeginButton.addEventListener('click', () => shell.navigateTo('setup'));

homeCardManager.addEventListener('click', () => shell.navigateTo('manager'));
homeCardPatchConfig.addEventListener('click', () => shell.navigateTo('patchConfig'));
homeCardSettings.addEventListener('click', () => shell.navigateTo('settings'));
homeCardNewInstallation.addEventListener('click', async () => {
  const selected = await client.pickFolder();
  if (!selected) {
    return;
  }

  await setup.validatePath(selected);
  await shell.beginSetupEditing();
});
homeCardLaunch.addEventListener('click', async () => {
  launchGame.clearMessages();
  await launchGame.launchGame(shell.canLaunchGame);
  if (launchGame.successMessage) {
    showActionBanner('success', launchGame.successMessage);
  } else if (launchGame.errorMessage) {
    showActionBanner('error', launchGame.errorMessage);
  }
});

homeInstallActive.addEventListener('click', () => shell.navigateTo('setup'));

beginInstallButton.addEventListener('click', () => runInstall());
cancelInstallButton.addEventListener('click', () => installation.cancelInstall());
installContinueButton.addEventListener('click', async () => {
  const shouldAutoLaunch = Boolean(installAutoLaunch?.checked);
  installation.reset();
  await shell.finishInstallation();
  await shell.refreshApplicationState();
  await refreshFeatureModules();

  if (shouldAutoLaunch) {
    launchGame.clearMessages();
    await launchGame.launchGame(shell.canLaunchGame);
    if (launchGame.errorMessage) {
      showActionBanner('error', launchGame.errorMessage);
    }
    await client.minimizeWindow();
  }
});
retryInstallButton.addEventListener('click', async () => {
  installation.reset();
  await runInstall();
});
retryInstallCancelledButton.addEventListener('click', async () => {
  installation.reset();
  await runInstall();
});
installBackSetupButton.addEventListener('click', () => {
  installation.reset();
  shell.navigateTo('setup');
});
installBackSetupCancelledButton.addEventListener('click', () => {
  installation.reset();
  shell.navigateTo('setup');
});

settingsTotalExclusionButton?.addEventListener('click', async () => {
  if (!supportsRecoveryHelper(shell.platform)) {
    return;
  }

  if (!window.confirm(t('settings.emergencyCleanupConfirm'))) {
    return;
  }

  const gameFolderPath =
    settings.draft.gameFolderPath?.trim() ||
    shell.applicationState?.settings?.gameFolderPath?.trim() ||
    '';
  const result = await client.runEmergencyUninstall(gameFolderPath);
  if (!result?.ok) {
    const message =
      result?.reason === 'missing'
        ? t('settings.emergencyCleanupMissing')
        : result?.message || t('settings.emergencyCleanupMissing');
    showActionBanner('error', message);
    return;
  }

  showActionBanner('info', t('settings.emergencyCleanupStarted'));
  // Quit so Host releases locks on the Asher folder before the emergency script deletes it.
  setTimeout(() => {
    client.quitApp().catch(() => {});
  }, 800);
});
confirmUninstallButton.addEventListener('click', () => runUninstall());
cancelUninstallConfirmButton.addEventListener('click', () => {
  uninstallation.cancelConfirmation();
  shell.navigateTo('settings');
});
cancelUninstallButton.addEventListener('click', () => uninstallation.cancelUninstall());
uninstallContinueButton.addEventListener('click', async () => {
  uninstallation.reset();
  await shell.refreshApplicationState();
  await refreshFeatureModules();
  await shell.navigateTo(shell.applicationState?.recommendedScreen ?? 'welcome');
});
retryUninstallButton.addEventListener('click', async () => {
  uninstallation.requestConfirmation();
});
retryUninstallCancelledButton.addEventListener('click', async () => {
  uninstallation.requestConfirmation();
});
uninstallBackManagerButton.addEventListener('click', () => {
  uninstallation.reset();
  shell.navigateTo('manager');
});
uninstallBackManagerCancelledButton.addEventListener('click', () => {
  uninstallation.reset();
  shell.navigateTo('manager');
});

autoDetectButton.addEventListener('click', () => setup.autoDetect());

browseButton.addEventListener('click', async () => {
  const selected = await client.pickFolder();
  if (!selected) {
    return;
  }

  folderPathInput.value = selected;
  await setup.validatePath(selected);
});

saveButton.addEventListener('click', async () => {
  const saved = await setup.saveConfiguration();
  if (saved) {
    await shell.onConfigurationSaved();
    await refreshDiagnosticLogFooter(client);
  }
});

refreshModsButton.addEventListener('click', async () => {
  await manager.loadMods();
  if (!shell.canShowManager) {
    await shell.handleConfigurationLost(t('setup.configurationLost'));
  }
});

optInModuleList.addEventListener('click', async (event) => {
  const target = event.target;
  if (!(target instanceof HTMLElement)) {
    return;
  }

  const button = target.closest('button[data-action="install-module"]');
  if (!(button instanceof HTMLButtonElement)) {
    return;
  }

  const row = button.closest('.mod-item');
  const moduleId = row?.dataset.moduleId;
  if (!moduleId) {
    return;
  }

  const module = manager.optInModules.find((entry) => entry.id === moduleId);
  const name = module
    ? resolveModPresentation({ fileName: module.fileName }, t).name
    : moduleId;
  const code = await manager.installModule(moduleId);

  if (!code) {
    showActionBanner(
      'error',
      optInErrorMessage(manager.moduleError ?? { code: 'generic', message: '' })
    );
    return;
  }

  await refreshFeatureModules();
  showActionBanner(
    'success',
    code === 'already_installed'
      ? t('manager.optIn.alreadyInstalled', { name })
      : t('manager.optIn.installed', { name })
  );
});

modList.addEventListener('change', async (event) => {
  if (suppressModToggleChange) {
    return;
  }

  const checkbox = event.target;
  if (!(checkbox instanceof HTMLInputElement) || checkbox.type !== 'checkbox') {
    return;
  }

  const row = checkbox.closest('.mod-item');
  if (!(row instanceof HTMLLIElement) || !row.dataset.fileName) {
    return;
  }

  const fileName = row.dataset.fileName;
  const mod = manager.mods.find((entry) => entry.fileName === fileName);
  if (!mod) {
    return;
  }

  manager.clearToggleError();

  const enabled = checkbox.checked;
  const patchName = formatModDisplayName(mod, t);

  await manager.toggleMod(fileName, enabled);

  if (manager.toggleError) {
    showActionBanner('error', manager.toggleError || t('action.modFailed'));
    return;
  }

  if (fileName.toLowerCase() === MODULE_FILES.richPresence.toLowerCase()) {
    await manager.loadMods();
  }
  await refreshFeatureModules();
  if (fileName.toLowerCase() === MODULE_FILES.sessionState.toLowerCase()) {
    renderModList();
  }

  showActionBanner(
    'success',
    enabled
      ? t('manager.patchActive', { name: patchName })
      : t('manager.patchInactive', { name: patchName })
  );
});

refreshPatchConfigButton.addEventListener('click', async () => {
  await loadFeatureMods();
  const features = activeFeatures();
  if (features.content) await contentPatcher.loadReplacements();
  if (features.audio) await audioManager.load();
  if (features.richPresence) {
    await settings.loadFromHost({ keepStatus: settings.state === 'saved' });
    syncSettingsForm();
  }
  renderPatchConfig();
  if (!shell.canShowManager) {
    await shell.handleConfigurationLost(t('setup.configurationLost'));
  }
});

patchTabs.forEach((button) => {
  button.addEventListener('click', () => {
    if (!button.dataset.patchTab) return;
    patchConfigTab = button.dataset.patchTab;
    renderPatchConfig();
  });
});

contentTargetInput.addEventListener('input', updateContentAddButtonState);

function openEditReplacement(replacement) {
  editingReplacementTarget = replacement.target;
  editTargetInput.value = replacement.target;
  editCurrentFile.textContent = t('contentPatcher.currentFile', { file: replacement.fromFile });
  editSourceInput.value = '';
  editEnabled.checked = replacement.isEnabled;
  editAction.textContent = 'Load';
  editError.hidden = true;
  editError.textContent = '';
  replacementEditDialog.showModal();
}

function closeEditReplacement() {
  editingReplacementTarget = null;
  replacementEditDialog.close();
}

async function saveEditReplacement() {
  if (!editingReplacementTarget) {
    return;
  }

  const target = editTargetInput.value.trim();
  if (!target) {
    editError.hidden = false;
    editError.textContent = t('contentPatcher.targetRequired');
    return;
  }

  editSave.disabled = true;
  try {
    const updated = await contentPatcher.updateReplacement(
      editingReplacementTarget,
      target,
      editSourceInput.value.trim() || null,
      editEnabled.checked
    );

    if (!updated) {
      editError.hidden = false;
      editError.textContent = contentPatcher.actionError || t('contentPatcher.updateFailed');
      return;
    }

    closeEditReplacement();
    showActionBanner('success', t('contentPatcher.updateSuccess'));
  } finally {
    editSave.disabled = false;
  }
}

contentBrowseButton.addEventListener('click', async () => {
  const selected = await client.pickFile();
  if (!selected) {
    return;
  }

  contentSourceInput.value = selected;
  updateContentAddButtonState();
});

contentAddButton.addEventListener('click', () => addContentReplacement());

replacementList.addEventListener('change', async (event) => {
  if (suppressReplacementToggleChange) {
    return;
  }

  const checkbox = event.target;
  if (!(checkbox instanceof HTMLInputElement) || checkbox.type !== 'checkbox') {
    return;
  }

  const row = checkbox.closest('.mod-item');
  if (!(row instanceof HTMLLIElement) || !row.dataset.target) {
    return;
  }

  const target = row.dataset.target;
  if (!contentPatcher.replacements.some((entry) => entry.target === target)) {
    return;
  }

  contentPatcher.clearActionError();
  const enabled = checkbox.checked;
  const updated = await contentPatcher.setReplacementEnabled(target, enabled);

  if (!updated) {
    showActionBanner('error', contentPatcher.actionError || t('contentPatcher.updateFailed'));
    return;
  }

  showActionBanner(
    'success',
    t(enabled ? 'contentPatcher.enableSuccess' : 'contentPatcher.disableSuccess', { target })
  );
});

replacementList.addEventListener('click', async (event) => {
  const target = event.target;
  if (!(target instanceof HTMLElement)) {
    return;
  }

  const editButton = target.closest('button[data-action="edit"]');
  if (editButton instanceof HTMLButtonElement) {
    const editRow = editButton.closest('.mod-item');
    if (editRow instanceof HTMLLIElement && editRow.dataset.target) {
      const replacement = contentPatcher.replacements.find(
        (entry) => entry.target === editRow.dataset.target
      );
      if (replacement) {
        openEditReplacement(replacement);
      }
    }
    return;
  }

  const removeButton = target.closest('button[data-action="remove"]');
  if (!(removeButton instanceof HTMLButtonElement)) {
    return;
  }

  const row = removeButton.closest('.mod-item');
  if (!(row instanceof HTMLLIElement) || !row.dataset.target) {
    return;
  }

  const removed = await contentPatcher.removeReplacement(row.dataset.target);

  if (removed) {
    showActionBanner('success', t('contentPatcher.removeSuccess'));
  } else {
    showActionBanner('error', contentPatcher.actionError || t('contentPatcher.removeFailed'));
  }
});

editSourceBrowse.addEventListener('click', async () => {
  const selected = await client.pickFile();
  if (selected) {
    editSourceInput.value = selected;
  }
});
editCancel.addEventListener('click', () => closeEditReplacement());
editSave.addEventListener('click', () => saveEditReplacement());
replacementEditDialog.addEventListener('close', () => {
  editingReplacementTarget = null;
});

audioSearchInput.addEventListener('input', () => renderAudioManager());
audioCueSelect.addEventListener('change', () => {
  if (audioCueSelect.value) audioManager.selectCue(audioCueSelect.value);
});
audioGainSlider.addEventListener('input', () => {
  audioGainValue.textContent = formatGainDb(Number(audioGainSlider.value));
});
audioGainSlider.addEventListener('change', async () => {
  const cue = audioManager.selectedCue;
  if (!cue || audioManager.busyCue !== null) return;
  await saveAudioGain(cue, Number(audioGainSlider.value));
});
audioGainReset.addEventListener('click', async () => {
  const cue = audioManager.selectedCue;
  if (!cue || audioManager.busyCue !== null) return;
  await saveAudioGain(cue, 0);
});

async function saveAudioGain(cue, gainDb) {
  const saved = await audioManager.setGain(cue, gainDb);
  if (saved) {
    showActionBanner('success', t('audio.gainSaved', { gain: formatGainDb(gainDb) }));
  } else {
    showActionBanner('error', audioManager.actionError || t('audio.gainFailed'));
  }
}

audioBrowseButton.addEventListener('click', async () => {
  const selected = await client.pickAudioFile();
  if (selected) {
    await audioManager.inspectFile(selected);
  }
});

audioImportButton.addEventListener('click', async () => {
  const imported = await audioManager.importSelected();
  if (imported) {
    showActionBanner('success', t('audio.importSuccess'));
  } else {
    showActionBanner('error', audioManager.actionError || t('audio.importFailed'));
  }
});

audioRemoveButton.addEventListener('click', async () => {
  const cue = audioManager.selectedCue;
  if (!cue || !window.confirm(t('audio.removeConfirm', { cue }))) return;
  const removed = await audioManager.remove(cue);
  if (removed) {
    showActionBanner('success', t('audio.removeSuccess'));
  } else {
    showActionBanner('error', audioManager.actionError || t('audio.removeFailed'));
  }
});

installationsScanButton.addEventListener('click', async () => {
  const before = installations.installations.length;
  const scanned = await installations.scan();
  if (!scanned) {
    showActionBanner('error', installations.errorMessage || t('settings.installationsScanFailed'));
    return;
  }

  await shell.refreshApplicationState();
  await refreshFeatureModules();
  await refreshSettingsDraft();
  renderSettings();
  const added = Math.max(0, installations.installations.length - before);
  showActionBanner('info', added > 0
    ? t('settings.installationsScanAdded', { count: added })
    : t('settings.installationsScanNone'));
});

installationsAddButton.addEventListener('click', async () => {
  const selected = await client.pickFolder();
  if (!selected) {
    return;
  }

  const normalize = (value) => String(value ?? '').replace(/[\\/]+$/, '').toLowerCase();
  let target = installations.installations.find(
    (installation) => normalize(installation.path) === normalize(selected)
  );

  if (target) {
    if (!target.isActive) {
      const activated = await installations.activate(target.id);
      if (!activated) {
        showActionBanner('error', installations.errorMessage || t('settings.installationsActivateFailed'));
        return;
      }

      await shell.refreshApplicationState();
      await refreshFeatureModules();
      target = installations.activeInstallation ?? target;
    }

    if (target.asherInstalled) {
      renderSettings();
      showActionBanner('info', t('settings.installationsAlreadyRegistered', {
        name: target.displayName || target.path
      }));
      return;
    }

    setup.reset();
    await shell.navigateTo('setup');
    return;
  }

  const added = await installations.add(selected);
  if (!added) {
    showActionBanner('error', installations.errorMessage || t('settings.installationsAddFailed'));
    return;
  }

  await shell.refreshApplicationState();
  await refreshFeatureModules();
  await refreshSettingsDraft();

  target = installations.installations.find(
    (installation) => normalize(installation.path) === normalize(selected)
  );

  if (target && !target.isActive) {
    const activated = await installations.activate(target.id);
    if (!activated) {
      showActionBanner('error', installations.errorMessage || t('settings.installationsActivateFailed'));
      return;
    }

    await shell.refreshApplicationState();
    await refreshFeatureModules();
  }

  if (target?.asherInstalled) {
    renderSettings();
    showActionBanner('success', t('settings.installationsAddSuccess'));
    return;
  }

  setup.reset();
  await shell.navigateTo('setup');
});

installationList.addEventListener('change', async (event) => {
  const radio = event.target;
  if (!(radio instanceof HTMLInputElement) || radio.type !== 'radio') {
    return;
  }

  const item = radio.closest('.installation-item');
  const installationId = item?.dataset.installationId;
  if (!installationId) {
    return;
  }

  const activated = await installations.activate(installationId);
  if (!activated) {
    showActionBanner('error', installations.errorMessage || t('settings.installationsActivateFailed'));
    await installations.load();
    return;
  }

  await shell.refreshApplicationState();
  await refreshFeatureModules();
  if (shell.needsInstallation && !shell.applicationState?.anyAsherInstalled) {
    await shell.navigateTo('setup');
    return;
  }

  await refreshSettingsDraft();
  renderSettings();
  showActionBanner('info', t('settings.installationsActivated'));
});
settingsLanguage.addEventListener('change', async () => {
  settings.updateDraft({ language: settingsLanguage.value });
  await persistSettings({ showToast: false });
});
settingsTheme.addEventListener('change', async () => {
  settings.updateDraft({ theme: settingsTheme.value });
  applyTheme(settingsTheme.value === 'Dark' ? 'Dark' : 'Light');
  await persistSettings({ showToast: false });
});
const SHORTCUT_MODIFIER_KEYS = new Set(['Control', 'Alt', 'Shift', 'Meta']);

/** Maps a DOM keydown to the canonical key token understood by the Fullscreen Switch mod. */
function normalizeShortcutKey(event) {
  const key = event.key;
  if (!key) {
    return null;
  }
  if (key === ' ' || event.code === 'Space') {
    return 'Space';
  }
  if (key.startsWith('Arrow')) {
    return key.slice(5);
  }
  if (key === 'Backspace') {
    return 'Backspace';
  }
  if (key === 'Delete') {
    return 'Delete';
  }
  if (key === 'Tab' || key === 'Enter') {
    return key;
  }
  if (/^F\d{1,2}$/.test(key)) {
    return key;
  }
  if (key.length === 1) {
    return key.toUpperCase();
  }
  return key;
}

/** @returns {string | null} */
function shortcutFromEvent(event) {
  if (SHORTCUT_MODIFIER_KEYS.has(event.key)) {
    return null;
  }

  const key = normalizeShortcutKey(event);
  if (!key) {
    return null;
  }

  const parts = [];
  if (event.ctrlKey) parts.push('Ctrl');
  if (event.altKey) parts.push('Alt');
  if (event.shiftKey) parts.push('Shift');
  if (event.metaKey) parts.push('Win');
  parts.push(key);
  return parts.join('+');
}

function formatShortcutDisplay(shortcut) {
  return String(shortcut ?? '')
    .split('+')
    .map((part) => part.trim())
    .filter(Boolean)
    .join(' + ');
}

function shortcutErrorText(result) {
  const code = result?.code;
  if (code) {
    const key = `settings.shortcutError.${code}`;
    const localized = t(key);
    if (localized !== key) {
      return localized;
    }
  }

  return result?.reason || t('settings.shortcutInvalid');
}

function setShortcutStatus(message, isError) {
  settingsShortcutStatus.hidden = !message;
  settingsShortcutStatus.textContent = message ?? '';
  settingsShortcutStatus.classList.toggle('shortcut-status-error', Boolean(isError));
}

function enterShortcutEditing() {
  if (
    shortcutEditing ||
    settingsFullscreenShortcut.disabled ||
    settings.state === 'saving' ||
    settings.state === 'loading'
  ) {
    return;
  }

  shortcutEditing = true;
  shortcutCandidate = null;
  shortcutPreviousValue = settings.draft.fullscreenShortcut || 'Alt+Enter';
  shortcutValidationToken += 1;

  settingsFullscreenShortcut.readOnly = false;
  settingsFullscreenShortcut.value = '';
  settingsFullscreenShortcut.placeholder = t('settings.shortcutWaiting');
  settingsFullscreenShortcut.classList.add('shortcut-editing');
  settingsShortcutActions.hidden = false;
  settingsShortcutConfirm.disabled = true;
  setShortcutStatus(t('settings.shortcutWaiting'), false);
  settingsFullscreenShortcut.focus();
}

function exitShortcutEditing(restoreValue) {
  shortcutEditing = false;
  shortcutCandidate = null;
  shortcutValidationToken += 1;

  settingsFullscreenShortcut.readOnly = true;
  settingsFullscreenShortcut.placeholder = '';
  settingsFullscreenShortcut.classList.remove('shortcut-editing', 'shortcut-invalid');
  settingsShortcutActions.hidden = true;
  settingsShortcutConfirm.disabled = true;
  setShortcutStatus('', false);

  if (restoreValue) {
    settingsFullscreenShortcut.value = formatShortcutDisplay(shortcutPreviousValue);
  }
}

async function applyShortcutCandidate(candidate) {
  const token = ++shortcutValidationToken;
  settingsFullscreenShortcut.value = formatShortcutDisplay(candidate);

  try {
    const response = await client.invoke(
      'validateFullscreenShortcut',
      { shortcut: candidate },
      { allowFailure: true }
    );
    if (token !== shortcutValidationToken || !shortcutEditing) {
      return;
    }

    const result = response?.result;
    if (result?.isValid) {
      shortcutCandidate = result.normalized;
      settingsFullscreenShortcut.value = formatShortcutDisplay(result.normalized);
      settingsFullscreenShortcut.classList.remove('shortcut-invalid');
      settingsShortcutConfirm.disabled = false;
      setShortcutStatus('', false);
      return;
    }

    shortcutCandidate = null;
    settingsShortcutConfirm.disabled = true;
    settingsFullscreenShortcut.classList.add('shortcut-invalid');
    setShortcutStatus(shortcutErrorText(result), true);
  } catch (err) {
    if (token !== shortcutValidationToken || !shortcutEditing) {
      return;
    }

    shortcutCandidate = null;
    settingsShortcutConfirm.disabled = true;
    settingsFullscreenShortcut.classList.add('shortcut-invalid');
    setShortcutStatus(classifyError(err).message, true);
  }
}

async function confirmShortcutEditing() {
  if (!shortcutEditing || !shortcutCandidate) {
    return;
  }

  const shortcut = shortcutCandidate;
  settings.updateDraft({ fullscreenShortcut: shortcut });
  const saved = await persistSettings({ showToast: false });

  if (!saved) {
    await settings.loadFromHost({ keepStatus: true });
    exitShortcutEditing(true);
    syncSettingsForm();
    return;
  }

  exitShortcutEditing(false);
  syncSettingsForm();
  showActionBanner('success', t('settings.shortcutSaved', {
    shortcut: formatShortcutDisplay(shortcut)
  }));
}

function cancelShortcutEditing() {
  if (!shortcutEditing) {
    return;
  }

  exitShortcutEditing(true);
}

settingsGameLanguageEnabled.addEventListener('change', async () => {
  settings.updateDraft({ gameLanguageEnabled: settingsGameLanguageEnabled.checked });
  syncSettingsForm();
  await persistSettings({ showToast: false });
});
settingsGameLanguage.addEventListener('change', async () => {
  settings.updateDraft({ gameLanguage: settingsGameLanguage.value });
  await persistSettings({ showToast: false });
});
settingsFullscreenShortcutEnabled.addEventListener('change', async () => {
  if (!settingsFullscreenShortcutEnabled.checked) {
    cancelShortcutEditing();
  }

  settings.updateDraft({ fullscreenShortcutEnabled: settingsFullscreenShortcutEnabled.checked });
  syncSettingsForm();
  await persistSettings({ showToast: false });
});
settingsRichPresenceEnabled.addEventListener('change', async () => {
  settings.updateDraft({ richPresenceEnabled: settingsRichPresenceEnabled.checked });
  syncSettingsForm();
  await persistSettings({ showToast: false });
});

settingsPresencePreviewMode.addEventListener('change', () => updatePresencePreview());

settingsPresencePresetRadios.forEach((radio) => {
  radio.addEventListener('change', async () => {
    if (!radio.checked) {
      return;
    }

    const changes = { richPresencePreset: radio.value };
    if (radio.value !== 'custom') {
      const flags = presetFlags(radio.value);
      changes.richPresenceShowRegion = flags.region;
      changes.richPresenceShowLevel = flags.level;
      changes.richPresenceShowProgress = flags.progress;
      changes.richPresenceShowGold = flags.gold;
      changes.richPresenceShowQuests = flags.quests;
    }

    settings.updateDraft(changes);
    syncSettingsForm();
    await persistSettings({ showToast: false });
  });
});

function bindPresenceToken(input, key) {
  input.addEventListener('change', async () => {
    settings.updateDraft({ richPresencePreset: 'custom', [key]: input.checked });
    syncSettingsForm();
    await persistSettings({ showToast: false });
  });
}

bindPresenceToken(settingsPresenceRegion, 'richPresenceShowRegion');
bindPresenceToken(settingsPresenceLevel, 'richPresenceShowLevel');
bindPresenceToken(settingsPresenceProgress, 'richPresenceShowProgress');
bindPresenceToken(settingsPresenceGold, 'richPresenceShowGold');
bindPresenceToken(settingsPresenceQuests, 'richPresenceShowQuests');

settingsPresenceTimer.addEventListener('change', async () => {
  settings.updateDraft({ richPresenceShowTimer: settingsPresenceTimer.checked });
  syncSettingsForm();
  await persistSettings({ showToast: false });
});

settingsPresenceReset.addEventListener('click', async () => {
  settings.updateDraft({ ...PRESENCE_DEFAULT_SETTINGS });
  syncSettingsForm();
  await persistSettings({ toastKind: 'info', successMessage: t('settings.richPresenceResetDone') });
});
settingsFullscreenShortcut.addEventListener('dblclick', () => enterShortcutEditing());
settingsFullscreenShortcut.addEventListener('keydown', (event) => {
  if (!shortcutEditing) {
    return;
  }

  event.preventDefault();
  event.stopPropagation();

  if (event.key === 'Escape') {
    cancelShortcutEditing();
    return;
  }

  if (SHORTCUT_MODIFIER_KEYS.has(event.key)) {
    setShortcutStatus(t('settings.shortcutWaiting'), false);
    return;
  }

  const candidate = shortcutFromEvent(event);
  if (!candidate) {
    return;
  }

  void applyShortcutCandidate(candidate);
});
settingsShortcutConfirm.addEventListener('click', () => confirmShortcutEditing());
settingsShortcutCancel.addEventListener('click', () => cancelShortcutEditing());

settingsResetButton.addEventListener('click', async () => {
  settings.resetDraft();
  syncSettingsForm();
  applyThemeFromSettings(settings.draft);
  await persistSettings({ toastKind: 'info', successMessage: t('settings.resetDone') });
});

/**
 * @param {{ status?: string, version?: string, downloadUrl?: string, releaseUrl?: string, canApplyInPlace?: boolean, message?: string, silent?: boolean }} info
 */
function applyUpdaterStatus(info) {
  latestUpdateInfo = info ?? null;
  if (!settingsUpdateStatus) {
    return;
  }

  const status = info?.status;
  if (!status || status === 'checking') {
    settingsUpdateStatus.hidden = status !== 'checking';
    settingsUpdateStatus.textContent = status === 'checking' ? t('settings.updateChecking') : '';
  } else if (status === 'up-to-date') {
    settingsUpdateStatus.hidden = false;
    settingsUpdateStatus.textContent = t('settings.updateUpToDate');
  } else if (status === 'available') {
    settingsUpdateStatus.hidden = false;
    settingsUpdateStatus.textContent = t('settings.updateAvailable', {
      version: info.version ?? ''
    });
  } else if (status === 'available-manual') {
    settingsUpdateStatus.hidden = false;
    settingsUpdateStatus.textContent = t('settings.updateManual', {
      version: info.version ?? ''
    });
  } else if (status === 'downloading' || status === 'extracting') {
    settingsUpdateStatus.hidden = false;
    settingsUpdateStatus.textContent = t('settings.updateDownloading');
  } else if (status === 'installing' || status === 'ready-to-install') {
    settingsUpdateStatus.hidden = false;
    settingsUpdateStatus.textContent = t('settings.updateInstalling');
  } else if (status === 'unavailable') {
    settingsUpdateStatus.hidden = false;
    settingsUpdateStatus.textContent = info.message || t('settings.updateUnavailable');
  } else if (status === 'error') {
    settingsUpdateStatus.hidden = false;
    settingsUpdateStatus.textContent = t('settings.updateError', {
      message: info.message || 'unknown'
    });
  } else {
    settingsUpdateStatus.hidden = true;
    settingsUpdateStatus.textContent = '';
  }

  if (settingsApplyUpdateButton) {
    settingsApplyUpdateButton.hidden = !(
      status === 'available' &&
      info?.canApplyInPlace &&
      info?.downloadUrl
    );
  }
  if (settingsOpenReleaseButton) {
    settingsOpenReleaseButton.hidden = !(
      (status === 'available' || status === 'available-manual') &&
      info?.releaseUrl
    );
  }

  if (!info?.silent && status === 'up-to-date') {
    showActionBanner('info', t('settings.updateUpToDate'));
  } else if (!info?.silent && status === 'available') {
    showActionBanner(
      'info',
      t('settings.updateAvailable', { version: info.version ?? '' })
    );
  } else if (!info?.silent && status === 'error' && info.message) {
    showActionBanner('error', t('settings.updateError', { message: info.message }));
  }
}

if (settingsCheckUpdatesButton) {
  settingsCheckUpdatesButton.addEventListener('click', async () => {
    settingsCheckUpdatesButton.disabled = true;
    try {
      const gameFolderPath = settings.draft?.gameFolderPath || shell.applicationState?.settings?.gameFolderPath;
      const result = await client.checkForUpdates({
        silent: false,
        gameFolderPath
      });
      applyUpdaterStatus(result);
    } finally {
      settingsCheckUpdatesButton.disabled = false;
    }
  });
}

if (settingsApplyUpdateButton) {
  settingsApplyUpdateButton.addEventListener('click', async () => {
    if (!latestUpdateInfo?.downloadUrl) {
      return;
    }
    const gameFolderPath =
      settings.draft?.gameFolderPath || shell.applicationState?.settings?.gameFolderPath;
    settingsApplyUpdateButton.disabled = true;
    try {
      const result = await client.downloadAndApplyUpdate({
        downloadUrl: latestUpdateInfo.downloadUrl,
        gameFolderPath
      });
      applyUpdaterStatus(result);
    } finally {
      settingsApplyUpdateButton.disabled = false;
    }
  });
}

if (settingsOpenReleaseButton) {
  settingsOpenReleaseButton.addEventListener('click', async () => {
    await client.openReleasePage(latestUpdateInfo?.releaseUrl);
  });
}

client.onUpdaterStatus((payload) => {
  applyUpdaterStatus(payload);
});

sidebarToggle.addEventListener('click', () => {
  shell.toggleSidebar();
});

retryHostButton.addEventListener('click', async () => {
  retryHostButton.disabled = true;
  try {
    await shell.retryHost();
  } finally {
    retryHostButton.disabled = false;
  }
});

preflightInstallButton.addEventListener('click', () => runPreflightInstall());

preflightContinueButton.addEventListener('click', async () => {
  preflightContinueButton.disabled = true;
  try {
    await shell.retryPreflight();
    renderShell();
  } finally {
    preflightContinueButton.disabled = false;
  }
});

preflightRetryButton.addEventListener('click', async () => {
  preflightRetryButton.disabled = true;
  try {
    await shell.retryPreflight();
    renderShell();
  } finally {
    preflightRetryButton.disabled = false;
  }
});

client.onPreflightProgress((progress) => {
  if (progress?.message) {
    preflightProgress.hidden = false;
    preflightProgress.textContent = progress.details
      ? `${progress.message}\n${progress.details}`
      : progress.message;
  }
});

populateLanguageSelect();
applyDataIcons();
applyLocalizedText();

await shell.start();
applyAppearanceFromShell();
applyLocalizedText();
await loadSettingsAppVersion();

