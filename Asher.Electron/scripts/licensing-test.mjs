/**
 * Licensing verification tests (positive + negative).
 * Run: node --test scripts/licensing-test.mjs
 */
import assert from 'node:assert/strict';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import test from 'node:test';
import { spawnSync } from 'node:child_process';
import {
  distributedAssetClassificationFailures,
  distributedComponents,
  licenseFileFailures,
  loadInventory,
  readExpectedLinuxModules,
  repoRoot,
  requiredPackageRootFiles,
  validateLinuxPayloadDir,
  validateManagerPackageDir,
  validatePackageListing,
  validateRepository,
  validateRuntimePayload
} from './licensing-lib.mjs';
import { validateSbom } from './validate-sbom.mjs';
import { mergeInventory } from './generate-sbom.mjs';

const inventory = loadInventory();

function createWindowsPackageFixture() {
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'asher-license-pkg-'));
  for (const relative of requiredPackageRootFiles(inventory)) {
    const source = path.join(repoRoot, relative);
    if (!fs.existsSync(source)) continue;
    const target = path.join(dir, relative);
    fs.mkdirSync(path.dirname(target), { recursive: true });
    fs.copyFileSync(source, target);
  }
  fs.writeFileSync(
    path.join(dir, 'LICENSE.electron.txt'),
    'Copyright (c) Electron contributors\nPermission is hereby granted...'
  );
  fs.writeFileSync(
    path.join(dir, 'LICENSES.chromium.html'),
    'Chromium software is made available as source code\n' +
      'Node.js is licensed for use as follows\n' +
      'FFmpeg license\n' +
      'Chromium notices '.repeat(200)
  );
  fs.mkdirSync(path.join(dir, 'resources'), { recursive: true });
  fs.writeFileSync(path.join(dir, 'resources', 'elevate.exe'), 'elevate-helper');

  const payload = path.join(dir, 'resources', 'asher-host', 'install-payload');
  const audio = path.join(payload, 'DefaultMods', 'Asher.Patching.MusicReplacer');
  fs.mkdirSync(audio, { recursive: true });
  fs.copyFileSync(
    path.join(repoRoot, 'Asher.Host', 'THIRD-PARTY-NOTICES.md'),
    path.join(payload, 'THIRD-PARTY-NOTICES.md')
  );
  fs.copyFileSync(
    path.join(repoRoot, 'Patches', 'Asher.Patching.MusicReplacer', 'native', 'FAudio.dll'),
    path.join(audio, 'FAudio.dll')
  );
  fs.copyFileSync(
    path.join(repoRoot, 'Patches', 'Asher.Patching.MusicReplacer', 'native', 'LICENSE'),
    path.join(audio, 'LICENSE')
  );
  fs.copyFileSync(
    path.join(repoRoot, 'Patches', 'Asher.Patching.MusicReplacer', 'native', 'THIRD-PARTY-NOTICES.md'),
    path.join(audio, 'THIRD-PARTY-NOTICES.md')
  );
  return dir;
}

test('repository licensing files pass verification', () => {
  assert.deepEqual(validateRepository(), []);
});

test('valid Windows package layout passes, missing/tampered notices fail', () => {
  const dir = createWindowsPackageFixture();
  try {
    assert.deepEqual(validateManagerPackageDir(dir, 'windows', inventory), []);

    const notice = path.join(dir, 'THIRD-PARTY-NOTICES.md');
    const savedNotice = fs.readFileSync(notice);
    fs.rmSync(notice);
    assert.ok(
      validateManagerPackageDir(dir, 'windows', inventory).some((message) =>
        message.includes('THIRD-PARTY-NOTICES.md')
      )
    );
    fs.writeFileSync(notice, savedNotice);

    const faudioLicense = path.join(
      dir,
      'resources',
      'asher-host',
      'install-payload',
      'DefaultMods',
      'Asher.Patching.MusicReplacer',
      'LICENSE'
    );
    const savedFa = fs.readFileSync(faudioLicense);
    fs.writeFileSync(faudioLicense, 'tampered');
    assert.ok(
      validateManagerPackageDir(dir, 'windows', inventory).some((message) =>
        message.includes('hash mismatch')
      )
    );
    fs.writeFileSync(faudioLicense, savedFa);

    fs.rmSync(faudioLicense);
    assert.ok(
      validateRuntimePayload(
        path.join(dir, 'resources', 'asher-host', 'install-payload'),
        'windows',
        inventory
      ).some((message) => message.includes('LICENSE'))
    );

    fs.copyFileSync(
      path.join(repoRoot, 'Patches', 'Asher.Patching.MusicReplacer', 'native', 'LICENSE'),
      faudioLicense
    );
    const elevatePath = path.join(dir, 'resources', 'elevate.exe');
    const savedElevate = fs.readFileSync(elevatePath);
    fs.rmSync(elevatePath);
    assert.ok(
      validateManagerPackageDir(dir, 'windows', inventory).some((message) =>
        message.includes('resources/elevate.exe')
      )
    );
    fs.writeFileSync(elevatePath, savedElevate);

    const redundant = path.join(dir, 'LICENSE.txt');
    fs.writeFileSync(redundant, 'redundant');
    assert.ok(
      validateManagerPackageDir(dir, 'windows', inventory).some((message) =>
        message.includes('redundant license file')
      )
    );
    fs.rmSync(redundant);
  } finally {
    fs.rmSync(dir, { recursive: true, force: true });
  }
});

function createLinuxPackageFixture() {
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'asher-license-linux-pkg-'));
  for (const relative of requiredPackageRootFiles(inventory)) {
    const source = path.join(repoRoot, relative);
    if (!fs.existsSync(source)) continue;
    const target = path.join(dir, relative);
    fs.mkdirSync(path.dirname(target), { recursive: true });
    fs.copyFileSync(source, target);
  }
  fs.writeFileSync(
    path.join(dir, 'LICENSE.electron.txt'),
    'Copyright (c) Electron contributors\nPermission is hereby granted...'
  );
  fs.writeFileSync(
    path.join(dir, 'LICENSES.chromium.html'),
    'Chromium software is made available as source code\n' +
      'Node.js is licensed for use as follows\n' +
      'FFmpeg license\n' +
      'Chromium notices '.repeat(200)
  );
  const payload = path.join(dir, 'resources', 'asher-host', 'install-payload');
  const modsDir = path.join(payload, 'DefaultMods');
  fs.mkdirSync(modsDir, { recursive: true });
  fs.copyFileSync(
    path.join(repoRoot, 'Asher.Host', 'THIRD-PARTY-NOTICES.md'),
    path.join(payload, 'THIRD-PARTY-NOTICES.md')
  );
  for (const mod of readExpectedLinuxModules(repoRoot)) {
    fs.writeFileSync(path.join(modsDir, `${mod}.dll`), 'module');
  }
  return dir;
}

test('Linux package listing requires root legal files, Electron notices, runtime notice and complete modules', () => {
  const valid = [
    'Asher-2.2.0-linux-x64/LICENSE',
    'Asher-2.2.0-linux-x64/THIRD-PARTY-NOTICES.md',
    'Asher-2.2.0-linux-x64/LICENSE.electron.txt',
    'Asher-2.2.0-linux-x64/LICENSES.chromium.html',
    'Asher-2.2.0-linux-x64/licenses/third-party/harmony/LICENSE.txt',
    'Asher-2.2.0-linux-x64/licenses/third-party/monomod/LICENSE.txt',
    'Asher-2.2.0-linux-x64/licenses/third-party/mono-cecil/LICENSE.txt',
    'Asher-2.2.0-linux-x64/licenses/third-party/faudio/LICENSE.txt',
    'Asher-2.2.0-linux-x64/licenses/third-party/newtonsoft-json/LICENSE.md',
    'Asher-2.2.0-linux-x64/licenses/third-party/system-reflection-metadataloadcontext/LICENSE.TXT',
    'Asher-2.2.0-linux-x64/licenses/third-party/system-reflection-metadataloadcontext/THIRD-PARTY-NOTICES.TXT',
    'Asher-2.2.0-linux-x64/licenses/third-party/dotnet-runtime/LICENSE.TXT',
    'Asher-2.2.0-linux-x64/licenses/third-party/dotnet-runtime/THIRD-PARTY-NOTICES.TXT',
    'Asher-2.2.0-linux-x64/licenses/third-party/electron/LICENSE.txt',
    'Asher-2.2.0-linux-x64/licenses/third-party/ffmpeg/SOURCE-OFFER.txt',
    'Asher-2.2.0-linux-x64/licenses/third-party/elevate/LICENSE.txt',
    'Asher-2.2.0-linux-x64/licenses/third-party/material-symbols/LICENSE',
    'Asher-2.2.0-linux-x64/resources/asher-host/install-payload/THIRD-PARTY-NOTICES.md',
    ...readExpectedLinuxModules(repoRoot).map(
      (mod) => `Asher-2.2.0-linux-x64/resources/asher-host/install-payload/DefaultMods/${mod}.dll`
    )
  ];
  assert.deepEqual(validatePackageListing(valid, 'linux', inventory), []);

  const missingNotice = valid.filter(
    (entry) => !entry.endsWith('THIRD-PARTY-NOTICES.md') || !entry.includes('install-payload')
  );
  assert.ok(
    validatePackageListing(missingNotice, 'linux', inventory).some((message) =>
      message.includes('install-payload/THIRD-PARTY-NOTICES.md')
    )
  );
  const missingModule = valid.filter((entry) => !entry.endsWith('Asher.Patching.ContentPatcher.dll'));
  assert.ok(
    validatePackageListing(missingModule, 'linux', inventory).some((message) =>
      message.includes('missing expected module: Asher.Patching.ContentPatcher.dll')
    )
  );
  const withAudio = [
    ...valid,
    'Asher-2.2.0-linux-x64/resources/asher-host/install-payload/DefaultMods/Asher.Patching.MusicReplacer.dll'
  ];
  assert.ok(
    validatePackageListing(withAudio, 'linux', inventory).some((message) =>
      message.includes('Windows-only MusicReplacer module')
    )
  );
});

test('valid Linux package directory requires complete payload, runtime notice and legal files', () => {
  const dir = createLinuxPackageFixture();
  try {
    assert.deepEqual(validateManagerPackageDir(dir, 'linux', inventory), []);
    const payload = path.join(dir, 'resources', 'asher-host', 'install-payload');
    const contentPatcher = path.join(payload, 'DefaultMods', 'Asher.Patching.ContentPatcher.dll');
    fs.rmSync(contentPatcher);
    assert.ok(
      validateManagerPackageDir(dir, 'linux', inventory).some((message) =>
        message.includes('missing expected module: Asher.Patching.ContentPatcher.dll')
      )
    );
    fs.writeFileSync(contentPatcher, 'module');

    fs.writeFileSync(
      path.join(payload, 'DefaultMods', 'Asher.Patching.MusicReplacer.dll'),
      'windows-only'
    );
    assert.ok(
      validateLinuxPayloadDir(payload, inventory).some((message) =>
        message.includes('Windows-only MusicReplacer module')
      )
    );
    fs.rmSync(path.join(payload, 'DefaultMods', 'Asher.Patching.MusicReplacer.dll'));

    fs.writeFileSync(path.join(payload, 'FNA.dll'), 'compile-reference');
    assert.ok(
      validateLinuxPayloadDir(payload, inventory).some((message) =>
        message.includes('FNA reference assembly')
      )
    );
    fs.rmSync(path.join(payload, 'FNA.dll'));

    fs.rmSync(path.join(payload, 'THIRD-PARTY-NOTICES.md'));
    assert.ok(
      validateManagerPackageDir(dir, 'linux', inventory).some((message) =>
        message.includes('THIRD-PARTY-NOTICES.md')
      )
    );
    fs.copyFileSync(
      path.join(repoRoot, 'Asher.Host', 'THIRD-PARTY-NOTICES.md'),
      path.join(payload, 'THIRD-PARTY-NOTICES.md')
    );

    fs.rmSync(path.join(dir, 'LICENSES.chromium.html'));
    assert.ok(
      validateManagerPackageDir(dir, 'linux', inventory).some((message) =>
        message.includes('LICENSES.chromium.html')
      )
    );
  } finally {
    fs.rmSync(dir, { recursive: true, force: true });
  }
});

test('Linux stage script rejects incomplete or unexpected modules and accepts complete set', () => {
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'asher-stage-test-'));
  try {
    const source = path.join(dir, 'source');
    const modsDir = path.join(source, 'Mods');
    const dest = path.join(dir, 'payload');
    fs.mkdirSync(modsDir, { recursive: true });
    for (const file of ['libasher_bootstrap.so', 'Asher.Runtime.dll', 'Asher.SDK.dll', '0Harmony.dll']) {
      fs.writeFileSync(path.join(source, file), file);
    }
    fs.copyFileSync(
      path.join(repoRoot, 'Asher.Host', 'THIRD-PARTY-NOTICES.md'),
      path.join(source, 'THIRD-PARTY-NOTICES.md')
    );
    const expected = readExpectedLinuxModules(repoRoot).map((mod) => `${mod}.dll`);
    for (const mod of expected) {
      if (mod === 'Asher.Patching.ContentPatcher.dll') continue;
      fs.writeFileSync(path.join(modsDir, mod), 'module');
    }
    const stageScript = path.join(repoRoot, 'Asher.Electron', 'scripts', 'stage-linux-payload.mjs');
    const runStage = () =>
      spawnSync(process.execPath, [stageScript, '--source', source, '--dest', dest], {
        cwd: repoRoot,
        encoding: 'utf8'
      });

    let result = runStage();
    assert.notEqual(result.status, 0);
    assert.match(`${result.stdout}\n${result.stderr}`, /missing expected Linux module.*ContentPatcher/);

    fs.writeFileSync(path.join(modsDir, 'Asher.Patching.ContentPatcher.dll'), 'module');
    result = runStage();
    assert.equal(result.status, 0, `${result.stdout}\n${result.stderr}`);
    for (const mod of expected) {
      assert.ok(fs.existsSync(path.join(dest, 'DefaultMods', mod)), `missing staged ${mod}`);
    }
    assert.match(`${result.stdout}\n${result.stderr}`, /and 12 expected mod/);

    fs.writeFileSync(path.join(modsDir, 'Asher.Patching.MusicReplacer.dll'), 'windows-only');
    result = runStage();
    assert.notEqual(result.status, 0);
    assert.match(`${result.stdout}\n${result.stderr}`, /unexpected Linux module.*MusicReplacer/);
  } finally {
    fs.rmSync(dir, { recursive: true, force: true });
  }
});

test('SBOM validator enforces top-level root deps and embedded parent links', () => {
  const version = JSON.parse(
    fs.readFileSync(path.join(repoRoot, 'Asher.Electron', 'package.json'), 'utf8')
  ).version;
  const components = distributedComponents(inventory).flatMap((item) => [
    {
      type: 'library',
      'bom-ref': `ref:${item.id}`,
      name: item.name,
      version: item.version,
      licenses: [{ license: { id: item.spdx } }],
      properties: [{ name: 'asher:inventory-id', value: item.id }]
    },
    ...(item.bundledComponents || []).map((bundled) => ({
      type: 'library',
      'bom-ref': `ref:${bundled.id}`,
      name: bundled.name,
      version: bundled.version,
      licenses: [{ license: { id: bundled.spdx } }],
      properties: [{ name: 'asher:inventory-id', value: bundled.id }]
    }))
  ]);
  const rootRef = 'asher-root';
  const byId = new Map();
  for (const item of inventory.components) {
    if (distributedComponents(inventory).some((distributed) => distributed.id === item.id)) {
      byId.set(item.id, `ref:${item.id}`);
      for (const bundled of item.bundledComponents || []) byId.set(bundled.id, `ref:${bundled.id}`);
    }
  }
  const topLevel = distributedComponents(inventory).filter((item) => !item.embeddedInComponent);
  const embedded = distributedComponents(inventory).filter((item) => item.embeddedInComponent);
  const bundledDependencies = [];
  for (const item of distributedComponents(inventory)) {
    const bundled = (item.bundledComponents || []).map((child) => byId.get(child.id));
    if (bundled.length > 0) bundledDependencies.push({ ref: byId.get(item.id), dependsOn: bundled });
  }
  const dependencies = [
    { ref: rootRef, dependsOn: topLevel.map((item) => byId.get(item.id)) },
    {
      ref: byId.get('harmony'),
      dependsOn: embedded.map((item) => byId.get(item.id))
    },
    ...bundledDependencies,
    ...components
      .filter(
        (component) =>
          component['bom-ref'] !== byId.get('harmony') &&
          !bundledDependencies.some((dependency) => dependency.ref === component['bom-ref'])
      )
      .map((component) => ({ ref: component['bom-ref'], dependsOn: [] }))
  ];
  const data = {
    bomFormat: 'CycloneDX',
    specVersion: '1.6',
    metadata: {
      component: {
        type: 'application',
        'bom-ref': rootRef,
        name: 'Asher',
        version,
        licenses: [{ license: { id: 'MIT' } }]
      }
    },
    components,
    dependencies
  };
  assert.deepEqual(validateSbom(data, inventory, version), []);

  const bad = structuredClone(data);
  bad.dependencies[0].dependsOn.push(byId.get('monomod-core'));
  assert.ok(
    validateSbom(bad, inventory, version).some((message) =>
      message.includes('directly depends on embedded component')
    )
  );
  const missingParentEdge = structuredClone(data);
  missingParentEdge.dependencies[1].dependsOn = [];
  assert.ok(
    validateSbom(missingParentEdge, inventory, version).some((message) =>
      message.includes('does not depend on embedded')
    )
  );
});

test('distributed assets must be classified in inventory and Material Symbols is registered', () => {
  const material = inventory.components.find((item) => item.id === 'material-symbols');
  assert.ok(material, 'material-symbols inventory component missing');
  assert.equal(material.spdx, 'Apache-2.0');
  assert.equal(material.distributed, true);
  assert.deepEqual(distributedAssetClassificationFailures(repoRoot, inventory), []);

  const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'asher-asset-classification-'));
  try {
    const asset = path.join(dir, 'Asher.Electron', 'src', 'renderer', 'assets', 'unclassified');
    fs.mkdirSync(asset, { recursive: true });
    fs.writeFileSync(path.join(asset, 'unknown.woff2'), 'asset');
    const failures = distributedAssetClassificationFailures(dir, inventory);
    assert.ok(
      failures.some((message) =>
        message.includes('distributed asset is not classified in licensing inventory')
      )
    );
  } finally {
    fs.rmSync(dir, { recursive: true, force: true });
  }
});

test('distributed component with unknown license or missing text fails', () => {
  const broken = structuredClone(inventory);
  const component = broken.components.find((item) => item.id === 'harmony');
  component.spdx = 'UNKNOWN';
  component.licenseFiles[0].sha256 = '0'.repeat(64);
  const failures = licenseFileFailures(repoRoot, broken);
  assert.ok(failures.some((message) => message.includes('no verified SPDX license')));
  assert.ok(failures.some((message) => message.includes('license hash mismatch')));
});

test('package root validator rejects an empty or tampered electron notice', () => {
  const dir = createWindowsPackageFixture();
  try {
    fs.rmSync(path.join(dir, 'LICENSES.chromium.html'));
    assert.ok(
      validateManagerPackageDir(dir, 'windows', inventory).some((message) =>
        message.includes('LICENSES.chromium.html')
      )
    );
  } finally {
    fs.rmSync(dir, { recursive: true, force: true });
  }
});

test('SBOM merge omits build-only dependencies that have no inventoried component', () => {
  const base = {
    metadata: {
      component: {
        'bom-ref': 'asher-build-root',
        type: 'application',
        name: 'Asher',
        version: '2.2.0'
      }
    },
    components: [],
    dependencies: [
      {
        ref: 'asher-build-root',
        dependsOn: [
          'pkg:nuget/Microsoft.NETFramework.ReferenceAssemblies.net472@1.0.3',
          'pkg:nuget/Microsoft.NETFramework.ReferenceAssemblies@1.0.3'
        ]
      },
      {
        ref: 'pkg:nuget/Microsoft.NETFramework.ReferenceAssemblies.net472@1.0.3',
        dependsOn: []
      },
      {
        ref: 'pkg:nuget/Microsoft.NETFramework.ReferenceAssemblies@1.0.3',
        dependsOn: []
      }
    ]
  };
  const merged = mergeInventory(base, inventory, '2.2.0');
  assert.deepEqual(validateSbom(merged, inventory, '2.2.0'), []);
  assert.equal(
    merged.dependencies.some((dependency) => dependency.ref.includes('ReferenceAssemblies')),
    false
  );
});
