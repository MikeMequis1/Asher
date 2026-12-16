/**
 * Generate Asher's CycloneDX 1.6 JSON SBOM and merge non-NuGet components.
 *
 * Output defaults to artifacts/sbom/Asher.cdx.json (gitignored artifact).
 * Run: npm run sbom
 */
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { spawnSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';
import {
  distributedComponents,
  loadInventory,
  repoRoot
} from './licensing-lib.mjs';

function parseArgs(argv) {
  const args = { outputDir: path.join(repoRoot, 'artifacts', 'sbom'), filename: 'Asher.cdx.json' };
  for (let i = 0; i < argv.length; i += 1) {
    if (argv[i] === '--output') args.outputDir = path.resolve(argv[++i]);
    else if (argv[i] === '--filename') args.filename = argv[++i];
    else throw new Error(`unknown argument: ${argv[i]}`);
  }
  return args;
}

function run(command, args) {
  const result = spawnSync(command, args, { cwd: repoRoot, encoding: 'utf8' });
  if (result.status !== 0) {
    throw new Error(
      `${command} ${args.join(' ')} failed (${result.status}): ${result.stderr || result.stdout}`
    );
  }
  return result;
}

function purlFor(component) {
  if (component.purl) return component.purl;
  if (component.id === 'faudio') return `pkg:generic/FAudio@${component.version}`;
  if (component.id === 'electron') return `pkg:npm/electron@${component.version}`;
  if (component.id === 'electron-chromium') return `pkg:generic/Chromium@${component.version}`;
  if (component.id === 'electron-nodejs') return `pkg:generic/Node.js@${component.version}`;
  if (component.id === 'electron-ffmpeg') return 'pkg:generic/FFmpeg@electron-45.7.0-nonproprietary-lavf57';
  if (component.id === 'elevate') return `pkg:generic/Elevate@${component.version}`;
  if (component.id === 'dotnet-runtime') return `pkg:generic/dotnet-runtime@${component.version}`;
  if (component.id.startsWith('monomod-') || component.id === 'mono-cecil') {
    return `pkg:nuget/${component.name}@${component.version}`;
  }
  return `pkg:generic/${encodeURIComponent(component.name)}@${component.version}`;
}

export function mergeInventory(base, inventory, version) {
  const baseComponents = Array.isArray(base.components) ? base.components : [];
  const baseByKey = new Map(
    baseComponents.map((component) => [`${component.name}@${component.version}`, component])
  );
  const components = [];
  const refByNameVersion = new Map();
  const refByInventoryId = new Map();
  const bundledRefsByParent = new Map();

  for (const item of distributedComponents(inventory)) {
    const key = `${item.name}@${item.version}`;
    const existing = baseByKey.get(key);
    const bomRef = existing?.['bom-ref'] || purlFor(item);
    const purl = existing?.purl || purlFor(item);
    const merged = {
      ...(existing || {}),
      type: 'library',
      'bom-ref': bomRef,
      name: item.name,
      version: item.version,
      scope: 'required',
      licenses: [{ license: { id: item.spdx } }],
      copyright: item.copyright,
      purl,
      externalReferences: [
        { type: 'website', url: item.origin },
        { type: 'distribution', url: item.origin }
      ],
      properties: [
        { name: 'asher:inventory-id', value: item.id },
        { name: 'asher:distribution', value: item.distribution },
        { name: 'asher:platforms', value: (item.platforms || []).join(',') },
        { name: 'asher:status', value: item.status },
        { name: 'asher:packaged-paths', value: (item.packagedPaths || []).join('; ') },
        {
          name: 'asher:license-files',
          value: (item.licenseFiles || []).map((file) => file.path).join('; ')
        }
      ]
    };
    if (item.embeddedIn) {
      merged.properties.push({ name: 'asher:embedded-in', value: item.embeddedIn });
    }
    if (item.embeddedInComponent) {
      merged.properties.push({
        name: 'asher:embedded-in-component',
        value: item.embeddedInComponent
      });
    }
    components.push(merged);
    refByNameVersion.set(key, bomRef);
    refByInventoryId.set(item.id, bomRef);

    for (const bundled of item.bundledComponents || []) {
      const bundledKey = `${bundled.name}@${bundled.version}`;
      const bundledRef = `bundled:${bundled.id}`;
      const bundledComponent = {
        type: 'library',
        'bom-ref': bundledRef,
        name: bundled.name,
        version: bundled.version,
        scope: 'required',
        licenses: [{ license: { id: bundled.spdx } }],
        copyright: bundled.copyright,
        purl: purlFor(bundled),
        externalReferences: [
          { type: 'website', url: bundled.origin || item.origin },
          { type: 'distribution', url: bundled.origin || item.origin }
        ],
        properties: [
          { name: 'asher:inventory-id', value: bundled.id },
          { name: 'asher:distribution', value: 'manager-shell-embedded' },
          { name: 'asher:platforms', value: (item.platforms || []).join(',') },
          { name: 'asher:status', value: 'VERIFIED' },
          { name: 'asher:packaged-paths', value: `${item.name}; ${bundled.noticeFile}` },
          { name: 'asher:license-files', value: bundled.noticeFile },
          { name: 'asher:generated-notice-file', value: bundled.noticeFile },
          { name: 'asher:embedded-in', value: item.id },
          { name: 'asher:embedded-in-component', value: item.id }
        ]
      };
      components.push(bundledComponent);
      refByNameVersion.set(bundledKey, bundledRef);
      refByInventoryId.set(bundled.id, bundledRef);
      if (!bundledRefsByParent.has(bomRef)) bundledRefsByParent.set(bomRef, []);
      bundledRefsByParent.get(bomRef).push(bundledRef);
    }
  }

  base.metadata = base.metadata || {};
  const existingRoot = base.metadata.component || {};
  const rootRef = 'asher-root';
  const rootComponent = {
    ...existingRoot,
    type: 'application',
    'bom-ref': rootRef,
    name: 'Asher',
    version,
    licenses: [{ license: { id: inventory.project.licenseSpdx } }],
    properties: [
      { name: 'asher:sbom-format', value: 'CycloneDX JSON 1.6' },
      {
        name: 'asher:inventory',
        value: inventory.documents.inventory
      },
      {
        name: 'asher:limitations',
        value: 'Supplemental native/embedded/shell components come from the inventory; generated Electron Chromium notices are package artifacts.'
      }
    ]
  };
  base.metadata.component = rootComponent;
  base.components = components;

  const componentRefs = new Set(components.map((component) => component['bom-ref']));
  const dependencyByRef = new Map();
  for (const dependency of base.dependencies || []) {
    if (
      dependency.ref &&
      dependency.ref !== existingRoot['bom-ref'] &&
      componentRefs.has(dependency.ref)
    ) {
      dependencyByRef.set(dependency.ref, {
        ref: dependency.ref,
        dependsOn: [...new Set(dependency.dependsOn || [])].filter((ref) => componentRefs.has(ref))
      });
    }
  }

  // Embedded assemblies are not separate top-level packages: attach them to the component
  // that embeds them (e.g. MonoMod/Mono.Cecil -> Lib.Harmony), not directly to the app root.
  const embeddedRefsByParent = new Map();
  for (const item of distributedComponents(inventory)) {
    if (!item.embeddedInComponent) continue;
    const parentRef = refByInventoryId.get(item.embeddedInComponent);
    const childRef = refByInventoryId.get(item.id);
    if (!parentRef || !childRef) continue;
    if (!embeddedRefsByParent.has(parentRef)) embeddedRefsByParent.set(parentRef, []);
    embeddedRefsByParent.get(parentRef).push(childRef);
  }
  for (const [parentRef, childRefs] of bundledRefsByParent) {
    const existing = embeddedRefsByParent.get(parentRef) || [];
    embeddedRefsByParent.set(parentRef, [...existing, ...childRefs]);
  }
  for (const [parentRef, childRefs] of embeddedRefsByParent) {
    const existing = dependencyByRef.get(parentRef) || { ref: parentRef, dependsOn: [] };
    dependencyByRef.set(parentRef, {
      ref: parentRef,
      dependsOn: [...new Set([...(existing.dependsOn || []), ...childRefs])].sort()
    });
  }
  for (const component of components) {
    if (!dependencyByRef.has(component['bom-ref'])) {
      dependencyByRef.set(component['bom-ref'], { ref: component['bom-ref'], dependsOn: [] });
    }
  }

  const rootDependsOn = distributedComponents(inventory)
    .filter((item) => !item.embeddedInComponent)
    .map((item) => refByInventoryId.get(item.id))
    .filter(Boolean)
    .sort();
  const dependencies = [
    { ref: rootRef, dependsOn: rootDependsOn },
    ...[...dependencyByRef.values()].sort((a, b) => a.ref.localeCompare(b.ref))
  ];
  for (const dependency of dependencies) {
    dependency.dependsOn = [...new Set(dependency.dependsOn)].filter((ref) => componentRefs.has(ref));
  }
  base.dependencies = dependencies;

  base.specVersion = '1.6';
  base.bomFormat = 'CycloneDX';
  base.version = base.version || 1;
  return base;
}

function main() {
  const args = parseArgs(process.argv.slice(2));
  const inventory = loadInventory();
  const packageJson = JSON.parse(
    fs.readFileSync(path.join(repoRoot, 'Asher.Electron', 'package.json'), 'utf8')
  );
  const version = packageJson.version;

  run('dotnet', ['tool', 'restore']);
  const tempDir = fs.mkdtempSync(path.join(os.tmpdir(), 'asher-sbom-'));
  try {
    const baseName = 'base.cdx.json';
    run('dotnet', [
      'tool',
      'run',
      'dotnet-CycloneDX',
      '--',
      'Asher.sln',
      '-t',
      '-spv',
      '1.6',
      '-F',
      'Json',
      '-fn',
      baseName,
      '-o',
      tempDir,
      '-ns',
      '-sn',
      'Asher',
      '-sv',
      version,
      '-st',
      'Application'
    ]);
    const base = JSON.parse(fs.readFileSync(path.join(tempDir, baseName), 'utf8'));
    const merged = mergeInventory(base, inventory, version);
    fs.mkdirSync(args.outputDir, { recursive: true });
    const outputPath = path.join(args.outputDir, args.filename);
    fs.writeFileSync(outputPath, `${JSON.stringify(merged, null, 2)}\n`, 'utf8');
    console.log(
      `[sbom] wrote ${outputPath} (${merged.components.length} components, ` +
        `${merged.dependencies.length} dependency nodes)`
    );
  } finally {
    fs.rmSync(tempDir, { recursive: true, force: true });
  }
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  main();
}
