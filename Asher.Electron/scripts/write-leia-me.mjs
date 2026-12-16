/**
 * Generates LEIA-ME.txt (the manager readme shipped with the packaged app).
 *
 * The package build calls writeLeiaMe() from after-pack-windows.cjs so the same file is present
 * in win-unpacked/, the portable zip and the NSIS installer. Running this script directly only
 * writes a copy into repo-root Distribution/ for local inspection.
 */
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const electronRoot = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const repoRoot = path.resolve(electronRoot, '..');
const packageJson = JSON.parse(fs.readFileSync(path.join(electronRoot, 'package.json'), 'utf8'));

const LEGACY_MODULES = new Set(['Asher.Patching.Audio.dll', 'Asher.Patching.Audio']);
const HIDDEN_DEPENDENCIES = new Map([
  ['Asher.Patching.SessionState.dll', 'Asher.Patching.RichPresence.dll']
]);

function readCSharpStringArray(source, propertyName) {
  const pattern = new RegExp(
    `${propertyName}\\s*\\{\\s*get;\\s*\\}\\s*=\\s*new\\[\\]\\s*\\{([\\s\\S]*?)\\};`
  );
  const match = pattern.exec(source);
  if (!match) {
    throw new Error(`Could not find ${propertyName} in WindowsRuntimeDeployment.cs`);
  }
  return [...match[1].matchAll(/"([^"]+)"/g)].map((entry) => entry[1]);
}

function readModMetadata(root, fileName) {
  const baseName = fileName.replace(/\.dll$/i, '');
  const modInfoPath = path.join(root, 'Patches', baseName, 'ModInfo.cs');
  if (fs.existsSync(modInfoPath)) {
    const source = fs.readFileSync(modInfoPath, 'utf8');
    const displayName = /public\s+const\s+string\s+DisplayName\s*=\s*"([^"]+)"\s*;/.exec(source)?.[1];
    const description = /public\s+const\s+string\s+Description\s*=\s*"([^"]+)"\s*;/.exec(source)?.[1];
    if (displayName && description) {
      return { fileName, name: displayName, description };
    }
  }

  if (baseName === 'Asher.Patching.MusicReplacer') {
    return {
      fileName,
      name: 'Music Replacer',
      description: 'Replaces configured Dust music cues with WAV, MP3, M4A/AAC or ADTS AAC assets'
    };
  }

  throw new Error(`Missing ModInfo.cs DisplayName/Description for default module ${fileName}`);
}

/**
 * Read the real default-mod lists and display metadata from the source tree.
 * @param {string} [root]
 */
export function loadDefaultModInventory(root = repoRoot) {
  const deploymentPath = path.join(root, 'Asher.Services', 'Platform', 'WindowsRuntimeDeployment.cs');
  const deploymentSource = fs.readFileSync(deploymentPath, 'utf8');
  const enabledFiles = readCSharpStringArray(deploymentSource, 'DefaultModFiles');
  const disabledFiles = readCSharpStringArray(deploymentSource, 'DefaultDisabledModFiles');
  const allFiles = [...enabledFiles, ...disabledFiles];

  for (const legacyName of LEGACY_MODULES) {
    if (allFiles.some((fileName) => fileName.toLowerCase() === legacyName.toLowerCase())) {
      throw new Error(`Legacy module must not be part of the default inventory: ${legacyName}`);
    }
  }
  const duplicate = allFiles.find((fileName, index) => allFiles.indexOf(fileName) !== index);
  if (duplicate) {
    throw new Error(`Default module appears more than once: ${duplicate}`);
  }
  for (const dependencyFile of HIDDEN_DEPENDENCIES.keys()) {
    if (!enabledFiles.includes(dependencyFile)) {
      throw new Error(`Hidden dependency ${dependencyFile} is not enabled by default`);
    }
  }
  for (const [dependencyFile, ownerFile] of HIDDEN_DEPENDENCIES) {
    if (!enabledFiles.includes(ownerFile)) {
      throw new Error(`Hidden dependency ${dependencyFile} has missing owner ${ownerFile}`);
    }
  }

  const describe = (fileName) => readModMetadata(root, fileName);
  return {
    enabled: enabledFiles
      .filter((fileName) => !HIDDEN_DEPENDENCIES.has(fileName))
      .map(describe),
    disabled: disabledFiles.map(describe),
    hidden: enabledFiles
      .filter((fileName) => HIDDEN_DEPENDENCIES.has(fileName))
      .map((fileName) => ({
        ...describe(fileName),
        dependencyOf: HIDDEN_DEPENDENCIES.get(fileName)
      }))
  };
}

/**
 * @param {string} [version]
 * @param {string} [root]
 * @returns {string}
 */
export function buildLeiaMe(version = packageJson.version, root = repoRoot) {
  const inventory = loadDefaultModInventory(root);
  const formatModules = (modules) =>
    modules
      .map((mod) => `- ${mod.name} (${mod.fileName.replace(/\.dll$/i, '')}): ${mod.description}`)
      .join('\n');
  const hiddenNames = inventory.hidden.map((mod) => mod.name).join(', ');
  const hiddenOwners = [
    ...new Set(
      inventory.hidden.map((mod) =>
        inventory.enabled.find((entry) => entry.fileName === mod.dependencyOf)?.name ?? mod.dependencyOf
      )
    )
  ].join(', ');

  return `================================================================
   ASHER - MOD MANAGER PARA DUST: AN ELYSIAN TAIL
================================================================
Versao: ${version}

COMO USAR
---------------------------------------------------------
1. Execute Asher.exe
2. Siga o assistente de instalacao
3. O Asher detecta automaticamente a pasta do jogo
4. Apos instalar, inicie o jogo pelo gerenciador ou pelo Steam/GOG

CONTEUDO DESTA PASTA
---------------------------------------------------------
Asher.exe                 Gerenciador (instalador + mod manager)
resources/                Electron, Asher.Host (backend) e payload de instalacao
LICENSE                   Licenca MIT do projeto Asher
THIRD-PARTY-NOTICES.md    Avisos de componentes de terceiros
licenses/                 Textos integrais de licencas de terceiros

REQUISITOS
---------------------------------------------------------
- Windows 10 ou superior (x64)
- XNA Framework 4.0 (normalmente instalado com o Dust)
- Dust: An Elysian Tail instalado (Steam, GOG ou Humble Bundle)

IMPORTANTE
---------------------------------------------------------
- Um backup do executavel do jogo e criado na instalacao
- O jogo nao e modificado permanentemente; a desinstalacao restaura o original
- Mods sao carregados quando o jogo inicia pelo launcher
- O Asher e um projeto comunitario nao oficial, sem afiliacao com os criadores ou publicadores de Dust: An Elysian Tail
- Nenhum executavel, asset ou dado do jogo Dust e redistribuido pelo Asher

MODS HABILITADOS POR PADRAO
---------------------------------------------------------
${formatModules(inventory.enabled)}

DEPENDENCIA INTERNA
---------------------------------------------------------
${hiddenNames || 'Nenhuma'}: instalado e habilitado automaticamente como dependencia de ${hiddenOwners || 'outro modulo'}; nao aparece como mod independente no Patch Manager.

MODS DESABILITADOS POR PADRAO
---------------------------------------------------------
Os mods abaixo sao instalados desabilitados em Asher/Mods/disabled e podem ser habilitados no Patch Manager:
${formatModules(inventory.disabled)}

ESTRUTURA APOS INSTALACAO NO JOGO
---------------------------------------------------------
GameFolder/
  DustAET.exe              (Asher Launcher)
  DustAET.real.exe         (executavel original renomeado)
  Uninstall-Asher.cmd      (recuperacao sem o gerenciador)
  Asher/
    Asher.Runtime.dll
    Asher.SDK.dll
    0Harmony.dll
    Mods/                  (mods ativos)
    Mods/disabled/         (mods padrao desabilitados)
    AsherLogs/             (logs do runtime)

COMO DESINSTALAR
---------------------------------------------------------
- Pelo gerenciador: Configuracoes > Remocao > Desinstalacao segura
- Sem o gerenciador: execute Uninstall-Asher.cmd na pasta do jogo

LICENCA E AVISOS
---------------------------------------------------------
- O codigo do Asher e licenciado sob a licenca MIT; veja LICENSE
- Componentes de terceiros mantem suas proprias licencas; veja THIRD-PARTY-NOTICES.md e licenses/third-party/
- O pacote Electron inclui LICENSE.electron.txt e LICENSES.chromium.html
- O build nao proprietario do FFmpeg tem codigo-fonte correspondente em Asher-${version}-ffmpeg-source.zip, distribuido junto com a release; veja licenses/third-party/ffmpeg/SOURCE-OFFER.txt
- A licenca MIT do Asher nao concede direitos sobre Dust: An Elysian Tail, seus assets, musicas, texturas, executavel ou marcas

SUPORTE
---------------------------------------------------------
- Logs: [GameFolder]\\Asher\\AsherLogs\\
- Repositorio do projeto: reporte bugs com o log mais recente

Versao: ${version}
`;
}

/**
 * @param {string} destDir
 * @param {string} [version]
 * @returns {string}
 */
export function writeLeiaMe(destDir, version = packageJson.version) {
  fs.mkdirSync(destDir, { recursive: true });
  const target = path.join(destDir, 'LEIA-ME.txt');
  fs.writeFileSync(target, buildLeiaMe(version), 'utf8');
  return target;
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  const target = writeLeiaMe(path.join(repoRoot, 'Distribution'));
  console.error(`[leia-me] wrote ${target}`);
}
