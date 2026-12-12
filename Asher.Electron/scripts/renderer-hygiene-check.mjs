import fs from 'node:fs';
import path from 'node:path';

const renderer = path.resolve('src', 'renderer');
const problems = [];

// 1. Duplicate localization keys per language (a silent overwrite hides the first value).
const loc = fs.readFileSync(path.join(renderer, 'localization.js'), 'utf8');
for (const lang of ['en-US', 'pt-BR', 'es-ES']) {
  const start = loc.indexOf(`'${lang}': {`);
  const rest = loc.slice(start + 10);
  const next = rest.search(/'[a-z]{2}-[A-Z]{2}': \{/);
  const body = next > 0 ? rest.slice(0, next) : rest;
  const seen = new Set();
  for (const match of body.matchAll(/^\s*'([A-Za-z0-9_.]+)':/gm)) {
    if (seen.has(match[1])) problems.push(`duplicate key ${lang}: ${match[1]}`);
    seen.add(match[1]);
  }
}

// 2. Duplicate top-level function declarations in app.js.
const app = fs.readFileSync(path.join(renderer, 'app.js'), 'utf8');
const functions = new Map();
for (const match of app.matchAll(/^function ([A-Za-z0-9_]+)\(/gm)) {
  if (functions.has(match[1])) problems.push(`duplicate function app.js: ${match[1]}`);
  functions.set(match[1], true);
}

// 3. Imports that are never referenced again.
for (const file of fs.readdirSync(renderer).filter((name) => name.endsWith('.js'))) {
  const text = fs.readFileSync(path.join(renderer, file), 'utf8');
  const importBlocks = [...text.matchAll(/import\s*\{([^}]+)\}\s*from\s*'([^']+)'/g)];
  for (const block of importBlocks) {
    for (const raw of block[1].split(',')) {
      const name = raw.trim().split(/\s+as\s+/).pop();
      if (!name) continue;
      const uses = text.split(name).length - 1;
      if (uses <= 1) problems.push(`unused import ${file}: ${name} (from ${block[2]})`);
    }
  }
}

// 4. TODO/FIXME/debug leftovers in the changed renderer files.
for (const file of ['app.js', 'feature-status.js', 'mod-presentation.js', 'installation-registration.js', 'progress-text.js', 'game-setup.js']) {
  const text = fs.readFileSync(path.join(renderer, file), 'utf8');
  for (const match of text.matchAll(/console\.(log|debug)|debugger|TODO|FIXME/g)) {
    problems.push(`leftover ${match[0]} in ${file}`);
  }
}

console.log(problems.length ? problems.join('\n') : '[review] no duplicate keys/functions, unused imports or debug leftovers');
process.exitCode = problems.length ? 1 : 0;
