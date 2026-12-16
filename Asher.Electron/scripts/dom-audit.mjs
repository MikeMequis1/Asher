/**
 * DOM wiring audit: every getElementById('x') in the renderer must exist in index.html.
 * Catches the "removed an element but kept the reference" class of runtime TypeError.
 * Run: node scripts/dom-audit.mjs
 */
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const renderer = path.join(root, 'src', 'renderer');

const html = fs.readFileSync(path.join(renderer, 'index.html'), 'utf8');
const ids = new Set([...html.matchAll(/\bid="([^"]+)"/g)].map((match) => match[1]));

const files = fs
  .readdirSync(renderer)
  .filter((file) => file.endsWith('.js') && file !== 'localization.js')
  .map((file) => [file, fs.readFileSync(path.join(renderer, file), 'utf8')]);

const missing = [];
let checked = 0;
for (const [file, text] of files) {
  for (const match of text.matchAll(/getElementById\('([^']+)'\)/g)) {
    checked += 1;
    if (!ids.has(match[1])) missing.push({ file, id: match[1] });
  }
}
const unique = [...new Map(missing.map((item) => [item.id, item])).values()];

console.log(`[dom] ${ids.size} ids in index.html, ${checked} lookups checked, ${unique.length} missing`);
if (unique.length) console.log(JSON.stringify(unique, null, 2));
process.exitCode = unique.length ? 1 : 0;
