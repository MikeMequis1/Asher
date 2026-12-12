/**
 * i18n audit: every key referenced by index.html / app.js / other renderer modules must exist in
 * all three languages. Run: node scripts/i18n-audit.mjs
 */
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const renderer = path.join(root, 'src', 'renderer');

const source = fs.readFileSync(path.join(renderer, 'localization.js'), 'utf8');
const blocks = {};
for (const lang of ['en-US', 'pt-BR', 'es-ES']) {
  const start = source.indexOf(`'${lang}': {`);
  const next = ['en-US', 'pt-BR', 'es-ES']
    .filter((other) => other !== lang)
    .map((other) => source.indexOf(`'${other}': {`, start + 1))
    .filter((index) => index > start)
    .sort((a, b) => a - b)[0];
  const end = next ?? source.lastIndexOf('};');
  const body = source.slice(start, end);
  const keys = new Set();
  for (const match of body.matchAll(/^\s*'([A-Za-z0-9_.]+)':/gm)) keys.add(match[1]);
  blocks[lang] = keys;
}

const files = fs
  .readdirSync(renderer)
  .filter((file) => file.endsWith('.js'))
  .map((file) => [file, fs.readFileSync(path.join(renderer, file), 'utf8')]);

const used = new Map();
const register = (key, file) => {
  if (!key.includes('<')) used.set(key, file);
};
for (const [file, text] of files) {
  for (const match of text.matchAll(/data-i18n(?:-placeholder|-aria|-title)?="([^"]+)"/g)) {
    register(match[1], file);
  }
  for (const match of text.matchAll(/\bt\('([A-Za-z0-9_.]+)'/g)) register(match[1], file);
  for (const match of text.matchAll(/'((?:settings|install|uninstall|manager|audio|contentPatcher|home|nav|presence|moduleStatus|welcome|setup|preflight|shell|common|action|mods)\.[A-Za-z0-9_.]+)'/g)) {
    register(match[1], file);
  }
}

const report = { missingAnywhere: [], missingPerLanguage: {}, extraInEnglish: [] };
for (const [key, file] of used) {
  const present = ['en-US', 'pt-BR', 'es-ES'].filter((lang) => blocks[lang].has(key));
  if (present.length === 0) report.missingAnywhere.push({ key, file });
  else if (present.length < 3) {
    report.missingPerLanguage[key] = {
      file,
      missing: ['en-US', 'pt-BR', 'es-ES'].filter((lang) => !blocks[lang].has(key))
    };
  }
}

report.extraInEnglish = [...blocks['en-US']].filter(
  (key) => !blocks['pt-BR'].has(key) || !blocks['es-ES'].has(key)
);

// Progress codes come from C# as stable strings; each one needs a progress.* translation.
const serviceFile = path.join(
  root,
  '..',
  'Asher.Services',
  'Implementations',
  'GameInstallationService.cs'
);
const progressCodes = [];
if (fs.existsSync(serviceFile)) {
  const service = fs.readFileSync(serviceFile, 'utf8');
  for (const line of service.split('\n')) {
    if (!line.includes('Code =')) continue;
    for (const match of line.matchAll(/"([a-z]+(?:\.[a-z]+)+)"/g)) progressCodes.push(match[1]);
  }
}
const missingProgressKeys = [];
for (const code of new Set(progressCodes)) {
  const key = `progress.${code}`;
  const missing = ['en-US', 'pt-BR', 'es-ES'].filter((lang) => !blocks[lang].has(key));
  if (missing.length) missingProgressKeys.push({ code, missing });
}
report.missingProgressKeys = missingProgressKeys;

// Opt-in module result codes come from C#; each failure code needs a localized message.
const moduleCodeFiles = [
  path.join(root, '..', 'Asher.Services', 'Implementations', 'PatchManagerService.cs'),
  path.join(root, '..', 'Asher.Services', 'Application', 'AsherApplication.cs')
];
const moduleErrorCodes = [];
for (const file of moduleCodeFiles) {
  if (!fs.existsSync(file)) continue;
  const source = fs.readFileSync(file, 'utf8');
  for (const match of source.matchAll(/ModuleInstallResult\.Fail\("([a-z_]+)"/g)) {
    moduleErrorCodes.push(match[1]);
  }
  for (const match of source.matchAll(/Code = "([a-z_]+)"/g)) moduleErrorCodes.push(match[1]);
}
const missingModuleKeys = [];
for (const code of new Set(moduleErrorCodes)) {
  const key = `manager.optIn.error.${code}`;
  const missing = ['en-US', 'pt-BR', 'es-ES'].filter((lang) => !blocks[lang].has(key));
  if (missing.length) missingModuleKeys.push({ code, missing });
}
report.missingModuleKeys = missingModuleKeys;

console.log(
  `[i18n] ${blocks['en-US'].size} keys x 3 languages, ${used.size} referenced, ` +
    `${report.missingAnywhere.length} missing, ${Object.keys(report.missingPerLanguage).length} partial, ` +
    `${report.missingProgressKeys.length} progress codes untranslated, ` +
    `${report.missingModuleKeys.length} module codes untranslated`
);
if (
  report.missingAnywhere.length ||
  Object.keys(report.missingPerLanguage).length ||
  report.missingProgressKeys.length ||
  report.missingModuleKeys.length
) {
  console.log(JSON.stringify(report, null, 2));
}
process.exitCode =
  report.missingAnywhere.length ||
  Object.keys(report.missingPerLanguage).length ||
  report.missingProgressKeys.length ||
  report.missingModuleKeys.length
    ? 1
    : 0;
