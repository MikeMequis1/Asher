/**
 * Validate the generated CycloneDX SBOM against the licensing inventory.
 * Run: npm run sbom:verify (or pass a path to the JSON file).
 */
import fs from 'node:fs';
import path from 'node:path';
import {
  distributedComponents,
  loadInventory,
  repoRoot
} from './licensing-lib.mjs';

function parseArgs(argv) {
  let file = path.join(repoRoot, 'artifacts', 'sbom', 'Asher.cdx.json');
  for (let i = 0; i < argv.length; i += 1) {
    if (argv[i] === '--file') file = path.resolve(argv[++i]);
    else throw new Error(`unknown argument: ${argv[i]}`);
  }
  return { file };
}

export function validateSbom(data, inventory, version) {
  const failures = [];
  if (!data || typeof data !== 'object') {
    return ['SBOM is not a JSON object'];
  }
  if (data.bomFormat !== 'CycloneDX') failures.push(`unexpected bomFormat ${data.bomFormat}`);
  if (data.specVersion !== '1.6') failures.push(`unexpected specVersion ${data.specVersion}`);
  const root = data.metadata?.component;
  if (!root || root.name !== 'Asher') failures.push('SBOM root component is not Asher');
  if (root?.version !== version) {
    failures.push(`SBOM root version ${root?.version} != package version ${version}`);
  }
  const rootLicense = root?.licenses?.[0]?.license?.id;
  if (rootLicense !== inventory.project.licenseSpdx) {
    failures.push(`SBOM root license ${rootLicense} != ${inventory.project.licenseSpdx}`);
  }
  const components = Array.isArray(data.components) ? data.components : [];
  if (components.length === 0) failures.push('SBOM has no components');

  const byKey = new Map();
  const seenRefs = new Set();
  for (const component of components) {
    const key = `${component.name}@${component.version}`;
    if (byKey.has(key)) failures.push(`SBOM duplicate component ${key}`);
    byKey.set(key, component);
    if (!component['bom-ref']) {
      failures.push(`SBOM component ${key} has no bom-ref`);
    } else if (seenRefs.has(component['bom-ref'])) {
      failures.push(`SBOM duplicate bom-ref ${component['bom-ref']}`);
    } else {
      seenRefs.add(component['bom-ref']);
    }
  }
  for (const item of distributedComponents(inventory)) {
    const component = byKey.get(`${item.name}@${item.version}`);
    if (!component) {
      failures.push(`SBOM missing ${item.name}@${item.version}`);
      continue;
    }
    const licenseId = component.licenses?.[0]?.license?.id;
    if (licenseId !== item.spdx) {
      failures.push(`SBOM license for ${item.id} is ${licenseId}, expected ${item.spdx}`);
    }
    if (!component['bom-ref']) failures.push(`SBOM component ${item.name} has no bom-ref`);
    for (const bundled of item.bundledComponents || []) {
      const bundledComponent = byKey.get(`${bundled.name}@${bundled.version}`);
      if (!bundledComponent) {
        failures.push(
          `SBOM missing bundled ${bundled.name}@${bundled.version} in ${item.name}@${item.version}`
        );
        continue;
      }
      const bundledLicense = bundledComponent.licenses?.[0]?.license?.id;
      if (bundledLicense !== bundled.spdx) {
        failures.push(
          `SBOM license for bundled ${bundled.id || bundled.name} is ${bundledLicense}, expected ${bundled.spdx}`
        );
      }
    }
  }

  const refs = new Set(components.map((component) => component['bom-ref']));
  const rootRef = root?.['bom-ref'];
  if (!rootRef) failures.push('SBOM root component has no bom-ref');
  const dependencies = Array.isArray(data.dependencies) ? data.dependencies : [];
  const dependencyByRef = new Map(dependencies.map((dependency) => [dependency.ref, dependency]));
  const rootDeps = dependencyByRef.get(rootRef);
  if (!rootDeps) failures.push('SBOM has no dependency entry for root component');

  const byInventoryId = new Map();
  for (const component of components) {
    const property = (component.properties || []).find((item) => item.name === 'asher:inventory-id');
    if (property) byInventoryId.set(property.value, component);
  }
  if (rootDeps) {
    for (const item of distributedComponents(inventory)) {
      const component = byKey.get(`${item.name}@${item.version}`);
      if (!component) continue;
      const isDirectRootDependency = (rootDeps.dependsOn || []).includes(component['bom-ref']);
      if (item.embeddedInComponent) {
        if (isDirectRootDependency) {
          failures.push(
            `SBOM root directly depends on embedded component ${item.name}@${item.version}`
          );
        }
        const parent = byInventoryId.get(item.embeddedInComponent);
        const parentDependency = parent ? dependencyByRef.get(parent['bom-ref']) : null;
        if (!parent || !parentDependency) {
          failures.push(
            `SBOM embedded parent ${item.embeddedInComponent} missing for ${item.name}@${item.version}`
          );
        } else if (!(parentDependency.dependsOn || []).includes(component['bom-ref'])) {
          failures.push(
            `SBOM parent ${parent.name}@${parent.version} does not depend on embedded ${item.name}@${item.version}`
          );
        }
      } else if (!isDirectRootDependency) {
        failures.push(`SBOM root does not depend on ${item.name}@${item.version}`);
      }

      const parentComponent = byKey.get(`${item.name}@${item.version}`);
      const parentDependency = parentComponent
        ? dependencyByRef.get(parentComponent['bom-ref'])
        : null;
      for (const bundled of item.bundledComponents || []) {
        const bundledComponent = byKey.get(`${bundled.name}@${bundled.version}`);
        if (!bundledComponent) continue;
        if ((rootDeps.dependsOn || []).includes(bundledComponent['bom-ref'])) {
          failures.push(
            `SBOM root directly depends on bundled component ${bundled.name}@${bundled.version}`
          );
        }
        if (!parentDependency || !(parentDependency.dependsOn || []).includes(bundledComponent['bom-ref'])) {
          failures.push(
            `SBOM parent ${item.name}@${item.version} does not depend on bundled ${bundled.name}@${bundled.version}`
          );
        }
      }
    }
  }
  for (const dependency of dependencies) {
    if (dependency.ref !== rootRef && !refs.has(dependency.ref)) {
      failures.push(`SBOM dependency ref missing component: ${dependency.ref}`);
    }
    for (const target of dependency.dependsOn || []) {
      if (!refs.has(target)) failures.push(`SBOM dependency target missing component: ${target}`);
    }
  }
  return failures;
}

function main() {
  const { file } = parseArgs(process.argv.slice(2));
  if (!fs.existsSync(file)) {
    console.error(`[FAIL] SBOM not found: ${file}`);
    process.exit(1);
  }
  let data;
  try {
    data = JSON.parse(fs.readFileSync(file, 'utf8'));
  } catch (error) {
    console.error(`[FAIL] SBOM is not valid JSON: ${error.message}`);
    process.exit(1);
  }
  const inventory = loadInventory();
  const packageJson = JSON.parse(
    fs.readFileSync(path.join(repoRoot, 'Asher.Electron', 'package.json'), 'utf8')
  );
  const failures = validateSbom(data, inventory, packageJson.version);
  if (failures.length > 0) {
    for (const failure of failures) console.error(`[FAIL] ${failure}`);
    process.exit(1);
  }
  console.log(
    `[OK] SBOM ${file}: CycloneDX ${data.specVersion}, ` +
      `${data.components.length} components, ${data.dependencies.length} dependency nodes`
  );
}

if (process.argv[1] && path.resolve(process.argv[1]) === path.resolve(import.meta.filename)) {
  main();
}
